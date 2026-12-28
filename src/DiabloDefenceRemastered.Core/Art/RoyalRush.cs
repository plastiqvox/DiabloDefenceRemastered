using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

namespace DiabloDefenceRemastered.Core.Art;

/// <summary>
/// 아르켄의 돌진에서 몸과 바닥이 방향을 알리는 규칙(그리기 전용). 달리는 길은 <see cref="DashBody"/> 가 정하고 여기서는 읽기만 한다.
/// 더 꺾을 수 있는 동안에는 몸이 목표 쪽으로 먼저 돌아서고 길은 끝까지 달아오르지 않는다. 직진만 남으면 몸은 달리는 쪽에 멈추고 길이 확 타오른다.
/// </summary>
public static class RoyalRush
{
    /// <summary>아직 꺾을 수 있는 길이 달아오르는 정도.</summary>
    public const float Undecided = .8f;

    /// <summary>돌진을 준비하거나 달리는 왕이면 참.</summary>
    /// <param name="heading">남은 선회각 안에서 목표에 가장 가까운 쪽. 더 꺾지 않으면 달리는 쪽이다.</param>
    /// <param name="turning">아직 꺾을 수 있음.</param>
    public static bool TryHeading(World world, Enemy e, PatternAbility? pattern, out Vector2 heading, out bool turning)
    {
        ref readonly var a = ref e.Action;
        heading = a.Dir;
        turning = false;
        if (!a.Active || e.Def.Id != "skeleton_king" || pattern?.Actions is not [.., Dash { Params: var dash }]) return false;
        bool running = a.Stage > 0 && a.Sub == 1;
        if (!running && a.Stage > 0 && a.Sub != 0) return false;
        var ctx = new EnemyCtx(world, e);
        float left = running ? a.DashTurnLeft : dash.EndSlam is null ? dash.TurnDegrees : 0f;
        turning = running ? DashBody.Turning(ctx, a, dash.Speed) : left > 0f;
        if (!turning) return true;
        var to = ctx.HeroPos - e.Pos;
        float limit = left * MathX.DegToRad;
        float turn = Math.Clamp(MathF.Atan2(a.Dir.X * to.Y - a.Dir.Y * to.X, Vector2.Dot(a.Dir, to)), -limit, limit);
        heading = MathX.FromAngle(MathF.Atan2(a.Dir.Y, a.Dir.X) + turn);
        return true;
    }
}
