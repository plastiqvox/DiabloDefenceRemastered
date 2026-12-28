using System.IO.Compression;
using System.Runtime.InteropServices;

namespace DiabloDefenceRemastered.Core.Art;

/// <summary>
/// 이셀라의 3D 몸(<c>own/bosses/isella.flesh</c>, 2026-12-28). <see cref="IsellaBody"/> 의 장마다 자세 하나를 담는다.
/// 몸통·팔다리·활은 돌려 볼 수 있는 입체이고, 천·머리채·얼굴·뼈팔은 원화에서 오린 그림을 뼈대와 천 가닥에 묶어 움직인다(<see cref="Layers"/>). 오린 그림은 방향마다 따로 있어 자리도 방향마다 다르다.
/// 여기에는 변하지 않는 자료만 있다. 지금 자세는 <see cref="IsellaPose"/> 가 푼다. 굽는 법은 tools/UnitScalePack README "이셀라의 3D 몸".
/// </summary>
public sealed class IsellaMesh
{
    public const string File = "own/bosses/isella.flesh", SkinFile = "own/bosses/isella.skins";
    public const int Directions = 8;
    /// <summary>오린 그림의 겹: 망토, 허리 아래, 머리채, 머리, 뼈팔 위아래, 늘어뜨린 손, 크게 휘날리는 머리채.</summary>
    public const int Layers = 8;
    /// <summary>앞의 겹은 방향마다 그림이 있고, 이 겹부터는 모든 방향이 한 그림을 쓴다.</summary>
    public const int SharedFrom = 4;
    /// <summary>몸의 한 단위가 월드 px 로 몇인지.</summary>
    public const float Size = .97f;
    /// <summary>자리를 적은 눈금(몸의 단위).</summary>
    internal const float Step = .02f;
    internal const byte Hidden = 255, Hand = 2;
    private const uint Magic = 0x3159444C;   // "LDY1"

    /// <summary>오린 그림 하나. 자리의 범위와 면 꼭짓점의 범위(<see cref="CutFacets"/>).</summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly record struct Cut(int At, int Points, int From, int Corners);

    /// <summary>푸는 점, 그리는 점(그림이 갈라지는 자리에서 겹친다), 구운 자세, 오린 그림의 점.</summary>
    public int Points { get; private init; }
    public int Shown { get; private init; }
    public int Poses { get; private init; }
    public int CutPoints { get; private init; }
    /// <summary>방향마다 다른 살결, 함께 쓰는 치마 가닥, 활시위와 화살의 면 꼭짓점 수.</summary>
    public IReadOnlyList<int> Corners { get; private init; } = [];
    public ushort[] Facets { get; private init; } = [];
    /// <summary>오린 그림의 면. 번호는 <see cref="Shown"/> 뒤로 이어진다.</summary>
    public ushort[] CutFacets { get; private init; } = [];
    public ushort[] Source { get; private init; } = [];
    /// <summary>그림 자리(0..1 을 65535 로). 그리는 점 뒤에 오린 그림의 점이 이어진다.</summary>
    public ushort[] Pictures { get; private init; } = [];
    /// <summary>겹 × 그림 방향.</summary>
    public Cut[] Cuts { get; private init; } = [];
    internal byte[] Back { get; private init; } = [];
    internal byte[] Parts { get; private init; } = [];
    internal Vector3[] Views { get; private init; } = [];
    internal byte[] Table { get; private init; } = [];
    internal short[] Bodies { get; private init; } = [];
    internal short[] Sheets { get; private init; } = [];

    public static IsellaMesh Read(Stream packed)
    {
        using var brotli = new BrotliStream(packed, CompressionMode.Decompress);
        using var memory = new MemoryStream(32 << 20);
        brotli.CopyTo(memory);
        ReadOnlySpan<byte> rest = memory.GetBuffer().AsSpan(0, (int)memory.Length);
        if (rest.Length < 44 || MemoryMarshal.Read<uint>(rest) != Magic) throw new InvalidDataException("이셀라의 몸 파일이 아니다");
        rest = rest[4..];
        var head = Take<int>(ref rest, 10);
        int points = head[0], shown = head[1], poses = head[2], corners = head[3] + head[4] + head[5], sheet = head[6];
        if (head[7] != Layers * Directions || head[9] != Layers) throw new InvalidDataException($"이셀라의 오린 그림 {head[7]}장, {head[9]}겹");
        var source = Take<ushort>(ref rest, shown);
        var pictures = Take<ushort>(ref rest, shown * 2);
        var facets = Take<ushort>(ref rest, corners);
        var back = Take<byte>(ref rest, points);
        var parts = Take<byte>(ref rest, points);
        var views = Take<Vector3>(ref rest, Directions * 3);
        var cuts = Take<Cut>(ref rest, Layers * Directions);
        pictures = [.. pictures, .. Take<ushort>(ref rest, sheet * 2)];
        var made = new IsellaMesh
        {
            Points = points, Shown = shown, Poses = poses, CutPoints = sheet, Corners = [head[3], head[4], head[5]], Source = source, Pictures = pictures, Facets = facets, Back = back, Parts = parts,
            Views = views, Cuts = cuts, CutFacets = Take<ushort>(ref rest, head[8]), Table = Take<byte>(ref rest, poses * Directions * Layers),
            Bodies = Moving(ref rest, poses, points), Sheets = Moving(ref rest, poses, sheet),
        };
        if (rest.Length != 0) throw new InvalidDataException($"이셀라의 몸 파일이 {rest.Length}바이트 남는다");
        return made;

        static T[] Take<T>(ref ReadOnlySpan<byte> from, int count) where T : unmanaged
        {
            int size = count * Marshal.SizeOf<T>();
            var taken = new T[count];
            from[..size].CopyTo(MemoryMarshal.AsBytes(taken.AsSpan()));
            from = from[size..];
            return taken;
        }

        // 축마다 장 순서로, 앞 장과의 차이를 부호가 끝에 오게 접어 바이트 자리별로 모아 적었다. 장마다 x·y·z 가 이어지게 푼다.
        static short[] Moving(ref ReadOnlySpan<byte> from, int poses, int points)
        {
            int count = poses * points * 3;
            ReadOnlySpan<byte> low = from[..count], high = from.Slice(count, count);
            from = from[(count * 2)..];
            var to = new short[count];
            for (int axis = 0, i = 0; axis < 3; axis++)
                for (int pose = 0; pose < poses; pose++)
                    for (int p = 0; p < points; p++, i++)
                    {
                        int folded = low[i] | high[i] << 8, at = (pose * points + p) * 3 + axis;
                        to[at] = (short)((folded >> 1 ^ -(folded & 1)) + (pose == 0 ? 0 : to[at - points * 3]));
                    }
            return to;
        }
    }
}

/// <summary>지금 보이는 이셀라의 자세 하나. 장이나 방향이 바뀔 때만 푼다.</summary>
public sealed class IsellaPose(IsellaMesh mesh)
{
    // 화면 오른쪽, 위, 보는 이 쪽. 손의 밝기만 여기서 정하고 나머지는 원화의 명암을 그대로 쓴다.
    private static readonly Vector3 Sun = new(-.374f, .366f, .852f), Sky = new(0f, .8660254f, .5f);
    private readonly Vector3[] _at = new Vector3[mesh.Points], _normal = new Vector3[mesh.Points], _place = new Vector3[mesh.Shown + mesh.CutPoints];
    private readonly float[] _glow = [.. Enumerable.Repeat(1f, mesh.Shown + mesh.CutPoints)];
    private int _frame = -1, _direction;
    private IsellaBody.Sway _kick;

    /// <summary>그리는 점의 자리(발에서 잰 월드 px: 화면 오른쪽, 위, 보는 이 쪽)와 밝기. 뒤쪽은 오린 그림의 점이다.</summary>
    public ReadOnlySpan<Vector3> Place => _place;
    public ReadOnlySpan<float> Glow => _glow;

    /// <summary>이 겹에 쓸 그림의 방향. 그리지 않으면 -1. 몸이 돌면 옆 방향의 그림을 쓴다.</summary>
    public int Picture(int layer)
    {
        byte at = mesh.Table[(_frame * IsellaMesh.Directions + _direction) * IsellaMesh.Layers + layer];
        return at == IsellaMesh.Hidden ? -1 : at;
    }

    /// <summary>자세를 푼다. 장과 방향이 그대로면 아무것도 하지 않고 거짓을 돌려준다.</summary>
    /// <param name="frame">몇 번째 장(<see cref="IsellaBody.Frame"/>).</param>
    /// <param name="kick">연사의 반동(<see cref="IsellaBody.Kick"/>).</param>
    public bool Solve(int frame, int direction, IsellaBody.Sway kick = default)
    {
        if (frame == _frame && direction == _direction && kick == _kick) return false;
        (_frame, _direction, _kick) = (frame, direction, kick);
        Vector3 right = mesh.Views[direction * 3], up = mesh.Views[direction * 3 + 1], near = mesh.Views[direction * 3 + 2];
        var from = mesh.Bodies.AsSpan(frame * mesh.Points * 3, mesh.Points * 3);
        for (int i = 0; i < _at.Length; i++)
        {
            var p = new Vector3(from[i * 3], from[i * 3 + 1], from[i * 3 + 2]) * IsellaMesh.Step;
            if (!kick.Still) p += IsellaBody.Recoil(p, kick);
            // 다리와 허리 아래는 조금 뒤로 물려 팔과 활에 가린다.
            _at[i] = new Vector3(Vector3.Dot(p, right), Vector3.Dot(p, up), Vector3.Dot(p, near) - mesh.Back[i] * .1f) * IsellaMesh.Size;
        }
        Array.Clear(_normal);
        for (int i = 0; i < mesh.Facets.Length; i += 3)
        {
            int a = mesh.Source[mesh.Facets[i]], b = mesh.Source[mesh.Facets[i + 1]], c = mesh.Source[mesh.Facets[i + 2]];
            if (mesh.Parts[a] != IsellaMesh.Hand) continue;
            var face = Vector3.Cross(_at[b] - _at[a], _at[c] - _at[a]);
            _normal[a] += face;
            _normal[b] += face;
            _normal[c] += face;
        }
        for (int i = 0; i < mesh.Shown; i++)
        {
            int p = mesh.Source[i];
            _place[i] = _at[p];
            if (mesh.Parts[p] != IsellaMesh.Hand) continue;
            var n = _normal[p] / (_normal[p].Length() + 1e-9f);
            _glow[i] = .34f + .86f * MathF.Max(0f, Vector3.Dot(n, Sun)) + .12f * MathF.Max(0f, Vector3.Dot(n, Sky));
        }
        var sheets = mesh.Sheets.AsSpan(frame * mesh.CutPoints * 3, mesh.CutPoints * 3);
        for (int i = 0; i < mesh.CutPoints; i++)
        {
            var p = new Vector3(sheets[i * 3], sheets[i * 3 + 1], sheets[i * 3 + 2]) * IsellaMesh.Step;
            if (!kick.Still)
            {
                // 오린 그림은 화면 자리로 적혀 있다. 몸 좌표를 되짚어 몸과 같은 만큼 민다.
                var back = IsellaBody.Recoil((right * p.X + up * p.Y + near * p.Z) / IsellaMesh.Size, kick);
                p += new Vector3(Vector3.Dot(back, right), Vector3.Dot(back, up), Vector3.Dot(back, near)) * IsellaMesh.Size;
            }
            _place[mesh.Shown + i] = p;
        }
        return true;
    }

    /// <summary>이 자세에서 그리는 것이 덮는 자리.</summary>
    public (Vector2 Low, Vector2 High) Bounds()
    {
        var (low, high) = (new Vector2(float.MaxValue), new Vector2(float.MinValue));
        Cover(_place.AsSpan(0, mesh.Shown));
        for (int layer = 0; layer < IsellaMesh.Layers; layer++)
            if (Picture(layer) is >= 0 and var side && mesh.Cuts[layer * IsellaMesh.Directions + side] is var cut) Cover(_place.AsSpan(mesh.Shown + cut.At, cut.Points));
        return (low, high);

        void Cover(ReadOnlySpan<Vector3> points)
        {
            foreach (var p in points) (low, high) = (Vector2.Min(low, new Vector2(p.X, p.Y)), Vector2.Max(high, new Vector2(p.X, p.Y)));
        }
    }
}
