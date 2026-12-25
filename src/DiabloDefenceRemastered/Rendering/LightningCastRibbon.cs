using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>엔진이 만든 번개 경로에 발광 재질을 입히는 리본 메시. 시전 전체를 한 장의 그림으로 바꾸지 않는다.</summary>
public sealed class LightningCastRibbon : IDisposable
{
    public const string MaterialFile = "own/effects/cast_lightning_filament.png";
    private VertexPositionColorTexture[] _vertices = new VertexPositionColorTexture[4096];
    private int _count;
    private Texture2D? _texture;
    private BasicEffect? _effect;

    public void Clear()
    {
        _count = 0;
        _texture = null;
    }

    /// <summary>길이를 따라 UV를 잇고 꺾인 이음새는 마이터로 연결한다. 시전 전류는 발 깊이를 넣어 3D 방과 맞물린다.</summary>
    public void Add(ReadOnlySpan<Vector2> points, ReadOnlySpan<float> widths, Texture2D texture, float alpha, uint seed, float footY = 0f, bool groundPlane = false, float depthLift = 0f, Color? tint = null, float widthScale = 1f, bool fadeEnds = true, ReadOnlySpan<float> pointLifts = default, bool stretchTexture = false)
    {
        if (!pointLifts.IsEmpty && pointLifts.Length != points.Length) return;
        if (points.Length < 2 || points.Length > 65 || widths.Length != points.Length - 1 || alpha <= 0f) return;
        _texture = texture;
        var needed = _count + (points.Length - 1) * 6;
        if (needed > _vertices.Length) Array.Resize(ref _vertices, Math.Max(needed, _vertices.Length * 2));
        Span<Vector2> left = stackalloc Vector2[65];
        Span<Vector2> right = stackalloc Vector2[65];
        Span<float> u = stackalloc float[65];
        var distance = StableHash.ToUnit(StableHash.Of(seed, 89u));
        var closed = points.Length > 2 && Vector2.DistanceSquared(points[0], points[^1]) < 1e-6f;
        for (var i = 0; i < points.Length; i++)
        {
            var before = i > 0 ? points[i] - points[i - 1] : closed ? points[0] - points[^2] : points[1] - points[0];
            var after = i + 1 < points.Length ? points[i + 1] - points[i] : closed ? points[1] - points[0] : before;
            before /= MathF.Max(before.Length(), 1e-4f);
            after /= MathF.Max(after.Length(), 1e-4f);
            var n0 = new Vector2(-before.Y, before.X);
            var n1 = new Vector2(-after.Y, after.X);
            var miter = n0 + n1;
            miter = miter.LengthSquared() < 1e-4f ? n1 : Vector2.Normalize(miter);
            var width = closed && (i == 0 || i == points.Length - 1) ? (widths[0] + widths[^1]) * 0.5f
                : i == 0 ? widths[0] : i == points.Length - 1 ? widths[^1] : (widths[i - 1] + widths[i]) * 0.5f;
            // 재질의 가는 흰 심은 높이의 약 1.8%, 나머지는 투명한 코로나 여백이다.
            var half = (18f + 12f * width) * 0.5f * widthScale;
            var extent = MathF.Min(half / MathF.Max(0.25f, Vector2.Dot(miter, n1)), half * 1.8f);
            left[i] = points[i] - miter * extent;
            right[i] = points[i] + miter * extent;
            if (i > 0) distance += Vector2.Distance(points[i - 1], points[i]) / 90f;
            // 시작과 끝이 그려진 참격 재질은 경로 전체에 한 번만 펼친다.
            u[i] = stretchTexture ? (float)i / (points.Length - 1) : distance;
        }
        for (var i = 0; i < points.Length - 1; i++)
        {
            var gain = footY > 0f ? 2.2f : 1f;
            var c0 = Tint(alpha * (fadeEnds && i == 0 ? 0.35f : 1f), gain, tint);
            var c1 = Tint(alpha * (fadeEnds && i + 1 == points.Length - 1 ? 0.15f : 1f), gain, tint);
            var lift0 = pointLifts.IsEmpty ? depthLift : pointLifts[i];
            var lift1 = pointLifts.IsEmpty ? depthLift : pointLifts[i + 1];
            var a = Vertex(left[i], u[i], 0f, c0, footY, groundPlane, lift0);
            var b = Vertex(right[i], u[i], 1f, c0, footY, groundPlane, lift0);
            var c = Vertex(left[i + 1], u[i + 1], 0f, c1, footY, groundPlane, lift1);
            var d = Vertex(right[i + 1], u[i + 1], 1f, c1, footY, groundPlane, lift1);
            _vertices[_count++] = a;
            _vertices[_count++] = b;
            _vertices[_count++] = c;
            _vertices[_count++] = c;
            _vertices[_count++] = b;
            _vertices[_count++] = d;
        }
    }

    /// <summary>안쪽과 바깥쪽 선 사이를 그대로 채운다. 날의 길이만큼 넓은 궤적에 쓴다. 재질의 가운데 심은 폭의 <paramref name="core"/> 자리에 놓인다.</summary>
    public void AddBand(ReadOnlySpan<Vector2> inner, ReadOnlySpan<Vector2> outer, ReadOnlySpan<float> along, ReadOnlySpan<float> lifts, Texture2D texture, float alpha, Color tint, float core)
    {
        if (inner.Length < 2 || alpha <= 0f) return;
        _texture = texture;
        var needed = _count + (inner.Length - 1) * 12;
        if (needed > _vertices.Length) Array.Resize(ref _vertices, Math.Max(needed, _vertices.Length * 2));
        var color = Tint(alpha, 2.2f, tint);
        for (var i = 0; i < inner.Length - 1; i++)
        {
            var a = Row(inner[i], outer[i], along[i], lifts[i]);
            var b = Row(inner[i + 1], outer[i + 1], along[i + 1], lifts[i + 1]);
            Quad(a.In, a.Core, b.In, b.Core);
            Quad(a.Core, a.Out, b.Core, b.Out);
        }

        (VertexPositionColorTexture In, VertexPositionColorTexture Core, VertexPositionColorTexture Out) Row(Vector2 near, Vector2 far, float u, float lift) =>
            (Vertex(near, u, 0f, color, 1f, true, lift), Vertex(Vector2.Lerp(near, far, core), u, .5f, color, 1f, true, lift), Vertex(far, u, 1f, color, 1f, true, lift));

        void Quad(in VertexPositionColorTexture a, in VertexPositionColorTexture b, in VertexPositionColorTexture c, in VertexPositionColorTexture d)
        {
            _vertices[_count++] = a;
            _vertices[_count++] = b;
            _vertices[_count++] = c;
            _vertices[_count++] = c;
            _vertices[_count++] = b;
            _vertices[_count++] = d;
        }
    }

    public void Draw(GraphicsDevice device, Matrix world, Int2 targetSize, Effect? depthEffect = null)
    {
        if (_count == 0 || _texture is null) return;
        _effect ??= new BasicEffect(device) { TextureEnabled = true, VertexColorEnabled = true, LightingEnabled = false };
        _effect.Texture = _texture;
        _effect.World = world;
        _effect.View = Matrix.Identity;
        _effect.Projection = Matrix.CreateOrthographicOffCenter(0, targetSize.X, targetSize.Y, 0, 0, -1);
        if (depthEffect is not null) depthEffect.Parameters["SpriteTexture"]?.SetValue(_texture);
        device.BlendState = BlendState.Additive;
        device.DepthStencilState = depthEffect is null ? DepthStencilState.None : DepthStencilState.DepthRead;
        device.RasterizerState = RasterizerState.CullNone;
        device.SamplerStates[0] = SamplerState.LinearWrap;
        foreach (var pass in (depthEffect ?? _effect).CurrentTechnique.Passes)
        {
            pass.Apply();
            device.DrawUserPrimitives(PrimitiveType.TriangleList, _vertices, 0, _count / 3);
        }
    }

    private static VertexPositionColorTexture Vertex(Vector2 p, float u, float v, Color color, float footY, bool groundPlane, float depthLift) =>
        new(new XnaVector3(p.X, p.Y, footY > 0f ? Math.Clamp((groundPlane ? p.Y + depthLift : footY) / 4096f, 1e-5f, 1f) : 0f), color, new XnaVector2(u, v));

    private static Color Tint(float alpha, float gain, Color? tint) => (tint ?? new Color(155, 205, 255)) * Math.Clamp(alpha * 0.45f * gain, 0f, 1f);

    public void Dispose() => _effect?.Dispose();
}
