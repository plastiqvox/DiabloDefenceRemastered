namespace DiabloDefenceRemastered.Core.Art;

/// <summary>
/// 체력·마나 구슬 속 액체의 출렁임(2026-12-22). 수위가 줄면 수면이 한쪽으로 기울었다가 감쇠 진동으로 가라앉고 잔물결이 남는다.
/// 그리기 전용 상태라 판의 결과에 쓰지 않는다. 화면 주사율과 무관하게 판 틱으로만 진행해 일시 정지하면 함께 멈춘다.
/// </summary>
public sealed class OrbSlosh
{
    /// <summary>기울기 상한(구슬 반지름 1에 대한 수면 높이 차)과 잔물결 상한.</summary>
    public const float MaxTilt = 0.34f, MaxChop = 0.075f;
    /// <summary>한 틱에 이보다 적게 줄면(채널 주문의 마나 소모 등) 흔들지 않는다.</summary>
    public const float MinDrop = 0.004f;
    private const float Stiffness = 118f, Damping = 3.1f, ChopDecay = 1.9f;
    private const int MaxStep = 30;

    private int _tick = int.MinValue;
    private float _ratio, _speed;
    private int _side = 1;

    /// <summary>수면 기울기. 양수면 오른쪽이 내려간다.</summary>
    public float Tilt { get; private set; }
    /// <summary>잔물결 세기(0 = 잔잔함).</summary>
    public float Chop { get; private set; }

    public void Reset() => (_tick, _ratio, _speed, _side, Tilt, Chop) = (int.MinValue, 0f, 0f, 1, 0f, 0f);

    public void Update(int tick, float ratio)
    {
        ratio = float.IsFinite(ratio) ? Math.Clamp(ratio, 0f, 1f) : 0f;
        // 처음이거나 새 판이면 지금 수위에서 잔잔하게 시작한다.
        if (_tick == int.MinValue || tick < _tick)
        {
            Reset();
            (_tick, _ratio) = (tick, ratio);
            return;
        }
        if (tick == _tick) return;

        var drop = _ratio - ratio;
        if (drop > MinDrop)
        {
            // 잇단 피격이 같은 쪽으로 쌓여 수면이 벽에 붙지 않게 번갈아 민다.
            _speed += _side * Math.Min(4.2f, 0.7f + drop * 16f);
            _side = -_side;
            Chop = Math.Min(MaxChop, Chop + 0.014f + drop * 0.28f);
        }
        const float dt = 1f / World.TicksPerSecond;
        for (var i = Math.Min(MaxStep, tick - _tick); i > 0; i--)
        {
            _speed += (-Stiffness * Tilt - Damping * _speed) * dt;
            Tilt = Math.Clamp(Tilt + _speed * dt, -MaxTilt, MaxTilt);
            Chop *= 1f - ChopDecay * dt;
        }
        if (tick - _tick > MaxStep) (Tilt, _speed, Chop) = (0f, 0f, 0f);
        (_tick, _ratio) = (tick, ratio);
    }
}
