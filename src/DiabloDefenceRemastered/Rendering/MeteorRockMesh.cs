using System.Runtime.InteropServices;
using Microsoft.Xna.Framework.Graphics;
using Matrix = Microsoft.Xna.Framework.Matrix;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 메테오 돌 3D(2026-12-02 사용자 "메테오 돌을 3D 로 만들고 텍스처도 어울리게" — 3D 방이 기본이라 방 메시와 같은 투영·깊이). 모델·질감 파일 없이
/// 두 번 나눈 정이십면체(면 320)를 바위마다 다른 잡음으로 울퉁불퉁하게 부풀리고(같은 방향 = 같은 높이라 이음매 없음), 면마다 평평한 법선으로 각진 바위를 짓는다.
/// 떨어지는 동안 씨앗마다 다른 축으로 구른다. 질감은 <c>MeteorRock.fx</c> 가 바위 자체 좌표의 3D 잡음으로 — 현무암 바탕 + 빛나는 용암 틈.
/// 좌표 = 등각 공간 (Tx, Ty, Z). 화면 반지름 r px 는 등각 반지름 r ÷ <see cref="PxPerIsoUnit"/>(구가 화면에서 둥글게 보이는 배율).
/// </summary>
public sealed class MeteorRockMesh : IDisposable
{
    /// <summary>등각 공간 길이 1 이 화면에서 차지하는 px(어느 방향이든 — √(32²·2) = √(16²·2 + 39.19²) ≈ 45.25).</summary>
    public const float PxPerIsoUnit = 45.2548f;
    public const int MaxVertices = 320 * 3 * 8;

    private readonly Effect _fx;
    private readonly RockVertex[] _verts = new RockVertex[MaxVertices];
    private int _count;
    private static readonly Vector3[] BaseDirs;
    private static readonly int[] BaseFaces;
    private readonly Vector3[] _shaped;
    // 면 순서(먼 면부터 — 깊이를 쓰지 않아 울퉁불퉁한 바위의 앞면끼리 겹칠 때 순서가 맞게)
    private readonly float[] _faceKey = new float[BaseFacesCount];
    private readonly int[] _faceOrder = new int[BaseFacesCount];
    private const int BaseFacesCount = 320;
    private static readonly Vector3 ViewDir = new(0.6123724f, 0.6123724f, 0.5f);

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct RockVertex(XnaVector3 position, XnaVector3 normal, XnaVector2 data, XnaVector3 local) : IVertexType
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
        for (var level = 0; level < 2; level++)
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
        BaseDirs = [.. dirs];
        BaseFaces = [.. faces];
    }

    private MeteorRockMesh(Effect fx)
    {
        _fx = fx;
        _shaped = new Vector3[BaseDirs.Length];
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
    public void AddRock(Vector3 center, float radius, uint seed, float spin, float alpha, float heat)
    {
        if (alpha <= 0.004f || _count + BaseFaces.Length > MaxVertices) return;
        // 모양: 방향마다 잡음 높이(큰 덩어리 + 잔 울퉁불퉁) — 같은 방향은 같은 높이라 면이 이어진다
        var so = new Vector3(Unit(seed, 1), Unit(seed, 2), Unit(seed, 3)) * 40f;
        var squash = new Vector3(1f + 0.18f * (Unit(seed, 4) - 0.5f), 1f + 0.18f * (Unit(seed, 5) - 0.5f), 0.85f + 0.2f * Unit(seed, 6));
        for (var i = 0; i < BaseDirs.Length; i++)
        {
            var d = BaseDirs[i];
            var h = 1f + 0.32f * (Noise(d * 1.6f + so) - 0.5f) + 0.12f * (Noise(d * 4.2f + so * 1.7f) - 0.5f);
            _shaped[i] = d * h * squash;
        }
        var axis = Vector3.Normalize(new Vector3(Unit(seed, 7) - 0.5f, Unit(seed, 8) - 0.5f, Unit(seed, 9) - 0.5f) + new Vector3(0f, 0f, 0.01f));
        var rot = Quaternion.CreateFromAxisAngle(axis, spin);
        var data = new XnaVector2(alpha, heat);
        for (var k = 0; k < BaseFacesCount; k++)
        {
            var m = (_shaped[BaseFaces[k * 3]] + _shaped[BaseFaces[k * 3 + 1]] + _shaped[BaseFaces[k * 3 + 2]]) / 3f;
            _faceKey[k] = Vector3.Dot(Vector3.Transform(m, rot), ViewDir);
            _faceOrder[k] = k;
        }
        Array.Sort(_faceKey, _faceOrder);
        foreach (var k in _faceOrder)
        {
            var f = k * 3;
            var la = _shaped[BaseFaces[f]];
            var lb = _shaped[BaseFaces[f + 1]];
            var lc = _shaped[BaseFaces[f + 2]];
            var a = center + Vector3.Transform(la, rot) * radius;
            var b = center + Vector3.Transform(lb, rot) * radius;
            var c = center + Vector3.Transform(lc, rot) * radius;
            var n = Vector3.Cross(b - a, c - a);
            if (n.LengthSquared() < 1e-12f) continue;
            n = Vector3.Normalize(n);
            if (Vector3.Dot(n, (a + b + c) / 3f - center) < 0f) n = -n;
            var xn = new XnaVector3(n.X, n.Y, n.Z);
            _verts[_count++] = new RockVertex(new XnaVector3(a.X, a.Y, a.Z), xn, data, Local(la, so));
            _verts[_count++] = new RockVertex(new XnaVector3(b.X, b.Y, b.Z), xn, data, Local(lb, so));
            _verts[_count++] = new RockVertex(new XnaVector3(c.X, c.Y, c.Z), xn, data, Local(lc, so));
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
    public void Draw(GraphicsDevice device, Matrix toClip, IsoMath iso, DepthStencilState? depth, float time)
    {
        if (_count == 0) return;
        var p = _fx.Parameters;
        p["ToClip"]?.SetValue(toClip);
        p["IsoN"]?.SetValue((float)iso.N);
        p["IsoH16"]?.SetValue(iso.H + 16f);
        p["Time"]?.SetValue(time);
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
