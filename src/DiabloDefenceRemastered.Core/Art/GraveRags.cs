namespace DiabloDefenceRemastered.Core.Art;

/// <summary>
/// 무덤지기의 몸에서 물리로 움직이는 것(2026-12-31): 앞치마·치마·머리카락·허리의 사슬과 턱뼈·열쇠, 가슴 고리에 매달린 등불, 등불을 조인 쇠고리 셋.
/// 푸는 법은 <see cref="IsellaRags"/> 와 같다. 몸은 1/15초마다 끊어 보이고, 여기 있는 것은 틱마다 풀어 이어서 움직인다. 보이는 것만 바꾸고 판정에는 쓰지 않는다.
/// </summary>
/// <remarks>자리는 발밑을 원점으로 한 세상 틀(화면 왼쪽, 보는 이 쪽 바닥, 위)이고 단위는 월드 px 다.</remarks>
public sealed class GraveRags
{
    private const int Rounds = 2, Cuts = 4, Ease = 4;
    private const float Gravity = 500f, Fastest = 850f, Dt = World.Dt;
    // 발밑이 빨라지거나 느려질 때 거꾸로 밀리는 몫, 한 번에 밀리는 끝, 한 틱에 이보다 멀리 가면 순간이동이다.
    private const float Lag = .62f, Jolt = 230f, Warp = 26f;
    // 무리(앞치마, 치마, 머리카락, 쇠붙이)마다 공기에 붙들리는 세기와 무게. 피에 전 가죽 앞치마는 치마보다 무겁고 둔하다.
    private static readonly float[] Drag = [2.6f, 1.7f, 3.0f, .7f], Heavy = [1.25f, 1f, 1.1f, 1.15f];
    // 등불의 줄 길이, 잦아드는 빠르기, 가장 멀리 벌어지는 데, 가슴이 움직일 때 남는 몫과 한 번에 채이는 끝
    private const float Cord = 12.8f, Calm = 2.2f, Swing = 4.2f, Left = .30f, Yanked = 30f;
    private const float Sagging = 2.6f, Rolling = 1.2f;                     // 풀린 쇠고리가 처지는 만큼, 떨어진 쇠고리가 바닥에 남는 시간
    private static readonly int[] Bones = [GraveBody.Hip, GraveBody.Chest, GraveBody.Head];

    // 풀린 쇠고리 하나. 조여 있다가(0) 처지고(Sag), 떨어지면(Off ≥ 0) 바닥에서 튀고 구른다.
    private struct Hoop
    {
        public float Sag, SagWas, Pace, Off;
        public Vector3 At, Was, Way;
        public Quaternion Turn, TurnWas;
        public bool Loose, Fallen;
    }

    private readonly IsellaRig _rig;
    private readonly Vector3[] _x, _was, _v, _from;             // 천의 점: 지금, 지난 틱, 빠르기, 이번 조각의 처음
    private readonly int[] _pins;
    private readonly (int From, int To)[] _groups;
    private readonly int[][] _blocks;                           // 무리마다 부딪히는 마디
    private readonly Vector3[] _start, _goal, _now;             // 따라가는 몸(몸 좌표): 매단 점, 마디의 두 끝, 등불 고리
    private readonly Vector3[] _pin, _pinWas, _limb, _limbWas;  // 같은 것을 세상 틀에
    private readonly KnightBone[] _seen;                        // 보이는 장의 뼈(몸 좌표)
    private readonly KnightBone[] _startAt = new KnightBone[3], _goalAt = new KnightBone[3], _nowAt = new KnightBone[3], _hold = new KnightBone[3], _holdWas = new KnightBone[3];
    private readonly Hoop[] _hoops = new Hoop[GraveBody.Bands];
    private readonly Vector3[] _middle;                         // 쇠고리의 가운데(등불의 틀)
    private int _frame = -1, _column, _eased;
    private float _yaw, _turn, _time;
    private Vector3 _foot, _pace, _hook, _hookPace;
    private Vector2 _sway, _swayWas, _swayPace;

    public GraveRags(IsellaRig rig)
    {
        _rig = rig;
        int n = rig.Threads.Length;
        (_x, _was, _v, _from) = (new Vector3[n], new Vector3[n], new Vector3[n], new Vector3[n]);
        _pins = [.. Enumerable.Range(0, n).Where(i => rig.Pinned[i] != 0)];
        _groups = [.. Enumerable.Range(0, 4).Select(g => (Array.IndexOf(rig.Groups, (byte)g), Array.LastIndexOf(rig.Groups, (byte)g) + 1))];
        _blocks = [.. Enumerable.Range(0, 4).Select(g => Enumerable.Range(0, rig.Limbs.Length).Where(k => ((int)rig.Limbs[k].Who >> g & 1) != 0).ToArray())];
        int body = _pins.Length + rig.Limbs.Length * 2 + 1;
        (_start, _goal, _now) = (new Vector3[body], new Vector3[body], new Vector3[body]);
        (_pin, _pinWas) = (new Vector3[_pins.Length], new Vector3[_pins.Length]);
        (_limb, _limbWas) = (new Vector3[rig.Limbs.Length * 2], new Vector3[rig.Limbs.Length * 2]);
        _seen = new KnightBone[rig.Bones];
        _middle = [.. Enumerable.Range(GraveBody.Band, GraveBody.Bands).Select(b => rig.Back[b].At((rig.Boxes[b].Low + rig.Boxes[b].High) * .5f))];
    }

    /// <summary>쉬는 자세로 오래 두어 가라앉힌 것. 새로 나타난 몸은 이것을 옮겨 받는다.</summary>
    public static GraveRags Settled(IsellaRig rig)
    {
        var made = new GraveRags(rig);
        for (int i = 0; i < 200; i++) made.Step(GraveBody.Idle.Start, 0, default);
        return made;
    }

    /// <summary>가라앉힌 모양을 이 방향으로 돌려 받는다.</summary>
    public void Take(GraveRags from, int column)
    {
        var turn = KnightBone.Yaw(Angle(column));
        for (int i = 0; i < _x.Length; i++) (_x[i], _was[i], _v[i]) = (turn.Turn(from._x[i]), turn.Turn(from._x[i]), default);
        _yaw = Angle(column);
        _frame = -1;
    }

    private static float Angle(int column) => -column * MathF.PI / 4f;

    // ── 틱마다 ───────────────────────────────────────────────

    /// <summary>한 틱을 푼다.</summary>
    /// <param name="frame">보이는 장(<see cref="GraveBody.Frame"/>).</param>
    /// <param name="column">보이는 방향.</param>
    /// <param name="foot">발밑의 자리(월드 px)를 그림 배율로 나눈 것.</param>
    /// <param name="loose">파내는 동안 풀린 쇠고리의 수.</param>
    /// <param name="drops">풀린 쇠고리가 처지지 않고 떨어지는지(두 번째 파내기).</param>
    public void Step(int frame, int column, Vector2 foot, int loose = 0, bool drops = false)
    {
        _time += Dt;
        bool first = _frame < 0;
        var at = new Vector3(-foot.X, foot.Y * 2f, 0f);
        var pace = first ? default : at - _foot;
        bool warped = pace.Length() > Warp;
        var slid = warped ? default : pace;
        pace = slid / Dt;
        var jolt = first || warped ? default : (pace - _pace) * Lag;
        if (jolt.Length() is > Jolt and var hard) jolt *= Jolt / hard;
        (_foot, _pace) = (at, pace);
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
        Dangle(turn.Turn(_now[^1]), jolt / Lag, first);
        for (int i = 0; i < _hoops.Length; i++) Hold(ref _hoops[i], i, loose > i, drops, slid);
        Blow(jolt);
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
        _goal[^1] = _seen[GraveBody.Lantern].T;
        if (!fresh) return;
        _goal.CopyTo(_start, 0);
        _goal.CopyTo(_now, 0);
        _goalAt.CopyTo(_startAt, 0);
        _goalAt.CopyTo(_nowAt, 0);
    }

    private Vector3 Carried(int bone, Vector3 rest) => _rig.Skin(bone, _seen[bone]).At(rest);

    // 가슴 고리에 매달린 추. 몸이 움직이면 등불이 뒤에 남았다가 지나쳐 되돌아온다.
    private void Dangle(Vector3 hook, Vector3 jolt, bool first)
    {
        if (first) (_hook, _hookPace) = (hook, default);
        var pace = (hook - _hook) / Dt;
        var shove = (pace - _hookPace) + jolt;
        (_hook, _hookPace) = (hook, pace);
        var kick = new Vector2(shove.X, shove.Y) * -Left;
        if (kick.Length() is > Yanked and var hard) kick *= Yanked / hard;
        _swayWas = _sway;
        _swayPace += kick;
        const float h = Dt / Cuts;
        for (int cut = 0; cut < Cuts; cut++)
        {
            _swayPace -= (_sway * (Gravity / Cord) + _swayPace * Calm) * h;
            _sway += _swayPace * h;
            if (_sway.Length() is not (> Swing and var far)) continue;
            // 가슴팍에 부딪혀 되튄다.
            var away = _sway / far;
            _sway = away * Swing;
            if (Vector2.Dot(_swayPace, away) is > 0f and var into) _swayPace -= away * (into * 1.35f);
        }
    }

    private void Hold(ref Hoop hoop, int index, bool loose, bool drops, Vector3 slid)
    {
        if (loose && !hoop.Loose) (hoop.Loose, hoop.Pace) = (true, 38f);
        if (loose && drops && !hoop.Fallen)
        {
            // 끊어진 쇠고리는 가슴 앞에서 튀어 나간다.
            var at = Band(index, 1f);
            var ahead = KnightBone.Yaw(_yaw).Turn(new Vector3(-14f + 15f * index, 38f + 9f * index, 0f));
            var middle = at.At(_middle[index]);
            (hoop.Fallen, hoop.Off, hoop.At, hoop.Was, hoop.Turn, hoop.TurnWas, hoop.Way) = (true, 0f, middle, middle, IsellaRags.Of(at), IsellaRags.Of(at), ahead + new Vector3(0f, 0f, 46f));
        }
        hoop.SagWas = hoop.Sag;
        hoop.Pace += (((hoop.Loose ? Sagging * (.7f + .3f * index) : 0f) - hoop.Sag) * 420f - hoop.Pace * 9f) * Dt;
        hoop.Sag = Math.Clamp(hoop.Sag + hoop.Pace * Dt, 0f, Sagging * 1.6f);
        if (!hoop.Fallen) return;
        hoop.Off += Dt;
        (hoop.Was, hoop.TurnWas) = (hoop.At - slid, hoop.Turn);
        hoop.At = hoop.Was + hoop.Way * Dt;
        hoop.Way.Z -= Gravity * Dt;
        const float rest = 2.2f;
        if (hoop.At.Z < rest)
        {
            hoop.At.Z = rest;
            hoop.Way = new(hoop.Way.X * .74f, hoop.Way.Y * .74f, hoop.Way.Z < -40f ? hoop.Way.Z * -.42f : 0f);
        }
        hoop.Turn = Quaternion.Normalize(IsellaRags.Lean(new Vector3(-hoop.Way.Y, hoop.Way.X, 9f + index) * (Dt / 6f)) * hoop.Turn);
    }

    // ── 천 ───────────────────────────────────────────────────

    private void Blow(Vector3 jolt)
    {
        const float h = Dt / Cuts;
        // 방 안의 옅은 바람. 무거운 자락이라 끝만 조금 흔들린다.
        var wind = new Vector3(13f * MathF.Sin(_time * .8f) + 8f * MathF.Sin(_time * 1.9f + 1f), 6f * MathF.Sin(_time * 1.1f + 2f), 0f) - _pace * new Vector3(.8f, .8f, .5f);
        _x.CopyTo(_was, 0);
        const float floor = .35f;
        for (int i = 0; i < _x.Length; i++)
            if (_rig.Pinned[i] == 0) _v[i] -= jolt;
        Span<Vector3> ends = stackalloc Vector3[_limb.Length];
        for (int cut = 1; cut <= Cuts; cut++)
        {
            float u = cut / (float)Cuts;
            for (int g = 0; g < _groups.Length; g++)
            {
                float drag = 1f - MathF.Exp(-Drag[g] * h);
                for (int i = _groups[g].From; i < _groups[g].To; i++)
                {
                    if (_rig.Pinned[i] != 0) continue;
                    var v = _v[i];
                    v.Z -= Gravity * Heavy[g] * h;
                    v += (wind - v) * drag;
                    if (v.LengthSquared() > Fastest * Fastest) v *= Fastest / v.Length();
                    _from[i] = _x[i];
                    _x[i] += v * h;
                }
            }
            for (int i = 0; i < _pins.Length; i++) _x[_pins[i]] = Vector3.Lerp(_pinWas[i], _pin[i], u);
            for (int i = 0; i < ends.Length; i++) ends[i] = Vector3.Lerp(_limbWas[i], _limb[i], u);
            for (int round = 0; round < Rounds; round++) IsellaRags.Tighten(_rig, _x, h);
            for (int g = 0; g < _groups.Length; g++)
                for (int i = _groups[g].From; i < _groups[g].To; i++)
                {
                    if (_rig.Pinned[i] != 0) continue;
                    if (IsellaRags.Clear(_rig, ref _x[i], _blocks[g], ends)) _from[i] += (_x[i] - _from[i]) * .22f;          // 닿은 데서는 조금 끌린다
                    if (_x[i].Z < floor) (_x[i].Z, _from[i]) = (floor, Vector3.Lerp(_from[i], _x[i], .5f));
                    _v[i] = (_x[i] - _from[i]) / h;
                }
        }
    }

    // ── 보이는 것 ─────────────────────────────────────────────

    private static readonly KnightBone Hidden = new(default, default, default, default);

    /// <summary>지금 보이는 뼈(몸 좌표). 흔들리는 등불과 풀린 쇠고리를 틱 사이까지 이어 놓고, 이 장에 없는 것은 크기를 0 으로 둔다.</summary>
    /// <param name="mix">지난 틱과 지금 틱의 사이(0~1).</param>
    /// <param name="broken">등불이 깨졌는지.</param>
    public void Pose(float mix, bool broken, Span<KnightBone> bones)
    {
        _seen.CopyTo(bones);
        float held = _rig.Moments[_frame].Held;
        if (held != 1f) bones[GraveBody.Load] = Hidden;
        if (held != 2f) bones[GraveBody.Bone] = Hidden;
        if (GraveBody.Unhooked(_frame)) bones[GraveBody.Spike] = Hidden;
        var unturn = KnightBone.Yaw(-Angle(_column));
        var hung = Hung(bones[GraveBody.Lantern], mix);
        bones[GraveBody.Lantern] = hung;
        bones[GraveBody.Glass] = broken ? Hidden : hung;
        for (int i = 0; i < _hoops.Length; i++)
        {
            ref readonly var hoop = ref _hoops[i];
            if (hoop.Fallen)
            {
                var spun = Quaternion.Slerp(hoop.TurnWas, hoop.Turn, mix);
                bones[GraveBody.Band + i] = hoop.Off > Rolling ? Hidden : unturn * IsellaRags.Made(spun, Vector3.Lerp(hoop.Was, hoop.At, mix) - Vector3.Transform(_middle[i], spun));
            }
            else bones[GraveBody.Band + i] = Sagged(hung, i, MathX.Lerp(hoop.SagWas, hoop.Sag, mix));
        }
    }

    // 고리를 축으로 기운 등불. 세상 틀에서 푼 처짐을 보이는 방향의 몸 좌표로 옮긴다.
    private KnightBone Hung(in KnightBone still, float mix)
    {
        var sway = Vector2.Lerp(_swayWas, _sway, mix) / Cord;
        var lean = KnightBone.Yaw(-Angle(_column)).Turn(new Vector3(sway.Y, -sway.X, 0f));
        return IsellaRags.Made(IsellaRags.Lean(lean) * IsellaRags.Of(still), still.T);
    }

    // 풀린 쇠고리는 등불에서 미끄러져 내리며 한쪽으로 기운다.
    private static KnightBone Sagged(in KnightBone lantern, int index, float sag) => sag < .01f ? lantern
        : lantern * IsellaRags.Made(IsellaRags.Lean(new Vector3(index == 1 ? -.05f : .05f, index == 0 ? .07f : -.06f, 0f) * sag), new Vector3(0f, 0f, -sag));

    // 세상 틀에서 본 쇠고리의 지금 틀
    private KnightBone Band(int index, float mix) => KnightBone.Yaw(Angle(_column)) * Sagged(Hung(_seen[GraveBody.Lantern], mix), index, _hoops[index].Sag);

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
            for (int i = _groups[g].From; i < _groups[g].To; i++)
            {
                int bone = _rig.Hung[i];
                if (_rig.Pinned[i] != 0)
                {
                    to[i] = turn.Turn(_rig.Skin(bone, bones[bone]).At(_rig.Threads[i]));
                    continue;
                }
                var p = Vector3.Lerp(_was[i], _x[i], mix);
                to[i] = Vector3.Lerp(p, moved[Math.Max(0, Array.IndexOf(Bones, bone))].At(p), _rig.Follow[i]);
                IsellaRags.Clear(_rig, ref to[i], _blocks[g], ends, .22f);
            }
    }

    /// <summary>보이는 장과 방향.</summary>
    public int Frame => _frame;
    public int Column => _column;
    /// <summary>등불이 처진 데서 벌어진 거리(px).</summary>
    public float Sway => _sway.Length();
}
