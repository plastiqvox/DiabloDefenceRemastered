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
/// <para>3D 조각(2026-12-01 사용자 "얼음을 3D 로 만들어 떨어뜨리면" — 3D 방이 기본): 3D 방이면 떨어지는 조각을 원화 대신 코드로 지은 얼음 결정(<see cref="IceShardMesh"/>)으로 그린다.
/// 같은 시간표(줄·회차·착지 시각 — 김·빛과 맞음)에서 결정이 떨어지는 길을 따라 돌며 내려오고, 착지하면 파편 여럿으로 튀어 구르다 사라지고 바닥에 짧은 그루터기가 남는다.
/// 방 깊이로 벽·기둥 뒤는 가린다. 3D 방이 없거나 셰이더를 못 읽으면 원화 조각.</para>
/// <para>바닥 서리(2026-12-02 사용자 "떨어졌을 때 지면이 파랗게 되는 게 이질적"): 3D 결정일 때는 바닥 눈보라 원화(푸른 줄무늬 — 벽 위에도 번졌다)를 그리지 않고,
/// 착지 자리마다 하얀 서리가 가시처럼 퍼졌다 녹아 줄어든다(<see cref="FrostLife"/> — 그 사이 물웅덩이가 이어받음). 착지 빛도 짧은 청백 번쩍임만.</para>
/// <para>2026-12-24: 결정·파편은 다른 얼음 주문과 같은 재질이고, 폭풍은 비스듬히 스치는 가는 눈줄기로 보인다.</para>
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
    /// <summary>
    /// 3D 결정 빛(2026-12-01 사용자 "아이스볼트처럼 은은한 푸른 광원"): 아이스볼트 탄 빛(색 (130,180,255)·반경 70·높이 30)처럼 결정을 따라가는 빛.
    /// 결정 바로 아래 바닥 자리에 놓여 떨어지는 동안 푸른 빛 웅덩이가 착지점으로 다가오며 짙어지고(<see cref="FallGlowFrom"/> → <see cref="FallGlowTo"/>), 착지 순간 조금 밝았다 사그라든다.
    /// 여럿이 겹치므로 아이스볼트(0.5)보다 약하게.
    /// </summary>
    public static readonly Rgb CrystalLight = new(70, 145, 190);   // 짙은 파랑(60,115,255)은 젖은 돌에 파란 기둥으로 비쳐 얼음 재질과 같은 청록으로(2026-12-24)
    public const float CrystalLightRadius = 70f, FallGlowFrom = 0.08f, FallGlowTo = 0.22f, CrystalLightImpact = 0.28f, CrystalLightHeight = 30f;
    /// <summary>김(2026-12-01 "오브·아이스볼트처럼 김이 나는 연출"): 떨어지는 동안 틱마다 한 덩이 꼬리, 부서질 때 둘레로 덩이 여럿(<see cref="FrostMist"/>).</summary>
    public const int ImpactPuffs = 5;
    /// <summary>조각 원화의 착지 프레임(1부터 — json impact_frame)과 떨어지기 시작하는 자리(칸 비율, 착지점 기준 — 원화 경로 (.42,.05)→(.50,.82)).</summary>
    public const int ImpactFrame = 5;
    private static readonly Vector2 FallFrom = new(-0.08f, -0.77f);
    /// <summary>
    /// 3D 결정 낙하(2026-12-01 사용자 "좀 더 위에서 떨어지게"): 높이 = 원화 길의 이 배(≈ 한 변 128 이면 215px), 착지 전 이만큼(초) 먼저 떨어지기 시작.
    /// 착지 시각은 원화와 같고(빛·깨짐 김·소리 맞음) 앞당긴 만큼 착지 뒤(파편) 시간이 준다. 꼬리 김도 같은 길·시각.
    /// </summary>
    public const float FallHeight3D = 2.2f, FallLead3D = 0.1f;
    /// <summary>이번 프레임 조각을 3D 결정으로 그렸는지(김·빛 시간표를 맞춤).</summary>
    private bool _drop3D;
    private int _mistTick = -1;
    /// <summary>
    /// 착지(2026-12-01 사용자 "알갱이 떨어질 때마다 둥둥 소리", "녹고 나면 물웅덩이"): 이번 <see cref="EmitMist"/> 에서 바닥에 닿은 조각 자리 — 씬이 그 자리에서 얼음 충돌음을 튼다.
    /// 조각이 녹을 무렵(<see cref="PuddleDelay"/>) <see cref="Puddles"/> 에 물웅덩이(반경 <see cref="PuddleRadius"/> × 조각 크기)를 넣는다.
    /// </summary>
    private readonly List<Vector2> _impacts = new(16);
    public IReadOnlyList<Vector2> NewImpacts => _impacts;
    public MeltPuddles? Puddles { get; set; }
    public const float PuddleDelay = 0.2f, PuddleRadius = 17f;
    /// <summary>바닥 서리: 수명(초)·반경(월드 px × 조각 크기). 3D 결정일 때만.</summary>
    public const float FrostLife = 2.6f, FrostRadius = 30f;
    private readonly List<(Vector2 Pos, float Born, float Radius, float Seed)> _frosts = new(64);
    private float _frostNow;
    /// <summary>착지 빛(3D): 짧은 청백 번쩍임(초) — 처음엔 조각이 남는 동안(≈0.6초) 짙은 파랑 빛이 바닥에 머물러 바닥이 파랗게 물들었다.</summary>
    public static readonly Rgb ImpactLight = new(170, 205, 255);
    public const float ImpactFlash = 0.14f;

    private sealed record Sheet(int Frames, float FrameTime, Vector2 Origin, Vector2[] Origins, bool Loop);
    private readonly Effect _effect;
    private readonly IceShardMesh? _mesh;
    private readonly Sheet _shard, _ground;
    private Texture2D? _shardTex, _groundTex;
    private readonly List<Storm> _storms = new(8);
    private readonly record struct Storm(Vector2 Pos, float Radius, float Age, float TimeLeft, float Alpha, uint Seed);

    private BlizzardArt(Effect effect, IceShardMesh? mesh, Sheet shard, Sheet ground) => (_effect, _mesh, _shard, _ground) = (effect, mesh, shard, ground);

    public bool Ready => _shardTex is not null && _groundTex is not null;
    public bool HasStorms => _storms.Count > 0;

    public static BlizzardArt? TryLoad(GraphicsDevice device, IAppLog log, SceneCopy copy)
    {
        try
        {
            var shard = Read(ShardAnimation);
            var ground = Read(GroundAnimation);
            var effect = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "FireWall.mgfxo")));
            log.Info($"BLIZZARD shader=on shard_frames={shard.Frames} ground_frames={ground.Frames}");
            return new BlizzardArt(effect, IceShardMesh.TryLoad(device, log, copy), shard, ground);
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
    public void DrawGround(SpriteBatch batch, Matrix world, Int2 size, DepthStencilState? depth, IsoMath? iso = null)
    {
        if (_groundTex is not { } tex || _storms.Count == 0) return;
        if (_mesh is not null && iso is not null) return;   // 3D 결정이면 바닥은 서리(DrawShards)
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

    /// <summary>
    /// 떨어지는 얼음 조각(빛 곱한 뒤, 7층) — 냉기 색 칠 + 밝은 결 푸른 발광. <paramref name="iso"/>(3D 방일 때)가 있으면 3D 결정, <paramref name="depth"/> = 방 깊이 읽기.
    /// 3D 결정이면 <paramref name="scene"/>(지금 그리는 대상)을 떠 결정이 굴절해 비치고, 그 앞에 바닥 서리(<paramref name="pixel"/>·바닥 y 버퍼 <paramref name="ground"/>)를 그린다.
    /// <paramref name="now"/> = 스테이지 초(보간 포함).
    /// </summary>
    public void DrawShards(SpriteBatch batch, Matrix world, Int2 size, IsoMath? iso = null, DepthStencilState? depth = null,
                           RenderTarget2D? scene = null, Texture2D? pixel = null, Texture2D? ground = null, Vector2 camera = default, Vector2 viewSize = default, float now = 0f)
    {
        _drop3D = _mesh is not null && iso is not null;
        if (_mesh is not null && iso is { } projection)
        {
            if (now < _frostNow - 0.5f) _frosts.Clear();   // 방 이동·새 판
            _frostNow = now;
            _frosts.RemoveAll(f => now - f.Born > FrostLife);
            var drawShards = _shardTex is not null && _storms.Count > 0;
            if (!drawShards && _frosts.Count == 0) return;
            var copied = scene is not null;
            if (copied) _mesh.CopyScene(batch, scene!);
            if (copied && pixel is not null && _frosts.Count > 0)
            {
                _mesh.BeginFrost(batch, world, size, ground, camera, viewSize, now);
                foreach (var f in _frosts)
                {
                    var age = now - f.Born;
                    if (age > 0f) _mesh.Frost(batch, pixel, f.Pos, f.Radius, age / FrostLife, 1f, f.Seed);
                }
                IceShardMesh.EndFrost(batch);
            }
            if (drawShards)
                DrawShards3D(batch.GraphicsDevice, _mesh, world * Matrix.CreateOrthographicOffCenter(0, size.X, size.Y, 0, 0, -1), projection, depth, ground, camera, viewSize, copied);
            return;
        }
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
        _impacts.Clear();
        if (stageTick < _mistTick) _mistTick = -1;
        if (stageTick == _mistTick || _storms.Count == 0) { _mistTick = stageTick; return; }
        var dt = (_mistTick < 0 ? 1 : Math.Min(4, stageTick - _mistTick)) * World.Dt;
        _mistTick = stageTick;
        var now = stageTick * World.Dt;
        var lead = _drop3D ? FallLead3D : 0f;
        var high = _drop3D ? FallHeight3D : 1f;
        var impact = (ImpactFrame - 1) * _shard.FrameTime + lead;
        foreach (var s in _storms)
            for (var lane = 0; lane < Lanes(s); lane++)
            {
                if (Shard(s, lane, s.Age + lead) is not { } sh) continue;
                var side = ShardSize * sh.Scale;
                if (sh.T < impact)
                {
                    // 아이스볼트 꼬리 김과 같은 방식(2026-12-01 사용자 "아이스볼트의 김이 떨어지는 궤적에"): 지난 틱 자리 → 지금 자리 사이
                    // 떨어지는 길(원화 경로를 따라 위 → 착지점)에 FrostMist.TrailSpacing 마다 한 덩이, 길 옆으로 흩고 조금 밀려나게
                    var k0 = FallK(Math.Max(0f, sh.T - dt) / impact);
                    var k1 = FallK(sh.T / impact);
                    var len = (k1 - k0) * side * high * FallFrom.Length();
                    var n = Math.Clamp((int)(len / FrostMist.TrailSpacing) + 1, 1, 10);
                    for (var i = 0; i < n; i++)
                    {
                        var key = StableHash.Of(StableHash.Of(s.Seed, (uint)lane), (uint)stageTick, (uint)i);
                        var k = k0 + (k1 - k0) * (i + StableHash.ToUnit(key)) / n;
                        var height = -FallFrom.Y * side * high * (1f - k);
                        var jitter = StableHash.ToSigned(StableHash.Of(key, 1u)) * FrostMist.TrailSize * 0.35f * sh.Scale;
                        var drift = new Vector2(StableHash.ToSigned(StableHash.Of(key, 2u)) * 10f, -6f);
                        mist.Emit(sh.Foot + new Vector2(FallFrom.X * side * high * (1f - k) + jitter, 0f), height, drift, now,
                                  FrostMist.TrailLife * 0.75f * (0.75f + 0.5f * StableHash.ToUnit(StableHash.Of(key, 3u))),
                                  FrostMist.TrailSize * (0.7f + 0.5f * StableHash.ToUnit(StableHash.Of(key, 4u))) * sh.Scale, FrostMist.TrailAlpha * 0.6f, -FallFrom);
                    }
                }
                else if (sh.T - dt < impact)
                {
                    _impacts.Add(sh.Foot);
                    if (_drop3D) _frosts.Add((sh.Foot, now - (sh.T - impact), FrostRadius * sh.Scale, StableHash.ToUnit(StableHash.Of(sh.Key, 7u))));
                    Puddles?.Add(sh.Key | (1UL << 40), sh.Foot, now - (sh.T - impact) + PuddleDelay, PuddleRadius * sh.Scale);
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
        var lead = _drop3D ? FallLead3D : 0f;
        var impact = (ImpactFrame - 1) * _shard.FrameTime + lead;
        var end = 15 * _shard.FrameTime;
        foreach (var s in _storms)
            for (var lane = 0; lane < Lanes(s); lane++)
            {
                if (Shard(s, lane, s.Age + lead) is not { } sh) continue;
                if (_drop3D)
                {
                    float glow;
                    var at = sh.Foot;
                    if (sh.T < impact)
                    {
                        var fall = FallK(sh.T / impact);
                        at += new Vector2(FallFrom.X * ShardSize * sh.Scale * FallHeight3D * (1f - fall), 0f);   // 결정 바로 아래
                        glow = FallGlowFrom + (FallGlowTo - FallGlowFrom) * fall;
                    }
                    else
                    {
                        var flash = 1f - (sh.T - impact) / ImpactFlash;
                        glow = flash > 0f ? CrystalLightImpact * flash * flash : 0f;
                    }
                    if (glow * s.Alpha > 0.02f)
                        frame.ShortLights.Add(new PointLight(at, CrystalLightRadius * sh.Scale, sh.T < impact ? CrystalLight : ImpactLight, glow * s.Alpha, CrystalLightHeight));
                    continue;
                }
                var k = sh.T < impact ? LightFall : LightImpact * (1f - (sh.T - impact) / (end - impact));
                if (k <= 0.02f) continue;
                frame.ShortLights.Add(new PointLight(sh.Foot, LightRadius * sh.Scale, GlowTint, k * s.Alpha, LightHeight));
            }
    }

    /// <summary>결정이 스스로 내는 빛(손에서 쏜 주문은 1). 여럿이 겹치므로 약하게.</summary>
    public const float CrystalGlow = 0.45f;
    /// <summary>큰 조각 길이·굵기(하위 칸, 크기 배율 1 기준 — 길이 1.1 ≈ 서 있을 때 43px), 파편 중력(하위 칸/초²).</summary>
    public const float CrystalLength = 1.1f, CrystalRadius = 0.17f, ShardGravity = 28f;

    private void DrawShards3D(GraphicsDevice device, IceShardMesh mesh, Matrix toClip, IsoMath iso, DepthStencilState? depth, Texture2D? groundY, Vector2 camera, Vector2 viewSize, bool scene)
    {
        mesh.Clear();
        var impact = (ImpactFrame - 1) * _shard.FrameTime + FallLead3D;
        var life = 15 * _shard.FrameTime;
        foreach (var s in _storms)
            for (var lane = 0; lane < Lanes(s); lane++)
            {
                if (Shard(s, lane, s.Age + FallLead3D) is not { } sh) continue;
                var a = Math.Min(1f, s.Alpha * 1.5f);
                var side = ShardSize * sh.Scale;
                var key = sh.Key;
                float R(uint salt) => StableHash.ToUnit(StableHash.Of(key, salt, 77u));
                float S(uint salt) => StableHash.ToSigned(StableHash.Of(key, salt, 78u));
                var ground = IceShardMesh.ToIso(iso, sh.Foot, 0f);
                var length = CrystalLength * (0.86f + 0.69f * R(1)) * sh.Scale;
                var radius = CrystalRadius * (0.8f + 0.48f * R(2)) * sh.Scale;
                if (sh.T < impact)
                {
                    // 떨어짐: 김과 같은 길(착지점 기준 화면 FallFrom·한 변·FallHeight3D 위에서) — 조금씩 빨라지며, 축 둘레로 돌며(면 번쩍임)
                    var k = FallK(sh.T / impact);
                    var dx = FallFrom.X * side * FallHeight3D;
                    var start = ground + new Vector3(dx / 64f, -dx / 64f, -FallFrom.Y * side * FallHeight3D / IceShardMesh.PxPerZ);
                    var tip = Vector3.Lerp(start, ground, k);
                    var axis = Vector3.Normalize(ground - start + new Vector3(S(3), S(4), 0f) * 0.12f * (ground - start).Length());
                    var alpha = a * Math.Clamp(sh.T / 0.03f, 0f, 1f);
                    mesh.AddCrystal(tip, axis, length, radius, 6, key, R(5) * MathF.Tau + sh.T * 9f, alpha, prism: true);
                    // 큰 결정에서 떨어진 얇은 조각들이 같은 바람을 타고 내려온다.
                    var wing = Vector3.Normalize(Vector3.Cross(axis, Vector3.UnitY));
                    for (uint j = 0; j < 2; j++)
                    {
                        var drift = wing * (j == 0 ? -1f : 1f) * (0.17f + R(104 + j) * 0.28f);
                        var at = tip + drift - axis * (length * (0.3f + R(106 + j) * 0.65f));
                        mesh.AddCrystal(at, axis, length * (0.22f + R(108 + j) * 0.31f), radius * 0.33f, 5,
                                        StableHash.Of(key, j), sh.T * 14f, alpha * (1f - k * k), prism: false);
                    }
                    continue;
                }
                var tau = sh.T - impact;
                var rest = life - impact;
                // 그루터기: 꽂힌 자리에 짧은 결정 2~3개가 비스듬히 남았다 사그라듦(밑동은 바닥 아래 — 방 깊이가 가림)
                var stubs = 2 + (int)(R(6) * 2f);
                var stubAlpha = a * MathF.Pow(Math.Clamp(1f - tau / (rest * 0.8f), 0f, 1f), 1.5f);
                for (var i = 0; i < stubs; i++)
                {
                    var ang = (i + 0.5f * S(10 + (uint)i)) / stubs * MathF.Tau + R(7) * MathF.Tau;
                    var lean = 0.35f + 0.35f * R(20 + (uint)i);
                    var axis = Vector3.Normalize(new Vector3(MathF.Cos(ang) * lean, MathF.Sin(ang) * lean, 1f));
                    var len = length * (0.23f + 0.26f * R(30 + (uint)i)) * (1f - 0.4f * Smooth(0f, rest, tau));
                    var baseAt = ground + new Vector3(MathF.Cos(ang), MathF.Sin(ang), 0f) * (radius * 0.6f) - axis * (len * 0.25f);
                    mesh.AddCrystal(baseAt + axis * len, axis, len, radius * 0.7f, 5, StableHash.Of(key, (uint)i, 40u), R(50 + (uint)i) * MathF.Tau, stubAlpha, prism: true);
                }
                // 파편: 둘레로 튀어 올랐다 떨어져 한 번 튀고 미끄러지며 사라짐(구르며 돌아 번쩍임)
                var pieces = 4 + (int)(R(8) * 3f);
                var pieceAlpha = a * (1f - Smooth(rest * 0.5f, rest, tau));
                for (var i = 0; i < pieces; i++)
                {
                    var pk = StableHash.Of(key, (uint)i, 60u);
                    float P(uint salt) => StableHash.ToUnit(StableHash.Of(pk, salt));
                    var ang = (i + 0.7f * P(1)) / pieces * MathF.Tau;
                    var hs = 1.6f + 1.8f * P(2);
                    var v0 = 2.0f + 2.6f * P(3);
                    var t1 = 2f * v0 / ShardGravity;
                    float z;
                    if (tau < t1) z = v0 * tau - 0.5f * ShardGravity * tau * tau;
                    else
                    {
                        var t2 = tau - t1;
                        var v1 = 0.28f * v0;
                        z = MathF.Max(0f, v1 * t2 - 0.5f * ShardGravity * t2 * t2);
                    }
                    var dist = hs / 3f * (1f - MathF.Exp(-3f * tau)) + radius;
                    var center = ground + new Vector3(MathF.Cos(ang) * dist, MathF.Sin(ang) * dist, z * sh.Scale + 0.04f);
                    var spinA = Vector3.Normalize(new Vector3(P(4) - 0.5f, P(5) - 0.5f, P(6) - 0.5f) + new Vector3(0f, 0f, 0.01f));
                    var spinB = Vector3.Normalize(Vector3.Cross(spinA, MathF.Abs(spinA.Z) < 0.9f ? Vector3.UnitZ : Vector3.UnitX));
                    var theta = P(7) * MathF.Tau + (8f + 12f * P(8)) * tau * MathF.Exp(-2f * tau);
                    var axis = spinA * MathF.Cos(theta) + spinB * MathF.Sin(theta);
                    var len = length * (i % 4 == 0 ? 0.24f + 0.14f * P(9) : 0.08f + 0.16f * P(9) * P(9));
                    mesh.AddChip(center, axis, len, len * (0.24f + 0.14f * P(10)), pk, theta, pieceAlpha);
                }
            }
        // 바람을 타고 비스듬히 스치는 눈줄기. 큰 결정을 먼저 채워서 폭풍이 겹칠 때는 여기부터 생략한다.
        foreach (var storm in _storms)
        {
            for (uint i = 0; i < 170; i++)
            {
                var seed = StableHash.Of(storm.Seed, i, 175u);
                float R(uint salt) => StableHash.ToUnit(StableHash.Of(seed, salt));
                var t = (Math.Max(0f, storm.Age) * (1.1f + 1.0f * R(1)) + R(2)) % 1f;
                var angle = R(3) * MathF.Tau + t * 0.5f;
                var foot = storm.Pos + new Vector2(MathF.Cos(angle), MathF.Sin(angle) * 0.5f) * (storm.Radius * MathF.Sqrt(R(4)));
                // 떨어지는 결정과 같은 쪽으로 분다. 셋에 하나는 구르는 눈송이
                var axis = Vector3.Normalize(new Vector3(0.24f + 0.10f * R(7), -0.30f, -1f));
                var tip = IceShardMesh.ToIso(iso, foot, 4f) - axis * (3.4f * (1f - t));
                var alpha = storm.Alpha * MathF.Sin(t * MathF.PI);
                if (i % 3 == 0) mesh.AddChip(tip, axis, 0.05f + 0.06f * R(5), 0.024f, seed, angle + 9f * t, alpha);
                else mesh.AddCrystal(tip, axis, 0.25f + 0.60f * R(5) * R(5), 0.009f + 0.008f * R(6), 3, seed, angle, 0.7f * alpha, prism: false);
            }
        }
        mesh.Draw(device, toClip, iso, depth, CrystalGlow, groundY, camera, viewSize, scene, _frostNow);
    }

    /// <summary>낙하 진행(0..1 시간 → 길 비율) — 3D 는 조금씩 빨라짐(원화는 원화 자체 움직임이라 김도 고르게).</summary>
    private float FallK(float t) => _drop3D ? t * (0.6f + 0.4f * t) : t;

    private static float Smooth(float a, float b, float x)
    {
        var t = Math.Clamp((x - a) / (b - a), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    private static int Lanes(Storm s) => Math.Max(3, (int)MathF.Round(s.Radius / 100f * LanesPer100));

    private readonly record struct ShardAt(Vector2 Foot, float Scale, float T, uint Key);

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
                return new ShardAt(foot, scale, t, key);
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

    public void Dispose()
    {
        _effect.Dispose();
        _mesh?.Dispose();
    }
}
