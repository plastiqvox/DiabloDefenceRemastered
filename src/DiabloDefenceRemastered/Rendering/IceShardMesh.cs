using System.Runtime.InteropServices;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 얼음 결정 3D 메시(2026-12-01 사용자 "블리자드 얼음을 3D 로 만들어 떨어뜨리면" — 3D 방이 기본이라 방 메시와 같은 투영·깊이). 질감·모델 파일 없이
/// 프레임마다 결정 모양을 코드로 짓는다: 각(5~6면)마다 반지름·각도를 해시로 흔든 기둥 + 뾰족 끝(큰 조각), 또는 양끝 뾰족(부서진 파편).
/// 면마다 평평한 법선이라 면이 바뀔 때마다 번쩍인다. 좌표 = 등각 공간 (Tx, Ty, Z)(하위 칸 — 1 = 바닥 대각 32·16px, 위로 <see cref="PxPerZ"/>px).
/// 그리기는 <c>IceShard.fx</c>(뒷면 → 앞면 두 번, 미리 곱한 알파). 방 깊이는 읽기만 해 벽·기둥 뒤는 가려진다.
/// 질감(2026-12-02): 꼭짓점마다 결정 자체 좌표(꼬리 기준·축 틀·길이 단위 + 씨앗 어긋남)를 넣어 셰이더가 속의 금·기포를 그리고,
/// 화면 사본(<see cref="CopyScene"/>)을 굴절해 비친다. 바닥 서리(<see cref="DrawFrost"/>)도 같은 셰이더·사본.
/// </summary>
public sealed class IceShardMesh : IDisposable
{
    public const int MaxVertices = 24576;
    /// <summary>높이 1(하위 칸)의 화면 px — 방 메시와 같음(K × cos30, K = 64/√2).</summary>
    public const float PxPerZ = 39.1918f;

    private readonly Effect _fx;
    private readonly IceVertex[] _verts = new IceVertex[MaxVertices];
    private RenderTarget2D? _scene;
    // 지금 짓는 결정의 자체 좌표 틀(꼬리·축 틀·길이·씨앗 어긋남)
    private Vector3 _tail, _u, _w, _axis, _offset;
    private float _invLength;

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct IceVertex(XnaVector3 position, XnaVector3 normal, XnaVector2 data, XnaVector3 local) : IVertexType
    {
        public XnaVector3 Position = position;
        public XnaVector3 Normal = normal;
        public XnaVector2 Data = data;
        public XnaVector3 Local = local;

        public static readonly VertexDeclaration Declaration = new(
            new VertexElement(0, VertexElementFormat.Vector3, VertexElementUsage.Position, 0),
            new VertexElement(12, VertexElementFormat.Vector3, VertexElementUsage.Normal, 0),
            new VertexElement(24, VertexElementFormat.Vector2, VertexElementUsage.TextureCoordinate, 0),
            new VertexElement(32, VertexElementFormat.Vector3, VertexElementUsage.TextureCoordinate, 1));

        readonly VertexDeclaration IVertexType.VertexDeclaration => Declaration;
    }
    private readonly Vector3[] _ringA = new Vector3[8], _ringB = new Vector3[8];
    private int _count;

    private IceShardMesh(Effect fx) => _fx = fx;

    public static IceShardMesh? TryLoad(GraphicsDevice device, IAppLog log)
    {
        try
        {
            var fx = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "IceShard.mgfxo")));
            log.Info("ICESHARD shader=on");
            return new IceShardMesh(fx);
        }
        catch (Exception e)
        {
            log.Info($"ICESHARD shader=off reason=\"{e.GetType().Name}: {e.Message}\"");
            return null;
        }
    }

    /// <summary>바닥 자리(월드 px)와 높이(px) → 등각 공간. 방 메시 셰이더 화면 식의 역.</summary>
    public static Vector3 ToIso(IsoMath iso, Vector2 ground, float heightPx)
    {
        var u = (ground.X - 32f * iso.N) / 32f;            // Tx − Ty
        var v = (ground.Y - (iso.H + 16f)) / 16f;          // Tx + Ty
        return new Vector3((u + v) * 0.5f, (v - u) * 0.5f, heightPx / PxPerZ);
    }

    public void Clear() => _count = 0;

    /// <summary>
    /// 결정 하나. <paramref name="tip"/> = 뾰족 끝, <paramref name="axis"/> = 꼬리 → 끝(단위), <paramref name="spin"/> = 축 둘레 돌림(라디안).
    /// <paramref name="prism"/> = 큰 조각(꼬리 짧은 뿔 → 기둥 → 긴 끝), 아니면 파편(가운데 고리 하나에 양끝 뿔).
    /// </summary>
    public void AddCrystal(Vector3 tip, Vector3 axis, float length, float radius, int sides, uint seed, float spin, float alpha, bool prism)
    {
        if (alpha <= 0.004f || length <= 0f) return;
        sides = Math.Clamp(sides, 3, 8);
        var tris = prism ? 4 * sides : 2 * sides;
        if (_count + tris * 3 > MaxVertices) return;
        var helper = MathF.Abs(axis.Z) < 0.9f ? Vector3.UnitZ : Vector3.UnitX;
        var u0 = Vector3.Normalize(Vector3.Cross(axis, helper));
        var w0 = Vector3.Cross(axis, u0);
        var (sin, cos) = MathF.SinCos(spin);
        var u = u0 * cos + w0 * sin;
        var w = w0 * cos - u0 * sin;
        var tail = tip - axis * length;
        var center = tail + axis * (length * 0.4f);
        (_tail, _u, _w, _axis, _invLength) = (tail, u, w, axis, 3f / length);   // 길이 하나 = 잡음 3칸
        _offset = new Vector3(StableHash.ToUnit(StableHash.Of(seed, 91u)), StableHash.ToUnit(StableHash.Of(seed, 92u)), StableHash.ToUnit(StableHash.Of(seed, 93u))) * 50f;
        for (var i = 0; i < sides; i++)
        {
            var a = (i + 0.5f * StableHash.ToSigned(StableHash.Of(seed, (uint)i, 1u))) / sides * MathF.Tau;
            var r = radius * (0.75f + 0.4f * StableHash.ToUnit(StableHash.Of(seed, (uint)i, 2u)));
            var dir = u * MathF.Cos(a) + w * MathF.Sin(a);
            if (prism)
            {
                _ringA[i] = tail + axis * (length * 0.12f) + dir * r;
                _ringB[i] = tail + axis * (length * 0.45f) + dir * (r * 0.85f);
            }
            else _ringA[i] = tail + axis * (length * 0.4f) + dir * r;
        }
        for (var i = 0; i < sides; i++)
        {
            var j = (i + 1) % sides;
            var shade = StableHash.ToSigned(StableHash.Of(seed, (uint)i, 3u));
            if (prism)
            {
                Tri(tail, _ringA[j], _ringA[i], center, alpha, shade);
                Tri(_ringA[i], _ringA[j], _ringB[j], center, alpha, shade);
                Tri(_ringA[i], _ringB[j], _ringB[i], center, alpha, -shade);
                Tri(_ringB[i], _ringB[j], tip, center, alpha, shade * 0.5f);
            }
            else
            {
                Tri(tail, _ringA[j], _ringA[i], center, alpha, shade);
                Tri(_ringA[i], _ringA[j], tip, center, alpha, -shade);
            }
        }
    }

    // 프로즌 오브의 구면은 법선을 공유하고, 결정의 음영 값(-1..1) 밖인 2로 재질을 구별한다.
    private const int Rings = 12, Segments = 20;
    private static readonly Vector3[] OrbNormals = BuildSphere();

    private static Vector3[] BuildSphere()
    {
        var normals = new Vector3[(Rings + 1) * Segments];
        for (var i = 0; i <= Rings; i++)
        {
            var (r, z) = MathF.SinCos(i * MathF.PI / Rings);
            for (var j = 0; j < Segments; j++)
            {
                var (s, c) = MathF.SinCos(j * MathF.Tau / Segments);
                normals[i * Segments + j] = new Vector3(c * r, s * r, z);
            }
        }
        return normals;
    }

    public void AddOrb(Vector3 center, float radius, float spin, float alpha)
    {
        if (_count + (Rings - 1) * Segments * 6 > MaxVertices) return;
        var (s, c) = MathF.SinCos(spin);
        void Vertex(int index)
        {
            var n = OrbNormals[index];
            var pos = center + n * radius;
            var local = new XnaVector3(n.X * c - n.Y * s, n.X * s + n.Y * c, n.Z);
            _verts[_count++] = new IceVertex(new XnaVector3(pos.X, pos.Y, pos.Z), new XnaVector3(n.X, n.Y, n.Z), new XnaVector2(alpha, 2f), local);
        }
        for (var i = 0; i < Rings; i++)
        for (var j = 0; j < Segments; j++)
        {
            var a = i * Segments + j;
            var b = i * Segments + (j + 1) % Segments;
            if (i > 0) { Vertex(a); Vertex(a + Segments); Vertex(b); }
            if (i < Rings - 1) { Vertex(b); Vertex(a + Segments); Vertex(b + Segments); }
        }
    }

    private void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 center, float alpha, float shade)
    {
        var n = Vector3.Cross(b - a, c - a);
        var len = n.Length();
        if (len < 1e-8f) return;
        n /= len;
        if (Vector3.Dot(n, (a + b + c) / 3f - center) < 0f) n = -n;   // 바깥쪽
        var xn = new XnaVector3(n.X, n.Y, n.Z);
        var data = new XnaVector2(alpha, shade);
        _verts[_count++] = new IceVertex(new XnaVector3(a.X, a.Y, a.Z), xn, data, Local(a));
        _verts[_count++] = new IceVertex(new XnaVector3(b.X, b.Y, b.Z), xn, data, Local(b));
        _verts[_count++] = new IceVertex(new XnaVector3(c.X, c.Y, c.Z), xn, data, Local(c));
    }

    private XnaVector3 Local(Vector3 p)
    {
        var d = p - _tail;
        return new XnaVector3(Vector3.Dot(d, _u) * _invLength + _offset.X, Vector3.Dot(d, _w) * _invLength + _offset.Y, Vector3.Dot(d, _axis) * _invLength + _offset.Z);
    }

    /// <summary>
    /// 화면 사본(<paramref name="world"/> = 지금 그리는 대상 — 결정 굴절·서리 밝기에 씀). 그린 뒤 대상을 <paramref name="world"/> 로 되돌린다.
    /// </summary>
    public void CopyScene(SpriteBatch batch, RenderTarget2D world)
    {
        var device = batch.GraphicsDevice;
        if (_scene is null || _scene.Width != world.Width || _scene.Height != world.Height || _scene.Format != world.Format)
        {
            _scene?.Dispose();
            _scene = new RenderTarget2D(device, world.Width, world.Height, false, world.Format, DepthFormat.None, 0, RenderTargetUsage.DiscardContents);
        }
        device.SetRenderTarget(_scene);
        batch.Begin(SpriteSortMode.Deferred, BlendState.Opaque, SamplerState.PointClamp);
        batch.Draw(world, new Microsoft.Xna.Framework.Rectangle(0, 0, world.Width, world.Height), Color.White);
        batch.End();
        device.SetRenderTarget(world);
    }

    /// <summary>
    /// 바닥 서리 하나(<paramref name="pos"/> = 바닥 자리, <paramref name="radius"/> = 월드 px, <paramref name="age01"/> = 나이 0..1). <see cref="BeginFrost"/>·<see cref="EndFrost"/> 사이에서.
    /// </summary>
    public void Frost(SpriteBatch batch, Texture2D pixel, Vector2 pos, float radius, float age01, float strength, float seed) =>
        batch.Draw(pixel, new XnaVector2(pos.X - radius, pos.Y - radius * 0.5f), null,
            new Color((byte)(seed * 255f), (byte)(Math.Clamp(age01, 0f, 1f) * 255f), (byte)0, (byte)(Math.Clamp(strength, 0f, 1f) * 255f)), 0f, XnaVector2.Zero,
            new XnaVector2(radius * 2f / pixel.Width, radius / pixel.Height), SpriteEffects.None, 0f);

    /// <summary>바닥 서리 그리기 시작(빛 곱한 뒤 — <see cref="CopyScene"/> 다음). <paramref name="ground"/> = 바닥 y 버퍼(없으면 안 가림).</summary>
    public void BeginFrost(SpriteBatch batch, Matrix world, Int2 size, Texture2D? ground, Vector2 camera, Vector2 viewSize)
    {
        var p = _fx.Parameters;
        p["MatrixTransform"]?.SetValue(world * Matrix.CreateOrthographicOffCenter(0, size.X, size.Y, 0, 0, -1));
        p["SceneTexture"]?.SetValue(_scene);
        p["Camera"]?.SetValue(camera.ToXna());
        p["ViewSize"]?.SetValue(viewSize.ToXna());
        p["Occlude"]?.SetValue(ground is null ? 0f : 1f);
        if (ground is not null) p["GroundTexture"]?.SetValue(ground);
        _fx.CurrentTechnique = _fx.Techniques["Frost"];
        batch.Begin(SpriteSortMode.Immediate, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, _fx);
    }

    public static void EndFrost(SpriteBatch batch) => batch.End();

    /// <summary>모은 결정을 그린다(빛 곱한 뒤). <paramref name="toClip"/> = 월드 px → 클립, <paramref name="depth"/> = 방 깊이 읽기(없으면 안 가림).</summary>
    /// <param name="viewSize">굴절 px → 화면 UV(<see cref="CopyScene"/> 를 했을 때). 사본이 없으면 예전 단색 몸.</param>
    public void Draw(GraphicsDevice device, Matrix toClip, IsoMath iso, DepthStencilState? depth, Rgb body, Rgb rim, Rgb inner, float glow, Vector2 viewSize = default, bool scene = false, float spec = 1f)
    {
        if (_count == 0) return;
        var p = _fx.Parameters;
        _fx.CurrentTechnique = _fx.Techniques["IceShard"];
        var useScene = scene && _scene is not null && viewSize.X > 0f;
        p["HasScene"]?.SetValue(useScene ? 1f : 0f);
        if (useScene)
        {
            p["SceneTexture"]?.SetValue(_scene);
            p["RefractUv"]?.SetValue(new XnaVector2(1f / viewSize.X, 1f / viewSize.Y));
        }
        p["ToClip"]?.SetValue(toClip);
        p["IsoN"]?.SetValue((float)iso.N);
        p["IsoH16"]?.SetValue(iso.H + 16f);
        p["BodyColor"]?.SetValue(new XnaVector3(body.R / 255f, body.G / 255f, body.B / 255f));
        p["RimColor"]?.SetValue(new XnaVector3(rim.R / 255f, rim.G / 255f, rim.B / 255f));
        p["Glow"]?.SetValue(glow);
        p["SpecScale"]?.SetValue(spec);
        p["GlowColor"]?.SetValue(new XnaVector3(inner.R / 255f, inner.G / 255f, inner.B / 255f));
        device.BlendState = BlendState.AlphaBlend;
        device.DepthStencilState = depth ?? DepthStencilState.None;
        device.RasterizerState = RasterizerState.CullNone;
        for (var back = 1; back >= 0; back--)
        {
            p["BackFaces"]?.SetValue((float)back);
            foreach (var pass in _fx.CurrentTechnique.Passes)
            {
                pass.Apply();
                device.DrawUserPrimitives(PrimitiveType.TriangleList, _verts, 0, _count / 3);
            }
        }
    }

    public void Dispose()
    {
        _fx.Dispose();
        _scene?.Dispose();
    }
}
