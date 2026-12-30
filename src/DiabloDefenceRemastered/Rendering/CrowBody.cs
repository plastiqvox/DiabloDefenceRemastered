using System.Numerics;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>까마귀의 자세. 길이는 칸, 각은 라디안이다.</summary>
internal struct CrowPose
{
    /// <summary>몸을 세운 각, 기운 각, 발에서 엉덩이까지의 높이.</summary>
    public float Pitch, Roll, Height;
    /// <summary>쪼느라 목을 내린 정도(0~1), 고개를 돌린 각과 갸웃한 각, 부리를 벌린 각.</summary>
    public float Dip, Look, Tilt, Gape;
    /// <summary>날개를 편 정도(0~1), 어깨와 손목의 들림, 깃 끝이 공기에 휜 정도, 날개를 비튼 정도.</summary>
    public float Open, Arm, Hand, Bend, Twist;
    /// <summary>꼬리를 편 정도와 내린 각, 깃을 부풀린 정도, 다리를 접어 붙인 정도(0~1).</summary>
    public float Fan, Tail, Puff, Tuck;
    /// <summary>두 발의 앞뒤 자리와 들림(왼쪽 = X, 오른쪽 = Y).</summary>
    public Vector2 Step, Lift;
}

/// <summary>
/// 까마귀 한 마리의 몸(2026-12-27). 깃을 한 장씩 붙여 짓는다: 몸통과 목을 덮은 비늘깃, 첫째날개깃 열 장과 둘째날개깃 열두 장, 그 위의 덮깃 세 줄, 부채로 펴지는 꼬리깃 열한 장.
/// 날개깃마다 접은 자리와 편 자리를 따로 두고 <see cref="CrowPose.Open"/> 으로 잇기 때문에 앉은 몸에서 날갯짓까지 같은 깃이 움직인다.
/// 그리기와 따로 떼어 두어 화면 없이도 지어 볼 수 있다.
/// </summary>
/// <remarks>좌표: X = 앞, Y = 왼쪽, Z = 위, 원점 = 두 발 사이의 바닥. 질감은 <c>tools/Room3D/crow.py</c> 가 굽는 <c>r3d/wild/crow_diff.png</c>.</remarks>
internal sealed class CrowBody
{
    public readonly record struct Vertex(Vector3 Pos, Vector3 Normal, Vector2 Uv, float Open);

    private Vertex[] _v = new Vertex[8192];
    private int[] _i = new int[24576];
    private int _nv, _ni;
    public ReadOnlySpan<Vertex> Vertices => _v.AsSpan(0, _nv);
    public ReadOnlySpan<int> Indices => _i.AsSpan(0, _ni);

    // 질감 자리: 왼쪽 네 칸은 날개깃, 다음 두 칸은 비늘깃, 오른쪽 띠는 부리·다리·눈
    private const float Column = 1f / 8f;
    private static readonly Vector2 Horn = new(0.875f, 0.125f), Scale = new(0.875f, 0.375f), Down = new(0.875f, 0.625f), Black = new(0.875f, 0.82f), Glint = new(0.875f, 0.945f);

    private Quaternion _tilt;
    private Vector3 _hip;
    private Vector3 Out(Vector3 v) => Vector3.Transform(v, _tilt) + _hip;
    private Vector3 Way(Vector3 v) => Vector3.Transform(v, _tilt);

    // ── 몸통 ─────────────────────────────────────────────────────

    /// <summary>꼬리 밑동에서 목 밑까지의 단면: 앞뒤 자리, 높이, 반너비, 반높이.</summary>
    private static readonly (float X, float Z, float W, float H)[] Trunk =
    [
        (-0.205f, 0.008f, 0.018f, 0.010f), (-0.185f, 0.005f, 0.026f, 0.018f), (-0.163f, 0.001f, 0.035f, 0.027f), (-0.140f, -0.004f, 0.045f, 0.037f), (-0.115f, -0.008f, 0.054f, 0.047f),
        (-0.088f, -0.012f, 0.062f, 0.056f), (-0.060f, -0.014f, 0.069f, 0.064f), (-0.030f, -0.015f, 0.074f, 0.071f), (0.000f, -0.013f, 0.077f, 0.076f), (0.030f, -0.010f, 0.078f, 0.078f),
        (0.058f, -0.004f, 0.076f, 0.077f), (0.084f, 0.004f, 0.070f, 0.073f), (0.106f, 0.014f, 0.062f, 0.067f),
    ];
    /// <summary>뒤통수에서 부리 밑동까지 머리의 단면. 머리 가운데가 원점이다. 목과 따로 닫힌 덩어리라 고개를 돌려도 목이 찢어지지 않는다.</summary>
    private static readonly (float X, float Z, float W, float H)[] Skull =
    [
        (-0.056f, -0.006f, 0.010f, 0.010f), (-0.048f, -0.004f, 0.030f, 0.030f), (-0.032f, 0.000f, 0.042f, 0.042f), (-0.013f, 0.004f, 0.0455f, 0.0455f), (0.007f, 0.005f, 0.0430f, 0.0425f), (0.025f, 0.003f, 0.0355f, 0.0360f), (0.040f, -0.001f, 0.0250f, 0.0265f), (0.049f, -0.003f, 0.0120f, 0.0140f),
    ];
    private const int NeckRings = 6, Around = 26;
    /// <summary>머리의 첫 단면.</summary>
    private static readonly int Nape = Trunk.Length + NeckRings;
    private static readonly int Rings = Trunk.Length + NeckRings + Skull.Length;
    private readonly Vector3[] _skin = new Vector3[Rings * Around], _out = new Vector3[Rings * Around];

    /// <summary>떨어진 깃 한 장.</summary>
    public void Shed(Vector3 dir, Vector3 up, float length)
    {
        (_nv, _ni) = (0, 0);
        Plume(dir * (length * -0.5f), dir, up, length, length * 0.13f, 0.22f, 1, 1f, 0, 0.2f);
        Limb(dir * (length * -0.66f), dir * (length * -0.5f), 0.0015f, 0.0025f, 4, Horn, 1f);
    }

    public void Build(in CrowPose p)
    {
        (_nv, _ni) = (0, 0);
        _tilt = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -p.Pitch) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, p.Roll);
        _hip = Vector3.UnitZ * p.Height;
        // 머리는 몸을 세워도 수평을 지키고, 쪼을 때는 부리가 땅을 본다
        var level = float.Lerp(-p.Pitch * 0.85f, -1.05f - p.Pitch * 0.35f, p.Dip);
        var head = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, p.Look) * Quaternion.CreateFromAxisAngle(Vector3.UnitY, -level) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, p.Tilt);
        var skull = Vector3.Lerp(Vector3.Lerp(new Vector3(0.168f, 0f, 0.094f), new Vector3(0.196f, 0f, 0.040f), p.Open), new Vector3(0.212f, 0f, 0.004f), p.Dip);
        Skin(p, head, skull);
        Shingles(p.Puff, p.Open);
        Beak(p, head, skull);
        TailFan(p);
        for (var side = -1; side <= 1; side += 2)
        {
            Wing(p, side);
            Leg(p, side);
        }
    }

    /// <summary>꼬리 밑동에서 이마까지 이어진 살갗. 깃이 덮이지 않은 틈으로만 보인다.</summary>
    private void Skin(in CrowPose p, Quaternion head, Vector3 skull)
    {
        var ring = 0;
        foreach (var (x, z, w, h) in Trunk) Ring(ring++, new Vector3(x, 0f, z), Quaternion.Identity, w + p.Puff * 0.010f, h + p.Puff * 0.010f);
        // 목은 가슴에서 휘어 올라가 머리 속으로 들어간다. 단면은 가는 쪽을 따라 눕는다
        var last = Trunk[^1];
        Vector3 a = new(last.X, 0f, last.Z), d = skull + Vector3.Transform(new Vector3(-0.012f, 0f, -0.010f), head);
        var reach = Vector3.Distance(a, d);
        var into = Vector3.Lerp(new Vector3(0.45f, 0f, 0.89f), new Vector3(0.75f, 0f, -0.66f), p.Dip);
        Vector3 b = a + new Vector3(0.90f, 0f, 0.43f) * (reach * 0.40f), c = d - into * (reach * 0.40f);
        for (var k = 1; k <= NeckRings; k++)
        {
            var t = k / (float)NeckRings;
            var s = 1f - t;
            var way = (b - a) * (3f * s * s) + (c - b) * (6f * s * t) + (d - c) * (3f * t * t);
            var lean = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -MathF.Atan2(way.Z, way.X) * MathF.Min(1f, t * 1.6f));
            var thick = 0.004f * MathF.Sin(MathF.PI * t) + p.Puff * 0.012f;
            Ring(ring++, a * (s * s * s) + b * (3f * s * s * t) + c * (3f * s * t * t) + d * (t * t * t), lean, float.Lerp(last.W, 0.040f, t) + thick, float.Lerp(last.H, 0.040f, t) + thick);
        }
        foreach (var (x, z, w, h) in Skull) Ring(ring++, skull + Vector3.Transform(new Vector3(x, 0f, z), head), head, w + p.Puff * 0.004f, h + p.Puff * 0.004f);
        for (var i = 0; i < Rings; i++)
            for (var j = 0; j < Around; j++)
            {
                var along = _skin[(i == Nape - 1 ? i : Math.Min(i + 1, Rings - 1)) * Around + j] - _skin[(i == Nape ? i : Math.Max(i - 1, 0)) * Around + j];
                var n = _out[i * Around + j];
                _out[i * Around + j] = Vector3.Normalize(n - along * (Vector3.Dot(n, along) / MathF.Max(1e-9f, along.LengthSquared())));
            }
        var at = _nv;
        for (var i = 0; i < Rings; i++)
            for (var j = 0; j < Around; j++) Put(_skin[i * Around + j], _out[i * Around + j], Down, 0.62f * Sky(_out[i * Around + j]));
        for (var i = 0; i < Rings - 1; i++)
            for (var j = 0; j < Around && i != Nape - 1; j++)
            {
                int q = at + i * Around + j, r = at + i * Around + (j + 1) % Around;
                Tri(q, r, r + Around);
                Tri(q, r + Around, q + Around);
            }
    }

    private void Ring(int ring, Vector3 centre, Quaternion turn, float w, float h)
    {
        for (var j = 0; j < Around; j++)
        {
            var (s, c) = MathF.SinCos(MathF.Tau * j / Around);
            _skin[ring * Around + j] = Out(centre + Vector3.Transform(new Vector3(0f, c * w, s * h), turn));
            _out[ring * Around + j] = Way(Vector3.Transform(Vector3.Normalize(new Vector3(0f, c / w, s / h)), turn));
        }
    }

    /// <summary>하늘이 트인 정도. 배 밑은 어둡다.</summary>
    private static float Sky(Vector3 n) => 0.50f + 0.50f * Math.Clamp(n.Z * 0.6f + 0.55f, 0f, 1f);

    /// <summary>몸과 목을 덮은 비늘깃. 앞줄이 뒷줄을 덮고 줄마다 반 칸씩 어긋난다. 멱에서는 길고 뾰족하게 늘어진다.</summary>
    private void Shingles(float puff, float open)
    {
        for (var i = 2; i < Rings - 1; i++)
            for (var j = i & 1; j < Around; j += 2)
            {
                if (i == Nape || i == Nape + 1) continue;
                // 접은 날개에 덮인 옆구리
                if (open < 0.2f && i > 3 && i < Trunk.Length - 3 && Math.Abs(MathF.Sin(MathF.Tau * j / Around) - 0.06f) < 0.42f) continue;
                var from = _skin[i * Around + j];
                var n = _out[i * Around + j];
                int back = i > Nape ? Math.Max(Nape, i - 2) : Math.Max(0, i - 2), mid = i - 1;
                var neck = i > Trunk.Length - 2 && i < Nape;
                var under = MathF.Max(0f, -MathF.Sin(MathF.Tau * j / Around));
                var hang = neck ? 0.35f + 0.55f * under : 0.06f;
                // 깃마다 길이와 들림이 조금씩 다르다
                var odd = Odd(i * 31 + j);
                var lift = 0.0035f + 0.0030f * odd + (neck ? 0.004f * under : 0f) + puff * 0.010f;
                var tip = Vector3.Lerp(_skin[mid * Around + j], _skin[back * Around + j], 0.75f + 0.45f * odd + hang) + n * lift;
                // 뒤통수의 마지막 줄은 목덜미 위로 늘어진다. 고개를 돌려도 이음매가 드러나지 않는다
                if (i > Nape && i < Nape + 4) tip = from + (_skin[mid * Around + j] - from) * (2.3f + 0.5f * odd) + n * (lift * 1.5f);
                Vector3 left = _skin[mid * Around + (j + 1) % Around], right = _skin[mid * Around + (j + Around - 1) % Around];
                var heart = _skin[mid * Around + j] + n * (lift * 1.15f);
                var squeeze = neck ? 0.72f : 0.98f;
                left = Vector3.Lerp(heart, left, squeeze) + n * (lift * 0.5f);
                right = Vector3.Lerp(heart, right, squeeze) + n * (lift * 0.5f);
                var u = (4 + ((i * 7 + j) & 1)) * Column;
                var lit = Sky(n);
                var side = Vector3.Normalize(left - right);
                var at = _nv;
                Put(from + n * 0.0008f, n, new Vector2(u + Column * 0.5f, 0.02f), lit * 0.84f);
                Put(left, Vector3.Normalize(n + side * 0.14f), new Vector2(u + Column * 0.94f, 0.26f), lit * 0.95f);
                Put(right, Vector3.Normalize(n - side * 0.14f), new Vector2(u + Column * 0.06f, 0.26f), lit * 0.95f);
                Put(heart, n, new Vector2(u + Column * 0.5f, 0.26f), lit);
                Put(tip, n, new Vector2(u + Column * 0.5f, 0.48f), lit);
                Tri(at, at + 1, at + 3);
                Tri(at, at + 3, at + 2);
                Tri(at + 1, at + 4, at + 3);
                Tri(at + 3, at + 4, at + 2);
            }
    }

    private static float Odd(int n)
    {
        var v = MathF.Sin(n * 12.9898f) * 43758.547f;
        return v - MathF.Floor(v);
    }

    // ── 부리와 눈 ────────────────────────────────────────────────

    /// <summary>윗부리의 자리, 등과 밑, 반너비. 등이 굽고 끝이 갈고리로 내려온다.</summary>
    private static readonly (float X, float Top, float Low, float W)[] Upper = [(0.032f, 0.0195f, -0.008f, 0.0185f), (0.054f, 0.0190f, -0.007f, 0.0160f), (0.078f, 0.0155f, -0.006f, 0.0125f), (0.100f, 0.0085f, -0.007f, 0.0085f), (0.116f, -0.0010f, -0.0105f, 0.0045f), (0.125f, -0.0110f, -0.0150f, 0.0012f)];
    private static readonly (float X, float Top, float Low, float W)[] Lower = [(0.032f, -0.008f, -0.0245f, 0.0155f), (0.058f, -0.007f, -0.0220f, 0.0125f), (0.085f, -0.006f, -0.0170f, 0.0085f), (0.110f, -0.0075f, -0.0100f, 0.0014f)];

    private void Beak(in CrowPose p, Quaternion head, Vector3 skull)
    {
        Bill(Upper, 0.25f * p.Gape);
        Bill(Lower, -p.Gape);
        // 콧등에서 부리 밑동을 덮는 뻣뻣한 털
        for (var k = -2; k <= 2; k++)
        {
            var (s, c) = MathF.SinCos(k * 0.52f);
            Plume(Place(new Vector3(0.028f, s * 0.021f, -0.002f + c * 0.022f)), Turn(new Vector3(1f, -s * 0.24f, -0.20f * c)), Turn(new Vector3(0.1f, s, c)), 0.034f, 0.0075f, 0f, 4 + (k & 1), 0.9f, 2, 0.5f);
        }
        for (var side = -1; side <= 1; side += 2)
        {
            var eye = new Vector3(0.0200f, side * 0.0375f, 0.0110f);
            var look = Vector3.Normalize(new Vector3(0.28f, side, 0.12f));
            Dome(Place(eye), Turn(look), 0.0088f, Black);
            Dome(Place(eye + look * 0.0056f + new Vector3(0.002f, 0f, 0.0032f)), Turn(look), 0.0024f, Glint);
        }
        Vector3 Place(Vector3 v) => Out(skull + Vector3.Transform(v, head));
        Vector3 Turn(Vector3 v) => Way(Vector3.Transform(Vector3.Normalize(v), head));
        void Bill((float X, float Top, float Low, float W)[] cuts, float open)
        {
            const int sides = 8;
            var hinge = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -open);
            Vector3 Swing(Vector3 v) => Vector3.Transform(v - new Vector3(0.030f, 0f, -0.008f), hinge) + new Vector3(0.030f, 0f, -0.008f);
            var at = _nv;
            for (var i = 0; i < cuts.Length; i++)
            {
                var (x, top, low, w) = cuts[i];
                for (var j = 0; j < sides; j++)
                {
                    var (s, c) = MathF.SinCos(MathF.Tau * j / sides);
                    var z = (top + low) * 0.5f + s * (top - low) * 0.5f;
                    Put(Place(Swing(new Vector3(x, c * w, z))), Turn(Vector3.Transform(new Vector3(0.15f, c, s), hinge)), Horn + new Vector2(0.05f * (i / (cuts.Length - 1f) - 0.5f), 0.02f * c), 0.55f + 0.45f * MathF.Max(0f, s + 0.4f) / 1.4f);
                }
            }
            for (var i = 0; i < cuts.Length - 1; i++)
                for (var j = 0; j < sides; j++)
                {
                    int a = at + i * sides + j, b = at + i * sides + (j + 1) % sides;
                    Tri(a, b, b + sides);
                    Tri(a, b + sides, a + sides);
                }
        }
    }

    private void Dome(Vector3 at, Vector3 n, float r, Vector2 uv)
    {
        var (x, y) = Basis(n);
        var first = _nv;
        Put(at + n * r * 0.7f, n, uv, 1f);
        for (var j = 0; j < 6; j++)
        {
            var (s, c) = MathF.SinCos(MathF.Tau * j / 6f);
            Put(at + (x * c + y * s) * r, Vector3.Normalize(n + (x * c + y * s) * 1.2f), uv, 1f);
        }
        for (var j = 0; j < 6; j++) Tri(first, first + 1 + j, first + 1 + (j + 1) % 6);
    }

    // ── 깃 ───────────────────────────────────────────────────────

    private static readonly (float T, float W)[] LongCut = [(0f, 0.42f), (0.30f, 0.94f), (0.66f, 1f), (0.90f, 0.70f), (1f, 0f)], ShortCut = [(0f, 0.55f), (0.55f, 1f), (0.86f, 0.70f), (1f, 0f)];

    /// <summary>깃 한 장. 깃대가 솟고 양쪽 깃판이 처진 판이라 깃마다 빛이 갈린다. <paramref name="slim"/> 만큼 끝이 좁아진다.</summary>
    private void Plume(Vector3 at, Vector3 dir, Vector3 up, float length, float width, float bend, int column, float open, int cut = 0, float slim = 0f)
    {
        var side = Vector3.Normalize(Vector3.Cross(up, dir));
        up = Vector3.Cross(dir, side);
        var rows = cut == 0 ? LongCut : ShortCut;
        var first = _nv;
        var u = column * Column;
        foreach (var (t, w) in rows)
        {
            var half = width * w * (1f - slim * t * t);
            var c = at + dir * (length * t) + up * (bend * length * t * t);
            var fall = up * (half * 0.20f);
            var n = Vector3.Normalize(up - dir * (2f * bend * t));
            var (v, lit) = (cut == 0 ? 0.01f + 0.98f * t : 0.02f + 0.46f * t, open * (0.62f + 0.38f * t));
            Put(c - side * half - fall, Vector3.Normalize(n - side * 0.24f), new Vector2(u + Column * 0.06f, v), lit);
            Put(c, n, new Vector2(u + Column * 0.5f, v), lit);
            Put(c + side * half - fall, Vector3.Normalize(n + side * 0.24f), new Vector2(u + Column * 0.94f, v), lit);
        }
        for (var r = 0; r < rows.Length - 1; r++)
            for (var k = 0; k < 2; k++)
            {
                var a = first + r * 3 + k;
                Tri(a, a + 1, a + 4);
                if (r < rows.Length - 2) Tri(a, a + 4, a + 3);
                else if (k == 0) Tri(a, a + 4, a + 3);
            }
    }

    private void TailFan(in CrowPose p)
    {
        // 가운데 깃이 맨 위에 얹힌다
        for (var m = 5; m >= -5; m--)
        {
            var k = m / 5f;
            var (s, c) = MathF.SinCos(k * (0.085f + 0.44f * p.Fan));
            var dir = Vector3.Normalize(new Vector3(-c, s, -p.Tail - 0.03f * k * k));
            Plume(Out(new Vector3(-0.150f, 0.012f * k, 0.010f - 0.004f * MathF.Abs(k))), Way(dir), Way(Vector3.Normalize(new Vector3(0f, 0.25f * k, 1f))),
                0.225f - 0.024f * k * k, 0.0175f + 0.004f * p.Fan, 0.03f - 0.06f * p.Fan * p.Tail, m & 3, 0.92f - 0.10f * MathF.Abs(k), 0, 0.15f);
        }
    }

    // ── 날개 ─────────────────────────────────────────────────────

    private const float Wrist = 0.165f;
    private static readonly float[] Primaries = [0.165f, 0.180f, 0.198f, 0.218f, 0.238f, 0.255f, 0.262f, 0.255f, 0.232f, 0.190f];

    private void Wing(in CrowPose p, int side)
    {
        var (arm, hand, open, twist) = (p.Arm, p.Hand, p.Open, p.Twist);
        var (armUp, armOut) = MathF.SinCos(arm);
        var (handUp, handOut) = MathF.SinCos(hand);
        var shoulder = new Vector3(0.070f, side * 0.050f, 0.040f);

        // 편 날개: u = 어깨에서 바깥으로, v = 앞으로, h = 위로. 손목에서 한 번 꺾인다
        Vector3 Spread(float u, float v, float h)
        {
            var (a, b) = (MathF.Min(u, Wrist), MathF.Max(0f, u - Wrist));
            var (up, flat) = u <= Wrist ? (armUp, armOut) : (handUp, handOut);
            return shoulder + new Vector3(v, side * (a * armOut + b * handOut - h * up), a * armUp + b * handUp + h * flat + v * twist);
        }
        // 접은 날개: 몸 옆면에 붙은 자리. x = 앞뒤, z = 높이, off = 겹친 두께
        Vector3 Folded(float x, float z, float off)
        {
            var i = 0;
            while (i < Trunk.Length - 2 && Trunk[i + 1].X < x) i++;
            var t = Math.Clamp((x - Trunk[i].X) / (Trunk[i + 1].X - Trunk[i].X), 0f, 1f);
            var (w, h, mid) = (float.Lerp(Trunk[i].W, Trunk[i + 1].W, t), float.Lerp(Trunk[i].H, Trunk[i + 1].H, t), float.Lerp(Trunk[i].Z, Trunk[i + 1].Z, t));
            var e = Math.Clamp((z - mid) / h, -0.97f, 0.97f);
            return new Vector3(x, side * (w * MathF.Sqrt(1f - e * e) + off + 0.004f), z);
        }
        void Quill((float U, float V, float H) at, float fan, float theta, (Vector3 From, Vector3 To) rest, float length, float width, float bend, int column, float lit, int cut, float slim)
        {
            var (fs, fc) = MathF.SinCos(fan);
            var (ts, tc) = MathF.SinCos(theta);
            var spread = Vector3.Normalize(new Vector3(-fc, side * fs * tc, fs * ts - fc * twist));
            var fold = Vector3.Normalize(rest.To - rest.From);
            var mid = (rest.From + rest.To) * 0.5f;
            var dir = Vector3.Normalize(Vector3.Lerp(fold, spread, open));
            var up = Vector3.Normalize(Vector3.Lerp(Vector3.Normalize(new Vector3(-0.05f, mid.Y * 1.25f, MathF.Max(0.012f, mid.Z + 0.018f))), new Vector3(twist, -side * ts, tc), open));
            up = Vector3.Normalize(up - dir * Vector3.Dot(up, dir));
            Plume(Out(Vector3.Lerp(rest.From, Spread(at.U, at.V, at.H), open)), Way(dir), Way(up), length, width, bend * open, column, lit, cut, slim);
        }
        (Vector3, Vector3) Lay(float x, float z, float off, float length, float toZ, float toOff)
        {
            var from = Folded(x, z, off);
            return (from, Folded(x - length, toZ, toOff));
        }

        // 팔뼈를 싼 살. 접으면 몸 안으로 들어간다
        if (open > 0.05f)
        {
            Vector3 a = Out(Vector3.Lerp(shoulder * 0.6f, Spread(0f, 0f, 0f), open)), b = Out(Vector3.Lerp(shoulder * 0.6f, Spread(Wrist, 0.040f, 0f), open)), c = Out(Vector3.Lerp(shoulder * 0.6f, Spread(0.245f, 0.034f, 0f), open));
            Limb(a, b, 0.013f * open, 0.008f * open, 6, Down, 0.8f);
            Limb(b, c, 0.008f * open, 0.002f, 6, Down, 0.8f);
        }

        // 첫째날개깃: 손에 달려 부채처럼 펴지고 끝이 손가락처럼 갈라진다. 접으면 허리 위로 길게 모인다
        for (var k = 9; k >= 0; k--)
        {
            var t = k / 9f;
            var length = Primaries[k];
            var turn = 0.42f + 1.02f * MathF.Pow(t, 0.9f);
            Quill((Wrist + 0.078f * t, 0.034f - 0.006f * t, -0.002f), turn, float.Lerp((arm + hand) * 0.5f, hand, MathF.Min(1f, k / 3f)),
                Lay(-0.022f - 0.014f * t, -0.020f - 0.016f * t, 0.009f - 0.0003f * k, length * 0.98f, 0.020f - 0.016f * t, 0.008f - 0.0006f * k),
                length, 0.0155f, p.Bend * (0.6f + 0.6f * t), k & 3, 0.80f, 0, 0.15f + 0.42f * t);
        }
        // 둘째날개깃: 팔에 달린다. 맨 안쪽 것이 등에 얹혀 접은 날개의 윗선이 된다
        for (var k = 11; k >= 0; k--)
        {
            var t = k / 11f;
            var length = 0.148f + 0.012f * MathF.Sin(MathF.PI * t);
            var (u, v) = Arm(t);
            Quill((u, v, 0f), 0.02f + 0.42f * t * t, float.Lerp(arm, (arm + hand) * 0.5f, t * t),
                Lay(0.040f - 0.030f * t, 0.054f - 0.068f * t, 0.018f - 0.005f * t, length * 0.98f, 0.034f - 0.032f * t, 0.015f - 0.004f * t),
                length, 0.0165f, p.Bend * 0.5f, k + 1 & 3, 0.88f, 0, 0.05f);
        }
        // 덮깃: 손의 것 한 줄, 팔의 것 세 줄. 위로 갈수록 짧다
        for (var k = 8; k >= 0; k--)
        {
            var t = k / 8f;
            Quill((Wrist + 0.072f * t, 0.041f - 0.006f * t, 0.005f), 0.42f + 0.95f * t, hand, Lay(0.030f - 0.012f * t, -0.022f - 0.018f * t, 0.013f, 0.080f, -0.008f - 0.014f * t, 0.012f), 0.092f - 0.022f * t, 0.0135f, 0.02f, 4 + (k & 1), 0.92f, 1, 0.2f);
            Quill((Wrist + 0.066f * t, 0.048f - 0.008f * t, 0.009f), 0.40f + 0.90f * t, hand, Lay(0.056f - 0.008f * t, -0.026f - 0.016f * t, 0.015f, 0.048f, -0.018f - 0.016f * t, 0.015f), 0.050f - 0.012f * t, 0.0115f, 0f, 4 + (k & 1), 0.95f, 1, 0.1f);
        }
        for (var row = 0; row < 3; row++)
        {
            var count = 12 - row;
            var length = 0.074f - 0.016f * row;
            for (var k = count - 1; k >= 0; k--)
            {
                var t = (k + 0.5f * (row & 1)) / (count - 1f);
                var (u, v) = Arm(t);
                // 어깨에서 손목까지 앞날에 팽팽한 막이 있어 덮깃은 팔보다 앞에서 시작한다
                v = float.Lerp(v + 0.008f, 0.014f + 0.040f * t, row * 0.5f);
                Quill((u, v, 0.006f + 0.004f * row), 0.02f + 0.34f * t * t, arm, Lay(0.074f + 0.017f * row, 0.054f - 0.082f * t, 0.020f + 0.003f * row, length * 0.95f, 0.046f - 0.070f * t, 0.020f + 0.002f * row),
                    length, 0.0150f - 0.0010f * row, 0f, 4 + (k + row & 1), 1f, 1, 0.05f);
            }
        }
        static (float U, float V) Arm(float t)
        {
            // 어깨 → 팔꿈치(뒤로 처짐) → 손목(앞으로 나옴)
            var u = 0.006f + 0.154f * t;
            return (u, t < 0.32f ? -0.010f - 0.075f * t : -0.034f + 0.100f * (t - 0.32f));
        }
    }

    // ── 다리 ─────────────────────────────────────────────────────

    private void Leg(in CrowPose p, int side)
    {
        var (step, lift) = side > 0 ? (p.Step.X, p.Lift.X) : (p.Step.Y, p.Lift.Y);
        var hip = Out(new Vector3(-0.004f, side * 0.036f, -0.045f));
        var foot = Vector3.Lerp(new Vector3(0.012f + step, side * 0.038f, 0.005f + lift), Out(new Vector3(-0.150f, side * 0.026f, -0.052f)), p.Tuck);
        var ankle = Vector3.Lerp(Vector3.Lerp(hip, foot, 0.42f) + new Vector3(-0.026f - lift * 0.4f, 0f, 0f), Out(new Vector3(-0.075f, side * 0.032f, -0.068f)), p.Tuck);
        // 허벅지는 깃바지에 싸여 있다
        Limb(hip, ankle, 0.031f, 0.0095f, 8, Down, 0.55f);
        for (var j = 0; j < 7; j++)
        {
            var (s, c) = MathF.SinCos(MathF.Tau * j / 7f);
            var n = new Vector3(c, s, 0f);
            var dir = Vector3.Normalize(ankle - hip);
            Plume(Vector3.Lerp(hip, ankle, 0.22f) + n * 0.022f, Vector3.Normalize(dir - n * 0.20f), n, Vector3.Distance(hip, ankle) * 0.92f, 0.012f, 0f, 4 + (j & 1), 0.62f, 1);
        }
        Limb(ankle, foot, 0.0062f, 0.0050f, 6, Scale, 0.75f);
        var ahead = Vector3.Normalize(Vector3.Lerp(Vector3.UnitX, Way(new Vector3(-0.8f, 0f, -0.35f)), p.Tuck));
        var down = Vector3.Lerp(Vector3.UnitZ, Way(Vector3.UnitZ), p.Tuck);
        var out1 = Vector3.Normalize(Vector3.Cross(down, ahead));
        for (var k = 0; k < 4; k++)
        {
            var (s, c) = MathF.SinCos(k == 3 ? MathF.PI : (k - 1) * 0.42f);
            var dir = ahead * c + out1 * s;
            var length = (k switch { 1 => 0.056f, 3 => 0.034f, _ => 0.046f }) * (1f - 0.45f * p.Tuck);
            // 들린 발은 발가락을 오므린다
            var curl = MathF.Min(1f, lift * 14f) * 0.6f;
            Vector3 knuckle = foot + dir * (length * 0.55f) + down * 0.0035f - down * (length * 0.45f * curl), tip = foot + dir * (length * (1f - 0.35f * curl)) - down * (0.0035f + length * curl);
            Limb(foot, knuckle, 0.0050f, 0.0042f, 5, Scale, 0.7f);
            Limb(knuckle, tip, 0.0042f, 0.0008f, 5, Scale, 0.7f);
        }
    }

    private void Limb(Vector3 a, Vector3 b, float ra, float rb, int sides, Vector2 uv, float open)
    {
        var axis = b - a;
        if (axis.LengthSquared() < 1e-10f) return;
        axis = Vector3.Normalize(axis);
        var (x, y) = Basis(axis);
        var at = _nv;
        for (var e = 0; e < 2; e++)
            for (var j = 0; j < sides; j++)
            {
                var (s, c) = MathF.SinCos(MathF.Tau * j / sides);
                var n = x * c + y * s;
                Put((e == 0 ? a : b) + n * (e == 0 ? ra : rb), n, uv + new Vector2(0.02f * c, 0.09f * (e - 0.5f)), open * Sky(n));
            }
        for (var j = 0; j < sides; j++)
        {
            int p = at + j, q = at + (j + 1) % sides;
            Tri(p, q, q + sides);
            Tri(p, q + sides, p + sides);
        }
    }

    private static (Vector3 X, Vector3 Y) Basis(Vector3 n)
    {
        var x = Vector3.Normalize(Vector3.Cross(MathF.Abs(n.Z) < 0.9f ? Vector3.UnitZ : Vector3.UnitX, n));
        return (x, Vector3.Cross(n, x));
    }

    private void Put(Vector3 p, Vector3 n, Vector2 uv, float open)
    {
        if (_nv == _v.Length) Array.Resize(ref _v, _v.Length * 2);
        _v[_nv++] = new Vertex(p, n, uv, open);
    }

    private void Tri(int a, int b, int c)
    {
        if (_ni + 3 > _i.Length) Array.Resize(ref _i, _i.Length * 2);
        (_i[_ni], _i[_ni + 1], _i[_ni + 2]) = (a, b, c);
        _ni += 3;
    }
}
