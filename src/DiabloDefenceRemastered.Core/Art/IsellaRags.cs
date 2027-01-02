namespace DiabloDefenceRemastered.Core.Art;

/// <summary>
/// 이셀라의 몸에서 물리로 움직이는 것(2026-12-31): 가슴에 매달린 고개와 턱, 못 하나에 걸린 반가면, 망토·치마·머리카락·허리의 사슬, 놓은 시위.
/// 몸은 1/15초마다 한 장씩 끊어 보이지만 여기 있는 것은 틱마다 풀어 이어서 움직인다. 매단 자리와 부딪히는 몸은 한 장을 네 틱에 걸쳐 따라가고, 그릴 때 보이는 몸에 다시 맞춘다. 보이는 것만 바꾸고 판정에는 쓰지 않는다.
/// </summary>
/// <remarks>
/// 자리는 발밑을 원점으로 한 세상 틀(화면 왼쪽, 보는 이 쪽 바닥, 위)이고 단위는 몸의 단위다. 발밑이 움직이면 그만큼 거꾸로 밀리고 맞바람을 받는다.
/// </remarks>
public sealed class IsellaRags
{
    public const int Free = 0, Skirt = 1, Hair = 2, Iron = 3;
    private const int Rounds = 2, Cuts = 4, Ease = 4;
    private const float Gravity = 500f, Fastest = 850f, Dt = World.Dt;
    // 발밑이 빨라지거나 느려질 때 거꾸로 밀리는 몫, 뛰어오를 때의 몫, 한 번에 밀리는 끝, 한 틱에 이보다 멀리 가면 순간이동이다.
    private const float Lag = .62f, LiftLag = .30f, Jolt = 230f, Warp = 26f;
    // 무리마다 공기에 붙들리는 세기와 무게. 머리카락은 엉겨 붙어 무겁고 느리다.
    private static readonly float[] Drag = [1.9f, 1.5f, 3.4f, .7f], Heavy = [1f, 1f, 1.35f, 1.1f];
    private const float Sink = 13f;                                          // 머리카락이 위로 솟을 때 더 붙들리는 세기. 몸이 일어선 뒤 가볍게 떠오르지 않게 한다
    // 얼굴 앞에서 머리카락이 갈라지는 폭의 절반(머리의 쉬는 자리, 얼굴의 반은 3.4). 늘어뜨린 고개에서는 뼈가 조금 비치고, 든 고개에서는 얼굴이 드러난다.
    private const float Parted = 1.7f, Bared = 4.6f;

    private readonly IsellaRig _rig;
    private readonly Vector3[] _x, _was, _v, _from;             // 천의 점: 지금, 지난 틱, 빠르기, 이번 조각의 처음
    private readonly int[] _pins;                               // 매단 점의 번호. 머리카락은 뒤에 모았다
    private readonly int _bodyPins;                             // 가슴과 허리에 매단 점의 수
    private readonly (int From, int To)[] _groups;
    private readonly int[][] _blocks;                           // 무리마다 부딪히는 마디
    private readonly bool[] _onHead;                            // 고개에 붙은 마디
    private readonly float[] _side, _thick;                     // 머리카락 점이 갈라지는 쪽(가닥이 난 자리를 따른다)과 덩어리의 굵기만큼 더 비키는 폭
    private readonly Vector3[] _start, _goal, _now;             // 따라가는 몸(몸 좌표): 매단 점, 마디의 두 끝
    private readonly Vector3[] _pin, _pinWas, _limb, _limbWas;  // 같은 것을 세상 틀에
    private readonly KnightBone[] _seen;                        // 보이는 장의 뼈(반동을 넣고 고개는 뺀 몸 좌표)
    private (KnightBone Hip, KnightBone Chest) _startAt, _goalAt, _nowAt;
    private int _frame = -1, _column, _eased;
    private IsellaBody.Sway _kick;
    private float _yaw, _turn;
    private Vector3 _foot, _pace, _neck, _neckPace;
    private Quaternion _head = Quaternion.Identity, _headWas = Quaternion.Identity, _chest = Quaternion.Identity;
    private Vector3 _spin;
    private float _jaw = JawRest, _jawWas = JawRest, _jawPace, _flap, _flapWas, _flapPace, _gape = GapeRest, _gapeWas = GapeRest, _gapePace;
    private float _twang, _twangAge = 9f, _drawn;
    private float _time, _lift, _liftWas;
    private (KnightBone Hip, KnightBone Chest, KnightBone Head) _holdWas, _hold;   // 따라가는 뼈(세상 틀): 지난 틱, 지금

    public IsellaRags(IsellaRig rig)
    {
        _rig = rig;
        int n = rig.Threads.Length;
        (_x, _was, _v, _from) = (new Vector3[n], new Vector3[n], new Vector3[n], new Vector3[n]);
        _pins = [.. Enumerable.Range(0, n).Where(i => rig.Pinned[i] != 0).OrderBy(i => rig.Hung[i] == IsellaRig.Head ? 1 : 0)];
        _bodyPins = _pins.Count(i => rig.Hung[i] != IsellaRig.Head);
        _groups = [.. Enumerable.Range(0, 4).Select(g => (Array.IndexOf(rig.Groups, (byte)g), Array.LastIndexOf(rig.Groups, (byte)g) + 1))];
        _blocks = [.. Enumerable.Range(0, 4).Select(g => Enumerable.Range(0, rig.Limbs.Length).Where(k => ((int)rig.Limbs[k].Who >> g & 1) != 0).ToArray())];
        _onHead = [.. rig.Limbs.Select(l => (int)l.Bone is >= IsellaRig.Neck and <= IsellaRig.Mask)];
        int body = _bodyPins + rig.Limbs.Length * 2;
        (_start, _goal, _now) = (new Vector3[body], new Vector3[body], new Vector3[body]);
        (_pin, _pinWas) = (new Vector3[_pins.Length], new Vector3[_pins.Length]);
        (_limb, _limbWas) = (new Vector3[rig.Limbs.Length * 2], new Vector3[rig.Limbs.Length * 2]);
        _seen = new KnightBone[rig.Bones];
        (_side, _thick) = (new float[n], new float[n]);
        foreach (var one in rig.Locks) Array.Fill(_thick, one.Width * .45f, (int)one.First, (int)one.Count);
        float root = 1f;
        for (int i = _groups[Hair].From; i < _groups[Hair].To; i++)
        {
            if (rig.Pinned[i] != 0) root = MathF.Abs(rig.Threads[i].X) > .4f ? MathF.Sign(rig.Threads[i].X) : root;
            _side[i] = root;
        }
    }

    /// <summary>쉬는 자세로 오래 두어 가라앉힌 것. 새로 나타난 몸은 이것을 옮겨 받는다.</summary>
    public static IsellaRags Settled(IsellaRig rig)
    {
        var made = new IsellaRags(rig);
        for (int i = 0; i < 200; i++) made.Step(IsellaBody.Limp.Idle.Start, 0, default, default, 0f);
        return made;
    }

    /// <summary>가라앉힌 모양을 이 방향으로 돌려 받는다.</summary>
    public void Take(IsellaRags from, int column)
    {
        var turn = KnightBone.Yaw(Angle(column));
        for (int i = 0; i < _x.Length; i++) (_x[i], _was[i], _v[i]) = (turn.Turn(from._x[i]), turn.Turn(from._x[i]), default);
        _yaw = Angle(column);
        _head = _headWas = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, Angle(column)) * from._head;
        _spin = default;
        (_jaw, _flap, _gape) = (_jawWas, _flapWas, _gapeWas) = (from._jaw, from._flap, from._gape);
        _frame = -1;
    }

    private static float Angle(int column) => -column * MathF.PI / 4f;

    // ── 틱마다 ───────────────────────────────────────────────

    /// <summary>한 틱을 푼다.</summary>
    /// <param name="frame">보이는 장(<see cref="IsellaBody.Frame"/>).</param>
    /// <param name="column">보이는 방향.</param>
    /// <param name="foot">발밑의 자리(월드 px)를 그림 배율로 나눈 것.</param>
    /// <param name="height">떠 있는 높이(화면 px)를 그림 배율로 나눈 것.</param>
    /// <param name="lift">고개를 드는 정도(0~1). 음수면 그만큼 턱을 가슴으로 떨어뜨린다. <see cref="IsellaSpeech"/> 가 정한다.</param>
    /// <param name="say">말소리의 크기(0~1). 말하지 않으면 음수.</param>
    public void Step(int frame, int column, IsellaBody.Sway kick, Vector2 foot, float height, float lift = 0f, float say = -1f)
    {
        _time += Dt;
        bool first = _frame < 0;
        var at = new Vector3(-foot.X, foot.Y * 2f, height / .8660254f) / IsellaRig.Size;
        var pace = first ? default : at - _foot;
        bool warped = pace.Length() > Warp;
        pace = warped ? default : pace / Dt;
        var jolt = (pace - _pace) * new Vector3(Lag, Lag, LiftLag);
        if (first || warped) jolt = default;
        if (jolt.Length() is > Jolt and var hard) jolt *= Jolt / hard;
        (_foot, _pace) = (at, pace);
        See(frame, column, kick);

        // 몸은 한 장을 네 틱에, 45도를 예닐곱 틱에 따라간다.
        _eased = first ? Ease : Math.Min(Ease, _eased + 1);
        float u = _eased / (float)Ease;
        for (int i = 0; i < _now.Length; i++) _now[i] = Vector3.Lerp(_start[i], _goal[i], u);
        _nowAt = (Between(_startAt.Hip, _goalAt.Hip, u), Between(_startAt.Chest, _goalAt.Chest, u));
        float left = MathF.IEEERemainder(Angle(column) - _yaw, MathF.Tau);
        _yaw += Math.Clamp(left, -_turn, _turn);

        var turn = KnightBone.Yaw(_yaw);
        (KnightBone Hip, KnightBone Chest) hold = (turn * _nowAt.Hip, turn * _nowAt.Chest);
        (_liftWas, _lift) = (_lift, lift);
        Nod(hold.Chest, frame, jolt, first, lift, say);
        _holdWas = _hold;
        _hold = (hold.Hip, hold.Chest, HeadOn(hold.Chest, Bend(hold.Chest, _head), drawn: Drawn(lift)));
        if (first) _holdWas = _hold;
        _pin.CopyTo(_pinWas, 0);
        _limb.CopyTo(_limbWas, 0);
        var skull = _rig.Skin(IsellaRig.Head, _hold.Head);
        for (int i = 0; i < _pins.Length; i++) _pin[i] = i < _bodyPins ? turn.Turn(_now[i]) : skull.At(_rig.Threads[_pins[i]]);
        for (int k = 0; k < _rig.Limbs.Length; k++)
        {
            ref readonly var limb = ref _rig.Limbs[k];
            for (int end = 0; end < 2; end++) _limb[k * 2 + end] = _onHead[k] ? skull.At(end == 0 ? limb.A : limb.B) : turn.Turn(_now[_bodyPins + k * 2 + end]);
        }
        if (first)
        {
            _pin.CopyTo(_pinWas, 0);
            _limb.CopyTo(_limbWas, 0);
            if (_x[0] == default) for (int i = 0; i < _x.Length; i++) _was[i] = _x[i] = turn.At(_rig.Threads[i]);
        }
        Blow(jolt);
        _twangAge += Dt;
    }

    // 장이 바뀌면 지금 따라가던 자세에서 새 장까지 다시 네 틱을 센다.
    private void See(int frame, int column, IsellaBody.Sway kick)
    {
        if (column != _column || _frame < 0)
            _turn = MathF.Max(MathF.PI / 4f / 6.5f, MathF.Abs(MathF.IEEERemainder(Angle(column) - _yaw, MathF.Tau)) / 8f);
        if (_frame < 0) _yaw = Angle(column);
        _column = column;
        if (frame == _frame && kick == _kick) return;
        float pulled = Pulled(frame);
        bool fresh = _frame < 0;
        (_frame, _kick) = (frame, kick);
        _now.CopyTo(_start, 0);
        (_startAt, _eased) = (_nowAt, 0);
        var bones = _rig.Frame(frame);
        for (int i = 0; i < _seen.Length; i++) _seen[i] = bones[i];
        _goalAt = (Shoved(bones[IsellaRig.Hip]), Shoved(bones[IsellaRig.Chest]));
        for (int i = 0; i < _bodyPins; i++) _goal[i] = Carried(_rig.Hung[_pins[i]], _rig.Threads[_pins[i]]);
        for (int k = 0; k < _rig.Limbs.Length; k++)
        {
            ref readonly var limb = ref _rig.Limbs[k];
            if (_onHead[k]) continue;
            (_goal[_bodyPins + k * 2], _goal[_bodyPins + k * 2 + 1]) = (Carried((int)limb.Bone, limb.A), Carried((int)limb.Bone, limb.B));
        }
        if (fresh)
        {
            _goal.CopyTo(_start, 0);
            _goal.CopyTo(_now, 0);
            _startAt = _nowAt = _goalAt;
        }
        // 당긴 시위가 한꺼번에 풀리면 제자리를 지나쳐 떤다.
        if (_drawn - pulled > 3f) (_twang, _twangAge) = (MathF.Min(2.4f, (_drawn - pulled) * .16f), 0f);
        _drawn = pulled;
    }

    private KnightBone Shoved(in KnightBone bone) => new(bone.X, bone.Y, bone.Z, bone.T + IsellaBody.Recoil(bone.T, _kick));
    private Vector3 Shoved(Vector3 at) => at + IsellaBody.Recoil(at, _kick);
    private Vector3 Carried(int bone, Vector3 rest) => Shoved(_rig.Skin(bone, _seen[bone]).At(rest));

    // 시위가 쉬는 자리에서 당겨진 거리
    private float Pulled(int frame)
    {
        var bones = _rig.Frame(frame);
        var (top, low) = Ends(bones);
        var way = Vector3.Normalize(top - low);
        var off = _rig.Moments[frame].Nock - low;
        return _rig.Moments[frame].Held > 0f ? (off - way * Vector3.Dot(off, way)).Length() : 0f;
    }

    private (Vector3 Top, Vector3 Low) Ends(ReadOnlySpan<KnightBone> bones)
    {
        return (One(_rig.Marks[0], bones), One(_rig.Marks[1], bones));

        Vector3 One(in IsellaRig.Mark m, ReadOnlySpan<KnightBone> b) => Vector3.Lerp(_rig.Skin((int)m.A, b[(int)m.A]).At(m.At), _rig.Skin((int)m.B, b[(int)m.B]).At(m.At), m.Much);
    }

    internal static KnightBone Between(in KnightBone a, in KnightBone b, float u) => Made(Quaternion.Slerp(Of(a), Of(b), u), Vector3.Lerp(a.T, b.T, u));
    internal static Quaternion Of(in KnightBone b) => Quaternion.CreateFromRotationMatrix(new Matrix4x4(b.X.X, b.X.Y, b.X.Z, 0f, b.Y.X, b.Y.Y, b.Y.Z, 0f, b.Z.X, b.Z.Y, b.Z.Z, 0f, 0f, 0f, 0f, 1f));
    internal static KnightBone Made(Quaternion q, Vector3 at) => new(Vector3.Transform(Vector3.UnitX, q), Vector3.Transform(Vector3.UnitY, q), Vector3.Transform(Vector3.UnitZ, q), at);

    /// <summary>바로 선 축을 돌아간 각(라디안). 이만큼 옆 방향의 색을 쓴다.</summary>
    public static float Twist(in KnightBone b)
    {
        var q = Of(b);
        return MathF.IEEERemainder(2f * MathF.Atan2(q.Z, q.W), MathF.Tau);
    }

    // ── 고개 ─────────────────────────────────────────────────

    private const float NeckLength = 7.6f, Reach = 12f, Skull = 3.6f;          // 목의 길이, 목이 시작하는 데서 머리의 무게중심까지, 머리의 반지름
    private const float Stiff = 112f, TwistStiff = 52f, Loose = 4.6f;          // 목이 버티는 힘과 잦아드는 빠르기. 한 번 흔들리면 1.3초쯤 덜렁거린다
    private const float Tilt = .44f, Drop = -.16f;                             // 부러진 목이 쉬는 쪽: 자기 오른쪽, 앞(음수면 뒤로 젖혀 얼굴이 들린다). 무게가 더해져 40도쯤 꺾인다
    private const float JawRest = -.36f, GapeRest = .16f;
    private static readonly Vector3 NeckAt = new(0f, .8f, 1.62f);

    private static readonly Vector3 Sagged = new(-.62f, .20f, 0f);            // 떨어뜨린 고개: 턱이 가슴에 닿아 머리카락이 얼굴을 덮는다
    private static readonly Vector3 Raised = new(.40f, .05f, 0f);             // 든 고개: 바로 서서 턱이 들린다

    // 가슴에 매달린 추로 푼다. 몸이 움직이면 늦게 따라오고 지나쳐서 되돌아온다. 말할 때만 줄에 끌려 올라가듯 서고, 줄을 놓으면 다시 떨어진다.
    private void Nod(in KnightBone chest, int frame, Vector3 jolt, bool first, float lift, float say)
    {
        var torso = Of(chest);
        var root = chest.At(NeckAt);
        var goal = torso * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, _rig.Moments[frame].Yaw) * Lean(Vector3.Lerp(new Vector3(-Drop, Tilt, 0f), Sagged, MathF.Max(0f, -lift)));
        float hold = MathF.Abs(lift);          // 줄에 끌리는 동안에는 떨어뜨린 채로도, 든 채로도 덜 덜렁거린다
        lift = MathF.Max(0f, lift);
        if (lift > 0f)
        {
            // 몸이 숙어도 보는 쪽으로 든다. 힘이 없어 잘게 떤다.
            var shiver = new Vector3(MathF.Sin(_time * 41f), MathF.Sin(_time * 33f + 1f), MathF.Sin(_time * 27f + 2f)) * .022f;
            goal = Quaternion.Slerp(goal, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, _yaw) * Lean(Raised + shiver), lift);
        }
        if (first)
        {
            if (_head == Quaternion.Identity) _head = goal;
            (_neck, _neckPace, _chest, _headWas) = (root, default, torso, _head);
        }
        var pace = (root - _neck) / Dt;
        var shove = ((pace - _neckPace) * .30f - jolt * .45f) * (1f - .55f * hold);          // 목이 빨라지는 만큼 머리는 뒤에 남는다
        if (shove.Length() is > 95f and var hard) shove *= 95f / hard;
        (_neck, _neckPace) = (root, pace);
        var swirl = Turned(torso * Quaternion.Conjugate(_chest)) / Dt;
        _chest = torso;
        _headWas = _head;
        (_jawWas, _flapWas, _gapeWas) = (_jaw, _flap, _gape);
        var before = _spin;
        const float h = Dt / Cuts;
        for (int cut = 0; cut < Cuts; cut++)
        {
            var arm = Vector3.Transform(Vector3.UnitZ, _head);
            var off = Turned(goal * Quaternion.Conjugate(_head));
            var along = arm * Vector3.Dot(off, arm);
            var pull = (off - along) * (Stiff * (1f + 2.2f * hold)) + along * TwistStiff + Vector3.Cross(arm, new Vector3(0f, 0f, -Gravity * (1f - .92f * lift))) / Reach;
            // 목뼈가 더 꺾이지 않는 데서는 되튄다.
            var spine = Vector3.Transform(Vector3.UnitZ, torso);
            float bent = MathF.Acos(Math.Clamp(Vector3.Dot(spine, arm), -1f, 1f));
            if (bent > 1.0f && Vector3.Cross(arm, spine) is var back && back.Length() > 1e-4f) pull += Vector3.Normalize(back) * ((bent - 1.0f) * 900f);
            _spin += (pull - (_spin - swirl * .5f) * (Loose + 13f * hold)) * h - Vector3.Cross(arm, shove) / (Reach * Cuts);
            if (_spin.Length() is > 17f and var wild) _spin *= 17f / wild;
            _head = Quaternion.Normalize(Lean(_spin * h) * _head);
            // 쓰러진 몸의 머리는 바닥에 얹힌다.
            arm = Vector3.Transform(Vector3.UnitZ, _head);
            float under = Skull - _foot.Z - (root.Z + arm.Z * Reach);
            if (under > 0f && Vector3.Cross(arm, Vector3.UnitZ) is var rise && rise.Length() > 1e-3f)
            {
                rise = Vector3.Normalize(rise);
                _head = Quaternion.Normalize(Lean(rise * MathF.Min(.5f, under / Reach)) * _head);
                _spin -= rise * MathF.Min(0f, Vector3.Dot(_spin, rise));
                _spin *= .9f;
            }
        }

        // 턱과 가면은 머리에 매달린 작은 추다. 머리가 급히 돌거나 흔들리면 벌어졌다가 되튄다.
        var kick = Vector3.Transform((_spin - before) / Dt, Quaternion.Conjugate(_head));
        var tug = Vector3.Transform(shove / Dt, Quaternion.Conjugate(_head));
        var down = Vector3.Transform(-Vector3.UnitZ, Quaternion.Conjugate(_head));
        // 말할 때는 소리의 크기만큼 벌어졌다 다물린다.
        var (hang, held, quick) = say < 0f ? (JawRest + .10f * down.Y, 350f, 6.8f) : (-.05f - .46f * say, 1500f, 48f);
        for (int cut = 0; cut < Cuts; cut++)
        {
            Swing(ref _jaw, ref _jawPace, hang, held, quick, -.42f * kick.X + .010f * tug.Z, -.56f, -.02f, .25f);
            Swing(ref _flap, ref _flapPace, -.10f + .22f * down.Y, 190f, 3.6f, -.55f * kick.X + .012f * tug.Z, -.34f, .16f, .3f);
            Swing(ref _gape, ref _gapePace, GapeRest + .30f * MathF.Max(0f, down.Y) - .16f * down.X, 150f, 3.2f, -.75f * kick.Z + .014f * tug.X, .10f, .62f, .35f);
        }

        static void Swing(ref float at, ref float pace, float rest, float stiff, float loose, float push, float low, float high, float bounce)
        {
            pace += ((rest - at) * stiff - pace * loose + push) * h;
            at += pace * h;
            if (at < low) (at, pace) = (low, MathF.Abs(pace) * bounce);
            if (at > high) (at, pace) = (high, -MathF.Abs(pace) * bounce);
        }
    }

    internal static Quaternion Lean(Vector3 v)
    {
        float a = v.Length();
        return a < 1e-6f ? Quaternion.Identity : Quaternion.CreateFromAxisAngle(v / a, a);
    }

    private static Vector3 Turned(Quaternion q)
    {
        if (q.W < 0f) q = -q;
        var v = new Vector3(q.X, q.Y, q.Z);
        float s = v.Length();
        return s < 1e-6f ? v * 2f : v * (2f * MathF.Atan2(s, q.W) / s);
    }

    // 가슴에서 본 고개의 꺾임. 몸이 한 번에 크게 돌아도 목이 끊어질 만큼 비틀지 않는다.
    private static Quaternion Bend(in KnightBone chest, Quaternion head)
    {
        var bend = Quaternion.Conjugate(Of(chest)) * head;
        if (bend.W < 0f) bend = -bend;
        float twist = 2f * MathF.Atan2(bend.Z, bend.W);
        twist = MathF.IEEERemainder(twist, MathF.Tau);
        var about = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, twist);
        var tilt = Turned(bend * Quaternion.Conjugate(about));
        if (tilt.Length() is > 1.25f and var far) tilt *= 1.25f / far;
        return Lean(tilt) * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, Math.Clamp(twist, -1.2f, 1.2f));
    }

    private static readonly float[] Shares = [.40f, .68f, .88f];
    // 줄이 머리를 당겨 올리면 부러진 목이 늘어난다. 등 뒤에서도 뒤통수가 어깨에서 떨어지는 것이 보인다.
    private const float Stretch = 2.6f;
    private static float Drawn(float lift) => Stretch * Math.Clamp((lift - .4f) / .6f, 0f, 1f);

    private static KnightBone HeadOn(in KnightBone chest, Quaternion bend, Span<KnightBone> neck = default, float drawn = 0f)
    {
        var torso = Of(chest);
        var at = chest.At(NeckAt);
        for (int i = 0; i < Shares.Length; i++)
        {
            var part = Made(torso * Quaternion.Slerp(Quaternion.Identity, bend, Shares[i]), at);
            if (neck.Length > i) neck[i] = part;
            at += part.Z * ((NeckLength + drawn) / Shares.Length);
        }
        return Made(torso * bend, at);
    }

    // ── 천 ───────────────────────────────────────────────────

    private void Blow(Vector3 jolt)
    {
        const float h = Dt / Cuts;
        // 방 안의 옅은 바람. 멎어 선 몸에서도 자락 끝이 조금씩 흔들린다.
        var wind = new Vector3(15f * MathF.Sin(_time * .8f) + 9f * MathF.Sin(_time * 1.9f + 1f), 7f * MathF.Sin(_time * 1.1f + 2f), 0f) - _pace * new Vector3(.8f, .8f, .5f);
        // 망토는 몸에서 떠 있어야 삭은 옆구리와 뼈팔이 보인다. 자기 왼쪽 뒤로 밀어 준다.
        var puff = KnightBone.Yaw(_yaw).Turn(new Vector3(-62f, -34f, 0f)) * (1f + .25f * MathF.Sin(_time * 1.3f));
        _x.CopyTo(_was, 0);
        float floor = -MathF.Max(0f, _foot.Z) + .35f;
        var skull = _rig.Skin(IsellaRig.Head, _hold.Head);
        var into = Undo(skull);
        float part = _lift < 0f ? Parted * (1f + _lift) : MathX.Lerp(Parted, Bared, _lift);
        for (int i = 0; i < _x.Length; i++)
        {
            if (_rig.Pinned[i] != 0) continue;
            _v[i] -= jolt;
        }
        Span<Vector3> ends = stackalloc Vector3[_limb.Length];
        float sink = MathF.Exp(-Sink * h);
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
                    v += ((g == Free ? wind + puff : wind) - v) * drag;
                    if (g == Hair && v.Z > 0f) v.Z *= sink;
                    if (v.LengthSquared() > Fastest * Fastest) v *= Fastest / v.Length();
                    _from[i] = _x[i];
                    _x[i] += v * h;
                }
            }
            for (int i = 0; i < _pins.Length; i++) _x[_pins[i]] = Vector3.Lerp(_pinWas[i], _pin[i], u);
            for (int i = 0; i < ends.Length; i++) ends[i] = Vector3.Lerp(_limbWas[i], _limb[i], u);
            for (int round = 0; round < Rounds; round++) Tighten(_rig, _x, h);
            for (int g = 0; g < _groups.Length; g++)
                for (int i = _groups[g].From; i < _groups[g].To; i++)
                {
                    if (_rig.Pinned[i] != 0) continue;
                    if (g == Hair) Part(ref _x[i], _side[i], part + _thick[i], skull, into);
                    if (Clear(_rig, ref _x[i], _blocks[g], ends)) _from[i] += (_x[i] - _from[i]) * .22f;          // 닿은 데서는 조금 끌린다
                    if (_x[i].Z < floor) (_x[i].Z, _from[i]) = (floor, Vector3.Lerp(_from[i], _x[i], .5f));
                    _v[i] = (_x[i] - _from[i]) / h;
                }
        }
    }

    // 얼굴 앞을 지나는 머리카락을 난 쪽으로 천천히 밀어 가른다.
    private static void Part(ref Vector3 p, float side, float half, in KnightBone skull, in KnightBone into)
    {
        var at = into.At(p);
        half *= Math.Clamp((94f - at.Z) / 4f, 0f, 1f) * Math.Clamp((at.Z - 74f) / 6f, 0f, 1f);
        if (at.Y < 2.5f || at.Y > 13f || at.X * side >= half) return;
        p += skull.X * ((side * half - at.X) * .07f);
    }

    // 점마다 무게가 같은 끈을 차례로 맞춘다(XPBD). 매단 점은 움직이지 않는다.
    internal static void Tighten(IsellaRig rig, Vector3[] x, float h, byte[]? pinned = null)
    {
        pinned ??= rig.Pinned;
        float per = 1f / (h * h);
        foreach (ref readonly var tie in rig.Ties.AsSpan())
        {
            float a = pinned[tie.A] != 0 ? 0f : 1f, b = pinned[tie.B] != 0 ? 0f : 1f;
            if (a + b == 0f) continue;
            var d = x[tie.B] - x[tie.A];
            float length = d.Length();
            if (length < 1e-5f) continue;
            d *= (length - tie.Length) / (length * (a + b + tie.Soft * per));
            x[tie.A] += d * a;
            x[tie.B] -= d * b;
        }
    }

    /// <summary>몸에 파묻힌 점을 겉으로 밀어낸다.</summary>
    /// <param name="ends">마디마다 두 끝의 지금 자리.</param>
    internal static bool Clear(IsellaRig rig, ref Vector3 p, int[] limbs, ReadOnlySpan<Vector3> ends, float gap = .3f)
    {
        bool touched = false;
        foreach (int k in limbs)
        {
            var a = ends[k * 2];
            var ab = ends[k * 2 + 1] - a;
            var q = p - a;
            q -= ab * Math.Clamp(Vector3.Dot(q, ab) / MathF.Max(1e-4f, ab.LengthSquared()), 0f, 1f);
            float r = rig.Limbs[k].R + gap, d = q.LengthSquared();
            if (d >= r * r || d < 1e-6f) continue;
            p += q * (r / MathF.Sqrt(d) - 1f);
            touched = true;
        }
        return touched;
    }

    // ── 보이는 것 ─────────────────────────────────────────────

    /// <summary>지금 보이는 뼈(몸 좌표). 고개·턱·반가면은 틱 사이까지 이어 놓는다.</summary>
    /// <param name="mix">지난 틱과 지금 틱의 사이(0~1).</param>
    public void Pose(float mix, Span<KnightBone> bones)
    {
        _seen.CopyTo(bones);
        var unturn = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -Angle(_column));
        var chest = bones[IsellaRig.Chest];
        var head = HeadOn(chest, Bend(chest, unturn * Quaternion.Slerp(_headWas, _head, mix)), bones[IsellaRig.Neck..IsellaRig.Head], Drawn(MathX.Lerp(_liftWas, _lift, mix)));
        bones[IsellaRig.Head] = head;
        bones[IsellaRig.Jaw] = Hinged(head, _rig.JawAt, Lean(new(MathX.Lerp(_jawWas, _jaw, mix), 0f, 0f)));
        bones[IsellaRig.Mask] = Hinged(head, _rig.Nail, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathX.Lerp(_gapeWas, _gape, mix)) * Lean(new(MathX.Lerp(_flapWas, _flap, mix), 0f, 0f)));
    }

    // 쉬는 자세의 한 자리를 축으로 돌린다.
    private KnightBone Hinged(in KnightBone head, Vector3 pivot, Quaternion turn)
    {
        var rest = _rig.Rest[IsellaRig.Head];
        var local = rest.Transposed.Turn(pivot - rest.T);
        return head * Made(turn, local - Vector3.Transform(local, turn));
    }

    /// <summary>천의 점을 보이는 몸에 맞춰 놓는다(발밑을 원점으로 한 세상 틀).</summary>
    /// <param name="bones"><see cref="Pose"/> 가 돌려준 뼈.</param>
    public void Hang(float mix, ReadOnlySpan<KnightBone> bones, Span<Vector3> to)
    {
        var turn = KnightBone.Yaw(Angle(_column));
        var hold = (Hip: Between(_holdWas.Hip, _hold.Hip, mix), Chest: Between(_holdWas.Chest, _hold.Chest, mix), Head: Between(_holdWas.Head, _hold.Head, mix));
        // 따라가는 뼈에서 보이는 뼈로 옮기는 틀
        KnightBone hip = turn * Shoved(bones[IsellaRig.Hip]) * Undo(hold.Hip), chest = turn * Shoved(bones[IsellaRig.Chest]) * Undo(hold.Chest), head = turn * Shoved(bones[IsellaRig.Head]) * Undo(hold.Head);
        Span<Vector3> ends = stackalloc Vector3[_limb.Length];
        for (int k = 0; k < _rig.Limbs.Length; k++)
        {
            ref readonly var limb = ref _rig.Limbs[k];
            var skin = turn * _rig.Skin((int)limb.Bone, bones[(int)limb.Bone]);
            (ends[k * 2], ends[k * 2 + 1]) = (skin.At(limb.A), skin.At(limb.B));
            if (_kick.Still) continue;
            var own = _rig.Skin((int)limb.Bone, bones[(int)limb.Bone]);
            (ends[k * 2], ends[k * 2 + 1]) = (turn.Turn(Shoved(own.At(limb.A))), turn.Turn(Shoved(own.At(limb.B))));
        }
        for (int g = 0; g < _groups.Length; g++)
            for (int i = _groups[g].From; i < _groups[g].To; i++)
            {
                int bone = _rig.Hung[i];
                if (_rig.Pinned[i] != 0)
                {
                    to[i] = turn.Turn(Shoved(_rig.Skin(bone, bones[bone]).At(_rig.Threads[i])));
                    continue;
                }
                var p = Vector3.Lerp(_was[i], _x[i], mix);
                to[i] = Vector3.Lerp(p, (bone == IsellaRig.Hip ? hip : bone == IsellaRig.Chest ? chest : head).At(p), _rig.Follow[i]);
                Clear(_rig, ref to[i], _blocks[g], ends, .22f);
            }
    }

    internal static KnightBone Undo(in KnightBone b)
    {
        var turn = b.Transposed;
        return new(turn.X, turn.Y, turn.Z, -turn.Turn(b.T));
    }

    /// <summary>시위의 위 끝, 꺾인 데, 아래 끝(발밑을 원점으로 한 세상 틀). 놓은 뒤에는 짧게 떤다.</summary>
    public (Vector3 Top, Vector3 Nock, Vector3 Low) String(float mix, ReadOnlySpan<KnightBone> bones)
    {
        var turn = KnightBone.Yaw(Angle(_column));
        var (top, low) = Ends(bones);
        ref readonly var now = ref _rig.Moments[_frame];
        var nock = now.Nock;
        float age = _twangAge + (mix - 1f) * Dt;
        if (now.Held == 0f || _twangAge < .2f) nock += bones[IsellaRig.Bow].Y * (_twang * MathF.Sin(age * 76f) * MathF.Exp(-MathF.Max(0f, age) * 13f));
        return (turn.Turn(Shoved(top)), turn.Turn(Shoved(nock)), turn.Turn(Shoved(low)));
    }

    /// <summary>지금 장의 눈불의 세기.</summary>
    public float Glow => _frame < 0 ? 0f : _rig.Moments[_frame].Glow;
    /// <summary>1페이즈의 힘없는 동작을 하고 있는지.</summary>
    public bool Limp => _frame >= IsellaBody.Limp.Idle.Start;
    public IsellaBody.Sway Kick => _kick;
    public int Column => _column;
    /// <summary>고개의 꺾임이 쉬는 가슴에서 벌어진 각(라디안).</summary>
    public float Bent => MathF.Acos(Math.Clamp(Vector3.Dot(_hold.Chest.Z, _hold.Head.Z), -1f, 1f));
}
