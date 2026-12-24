namespace DiabloDefenceRemastered.Core.Sim.Enemies;

/// <summary>
/// 갈라진 바닥 틈에서 기어 나오는 일정. <see cref="StartTick"/> 전에는 땅속이라 보이지도 맞지도 않고, 그때부터 <see cref="Enemy.WakeTick"/> 까지 몸을 끌어 올린다.
/// 머리가 나온 뒤로는 맞힐 수 있다. 다 나오면 이 값은 지워진다.
/// </summary>
/// <param name="Dir">기어 나오는 쪽(바닥 단위 벡터).</param>
public readonly record struct CrawlClock(Vector2 Dir, int StartTick)
{
    /// <summary>틈의 가운데에서 다 나온 몸의 가운데까지(바닥 px).</summary>
    public const float Reach = 28f;

    /// <summary>얼거나 기절한 동안에는 걸친 채로 멈춘다.</summary>
    public CrawlClock Delayed() => this with { StartTick = StartTick + 1 };
}
