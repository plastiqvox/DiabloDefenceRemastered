using DiabloDefenceRemastered.Core.Map;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Rectangle = Microsoft.Xna.Framework.Rectangle;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;
using XnaVector4 = Microsoft.Xna.Framework.Vector4;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 숲길에서 싸우는 동안 길목을 막는 나무뿌리와 가시덩굴(2026-12-26). 흙이 들썩이며 굵은 뿌리가 솟아 서로 엮이고, 그 위를 가시덩굴이 감는다.
/// 싸움이 끝나면 덩굴부터 말라 땅속으로 물러난다. 방 메시와 같은 재질·깊이·법선으로 그려 달빛과 촛불을 그대로 받는다.
/// </summary>
/// <remarks>좌표는 방 메시와 같다(X = Tx, Y = −Ty, Z = 위, 단위 = 하위 칸).</remarks>
public sealed class BrierGate : IDisposable
{
    /// <summary>다 자라기까지와 다 물러나기까지의 시간(초).</summary>
    public const float CloseTime = 1.7f, OpenTime = 1.6f;

    private const float Never = float.PositiveInfinity;
    private const int SoilAcross = 15, ClodCorners = 6, TaperSides = 8, SoilSamples = 5;
    private const float SoilStep = 0.1f;

    private readonly record struct Thorn(int At, float Angle, float Length, float Width, float Lean);

    private sealed class Strand
    {
        public required Vector3[] Path;
        public required float[] Radius;
        public required int Sides;
        /// <summary>자라기 시작하는 시각과 걸리는 시간(초).</summary>
        public required float Start, Grow;
        public required float Seed;
        public required bool Brier;
        public Thorn[] Thorns = [];
    }

    /// <summary>순례자가 뿌리에 꽂아 둔 초. 뿌리 끝을 타고 땅에서 들려 올라온다.</summary>
    private readonly record struct Taper(Strand On, int At, float Height, float Width);

    private readonly record struct Clod(Vector3 From, Vector3 Speed, float Size, float Start, float Spin);

    private readonly List<Strand> _strands = [];
    private readonly List<(float S, float N, float Start)> _heaves = [];
    private readonly Clod[] _clods;
    private readonly List<Taper> _tapers = [];
    private readonly List<(Vector3 Wick, float Glow)> _flames = [];
    private readonly Vector3 _origin, _along, _across;
    private readonly float _length, _seed;
    private readonly int _soilAlong;
    private float[]? _mounds;
    private readonly RoomVertex[] _vertices;
    private readonly int[] _indices;
    private int _vertexCount, _indexCount;
    private DynamicVertexBuffer? _vertexBuffer;
    private DynamicIndexBuffer? _indexBuffer;
    private RoomMesh.Part[] _parts = [];
    private Color[]? _ground, _raised;
    private RoomMesh? _shaded;
    private Rectangle _patch;
    private float _closed = Never, _opened = Never, _drawn = -1f;

    /// <summary>길을 가로지르는 선의 두 끝(하위 칸).</summary>
    public BrierGate(TileCoord from, TileCoord to, int seed)
    {
        (From, To) = (from, to);
        _origin = new Vector3(from.Tx, -from.Ty, 0f);
        var line = new Vector3(to.Tx, -to.Ty, 0f) - _origin;
        _length = line.Length();
        _along = line / _length;
        _across = new Vector3(-_along.Y, _along.X, 0f);
        _seed = seed * 1.713f;
        var rng = new Random(seed);
        Weave(rng);
        _clods = new Clod[34];
        for (var i = 0; i < _clods.Length; i++)
        {
            var (s, n, start) = _heaves[rng.Next(_heaves.Count)];
            var away = rng.NextSingle() * MathF.Tau;
            var speed = Range(rng, 0.3f, 1.5f);
            _clods[i] = new Clod(At(s, n, 0.05f), new Vector3(MathF.Cos(away) * speed, MathF.Sin(away) * speed, Range(rng, 1.8f, 4.3f)),
                                 Range(rng, 0.022f, 0.062f), start + rng.NextSingle() * 0.16f, Range(rng, -9f, 9f));
        }
        PlaceTapers(rng);
        _soilAlong = (int)MathF.Ceiling((_length + 1.2f) / SoilStep) + 1;
        var (vertices, indices) = (_soilAlong * SoilAcross + _clods.Length * ClodCorners + _tapers.Count * (TaperSides * 3 + 1),
                                   (_soilAlong - 1) * (SoilAcross - 1) * 6 + _clods.Length * 24 + _tapers.Count * TaperSides * 15);
        foreach (var s in _strands)
        {
            vertices += s.Path.Length * (s.Sides + 1) + s.Thorns.Length * 4;
            indices += (s.Path.Length - 1) * s.Sides * 6 + s.Thorns.Length * 9;
        }
        _vertices = new RoomVertex[vertices];
        _indices = new int[indices];
    }

    public TileCoord From { get; }
    public TileCoord To { get; }

    /// <summary>막고 있는 동안 참. 자라기 시작한 순간부터 물러나기 시작할 때까지다.</summary>
    public bool Blocks => _closed < Never && _opened == Never;

    /// <summary>켜진 초의 심지 자리와 밝기(0~1).</summary>
    internal IReadOnlyList<(Vector3 Wick, float Glow)> Flames => _flames;

    public void Close(float now) => (_closed, _opened, _drawn) = (now, Never, -1f);

    public void Open(float now)
    {
        if (Blocks) (_opened, _drawn) = (now, -1f);
    }

    // ── 엮기 ─────────────────────────────────────────────────────

    private static float Range(Random rng, float a, float b) => a + (b - a) * rng.NextSingle();
    private static float Smooth(float v) => (v = Math.Clamp(v, 0f, 1f)) * v * (3f - 2f * v);

    /// <summary>막는 선을 따라 <paramref name="s"/>, 선에서 옆으로 <paramref name="n"/>, 높이 <paramref name="z"/>.</summary>
    private Vector3 At(float s, float n, float z) => _origin + _along * s + _across * n + Vector3.UnitZ * z;

    private void Weave(Random rng)
    {
        // 양쪽 숲 가장자리에서 길을 가로질러 뻗는 굵은 뿌리. 앞뒤로 어긋나 가운데서 엇갈린다.
        for (var k = 0; k < 4; k++)
        {
            var left = k % 2 == 0;
            var reach = _length * Range(rng, 0.86f, 1.08f) + 0.8f;
            var (top, side, phase) = (0.50f + 0.40f * k + Range(rng, -0.08f, 0.08f), (k is 0 or 3 ? 1f : -1f) * Range(rng, 0.10f, 0.24f), rng.NextSingle() * MathF.Tau);
            Vector3 Path(float u)
            {
                var s = -0.8f + reach * u;
                var z = -0.22f + (top + 0.22f) * Smooth(u / 0.34f) + 0.17f * MathF.Sin(5.2f * u + phase) * Smooth(u * 3f) - 0.55f * MathF.Pow(u, 4f) * (k < 2 ? 1f : 0.35f);
                return At(left ? s : _length - s, side * MathF.Cos(3.4f * u + phase * 0.3f) + 0.10f * MathF.Sin(9f * u + phase), z);
            }
            var at = left ? -0.55f : _length + 0.55f;
            _heaves.Add((at, side, 0f));
            Root(rng, Path, 46, Range(rng, 0.135f, 0.175f), 0.16f, 0.06f * k, 0.95f, 4, 9);
        }
        // 땅에서 솟았다가 다시 파고드는 뿌리. 이웃한 것끼리 겹쳐 앞뒤로 엮인다.
        var arches = (int)MathF.Round(_length * 1.5f);
        for (var k = 0; k < arches; k++)
        {
            var from = (k + Range(rng, 0.0f, 0.5f)) / arches * _length - 0.15f;
            var span = Range(rng, 0.9f, 1.9f) * (rng.Next(2) == 0 ? 1f : -1f);
            if (from + span < -0.4f || from + span > _length + 0.4f) span = -span;
            var (top, a, b, phase) = (Range(rng, 0.95f, 2.05f), Range(rng, 0.12f, 0.34f) * (k % 2 == 0 ? 1f : -1f), Range(rng, 0.05f, 0.30f) * (k % 2 == 0 ? -1f : 1f), rng.NextSingle() * MathF.Tau);
            Vector3 Path(float u) => At(from + span * (u - 0.09f * MathF.Sin(MathF.Tau * u)) + 0.07f * MathF.Sin(7f * u + phase),
                                        a + (b - a) * u + 0.09f * MathF.Sin(8f * u + phase * 1.7f),
                                        -0.3f + (top + 0.3f) * MathF.Pow(MathF.Sin(MathF.PI * MathF.Min(1f, u * 1.02f)), 0.8f) + 0.06f * MathF.Sin(11f * u + phase));
            _heaves.Add((from, a, 0.08f + 0.05f * k));
            _heaves.Add((from + span, b, 0.62f + 0.05f * k));
            Root(rng, Path, 38, Range(rng, 0.085f, 0.135f), 0.42f, 0.08f + 0.05f * k, 0.80f, 3, 8);
        }
        // 위로 치솟아 끝이 휘어드는 뿌리. 울타리처럼 나란하지 않게 높이와 기울기를 다르게 한다.
        var claws = (int)MathF.Round(_length * 1.3f);
        for (var k = 0; k < claws; k++)
        {
            var s = (k + Range(rng, 0.2f, 0.8f)) / claws * _length;
            var n = Range(rng, -0.24f, 0.24f);
            _heaves.Add((s, n, 0.2f + 0.06f * k));
            var turn = rng.Next(2) == 0 ? 1f : -1f;
            var path = Climb(rng, At(s, n, -0.25f), _along * Range(rng, -0.45f, 0.45f) + _across * Range(rng, -0.35f, 0.35f) + Vector3.UnitZ, Range(rng, 2.0f, 3.2f), 30,
                             Vector3.Normalize(_along * turn + _across * Range(rng, -0.7f, 0.7f) - Vector3.UnitZ * 0.35f), 0.115f);
            Root(rng, u => Along(path, u), 32, Range(rng, 0.070f, 0.115f), 0.10f, 0.2f + 0.06f * k, 0.85f, 3, 8);
        }
        // 바닥을 기는 잔뿌리. 막는 선이 자로 그은 듯 끝나지 않게 앞뒤로 흩어진다.
        for (var k = 0; k < 9; k++)
        {
            var side = k % 2 == 0 ? 1f : -1f;
            var from = At(Range(rng, -0.2f, _length + 0.2f), side * 0.12f, -0.03f);
            var path = Climb(rng, from, _across * side + _along * Range(rng, -0.9f, 0.9f), Range(rng, 0.8f, 1.6f), 20, _along * Range(rng, -1f, 1f), 0.09f);
            for (var i = 0; i < path.Length; i++) path[i].Z = 0.035f * MathF.Sin(i * 0.9f + k) - 0.05f * Smooth((i - 14f) / 5f);
            Root(rng, u => Along(path, u), 22, Range(rng, 0.030f, 0.055f), 0.18f, Range(rng, 0.25f, 0.6f), 0.7f, 0, 6);
        }
        // 뿌리를 감고 넘어가는 가시덩굴
        for (var k = 0; k < 4; k++)
        {
            var (turns, phase, mid) = (Range(rng, 2.2f, 3.6f), rng.NextSingle() * MathF.Tau, 0.50f + 0.44f * k);
            var back = k % 2 == 1;
            Vector3 Path(float u)
            {
                var a = MathF.Tau * turns * u + phase;
                return At((back ? 1f - u : u) * (_length + 0.7f) - 0.35f + 0.16f * MathF.Sin(a * 1.7f), 0.31f * MathF.Cos(a) + 0.06f * MathF.Sin(a * 2.3f),
                          MathF.Max(0.03f, mid * (0.75f + 0.25f * MathF.Sin(2.2f * u + phase)) + 0.36f * MathF.Sin(a)) - 0.3f * Smooth(1f - u * 14f));
            }
            Brier(rng, Path, 74, Range(rng, 0.024f, 0.033f), 0.5f + 0.12f * k, 0.85f);
        }
        // 땅에서 튀어 올라 휘늘어지는 가시 줄기
        for (var k = 0; k < 15; k++)
        {
            var side = k % 2 == 0 ? 1f : -1f;
            var path = Climb(rng, At(Range(rng, 0f, _length), side * Range(rng, 0.05f, 0.3f), -0.06f),
                             _across * side * Range(rng, 0.15f, 0.75f) + _along * Range(rng, -0.8f, 0.8f) + Vector3.UnitZ * Range(rng, 0.9f, 1.7f), Range(rng, 1.1f, 2.1f), 24,
                             Vector3.Normalize(_across * side * 0.6f + _along * Range(rng, -0.6f, 0.6f) - Vector3.UnitZ), 0.10f);
            Brier(rng, u => Along(path, u), 26, Range(rng, 0.017f, 0.026f), Range(rng, 0.45f, 0.95f), 0.6f);
        }
    }

    /// <summary>처음 방향에서 <paramref name="pull"/> 쪽으로 점점 휘며 뻗는 길.</summary>
    private static Vector3[] Climb(Random rng, Vector3 start, Vector3 direction, float length, int steps, Vector3 pull, float bend)
    {
        var path = new Vector3[steps + 1];
        var (p, d, drift) = (start, Vector3.Normalize(direction), Vector3.Zero);
        path[0] = p;
        for (var i = 1; i <= steps; i++)
        {
            drift = drift * 0.66f + new Vector3(Range(rng, -1f, 1f), Range(rng, -1f, 1f), Range(rng, -0.7f, 0.7f)) * bend;
            var u = (float)i / steps;
            d = Vector3.Normalize(d + drift * 0.6f + pull * (0.20f * u * u));
            p += d * (length / steps);
            path[i] = p;
        }
        return path;
    }

    private static Vector3 Along(Vector3[] path, float u)
    {
        var x = Math.Clamp(u, 0f, 1f) * (path.Length - 1);
        var i = Math.Min((int)x, path.Length - 2);
        return Vector3.Lerp(path[i], path[i + 1], x - i);
    }

    /// <summary>나무뿌리 하나와 거기서 갈라지는 잔뿌리.</summary>
    /// <param name="tip">끝의 굵기(뿌리 굵기에 대한 몫).</param>
    private void Root(Random rng, Func<float, Vector3> at, int points, float radius, float tip, float start, float grow, int shoots, int sides)
    {
        var (path, thick, seed) = (new Vector3[points], new float[points], rng.NextSingle() * 40f);
        for (var i = 0; i < points; i++)
        {
            var u = i / (points - 1f);
            path[i] = at(u);
            thick[i] = radius * float.Lerp(1.12f, tip, MathF.Pow(u, 1.25f)) * (1f + 0.13f * MathF.Sin(u * 17f + seed) + 0.09f * MathF.Sin(u * 31f + seed * 2f));
        }
        thick[^1] = radius * tip * 0.25f;
        var thorns = new List<Thorn>();
        if (radius > 0.06f)
            for (var i = 3f; i < points - 3; i += Range(rng, 1.6f, 4.4f))
                thorns.Add(new Thorn((int)i, rng.NextSingle() * MathF.Tau, Range(rng, 0.09f, 0.19f), Range(rng, 0.020f, 0.032f), Range(rng, -0.5f, 0.3f)));
        _strands.Add(new Strand { Path = path, Radius = thick, Sides = sides, Start = start, Grow = grow, Seed = seed, Brier = false, Thorns = [.. thorns] });
        for (var k = 0; k < shoots; k++)
        {
            var i = rng.Next(points / 4, points - 5);
            var way = Vector3.Normalize(path[i + 1] - path[i]) + new Vector3(Range(rng, -1f, 1f), Range(rng, -1f, 1f), Range(rng, -0.6f, 0.9f)) * 0.9f;
            var shoot = Climb(rng, path[i], way, Range(rng, 0.35f, 0.95f), 13, new Vector3(Range(rng, -1f, 1f), Range(rng, -1f, 1f), -0.6f), 0.15f);
            var r = MathF.Min(thick[i] * 0.55f, Range(rng, 0.022f, 0.044f));
            var thin = new float[shoot.Length];
            for (var j = 0; j < thin.Length; j++) thin[j] = r * (1f - 0.86f * j / (thin.Length - 1f));
            _strands.Add(new Strand { Path = shoot, Radius = thin, Sides = 6, Start = start + grow * i / points, Grow = 0.5f, Seed = seed + k, Brier = false });
        }
    }

    /// <summary>높이 솟았고 거의 누운 뿌리 등 위에, 서로 떨어지게 초를 꽂는다.</summary>
    private void PlaceTapers(Random rng)
    {
        const int wanted = 5;
        var spots = new List<(Strand On, int At, float S, float Order)>();
        foreach (var s in _strands)
        {
            if (s.Brier || s.Path.Length < 32) continue;
            for (var i = 6; i < s.Path.Length * 0.7f; i++)
            {
                var way = Vector3.Normalize(s.Path[i + 1] - s.Path[i - 1]);
                if (s.Path[i].Z is > 0.6f and < 1.75f && MathF.Abs(way.Z) < 0.42f && s.Radius[i] > 0.055f)
                    spots.Add((s, i, Vector3.Dot(s.Path[i] - _origin, _along), rng.NextSingle()));
            }
        }
        spots.Sort((a, b) => a.Order.CompareTo(b.Order));
        var taken = new List<float>();
        foreach (var (on, at, s, _) in spots)
        {
            if (taken.Count == wanted) break;
            if (s < 0.1f || s > _length - 0.1f || taken.Exists(t => MathF.Abs(t - s) < _length / (wanted + 1.5f))) continue;
            taken.Add(s);
            _tapers.Add(new Taper(on, at, Range(rng, 0.13f, 0.24f), Range(rng, 0.042f, 0.055f)));
        }
    }

    private void Brier(Random rng, Func<float, Vector3> at, int points, float radius, float start, float grow)
    {
        var (path, thick) = (new Vector3[points], new float[points]);
        for (var i = 0; i < points; i++)
        {
            var u = i / (points - 1f);
            path[i] = at(u);
            thick[i] = radius * (1f - 0.72f * u * u);
        }
        var thorns = new List<Thorn>();
        for (var i = 1f; i < points - 2; i += Range(rng, 0.7f, 1.7f))
            thorns.Add(new Thorn((int)i, rng.NextSingle() * MathF.Tau, Range(rng, 0.055f, 0.115f), Range(rng, 0.011f, 0.017f), Range(rng, -0.9f, -0.1f)));
        _strands.Add(new Strand { Path = path, Radius = thick, Sides = 5, Start = start, Grow = grow, Seed = rng.NextSingle() * 40f, Brier = true, Thorns = [.. thorns] });
    }

    // ── 그리기 ───────────────────────────────────────────────────

    /// <summary>지금 시각의 모습. 움직이는 동안에만 다시 짓는다. 아직 솟지 않았거나 다 물러났으면 비어 있다.</summary>
    internal IReadOnlyList<RoomMesh.Part> At(GraphicsDevice device, RoomMesh room, float now)
    {
        if (_ground is null && room.Heights is { } map) Ready(device, room, map);
        if (now < _closed) return [];
        if (now >= _opened + OpenTime)
        {
            if (_parts.Length > 0) Shade(room, clear: true);
            _flames.Clear();
            return _parts = [];
        }
        var settled = _opened == Never ? _closed + CloseTime + 0.3f : Never;
        if (_drawn == now || (_drawn >= settled && _parts.Length > 0)) return _parts;
        _drawn = now;
        Build(device, room, now - _closed, _opened == Never ? -1f : now - _opened);
        Shade(room, clear: false);
        return _parts;
    }

    /// <summary>방을 처음 그릴 때 버퍼를 만들고 원래 높이를 읽어 둔다. 싸움이 시작되는 순간에 하면 화면이 한 번 걸린다.</summary>
    private void Ready(GraphicsDevice device, RoomMesh room, Texture2D map)
    {
        Build(device, room, 0f, -1f);
        _flames.Clear();
        _parts = [];
        var (a, b) = (At(-0.8f, 0f, 0f), At(_length + 0.8f, 0f, 0f));
        int Texel(float v) => Math.Clamp((int)MathF.Floor((v + 0.5f) * RoomHeightMap.Res), 0, map.Width - 1);
        var (x0, y0) = (Texel(MathF.Min(a.X, b.X) - 0.6f), Texel(MathF.Min(-a.Y, -b.Y) - 0.6f));
        var (x1, y1) = (Texel(MathF.Max(a.X, b.X) + 0.6f), Texel(MathF.Max(-a.Y, -b.Y) + 0.6f));
        _patch = new Rectangle(x0, y0, x1 - x0 + 1, y1 - y0 + 1);
        _ground = new Color[_patch.Width * _patch.Height];
        _raised = new Color[_ground.Length];
        map.GetData(0, _patch, _ground, 0, _ground.Length);
    }

    private void Build(GraphicsDevice device, RoomMesh room, float age, float leaving)
    {
        (_vertexCount, _indexCount) = (0, 0);
        foreach (var s in _strands)
            if (!s.Brier) Tube(s, age, leaving);
        var roots = _indexCount;
        foreach (var s in _strands)
            if (s.Brier) Tube(s, age, leaving);
        var briers = _indexCount;
        Soil(age, leaving);
        var soil = _indexCount;
        Wax(age, leaving);
        if (_vertexBuffer is null)
        {
            _vertexBuffer = new DynamicVertexBuffer(device, RoomVertex.Declaration, _vertices.Length, BufferUsage.WriteOnly);
            _indexBuffer = new DynamicIndexBuffer(device, IndexElementSize.ThirtyTwoBits, _indices.Length, BufferUsage.WriteOnly);
            _indexBuffer.SetData(_indices, 0, _indexCount, SetDataOptions.Discard);   // 잇는 순서는 바뀌지 않는다
        }
        _vertexBuffer.SetData(_vertices, 0, _vertexCount, SetDataOptions.Discard);
        var (x0, y0, x1, y1) = (Never, Never, -Never, -Never);
        for (var i = 0; i < _vertexCount; i++)
        {
            var p = _vertices[i].Pos;
            var (x, y) = (32f * (p.X + p.Y), 16f * (p.X - p.Y) - RoomHeightMap.ZPx * p.Z);
            (x0, y0, x1, y1) = (MathF.Min(x0, x), MathF.Min(y0, y), MathF.Max(x1, x), MathF.Max(y1, y));
        }
        var bounds = new RectF(x0, y0, x1, y1);
        RoomMesh.Part Range(string name, string look, XnaVector4 color, float rough, int from, int to, bool second = false)
        {
            var like = room.Parts.FirstOrDefault(p => p.Name == look);
            return new RoomMesh.Part(name, second ? like?.Diffuse2 : like?.Diffuse, second ? like?.Normal2 : like?.Normal, color, _vertexBuffer!, _indexBuffer!, (to - from) / 3)
            { Rough = rough, Chunks = [new RoomMesh.Chunk(bounds, from, (to - from) / 3)] };
        }
        _parts =
        [
            Range("wild_root", "wild_trunk", new(0.76f, 0.68f, 0.64f, 0.52f), 0.70f, 0, roots),
            Range("wild_brier", "wild_trunk", new(0.56f, 0.325f, 0.275f, 0.85f), 0.60f, roots, briers),
            Range("wild_soil", "wild_ground", new(0.46f, 0.41f, 0.385f, 0.42f), 0.84f, briers, soil, second: true),
            Range("wild_taper", "wild_wax", new(0.92f, 0.84f, 0.72f, 0.60f), 0.5f, soil, _indexCount),
        ];
    }

    /// <summary>뿌리가 자란 몫(0~1)과 굵기의 몫.</summary>
    private static (float Grown, float Thick) Growth(Strand s, float age, float leaving)
    {
        var g = Math.Clamp((age - s.Start) / s.Grow, 0f, 1f);
        g = 1f - (1f - g) * (1f - g);   // 확 솟고 천천히 멎는다
        var thin = float.Lerp(0.55f, 1f, Smooth(g * 1.2f));
        if (leaving >= 0f)
        {
            // 덩굴이 먼저 바스러지고, 늦게 자란 뿌리부터 온 길을 되짚어 땅으로 들어간다.
            var u = Math.Clamp((leaving - (s.Brier ? 0.10f * (s.Seed % 1f) : 0.22f + 0.22f * (s.Seed % 1f))) / (s.Brier ? 0.75f : 1.05f), 0f, 1f);
            g *= 1f - u * u;
            thin *= 1f - (s.Brier ? 0.75f : 0.38f) * u;
        }
        return (g, thin);
    }

    /// <summary>뿌리 등에 꽂힌 초. 물러날 때는 먼저 꺼지고 뿌리를 따라 땅으로 내려간다.</summary>
    private void Wax(float age, float leaving)
    {
        _flames.Clear();
        foreach (var t in _tapers)
        {
            var (g, thick) = Growth(t.On, age, leaving);
            var x = MathF.Min(t.At, g * (t.On.Path.Length - 1));
            var k = Math.Min((int)x, t.On.Path.Length - 2);
            var foot = Vector3.Lerp(t.On.Path[k], t.On.Path[k + 1], x - k) + Vector3.UnitZ * (t.On.Radius[k] * thick * 0.62f);
            var at = _vertexCount;
            for (var ring = 0; ring < 3; ring++)
                for (var j = 0; j < TaperSides; j++)
                {
                    var (sin, cos) = MathF.SinCos(MathF.Tau * j / TaperSides);
                    // 밑동은 흘러내린 촛농으로 퍼지고, 위는 심지 둘레로 조금 오므라든다.
                    var (width, height) = ring switch { 0 => (t.Width * (1.5f + 0.35f * MathF.Sin(j * 2.6f + t.At)), -0.04f), 1 => (t.Width, 0.035f + 0.02f * MathF.Sin(j * 1.9f + t.At)), _ => (t.Width * 0.9f, t.Height) };
                    var normal = Vector3.Normalize(new Vector3(cos, sin, ring == 1 ? 0.25f : 0.1f));
                    Add(foot + new Vector3(cos * width, sin * width, height), normal, new Vector3(-sin, cos, 0f), new XnaVector2(j / (float)TaperSides, height * 2f), ring == 0 ? 0.6f : 1f);
                }
            Add(foot + Vector3.UnitZ * (t.Height * 0.95f), Vector3.UnitZ, Vector3.UnitX, new XnaVector2(0.5f, 0.5f), 1f);
            for (var ring = 0; ring < 2; ring++)
                for (var j = 0; j < TaperSides; j++)
                {
                    var (a, b) = (at + ring * TaperSides + j, at + ring * TaperSides + (j + 1) % TaperSides);
                    Triangle(a, b, b + TaperSides);
                    Triangle(a, b + TaperSides, a + TaperSides);
                }
            for (var j = 0; j < TaperSides; j++) Triangle(at + 2 * TaperSides + j, at + 2 * TaperSides + (j + 1) % TaperSides, at + 3 * TaperSides);
            var glow = Smooth((x - t.At + 3f) / 3f) * Smooth((foot.Z - 0.1f) / 0.4f) * (leaving < 0f ? 1f : 1f - Smooth(leaving / 0.35f));
            if (glow > 0.01f) _flames.Add((foot + Vector3.UnitZ * (t.Height + 0.01f), glow));
        }
    }

    private void Tube(Strand s, float age, float leaving)
    {
        var (g, thin) = Growth(s, age, leaving);
        var points = s.Path.Length;
        var tip = g * (points - 1);
        var pointed = 1f - Smooth((g - 0.8f) / 0.2f) * (leaving >= 0f ? 0f : 1f);
        var shiver = (leaving >= 0f ? 0.012f : 0.020f * (1f - g)) + 0.010f * MathF.Exp(-6f * MathF.Max(0f, age - s.Start - s.Grow)) * (g > 0f ? 1f : 0f);
        var first = _vertexCount;
        Span<Vector3> axis = stackalloc Vector3[points], side = stackalloc Vector3[points];
        Span<float> thick = stackalloc float[points];
        Vector3 At(float x)
        {
            var i = Math.Min((int)x, points - 2);
            var p = Vector3.Lerp(s.Path[i], s.Path[i + 1], x - i);
            var sway = shiver * MathF.Min(1f, x * 0.1f);
            return p + new Vector3(MathF.Sin(age * 31f + x * 0.5f + s.Seed), MathF.Cos(age * 27f + x * 0.4f + s.Seed), 0f) * sway;
        }
        var way = Vector3.Normalize(s.Path[1] - s.Path[0]);
        var normal = Vector3.Normalize(Vector3.Cross(way, new Vector3(0.31f, 0.9f, 0.2f)));
        var length = 0f;
        var previous = At(0f);
        for (var i = 0; i < points; i++)
        {
            var x = MathF.Min(i, tip);
            var p = At(x);
            length += Vector3.Distance(p, previous);
            previous = p;
            var k = Math.Min((int)x, points - 2);
            var next = Vector3.Normalize(s.Path[Math.Min(k + 2, points - 1)] - s.Path[Math.Max(k - 1, 0)]);
            normal = Vector3.Normalize(normal - next * Vector3.Dot(normal, next));
            var up = Vector3.Cross(next, normal);
            var r = float.Lerp(s.Radius[k], s.Radius[k + 1], x - k) * thin;
            // 자라는 끝은 뾰족하다. 다 자라면 제 굵기로 돌아온다.
            r *= float.Lerp(1f, MathF.Sqrt(Math.Clamp((tip - x) / 7f, 0f, 1f)), pointed);
            if (i > tip) r = 0f;
            (axis[i], side[i], thick[i]) = (p, normal, r);
            // 땅에 가까운 자리와 막는 선 한가운데는 하늘빛이 덜 든다.
            var inner = MathF.Exp(-MathF.Pow(Vector3.Dot(p - _origin, _across) / 0.22f, 2f));
            var open = (0.42f + 0.58f * Smooth(p.Z / 0.7f)) * (1f - 0.26f * inner);
            for (var j = 0; j <= s.Sides; j++)
            {
                var a = MathF.Tau * j / s.Sides;
                var (sin, cos) = MathF.SinCos(a);
                var (radial, around) = (normal * cos + up * sin, up * cos - normal * sin);
                var (swell, slope) = (1f, 0f);
                if (!s.Brier && s.Sides > 6)
                {
                    // 세로 골이 지고 비틀린 뿌리
                    var (b, c) = (3f * a + 2.3f * length + s.Seed, 5f * a - 3.1f * length + s.Seed * 2f);
                    swell += 0.13f * MathF.Sin(b) + 0.075f * MathF.Sin(c);
                    slope = 0.39f * MathF.Cos(b) + 0.37f * MathF.Cos(c);
                }
                var n = Vector3.Normalize(radial - around * slope);
                Add(p + radial * (r * swell), n, around, new XnaVector2(j / (float)s.Sides * (s.Sides > 6 ? 2f : 1f), length * 0.62f + s.Seed), open * (n.Z < 0f ? 1f + 0.35f * n.Z : 1f));
            }
        }
        for (var i = 0; i < points - 1; i++)
            for (var j = 0; j < s.Sides; j++)
            {
                var (a, b) = (first + i * (s.Sides + 1) + j, first + (i + 1) * (s.Sides + 1) + j);
                Triangle(a, a + 1, b + 1);
                Triangle(a, b + 1, b);
            }
        foreach (var t in s.Thorns)
        {
            var grown = Math.Clamp((tip - t.At) / 3f, 0f, 1f) * thin;
            var next = Vector3.Normalize(s.Path[t.At + 1] - s.Path[t.At]);
            var up = Vector3.Cross(next, side[t.At]);
            var radial = side[t.At] * MathF.Cos(t.Angle) + up * MathF.Sin(t.Angle);
            var (root, width) = (axis[t.At] + radial * (thick[t.At] * 0.7f), t.Width * grown);
            var spike = Vector3.Normalize(radial + next * t.Lean);
            var cross = Vector3.Normalize(Vector3.Cross(spike, next));
            var lift = Vector3.Cross(spike, cross);
            var at = _vertexCount;
            for (var j = 0; j < 3; j++)
            {
                var (sin, cos) = MathF.SinCos(MathF.Tau * j / 3f);
                var ring = cross * cos + lift * (sin * 1.6f);
                Add(root + ring * width, Vector3.Normalize(ring + spike * 0.2f), next, new XnaVector2(j * 0.08f, s.Seed), 0.75f);
            }
            Add(root + spike * (t.Length * grown + thick[t.At] * 0.3f), spike, next, new XnaVector2(0.1f, s.Seed + 0.12f), 1f);
            for (var j = 0; j < 3; j++) Triangle(at + j, at + (j + 1) % 3, at + 3);
        }
    }

    private static (float S, float N) SoilAt(int i, int j) => (-0.6f + i * SoilStep, (j - (SoilAcross - 1) / 2) * SoilStep);

    /// <summary>
    /// 흙 띠의 꼭짓점과 그 앞뒤·좌우 네 자리가, 띠 전체와 들썩이는 자리마다에서 얼마나 솟는지의 몫.
    /// 솟는 때만 바뀌고 몫은 그대로라 한 번만 잰다.
    /// </summary>
    private float[] Mounds()
    {
        var shares = new float[_soilAlong * SoilAcross * SoilSamples * (_heaves.Count + 1)];
        var at = 0;
        void Share(float s, float n)
        {
            var rough = MathF.Sin(s * 9.1f + n * 5.3f + _seed) * MathF.Sin(n * 11.7f - s * 4.2f + _seed * 1.3f) + 0.6f * MathF.Sin(s * 23f + n * 17f + _seed) * MathF.Sin(n * 29f - s * 13f);
            var whole = Smooth((s + 0.6f) / 0.5f) * Smooth((_length + 0.6f - s) / 0.5f) * (1f + 0.42f * rough);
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
        Span<float> risen = stackalloc float[_heaves.Count + 1];
        risen[0] = Smooth(age / 0.5f) * fall;
        for (var k = 0; k < _heaves.Count; k++) risen[k + 1] = Smooth((age - _heaves[k].Start) / 0.22f) * fall;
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

    private void Triangle(int a, int b, int c) => (_indices[_indexCount], _indices[_indexCount + 1], _indices[_indexCount + 2], _indexCount) = (a, b, c, _indexCount + 3);

    /// <summary>높이 지도에 지금 모습을 찍어 달빛과 촛불을 가린다. 물러나면 원래 높이로 되돌린다.</summary>
    private void Shade(RoomMesh room, bool clear)
    {
        if (room.Heights is not { } map || _ground is null) return;
        _shaded = clear ? null : room;
        Array.Copy(_ground, _raised!, _ground.Length);
        if (!clear)
            for (var i = 0; i < _vertexCount; i++)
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
