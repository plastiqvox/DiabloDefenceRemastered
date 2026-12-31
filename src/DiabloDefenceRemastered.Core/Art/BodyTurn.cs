namespace DiabloDefenceRemastered.Core.Art;

/// <summary>한 장에 보이는 몸의 방향과 두 발. 각도는 모두 45도가 1 이다.</summary>
/// <param name="At">방향의 자리(0~8).</param>
/// <param name="Trail">머리와 어깨가 앞서 돈 만큼.</param>
/// <param name="Left">왼발이 몸의 방향에서 벗어난 각도.</param>
/// <param name="LeftUp">왼발이 들린 만큼(0..1).</param>
public readonly record struct BodyStance(float At, float Trail = 0f, float Left = 0f, float Right = 0f, float LeftUp = 0f, float RightUp = 0f)
{
    private const float Hip = 30f, Ankle = 5f, Knee = 24f, Step = 4.5f;   // 다리가 비틀리는 높이와 발을 드는 높이(몸의 단위)

    /// <summary>비틀리지 않고 두 발로 서 있다.</summary>
    public bool Square => Trail == 0f && Left == 0f && Right == 0f && LeftUp == 0f && RightUp == 0f;

    // 두 다리 사이의 살은 두 발의 가운데를 따른다.
    private static float Side(float x)
    {
        float u = Math.Clamp(x / 10f + .5f, 0f, 1f);
        return u * u * (3f - 2f * u);
    }

    /// <summary>몸의 틀(오른쪽, 앞, 위)의 자리 <paramref name="p"/> 가 <see cref="At"/> 보다 더 돈 각도.</summary>
    public float Twist(Vector3 p) => p.Z >= Hip
        ? Trail * Math.Clamp(p.Z / Hip - 1f, 0f, 1f)
        : float.Lerp(Left, Right, Side(p.X)) * Math.Clamp((Hip - p.Z) / (Hip - Ankle), 0f, 1f);

    /// <summary>그 자리가 드는 발을 따라 올라간 높이.</summary>
    public float Rise(Vector3 p) => p.Z >= Knee ? 0f
        : float.Lerp(LeftUp, RightUp, Side(p.X)) * Step * Math.Clamp((Knee - p.Z) / (Knee - Ankle), 0f, 1f);
}

/// <summary>
/// 그림이 지금 보이는 방향(2026-12-31). 서 있을 때는 여덟 방향 가운데 하나이고, 방향이 바뀌면 사이 각도를 1/15초에 한 장씩 거쳐 돈다. 반 바퀴도 0.27초 안에 끝난다.
/// 발은 몸을 따라 미끄러지지 않고 한 장에 한 발씩 떼어 옮긴다. 디딘 발은 그 자리에 있고, 몸이 다 돈 다음 장에 나중 발이 따라붙는다.
/// 겨눈 방향은 이미 다 돌아 있으므로 판정에는 쓰지 않는다. 공격은 겨누기를 멈추고 0.2초가 지나야 맞으므로 치는 순간에는 둘이 같다.
/// </summary>
public struct BodyTurn
{
    public const int Hold = 4;                // 한 장이 머무는 틱
    private const int Most = 4;               // 사이 각도의 수(반 바퀴)
    private const float Lead = .30f;          // 가장 빨리 도는 때 머리가 발보다 앞선 각도(45도의 몫)
    private const float Near = .3f;           // 남은 각도가 이보다 작으면 한 번에 마저 딛는다

    // 돌기 시작한 방향에서 잰 각도. 들린 발은 From 과 To 의 한가운데에 있다.
    private struct Foot
    {
        public float From, To;
        public bool Up;
        public readonly float At => Up ? (From + To) * .5f : From;
        public void Land() => (From, Up) = (Up ? To : From, false);
        public void Stand(float at) => (From, To, Up) = (at, at, false);
    }

    private bool _known, _leftFirst, _done;
    private int _to, _age;
    private float _from, _sweep;
    private Foot _left, _right;

    /// <summary>방향의 자리(0~8, 45도가 1).</summary>
    public readonly float At => Stance.At;
    /// <summary>지금 보이는 몸과 두 발.</summary>
    public BodyStance Stance { get; private set; }

    /// <summary>한 틱 따라 돈다.</summary>
    /// <param name="snap">숨었다 나타난 몸은 돌지 않고 바로 그쪽을 본다.</param>
    /// <param name="striding">걷거나 달리는 중이다. 발은 그 걸음이 옮기므로 따로 떼지 않는다.</param>
    public void Follow(Vector2 facing, bool snap, bool striding = false)
    {
        int to = FacingMath.ToColumn(facing, FleshMesh.Directions);
        if (snap || !_known)
        {
            this = new BodyTurn { _known = true, _done = true, _to = to, _from = to, Stance = new(to) };
            return;
        }
        if (to != _to)
        {
            // 뒤로 돌 때는 실제로 겨눈 쪽에 가까운 길을 고른다.
            float exact = FacingMath.AngleDegrees(new Vector2(facing.X, facing.Y * FacingMath.IsoYScale)) / 45f;
            float sweep = MathF.IEEERemainder(to - At, FleshMesh.Directions);
            if (MathF.Abs(sweep) > FleshMesh.Directions / 2f - .3f) sweep = MathF.CopySign(sweep, MathF.IEEERemainder(exact - At, FleshMesh.Directions));
            // 발은 지금 있는 데서 이어 딛는다. 들려 있던 발은 내려놓고 다른 발부터, 아니면 도는 쪽 발부터 뗀다.
            _leftFirst = _left.Up == _right.Up ? sweep < 0f : _right.Up;
            _left.Stand(Stance.Left);
            _right.Stand(Stance.Right);
            (_to, _from, _sweep, _age, _done) = (to, At, sweep, 0, false);
        }
        else _age++;
        if (_done || _age % Hold != 0) return;

        float whole = _sweep;
        int between = Math.Min(Most, (int)(MathF.Abs(whole) + .25f)), k = _age / Hold + 1;
        float body = Body(k), trail = k > between ? 0f : Bow((float)k / (between + 1)) * Math.Clamp(whole / 2f, -1f, 1f) * Lead;
        if (striding)
        {
            _left.Stand(body - trail);
            _right.Stand(body - trail);
        }
        else
        {
            _left.Land();
            _right.Land();
            ref var moved = ref _left;
            if (k % 2 == 1 != _leftFirst) moved = ref _right;
            // 다시 뗄 때까지 몸이 돌 만큼 앞서 딛는다.
            float goal = (Body(k + 1) + Body(k + 2)) * .5f;
            if (MathF.Abs(whole - goal) < Near) goal = whole;
            if (MathF.Abs(goal - moved.From) > .02f) (moved.To, moved.Up) = (goal, true);
        }
        _done = k > between && _left is { Up: false } && _right is { Up: false } && _left.From == whole && _right.From == whole;
        Stance = _done ? new(_to) : new(k > between ? _to : Wrap(_from + body), trail, _left.At - body, _right.At - body, _left.Up ? 1f : 0f, _right.Up ? 1f : 0f);

        float Body(int k)
        {
            float u = MathF.Min(1f, k / (between + 1f));
            return whole * u * u * (3f - 2f * u);
        }
        static float Bow(float u) => 4f * u * (1f - u);
    }

    public static float Wrap(float at) => at - MathF.Floor(at / FleshMesh.Directions) * FleshMesh.Directions;
}
