using System.Runtime.InteropServices;
using System.Text;
using DiabloDefenceRemastered.Core.Map;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Rectangle = Microsoft.Xna.Framework.Rectangle;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;
using XnaVector4 = Microsoft.Xna.Framework.Vector4;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 울타리 하나의 다 자란 모습(<c>brier.bin</c>, <c>tools/Room3D/brier.py</c>). 배경 숲과 같은 부품으로 짓고 주변광 가림까지 구워 두었다.
/// 뿌리 하나, 덤불 하나가 저마다 한 조각이라 게임이 조각마다 땅에서 들어 올린다.
/// </summary>
internal sealed class BrierShape
{
    /// <summary>한 조각의 받침점, 기울 축, 솟는 때와 걸리는 시간(초), 묻혀 있던 깊이, 그때 숙인 각.</summary>
    public readonly record struct Piece(Vector3 Foot, Vector3 Axis, float Start, float Grow, float Sink, float Lean, bool Root);

    /// <summary>조각 하나가 한 재질에서 차지하는 꼭짓점.</summary>
    public readonly record struct Run(int Piece, int From, int Count);

    /// <summary>한 재질의 삼각형 차례. 색과 질감은 방 메시에서 같은 이름의 재질을 찾아 쓴다.</summary>
    public readonly record struct Skin(string Material, int From, int Count);

    public required Piece[] Pieces { get; init; }
    /// <summary>흙이 들썩이는 자리와 때.</summary>
    public required (Vector3 At, float Start)[] Heaves { get; init; }
    public required RoomVertex[] Vertices { get; init; }
    public required int[] Indices { get; init; }
    public required Run[] Runs { get; init; }
    public required Skin[] Skins { get; init; }
    /// <summary>앞에서부터 이만큼이 뿌리의 꼭짓점이다. 배경처럼 줄기와 뿌리만 높이 지도에 들어간다.</summary>
    public required int Solid { get; init; }

    /// <summary>앵커 이름마다의 울타리. 파일이 없으면 비어 있다.</summary>
    public static IReadOnlyDictionary<string, BrierShape> Read(string file)
    {
        var all = new Dictionary<string, BrierShape>(StringComparer.Ordinal);
        if (!File.Exists(file)) return all;
        using var r = new BinaryReader(new MemoryStream(File.ReadAllBytes(file)));
        if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "BRI1") throw new InvalidDataException($"울타리 형식이 아니다: {file}");
        string Text() => Encoding.UTF8.GetString(r.ReadBytes(r.ReadInt32()));
        Vector3 Point() => new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
        T[] Many<T>(Func<T> one)
        {
            var list = new T[r.ReadInt32()];
            for (var i = 0; i < list.Length; i++) list[i] = one();
            return list;
        }
        for (var left = r.ReadInt32(); left > 0; left--)
        {
            var name = Text();
            var pieces = Many(() => new Piece(Point(), Point(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle() > 0f));
            var heaves = Many(() => (new Vector3(r.ReadSingle(), r.ReadSingle(), 0f), r.ReadSingle()));
            var (vertices, indices, runs, solid) = (new List<RoomVertex>(), new List<int>(), new List<Run>(), 0);
            var skins = Many(() =>
            {
                var (material, from) = (Text(), indices.Count);
                for (var n = r.ReadInt32(); n > 0; n--)
                {
                    var (piece, nv, ni, first) = (r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), vertices.Count);
                    vertices.AddRange(MemoryMarshal.Cast<byte, RoomVertex>(r.ReadBytes(nv * 48)));
                    foreach (var i in MemoryMarshal.Cast<byte, int>(r.ReadBytes(ni * 4))) indices.Add(first + i);
                    runs.Add(new Run(piece, first, nv));
                }
                if (material == "wild_trunk") solid = vertices.Count;
                return new Skin(material, from, indices.Count - from);
            });
            all[name] = new BrierShape { Pieces = pieces, Heaves = heaves, Vertices = [.. vertices], Indices = [.. indices], Runs = [.. runs], Skins = skins, Solid = solid };
        }
        return all;
    }
}

/// <summary>
/// 숲길에서 싸우는 동안 길목을 막는 뿌리와 가시덤불(2026-12-26). 흙이 들썩이며 길가 나무의 뿌리가 기어 나와 엮이고, 마른 가지와 덤불이 그 사이를 메운다.
/// 싸움이 끝나면 덤불부터 땅속으로 물러난다. 배경 숲과 같은 부품·재질·깊이·법선으로 그려 달빛과 촛불을 그대로 받는다.
/// </summary>
/// <remarks>좌표는 방 메시와 같다(X = Tx, Y = −Ty, Z = 위, 단위 = 하위 칸).</remarks>
public sealed class BrierGate : IDisposable
{
    /// <summary>다 자라기까지와 다 물러나기까지의 시간(초).</summary>
    public const float CloseTime = 1.7f, OpenTime = 1.6f;

    private const float Never = float.PositiveInfinity;
    private const int SoilAcross = 17, ClodCorners = 6, SoilSamples = 5, Clods = 34;
    private const float SoilStep = 0.1f;

    private enum Rest { No, Buried, Grown }

    private readonly record struct Clod(Vector3 From, Vector3 Speed, float Size, float Start, float Spin);

    private readonly string _name;
    private readonly Vector3 _origin, _along, _across;
    private readonly float _length, _seed;
    private readonly int _soilAlong;
    private BrierShape? _shape;
    private (float S, float N, float Start)[] _heaves = [];
    private Clod[] _clods = [];
    private Rest[] _rest = [];
    private Shift?[] _moves = [];
    private float[]? _mounds;
    private RoomVertex[] _vertices = [];
    private int[] _indices = [];
    private int _vertexCount, _indexCount;
    private DynamicVertexBuffer? _vertexBuffer;
    private IndexBuffer? _indexBuffer;
    private RoomMesh.Part[] _whole = [], _parts = [];
    private Color[]? _ground, _raised;
    private RoomMesh? _shaded;
    private Rectangle _patch;
    private float _closed = Never, _opened = Never, _drawn = -1f;

    /// <summary>길을 가로지르는 선의 두 끝(하위 칸). <paramref name="name"/> = 지도의 앵커 이름.</summary>
    public BrierGate(string name, TileCoord from, TileCoord to, int seed)
    {
        (_name, From, To) = (name, from, to);
        _origin = new Vector3(from.Tx, -from.Ty, 0f);
        var line = new Vector3(to.Tx, -to.Ty, 0f) - _origin;
        _length = line.Length();
        _along = line / _length;
        _across = new Vector3(-_along.Y, _along.X, 0f);
        _seed = seed * 1.713f;
        _soilAlong = (int)MathF.Ceiling((_length + 1.6f) / SoilStep) + 1;
    }

    public TileCoord From { get; }
    public TileCoord To { get; }

    /// <summary>막고 있는 동안 참. 자라기 시작한 순간부터 물러나기 시작할 때까지다.</summary>
    public bool Blocks => _closed < Never && _opened == Never;

    public void Close(float now)
    {
        (_closed, _opened, _drawn) = (now, Never, -1f);
        Array.Clear(_rest);
    }

    public void Open(float now)
    {
        if (Blocks) (_opened, _drawn) = (now, -1f);
    }

    private static float Range(Random rng, float a, float b) => a + (b - a) * rng.NextSingle();
    private static float Smooth(float v) => (v = Math.Clamp(v, 0f, 1f)) * v * (3f - 2f * v);

    /// <summary>막는 선을 따라 <paramref name="s"/>, 선에서 옆으로 <paramref name="n"/>, 높이 <paramref name="z"/>.</summary>
    private Vector3 At(float s, float n, float z) => _origin + _along * s + _across * n + Vector3.UnitZ * z;

    /// <summary>지금 시각의 모습. 움직이는 동안에만 다시 짓는다. 아직 솟지 않았거나 다 물러났으면 비어 있다.</summary>
    internal IReadOnlyList<RoomMesh.Part> At(GraphicsDevice device, RoomMesh room, float now)
    {
        if (_ground is null && room.Heights is { } map && room.Briers.TryGetValue(_name, out var shape)) Ready(device, room, map, shape);
        if (_shape is null || now < _closed) return [];
        if (now >= _opened + OpenTime)
        {
            if (_parts.Length > 0) Shade(room, clear: true);
            return _parts = [];
        }
        var settled = _opened == Never ? _closed + CloseTime + 0.3f : Never;
        if (_drawn == now || (_drawn >= settled && _parts.Length > 0)) return _parts;
        _drawn = now;
        Build(_shape, now - _closed, _opened == Never ? -1f : now - _opened);
        Shade(room, clear: false);
        return _parts = _whole;
    }

    /// <summary>방을 처음 그릴 때 버퍼를 만들고 원래 높이를 읽어 둔다. 싸움이 시작되는 순간에 하면 화면이 한 번 걸린다.</summary>
    private void Ready(GraphicsDevice device, RoomMesh room, Texture2D map, BrierShape shape)
    {
        _shape = shape;
        _heaves = Array.ConvertAll(shape.Heaves, h => (Vector3.Dot(h.At - _origin, _along), Vector3.Dot(h.At - _origin, _across), h.Start));
        var rng = new Random((int)(_seed * 100f));
        _clods = new Clod[Clods];
        for (var i = 0; i < _clods.Length; i++)
        {
            var (s, n, start) = _heaves[rng.Next(_heaves.Length)];
            var away = rng.NextSingle() * MathF.Tau;
            var speed = Range(rng, 0.3f, 1.5f);
            _clods[i] = new Clod(At(s, n, 0.05f), new Vector3(MathF.Cos(away) * speed, MathF.Sin(away) * speed, Range(rng, 1.8f, 4.3f)),
                                 Range(rng, 0.022f, 0.062f), start + rng.NextSingle() * 0.16f, Range(rng, -9f, 9f));
        }
        (_rest, _moves) = (new Rest[shape.Pieces.Length], new Shift?[shape.Pieces.Length]);
        _vertices = new RoomVertex[shape.Vertices.Length + _soilAlong * SoilAcross + _clods.Length * ClodCorners];
        _indices = new int[shape.Indices.Length + (_soilAlong - 1) * (SoilAcross - 1) * 6 + _clods.Length * 24];
        shape.Indices.CopyTo(_indices, 0);
        _vertexBuffer = new DynamicVertexBuffer(device, RoomVertex.Declaration, _vertices.Length, BufferUsage.WriteOnly);
        _indexBuffer = new IndexBuffer(device, IndexElementSize.ThirtyTwoBits, _indices.Length, BufferUsage.WriteOnly);
        Build(shape, 60f, -1f);     // 다 자란 모습으로 그릴 범위를 정한다
        _indexBuffer.SetData(_indices);
        var (x0, y0, x1, y1) = (Never, Never, -Never, -Never);
        foreach (var v in _vertices)
        {
            var (x, y) = (32f * (v.Pos.X + v.Pos.Y), 16f * (v.Pos.X - v.Pos.Y) - RoomHeightMap.ZPx * v.Pos.Z);
            (x0, y0, x1, y1) = (MathF.Min(x0, x), MathF.Min(y0, y), MathF.Max(x1, x), MathF.Max(y1, y));
        }
        var bounds = new RectF(x0 - 24f, y0 - 24f, x1 + 24f, y1 + 24f);
        RoomMesh.Part Skin(string look, int from, int count, bool soil = false)
        {
            var like = room.Parts.FirstOrDefault(p => p.Name == look);
            // 이름이 같아야 가지가 배경처럼 바람에 흔들린다. 흙은 땅의 두 질감 가운데 흙만 쓴다.
            return new RoomMesh.Part(soil ? "wild_soil" : look, soil ? like?.Diffuse2 : like?.Diffuse, soil ? like?.Normal2 : like?.Normal, like?.Color ?? XnaVector4.One, _vertexBuffer, _indexBuffer, count / 3)
            { Rough = like?.Rough ?? 0.8f, Chunks = [new RoomMesh.Chunk(bounds, from, count / 3)] };
        }
        _whole = [.. shape.Skins.Select(s => Skin(s.Material, s.From, s.Count)), Skin("wild_ground", shape.Indices.Length, _indices.Length - shape.Indices.Length, soil: true)];

        var (a, b) = (At(-0.8f, 0f, 0f), At(_length + 0.8f, 0f, 0f));
        int Texel(float v) => Math.Clamp((int)MathF.Floor((v + 0.5f) * RoomHeightMap.Res), 0, map.Width - 1);
        var (tx0, ty0) = (Texel(MathF.Min(a.X, b.X) - 0.6f), Texel(MathF.Min(-a.Y, -b.Y) - 0.6f));
        var (tx1, ty1) = (Texel(MathF.Max(a.X, b.X) + 0.6f), Texel(MathF.Max(-a.Y, -b.Y) + 0.6f));
        _patch = new Rectangle(tx0, ty0, tx1 - tx0 + 1, ty1 - ty0 + 1);
        _ground = new Color[_patch.Width * _patch.Height];
        _raised = new Color[_ground.Length];
        map.GetData(0, _patch, _ground, 0, _ground.Length);
    }

    private void Build(BrierShape shape, float age, float leaving)
    {
        Parallel.For(0, shape.Pieces.Length, i => _moves[i] = Move(shape.Pieces[i], ref _rest[i], i, age, leaving));
        Parallel.ForEach(shape.Runs, run =>
        {
            if (_moves[run.Piece] is not { } move) return;
            for (var i = run.From; i < run.From + run.Count; i++) _vertices[i] = move.Of(shape.Vertices[i]);
        });
        (_vertexCount, _indexCount) = (shape.Vertices.Length, shape.Indices.Length);
        Soil(age, leaving);
        _vertexBuffer!.SetData(_vertices, 0, _vertexCount, SetDataOptions.Discard);
    }

    /// <summary>한 조각을 받침점 둘레로 돌리고 키워 놓는 자리바꿈.</summary>
    private readonly record struct Shift(Vector3 X, Vector3 Y, Vector3 Z, Vector3 From, Vector3 To, float Size)
    {
        private Vector3 Turn(Vector3 v) => X * v.X + Y * v.Y + Z * v.Z;

        public RoomVertex Of(in RoomVertex v)
        {
            var p = Turn(new Vector3(v.Pos.X, v.Pos.Y, v.Pos.Z) - From) * Size + To;
            var (n, t) = (Turn(new Vector3(v.Normal.X, v.Normal.Y, v.Normal.Z)), Turn(new Vector3(v.Tangent.X, v.Tangent.Y, v.Tangent.Z)));
            return new RoomVertex(new XnaVector3(p.X, p.Y, p.Z), new XnaVector3(n.X, n.Y, n.Z), new XnaVector4(t.X, t.Y, t.Z, v.Tangent.W), v.Uv);
        }
    }

    /// <summary>지금 시각에 조각이 놓일 자리. 이미 멎은 모습으로 지어 두었으면 null.</summary>
    private static Shift? Move(BrierShape.Piece p, ref Rest rest, int index, float age, float leaving)
    {
        var next = leaving >= 0f ? Rest.No : age <= p.Start ? Rest.Buried : age > p.Start + p.Grow + 0.7f ? Rest.Grown : Rest.No;
        if (next != Rest.No && next == rest) return null;
        rest = next;
        var g = Math.Clamp((age - p.Start) / p.Grow, 0f, 1f);
        g = 1f - (1f - g) * (1f - g) * (1f - g);     // 확 솟고 천천히 멎는다
        var after = MathF.Max(0f, age - p.Start - p.Grow * 0.5f);
        var shiver = next != Rest.No ? 0f : 0.045f * MathF.Exp(-5f * after) * MathF.Sin(age * 34f + index * 1.9f);
        if (leaving >= 0f)
        {
            // 덤불이 먼저 꺼지고 뿌리는 온 길을 되짚어 땅으로 들어간다.
            var wait = (p.Root ? 0.26f : 0.02f) + 0.30f * (index * 0.618f % 1f);
            var u = Math.Clamp((leaving - wait) / (p.Root ? 0.95f : 0.70f), 0f, 1f);
            g *= 1f - u * u;
            shiver = 0.025f * MathF.Sin(leaving * 40f + index) * Smooth(leaving * 6f) * (1f - u);
        }
        var size = g <= 0f ? 0f : float.Lerp(p.Root ? 0.55f : 0.12f, 1f, g);
        var turn = Quaternion.CreateFromAxisAngle(p.Axis, p.Lean * (1f - g) + shiver * (p.Root ? 0.4f : 1f));
        return new Shift(Vector3.Transform(Vector3.UnitX, turn), Vector3.Transform(Vector3.UnitY, turn), Vector3.Transform(Vector3.UnitZ, turn),
                         p.Foot, p.Foot - Vector3.UnitZ * (g <= 0f ? 1f : p.Sink * (1f - g)), size);
    }

    private static (float S, float N) SoilAt(int i, int j) => (-0.8f + i * SoilStep, (j - (SoilAcross - 1) / 2) * SoilStep);

    /// <summary>
    /// 흙 띠의 꼭짓점과 그 앞뒤·좌우 네 자리가, 띠 전체와 들썩이는 자리마다에서 얼마나 솟는지의 몫.
    /// 솟는 때만 바뀌고 몫은 그대로라 한 번만 잰다.
    /// </summary>
    private float[] Mounds()
    {
        var shares = new float[_soilAlong * SoilAcross * SoilSamples * (_heaves.Length + 1)];
        var at = 0;
        void Share(float s, float n)
        {
            var rough = MathF.Sin(s * 9.1f + n * 5.3f + _seed) * MathF.Sin(n * 11.7f - s * 4.2f + _seed * 1.3f) + 0.6f * MathF.Sin(s * 23f + n * 17f + _seed) * MathF.Sin(n * 29f - s * 13f);
            var whole = Smooth((s + 0.8f) / 0.6f) * Smooth((_length + 0.8f - s) / 0.6f) * (1f + 0.42f * rough);
            shares[at++] = 0.085f * MathF.Exp(-n * n / 0.085f) * whole;
            foreach (var (s0, n0, _) in _heaves)
            {
                var d = (s - s0) * (s - s0) + (n - n0) * (n - n0);
                shares[at++] = d < 0.3f ? 0.105f * MathF.Exp(-d / 0.045f) * whole : 0f;
            }
        }
        for (var i = 0; i < _soilAlong; i++)
            for (var j = 0; j < SoilAcross; j++)
            {
                var (s, n) = SoilAt(i, j);
                Share(s, n);
                Share(s + 0.04f, n);
                Share(s - 0.04f, n);
                Share(s, n + 0.04f);
                Share(s, n - 0.04f);
            }
        return shares;
    }

    /// <summary>뿌리가 들어 올린 흙과 튀어 오른 흙덩이.</summary>
    private void Soil(float age, float leaving)
    {
        var fall = leaving < 0f ? 1f : 1f - Smooth((leaving - 0.4f) / (OpenTime - 0.45f));
        var shares = _mounds ??= Mounds();
        Span<float> risen = stackalloc float[_heaves.Length + 1];
        risen[0] = Smooth(age / 0.5f) * fall;
        for (var k = 0; k < _heaves.Length; k++) risen[k + 1] = Smooth((age - _heaves[k].Start) / 0.22f) * fall;
        var (first, sample) = (_vertexCount, 0);
        Span<float> h = stackalloc float[SoilSamples];
        for (var i = 0; i < _soilAlong; i++)
            for (var j = 0; j < SoilAcross; j++)
            {
                for (var q = 0; q < SoilSamples; q++, sample += risen.Length)
                {
                    var sum = 0f;
                    var row = shares.AsSpan(sample, risen.Length);
                    for (var k = 0; k < row.Length; k++) sum += row[k] * risen[k];
                    h[q] = sum;
                }
                var (s, n) = SoilAt(i, j);
                var up = Vector3.Normalize(Vector3.UnitZ * 0.08f - _along * (h[1] - h[2]) - _across * (h[3] - h[4]));
                var p = At(s, n, h[0] - 0.035f);
                Add(p, up, _along, new XnaVector2(p.X * 0.46f, p.Y * 0.46f), 1f - 0.62f * MathF.Exp(-n * n / 0.12f) * fall);
            }
        for (var i = 0; i < _soilAlong - 1; i++)
            for (var j = 0; j < SoilAcross - 1; j++)
            {
                var a = first + i * SoilAcross + j;
                Triangle(a, a + 1, a + SoilAcross + 1);
                Triangle(a, a + SoilAcross + 1, a + SoilAcross);
            }
        const float gravity = 11f;
        foreach (var c in _clods)
        {
            var t = MathF.Max(0f, age - c.Start);
            var land = 2f * c.Speed.Z / gravity;
            var air = MathF.Min(t, land);
            var p = c.From + c.Speed * air + Vector3.UnitZ * (-0.5f * gravity * air * air);
            var size = t <= 0f ? 0f : c.Size * fall;
            p.Z = MathF.Max(p.Z, size * 0.4f);
            var (sin, cos) = MathF.SinCos(c.Spin * air + c.Start * 40f);
            var (x, y) = (new Vector3(cos, sin, 0f), new Vector3(-sin, cos, 0f));
            var at = _vertexCount;
            ReadOnlySpan<Vector3> corners = [x, y * 0.8f, -x * 0.9f, -y, Vector3.UnitZ * 0.75f, -Vector3.UnitZ * 0.7f];
            foreach (var corner in corners)
                Add(p + corner * size, Vector3.Normalize(corner), y, new XnaVector2(p.X * 0.4f + corner.X * 0.06f, p.Y * 0.4f + corner.Y * 0.06f), 0.85f);
            for (var j = 0; j < 4; j++)
            {
                Triangle(at + j, at + (j + 1) % 4, at + 4);
                Triangle(at + (j + 1) % 4, at + j, at + 5);
            }
        }
    }

    private void Add(Vector3 p, Vector3 normal, Vector3 tangent, XnaVector2 uv, float open)
        => _vertices[_vertexCount++] = new RoomVertex(new XnaVector3(p.X, p.Y, p.Z), new XnaVector3(normal.X, normal.Y, normal.Z), new XnaVector4(tangent.X, tangent.Y, tangent.Z, Math.Clamp(open, 0.05f, 1f)), uv);

    private void Triangle(int a, int b, int c)
    {
        _indices[_indexCount++] = a;
        _indices[_indexCount++] = b;
        _indices[_indexCount++] = c;
    }

    /// <summary>높이 지도에 지금 모습을 찍어 달빛과 촛불을 가린다. 물러나면 원래 높이로 되돌린다.</summary>
    private void Shade(RoomMesh room, bool clear)
    {
        if (room.Heights is not { } map || _ground is null) return;
        _shaded = clear ? null : room;
        Array.Copy(_ground, _raised!, _ground.Length);
        if (!clear)
            for (var i = 0; i < _shape!.Solid; i++)
            {
                var p = _vertices[i].Pos;
                if (p.Z < 0.12f) continue;
                var (x, y) = ((int)MathF.Floor((p.X + 0.5f) * RoomHeightMap.Res) - _patch.X, (int)MathF.Floor((-p.Y + 0.5f) * RoomHeightMap.Res) - _patch.Y);
                if ((uint)x >= (uint)_patch.Width || (uint)y >= (uint)_patch.Height) continue;
                // 높이 지도는 뿌리 아래의 빈틈을 모른다. 낮게 찍어 제 몸이 제 그림자에 묻히지 않게 한다.
                var v = (byte)Math.Clamp(p.Z * 0.34f / room.HeightMax * 255f, 0f, 255f);
                ref var cell = ref _raised![y * _patch.Width + x];
                if (v > cell.R) cell = new Color(v, v, v, (byte)255);
            }
        map.SetData(0, _patch, _raised!, 0, _raised!.Length);
    }

    /// <summary>막힌 채로 치워도 방의 높이 지도에 울타리 그늘이 남지 않게 되돌린다.</summary>
    public void Dispose()
    {
        if (_shaded is { Heights.IsDisposed: false } room) Shade(room, clear: true);
        _vertexBuffer?.Dispose();
        _indexBuffer?.Dispose();
    }
}
