using System.Runtime.InteropServices;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;
using XnaVector4 = Microsoft.Xna.Framework.Vector4;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 드라이아이스처럼 바닥에 깔려 밖으로 기어 나가는 냉기 안개(2026-12-24 사용자 "추워 보이게", "드라이아이스 냉기 느낌").
/// 아이스 블라스트가 터진 자리와 글레이셜 스파이크·프로스트 노바의 가시가 솟은 자리마다 <see cref="Puff"/> 를 하나씩 흘린다(<see cref="IceCrystalArt.Fog"/>).
/// 덩이를 따로 그리면 둥근 연기 얼룩이 겹쳐 보이므로, 한 장(<see cref="Field"/>)에 모아 이은 다음 셰이더가 낮은 두께를 훑어 그린다(<c>ColdFog.fx</c>).
/// 덩이의 자리·크기·짙기는 나이의 함수라 멈추면 멈추고, 시뮬레이션과 무관하다. 셰이더를 못 읽으면 안개 없이 그린다.
/// </summary>
public sealed class ColdFog : IDisposable
{
    /// <summary>안개를 모으는 그림·뭉갠 빛 지도의 축소 배율(월드 px 기준), 동시에 그릴 덩이 수.</summary>
    public const int Div = 2, LightDiv = 16, Capacity = 720;
    /// <summary>훑기 시작하는 높이의 한도(월드 px). 이보다 높은 몸통은 잠기지 않는다.</summary>
    private const float MaxTop = 34f;

    /// <summary>
    /// 한 자리에서 흘러나온 안개. <paramref name="Radius"/> = 다 퍼졌을 때 반지름(월드 px, 바닥 2:1), <paramref name="Drift"/> = 끝까지 밀려나는 거리,
    /// <paramref name="Thick"/> = 두께(월드 px), <paramref name="Strength"/> = 짙기, <paramref name="Age"/>·<paramref name="Life"/> = 초.
    /// </summary>
    public readonly record struct Puff(Vector2 At, float Radius, Vector2 Drift, float Thick, float Strength, float Age, float Life);

    /// <summary>
    /// 가시 하나의 몸에서 배어 나와 타고 흘러내리는 김(2026-12-24 사용자 "가시에서 냉기 안개가 나오는 듯한 느낌"). <paramref name="Foot"/> = 밑동(월드 px), <paramref name="Rise"/> = 밑동 → 끝,
    /// <paramref name="Width"/> = 밑동의 반폭(월드 px), <paramref name="Top"/> = 김이 남은 높이(1 = 끝까지, 부러지면 내려앉는다), <paramref name="Strength"/> = 짙기.
    /// </summary>
    public readonly record struct Vapor(Vector2 Foot, Vector2 Rise, float Width, float Top, float Strength);

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct FogVertex(XnaVector3 position, XnaVector4 shape, XnaVector4 flow) : IVertexType
    {
        public XnaVector3 Position = position;
        public XnaVector4 Shape = shape;
        public XnaVector4 Flow = flow;

        public static readonly VertexDeclaration Declaration = new(
            new VertexElement(0, VertexElementFormat.Vector3, VertexElementUsage.Position, 0),
            new VertexElement(12, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 0),
            new VertexElement(28, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 1));

        readonly VertexDeclaration IVertexType.VertexDeclaration => Declaration;
    }

    private readonly GraphicsDevice _device;
    private readonly Effect _fx;
    private readonly Texture3D _noise;
    private readonly FogVertex[] _verts = new FogVertex[Capacity * 6];
    private RenderTarget2D? _field, _soft;
    private bool _filled;

    private ColdFog(GraphicsDevice device, Effect fx, Texture3D noise) => (_device, _fx, _noise) = (device, fx, noise);

    /// <summary>이번 프레임에 모은 안개(xy = 밀려난 거리, z = 두께, w = 짙기 — 짙기를 곱한 값). 안개가 없으면 null.</summary>
    public Texture2D? Field => _filled ? _field : null;

    public static ColdFog? TryLoad(GraphicsDevice device, Texture3D? noise, IAppLog log)
    {
        if (noise is null) return null;
        try
        {
            var fx = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "ColdFog.mgfxo")));
            log.Info("COLDFOG shader=on");
            return new ColdFog(device, fx, noise);
        }
        catch (Exception e)
        {
            log.Info($"COLDFOG shader=off reason=\"{e.GetType().Name}: {e.Message}\"");
            return null;
        }
    }

    private static float Smooth(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    /// <summary>
    /// 모은 덩이를 <paramref name="target"/> 에 그린다(빛 곱한 뒤, 바닥 서리 위·투사체와 결정 아래). 끝나면 <paramref name="target"/> 가 걸린 채다.
    /// <paramref name="ground"/> = 바닥 y 버퍼, <paramref name="light"/> = 빛 지도, <paramref name="time"/> = 스테이지 초(보간 포함).
    /// </summary>
    public void Draw(IReadOnlyList<Puff> puffs, RenderTarget2D target, Matrix toTarget, Texture2D? ground, Texture2D light, Vector2 camera, Vector2 viewSize, float time)
    {
        _filled = false;
        var count = 0;
        Vector2 min = new(float.MaxValue), max = new(float.MinValue);
        var top = 0f;
        foreach (var f in puffs)
        {
            if (count + 6 > _verts.Length) break;
            var k = f.Age / f.Life;
            if (k is <= 0f or >= 1f) continue;
            // 처음엔 왈칵 쏟아지고 갈수록 느리게 긴다. 찬 공기라 퍼지면서 낮아진다
            var spread = 1f - MathF.Pow(1f - k, 2.6f);
            var radius = f.Radius * (0.42f + 0.58f * spread);
            var thick = f.Thick * Smooth(f.Age / 0.16f) * (1f - 0.45f * spread);
            var density = f.Strength * Smooth(f.Age / 0.12f) * (1f - Smooth((k - 0.38f) / 0.62f));
            if (density < 0.004f) continue;
            var moved = f.Drift * spread;
            var c = f.At + moved;
            var half = new Vector2(radius, radius * 0.5f);
            if (c.X + half.X < camera.X || c.X - half.X > camera.X + viewSize.X || c.Y + half.Y < camera.Y || c.Y - half.Y > camera.Y + viewSize.Y + MaxTop) continue;
            min = Vector2.Min(min, c - half);
            max = Vector2.Max(max, c + half);
            top = MathF.Max(top, thick);
            Quad(ref count, c - half, c + half, new XnaVector4(0.42f * f.Radius / radius, density, 0f, 0f), new XnaVector4(moved.X, moved.Y, thick, radius));
        }
        if (count == 0) return;

        Fit(ref _field, viewSize / Div);
        Fit(ref _soft, viewSize / LightDiv);
        var p = _fx.Parameters;
        p["MatrixTransform"].SetValue(Matrix.CreateOrthographicOffCenter(camera.X, camera.X + viewSize.X, camera.Y + viewSize.Y, camera.Y, 0, -1));
        p["Camera"].SetValue(camera.ToXna());
        p["ViewSize"].SetValue(viewSize.ToXna());
        _device.SetRenderTarget(_field);
        _device.Clear(Color.Transparent);
        Render("Field", _verts, count, Add);
        _filled = true;

        p["LightTexture"].SetValue(light);
        _device.SetRenderTarget(_soft);
        count = 0;
        Quad(ref count, camera, camera + viewSize, default, default);
        Render("Soften", _verts, count, BlendState.Opaque);

        _device.SetRenderTarget(target);
        top = Math.Min(MaxTop, top * 1.35f);   // 뭉게뭉게한 언덕은 덩이 두께보다 조금 높다
        min = Vector2.Max(min - new Vector2(0f, top), camera);
        max = Vector2.Min(max, camera + viewSize);
        if (min.X >= max.X || min.Y >= max.Y) return;
        p["MatrixTransform"].SetValue(toTarget * Matrix.CreateOrthographicOffCenter(0, target.Width, target.Height, 0, 0, -1));
        p["Time"].SetValue(time);
        p["Top"].SetValue(top);
        p["Occlude"].SetValue(ground is null ? 0f : 1f);
        p["FieldTexture"].SetValue(_field);
        if (ground is not null) p["GroundTexture"].SetValue(ground);
        p["LightTexture"].SetValue(_soft);
        p["NoiseVolume"].SetValue(_noise);
        count = 0;
        Quad(ref count, min, max, default, default);
        Render("Fog", _verts, count, BlendState.AlphaBlend);
    }

    /// <summary>
    /// 가시 몸의 김을 결정 위에 그린다. 뭉갠 빛 지도를 같이 쓰므로 같은 프레임의 <see cref="Draw"/> 다음에 부른다(바닥 안개가 없으면 그리지 않는다).
    /// </summary>
    public void DrawVapors(IReadOnlyList<Vapor> vapors, RenderTarget2D target, Matrix toTarget, Texture2D? ground, Vector2 camera, Vector2 viewSize, float time)
    {
        if (!_filled) return;
        const float under = 0.22f, over = 1.06f;   // 밑동 아래로 번지는 몫, 끝 위로 남기는 몫
        ReadOnlySpan<(float X, float Y)> corners = [(-1, under), (1, under), (1, over), (-1, under), (1, over), (-1, over)];
        var count = 0;
        foreach (var f in vapors)
        {
            if (count + 6 > _verts.Length) break;
            if (f.Strength < 0.01f || f.Top <= 0.02f) continue;
            var half = f.Width + 11f + 0.20f * f.Rise.Length();
            var hang = 0.38f * f.Rise.X;   // 기운 가시의 김은 몸을 따라 눕지 않고 끝에서 곧장 아래로 떨어진다
            Vector2 tip = f.Foot + f.Rise, min = Vector2.Min(f.Foot, tip) - new Vector2(half), max = Vector2.Max(f.Foot, tip) + new Vector2(half);   // hang 은 half 안쪽이다
            if (max.X < camera.X || min.X > camera.X + viewSize.X || max.Y < camera.Y || min.Y > camera.Y + viewSize.Y) continue;
            foreach (var (x, y) in corners)
            {
                var v = y == under ? -under : over;
                var at = f.Foot + f.Rise * v + new Vector2(x * half + hang * (1f - v), 0f);
                _verts[count++] = new FogVertex(new XnaVector3(at.X, at.Y, 0f), new XnaVector4(x, v, half, f.Strength), new XnaVector4(f.Width, f.Foot.Y, f.Top, hang));
            }
        }
        if (count == 0) return;
        var p = _fx.Parameters;
        p["MatrixTransform"].SetValue(toTarget * Matrix.CreateOrthographicOffCenter(0, target.Width, target.Height, 0, 0, -1));
        p["Camera"].SetValue(camera.ToXna());
        p["ViewSize"].SetValue(viewSize.ToXna());
        p["Time"].SetValue(time);
        p["Occlude"].SetValue(ground is null ? 0f : 1f);
        if (ground is not null) p["GroundTexture"].SetValue(ground);
        p["LightTexture"].SetValue(_soft);
        p["NoiseVolume"].SetValue(_noise);
        Render("Vapor", _verts, count, BlendState.AlphaBlend);
    }

    private void Fit(ref RenderTarget2D? rt, Vector2 size)
    {
        int w = Math.Max(1, (int)MathF.Ceiling(size.X)), h = Math.Max(1, (int)MathF.Ceiling(size.Y));
        if (rt is not null && rt.Width == w && rt.Height == h) return;
        rt?.Dispose();
        rt = new RenderTarget2D(_device, w, h, false, SurfaceFormat.HalfVector4, DepthFormat.None, 0, RenderTargetUsage.DiscardContents);
    }

    private static readonly BlendState Add = new()
    {
        ColorSourceBlend = Blend.One, ColorDestinationBlend = Blend.One, AlphaSourceBlend = Blend.One, AlphaDestinationBlend = Blend.One,
    };

    // shape.x = 부푼 배율, shape.y = 짙기 — 자리(-1..1)는 꼭짓점마다 채운다
    private void Quad(ref int count, Vector2 min, Vector2 max, XnaVector4 shape, XnaVector4 flow)
    {
        ReadOnlySpan<(float X, float Y)> corners = [(-1, -1), (1, -1), (1, 1), (-1, -1), (1, 1), (-1, 1)];
        foreach (var (x, y) in corners)
            _verts[count++] = new FogVertex(new XnaVector3(x < 0 ? min.X : max.X, y < 0 ? min.Y : max.Y, 0f), new XnaVector4(x, y, shape.X, shape.Y), flow);
    }

    private void Render(string technique, FogVertex[] verts, int count, BlendState blend)
    {
        _device.BlendState = blend;
        _device.DepthStencilState = DepthStencilState.None;
        _device.RasterizerState = RasterizerState.CullNone;
        _fx.CurrentTechnique = _fx.Techniques[technique];
        foreach (var pass in _fx.CurrentTechnique.Passes)
        {
            pass.Apply();
            _device.DrawUserPrimitives(PrimitiveType.TriangleList, verts, 0, count / 3);
        }
    }

    public void Dispose()
    {
        _fx.Dispose();
        _field?.Dispose();
        _soft?.Dispose();
    }
}
