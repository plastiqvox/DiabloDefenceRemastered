namespace DiabloDefenceRemastered.Core.Sim.Enemies;

/// <summary>
/// 알의 일정(틱). 소환한 몸에서 뿜어 나와(<see cref="LaunchTick"/>) 바닥에 떨어지고(<see cref="LandTick"/>), 앉아 있다가 막을 찢는다(<see cref="HatchTick"/>).
/// 다 나오면 <see cref="Enemy.WakeTick"/> 에 움직이고 이 값은 지워진다. 떨어진 뒤로는 맞힐 수 있어 깨기 전에 터뜨릴 수 있다.
/// </summary>
/// <param name="From">뿜어 나온 자리(월드 px).</param>
/// <param name="Height">토해 낸 알이 나온 입의 높이. 0 이면 몸통에서 튀어 나왔다.</param>
public readonly record struct EggClock(Vector2 From, int LaunchTick, int LandTick, int HatchTick, float Height = 0f)
{
    /// <summary>얼거나 기절한 동안에는 부화도 멈춘다.</summary>
    public EggClock Delayed() => this with { LandTick = LandTick + 1, HatchTick = HatchTick + 1 };
}
