using System.Globalization;
using DiabloDefenceRemastered.Core.Art;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;
using Rectangle = Microsoft.Xna.Framework.Rectangle;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 빛줄기·떠다니는 먼지(2026-11-29 사용자 "빛줄기 떠다니는 먼지 적용하자" — 3D 방, 방 메시 높이 지도가 있을 때만, <c>VolumeLight.fx</c>).
/// <list type="number">
/// <item>빛줄기: <c>WorldRT</c> 의 1/<see cref="Div"/> 타깃에 고른 빛마다 공기 기둥 산란(높이 지도 가림 × 흐르는 안개 무늬)을 더하고, <c>WorldRT</c> 에 선형으로 늘려 더한다 —
/// 기둥·벽 사이로 새는 빛이 옅은 줄무늬로 공기에 남는다. 빛 지도를 곱한 뒤·7층 발광과 블룸 앞이라 블룸도 함께 번진다.</item>
/// <item>먼지: 화면 둘레에 <see cref="MoteCount"/> 알이 월드에 붙어 천천히 떠다닌다(시간만의 함수 — 상태 없음, 멈추면 멈춤). 알마다 빛 목록으로 받은 빛(3D 거리 감쇠)을 CPU 에서 세어
/// 빛 가까운 알만 그 색으로 보인다. 그 자리 바닥 y 가 보이는 면보다 뒤면 셰이더가 버린다(벽 뒤 먼지).</item>
/// </list>
/// 셰이더를 못 읽으면 null(효과 없음).
/// </summary>
public sealed class LightShafts : IDisposable
{
    /// <summary>빛줄기 타깃 축소 배율(<c>WorldRT</c> 기준).</summary>
    public const int Div = 4;
    /// <summary>공기 기둥 꼭대기·짙기 높이(월드 px — 벽 높이 160 의 아래쪽이 짙다).</summary>
    public const float FogTop = 150f, FogFall = 70f;
    /// <summary>빛줄기 세기(빛 색 × 세기에 곱함). 주인공 등불은 화면 가운데를 뿌옇게 덮지 않게 더 약하게.</summary>
    public const float ShaftStrength = 1.4f, LanternShaftStrength = 0.3f;
    /// <summary>먼지 알 수·떠 있는 높이(월드 px)·크기(월드 px)·밝기.</summary>
    public const int MoteCount = 260;
    public const float MoteMinHeight = 6f, MoteMaxHeight = 130f, MoteMinSize = 2f, MoteMaxSize = 4.2f, MoteBrightness = 2.6f;
    /// <summary>먼지가 화면 밖으로 이어지는 여유(월드 px — 이만큼 넓은 판에서 돌아 들어온다).</summary>
    public const float MoteMargin = 64f;

    private readonly GraphicsDevice _device;
    private readonly Effect _effect;
    private readonly Mote[] _motes;
    private readonly Texture2D _dot;
    private RenderTarget2D? _rt;

    // 상대 좌표는 방 중심에서의 거리. 벽 옆의 채광은 석상과 매장실 앞을 비춘다.
    private readonly record struct Opening(float X, float Y, float Radius, float Power, float AirPower = 0f);
    private static readonly Opening[] Openings =
    [
        new(0f, 0f, 82f, 1f, AirPower: 0.72f), new(-0.39f, -0.20f, 51f, 0.68f), new(0.34f, -0.28f, 63f, 0.78f),
        new(-0.39f, 0.29f, 60f, 0.76f), new(0.15f, 0.54f, 52f, 0.64f),
    ];
    /// <summary>바깥 방에는 천장 틈이 없다(달빛은 <see cref="Moonlight"/>).</summary>
    internal bool Outdoors { get; set; }
    /// <summary>지금 방의 불빛이 공기에 번지는 정도의 배율(<see cref="RoomSky.Shafts"/>).</summary>
    internal float Haze { get; set; } = 1f;
    /// <summary>지금 방의 높이 지도 값 1 의 높이(하위 칸).</summary>
    internal float HeightMax { get; set; } = RoomHeightMap.MaxZ;
    private static readonly Opening[] VaultOpenings =
    [
        new(-.113f,.16f,180,1.12f,1.00f),
        new(-.30f,-.206f,142,1.0f,.72f), new(.36f,-.26f,119,.88f,.70f),
        new(-.38f,.31f,128,.84f,.62f), new(.25f,.41f,128,.84f,.62f),
        new(-.06f,-.61f,112,.74f,.55f), new(.64f,.015f,97,.72f,.55f), new(-.65f,.008f,102,.70f,.55f),
    ];
    private int _floor;
    private float _vaultTime;

    internal void SetVault(int floor, float time)
    {
        _floor = floor;
        _vaultTime = time;
    }
    private const float SkySlope = 0.48f, SkyHeight = 310f;
    private Vector2 _roomCenter, _roomRadius;

    private readonly record struct Mote(Vector2 Origin, Vector2 Drift, float Height, float Size, float Phase, float Twinkle);

    private static readonly BlendState Add = new()
    {
        Name = "LightShaftsAdd",
        ColorBlendFunction = BlendFunction.Add, ColorSourceBlend = Blend.One, ColorDestinationBlend = Blend.One,
        AlphaBlendFunction = BlendFunction.Add, AlphaSourceBlend = Blend.Zero, AlphaDestinationBlend = Blend.One,
    };

    private LightShafts(GraphicsDevice device, Effect effect)
    {
        _device = device;
        _effect = effect;
        // 먼지 점(16², 가운데 밝은 둥근 점 — 빛 텍스처 256² 를 몇 px 로 줄이면 밉맵이 없어 반짝거렸다)
        const int n = 16;
        var px = new Color[n * n];
        for (var y = 0; y < n; y++)
            for (var x = 0; x < n; x++)
            {
                var d = Math.Clamp(1f - new Vector2(x + 0.5f - n / 2f, y + 0.5f - n / 2f).Length() / (n / 2f), 0f, 1f);
                var a = d * d * (3f - 2f * d);
                px[y * n + x] = new Color(a, a, a, a);
            }
        _dot = new Texture2D(device, n, n, false, SurfaceFormat.Color);
        _dot.SetData(px);
        var rng = new Random(0x5eed);   // 그리기 전용 — 시뮬레이션 씨앗과 무관
        float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        _motes = new Mote[MoteCount];
        for (var i = 0; i < MoteCount; i++)
        {
            var angle = R(0f, MathF.Tau);
            _motes[i] = new Mote(new Vector2(R(0f, 4096f), R(0f, 4096f)), new Vector2(MathF.Cos(angle), MathF.Sin(angle) * 0.5f) * R(2f, 7f),
                                 R(MoteMinHeight, MoteMaxHeight), R(MoteMinSize, MoteMaxSize), R(0f, MathF.Tau), R(0.6f, 1.8f));
        }
    }

    public static LightShafts? TryLoad(GraphicsDevice device, IAppLog log)
    {
        try
        {
            var effect = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "VolumeLight.mgfxo")));
            log.Info("SHAFTS shader=on");
            return new LightShafts(device, effect);
        }
        catch (Exception e)
        {
            log.Info(string.Create(CultureInfo.InvariantCulture, $"SHAFTS shader=off reason=\"{e.GetType().Name}: {e.Message}\""));
            return null;
        }
    }

    private static Matrix Ortho(int w, int h) => Matrix.CreateOrthographicOffCenter(0, w, h, 0, 0, -1);

    private void Common(Vector2 camera, Vector2 viewSize, RenderTarget2D ground, float time)
    {
        var p = _effect.Parameters;
        p["Camera"]?.SetValue(new XnaVector2(camera.X, camera.Y));
        p["ViewSize"]?.SetValue(new XnaVector2(viewSize.X, viewSize.Y));
        p["GroundTexture"]?.SetValue(ground);
        p["Time"]?.SetValue(time);
    }

    private Vector2 Foot(Opening o) => _roomCenter + _roomRadius * new Vector2(o.X, o.Y);

    private void SetRoom(IsoMath iso, Texture2D heights, int heightCells)
    {
        _roomRadius = new Vector2(32f * iso.N, 16f * iso.N);
        _roomCenter = _roomRadius + new Vector2(0f, iso.H);
        var p = _effect.Parameters;
        p["Iso"]?.SetValue(new Microsoft.Xna.Framework.Vector4(32f * iso.N, iso.H + 16f, iso.N, heightCells));
        p["OccHeight"]?.SetValue(HeightMax * RoomHeightMap.ZPx);
        p["OccTexture"]?.SetValue(heights);
        p["SkySlope"]?.SetValue(SkySlope);
        p["SkyHeight"]?.SetValue(SkyHeight);
    }

    // 빛 지도에는 원래 해상도로 빛이 닿은 면만 그린다. 공기 산란은 뒤에서 기존 빛줄기 타깃에 더한다.
    public void DrawSkylight(SpriteBatch batch, Matrix toLight, Int2 size, Vector2 camera, Vector2 viewSize, IsoMath iso,
                             Texture2D heights, int heightCells, RenderTarget2D ground, Texture2D pixel)
    {
        Common(camera, viewSize, ground, _vaultTime);
        SetRoom(iso, heights, heightCells);
        _effect.Parameters["MatrixTransform"]?.SetValue(toLight * Ortho(size.X, size.Y));
        DrawOpenings(batch, pixel, camera, viewSize, air: false);
    }

    private void DrawOpenings(SpriteBatch batch, Texture2D pixel, Vector2 camera, Vector2 viewSize, bool air)
    {
        _effect.CurrentTechnique = _effect.Techniques[air ? "SkyAir" : "SkySurface"];
        var p = _effect.Parameters;
        batch.Begin(SpriteSortMode.Immediate, Add, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone, _effect);
        p["FloorIndex"]?.SetValue((float)_floor);
        foreach (var opening in Outdoors ? [] : _floor == 0 ? Openings : VaultOpenings)
        {
            var power = air ? opening.AirPower : opening.Power;
            if (power <= 0f) continue;
            var foot = Foot(opening);
            var r = opening.Radius;
            var rect = new RectF(foot.X - SkyHeight * SkySlope - r * 1.4f, foot.Y - SkyHeight - r, foot.X + r * 1.4f, foot.Y + r);
            if (rect.X1 < camera.X || rect.X0 > camera.X + viewSize.X || rect.Y1 < camera.Y || rect.Y0 > camera.Y + viewSize.Y) continue;
            p["Sky"]?.SetValue(new Microsoft.Xna.Framework.Vector4(foot.X, foot.Y, r, power));
            BatchX.Blit(batch, pixel, rect, new Rectangle(0, 0, 1, 1), Color.White);
        }
        batch.End();
    }

    /// <summary>
    /// 빛줄기를 <paramref name="world"/> 에 더한다(끝나면 <paramref name="world"/> 가 걸린 채). <paramref name="heights"/> = 방 높이 지도(<see cref="RoomMesh.Heights"/>),
    /// <paramref name="flatHeight"/> = 높이 0 인 빛을 볼 높이(월드 px).
    /// </summary>
    public void DrawShafts(SpriteBatch batch, RenderTarget2D world, ReadOnlySpan<PointLight> lights, Vector2 camera, Vector2 viewSize,
                           IsoMath iso, Texture2D heights, int heightCells, RenderTarget2D ground, Texture2D pixel, float time, float flatHeight, Texture2D visibility)
    {
        int w = Math.Max(1, world.Width / Div), h = Math.Max(1, world.Height / Div);
        if (_rt is null || _rt.Width != w || _rt.Height != h)
        {
            _rt?.Dispose();
            _rt = new RenderTarget2D(_device, w, h, false, SurfaceFormat.HalfVector4, DepthFormat.None, 0, RenderTargetUsage.DiscardContents);
        }
        Common(camera, viewSize, ground, time);
        var p = _effect.Parameters;
        p["MatrixTransform"]?.SetValue(Matrix.CreateTranslation(-camera.X, -camera.Y, 0f) * Matrix.CreateScale(w / viewSize.X, h / viewSize.Y, 1f) * Ortho(w, h));
        SetRoom(iso, heights, heightCells);
        p["OccSoft"]?.SetValue(ShaderLight.OccSoft);
        p["FogTop"]?.SetValue(FogTop);
        p["FogFall"]?.SetValue(FogFall);
        _device.SetRenderTarget(_rt);
        _device.Clear(Color.Black);
        p["LightTexture"]?.SetValue(visibility);
        DrawOpenings(batch, pixel, camera, viewSize, air: true);
        _effect.CurrentTechnique = _effect.Techniques["Shaft"];
        batch.Begin(SpriteSortMode.Immediate, Add, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone, _effect);
        foreach (var (pos, radius, color, k, height, lantern) in lights)
        {
            var strength = k * (lantern ? LanternShaftStrength : ShaftStrength) * Haze;
            if (strength <= 0.01f || radius <= 1f) continue;
            // 바닥 반경 + 위로 공기 기둥만큼(화면에서 공기 점은 바닥 자리보다 높이만큼 위)
            var rect = new RectF(pos.X - radius, pos.Y - radius - FogTop, pos.X + radius, pos.Y + radius);
            p["RectMin"]?.SetValue(new XnaVector2(rect.X0, rect.Y0));
            p["RectSize"]?.SetValue(new XnaVector2(rect.Width, rect.Height));
            p["LightPos"]?.SetValue(new XnaVector2(pos.X, pos.Y));
            p["LightHeight"]?.SetValue(height > 0f ? height : flatHeight);
            p["LightRadius"]?.SetValue(radius);
            p["LightColor"]?.SetValue(new Microsoft.Xna.Framework.Vector3(color.R / 255f * strength, color.G / 255f * strength, color.B / 255f * strength));
            BatchX.Blit(batch, pixel, rect, new Rectangle(0, 0, 1, 1), Color.White);
        }
        batch.End();

        _device.SetRenderTarget(world);
        batch.Begin(SpriteSortMode.Deferred, Add, SamplerState.LinearClamp);
        batch.Draw(_rt, new Rectangle(0, 0, world.Width, world.Height), Color.White);
        batch.End();
    }

    /// <summary>
    /// 먼지를 지금 걸린 타깃(<c>WorldRT</c>)에 더한다. <paramref name="toTarget"/> = 월드 → 타깃 px.
    /// </summary>
    public void DrawMotes(SpriteBatch batch, Matrix toTarget, Int2 targetSize, ReadOnlySpan<PointLight> lights, Vector2 camera, Vector2 viewSize,
                          RenderTarget2D ground, float time, float flatHeight, RoomReactions reactions)
    {
        var dot = _dot;
        Common(camera, viewSize, ground, time);
        var p = _effect.Parameters;
        p["MatrixTransform"]?.SetValue(toTarget * Ortho(targetSize.X, targetSize.Y));
        p["MoteHeightScale"]?.SetValue(MoteMaxHeight);
        _effect.CurrentTechnique = _effect.Techniques["Mote"];
        var span = viewSize + new Vector2(MoteMargin * 2f, MoteMargin * 2f + MoteMaxHeight);
        var origin = camera - new Vector2(MoteMargin, MoteMargin);
        var src = new Rectangle(0, 0, dot.Width, dot.Height);
        batch.Begin(SpriteSortMode.Deferred, Add, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, _effect);
        foreach (var m in _motes)
        {
            // 월드에 붙은 자리: 흐름 + 느린 흔들림, 카메라 둘레 판으로 감아 돈다
            var raw = m.Origin + m.Drift * time + new Vector2(MathF.Sin(time * 0.7f + m.Phase) * 6f, MathF.Cos(time * 0.55f + m.Phase) * 3f);
            var g = origin + new Vector2(Wrap(raw.X - origin.X, span.X), Wrap(raw.Y - origin.Y, span.Y));
            var gust = reactions.Gust(g, time);
            g += new Vector2(22f * gust.X, 11f * gust.Y);
            var hgt = Math.Clamp(m.Height + MathF.Sin(time * 0.4f + m.Phase * 1.3f) * 8f, 0f, MoteMaxHeight);
            float r = 0f, gc = 0f, b = 0f;
            foreach (var opening in Openings)
            {
                if (opening.AirPower <= 0f || Outdoors) continue;
                var offset = (g + new Vector2(hgt * SkySlope, 0f) - Foot(opening)) / opening.Radius;
                var v = MathF.Max(0f, 1f - offset.X * offset.X - 4f * offset.Y * offset.Y) * opening.AirPower;
                r += v * 0.20f; gc += v * 0.28f; b += v * 0.38f;
            }
            foreach (var (pos, radius, color, k, height, _) in lights)
            {
                var lh = height > 0f ? height : flatHeight;
                var d = new Vector3(pos.X - g.X, pos.Y - g.Y, lh - hgt).Length();
                var v = 1f - d / radius;
                if (v <= 0f) continue;
                var fall = v * v * k;
                r += color.R / 255f * fall;
                gc += color.G / 255f * fall;
                b += color.B / 255f * fall;
            }
            var tw = MoteBrightness * (0.55f + 0.45f * MathF.Sin(time * m.Twinkle + m.Phase));
            r = MathF.Min(1f, r * tw); gc = MathF.Min(1f, gc * tw); b = MathF.Min(1f, b * tw);
            if (r + gc + b < 0.03f) continue;
            var c = new Vector2(g.X, g.Y - hgt);
            var half = m.Size * 0.5f;
            BatchX.Blit(batch, dot, new RectF(c.X - half, c.Y - half, c.X + half, c.Y + half), src, new Color(r, gc, b, hgt / MoteMaxHeight));
        }
        batch.End();
    }

    private static float Wrap(float v, float n) => v - MathF.Floor(v / n) * n;

    public void Dispose()
    {
        _rt?.Dispose();
        _dot.Dispose();
        _effect.Dispose();
    }
}
