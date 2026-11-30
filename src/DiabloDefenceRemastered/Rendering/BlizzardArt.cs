using DiabloDefenceRemastered.Core.Art;
using System.Text.Json;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 블리자드 장판 원화(2026-12-01 — <c>OwnAssets/effects/blizzard</c>, 사용자 "에셋 만들었어 연결시켜줘"). 장판의 자리·반경·남은 시간만 읽고 전투 상태는 바꾸지 않는다.
/// <list type="bullet">
/// <item>바닥 눈보라(<c>ground_loop</c>): 장판 하나에 하나, 15fps 반복(16→1 도 이웃 칸과 교차 합성). 반경 R 에 맞춰 정사각 한 변 2R/.84(원화 발자국 폭 .84). 빛 곱하기 앞 — 서리 빛이 비춘다.</item>
/// <item>떨어지는 얼음 조각(<c>shard_fall</c>): 장판 안에 반경에 비례한 줄 수만큼 시차를 두고 계속 떨어짐(30fps 한 번 재생, 16번째 빈 칸은 그리지 않음).
/// 자리·시차는 장판 id·생성 틱 해시(전투 난수와 분리) — 프레임마다 같다. 빛 곱한 뒤(7층)라 어둠에서도 보이고 유닛 앞에 떨어진다.</item>
/// </list>
/// 원화가 칸마다 기준점이 조금 달라 <c>origins</c>(칸별)·<c>origin</c>(공통)으로 맞춘다(파이어월과 같은 <c>FireWall.fx</c> — 교차 합성·칸 밖 투명). 일반 알파 합성만(빛 더하기는 하얀 덩어리).
/// 못 읽으면 null — 예전 디아2 흩뿌림 그림(<c>fx_blizzard</c> scatter)이 그대로 나온다.
/// </summary>
public sealed class BlizzardArt : IDisposable
{
    public const string ShardFile = "own/effects/blizzard/shard_fall.png", ShardAnimation = "own/effects/blizzard/shard_fall.json";
    public const string GroundFile = "own/effects/blizzard/ground_loop.png", GroundAnimation = "own/effects/blizzard/ground_loop.json";
    public const string EffectId = "fx_blizzard";
    /// <summary>바닥 원화의 발자국 폭(칸 비율 — 반경 R 이면 정사각 한 변 2R/이 값).</summary>
    public const float GroundFootprint = 0.84f;
    /// <summary>조각 그림 한 변(월드 px — 원화 권장 128), 반경 100 당 동시에 떨어지는 줄 수, 줄마다 다음 조각까지 쉬는 시간(초 — 최소·폭).</summary>
    public const float ShardSize = 128f, LanesPer100 = 10f, RestMin = 0.05f, RestSpread = 0.35f;
    /// <summary>나타남·사라짐(초).</summary>
    public const float FadeIn = 0.25f, FadeOut = 0.45f;
    /// <summary>
    /// 색(2026-12-01 사용자 "색감이 오브나 아이스볼트 같으면"): 원화(옅은 흰 청색)에 곱하는 색 — 아이스볼트·프로즌 오브 탄의 냉기 색(100,170,255) 쪽으로.
    /// 발광(2026-12-01 "파란 야광 느낌 — 아이스볼트·글레셜 스파이크처럼"): 칠한 위에 같은 그림을 냉기 색으로 한 번 더 더한다(디아2 냉기 탄처럼 덧그리기 — 블룸이 번짐).
    /// 처음엔 밝은 결만 약하게 더했는데(FireWall.fx Emission) 야광이 안 났다. 바닥은 조각보다 옅게. 조각마다 작은 푸른 점 빛(<see cref="AddLights"/>)이 바닥을 물들인다.
    /// </summary>
    public static readonly Rgb IceTint = new(100, 155, 255), GlowTint = new(70, 130, 255);   // 2026-12-01 "좀 더 파랗게": (150,200,255)·(100,170,255) → 초록·빨강을 빼 더 짙은 파랑
    public const float ShardGlow = 0.5f, GroundGlow = 0.25f;   // 2026-12-01 "빛이 너무 세다 — 아이스볼트 정도": 0.75·0.35 → 0.5·0.25
    /// <summary>조각 빛: 반경(월드 px × 조각 크기)·세기(떨어지는 동안 → 착지 순간 가장 셈)·높이. 아이스볼트 탄 빛(반경 70·세기 0.5)보다 작게 — 여럿이 겹친다.</summary>
    public const float LightRadius = 50f, LightFall = 0.15f, LightImpact = 0.4f, LightHeight = 24f;
    /// <summary>김(2026-12-01 "오브·아이스볼트처럼 김이 나는 연출"): 떨어지는 동안 틱마다 한 덩이 꼬리, 부서질 때 둘레로 덩이 여럿(<see cref="FrostMist"/>).</summary>
    public const int ImpactPuffs = 5;
    /// <summary>조각 원화의 착지 프레임(1부터 — json impact_frame)과 떨어지기 시작하는 자리(칸 비율, 착지점 기준 — 원화 경로 (.42,.05)→(.50,.82)).</summary>
    public const int ImpactFrame = 5;
    private static readonly Vector2 FallFrom = new(-0.08f, -0.77f);
    private int _mistTick = -1;

    private sealed record Sheet(int Frames, float FrameTime, Vector2 Origin, Vector2[] Origins, bool Loop);
    private readonly Effect _effect;
    private readonly Sheet _shard, _ground;
    private Texture2D? _shardTex, _groundTex;
    private readonly List<Storm> _storms = new(8);
    private readonly record struct Storm(Vector2 Pos, float Radius, float Age, float TimeLeft, float Alpha, uint Seed);

    private BlizzardArt(Effect effect, Sheet shard, Sheet ground) => (_effect, _shard, _ground) = (effect, shard, ground);

    public bool Ready => _shardTex is not null && _groundTex is not null;
    public bool HasStorms => _storms.Count > 0;

    public static BlizzardArt? TryLoad(GraphicsDevice device, IAppLog log)
    {
        try
        {
            var shard = Read(ShardAnimation);
            var ground = Read(GroundAnimation);
            var effect = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "FireWall.mgfxo")));
            log.Info($"BLIZZARD shader=on shard_frames={shard.Frames} ground_frames={ground.Frames}");
            return new BlizzardArt(effect, shard, ground);
        }
        catch (Exception e)
        {
            log.Info($"BLIZZARD shader=off reason=\"{e.GetType().Name}: {e.Message}\"");
            return null;
        }
    }

    private static Sheet Read(string rel)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Assets", rel.Replace('/', Path.DirectorySeparatorChar))));
        var a = doc.RootElement;
        var origin = new Vector2(a.GetProperty("origin")[0].GetSingle(), a.GetProperty("origin")[1].GetSingle());
        var origins = a.GetProperty("origins").EnumerateArray().Select(o => new Vector2(o[0].GetSingle(), o[1].GetSingle())).ToArray();
        var frameTime = a.GetProperty("frame_time").GetSingle();
        if (a.GetProperty("columns").GetInt32() != 4 || a.GetProperty("rows").GetInt32() != 4 || a.GetProperty("frames").GetInt32() != 16 || origins.Length != 16
            || !float.IsFinite(frameTime) || frameTime <= 0f || origin.X is < 0f or > 1f || origin.Y is < 0f or > 1f
            || origins.Any(o => !float.IsFinite(o.X + o.Y) || o.X is < 0f or > 1f || o.Y is < 0f or > 1f))
            throw new InvalidDataException($"{rel}: 4×4·16프레임 규격이 잘못되었습니다");
        return new Sheet(16, frameTime, origin, origins, a.GetProperty("loop").GetBoolean());
    }

    public void Begin(Texture2D? shard, Texture2D? ground)
    {
        (_shardTex, _groundTex) = (shard, ground);
        _storms.Clear();
    }

    /// <summary>블리자드 장판이면 모아 두고 참(예전 흩뿌림 그림을 그리지 않게). <paramref name="age"/> = 장판 나이(초, 보간 포함).</summary>
    public bool Add(Hazard hazard, Vector2 pos, float age)
    {
        if (!Ready || hazard.Removed || hazard.Effect is not { Id: EffectId }) return false;
        var alpha = Math.Clamp(age / FadeIn, 0f, 1f) * Math.Clamp(hazard.TimeLeft / FadeOut, 0f, 1f);
        _storms.Add(new Storm(pos, hazard.Radius, age, hazard.TimeLeft, alpha, StableHash.Of(hazard.Id.Key, (uint)hazard.SpawnTick)));
        return true;
    }

    /// <summary>바닥 눈보라(빛 곱하기 앞, 장판 층).</summary>
    public void DrawGround(SpriteBatch batch, Matrix world, Int2 size, DepthStencilState? depth)
    {
        if (_groundTex is not { } tex || _storms.Count == 0) return;
        Begin(batch, world, size, depth);
        foreach (var s in _storms)
        {
            var side = 2f * s.Radius / GroundFootprint;
            var t = Math.Max(0f, s.Age) / _ground.FrameTime + StableHash.ToUnit(s.Seed) * 16f;   // 장판마다 다른 칸에서 시작
            var whole = MathF.Floor(t);
            DrawFrame(batch, tex, _ground, (int)whole % 16, ((int)whole + 1) % 16, t - whole, s.Pos, side, IceTint.ToXna(s.Alpha * 0.9f), depth);
        }
        batch.End();
        Begin(batch, world, size, depth, emission: true);
        foreach (var s in _storms)
        {
            var side = 2f * s.Radius / GroundFootprint;
            var t = Math.Max(0f, s.Age) / _ground.FrameTime + StableHash.ToUnit(s.Seed) * 16f;
            var whole = MathF.Floor(t);
            DrawFrame(batch, tex, _ground, (int)whole % 16, ((int)whole + 1) % 16, t - whole, s.Pos, side, GlowTint.ToXna(s.Alpha * GroundGlow), depth);
        }
        batch.End();
    }

    /// <summary>떨어지는 얼음 조각(빛 곱한 뒤, 7층) — 냉기 색 칠 + 밝은 결 푸른 발광.</summary>
    public void DrawShards(SpriteBatch batch, Matrix world, Int2 size)
    {
        if (_shardTex is not { } tex || _storms.Count == 0) return;
        for (var pass = 0; pass < 2; pass++)
        {
            Begin(batch, world, size, null, emission: pass == 1);
            foreach (var s in _storms)
                for (var lane = 0; lane < Lanes(s); lane++)
                {
                    if (Shard(s, lane, s.Age) is not { } sh) continue;
                    var f = sh.T / _shard.FrameTime;
                    var frame = Math.Min(14, (int)f);
                    var a = Math.Min(1f, s.Alpha * 1.5f);
                    DrawFrame(batch, tex, _shard, frame, Math.Min(14, frame + 1), Math.Clamp(f - frame, 0f, 1f), sh.Foot, ShardSize * sh.Scale,
                              pass == 0 ? IceTint.ToXna(a) : GlowTint.ToXna(a * ShardGlow), null);
                }
            batch.End();
        }
    }

    /// <summary>
    /// 김(스테이지 틱이 넘어갈 때만): 떨어지는 조각마다 지금 높이에 꼬리 한 덩이, 이번 틱에 착지한 조각은 둘레로 <see cref="ImpactPuffs"/> 덩이.
    /// 조각 자리·시차는 그리기와 같은 함수라 그림과 김이 맞는다. 냉기 장판 자체의 낮은 김은 <see cref="FrostMist"/> 가 따로 낸다.
    /// </summary>
    public void EmitMist(FrostMist mist, int stageTick)
    {
        if (stageTick < _mistTick) _mistTick = -1;
        if (stageTick == _mistTick || _storms.Count == 0) { _mistTick = stageTick; return; }
        var dt = (_mistTick < 0 ? 1 : Math.Min(4, stageTick - _mistTick)) * World.Dt;
        _mistTick = stageTick;
        var now = stageTick * World.Dt;
        var impact = (ImpactFrame - 1) * _shard.FrameTime;
        foreach (var s in _storms)
            for (var lane = 0; lane < Lanes(s); lane++)
            {
                if (Shard(s, lane, s.Age) is not { } sh) continue;
                var side = ShardSize * sh.Scale;
                if (sh.T < impact)
                {
                    // 아이스볼트 꼬리 김과 같은 방식(2026-12-01 사용자 "아이스볼트의 김이 떨어지는 궤적에"): 지난 틱 자리 → 지금 자리 사이
                    // 떨어지는 길(원화 경로를 따라 위 → 착지점)에 FrostMist.TrailSpacing 마다 한 덩이, 길 옆으로 흩고 조금 밀려나게
                    var k0 = Math.Max(0f, sh.T - dt) / impact;
                    var k1 = sh.T / impact;
                    var len = (k1 - k0) * side * FallFrom.Length();
                    var n = Math.Clamp((int)(len / FrostMist.TrailSpacing) + 1, 1, 10);
                    for (var i = 0; i < n; i++)
                    {
                        var key = StableHash.Of(StableHash.Of(s.Seed, (uint)lane), (uint)stageTick, (uint)i);
                        var k = k0 + (k1 - k0) * (i + StableHash.ToUnit(key)) / n;
                        var height = -FallFrom.Y * side * (1f - k);
                        var jitter = StableHash.ToSigned(StableHash.Of(key, 1u)) * FrostMist.TrailSize * 0.35f * sh.Scale;
                        var drift = new Vector2(StableHash.ToSigned(StableHash.Of(key, 2u)) * 10f, -6f);
                        mist.Emit(sh.Foot + new Vector2(FallFrom.X * side * (1f - k) + jitter, 0f), height, drift, now,
                                  FrostMist.TrailLife * (0.75f + 0.5f * StableHash.ToUnit(StableHash.Of(key, 3u))),
                                  FrostMist.TrailSize * (0.7f + 0.5f * StableHash.ToUnit(StableHash.Of(key, 4u))) * sh.Scale, FrostMist.TrailAlpha);
                    }
                }
                else if (sh.T - dt < impact)
                {
                    for (var i = 0; i < ImpactPuffs; i++)
                    {
                        var a = (i + 0.5f) / ImpactPuffs * MathF.Tau;
                        var dir = new Vector2(MathF.Cos(a), MathF.Sin(a) * 0.5f);
                        mist.Emit(sh.Foot + dir * 6f, 4f, dir * 28f, now, FrostMist.BurstLife * 0.7f, FrostMist.TrailSize * 1.1f * sh.Scale, FrostMist.BurstAlpha * 0.8f);
                    }
                }
            }
    }

    /// <summary>조각마다 작은 푸른 점 빛(떨어지는 동안 약하게, 착지 순간 가장 세게 사그라듦).</summary>
    public void AddLights(WorldFrame frame)
    {
        if (_storms.Count == 0) return;
        var impact = (ImpactFrame - 1) * _shard.FrameTime;
        var end = 15 * _shard.FrameTime;
        foreach (var s in _storms)
            for (var lane = 0; lane < Lanes(s); lane++)
            {
                if (Shard(s, lane, s.Age) is not { } sh) continue;
                var k = sh.T < impact ? LightFall : LightImpact * (1f - (sh.T - impact) / (end - impact));
                if (k <= 0.02f) continue;
                frame.ShortLights.Add(new PointLight(sh.Foot, LightRadius * sh.Scale, GlowTint, k * s.Alpha, LightHeight));
            }
    }

    private static int Lanes(Storm s) => Math.Max(3, (int)MathF.Round(s.Radius / 100f * LanesPer100));

    private readonly record struct ShardAt(Vector2 Foot, float Scale, float T);

    /// <summary>장판 나이 <paramref name="age"/> 에 줄 <paramref name="lane"/> 에서 떨어지고 있는 조각(없으면 null) — 자리·크기·재생 시각.</summary>
    private ShardAt? Shard(Storm s, int lane, float age)
    {
        var life = 15 * _shard.FrameTime;   // 16번째(빈 칸) 전까지
        {
            {
                var laneKey = StableHash.Of(s.Seed, (uint)lane);
                // 줄마다: 첫 조각까지 시차, 이후 (재생 + 쉼) 주기. 조각 하나하나의 자리·크기·쉼은 (줄, 회차) 해시
                var t = age - StableHash.ToUnit(StableHash.Of(laneKey, 1u)) * (life + RestMin + RestSpread);
                var cycle = 0u;
                while (t >= 0f)
                {
                    var period = life + RestMin + RestSpread * StableHash.ToUnit(StableHash.Of(laneKey, cycle, 2u));
                    if (t < period) break;
                    t -= period;
                    cycle++;
                    if (cycle > 4096) break;
                }
                if (t < 0f || t >= life) return null;
                // 장판이 끝나기 전에 다 떨어지지 못할 조각은 시작하지 않는다
                if (s.TimeLeft + t < life * 0.6f) return null;
                var key = StableHash.Of(laneKey, cycle, 3u);
                var angle = StableHash.ToUnit(StableHash.Of(key, 4u)) * MathF.Tau;
                var dist = MathF.Sqrt(StableHash.ToUnit(StableHash.Of(key, 5u))) * s.Radius * 0.85f;
                var foot = s.Pos + new Vector2(MathF.Cos(angle) * dist, MathF.Sin(angle) * dist * 0.5f);
                var scale = 0.75f + 0.35f * StableHash.ToUnit(StableHash.Of(key, 6u));
                return new ShardAt(foot, scale, t);
            }
        }
    }

    private static readonly BlendState Glow = new()
    {
        Name = "BlizzardGlow",
        ColorSourceBlend = Blend.One, ColorDestinationBlend = Blend.One,
        AlphaSourceBlend = Blend.Zero, AlphaDestinationBlend = Blend.One,
    };

    /// <summary><paramref name="emission"/> = 덧그리기(그림 색 전체를 더함 — 야광). 아니면 일반 알파 칠.</summary>
    private void Begin(SpriteBatch batch, Matrix world, Int2 size, DepthStencilState? depth, bool emission = false)
    {
        _effect.Parameters["MatrixTransform"]?.SetValue(world * Matrix.CreateOrthographicOffCenter(0, size.X, size.Y, 0, 0, -1));
        _effect.Parameters["Emission"]?.SetValue(0f);   // FireWall.fx Emission(밝은 결만 0.16)은 쓰지 않음 — 덧그리기는 블렌드로
        _effect.Parameters["Reveal"]?.SetValue(1f);
        batch.Begin(SpriteSortMode.Immediate, emission ? Glow : BlendState.AlphaBlend, SamplerState.LinearClamp, depth, null, _effect);
    }

    private void DrawFrame(SpriteBatch batch, Texture2D tex, Sheet sheet, int frame, int next, float blend, Vector2 foot, float side, Color color, DepthStencilState? depth)
    {
        _effect.Parameters["FrameRect"]?.SetValue(Rect(tex, frame));
        _effect.Parameters["NextFrameRect"]?.SetValue(Rect(tex, next));
        _effect.Parameters["FrameOffset"]?.SetValue((sheet.Origins[frame] - sheet.Origin).ToXna());
        _effect.Parameters["NextFrameOffset"]?.SetValue((sheet.Origins[next] - sheet.Origin).ToXna());
        _effect.Parameters["FrameBlend"]?.SetValue(blend);
        batch.Draw(tex, foot.ToXna(), null, color, 0f,
            new XnaVector2(tex.Width * sheet.Origin.X, tex.Height * sheet.Origin.Y),
            new XnaVector2(side / tex.Width, side / tex.Height), SpriteEffects.None,
            depth is null ? 0f : Math.Clamp(foot.Y / 4096f, 1e-5f, 1f));
    }

    private static Microsoft.Xna.Framework.Vector4 Rect(Texture2D tex, int frame) => new(
        frame % 4 / 4f + 0.5f / tex.Width, frame / 4 / 4f + 0.5f / tex.Height,
        0.25f - 1f / tex.Width, 0.25f - 1f / tex.Height);

    public void Dispose() => _effect.Dispose();
}
