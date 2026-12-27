namespace DiabloDefenceRemastered.Core.Art;

/// <summary>
/// 촉수 하나. 마디를 근육(가고 싶은 곡선)과 관성으로 풀어, 몸이 움직이면 한 박자 늦게 끌려온다.
/// 그릴 때는 고리 <see cref="Rings"/> 개로 매끈하게 잇는다. 빨판은 배 쪽에 두 줄이고 자리는 고리에 적힌 차례(<c>.62</c> 굵기마다 하나)로 셰이더가 새긴다.
/// </summary>
public sealed class KnightLimb
{
    public const int Rings = 40;

    private readonly int _n;
    private readonly float _stiff;
    private readonly float? _floor;
    private readonly float[] _girth = new float[Rings], _cup = new float[Rings];
    private readonly Vector3[] _x, _was;
    private Vector3 _side, _sideWas;
    private float _size, _sizeWas;

    public KnightLimb(float radius, float length, float stiff, float? floor, float seed, int nodes = 18, float tip = .10f)
    {
        (_n, _stiff, _floor, Seed) = (nodes, stiff, floor, seed);
        (_x, _was) = (new Vector3[nodes], new Vector3[nodes]);
        float cup = 0f, last = radius;
        for (var i = 0; i < Rings; i++)
        {
            float u = i / (Rings - 1f), r = radius * (MathF.Pow(1f - u, .85f) * (1f - tip) + tip);
            if (u > .97f) r *= MathF.Sqrt(MathF.Max(0f, 1f - (u - .97f) * (u - .97f) / .0009f));
            // 뿌리의 주름과 고르지 않은 굵기
            r *= 1f + .05f * MathF.Sin(u * length / radius * 2.2f + seed * 6f) * (1f - u) + .10f * MathF.Exp(-u * 9f) * MathF.Sin(u * 60f);
            if (i > 0) cup += length / (Rings - 1) / (.62f * MathF.Max(.02f, (r + last) * .5f));
            (_girth[i], _cup[i], last) = (r, cup, r);
        }
    }

    public float Seed { get; }
    public bool Shown => _size > .02f || _sizeWas > .02f;

    public void Hide() => _size = _sizeWas = 0f;

    /// <summary>한 틱을 푼다. <paramref name="want"/> 는 마디마다 가고 싶은 자리, <paramref name="side"/> 는 배가 보는 쪽이다.</summary>
    public void Step(ReadOnlySpan<Vector3> want, float size, Vector3 side, float dt)
    {
        bool fresh = !Shown;
        (_sizeWas, _size) = (_size, size);
        (_sideWas, _side) = (_side, Vector3.Normalize(side));
        if (fresh)
        {
            want[.._n].CopyTo(_x);
            _x.CopyTo(_was, 0);
            _sideWas = _side;
            return;
        }
        for (var i = 0; i < _n; i++)
        {
            float k = Math.Clamp(_stiff * (1.25f - i / (_n - 1f)) * dt * 2.2f, 0f, 1f);
            var at = _x[i] + (_x[i] - _was[i]) * .675f + (want[i] - _x[i]) * k;
            _was[i] = _x[i];
            _x[i] = i < 2 ? want[i] : at;
        }
        for (var round = 0; round < 4; round++)
            for (var i = 1; i < _n; i++)
            {
                float gap = Vector3.Distance(want[i], want[i - 1]);
                var d = _x[i] - _x[i - 1];
                float len = d.Length();
                if (len < 1e-6f) continue;
                _x[i] = _x[i - 1] + d * (Math.Clamp(len, gap * .8f, gap * 1.25f) / len);
            }
        if (_floor is { } floor)
            foreach (ref var x in _x.AsSpan()) x.Z = MathF.Max(x.Z, floor);
    }

    /// <summary>고리마다 가운데와 굵기, 배 쪽과 빨판의 차례를 적는다.</summary>
    public void Show(float mix, Vector3 origin, Span<Vector4> rings)
    {
        float girth = MathF.Min(1f, MathF.Pow(MathF.Max(0f, _sizeWas + (_size - _sizeWas) * mix), .6f));
        Span<Vector3> at = stackalloc Vector3[Rings];
        for (var i = 0; i < Rings; i++)
        {
            float f = i / (Rings - 1f) * (_n - 1);
            int k = Math.Min((int)f, _n - 2);
            f -= k;
            float g = f * f, c = g * f;
            at[i] = (Node(k - 1) * (-f + 2f * g - c) + Node(k) * (2f - 5f * g + 3f * c) + Node(k + 1) * (f + 4f * g - 3f * c) + Node(k + 2) * (c - g)) * .5f - origin;
        }
        var side = Vector3.Lerp(_sideWas, _side, mix);
        for (var i = 0; i < Rings; i++)
        {
            var along = at[Math.Min(i + 1, Rings - 1)] - at[Math.Max(i - 1, 0)];
            along = along.LengthSquared() > 1e-10f ? Vector3.Normalize(along) : Vector3.UnitZ;
            side -= along * Vector3.Dot(side, along);
            side = side.LengthSquared() > 1e-8f ? Vector3.Normalize(side) : Vector3.Normalize(Vector3.Cross(along, MathF.Abs(along.X) < .8f ? Vector3.UnitX : Vector3.UnitY));
            rings[i * 2] = new(at[i], _girth[i] * girth);
            rings[i * 2 + 1] = new(side, _cup[i]);
        }

        Vector3 Node(int k)
        {
            k = Math.Clamp(k, 0, _n - 1);
            return Vector3.Lerp(_was[k], _x[k], mix);
        }
    }
}

/// <summary>
/// 투구가 떨어진 기사의 목에서 나온 것들(2026-12-27): 목 둘레의 여섯, 투구를 꿴 굵은 목, 투구 밑으로 늘어진 다섯, 눈구멍을 비집고 나온 둘.
/// 동작에 따라 한쪽으로 젖혔다가 바닥 가까이 훑고(<see cref="KnightMove.Sweep"/>), 땅으로 파고든다(<see cref="KnightMove.Burrow"/>). 닿는 자리는 <see cref="GateKnightBody.Lash"/> 와 같다.
/// </summary>
public sealed class KnightLimbs
{
    private readonly record struct Root(float Az, float El, float Length, float Girth);
    private static readonly Root[] Around =
        [new(-78, -8, 7.6f, .42f), new(66, -2, 8f, .44f), new(-30, 48, 6.4f, .34f), new(112, 30, 7.4f, .40f), new(-122, 26, 7.8f, .40f), new(168, 50, 6.6f, .36f)];
    private static readonly Root[] Hanging = [new(-35, 0, 3.4f, .21f), new(40, 0, 3f, .20f), new(110, 0, 2.6f, .17f), new(-115, 0, 2.9f, .18f), new(180, 0, 2.3f, .17f)];
    private static readonly float[] Eyes = [-24f, 26f];
    /// <summary>목 뿌리와, 투구 안에서 굵은 목이 꿰이는 자리(모형 그림의 자리).</summary>
    private static readonly Vector3 NeckRoot = GateKnightRig.Mark(512, 484, 205), Pierced = GateKnightRig.Mark(512, 440, 150), Under = GateKnightRig.Mark(512, 440, 206);

    private readonly KnightLimb[] _limbs;

    public KnightLimbs()
    {
        var limbs = new List<KnightLimb>();
        for (var k = 0; k < Around.Length; k++) limbs.Add(new KnightLimb(Around[k].Girth, Around[k].Length, 26f, .3f, k + 1));
        limbs.Add(new KnightLimb(.74f, 9f, 34f, .3f, 31, tip: .50f));
        for (var k = 0; k < Hanging.Length; k++) limbs.Add(new KnightLimb(Hanging[k].Girth, Hanging[k].Length, 20f, .25f, k + 40, nodes: 12));
        for (var k = 0; k < Eyes.Length; k++) limbs.Add(new KnightLimb(.13f, 1.7f, 22f, .25f, k + 60, nodes: 10));
        _limbs = [.. limbs];
    }

    public ReadOnlySpan<KnightLimb> All => _limbs;

    public void Hide()
    {
        foreach (var limb in _limbs) limb.Hide();
    }

    /// <summary>투구의 뼈에서 잰 투구 한가운데.</summary>
    internal static Vector3 HelmHeart => Pierced;

    /// <summary>떨어진 투구의 뼈. <paramref name="neck"/> 은 표가 정한 자리(<see cref="GateKnightBody.Neck"/>), <paramref name="loose"/> 는 스스로 흔들리는 정도다.</summary>
    public static KnightBone Helm(ReadOnlySpan<KnightBone> bones, in (Vector3 At, Vector3 Turn) neck, float clock, float loose)
    {
        // 몸이 거꾸로 구르는 동안에는 가슴을 따라 함께 구른다.
        ref readonly var chest = ref bones[KnightBones.Chest];
        var turn = KnightBone.Yaw(Facing(bones));
        if (chest.Z.Z < .55f) turn = KnightBone.Mix(turn, chest.Rotation, Math.Clamp((.55f - chest.Z.Z) / .5f, 0f, 1f));
        var off = neck.At + new Vector3(.28f * MathF.Sin(1.9f * clock), .2f * MathF.Sin(1.3f * clock + 1f), .22f * MathF.Sin(2.3f * clock + 2f)) * loose;
        var tilt = neck.Turn + new Vector3(5f * MathF.Sin(1.7f * clock), 8f * MathF.Sin(1.2f * clock), 7f * MathF.Sin(1.5f * clock + 1f)) * loose;
        return KnightBone.Move(bones[KnightBones.Neck].At(NeckRoot) + turn.Turn(off)) * turn * KnightBone.Euler(tilt.X, tilt.Y, tilt.Z) * KnightBone.Move(-Pierced);
    }

    private static float Facing(ReadOnlySpan<KnightBone> bones)
    {
        // 앞으로 구르는 동안에도 어깨 줄은 눕지 않는다.
        var f = bones[KnightBones.Chest].X;
        return MathF.Atan2(f.Y, f.X);
    }

    /// <summary>한 틱을 푼다. 뼈에는 떨어진 투구(<see cref="Helm"/>)가 이미 들어 있어야 한다.</summary>
    /// <param name="yaw">몸 전체의 돌림.</param>
    /// <param name="age">투구가 떨어진 뒤 지난 시간(초).</param>
    /// <param name="dry">죽어서 말라붙은 정도.</param>
    public void Step(ReadOnlySpan<KnightBone> bones, float yaw, KnightMove move, float t, float age, float clock, float dry, float dt)
    {
        Span<Vector3> want = stackalloc Vector3[18];
        var up = Vector3.UnitZ;
        var root = bones[KnightBones.Neck].At(NeckRoot);
        float chest = Facing(bones);
        for (var k = 0; k < Around.Length; k++)
        {
            var (az, el, length, _) = Around[k];
            float ph = k * 1.9f, grown = Ease(.04f * k, .45f + .05f * k, age), slow = 1f - .85f * dry;
            float a = chest + Rad(az) + .22f * MathF.Sin(clock * 1.5f + ph) * slow, e = Rad(el) + .18f * MathF.Sin(clock * 1.1f + ph * 2f) * slow, len = length * (.15f + .85f * grown);
            var (sa, ca) = MathF.SinCos(a);
            var (se, ce) = MathF.SinCos(e);
            Vector3 d = new(sa * ce, -ca * ce, se), away = new(sa, -ca, 0f), b = root + away * .42f;
            Vector3 c1 = b + up * (len * .42f) + away * (len * .05f), c2 = b + d * (len * .75f) + up * (len * .22f), tip = b + d * (len * .92f) - up * (len * .10f);
            float calm = 1f;
            if (move == KnightMove.Sweep)
            {
                const float at = GateKnightBody.LashAt;
                float w = Ease(at - .55f, at - .18f, t) * (1f - Ease(at + .35f, at + .9f, t)), go = Ease(at - .09f, at + .16f, t);
                if (w > 0f)
                {
                    var (sweep, reach) = GateKnightBody.Lash(t);
                    float q = yaw + Rad(sweep + (k - 2.5f) * 7f), z = 1.2f + .2f * k + (1f - go) * 5.5f * (1f - Ease(at + .16f, at + .3f, t));
                    Vector3 ahead = new(MathF.Sin(q), -MathF.Cos(q), 0f), to = new Vector3(b.X, b.Y, 0f) + ahead * reach + up * z;
                    tip = Vector3.Lerp(tip, to, w);
                    c2 = Vector3.Lerp(c2, b + (to - b) * .62f + up * 2.2f, w);
                    c1 = Vector3.Lerp(c1, b + up * 1.6f + ahead * 1.2f, w);
                    calm = 1f - .6f * w;
                }
            }
            if (move == KnightMove.Burrow)
            {
                float w = Ease(.80f, 1.20f, t) * (1f - Ease(3.4f, 3.9f, t)), q = chest + Rad(az * .55f);
                var into = new Vector3(b.X + MathF.Sin(q) * 3.6f, b.Y - MathF.Cos(q) * 3.6f, -.6f);
                tip = Vector3.Lerp(tip, into, w);
                c2 = Vector3.Lerp(c2, into + up * 4.5f, w);
                c1 = Vector3.Lerp(c1, b + away * 1.4f + up * 1.8f, w);
                calm = 1f - .5f * w;
            }
            if (dry > 0f)
            {
                // 힘이 빠져 어깨 위로 늘어진다.
                tip = Vector3.Lerp(tip, b + away * (len * .42f) - up * (len * .62f), dry);
                c2 = Vector3.Lerp(c2, b + away * (len * .40f) - up * (len * .18f), dry);
                c1 = Vector3.Lerp(c1, b + away * (len * .22f) + up * (len * .10f), dry);
                calm *= 1f - .8f * dry;
            }
            var side = Vector3.Normalize(Vector3.Cross(d, up) + new Vector3(1e-5f, 0f, 0f));
            float curl = 1.9f + .8f * MathF.Sin(clock * 1.3f + ph);
            for (var i = 0; i < 18; i++)
            {
                float u = i / 17f, amp = 1.05f * calm * MathF.Pow(u, 1.3f), hook = u * u * u * curl * (1f - .6f * dry);
                want[i] = Bezier(b, c1, c2, tip, u) + side * (amp * MathF.Sin(u * 6.2f - clock * 3.4f + ph)) + up * (amp * .7f * MathF.Sin(u * 6f - clock * 3.3f + ph * 1.7f) + hook * .9f) - away * hook;
            }
            _limbs[k].Step(want, grown * (1f - .55f * dry), -d * .4f - up, dt);
        }

        ref readonly var helm = ref bones[KnightBones.Helm];
        {
            Vector3 p = helm.At(Pierced), axis = Vector3.Normalize(helm.Z), front = Vector3.Normalize(-helm.Y);
            float len = Vector3.Distance(p, root), k = Math.Clamp(len * .75f, 1f, 4.5f), lift = Ease(.2f, 1.2f, age) * (1f - dry), far = Math.Clamp((len - 7f) / 8f, 0f, 1f) * (1f - dry);
            var side = Vector3.Normalize(Vector3.Cross(p - root, up) + new Vector3(1e-5f, 0f, 0f));
            for (var i = 0; i < 18; i++)
            {
                float u = i / 17f, bump = MathF.Sin(u * MathF.PI) * far;
                want[i] = Bezier(root, root + up * (k * (.5f + .8f * lift)), p - axis * (k * .8f), p + axis * .55f, u) +
                    side * (bump * 1.3f * MathF.Sin(u * 9f - clock * 7f)) + up * (bump * 1.1f * MathF.Sin(u * 7f + clock * 5f));
            }
            _limbs[Around.Length].Step(want, Ease(-.05f, .2f, age) * (1f - .4f * dry), -front, dt);
        }
        for (var k = 0; k < Hanging.Length; k++)
        {
            var (az, _, length, _) = Hanging[k];
            var d = Vector3.Normalize(helm.Turn(new(MathF.Sin(Rad(az)), -MathF.Cos(Rad(az)), 0f)));
            Vector3 down = -Vector3.Normalize(helm.Z), b = helm.At(Under) + d * .30f + down * .5f, side = Vector3.Normalize(Vector3.Cross(d, down));
            float grown = Ease(.12f + .05f * k, .7f, age), len = length * (.1f + .9f * grown), wave = 1f - .85f * dry;
            for (var i = 0; i < 12; i++)
            {
                float u = i / 11f;
                want[i] = Bezier(b, b + down * (len * .45f) + d * .25f, b + down * (len * .45f) + d * (len * .35f) - up * (len * .25f), b + d * (len * .42f) + down * (len * .25f) - up * (len * .62f), u) +
                    side * (.42f * wave * MathF.Pow(u, 1.3f) * MathF.Sin(u * 7f - clock * 5f + k * 2.1f)) + d * (.30f * wave * u * u * MathF.Sin(u * 5f - clock * 3.7f + k));
            }
            _limbs[Around.Length + 1 + k].Step(want, Ease(.12f, .3f, age) * grown * (1f - .5f * dry), -d, dt);
        }
        for (var k = 0; k < Eyes.Length; k++)
        {
            var b = helm.At(GateKnightRig.Mark(512f + Eyes[k], 410f, 104f));
            var f = Vector3.Normalize(helm.Turn(new(Eyes[k] * .012f, -1f, 0f)));
            float grown = Ease(.5f + .1f * k, 1.2f, age), len = 1.7f * (.1f + .9f * grown);
            var side = Vector3.Cross(f, up);
            for (var i = 0; i < 10; i++)
            {
                float u = i / 9f;
                want[i] = Bezier(b, b + f * (len * .5f), b + f * (len * .7f) - up * (len * .25f), b + f * (len * .55f) - up * (len * .62f), u) +
                    side * (.20f * (1f - .85f * dry) * MathF.Pow(u, 1.4f) * MathF.Sin(u * 8f - clock * 6f + k * 2.6f));
            }
            _limbs[Around.Length + 1 + Hanging.Length + k].Step(want, grown * (1f - .5f * dry), -f, dt);
        }
    }

    internal static float Ease(float a, float b, float t) => GateKnightBody.Ease(a, b, t);
    private static float Rad(float degrees) => degrees * MathF.PI / 180f;
    internal static Vector3 Bezier(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float s)
    {
        float r = 1f - s;
        return a * (r * r * r) + b * (3f * s * r * r) + c * (3f * s * s * r) + d * (s * s * s);
    }
}

/// <summary>땅에서 솟는 촉수 셋과 그 전에 들썩이는 돌. 자리는 솟는 곳이 원점이다.</summary>
public sealed class KnightSpikes(float seed)
{
    public const int Stones = 9;
    private readonly KnightLimb[] _limbs = [.. Enumerable.Range(0, 3).Select(j => new KnightLimb(.62f - .14f * j, 7.2f - 1.3f * j, 60f, null, seed * 5f + j, nodes: 12))];

    public ReadOnlySpan<KnightLimb> All => _limbs;

    /// <summary><paramref name="t"/> 는 솟은 뒤 지난 시간(초, 솟기 전이면 음수).</summary>
    public void Step(float t, float dt)
    {
        Span<Vector3> want = stackalloc Vector3[12];
        float up = KnightLimbs.Ease(-.02f, .12f, t) * (1f - KnightLimbs.Ease(.55f, .98f, t));
        for (var j = 0; j < _limbs.Length; j++)
        {
            if (t < -.02f || up <= 0f && t > .5f)
            {
                _limbs[j].Hide();
                continue;
            }
            var (sin, cos) = MathF.SinCos(j * 2.1f + seed);
            Vector3 lean = new(sin, cos, 0f), side = Vector3.Cross(lean, Vector3.UnitZ), b = new Vector3(0f, 0f, -.4f) + (j > 0 ? lean * .5f : Vector3.Zero);
            float h = (7.2f - 1.3f * j) * up + .02f;
            for (var i = 0; i < 12; i++)
            {
                float u = i / 11f;
                want[i] = KnightLimbs.Bezier(b, b + new Vector3(0f, 0f, h * .5f), b + new Vector3(0f, 0f, h * .95f) + lean * .5f, b + new Vector3(0f, 0f, h) + lean * ((1.2f + .4f * j) * up), u) +
                    side * (.35f * u * MathF.Sin(u * 6f - t * 7f + j));
            }
            _limbs[j].Step(want, 1f, lean, dt);
        }
    }

    /// <summary>들썩이는 돌 하나의 자리.</summary>
    public KnightBone Stone(int j, float t)
    {
        float g = KnightLimbs.Ease(-GateKnightBody.SpikeSwell, -.05f, t) * (1f - KnightLimbs.Ease(.8f, 1.2f, t)), a = j * 2.4f + seed, r = (.35f + .28f * (j % 4)) * 1.6f;
        float shiver = t < 0f ? .06f * MathF.Sin(t * 50f + j * 2f) : 0f;
        var at = new Vector3(MathF.Cos(a) * r, MathF.Sin(a) * r, -.45f + g * (.42f + shiver));
        return KnightBone.Move(at) * KnightBone.Yaw(j) * KnightBone.Euler(28f * MathF.Sin(j * 3f) * g, 0f, 28f * MathF.Cos(j * 2f) * g) * KnightBone.Scale((.62f + .2f * (j % 3)) * MathF.Min(1f, g * 4f));
    }
}
