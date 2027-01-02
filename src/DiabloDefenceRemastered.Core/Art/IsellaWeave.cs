using System.Runtime.InteropServices;

namespace DiabloDefenceRemastered.Core.Art;

/// <summary>
/// 물리로 푼 점(<see cref="IsellaRags"/>)을 그릴 면으로 편다: 천은 두 방향으로 매끈하게 잇고, 머리카락은 젖어 엉킨 덩어리로, 사슬은 마디마다 고리와 뼈 장식을 세운다.
/// 천과 머리카락의 색은 방향마다의 덧칠 그림이 정한다. 밝기는 덧칠받은 자세와 달라진 만큼만 쓴다(Flesh.fx 의 Paint).
/// </summary>
public sealed class IsellaWeave
{
    /// <summary>그리는 꼭짓점: 발에서 잰 자리(화면 오른쪽, 위, 보는 이 쪽, 월드 px), 그림 자리, 밝기, 부품 번호, 덧칠 그림의 자리(면마다 겹치지 않는다), 덧칠받은 자세에서의 밝기.</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct Corner
    {
        public Vector3 At;
        public Vector2 UV;
        public float Glow, Part;
        public Vector2 Own;
        public float Calm;
    }

    private const int Smooth = 2;                      // 머리카락의 두 점 사이를 나누는 수
    private const float Lift = .8660254f;
    private static readonly Vector3 Sun = Vector3.Normalize(new(-.46f, .52f, .72f));   // 화면 오른쪽, 위, 보는 이 쪽. 원화의 해와 같다
    private const float StringWidth = .34f;
    // 머리카락 한 덩어리는 굵은 심과 거기 엉겨 붙은 두 갈래다. 갈래마다 길이, 굵기, 심에서 떨어진 거리(셋 다 덩어리에 견준 몫), 둘레에서 붙은 자리.
    // 납작한 띠는 옆에서 보면 띠끼리 벌어져 줄무늬가 되고, 쿼터뷰에서는 머리의 덩치가 보이지 않는다.
    private const int Sides = 6, Ring = Sides + 1;     // 둘레의 첫 꼭짓점을 한 번 더 두어 덧칠 그림의 솔기로 쓴다
    internal static readonly (float Reach, float Thick, float Off, float Turn)[] Strings = [(1f, .50f, 0f, 0f), (.86f, .33f, .32f, .7f), (.70f, .30f, .36f, 3.5f)];

    private readonly IsellaRig _rig;
    private readonly int[] _firstOfSheet, _firstOfLock;
    private readonly float _size;
    private readonly bool _strung;                     // 시위가 있는지
    private readonly int _charms, _string;
    private readonly float[] _outward;                 // 천의 겉이 어느 쪽인지
    private readonly (int I, Vector4 W)[][] _rows, _columns;
    private readonly Vector3[] _wide, _fine;
    private readonly (Vector3 At, Vector3 Way, Vector3 Side)[] _spine;      // 머리카락 한 덩어리의 심(화면 틀)
    private readonly float[] _along;                   // 뿌리에서 심을 따라 잰 거리
    private Vector3 _crown;                            // 머리카락 뿌리들의 가운데(화면 틀)

    /// <summary>꼭짓점의 수, 면, 그림마다 쓰는 면 꼭짓점의 범위(<see cref="IsellaRig.Skins"/>).</summary>
    public int Points { get; }
    public ushort[] Facets { get; }
    public (int From, int Count)[] Parts { get; }

    /// <param name="size">몸의 한 단위가 월드 px 로 몇인지.</param>
    public IsellaWeave(IsellaRig rig, float size = IsellaRig.Size)
    {
        (_rig, _size, _strung) = (rig, size, rig.Marks.Length > 0);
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
            // 같은 그림을 쓰는 천은 잇따라 놓여 한 번에 그린다
            parts[sheet.Skin] = parts[sheet.Skin] is (var start, > 0 and var had) ? (start, had + facets.Count - from) : (from, facets.Count - from);
            at += w * (sheet.FineRows + 1);
        }
        int hair = facets.Count;
        _firstOfLock = new int[rig.Locks.Length];
        for (int l = 0; l < rig.Locks.Length; l++)
        {
            _firstOfLock[l] = at;
            int steps = ((int)rig.Locks[l].Count - 1) * Smooth;
            for (int s = 0; s < Strings.Length; s++, at += (steps + 1) * Ring)
                for (int k = 0; k < steps; k++)
                    for (int j = 0; j < Sides; j++)
                    {
                        int a = at + k * Ring + j, b = a + 1;
                        facets.AddRange([(ushort)a, (ushort)b, (ushort)(a + Ring), (ushort)b, (ushort)(b + Ring), (ushort)(a + Ring)]);
                    }
        }
        parts[IsellaRig.HairSkin] = (hair, facets.Count - hair);
        int metal = facets.Count;
        _charms = at;
        foreach (int i in rig.CharmFacets) facets.Add((ushort)(at + i));
        at += rig.Charms.Length;
        _string = at;
        if (_strung)
        {
            for (int k = at; k < at + 4; k += 2) facets.AddRange([(ushort)k, (ushort)(k + 1), (ushort)(k + 2), (ushort)(k + 1), (ushort)(k + 3), (ushort)(k + 2)]);
            at += 6;
        }
        parts[IsellaRig.MetalSkin] = (metal, facets.Count - metal);
        (Points, Facets, Parts) = (at, [.. facets], parts);
        _wide = new Vector3[rig.Sheets.Max(s => s.Rows * (s.FineColumns + 1))];
        _fine = new Vector3[rig.Sheets.Max(s => (s.FineRows + 1) * (s.FineColumns + 1))];
        _spine = new (Vector3, Vector3, Vector3)[rig.Locks.Length == 0 ? 0 : rig.Locks.Max(l => ((int)l.Count - 1) * Smooth + 1)];
        _along = new float[_spine.Length];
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

    /// <summary>사슬 하나가 쓰는 면 꼭짓점의 범위(<see cref="Facets"/>).</summary>
    public (int From, int Count) Links(int chain)
    {
        ref readonly var one = ref _rig.Chains[chain];
        int from = _charms + one.Vertex, to = from + one.Vertices, first = Array.FindIndex(Facets, f => f >= from && f < to), last = Array.FindLastIndex(Facets, f => f >= from && f < to);
        return (first, last + 1 - first);
    }

    /// <summary>변하지 않는 것(그림 자리와 부품 번호)을 적는다.</summary>
    public void Dress(Span<Corner> to)
    {
        for (int s = 0; s < _rig.Sheets.Length; s++)
        {
            var sheet = _rig.Sheets[s];
            // 같은 그림을 쓰는 천이 여럿이면 덧칠의 자리를 가로로 나눠 갖는다
            int mates = _rig.Sheets.Count(o => o.Skin == sheet.Skin), mate = _rig.Sheets.Take(s).Count(o => o.Skin == sheet.Skin);
            for (int r = 0; r <= sheet.FineRows; r++)
                for (int c = 0; c <= sheet.FineColumns; c++)
                {
                    float y = (float)r / sheet.FineRows * (sheet.Rows - 1), x = (float)c / sheet.FineColumns * (sheet.Columns - 1);
                    int i = Math.Min((int)y, sheet.Rows - 2), j = Math.Min((int)x, sheet.Columns - 2);
                    Vector2 At(int row, int column) => _rig.Pictures[sheet.Picture + row * sheet.Columns + column];
                    ref var corner = ref to[_firstOfSheet[s] + r * (sheet.FineColumns + 1) + c];
                    corner.UV = Vector2.Lerp(Vector2.Lerp(At(i, j), At(i, j + 1), x - j), Vector2.Lerp(At(i + 1, j), At(i + 1, j + 1), x - j), y - i);
                    corner.Part = 16 + sheet.Skin;
                    // 덧칠 그림의 왼쪽 위는 첫째 천(망토, 앞치마, 명부), 아래는 둘째 천(치마, 외투), 나머지는 머리카락이다(paint-full-0101/scene.py 와 같다)
                    float across = (mate + (float)c / sheet.FineColumns * (mate < mates - 1 ? .99f : 1f)) / mates, down = (float)r / sheet.FineRows;
                    corner.Own = sheet.Skin != 0 ? new(MathX.Lerp(.002f, .998f, across), MathX.Lerp(.632f, .996f, down)) : new(MathX.Lerp(.002f, .308f, across), MathX.Lerp(.004f, .616f, down));
                }
        }
        for (int l = 0; l < _rig.Locks.Length; l++)
        {
            var one = _rig.Locks[l];
            int steps = ((int)one.Count - 1) * Smooth;
            for (int s = 0; s < Strings.Length; s++)
                for (int k = 0; k <= steps; k++)
                    for (int j = 0; j < Ring; j++)
                    {
                        ref var corner = ref to[_firstOfLock[l] + (s * (steps + 1) + k) * Ring + j];
                        // 그림의 가닥을 앞뒤로 접어 두른다. 갈래마다 다른 데서 시작해 같은 결이 되풀이되어 보이지 않는다.
                        float around = 1f - MathF.Abs(j * 2f / Sides - 1f), along = (s * .13f + (float)k / steps * Strings[s].Reach) / 1.26f;
                        corner.UV = new(MathX.Lerp(one.Left, one.Right, around), MathX.Lerp(one.Top, one.Bottom, along));
                        corner.Part = 18;
                        // 덩어리 하나에 한 칸이고, 세 갈래가 굵기대로 나눠 쓴다
                        const int Row = 11;
                        var (left, wide) = s == 0 ? (.02f, .40f) : s == 1 ? (.46f, .27f) : (.77f, .21f);
                        corner.Own = new(.314f + (l % Row + left + wide * j / Sides) * (.684f / Row), (l / Row + .02f + .96f * k / steps) * .31f + .002f);
                    }
        }
        for (int i = 0; i < _rig.Charms.Length; i++) (to[_charms + i].UV, to[_charms + i].Part) = (_rig.CharmPictures[i], 19);
        for (int k = 0; _strung && k < 6; k++) (to[_string + k].UV, to[_string + k].Part, to[_string + k].Glow) = (new((2.3f + .4f * (k & 1)) / 4f, k / 2 * .45f + .05f), 20, 1f);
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
                    corner.At = Turn(_fine[k]) * _size;
                    // 뒤집혀 안감이 보이는 데는 어둡다.
                    float inside = Math.Clamp((n.Z + .18f) / .36f, 0f, 1f), lit = Vector3.Dot(n.Z < 0f ? -n : n, Sun);
                    corner.Glow = (.60f + .58f * MathF.Max(0f, lit)) * MathX.Lerp(.46f, 1f, inside);
                }
        }
        _crown = default;
        foreach (var one in _rig.Locks) _crown += Turn(points[(int)one.First]) * _size / _rig.Locks.Length;
        for (int l = 0; l < _rig.Locks.Length; l++) Clump(l, points, to);
        foreach (var chain in _rig.Chains)
        {
            var frame = KnightBone.Identity;
            for (int v = chain.Vertex, last = -1; v < chain.Vertex + chain.Vertices; v++)
            {
                int link = _rig.CharmLinks[v];
                if (link != last) frame = Link(points[link], points[(last = link) + 1]);
                var n = Turn(frame.Turn(_rig.CharmFaces[v]));
                (to[_charms + v].At, to[_charms + v].Glow) = (Turn(frame.At(_rig.Charms[v])) * _size, .46f + .78f * MathF.Max(0f, Vector3.Dot(n, Sun)));
            }
        }
        if (!_strung) return;
        Vector3 top = Turn(cord.Top) * _size, nock = Turn(cord.Nock) * _size, low = Turn(cord.Low) * _size;
        Cord(0, top, nock - top, to);
        Cord(1, nock, low - top, to);
        Cord(2, low, low - nock, to);

        void Cord(int k, Vector3 at, Vector3 way, Span<Corner> corners)
        {
            var across = MathX.NormalizeOr(new(-way.Y, way.X), Vector2.UnitX) * (StringWidth * .5f);
            (corners[_string + k * 2].At, corners[_string + k * 2 + 1].At) = (at - new Vector3(across, 0f), at + new Vector3(across, 0f));
        }
    }

    // 머리카락 한 덩어리. 푼 점을 매끈히 이어 심을 놓고, 세 갈래를 둘레에 감으며 끝으로 갈수록 가늘게 벌린다.
    private void Clump(int l, ReadOnlySpan<Vector3> points, Span<Corner> to)
    {
        var one = _rig.Locks[l];
        int first = (int)one.First, count = (int)one.Count, steps = (count - 1) * Smooth;
        var side = Vector3.UnitX;
        for (int k = 0; k <= steps; k++)
        {
            int i = Math.Min(k / Smooth, count - 2);
            float u = (float)k / Smooth - i;
            Vector3 a = points[first + Math.Max(0, i - 1)], b = points[first + i], c = points[first + i + 1], d = points[first + Math.Min(count - 1, i + 2)];
            var p = .5f * (2f * b + (c - a) * u + (2f * a - 5f * b + 4f * c - d) * (u * u) + (3f * b - a - 3f * c + d) * (u * u * u));
            var way = Vector3.Normalize(.5f * (c - a + (4f * a - 10f * b + 8f * c - 2f * d) * u + (9f * b - 3f * a - 9f * c + 3f * d) * (u * u)) + new Vector3(0f, 0f, -1e-4f));
            // 뿌리는 두피를 따라 누우므로 옆이 정해진다. 그 뒤로는 앞 자리의 옆을 이어받아 꼬이지 않는다.
            if (k == 0) side = Vector3.Cross(way, Vector3.UnitZ);
            side -= way * Vector3.Dot(side, way);
            side = side.LengthSquared() > 1e-6f ? Vector3.Normalize(side) : Vector3.Normalize(Vector3.Cross(way, new Vector3(.6f, .8f, 0f)));
            _spine[k] = (Turn(p) * _size, Turn(way), Turn(side));
            _along[k] = k == 0 ? 0f : _along[k - 1] + Vector3.Distance(_spine[k].At, _spine[k - 1].At);
        }
        float length = MathF.Max(_along[steps], 1e-3f), shaded = MathF.Min(.38f * length, 1.5f * one.Width * _size);      // 두피의 그늘은 긴 머리에서도 덩어리 굵기만큼만 내려온다
        for (int s = 0; s < Strings.Length; s++)
        {
            var (reach, thick, off, turn) = Strings[s];
            for (int k = 0; k <= steps; k++)
            {
                float own = (float)k / steps, along = own * reach, at = along * steps;
                int i = Math.Min((int)at, steps - 1);
                var (from, next) = (_spine[i], _spine[i + 1]);
                Vector3 way = Vector3.Normalize(Vector3.Lerp(from.Way, next.Way, at - i)), x = Vector3.Normalize(Vector3.Lerp(from.Side, next.Side, at - i)), y = Vector3.Cross(way, x);
                var (sin, cos) = MathF.SinCos(turn + along * 2.6f + l);
                var away = x * cos + y * sin;
                var middle = Vector3.Lerp(from.At, next.At, at - i) + away * (one.Width * _size * off * (.55f + .75f * own));
                float half = one.Width * _size * thick * (.45f + .55f * MathF.Min(1f, own * 4f)) * MathF.Pow(1f - own * own, .7f) + .03f;
                // 두피에 닿은 뿌리는 어둡게 묻힌다. 덩어리 하나하나를 관처럼 밝히지 않고 머리채 전체가 받는 빛을 앞세우며, 갈래마다 어두운 붓과 밝은 붓을 번갈아 쓴다.
                float buried = MathX.Lerp(.66f, 1f, MathF.Min(1f, MathX.Lerp(_along[i], _along[i + 1], at - i) / shaded)), touch = ((l * 7 + s * 5) % 9 / 8f - .5f) * .55f;
                var mass = Vector3.Normalize(new Vector3(middle.X - _crown.X, 1.05f * one.Width * _size, middle.Z - _crown.Z + one.Width * _size));
                float broad = .02f + .50f * MathF.Max(0f, Vector3.Dot(mass, Sun)) + touch + (one.Shade - 1f) * .8f - (1f - buried) * .9f;
                for (int j = 0; j < Ring; j++)
                {
                    var (up, over) = MathF.SinCos(j * MathF.Tau / Sides);
                    var n = x * over + y * up;
                    ref var corner = ref to[_firstOfLock[l] + (s * (steps + 1) + k) * Ring + j];
                    corner.At = middle + n * half;
                    corner.Glow = .56f + .57f * (broad + .34f * MathF.Max(0f, Vector3.Dot(n, Sun)));
                }
            }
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
