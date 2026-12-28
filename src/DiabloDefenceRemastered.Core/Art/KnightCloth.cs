using System.Runtime.InteropServices;

namespace DiabloDefenceRemastered.Core.Art;

/// <summary>천이 부딪히는 몸의 마디.</summary>
public readonly record struct KnightCapsule(Vector3 A, Vector3 B, float R);

/// <summary>그릴 천의 한 점: 자리와, 쉬는 모양에서 지금까지 돌아간 틀의 첫째·둘째 기둥.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct KnightFold
{
    public Vector3 At, X, Y;
}

/// <summary>
/// 기사의 허리 자락·앞치마·망토(2026-12-27). 성긴 격자를 물리로 풀고, 그릴 때는 매끈하게 이어 모형의 잔주름을 다시 얹는다.
/// 셈은 모형을 만든 도구(<c>moves.py</c>, 자리는 <c>tools/GateKnight/README.md</c>)와 같다. 자리는 모형 단위이고 월드에 붙어 있어 몸이 움직이면 천이 끌려온다.
/// </summary>
public sealed class KnightCloth
{
    private const int Rounds = 10;
    private const float Gravity = -55f, Fastest = .9f, Floor = .10f;

    /// <summary>매단 뼈, 푸는 격자의 칸 수, 그리는 격자의 칸 수, 매단 줄의 수.</summary>
    public readonly int Bone, Nu, Nv, Ru, Rv, Pin;
    private readonly bool _cloak;
    private readonly KnightRelief[] _armor;
    private readonly Vector3[] _rest, _x, _was, _pinned, _wide, _smooth, _axis;
    private readonly float[] _across, _down, _across2, _down2, _fold;
    private readonly (int I, Vector4 W)[] _columns, _rows;
    private Vector3 _middle;
    private bool _placed;

    /// <param name="rest">푸는 격자의 쉬는 자리(뼈 기준, 줄마다 Nu + 1).</param>
    /// <param name="fold">그리는 격자에 얹는 주름의 높이(앞뒤 방향).</param>
    /// <param name="armor">망토가 파고들지 못하는 등과 허리의 갑옷. 비우면 마디에만 부딪힌다.</param>
    public KnightCloth(int bone, int nu, int nv, int ru, int rv, int pin, Vector3[] rest, float[] fold, bool cloak, KnightRelief[]? armor = null)
    {
        (Bone, Nu, Nv, Ru, Rv, Pin, _rest, _fold, _cloak, _armor) = (bone, nu, nv, ru, rv, pin, [.. rest], fold, cloak, armor ?? []);
        rest = _rest;
        int w = nu + 1, h = nv + 1;
        // 맨 윗줄은 옷깃 밑에 물려 두고, 그 아래는 갑옷 밖으로 꺼낸다. 모형에서는 등판 속에 있었다.
        for (var k = w; k < rest.Length; k++)
            foreach (var plate in _armor) plate.Push(ref rest[k], Clear(k / w));
        (_x, _was, _pinned) = (new Vector3[w * h], new Vector3[w * h], new Vector3[pin * w]);
        _across = Gaps(1, 0);
        _across2 = Gaps(2, 0);
        _down = Gaps(0, 1);
        _down2 = Gaps(0, 2);
        _columns = Stops(nu, ru);
        _rows = Stops(nv, rv);
        _wide = new Vector3[h * (ru + 1)];
        _smooth = new Vector3[Points];
        _axis = new Vector3[Points * 3];
        Smooth(_rest, _rest, 0f, Vector3.Zero);
        // 주름은 모형에서 앞뒤 방향으로 쟀다. 면이 거꾸로 감긴 천이면 부호를 바꿔 같은 쪽으로 솟게 한다.
        float facing = 0f;
        for (var j = 0; j <= rv; j++)
            for (var i = 0; i <= ru; i++)
            {
                int k = j * (ru + 1) + i;
                var (t, b, n) = Frame(i, j);
                (_axis[k * 3], _axis[k * 3 + 1], _axis[k * 3 + 2]) = (t, b, n);
                facing += n.Y;
            }
        if (facing < 0f)
            for (var k = 0; k < _fold.Length; k++) _fold[k] = -_fold[k];

        float[] Gaps(int du, int dv)
        {
            var gap = new float[w * h];
            for (var j = 0; j + dv < h; j++)
                for (var i = 0; i + du < w; i++) gap[j * w + i] = Vector3.Distance(rest[j * w + i], rest[(j + dv) * w + i + du]);
            return gap;
        }
    }

    // 주름의 골이 갑옷에 닿지 않을 만큼 띄운다. 매단 줄은 옷깃에서 자연스럽게 나오도록 덜 띄운다.
    private float Clear(int row) => row < Pin ? .12f : Gap;
    private const float Gap = .22f;

    /// <summary>그리는 격자의 점 수.</summary>
    public int Points => (Ru + 1) * (Rv + 1);

    /// <summary>그리는 격자에서 쉬는 자리(주름을 얹은)와 면이 보는 쪽.</summary>
    public (Vector3 At, Vector3 Normal) RestOf(int point)
    {
        Smooth(_rest, _rest, 0f, Vector3.Zero, point / (Ru + 1));
        var n = _axis[point * 3 + 2];
        return (_smooth[point] + n * _fold[point], n);
    }

    private static (int, Vector4)[] Stops(int cells, int fine)
    {
        var stops = new (int, Vector4)[fine + 1];
        for (var i = 0; i <= fine; i++)
        {
            float at = (float)i / fine * cells;
            int k = Math.Min((int)at, cells - 1);
            float f = at - k, g = f * f, c = g * f;
            stops[i] = (k, new Vector4(-f + 2f * g - c, 2f - 5f * g + 3f * c, f + 4f * g - 3f * c, c - g) * .5f);
        }
        return stops;
    }

    /// <summary>쉬는 모양 그대로 몸에 매단다.</summary>
    public void Hang(ReadOnlySpan<KnightBone> bones)
    {
        ref readonly var bone = ref bones[Bone];
        for (var k = 0; k < _x.Length; k++) _was[k] = _x[k] = bone.At(_rest[k]);
        _placed = true;
        _middle = Middle(bone);
    }

    /// <summary>다른 몸에서 가라앉힌 모양을 이 자리로 옮겨 온다.</summary>
    public void Take(KnightCloth from, in KnightBone root)
    {
        for (var k = 0; k < _x.Length; k++) _was[k] = _x[k] = root.At(from._x[k]);
        _middle = root.At(from._middle);
        _placed = from._placed;
    }

    private Vector3 Middle(in KnightBone bone)
    {
        var sum = Vector3.Zero;
        for (var k = 0; k < _pinned.Length; k++) sum += _pinned[k] = bone.At(_rest[k]);
        return sum / _pinned.Length;
    }

    /// <summary>한 틱을 푼다.</summary>
    /// <param name="behind">몸의 뒤쪽(수평).</param>
    /// <param name="heavy">움직임이 죽는 정도. 0 이면 살아 있는 천, 1 이면 굳은 돌이다.</param>
    public void Step(ReadOnlySpan<KnightBone> bones, ReadOnlySpan<KnightCapsule> body, Vector3 behind, Vector3 wind, float dt, float heavy = 0f)
    {
        if (!_placed) Hang(bones);
        ref readonly var bone = ref bones[Bone];
        int w = Nu + 1, h = Nv + 1;
        var middle = Middle(bone);
        var carried = middle - _middle;
        _middle = middle;
        var fall = (new Vector3(0f, 0f, Gravity) + wind) * (dt * dt) * (1f - heavy);
        for (var j = 0; j < h; j++)
        {
            float f = (float)j / Nv, keep = (1f - .055f * (1f + f)) * (1f - heavy);
            var drag = carried * (.045f * (1f + .4f * (1f - f)));
            for (var k = j * w; k < j * w + w; k++)
            {
                var v = (_x[k] - _was[k]) * keep + drag;
                float speed = v.Length();
                if (speed > Fastest) v *= Fastest / speed;
                _was[k] = _x[k];
                _x[k] += v + fall;
            }
        }
        var back = Vector3.Normalize(bones[KnightBones.Chest].Y) * .75f + behind * .25f;
        back = Vector3.Normalize(back);
        // 거꾸로 구르는 동안에는 자락이 어깨보다 위로 넘어간다.
        float over = .9f + 14f * Math.Clamp(1f - bones[KnightBones.Chest].Z.Z / .55f, 0f, 1f);
        for (var round = 0; round < Rounds; round++)
        {
            Array.Copy(_pinned, _x, _pinned.Length);
            for (var start = 0; start < 2; start++)
            {
                for (var j = 0; j < h; j++)
                    for (var i = start; i + 1 < w; i += 2) Tie(j * w + i, 1, _across, 1f);
                for (var j = start; j + 1 < h; j += 2)
                    for (var i = 0; i < w; i++) Tie(j * w + i, w, _down, 1f);
            }
            for (var start = 0; start < 4; start++)
            {
                for (var j = start; j + 2 < h; j += 4)
                    for (var i = 0; i < w; i++) Tie(j * w + i, 2 * w, _down2, .35f);
                for (var j = 0; j < h; j++)
                    for (var i = start; i + 2 < w; i += 4) Tie(j * w + i, 2, _across2, .5f);
            }
            bool touch = (round & 1) != 0;
            for (var k = 0; k < _x.Length; k++)
            {
                var p = _x[k];
                if (touch)
                    foreach (ref readonly var c in body)
                    {
                        var ab = c.B - c.A;
                        var q = p - c.A - ab * Math.Clamp(Vector3.Dot(p - c.A, ab) / ab.LengthSquared(), 0f, 1f);
                        float d = q.LengthSquared();
                        if (d < c.R * c.R) p += q * (c.R / MathF.Max(1e-3f, MathF.Sqrt(d)) - 1f);
                    }
                if (touch && k >= _pinned.Length)
                    foreach (var plate in _armor)
                    {
                        ref readonly var hold = ref bones[plate.Bone];
                        var d = p - hold.T;
                        var q = new Vector3(Vector3.Dot(d, hold.X), Vector3.Dot(d, hold.Y), Vector3.Dot(d, hold.Z));
                        if (plate.Push(ref q, Gap)) p = hold.At(q);
                    }
                if (_cloak)
                {
                    // 망토는 등 쪽에 머문다: 어깨 줄에서 등을 따라 내린 면보다 앞으로 못 넘어가고, 어깨보다 높이 솟지 않는다.
                    float ahead = Vector3.Dot(p - middle, back) + .25f;
                    if (ahead < 0f) p -= back * ahead;
                    float high = middle.Z + over - .25f * (k / w) / Nv;
                    if (p.Z > high) p.Z = high + (p.Z - high) * .6f;
                }
                if (p.Z < Floor) p.Z = Floor;
                _x[k] = p;
            }
        }
        Array.Copy(_pinned, _x, _pinned.Length);
    }

    private void Tie(int k, int to, float[] gap, float soft)
    {
        ref var a = ref _x[k];
        ref var b = ref _x[k + to];
        var d = b - a;
        float len = d.Length();
        if (len < 1e-6f) return;
        d *= (len - gap[k]) / len * .5f * soft;
        a += d;
        b -= d;
    }

    /// <summary>지난 틱과 지금 틱의 사이(<paramref name="mix"/>)를 그릴 격자로 편다. <paramref name="origin"/> 은 발밑의 자리다.</summary>
    public void Drape(float mix, Vector3 origin, Span<KnightFold> to)
    {
        Smooth(_was, _x, mix, origin);
        for (var j = 0; j <= Rv; j++)
            for (var i = 0; i <= Ru; i++)
            {
                int k = j * (Ru + 1) + i;
                var (t, b, n) = Frame(i, j);
                Vector3 t0 = _axis[k * 3], b0 = _axis[k * 3 + 1], n0 = _axis[k * 3 + 2];
                ref var o = ref to[k];
                o.At = _smooth[k] + n * _fold[k];
                if (o.At.Z < .06f) o.At.Z = .06f;
                o.X = t * t0.X + b * b0.X + n * n0.X;
                o.Y = t * t0.Y + b * b0.Y + n * n0.Y;
            }
    }

    // 격자 모서리가 드러나지 않게 두 방향으로 매끈히 잇는다.
    private void Smooth(Vector3[] was, Vector3[] now, float mix, Vector3 origin, int only = -1)
    {
        int w = Nu + 1, fine = Ru + 1;
        for (var j = 0; j <= Nv; j++)
        {
            int row = j * w;
            for (var i = 0; i < fine; i++)
            {
                var (k, f) = _columns[i];
                _wide[j * fine + i] = At(row + Math.Max(0, k - 1)) * f.X + At(row + k) * f.Y + At(row + k + 1) * f.Z + At(row + Math.Min(Nu, k + 2)) * f.W;
            }
        }
        for (var j = only < 0 ? 0 : only; j <= (only < 0 ? Rv : only); j++)
        {
            var (k, f) = _rows[j];
            int a = Math.Max(0, k - 1) * fine, b = k * fine, c = (k + 1) * fine, d = Math.Min(Nv, k + 2) * fine;
            for (var i = 0; i < fine; i++) _smooth[j * fine + i] = _wide[a + i] * f.X + _wide[b + i] * f.Y + _wide[c + i] * f.Z + _wide[d + i] * f.W;
        }

        Vector3 At(int k) => Vector3.Lerp(was[k], now[k], mix) - origin;
    }

    private (Vector3 T, Vector3 B, Vector3 N) Frame(int i, int j)
    {
        int w = Ru + 1, k = j * w + i;
        var u = _smooth[k + (i < Ru ? 1 : 0)] - _smooth[k - (i > 0 ? 1 : 0)];
        var v = _smooth[k + (j < Rv ? w : 0)] - _smooth[k - (j > 0 ? w : 0)];
        var n = Vector3.Cross(u, v);
        float len = n.Length();
        n = len > 1e-9f ? n / len : Vector3.UnitY;
        var t = u.LengthSquared() > 1e-12f ? Vector3.Normalize(u) : Vector3.UnitX;
        return (t, Vector3.Cross(n, t), n);
    }

    /// <summary>자세에서 천이 부딪히는 마디를 뽑는다.</summary>
    public static void Bodies(ReadOnlySpan<KnightBone> m, Span<KnightCapsule> to)
    {
        for (var side = 0; side < 2; side++)
        {
            var (s, e, _, h, k, a) = GateKnightRig.RestOf(side);
            ref readonly var thigh = ref m[KnightBones.Of(side, KnightBones.Thigh)];
            ref readonly var shin = ref m[KnightBones.Of(side, KnightBones.Shin)];
            to[side * 3] = new(thigh.At(h), thigh.At(k), 1.12f);
            to[side * 3 + 1] = new(shin.At(k), shin.At(a), .98f);
            to[side * 3 + 2] = new(m[KnightBones.Of(side, KnightBones.Shoulder)].At(s), m[KnightBones.Of(side, KnightBones.Arm)].At(e), 1f);
        }
        to[6] = new(m[KnightBones.Chest].At(GateKnightRig.Mark(512, 500, 330)), m[KnightBones.Hip].At(GateKnightRig.Mark(512, 500, 640)), 1.45f);
        to[7] = new(m[KnightBones.Hip].At(GateKnightRig.Mark(420, 500, 680)), m[KnightBones.Hip].At(GateKnightRig.Mark(604, 500, 680)), 1.3f);
    }
    public const int BodyCount = 8;
}
