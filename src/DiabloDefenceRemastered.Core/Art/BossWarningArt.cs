using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

namespace DiabloDefenceRemastered.Core.Art;

public enum BossMarkKind : byte { None, Blast, Dash, Shot, Wall, Lance }
public readonly record struct BossMark(BossMarkKind Kind, Vector2 From, Vector2 To, float Size, float Progress, bool Poison = false);

/// <summary>폭발은 예약된 판정 자체를 쓰고, 나머지는 현재 준비 중인 공격만 표시한다. 시뮬레이션의 예고 수명과 난수는 건드리지 않는다.</summary>
public static class BossWarningArt
{
    public const string LanceId = "pj_ash_lance";

    public static PatternAbility? Current(Enemy e, bool includeRecovery = false)
    {
        ref readonly var a = ref e.Action;
        if (!e.IsAlive || e.Def.Rank == DefRank.Normal || !a.Active || (!includeRecovery && a.Stage > 1)) return null;
        return e.Kit.Part(e.PhaseIdx, a.PartIndex) switch
        {
            PatternAbility p => p,
            PatternSequence seq => seq.Current(e.Parts[a.PartIndex]),
            _ => null,
        };
    }

    public static Vector2 FanCenter(in EnemyCtx ctx, Barrage fan) =>
        MathX.FromAngle(fan.WaveAngle(ctx, ctx.Self.Action.Dir, 0));

    // 화면은 EndTick 뒤에 그린다. 방금 발사한 파도는 빼고 다음 발사까지의 진행률을 돌려준다.
    public static int NextWave(Barrage barrage, int tick, in ActionState action, out float progress)
    {
        int age = tick - 1 - action.BeginTick;
        int previous = 0;
        for (int k = 1; k < barrage.Params.Waves; k++)
        {
            int next = barrage.WaveOffset(k);
            if (next > age)
            {
                progress = Math.Clamp((age - previous) / (float)(next - previous), 0f, 1f);
                return k;
            }
            previous = next;
        }
        progress = 1f;
        return -1;
    }

    public static void Collect(World world, Enemy e, List<BossMark> marks)
    {
        ref readonly var a = ref e.Action;
        var pattern = Current(e);
        if (pattern?.Def.Telegraph is not { Time: > 0f } tel) return;
        var ctx = new EnemyCtx(world, e);
        if (a.SightGated && !ctx.SeenClearly) return;

        // 예고 진행률은 이벤트 프레임까지 센다. 조준이 끝난 공격은 고정된 방향을 보여 준다.
        var duration = MathF.Max(tel.Time, ctx.EventTime(pattern.Clip, pattern.Def.EventFrame ?? 0) / MathF.Max(0.001f, e.Anim.Rate));
        var progress = Math.Clamp(a.T / duration, 0f, 1f);
        for (var i = 0; i < pattern.Actions.Count; i++)
        {
            switch (pattern.Actions[i])
            {
                case Tendril t when a.Stage == 0:
                    Sweep(ctx, t, a.Dir, progress, marks);
                    break;
                case MeleeSlam { Params.Radius: { } radius } when a.Stage == 0:
                    marks.Add(new(BossMarkKind.Blast, e.Pos, e.Pos, radius + world.Hero.Radius, progress));
                    break;
                case Barrage b when a.Stage == 0 && b.Enabled(ctx):
                    Shots(ctx, b, progress, marks);
                    break;
                case Barrage spiral when a.Stage == 1 && pattern.Def.Id == "eclipse":
                    var wave = NextWave(spiral, world.Tick, a, out var charge);
                    if (wave > 0) Shots(ctx, spiral, charge, marks, wave);
                    break;
                case Dash { Params.FollowUp.Radius: { } r } slam when a is { Stage: 1, Sub: Dash.WindingUp }:
                    marks.Add(new(BossMarkKind.Blast, e.Pos, e.Pos, r + world.Hero.Radius,
                        Math.Clamp(a.T / slam.Params.FollowUpTime, 0f, 1f), Poison: e.Def.Id == "rotfeast"));
                    break;
                case Dash { Params: { TurnDegrees: > 0, EndSlam: null } } moving when a is { Stage: 1, Sub: 1, Hit: false }:
                    var ahead = moving.EndPoint(ctx, e.Pos, a.Dir, a.T);
                    if (Vector2.DistanceSquared(e.Pos, ahead) > e.Radius * e.Radius)
                        marks.Add(new(BossMarkKind.Dash, e.Pos, ahead, ctx.Contact + DashBody.Slack, 1f));
                    break;
                case Dash dash when a.Stage == 0 || (a.Sub == 0 && a.Count > 0 && dash.Params.ChainPause > 0f):
                    if (a.Stage == 1) progress = Math.Clamp(a.T / dash.Params.ChainPause, 0f, 1f);
                    var end = dash.EndPoint(ctx, e.Pos, a.Dir);
                    if (end != e.Pos) marks.Add(new(BossMarkKind.Dash, e.Pos, end, ctx.Contact + DashBody.Slack, progress));
                    break;
            }
        }
    }

    // 채워진 부채꼴 대신 외곽과 두 끝만 긋는다. 출발점부터 빛이 한 바퀴의 절반을 훑는다.
    private static void Sweep(in EnemyCtx ctx, Tendril lash, Vector2 forward, float progress, List<BossMark> marks)
    {
        const int steps = 36;
        var origin = ctx.Self.Pos;
        var previous = origin;
        Span<Vector2> path = stackalloc Vector2[Tendril.Segments + 1];
        for (int i = 0; i <= steps; i++)
        {
            float u = (float)i / steps;
            int count = lash.Path(ctx.World.Nav, origin, forward, u * Tendril.Sweep, path);
            var end = path[count - 1];
            if (count == path.Length)
                end += (end - origin) / lash.Reach * (lash.Radius + ctx.World.Hero.Radius);
            if (i == 0 || i == steps)
                marks.Add(new(BossMarkKind.Wall, origin, end, 3f, progress));
            if (i > 0 && Vector2.DistanceSquared(previous, end) < 48f * 48f)
            {
                float pulse = Math.Clamp(1f - MathF.Abs(progress - u) * 8f, 0f, 1f);
                marks.Add(new(BossMarkKind.Wall, previous, end, 4f + pulse * 4f, .35f + .35f * progress + .3f * pulse));
            }
            previous = end;
        }
    }

    private static void Shots(in EnemyCtx ctx, Barrage b, float progress, List<BossMark> marks, int wave = 0)
    {
        var p = b.Params;
        var angle = b.WaveAngle(ctx, wave > 0 || p.LockAim || p.CommitOnWarning || b.LockBeforeRelease ? ctx.Self.Action.Dir : ctx.DirToHero, wave);
        var nav = ctx.World.Nav;
        if (p.Shape == BarrageShape.Wall)
        {
            // 빈틈은 첫 발사 틱에 뽑는다. 미리 통로를 암시하지 않고 탄이 생길 선만 밝힌다.
            if (p.Wall is not { } wall) return;
            var dir = MathX.FromAngle(angle);
            var center = ctx.HeroPos - dir * wall.Distance;
            var side = new Vector2(-dir.Y, dir.X);
            var spacing = MathF.Max(1f, wall.Spacing);
            var half = MathF.Floor(wall.Width / spacing) * spacing * 0.5f;
            var left = Reach(nav, center, -side, half);
            var right = Reach(nav, center, side, half);
            if (left + right > 0f) marks.Add(new(BossMarkKind.Wall, center - side * left, center + side * right, 4f, progress));
            return;
        }

        var dist = p.CommitOnWarning ? Vector2.Distance(ctx.Self.Pos, ctx.Self.Action.Point) : ctx.DistToHero;
        var ring = p.Shape == BarrageShape.Ring;
        for (var i = 0; i < Math.Max(1, p.Count); i++)
        {
            var dir = b.ShotDirection(angle, i);
            var from = ctx.Self.Pos + dir * ctx.Self.Radius;
            if (!EnemyShots.CanSpawn(ctx.World, from)) continue;
            var range = b.ShotRange(dist, i);
            var length = range > 0f ? range : p.Projectile.Def.Range ?? 82f;
            if (!p.LockAim) length = MathF.Min(ring && wave == 0 ? 32f : 82f, length);
            if (p.Projectile.Def.BlockedByObstacles) length = Reach(nav, from, dir, length);
            if (length < 4f) continue;
            if (p.LockAim)
                marks.Add(new(p.Projectile.Id == LanceId ? BossMarkKind.Lance : BossMarkKind.Dash, from, from + dir * length,
                    p.Projectile.Def.Radius + (p.Projectile.Def.HeroHitRadius ?? ctx.World.Hero.Radius), progress));
            else
                marks.Add(new(BossMarkKind.Shot, from, from + dir * length, ring ? 2.8f : 3.6f, progress,
                    Poison: p.Projectile.Id == RotAcidMotion.GlobId));
        }
    }

    private static float Reach(INavWorld? nav, Vector2 from, Vector2 dir, float distance)
    {
        if (nav is null) return distance;
        var end = from + dir * distance;
        if (nav.IsInsideMap(end) && nav.ProjectileLineClear(from, end)) return distance;
        var lo = 0f;
        while (distance - lo > 1f)
        {
            var mid = (lo + distance) * 0.5f;
            end = from + dir * mid;
            if (nav.IsInsideMap(end) && nav.ProjectileLineClear(from, end)) lo = mid;
            else distance = mid;
        }
        return lo;
    }
}
