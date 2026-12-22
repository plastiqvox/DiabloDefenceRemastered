using System.Runtime.InteropServices;
using Microsoft.Xna.Framework.Graphics;
using Matrix = Microsoft.Xna.Framework.Matrix;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 메테오 본체와 무덤지기·천장 낙석의 3D 돌. 방 메시와 투영·깊이를 맞추고, 낙석은 방의 암석 질감을 공유한다. 메테오에서 튀는 파편은 <see cref="MeteorDebris"/>.
/// 본체와 큰 돌은 320면, 작은 돌조각은 80면을 쓴다. 낙석의 법선은 인접한 면의 넓이에 따라 섞는다.
/// 떨어지는 동안 씨앗마다 다른 축으로 구른다. 질감은 <c>MeteorRock.fx</c> 가 바위 자체 좌표의 3D 잡음으로 — 현무암 바탕 + 빛나는 용암 틈.
/// 좌표 = 등각 공간 (Tx, Ty, Z). 화면 반지름 r px 는 등각 반지름 r ÷ <see cref="PxPerIsoUnit"/>(구가 화면에서 둥글게 보이는 배율).
/// </summary>
public sealed class MeteorRockMesh : IDisposable
{
    /// <summary>등각 공간 길이 1 이 화면에서 차지하는 px(어느 방향이든 — √(32²·2) = √(16²·2 + 39.19²) ≈ 45.25).</summary>
    public const float PxPerIsoUnit = 45.2548f;
    public const int MaxVertices = 320 * 3 * 16;

    private readonly Effect _fx;
    private readonly RockVertex[] _verts = new RockVertex[MaxVertices];
    private int _count;
    private static readonly Vector3[] BaseDirs;
    private static readonly int[] BaseFaces;
    private static readonly int[] FragmentFaces;
    private static readonly int FragmentDirCount;
    private readonly Vector3[] _shaped;
    private readonly Vector3[] _normals;
    // 면 순서(먼 면부터 — 깊이를 쓰지 않아 울퉁불퉁한 바위의 앞면끼리 겹칠 때 순서가 맞게)
    private readonly float[] _faceKey = new float[BaseFacesCount];
    private readonly int[] _faceOrder = new int[BaseFacesCount];
    private const int BaseFacesCount = 320;
    private static readonly Vector3 ViewDir = new(0.6123724f, 0.6123724f, 0.5f);

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct RockVertex(XnaVector3 position, XnaVector3 normal, XnaVector3 data, XnaVector3 local, Vector3 axis) : IVertexType
    {
        public XnaVector3 Position = position;
        public XnaVector3 Normal = normal;
        public XnaVector3 Data = data;
        public XnaVector3 Local = local;
        public XnaVector3 Axis = new(axis.X, axis.Y, axis.Z);

        public static readonly VertexDeclaration Declaration = new(
            new VertexElement(0, VertexElementFormat.Vector3, VertexElementUsage.Position, 0),
            new VertexElement(12, VertexElementFormat.Vector3, VertexElementUsage.Normal, 0),
            new VertexElement(24, VertexElementFormat.Vector3, VertexElementUsage.TextureCoordinate, 0),
            new VertexElement(36, VertexElementFormat.Vector3, VertexElementUsage.TextureCoordinate, 1),
            new VertexElement(48, VertexElementFormat.Vector3, VertexElementUsage.TextureCoordinate, 2));

        readonly VertexDeclaration IVertexType.VertexDeclaration => Declaration;
    }

    static MeteorRockMesh()
    {
        // 정이십면체 → 두 번 나눔(꼭짓점 162, 면 320)
        var t = (1f + MathF.Sqrt(5f)) / 2f;
        var dirs = new List<Vector3>
        {
            new(-1, t, 0), new(1, t, 0), new(-1, -t, 0), new(1, -t, 0), new(0, -1, t), new(0, 1, t),
            new(0, -1, -t), new(0, 1, -t), new(t, 0, -1), new(t, 0, 1), new(-t, 0, -1), new(-t, 0, 1),
        };
        for (var i = 0; i < dirs.Count; i++) dirs[i] = Vector3.Normalize(dirs[i]);
        var faces = new List<int> { 0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11, 1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
                                    3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9, 4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1 };
        void Subdivide()
        {
            var mid = new Dictionary<(int, int), int>();
            int Mid(int a, int b)
            {
                var key = a < b ? (a, b) : (b, a);
                if (mid.TryGetValue(key, out var m)) return m;
                dirs.Add(Vector3.Normalize(dirs[a] + dirs[b]));
                return mid[key] = dirs.Count - 1;
            }
            var next = new List<int>(faces.Count * 4);
            for (var f = 0; f < faces.Count; f += 3)
            {
                int a = faces[f], b = faces[f + 1], c = faces[f + 2];
                int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                next.AddRange([a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca]);
            }
            faces = next;
        }
        // 작은 조각은 첫 세분화(80면)만 쓴다. 꼭짓점은 다음 세분화에서도 같은 순서로 남는다.
        Subdivide();
        FragmentFaces = [.. faces];
        FragmentDirCount = dirs.Count;
        Subdivide();
        BaseDirs = [.. dirs];
        BaseFaces = [.. faces];
    }

    private MeteorRockMesh(Effect fx)
    {
        _fx = fx;
        _shaped = new Vector3[BaseDirs.Length];
        _normals = new Vector3[BaseDirs.Length];
    }

    public static MeteorRockMesh? TryLoad(GraphicsDevice device, IAppLog log)
    {
        try
        {
            var fx = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "MeteorRock.mgfxo")));
            log.Info("METEORROCK shader=on");
            return new MeteorRockMesh(fx);
        }
        catch (Exception e)
        {
            log.Info($"METEORROCK shader=off reason=\"{e.GetType().Name}: {e.Message}\"");
            return null;
        }
    }

    public void Clear() => _count = 0;

    /// <summary>
    /// 바위 하나. <paramref name="center"/> = 등각 공간 가운데, <paramref name="radius"/> = 등각 반지름, <paramref name="seed"/> = 모양·구르는 축,
    /// <paramref name="spin"/> = 구른 각(라디안), <paramref name="alpha"/> = 세기, <paramref name="heat"/> = 열(0..1 — 틈 밝기).
    /// </summary>
    public void AddRock(Vector3 center, float radius, uint seed, float spin, float alpha, float heat, bool fragment)
    {
        var small = fragment && radius * PxPerIsoUnit < 4.5f;
        var faces = small ? FragmentFaces : BaseFaces;
        var count = faces.Length / 3;
        if (alpha <= 0.004f || _count + faces.Length > MaxVertices) return;
        // 모양: 방향마다 잡음 높이(큰 덩어리 + 잔 울퉁불퉁) — 같은 방향은 같은 높이라 면이 이어진다
        var so = new Vector3(Unit(seed, 1), Unit(seed, 2), Unit(seed, 3)) * 40f;
        var squash = fragment
            ? new Vector3(0.83f + 0.45f * Unit(seed, 4), 0.64f + 0.41f * Unit(seed, 5), 0.53f + 0.44f * Unit(seed, 6))
            : new Vector3(1f + 0.18f * (Unit(seed, 4) - 0.5f), 1f + 0.18f * (Unit(seed, 5) - 0.5f), 0.85f + 0.2f * Unit(seed, 6));
        var dirs = small ? FragmentDirCount : BaseDirs.Length;
        if (fragment) Array.Clear(_normals, 0, dirs);
        for (var i = 0; i < dirs; i++)
        {
            var d = BaseDirs[i];
            var h = 1f + 0.32f * (Noise(d * 1.6f + so) - 0.5f) + 0.12f * (Noise(d * 4.2f + so * 1.7f) - 0.5f);
            // 덩어리마다 다른 돌기와 파인 곳을 만들고 균열을 따라 한쪽만 부서지게 한다.
            if (fragment)
            {
                var fracture = Noise(d * 1.22f + so * 0.53f);
                var ridge = MathF.Abs(Noise(d * 2.75f + so) - 0.48f);
                h *= 0.83f + 0.54f * fracture - 0.45f * ridge;
                h *= 1f - 0.26f * Math.Clamp((fracture - 0.64f) * 7f, 0f, 1f);
            }
            _shaped[i] = d * h * squash;
        }
        var axis = Vector3.Normalize(new Vector3(Unit(seed, 7) - 0.5f, Unit(seed, 8) - 0.5f, Unit(seed, 9) - 0.5f) + new Vector3(0f, 0f, 0.01f));
        var rot = Quaternion.CreateFromAxisAngle(axis, spin);
        var data = new XnaVector3(alpha, heat, fragment ? 1f : 0f);
        for (var k = 0; k < count; k++)
        {
            var a = faces[k * 3];
            var b = faces[k * 3 + 1];
            var c = faces[k * 3 + 2];
            var m = (_shaped[a] + _shaped[b] + _shaped[c]) / 3f;
            if (fragment)
            {
                var n = Vector3.Cross(_shaped[b] - _shaped[a], _shaped[c] - _shaped[a]);
                if (Vector3.Dot(n, m) < 0f) n = -n;
                _normals[a] += n;
                _normals[b] += n;
                _normals[c] += n;
            }
            _faceKey[k] = Vector3.Dot(Vector3.Transform(m, rot), ViewDir);
            _faceOrder[k] = k;
        }
        if (fragment)
            for (var i = 0; i < dirs; i++)
                _normals[i] = Vector3.Transform(Vector3.Normalize(_normals[i]), rot);
        Array.Sort(_faceKey, _faceOrder, 0, count);
        foreach (var k in _faceOrder.AsSpan(0, count))
        {
            var f = k * 3;
            var la = _shaped[faces[f]];
            var lb = _shaped[faces[f + 1]];
            var lc = _shaped[faces[f + 2]];
            var a = center + Vector3.Transform(la, rot) * radius;
            var b = center + Vector3.Transform(lb, rot) * radius;
            var c = center + Vector3.Transform(lc, rot) * radius;
            var n = Vector3.Cross(b - a, c - a);
            if (n.LengthSquared() < 1e-12f) continue;
            n = Vector3.Normalize(n);
            if (Vector3.Dot(n, (a + b + c) / 3f - center) < 0f) n = -n;
            XnaVector3 Normal(int index)
            {
                var v = fragment ? Vector3.Lerp(n, _normals[index], 0.84f) : n;
                return new(v.X, v.Y, v.Z);
            }
            _verts[_count++] = new RockVertex(new XnaVector3(a.X, a.Y, a.Z), Normal(faces[f]), data, Local(la, so), la);
            _verts[_count++] = new RockVertex(new XnaVector3(b.X, b.Y, b.Z), Normal(faces[f + 1]), data, Local(lb, so), lb);
            _verts[_count++] = new RockVertex(new XnaVector3(c.X, c.Y, c.Z), Normal(faces[f + 2]), data, Local(lc, so), lc);
        }
    }

    private static XnaVector3 Local(Vector3 p, Vector3 offset) => new(p.X * 2f + offset.X, p.Y * 2f + offset.Y, p.Z * 2f + offset.Z);

    private static float Unit(uint seed, uint salt) => StableHash.ToUnit(StableHash.Of(seed, salt, 501u));

    /// <summary>3D 값 잡음(0..1) — 격자 해시 8점 보간. 모양 전용(시뮬레이션 난수와 무관).</summary>
    private static float Noise(Vector3 p)
    {
        int x0 = (int)MathF.Floor(p.X), y0 = (int)MathF.Floor(p.Y), z0 = (int)MathF.Floor(p.Z);
        float fx = S(p.X - x0), fy = S(p.Y - y0), fz = S(p.Z - z0);
        float H(int x, int y, int z) => StableHash.ToUnit(StableHash.Of((uint)x, (uint)y, (uint)z));
        float L(float a, float b, float t) => a + (b - a) * t;
        return L(L(L(H(x0, y0, z0), H(x0 + 1, y0, z0), fx), L(H(x0, y0 + 1, z0), H(x0 + 1, y0 + 1, z0), fx), fy),
                 L(L(H(x0, y0, z0 + 1), H(x0 + 1, y0, z0 + 1), fx), L(H(x0, y0 + 1, z0 + 1), H(x0 + 1, y0 + 1, z0 + 1), fx), fy), fz);
        static float S(float t) => t * t * (3f - 2f * t);
    }

    /// <summary>모은 바위를 그린다(빛 곱한 뒤). <paramref name="toClip"/> = 월드 px → 클립, <paramref name="depth"/> = 방 깊이 읽기(없으면 안 가림).</summary>
    public void Draw(GraphicsDevice device, Matrix toClip, IsoMath iso, DepthStencilState? depth, float time, Texture2D rockSurface)
    {
        if (_count == 0) return;
        var p = _fx.Parameters;
        p["ToClip"]?.SetValue(toClip);
        p["IsoN"]?.SetValue((float)iso.N);
        p["IsoH16"]?.SetValue(iso.H + 16f);
        p["Time"]?.SetValue(time);
        p["RockSurface"].SetValue(rockSurface);
        p["HasSurface"].SetValue(rockSurface.Width > 1 ? 1f : 0f);
        device.BlendState = BlendState.AlphaBlend;
        device.DepthStencilState = depth ?? DepthStencilState.None;
        device.RasterizerState = RasterizerState.CullNone;
        foreach (var pass in _fx.CurrentTechnique.Passes)
        {
            pass.Apply();
            device.DrawUserPrimitives(PrimitiveType.TriangleList, _verts, 0, _count / 3);
        }
    }

    public void Dispose() => _fx.Dispose();
}
