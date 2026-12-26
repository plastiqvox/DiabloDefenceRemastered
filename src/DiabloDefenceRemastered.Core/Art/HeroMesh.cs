using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace DiabloDefenceRemastered.Core.Art;

/// <summary>
/// 실시간 3D 주인공의 메시(crow.mesh)와 자세 풀이. 장마다 뼈의 자리만 담고 점은 보일 때 푼다.
/// 보는 쪽에 따라 달라지는 것도 여기서 낸다: 둥근 팔다리와 발은 그림의 폭을 화면에 보이는 폭에 맞추고, 지팡이는 늘 그림이 이쪽을 보게 세운다.
/// 자리는 몸 좌표(x 오른쪽, y 앞, z 위)이고 한 단위는 화면에서 <see cref="Size"/> 월드 px 이다. 파일은 <c>tools/HeroModel</c> 이 만든다.
/// </summary>
public sealed class HeroMesh
{
    private const string Magic = "CRW4";
    private const int Chest = 0, UpperArm = 1, Forearm = 2, Wrist = 3, Staff = 4, Foot = 5;     // 이름으로 쓰는 뼈. 발은 오른쪽, 왼쪽이 잇따른다
    private const float Flatten = .8660254f, Rise = .5f;                                        // 30도로 내려다보는 카메라의 옆 몫과 위 몫

    /// <param name="First">이 동작의 첫 장이 놓인 자리.</param>
    /// <param name="Step">한 장의 시간(초). 0이면 차례대로 넘기는 동작이 아니라 따로 고르는 자세들이다.</param>
    /// <param name="Rate">천이 일렁이는 빠르기(초당 번).</param>
    /// <param name="Flap">깃이 파닥이는 크기.</param>
    /// <param name="Wave">자락이 일렁이는 크기.</param>
    public sealed record Motion(string Name, int First, int Frames, float Step, bool Loop, float Rate, float Flap, float Wave);

    private readonly record struct Bone(Vector3 At, Vector3 X, Vector3 Y, Vector3 Z)
    {
        public Vector3 Carry(Vector3 p) => At + X * p.X + Y * p.Y + Z * p.Z;
    }

    private sealed class Cell(Motion motion)
    {
        public readonly Motion Motion = motion;
        public readonly CapeBody Body = new();
        public Bone[] Bones = [];
        public float[] Toe = [];              // 발가락을 되굽힌 각(오른발, 왼발)
        public byte[] Flip = [], Look = [];   // 발 그림을 뒤집는 방향들, 방향마다 머리와 몸이 보이는 쪽(깊이 숙이거나 누우면 달라진다)
    }

    /// <summary>풀 장과 방향, 그 순간의 천.</summary>
    private readonly ref struct View(Cell cell, int dir, float tall, ReadOnlySpan<Vector3> drift, Vector3 sway, float phase)
    {
        public readonly Cell Cell = cell;
        public readonly int Dir = dir;
        public readonly float Tall = tall, Phase = phase;
        public readonly Vector3 Right = new(MathF.Cos(Yaw(dir)), MathF.Sin(Yaw(dir)), 0f), Eye = new(MathF.Sin(Yaw(dir)) * Flatten, -MathF.Cos(Yaw(dir)) * Flatten, Rise), Sway = sway;
        public readonly ReadOnlySpan<Vector3> Drift = drift;
        /// <summary>화면에 보이는 높이로 늘인 자리.</summary>
        public Vector3 Stretch(Vector3 p) => new(p.X, p.Y, p.Z * Tall);
    }

    private abstract class Part
    {
        public uint Kind;                                   // 부품 번호와 깃 표시. 밝기 자리는 비어 있다
        public byte[] Show = [], Tint = [];                 // 장마다 보이는 방향들, 점마다 밝기
        public ushort[] Corners = [];
        public int Count => Tint.Length;
        public abstract void Place(in View view, Span<Vector3> at, Span<Vector2> uv);
    }

    private readonly Motion[] _motions;
    private readonly Cell[] _cells;
    private readonly Part[] _parts;
    private readonly Vector3[] _points;
    private readonly Vector2[] _pictures;
    private readonly uint[] _kinds;
    private readonly int[] _corners;
    private readonly float _gem;

    public IReadOnlyList<Motion> Motions => _motions;
    /// <summary>세로로 늘이는 몫과, 한 단위가 화면에서 몇 월드 px 인가.</summary>
    public float Tall { get; }
    public float Size { get; }
    public int Parts => _parts.Length;
    public int MostPoints => _points.Length;
    public int MostCorners => _corners.Length;
    /// <summary>펼친 망토의 격자와 줄·칸·몸에 붙은 줄의 수.</summary>
    public Vector3[] Cape { get; }
    public int CapeRows { get; }
    public int CapeColumns { get; }
    public int CapePinned { get; }

    /// <summary>마지막으로 푼 자세(<see cref="Pose"/>)의 점, 그림 자리, 부품 표시와 밝기, 삼각형.</summary>
    public ReadOnlySpan<Vector3> Points => _points;
    public ReadOnlySpan<Vector2> Pictures => _pictures;
    public ReadOnlySpan<uint> Kinds => _kinds;
    public int[] Corners => _corners;

    /// <summary>방향 열의 카메라가 몸을 도는 각도(라디안). 0 = 등 뒤, 정면은 반 바퀴.</summary>
    public static float Yaw(int dir) => MathF.PI * (1f + .25f * dir);

    /// <param name="zipped">gzip 으로 묶은 메시.</param>
    public static HeroMesh Read(Stream zipped)
    {
        using var zip = new GZipStream(zipped, CompressionMode.Decompress);
        var raw = new MemoryStream();
        zip.CopyTo(raw);
        raw.Position = 0;
        using var reader = new BinaryReader(raw);
        return new HeroMesh(reader);
    }

    private HeroMesh(BinaryReader r)
    {
        if (Encoding.ASCII.GetString(r.ReadBytes(4)) != Magic) throw new InvalidDataException("crow.mesh 머리글이 다르다");
        (Tall, Size, _gem) = (r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
        var motions = new List<Motion>();
        var cells = new List<Cell>();
        for (int i = r.ReadInt32(); i > 0; i--)
        {
            var name = Encoding.UTF8.GetString(r.ReadBytes(r.ReadByte()));
            var m = new Motion(name, cells.Count, r.ReadInt32(), r.ReadSingle(), r.ReadSingle() > 0f, r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            motions.Add(m);
            for (int f = 0; f < m.Frames; f++) cells.Add(new Cell(m));
        }
        (_motions, _cells) = ([.. motions], [.. cells]);
        int bones = r.ReadInt32();
        foreach (var c in _cells)
        {
            c.Bones = new Bone[bones];
            for (int b = 0; b < bones; b++) c.Bones[b] = Axes(r);
            if (r.ReadInt32() != CapeBody.Capsules) throw new InvalidDataException("crow.mesh 의 캡슐 수가 다르다");
            for (int k = 0; k < CapeBody.Capsules; k++) (c.Body.A[k], c.Body.B[k], c.Body.Ra[k], c.Body.Rb[k], c.Body.Out[k]) = (Point(r), Point(r), r.ReadSingle(), r.ReadSingle(), Point(r));
            (c.Toe, c.Flip, c.Look) = (Many<float>(r, 2), r.ReadBytes(2), r.ReadBytes(16));
        }
        (CapeRows, CapeColumns, CapePinned) = (r.ReadInt32(), r.ReadInt32(), r.ReadInt32());
        var rest = Axes(r);
        foreach (var c in _cells)
        {
            // 펼친 자세의 가슴 → 이 자세의 가슴
            var chest = c.Bones[Chest];
            Vector3 Column(float x, float y, float z) => chest.X * x + chest.Y * y + chest.Z * z;
            (c.Body.X, c.Body.Y, c.Body.Z) = (Column(rest.X.X, rest.Y.X, rest.Z.X), Column(rest.X.Y, rest.Y.Y, rest.Z.Y), Column(rest.X.Z, rest.Y.Z, rest.Z.Z));
            c.Body.At = chest.At - (c.Body.X * rest.At.X + c.Body.Y * rest.At.Y + c.Body.Z * rest.At.Z);
        }
        Cape = Many<Vector3>(r, CapeRows * CapeColumns);
        _parts = new Part[r.ReadInt32()];
        int points = 0, corners = 0;
        for (int i = 0; i < _parts.Length; i++)
        {
            uint ident = r.ReadUInt16();
            byte shape = r.ReadByte();
            bool feather = r.ReadByte() != 0;
            int count = r.ReadInt32(), sides = r.ReadInt32();
            var (show, tint, turns) = (r.ReadBytes(_cells.Length), r.ReadBytes(count), Many<ushort>(r, sides));
            Part p = shape switch
            {
                0 => new SkinPart(r, count),
                1 => new CapePart(r, count),
                2 => new RingPart(r, count),
                3 => new PipePart(r),
                4 => new PolePart(r, count),
                5 => new FootPart(r, count),
                _ => throw new InvalidDataException("crow.mesh 에 모르는 부품이 있다"),
            };
            (p.Kind, p.Show, p.Tint, p.Corners) = (ident << 8 | (feather ? 0xFF000000u : 0u), show, tint, turns);
            _parts[i] = p;
            points += count;
            corners += sides;
        }
        (_points, _pictures, _kinds, _corners) = (new Vector3[points], new Vector2[points], new uint[points], new int[corners]);
    }

    private static Vector3 Point(BinaryReader r) => new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
    private static Bone Axes(BinaryReader r)
    {
        var (at, a, b, c) = (Point(r), Point(r), Point(r), Point(r));   // 축은 줄마다 적혀 있어 세로로 읽는다
        return new Bone(at, new(a.X, b.X, c.X), new(a.Y, b.Y, c.Y), new(a.Z, b.Z, c.Z));
    }
    private static T[] Many<T>(BinaryReader r, int n) where T : unmanaged => MemoryMarshal.Cast<byte, T>(r.ReadBytes(n * Unsafe.SizeOf<T>())).ToArray();
    private static float Smooth(float a, float b, float x) { x = Math.Clamp((x - a) / (b - a), 0f, 1f); return x * x * (3f - 2f * x); }
    private static Vector3 Unit(Vector3 v) => v / (v.Length() + 1e-9f);

    public Motion? Find(string? name)
    {
        foreach (var m in _motions) if (m.Name == name) return m;
        return null;
    }

    /// <summary>망토가 걸리고 부딪히는 몸.</summary>
    public CapeBody Body(int cell) => _cells[cell].Body;

    /// <summary>지팡이 끝 수정의 자리.</summary>
    public Vector3 Gem(int cell) => _cells[cell].Bones[Staff].Carry(new Vector3(0f, 0f, _gem));

    /// <summary>몸 좌표를 화면으로: 오른쪽, 위, 카메라 쪽(월드 px, 발에서 잼).</summary>
    public Vector3 ToScreen(Vector3 v, int dir)
    {
        var (sin, cos) = MathF.SinCos(Yaw(dir));
        return ToScreen(v, sin, cos);
    }

    private Vector3 ToScreen(Vector3 v, float sin, float cos)
    {
        float down = v.X * sin - v.Y * cos, up = v.Z * Tall;
        return new Vector3(v.X * cos + v.Y * sin, Flatten * up - Rise * down, Flatten * down + Rise * up) * Size;
    }

    /// <summary>보이는 부품을 이 장의 자세로 풀어 화면 좌표(<see cref="ToScreen(Vector3, int)"/>)로 옮긴다.</summary>
    /// <param name="drift">망토 격자의 점마다, 몸에 붙어 갔을 때보다 얼마나 밀렸나.</param>
    /// <param name="sway">허리에서 늘어진 자락의 끝이 밀린 자리.</param>
    /// <param name="phase">깃과 자락이 일렁이는 위상(라디안).</param>
    public (int Points, int Corners) Pose(int cell, int dir, ReadOnlySpan<Vector3> drift, Vector3 sway, float phase)
    {
        int at = Place(cell, dir, drift, sway, phase, out int corner);
        var (sin, cos) = MathF.SinCos(Yaw(dir));
        foreach (ref var v in _points.AsSpan(0, at)) v = ToScreen(v, sin, cos);
        return (at, corner);
    }

    /// <summary>보이는 부품을 몸 좌표로 푼다.</summary>
    internal int Place(int cell, int dir, ReadOnlySpan<Vector3> drift, Vector3 sway, float phase, out int corner)
    {
        var view = new View(_cells[cell], dir, Tall, drift, sway, phase);
        int at = 0;
        corner = 0;
        foreach (var p in _parts)
        {
            if ((p.Show[cell] >> dir & 1) == 0) continue;
            p.Place(view, _points.AsSpan(at, p.Count), _pictures.AsSpan(at, p.Count));
            for (int i = 0; i < p.Tint.Length; i++) _kinds[at + i] = p.Kind | p.Tint[i];
            foreach (var c in p.Corners) _corners[corner++] = at + c;
            at += p.Count;
        }
        return at;
    }

    // ── 부품 ────────────────────────────────────────────────

    /// <summary>그대로인 그림 자리 하나이거나, 머리가 보이는 쪽마다 하나.</summary>
    private sealed class Sheet
    {
        private readonly Vector2[]?[] _looks = new Vector2[]?[8];
        private readonly Vector2[]? _one;

        public Sheet(BinaryReader r, int count)
        {
            int mask = r.ReadByte();
            Vector2[] Next()
            {
                var raw = Many<ushort>(r, count * 2);
                var uv = new Vector2[count];
                for (int i = 0; i < count; i++) uv[i] = new Vector2(raw[2 * i], raw[2 * i + 1]) / 65535f;
                return uv;
            }
            if (mask == 0) _one = Next();
            for (int d = 0; d < 8; d++) if ((mask >> d & 1) != 0) _looks[d] = Next();
        }

        public void CopyTo(in View view, Span<Vector2> uv) => (_one ?? _looks[view.Cell.Look[view.Dir]]!).CopyTo(uv);
    }

    /// <summary>뼈에 매단 점들.</summary>
    private sealed class Hung
    {
        private readonly byte[] _bones;
        private readonly Vector4[][] _at;     // 뼈마다: 뼈에서 잰 자리와 몫

        public Hung(BinaryReader r, int count)
        {
            _bones = r.ReadBytes(r.ReadByte());
            _at = new Vector4[_bones.Length][];
            for (int b = 0; b < _bones.Length; b++)
            {
                var share = r.ReadBytes(count);
                var raw = Many<short>(r, count * 3);
                _at[b] = new Vector4[count];
                for (int i = 0; i < count; i++) _at[b][i] = new Vector4(raw[3 * i] / 400f, raw[3 * i + 1] / 400f, raw[3 * i + 2] / 400f, share[i] / 255f);
            }
        }

        public void Carry(Cell cell, Span<Vector3> to, int first = 0)
        {
            to.Clear();
            for (int b = 0; b < _bones.Length; b++)
            {
                var bone = cell.Bones[_bones[b]];
                var from = _at[b].AsSpan(first, to.Length);
                for (int i = 0; i < to.Length; i++)
                    if (from[i].W > 0f) to[i] += (bone.At + bone.X * from[i].X + bone.Y * from[i].Y + bone.Z * from[i].Z) * from[i].W;
            }
        }
    }

    /// <summary>몸에 붙은 것. 허리에서 늘어진 자락이면 끝으로 갈수록 출렁인다.</summary>
    private sealed class SkinPart : Part
    {
        private readonly Sheet _sheet;
        private readonly Hung _hung;
        private readonly Vector2[] _hem = [];   // 끝단에 가까운 몫과 옆자리

        public SkinPart(BinaryReader r, int count)
        {
            (_sheet, _hung) = (new Sheet(r, count), new Hung(r, count));
            if (r.ReadByte() != 0) _hem = Many<Vector2>(r, count);
        }

        public override void Place(in View view, Span<Vector3> at, Span<Vector2> uv)
        {
            _sheet.CopyTo(view, uv);
            _hung.Carry(view.Cell, at);
            for (int i = 0; i < _hem.Length; i++)
            {
                float low = _hem[i].X, wave = view.Cell.Motion.Wave * low * MathF.Sin(view.Phase - 3.5f * low + .5f * _hem[i].Y);
                at[i] += view.Sway * (.45f * MathF.Pow(low, 1.5f)) + new Vector3(.5f * wave, .7f * wave, 0f);
            }
        }
    }

    /// <summary>망토에 매달린 깃과 바탕.</summary>
    private sealed class CapePart : Part
    {
        private const int Near = 6;
        private readonly Sheet _sheet;
        private readonly Vector3[] _rest;
        private readonly ushort[] _near;
        private readonly float[] _share, _tip;  // 가까운 격자 점의 몫, 깃대에서 잰 파닥임의 크기
        private readonly Vector3 _out;
        private readonly float _seed;

        public CapePart(BinaryReader r, int count)
        {
            _sheet = new Sheet(r, count);
            (_rest, _near) = (Many<Vector3>(r, count), Many<ushort>(r, count * Near));
            _share = Array.ConvertAll(r.ReadBytes(count * Near), b => b / 255f);
            _tip = Array.ConvertAll(r.ReadBytes(count), b => MathF.Pow(b / 255f, 1.7f));
            (_out, _seed) = (Point(r), r.ReadSingle());
        }

        public override void Place(in View view, Span<Vector3> at, Span<Vector2> uv)
        {
            _sheet.CopyTo(view, uv);
            var (chest, body) = (view.Cell.Bones[Chest], view.Cell.Body);
            var side = (chest.X * _out.X + chest.Y * _out.Y + chest.Z * _out.Z) * (MathF.Sin(view.Phase + _seed) + .45f * MathF.Sin(2f * view.Phase + 2.3f * _seed))
                + chest.X * (.6f * MathF.Sin(view.Phase + 1.7f * _seed + 1f));
            side *= view.Cell.Motion.Flap;
            for (int i = 0, k = 0; i < at.Length; i++)
            {
                var v = body.Carry(_rest[i]) + side * _tip[i];
                if (!view.Drift.IsEmpty) for (int end = k + Near; k < end; k++) v += view.Drift[_near[k]] * _share[k];
                at[i] = v with { Z = MathF.Max(v.Z, .8f) };
            }
        }
    }

    /// <summary>둥근 부위의 그림 자리: 화면에 보이는 폭의 끝이 그림의 끝에 온다.</summary>
    private readonly struct Wrap(BinaryReader r, int rows)
    {
        private readonly float _middle = r.ReadSingle(), _half = r.ReadSingle();
        private readonly float[] _down = Many<float>(r, rows);

        /// <param name="way">부위가 뻗은 쪽(늘인 자리에서).</param>
        public void Put(in View view, int row, Vector3 centre, Vector3 way, ReadOnlySpan<Vector3> at, Span<Vector2> uv)
        {
            var across = Vector3.Cross(view.Eye, way);
            across /= MathF.Max(across.Length(), 1e-6f);
            float most = 1e-6f;
            for (int i = 0; i < at.Length; i++)
            {
                uv[i] = new Vector2(Vector3.Dot(view.Stretch(at[i] - centre), across), _down[row]);
                most = MathF.Max(most, MathF.Abs(uv[i].X));
            }
            foreach (ref var p in uv) p.X = _middle + _half * p.X / most;
        }
    }

    /// <summary>뼈에 매단 둥근 띠(팔다리, 장화의 목).</summary>
    private sealed class RingPart : Part
    {
        private readonly Hung _hung;
        private readonly Vector3[] _centre;
        private readonly Wrap _wrap;

        public RingPart(BinaryReader r, int count)
        {
            // 점 뒤에 줄마다의 가운데가 붙어 있다. 줄 수는 그 뒤에 적혀 있으므로 먼저 읽어 둔다
            int rows = r.ReadInt32();
            _hung = new Hung(r, count + rows);
            _centre = new Vector3[rows];
            _wrap = new Wrap(r, rows);
        }

        public override void Place(in View view, Span<Vector3> at, Span<Vector2> uv)
        {
            _hung.Carry(view.Cell, at);
            _hung.Carry(view.Cell, _centre, at.Length);
            int columns = at.Length / _centre.Length;
            for (int row = 0; row < _centre.Length; row++)
            {
                var way = Unit(view.Stretch(_centre[Math.Min(row + 1, _centre.Length - 1)] - _centre[Math.Max(row - 1, 0)]));
                _wrap.Put(view, row, _centre[row], way, at.Slice(row * columns, columns), uv.Slice(row * columns, columns));
            }
        }
    }

    /// <summary>어깨에서 손목까지 휘어 가는 대롱(오른팔). 보는 쪽에 따라 어깨 위로 삐져나오지 않는 데서 시작한다.</summary>
    private sealed class PipePart : Part
    {
        private readonly float[] _thick, _angles;
        private readonly int[] _rows;
        private readonly Wrap _wrap;
        private readonly (float[] Mix, float Slim)[] _paths = new (float[], float)[8];
        private readonly Vector3[] _knots, _centre;
        private readonly int _marks;

        public PipePart(BinaryReader r)
        {
            var (n, rows, columns) = (r.ReadInt32(), r.ReadInt32(), r.ReadInt32());
            (_thick, _rows, _angles) = (Many<float>(r, n), Many<int>(r, rows), Many<float>(r, columns));
            _wrap = new Wrap(r, rows);
            _marks = r.ReadInt32();
            for (int d = 0; d < 8; d++) _paths[d] = (Many<float>(r, _marks * 5), r.ReadSingle());
            (_knots, _centre) = (new Vector3[_marks + 2], new Vector3[n]);
        }

        public override void Place(in View view, Span<Vector3> at, Span<Vector2> uv)
        {
            var bones = view.Cell.Bones;
            var (mix, slim) = _paths[view.Cell.Look[8 + view.Dir]];
            for (int k = 0, i = 0; k < _marks; k++, i += 5)
                _knots[k + 1] = bones[UpperArm].At * mix[i] + bones[Forearm].At * mix[i + 1] + bones[Wrist].At * mix[i + 2] + bones[Chest].X * mix[i + 3] + new Vector3(0f, 0f, mix[i + 4]);
            (_knots[0], _knots[_marks + 1]) = (2f * _knots[1] - _knots[2], 2f * _knots[_marks] - _knots[_marks - 1]);
            int n = _centre.Length;
            for (int i = 0; i < n; i++)
            {
                float x = (_marks - 1 - 1e-6f) * i / (n - 1), u = x - (int)x;
                var (a, b, c, d) = (_knots[(int)x], _knots[(int)x + 1], _knots[(int)x + 2], _knots[(int)x + 3]);
                _centre[i] = .5f * (2f * b + (c - a) * u + (2f * a - 5f * b + 4f * c - d) * (u * u) + (3f * b - a - 3f * c + d) * (u * u * u));
            }
            var side = Vector3.Zero;
            for (int i = 0, row = 0; i < n && row < _rows.Length; i++)
            {
                var step = _centre[Math.Min(i + 1, n - 1)] - _centre[Math.Max(i - 1, 0)];
                var way = Unit(step);
                if (i == 0) side = MathF.Abs(Vector3.Dot(way, bones[Chest].Y)) < .8f ? bones[Chest].Y : bones[Chest].Z;
                side = Unit(side - way * Vector3.Dot(side, way));      // 앞 줄의 축을 이어받아 대롱이 비틀리지 않는다
                if (_rows[row] != i) continue;
                var over = Vector3.Cross(way, side);
                var line = at.Slice(row * _angles.Length, _angles.Length);
                for (int c = 0; c < line.Length; c++)
                {
                    var (sin, cos) = MathF.SinCos(_angles[c]);
                    line[c] = _centre[i] + (over * sin + side * cos) * (_thick[i] * slim);
                }
                _wrap.Put(view, row, _centre[i], Unit(view.Stretch(step)), line, uv.Slice(row * _angles.Length, _angles.Length));
                row++;
            }
        }
    }

    /// <summary>지팡이. 길이로만 돌고 그림은 늘 이쪽을 본다.</summary>
    private sealed class PolePart : Part
    {
        private readonly Sheet _sheet;
        private readonly Vector3[] _rows;       // 아래 끝에서 잰 길이, 옆으로 비낀 자리, 굵기
        private readonly float[] _across;

        public PolePart(BinaryReader r, int count)
        {
            _sheet = new Sheet(r, count);
            var (rows, columns) = (r.ReadInt32(), r.ReadInt32());
            (_rows, _across) = (Many<Vector3>(r, rows), Many<float>(r, columns));
        }

        public override void Place(in View view, Span<Vector3> at, Span<Vector2> uv)
        {
            _sheet.CopyTo(view, uv);
            var (foot, way) = (view.Cell.Bones[Staff].At, view.Cell.Bones[Staff].Z);
            var side = Vector3.Cross(view.Eye, -way);
            side = side.Length() > .05f ? Unit(side) : view.Right;
            var near = Unit(Vector3.Cross(side, way));
            if (Vector3.Dot(near, view.Eye) < 0f) near = -near;
            int i = 0;
            foreach (var row in _rows)
                foreach (var t in _across) at[i++] = foot + way * row.X + side * (row.Y + row.Z * t) + near * (.55f * MathF.Sqrt(MathF.Max(0f, 1f - t * t)));
        }
    }

    /// <summary>발. 뒤꿈치를 들어도 발가락은 땅에 붙고, 화면에 보이는 위아래 끝이 장화 그림의 위아래 끝에 온다.</summary>
    private sealed class FootPart : Part
    {
        private const int Bands = 24;
        private const float Ball = 7f;          // 발목에서 볼까지
        private readonly int _side;             // 0 = 오른발
        private readonly Vector3[] _rest;
        private readonly Vector3[] _picture;    // 그림의 세로줄마다: 가로 자리, 위 끝, 아래 끝

        public FootPart(BinaryReader r, int count) => (_side, _rest, _picture) = (r.ReadByte(), Many<Vector3>(r, count), Many<Vector3>(r, 64));

        public override void Place(in View view, Span<Vector3> at, Span<Vector2> uv)
        {
            var bone = view.Cell.Bones[Foot + _side];
            float toe = view.Cell.Toe[_side], left = float.MaxValue, right = float.MinValue;
            var up = Vector3.Cross(view.Eye, view.Right);
            for (int i = 0; i < at.Length; i++)
            {
                var p = _rest[i];
                if (toe > .0088f)
                {
                    var (sin, cos) = MathF.SinCos(toe * Smooth(Ball - 1.4f, Ball + 1.2f, p.Y));
                    var (y, z) = (p.Y - Ball, p.Z - .5f);
                    p = new Vector3(p.X, Ball + y * cos - z * sin, .5f + y * sin + z * cos);
                }
                at[i] = bone.Carry(p);
                var seen = view.Stretch(at[i]);
                uv[i] = new Vector2(Vector3.Dot(seen, view.Right), -Vector3.Dot(seen, up));
                (left, right) = (MathF.Min(left, uv[i].X), MathF.Max(right, uv[i].X));
            }
            Span<float> top = stackalloc float[Bands], low = stackalloc float[Bands];
            top.Fill(float.MaxValue);
            low.Fill(float.MinValue);
            foreach (ref var p in uv)
            {
                p.X = (p.X - left) / MathF.Max(right - left, 1e-6f);
                int band = (int)MathF.Round(p.X * (Bands - 1));
                for (int k = Math.Max(0, band - 1); k <= Math.Min(Bands - 1, band + 1); k++) (top[k], low[k]) = (MathF.Min(top[k], p.Y), MathF.Max(low[k], p.Y));
            }
            bool flip = (view.Cell.Flip[_side] >> view.Dir & 1) != 0;
            foreach (ref var p in uv)
            {
                float x = p.X * (Bands - 1), y;
                int k = Math.Min((int)x, Bands - 2);
                x -= k;
                float high = top[k] + (top[k + 1] - top[k]) * x, tall = low[k] - top[k];
                tall += (low[k + 1] - top[k + 1] - tall) * x;
                y = Math.Clamp((p.Y - high) / MathF.Max(tall, .3f), 0f, 1f);
                x = (flip ? 1f - p.X : p.X) * (_picture.Length - 1);
                k = Math.Min((int)x, _picture.Length - 2);
                var at_ = Vector3.Lerp(_picture[k], _picture[k + 1], x - k);
                p = new Vector2(at_.X, at_.Y + (at_.Z - at_.Y) * y);
            }
        }
    }
}
