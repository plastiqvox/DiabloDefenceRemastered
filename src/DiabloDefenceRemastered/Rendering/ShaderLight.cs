using System.Globalization;
using System.Runtime.InteropServices;
using XnaVector4 = Microsoft.Xna.Framework.Vector4;
using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Map;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;
using Rectangle = Microsoft.Xna.Framework.Rectangle;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 셰이더 빛 (설계서 7.7 ② — 2026-11-13 사용자 결정: 빛을 GPU 셰이더로, 벽 그림자는 은은하게). 셰이더 파일(<c>Shaders\*.mgfxo</c>)이 없거나 못 읽으면 만들지 않고
/// <see cref="LightRenderer"/> 가 예전 빛 텍스처 더하기(480×270)로 그린다.
/// <list type="number">
/// <item>바닥 y 버퍼(<see cref="GroundRT"/>, <c>WorldRT</c> 크기): 0~5층을 그릴 때 벽·유닛 그림마다 "서 있는 바닥 y" 를 모아(<see cref="AddGround"/>) 같은 차례로 다시 찍는다(<c>GroundWrite.fx</c>).
/// 유닛은 발 y, 벽 기둥은 2px 세로 조각마다 칸 가운데 y 를 화면 x ±32 이웃 막힌 칸 가운데 y 쪽으로 선형으로 이은 값 — 벽 줄을 따라 바닥선이 끊기지 않는다.</item>
/// <item>칸 막힘 지도(N×N, 시야 막힘 칸 = 1): 맵이 바뀔 때 한 번.</item>
/// <item>빛마다 둘레 사각형(위로 벽 높이만큼 더)을 <c>LightAdd.fx</c> 로 더한다: 바닥 자리에서 거리 감쇠(예전 텍스처 곡선) × 벽 그림자(빛까지 칸 막힘 16번 표본의 최댓값 × <see cref="ShadowStrength"/>).</item>
/// </list>
/// </summary>
public sealed class ShaderLight : IDisposable
{
    internal TendrilArt? Growth { get; set; }
    internal StaffArt? Staff { get; set; }
    /// <summary>벽 그림자 진하기(2026-11-13 사용자 결정 "은은하게" 0.45 → 2026-11-15 "구조물들도 그림자" 0.8 — 벽·기둥 뒤가 뚜렷이 어둡게).</summary>
    public const float ShadowStrength = 0.8f;
    /// <summary>주인공 허리 등불의 벽 그림자 진하기(2026-11-29 — 시야를 밝히는 빛이라 벽·기둥 뒤는 거의 어둠).</summary>
    public const float LanternShadowStrength = 0.95f;
    /// <summary>그림자 표본에서 바닥 자리·빛 쪽 끝을 건너뛰는 거리(월드 px) — 벽 기둥 자기 칸·벽에 붙은 횃불.</summary>
    public const float ShadowSkip = 36f;
    /// <summary>바닥 픽셀의 바닥 쪽 끝 건너뛰기(월드 px, 2026-11-15) — 벽 바로 뒤 바닥까지 그림자가 닿게. 벽·유닛 픽셀은 <see cref="ShadowSkip"/>.</summary>
    public const float FloorSkip = 6f;
    /// <summary>높이 지도 그림자 가장자리 부드러움(월드 px — 물체 높이와 빛줄기 높이의 차가 이만큼이면 다 가림).</summary>
    public const float OccSoft = 8f;
    /// <summary>부드러운 그림자의 빛 원반 반지름(월드 px, 2026-11-29 설정 "조명") — 빛 쪽 끝을 옆으로 이만큼 벌린 4줄기 평균.</summary>
    public const float SoftLightRadius = 16f;
    /// <summary>주변광 가림(2026-11-29 설정 "조명"): 바닥 세기(사방이 다 막히면 이만큼 어둡게)·방 메시 밑동 세기·밑동이 닿는 높이(월드 px)·넓은 범위 바닥 세기·벽 안쪽 모서리 세기(2026-12-03 보강).</summary>
    public const float AoStrength = 0.75f, AoWall = 0.35f, AoWallHeight = 22f, AoWide = 0.4f, AoCorner = 0.7f;

    /// <summary>부드러운 그림자(설정 <c>SoftShadows</c> — <c>WorldRenderer</c> 가 프레임마다 넣음). 끄면 빛을 점 하나로 한 줄기 32번(예전 그대로).</summary>
    public bool SoftShadows { get; set; }
    /// <summary>주변광 가림(설정 <c>AmbientOcclusion</c>) — 3D 방(높이 지도)에서만 <see cref="AmbientOcclusion"/> 이 그린다.</summary>
    public bool Ao { get; set; }
    /// <summary>
    /// 반사광 세기(2026-11-29 — 젖은 바닥·쇠창살·석관 모서리 하이라이트, LightAdd.fx ⑦, 법선 버퍼가 있을 때만). 1 은 맺힌 자리가 거의 안 보여 올림.
    /// </summary>
    public const float SpecStrength = 2.5f;
    /// <summary>주인공 등불의 반사광 배율 — 늘 화면 가운데라 세면 바닥이 번들거린다. 횃불·주문 빛이 주인공.</summary>
    public const float LanternSpecular = 0.3f;

    /// <summary>빛 사각형을 위로 더 늘리는 높이(월드 px) — 바닥은 반경 안이지만 그림은 위에 있는 벽(기둥 160)·유닛.</summary>
    public const float LiftMargin = 176f;
    /// <summary>바닥 y 부호화: (y − 카메라 y + 512) × 16 을 16비트로.</summary>
    public const float GroundOffset = 512f, GroundScale = 16f;
    /// <summary>벽 바닥선 조각 폭(월드 px).</summary>
    public const float SliceWidth = 2f;

    /// <param name="Normal">구운 법선 그림(같은 자리·같은 원본 사각형 — 2026-11-22 3D 배경 A). null 이면 Unit에 따라 명암 기반 법선을 만들거나 그 픽셀을 지운다. 유닛이면 3D 로 그린 몸의 면 방향(<see cref="LiveHero.Relief"/>)이다.</param>
    private readonly record struct GroundDraw(Texture2D Texture, Rectangle Source, RectF Dest, float GroundY, Texture2D? Normal = null, bool Unit = false, SpriteEffects Effects = SpriteEffects.None, Enemy? Enemy = null, bool Hero = false, bool Cloth = false, bool Flesh = false, bool Reach = false);

    /// <summary>법선 빛 세기·높이 0 인 빛을 볼 높이(월드 px)·배율 상한(2026-11-22 3D 배경 A).</summary>
    public const float NormalStrength = 1f, NormalHeight = 70f, NormalMax = 1.8f;

    private static readonly BlendState Add = new()
    {
        Name = "ShaderLightAdd",
        ColorBlendFunction = BlendFunction.Add, ColorSourceBlend = Blend.One, ColorDestinationBlend = Blend.One,
        AlphaBlendFunction = BlendFunction.Add, AlphaSourceBlend = Blend.Zero, AlphaDestinationBlend = Blend.One,
    };

    private readonly GraphicsDevice _device;
    private readonly Effect _ground;
    private readonly Effect _light;
    private readonly Effect _noShadow;
    private readonly Effect _shadow;
    private readonly List<GroundDraw> _draws = new(2048);
    /// <summary>바닥 조각 법선(먼저 그림).</summary>
    private readonly List<(Texture2D Tex, Rectangle Dest)> _floorNormals = new(16);
    /// <summary>법선 쓰기(<c>NormalWrite.fx</c> — 없으면 법선 빛 끔).</summary>
    private Effect? _normalWrite;
    private bool _anyNormal;
    private Texture2D? _occ;
    private ArenaGrid? _occGrid;

    private ShaderLight(GraphicsDevice device, Effect ground, Effect light, Effect noShadow, Effect shadow)
    {
        _device = device;
        _ground = ground;
        _light = light;
        _noShadow = noShadow;
        _shadow = shadow;
    }

    public RenderTarget2D? GroundRT { get; private set; }
    /// <summary>법선 버퍼(<c>WorldRT</c> 크기 — RGB = 법선 × 0.5 + 0.5, A = 1 이면 값 있음).</summary>
    public RenderTarget2D? NormalRT { get; private set; }
    private RenderTarget2D? _radiance, _bounce;

    /// <summary>출력 <c>Shaders\</c> 의 두 셰이더를 읽는다. 없거나 실패하면 null(로그 한 줄).</summary>
    public static ShaderLight? TryLoad(GraphicsDevice device, IAppLog log)
    {
        var dir = Path.Combine(AppContext.BaseDirectory, "Shaders");
        try
        {
            var ground = new Effect(device, File.ReadAllBytes(Path.Combine(dir, "GroundWrite.mgfxo")));
            var light = new Effect(device, File.ReadAllBytes(Path.Combine(dir, "LightAdd.mgfxo")));
            log.Info("LIGHT shader=on");
            var noShadow = new Effect(device, File.ReadAllBytes(Path.Combine(dir, "SpriteNoShadow.mgfxo")));
            var shadow = new Effect(device, File.ReadAllBytes(Path.Combine(dir, "UnitShadow.mgfxo")));
            var s = new ShaderLight(device, ground, light, noShadow, shadow);
            // 법선 빛(2026-11-22): 셰이더가 없거나 못 읽으면 법선만 끄고 빛은 그대로
            try { s._normalWrite = new Effect(device, File.ReadAllBytes(Path.Combine(dir, "NormalWrite.mgfxo"))); }
            catch (Exception e) { log.Info(string.Create(CultureInfo.InvariantCulture, $"LIGHT normals=off reason=\"{e.GetType().Name}: {e.Message}\"")); }
            return s;
        }
        catch (Exception e)
        {
            log.Info(string.Create(CultureInfo.InvariantCulture, $"LIGHT shader=off reason=\"{e.GetType().Name}: {e.Message}\""));
            return null;
        }
    }

    public void BeginFrame()
    {
        _draws.Clear();
        _drops.Clear();
        _floorNormals.Clear();
        _anyNormal = false;
    }

    /// <summary>바닥 조각 하나의 법선 그림(<paramref name="dest"/> = 월드 px).</summary>
    public void AddFloorNormal(Texture2D normal, Rectangle dest)
    {
        _floorNormals.Add((normal, dest));
        _anyNormal = true;
    }

    /// <summary>바닥 y 가 <paramref name="groundY"/> 인 그림 하나(유닛 — 발 y). <paramref name="cloth"/> = 적이 아닌 유닛도 해진 옷의 큰 주름만 요철로 읽는다. <paramref name="flesh"/> = 살(시체). <paramref name="reach"/> = <paramref name="normal"/> 의 A 에 땅이 발보다 앞으로 나온 거리가 적힌 몸.</summary>
    public void AddGround(Texture2D texture, Rectangle source, RectF dest, float groundY, Texture2D? normal = null, bool unit = false, SpriteEffects effects = SpriteEffects.None, Enemy? enemy = null, bool hero = false, bool cloth = false, bool flesh = false, bool reach = false)
    {
        _draws.Add(new GroundDraw(texture, source, dest, groundY, normal, unit, effects, enemy, hero, cloth, flesh, reach));
        if (normal is not null || unit) _anyNormal = true;
    }

    /// <summary>
    /// 벽 기둥 하나: 칸 가운데 (cx, cy) 에서 화면 x 로 ±32 의 이웃 막힌 칸 가운데 y(<paramref name="leftY"/>·<paramref name="rightY"/> — 없으면 cy)까지 선형인 바닥선을
    /// <see cref="SliceWidth"/> 조각으로. <paramref name="metaScale"/> = 그림 텍셀 / 월드 px.
    /// </summary>
    public void AddGroundColumn(Texture2D texture, Rectangle source, RectF dest, int metaScale, float cx, float cy, float leftY, float rightY, Texture2D? normal = null)
    {
        if (normal is not null) _anyNormal = true;
        var step = Math.Max(1, (int)(SliceWidth * metaScale));
        for (var sx = 0; sx < source.Width; sx += step)
        {
            var w = Math.Min(step, source.Width - sx);
            var x0 = dest.X0 + sx / (float)metaScale;
            var x1 = x0 + w / (float)metaScale;
            var u = ((x0 + x1) * 0.5f - cx) / 32f;
            var y = u < 0f ? cy + (leftY - cy) * MathF.Min(1f, -u) : cy + (rightY - cy) * MathF.Min(1f, u);
            _draws.Add(new GroundDraw(texture, new Rectangle(source.X + sx, source.Y, w, source.Height), new RectF(x0, dest.Y0, x1, dest.Y1), y, normal));
        }
    }

    /// <summary>칸 막힘 지도(맵이 바뀔 때만 다시).</summary>
    public void Attach(ArenaGrid? grid)
    {
        if (ReferenceEquals(grid, _occGrid)) return;
        _occGrid = grid;
        _occ?.Dispose();
        _occ = null;
        if (grid is null) return;
        var n = grid.Size;
        var data = new Color[n * n];
        for (var ty = 0; ty < n; ty++)
            for (var tx = 0; tx < n; tx++)
                data[ty * n + tx] = grid.BlocksSight(tx, ty) ? Color.White : Color.Black;
        _occ = new Texture2D(_device, n, n, false, SurfaceFormat.Color);
        _occ.SetData(data);
    }

    /// <summary>바닥 y 버퍼를 <c>WorldRT</c> 크기로 만들고 모은 그림을 찍는다.</summary>
    public void DrawGround(SpriteBatch batch, Int2 targetSize, Matrix toTarget, Vector2 camera)
    {
        if (GroundRT is null || GroundRT.Width != targetSize.X || GroundRT.Height != targetSize.Y)
        {
            GroundRT?.Dispose();
            GroundRT = new RenderTarget2D(_device, targetSize.X, targetSize.Y, false, SurfaceFormat.Color, DepthFormat.Depth24, 0, RenderTargetUsage.PreserveContents);
        }
        _device.SetRenderTarget(GroundRT);
        _device.Clear(Color.Transparent);
        DrawRoom(RoomMeshRenderer.Pass.Ground, toTarget, targetSize, camera.Y);
        Growth?.DrawGrowthSurface(_device, "Ground");
        _ground.Parameters["MatrixTransform"]?.SetValue(toTarget * Ortho(targetSize));
        // 그림마다 다른 그림을 함께 읽는 것은 따로 묶는다. 겹친 차례는 그대로다
        for (var i = 0; i < _draws.Count;)
        {
            var far = _draws[i].Reach ? _draws[i].Normal : null;
            _ground.CurrentTechnique = _ground.Techniques[far is null ? "Ground" : "Reach"];
            if (far is not null) _ground.Parameters["FarTexture"].SetValue(far);
            batch.Begin(SpriteSortMode.Deferred, BlendState.Opaque, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone, _ground);
            do
            {
                var d = _draws[i++];
                BatchX.Blit(batch, d.Texture, d.Dest, d.Source, Encode(d.GroundY - camera.Y), effects: d.Effects);
            }
            while (far is null && i < _draws.Count && _draws[i] is not { Reach: true, Normal: not null });
            batch.End();
        }
        Growth?.DrawBodyGround(batch, GroundRT);
        Staff?.DrawGround(batch, GroundRT);
    }

    /// <summary>
    /// 법선 버퍼(2026-11-22 3D 배경 A): 바닥 조각 법선 → 바닥 y 버퍼와 같은 차례의 그림(법선 있는 벽 = 법선, 없는 것 = 지움). 이번 프레임에 법선이 하나도 없으면 그리지 않는다(빛도 법선을 안 씀).
    /// </summary>
    public void DrawNormals(SpriteBatch batch, Int2 targetSize, Matrix toTarget)
    {
        if (_normalWrite is null || (!_anyNormal && Room is null)) return;
        if (NormalRT is null || NormalRT.Width != targetSize.X || NormalRT.Height != targetSize.Y)
        {
            NormalRT?.Dispose();
            NormalRT = new RenderTarget2D(_device, targetSize.X, targetSize.Y, false, SurfaceFormat.Color, DepthFormat.Depth24, 0, RenderTargetUsage.PreserveContents);
        }
        _device.SetRenderTarget(NormalRT);
        _device.Clear(Color.Transparent);
        DrawRoom(RoomMeshRenderer.Pass.Normal, toTarget, targetSize, 0f);
        Growth?.DrawGrowthSurface(_device, "Normal");
        _normalWrite.Parameters["MatrixTransform"]?.SetValue(toTarget * Ortho(targetSize));
        var write = _normalWrite.Techniques["Write"];
        var erase = _normalWrite.Techniques["Erase"];
        _normalWrite.CurrentTechnique = write;
        batch.Begin(SpriteSortMode.Deferred, BlendState.Opaque, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone, _normalWrite);
        foreach (var (tex, dest) in _floorNormals) batch.Draw(tex, dest, Color.White);
        batch.End();
        batch.Begin(SpriteSortMode.Immediate, BlendState.Opaque, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone, _normalWrite);
        foreach (var d in _draws)
        {
            _normalWrite.CurrentTechnique = d.Unit ? _normalWrite.Techniques[d.Normal is null ? "Unit" : "Body"] : d.Normal is not null ? write : erase;
            _normalWrite.Parameters["FrameUV"]?.SetValue(new Microsoft.Xna.Framework.Vector4(d.Source.Left / (float)d.Texture.Width, d.Source.Top / (float)d.Texture.Height, d.Source.Right / (float)d.Texture.Width, d.Source.Bottom / (float)d.Texture.Height));
            _normalWrite.Parameters["Texel"]?.SetValue(new XnaVector2(1f / d.Texture.Width, 1f / d.Texture.Height));
            if (d.Unit)
            {
                if (d.Normal is not null) _normalWrite.Parameters["BodyTexture"]?.SetValue(d.Normal);
                // xy = 월드 3px에 해당하는 UV, z = 재질, w = 개체별 마모도.
                _normalWrite.Parameters["UnitSurface"]?.SetValue(d.Enemy is not null || d.Hero || d.Cloth || d.Flesh
                    ? new Microsoft.Xna.Framework.Vector4(3f * d.Source.Width / Math.Max(1f, d.Dest.Width) / d.Texture.Width,
                        3f * d.Source.Height / Math.Max(1f, d.Dest.Height) / d.Texture.Height,
                        d.Hero ? 5f : d.Enemy is { } foe ? Material(foe.Def) : d.Flesh ? FleshMaterial : ClothMaterial, d.Enemy is { } worn ? Wear(worn) : 0f)
                    : Microsoft.Xna.Framework.Vector4.Zero);
            }
            BatchX.Blit(batch, d.Unit ? d.Texture : d.Normal ?? d.Texture, d.Dest, d.Source, Color.White, effects: d.Effects);
        }
        batch.End();
        Growth?.DrawBodyNormal(_device);
        Staff?.DrawNormal(_device);
    }

    /// <summary>빛들을 지금 걸린 <c>LightRT</c>(<paramref name="lightSize"/>)에 더한다. <paramref name="toLight"/> = 월드 → LightRT px.</summary>
    public void AddLights(SpriteBatch batch, ReadOnlySpan<PointLight> lights, Int2 lightSize, Matrix toLight,
                          Vector2 camera, Vector2 viewSize, IsoMath iso, Texture2D pixel)
    {
        if (GroundRT is null || _occ is null || lights.Length == 0) return;
        var p = _light.Parameters;
        p["MatrixTransform"]?.SetValue(toLight * Ortho(lightSize));
        p["Camera"]?.SetValue(new XnaVector2(camera.X, camera.Y));
        p["ViewSize"]?.SetValue(new XnaVector2(viewSize.X, viewSize.Y));
        // 가림 지도: 3D 방이면 방 메시 높이 지도(2026-11-29 벽·기둥·석관 실시간 그림자 — 빛줄기 높이와 견줌), 아니면 칸 시야 막힘 지도(막힌 칸은 늘 가림)
        var heights = Room?.Heights;
        p["Iso"]?.SetValue(new Microsoft.Xna.Framework.Vector4(32f * iso.N, iso.H + 16f, iso.N, heights is not null ? Room!.HeightCells : iso.N));
        p["OccHeight"]?.SetValue(heights is not null ? (Room?.HeightMax ?? RoomHeightMap.MaxZ) * RoomHeightMap.ZPx : 0f);
        p["OccFlatHeight"]?.SetValue(FlatLightHeight);
        p["OccSoft"]?.SetValue(OccSoft);
        p["ShadowSoft"]?.SetValue(SoftShadows ? SoftLightRadius : 0f);
        p["ShadowStrength"]?.SetValue(ShadowStrength);
        p["ShadowSkip"]?.SetValue(ShadowSkip);
        p["FloorSkip"]?.SetValue(FloorSkip);
        p["GroundTexture"]?.SetValue(GroundRT);
        p["OccTexture"]?.SetValue(heights ?? _occ);
        var normals = (_anyNormal || Room is not null) && NormalRT is not null;
        p["NormalTexture"]?.SetValue(normals ? NormalRT : GroundRT);
        p["NormalStrength"]?.SetValue(normals ? NormalStrength : 0f);
        p["NormalHeight"]?.SetValue(NormalHeight);
        p["NormalMax"]?.SetValue(NormalMax);
        p["SpecStrength"]?.SetValue(normals ? SpecStrength : 0f);
        _light.CurrentTechnique = _light.Techniques["Light"];
        batch.Begin(SpriteSortMode.Immediate, Add, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone, _light);
        foreach (var light in lights)
        {
            var (pos, radius, color, k, height, lantern) = light;
            p["ShadowStrength"]?.SetValue(lantern ? LanternShadowStrength : ShadowStrength);
            p["SpecLight"]?.SetValue(lantern ? LanternSpecular : light.Gloss);
            var rect = new RectF(pos.X - radius, pos.Y - radius - MathF.Max(LiftMargin, height + 40f), pos.X + radius, pos.Y + radius + 8f);
            p["RectMin"]?.SetValue(new XnaVector2(rect.X0, rect.Y0));
            p["RectSize"]?.SetValue(new XnaVector2(rect.Width, rect.Height));
            p["LightPos"]?.SetValue(new XnaVector2(pos.X, pos.Y));
            p["LightHeight"]?.SetValue(height);
            p["LightRadius"]?.SetValue(radius);
            p["FloorAspect"]?.SetValue(light.FloorAspect);
            p["LightColor"]?.SetValue(new Microsoft.Xna.Framework.Vector3(color.R / 255f * k, color.G / 255f * k, color.B / 255f * k));
            BatchX.Blit(batch, pixel, rect, new Rectangle(0, 0, 1, 1), Color.White);
        }
        batch.End();
    }

    /// <summary>
    /// 유닛 최소 밝기 <paramref name="min"/> 을 몸의 굴곡에 따라 나눠 지금 걸린 타깃에 칠한다(<c>LightAdd.fx</c> UnitFloor, 섞는 방식은 <paramref name="blend"/>).
    /// 이번 프레임에 법선이 없으면 아무것도 안 하고 false.
    /// </summary>
    public bool DrawUnitFloor(SpriteBatch batch, Int2 lightSize, Texture2D pixel, float min, BlendState blend)
    {
        if (NormalRT is null || (!_anyNormal && Room is null)) return false;
        _light.Parameters["MatrixTransform"]?.SetValue(Ortho(lightSize));
        _light.Parameters["NormalTexture"]?.SetValue(NormalRT);
        _light.CurrentTechnique = _light.Techniques["UnitFloor"];
        batch.Begin(SpriteSortMode.Immediate, blend, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone, _light);
        batch.Draw(pixel, new Rectangle(0, 0, lightSize.X, lightSize.Y), new Color(min, min, min, 1f));
        batch.End();
        _light.CurrentTechnique = _light.Techniques["Light"];
        return true;
    }

    // 월드 4px마다 반사하는 빛을 모은다. 두 타깃 모두 간접광 전용이라 직접광과 그림자 해상도는 유지된다.
    public void BounceLight(SpriteBatch batch, RenderTarget2D light, Texture2D albedo, Vector2 camera, Vector2 viewSize, IsoMath iso)
    {
        if (Room?.Heights is not { } heights || GroundRT is null) return;
        int w = ArtScale.Virtual.X / 4, h = ArtScale.Virtual.Y / 4;
        _radiance ??= new RenderTarget2D(_device, w, h, false, SurfaceFormat.HalfVector4, DepthFormat.None);
        _bounce ??= new RenderTarget2D(_device, w, h, false, SurfaceFormat.HalfVector4, DepthFormat.None);
        var p = _light.Parameters;
        p["MatrixTransform"]?.SetValue(Matrix.CreateOrthographicOffCenter(0, w, h, 0, 0, -1));
        p["Camera"]?.SetValue(new XnaVector2(camera.X, camera.Y));
        p["ViewSize"]?.SetValue(new XnaVector2(viewSize.X, viewSize.Y));
        p["Iso"]?.SetValue(new Microsoft.Xna.Framework.Vector4(32f * iso.N, iso.H + 16f, iso.N, Room.HeightCells));
        p["OccHeight"]?.SetValue((Room?.HeightMax ?? RoomHeightMap.MaxZ) * RoomHeightMap.ZPx);
        p["OccTexture"]?.SetValue(heights);
        p["GroundTexture"]?.SetValue(GroundRT);
        p["AlbedoTexture"]?.SetValue(albedo);
        var rect = new Rectangle(0, 0, w, h);
        _device.SetRenderTarget(_radiance);
        _light.CurrentTechnique = _light.Techniques["Radiance"];
        batch.Begin(SpriteSortMode.Immediate, BlendState.Opaque, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, _light);
        batch.Draw(light, rect, Color.White);
        batch.End();

        _device.SetRenderTarget(_bounce);
        _light.CurrentTechnique = _light.Techniques["Bounce"];
        batch.Begin(SpriteSortMode.Immediate, BlendState.Opaque, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, _light);
        batch.Draw(_radiance, rect, Color.White);
        batch.End();
        _device.SetRenderTarget(light);
        batch.Begin(SpriteSortMode.Deferred, Add, SamplerState.LinearClamp);
        batch.Draw(_bounce, new Rectangle(0, 0, light.Width, light.Height), Color.White);
        batch.End();
        _light.CurrentTechnique = _light.Techniques["Light"];
    }

    private static readonly BlendState Multiply = new()
    {
        Name = "ShaderLightMultiply",
        ColorBlendFunction = BlendFunction.Add, ColorSourceBlend = Blend.Zero, ColorDestinationBlend = Blend.SourceColor,
        AlphaBlendFunction = BlendFunction.Add, AlphaSourceBlend = Blend.Zero, AlphaDestinationBlend = Blend.One,
    };

    /// <summary>
    /// 주변광 가림(2026-11-29 사용자 "AO 랑 부드러운 그림자 옵션"): 지금 걸린 <c>LightRT</c>(바탕 + 빛 + 유닛 그림자)에 <c>LightAdd.fx</c> 의 <c>Ao</c> 기법을 곱한다 —
    /// 벽 밑·모서리·기둥·석관 밑동의 바닥이 방 메시 높이 지도로 어두워지고, 방 메시는 바닥과 만나는 밑동만. 주문 빛 그림·바닥 예고 빛은 이 뒤에 더해 가리지 않는다.
    /// <see cref="Ao"/> 가 꺼졌거나 3D 방이 아니면(높이 지도 없음) 아무것도 안 한다.
    /// </summary>
    public void AmbientOcclusion(SpriteBatch batch, Int2 lightSize, Matrix toLight, Vector2 camera, Vector2 viewSize, IsoMath iso, Texture2D pixel, Vector2 hero)
    {
        var heights = Room?.Heights;
        if (!Ao || heights is null || GroundRT is null || _light.Techniques["Ao"] is not { } ao) return;
        var p = _light.Parameters;
        p["MatrixTransform"]?.SetValue(toLight * Ortho(lightSize));
        p["Camera"]?.SetValue(new XnaVector2(camera.X, camera.Y));
        p["ViewSize"]?.SetValue(new XnaVector2(viewSize.X, viewSize.Y));
        p["Iso"]?.SetValue(new Microsoft.Xna.Framework.Vector4(32f * iso.N, iso.H + 16f, iso.N, Room!.HeightCells));
        p["OccHeight"]?.SetValue((Room?.HeightMax ?? RoomHeightMap.MaxZ) * RoomHeightMap.ZPx);
        p["OccTexture"]?.SetValue(heights);
        p["GroundTexture"]?.SetValue(GroundRT);
        p["NormalTexture"]?.SetValue(NormalRT ?? GroundRT);
        p["AoStrength"]?.SetValue(AoStrength);
        p["ShrineFoot"]?.SetValue(new Microsoft.Xna.Framework.Vector3(hero.X, hero.Y, Room?.Sky?.Valley is not null && NormalRT is not null ? 1f : 0f));
        p["AoWall"]?.SetValue(NormalRT is not null ? AoWall : 0f);
        p["AoWallHeight"]?.SetValue(AoWallHeight);
        p["AoTops"]?.SetValue(Room?.Sky is null ? 1f : 0f);   // 층이 진 바깥 바닥은 윗면이 곧 바닥이라 밑동처럼 어둡히지 않는다
        p["AoWide"]?.SetValue(AoWide);
        p["AoCorner"]?.SetValue(NormalRT is not null ? AoCorner : 0f);
        var rect = new RectF(camera.X, camera.Y, camera.X + viewSize.X, camera.Y + viewSize.Y);
        p["RectMin"]?.SetValue(new XnaVector2(rect.X0, rect.Y0));
        p["RectSize"]?.SetValue(new XnaVector2(rect.Width, rect.Height));
        _light.CurrentTechnique = ao;
        batch.Begin(SpriteSortMode.Immediate, Multiply, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone, _light);
        BatchX.Blit(batch, pixel, rect, new Rectangle(0, 0, 1, 1), Color.White);
        batch.End();
        _light.CurrentTechnique = _light.Techniques["Light"];
    }

    // ── 그림자(2026-11-13 사용자 요청 "그림자도 셰이더로 3D 효과") ─────────────

    /// <summary>그림자 진하기 상한(빛이 발밑에 가장 셀 때).</summary>
    public const float ShadowMaxAlpha = 0.6f;

    /// <summary>빛을 먹는 낡은 옷(<c>NormalWrite.fx</c> UnitSurface.z).</summary>
    private const float ClothMaterial = 4f;
    private const float FleshMaterial = 1f;

    // 방어력은 좀비에게도 있으므로 갑옷 여부를 방어력만으로 정하지 않는다.
    private static float Material(EnemyDef def) => def.Id switch
    {
        "mourning_bride" => ClothMaterial,
        "skeleton_captain" or "skeleton_king" => 3f,
        _ => def.Bleeds ? FleshMaterial : 2f,
    };

    internal static float Wear(Enemy enemy) => StableHash.ToUnit(StableHash.Of(enemy.Id.Key, (uint)enemy.SpawnTick));
    /// <summary>높이 0 인 빛(주인공 빛·맵 점 빛)을 그림자 계산에서 볼 높이(px) — 머리 위 횃불쯤.</summary>
    public const float FlatLightHeight = 110f;
    /// <summary>유닛 하나가 그림자를 받는 빛 수 상한.</summary>
    public const int ShadowLightsPerUnit = 2;

    /// <summary>그림자 혼합: dest × (1 − 알파). 알파 채널은 그대로.</summary>
    private static readonly BlendState Darken = new()
    {
        Name = "ShaderShadow",
        ColorBlendFunction = BlendFunction.Add, ColorSourceBlend = Blend.Zero, ColorDestinationBlend = Blend.InverseSourceAlpha,
        AlphaBlendFunction = BlendFunction.Add, AlphaSourceBlend = Blend.Zero, AlphaDestinationBlend = Blend.One,
    };

    // 프레임 경계와 월드 1px의 UV를 정점에 실어 아틀라스별 배치를 유지한다.
    [StructLayout(LayoutKind.Sequential)]
    private readonly struct ShadowVertex(XnaVector2 pos, float height, float alpha, XnaVector2 uv, XnaVector2 step, XnaVector4 bounds) : IVertexType
    {
        public readonly XnaVector4 Position = new(pos, height, alpha);
        public readonly XnaVector4 Tex = new(uv.X, uv.Y, step.X, step.Y);
        public readonly XnaVector4 Bounds = bounds;
        private static readonly VertexDeclaration Declaration = new(
            new VertexElement(0, VertexElementFormat.Vector4, VertexElementUsage.Position, 0),
            new VertexElement(16, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 0),
            new VertexElement(32, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 1));
        VertexDeclaration IVertexType.VertexDeclaration => Declaration;
    }
    private readonly Dictionary<Texture2D, List<ShadowVertex>> _shadowQuads = [];
    private short[] _indices = [];
    private ShadowVertex[] _vbuf = new ShadowVertex[1024];

    /// <summary>0~5층 SpriteBatch 효과: 기본 그리기와 같고 원작 구운 그림자 픽셀만 버린다(<c>SpriteNoShadow.fx</c>).</summary>
    public Effect NoShadowEffect(Matrix toTarget, Int2 targetSize)
    {
        var p = _noShadow.Parameters;
        p["MatrixTransform"]?.SetValue(toTarget * Ortho(targetSize));
        // 실시간 3D 배경 시험판(2026-11-22): 방 메시가 있으면 layerDepth = 발 y ÷ 4096 인 그림에 세로 판 깊이
        p["Depth3D"]?.SetValue(Room is not null ? 1f : 0f);
        if (Room is not null)
        {
            p["IsoH16"]?.SetValue(RoomIso.H + 16f);
            p["IsoN"]?.SetValue((float)RoomIso.N);
            p["FootBias"]?.SetValue(0f);
        }
        return _noShadow;
    }

    private Effect? _mask;

    /// <summary>
    /// 윤곽 판정 세로 판을 앞으로 당기는 양(월드 px, 2026-11-28 사용자 "다리가 가려진 걸로 판단해 다리만 윤곽"): 발 y 아래로 내려온 발끝 픽셀과 아래로 민 테가
    /// 바닥 아래로 들어가 바닥 메시에 가린 것으로 쳐졌다. 벽 뒤 유닛의 발은 벽 앞면보다 벽 두께 이상 뒤라 이만큼 당겨도 벽 가림은 그대로.
    /// </summary>
    public const float OutlineFootBias = 10f;

    /// <summary>
    /// 벽 뒤 윤곽선 몸 그리기(2026-11-27 — <see cref="UnitOutlines"/> 가 3D 방 메시 깊이로 가림 판정): <see cref="NoShadowEffect"/> 와 같은 세로 판 깊이에
    /// 거의 불투명한 픽셀만 남기는 <c>Mask</c> 기법. 본 그리기 효과의 기법을 바꾸지 않게 복제본을 쓴다. 방 메시가 없거나 기법이 없으면 null.
    /// </summary>
    public Effect? OutlineMaskEffect(Matrix toTarget, Int2 targetSize)
    {
        if (Room is null || _noShadow.Techniques["Mask"] is null) return null;
        _mask ??= _noShadow.Clone();
        var p = _mask.Parameters;
        p["MatrixTransform"]?.SetValue(toTarget * Ortho(targetSize));
        p["Depth3D"]?.SetValue(1f);
        p["IsoH16"]?.SetValue(RoomIso.H + 16f);
        p["IsoN"]?.SetValue((float)RoomIso.N);
        p["FootBias"]?.SetValue(OutlineFootBias);
        _mask.CurrentTechnique = _mask.Techniques["Mask"];
        return _mask;
    }

    /// <summary>실시간 3D 배경 시험판(2026-11-22): 이번 프레임의 방 메시(없으면 null) — 바닥 y·법선 버퍼를 메시로 먼저 채운다.</summary>
    public RoomMesh? Room { get; set; }
    public RoomMeshRenderer? RoomRenderer { get; set; }
    public IsoMath RoomIso { get; set; }

    /// <summary>방 메시 패스 하나(지금 걸린 RT — 깊이 지움).</summary>
    private void DrawRoom(RoomMeshRenderer.Pass pass, Matrix toTarget, Int2 size, float cameraY)
    {
        if (Room is null || RoomRenderer is null) return;
        _device.Clear(ClearOptions.DepthBuffer, Color.Transparent, 1f, 0);
        RoomRenderer.Draw(_device, Room, pass, toTarget * Ortho(size), RoomIso, cameraY);
    }

    private const float DropCore = 0.47f, DropHeight = 16f;
    private readonly List<(Texture2D Blot, Vector2 At, Vector2 Half, float Alpha)> _drops = [];

    /// <summary>
    /// 높이 뛴 몸이 바로 아래 바닥을 가리는 그늘. 등불 그림자는 옆으로 누워 몸이 어디로 떨어질지 알려 주지 못한다.
    /// <paramref name="blot"/> 는 가운데가 진한 둥근 얼룩, <paramref name="half"/> 는 화면에서 잰 반지름.
    /// </summary>
    public void AddDrop(Texture2D blot, Vector2 at, Vector2 half, float alpha)
    {
        if (alpha > 0f) _drops.Add((blot, at, half, alpha));
    }

    private void AddDropQuads()
    {
        foreach (var (blot, at, half, alpha) in _drops)
        {
            // 얼룩은 진한 가운데(알파 0.54 이상)만 그늘로 남으므로 그만큼 넓게 편다.
            var spread = half / DropCore;
            var dest = new RectF(at.X - spread.X, at.Y - spread.Y, at.X + spread.X, at.Y + spread.Y);
            var s = new ShapeDraw(blot, new Rectangle(0, 0, blot.Width, blot.Height), dest, new Vector2(at.X, dest.Y1), 1f, false, false, FogShape: false);
            if (!_shadowQuads.TryGetValue(blot, out var list)) _shadowQuads[blot] = list = new List<ShadowVertex>(16);
            // 한 겹의 진하기에는 상한이 있다(UnitShadow.fx). 등불 그림자와 겹쳐도 더 짙게 읽히도록 두 겹으로 나눠 깎는다.
            var layer = 1f - MathF.Sqrt(1f - Math.Clamp(alpha, 0f, 0.94f));
            for (var i = 0; i < 2; i++)
                AddQuad(list, s, new(dest.X0, dest.Y0), new(dest.Width, 0f), new(0f, dest.Height), layer, DropHeight);
        }
    }

    /// <summary>
    /// 지금 걸린 <c>LightRT</c> 에 유닛 그림자를 깎는다(<c>UnitShadow.fx</c>): 그림자를 드리우는 모양(<see cref="ShapeDraw.Caster"/>)마다
    /// 발밑에 가장 세게 닿는 빛 <see cref="ShadowLightsPerUnit"/> 개의 반대쪽으로 눕힌 실루엣.
    /// 숲길은 발바닥에 밀착한 짧은 그림자만 <see cref="AddDrop"/>으로 더한다.
    /// 실루엣: 그림 픽셀 (x, y) → 발 F + 가로 축 × (x − F.x) + 빛 반대 방향 × (F.y − y) × 길이 배율 — 바닥 공간(세로 ×2)에서 계산해 화면으로 되돌린다.
    /// 길이 배율 = 바닥 거리 / 빛 높이(0.3~1.5), 진하기 = 발밑 빛 세기(감쇠 × 밝기) × 0.75(상한 <see cref="ShadowMaxAlpha"/>) × 모양 알파.
    /// </summary>
    public void DrawShadows(IReadOnlyList<ShapeDraw> shapes, ReadOnlySpan<PointLight> lights, Int2 lightSize, Matrix toLight,
                            Vector2 camera, Vector2 viewSize)
    {
        if (GroundRT is null) return;
        foreach (var list in _shadowQuads.Values) list.Clear();
        Span<(float C, int I)> best = stackalloc (float, int)[ShadowLightsPerUnit];
        foreach (var s in shapes)
        {
            if (!s.Caster || s.Alpha <= 0f) continue;
            var foot = s.Foot;
            var raised = s with { Foot = foot - new Vector2(0f, s.Lift) };   // 그림자는 올라선 바닥에 눕힌다

            var n = 0;
            for (var i = 0; i < lights.Length; i++)
            {
                var c = Contribution(lights[i], foot);
                if (c < 0.06f) continue;
                if (n < best.Length) best[n++] = (c, i);
                else
                {
                    var min = 0;
                    for (var k = 1; k < n; k++) if (best[k].C < best[min].C) min = k;
                    if (c > best[min].C) best[min] = (c, i);
                }
            }
            for (var k = 0; k < n; k++)
            {
                var l = lights[best[k].I];
                var v = foot - l.Pos;
                var g = new Vector2(v.X, v.Y * 2f);                               // 바닥 공간(아이소 세로 ×2)
                var len = Math.Clamp(g.Length() / (l.Height > 0f ? MathF.Max(24f, l.Height - s.Lift) : FlatLightHeight), 0.3f, 1.5f);
                AddSilhouette(raised, g, len, MathF.Min(ShadowMaxAlpha, best[k].C * 0.75f) * s.Alpha);
            }
            // 주인공 자신의 허리 등불 그림자(2026-11-29 사용자 "주인공도 내 허리 등불에 의해 그림자가 생기게"): 등불이 몸 바로 옆이라 거리 ÷ 높이로는 길이가 0 에 가깝다 —
            // 등불 반대쪽으로 고정 길이·진하기(HeroLantern.SelfShadowLength·SelfShadowAlpha)로 눕힌다. 다른 유닛 계산(Contribution)에서는 그대로 뺀다
            foreach (var l in lights)
            {
                if (!l.Lantern) continue;
                var v = foot - l.Pos;
                var g = new Vector2(v.X, v.Y * 2f);
                if (g.LengthSquared() < 1f || Vector2.Distance(foot, l.Pos) >= HeroLantern.SelfRadius) continue;
                AddSilhouette(raised, g, HeroLantern.SelfShadowLength, HeroLantern.SelfShadowAlpha * s.Alpha);
            }
        }
        AddDropQuads();

        var p = _shadow.Parameters;
        p["MatrixTransform"]?.SetValue(toLight * Ortho(lightSize));
        p["Camera"]?.SetValue(new XnaVector2(camera.X, camera.Y));
        p["ViewSize"]?.SetValue(new XnaVector2(viewSize.X, viewSize.Y));
        p["GroundTexture"]?.SetValue(GroundRT);
        p["NormalTexture"]?.SetValue(NormalRT ?? GroundRT);
        p["Raised"]?.SetValue((Room?.Walk is not null || Room?.Sky?.Door is not null) && NormalRT is not null ? 1f : 0f);
        _device.BlendState = Darken;
        _device.DepthStencilState = DepthStencilState.None;
        _device.RasterizerState = RasterizerState.CullNone;
        p["Soft"]?.SetValue(SoftShadows ? 1f : 0f);
        foreach (var (tex, list) in _shadowQuads) Flush(tex, list, SamplerState.LinearClamp);
    }

    /// <summary>
    /// 모양 <paramref name="s"/> 를 바닥 공간 방향 <paramref name="away"/>(빛 → 발, 세로 ×2) 쪽으로 <paramref name="len"/> 배 눕힌 실루엣 하나.
    /// 그림 사각형 (x, y) → F + S(w·(x − F.x) + dir·(F.y − y)·len), S = (gx, gy / 2). 가로 축 w: 빛이 앞뒤면 화면 가로 그대로, 옆이면 빛과 직각 쪽 — 몸 두께가 남게.
    /// </summary>
    private void AddSilhouette(in ShapeDraw s, Vector2 away, float len, float alpha)
    {
        var foot = s.Foot;
        var dir = Vector2.Normalize(away);
        var perp = new Vector2(-dir.Y, dir.X);
        if (perp.X < 0f || (perp.X == 0f && perp.Y < 0f)) perp = -perp;
        var w = Vector2.Normalize(new Vector2(MathF.Abs(dir.Y), 0f) + perp * MathF.Abs(dir.X));
        XnaVector2 Map(float x, float y)
        {
            var p = w * (x - foot.X) + dir * ((foot.Y - y) * len);
            return new XnaVector2(foot.X + p.X, foot.Y + p.Y * 0.5f);
        }
        var o = Map(s.Dest.X0, s.Dest.Y0);
        var ax = Map(s.Dest.X1, s.Dest.Y0) - o;
        var ay = Map(s.Dest.X0, s.Dest.Y1) - o;
        if (!_shadowQuads.TryGetValue(s.Texture, out var list)) _shadowQuads[s.Texture] = list = new List<ShadowVertex>(256);
        AddQuad(list, s, o, ax, ay, alpha * s.ShadowOpacity);
    }

    /// <summary>빛 하나가 발 자리에 닿는 세기(감쇠 × 밝기 × 세기) — 발과 거의 같은 자리의 빛(자기 빛)·주인공 자신의 허리 등불은 0.</summary>
    private static float Contribution(in PointLight l, Vector2 foot)
    {
        var d = Vector2.Distance(foot, l.Pos);
        if (d < (l.Lantern ? HeroLantern.SelfRadius : 6f) || l.Radius <= 0f) return 0f;
        var v = Math.Clamp(1f - d / l.Radius, 0f, 1f);
        return v * v * (3f - 2f * v) * l.Intensity * (l.Color.R + l.Color.G + l.Color.B) / (3f * 255f);
    }

    /// <param name="height">0 이상이면 그림의 높이 대신 이 높이로 흐림과 진하기를 정한다.</param>
    private static void AddQuad(List<ShadowVertex> list, in ShapeDraw s, XnaVector2 o, XnaVector2 ax, XnaVector2 ay, float alpha, float height = -1f)
    {
        var tex = s.Texture;
        var src = s.Source;
        var u0 = src.X / (float)tex.Width;
        var v0 = src.Y / (float)tex.Height;
        var u1 = src.Right / (float)tex.Width;
        var v1 = src.Bottom / (float)tex.Height;
        var step = new XnaVector2((u1 - u0) / Math.Max(1f, s.Dest.Width), (v1 - v0) / Math.Max(1f, s.Dest.Height));
        var bounds = new XnaVector4(u0 + 0.5f / tex.Width, v0 + 0.5f / tex.Height, u1 - 0.5f / tex.Width, v1 - 0.5f / tex.Height);
        var top = height >= 0f ? height : s.Foot.Y - s.Dest.Y0;
        var bottom = height >= 0f ? height : s.Foot.Y - s.Dest.Y1;
        list.Add(new(o, top, alpha, new(u0, v0), step, bounds));
        list.Add(new(o + ax, top, alpha, new(u1, v0), step, bounds));
        list.Add(new(o + ay, bottom, alpha, new(u0, v1), step, bounds));
        list.Add(new(o + ax + ay, bottom, alpha, new(u1, v1), step, bounds));
    }

    private void Flush(Texture2D tex, List<ShadowVertex> verts, SamplerState sampler)
    {
        if (verts.Count == 0) return;
        var quads = verts.Count / 4;
        if (_indices.Length < quads * 6)
        {
            var n = Math.Max(quads, _indices.Length / 6 * 2);
            _indices = new short[n * 6];
            for (var q = 0; q < n; q++)
            {
                var b = (short)(q * 4);
                _indices[q * 6] = b; _indices[q * 6 + 1] = (short)(b + 1); _indices[q * 6 + 2] = (short)(b + 2);
                _indices[q * 6 + 3] = (short)(b + 1); _indices[q * 6 + 4] = (short)(b + 3); _indices[q * 6 + 5] = (short)(b + 2);
            }
        }
        if (_vbuf.Length < verts.Count) _vbuf = new ShadowVertex[Math.Max(verts.Count, _vbuf.Length * 2)];
        verts.CopyTo(_vbuf);
        _shadow.Parameters["SpriteTexture"]?.SetValue(tex);
        _device.SamplerStates[0] = sampler;
        foreach (var pass in _shadow.CurrentTechnique.Passes)
        {
            pass.Apply();
            _device.Textures[0] = tex;
            _device.Textures[1] = GroundRT;
            _device.DrawUserIndexedPrimitives(PrimitiveType.TriangleList, _vbuf, 0, verts.Count, _indices, 0, quads * 2);
        }
    }

    /// <summary>카메라 기준 바닥 y → 정점 색 RG(16비트).</summary>
    public static Color Encode(float relY)
    {
        var u = (int)Math.Clamp(MathF.Round((relY + GroundOffset) * GroundScale), 0f, 65535f);
        return new Color(u >> 8, u & 255, 0, 255);
    }

    private static Matrix Ortho(Int2 size) => Matrix.CreateOrthographicOffCenter(0, size.X, size.Y, 0, 0, -1);

    public void Dispose()
    {
        GroundRT?.Dispose();
        NormalRT?.Dispose();
        _radiance?.Dispose();
        _bounce?.Dispose();
        _normalWrite?.Dispose();
        _occ?.Dispose();
        _ground.Dispose();
        _light.Dispose();
        _mask?.Dispose();
        _noShadow.Dispose();
        _shadow.Dispose();
    }
}
