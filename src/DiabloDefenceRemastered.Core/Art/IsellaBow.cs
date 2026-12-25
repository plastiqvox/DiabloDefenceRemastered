namespace DiabloDefenceRemastered.Core.Art;

/// <summary>
/// 이셀라가 화살을 놓는 자리(2026-12-23 사용자 "발사지점이 자세랑 안 맞는 것도 있음"). 판에서는 화살이 발 앞에서 나가 바닥 경로를 따라 날지만,
/// 그림은 활을 쥔 손(<see cref="IsellaBody.Spot.Grip"/>)에서 출발해 그 경로로 내려앉는다. 맞는 자리는 달라지지 않는다.
/// </summary>
public static class IsellaBow
{
    /// <summary>
    /// 활에서 벗어난 만큼(<paramref name="offset"/>)이 <paramref name="travel"/> px 날아간 뒤 얼마나 남았는지와, 그때 화살이 향하는 쪽.
    /// 주인공에게 닿을 즈음 거의 경로에 내려앉도록 <paramref name="reach"/>에 걸쳐 완만하게 줄인다. 짧게 줄이면 탄도가 휘어 보인다.
    /// </summary>
    public static Vector2 Settle(Vector2 offset, Vector2 dir, float travel, float reach, out Vector2 heading)
    {
        float left = 1f - Math.Clamp(travel / reach, 0f, 1f), root = MathF.Sqrt(left);
        heading = Vector2.Normalize(dir - offset * (1.5f * root / reach));
        return offset * (left * root);
    }

    /// <summary>쏜 자리에서 주인공까지의 거리로 정한 내려앉는 거리(px).</summary>
    public static float Reach(float toHero) => Math.Clamp(1.6f * toHero, 150f, 640f);
}
