using System.Runtime.InteropServices;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;
using XnaVector4 = Microsoft.Xna.Framework.Vector4;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 촉수를 둘레가 있는 3D 관으로 만든다(2026-12-23). 중심선은 세계 공간에서 받는다: x = 화면 오른쪽, y = 바닥을 따라 카메라 쪽, z = 위.
/// 단위는 모두 같은 길이의 px 이다. 바닥 세로와 높이는 카메라 각도(30도)로 눌려 월드 px 가 된다.
/// </summary>
internal sealed class TentacleMesh : IDisposable
{
    public const int Sides = 14;
    private const float Up = .8660254f;   // cos 30°

    [StructLayout(LayoutKind.Sequential)]
    private struct Vertex : IVertexType
    {
        public XnaVector3 Position, Normal;
        public XnaVector2 Skin;       // 살결 좌표: 반지름 단위로 잰 길이, 둘레 0~1(배 쪽이 0.5)
        public XnaVector3 Tangent;
        public XnaVector4 Data;       // 뿌리→끝, 불투명도, 속불, 독

        private static readonly VertexDeclaration Declaration = new(
            new VertexElement(0, VertexElementFormat.Vector3, VertexElementUsage.Position, 0),
            new VertexElement(12, VertexElementFormat.Vector3, VertexElementUsage.Normal, 0),
            new VertexElement(24, VertexElementFormat.Vector2, VertexElementUsage.TextureCoordinate, 0),
            new VertexElement(32, VertexElementFormat.Vector3, VertexElementUsage.TextureCoordinate, 1),
            new VertexElement(44, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 2));
        readonly VertexDeclaration IVertexType.VertexDeclaration => Declaration;
    }

    public enum Shape : byte { Tentacle, Club, Stump, Piece, Bulb }

    /// <param name="Size">굵기 배율. 1 이면 뿌리 반지름이 10px 남짓이다.</param>
    /// <param name="Rest">늘어나지 않았을 때의 길이(px). 살결은 이 길이에 붙어 있어 몸이 늘어나면 함께 늘어난다.</param>
    /// <param name="Ember">혈관이 달아오른 정도.</param>
    /// <param name="Venom">끝에 고인 독.</param>
    public readonly record struct Look(float Size, float Rest, float Seed, float Opacity, Shape Shape = Shape.Tentacle,
        float Ember = 0f, float Venom = 0f);

    private Vertex[] _vertices = new Vertex[8192];
    private int[] _indices = new int[32768];
    private int _vertexCount, _indexCount;
    private DynamicVertexBuffer? _vertexBuffer;
    private DynamicIndexBuffer? _indexBuffer;
    private bool _dirty;

    public bool Empty => _indexCount == 0;

    public void Clear()
    {
        _vertexCount = _indexCount = 0;
        _dirty = true;
    }

    /// <summary>바닥 자리(월드 px)와 화면에서 뜬 높이(px) → 세계 공간.</summary>
    public static Vector3 FromGround(Vector2 ground, float height) => new(ground.X, 2f * ground.Y, height / Up);
    /// <summary>세계 공간 → 그려지는 자리(월드 px).</summary>
    public static Vector2 OnScreen(Vector3 p) => new(p.X, .5f * p.Y - Up * p.Z);
    /// <summary>세계 공간 → 바로 아래 바닥 자리(월드 px).</summary>
    public static Vector2 OnGround(Vector3 p) => new(p.X, .5f * p.Y);

    // 카메라가 보는 공간. z 가 클수록 앞이다.
    private static XnaVector3 View(Vector3 p) => new(p.X, .5f * p.Y - Up * p.Z, Up * p.Y + .5f * p.Z);

    /// <summary>카메라 공간의 깊이를 3D 방의 깊이(0~1)로 옮기는 행렬. 방 메시와 같은 식이라 기둥과 앞뒤로 가려진다.</summary>
    public static Matrix RoomDepth(IsoMath iso)
    {
        var (min, inv) = RoomMeshRenderer.DepthRange(iso);
        // 바닥 y = (z + tan30·y) / (2·cos30 + 2·sin30·tan30)
        const float byZ = .4330127f, byY = .25f;
        const float floor = -.6123724f / 16f, lift = -.5f / 39.19f;
        var m = Matrix.Identity;
        m.M23 = ((floor + lift) * byY - lift) * inv;
        m.M33 = (floor + lift) * byZ * inv;
        m.M43 = (-floor * (iso.H + 16f) - min) * inv;
        return m;
    }

    /// <summary>굵기 배율 1 에서의 반지름.</summary>
    public static float Radius(Shape shape, float u) => shape switch
    {
        // 휘두르는 팔. 가운데가 굵고 끝에 살이 한 번 더 뭉친다.
        Shape.Club => u >= 1f ? 0f : (.7f + 9.1f * MathF.Pow(1f - u, .84f) + 2.6f * MathF.Exp(-u * 22f) + 2.5f * MathF.Exp(-MathF.Pow((u - .87f) / .08f, 2f)))
            * MathF.Sqrt(MathF.Min(1f, (1f - u) * 16f)) * Bud(u),
        Shape.Bulb => MathF.Sin(MathF.PI * u),
        Shape.Stump => u >= 1f ? 0f : 9.8f - 3.4f * u,
        Shape.Piece => u is <= 0f or >= 1f ? 0f : .5f + 7.4f * (1f - u),
        // 뿌리는 살에서 돋아난 듯 벌어지고 끝은 채찍처럼 가늘어진다.
        _ => u >= 1f ? 0f : (.55f + 9.1f * MathF.Pow(1f - u, 1.08f) + 2.6f * MathF.Exp(-u * 22f)) * Bud(u)
    };

    // 뿌리 끝을 둥글게 닫는다. 몸 앞으로 뻗을 때 잘린 관처럼 속이 들여다보이지 않는다.
    private static float Bud(float u) => MathF.Sqrt(MathF.Min(1f, u * 21f));

    /// <summary>관 하나. <paramref name="swell"/> = 마디마다 부푼 정도(1 = 그대로), <paramref name="belly"/> = 뿌리에서 빨판이 향하는 쪽, <paramref name="twist"/> = 끝까지 비틀린 각도.</summary>
    public void Tube(ReadOnlySpan<Vector3> path, ReadOnlySpan<float> swell, Vector3 belly, float twist, in Look look)
    {
        int last = path.Length - 1;
        Reserve((last + 1) * (Sides + 1), last * Sides * 6);
        int first = _vertexCount;
        var normal = belly;
        float q = look.Seed * 2.7f, ds = look.Rest / last;
        for (int i = 0; i <= last; i++)
        {
            float u = (float)i / last;
            var step = path[Math.Min(last, i + 1)] - path[Math.Max(0, i - 1)];
            float span = MathF.Max(step.Length(), 1e-3f);
            var tangent = step / span;
            // 앞 마디의 방향을 이어받아 관이 꼬이지 않게 한다. 비틀림은 따로 더한다.
            normal -= tangent * Vector3.Dot(normal, tangent);
            normal = normal.LengthSquared() > 1e-6f ? Vector3.Normalize(normal) : Vector3.Normalize(Vector3.Cross(tangent, new(.31f, .74f, .6f)));
            var binormal = Vector3.Cross(tangent, normal);
            float rest = Radius(look.Shape, u) * look.Size;
            float radius = rest * swell[i];
            float slope = (Radius(look.Shape, MathF.Min(1f, u + 1f / last)) * swell[Math.Min(last, i + 1)]
                - Radius(look.Shape, MathF.Max(0f, u - 1f / last)) * swell[Math.Max(0, i - 1)]) * look.Size / span;
            slope = Math.Clamp(slope, -3f, 3f);
            if (i > 0) q += ds / MathF.Max(rest, .13f * look.Size * 9.6f);
            var flow = View(tangent);
            float roll = twist * u;
            for (int j = 0; j <= Sides; j++)
            {
                float around = (float)j / Sides;
                var (sin, cos) = MathF.SinCos(around * MathF.Tau + roll);
                var radial = normal * cos + binormal * sin;
                _vertices[_vertexCount++] = new Vertex
                {
                    Position = View(path[i] + radial * radius),
                    Normal = View(Vector3.Normalize(radial - tangent * slope)),
                    // 종양에는 빨판이 없는 등 쪽 살결만 접어 입힌다.
                    Skin = new(q, look.Shape == Shape.Bulb ? .3f * MathF.Abs(2f * around - 1f) - .15f : around + .5f),
                    Tangent = flow,
                    Data = new(u, look.Opacity, look.Ember, look.Venom * MathF.Exp(-MathF.Pow((u - .94f) / .06f, 2f)))
                };
            }
        }
        for (int i = 0; i < last; i++)
            for (int j = 0; j < Sides; j++)
            {
                int a = first + i * (Sides + 1) + j, b = a + Sides + 1;
                _indices[_indexCount++] = a;
                _indices[_indexCount++] = b;
                _indices[_indexCount++] = a + 1;
                _indices[_indexCount++] = a + 1;
                _indices[_indexCount++] = b;
                _indices[_indexCount++] = b + 1;
            }
    }

    /// <summary>카메라를 향한 점액 실. <paramref name="drop"/> = 액적이 맺힌 자리.</summary>
    public void Mucus(ReadOnlySpan<Vector3> path, ReadOnlySpan<float> widths, ReadOnlySpan<float> opacity, float drop) =>
        Ribbon(path, widths, opacity, 2f, drop, flat: false);

    /// <summary>바닥에 눕힌 그림자.</summary>
    public void Shadow(ReadOnlySpan<Vector3> path, ReadOnlySpan<float> widths, ReadOnlySpan<float> opacity) =>
        Ribbon(path, widths, opacity, 4f, 0f, flat: true);

    // 폭은 widths 의 두 배. mark 는 셰이더가 살(0~1)과 구별하는 값이다.
    private void Ribbon(ReadOnlySpan<Vector3> path, ReadOnlySpan<float> widths, ReadOnlySpan<float> opacity, float mark, float drop, bool flat)
    {
        int last = path.Length - 1;
        Reserve((last + 1) * 2, last * 6);
        int first = _vertexCount;
        var side = Vector2.UnitY;
        for (int i = 0; i <= last; i++)
        {
            var step = View(path[Math.Min(last, i + 1)] - path[Math.Max(0, i - 1)]);
            side = MathX.NormalizeOr(new Vector2(-step.Y, step.X), side);
            for (int j = -1; j <= 1; j += 2)
            {
                var at = flat
                    ? View(path[i] + new Vector3(side.X, 2f * side.Y, 0f) * (widths[i] * j))
                    : View(path[i]) + new XnaVector3(side.X, side.Y, 0f) * (widths[i] * j);
                _vertices[_vertexCount++] = new Vertex
                {
                    Position = at,
                    Normal = new(0f, 0f, 1f),
                    Skin = new((float)i / last, j),
                    Tangent = step,
                    Data = new(mark, opacity[i], drop, 0f)
                };
            }
        }
        for (int i = 0; i < last; i++)
        {
            int a = first + i * 2;
            _indices[_indexCount++] = a;
            _indices[_indexCount++] = a + 1;
            _indices[_indexCount++] = a + 2;
            _indices[_indexCount++] = a + 2;
            _indices[_indexCount++] = a + 1;
            _indices[_indexCount++] = a + 3;
        }
    }

    private void Reserve(int vertices, int indices)
    {
        if (_vertexCount + vertices > _vertices.Length) Array.Resize(ref _vertices, Math.Max(_vertexCount + vertices, _vertices.Length * 2));
        if (_indexCount + indices > _indices.Length) Array.Resize(ref _indices, Math.Max(_indexCount + indices, _indices.Length * 2));
        _dirty = true;
    }

    /// <summary>지금 걸린 셰이더로 그린다. 정점은 프레임마다 한 번만 올리고 색·높이·법선 패스가 함께 쓴다.</summary>
    public void Draw(GraphicsDevice device)
    {
        if (_indexCount == 0) return;
        if (_vertexBuffer is null || _vertexBuffer.VertexCount < _vertexCount)
        {
            _vertexBuffer?.Dispose();
            _vertexBuffer = new DynamicVertexBuffer(device, typeof(Vertex), _vertices.Length, BufferUsage.WriteOnly);
            _dirty = true;
        }
        if (_indexBuffer is null || _indexBuffer.IndexCount < _indexCount)
        {
            _indexBuffer?.Dispose();
            _indexBuffer = new DynamicIndexBuffer(device, IndexElementSize.ThirtyTwoBits, _indices.Length, BufferUsage.WriteOnly);
            _dirty = true;
        }
        if (_dirty)
        {
            _vertexBuffer.SetData(_vertices, 0, _vertexCount, SetDataOptions.Discard);
            _indexBuffer.SetData(_indices, 0, _indexCount, SetDataOptions.Discard);
            _dirty = false;
        }
        device.SetVertexBuffer(_vertexBuffer);
        device.Indices = _indexBuffer;
        device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, _indexCount / 3);
    }

    public void Dispose()
    {
        _vertexBuffer?.Dispose();
        _indexBuffer?.Dispose();
    }

    // ── 살결 ─────────────────────────────────────────────────

    /// <summary>한 변이 반지름의 2π 배인 정사각 타일. 길이와 둘레로 모두 이어진다. RG = 표면 기울기, B = 살빛(어두운 등 → 창백한 배), A = 빨판 구멍의 그늘.</summary>
    public const int SkinSize = 512;

    public static Color[] BakeSkin()
    {
        const int n = SkinSize;
        var relief = new float[n * n];
        var tissue = new float[n * n];
        var cavity = new float[n * n];
        Parallel.For(0, n, y =>
        {
            float v = (y + .5f) / n;
            // 배(v = 0.5)는 매끈하고 창백하며, 등으로 갈수록 거칠고 어둡다.
            float belly = Smooth(Math.Clamp(1.42f - MathF.Abs(v - .5f) * 6.4f, 0f, 1f));
            for (int x = 0; x < n; x++)
            {
                float u = (x + .5f) / n;
                float big = Tile(u, v, 4, 4, 11), mid = Tile(u, v, 11, 11, 23), fine = Tile(u, v, 34, 34, 37), grain = Tile(u, v, 96, 96, 41);
                // 몸을 두르는 잔주름. 비스듬히 흐르며 자주 끊긴다. 고르게 두르면 갑각류의 마디처럼 보인다.
                float fold = MathF.Sin(MathF.Tau * (17f * u + 2f * v + 1.7f * big + .7f * mid));
                float wrinkle = Ridge(fold * 1.7f) * Math.Clamp(.18f + 2.4f * mid + 1.1f * big, 0f, 1f);
                // 길이를 따라 이어진 근육 결.
                float fiber = Tile(u, v + .05f * MathF.Sin(MathF.Tau * (u * 2f + .3f)), 5, 26, 59);
                // 사마귀 같은 돌기. 등에만 난다.
                float wart = 0f;
                for (int layer = 0; layer < 2; layer++)
                {
                    int cells = layer == 0 ? 7 : 15;
                    float px = u * cells, py = v * cells;
                    int cx = (int)px, cy = (int)py;
                    for (int oy = -1; oy <= 1; oy++)
                    for (int ox = -1; ox <= 1; ox++)
                    {
                        uint key = StableHash.Of((uint)((cx + ox + cells) % cells + 97 * layer), (uint)((cy + oy + cells) % cells + 51));
                        float rx = StableHash.ToUnit(key), ry = StableHash.ToUnit(StableHash.Of(key, 7u)), rr = StableHash.ToUnit(StableHash.Of(key, 13u));
                        if (rr < .42f) continue;
                        float dx = px - (cx + ox + rx), dy = py - (cy + oy + ry);
                        float d = 1f - (dx * dx + dy * dy) / (.10f + .15f * rr);
                        if (d > 0f) wart = MathF.Max(wart, MathF.Sqrt(d) * (layer == 0 ? .8f : .42f) * rr);
                    }
                }
                float vessel = MathF.Max(Ridge((v - .16f - .075f * MathF.Sin(MathF.Tau * (2f * u + .13f)) - .05f * big) * 46f),
                    .7f * Ridge((v - .85f + .06f * MathF.Sin(MathF.Tau * (3f * u + .4f)) + .06f * big) * 58f));
                float back = 1f - belly;
                int k = y * n + x;
                relief[k] = back * (.95f * wart + .26f * wrinkle + .38f * vessel + .34f * fine + .55f * fiber) + .10f * belly * wrinkle + .10f * fine + .055f * grain;
                tissue[k] = .20f + .22f * big + .17f * mid + .11f * fine + .20f * wart * back + .17f * fiber * back - .07f * wrinkle * back - .16f * vessel * back + .47f * belly;
            }
        });

        // 두 줄로 엇갈린 빨판. 몸이 가늘어지면 살결 좌표도 함께 줄어 빨판이 알아서 작아진다.
        const int count = 7;
        for (int row = 0; row < 2; row++)
        for (int m = 0; m < count; m++)
        {
            uint key = StableHash.Of((uint)m, (uint)(row + 71));
            float jitter = StableHash.ToUnit(key) - .5f, scale = .92f + .22f * StableHash.ToUnit(StableHash.Of(key, 3u));
            float cx = (m + .25f + .5f * row + .13f * jitter) / count, cy = .5f + (row == 0 ? -.074f : .074f) + .008f * jitter;
            float r = .058f * scale;
            int reach = (int)(r * 1.5f * n);
            for (int oy = -reach; oy <= reach; oy++)
            for (int ox = -reach; ox <= reach; ox++)
            {
                int x = ((int)(cx * n) + ox + n) % n, y = ((int)(cy * n) + oy + n) % n;
                float d = MathF.Sqrt(ox * ox + oy * oy) / (r * n);
                float a = MathF.Atan2(oy, ox);
                d += .035f * MathF.Sin(3f * a + 5f * jitter) + .02f * MathF.Sin(9f * a);
                float lip = Ridge((d - .80f) * 3.6f), pit = Smooth(Math.Clamp((.70f - d) * 3.4f, 0f, 1f));
                float spoke = pit * Ridge(MathF.Sin(a * 6f) * 1.6f) * Math.Clamp(d * 2.6f, 0f, 1f);
                int k = y * n + x;
                float inside = Smooth(Math.Clamp((1.16f - d) * 5f, 0f, 1f));
                relief[k] = float.Lerp(relief[k], relief[k] * .25f, inside) + 1.25f * lip - 1.15f * pit + .22f * spoke;
                tissue[k] = float.Lerp(tissue[k], .66f + .30f * lip - .38f * pit + .1f * spoke, inside) - .20f * Ridge((d - 1.13f) * 8f);
                cavity[k] = MathF.Max(cavity[k], pit * .92f);
            }
        }

        var data = new Color[n * n];
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            int k = y * n + x;
            float du = relief[y * n + (x + n - 1) % n] - relief[y * n + (x + 1) % n];
            float dv = relief[(y + n - 1) % n * n + x] - relief[(y + 1) % n * n + x];
            data[k] = new Color(.5f + 1.5f * du, .5f + 1.5f * dv, Math.Clamp(tissue[k], 0f, 1f), cavity[k]);
        }
        return data;

        static float Ridge(float x) => MathF.Max(0f, 1f - x * x);
        static float Smooth(float t) => t * t * (3f - 2f * t);

        static float Tile(float u, float v, int px, int py, uint salt)
        {
            float x = u * px, y = v * py;
            int a = (int)MathF.Floor(x), b = (int)MathF.Floor(y);
            float tx = Smooth(x - a), ty = Smooth(y - b);
            return float.Lerp(float.Lerp(H(a, b), H(a + 1, b), tx), float.Lerp(H(a, b + 1), H(a + 1, b + 1), tx), ty) - .5f;
            float H(int i, int j) => StableHash.ToUnit(StableHash.Of((uint)(i % px) + salt * 131u, (uint)(j % py) + salt));
        }
    }
}
