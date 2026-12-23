using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

namespace DiabloDefenceRemastered.Core.Art;

/// <summary>
/// 이셀라가 화살을 놓는 자리(2026-12-23 사용자 "발사지점이 자세랑 안 맞는 것도 있음"). 판에서는 화살이 발 앞에서 나가 바닥 경로를 따라 날지만,
/// 그림은 활을 쥔 손에서 출발해 그 경로로 내려앉는다. 맞는 자리는 달라지지 않는다.
/// </summary>
public static class IsellaBow
{
    // 발에서 잰 활 쥔 손(px, 배율 1). 정면부터 등까지, 나머지 세 방향은 원화가 반전이라 좌우를 뒤집는다.
    private static readonly Vector2[]
        Standing = [new(-28, -42), new(-34, -42), new(-35, -43), new(-31, -50), new(-18, -44)],   // 연사와 부채: attack 12~13장
        Kneeling = [new(-30, -30), new(-32, -29), new(-32, -29), new(-29, -31), new(-28, -31)],   // 저격: isella_bow 3번 자세
        Leaping = [new(-16, -38), new(-24, -40), new(-28, -42), new(-26, -44), new(-22, -43)];    // 뒤로 뛰며 쏘기: boss_moves 10줄

    /// <summary>뒤로 뛴 높이(px). <paramref name="t"/> = 뛰기 시작한 뒤의 시간(초).</summary>
    public static float Jump(float t) => 30f * MathF.Sin(MathF.PI * Math.Clamp(t / RetreatShot.Duration, 0f, 1f));

    /// <summary>발에서 잰 활 쥔 손. <paramref name="lance"/> = 무릎 꿇고 쏘는 관통 화살.</summary>
    public static Vector2 Hand(Enemy e, Vector2 facing, bool lance)
    {
        ref readonly var a = ref e.Action;
        bool leap = !lance && a.Active && (a.Stage == RetreatShot.EscapeStage || a.Stage == 1 && BossWarningArt.Current(e) is { Actions: [RetreatShot] });
        var at = At(lance ? Kneeling : leap ? Leaping : Standing, facing) * e.Def.Scale;
        if (leap) at.Y -= Jump(a.T);
        return at;
    }

    private static Vector2 At(Vector2[] poses, Vector2 facing)
    {
        int dir = FacingMath.ToColumn(facing, 8);
        var at = poses[dir > 4 ? 8 - dir : dir];
        return dir > 4 ? new(-at.X, at.Y) : at;
    }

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
