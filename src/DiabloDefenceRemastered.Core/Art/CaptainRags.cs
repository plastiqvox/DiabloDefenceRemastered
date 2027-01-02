namespace DiabloDefenceRemastered.Core.Art;

/// <summary>
/// 해골 대장의 몸에서 물리로 움직이는 것(2027-01-01): 깃대의 명부 가죽, 외투 자락, 머리카락, 늘어진 사슬과 갈고리, 미늘창의 종, 갈비뼈에 건 턱 셋, 입에서 빠지는 못 셋.
/// 푸는 법은 <see cref="GraveRags"/> 와 같다. 몸은 1/15초마다 끊어 보이고, 여기 있는 것은 틱마다 풀어 이어서 움직인다. 보이는 것만 바꾸고 판정에는 쓰지 않는다.
/// </summary>
/// <remarks>자리는 발밑을 원점으로 한 세상 틀(화면 왼쪽, 보는 이 쪽 바닥, 위)이고 단위는 월드 px 다. 뛰어오르면 원점도 함께 오르므로 바닥이 그만큼 아래에 있다.</remarks>
public sealed class CaptainRags
{
    private const int Rounds = 2, Cuts = 4, Ease = 4;
    private const float Gravity = 500f, Fastest = 850f, Dt = World.Dt;
    // 발밑이 빨라지거나 느려질 때 거꾸로 밀리는 몫, 한 번에 밀리는 끝, 한 틱에 이보다 멀리 가면 순간이동이다.
    private const float Lag = .62f, Jolt = 230f, Warp = 26f;
    // 무리(명부 가죽, 외투, 머리카락, 쇠붙이)마다 공기에 붙들리는 세기와 무게
    private static readonly float[] Drag = [4.6f, 1.9f, 3.0f, .7f], Heavy = [1.35f, 1.05f, 1.6f, 1.15f];
    // 발밑이 밀거나 바람이 미는 몫. 명부 가죽은 두껍고 기름에 절어 있어 몸이 멎으면 곧 처진다. 머리칼은 몇 가닥뿐이라 세게 밀리면 뿔처럼 선다
    private static readonly float[] Shoved = [.45f, 1f, .5f, 1f];
    private const int Hair = 2;
    private const float Risen = .8f;                                        // 머리칼이 난 자리보다 솟을 수 있는 끝. 몸이 떨어지거나 젖혀져도 거꾸로 서지 않는다
    // 명부 가죽과 머리칼이 늘어날 수 있는 끝(처음 길이의 몫), 머리칼이 난 자리에서 옆으로 벌어지는 끝(뿌리와 끝, 그 점까지의 길이의 몫), 가죽 아랫단의 무게
    private const float Stretch = 1.10f, NearRoot = .85f, NearTip = .58f, Hem = 1.9f;
    private const float Left = .30f, Yanked = 30f;                          // 매단 데가 움직일 때 추에 남는 몫과 한 번에 채이는 끝
    private const float Lying = 1.3f, Gone = .25f;                          // 걷다가 떨어뜨린 턱이 바닥에 남는 시간과 사라지는 시간
    private static readonly int[] Bones = [CaptainBody.Hip, CaptainBody.Head, CaptainBody.Pole];
    // 추: 종과 턱 셋. 줄 길이, 잦아드는 빠르기, 가장 멀리 벌어지는 데
    private static readonly (int Bone, float Cord, float Calm, float Most)[] Hanging =
        [(CaptainBody.Bell, 9f, 1.7f, 6.2f), (CaptainBody.Hung0, 8f, 2.6f, 3.6f), (CaptainBody.Hung0 + 1, 8f, 2.3f, 3.6f), (CaptainBody.Hung0 + 2, 7f, 2.5f, 3.2f)];
    private const int Jaws = 3, Nails = 3;

    private struct Bob
    {
        public Vector3 Hook, Pace;
        public Vector2 Sway, Was, Go;
    }

    // 몸에서 떨어진 것. 튀고 구르다 바닥에 눕는다.
    private struct Loose
    {
        public bool On;
        public float Age;
        public Vector3 At, Was, Way, Spin;
        public Quaternion Turn, TurnWas;
    }

    private readonly IsellaRig _rig;
    private readonly Vector3[] _x, _was, _v, _from;             // 천의 점: 지금, 지난 틱, 빠르기, 이번 조각의 처음
    private readonly byte[] _pinned;                            // 매단 점. 떨어진 사슬은 풀린다
    private readonly int[] _pins;
    private readonly (int From, float Length, float Aside, float Heavy)[] _leash;   // 바로 위의 점(없으면 −1)과 거기까지의 길이, 난 자리에서 옆으로 벌어질 수 있는 거리, 무게
    private readonly (int From, int To)[] _groups;
    private readonly int[][] _blocks;                           // 무리마다 부딪히는 마디
    private readonly Vector3[] _start, _goal, _now;             // 따라가는 몸(몸 좌표): 매단 점, 마디의 두 끝, 추의 고리
    private readonly Vector3[] _pin, _pinWas, _limb, _limbWas;  // 같은 것을 세상 틀에
    private readonly KnightBone[] _seen;                        // 보이는 장의 뼈(몸 좌표)
    private readonly KnightBone[] _startAt = new KnightBone[Bones.Length], _goalAt = new KnightBone[Bones.Length], _nowAt = new KnightBone[Bones.Length], _hold = new KnightBone[Bones.Length], _holdWas = new KnightBone[Bones.Length];
    private readonly Bob[] _bobs = new Bob[Hanging.Length];
    private readonly Loose[] _loose = new Loose[Jaws + Nails];
    private readonly Vector3[] _middle;                         // 떨어지는 것의 가운데(그 뼈의 틀)
    private readonly KnightBone _ribR, _ribL;                   // 다물린 갈비(가슴의 틀)
    private readonly (int From, int To) _big;                   // 앞에 늘어진 큰 사슬의 점
    private int _frame = -1, _column, _eased, _jaws = -1, _pulled, _seed;
    private float _yaw, _turn, _time, _lift;
    private Vector3 _foot, _pace;
    private bool _dropped;
    private float _much;                                        // 늦은 가죽이 길을 따라가는 몫
    private float _lash = -1f;                                  // 늦은 가죽이 넘어오는 동안의 시각(장). 음수면 물리에 맡긴다
    private float _blast;                                       // 종이 내려앉은 바람이 남은 세기

    public CaptainRags(IsellaRig rig, int seed = 0)
    {
        (_rig, _seed) = (rig, seed);
        int n = rig.Threads.Length;
        (_x, _was, _v, _from) = (new Vector3[n], new Vector3[n], new Vector3[n], new Vector3[n]);
        _pinned = [.. rig.Pinned];
        _pins = [.. Enumerable.Range(0, n).Where(i => rig.Pinned[i] != 0)];
        _groups = [.. Enumerable.Range(0, 4).Select(g => (Array.IndexOf(rig.Groups, (byte)g), Array.LastIndexOf(rig.Groups, (byte)g) + 1))];
        _blocks = [.. Enumerable.Range(0, 4).Select(g => Enumerable.Range(0, rig.Limbs.Length).Where(k => ((int)rig.Limbs[k].Who >> g & 1) != 0).ToArray())];
        int body = _pins.Length + rig.Limbs.Length * 2 + Hanging.Length;
        (_start, _goal, _now) = (new Vector3[body], new Vector3[body], new Vector3[body]);
        (_pin, _pinWas) = (new Vector3[_pins.Length], new Vector3[_pins.Length]);
        (_limb, _limbWas) = (new Vector3[rig.Limbs.Length * 2], new Vector3[rig.Limbs.Length * 2]);
        _seen = new KnightBone[rig.Bones];
        _middle = [.. Enumerable.Range(0, Jaws + Nails).Select(i => rig.Back[Bone(i)].At((rig.Boxes[Bone(i)].Low + rig.Boxes[Bone(i)].High) * .5f))];
        (_ribR, _ribL) = (rig.Back[CaptainBody.Chest] * rig.Rest[CaptainBody.RibR], rig.Back[CaptainBody.Chest] * rig.Rest[CaptainBody.RibL]);
        _big = (rig.Chains[0].First, rig.Chains[0].First + rig.Chains[0].Count);
        _leash = Leashes(rig, _groups[Hair]);
    }

    private static (int, float, float, float)[] Leashes(IsellaRig rig, (int From, int To) hair)
    {
        var made = new (int, float, float, float)[rig.Threads.Length];
        Array.Fill(made, (-1, 0f, 0f, 1f));
        for (int sheet = 0; sheet < 2; sheet++)
        {
            var s = rig.Sheets[sheet];
            for (int r = 1; r < s.Rows; r++)
                for (int c = 0; c < s.Columns; c++)
                {
                    int i = s.First + r * s.Columns + c, up = i - s.Columns;
                    made[i] = (up, Vector3.Distance(rig.Threads[i], rig.Threads[up]), 0f, r >= s.Rows - 3 ? Hem : 1f);
                }
        }
        for (int root = hair.From; root < hair.To;)
        {
            int end = root + 1;
            float whole = 0f, far = 0f;
            for (; end < hair.To && rig.Pinned[end] == 0; end++) whole += Vector3.Distance(rig.Threads[end], rig.Threads[end - 1]);
            for (int i = root + 1; i < end; i++)
            {
                float length = Vector3.Distance(rig.Threads[i], rig.Threads[i - 1]);
                far += length;
                made[i] = (i - 1, length, far * float.Lerp(NearRoot, NearTip, far / whole), 1f);
            }
            root = end;
        }
        return made;
    }

    private static int Bone(int loose) => loose < Jaws ? CaptainBody.Hung0 + loose : CaptainBody.Nail0 + loose - Jaws;

    /// <summary>쉬는 자세로 오래 두어 가라앉힌 것. 새로 나타난 몸은 이것을 옮겨 받는다.</summary>
    public static CaptainRags Settled(IsellaRig rig, int frame)
    {
        var made = new CaptainRags(rig);
        for (int i = 0; i < 240; i++) made.Step(frame, 0, default, 0f, 1, 0, false);
        return made;
    }

    /// <summary>가라앉힌 모양을 이 방향으로 돌려 받는다.</summary>
    public void Take(CaptainRags from, int column)
    {
        var turn = KnightBone.Yaw(Angle(column));
        for (int i = 0; i < _x.Length; i++) (_x[i], _was[i], _v[i]) = (turn.Turn(from._x[i]), turn.Turn(from._x[i]), default);
        _yaw = Angle(column);
        _frame = -1;
    }

    private static float Angle(int column) => -column * MathF.PI / 4f;

    // ── 틱마다 ───────────────────────────────────────────────

    /// <summary>한 틱을 푼다.</summary>
    /// <param name="frame">보이는 장(<see cref="CaptainBody.Frame"/>).</param>
    /// <param name="column">보이는 방향.</param>
    /// <param name="foot">발밑의 자리(월드 px)를 그림 배율로 나눈 것.</param>
    /// <param name="lift">바닥에서 뜬 높이(px).</param>
    /// <param name="jaws">갈비뼈에 걸린 턱 수. 줄면 떨어진다.</param>
    /// <param name="pulled">입에서 빠진 못 수.</param>
    /// <param name="dropped">앞에 늘어진 큰 사슬이 떨어졌는지.</param>
    public void Step(int frame, int column, Vector2 foot, float lift, int jaws, int pulled, bool dropped)
    {
        _time += Dt;
        bool first = _frame < 0;
        var at = new Vector3(-foot.X, foot.Y * 2f, lift);
        var pace = first ? default : at - _foot;
        bool warped = pace.Length() > Warp;
        var slid = warped ? default : pace;
        pace = slid / Dt;
        var jolt = first || warped ? default : (pace - _pace) * Lag;
        if (jolt.Length() is > Jolt and var hard) jolt *= Jolt / hard;
        (_foot, _pace, _lift) = (at, pace, lift);
        See(frame, column);

        // 몸은 한 장을 네 틱에, 45도를 예닐곱 틱에 따라간다.
        _eased = first ? Ease : Math.Min(Ease, _eased + 1);
        float u = _eased / (float)Ease;
        for (int i = 0; i < _now.Length; i++) _now[i] = Vector3.Lerp(_start[i], _goal[i], u);
        for (int i = 0; i < Bones.Length; i++) _nowAt[i] = IsellaRags.Between(_startAt[i], _goalAt[i], u);
        _yaw += Math.Clamp(MathF.IEEERemainder(Angle(column) - _yaw, MathF.Tau), -_turn, _turn);

        var turn = KnightBone.Yaw(_yaw);
        for (int i = 0; i < Bones.Length; i++)
        {
            var hold = turn * _nowAt[i];
            (_holdWas[i], _hold[i]) = (first ? hold : _hold[i], hold);
        }
        _pin.CopyTo(_pinWas, 0);
        _limb.CopyTo(_limbWas, 0);
        for (int i = 0; i < _pin.Length; i++) _pin[i] = turn.Turn(_now[i]);
        for (int i = 0; i < _limb.Length; i++) _limb[i] = turn.Turn(_now[_pins.Length + i]);
        if (first)
        {
            _pin.CopyTo(_pinWas, 0);
            _limb.CopyTo(_limbWas, 0);
            if (_x[0] == default) for (int i = 0; i < _x.Length; i++) _was[i] = _x[i] = turn.At(_rig.Threads[i]);
        }
        for (int i = 0; i < _bobs.Length; i++) Dangle(ref _bobs[i], Hanging[i], turn.Turn(_now[_now.Length - _bobs.Length + i]), jolt / Lag, first);
        for (int i = 0; i < _loose.Length; i++) Fall(ref _loose[i], slid);
        Shed(jaws, pulled, dropped, first);
        if (_eased == 1 && !first) _blast = MathF.Max(_blast, CaptainBody.Blast(frame));
        Blow(jolt);
        Unroll(first);
    }

    // 장이 바뀌면 지금 따라가던 자세에서 새 장까지 다시 네 틱을 센다.
    private void See(int frame, int column)
    {
        if (column != _column || _frame < 0)
            _turn = MathF.Max(MathF.PI / 4f / 6.5f, MathF.Abs(MathF.IEEERemainder(Angle(column) - _yaw, MathF.Tau)) / 8f);
        if (_frame < 0) _yaw = Angle(column);
        _column = column;
        if (frame == _frame) return;
        bool fresh = _frame < 0;
        _frame = frame;
        _now.CopyTo(_start, 0);
        _nowAt.CopyTo(_startAt, 0);
        _eased = 0;
        _rig.Frame(frame).CopyTo(_seen);
        for (int i = 0; i < Bones.Length; i++) _goalAt[i] = _seen[Bones[i]];
        for (int i = 0; i < _pins.Length; i++) _goal[i] = Carried(_rig.Hung[_pins[i]], _rig.Threads[_pins[i]]);
        for (int k = 0; k < _rig.Limbs.Length; k++)
        {
            ref readonly var limb = ref _rig.Limbs[k];
            (_goal[_pins.Length + k * 2], _goal[_pins.Length + k * 2 + 1]) = (Carried((int)limb.Bone, limb.A), Carried((int)limb.Bone, limb.B));
        }
        for (int i = 0; i < Hanging.Length; i++) _goal[_goal.Length - Hanging.Length + i] = _seen[Hanging[i].Bone].T;
        if (!fresh) return;
        _goal.CopyTo(_start, 0);
        _goal.CopyTo(_now, 0);
        _goalAt.CopyTo(_startAt, 0);
        _goalAt.CopyTo(_nowAt, 0);
    }

    private Vector3 Carried(int bone, Vector3 rest) => _rig.Skin(bone, _seen[bone]).At(rest);

    // 고리에 매달린 추. 고리가 움직이면 뒤에 남았다가 지나쳐 되돌아온다.
    private static void Dangle(ref Bob bob, in (int Bone, float Cord, float Calm, float Most) look, Vector3 hook, Vector3 jolt, bool first)
    {
        if (first) (bob.Hook, bob.Pace) = (hook, default);
        var pace = (hook - bob.Hook) / Dt;
        var shove = pace - bob.Pace + jolt;
        (bob.Hook, bob.Pace) = (hook, pace);
        var kick = new Vector2(shove.X, shove.Y) * -Left;
        if (kick.Length() is > Yanked and var hard) kick *= Yanked / hard;
        bob.Was = bob.Sway;
        bob.Go += kick;
        const float h = Dt / Cuts;
        for (int cut = 0; cut < Cuts; cut++)
        {
            bob.Go -= (bob.Sway * (Gravity / look.Cord) + bob.Go * look.Calm) * h;
            bob.Sway += bob.Go * h;
            float far = bob.Sway.Length();
            if (far <= look.Most) continue;
            var away = bob.Sway / far;
            bob.Sway = away * look.Most;
            if (Vector2.Dot(bob.Go, away) is > 0f and var into) bob.Go -= away * (into * 1.35f);
        }
    }

    // ── 떨어지는 것 ───────────────────────────────────────────

    private void Shed(int jaws, int pulled, bool dropped, bool first)
    {
        if (!first)
        {
            for (int i = jaws; i < _jaws; i++) Off(i, new(i == 0 ? 22f : i == 1 ? -24f : 6f, 30f + 8f * i, 24f));
            for (int i = _pulled; i < pulled; i++) Off(Jaws + i, new(i == 0 ? 78f : i == 1 ? -86f : 44f, 40f + 12f * i, 118f + 10f * i));          // 뒤에서 보아도 머리 옆으로 튀어 나간다
        }
        for (int i = 0; i < jaws; i++) _loose[i].On = false;
        (_jaws, _pulled) = (jaws, pulled);
        if (!dropped || _dropped) return;
        _dropped = true;
        for (int i = _big.From; i < _big.To; i++) _pinned[i] = 0;
    }

    private void Off(int i, Vector3 way)
    {
        var turn = KnightBone.Yaw(Angle(_column));
        var from = turn * _seen[Bone(i)];
        var middle = from.At(_middle[i]);
        float k = StableHash.ToUnit(StableHash.Of((uint)_seed, (uint)i, (uint)(_time * 60f)));
        _loose[i] = new() { On = true, At = middle, Was = middle, Way = turn.Turn(way) * (.8f + .4f * k), Spin = new Vector3(k - .5f, .6f, .5f - k) * 9f, Turn = IsellaRags.Of(from), TurnWas = IsellaRags.Of(from) };
    }

    private void Fall(ref Loose it, Vector3 slid)
    {
        if (!it.On) return;
        it.Age += Dt;
        (it.Was, it.TurnWas) = (it.At - slid, it.Turn);
        it.At = it.Was + it.Way * Dt;
        it.Way.Z -= Gravity * Dt;
        float rest = 1.6f - _lift;
        bool down = it.At.Z < rest;
        if (down)
        {
            it.At.Z = rest;
            it.Way = new(it.Way.X * .70f, it.Way.Y * .70f, it.Way.Z < -45f ? it.Way.Z * -.38f : 0f);
            it.Spin *= .82f;
        }
        it.Turn = Quaternion.Normalize(IsellaRags.Lean(it.Spin * Dt) * it.Turn);
    }

    /// <summary>바닥에 남긴 것은 이제 몸이 그리지 않는다.</summary>
    public void Leave()
    {
        for (int i = 0; i < _loose.Length; i++) _loose[i].On = false;
    }

    // ── 천 ───────────────────────────────────────────────────

    private void Blow(Vector3 jolt)
    {
        const float h = Dt / Cuts;
        // 방 안의 옅은 바람. 뛰어오르거나 떨어지면 자락이 거꾸로 펄럭인다.
        var wind = new Vector3(14f * MathF.Sin(_time * .8f) + 9f * MathF.Sin(_time * 1.9f + 1f), 7f * MathF.Sin(_time * 1.1f + 2f), 0f) - _pace * new Vector3(.8f, .8f, .6f);
        _x.CopyTo(_was, 0);
        float floor = .35f - _lift;
        for (int i = 0; i < _x.Length; i++)
            if (_pinned[i] == 0) _v[i] -= jolt * Shoved[_rig.Groups[i]];
        if (_blast > .02f) Burst();
        if (CaptainBody.Spreads(_frame)) Spread();
        Span<Vector3> ends = stackalloc Vector3[_limb.Length];
        for (int cut = 1; cut <= Cuts; cut++)
        {
            float u = cut / (float)Cuts;
            for (int g = 0; g < _groups.Length; g++)
            {
                float drag = 1f - MathF.Exp(-Drag[g] * h);
                for (int i = _groups[g].From; i < _groups[g].To; i++)
                {
                    if (_pinned[i] != 0) continue;
                    var v = _v[i];
                    v.Z -= Gravity * Heavy[g] * _leash[i].Heavy * h;
                    v += (wind * Shoved[g] - v) * drag;
                    if (v.LengthSquared() > Fastest * Fastest) v *= Fastest / v.Length();
                    _from[i] = _x[i];
                    _x[i] += v * h;
                }
            }
            for (int i = 0; i < _pins.Length; i++)
                if (_pinned[_pins[i]] != 0) _x[_pins[i]] = Vector3.Lerp(_pinWas[i], _pin[i], u);
            for (int i = 0; i < ends.Length; i++) ends[i] = Vector3.Lerp(_limbWas[i], _limb[i], u);
            for (int round = 0; round < Rounds; round++) IsellaRags.Tighten(_rig, _x, h, _pinned);
            for (int g = 0; g < _groups.Length; g++)
            {
                float root = float.MaxValue;
                int at = -1;
                for (int i = _groups[g].From; i < _groups[g].To; i++)
                {
                    if (_pinned[i] != 0)
                    {
                        if (g == Hair) (root, at) = (_x[i].Z, i);          // 가닥마다 난 자리의 점이 앞에 온다
                        continue;
                    }
                    Keep(i, at);
                    bool off = _dropped && i >= _big.From && i < _big.To;
                    if (!off && IsellaRags.Clear(_rig, ref _x[i], _blocks[g], ends)) _from[i] += (_x[i] - _from[i]) * .22f;          // 닿은 데서는 조금 끌린다
                    if (g == 0 && !_dropped) Under(ref _x[i]);
                    if (_x[i].Z > root + Risen) _x[i].Z = root + Risen;
                    if (_x[i].Z < floor) (_x[i].Z, _from[i]) = (floor, Vector3.Lerp(_from[i], _x[i], .5f));
                    _v[i] = (_x[i] - _from[i]) / h;
                }
            }
        }
    }

    // 가죽과 머리칼은 길이가 정해져 있다. 세게 휘둘려도 늘어나거나 막대처럼 옆으로 뻗지 않는다. 늦은 가죽은 풀려 나오는 동안만 길다.
    private void Keep(int i, int root)
    {
        float aside = _leash[i].Aside;
        Rein(_x, i, root >= 0);
        if (root < 0) return;
        var flat = new Vector2(_x[i].X - _x[root].X, _x[i].Y - _x[root].Y);
        if (flat.Length() is var wide && wide <= aside) return;
        flat *= aside / wide;
        (_x[i].X, _x[i].Y) = (_x[root].X + flat.X, _x[root].Y + flat.Y);
    }

    private void Rein(Span<Vector3> at, int i, bool hair)
    {
        var (up, length, _, _) = _leash[i];
        if (up < 0) return;
        var d = at[i] - at[up];
        float far = d.Length(), most = length * (Stretch + (hair ? 0f : 4f * _much));
        if (far > most) at[i] = at[up] + d * (most / far);
    }

    // 종이 바닥을 친 자리에서 바람이 사방으로 밀려 나가 자락과 머리칼이 뒤집힌다.
    private void Burst()
    {
        var from = KnightBone.Yaw(_yaw).Turn(_seen[CaptainBody.Gong].T);
        for (int i = 0; i < _x.Length; i++)
        {
            if (_pinned[i] != 0) continue;
            var way = _x[i] - from;
            var flat = MathX.NormalizeOr(new Vector2(way.X, way.Y), Vector2.UnitY);
            float near = MathF.Exp(-way.Length() / 90f) * _blast;
            _v[i] += new Vector3(flat.X * 150f, flat.Y * 150f, 190f) * (near * Shoved[_rig.Groups[i]]);
        }
        _blast *= .62f;
    }

    // 꼭대기에서 종이 멎은 동안 말려 있던 명부 가죽 두 장이 가로대의 양쪽으로 펼쳐진다.
    private void Spread()
    {
        var side = _hold[2].X;
        for (int sheet = 0; sheet < 2; sheet++)
        {
            var s = _rig.Sheets[sheet];
            for (int r = 1; r < s.Rows; r++)
                for (int c = 0; c < s.Columns; c++)
                {
                    float v = r / (s.Rows - 1f), u = c / (s.Columns - 1f) * 2f - 1f;
                    _v[s.First + r * s.Columns + c] += (side * (u * 34f) + new Vector3(0f, 0f, 15f)) * v;
                }
        }
    }

    // 등에 세운 깃대의 가죽은 펄럭여도 가로대 위로 넘어가지 않는다.
    private void Under(ref Vector3 p)
    {
        var hold = _hold[2];
        float over = Vector3.Dot(p - hold.T, hold.Z) - (CaptainBody.Bar.Z - 1.5f);
        if (over > 0f) p -= hold.Z * over;
    }

    // 끌어 쓸기의 둘째 타: 말린 가죽이 길게 풀리며 머리 위로 넘어와 앞 바닥을 친다. 길은 CaptainBody.Lash 가 정하고, 끝나면 물리가 도로 감는다.
    private void Unroll(bool first)
    {
        int at = _frame - CaptainBody.Drag.Start + (int)MathF.Round(CaptainBody.Drag.From / CaptainBody.F);
        bool sweeping = _frame >= CaptainBody.Drag.Start && _frame < CaptainBody.Drag.Start + CaptainBody.Drag.Count && at >= 0;
        if (first || !sweeping) _lash = -1f;
        _much = 0f;
        if (first || !sweeping || _lash >= CaptainBody.LashTo) return;
        // 보이는 장보다 앞서 가지 않는다. 얼거나 느려지면 가죽도 함께 기다린다. 친 뒤에는 맞힌 자세로 멎어 있어도 끝까지 쓸려 나간다.
        _lash = MathF.Max(0f, _lash) + Dt / CaptainBody.F;
        if (at < 6) _lash = MathF.Min(_lash, at + 1f);
        float much = Ramp((_lash - CaptainBody.LashFrom) / 1.3f) * (1f - Ramp((_lash - 8.6f) / (CaptainBody.LashTo - 8.6f)));
        if (much <= 0f) return;
        _much = much;
        var turn = KnightBone.Yaw(_yaw);
        for (int sheet = 0; sheet < 2; sheet++)
        {
            var s = _rig.Sheets[sheet];
            // 두 장이 조금 엇갈려 떨어진다.
            var tip = CaptainBody.Lash(_lash - .3f * sheet);
            var middle = Vector3.Zero;
            int pins = Array.IndexOf(_pins, s.First);          // 꿰맨 줄의 점은 나란히 있다
            for (int c = 0; c < s.Columns; c++) middle += _pin[pins + c] / s.Columns;
            var end = turn.Turn(tip) with { Z = MathF.Max(tip.Z, 1f) };
            // 허리가 위로 부푼 호. 끝이 떨어질수록 펴진다.
            var bow = Vector3.Lerp(middle, end, .5f) + new Vector3(0f, 0f, 10f + .42f * MathF.Max(0f, end.Z - 4f));
            var flat = end - middle;
            var side = MathX.NormalizeOr(new Vector2(-flat.Y, flat.X), Vector2.UnitX);
            for (int r = 1; r < s.Rows; r++)
            {
                // 둘째 단계의 가로대는 짧아져 꿰맨 너비가 좁다. 풀려 나가며 제 너비로 펴지고, 비틀리며 물결쳐 막대나 날붙이로 보이지 않는다. 찢어진 아랫단은 뭉툭하게 벌어진다.
                float down = r / (s.Rows - 1f), torn = Ramp((down - .70f) / .30f), wide = float.Lerp(1f, 1.35f, Ramp(down * 2.2f)) * (1f + .25f * torn);
                for (int c = 0; c < s.Columns; c++)
                {
                    // 뒤쪽 장은 짧고, 올마다 끝나는 데와 처지는 만큼이 다르다.
                    float frayed = StableHash.ToUnit(StableHash.Of((uint)c, (uint)sheet, 71u)), v = down * (sheet == 0 ? 1f : .84f) - .15f * frayed * torn;
                    var line = (1f - v) * (1f - v) * middle + 2f * v * (1f - v) * bow + v * v * end - new Vector3(0f, 0f, (9f * sheet + 7f * frayed) * torn);
                    int i = s.First + r * s.Columns + c;
                    var across = _pin[pins + c] - middle;
                    float half = across.Length() * MathF.Sign(c - (s.Columns - 1) * .5f);
                    var spread = Vector3.Lerp(across, new Vector3(side * half, .85f * half * MathF.Sin(v * 4.5f + _lash * .9f + sheet)), Ramp(v * 2f)) * wide;
                    var to = line + spread + new Vector3(0f, 0f, 3.6f * MathF.Sin(v * 8f - _lash * 1.9f + sheet * 1.7f) * v * (1.2f - v));
                    to.Z = MathF.Max(to.Z, .5f - _lift);
                    var now = Vector3.Lerp(_x[i], to, much);
                    _v[i] = Vector3.Lerp(_v[i], Vector3.Clamp((now - _was[i]) / Dt, new(-260f), new(260f)), much);
                    _x[i] = now;
                }
            }
        }
    }

    private static float Ramp(float u) => Math.Clamp(u, 0f, 1f) is var t ? t * t * (3f - 2f * t) : 0f;

    /// <summary>늦은 가죽이 넘어오고 있는 시각(장). 아니면 음수다.</summary>
    public float Lashing => _lash;

    // ── 보이는 것 ─────────────────────────────────────────────

    private static readonly KnightBone Hidden = new(default, default, default, default);

    /// <summary>지금 보이는 뼈(몸 좌표). 흔들리는 것과 떨어진 것을 틱 사이까지 이어 놓고, 없는 것은 크기를 0 으로 둔다.</summary>
    /// <param name="mix">지난 틱과 지금 틱의 사이(0~1).</param>
    /// <param name="open">갈비가 벌어져 보이는지. 아니면 다물린 갈비로 덮는다.</param>
    /// <param name="late">깃대를 뽑아 미늘창이 몸에 없는지.</param>
    /// <param name="lasting">떨어진 것이 바닥에 그대로 남는지.</param>
    public void Pose(float mix, bool open, bool late, bool lasting, Span<KnightBone> bones)
    {
        _seen.CopyTo(bones);
        if (!open) (bones[CaptainBody.RibR], bones[CaptainBody.RibL]) = (bones[CaptainBody.Chest] * _ribR, bones[CaptainBody.Chest] * _ribL);
        var unturn = KnightBone.Yaw(-Angle(_column));
        for (int i = 0; i < Hanging.Length; i++)
        {
            var sway = Vector2.Lerp(_bobs[i].Was, _bobs[i].Sway, mix) / Hanging[i].Cord;
            ref var bone = ref bones[Hanging[i].Bone];
            bone = IsellaRags.Made(IsellaRags.Lean(unturn.Turn(new Vector3(sway.Y, -sway.X, 0f))) * IsellaRags.Of(bone), bone.T);
        }
        if (late) bones[CaptainBody.Halberd] = bones[CaptainBody.Bell] = Hidden;
        // 등에 박혀 있을 때의 깃대에는 가로대뿐이다. 뽑는 동안 가로대의 쇠가 종으로 자란다.
        float grown = CaptainBody.Belled(_frame);
        ref var gong = ref bones[CaptainBody.Gong];
        gong = grown <= 0f ? Hidden : new(gong.X * grown, gong.Y * grown, gong.Z * grown, gong.T);
        for (int i = 0; i < _loose.Length; i++)
        {
            if (i < Jaws ? i < _jaws && !late : i - Jaws >= _pulled) continue;
            ref readonly var it = ref _loose[i];
            float left = lasting ? 1f : Math.Clamp((Lying + Gone - it.Age) / Gone, 0f, 1f);
            if (!it.On || left <= 0f)
            {
                bones[Bone(i)] = Hidden;
                continue;
            }
            var spun = Quaternion.Slerp(it.TurnWas, it.Turn, mix);
            // 못은 입에서 튀어나오는 동안 커 보인다. 게임 크기에서 무엇이 빠졌는지 읽히게 한다.
            float big = left * (i < Jaws ? 1f : 1f + 1.5f * Math.Clamp(1.2f - it.Age / .6f, 0f, 1f));
            var at = unturn * IsellaRags.Made(spun, Vector3.Lerp(it.Was, it.At, mix) - Vector3.Transform(_middle[i] * big, spun));
            bones[Bone(i)] = new(at.X * big, at.Y * big, at.Z * big, at.T);
        }
    }

    /// <summary>천의 점을 보이는 몸에 맞춰 놓는다(발밑을 원점으로 한 세상 틀).</summary>
    /// <param name="bones"><see cref="Pose"/> 가 돌려준 뼈.</param>
    public void Hang(float mix, ReadOnlySpan<KnightBone> bones, Span<Vector3> to)
    {
        var turn = KnightBone.Yaw(Angle(_column));
        // 따라가는 뼈에서 보이는 뼈로 옮기는 틀
        Span<KnightBone> moved = stackalloc KnightBone[Bones.Length];
        for (int i = 0; i < moved.Length; i++) moved[i] = turn * bones[Bones[i]] * IsellaRags.Undo(IsellaRags.Between(_holdWas[i], _hold[i], mix));
        Span<Vector3> ends = stackalloc Vector3[_limb.Length];
        for (int k = 0; k < _rig.Limbs.Length; k++)
        {
            ref readonly var limb = ref _rig.Limbs[k];
            var skin = turn * _rig.Skin((int)limb.Bone, bones[(int)limb.Bone]);
            (ends[k * 2], ends[k * 2 + 1]) = (skin.At(limb.A), skin.At(limb.B));
        }
        for (int g = 0; g < _groups.Length; g++)
        {
            int root = -1;          // 이 가닥이 난 자리
            for (int i = _groups[g].From; i < _groups[g].To; i++)
            {
                int bone = _rig.Hung[i];
                if (_pinned[i] != 0)
                {
                    to[i] = turn.Turn(_rig.Skin(bone, bones[bone]).At(_rig.Threads[i]));
                    root = i;
                    continue;
                }
                var p = Vector3.Lerp(_was[i], _x[i], mix);
                if (_dropped && i >= _big.From && i < _big.To)
                {
                    to[i] = p;
                    continue;
                }
                // 머리칼은 난 자리와 함께 옮겨지기만 한다. 고개를 따라 돌리면 한 장 만에 젖혀질 때 뿔처럼 선다.
                to[i] = g == Hair ? p + (to[root] - Vector3.Lerp(_was[root], _x[root], mix)) * _rig.Follow[i] : Vector3.Lerp(p, moved[Math.Max(0, Array.IndexOf(Bones, bone == CaptainBody.Beam ? CaptainBody.Pole : bone))].At(p), _rig.Follow[i]);
                IsellaRags.Clear(_rig, ref to[i], _blocks[g], ends, .22f);
                Rein(to, i, g == Hair);          // 몸이 한 장 만에 크게 움직여도 난 자리에서 늘어나지 않는다
                if (g == Hair) to[i].Z = MathF.Min(to[i].Z, to[root].Z + Risen);
            }
        }
    }

    /// <summary>보이는 장과 방향.</summary>
    public int Frame => _frame;
    public int Column => _column;
    /// <summary>큰 사슬이 몸에서 떨어졌는지.</summary>
    public bool Dropped => _dropped;
    /// <summary>종이 처진 데서 벌어진 거리(px).</summary>
    public float Ring => _bobs[0].Sway.Length();
    /// <summary>바닥에 떨어져 보이는 턱과 못의 수.</summary>
    public int Shown => _loose.Count(l => l.On);
}
