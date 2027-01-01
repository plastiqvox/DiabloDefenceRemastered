using System.IO.Compression;
using System.Runtime.InteropServices;

namespace DiabloDefenceRemastered.Core.Art;

/// <summary>
/// 이셀라의 3D 몸(<c>own/bosses/isella.rig</c>, 2026-12-31). 몸은 하나의 입체이고 <see cref="IsellaBody"/> 의 장마다 뼈의 틀만 담는다. 점마다 여덟 방향에서 본 원화의 색이 있어 방향이 바뀌면 그 방향의 붓질을 쓴다.
/// 고개·턱·반가면은 가슴에 얹힌 곧은 자세로만 들어 있고, 꺾이고 흔들리는 것과 망토·치마·머리카락·사슬은 <see cref="IsellaRags"/> 가 푼다.
/// 여기에는 변하지 않는 자료만 있다. 자리는 몸 좌표(자기 오른쪽, 앞, 위)다. 굽는 법은 tools/UnitScalePack README "이셀라의 3D 몸".
/// </summary>
public sealed class IsellaRig
{
    public const string File = "own/bosses/isella.rig", SkinFile = "own/bosses/isella.skins", PaintFile = "own/bosses/isella.paint";
    public const int Directions = 8;
    /// <summary>몸의 한 단위가 월드 px 로 몇인지.</summary>
    public const float Size = .97f;
    /// <summary>그림 넷: 망토, 치마, 머리카락, 쇠붙이와 뼈(가로로 네 칸).</summary>
    public const int Skins = 4, HairSkin = 2, MetalSkin = 3;
    /// <summary>따로 부르는 뼈.</summary>
    public const int Hip = 0, Chest = 2, Neck = 3, Head = 6, Jaw = 7, Mask = 8, Bow = 32, Arrow = 41, Arrows = 5;
    /// <summary>화살의 틀에서 잰 촉의 자리.</summary>
    public const float ArrowHead = 40f;
    private const uint Magic = 0x334C5349;   // "ISL3"

    /// <summary>한 장의 표정: 눈불의 세기, 시위를 쥐었는지, 가슴에서 본 얼굴의 돌림(라디안), 시위가 꺾이는 자리.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly record struct Moment(float Glow, float Held, float Yaw, Vector3 Nock);
    /// <summary>뼈 둘에 걸린 자리. 활의 두 끝이다.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly record struct Mark(Vector3 At, float A, float B, float Much);
    /// <summary>천의 두 점을 잇는 끈. <paramref name="Soft"/> 가 클수록 무르다.</summary>
    public readonly record struct Tie(int A, int B, float Length, float Soft);
    /// <summary>천 한 장. 푸는 격자와 그리는 격자의 줄·칸, 한 바퀴 돌아 닫혔는지, 그림 자리의 첫 번호.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly record struct Sheet(int Skin, int First, int Rows, int Columns, int FineRows, int FineColumns, int Closed, int Picture);
    /// <summary>머리카락 한 가닥: 첫 점, 점의 수, 그림의 왼쪽·오른쪽·위·아래, 폭, 밝기.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly record struct Lock(float First, float Count, float Left, float Right, float Top, float Bottom, float Width, float Shade);
    /// <summary>사슬 하나: 첫 점, 점의 수, 장식의 첫 꼭짓점과 수, 끝에 장식이 달렸는지.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly record struct Chain(int First, int Count, int Vertex, int Vertices, int Ended);
    /// <summary>천이 부딪히는 몸의 마디. <paramref name="Who"/> 는 막는 무리의 비트다.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly record struct Limb(float Bone, Vector3 A, Vector3 B, float R, float Who);

    public int Bones { get; private init; }
    public int Poses { get; private init; }
    public int Points { get; private init; }
    /// <summary>쉬는 자세의 뼈와 그 역, 먹선을 고르는 부품 번호, 뼈에 붙은 살이 쉬는 자세에서 차지하는 상자.</summary>
    public KnightBone[] Rest { get; private init; } = [];
    internal KnightBone[] Back { get; private init; } = [];
    public byte[] Parts { get; private init; } = [];
    public (Vector3 Low, Vector3 High)[] Boxes { get; private init; } = [];
    internal KnightBone[] Frames { get; private init; } = [];
    public Moment[] Moments { get; private init; } = [];
    public Vector3 Nail { get; private init; }
    public Vector3 JawAt { get; private init; }
    public Mark[] Marks { get; private init; } = [];

    /// <summary>몸의 점: 쉬는 자리, 뼈 둘과 둘째 뼈의 몫, 종류(1 은 눈불), 방향마다의 색(방향 → 빨강·초록·파랑 → 점).</summary>
    public Vector3[] At { get; private init; } = [];
    public byte[] BoneA { get; private init; } = [];
    public byte[] BoneB { get; private init; } = [];
    public byte[] Much { get; private init; } = [];
    public byte[] Kinds { get; private init; } = [];
    public byte[] Colors { get; private init; } = [];
    public int[] Facets { get; private init; } = [];

    /// <summary>물리로 푸는 점: 쉬는 자리, 매달린 뼈, 매단 점인지, 무리(0 망토 1 치마 2 머리카락 3 사슬), 보이는 몸을 바로 따라가는 몫.</summary>
    public Vector3[] Threads { get; private init; } = [];
    public byte[] Hung { get; private init; } = [];
    public byte[] Pinned { get; private init; } = [];
    public byte[] Groups { get; private init; } = [];
    public float[] Follow { get; private init; } = [];
    public Tie[] Ties { get; private init; } = [];
    public Sheet[] Sheets { get; private init; } = [];
    public Vector2[] Pictures { get; private init; } = [];
    public Lock[] Locks { get; private init; } = [];
    public Chain[] Chains { get; private init; } = [];
    /// <summary>사슬 고리와 뼈 장식의 꼭짓점(마디의 틀에서 잰 자리와 결), 그림 자리, 붙은 마디.</summary>
    public Vector3[] Charms { get; private init; } = [];
    public Vector3[] CharmFaces { get; private init; } = [];
    public Vector2[] CharmPictures { get; private init; } = [];
    public int[] CharmLinks { get; private init; } = [];
    public int[] CharmFacets { get; private init; } = [];
    public Limb[] Limbs { get; private init; } = [];

    public static IsellaRig Read(Stream packed)
    {
        using var brotli = new BrotliStream(packed, CompressionMode.Decompress);
        using var memory = new MemoryStream(12 << 20);
        brotli.CopyTo(memory);
        ReadOnlySpan<byte> rest = memory.GetBuffer().AsSpan(0, (int)memory.Length);
        if (rest.Length < 64 || MemoryMarshal.Read<uint>(rest) != Magic) throw new InvalidDataException("이셀라의 몸 파일이 아니다");
        var head = Take<int>(ref rest, 16);
        int bones = head[1], poses = head[2], points = head[3], corners = head[4], threads = head[5], ties = head[6];
        var still = Array.ConvertAll(Take<Columns>(ref rest, bones), c => c.Bone);
        var parts = Take<byte>(ref rest, bones);
        var turns = Take<short>(ref rest, poses * bones * 9);
        var places = Take<short>(ref rest, poses * bones * 3);
        var frames = new KnightBone[poses * bones];
        for (int i = 0; i < frames.Length; i++)
        {
            var r = turns.AsSpan(i * 9, 9);
            var t = places.AsSpan(i * 3, 3);
            frames[i] = new(new Vector3(r[0], r[1], r[2]) / 16000f, new Vector3(r[3], r[4], r[5]) / 16000f, new Vector3(r[6], r[7], r[8]) / 16000f, new Vector3(t[0], t[1], t[2]) / 100f);
        }
        var moments = Take<Moment>(ref rest, poses);
        var pivots = Take<Vector3>(ref rest, 2);
        var marks = Take<Mark>(ref rest, head[14]);
        var at = Places(ref rest, points);
        byte[] a = Take<byte>(ref rest, points), b = Take<byte>(ref rest, points), much = Take<byte>(ref rest, points), kinds = Take<byte>(ref rest, points);
        var colors = Take<byte>(ref rest, Directions * 3 * points);
        for (int i = 0; i < colors.Length; i++)
            if (i >= 3 * points) colors[i] += colors[i - 3 * points];          // 뒤의 방향은 앞 방향과의 차이다
            else if (i % points > 0) colors[i] += colors[i - 1];
        var made = new IsellaRig
        {
            Bones = bones, Poses = poses, Points = points, Rest = still, Back = Array.ConvertAll(still, Inverse), Parts = parts, Boxes = Cover(bones, at, a, b, much), Frames = frames, Moments = moments,
            Nail = pivots[0], JawAt = pivots[1], Marks = marks, At = at, BoneA = a, BoneB = b, Much = much, Kinds = kinds, Colors = colors, Facets = Numbers(ref rest, corners),
            Threads = Take<Vector3>(ref rest, threads), Hung = Take<byte>(ref rest, threads), Pinned = Take<byte>(ref rest, threads), Groups = Take<byte>(ref rest, threads), Follow = Take<float>(ref rest, threads),
            Ties = Array.ConvertAll(Take<Vector4>(ref rest, ties), v => new Tie((int)v.X, (int)v.Y, v.Z, v.W)), Sheets = Take<Sheet>(ref rest, head[7]), Pictures = Take<Vector2>(ref rest, head[8]),
            Locks = Take<Lock>(ref rest, head[9]), Chains = Take<Chain>(ref rest, head[10]), Charms = Take<Vector3>(ref rest, head[11]), CharmFaces = Take<Vector3>(ref rest, head[11]), CharmPictures = Take<Vector2>(ref rest, head[11]),
            CharmLinks = Take<int>(ref rest, head[11]), CharmFacets = Take<int>(ref rest, head[12]), Limbs = Take<Limb>(ref rest, head[13]),
        };
        if (rest.Length != 0) throw new InvalidDataException($"이셀라의 몸 파일이 {rest.Length}바이트 남는다");
        return made;
    }

    /// <summary>한 장의 뼈의 틀(몸 좌표).</summary>
    public ReadOnlySpan<KnightBone> Frame(int frame) => Frames.AsSpan(frame * Bones, Bones);

    /// <summary>쉬는 자리의 점을 지금 자리로 옮기는 틀.</summary>
    public KnightBone Skin(int bone, in KnightBone now) => now * Back[bone];

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct Columns
    {
        private readonly Vector3 _x, _y, _z, _t;
        public KnightBone Bone => new(_x, _y, _z, _t);
    }

    private static KnightBone Inverse(KnightBone b)
    {
        var turn = b.Transposed;
        return new(turn.X, turn.Y, turn.Z, -turn.Turn(b.T));
    }

    private static (Vector3, Vector3)[] Cover(int bones, Vector3[] at, byte[] a, byte[] b, byte[] much)
    {
        var boxes = new (Vector3 Low, Vector3 High)[bones];
        Array.Fill(boxes, (new Vector3(float.MaxValue), new Vector3(float.MinValue)));
        for (int i = 0; i < at.Length; i++)
        {
            Add(a[i], at[i]);
            if (much[i] > 0) Add(b[i], at[i]);
        }
        return boxes;

        void Add(int bone, Vector3 p) => boxes[bone] = (Vector3.Min(boxes[bone].Low, p), Vector3.Max(boxes[bone].High, p));
    }

    private static T[] Take<T>(ref ReadOnlySpan<byte> from, int count) where T : unmanaged
    {
        int size = count * Marshal.SizeOf<T>();
        var taken = new T[count];
        from[..size].CopyTo(MemoryMarshal.AsBytes(taken.AsSpan()));
        from = from[size..];
        return taken;
    }

    // 축마다 이어 적고 아래 바이트와 위 바이트를 따로 모았다.
    private static Vector3[] Places(ref ReadOnlySpan<byte> from, int points)
    {
        int count = points * 3;
        ReadOnlySpan<byte> low = from[..count], high = from.Slice(count, count);
        from = from[(count * 2)..];
        var to = new Vector3[points];
        for (int i = 0; i < points; i++) to[i] = new Vector3(One(low, high, i), One(low, high, i + points), One(low, high, i + points * 2)) / 250f;
        return to;

        static short One(ReadOnlySpan<byte> low, ReadOnlySpan<byte> high, int i) => (short)(low[i] | high[i] << 8);
    }

    // 앞 번호와의 차이를 부호가 끝에 오게 접어 바이트 자리별로 모았다.
    private static int[] Numbers(ref ReadOnlySpan<byte> from, int count)
    {
        var to = new int[count];
        for (int i = 0, last = 0; i < count; i++)
        {
            uint folded = from[i] | (uint)from[i + count] << 8 | (uint)from[i + count * 2] << 16 | (uint)from[i + count * 3] << 24;
            to[i] = last += (int)(folded >> 1) ^ -(int)(folded & 1);
        }
        from = from[(count * 4)..];
        return to;
    }
}
