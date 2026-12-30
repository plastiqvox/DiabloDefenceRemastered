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
    internal const int Shanks = 4;                                                              // 망토가 부딪히는 몸에서 앞의 넷이 다리다
    private const int Hips = 7, UpperLeft = 12, UpperLeg = 15, LowerLeg = 17, Middle = 8, Collar = 9, Neck = 10, Head = 11, Grip = 19, Joints = 20;   // 자세를 이을 때 쓰는 뼈. 다리는 오른쪽, 왼쪽이 잇따르고 왼팔은 위·아래·손목이 잇따른다
    private static readonly int[] Spine = [Hips, Middle, Chest, Neck, Head];                                       // 아래에서 위로
    private const float Ankle = 3.4f, Ball = 7f;                                                // 발바닥에서 발목까지, 뒤꿈치에서 앞꿈치까지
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
        public Bone Rotate(Vector3 center, Quaternion q) =>
            new(center + Vector3.Transform(At - center, q), Vector3.Transform(X, q), Vector3.Transform(Y, q), Vector3.Transform(Z, q));
    }

    private sealed class Cell(Motion motion)
    {
        public Motion Motion = motion;
        public readonly CapeBody Body = new();
        public Bone[] Bones = [];
        public float[] Toe = [];              // 발가락을 되굽힌 각(오른발, 왼발)
        public float Iced;                    // 지팡이에 얼음 검이 맺힌 정도
        public byte[] Flip = [], Look = [];   // 발 그림을 뒤집는 방향들, 방향마다 머리와 몸이 보이는 쪽(깊이 숙이거나 누우면 달라진다)
    }

    /// <summary>풀 장과 방향, 그 순간의 천.</summary>
    private readonly ref struct View(Cell cell, int dir, float yaw, float tall, ReadOnlySpan<Vector3> drift, Vector3 sway, float phase)
    {
        public readonly Cell Cell = cell;
        public readonly int Dir = dir;
        public readonly float Tall = tall, Phase = phase;
        public readonly Vector3 Right = new(MathF.Cos(yaw), MathF.Sin(yaw), 0f), Eye = new(MathF.Sin(yaw) * Flatten, -MathF.Cos(yaw) * Flatten, Rise), Sway = sway;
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
    private readonly Bone _rest;                    // 망토를 펼친 자세의 가슴
    private readonly Cell _live, _held;             // 지금 보이는 자세와, 거기로 이어 오기 시작한 자세
    private readonly Bone[] _struck, _aim;          // 맞은 상체, 그것을 겹친 다음 자세
    private readonly Bone[] _between, _wield, _armed, _raised, _trodden, _draped;   // 두 장 사이의 자세, 얼음 검을 든 상체, 그것을 겹친 자세, 검을 든 두 장 사이의 자세, 발을 옮긴 자세, 다리와 상체를 다른 장에서 가져온 자세
    private readonly CapeBody _betweenBody = new(), _drapedBody = new();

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
    /// <summary>방향 열로 끊지 않은 각도. <paramref name="facing"/> 은 화면에서 본 쪽이다.</summary>
    public static float Yaw(Vector2 facing) => MathF.PI + MathF.Atan2(-facing.X, FacingMath.IsoYScale * facing.Y);
    /// <summary>그 각도에 가장 가까운 방향 열과, 거기서 더 돈 각.</summary>
    public static (int Dir, float Turn) Column(float yaw)
    {
        float at = (yaw - MathF.PI) / (.25f * MathF.PI), dir = MathF.Round(at);
        return ((int)dir & 7, (at - dir) * .25f * MathF.PI);
    }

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
        _rest = Axes(r);
        foreach (var c in _cells) Wear(c);
        (_live, _held, _struck, _aim) = (Spare(), Spare(), new Bone[bones], new Bone[bones]);
        (_between, _wield, _armed, _raised, _trodden, _draped) = (new Bone[bones], new Bone[bones], new Bone[bones], new Bone[bones], new Bone[bones], new Bone[bones]);
        Follow(0, 1f);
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

    private Cell Spare() => new(_motions[0]) { Bones = new Bone[_cells[0].Bones.Length], Toe = new float[2] };

    /// <summary>펼친 망토를 이 자세의 가슴에 건다.</summary>
    private void Wear(Cell c)
    {
        var (chest, rest) = (c.Bones[Chest], _rest);
        Vector3 Column(float x, float y, float z) => chest.X * x + chest.Y * y + chest.Z * z;
        (c.Body.X, c.Body.Y, c.Body.Z) = (Column(rest.X.X, rest.Y.X, rest.Z.X), Column(rest.X.Y, rest.Y.Y, rest.Z.Y), Column(rest.X.Z, rest.Y.Z, rest.Z.Z));
        c.Body.At = chest.At - (c.Body.X * rest.At.X + c.Body.Y * rest.At.Y + c.Body.Z * rest.At.Z);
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

    /// <summary>다리는 <paramref name="cell"/>, 나머지는 <paramref name="over"/> 의 장에서 가져온 몸. 겹치지 않으면(-1) 그 장의 몸을 그대로 준다.</summary>
    /// <param name="to">겹친 몸을 담을 곳.</param>
    public CapeBody Body(int cell, int over, CapeBody to)
    {
        if (over < 0 || _cells[cell].Bones.Length != Joints) return _cells[cell].Body;
        var (legs, top) = (_cells[cell].Body, _cells[over].Body);
        var shift = _cells[cell].Bones[Hips].At - _cells[over].Bones[Hips].At;
        to.Blend(top, top, 0f);
        to.At += shift;
        for (int i = 0; i < CapeBody.Capsules; i++)
        {
            if (i < Shanks) (to.A[i], to.B[i], to.Ra[i], to.Rb[i], to.Out[i]) = (legs.A[i], legs.B[i], legs.Ra[i], legs.Rb[i], legs.Out[i]);
            else (to.A[i], to.B[i]) = (to.A[i] + shift, to.B[i] + shift);
        }
        return to;
    }

    /// <summary>다리는 <paramref name="cell"/>, 나머지는 <paramref name="over"/>에서 가져온 몸의 허리(몸 좌표). 상체를 트는 축이다(<see cref="Follow"/>의 <c>aim</c>).</summary>
    public Vector3 Waist(int cell, int over)
    {
        var bones = _cells[cell].Bones;
        if (bones.Length != Joints) return default;
        return over < 0 ? bones[Middle].At : _cells[over].Bones[Middle].At + bones[Hips].At - _cells[over].Bones[Hips].At;
    }

    /// <summary>그 장의 발(0 오른발, 1 왼발)이 놓인 자리(몸 좌표).</summary>
    public Vector3 Sole(int cell, int side) => _cells[cell].Bones[Foot + side].At;

    /// <summary>몸이 <paramref name="slide"/>(몸 좌표)만큼 나아가는 동안 발을 땅의 제자리에 남길 거리. 다리가 닿지 않으면 발을 들고 끌려간다.</summary>
    /// <param name="only">남길 발(0 오른발, 1 왼발). -1이면 두 발 모두.</param>
    /// <param name="dip">골반을 낮춘 깊이. 그만큼 다리가 더 멀리 닿는다.</param>
    /// <param name="give">다리 길이보다 더 뻗어도 되는 거리(몸 좌표).</param>
    public HeroBlend.Stride Stay(int cell, Vector2 slide, int only = -1, float dip = 0f, float give = 0f)
    {
        var bones = _cells[cell].Bones;
        return slide.LengthSquared() < 1e-6f || bones.Length != Joints ? default : new(Keep(0), Keep(1), 0f);

        Vector3 Keep(int side)
        {
            if (only >= 0 && side != only) return default;
            var (foot, hip, knee) = (bones[Foot + side], bones[UpperLeg + side].At, bones[LowerLeg + side].At);
            var ankle = foot.At + foot.Z * Ankle;
            float leg = give + .985f * ((hip - knee).Length() + (knee - ankle).Length()), down = hip.Z - dip - ankle.Z;
            Vector2 from = new(ankle.X - hip.X, ankle.Y - hip.Y), to = from - slide;
            float far = to.Length(), most = MathF.Max(from.Length(), MathF.Sqrt(MathF.Max(4f, leg * leg - down * down)));
            if (far <= most) return new(-slide, 0f);
            return new(to * (most / far) - from, MathF.Min(3f, .4f * (far - most)));
        }
    }

    /// <summary>지팡이 끝 수정의 자리.</summary>
    public Vector3 Gem(int cell) => _cells[cell].Bones[Staff].Carry(new Vector3(0f, 0f, _gem));

    /// <summary><see cref="Follow"/>로 이어 온 자세의 수정 자리.</summary>
    public Vector3 LiveGem => _live.Bones[Staff].Carry(new Vector3(0f, 0f, _gem));
    /// <summary><see cref="Follow"/>로 이어 온 자세의 발 자리.</summary>
    public (Vector3 Right, Vector3 Left) LiveFeet => (_live.Bones[Foot].At, _live.Bones[Foot + 1].At);
    /// <summary>그 자세의 앞꿈치 자리. 뒤꿈치를 들어도 움직이지 않는다.</summary>
    public (Vector3 Right, Vector3 Left) LiveBalls => (_live.Bones[Foot].Carry(new Vector3(0f, Ball, 0f)), _live.Bones[Foot + 1].Carry(new Vector3(0f, Ball, 0f)));

    /// <summary>장과 장 사이에서 지팡이의 밑동과 향(몸 좌표). <paramref name="frame"/> 은 0부터 센 장이고 소수로 그 사이를 가리킨다. 손은 곧게, 향은 가장 짧은 쪽으로 돈다.</summary>
    public (Vector3 Butt, Vector3 Axis) Haft(Motion motion, float frame)
    {
        frame = Math.Clamp(frame, 0f, motion.Frames - 1);
        int i = Math.Min((int)frame, Math.Max(0, motion.Frames - 2));
        var (a, b) = (_cells[motion.First + i].Bones, _cells[motion.First + Math.Min(i + 1, motion.Frames - 1)].Bones);
        return Haft(a, b, frame - i);
    }

    /// <summary>지금 보이는 자세의 지팡이에 얼음 검이 맺힌 정도(0~1). 날이 된 데부터 지팡이는 가늘어져 사라진다(<see cref="HeroBlade.Swallowed"/>).</summary>
    public float Iced { get => _live.Iced; set => _live.Iced = value; }

    /// <summary><see cref="Follow"/>로 이어 온 자세의 지팡이 밑동과 향.</summary>
    public (Vector3 Butt, Vector3 Axis) LiveHaft => (_live.Bones[Staff].At, _live.Bones[Staff].Z);

    private static (Vector3 Butt, Vector3 Axis) Haft(Bone[] a, Bone[] b, float t)
    {
        var (from, to) = (a[Staff].Z, b[Staff].Z);
        float turn = MathF.Acos(Math.Clamp(Vector3.Dot(from, to), -1f, 1f));
        var axis = turn < 1e-3f ? to : Unit(from * MathF.Sin((1f - t) * turn) + to * MathF.Sin(t * turn));
        if (a.Length != Joints) return (Vector3.Lerp(a[Staff].At, b[Staff].At, t), axis);
        float grip = float.Lerp((a[Grip].At - a[Staff].At).Length(), (b[Grip].At - b[Staff].At).Length(), t);
        return (Vector3.Lerp(a[Grip].At, b[Grip].At, t) - axis * grip, axis);
    }

    /// <summary>몸 좌표를 화면으로: 오른쪽, 위, 카메라 쪽(월드 px, 발에서 잼).</summary>
    public Vector3 ToScreen(Vector3 v, int dir) => OnScreen(v, Yaw(dir));

    /// <summary>방향 열로 끊지 않은 각도(<see cref="Yaw(int)"/>)에서 본 <see cref="ToScreen(Vector3, int)"/>.</summary>
    public Vector3 OnScreen(Vector3 v, float yaw)
    {
        var (sin, cos) = MathF.SinCos(yaw);
        return ToScreen(v, sin, cos);
    }

    /// <summary>몸 좌표의 점 바로 아래 바닥(발에서 잰 월드 px, 세로는 반으로 눌려 있다)과 거기서 화면으로 솟은 높이(px).</summary>
    public (Vector2 Ground, float Height) OnFloor(Vector3 v, float yaw)
    {
        var (sin, cos) = MathF.SinCos(yaw);
        return (new Vector2(v.X * cos + v.Y * sin, Rise * (v.X * sin - v.Y * cos)) * Size, Flatten * v.Z * Tall * Size);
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
    /// <param name="live">장의 자세 그대로가 아니라 <see cref="Follow"/>로 이어 온 자세를 푼다. 보이는 부품은 이 장을 따른다.</param>
    /// <param name="turn">방향 열에서 더 돈 각(<see cref="Column"/>). 그림은 그 열의 것을 쓰고 모양만 돌린다.</param>
    /// <param name="right">디딤돌에 맞출 오른발 이동량(몸 좌표). 지금 그리는 자세에만 쓴다.</param>
    /// <param name="left">왼발 이동량.</param>
    /// <param name="over">상체를 가져온 장. 발만 <paramref name="cell"/>의 것을 보인다. 없으면 -1.</param>
    public (int Points, int Corners) Pose(int cell, int dir, ReadOnlySpan<Vector3> drift, Vector3 sway, float phase, bool live = false, float turn = 0f,
                                           Vector3 right = default, Vector3 left = default, int over = -1)
    {
        // 보정한 무릎을 다음 동작의 출발 자세로 붙들지 않는다.
        var bones = _live.Bones;
        if (live && bones.Length == Joints && (right != default || left != default))
        {
            Tread(bones, right, left);
            _live.Bones = _trodden;
        }
        int at, corner;
        try { at = Place(cell, dir, drift, sway, phase, out corner, live, turn, over); }
        finally { _live.Bones = bones; }
        var (sin, cos) = MathF.SinCos(Yaw(dir) + turn);
        foreach (ref var v in _points.AsSpan(0, at)) v = ToScreen(v, sin, cos);
        return (at, corner);
    }

    /// <summary>보이는 부품을 몸 좌표로 푼다.</summary>
    internal int Place(int cell, int dir, ReadOnlySpan<Vector3> drift, Vector3 sway, float phase, out int corner, bool live = false, float turn = 0f, int over = -1)
    {
        var view = new View(live ? _live : _cells[cell], dir, Yaw(dir) + turn, Tall, drift, sway, phase);
        int at = 0;
        corner = 0;
        foreach (var p in _parts)
        {
            if ((p.Show[over < 0 || p is FootPart ? cell : over] >> dir & 1) == 0) continue;
            p.Place(view, _points.AsSpan(at, p.Count), _pictures.AsSpan(at, p.Count));
            for (int i = 0; i < p.Tint.Length; i++) _kinds[at + i] = p.Kind | p.Tint[i];
            foreach (var c in p.Corners) _corners[corner++] = at + c;
            at += p.Count;
        }
        return at;
    }

    // ── 이어 가는 자세 ──────────────────────────────────────

    /// <summary>지금 보이는 자세를 붙든다. 다음 <see cref="Follow"/>는 여기서부터 이어 간다.</summary>
    public void Hold()
    {
        _live.Bones.CopyTo(_held.Bones, 0);
        _live.Toe.CopyTo(_held.Toe, 0);
        _held.Body.Blend(_live.Body, _live.Body, 0f);
    }

    /// <summary>붙든 자세에서 이 장의 자세로 옮겨 간다. 팔꿈치와 무릎은 다시 풀어 팔다리의 길이가 그대로이고, 옮겨 딛는 발은 살짝 든다.</summary>
    /// <param name="share">옮겨 간 몫. 0은 붙든 자세, 1은 이 장.</param>
    /// <param name="hit">상체에 겹칠 맞은 자세의 장. 다리와 골반은 하던 걸음을 그대로 걷는다.</param>
    /// <param name="struck">그 몫.</param>
    /// <param name="next">다음 장. 휘두르기처럼 장 사이도 끊기지 않아야 하는 동작은 온몸을, 걷기와 달리기(<paramref name="planted"/>)는 디딘 발만 <paramref name="part"/>만큼 이리로 옮긴다.</param>
    /// <param name="wield">상체에 겹칠, 얼음 검을 든 자세의 장(<see cref="Wield"/>). <paramref name="next"/>를 주는 휘두르기는 팔과 검까지 제 자세가 있으므로 얹지 않는다.</param>
    /// <param name="armed">그 몫.</param>
    /// <param name="then">검을 든 자세가 움직이는 중이면 <paramref name="wield"/>와 <paramref name="between"/>만큼 섞을 다음 장.</param>
    /// <param name="right"><paramref name="next"/>를 주는 동작에서 오른발을 옮길 만큼(몸 좌표의 옆과 앞, <see cref="HeroBlade.Tread"/>).</param>
    /// <param name="left">왼발을 옮길 만큼.</param>
    /// <param name="aim">허리 위를 오른쪽으로 트는 각(라디안). 등을 보이고 쏠 때 지팡이가 겨눈 쪽을 가리키게 한다.</param>
    /// <param name="stride">걷기의 방향별 보폭 보정이나, 돌아서고 쏘는 동안 디딘 발을 땅에 남기는 거리(<see cref="Stay"/>).</param>
    /// <param name="planted">자세는 이 장에 멈춰 두고, 땅을 디딘 발만 <paramref name="next"/> 쪽으로 <paramref name="part"/>만큼 땅과 함께 물러난다. 걷기와 달리기가 쓴다.</param>
    /// <param name="over">골반과 다리만 <paramref name="cell"/>에서 가져오고 나머지는 이 장에서 가져온다. 없으면 -1.</param>
    public void Follow(int cell, float share, int hit = -1, float struck = 0f, int next = -1, float part = 0f, int wield = -1, float armed = 0f, int then = -1, float between = 0f, Vector2 right = default, Vector2 left = default, float aim = 0f, HeroBlend.Stride stride = default, bool planted = false, int over = -1)
    {
        var goal = _cells[cell];
        var (to, body) = (goal.Bones, goal.Body);
        bool jointed = to.Length == Joints;
        if (!jointed) over = -1;
        share = Math.Clamp(share, 0f, 1f);
        if (planted && next >= 0 && part > 0f)
        {
            // 다리뼈가 없는 메시는 장을 끊어 보이기만 한다
            if (jointed)
            {
                Drag(goal, _cells[next].Bones, part);
                to = _between;
            }
        }
        else if (next >= 0 && part > 0f)
        {
            Mix(to, _cells[next].Bones, part, _between, jointed, lag: false, tread: false);
            _betweenBody.Blend(body, _cells[next].Body, part);
            (to, body) = (_between, _betweenBody);
        }
        bool swing = next >= 0 && !planted;
        if (jointed && stride != default)
        {
            Tread(to, stride.Right, stride.Left, dip: stride.Dip);
            to = _trodden;
        }
        else if (jointed && swing && (right != default || left != default))
        {
            Tread(to, new Vector3(right, 0f), new Vector3(left, 0f));
            to = _trodden;
        }
        if (over >= 0)
        {
            var (hips, from) = (to[Hips].At, _cells[over].Bones);
            for (int b = 0; b < Joints; b++) _draped[b] = b is Hips or Foot or Foot + 1 or >= UpperLeg and < Grip ? to[b] : from[b] with { At = from[b].At + hips - from[Hips].At };
            (to, body) = (_draped, Body(cell, over, _drapedBody));
        }
        if (swing) armed = 1f;      // 휘두르는 두 손은 이미 검을 쥐고 있다
        else if (jointed && wield >= 0 && armed > 0f)
        {
            var from = _cells[wield].Bones;
            if (then >= 0 && between > 0f)
            {
                Mix(from, _cells[then].Bones, between, _raised, true, lag: false, tread: false);
                from = _raised;
            }
            Wield(to, from);
            Mix(to, _wield, armed, _armed, true, lag: false, tread: false);
            to = _armed;
        }
        else armed = 0f;
        struck *= 1f - .7f * armed;     // 맞아 움츠러들어도 두 손은 검을 놓지 않는다
        if (jointed && hit >= 0 && struck > 0f)
        {
            var (hips, from) = (to[Hips], _cells[hit].Bones);
            for (int b = 0; b < Joints; b++) _struck[b] = b is Hips or Foot or Foot + 1 or >= UpperLeg and < Grip ? to[b] : Ride(from[b], from[Hips], hips);
            Mix(to, _struck, struck, _aim, true, lag: false);
            to = _aim;
        }
        (_live.Motion, _live.Flip, _live.Look) = (goal.Motion, goal.Flip, over < 0 ? goal.Look : _cells[over].Look);
        if (share >= 1f) to.CopyTo(_live.Bones, 0);
        else Mix(_held.Bones, to, share, _live.Bones, jointed);
        if (jointed && aim != 0f)
        {
            // 손과 지팡이는 어깨를 함께 따라간다. 발과 골반은 발사 자세를 지킨다.
            var bones = _live.Bones;
            var waist = bones[Middle].At;
            var q = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, aim * share);
            for (int i = 0; i < Joints; i++)
            {
                if (i is Hips or Foot or Foot + 1 or >= UpperLeg and < Grip) continue;
                bones[i] = bones[i].Rotate(waist, i == Middle ? Quaternion.CreateFromAxisAngle(Vector3.UnitZ, .5f * aim * share) : q);   // 허리는 골반과 가슴의 가운데
            }
        }
        for (int i = 0; i < 2; i++)
        {
            float toe = next >= 0 && (!planted || Rests(cell, i)) ? float.Lerp(goal.Toe[i], _cells[next].Toe[i], part) : goal.Toe[i];
            _live.Toe[i] = _held.Toe[i] + (toe - _held.Toe[i]) * share;
        }
        _live.Body.Blend(_held.Body, body, share);
        Wear(_live);
    }

    /// <summary>
    /// 걷고 서는 다리 위에 검을 든 상체를 얹는다. 가슴은 검을 든 쪽으로 틀고, 걸음마다 도는 어깨는 3분의 1만 남겨 긴 칼끝이 휘청이지 않게 한다.
    /// 숙인 정도는 하던 동작을 따르고 팔과 지팡이는 그 가슴에 매단다.
    /// </summary>
    private void Wield(Bone[] to, Bone[] from)
    {
        to.CopyTo(_wield, 0);
        float turn = Heading(from[Chest]) - .65f * Heading(to[Chest]);
        _wield[Chest] = Twist(to[Chest], turn);
        _wield[Collar] = Twist(to[Collar], turn);
        _wield[Middle] = Twist(to[Middle], .5f * turn);
        _wield[Neck] = Twist(to[Neck], .35f * turn);
        for (int b = UpperArm; b <= Staff; b++) _wield[b] = Ride(from[b], from[Chest], _wield[Chest]);
        for (int b = UpperLeft; b < UpperLeg; b++) _wield[b] = Ride(from[b], from[Chest], _wield[Chest]);
        _wield[Grip] = Ride(from[Grip], from[Chest], _wield[Chest]);

        static float Heading(in Bone b) => MathF.Atan2(b.Y.X, b.Y.Y);      // 정면에서 오른쪽으로 돈 각
        static Bone Twist(in Bone b, float by)
        {
            var (sin, cos) = MathF.SinCos(by);
            return b with { X = b.X * cos - b.Y * sin, Y = b.X * sin + b.Y * cos };
        }
    }

    /// <summary>이 장에서 그 발(0 오른발, 1 왼발)이 땅을 딛고 있나.</summary>
    public bool Rests(int cell, int side)
    {
        var foot = _cells[cell].Bones[Foot + side];
        return MathF.Min(foot.At.Z, foot.Carry(new Vector3(0f, Ball, 0f)).Z) < .9f;
    }

    /// <summary>몸은 그대로 두고 디딘 발만 다음 장의 자리로 옮긴다. 땅에 붙어 있어 보이고, 뜬 발과 상체는 장마다 끊긴다.</summary>
    private void Drag(Cell from, Bone[] next, float part)
    {
        var a = from.Bones;
        a.CopyTo(_between, 0);
        for (int side = 0; side < 2; side++)
        {
            var (was, will) = (a[Foot + side], next[Foot + side]);
            if (MathF.Min(was.At.Z, was.Carry(new Vector3(0f, Ball, 0f)).Z) >= .9f) continue;
            var q = Quaternion.Slerp(Spin(was), Spin(will), part);
            var foot = new Bone(Vector3.Lerp(was.At, will.At, part), Vector3.Transform(Vector3.UnitX, q), Vector3.Transform(Vector3.UnitY, q), Vector3.Transform(Vector3.UnitZ, q));
            _between[Foot + side] = foot;
            Bend(a, a, 1f, _between, Hips, UpperLeg + side, LowerLeg + side, was.At + was.Z * Ankle, foot.At + foot.Z * Ankle);
        }
    }

    /// <summary>두 발을 바닥에서 옮기고 무릎을 다시 푼다.</summary>
    private void Tread(Bone[] from, Vector3 right, Vector3 left, float dip = 0f)
    {
        from.CopyTo(_trodden, 0);
        if (dip > 0f)
        {
            for (int i = 0; i < Joints; i++)
                if (i is not (Foot or Foot + 1))
                    _trodden[i] = from[i] with { At = from[i].At - Vector3.UnitZ * dip };
        }
        for (int side = 0; side < 2; side++)
        {
            var foot = from[Foot + side];
            var step = side == 0 ? right : left;
            var moved = foot with { At = foot.At + step };
            _trodden[Foot + side] = moved;
            // 발을 멀리 내밀 때도 무릎이 뒤로 꺾이지 않게 굽힘 기준점을 허벅지 길이만큼 따라 보낸다.
            if (dip > 0f)
            {
                int knee = LowerLeg + side;
                var shift = (step + Vector3.UnitZ * dip) * .45f;
                _trodden[knee] = _trodden[knee] with { At = _trodden[knee].At + shift };
            }
            Bend(from, from, 1f, _trodden, Hips, UpperLeg + side, LowerLeg + side, foot.At + foot.Z * Ankle, moved.At + moved.Z * Ankle);
        }
    }

    /// <summary>한 뼈에 매달린 것을 다른 뼈로 옮겨 단다.</summary>
    private static Bone Ride(Bone b, Bone from, Bone to)
    {
        Vector3 Way(Vector3 v) => to.X * Vector3.Dot(v, from.X) + to.Y * Vector3.Dot(v, from.Y) + to.Z * Vector3.Dot(v, from.Z);
        return new Bone(to.At + Way(b.At - from.At), Way(b.X), Way(b.Y), Way(b.Z));
    }

    private static Vector3 Within(in Bone b, Vector3 at) => new(Vector3.Dot(at - b.At, b.X), Vector3.Dot(at - b.At, b.Y), Vector3.Dot(at - b.At, b.Z));
    private static Quaternion Spin(in Bone b) => Quaternion.CreateFromRotationMatrix(new Matrix4x4(b.X.X, b.X.Y, b.X.Z, 0f, b.Y.X, b.Y.Y, b.Y.Z, 0f, b.Z.X, b.Z.Y, b.Z.Z, 0f, 0f, 0f, 0f, 1f));

    private static void Mix(Bone[] a, Bone[] b, float t, Bone[] to, bool jointed, bool lag = true, bool tread = true)
    {
        for (int i = 0; i < b.Length; i++)
        {
            float k = When(i);
            var q = Quaternion.Slerp(Spin(a[i]), Spin(b[i]), k);
            to[i] = new Bone(Vector3.Lerp(a[i].At, b[i].At, k), Vector3.Transform(Vector3.UnitX, q), Vector3.Transform(Vector3.UnitY, q), Vector3.Transform(Vector3.UnitZ, q));
        }
        if (!jointed) return;
        // 등뼈는 골반부터 차례로 올려 세운다. 마디마다 도는 때가 달라도 사이가 벌어지지 않는다
        for (int i = 0; i < Spine.Length - 1; i++) Seat(Spine[i], Spine[i + 1]);
        Seat(Middle, Collar);
        // 지팡이는 쥔 자리에서 돈다
        float late = When(Grip), grip = (a[Grip].At - a[Staff].At).Length() * (1f - late) + (b[Grip].At - b[Staff].At).Length() * late;
        to[Staff] = to[Staff] with { At = to[Grip].At - to[Staff].Z * grip };
        for (int side = 0; side < 2; side++)
        {
            var (foot, was, will) = (to[Foot + side], a[Foot + side].At, b[Foot + side]);
            float far = new Vector2(will.At.X - was.X, will.At.Y - was.Y).Length(), low = 1f - Math.Clamp(MathF.Max(was.Z, will.At.Z) / 6f, 0f, 1f);
            float up = tread ? low * MathF.Min(.22f * far, 4.5f) * MathF.Sin(MathF.PI * t) : 0f;
            up = MathF.Max(up, -MathF.Min(foot.At.Z + 7f * foot.Y.Z, foot.At.Z - 3.4f * foot.Y.Z));     // 볼과 뒤꿈치는 땅을 파고들지 않는다
            to[Foot + side] = foot with { At = foot.At + new Vector3(0f, 0f, up) };
            Bend(a, b, t, to, Hips, UpperLeg + side, LowerLeg + side, will.At + will.Z * Ankle, to[Foot + side].At + foot.Z * Ankle);
            int arm = side == 0 ? UpperArm : UpperLeft;
            Bend(a, b, late, to, Chest, arm, arm + 1, b[arm + 2].At, to[arm + 2].At);
        }

        void Seat(int on, int bone) => to[bone] = to[bone] with { At = to[on].Carry(Vector3.Lerp(Within(a[on], a[bone].At), Within(b[on], b[bone].At), When(bone))) };
        float When(int bone) => jointed && lag ? Late(bone, t) : t;
    }

    /// <summary>골반과 다리가 먼저 가고 가슴과 팔, 머리가 차례로 따라간다. 모두 같은 때에 돌면 허리가 없는 통나무처럼 보인다.</summary>
    private static float Late(int bone, float t) => bone switch
    {
        Hips or Foot or Foot + 1 or UpperLeg or UpperLeg + 1 or LowerLeg or LowerLeg + 1 => t,
        Middle => MathF.Pow(t, 1.2f),
        Neck or Head => MathF.Pow(t, 1.9f),
        _ => MathF.Pow(t, 1.5f),
    };

    /// <summary>두 마디를 다시 푼다: 뿌리는 몸에 붙이고, 끝은 제자리에 두고, 마디의 길이를 지킨다.</summary>
    /// <param name="tip">다음 자세(<paramref name="b"/>)에서 끝의 자리. 아랫마디의 길이를 잰다.</param>
    private static void Bend(Bone[] a, Bone[] b, float t, Bone[] to, int body, int upper, int lower, Vector3 tip, Vector3 end)
    {
        var root = to[body].Carry(Vector3.Lerp(Within(a[body], a[upper].At), Within(b[body], b[upper].At), t));
        float first = (b[upper].At - b[lower].At).Length(), second = (b[lower].At - tip).Length();
        var way = end - root;
        float far = Math.Clamp(way.Length(), MathF.Abs(first - second) + .01f, first + second - .01f);
        way = Unit(way);
        var pole = to[lower].At - root;
        pole -= way * Vector3.Dot(pole, way);
        if (pole.Length() < .05f) pole = to[body].Y - way * Vector3.Dot(to[body].Y, way);
        float along = (first * first - second * second + far * far) / (2f * far);
        var joint = root + way * along + Unit(pole) * MathF.Sqrt(MathF.Max(0f, first * first - along * along));
        to[upper] = Aim(to[upper], root, root - joint);
        to[lower] = Aim(to[lower], joint, joint - end);
    }

    /// <summary>뼈가 이쪽으로 뻗게 가장 짧은 길로 돌린다.</summary>
    private static Bone Aim(Bone b, Vector3 at, Vector3 axis)
    {
        axis = Unit(axis);
        var q = Quaternion.Normalize(new Quaternion(Vector3.Cross(b.Z, axis), 1f + Vector3.Dot(b.Z, axis) + 1e-6f));
        return new Bone(at, Vector3.Transform(b.X, q), Vector3.Transform(b.Y, q), Vector3.Transform(b.Z, q));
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
            {
                float left = 1f - HeroBlade.Swallowed(view.Cell.Iced, row.X);
                foreach (var t in _across) at[i++] = foot + way * row.X + (side * (row.Y + row.Z * t) + near * (.55f * MathF.Sqrt(MathF.Max(0f, 1f - t * t)))) * left;
            }
        }
    }

    /// <summary>발. 뒤꿈치를 들어도 발가락은 땅에 붙고, 화면에 보이는 위아래 끝이 장화 그림의 위아래 끝에 온다.</summary>
    private sealed class FootPart : Part
    {
        private const int Bands = 24;
        private const float Ball = 7f;          // 발목에서 볼까지
        private readonly int _side;             // 0 = 오른발
        private readonly bool _pinned;          // 옆모습: 그림이 발에 붙어 함께 돈다. 화면에 맞추면 뒤꿈치를 들어 선 발에서 뭉개진다
        private readonly Vector3[] _rest;
        private readonly Vector3[] _picture;    // 그림의 세로줄마다: 가로 자리, 위 끝, 아래 끝

        public FootPart(BinaryReader r, int count)
        {
            int kind = r.ReadByte();
            (_side, _pinned, _rest, _picture) = (kind & 1, (kind & 2) != 0, Many<Vector3>(r, count), Many<Vector3>(r, 64));
        }

        public override void Place(in View view, Span<Vector3> at, Span<Vector2> uv)
        {
            var bone = view.Cell.Bones[Foot + _side];
            float toe = view.Cell.Toe[_side], left = float.MaxValue, right = float.MinValue;
            var up = Vector3.Cross(view.Eye, view.Right);
            bool flip = (view.Cell.Flip[_side] >> view.Dir & 1) != 0;
            for (int i = 0; i < at.Length; i++)
            {
                var p = _rest[i];
                var own = new Vector2(flip ? -p.Y : p.Y, (flip ? -.5f : .5f) * p.X - .97f * p.Z);      // 평평히 디딘 발을 이 카메라로 본 자리
                if (toe > .0088f)
                {
                    var (sin, cos) = MathF.SinCos(toe * Smooth(Ball - 1.4f, Ball + 1.2f, p.Y));
                    var (y, z) = (p.Y - Ball, p.Z - .5f);
                    p = new Vector3(p.X, Ball + y * cos - z * sin, .5f + y * sin + z * cos);
                }
                at[i] = bone.Carry(p);
                var seen = view.Stretch(at[i]);
                uv[i] = _pinned ? own : new Vector2(Vector3.Dot(seen, view.Right), -Vector3.Dot(seen, up));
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
