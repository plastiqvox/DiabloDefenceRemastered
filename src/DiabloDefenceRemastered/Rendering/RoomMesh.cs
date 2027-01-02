using System.Runtime.InteropServices;
using System.Text;
using DiabloDefenceRemastered.Core.Assets;
using DiabloDefenceRemastered.Core.Map;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;
using XnaVector4 = Microsoft.Xna.Framework.Vector4;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>방 메시 정점(위치·법선·접선·UV). 접선 w는 바이탱젠트 부호이며 천사상은 절댓값에 가시율을 담는다.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public readonly struct RoomVertex(XnaVector3 pos, XnaVector3 normal, XnaVector4 tangent, XnaVector2 uv) : IVertexType
{
    public readonly XnaVector3 Pos = pos;
    public readonly XnaVector3 Normal = normal;
    public readonly XnaVector4 Tangent = tangent;
    public readonly XnaVector2 Uv = uv;

    public static readonly VertexDeclaration Declaration = new(
        new VertexElement(0, VertexElementFormat.Vector3, VertexElementUsage.Position, 0),
        new VertexElement(12, VertexElementFormat.Vector3, VertexElementUsage.Normal, 0),
        new VertexElement(24, VertexElementFormat.Vector4, VertexElementUsage.Tangent, 0),
        new VertexElement(40, VertexElementFormat.Vector2, VertexElementUsage.TextureCoordinate, 0));

    VertexDeclaration IVertexType.VertexDeclaration => Declaration;
}

/// <summary>
/// 실시간 3D 배경 시험판(2026-11-22 사용자 결정 "FHD·QHD·UHD 지원 — 3D 배경"): 맵 그림 폴더의 <c>room.r3d</c>(Blender 가 지은 방 — <c>export_room.py</c>)를 읽어
/// 재질별 정점·인덱스 버퍼와 질감(밉맵을 직접 만듦 — 1k 질감이 화면에서 크게 줄어 밉맵 없이는 반짝임)으로 둔다.
/// R3D2는 R3D1의 재질 목록 앞에 공유 조각 배치(이름·위치·크기·회전)를 둔다. R3D3은 R3D2의 정점과 인덱스를 재질마다 줄여 담는다(<see cref="RoomPack"/>).
/// </summary>
public sealed class RoomMesh : IDisposable
{
    /// <summary>한 재질의 삼각형 가운데 화면의 한 조각에 놓인 것들: 화면 범위(맵 가운데 세로줄·칸 (0, 0) 의 중심이 원점인 월드 px)와 인덱스 구간.</summary>
    public readonly record struct Chunk(RectF Bounds, int Start, int Triangles)
    {
        private const float Width = 240f, Height = 160f;

        /// <summary>삼각형을 조각 차례로 다시 늘어놓고(<paramref name="idx"/> 를 바꿈) 조각 목록을 만든다. 같은 줄의 조각은 이어져 있어 한 번에 그려진다.</summary>
        internal static Chunk[] Split(RoomVertex[] verts, ref int[] idx)
        {
            static (float X, float Y) Screen(XnaVector3 p) => (32f * (p.X + p.Y), 16f * (p.X - p.Y) - RoomHeightMap.ZPx * p.Z);
            var n = idx.Length / 3;
            var keys = new long[n];
            var order = new int[n];
            for (var t = 0; t < n; t++)
            {
                var (x, y) = Screen((verts[idx[t * 3]].Pos + verts[idx[t * 3 + 1]].Pos + verts[idx[t * 3 + 2]].Pos) / 3f);
                keys[t] = ((long)MathF.Floor(y / Height) + 4096) << 32 | (uint)((int)MathF.Floor(x / Width) + 4096);
                order[t] = t;
            }
            Array.Sort(keys, order);
            var sorted = new int[n * 3];
            var chunks = new List<Chunk>();
            var from = 0;
            RectF box = default;
            for (var i = 0; i < n; i++)
            {
                if (i > from && keys[i] != keys[i - 1])
                {
                    chunks.Add(new Chunk(box, from * 3, i - from));
                    from = i;
                }
                for (var k = 0; k < 3; k++)
                {
                    var v = sorted[i * 3 + k] = idx[order[i] * 3 + k];
                    var (x, y) = Screen(verts[v].Pos);
                    box = i == from && k == 0 ? new RectF(x, y, x, y)
                        : new RectF(MathF.Min(box.X0, x), MathF.Min(box.Y0, y), MathF.Max(box.X1, x), MathF.Max(box.Y1, y));
                }
            }
            if (n > 0) chunks.Add(new Chunk(box, from * 3, n - from));
            idx = sorted;
            return [.. chunks];
        }

        /// <summary>삼각형 차례는 그대로 두고 앞에서부터 잘라 조각 목록만 만든다. 겹친 면은 나중에 그린 쪽이 보이므로 차례를 바꾸지 않으면 그림도 그대로다.
        /// 방은 물건을 하나씩 이어 담아 가까운 삼각형끼리 모여 있다.</summary>
        internal static Chunk[] Slice(RoomVertex[] verts, int[] idx)
        {
            const int size = 512 * 3;
            var chunks = new Chunk[(idx.Length + size - 1) / size];
            Parallel.For(0, chunks.Length, c =>
            {
                var (min, max) = (new Vector2(float.MaxValue), new Vector2(float.MinValue));
                var slice = idx.AsSpan(c * size, Math.Min(size, idx.Length - c * size));
                foreach (var v in slice)
                {
                    var p = verts[v].Pos;
                    var at = new Vector2(32f * (p.X + p.Y), 16f * (p.X - p.Y) - RoomHeightMap.ZPx * p.Z);
                    (min, max) = (Vector2.Min(min, at), Vector2.Max(max, at));
                }
                chunks[c] = new Chunk(new RectF(min.X, min.Y, max.X, max.Y), c * size, slice.Length / 3);
            });
            return chunks;
        }
    }

    public sealed record Part(string Name, Texture2D? Diffuse, Texture2D? Normal, XnaVector4 Color, VertexBuffer Vertices, IndexBuffer Indices, int Triangles)
    {
        /// <summary>화면 조각들. 비어 있으면 통째로 그린다.</summary>
        internal Chunk[] Chunks { get; init; } = [];
        internal bool Paved { get; init; }
        /// <summary>바깥 방의 땅은 두 질감(낙엽·흙)을 섞는다.</summary>
        public Texture2D? Diffuse2 { get; init; }
        public Texture2D? Normal2 { get; init; }
        /// <summary>바깥 방 재질의 거칠기(실내 재질은 <see cref="RoomMeshRenderer"/> 의 표를 쓴다).</summary>
        public float Rough { get; init; }
        /// <summary><c>wild_</c> = 바깥 방 재질(<c>tools/Room3D/wild.py</c>), <c>glow_</c> = 빛을 곱한 뒤 더해 그리는 스스로 빛나는 면.</summary>
        public bool Wild { get; } = Name.StartsWith("wild_", StringComparison.Ordinal);
        public bool Glow { get; } = Name.StartsWith("glow_", StringComparison.Ordinal);
        public bool Uses(Texture2D texture) => Diffuse == texture || Normal == texture || Diffuse2 == texture || Normal2 == texture;
    }

    /// <summary>앞벽 새는 빛 자리 하나: 가운데(Tx, Ty, 높이 — 하위 칸), 폭·높이 폭(하위 칸), 벽이 Tx 를 따라 서면 참, 창살 창이면 참(아니면 빠진 돌 틈).</summary>
    public readonly record struct WallLeak(XnaVector3 At, float Width, float Height, bool AlongX, bool Window);

    private readonly List<Part> _parts;
    private readonly List<Texture2D> _owned;

    private RoomMesh(List<Part> parts, List<Texture2D> owned, (List<XnaVector3> Torches, List<WallLeak> Leaks, List<XnaVector3> Candles, List<float> Glows) marks, int textureOverrides)
    {
        _parts = parts;
        IsRoyal = parts.Exists(p => p.Name == "royal_seal");
        FlakedStone = parts.Find(p => p.Name == RoomMeshRenderer.FrontPart)?.Diffuse;
        _owned = owned;
        Torches = marks.Torches;
        Leaks = marks.Leaks;
        Candles = marks.Candles;
        CandleGlows = marks.Glows;
        TextureOverrides = textureOverrides;
    }

    public IReadOnlyList<Part> Parts => _parts;
    internal int Floor { get; private init; }
    internal bool IsRoyal { get; }
    internal Texture2D? FlakedStone { get; }

    /// <summary>
    /// 높이 지도(2026-11-29 벽·기둥·석관 실시간 그림자 — <see cref="RoomHeightMap"/>): 칸 수 <see cref="HeightCells"/> × <see cref="RoomHeightMap.Res"/> 텍셀 한 변.
    /// 빛 셰이더가 칸 막힘 지도 대신 쓴다. 바닥 위 삼각형이 없으면 null.
    /// </summary>
    public Texture2D? Heights { get; private init; }
    /// <summary>바깥 방의 하늘(<c>sky.json</c>). 실내 방은 null.</summary>
    public RoomSky? Sky { get; private init; }
    /// <summary>사이프러스가 선 방인가(제사장).</summary>
    internal bool HasCypress => _parts.Exists(static p => p.Name == "wild_cypress");
    /// <summary>바깥 방 땅의 흙 질감. 실내 방은 null.</summary>
    internal Texture2D? Soil => _parts.Find(p => p.Name == "wild_ground")?.Diffuse2;
    /// <summary>높이 지도 값 1 의 높이(하위 칸).</summary>
    public float HeightMax => Sky?.Top ?? RoomHeightMap.MaxZ;
    /// <summary>따로 움직이는 관 뚜껑. 없는 방은 null.</summary>
    internal LooseLid? Lid { get; private init; }
    /// <summary>열리는 문짝. 없는 방은 null.</summary>
    internal SwingGate? Door { get; private init; }
    /// <summary>길목을 막는 울타리들의 모양(<see cref="BrierGate"/>), 앵커 이름마다. 없는 방은 비어 있다.</summary>
    internal IReadOnlyDictionary<string, BrierShape> Briers { get; private init; } = new Dictionary<string, BrierShape>();
    /// <summary>바깥 방에서 새가 내려앉을 만한 자리: 길섶의 그루터기와 쓰러진 줄기의 윗면(메시 좌표).</summary>
    internal IReadOnlyList<Vector3> Perches { get; private init; } = [];
    /// <summary>수의를 덮은 시체의 볼록한 데(한 칸에 하나). 까마귀가 앉고 파리가 꼬인다.</summary>
    internal IReadOnlyList<Vector3> Carrion { get; private init; } = [];
    private EarthMap? _earth;
    /// <summary>바깥 방에서 그 칸 좌표의 땅 높이. 땅이 없는 자리는 null.</summary>
    internal float? GroundAt(float tx, float ty) => _earth?.At(tx, ty);

    /// <summary>바깥 방 땅의 높이를 성긴 격자에 담은 것. 풀의 키를 재고 낙엽을 눕힐 때 쓴다.</summary>
    private sealed class EarthMap
    {
        private const float Cell = 0.25f;
        private const int Side = 384;
        private readonly float[] _z = new float[Side * Side];

        public EarthMap(RoomVertex[] earth, int[] idx)
        {
            Array.Fill(_z, float.NaN);
            for (var t = 0; t + 2 < idx.Length; t += 3)
            {
                XnaVector3 a = earth[idx[t]].Pos, b = earth[idx[t + 1]].Pos, c = earth[idx[t + 2]].Pos;
                var turn = (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
                if (MathF.Abs(turn) < 1e-9f) continue;
                var (x0, x1) = (Spot(MathF.Min(a.X, MathF.Min(b.X, c.X))), Spot(MathF.Max(a.X, MathF.Max(b.X, c.X))) + 1);
                var (y0, y1) = (Spot(-MathF.Max(a.Y, MathF.Max(b.Y, c.Y))), Spot(-MathF.Min(a.Y, MathF.Min(b.Y, c.Y))) + 1);
                for (var y = Math.Max(0, y0); y <= Math.Min(Side - 1, y1); y++)
                    for (var x = Math.Max(0, x0); x <= Math.Min(Side - 1, x1); x++)
                    {
                        var (px, py) = (x * Cell - Off - a.X, -(y * Cell - Off) - a.Y);
                        var u = (px * (c.Y - a.Y) - py * (c.X - a.X)) / turn;
                        var v = ((b.X - a.X) * py - (b.Y - a.Y) * px) / turn;
                        if (u >= -0.01f && v >= -0.01f && u + v <= 1.02f) _z[y * Side + x] = a.Z + (b.Z - a.Z) * u + (c.Z - a.Z) * v;
                    }
            }
        }

        private const float Off = 12f;
        private static int Spot(float v) => (int)MathF.Floor((v + Off) / Cell);

        public float? At(float tx, float ty)
        {
            var (x, y) = ((tx + Off) / Cell, (ty + Off) / Cell);
            var (i, j) = ((int)MathF.Floor(x), (int)MathF.Floor(y));
            if (i < 0 || j < 0 || i >= Side - 1 || j >= Side - 1) return null;
            var k = j * Side + i;
            var z = float.Lerp(float.Lerp(_z[k], _z[k + 1], x - i), float.Lerp(_z[k + Side], _z[k + Side + 1], x - i), y - j);
            return float.IsNaN(z) ? null : z;
        }
    }

    /// <summary>풀잎마다 뿌리에서 잰 높이를 접선 x 에 적는다. 이 재질은 법선 그림이 없어 접선을 쓰지 않는다.</summary>
    private static void Measure(RoomVertex[] grass, EarthMap earth)
    {
        for (var i = 0; i < grass.Length; i++)
        {
            ref var g = ref grass[i];
            g = new RoomVertex(g.Pos, g.Normal, new XnaVector4(MathF.Max(0f, g.Pos.Z - (earth.At(g.Pos.X, -g.Pos.Y) ?? g.Pos.Z)), 0f, 0f, g.Tangent.W), g.Uv);
        }
    }

    // 숲의 비탈에서도 뿌리와 묘비의 실제 밑동을 따라 흙 그늘이 붙는다. 접선의 부호는 유지한다.
    private static void ShadeBase(RoomVertex[] vertices, EarthMap earth)
    {
        for (int i = 0; i < vertices.Length; i++)
        {
            ref var v = ref vertices[i];
            if (earth.At(v.Pos.X, -v.Pos.Y) is not { } ground) continue;
            float depth = Math.Clamp(1f - (v.Pos.Z - ground) / 0.38f, 0f, 1f);
            if (depth <= 0f) continue;
            var tangent = v.Tangent;
            tangent.W *= 1f - 0.68f * depth * depth;
            v = new RoomVertex(v.Pos, v.Normal, tangent, v.Uv);
        }
    }

    /// <summary>제사장의 포석과 단. 숲은 성문 앞의 wild_pave만 따로 고른다.</summary>
    internal static bool IsPaving(string part) => part is "wild_slab" or "wild_slab_old" or "wild_stone" or "wild_mossy";

    // 방 파일은 같은 재질의 돌을 하나로 합친다. UV 경계에서 나뉜 정점까지 이어 돌 한 장씩 줄눈을 좁힌다.
    private static void TightenJoints(RoomVertex[] stones, int[] indices, RoomWalk? walk)
    {
        var parent = new int[stones.Length];
        var first = new Dictionary<Vector3, int>(stones.Length);
        for (int i = 0; i < stones.Length; i++)
        {
            var p = stones[i].Pos;
            var key = new Vector3(p.X, p.Y, p.Z);
            parent[i] = first.TryAdd(key, i) ? i : first[key];
        }
        int Root(int i)
        {
            while (parent[i] != i)
            {
                parent[i] = parent[parent[i]];
                i = parent[i];
            }
            return i;
        }
        for (int i = 0; i < indices.Length; i += 3)
        {
            int a = Root(indices[i]), b = Root(indices[i + 1]), c = Root(indices[i + 2]);
            parent[a] = parent[b] = parent[c] = Math.Min(a, Math.Min(b, c));
        }

        var bounds = new Dictionary<int, (XnaVector3 Min, XnaVector3 Max)>();
        // 숲의 돌은 그림에도 굵은 줄눈이 있다. 한 장 안쪽을 향해 UV를 조금 좁혀 이중 테를 없앤다.
        var uv = walk is null ? new Dictionary<int, (XnaVector2 Sum, int Count)>() : null;
        for (int i = 0; i < stones.Length; i++)
        {
            int id = parent[i] = Root(i);
            var p = stones[i].Pos;
            if (uv is not null)
            {
                var (sum, count) = uv.GetValueOrDefault(id);
                uv[id] = (sum + stones[i].Uv, count + 1);
            }
            bounds[id] = bounds.TryGetValue(id, out var box)
                ? (XnaVector3.Min(box.Min, p), XnaVector3.Max(box.Max, p)) : (p, p);
        }
        var fit = new Dictionary<int, (XnaVector3 Center, float Scale)>();
        foreach (var (id, box) in bounds)
        {
            var size = box.Max - box.Min;
            var center = (box.Min + box.Max) * 0.5f;
            // 같은 재질로 만든 담·난간과 작은 파편은 제자리에 둔다.
            float width = MathF.Max(size.X, size.Y);
            if (walk is not null && (width is < 0.32f or > 2.7f || size.Z is < 0.10f or > 0.46f ||
                MathF.Abs(box.Max.Z - walk.At(new TileCoord(center.X, -center.Y))) > 0.22f)) continue;
            float extra = walk is null ? 0.069f : 0.040f;
            fit[id] = (center, MathF.Min(0.060f, extra / MathF.Max(0.1f, width)));
        }
        for (int i = 0; i < stones.Length; i++)
        {
            if (!fit.TryGetValue(parent[i], out var slab)) continue;
            ref var s = ref stones[i];
            var p = s.Pos;
            p.X += (p.X - slab.Center.X) * slab.Scale;
            p.Y += (p.Y - slab.Center.Y) * slab.Scale;
            var sample = s.Uv;
            if (uv is not null)
            {
                var (sum, count) = uv[parent[i]];
                sample = XnaVector2.Lerp(sample, sum / count, 0.058f);
            }
            s = new RoomVertex(p, s.Normal, s.Tangent, sample);
        }
    }

    // 같은 위치의 정점은 UV 경계 양쪽에서 똑같이 움직인다. 높이 지도도 이 위치로 만든다.
    private static RoomVertex Settle(RoomVertex s, float dz)
    {
        // 걷는 면은 경사로라서 계단 코가 그보다 약 0.15칸 높다. 드러난 코를 더 깊게 깎는다.
        float weight = Math.Clamp(MathF.Min((0.16f + dz) * 10f, (0.20f - dz) * 20f), 0f, 1f);
        if (weight <= 0f) return s;
        var p = s.Pos;
        // 여러 장에 걸친 완만한 침하와 국소적으로 떨어져 나간 돌 조각. 경사로 법선도 돌린다.
        var (a, da) = MathF.SinCos(2.3f * p.X + 1.1f * p.Y);
        var (b, db) = MathF.SinCos(1.6f * p.X - 3.2f * p.Y);
        var (c, dc) = MathF.SinCos(11f * p.X + 7f * p.Y + b);
        var (d, dd) = MathF.SinCos(5f * p.X - 15f * p.Y + 2f * a);
        float chip = MathF.Max(0, c + d - 1.40f);
        float bite = 0.098f + 0.15f * Math.Clamp((dz - 0.04f) * 10f, 0f, 1f);
        float cut = bite * chip * chip;
        p.Z += weight * (0.011f * a + 0.008f * b - 0.006f - cut);
        // 움푹 팬 곳은 정점 간격보다 좁아 실제 기울기의 절반만 법선에 반영한다.
        var slopeA = new Vector2(2.3f, 1.1f) * da;
        var slopeB = new Vector2(1.6f, -3.2f) * db;
        var fracture = (new Vector2(11f, 7f) + slopeB) * dc + (new Vector2(5f, -15f) + 2f * slopeA) * dd;
        var slope = 0.011f * slopeA + 0.008f * slopeB - bite * chip * fracture;
        var n = s.Normal - new XnaVector3(slope.X, slope.Y, 0) * (weight * s.Normal.Z);
        return new RoomVertex(p, XnaVector3.Normalize(n), s.Tangent, s.Uv);
    }

    // 파일의 48바이트 정점은 그대로 두고 포석만 GPU에 올릴 때 색을 덧붙인다.
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private readonly struct PavingVertex(RoomVertex stone, Color mask)
    {
        public readonly RoomVertex Stone = stone;
        public readonly Color Mask = mask;
        public static readonly VertexDeclaration Declaration = new(
            [.. RoomVertex.Declaration.GetVertexElements(),
             new VertexElement(RoomVertex.Declaration.VertexStride, VertexElementFormat.Color, VertexElementUsage.Color, 0)]);

        public static VertexBuffer Upload(GraphicsDevice device, RoomVertex[] stones, RoomWalk? walk)
        {
            var painted = new PavingVertex[stones.Length];
            for (var i = 0; i < stones.Length; i++)
            {
                ref var s = ref stones[i];
                // 숲의 포석은 흙과 수면에 이미 맞춰져 있어 높이를 유지한다.
                float level = walk?.At(new TileCoord(s.Pos.X, -s.Pos.Y)) ?? 0f;
                if (walk is not null) s = Settle(s, s.Pos.Z - level);
                float dz = s.Pos.Z - level;
                // R은 발 디딜 높이에서 팬 깊이, G는 닳는 모따기, B는 담과 난간을 뺀 바닥.
                float depth = Math.Clamp((0.022f - dz) / 0.060f, 0f, 1f);
                float bevel = Math.Clamp(1f - MathF.Abs(s.Normal.Z - 0.78f) * 4.8f, 0f, 1f);
                painted[i] = new(s, new Color(depth, bevel, walk is null || MathF.Abs(dz) < 0.20f ? 1f : 0f, 1f));
            }
            var buffer = new VertexBuffer(device, Declaration, painted.Length, BufferUsage.WriteOnly);
            buffer.SetData(painted);
            return buffer;
        }
    }

    /// <summary>위를 보는 낮은 윗면 가운데 한 칸 안에서 가장 높은 점들.</summary>
    private static void FindPerches(RoomVertex[] verts, Dictionary<(int, int), Vector3> best, float low = 0.35f)
    {
        foreach (var v in verts)
        {
            if (v.Normal.Z < 0.72f || v.Pos.Z < low || v.Pos.Z > 1.9f) continue;
            var key = ((int)MathF.Floor(v.Pos.X), (int)MathF.Floor(v.Pos.Y));
            if (!best.TryGetValue(key, out var b) || v.Pos.Z > b.Z) best[key] = new Vector3(v.Pos.X, v.Pos.Y, v.Pos.Z);
        }
    }

    /// <summary>걷는 면의 높이. 평평한 방은 null.</summary>
    public RoomWalk? Walk { get; private init; }
    /// <summary>높이 지도가 덮는 하위 칸 수(한 변 — 메시가 닿는 가장 먼 칸까지).</summary>
    public int HeightCells { get; private init; }

    /// <summary>직접 제작한 질감으로 바꿔 읽은 고유 경로 수. 원본 방 메시의 기하·UV는 그대로 쓴다.</summary>
    public int TextureOverrides { get; }

    /// <summary>
    /// 벽 횃불 불꽃 자리(Tx, Ty, 높이 — 하위 칸, 2026-11-24 "불이 매쉬로 고정돼 이글거리지 않음"): 방 메시 옆 <c>torches.json</c>. 없으면 빈 목록.
    /// 불꽃은 메시가 아니라 <c>WorldRenderer</c> 가 불 그림(움직임)·일렁이는 빛으로 그린다.
    /// </summary>
    public IReadOnlyList<XnaVector3> Torches { get; }

    /// <summary>
    /// 납골당 촛불 무리의 켜진 심지 끝(Tx, Ty, 높이 — 하위 칸, 2026-12-04 납골당 소품): <c>torches.json</c> 의 <c>candles</c>. 없으면 빈 목록(예전 방 메시).
    /// <c>WorldRenderer</c> 가 횃불처럼 작은 입체 불·바닥 빛을 그린다.
    /// </summary>
    public IReadOnlyList<XnaVector3> Candles { get; }
    /// <summary><see cref="Candles"/> 마다의 빛 배율(없으면 1). 0 이면 불꽃만 그리고 둘레를 비추지 않는다. 여러 자루를 모아 세운 초는 한 자루가 빛을 맡는다.</summary>
    public IReadOnlyList<float> CandleGlows { get; }

    /// <summary>
    /// 앞 두 변 벽의 빠진 돌 틈·창살 창(2026-12-03 사용자 "벽돌이 빠져 빛이 새게"): <c>torches.json</c> 의 <c>leaks</c>. 없으면 빈 목록.
    /// 높이 지도에는 틈이 없어 빛 셰이더로는 틈 안이 그림자라, <c>WorldRenderer</c> 가 빛 곱한 뒤 따뜻한 빛을 더해 그린다.
    /// </summary>
    public IReadOnlyList<WallLeak> Leaks { get; }

    /// <summary>
    /// <paramref name="path"/> 의 방 메시. 질감 경로는 <paramref name="assetRoot"/> 기준. 읽지 못하면 예외.
    /// <c>r3d/tex/</c> 질감은 같은 하위 경로의 <c>own/r3d/tex/</c> PNG가 있으면 우선 읽는다(없으면 원본). 방 메시를 다시 굽지 않아도 된다.
    /// <paramref name="shared"/> 를 주면 질감을 그 사전에서 같이 쓴다(방마다 같은 질감 — 밉맵을 방마다 다시 만들지 않음, 내리기는 사전 주인이).
    /// </summary>
    public static RoomMesh Load(GraphicsDevice device, string path, string assetRoot, Dictionary<string, Texture2D?>? shared = null)
        => Load(device, path, assetRoot, shared, new RoomCarvings());

    internal static RoomMesh Load(GraphicsDevice device, string path, string assetRoot, Dictionary<string, Texture2D?>? shared,
                                  RoomCarvings carvings, int floor = 0, MapDef? map = null)
    {
        using var r = new BinaryReader(File.OpenRead(path), Encoding.UTF8);
        var format = Encoding.ASCII.GetString(r.ReadBytes(4));
        if (format is not ("R3D1" or "R3D2" or "R3D3")) throw new InvalidDataException($"방 메시 형식이 아니다: {path}");
        carvings.Prepare(r, assetRoot, format != "R3D1" ? r.ReadInt32() : 0);
        var packed = format == "R3D3";
        if (floor is >= 1 and <= 4 && map is not null) carvings.Dress(assetRoot, floor, map);
        var count = r.ReadInt32();
        var parts = new List<Part>(count);
        var owned = new List<Texture2D>();
        var cache = shared ?? new Dictionary<string, Texture2D?>(StringComparer.Ordinal);
        var overrides = new HashSet<string>(StringComparer.Ordinal);
        var raised = new List<XnaVector3>();   // 바닥 위 삼각형(높이 지도)
        Texture2D? Tex(string rel, string? materialOverride = null)
        {
            // 앞 두 변은 작은 화면에서도 거친 석재가 읽히도록 전용 색상 질감을 쓴다. 파일이 없으면 메시의 원래 재질로 돌아간다.
            if (materialOverride is not null && File.Exists(Path.Combine(assetRoot, materialOverride.Replace('/', Path.DirectorySeparatorChar))))
            {
                rel = materialOverride;
                overrides.Add(rel);
            }
            if (rel.Length == 0) return null;
            // 생성한 PNG 재질은 OwnAssets/r3d/tex/에 둔다. 없으면 방 메시가 가리킨 원본 질감을 쓴다.
            if (rel.StartsWith("r3d/tex/", StringComparison.Ordinal))
            {
                var own = "own/" + Path.ChangeExtension(rel, ".png").Replace('\\', '/');
                if (File.Exists(Path.Combine(assetRoot, own.Replace('/', Path.DirectorySeparatorChar))))
                {
                    rel = own;
                    overrides.Add(own);
                }
            }
            if (cache.TryGetValue(rel, out var t)) return t;
            var full = Path.Combine(assetRoot, rel.Replace('/', Path.DirectorySeparatorChar));
            t = File.Exists(full) ? LoadMipmapped(device, full) : null;
            if (t is not null && shared is null) owned.Add(t);
            cache[rel] = t;
            return t;
        }
        var folder = Path.GetDirectoryName(path) ?? "";
        var sky = RoomSky.Read(Path.Combine(folder, "sky.json"), rel =>
        {
            var full = Path.Combine(assetRoot, rel.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(full)) return null;
            using var s = File.OpenRead(full);
            var t = Texture2D.FromStream(device, s);
            owned.Add(t);
            return t;
        });
        var lid = sky?.Lid is { } mark ? new LooseLid(mark) : null;
        var gate = sky?.Door is { } way ? new SwingGate(way) : null;
        var walk = RoomWalk.Read(Path.Combine(folder, "walk.bin"));
        void Upload(string name, Texture2D? diffuse, Texture2D? normal, XnaVector4 color, RoomVertex[] verts, int[] idx, float rough = 0f, Texture2D? diffuse2 = null, Texture2D? normal2 = null)
        {
            if (verts.Length == 0 || idx.Length < 3) return;
            var paved = diffuse is not null && normal is not null &&
                ((sky is { Wet: > 0f } && walk is not null && IsPaving(name)) || (sky?.Door is not null && name == "wild_pave"));
            VertexBuffer vb;
            if (paved)
            {
                TightenJoints(verts, idx, walk);
                vb = PavingVertex.Upload(device, verts, walk);
            }
            else
            {
                vb = new VertexBuffer(device, RoomVertex.Declaration, verts.Length, BufferUsage.WriteOnly);
                vb.SetData(verts);
            }
            // 매달린 물체를 바닥부터 찬 벽으로 해석하면 아래 촛불까지 차단된다. 천장 그림자는 VolumeLight에서 투영한다.
            // 바깥 방에서는 머리 위 가지와 얇은 잎, 덩굴, 사이프러스, 벽 밖으로 튀어나온 돌과 벽감의 천장(wild_vault*), 절벽, 땅 자체도 뺀다(가지 그림자는 Moonlight 가 미리 구운 그림으로 드리운다).
            if (name is not ("runner" or "pall" or "emblem" or "vault" or "wild_ground" or "wild_bough" or "wild_leaf" or "wild_fern" or "wild_stick" or "wild_cliff" or "wild_face1" or "wild_face2" or "wild_ivy" or "wild_cypress") && !name.StartsWith("wild_vault", StringComparison.Ordinal) && !name.StartsWith("glow_", StringComparison.Ordinal) && !(floor == 2 && name is ("effigy" or "ormolu" or "links")))
                CollectRaised(verts, idx, raised);
            // 방은 화면보다 몇 배 넓다. 화면 조각마다 모아 두고 보이는 조각만 그린다.
            // 바깥 방의 땅과 숲은 넓게 이어져 있어 화면 차례로 다시 모은다.
            var chunks = name.StartsWith("wild_", StringComparison.Ordinal) ? Chunk.Split(verts, ref idx) : Chunk.Slice(verts, idx);
            var ib = new IndexBuffer(device, IndexElementSize.ThirtyTwoBits, idx.Length, BufferUsage.WriteOnly);
            ib.SetData(idx);
            parts.Add(new Part(name, diffuse, normal, color, vb, ib, idx.Length / 3) { Rough = rough, Diffuse2 = diffuse2, Normal2 = normal2, Chunks = chunks, Paved = paved });
        }
        RoomVertex[]? earth = null;
        EarthMap? land = null;
        var perches = new Dictionary<(int, int), Vector3>();
        var carrion = new Dictionary<(int, int), Vector3>();
        Action? layEarth = null;
        for (var m = 0; m < count; m++)
        {
            var name = Str(r);
            // 두 질감을 섞는 재질은 경로 둘을 | 로 잇는다
            var diffusePath = Str(r).Split('|');
            var normalPath = Str(r).Split('|');
            var diffuse = Tex(diffusePath[0], name == "front" ? "own/r3d/tex/front_wall_stone/diff.png" : FloorTexture(name, floor, "diff"));
            var normal = Tex(normalPath[0], FloorTexture(name, floor, "nor"));
            var color = new XnaVector4(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            var rough = r.ReadSingle();   // 바깥 방 재질만 쓴다
            var nv = r.ReadInt32();
            var ni = r.ReadInt32();
            // 정점(float 12 = RoomVertex 48바이트, 작은 끝)·인덱스를 한 번에 읽는다 — float 하나씩 읽으면 큰 방(정점 수십만)에서 수 초 걸렸음
            // 줄여 담은 재질은 풀린 크기가 남은 길이보다 크다. zlib 은 1032배까지 줄이므로 그보다 크면 깨진 파일이다
            if (nv < 0 || ni < 0 || nv * 48L + ni * 4L > (r.BaseStream.Length - r.BaseStream.Position) * (packed ? 1032L : 1L))
                throw new InvalidDataException($"방 메시가 잘렸다: {path}");
            var (verts, idx) = carvings.ReadPart(r.BaseStream, name, nv, ni, packed);
            // 먼저 구운 숲 메시에는 고인 물이 납작한 판으로 들어 있다. 물은 StillWater 가 따로 그리므로 판은 버리고, 판 밑이라 까맣게 구워진 땅의 가림을 걷는다
            if (name == "wild_water")
            {
                if (earth is not null) Uncover(earth, verts, idx);
                continue;
            }
            if (name == "wild_ground")
            {
                if (sky is not null) land = new EarthMap(verts, idx);
                gate?.Beyond(name, ref verts, ref idx);
                earth = verts;
                layEarth = () => Upload(name, diffuse, normal, color, verts, idx, rough, diffusePath.Length > 1 ? Tex(diffusePath[1]) : null, normalPath.Length > 1 ? Tex(normalPath[1]) : null);
                continue;
            }
            gate?.Beyond(name, ref verts, ref idx);
            if (name == "wild_fern" && land is not null) Measure(verts, land);
            if (gate is not null && land is not null && name is ("wild_trunk" or "wild_bank" or "wild_stone" or "wild_stone_old"))
                ShadeBase(verts, land);
            if (name is "wild_stump1" or "wild_stump2" or "wild_log" or "wild_oldwood") FindPerches(verts, perches);
            if (name is "wild_shroud" or "wild_rag") FindPerches(verts, carrion, 0.12f);
            if (lid?.Take(device, name, verts, ref idx) is { } loose)
            {
                parts.Add(new Part(name, diffuse, normal, color, loose.Vertices, loose.Indices, loose.Triangles) { Rough = rough });
                CollectRaised(loose.Placed, loose.Order, raised);
            }
            if (gate?.Take(device, name, verts, ref idx) is { } leaves)
            {
                parts.Add(new Part(name, diffuse, normal, color, leaves.Vertices, leaves.Indices, leaves.Triangles) { Rough = rough });
                CollectRaised(leaves.Model, leaves.Order, raised);
            }
            if (name == "floor" && overrides.Contains(FloorTexture(name, floor, "diff") ?? ""))
                for (var i = 0; i < verts.Length; i++)
                    verts[i] = new RoomVertex(verts[i].Pos, verts[i].Normal, verts[i].Tangent, verts[i].Uv * FloorScale[floor]);
            Upload(name, diffuse, normal, color, verts, idx, rough, diffusePath.Length > 1 ? Tex(diffusePath[1]) : null, normalPath.Length > 1 ? Tex(normalPath[1]) : null);
        }
        layEarth?.Invoke();
        // 재질 순서와 무관하게 땅과 같은 흙 질감과 법선을 쓴다.
        if (parts.Find(p => p.Name == "wild_ground") is { Diffuse2: { } soil, Normal2: { } grain })
            for (int i = 0; i < parts.Count; i++)
                if (parts[i].Paved) parts[i] = parts[i] with { Diffuse2 = soil, Normal2 = grain };
        foreach (var (name, texture, color, normal) in RoomCarvings.Finishes)
        {
            var (verts, idx) = carvings.ReadPart(Stream.Null, name, 0, 0);
            if (idx.Length == 0) continue;
            var pathBase = $"own/r3d/tex/{texture}/";
            Upload(name, Tex(pathBase + "diff.png"), normal ? Tex(pathBase + "nor.png") : null, color, verts, idx);
        }
        var cells = 1;
        foreach (var v in raised) cells = Math.Max(cells, (int)MathF.Ceiling(MathF.Max(v.X, -v.Y) + 0.5f));
        cells = Math.Min(cells, MaxHeightCells);
        var heights = raised.Count > 0 ? RoomHeightMap.Build(device, raised, cells, sky?.Top ?? RoomHeightMap.MaxZ) : null;
        if (heights is not null) owned.Add(heights);
        if (heights is not null) gate?.Shade(heights);
        return new RoomMesh(parts, owned, ReadTorches(Path.Combine(folder, "torches.json")), overrides.Count)
        {
            Heights = heights,
            Sky = sky,
            Lid = lid,
            Door = gate,
            Walk = walk,
            _earth = land,
            Perches = [.. perches.Values],
            Carrion = [.. carrion.Values],
            Briers = BrierShape.Read(Path.Combine(folder, "brier.bin")),
            Floor = floor,
            HeightCells = cells,
        };
    }

    /// <summary>층마다 다른 바닥 돌. 1층은 방 메시의 석판 그대로, 2층 자갈돌·3층 바둑판 대리석·4층 조각난 점판암. 파일이 없으면 원래 석판으로 돌아간다.</summary>
    private static string? FloorTexture(string part, int floor, string map)
        => part == "floor" && floor is >= 2 and <= 4 ? $"own/r3d/tex/floor_{floor}/{map}.png" : null;

    /// <summary>층 바닥 그림의 배율(작을수록 돌이 크다).</summary>
    private static readonly float[] FloorScale = [1f, 1f, 0.52f, 0.86f, 0.72f];

    /// <summary>높이 지도 한 변 칸 수 상한(엇나간 정점 하나로 텍스처가 커지지 않게).</summary>
    private const int MaxHeightCells = 128;

    /// <summary>납작한 판(<paramref name="plate"/>)에 덮인 땅 정점의 주변광 가림(접선 w)을 트인 땅만큼 올린다.</summary>
    private static void Uncover(RoomVertex[] earth, RoomVertex[] plate, int[] idx)
    {
        const float Cell = 0.06f, Open = 0.92f;
        var covered = new HashSet<(int, int)>();
        for (var t = 0; t + 2 < idx.Length; t += 3)
        {
            XnaVector3 a = plate[idx[t]].Pos, b = plate[idx[t + 1]].Pos, c = plate[idx[t + 2]].Pos;
            var turn = (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
            if (MathF.Abs(turn) < 1e-9f) continue;
            var (x0, x1) = ((int)MathF.Floor(MathF.Min(a.X, MathF.Min(b.X, c.X)) / Cell), (int)MathF.Floor(MathF.Max(a.X, MathF.Max(b.X, c.X)) / Cell));
            var (y0, y1) = ((int)MathF.Floor(MathF.Min(a.Y, MathF.Min(b.Y, c.Y)) / Cell), (int)MathF.Floor(MathF.Max(a.Y, MathF.Max(b.Y, c.Y)) / Cell));
            for (var y = y0; y <= y1; y++)
                for (var x = x0; x <= x1; x++)
                {
                    var (px, py) = ((x + 0.5f) * Cell - a.X, (y + 0.5f) * Cell - a.Y);
                    var u = (px * (c.Y - a.Y) - py * (c.X - a.X)) / turn;
                    var v = ((b.X - a.X) * py - (b.Y - a.Y) * px) / turn;
                    if (u >= -0.05f && v >= -0.05f && u + v <= 1.05f) covered.Add((x, y));
                }
        }
        for (var i = 0; i < earth.Length; i++)
        {
            ref var e = ref earth[i];
            var (x, y) = ((int)MathF.Floor(e.Pos.X / Cell), (int)MathF.Floor(e.Pos.Y / Cell));
            if (MathF.Abs(e.Tangent.W) >= Open || !(covered.Contains((x, y)) || covered.Contains((x - 1, y)) || covered.Contains((x + 1, y)) || covered.Contains((x, y - 1)) || covered.Contains((x, y + 1)))) continue;
            e = new RoomVertex(e.Pos, e.Normal, new XnaVector4(e.Tangent.X, e.Tangent.Y, e.Tangent.Z, e.Tangent.W < 0f ? -Open : Open), e.Uv);
        }
    }

    /// <summary>바닥 위(<see cref="RoomHeightMap.FloorZ"/> 넘게 솟은) 삼각형을 모은다(높이 지도).</summary>
    private static void CollectRaised(RoomVertex[] verts, int[] idx, List<XnaVector3> into)
    {
        for (var t = 0; t + 2 < idx.Length; t += 3)
        {
            var a = verts[idx[t]].Pos;
            var b = verts[idx[t + 1]].Pos;
            var c = verts[idx[t + 2]].Pos;
            if (MathF.Max(a.Z, MathF.Max(b.Z, c.Z)) <= RoomHeightMap.FloorZ) continue;
            into.Add(a);
            into.Add(b);
            into.Add(c);
        }
    }

    private static (List<XnaVector3> Torches, List<WallLeak> Leaks, List<XnaVector3> Candles, List<float> Glows) ReadTorches(string file)
    {
        var list = new List<XnaVector3>();
        var leaks = new List<WallLeak>();
        var candles = new List<XnaVector3>();
        var glows = new List<float>();
        if (!File.Exists(file)) return (list, leaks, candles, glows);
        using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(file));
        if (doc.RootElement.TryGetProperty("torches", out var arr))
            foreach (var t in arr.EnumerateArray())
                list.Add(new XnaVector3(t[0].GetSingle(), t[1].GetSingle(), t[2].GetSingle()));
        // [Tx, Ty, 높이, 폭, 높이 폭, 벽 방향(0 = Ty 따라, 1 = Tx 따라), 종류(0 틈·1 창)] — export_room.py
        if (doc.RootElement.TryGetProperty("leaks", out var la))
            foreach (var l in la.EnumerateArray())
                leaks.Add(new WallLeak(new XnaVector3(l[0].GetSingle(), l[1].GetSingle(), l[2].GetSingle()), l[3].GetSingle(), l[4].GetSingle(), l[5].GetInt32() == 1, l[6].GetInt32() == 1));
        if (doc.RootElement.TryGetProperty("candles", out var ca))
            foreach (var c in ca.EnumerateArray())
            {
                candles.Add(new XnaVector3(c[0].GetSingle(), c[1].GetSingle(), c[2].GetSingle()));
                glows.Add(c.GetArrayLength() > 3 ? c[3].GetSingle() : 1f);
            }
        return (list, leaks, candles, glows);
    }

    private static string Str(BinaryReader r) => Encoding.UTF8.GetString(r.ReadBytes(r.ReadInt32()));

    /// <summary>임시 질감을 올렸다 되읽지 않고, PNG를 푼 메모리에서 바로 밉맵을 만든다.</summary>
    internal static Texture2D LoadMipmapped(GraphicsDevice device, string full)
    {
        var image = StbImageSharp.ImageResult.FromMemory(File.ReadAllBytes(full), StbImageSharp.ColorComponents.RedGreenBlueAlpha);
        // Texture2D.FromStream 기본 처리와 똑같이 완전 투명한 점만 검게 한다. 반투명한 점의 색은 그대로 둔다.
        DefaultColorProcessors.ZeroTransparentPixels(image.Data);
        var tex = new Texture2D(device, image.Width, image.Height, true, SurfaceFormat.Color);
        tex.SetData(0, null, image.Data, 0, image.Data.Length);
        FillMips(tex, MemoryMarshal.Cast<byte, Color>(image.Data));
        return tex;
    }

    internal static Texture2D WithMips(GraphicsDevice device, Color[] data, int w, int h)
    {
        var tex = new Texture2D(device, w, h, true, SurfaceFormat.Color);
        tex.SetData(0, null, data, 0, data.Length);
        FillMips(tex, data);
        return tex;
    }

    private static void FillMips(Texture2D tex, ReadOnlySpan<Color> data)
    {
        if (tex.LevelCount <= 1) return;
        int w = tex.Width, h = tex.Height;
        // 첫 축소 뒤에는 이미 읽은 앞쪽부터 덮어쓸 수 있다. 원본은 건드리지 않는다.
        var next = new Color[Math.Max(1, w / 2) * Math.Max(1, h / 2)];
        for (var level = 1; level < tex.LevelCount; level++)
        {
            var nw = Math.Max(1, w / 2);
            var nh = Math.Max(1, h / 2);
            for (var y = 0; y < nh; y++)
                for (var x = 0; x < nw; x++)
                {
                    int x0 = Math.Min(w - 1, x * 2), x1 = Math.Min(w - 1, x * 2 + 1), y0 = Math.Min(h - 1, y * 2), y1 = Math.Min(h - 1, y * 2 + 1);
                    Color a = data[y0 * w + x0], b = data[y0 * w + x1], c = data[y1 * w + x0], d = data[y1 * w + x1];
                    next[y * nw + x] = new Color((a.R + b.R + c.R + d.R + 2) / 4, (a.G + b.G + c.G + d.G + 2) / 4, (a.B + b.B + c.B + d.B + 2) / 4, (a.A + b.A + c.A + d.A + 2) / 4);
                }
            tex.SetData(level, null, next, 0, nw * nh);
            data = next.AsSpan(0, nw * nh);
            w = nw;
            h = nh;
        }
    }

    public void Dispose()
    {
        foreach (var p in _parts)
        {
            p.Vertices.Dispose();
            p.Indices.Dispose();
        }
        foreach (var t in _owned) t.Dispose();
    }
}

/// <summary>
/// 방 메시 그리기(<c>RoomMesh.fx</c>): 색(WorldRT)·바닥 y(빛 바닥 버퍼)·법선(빛 법선 버퍼) 세 패스. 깊이는 <see cref="DepthOf"/> 와 같은 D 로 — 스프라이트도 같은 식으로 맞물린다.
/// </summary>
public sealed class RoomMeshRenderer : IDisposable
{
    /// <summary>질감 법선 세기(시험판 첫 값).</summary>
    public const float NormalStrength = 1.2f;
    /// <summary>
    /// 바닥 입체감(패럴랙스, 2026-11-29 사용자 "돌바닥 틈과 요철이 실제로 파인 것처럼"): 가장 깊은 틈의 UV 밀림(질감 UV 단위)과
    /// 색 질감 밝기 → 높이 범위(돌바닥 밝기 5%·50% 백분위 0.35·0.45 둘레 — 이 아래는 틈 바닥, 위는 돌 윗면).
    /// 0.03 은 틈 가장자리가 들쭉날쭉해 조금 줄임(과장 0.12 로 돌 옆면이 카메라 쪽에 드러나는 것 — 시선 부호 — 을 확인).
    /// </summary>
    public const float ParallaxScale = 0.025f, ParallaxLow = 0.33f, ParallaxHigh = 0.47f;

    /// <summary>
    /// 재질별 거칠기 맵. XY는 홈과 닳은 면의 GGX 거칠기, ZW는 원본 색 질감에서 두 면을 나누는 밝기 범위다.
    /// 같은 돌 질감을 쓰는 벽·몰딩·금속 장식도 광택이 다르다. 왕실 직물은 어두운 천보다 밝은 금실만 빛난다.
    /// </summary>
    private static XnaVector4 Roughness(string part) => part switch
    {
        "iron" or "links" => new(0.59f, 0.28f, 0.20f, 0.32f),
        "gilt" or "ormolu" => new(0.46f, 0.27f, 0.39f, 0.58f),
        "briar" => new(.42f, .21f, .25f, .61f),
        "effigy" => new(.82f, .57f, .31f, .60f),
        "floor" => new(0.83f, 0.65f, 0.36f, 0.51f),
        "trim" or "grave_slab" => new(0.76f, 0.47f, 0.32f, 0.59f),
        "rubble" => new(0.88f, 0.66f, 0.32f, 0.59f),
        "bone" or "bone_stack" or "bone_pile" or "front_bones" or "loose_bones" => new(0.80f, 0.52f, 0.22f, 0.59f),
        "wall" or "front" or "ledge" or "vault" => new(0.84f, 0.65f, 0.33f, 0.58f),
        "wood" => new(0.84f, 0.70f, 0.20f, 0.38f),
        "wax" => new(0.72f, 0.42f, 0.43f, 0.64f),
        "royal_seal" or "front_seal" or "royal_velvet" or "front_velvet" or "pall" or "emblem" or "runner" => new(0.85f, 0.37f, 0.25f, 0.56f),
        _ => new(0.85f, 0.85f, 0f, 1f),
    };
    private readonly Effect _fx;
    private Texture2D? _floorWear, _stoneGrain;

    private RoomMeshRenderer(Effect fx) => _fx = fx;

    public static RoomMeshRenderer? TryLoad(GraphicsDevice device, IAppLog log)
    {
        try
        {
            var fx = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "RoomMesh.mgfxo")));
            return new RoomMeshRenderer(fx);
        }
        catch (Exception e)
        {
            log.Info($"ROOM3D shader=off reason=\"{e.GetType().Name}: {e.Message}\"");
            return null;
        }
    }

    /// <summary>
    /// 시선 깊이 범위(이 방 — D 의 최소와 1/폭). 셰이더(RoomMesh.fx·SpriteNoShadow.fx)가 N 으로 같은 식을 셰이더 안에서 계산한다 —
    /// 상수로 넘긴 값이 OpenGL 변환에서 깊이에 제대로 반영되지 않았다(2026-11-22 시험판). 이 함수는 문서·시험용 기준식.
    /// </summary>
    public static (float Min, float Inv) DepthRange(IsoMath iso)
    {
        var min = -0.6123724f * (2f * iso.N + 2f) - 0.5f * 6f;
        var max = 0.6123724f * 2f + 0.5f * 2f;
        return (min, 1f / (max - min));
    }

    /// <summary>Depth = 색을 쓰지 않고 깊이만.</summary>
    public enum Pass { Color, Ground, Normal, Depth }

    /// <summary>
    /// 앞 두 변 허리 높이 벽 재질(<c>tools/Room3D</c> 의 <c>front</c>): 보이는 면(카메라 쪽 바깥 면)이 방 안 빛을 등져 보통 법선 빛으로는 새까만 덩어리였다.
    /// 2026-11-29 에는 법선 없음(알파 0)으로 적어 바닥처럼 거리로만 비췄는데, 그러면 돌 윗면·옆면 구별과 주변광 가림이 없어 판처럼 보였다(2026-12-03 사용자 "위쪽 벽처럼 돌 사이사이 음영").
    /// 이제 법선을 길이 <see cref="FrontNormalLength"/> 로 적어 표시한다 — <c>LightAdd.fx</c> 가 감싸는 빛(등진 면도 어느 정도 밝게)으로 비추고, 주변광 가림은 보통 벽처럼 받는다.
    /// </summary>
    public const string FrontPart = "front";
    /// <summary>앞벽 표시 법선 길이(보통 1, 유닛 0.5 — 8비트 버퍼에서도 셋이 갈린다).</summary>
    public const float FrontNormalLength = 0.75f;
    public float SurfaceTime { get; set; }
    private readonly XnaVector3[] _braziers = new XnaVector3[6];
    private Texture2D? _royalVeins;
    private Task<Color[]>? _veinBake;
    private float _writhe;

    internal void SetRoyalHall(RoomMesh mesh, RoyalHall? hall)
    {
        if (hall is { } royal && _royalVeins is null)
        {
            // 왕이 변이하는 순간에 멈칫하지 않도록 방에 들어설 때 굽기 시작한다.
            _veinBake ??= BakeRoots(mesh);
            if (_veinBake.IsCompleted || royal.Growth > 0f)
            {
                var side = (int)MathF.Sqrt(_veinBake.GetAwaiter().GetResult().Length);
                _royalVeins = new Texture2D(_fx.GraphicsDevice, side, side);
                _royalVeins.SetData(_veinBake.Result);
                _veinBake = null;
            }
        }
        _fx.Parameters["Rupture"].SetValue(new XnaVector3(hall?.Time ?? -1f, hall?.Growth ?? 0f, hall?.Depth ?? 0f));
        _torn = hall is { Growth: > 0f };
        _fx.Parameters["Veins"].SetValue(_royalVeins ?? mesh.FlakedStone);
        // 뿌리는 평소 느리게 뒤척이다가 왕의 촉수가 돋으면 함께 날뛰고, 왕이 죽으면 멎는다.
        _writhe = .029f * MathF.Exp(-MathF.Max(0f, hall?.Time ?? 0f)) + .066f * (hall?.Growth ?? 0f);
        var n = 0;
        foreach (var tip in mesh.Torches)
        {
            if (!RoyalHall.IsBrazier(tip)) continue;
            _braziers[n++] = new XnaVector3(tip.X, tip.Y, hall?.Flame(tip) ?? 1f);
            if (n == _braziers.Length) break;
        }
        Array.Clear(_braziers, n, _braziers.Length - n);
        if (n > 0) _fx.Parameters["Braziers"]?.SetValue(_braziers);
    }

    // 핏줄이 해골과 왕관을 비켜 가도록 문장 그림의 밝기를 함께 넘긴다.
    private static Task<Color[]> BakeRoots(RoomMesh mesh)
    {
        const int level = 2;
        var seal = new float[] { .2f };
        foreach (var part in mesh.Parts)
        {
            if (part is not { Name: "royal_seal", Diffuse: { Format: SurfaceFormat.Color } art } || art.LevelCount <= level || art.Width != art.Height) continue;
            var side = art.Width >> level;
            var pixels = new Color[side * side];
            art.GetData(level, null, pixels, 0, pixels.Length);
            seal = Array.ConvertAll(pixels, c => (.299f * c.R + .587f * c.G + .114f * c.B) / 255f);
        }
        return Task.Run(() => RoyalRoots.Bake(seal));
    }

    /// <summary>
    /// 가림 걷기(2026-11-24 "주인공을 가리는 벽 반투명"): 주인공 발(월드 px). 있으면 그보다 앞에 선 벽·기둥의 몸 둘레를 격자 무늬로 걸러 낸다(세 패스 같은 무늬).
    /// 프레임마다 그리기 전에 <see cref="SetCutaway"/> 로 넣는다.
    /// </summary>
    private Vector2? _cutFoot;
    private float _cutLift;
    private XnaVector3 _cutPx;

    /// <param name="foot">주인공 발(월드 px), 없으면 끔.</param>
    /// <param name="camera">대상 왼쪽 위의 월드 px(카메라).</param>
    /// <param name="scale">렌더 배율(월드 px → 대상 px) — 무늬가 대상 픽셀마다라 카메라가 움직여도 흔들리지 않는다.</param>
    /// <param name="lift">주인공이 올라선 높이(월드 px). 제 발밑의 단은 걷어 내지 않는다.</param>
    public void SetCutaway(Vector2? foot, Vector2 camera, float scale, float lift = 0f)
    {
        _cutLift = lift / RoomHeightMap.ZPx;
        _cutFoot = foot;
        _cutPx = new XnaVector3(camera.X, camera.Y, scale);
    }

    /// <summary>화면에 보이는 월드 범위. 이 안의 조각만 그린다.</summary>
    public RectF View { get; set; }
    private float _originX, _originY;   // 칸 (0, 0) 의 중심(월드 px) — 조각 범위의 원점
    private bool _torn;                 // 왕좌에 금이 가 셰이더가 그 자리를 걷어 낸다

    private static readonly BlendState NoColor = new() { Name = "RoomNoColor", ColorWriteChannels = ColorWriteChannels.None };
    /// <summary>먼저 채운 깊이와 견줄 때의 아주 작은 여유(깊이 눈금 넷). 셰이더가 달라 계산 끝자리가 어긋나는 그래픽카드에서도 보이는 면에 구멍이 나지 않게 한다.
    /// 이때는 깊이를 다시 적어, 문짝과 문틀처럼 거의 겹친 면에서 나중에 그린 쪽이 아니라 가까운 쪽이 보이게 한다.</summary>
    private static readonly RasterizerState Nudged = new() { Name = "RoomNudged", CullMode = CullMode.None, DepthBias = -4f / (1 << 24) };

    /// <summary>깊이만 그릴 때와 색을 그릴 때의 깊이가 끝자리까지 같은 그래픽카드인가. NVIDIA 에서 점 하나까지 같음을 확인했고(2027-01-02), 여유도 다시 적기도 없이 3번 방에서 한 장에 1.3ms 를 더 아낀다.</summary>
    private bool? _exact;

    public void Draw(GraphicsDevice device, RoomMesh mesh, Pass pass, Matrix toClip, IsoMath iso, float cameraY, float sealRed = 0f)
    {
        (_originX, _originY) = (32f * iso.N, iso.H + 16f);
        var p = _fx.Parameters;
        p["ToClip"]?.SetValue(toClip);
        p["IsoN"]?.SetValue((float)iso.N);
        p["IsoH16"]?.SetValue(iso.H + 16f);
        p["CameraY"]?.SetValue(cameraY);
        p["FloorIndex"]?.SetValue((float)mesh.Floor);
        p["SurfaceTime"]?.SetValue(SurfaceTime);
        p["WearTexture"]?.SetValue(_floorWear ??= FloorWear.Create(device));
        p["FlakeTexture"]?.SetValue(mesh.Sky is null ? mesh.FlakedStone ?? _floorWear : (_stoneGrain ??= FloorWear.StoneGrain(device)));
        p["NormalStrength"]?.SetValue(NormalStrength);
        p["ParallaxRange"]?.SetValue(mesh.Sky is null ? new XnaVector2(ParallaxLow, ParallaxHigh) : new XnaVector2(PavedLow, PavedHigh));
        _sway = mesh.HasCypress ? CypressSway : WindSway;
        _forest = mesh.Sky?.Door is not null;
        _valley = mesh.Sky?.Valley is not null;
        p["Rain"]?.SetValue(mesh.Sky?.Wet ?? 0f);
        // 불가의 돌은 말라 있다
        p["Warmth"]?.SetValue(mesh.Sky?.Fires is [var fire, ..] ? new XnaVector3(fire.At.X, fire.At.Y, 1.9f * fire.Size) : new XnaVector3(0f, 0f, 0.001f));
        p["CutPos"]?.SetValue(_cutFoot is { } cf ? new XnaVector3(cf.X, cf.Y, 1f) : XnaVector3.Zero);
        p["CutLift"]?.SetValue(_cutLift);
        p["CutPx"]?.SetValue(_cutPx);
        // 색과 법선은 픽셀마다 비싸다. 깊이를 먼저 채워 두면 뒤에 가려질 면은 계산하지 않는다.
        var ahead = pass is Pass.Color or Pass.Normal;
        if (ahead || pass == Pass.Depth) DrawDepth(device, mesh);
        if (pass == Pass.Depth) return;
        var technique = _fx.Techniques[pass.ToString()];
        device.BlendState = BlendState.Opaque;
        var exact = _exact ??= device.Adapter.Description.StartsWith("NVIDIA", StringComparison.OrdinalIgnoreCase);
        device.DepthStencilState = ahead && exact ? DepthStencilState.DepthRead : DepthStencilState.Default;
        device.RasterizerState = ahead && !exact ? Nudged : RasterizerState.CullNone;
        device.SamplerStates[0] = SamplerState.AnisotropicWrap;
        device.SamplerStates[1] = SamplerState.AnisotropicWrap;
        foreach (var part in mesh.Parts)
        {
            if (part.Glow) continue;
            if (part.Wild)
            {
                DrawWild(device, part, pass);
                continue;
            }
            // 융단과 상감의 무늬는 평평하고 바닥 두개골의 눈은 이미 파여 있다. 색으로 높이를 다시 추정하지 않는다.
            p["ParallaxScale"]?.SetValue(part.Name is "royal_velvet" or "royal_seal" or "front_velvet" or "front_seal" or "loose_bones" or "pall" or "emblem" or "runner" or "mourner" ? 0f : ParallaxScale);
            Move(part, mesh.Floor);
            // 앞벽 선반과 왕실 깃발도 방 안 횃불을 등진다.
            p["NormalLength"]?.SetValue(part.Name is FrontPart or "front_bones" or "front_velvet" or "front_seal" ? FrontNormalLength : 1f);
            p["Roughness"]?.SetValue(Roughness(part.Name));
            p["Wet"]?.SetValue(part.Name == "floor" ? 1f : 0f);
            p["Rubble"]?.SetValue(part.Name == "rubble" && mesh.FlakedStone is not null ? 1f : 0f);
            var weather = part.Name switch
            {
                "wall" or "front" or "trim" or "ledge" or "rubble" => 1f,
                "iron" or "links" => 2f,
                "coals" => 3f,
                "vault" => 4f,
                "mourner" => 5f,
                "effigy" => 6f,
                "gilt" when mesh.IsRoyal => 7f,
                "ormolu" when mesh.Floor is 2 or 3 => 7f,
                "pall" or "runner" or "royal_velvet" or "front_velvet" => 8f,
                "emblem" or "royal_seal" or "front_seal" => 9f,
                _ => 0f
            };
            p["Weather"]?.SetValue(weather);
            _fx.CurrentTechnique = pass == Pass.Color && weather >= 6f ? _fx.Techniques["Relic"] : technique;
            p["MatColor"]?.SetValue(part.Color);
            if (pass == Pass.Color)
            {
                p["SealRed"]?.SetValue(part.Name == "front_seal" ? sealRed : 0f);
                p["SealRim"]?.SetValue(mesh.IsRoyal && part.Name == "trim" ? 1f : 0f);
            }
            p["HasDiffuse"]?.SetValue(part.Diffuse is null ? 0f : 1f);
            p["HasNormal"]?.SetValue(part.Normal is null ? 0f : 1f);
            if (part.Diffuse is not null) p["DiffuseTexture"]?.SetValue(part.Diffuse);
            if (part.Normal is not null) p["NormalTexture"]?.SetValue(part.Normal);
            Submit(device, part);
        }
        foreach (var gate in Gates)
            foreach (var part in gate.At(device, mesh, SurfaceTime))
                DrawWild(device, part, pass, rooted: false);
        if (mesh.Sky is not null)
            foreach (var part in Life?.Parts ?? [])
                DrawWild(device, part, pass);
        device.DepthStencilState = DepthStencilState.Default;
        device.RasterizerState = RasterizerState.CullNone;
    }

    /// <summary>색을 쓰는 패스와 같은 것을 같은 자리에 깊이로만 그린다. 질감을 읽지 않아 훨씬 싸다.</summary>
    private void DrawDepth(GraphicsDevice device, RoomMesh mesh)
    {
        device.BlendState = NoColor;
        device.DepthStencilState = DepthStencilState.Default;
        device.RasterizerState = RasterizerState.CullNone;
        var (cut, solid) = (_fx.Techniques[nameof(Pass.Depth)], _fx.Techniques["Solid"]);
        void Fill(RoomMesh.Part part, bool rooted = true)
        {
            // 땅은 색 패스에서도 걷어 내지 않는다
            _fx.CurrentTechnique = part.Name == "wild_ground" || !_torn && _cutFoot is null ? solid : cut;
            if (part.Wild) MoveWild(part, rooted); else Move(part, mesh.Floor);
            Submit(device, part);
            if (part.Wild) Rest();
        }
        foreach (var part in mesh.Parts)
            if (!part.Glow) Fill(part);
        foreach (var gate in Gates)
            foreach (var part in gate.At(device, mesh, SurfaceTime)) Fill(part, rooted: false);
        if (mesh.Sky is not null)
            foreach (var part in Life?.Parts ?? []) Fill(part);
    }

    /// <summary>정점을 움직이는 매개변수. 패스마다 다르면 깊이가 어긋난다.</summary>
    private void Move(RoomMesh.Part part, int floor)
    {
        _fx.Parameters["Swing"]?.SetValue(floor == 2 && part.Name is ("effigy" or "ormolu" or "links") ? 1f : 0f);
        _fx.Parameters["Writhe"]?.SetValue(part.Name == "briar" ? _writhe : 0f);
    }

    /// <summary>바깥 방 재질의 <see cref="Move"/>. 그린 뒤에는 <see cref="Rest"/> 로 되돌린다.</summary>
    private void MoveWild(RoomMesh.Part part, bool rooted)
    {
        var p = _fx.Parameters;
        p["Swing"]?.SetValue(0f);
        p["Writhe"]?.SetValue(0f);
        p["Sway"]?.SetValue(part.Name is "wild_bough" or "wild_trunk" or "wild_cypress" ? _sway : 0f);
        p["Flutter"]?.SetValue(part.Name switch { "wild_ivy" => 0.030f, "wild_cypress" => 0.022f, _ => 0f });
        // 고사리와 풀은 크게 눕고, 덤불과 가지는 끝만 조금 휜다
        p["Bend"]?.SetValue(part.Name switch { "wild_fern" => new XnaVector2(1f, rooted ? 1f : 0f), "wild_bough" => new XnaVector2(0.10f, 0f), _ => XnaVector2.Zero });
        p["Walkers"]?.SetValue(Walkers);
    }

    private void Rest()
    {
        var p = _fx.Parameters;
        p["Sway"]?.SetValue(0f);
        p["Flutter"]?.SetValue(0f);
        p["Bend"]?.SetValue(XnaVector2.Zero);
    }

    /// <summary>바깥 방에서 함께 그릴 낙엽·까마귀·하루살이.</summary>
    internal ForestLife? Life { get; set; }
    /// <summary>풀을 헤치고 지나가는 이들(Tx, Ty, 세기).</summary>
    internal XnaVector4[] Walkers { get; } = new XnaVector4[6];

    /// <summary>방과 함께 모든 패스에 그리는 가시 울타리들.</summary>
    public IReadOnlyList<BrierGate> Gates { get; set; } = [];

    /// <summary>바깥 방 재질 하나. 매개변수와 상태는 <see cref="Draw"/> 가 이미 넣었다.</summary>
    private void DrawWild(GraphicsDevice device, RoomMesh.Part part, Pass pass, bool rooted = true)
    {
        var p = _fx.Parameters;
        var ground = part.Name == "wild_ground";
        var paved = part.Paved && part.Diffuse2 is not null && part.Normal2 is not null;
        _fx.CurrentTechnique = _fx.Techniques[pass switch
        {
            Pass.Color => ground ? "WildGround" : paved ? "WildPaved" : "Wild",
            Pass.Ground => "WildDepth",
            _ => ground ? "WildGroundNormals" : paved ? "WildPavedNormals" : "WildNormals",
        }];
        p["ParallaxScale"]?.SetValue(paved ? PavedDepth : 0f);
        MoveWild(part, rooted);
        p["NormalLength"]?.SetValue(1f);
        p["Roughness"]?.SetValue(new XnaVector4(part.Rough, part.Rough, 0f, 1f));
        if (pass == Pass.Ground)
        {
            var stone = _valley && (RoomMesh.IsPaving(part.Name) || part.Name is "wild_vault" or "wild_vault_old" or "wild_cliff");
            p["ValleyStone"]?.SetValue(stone ? 1f : 0f);
        }
        p["ForestSurface"]?.SetValue(!_forest ? XnaVector4.Zero : part.Name switch
        {
            "wild_trunk" or "wild_bank" => XnaVector4.UnitX,
            "wild_stone" or "wild_stone_old" => XnaVector4.UnitY,
            "wild_door" or "wild_gate_arch" => XnaVector4.UnitZ,
            "wild_gate_strap" or "wild_gate_brass" or "wild_gate_lock" => XnaVector4.UnitW,
            _ => XnaVector4.Zero,
        });
        p["MatColor"]?.SetValue(part.Color);
        p["HasDiffuse"]?.SetValue(part.Diffuse is null ? 0f : 1f);
        p["HasNormal"]?.SetValue(part.Normal is null ? 0f : 1f);
        if (part.Diffuse is not null) p["DiffuseTexture"]?.SetValue(part.Diffuse);
        if (part.Normal is not null) p["NormalTexture"]?.SetValue(part.Normal);
        if (part.Diffuse2 is not null) p["Diffuse2"]?.SetValue(part.Diffuse2);
        if (part.Normal2 is not null) p["Normal2"]?.SetValue(part.Normal2);
        Submit(device, part);
        Rest();
    }

    /// <summary>나무가 밤바람에 흔들리는 폭(높이 한 칸마다).</summary>
    private const float WindSway = 0.0045f;
    /// <summary>제사장의 사이프러스는 숲의 나무보다 가늘고 절벽 바람을 바로 맞는다.</summary>
    private const float CypressSway = 0.013f;
    /// <summary>제사장 포석의 팬 자국: 색 질감 밝기의 바닥·윗면과 깊이(질감 UV 단위). 돌 사이의 틈은 메시에 이미 있어 얕게 둔다.</summary>
    private const float PavedLow = 0.20f, PavedHigh = 0.36f, PavedDepth = 0.010f;
    private float _sway = WindSway;
    private bool _forest, _valley;

    private static readonly BlendState GlowAdd = new()
    {
        Name = "RoomGlowAdd",
        ColorSourceBlend = Blend.One, ColorDestinationBlend = Blend.One, AlphaSourceBlend = Blend.Zero, AlphaDestinationBlend = Blend.One,
    };

    /// <summary>스스로 빛나는 면(<c>glow_*</c>)을 빛을 곱한 뒤의 월드에 더한다. 방과 캐릭터의 깊이로 가린다. <paramref name="power"/> = 재질 이름마다의 세기.</summary>
    public void DrawGlow(GraphicsDevice device, RoomMesh mesh, Matrix toClip, IsoMath iso, DepthStencilState depth, Func<string, float> power)
    {
        var p = _fx.Parameters;
        device.BlendState = GlowAdd;
        device.DepthStencilState = depth;
        device.RasterizerState = RasterizerState.CullNone;
        p["ToClip"]?.SetValue(toClip);
        p["IsoN"]?.SetValue((float)iso.N);
        p["IsoH16"]?.SetValue(iso.H + 16f);
        p["Swing"]?.SetValue(0f);
        p["Writhe"]?.SetValue(0f);
        _fx.CurrentTechnique = _fx.Techniques["Glow"];
        foreach (var part in mesh.Parts)
        {
            if (!part.Glow || power(part.Name) is not (> 0f and var k)) continue;
            p["MatColor"]?.SetValue(part.Color);
            p["GlowPower"]?.SetValue(k);
            Submit(device, part);
        }
    }

    /// <summary>이어서 그리며 넘어갈 안 보이는 삼각형 수. 잘게 나눌수록 그리는 횟수가 늘어 오히려 느리다.
    /// 2027-01-02 에 0·1536·6000·20000 을 번갈아 재어 골랐다(2번 방의 한 장이 0 이면 통째로 그릴 때보다 0.7ms 느리고 6000 이면 0.5ms 빠르다).</summary>
    private const int Gap = 6000;

    private void Submit(GraphicsDevice device, RoomMesh.Part part)
    {
        device.SetVertexBuffer(part.Vertices);
        device.Indices = part.Indices;
        foreach (var ep in _fx.CurrentTechnique.Passes)
        {
            ep.Apply();
            if (part.Chunks.Length == 0)
            {
                device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, part.Triangles);
                continue;
            }
            // 이어진 조각은 한 번에. 바람에 흔들리는 가지와 꿈틀거리는 뿌리(많이 움직일 때 12px 가까이)가 가장자리에서 끊기지 않게 조금 넓게 본다
            var seen = View.Inflate(16f);
            int start = 0, triangles = 0;
            foreach (var c in part.Chunks)
            {
                if (c.Bounds.X1 + _originX < seen.X0 || c.Bounds.X0 + _originX > seen.X1 || c.Bounds.Y1 + _originY < seen.Y0 || c.Bounds.Y0 + _originY > seen.Y1) continue;
                // 사이가 짧으면 안 보이는 것까지 함께 그리는 편이 나눠 그리기보다 싸다
                if (triangles > 0 && c.Start - (start + triangles * 3) <= Gap * 3) triangles = (c.Start - start) / 3 + c.Triangles;
                else
                {
                    if (triangles > 0) device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, start, triangles);
                    (start, triangles) = (c.Start, c.Triangles);
                }
            }
            if (triangles > 0) device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, start, triangles);
        }
    }

    public void Dispose()
    {
        foreach (var gate in Gates) gate.Dispose();
        _floorWear?.Dispose();
        _stoneGrain?.Dispose();
        _royalVeins?.Dispose();
        _fx.Dispose();
    }
}
