using System.Runtime.InteropServices;

namespace DiabloDefenceRemastered.Core.Art;

/// <summary>
/// 물리로 푼 점(<see cref="IsellaRags"/>)을 그릴 면으로 편다: 천은 두 방향으로 매끈하게 잇고, 머리카락은 보는 이를 향한 띠로, 사슬은 마디마다 고리와 뼈 장식을 세운다.
/// 그림에 원화의 붓질이 이미 들어 있어 밝기만 얕게 준다.
/// </summary>
public sealed class IsellaWeave
{
    /// <summary>그리는 꼭짓점: 발에서 잰 자리(화면 오른쪽, 위, 보는 이 쪽, 월드 px), 그림 자리, 밝기, 부품 번호.</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct Corner
    {
        public Vector3 At;
        public Vector2 UV;
        public float Glow, Part;
    }

    private const int Smooth = 2;                      // 머리카락의 두 점 사이를 나누는 수
    private const float Lift = .8660254f;
    private static readonly Vector3 Sun = Vector3.Normalize(new(-.46f, .52f, .72f));   // 화면 오른쪽, 위, 보는 이 쪽. 원화의 해와 같다
    private const float StringWidth = .34f;

    private readonly IsellaRig _rig;
    private readonly int[] _firstOfSheet, _firstOfLock;
    private readonly int _charms, _string;
    private readonly float[] _outward;                 // 천의 겉이 어느 쪽인지
    private readonly (int I, Vector4 W)[][] _rows, _columns;
    private readonly Vector3[] _wide, _fine;

    /// <summary>꼭짓점의 수, 면, 그림마다 쓰는 면 꼭짓점의 범위(<see cref="IsellaRig.Skins"/>).</summary>
    public int Points { get; }
    public ushort[] Facets { get; }
    public (int From, int Count)[] Parts { get; }

    public IsellaWeave(IsellaRig rig)
    {
        _rig = rig;
        var facets = new List<ushort>();
        var parts = new (int, int)[IsellaRig.Skins];
        int at = 0;
        _firstOfSheet = new int[rig.Sheets.Length];
        _rows = new (int, Vector4)[rig.Sheets.Length][];
        _columns = new (int, Vector4)[rig.Sheets.Length][];
        for (int s = 0; s < rig.Sheets.Length; s++)
        {
            var sheet = rig.Sheets[s];
            _firstOfSheet[s] = at;
            (_rows[s], _columns[s]) = (Stops(sheet.Rows - 1, sheet.FineRows), Stops(sheet.Columns - 1, sheet.FineColumns));
            int from = facets.Count, w = sheet.FineColumns + 1;
            for (int r = 0; r < sheet.FineRows; r++)
                for (int c = 0; c < sheet.FineColumns; c++)
                {
                    int k = at + r * w + c;
                    facets.AddRange([(ushort)k, (ushort)(k + 1), (ushort)(k + w), (ushort)(k + 1), (ushort)(k + w + 1), (ushort)(k + w)]);
                }
            parts[sheet.Skin] = (from, facets.Count - from);
            at += w * (sheet.FineRows + 1);
        }
        int hair = facets.Count;
        _firstOfLock = new int[rig.Locks.Length];
        for (int l = 0; l < rig.Locks.Length; l++)
        {
            _firstOfLock[l] = at;
            int steps = ((int)rig.Locks[l].Count - 1) * Smooth;
            for (int k = at; k < at + steps * 2; k += 2) facets.AddRange([(ushort)k, (ushort)(k + 1), (ushort)(k + 2), (ushort)(k + 1), (ushort)(k + 3), (ushort)(k + 2)]);
            at += (steps + 1) * 2;
        }
        parts[IsellaRig.HairSkin] = (hair, facets.Count - hair);
        int metal = facets.Count;
        _charms = at;
        foreach (int i in rig.CharmFacets) facets.Add((ushort)(at + i));
        at += rig.Charms.Length;
        _string = at;
        for (int k = at; k < at + 4; k += 2) facets.AddRange([(ushort)k, (ushort)(k + 1), (ushort)(k + 2), (ushort)(k + 1), (ushort)(k + 3), (ushort)(k + 2)]);
        at += 6;
        parts[IsellaRig.MetalSkin] = (metal, facets.Count - metal);
        (Points, Facets, Parts) = (at, [.. facets], parts);
        _wide = new Vector3[rig.Sheets.Max(s => s.Rows * (s.FineColumns + 1))];
        _fine = new Vector3[rig.Sheets.Max(s => (s.FineRows + 1) * (s.FineColumns + 1))];
        _outward = new float[rig.Sheets.Length];
        for (int s = 0; s < rig.Sheets.Length; s++)
        {
            Spread(s, rig.Threads);
            float side = 0f;
            var sheet = rig.Sheets[s];
            for (int r = 1; r < sheet.FineRows; r++)
                for (int c = 1; c < sheet.FineColumns; c++)
                {
                    var p = _fine[r * (sheet.FineColumns + 1) + c];
                    side += Vector3.Dot(Face(s, r, c), new Vector3(p.X, p.Y, 0f));
                }
            _outward[s] = side < 0f ? -1f : 1f;
        }
    }

    /// <summary>변하지 않는 것(그림 자리와 부품 번호)을 적는다.</summary>
    public void Dress(Span<Corner> to)
    {
        for (int s = 0; s < _rig.Sheets.Length; s++)
        {
            var sheet = _rig.Sheets[s];
            for (int r = 0; r <= sheet.FineRows; r++)
                for (int c = 0; c <= sheet.FineColumns; c++)
                {
                    float y = (float)r / sheet.FineRows * (sheet.Rows - 1), x = (float)c / sheet.FineColumns * (sheet.Columns - 1);
                    int i = Math.Min((int)y, sheet.Rows - 2), j = Math.Min((int)x, sheet.Columns - 2);
                    Vector2 At(int row, int column) => _rig.Pictures[sheet.Picture + row * sheet.Columns + column];
                    ref var corner = ref to[_firstOfSheet[s] + r * (sheet.FineColumns + 1) + c];
                    corner.UV = Vector2.Lerp(Vector2.Lerp(At(i, j), At(i, j + 1), x - j), Vector2.Lerp(At(i + 1, j), At(i + 1, j + 1), x - j), y - i);
                    corner.Part = 16 + sheet.Skin;
                }
        }
        for (int l = 0; l < _rig.Locks.Length; l++)
        {
            var one = _rig.Locks[l];
            int steps = ((int)one.Count - 1) * Smooth;
            for (int k = 0; k <= steps; k++)
                for (int side = 0; side < 2; side++)
                {
                    ref var corner = ref to[_firstOfLock[l] + k * 2 + side];
                    corner.UV = new(side == 0 ? one.Left : one.Right, MathX.Lerp(one.Top, one.Bottom, (float)k / steps));
                    corner.Part = 18;
                }
        }
        for (int i = 0; i < _rig.Charms.Length; i++) (to[_charms + i].UV, to[_charms + i].Part) = (_rig.CharmPictures[i], 19);
        for (int k = 0; k < 6; k++) (to[_string + k].UV, to[_string + k].Part, to[_string + k].Glow) = (new((2.3f + .4f * (k & 1)) / 4f, k / 2 * .45f + .05f), 20, 1f);
    }

    /// <summary>푼 점을 화면의 자리와 밝기로 편다.</summary>
    public void Fill(ReadOnlySpan<Vector3> points, (Vector3 Top, Vector3 Nock, Vector3 Low) cord, Span<Corner> to)
    {
        for (int s = 0; s < _rig.Sheets.Length; s++)
        {
            Spread(s, points);
            var sheet = _rig.Sheets[s];
            for (int r = 0; r <= sheet.FineRows; r++)
                for (int c = 0; c <= sheet.FineColumns; c++)
                {
                    int k = r * (sheet.FineColumns + 1) + c;
                    var n = Turn(Face(s, r, c) * _outward[s]);
                    ref var corner = ref to[_firstOfSheet[s] + k];
                    corner.At = Turn(_fine[k]) * IsellaRig.Size;
                    // 뒤집혀 안감이 보이는 데는 어둡다.
                    float inside = Math.Clamp((n.Z + .18f) / .36f, 0f, 1f), lit = Vector3.Dot(n.Z < 0f ? -n : n, Sun);
                    corner.Glow = (.60f + .58f * MathF.Max(0f, lit)) * MathX.Lerp(.46f, 1f, inside);
                }
        }
        for (int l = 0; l < _rig.Locks.Length; l++)
        {
            var one = _rig.Locks[l];
            int first = (int)one.First, count = (int)one.Count, steps = (count - 1) * Smooth;
            var side = Vector2.UnitX;
            for (int k = 0; k <= steps; k++)
            {
                int i = Math.Min(k / Smooth, count - 2);
                float u = (float)k / Smooth - i;
                Vector3 a = points[first + Math.Max(0, i - 1)], b = points[first + i], c = points[first + i + 1], d = points[first + Math.Min(count - 1, i + 2)];
                var p = .5f * (2f * b + (c - a) * u + (2f * a - 5f * b + 4f * c - d) * (u * u) + (3f * b - a - 3f * c + d) * (u * u * u));
                var way = Turn(Vector3.Normalize(.5f * (c - a + (4f * a - 10f * b + 8f * c - 2f * d) * u + (9f * b - 3f * a - 9f * c + 3f * d) * (u * u)) + new Vector3(0f, 0f, -1e-4f)));
                var across = new Vector2(-way.Y, way.X);
                if (across.LengthSquared() > .02f) side = Vector2.Normalize(across);
                var at = Turn(p) * IsellaRig.Size;
                float along = (float)k / steps, half = one.Width * .5f * (1f - .35f * along * along), shine = Vector3.Dot(way, Sun);
                float glow = one.Shade * (.66f + .42f * (1f - shine * shine));
                (to[_firstOfLock[l] + k * 2].At, to[_firstOfLock[l] + k * 2].Glow) = (at - new Vector3(side * half, .25f), glow * .9f);
                (to[_firstOfLock[l] + k * 2 + 1].At, to[_firstOfLock[l] + k * 2 + 1].Glow) = (at + new Vector3(side * half, -.25f), glow);
            }
        }
        foreach (var chain in _rig.Chains)
        {
            var frame = KnightBone.Identity;
            for (int v = chain.Vertex, last = -1; v < chain.Vertex + chain.Vertices; v++)
            {
                int link = _rig.CharmLinks[v];
                if (link != last) frame = Link(points[link], points[(last = link) + 1]);
                var n = Turn(frame.Turn(_rig.CharmFaces[v]));
                (to[_charms + v].At, to[_charms + v].Glow) = (Turn(frame.At(_rig.Charms[v])) * IsellaRig.Size, .46f + .78f * MathF.Max(0f, Vector3.Dot(n, Sun)));
            }
        }
        Vector3 top = Turn(cord.Top) * IsellaRig.Size, nock = Turn(cord.Nock) * IsellaRig.Size, low = Turn(cord.Low) * IsellaRig.Size;
        Cord(0, top, nock - top, to);
        Cord(1, nock, low - top, to);
        Cord(2, low, low - nock, to);

        void Cord(int k, Vector3 at, Vector3 way, Span<Corner> corners)
        {
            var across = MathX.NormalizeOr(new(-way.Y, way.X), Vector2.UnitX) * (StringWidth * .5f);
            (corners[_string + k * 2].At, corners[_string + k * 2 + 1].At) = (at - new Vector3(across, 0f), at + new Vector3(across, 0f));
        }
    }

    // 사슬 한 마디의 틀: z 는 다음 마디 쪽, y 는 몸 바깥
    private static KnightBone Link(Vector3 from, Vector3 to)
    {
        var z = Vector3.Normalize(to - from + new Vector3(0f, 0f, -1e-4f));
        var out_ = new Vector3(from.X, from.Y, 0f) + new Vector3(0f, 1e-3f, 0f);
        var y = out_ - z * Vector3.Dot(out_, z);
        y = y.LengthSquared() > 1e-6f ? Vector3.Normalize(y) : Vector3.Normalize(Vector3.Cross(z, Vector3.UnitX));
        return new(Vector3.Cross(y, z), y, z, from);
    }

    /// <summary>발밑을 원점으로 한 세상 틀 → 화면 오른쪽, 위, 보는 이 쪽.</summary>
    public static Vector3 Turn(Vector3 p) => new(-p.X, p.Z * Lift - p.Y * .5f, p.Y * Lift + p.Z * .5f);

    private static (int, Vector4)[] Stops(int cells, int fine)
    {
        var stops = new (int, Vector4)[fine + 1];
        for (int i = 0; i <= fine; i++)
        {
            float at = (float)i / fine * cells;
            int k = Math.Min((int)at, cells - 1);
            float f = at - k, g = f * f, c = g * f;
            stops[i] = (k, new Vector4(-f + 2f * g - c, 2f - 5f * g + 3f * c, f + 4f * g - 3f * c, c - g) * .5f);
        }
        return stops;
    }

    // 푸는 격자의 모서리가 드러나지 않게 두 방향으로 매끈히 잇는다. 한 바퀴 도는 천은 솔기 너머까지 이어 본다.
    private void Spread(int s, ReadOnlySpan<Vector3> points)
    {
        var sheet = _rig.Sheets[s];
        int fine = sheet.FineColumns + 1, w = sheet.Columns;
        for (int r = 0; r < sheet.Rows; r++)
            for (int c = 0; c < fine; c++)
            {
                var (k, f) = _columns[s][c];
                int before = k > 0 ? k - 1 : sheet.Closed != 0 ? w - 2 : 0, after = k + 2 < w ? k + 2 : sheet.Closed != 0 ? 1 : w - 1, row = sheet.First + r * w;
                _wide[r * fine + c] = points[row + before] * f.X + points[row + k] * f.Y + points[row + k + 1] * f.Z + points[row + after] * f.W;
            }
        for (int r = 0; r <= sheet.FineRows; r++)
        {
            var (k, f) = _rows[s][r];
            int a = Math.Max(0, k - 1) * fine, b = k * fine, c = (k + 1) * fine, d = Math.Min(sheet.Rows - 1, k + 2) * fine;
            for (int i = 0; i < fine; i++) _fine[r * fine + i] = _wide[a + i] * f.X + _wide[b + i] * f.Y + _wide[c + i] * f.Z + _wide[d + i] * f.W;
        }
    }

    private Vector3 Face(int s, int r, int c)
    {
        var sheet = _rig.Sheets[s];
        int w = sheet.FineColumns + 1, k = r * w + c, last = sheet.FineColumns;
        int left = c > 0 ? k - 1 : sheet.Closed != 0 ? r * w + last - 1 : k, right = c < last ? k + 1 : sheet.Closed != 0 ? r * w + 1 : k;
        var n = Vector3.Cross(_fine[right] - _fine[left], _fine[k + (r < sheet.FineRows ? w : 0)] - _fine[k - (r > 0 ? w : 0)]);
        float length = n.Length();
        return length > 1e-7f ? n / length : Vector3.UnitY;
    }
}
