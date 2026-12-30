namespace DiabloDefenceRemastered.Core.Art;

/// <summary>
/// 기사의 걸음(2026-12-27). 디딘 발은 땅에 박아 두고 든 발만 다음 자리로 옮기므로 걷는 속도나 방향이 바뀌어도 발이 미끄러지지 않는다.
/// 앞걸음·옆걸음·달리기·제자리 돌기가 모두 이 하나에서 나온다. 달릴 때는 몸을 숙이고 왼손을 자루에서 놓으며, 두 발이 다 뜨는 때가 있다. 앞으로 갈 때는 칼끝을 뒤로 늘어뜨려 끌고, 옆으로 돌 때는 칼을 당겨 겨눈다. 눈은 늘 상대를 본다.
/// 규칙에는 영향을 주지 않는 그림만의 상태다. 자리는 모형 단위, 몸은 yaw 0 에서 −y 를 본다.
/// </summary>
public sealed class KnightGait
{
    /// <summary>한 바퀴에서 발이 땅에 붙어 있는 몫(걸을 때와 달릴 때).</summary>
    private const float WalkDuty = .62f, RunDuty = .36f;

    private static readonly KnightStance Idle = GateKnightBody.Guard;
    private static readonly KnightStance Fore = With(Idle, (KnightStance.Pz, -.92f), (KnightStance.Hp, 5), (KnightStance.Hy, -8), (KnightStance.Cp, 15), (KnightStance.Cy, -13), (KnightStance.Kp, 2), (KnightStance.Ky, 17),
        (KnightStance.Ha, -47), (KnightStance.He, -49), (KnightStance.Hl, 4.25f), (KnightStance.Ba, -122), (KnightStance.Be, -27), (KnightStance.Bl, 64),
        (KnightStance.Rx, -1.62f), (KnightStance.Ry, .10f), (KnightStance.Rw, -20), (KnightStance.Lx, 1.55f), (KnightStance.Ly, -.10f), (KnightStance.Lw, 10));
    private static readonly KnightStance Side = With(Idle, (KnightStance.Pz, -1f), (KnightStance.Hp, 5), (KnightStance.Hy, -11), (KnightStance.Cp, 13), (KnightStance.Cy, -14), (KnightStance.Kp, 3), (KnightStance.Ky, 19),
        (KnightStance.Ha, -30), (KnightStance.He, -47), (KnightStance.Hl, 4.4f), (KnightStance.Ba, -58), (KnightStance.Be, -20), (KnightStance.Bl, 78),
        (KnightStance.Rx, -2.15f), (KnightStance.Ry, 1.05f), (KnightStance.Rw, -36), (KnightStance.Lx, 2f), (KnightStance.Ly, -1.25f), (KnightStance.Lw, 12));

    private static readonly KnightStance Dash = With(Fore, (KnightStance.Pz, -1.55f), (KnightStance.Hp, 13), (KnightStance.Hy, -6), (KnightStance.Cp, 25), (KnightStance.Cy, -16), (KnightStance.Kp, -20), (KnightStance.Ky, 18),
        (KnightStance.Ha, -60), (KnightStance.He, -45), (KnightStance.Hl, 4.4f), (KnightStance.Ba, -156), (KnightStance.Be, -33), (KnightStance.Bl, 10),
        (KnightStance.Lo, 1), (KnightStance.La, 48), (KnightStance.Le, -46),
        (KnightStance.Rx, -.95f), (KnightStance.Ry, .2f), (KnightStance.Rw, -10), (KnightStance.Lx, .95f), (KnightStance.Ly, 0f), (KnightStance.Lw, 6));

    private struct Sole
    {
        public Vector2 At, From;
        public float Turn, FromTurn, Beat;
        public bool Up;
    }

    private readonly Sole[] _feet = new Sole[2];
    private Vector2 _at;
    private float _yaw, _fore, _left, _spin, _phase, _clock, _walk, _forward, _across, _lean, _steps, _run, _bank;
    private bool _going, _placed;

    /// <summary>지난번 뒤로 발이 땅을 디딘 수. 소리가 읽고 비운다.</summary>
    public int Footfalls { get; set; }
    /// <summary>방금 디딘 발의 자리.</summary>
    public Vector2 Footfall { get; private set; }

    /// <summary>그 자리에 겨눈 자세로 세운다. <paramref name="feet"/> 가 있으면 두 발을 그 자세대로 둔다(동작이 끝난 자리).</summary>
    public void Stand(Vector2 at, float yaw, in KnightStance? feet = null)
    {
        (_at, _yaw, _placed, _going) = (at, yaw, true, false);
        _fore = _left = _spin = _walk = _forward = _across = _lean = _steps = _run = _bank = 0f;
        var s = feet ?? Idle;
        for (var side = 0; side < 2; side++)
        {
            int f = side == 0 ? KnightStance.Rx : KnightStance.Lx;
            _feet[side] = new Sole { At = at + Turned(yaw, s[f], s[f + 1]), Turn = yaw + s[f + 3] * MathF.PI / 180f, Beat = .3f };
        }
    }

    /// <summary>몸이 <paramref name="at"/> 으로 옮겨 가고 <paramref name="yaw"/> 로 돌았을 때 발을 맞춘다.</summary>
    public void Step(float dt, Vector2 at, float yaw)
    {
        if (!_placed || Vector2.DistanceSquared(at, _at) > 64f) Stand(at, yaw);
        if (dt <= 0f) return;
        _clock += dt;
        var velocity = (at - _at) / dt;
        float spin = Wrap(yaw - _yaw) / dt;
        (_at, _yaw) = (at, yaw);
        var local = Turned(-yaw, velocity.X, velocity.Y);
        float ease = 1f - MathF.Exp(-dt / .10f);
        _fore += (-local.Y - _fore) * ease;
        _left += (local.X - _left) * ease;
        _spin += (spin - _spin) * ease;
        float speed = MathF.Sqrt(_fore * _fore + _left * _left);
        bool want = speed > .45f || MathF.Abs(_spin) > .12f;
        ease = 1f - MathF.Exp(-dt / .22f);
        _walk += (MathF.Min(1f, speed / 3f + MathF.Abs(_spin) * .35f) - _walk) * ease;
        _forward += (Math.Clamp(_fore / 5f, 0f, 1f) - _forward) * ease;
        _across += (MathF.Min(1f, MathF.Abs(_left) / 3f) * (1f - _forward) - _across) * ease;
        _lean += (_left / 4f - _lean) * ease;
        _run += (Math.Clamp((_fore - 9f) / 7f, 0f, 1f) - _run) * (1f - MathF.Exp(-dt / .13f));
        _bank += (Math.Clamp(_spin * _fore * .035f, -1f, 1f) - _bank) * ease;
        float duty = Duty;
        var way = Turned(yaw, _left, -_fore);

        Span<float> off = stackalloc float[2];
        for (var side = 0; side < 2; side++)
        {
            var (home, turn) = Home(side);
            off[side] = Vector2.Distance(at + Turned(yaw, home.X, home.Y), _feet[side].At) + MathF.Abs(Wrap(yaw + turn - _feet[side].Turn)) * 1.2f;
        }
        if (!_going && (want || MathF.Max(off[0], off[1]) > .55f))
        {
            // 뒤처진 발부터 뗀다.
            float right = -Vector2.Dot(_feet[0].At - at, way) + off[0] * .2f, left = -Vector2.Dot(_feet[1].At - at, way) + off[1] * .2f;
            _going = true;
            _phase = Frac(duty - .02f - (right >= left ? 0f : .5f));
        }
        float period = 1.34f - .14f * MathF.Min(1f, MathF.Abs(_left) / 4f) - .26f * MathF.Min(1f, MathF.Abs(_spin) / 1.6f) * (1f - MathF.Min(1f, speed / 3f));
        period *= 1f - .22f * Math.Clamp((speed - 6f) / 5f, 0f, 1f);
        period += (.60f - period) * _run;
        if (_going) _phase = Frac(_phase + dt / period);
        bool busy = false;
        for (var side = 0; side < 2; side++)
        {
            ref var foot = ref _feet[side];
            float u = Frac(_phase + side * .5f);
            foot.Beat = _going ? u : .3f;
            if (!_going || u < duty)
            {
                if (foot.Up)
                {
                    Footfalls++;
                    Footfall = foot.At;
                }
                foot.Up = false;
                continue;
            }
            if (!foot.Up)
            {
                // 멈출 때 제자리에 있는 발은 떼지 않는다.
                if (!want && off[side] < .35f)
                {
                    foot.Beat = .3f;
                    continue;
                }
                (foot.Up, foot.From, foot.FromTurn) = (true, foot.At, foot.Turn);
            }
            busy = true;
            float p = (u - duty) / (1f - duty), lead = (1f - p) * (1f - duty) * period + duty * period * .5f, ahead = yaw + _spin * lead * .9f;
            var (home, turn) = Home(side);
            var goal = at + way * lead + Turned(ahead, home.X, home.Y);
            float e = Smooth(MathF.Pow(p, .92f));
            foot.At = Vector2.Lerp(foot.From, goal, e);
            foot.Turn = foot.FromTurn + Wrap(ahead + turn - foot.FromTurn) * e;
        }
        if (_going && !want && !busy && MathF.Max(off[0], off[1]) < .55f) _going = false;
        _steps += ((_going ? 1f : 0f) - _steps) * (1f - MathF.Exp(-dt / .14f));
    }

    /// <summary>지금 자세(발밑 기준).</summary>
    public KnightStance Pose()
    {
        KnightStance v = default;
        for (var i = 0; i < KnightStance.Count; i++) v[i] = Blend(i);
        float g = _steps * MathF.Min(1f, .35f + _walk), q = 1f - g, r = _run, f = _forward * (1f - .75f * r), s = _across, duty = Duty;
        // 숨: 가슴이 부풀고 칼끝이 따라 오르내린다.
        float breath = MathF.Sin(_clock * MathF.Tau / 3.7f);
        v[KnightStance.Pz] -= .045f * breath * q;
        v[KnightStance.Cp] -= 1.3f * breath * q;
        v[KnightStance.He] += 1.6f * breath * q;
        v[KnightStance.Kp] += .8f * breath * q;
        v[KnightStance.Be] += .9f * MathF.Sin(_clock * MathF.Tau / 3.7f - .7f) * q;
        // 디딘 직후 몸이 푹 가라앉고 천천히 올라온다. 무게는 디딘 다리 위로 넘어간다.
        v[KnightStance.Pz] -= g * ((.20f * f + .13f * s + .05f) * Wave(.10f, 2) + (.05f * f + .03f * s) * Wave(.07f, 4));
        float sway = g * Wave(.33f, 1);
        v[KnightStance.Px] += .12f * _lean * g - (.40f * f + .16f * s + .12f) * sway;
        float hipRoll = 2.2f * sway * (f + .4f * s), chestRoll = -4.8f * sway * (f + .35f * s) + 2.6f * _lean * g;
        v[KnightStance.Hr] += hipRoll;
        v[KnightStance.Cr] += chestRoll;
        float hipTurn = g * (8.5f * f * Wave(0f, 1) + 5f * _lean * s), chestTurn = -g * (11f * f * Wave(.05f, 1) + 3f * _lean * s);
        v[KnightStance.Hy] += hipTurn;
        v[KnightStance.Cy] += chestTurn;
        float nod = g * (1.9f * f + 1.1f * s) * Wave(.16f, 2);
        v[KnightStance.Cp] += nod;
        v[KnightStance.Ky] -= hipTurn + chestTurn;
        v[KnightStance.Kr] -= (hipRoll + chestRoll) * .85f;
        v[KnightStance.Kp] -= nod * 1.1f;
        // 칼은 반 박자 늦게 끌려온다.
        v[KnightStance.Ba] += g * (4.5f * f * Wave(.18f, 1) + 2f * s * Wave(.2f, 2));
        v[KnightStance.Be] += g * (1.5f * f + s) * Wave(.24f, 2);
        v[KnightStance.Ha] += g * 2.2f * f * Wave(.14f, 1);
        v[KnightStance.He] -= g * (2f * f + 1.4f * s) * Wave(.17f, 2);
        if (r > 0f)
        {
            // 달리기: 디딜 때 가라앉고 찰 때 떠오른다. 골반과 어깨가 크게 엇갈리고, 놓은 왼팔이 앞뒤로 젓는다.
            float k = g * r, stride = Wave(-.02f, 1);
            v[KnightStance.Pz] -= k * .34f * Wave(.13f, 2);
            v[KnightStance.Px] -= k * .16f * Wave(.18f, 1);
            v[KnightStance.Hy] += k * 13f * stride;
            v[KnightStance.Cy] -= k * 21f * stride;
            v[KnightStance.Ky] += k * 9f * stride;
            v[KnightStance.Hr] += k * 4f * Wave(.18f, 1);
            v[KnightStance.Cr] -= k * 5f * Wave(.18f, 1);
            v[KnightStance.Cp] += k * 3f * Wave(.10f, 2);
            v[KnightStance.Kp] -= k * 2.5f * Wave(.10f, 2);
            v[KnightStance.La] += k * 46f * Wave(.02f, 1);
            v[KnightStance.Le] += k * 14f * Wave(.10f, 2);
            v[KnightStance.Ba] += k * 7f * Wave(.16f, 1);
            v[KnightStance.Be] += k * 3f * Wave(.22f, 2);
            v[KnightStance.He] -= k * 4f * Wave(.20f, 2);
        }
        // 달리며 돌 때는 도는 쪽으로 몸을 기울인다.
        v[KnightStance.Cr] += 12f * _bank;
        v[KnightStance.Hr] += 7f * _bank;
        for (var side = 0; side < 2; side++)
        {
            ref readonly var foot = ref _feet[side];
            int c = side == 0 ? KnightStance.Rx : KnightStance.Lx;
            var at = Turned(-_yaw, foot.At.X - _at.X, foot.At.Y - _at.Y);
            float turn = Wrap(foot.Turn - _yaw), heel = 12f * f + 2f * s, toe = 33f * f + 9f * s + 3f, lift = 0f, pitch;
            heel += (4f - heel) * r;
            toe += (52f - toe) * r;
            float push = duty * .645f;
            if (foot.Beat < duty) pitch = -heel * (1f - Smooth(foot.Beat / .09f)) + toe * MathF.Pow(Smooth((foot.Beat - push) / (duty - push)), 1.3f);
            else
            {
                float p = (foot.Beat - duty) / (1f - duty);
                // 달릴 때는 뒤꿈치를 엉덩이 쪽으로 차올렸다가 무릎을 앞으로 던진다.
                pitch = toe + (-heel - toe) * Smooth(p / .85f) + 34f * r * MathF.Sin(MathF.PI * MathF.Pow(p, .6f)) * (1f - p);
                lift = (.62f * f + .55f * s + .42f * (1f - f - s)) * MathF.Sin(MathF.PI * MathF.Pow(p, .82f)) * (1f - r) + 2.5f * r * MathF.Sin(MathF.PI * MathF.Pow(p, .74f));
            }
            pitch *= _steps;
            var (roll, up) = Roll(pitch);
            var shift = Turned(turn, 0f, -roll);
            v[c] = at.X + shift.X;
            v[c + 1] = at.Y + shift.Y;
            v[c + 2] = up + lift;
            v[c + 3] = turn * 180f / MathF.PI;
            v[c + 4] = pitch;
        }
        return v;
    }

    // 발은 뒤꿈치를 들 때 앞꿈치를, 디딜 때 뒤꿈치를 축으로 구른다. 발목이 앞으로 가고 오르는 만큼을 돌려준다.
    private static (float Forward, float Up) Roll(float pitch)
    {
        var (sin, cos) = MathF.SinCos(MathF.Abs(pitch) * MathF.PI / 180f);
        return pitch > 0f ? (1.5f * (1f - cos) + 1.73f * sin, 1.5f * sin - 1.73f * (1f - cos)) : (-.64f * (1f - cos) - 1.73f * sin, .64f * sin - 1.73f * (1f - cos));
    }

    private float Duty => WalkDuty + (RunDuty - WalkDuty) * _run;
    private float Blend(int i) => Idle[i] + (Fore[i] - Idle[i]) * _forward + (Side[i] - Idle[i]) * _across + (Dash[i] - Fore[i]) * _run * _forward;
    private (Vector2 At, float Turn) Home(int side)
    {
        int f = side == 0 ? KnightStance.Rx : KnightStance.Lx;
        return (new(Blend(f), Blend(f + 1)), Blend(f + 3) * MathF.PI / 180f);
    }

    private float Wave(float at, int times) => MathF.Cos(MathF.Tau * times * (_phase - at));
    private static float Smooth(float q) { q = Math.Clamp(q, 0f, 1f); return q * q * (3f - 2f * q); }
    private static float Frac(float x) => x - MathF.Floor(x);
    /// <summary>−π~π 로 접는다.</summary>
    public static float Wrap(float a) => a - MathF.Tau * MathF.Floor((a + MathF.PI) / MathF.Tau);
    private static Vector2 Turned(float a, float x, float y)
    {
        var (s, c) = MathF.SinCos(a);
        return new(x * c - y * s, x * s + y * c);
    }

    private static KnightStance With(KnightStance s, params ReadOnlySpan<(int At, float Value)> set)
    {
        foreach (var (at, value) in set) s[at] = value;
        return s;
    }
}
