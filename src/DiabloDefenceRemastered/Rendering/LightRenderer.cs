using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Dev;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;
using Rectangle = Microsoft.Xna.Framework.Rectangle;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 대상 모양 하나(7.7 ④ 최소 밝기·7.10 ④ 안개 덧그림이 같은 목록을 쓴다). <see cref="Dest"/> 는 월드 px, <see cref="Alpha"/> = 안개 알파 × 그림 알파.
/// <see cref="Forced"/> = 늘 그리는 대상(중간 보스·보스·닿은 적·점화 중 자폭 적 — 안개 4단계 ③), <see cref="MinLight"/> = 최소 밝기 대상(주인공·적·획득물, 앞 벽이 겹친 유닛은 뺌).
/// <see cref="Enemy"/> = 최소 밝기로 <c>enemy_min_light</c> 를 쓰는 적.
/// <see cref="Caster"/> = 셰이더 그림자를 드리우는 모양(주인공·맵 안 적 — 2026-11-13, 기둥·석관 — 2026-11-29, <see cref="ShaderLight.DrawShadows"/>).
/// </summary>
public readonly record struct ShapeDraw(Texture2D Texture, Rectangle Source, RectF Dest, Vector2 Foot, float Alpha, bool Forced, bool MinLight, bool FogShape, bool Caster = false, float ShadowOpacity = 1f, bool Enemy = false)
{
    /// <summary>발이 평면 자리에서 올라선 높이(월드 px — <see cref="RoomWalk"/>). <see cref="Dest"/> 는 이미 올린 자리, <see cref="Foot"/> 는 평면 자리다.</summary>
    public float Lift { get; init; }
}

/// <summary>
/// 점 빛 하나: 바닥 자리(월드 px)·반경·색·세기, <see cref="Height"/> = 바닥에서 뜬 높이(월드 px, 2026-11-13 — 날아가는 투사체 빛).
/// 셰이더 빛은 높이를 3D 거리로 쓴다(바로 아래 바닥이 덜 세고, 벽은 그 높이 부근이 가장 밝다). 예전 빛 텍스처 경로는 높이를 쓰지 않는다.
/// <see cref="Lantern"/> = 주인공 허리 등불(2026-11-29 — <c>HeroLantern</c>): 벽 그림자가 더 진하고(<see cref="ShaderLight.LanternShadowStrength"/>) 주인공 자신은 그 그림자를 드리우지 않는다.
/// </summary>
public readonly record struct PointLight(Vector2 Pos, float Radius, Rgb Color, float Intensity, float Height = 0f, bool Lantern = false)
{
    /// <summary>반사광 배율. 바닥을 훑고 지나가는 센 빛은 젖은 돌에 비친 자국이 하얗게 날아가 줄인다.</summary>
    public float Gloss { get; init; } = 1f;
    /// <summary>등각 바닥에서 감쇠 거리를 잴 때 세로축에 곱하는 값.</summary>
    public float FloorAspect { get; init; } = 1f;
}

/// <summary>
/// 바닥 예고 빛(2026-11-15 사용자 요청 "붉은 궤적도 붉은 조명처럼", "바닥 메쉬에 맞게 3d로"): 예고를 바닥 위 평면 칠 대신 빛 지도에 붉은 빛으로 더한다 —
/// 바닥 타일 무늬가 그대로 붉게 비치고 그 위 유닛도 물든다. <see cref="Line"/> 이면 A→B 폭 <see cref="Size"/>×2 막대, 아니면 A 중심 반경 <see cref="Size"/> 원.
/// 전체는 <see cref="Intensity"/>, 진행(<see cref="Progress"/>)만큼은 한 겹 더 밝게.
/// </summary>
public readonly record struct GroundLight(bool Line, Vector2 A, Vector2 B, float Size, float Progress, Rgb Color, float Intensity,
                                          BossMarkKind Mark = BossMarkKind.None, bool RoyalSeal = false,
                                          WarningMagic Magic = WarningMagic.Ember);

/// <summary>
/// 그림 모양 빛 하나(2026-11-17 사용자 요청 "마법 스펠을 광원으로 비슷한 모양으로"): 주문 그림 한 장을 <see cref="Dest"/>(월드 px — 그림 자리보다 크게 키운 사각형)에
/// <see cref="Color"/>(빛 색 × 세기)로 빛 지도에 찍는다. 작은 RT 에 찍고 늘려 더하므로 모양은 따라가고 가장자리는 번진다.
/// </summary>
public readonly record struct LightStamp(Texture2D Texture, Rectangle Source, RectF Dest, Color Color);

/// <summary>프레임 하나의 월드 그리기 값(<c>WorldRenderer</c> 가 채움).</summary>
public sealed class WorldFrame
{
    public World World = null!;
    /// <summary>카메라 왼쪽 위(월드 px, 흔들림 포함 — 그리는 값).</summary>
    public Vector2 Camera;
    /// <summary>보간된 주인공 발(평면 자리).</summary>
    public Vector2 HeroDraw;
    /// <summary>주인공이 올라선 높이(월드 px). 평평한 방은 0.</summary>
    public float HeroLift;
    /// <summary>지팡이 끝(월드 px — 원화 메타 tips 가 있는 그림만, 2026-12-03). 없으면 null.</summary>
    public Vector2? HeroTip;
    public int StageTick;
    public bool Fog;
    public RectF View;
    public readonly List<ShapeDraw> Shapes = [];
    /// <summary>짧은 빛(폭발·장판·투사체) — 자리·반경·색·세기·높이.</summary>
    public readonly List<PointLight> ShortLights = [];
    /// <summary>열 왜곡 원천(2026-11-29 사용자 "열 왜곡은 불 마법 위주로, 포션은 빼고") — 장판·이펙트·투사체·떨어지는 돌 빛 가운데 따뜻한 색만(<c>Distortion</c>). 횃불·등불·획득물·적 몸 빛은 넣지 않는다.</summary>
    public readonly List<PointLight> HeatLights = [];
    /// <summary>바닥 예고 빛(빛 지도에 모양 그대로 가산).</summary>
    public readonly List<GroundLight> GroundLights = [];
    /// <summary>그림 모양 빛(투사체·빛 있는 이펙트).</summary>
    public readonly List<LightStamp> LightStamps = [];
}

/// <summary>
/// 빛 지도 <c>LightRT</c> (설계서 7.7, 소유 WP5): 셰이더 빛이면 <c>WorldRT</c> 크기, 아니면 480×270(월드의 절반). 순서 ① 바탕으로 지움 → ② 빛 가산(<see cref="ShaderLight"/> 또는 빛 텍스처)
/// → ③ 안개 합치기(<see cref="FogRenderer"/> — 안개 RT 는 늘 480×270, 늘려 합침) → ④ 유닛 최소 밝기 → <c>WorldRT</c> 에 곱하기. <c>--reveal</c> 이면 ③ 을 건너뛴다. 빛 상한 64(<see cref="LightMath.Pick"/>).
/// </summary>
public sealed class LightRenderer : IDisposable
{
    public const int Width = 480, Height = 270;

    /// <summary>빛 가산(One/One — premultiplied 빛 텍스처 × 색). 알파는 그대로.</summary>
    private static readonly BlendState LightAdd = new()
    {
        Name = "LightAdd",
        ColorBlendFunction = BlendFunction.Add, ColorSourceBlend = Blend.One, ColorDestinationBlend = Blend.One,
        AlphaBlendFunction = BlendFunction.Add, AlphaSourceBlend = Blend.Zero, AlphaDestinationBlend = Blend.One,
    };

    private readonly GraphicsDevice _device;
    private readonly Primitives _prim;
    private readonly LightCandidate[] _candidates = new LightCandidate[256];
    private readonly PointLight[] _lights = new PointLight[256];
    private readonly int[] _picked = new int[LightMath.MaxLights];
    private readonly int[] _scratch = new int[256];
    private readonly PointLight[] _pickedLights = new PointLight[LightMath.MaxLights];
    private readonly ShaderLight? _shader;
    /// <summary>④ 최소 밝기의 보조 RT(<see cref="LightRT"/> 크기).</summary>
    private readonly RenderTarget2D _minRT;

    /// <param name="lightSize"><see cref="LightRT"/> 크기 — 셰이더 빛이면 <c>WorldRT</c> 크기(전체 해상도), 아니면 480×270. 안개 RT 는 늘 480×270.</param>
    public LightRenderer(GraphicsDevice device, Primitives prim, Int2 lightSize, ShaderLight? shader)
    {
        _device = device;
        _prim = prim;
        _shader = shader;
        LightSize = lightSize;
        LightRT = Target(device, lightSize);
        _minRT = Target(device, lightSize);
        MemRT = Target(device, new Int2(Width, Height));
        Fog = new FogRenderer(device, prim, Target(device, new Int2(Width, Height)), MemRT);
        _stampRT = Target(device, new Int2(Math.Max(1, lightSize.X / StampDiv), Math.Max(1, lightSize.Y / StampDiv)));
        _specRT = shader is not null ? Target(device, lightSize) : null;
    }

    private readonly RenderTarget2D? _specRT;

    /// <summary>
    /// 반사광(2026-11-29 — 셰이더 빛이 빛 지도와 같이 두 번째 출력으로 씀, LightAdd.fx ⑦). 빛 지도는 곱하기라 하이라이트가 바탕색을 넘지 못해
    /// <c>WorldRenderer</c> 가 빛을 곱한 뒤 더한다. 셰이더 빛이 아니면 null.
    /// </summary>
    public Texture2D? Specular { get; private set; }

    /// <summary>그림 모양 빛을 찍는 RT 의 축소 배율(빛 지도의 1/n) — 늘려 더할 때 선형 보간이 가장자리를 번지게 한다.</summary>
    public const int StampDiv = 4;
    private readonly RenderTarget2D _stampRT;

    /// <summary>
    /// 이번 프레임에 찍은 그림 모양 빛(1/<see cref="StampDiv"/> 크기). 빛 지도는 곱하기라 이미 밝은 바닥(주인공 빛 안)은 더 밝아지지 않는다 —
    /// <c>WorldRenderer</c> 가 빛을 곱한 뒤 이것을 약하게 한 번 더 가산해 밝은 바닥도 주문 색으로 물들인다. 없으면 null.
    /// </summary>
    public Texture2D? Stamps { get; private set; }

    public RenderTarget2D LightRT { get; }
    public Int2 LightSize { get; }

    /// <summary>디버그 화면 <c>view ao</c>(2026-12-03): 켜면 프레임마다 흰 바탕에 주변광 가림만 곱한 <see cref="AoDebug"/> 를 따로 그린다.</summary>
    public bool DebugAo { get; set; }
    /// <summary>주변광 가림만(흰 = 가림 없음). <see cref="DebugAo"/> 를 처음 켤 때 만든다.</summary>
    public RenderTarget2D? AoDebug { get; private set; }

    /// <summary>예고 불빛 셰이더(2026-11-15 — WorldRenderer 가 넣음, 없으면 모양 텍스처).</summary>
    public GroundGlowRenderer? Glow { get; set; }
    /// <summary>바깥 방의 달빛. 방에 하늘(<see cref="RoomMesh.Sky"/>)이 있으면 천장 채광 대신 쓴다.</summary>
    public Moonlight? Moon { get; set; }
    /// <summary>바깥 방의 바탕 밝기. 나무 뒤의 어둠이 새까맣게 뭉치지 않을 만큼만.</summary>
    private static readonly Color OutdoorBase = new(0.010f, 0.013f, 0.019f, 1f);
    /// <summary>안개 기억 정도(7.10).</summary>
    public RenderTarget2D MemRT { get; }
    public FogRenderer Fog { get; }
    /// <summary>이번 프레임에 그린 빛 수(로그·측정).</summary>
    public int LightCount { get; private set; }
    /// <summary>단계별 시간을 재는 곳(<c>WorldRenderer</c> 가 프레임마다 준다).</summary>
    public GpuProbe? Gpu { get; set; }
    /// <summary>이번 프레임에 고른 빛(셰이더 빛일 때만 채움 — 빛줄기·먼지 <see cref="LightShafts"/>).</summary>
    public ReadOnlySpan<PointLight> PickedLights => _shader is not null ? _pickedLights.AsSpan(0, LightCount) : [];

    private static RenderTarget2D Target(GraphicsDevice device, Int2 size) =>
        new(device, size.X, size.Y, false, SurfaceFormat.HalfVector4, DepthFormat.None, 0, RenderTargetUsage.PreserveContents);

    /// <summary>월드 px → <see cref="LightRT"/> px(카메라 빼고 <c>LightRT 폭 / 960</c> 배).</summary>
    private Matrix ToLight(Vector2 camera) => Matrix.CreateTranslation(-camera.X, -camera.Y, 0f) * Matrix.CreateScale(LightSize.X / (float)ArtScale.Virtual.X);

    /// <summary>월드 px → <c>LightRT</c> px(카메라 빼고 반으로).</summary>
    public static Matrix WorldToLight(Vector2 camera) => Matrix.CreateTranslation(-camera.X, -camera.Y, 0f) * Matrix.CreateScale(0.5f);

    /// <summary>
    /// 모양 찍기(<c>PointClamp</c> — 안개 벽 기둥·대상 모양·가 본 벽)용 <see cref="WorldToLight"/>: 그림을 월드 <see cref="StampNudge"/> px 민다.
    /// 빛 픽셀 중심은 월드 정수 좌표(카메라 + 2i + 1)라 그대로면 그림 텍셀 경계에 떨어져 어느 텍셀을 집을지 GPU 반올림에 달린다 —
    /// 벽 반쪽 기둥 이음매에서 투명한 쪽을 집으면 벽 값이 안 찍혀 32px 마다 어두운 세로 줄이 생기고 카메라 x 가 1px 움직일 때마다 깜빡였다.
    /// 0.25 는 그림 배율 1(텍셀 1px)·2(텍셀 0.5px, 카메라 0.5px 단위) 모두에서 샘플을 텍셀 안쪽에 둔다(0.5 는 배율 2 에서 다시 경계).
    /// </summary>
    public static Matrix StampToLight(Vector2 camera) => Matrix.CreateTranslation(StampNudge, StampNudge, 0f) * WorldToLight(camera);

    public const float StampNudge = 0.25f;

    /// <summary>이번 프레임의 시야 알파. 전장 안개를 칠하지 않을 때는 흰 픽셀로 빛줄기를 통과시킨다.</summary>
    public Texture2D VisibilityMask => _paintFog ? Fog.FogRT : _prim.Pixel;
    private bool _paintFog;

    public void Build(SpriteBatch batch, WorldFrame f, ArenaRenderer? arena, bool reveal, Texture2D albedo, LightShafts? shafts)
    {
        var w = f.World;
        var lighting = w.Lighting;
        var toLight = ToLight(f.Camera);
        var full = new Rectangle(0, 0, LightSize.X, LightSize.Y);

        // ① 바탕
        _device.SetRenderTarget(LightRT);
        var b = LightMath.Base(lighting.Ambient, lighting.Darkness);
        var outdoors = Moon is not null && _shader?.Room is { Sky: not null, Heights: not null };
        _device.Clear(outdoors ? OutdoorBase : new Color(b.X, b.Y, b.Z, 1f));

        // ② 빛 가산(주인공·점 빛 먼저, 짧은 빛은 주인공에게 가까운 순)
        // 주인공 빛 = 허리 등불(2026-11-29 사용자 "허리에 등불이 있다고 생각하고 — 이 광원에 의해 그림자"): 발 옆 허리 높이, 바라보는 쪽 오른쪽으로 따라감, 은은한 일렁임
        var n = 0;
        if (lighting.HeroLightRadius > 0f)
        {
            _lanternSide = Vector2.Lerp(_lanternSide, HeroLantern.SideDir(w.Hero.Facing), HeroLantern.Follow);
            Put(ref n, LightKind.Hero, HeroLantern.Pos(f.HeroDraw, _lanternSide), lighting.HeroLightRadius * lighting.HeroLightDrawScale, lighting.HeroLightColor,
                HeroLantern.Flicker(f.StageTick), HeroLantern.Height + f.HeroLift, lantern: true);
        }
        foreach (var p in lighting.Lights)
        {
            // 일렁이는 맵 불빛(flicker > 0 — 2D 맵 화로·횃불)은 자리도 조금 흔들어 그림자가 같이 떨린다(2026-11-29 사용자 "2D 맵 불빛에도" — LightShake)
            var pos = p.Pos;
            if (p.Flicker > 0f)
            {
                var (r0, r1, r2, r3) = LightShake.Seeds(p.Id, p.Pos);
                pos += LightShake.Offset(f.StageTick * World.Dt, r0, r1, r2, r3).Floor;
            }
            Put(ref n, LightKind.Point, pos, p.Radius, p.Color, LightMath.Intensity(w.Seed, p.Id, f.StageTick, p.Flicker, p.PulsePeriod, p.PulseAmount));
        }
        foreach (var s in f.ShortLights) Put(ref n, LightKind.Short, s.Pos, s.Radius, s.Color, s.Intensity, s.Height, gloss: s.Gloss, floorAspect: s.FloorAspect);
        LightCount = LightMath.Pick(_candidates.AsSpan(0, n), f.HeroDraw, _picked, _scratch);
        if (_shader is not null && arena is not null)
        {
            // 셰이더 빛: 바닥 자리 감쇠 + 은은한 벽 그림자(ShaderLight)
            for (var i = 0; i < LightCount; i++) _pickedLights[i] = _lights[_picked[i]];
            if (_specRT is not null)
            {
                // 빛 지도 + 반사광을 한 번에(같은 그림자 계산) — 반사광 타깃은 프레임마다 비움
                _device.SetRenderTarget(_specRT);
                _device.Clear(Color.Black);
                _device.SetRenderTargets(LightRT, _specRT);
            }
            _shader.AddLights(batch, _pickedLights.AsSpan(0, LightCount), LightSize, toLight, f.Camera, w.ViewSize, arena.Iso, _prim.Pixel);
            if (_specRT is not null) _device.SetRenderTarget(LightRT);
            Specular = _specRT;
            Gpu?.Mark(DrawStage.Lights);
            if (outdoors && _shader.GroundRT is { } land && _shader.NormalRT is { } normals)
                Moon!.Light(batch, _prim.Pixel, LightRT, _specRT, _shader.Room!, arena.Iso, f.Camera, w.ViewSize, land, normals, f.StageTick * World.Dt);
            else if (shafts is not null && _shader.Room?.Heights is { } heights && _shader.GroundRT is { } ground)
                shafts.DrawSkylight(batch, toLight, LightSize, f.Camera, w.ViewSize, arena.Iso, heights, _shader.Room.HeightCells, ground, _prim.Pixel);
            Gpu?.Mark(DrawStage.Sky);
            // 직접광에 비친 표면색을 한 번만 되비춘다. 그림자·주변광 가림·시야 처리는 합친 빛에 적용한다.
            _shader.BounceLight(batch, LightRT, albedo, f.Camera, w.ViewSize, arena.Iso);
            Gpu?.Mark(DrawStage.Bounce);
            // 유닛 그림자: 빛 반대쪽 바닥의 빛을 깎는다(벽·유닛 픽셀은 바닥 y 버퍼로 뺌)
            _shader.DrawShadows(f.Shapes, _pickedLights.AsSpan(0, LightCount), LightSize, toLight, f.Camera, w.ViewSize);
            Gpu?.Mark(DrawStage.UnitShadows);
            // 주변광 가림(설정 — 3D 방만): 바탕·빛·유닛 그림자에 곱함. 주문 빛 그림·바닥 예고 빛은 이 뒤라 가리지 않는다
            _shader.AmbientOcclusion(batch, LightSize, toLight, f.Camera, w.ViewSize, arena.Iso, _prim.Pixel, f.HeroDraw);
            Gpu?.Mark(DrawStage.Ao);
            if (DebugAo)
            {
                AoDebug ??= Target(_device, LightSize);
                _device.SetRenderTarget(AoDebug);
                _device.Clear(Color.White);
                _shader.AmbientOcclusion(batch, LightSize, toLight, f.Camera, w.ViewSize, arena.Iso, _prim.Pixel, f.HeroDraw);
                _device.SetRenderTarget(LightRT);
            }
        }
        else
        {
            Specular = null;
            batch.Begin(SpriteSortMode.Deferred, LightAdd, SamplerState.LinearClamp, null, null, null, toLight);
            for (var i = 0; i < LightCount; i++)
            {
                var (pos, radius, color, k, _, _) = _lights[_picked[i]];
                BatchX.Centered(batch, _prim.Light, pos, new Vector2(radius * 2f), new Color(color.R / 255f * k, color.G / 255f * k, color.B / 255f * k, 1f));
            }
            batch.End();
        }

        if (_shader is null || arena is null) Gpu?.Mark(DrawStage.Lights);

        // ②c 그림 모양 빛(2026-11-17): 주문 그림을 1/4 RT 에 빛 색으로 더해 찍고 → 빛 지도에 늘려 더함(선형 — 모양은 그대로, 가장자리 번짐).
        // 점 빛 상한(64)과 따로 — 그림 수만큼 그리기 한 번씩이라 가볍다
        Stamps = f.LightStamps.Count > 0 ? _stampRT : null;
        if (f.LightStamps.Count > 0)
        {
            _device.SetRenderTarget(_stampRT);
            _device.Clear(Color.Black);
            batch.Begin(SpriteSortMode.Deferred, LightAdd, SamplerState.LinearClamp, null, null, null, toLight * Matrix.CreateScale(1f / StampDiv));
            foreach (var s in f.LightStamps) BatchX.Blit(batch, s.Texture, s.Dest, s.Source, s.Color);
            batch.End();
            _device.SetRenderTarget(LightRT);
            batch.Begin(SpriteSortMode.Deferred, LightAdd, SamplerState.LinearClamp);
            batch.Draw(_stampRT, full, Color.White);
            batch.End();
        }

        // ②b 바닥 예고 빛(벽 그림자 없음, 진행만큼 한 겹 더). 빛 지도는 1 에서 잘려 이미 밝은 바닥에 붉은 빛을 더해도 붉어지지 않는다 —
        // 먼저 모양 안 빛을 예고 색 필터로 곱하고(밝은 곳이 그 색으로 물듦) 그다음 더한다(어두운 곳이 그 색으로 밝아짐)
        // 불빛 셰이더(Glow)가 있으면 부드러운 모양·번짐·일렁임으로, 없으면 모양 텍스처로
        if (f.GroundLights.Count > 0 && Glow is { } glow)
        {
            var time = f.StageTick / (float)World.TicksPerSecond;
            glow.Draw(batch, _prim.Pixel, f.GroundLights, toLight, LightSize, LightFilter, filter: true, GroundFilter, time);
            glow.Draw(batch, _prim.Pixel, f.GroundLights, toLight, LightSize, LightAdd, filter: false, 1f, time);
        }
        else if (f.GroundLights.Count > 0)
        {
            batch.Begin(SpriteSortMode.Deferred, LightFilter, SamplerState.LinearClamp, null, null, null, toLight);
            foreach (var g in f.GroundLights)
                DrawGround(batch, g, Filter(g.Color, g.Intensity * GroundFilter), Filter(g.Color, g.Intensity * GroundFilter * (GroundProgressBoost - 1f)), default);
            batch.End();
            batch.Begin(SpriteSortMode.Deferred, LightAdd, SamplerState.LinearClamp, null, null, null, toLight);
            foreach (var g in f.GroundLights)
                DrawGround(batch, g, Lit(g.Color, g.Intensity), Lit(g.Color, g.Intensity * (GroundProgressBoost - 1f)), Lit(g.Color, g.Intensity * 0.6f));
            batch.End();
        }
        Gpu?.Mark(DrawStage.SpellLight);

        // ③ 안개 합치기
        _paintFog = f.Fog && !reveal && arena is not null && w.Defs.Rules.Sight?.PaintFog != false;
        if (_paintFog && arena is not null)
        {
            Fog.Build(batch, f, arena);
            var m = LightMath.Memory(lighting.Ambient, lighting.Darkness, w.Defs.Rules.Sight?.MemoryRatio ?? 0f);
            _device.SetRenderTarget(LightRT);
            batch.Begin(SpriteSortMode.Deferred, FogBlend.MulRgbBySrcA, SamplerState.LinearClamp);
            batch.Draw(Fog.FogRT, full, Color.White);
            batch.End();
            batch.Begin(SpriteSortMode.Deferred, FogBlend.AddRgbBySrcA, SamplerState.LinearClamp);
            batch.Draw(MemRT, full, new Color(m.X, m.Y, m.Z, 1f));
            batch.End();
        }
        Gpu?.Mark(DrawStage.Fog);

        // ④ 유닛 최소 밝기. 적은 어두운 곳에서도 명암이 남도록 더 낮은 값을 쓴다.
        if (lighting.UnitMinLight > 0f) MinLight(batch, f, toLight, lighting.UnitMinLight, enemy: false);
        if (lighting.EnemyMinLight > 0f) MinLight(batch, f, toLight, lighting.EnemyMinLight, enemy: true);
        Gpu?.Mark(DrawStage.MinLight);
    }

    /// <summary>예고 진행 부분이 전체보다 더 밝은 배율.</summary>
    public const float GroundProgressBoost = 1.8f;

    private static Color Lit(Rgb c, float k) => new(c.R / 255f * k, c.G / 255f * k, c.B / 255f * k, 1f);

    /// <summary>필터 세기 배율(예고 세기 × 이 값만큼 색 밖 성분을 깎음, 상한 0.8).</summary>
    public const float GroundFilter = 0.6f;

    /// <summary>곱하기 필터 색: 빛 × (1 − 값) — 예고 색 성분은 그대로, 나머지를 k 만큼(0..0.8) 깎는다.</summary>
    private static Color Filter(Rgb c, float k)
    {
        k = Math.Clamp(k, 0f, 0.8f);
        return new Color((1f - c.R / 255f) * k, (1f - c.G / 255f) * k, (1f - c.B / 255f) * k, 1f);
    }

    /// <summary>예고 모양 하나(막대 또는 원 + 진행 + 원 둘레 번짐 — 번짐 색이 default 면 건너뜀).</summary>
    private void DrawGround(SpriteBatch batch, in GroundLight g, Color outer, Color inner, Color halo)
    {
        if (g.Line)
        {
            BatchX.Line(batch, _prim.Pixel, g.A, g.B, g.Size * 2f, outer);
            BatchX.Line(batch, _prim.Pixel, g.A, Vector2.Lerp(g.A, g.B, g.Progress), g.Size * 2f, inner);
            return;
        }
        if (halo != default) BatchX.Centered(batch, _prim.Light, g.A, new Vector2(g.Size * 2.8f), halo);   // 둘레로 번지는 빛
        BatchX.Centered(batch, _prim.Circle, g.A, new Vector2(g.Size * 2f), outer);
        BatchX.Centered(batch, _prim.Circle, g.A, new Vector2(g.Size * 2f * g.Progress), inner);
    }

    /// <summary>빛 × (1 − 그림 색) — 그림이 0 인 곳(모양 밖)은 그대로.</summary>
    private static readonly BlendState LightFilter = new()
    {
        Name = "LightFilter",
        ColorBlendFunction = BlendFunction.Add, ColorSourceBlend = Blend.Zero, ColorDestinationBlend = Blend.InverseSourceColor,
        AlphaBlendFunction = BlendFunction.Add, AlphaSourceBlend = Blend.Zero, AlphaDestinationBlend = Blend.One,
    };

    private static readonly XnaVector2 Vector2Zero = XnaVector2.Zero;

    /// <summary>등불 옆 방향(<c>HeroLantern.SideDir</c> 을 프레임마다 따라간 값 — 돌 때 빛이 튀지 않게).</summary>
    private Vector2 _lanternSide = new(1f, 0f);

    private void Put(ref int n, LightKind kind, Vector2 pos, float radius, Rgb color, float intensity, float height = 0f, bool lantern = false, float gloss = 1f, float floorAspect = 1f)
    {
        if (n >= _candidates.Length || radius <= 0f || intensity <= 0f) return;
        _candidates[n] = new LightCandidate(kind, pos);
        _lights[n] = new PointLight(pos, radius, color, intensity, height, lantern) { Gloss = gloss, FloorAspect = floorAspect };
        n++;
    }

    private void MinLight(SpriteBatch batch, WorldFrame f, Matrix toLight, float m, bool enemy)
    {
        var any = false;
        foreach (var s in f.Shapes) if (s.MinLight && s.Enemy == enemy && s.Alpha > 0f) { any = true; break; }
        if (!any) return;

        _device.SetRenderTarget(_minRT);
        _device.Clear(Color.Transparent);
        batch.Begin(SpriteSortMode.Deferred, FogBlend.CopyRgb, SamplerState.PointClamp);
        batch.Draw(LightRT, Vector2Zero, Color.White);
        batch.End();
        if (_shader?.DrawUnitFloor(batch, LightSize, _prim.Pixel, m, FogBlend.MaxRgb) != true)
        {
            batch.Begin(SpriteSortMode.Deferred, FogBlend.MaxRgb, SamplerState.PointClamp);
            batch.Draw(_prim.Pixel, new Rectangle(0, 0, LightSize.X, LightSize.Y), new Color(m, m, m, 1f));
            batch.End();
        }
        batch.Begin(SpriteSortMode.Deferred, FogBlend.MaxA, SamplerState.LinearClamp, null, null, null, toLight);
        foreach (var s in f.Shapes)
            if (s.MinLight && s.Enemy == enemy && s.Alpha > 0f)
                BatchX.Blit(batch, s.Texture, s.Dest, s.Source, new Color(255, 255, 255, (int)(Math.Clamp(s.Alpha, 0f, 1f) * 255f)));
        batch.End();
        if (enemy) _shader?.Growth?.DrawBodyMask(_device, FogBlend.MaxA, DepthStencilState.None);
        if (enemy) _shader?.Staff?.DrawMask(_device, FogBlend.MaxA, DepthStencilState.None);
        _device.SetRenderTarget(LightRT);
        batch.Begin(SpriteSortMode.Deferred, FogBlend.LerpRgbBySrcA, SamplerState.PointClamp);
        batch.Draw(_minRT, Vector2Zero, Color.White);
        batch.End();
    }

    public void Dispose()
    {
        LightRT.Dispose();
        AoDebug?.Dispose();
        _minRT.Dispose();
        _stampRT.Dispose();
        _specRT?.Dispose();
        MemRT.Dispose();
        Fog.Dispose();
    }
}

/// <summary>
/// 안개 그리기 (설계서 7.10, 소유 WP5). 칸 값 텍스처(<c>SightTex</c> 확장 격자·<c>ExploredTex</c> N×N, CPU 로 채워 <c>SetData</c>)를 칸 좌표 → <c>LightRT</c> 화면 행렬로 투영하고
/// <c>FogRT</c>(보이는 정도 V = 알파)·<c>MemRT</c>(기억 (1 − V)·E = 알파)를 만든다. 합치기는 <see cref="LightRenderer"/> ③.
/// 값은 늘 알파 채널(7.7 "혼합 상태 규칙"). <see cref="Attach"/> = 새 맵(텍스처 크기·칸 바뀜 값) — <c>WorldRenderer.Attach</c> 가 부른다.
/// </summary>
public sealed class FogRenderer(GraphicsDevice device, Primitives prim, RenderTarget2D fogRT, RenderTarget2D memRT) : IDisposable
{
    private Texture2D? _sight;
    private Texture2D? _explored;
    private Color[] _sightData = [];
    private Color[] _exploredData = [];
    private int _exploredVersion = -1;
    private VisibilityField? _field;
    /// <summary>이번 프레임 보이는 벽 칸의 안개 값(<c>ty·N + tx</c>, 그 밖은 NaN) — ③ 이웃 잇기.</summary>
    private float[] _wallLevels = [];

    public RenderTarget2D FogRT { get; } = fogRT;

    /// <summary>
    /// 화면 x 로 한쪽 이웃 벽 기둥 값: 칸 (ax, ay)·(bx, by)(같은 화면 x 쪽 두 이웃 — 벽 줄 방향이 둘) 중 이번 프레임 보이는 벽의 값 평균, 없으면 <paramref name="self"/>.
    /// </summary>
    private float Neighbor(int size, int ax, int ay, int bx, int by, float self)
    {
        var a = At(ax, ay);
        var b = At(bx, by);
        return float.IsNaN(a) ? (float.IsNaN(b) ? self : b) : float.IsNaN(b) ? a : (a + b) * 0.5f;

        float At(int x, int y) => x < 0 || y < 0 || x >= size || y >= size ? float.NaN : _wallLevels[y * size + x];
    }

    /// <summary>새 월드(맵): 텍스처를 맵 크기로 다시 만든다.</summary>
    public void Attach(World world)
    {
        _field = world.Visibility;
        _sight?.Dispose();
        _explored?.Dispose();
        _sight = _explored = null;
        _exploredVersion = -1;
        var n = world.Visibility.Size;
        if (n <= 0) return;
        var e = n + 2 * VisibilityField.Pad;
        _sight = new Texture2D(device, e, e);
        _explored = new Texture2D(device, n, n);
        _sightData = new Color[e * e];
        _exploredData = new Color[n * n];
    }

    /// <summary>칸 좌표(텍셀 중심 = 칸 중심, <paramref name="pad"/> = 텍스처 0 번 텍셀의 칸 번호 − ) → <c>LightRT</c> px 행렬(4.1 등각 변환이 아핀이라 행렬 하나).</summary>
    public static Matrix CellToLight(IsoMath iso, int pad, Vector2 camera)
    {
        var shear = new Matrix(32f, 16f, 0f, 0f, -32f, 16f, 0f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 0f, 1f);
        return Matrix.CreateTranslation(-0.5f - pad, -0.5f - pad, 0f) * shear
               * Matrix.CreateTranslation(32f * iso.N, iso.H + 16f, 0f) * LightRenderer.WorldToLight(camera);
    }

    public void Build(SpriteBatch batch, WorldFrame f, ArenaRenderer arena)
    {
        var w = f.World;
        var field = w.Visibility;
        if (_field != field) Attach(w);
        if (_sight is null || _explored is null || !field.Enabled) return;

        var n = field.Size;
        var pad = VisibilityField.Pad;
        var e = n + 2 * pad;
        for (var ey = 0; ey < e; ey++)
            for (var ex = 0; ex < e; ex++)
            {
                var a = (byte)Math.Clamp((int)MathF.Round(FogMath.CellLevel(field, ex - pad, ey - pad, f.StageTick) * 255f), 0, 255);
                _sightData[ey * e + ex] = new Color(a, a, a, a);
            }
        _sight.SetData(_sightData);
        if (_exploredVersion != field.ExploredVersion)
        {
            _exploredVersion = field.ExploredVersion;
            for (var ty = 0; ty < n; ty++)
                for (var tx = 0; tx < n; tx++)
                    _exploredData[ty * n + tx] = field.IsExplored(tx, ty) ? Color.White : Color.Transparent;
            _explored.SetData(_exploredData);
        }

        var iso = arena.Iso;
        var toLight = LightRenderer.WorldToLight(f.Camera);

        // FogRT ① 칸 값 투영
        device.SetRenderTarget(FogRT);
        device.Clear(Color.Transparent);
        batch.Begin(SpriteSortMode.Deferred, FogBlend.WriteA, SamplerState.LinearClamp, null, null, null, CellToLight(iso, pad, f.Camera));
        batch.Draw(_sight, XnaVector2.Zero, Color.White);
        batch.End();

        // ② 경계 흐림(반경 R + 64 까지 덮는 띠)
        var r = field.Radius;
        var edge = field.Rules?.Edge ?? 0f;
        var cover = r + VisibilityField.RangeSlack;
        var band = prim.BandFor(device, Math.Max(0f, r - edge) / cover, r / cover);
        batch.Begin(SpriteSortMode.Deferred, FogBlend.MulA, SamplerState.LinearClamp, null, null, null, toLight);
        BatchX.Centered(batch, band, f.HeroDraw, new Vector2(cover * 2f), Color.White);
        batch.End();

        // ③ 벽 기둥은 자기 칸 값 × 칸 중심 흐림, ④ 필요한 대상 모양
        var stamp = LightRenderer.StampToLight(f.Camera);
        batch.Begin(SpriteSortMode.Deferred, FogBlend.MaxA, SamplerState.PointClamp, null, null, null, stamp);
        // 기둥 값 하나로 찍으면 이웃 기둥과 값이 다를 때 64px 칸 단위 계단이 보인다(2026-11-13 사용자 지적) → 먼저 보이는 벽마다 값을 구하고,
        // 기둥을 세로 조각으로 나눠 화면 x 로 ±32 떨어진 이웃 벽 기둥(가운데) 값 쪽으로 선형으로 잇는다(ArenaRenderer.DrawItemShaded).
        var size = arena.Grid.Size;
        if (_wallLevels.Length != size * size)
        {
            _wallLevels = new float[size * size];
            Array.Fill(_wallLevels, float.NaN);
        }
        foreach (var i in arena.VisibleWalls)
        {
            var it = arena.Items[i];
            _wallLevels[it.Ty * size + it.Tx] = FogShade.WallLevel(field, iso, it.Tx, it.Ty, f.HeroDraw, f.StageTick);
        }
        foreach (var i in arena.VisibleWalls)
        {
            var it = arena.Items[i];
            var level = _wallLevels[it.Ty * size + it.Tx];
            var left = Neighbor(size, it.Tx - 1, it.Ty, it.Tx, it.Ty + 1, level);
            var right = Neighbor(size, it.Tx + 1, it.Ty, it.Tx, it.Ty - 1, level);
            if (MathF.Max(level, MathF.Max(left, right)) > 0f) arena.DrawItemShaded(batch, i, prim, level, left, right);
        }
        foreach (var i in arena.VisibleWalls)
        {
            var it = arena.Items[i];
            _wallLevels[it.Ty * size + it.Tx] = float.NaN;
        }
        foreach (var s in f.Shapes)
            if (s.FogShape && s.Alpha > 0f && (s.Forced || FogShade.NeedsShape(field, s.Dest, s.Foot, f.HeroDraw, f.StageTick)))
                BatchX.Blit(batch, s.Texture, s.Dest, s.Source, new Color(255, 255, 255, (int)(Math.Clamp(s.Alpha, 0f, 1f) * 255f)));
        batch.End();

        // MemRT: 가 본 칸 → 가 본 벽 → × (1 − V)
        device.SetRenderTarget(memRT);
        device.Clear(new Color(255, 255, 255, 0));
        batch.Begin(SpriteSortMode.Deferred, FogBlend.WriteA, SamplerState.LinearClamp, null, null, null, CellToLight(iso, 0, f.Camera));
        batch.Draw(_explored, XnaVector2.Zero, Color.White);
        batch.End();
        batch.Begin(SpriteSortMode.Deferred, FogBlend.MaxA, SamplerState.PointClamp, null, null, null, stamp);
        foreach (var i in arena.VisibleWalls)
        {
            var it = arena.Items[i];
            if (field.IsExplored(it.Tx, it.Ty)) arena.DrawItem(batch, i, prim, 1f, Color.White);
        }
        batch.End();
        batch.Begin(SpriteSortMode.Deferred, FogBlend.MulInvA, SamplerState.PointClamp);
        batch.Draw(FogRT, XnaVector2.Zero, Color.White);
        batch.End();
    }

    public void Dispose()
    {
        _sight?.Dispose();
        _explored?.Dispose();
        FogRT.Dispose();
    }
}
