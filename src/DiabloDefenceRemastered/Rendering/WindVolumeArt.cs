using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 셰이더 회오리(2026-12-04 사용자 "바람 마법 그래픽 제대로 구현하자" — 입체 불 <see cref="VolumeFireArt"/> 과 같은 판·가림 방식).
/// 점을 이은 바람 띠(<see cref="WhirlwindArt"/> 덩이) 대신 <c>Whirlwind.fx</c> 가 회오리마다 판 하나에 그린다.
/// 2026-12-06 네 번째 판(사용자 참고 그림 — 회색 연기 회오리): 뾰족한 밑동에서 위로 넓어지는 원뿔을 따라 굵은 연기 고리 띠들이 오르며 커지고(위 가장자리 밝고 아래 어두운 층 음영, 잡음 무늬가 돌아 회전이 보임),
/// 반투명 회색 연기 원뿔이 사이를 채우고, 꼭대기엔 짙은 구름, 발밑엔 흙먼지 구름. 방 빛을 받는 회색(스스로 빛나지 않음). 고리 오름·기울기·무늬가 시간마다 달라 되풀이가 없다.
/// 지난 판(먼지 부피 → 흙기둥 + 연기 덩이 → 파란 빛 줄기 고리)은 회백 삼각형·연기 기둥·형광으로 읽혀 걷어냈다.
/// <list type="bullet">
/// <item>깔때기(<see cref="AddFunnel"/>): 트위스터·토네이도·허리케인 투사체, 사이클론 아머(몸을 두른 낮은 고리 통 — 뒤쪽을 옅게 해 주인공이 보임), 돌개바람(빠르게 솟았다 꺼짐), 볼텍스 가운데.</item>
/// <item>바닥 소용돌이(<see cref="AddFloor"/>): 돌개바람 터짐(볼텍스 장판은 2026-12-06 뺐다) — 로그 나선 팔 셋이 돌며 가운데로 빨려 듦(같은 빛 바람 색).</item>
/// <item>잔해(깔때기의 <see cref="Funnel.Debris"/>, 2026-12-05): 돌 조각·흙덩이·마른 잎이 깔때기 바깥을 돌며 빨려 올라 꼭대기에서 튕겨 나감(<see cref="TryDebris"/> — 잔해만 빛 지도를 곱함).</item>
/// </list>
/// 방 깊이·바닥 y 버퍼로 벽·앞에 선 유닛 뒤는 가린다.
/// 모양·크기·나이는 그리기 전용(판정은 판 그대로). 셰이더를 못 읽으면 null — 점 띠 그림(<see cref="WhirlwindArt"/>) 그대로.
/// </summary>
public sealed class WindVolumeArt : IDisposable
{
    /// <summary>
    /// 깔때기 하나(월드 px): 발·높이·아래·위 반지름, 꼭대기 쏠림, 도는 빠르기(rad/s), 씨앗 0..1, 세기 0..1, 솟음 0..1, 뒤쪽 옅게 0..1, 발밑 고리 반폭(0 = 없음), 휘말린 잔해 조각 수, 세기 배율, 꼭대기 기울기(높이 배 — 부호 = 쪽, 허리는 반대로 휨 — <see cref="AxisX"/>), 먹구름 회오리(토네이도 — 짙은 몸·꼭대기 덮개 없음·번개 <see cref="BuildStorm"/>), 옅은 바람결 0..1(밝고 투명 — 트위스터), 둘레를 원통으로 도는 돌·쓰레기의 반지름·높이·수(0 = 없음 — <see cref="TryOrbit"/>), 빈 원통 0..1(속이 비치는 유리 통 — 몸통 연기 대신 가장자리 벽만, 허리케인 둘레 막), 뜬 먹구름(깔때기 없이 높이에 떠 도는 구름만 — 볼텍스, 벼락은 구름 → 바닥), 빗줄기 수(<see cref="TryRain"/>), 저절로 치는 벼락(거짓 = 구름만 — 썬더 스톰은 실제 번개 자리를 그림 쪽 Strike 가 구름에서 내리꽂음, 2026-12-07).
    /// </summary>
    public readonly record struct Funnel(Vector2 Foot, float Height, float Bottom, float Top, float Sway, float Spin, float Seed, float Alpha,
                                         float Rise = 1f, float BackFade = 0f, float Skirt = 0f, int Debris = 0, float Density = 1f, float Lean = 0f, bool Storm = false, float Pale = 0f,
                                         float Orbit = 0f, float OrbitHeight = 0f, int OrbitDebris = 0, float Hollow = 0f,
                                         bool Cloud = false, int Rain = 0, bool Bolts = true);

    private readonly record struct Floor(Vector2 Center, float Radius, float Spin, float Seed, float Alpha);

    /// <summary>깔때기 판 가로 여유(반지름 배 — 고리 반지름 흔들림 1.08 배 + 빛 번짐)·위 여유(높이 배).</summary>
    private const float SideMargin = 1.5f, TopMargin = 1.05f;

    private readonly Effect _effect;
    private readonly Texture3D _noise;
    private readonly List<Funnel> _funnels = new(32);
    /// <summary>먹구름 벼락: 지난·이번 프레임에 번쩍인 벼락 씨앗, 이번 프레임에 새로 친 벼락 자리(2026-12-06 사용자 "토네이도 번개 칠 때도 천둥소리" — 그림 쪽 시간표라 그린 뒤 PlayScene 이 튼다).</summary>
    private HashSet<uint> _prevBolts = new(), _liveBolts = new();
    private readonly List<Vector2> _strikes = new(8);

    /// <summary>이번 프레임에 새로 친 먹구름 벼락(토네이도·볼텍스)의 바닥 자리 — 천둥 소리(<see cref="BuildStorm"/> 가 채우고 <see cref="Begin"/> 이 비움).</summary>
    public IReadOnlyList<Vector2> NewStrikes => _strikes;
    private readonly List<Floor> _floors = new(8);
    private RenderTarget2D? _sceneCopy;   // 볼텍스 장판의 빈 공간 판정용 화면 사본

    private WindVolumeArt(Effect effect, Texture3D noise)
    {
        _effect = effect;
        _noise = noise;
    }

    public static WindVolumeArt? TryLoad(GraphicsDevice device, IAppLog log)
    {
        try
        {
            var effect = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "Whirlwind.mgfxo")));
            log.Info("WINDVOLUME shader=on");
            return new WindVolumeArt(effect, VolumeFireArt.NoiseTexture(device));
        }
        catch (Exception e)
        {
            log.Info($"WINDVOLUME shader=off reason=\"{e.GetType().Name}: {e.Message}\"");
            return null;
        }
    }

    public void Begin()
    {
        _funnels.Clear();
        _strikes.Clear();
        _floors.Clear();
    }

    public void AddFunnel(in Funnel f)
    {
        if (f.Alpha > 0.01f && f.Height > 1f) _funnels.Add(f);
    }

    /// <summary>바닥 소용돌이(가운데·판정 반경·도는 빠르기·씨앗·세기).</summary>
    public void AddFloor(Vector2 center, float radius, float spin, float seed, float alpha)
    {
        if (alpha > 0.01f && radius > 1f) _floors.Add(new Floor(center, radius, spin, seed, alpha));
    }

    /// <summary>
    /// 모은 것을 그린다(빛 곱한 뒤 — 표시 색 구간 안). 바닥 소용돌이 먼저, 깔때기는 발 y 순(뒤 → 앞).
    /// <paramref name="iso"/>·<paramref name="depth"/> = 3D 방 깊이(없으면 안 가림), <paramref name="ground"/> = 바닥 y 버퍼, <paramref name="light"/> = 빛 지도, <paramref name="scene"/> = 지금 그리는 대상(볼텍스 장판이 있으면 사본을 떠 방 밖 빈 공간을 가림 — 없으면 안 가림).
    /// </summary>
    public void Draw(SpriteBatch batch, Texture2D pixel, Matrix world, Int2 size, DepthStencilState? depth, IsoMath? iso,
                     Texture2D? ground, Texture2D? light, Vector2 camera, Vector2 viewSize, float time, RenderTarget2D? scene = null)
    {
        if (_funnels.Count == 0 && _floors.Count == 0) return;
        var p = _effect.Parameters;
        p["MatrixTransform"]?.SetValue(world * Matrix.CreateOrthographicOffCenter(0, size.X, size.Y, 0, 0, -1));
        p["Time"]?.SetValue(time);
        p["Depth3D"]?.SetValue(iso is null ? 0f : 1f);
        p["IsoN"]?.SetValue((float)(iso?.N ?? 1));
        p["IsoH16"]?.SetValue((iso?.H ?? 0) + 16f);
        p["Camera"]?.SetValue(camera.ToXna());
        p["ViewSize"]?.SetValue(viewSize.ToXna());
        p["Occlude"]?.SetValue(ground is null ? 0f : 1f);
        if (ground is not null) p["GroundTexture"]?.SetValue(ground);
        p["Lit"]?.SetValue(light is null ? 0f : 1f);
        if (light is not null) p["LightTexture"]?.SetValue(light);
        p["NoiseVolume"]?.SetValue(_noise);

        p["HasScene"]?.SetValue(0f);
        if (_floors.Count > 0 && scene is not null) CopyScene(batch.GraphicsDevice, batch, scene, p);
        if (_floors.Count > 0)
        {
            _effect.CurrentTechnique = _effect.Techniques["Vortex"];
            batch.Begin(SpriteSortMode.Immediate, BlendState.AlphaBlend, SamplerState.LinearClamp, depth, RasterizerState.CullNone, _effect);
            foreach (var f in _floors)
            {
                p["FootY"]?.SetValue(f.Center.Y + f.Radius * 0.5f);
                p["Spin"]?.SetValue(f.Spin);
                var w = f.Radius * 2f;
                var h = f.Radius;
                batch.Draw(pixel, new XnaVector2(f.Center.X - f.Radius, f.Center.Y - f.Radius * 0.5f), null, Tint(f.Seed, f.Alpha), 0f, XnaVector2.Zero,
                    new XnaVector2(w / pixel.Width, h / pixel.Height), SpriteEffects.None, Layer(depth, f.Center.Y));
            }
            batch.End();
        }

        if (_funnels.Count == 0) return;
        _funnels.Sort(static (a, b) => a.Foot.Y.CompareTo(b.Foot.Y));
        _effect.CurrentTechnique = _effect.Techniques["Funnel"];
        batch.Begin(SpriteSortMode.Immediate, BlendState.AlphaBlend, SamplerState.LinearClamp, depth, RasterizerState.CullNone, _effect);
        foreach (var f in _funnels)
        {
            var half = MathF.Max(MathF.Max(f.Top, f.Bottom) * SideMargin + MathF.Abs(f.Sway) + MathF.Abs(f.Lean) * f.Height * 2f, MathF.Max(f.Skirt * 1.15f, f.Cloud ? (f.Top * 1.15f + 6f) * 1.4f : 0f)) + 2f;   // 축 어긋남 최대 ≈ Lean × 높이 × (기울기 1 + 흔들림 0.6 + 물결 0.35)
            var top = f.Cloud ? f.Foot.Y - f.Height - (f.Top * 0.35f + 6f) * 1.4f - 4f   // 뜬 먹구름 덩이 위 끝(셰이더 Cloud — 세로 반지름 × 해짐 1.4)
                : f.Foot.Y - f.Height * TopMargin - f.Top * (0.4f + 0.2f * f.Hollow) - 4f;   // 꼭대기 고리의 위 반(세로 0.3, 빈 원통 테는 0.5)·구름 덩이까지
            var bottom = f.Foot.Y + MathF.Max(f.Skirt * 0.6f, f.Bottom * 0.55f * f.Hollow) + 3f;   // 발밑 먼지 · 빈 원통 바닥 테의 앞 반
            var w = half * 2f;
            var h = bottom - top;
            p["FootY"]?.SetValue(f.Foot.Y);
            p["QuadSize"]?.SetValue(new XnaVector2(w, h));
            p["FootT"]?.SetValue((f.Foot.Y - top) / h);
            p["Height"]?.SetValue(f.Height);
            p["RBottom"]?.SetValue(f.Bottom);
            p["RTop"]?.SetValue(f.Top);
            p["Sway"]?.SetValue(f.Sway);
            p["Lean"]?.SetValue(f.Lean);
            p["Spin"]?.SetValue(f.Spin);
            p["BackFade"]?.SetValue(f.BackFade);
            p["Rise"]?.SetValue(Math.Clamp(f.Rise, 0.02f, 1f));
            p["Skirt"]?.SetValue(f.Skirt);
            p["Density"]?.SetValue(f.Density);
            p["Storm"]?.SetValue(f.Storm ? 1f : 0f);
            p["Pale"]?.SetValue(f.Pale);
            p["Hollow"]?.SetValue(f.Hollow);
            p["Cloud"]?.SetValue(f.Cloud ? 1f : 0f);
            p["Flash"]?.SetValue(f.Storm && f.Bolts ? StormFlash(f, time, out _) : 0f);
            batch.Draw(pixel, new XnaVector2(f.Foot.X - half, top), null, Tint(f.Seed, f.Alpha), 0f, XnaVector2.Zero,
                new XnaVector2(w / pixel.Width, h / pixel.Height), SpriteEffects.None, Layer(depth, f.Foot.Y));
        }
        batch.End();

        // 잔해: 깔때기를 다 그린 뒤 한 번에(매개변수 없이 꼭짓점 색만 — 모아 그림). 뒤쪽 조각은 먼지 너머라 옅게
        if (!_funnels.Exists(static f => f.Debris + f.OrbitDebris + f.Rain > 0)) return;
        _effect.CurrentTechnique = _effect.Techniques["Debris"];
        batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, depth, RasterizerState.CullNone, _effect);
        var origin = new XnaVector2(pixel.Width * 0.5f, pixel.Height * 0.5f);
        foreach (var f in _funnels)
        {
            for (var j = 0; j < f.Debris + f.OrbitDebris + f.Rain * 2; j++)
            {
                var ok = j < f.Debris ? TryDebris(f, j, time, out var piece)
                    : j < f.Debris + f.OrbitDebris ? TryOrbit(f, j - f.Debris, time, out piece)
                    : TryRain(f, j - f.Debris - f.OrbitDebris, time, out piece);
                if (!ok) continue;
                var foot = Math.Clamp(piece.GroundY - piece.Pos.Y, 0f, 255f);
                var color = new Color((byte)(piece.Shade * 255f), (byte)foot, piece.Rain ? (byte)128 : piece.Leaf ? (byte)255 : (byte)0, (byte)(piece.Alpha * 255f));
                batch.Draw(pixel, piece.Pos.ToXna(), null, color, piece.Turn, origin,
                    new XnaVector2(piece.Size.X / pixel.Width, piece.Size.Y / pixel.Height), SpriteEffects.None, Layer(depth, piece.GroundY));
            }
        }
        batch.End();
    }

    /// <summary>높이 비율 <paramref name="t"/> 의 깔때기 반지름 — 셰이더 FunnelPS 와 같은 식(뾰족한 밑동에서 위로 넓어지는 원뿔).</summary>
    private static float Profile(in Funnel f, float t) => f.Bottom + (f.Top - f.Bottom) * MathF.Pow(t, 1.15f);

    /// <summary>깔때기 축의 가로 자리(발 = 0, 높이 비율 <paramref name="t"/>) — 셰이더 <c>AxisX</c> 와 같은 식(씨앗은 꼭짓점 색 r 처럼 바이트로 깎아 맞춤).</summary>
    private static float AxisX(in Funnel f, float t, float time)
    {
        var seed = (byte)(Math.Clamp(f.Seed, 0f, 1f) * 255f) / 255f * 37f;
        var l = f.Lean * f.Height;
        var lean = l * (0.6f + 0.4f * MathF.Sin(time * 1.3f + seed));
        var swing = l * 0.6f * MathF.Sin(time * 1.9f + seed * 1.7f);
        var wave = l * 0.35f * MathF.Sin(t * 5.5f - time * 4f + seed) * t;
        return f.Sway * t * t + (lean + swing) * MathF.Pow(MathF.Max(t, 0.0001f), 1.6f) + wave;
    }

    // ── 먹구름 회오리 번개(2026-12-06 사용자 "토네이도는 먹구름 회오리에 번개를 넣자 — 색은 보라 벼락 말고 지금 번개 계통 마법 벼락") ──
    /// <summary>번개가 번쩍이는 칸(초) — 칸마다 씨앗으로 번쩍일지·언제일지 정한다.</summary>
    private const float StormSlot = 0.32f, StormBolt = 0.14f;

    /// <summary>
    /// 지금 번쩍임 세기 0..1(0 = 번개 없음). 칸 <see cref="StormSlot"/> 의 65% 에서 <see cref="StormBolt"/> 초 동안 두 번 깜빡인다(깜빡 사이는 옅게).
    /// <paramref name="boltSeed"/> = 이 번개 모양 씨앗(칸마다 다름). 판 시간·씨앗만 써 같은 프레임이면 같다.
    /// </summary>
    private static float StormFlash(in Funnel f, float time, out uint boltSeed)
    {
        var slot = MathF.Floor(time / StormSlot);
        var h = StableHash.Of((uint)(f.Seed * 16777215f), (uint)(long)slot, 0x57u);
        boltSeed = h;
        if (StableHash.ToUnit(h) > 0.65f) return 0f;
        var age = time - slot * StormSlot - StableHash.ToUnit(StableHash.Of(h, 1u)) * (StormSlot - StormBolt);
        if (age < 0f || age > StormBolt) return 0f;
        var flicker = age < 0.04f || (age > 0.07f && age < 0.11f) ? 1f : 0.35f;
        return (1f - age / StormBolt * 0.6f) * flicker * Math.Clamp(f.Alpha * 1.5f, 0f, 1f) * Math.Clamp(f.Rise, 0f, 1f);
    }

    /// <summary>
    /// 먹구름 회오리(<see cref="Funnel.Storm"/>)의 번개를 번개 계통 마법과 같은 리본·재질·색(넓은 푸른 후광 + 흰 심 + 흰 줄기 + 옅은 푸른 잔가지 — <see cref="LightningBoltArt"/>)으로 쌓는다.
    /// 꼭대기에서 몸통 아래로 내려오는 지그재그 줄기 하나(<see cref="Zigzag"/>) + 꺾이며 뻗는 잔가지 둘. 뜬 먹구름(<see cref="Funnel.Cloud"/> — 볼텍스)은 구름에서 원통 안 바닥으로 내리친다(<see cref="CloudBolt"/>). 깔때기 축(<see cref="AxisX"/>)을 따라 휘어 몸 안에 머문다. 초당 26번 잘게 떤다(번개 마법과 같은 빠르기).
    /// 2026-12-06 사용자 "벼락이 너무 일직선인데": 처음엔 점 10개를 고르게 내리며 좌우로만 조금 흔들어 곧은 세로 줄로 보였다.
    /// 같은 날 한때 번개를 빼고(사용자 "토네이도는 안에 번개는 없애도 됨") 트위스터에 같은 꺾임의 옅은 바람줄을 얹었다가, 사용자 "토네이도 벼락 제거한 건 다시 롤백 / 트위스터는 번개 제거" 로 되돌렸다.
    /// 연기에 묻히지 않게 회오리를 그린 뒤 그린다(WorldRenderer 가 따로 그리기).
    /// </summary>
    public void BuildStorm(LightningCastRibbon ribbon, Texture2D texture, float time)
    {
        const int n = 16, bn = 6;
        Span<Vector2> points = stackalloc Vector2[n + 1];
        Span<float> widths = stackalloc float[n];
        Span<float> ts = stackalloc float[n + 1];
        Span<Vector2> branch = stackalloc Vector2[bn + 1];
        Span<float> branchWidths = stackalloc float[bn];
        var jitterPhase = (uint)Math.Max(0f, MathF.Floor(time * 26f));
        (_prevBolts, _liveBolts) = (_liveBolts, _prevBolts);
        _liveBolts.Clear();
        foreach (var f in _funnels)
        {
            if (!f.Storm || !f.Bolts) continue;
            var flash = StormFlash(f, time, out var seed);
            if (flash <= 0.01f) continue;
            float U(uint k) => StableHash.ToUnit(StableHash.Of(seed, k));
            var t0 = 0.93f - 0.06f * U(2);
            var t1 = 0.18f + 0.15f * U(3);
            var groundY = f.Foot.Y;
            if (f.Cloud) CloudBolt(f, seed, StableHash.Of(seed, jitterPhase), points, ts, out groundY);   // 뜬 먹구름 → 원통 안 바닥
            else Zigzag(f, seed, StableHash.Of(seed, jitterPhase), time, t0, t1, 0.08f, points, ts);
            for (var i = 0; i < n; i++) widths[i] = 1.1f * (0.75f + 0.35f * U(50u + (uint)i));
            var footY = MathF.Max(groundY, 1f);
            if (_liveBolts.Add(seed) && !_prevBolts.Contains(seed)) _strikes.Add(new Vector2(points[n].X, groundY));   // 이번 프레임에 새로 친 벼락 — 천둥 소리 자리
            ribbon.Add(points, widths, texture, flash * 0.32f, seed, footY, tint: new Color(85, 155, 255), widthScale: 2.6f);
            ribbon.Add(points, widths, texture, flash * 0.65f, seed, footY, tint: Color.White, widthScale: 1.15f);
            ribbon.Add(points, widths, texture, flash, seed, footY, tint: Color.White);
            // 잔가지 둘: 줄기 위쪽·가운데 점에서 옆으로 꺾이며 아래로
            for (var b = 0; b < 2; b++)
            {
                var bs = StableHash.Of(seed, 300u + (uint)b);
                float BU(uint k) => StableHash.ToUnit(StableHash.Of(bs, k));
                float BS(uint k) => StableHash.ToSigned(StableHash.Of(bs, k));
                var at = 2 + b * 5 + (int)(BU(1) * 4f);
                var dir = BS(2) < 0f ? -1f : 1f;
                var reach = Profile(f, ts[at]) * (f.Cloud ? 0.3f : 1f) * (0.7f + 0.5f * BU(3));   // 뜬 구름 벼락은 원통 반지름이 커서 잔가지를 짧게
                branch[0] = points[at];
                for (var j = 1; j <= bn; j++)
                {
                    var side = dir * reach / bn * (0.6f + 0.8f * BU(10u + (uint)j));
                    var down = reach * 0.35f / bn * (BS(20u + (uint)j) * 1.6f + 0.6f);
                    branch[j] = branch[j - 1] + new Vector2(side, down);
                    branchWidths[j - 1] = 0.75f - (j - 1) * 0.09f;
                }
                ribbon.Add(branch, branchWidths, texture, flash * (b == 0 ? 0.55f : 0.4f), bs, footY, tint: new Color(185, 220, 255));
            }
        }
    }

    /// <summary>
    /// 깔때기 축을 따라 높이 비율 <paramref name="t0"/> → <paramref name="t1"/> 로 내려가는 지그재그 길(먹구름 번개 줄기).
    /// 높이 간격이 불규칙하고(작은 간격 = 거의 수평으로 꺾이는 마디), 좌우 자리는 반지름 비율로 크게 오가는 마구걷기(벽 밖으로 나가면 되돌림).
    /// <paramref name="jitter"/> 씨앗이 바뀔 때마다 가운데 점이 반지름 × <paramref name="fine"/> 만큼 잘게 떤다. 점 수 = <paramref name="points"/> 길이.
    /// </summary>
    private static void Zigzag(in Funnel f, uint seed, uint jitter, float time, float t0, float t1, float fine, Span<Vector2> points, Span<float> ts)
    {
        var n = points.Length - 1;
        float U(uint k) => StableHash.ToUnit(StableHash.Of(seed, k));
        float Sgn(uint k) => StableHash.ToSigned(StableHash.Of(seed, k));
        var height = f.Height * Math.Clamp(f.Rise, 0.02f, 1f);
        var total = 0f;
        for (var i = 1; i <= n; i++) total += 0.12f + 1.5f * U(100u + (uint)i) * U(120u + (uint)i);
        var acc = 0f;
        ts[0] = t0;
        for (var i = 1; i <= n; i++)
        {
            acc += 0.12f + 1.5f * U(100u + (uint)i) * U(120u + (uint)i);
            ts[i] = t0 + (t1 - t0) * acc / total;
        }
        var s = Sgn(4) * 0.5f;
        for (var i = 0; i <= n; i++)
        {
            if (i > 0)
            {
                var step = Sgn(10u + (uint)i) * (0.2f + 0.55f * U(30u + (uint)i));
                if (MathF.Abs(s + step) > 0.85f) step = -step;
                s += step;
            }
            var j = i == 0 || i == n ? 0f : StableHash.ToSigned(StableHash.Of(jitter, (uint)i)) * fine;
            points[i] = f.Foot + new Vector2(AxisX(f, ts[i], time) + (s + j) * Profile(f, ts[i]), -ts[i] * height);
        }
    }

    /// <summary>
    /// 뜬 먹구름(<see cref="Funnel.Cloud"/> — 볼텍스) 벼락 길: 구름 바닥의 아무 자리에서 원통 안(아래 반지름 × 0.85, 등각 바닥)의 아무 바닥 자리로 내리친다.
    /// 높이 간격이 불규칙하고(작은 간격 = 거의 수평으로 꺾이는 마디) 옆으로는 길이 × 0.07 폭의 마구걷기 — <see cref="Zigzag"/> 와 같은 꺾임. <paramref name="ts"/> = 위에서 잰 진행 비율(잔가지 자리).
    /// </summary>
    private static void CloudBolt(in Funnel f, uint seed, uint jitter, Span<Vector2> points, Span<float> ts, out float groundY)
    {
        var n = points.Length - 1;
        float U(uint k) => StableHash.ToUnit(StableHash.Of(seed, k));
        float Sgn(uint k) => StableHash.ToSigned(StableHash.Of(seed, k));
        var top = f.Foot + new Vector2(Sgn(5) * f.Top * 0.6f, -f.Height + (f.Top * 0.35f + 6f) * 0.3f);
        var ga = U(6) * MathF.Tau;
        var gr = MathF.Sqrt(U(7)) * f.Bottom * 0.85f;
        var ground = f.Foot + new Vector2(MathF.Cos(ga) * gr, MathF.Sin(ga) * gr * 0.5f);
        groundY = ground.Y;
        var d = ground - top;
        var len = MathF.Max(d.Length(), 1f);
        var perp = new Vector2(-d.Y, d.X) / len;
        var total = 0f;
        for (var i = 1; i <= n; i++) total += 0.12f + 1.5f * U(100u + (uint)i) * U(120u + (uint)i);
        var acc = 0f;
        var s = 0f;
        for (var i = 0; i <= n; i++)
        {
            if (i > 0)
            {
                acc += 0.12f + 1.5f * U(100u + (uint)i) * U(120u + (uint)i);
                var step = Sgn(10u + (uint)i) * (0.3f + 0.7f * U(30u + (uint)i));
                if (MathF.Abs(s + step) > 1f) step = -step;
                s += step;
            }
            var t = acc / total;
            ts[i] = t;
            var fine = i == 0 || i == n ? 0f : StableHash.ToSigned(StableHash.Of(jitter, (uint)i)) * 0.15f;
            points[i] = top + d * t + perp * ((i == n ? 0f : s) + fine) * len * 0.07f;   // 끝점은 바닥 자리에 꽂힌다
        }
    }

    /// <summary>잔해 조각 하나: 자리(월드 px)·가로세로·돌림(rad)·밝기 0..1·잎인지·세기·서 있는 바닥 y(가림·앞뒤 판정 — 깔때기 잔해는 회오리 발).</summary>
    private readonly record struct Piece(Vector2 Pos, Vector2 Size, float Turn, float Shade, bool Leaf, float Alpha, float GroundY, bool Rain = false);

    /// <summary>
    /// 회오리 <paramref name="f"/> 의 잔해 조각 <paramref name="j"/>(2026-12-05 사용자 "드루이드 스킬 참고 — 잔해"): 깔때기 벽 조금 바깥을 회오리와 같은 쪽으로 돌며 발에서 꼭대기로
    /// 빨려 오르고(조각마다 빠르기·시작이 달라 끊이지 않음), 꼭대기에서 바깥으로 튕겨 나가며 사라진다. 넷 중 하나는 발밑 치마 높이에서 낮게 튀며 도는 흙덩이.
    /// 셰이더의 깔때기와 같은 좌표: 가로 = cos·반지름, 깊이 z = sin·반지름(+ 뒤) — 화면 y 는 깊이만큼 조금 위로(등각 바닥). 자리는 판 시간·씨앗만으로 정해져 같은 프레임이면 같다.
    /// </summary>
    private static bool TryDebris(in Funnel f, int j, float time, out Piece piece)
    {
        piece = default;
        var h = StableHash.Of((uint)(f.Seed * 16777215f), (uint)j);
        float U(uint k) => StableHash.ToUnit(StableHash.Of(h, k));
        var height = f.Height * Math.Clamp(f.Rise, 0.02f, 1f);
        var scale = Math.Clamp(f.Height / 70f, 0.7f, 1.3f);
        var low = j % 4 == 3 && f.Skirt > 0.5f;
        float t, radius, alpha;
        if (low)
        {
            t = 0.02f + 0.05f * MathF.Abs(MathF.Sin(time * (5f + 3f * U(1)) + U(2) * 6f));   // 낮게 튐
            radius = f.Skirt * (0.45f + 0.4f * U(3));
            alpha = 1f;
        }
        else
        {
            t = (time * (0.32f + 0.3f * U(1)) + U(2)) % 1f;                                    // 발 → 꼭대기 되풀이
            radius = Profile(f, t) * (1.05f + 0.3f * U(3));
            radius *= 1f + 3f * MathF.Max(0f, t - 0.85f);                                       // 꼭대기에서 튕겨 나감
            alpha = Math.Clamp(t / 0.08f, 0f, 1f) * (1f - Smooth(0.85f, 1f, t));
        }
        var angle = U(4) * MathF.Tau - time * f.Spin * (0.85f + 0.3f * U(5));                   // 셰이더 flow 와 같은 쪽으로 돈다
        var z = MathF.Sin(angle) * radius;
        var back = z > 0f;
        alpha *= f.Alpha * (back ? 0.4f * (1f - f.BackFade) : 0.95f);
        if (alpha < 0.03f) return false;
        var x = AxisX(f, t, time) + MathF.Cos(angle) * radius;
        var pos = f.Foot + new Vector2(x, -t * height - z * 0.3f);
        var leaf = j % 3 == 1;
        var spinRate = 6f + 8f * U(6);
        var size = leaf
            ? new Vector2((3.4f + 1.6f * U(7)) * (0.25f + 0.75f * MathF.Abs(MathF.Cos(time * spinRate * 0.7f + U(8) * 6f))), 1.5f)   // 잎: 뒤집히며 납작해짐
            : new Vector2(1.6f + 1.4f * U(7), 1.4f + 1.2f * U(8));                               // 돌·흙덩이
        piece = new Piece(pos, size * scale, time * spinRate + U(9) * MathF.Tau, U(10), leaf, Math.Min(alpha, 1f), f.Foot.Y);
        return true;
    }

    /// <summary>
    /// 원통 잔해 <paramref name="j"/>(2026-12-06 사용자 "볼텍스와 토네이도는 주변에 돌이나 쓰레기가 원통 모양으로 돌면 좋겠다"): 회오리 발을 가운데로
    /// 반지름 <see cref="Funnel.Orbit"/> 의 원통 벽을 따라 돈다 — 높이는 조각마다 바닥 ~ <see cref="Funnel.OrbitHeight"/> 에 흩어져 위아래로 출렁이고, 반지름도 조금씩 숨쉰다.
    /// 깔때기 잔해(<see cref="TryDebris"/>)와 달리 빨려 오르지 않고 같은 높이 띠에 머물러 원통으로 읽힌다. 돌(넷 중 둘)·납작한 쓰레기 조각(판자·천 — 하나)·마른 잎(하나).
    /// 등각 바닥이라 깊이 z 만큼 화면 y 를 올리고, 서 있는 바닥 y 도 같이 옮겨 앞쪽 조각은 적 앞에, 뒤쪽 조각은 뒤에 그린다(뒤쪽은 조금 옅게).
    /// </summary>
    private static bool TryOrbit(in Funnel f, int j, float time, out Piece piece)
    {
        piece = default;
        var h = StableHash.Of((uint)(f.Seed * 16777215f), (uint)j, 0x0Bu);
        float U(uint k) => StableHash.ToUnit(StableHash.Of(h, k));
        var rise = Math.Clamp(f.Rise, 0f, 1f);
        var radius = f.Orbit * (0.82f + 0.3f * U(1)) * (1f + 0.06f * MathF.Sin(time * (1.3f + U(2)) + U(3) * 6f)) * (0.6f + 0.4f * rise);
        var lift = f.OrbitHeight * (0.04f + 0.92f * U(4)) * rise + 4f * MathF.Sin(time * (2f + 2f * U(5)) + U(6) * 6f);
        var angle = U(7) * MathF.Tau - time * MathF.Sign(f.Spin) * OrbitTurn * (0.8f + 0.4f * U(8));   // 깔때기와 같은 쪽으로
        var z = MathF.Sin(angle) * radius;
        var alpha = f.Alpha * (z > 0f ? 0.6f : 1f);
        if (alpha < 0.03f) return false;
        var ground = f.Foot.Y - z * 0.5f;
        var pos = new Vector2(f.Foot.X + MathF.Cos(angle) * radius, ground - MathF.Max(lift, 0f));
        var kind = j % 4;
        var spinRate = 4f + 7f * U(9);
        var size = kind switch
        {
            2 => new Vector2(9f + 5f * U(10), 2.8f + 1.4f * U(11)),                                                              // 쓰레기 조각(판자·천)
            3 => new Vector2((6f + 3f * U(10)) * (0.25f + 0.75f * MathF.Abs(MathF.Cos(time * spinRate * 0.7f + U(11) * 6f))), 2.6f),   // 잎
            _ => new Vector2(4.2f + 3.6f * U(10), 3.6f + 3f * U(11)),                                                            // 돌
        };
        piece = new Piece(pos, size, time * spinRate + U(12) * MathF.Tau, kind == 2 ? 0.3f + 0.4f * U(13) : 0.45f + 0.55f * U(13), kind >= 2, Math.Min(alpha, 1f), ground);
        return true;
    }

    /// <summary>원통 잔해가 도는 빠르기(rad/s — 반지름이 커서 깔때기보다 느리게).</summary>
    private const float OrbitTurn = 2.2f;

    /// <summary>
    /// 빗줄기 <paramref name="j"/>(2026-12-06 사용자 "원통 안에서 벼락과 비가 내리게"): 뜬 먹구름(<see cref="Funnel.Cloud"/>) 아래에서 바닥으로 비스듬히 떨어진다.
    /// 떨어질 때마다 닿을 자리를 원통 안(반지름 = 아래 반지름 × 0.85, 등각 바닥)에서 새로 고르고, 바닥에 닿으면 사라지며 그 자리에 물이 튄다(<paramref name="j"/> ≥ 빗줄기 수 = 튐 — 사용자 "떨어지고 나면 물이 흥건해지도록", 고이는 물웅덩이는 WhirlwindArt.VortexPuddles).
    /// 길쭉한 옅은 푸른 회색 줄(Debris 기법의 빗줄기 종류).
    /// </summary>
    private static bool TryRain(in Funnel f, int j, float time, out Piece piece)
    {
        piece = default;
        var splash = j >= f.Rain;                                                   // 뒤 반 = 바로 앞 빗방울이 닿은 자리의 물 튐
        var h = StableHash.Of((uint)(f.Seed * 16777215f), (uint)(splash ? j - f.Rain : j), 0x2Au);
        var speed = RainSpeed * (0.85f + 0.3f * StableHash.ToUnit(StableHash.Of(h, 1u)));
        var start = f.Height * 0.92f;
        var cycle = time * speed / start + StableHash.ToUnit(StableHash.Of(h, 2u));
        var phase = cycle - MathF.Floor(cycle);
        var drop = StableHash.Of(h, (uint)(long)(MathF.Floor(cycle) - (splash ? 1f : 0f)));
        float U(uint k) => StableHash.ToUnit(StableHash.Of(drop, k));
        var angle = U(1) * MathF.Tau;
        var radius = MathF.Sqrt(U(2)) * f.Bottom * 0.85f;
        var ground = f.Foot + new Vector2(MathF.Cos(angle) * radius, MathF.Sin(angle) * radius * 0.5f);
        var strength = f.Alpha * Math.Clamp(f.Rise, 0f, 1f);
        if (splash)
        {
            // 물 튐: 닿은 뒤 SplashTime 초 동안 납작한 물방울 띠가 옆으로 퍼지며 옅어진다
            var k = phase * start / speed / SplashTime;
            if (k >= 1f) return false;
            var a = strength * 0.7f * (1f - k);
            if (a < 0.03f) return false;
            piece = new Piece(ground + new Vector2(0f, -1.5f * k), new Vector2(2f + 8f * k, 1f + 1.5f * k), 0f, U(4), false, MathF.Min(a, 1f), ground.Y, Rain: true);
            return true;
        }
        var lift = start * (1f - phase);
        var alpha = strength * 0.55f * Math.Clamp(phase / 0.08f, 0f, 1f);
        if (alpha < 0.03f) return false;
        var pos = ground + new Vector2(lift * RainSlant, -lift);
        piece = new Piece(pos, new Vector2(1.1f, 9f + 4f * U(3)), MathF.Atan(RainSlant), U(4), false, MathF.Min(alpha, 1f), ground.Y, Rain: true);
        return true;
    }

    /// <summary>빗줄기 떨어지는 빠르기(px/s)·기울기(가로/세로 — 오른쪽 위에서 왼쪽 아래로)·닿은 뒤 물 튐 시간(초).</summary>
    private const float RainSpeed = 560f, RainSlant = 0.18f, SplashTime = 0.12f;

    private static float Smooth(float a, float b, float x)
    {
        var u = Math.Clamp((x - a) / (b - a), 0f, 1f);
        return u * u * (3f - 2f * u);
    }


    /// <summary>그리기 직전 화면을 사본으로 떠 셰이더에 넘긴다(볼텍스 장판의 방 밖 빈 공간 판정 — 입체 불 아지랑이와 같은 방식). 대상은 다시 <paramref name="scene"/>.</summary>
    private void CopyScene(GraphicsDevice device, SpriteBatch batch, RenderTarget2D scene, EffectParameterCollection p)
    {
        if (_sceneCopy is null || _sceneCopy.Width != scene.Width || _sceneCopy.Height != scene.Height || _sceneCopy.Format != scene.Format)
        {
            _sceneCopy?.Dispose();
            _sceneCopy = new RenderTarget2D(device, scene.Width, scene.Height, false, scene.Format, DepthFormat.None, 0, RenderTargetUsage.DiscardContents);
        }
        device.SetRenderTarget(_sceneCopy);
        batch.Begin(SpriteSortMode.Deferred, BlendState.Opaque, SamplerState.PointClamp);
        batch.Draw(scene, new Microsoft.Xna.Framework.Rectangle(0, 0, scene.Width, scene.Height), Color.White);
        batch.End();
        device.SetRenderTarget(scene);
        p["SceneTexture"]?.SetValue(_sceneCopy);
        p["HasScene"]?.SetValue(1f);
    }
    private static Color Tint(float seed, float alpha) => new((byte)(Math.Clamp(seed, 0f, 1f) * 255f), (byte)0, (byte)0, (byte)(Math.Clamp(alpha, 0f, 1f) * 255f));

    private static float Layer(DepthStencilState? depth, float footY) => depth is null ? 0f : Math.Clamp(footY / 4096f, 1e-5f, 1f);

    public void Dispose()
    {
        _effect.Dispose();
        _sceneCopy?.Dispose();
        _noise.Dispose();
    }
}
