namespace DiabloDefenceRemastered.Core.Art;

/// <summary>
/// 구울의 허리에서 늘어진 자락 아홉(2027-01-01). 자락마다 매단 점, 가운데, 끝의 세 점을 틱마다 풀어 이어서 움직인다. 몸은 장마다 끊어 보인다.
/// 여럿이 한꺼번에 나오므로 천 대신 뼈 둘로 굽히고, 부딪히는 몸도 대롱 여섯으로 줄였다. 푸는 법은 <c>art-previews/…/ghoul-3d-0101/model/rig.py</c> 의 Rags 와 같다. 보이는 것만 바꾸고 판정에는 쓰지 않는다.
/// </summary>
/// <remarks>자리는 몸 좌표(자기 오른쪽, 앞, 위)다. 가운데와 끝은 매단 점에서 잰 차이로 들고 있어, 장이 바뀌어도 자락이 허리에서 떨어져 보이지 않는다.</remarks>
public sealed class GhoulRags
{
    private const float Dt = World.Dt, Gravity = 520f, Drag = 7f, Wind = 1.5f, Left = .6f;
    // 매단 자리가 옮겨 간 만큼을 따라가는 몫. 안 따라가면 네 발로 뛸 때 골반이 내려가는 순간마다 자락이 위로 솟는다. 몸이 돌 때 제자리에 남는 몫과, 순간이동으로 치는 거리.
    private const float Carry = .82f, Behind = .6f, Warp = 26f;
    private const int Rounds = 4;
    private const float Floor = .4f;
    // 자락의 한 점이 바로 위의 점보다 이만큼(마디 길이의 몫) 넘게는 높아지지 않는다.
    private const float Rise = .1f;
    // 매단 점에서 볼 때 한 틱에 옮겨 갈 수 있는 거리. 자세가 장마다 뚝 바뀌므로 안 막으면 바닥에 끌리던 끝이 한 틱에 반대쪽으로 튄다.
    private const float Hurry = 5f;

    // 부딪히는 몸: 뼈와 그 틀의 자리 둘, 두 끝의 굵기
    private static readonly (int From, Vector3 A, int To, Vector3 B, float Ra, float Rb)[] Body =
    [
        (GhoulBody.Hip, new(-2.9f, -1.1f, -1.4f), GhoulBody.Hip, new(2.9f, -1.1f, -1.4f), 5.3f, 5.3f),
        (GhoulBody.Waist, default, GhoulBody.Chest, new(0f, 0f, 5f), 4.4f, 5.8f),
        (GhoulBody.ThighR, default, GhoulBody.ThighR + 1, default, 4.3f, 2.9f), (GhoulBody.ThighR + 1, default, GhoulBody.ThighR + 2, default, 2.6f, 1.8f),
        (GhoulBody.ThighL, default, GhoulBody.ThighL + 1, default, 4.3f, 2.9f), (GhoulBody.ThighL + 1, default, GhoulBody.ThighL + 2, default, 2.6f, 1.8f),
    ];

    private readonly IsellaRig _rig;
    private readonly Vector3[] _mid = new Vector3[GhoulBody.Rags], _end = new Vector3[GhoulBody.Rags];           // 지금 자리(매단 점에서 잼)
    private readonly Vector3[] _midWas = new Vector3[GhoulBody.Rags], _endWas = new Vector3[GhoulBody.Rags];     // 한 틱 앞의 자리
    private readonly Vector3[] _pin = new Vector3[GhoulBody.Rags];
    private Vector3 _foot, _move;
    private int _column;

    public GhoulRags(IsellaRig rig) => _rig = rig;

    /// <summary>보이는 장과 방향. 아직 한 틱도 풀지 않았으면 장이 -1 이다.</summary>
    public int Frame { get; private set; } = -1;
    public int Column => _column;

    /// <summary>자락 하나의 자료: 골반의 틀에서 매단 자리와 첫 뼈, 굵기, 한 마디의 길이. 다음 것은 바깥쪽이다(bind.py 의 marks).</summary>
    private ref readonly IsellaRig.Mark Hung(int i) => ref _rig.Marks[i * 2];
    private Vector3 Out(int i) => _rig.Marks[i * 2 + 1].At;

    /// <summary>가만히 서서 늘어뜨린 것. 새로 나타난 몸은 이것을 옮겨 받는다.</summary>
    public static GhoulRags Settled(IsellaRig rig)
    {
        var made = new GhoulRags(rig);
        for (int i = 0; i < 150; i++) made.Step(GhoulBody.Idle.Start, 0, default, 0f);
        return made;
    }

    public void Take(GhoulRags from)
    {
        from._mid.CopyTo(_mid, 0);
        from._end.CopyTo(_end, 0);
        from._mid.CopyTo(_midWas, 0);
        from._end.CopyTo(_endWas, 0);
    }

    /// <summary>한 틱을 푼다.</summary>
    /// <param name="foot">발밑의 자리(월드 px)를 그림 배율로 나눈 것.</param>
    /// <param name="height">바닥에서 뜬 높이(같은 단위).</param>
    public void Step(int frame, int column, Vector2 foot, float height)
    {
        bool first = Frame < 0;
        var pose = _rig.Frame(frame);
        ref readonly var hip = ref pose[GhoulBody.Hip];
        var at = new Vector3(-foot.X, foot.Y * 2f, height);
        var slid = first ? default : at - _foot;
        if (slid.Length() > Warp) slid = default;
        // 몸이 돌면 자락은 조금 늦게 따라 돈다.
        int turned = first ? 0 : (column - _column + 12) % 8 - 4;
        var (swing, face) = (KnightBone.Yaw(turned * (MathF.PI / 4f) * Behind), KnightBone.Yaw(column * (MathF.PI / 4f)));
        var move = face.Turn(slid);
        var was = KnightBone.Yaw(turned * (MathF.PI / 4f)).Turn(_move);
        (_foot, _move, _column, Frame) = (at, move, column, frame);

        Span<(Vector3 A, Vector3 B, float Ra, float Rb)> body = stackalloc (Vector3, Vector3, float, float)[6];
        for (int k = 0; k < body.Length; k++)
        {
            ref readonly var b = ref Body[k];
            body[k] = (pose[b.From].At(b.A), pose[b.To].At(b.B), b.Ra, b.Rb);
        }
        float keep = MathF.Exp(-Drag * Dt);
        var push = (move - was) * -Left - move * (Wind * Dt) - new Vector3(0f, 0f, Gravity * Dt * Dt);
        var up = hip.Z;
        for (int i = 0; i < GhoulBody.Rags; i++)
        {
            ref readonly var mark = ref Hung(i);
            float length = mark.Much, r = mark.B;
            var (pin, side) = (hip.At(mark.At), hip.Turn(new Vector3(Out(i).X, Out(i).Y, 0f)));
            if (first)
            {
                if (_mid[i] == default)
                {
                    var away = hip.Turn(new Vector3(Out(i).X, Out(i).Y, -.5f));
                    (_mid[i], _end[i]) = (away * (.2f * length) - Vector3.UnitZ * length, away * (.3f * length) - Vector3.UnitZ * (2f * length));
                    (_midWas[i], _endWas[i]) = (_mid[i], _end[i]);
                }
                _pin[i] = pin;
            }
            // 매단 점에서 잰 차이라, 매단 점이 옮겨 간 만큼을 다 따라가는 셈이다. 덜 따라가는 몫만 되돌린다.
            var lag = (pin - _pin[i]) * (Carry - 1f);
            _pin[i] = pin;
            var (mid, end) = (swing.Turn(_mid[i]), swing.Turn(_end[i]));
            var (midV, endV) = ((mid - swing.Turn(_midWas[i])) * keep, (end - swing.Turn(_endWas[i])) * keep);
            var (midAt, endAt) = (mid, end);
            (mid, end) = (mid + lag, end + lag);
            (_midWas[i], _endWas[i]) = (mid, end);
            var (m, t) = (pin + mid + midV + push, pin + end + endV + push);
            for (int round = 0; round < Rounds; round++)
            {
                m = pin + Reach(m - pin, length);
                t = m + Reach(t - m, length);
                foreach (ref readonly var limb in body)
                {
                    m = Clear(m, limb, r);
                    t = Clear(t, limb, r);
                }
                // 허리띠 위로는 접히지 않는다. 안 막으면 뛸 때 허벅지에 밀려 몸통을 따라 뻗는다.
                m -= up * MathF.Max(Vector3.Dot(m - pin, up) - .05f * length, 0f);
                t -= up * MathF.Max(Vector3.Dot(t - m, up) - .25f * length, 0f);
                // 매단 자리에서 골반 속으로 파고들거나 위로 솟지 않는다. 안 막으면 등을 눕히고 뛸 때 뒤 자락이 골반에 밀려 꼬리처럼 선다.
                m += side * MathF.Max(-Vector3.Dot(m - pin, side), 0f);
                m.Z = MathF.Min(m.Z, pin.Z + Rise * length);
                t.Z = MathF.Min(t.Z, m.Z + Rise * length);
            }
            (m.Z, t.Z) = (MathF.Max(m.Z, Floor), MathF.Max(t.Z, Floor));
            (_mid[i], _end[i]) = (Near(midAt, m - pin), Near(endAt, t - pin));
        }
    }

    private static Vector3 Reach(Vector3 d, float length) => d * (length / MathF.Max(d.Length(), 1e-6f));

    private static Vector3 Near(Vector3 from, Vector3 to)
    {
        float far = Vector3.Distance(from, to);
        return far <= Hurry ? to : Vector3.Lerp(from, to, Hurry / far);
    }

    private static Vector3 Clear(Vector3 x, in (Vector3 A, Vector3 B, float Ra, float Rb) limb, float r)
    {
        var d = limb.B - limb.A;
        float u = Math.Clamp(Vector3.Dot(x - limb.A, d) / d.LengthSquared(), 0f, 1f);
        var off = x - limb.A - d * u;
        float far = off.Length(), need = limb.Ra + (limb.Rb - limb.Ra) * u + r;
        return far >= need ? x : x + off * ((need - far) / MathF.Max(far, 1e-6f));
    }

    /// <summary>지금 보일 뼈의 틀(몸 좌표). 몸은 그 장 그대로이고 자락은 두 틱 사이를 잇는다.</summary>
    public void Pose(float mix, Span<KnightBone> to)
    {
        _rig.Frame(Frame).CopyTo(to);
        var hip = to[GhoulBody.Hip];
        for (int i = 0; i < GhoulBody.Rags; i++)
        {
            ref readonly var mark = ref Hung(i);
            var away = hip.Turn(Out(i));
            var (pin, mid, end) = (hip.At(mark.At), Vector3.Lerp(_midWas[i], _mid[i], mix), Vector3.Lerp(_endWas[i], _end[i], mix));
            to[(int)mark.A] = Strip(pin, -mid, away);
            to[(int)mark.A + 1] = Strip(pin + mid, mid - end, away);
        }
    }

    // 자락 한 마디의 틀: 위쪽 축과 바깥쪽 축
    private static KnightBone Strip(Vector3 at, Vector3 up, Vector3 away)
    {
        var z = Vector3.Normalize(up);
        var y = away - z * Vector3.Dot(away, z);
        y = y.LengthSquared() < 1e-6f ? Vector3.Normalize(Vector3.Cross(z, Vector3.UnitX)) : Vector3.Normalize(y);
        return new(Vector3.Cross(y, z), y, z, at);
    }
}
