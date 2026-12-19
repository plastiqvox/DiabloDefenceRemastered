using DiabloDefenceRemastered.Core.Nav;

namespace DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

public sealed record DevourParams
{
    public float Radius { get; init; }
    public float Cooldown { get; init; }
    public float Heal { get; init; }
    public EffectRef? Effect { get; init; }
}

// 준비 중 좀비를 먼저 처치하거나 둘 사이를 벌리면 회복을 막을 수 있다.
public sealed class Devour(DevourParams p) : IAbilityPart
{
    public const float GrabTime = .8f, SwallowTime = .38f;

    private bool Edible(in EnemyCtx ctx, Enemy e) =>
        e.IsTargetable && e.Def.Id == "zombie" && e.Summoner == ctx.Self.Id &&
        Vector2.DistanceSquared(e.Pos, ctx.Self.Pos) <= p.Radius * p.Radius &&
        ctx.World.Nav.ProjectileLineClear(ctx.Self.Pos, e.Pos);

    public bool TryBegin(in EnemyCtx ctx, ref PartSlot slot, ref ActionState action)
    {
        if (ctx.Self.PhaseIdx == 0 || slot.Cooldown > 0f || ctx.Self.Hp >= ctx.Self.MaxHp) return false;
        Enemy? prey = null;
        foreach (var e in ctx.World.Enemies.Items)
            if (Edible(ctx, e) && (prey is null || Vector2.DistanceSquared(ctx.Self.Pos, e.Pos) < Vector2.DistanceSquared(ctx.Self.Pos, prey.Pos)))
                prey = e;
        if (prey is null) return false;
        action.Target = prey.Id;
        action.Dir = MathX.NormalizeOr(prey.Pos - ctx.Self.Pos, ctx.Self.Facing);
        slot.Cooldown = ctx.Cooldown(p.Cooldown);
        ctx.PlayClip(ClipKind.Special);
        EnemyFx.Effect(ctx.World, p.Effect, prey.Pos, prey.Radius);
        return true;
    }

    public ActionStatus Tick(in EnemyCtx ctx, ref PartSlot slot, ref ActionState action)
    {
        action.T += ctx.Dt;
        if (action.Hit) return action.T < GrabTime + SwallowTime ? ActionStatus.Running : ActionStatus.Done;
        if (!ctx.World.Enemies.TryGet(action.Target, out var prey) || !Edible(ctx, prey)) return ActionStatus.Done;
        action.Dir = MathX.NormalizeOr(prey.Pos - ctx.Self.Pos, action.Dir);
        if (!ctx.Self.Anim.Done) ctx.AdvanceClip();
        if (action.T < GrabTime) return ActionStatus.Running;
        // 처치 확정 뒤에만 손에 잡힌 좀비를 그린다. 삼키는 동안에는 다음 공격을 시작하지 않는다.
        action.Hit = true;
        prey.Dead = true;
        prey.KillCause = KillCause.Collapse;
        var self = ctx.Self;
        self.Hp = MathF.Min(self.MaxHp, self.Hp + p.Heal);
        EnemyFx.Effect(ctx.World, p.Effect, self.Pos, self.Radius);
        return ActionStatus.Running;
    }
}

public sealed record RetreatShotParams
{
    public required DefRef<ProjectileDef> Projectile { get; init; }
    public float Damage { get; init; }
}

public sealed class RetreatShot(RetreatShotParams p) : IEnemyAction, IDamageInfo
{
    public const float Duration = .42f;
    public const byte EscapeStage = 3;
    private const float Speed = 320f;
    public float? BaseDamage => p.Damage;
    public float? AreaRadius => null;
    public bool MultiTick => true;
    public bool OwnsState => true;

    public void Begin(in EnemyCtx ctx, ref ActionState action)
    {
        action.Point = EscapeDirection(ctx, -ctx.DirToHero);
        action.T = 0f;
    }

    internal static ActionStatus MakeSpace(in EnemyCtx ctx, ref ActionState action)
    {
        // 후퇴 시간을 다 쓰면 남은 탄막을 취소하고 한 번만 회피 사격한다.
        if (action.Count * ctx.Dt >= Duration) return ActionStatus.Done;
        var self = ctx.Self;
        action.Count++;
        if (action.Point == Vector2.Zero)
            action.Point = EscapeDirection(ctx, MathX.NormalizeOr(self.Pos - ctx.World.Hero.Pos, -action.Dir));
        if (action.Point == Vector2.Zero) return ActionStatus.Done;
        self.Intent = MoveIntent.Straight(action.Point, Speed / MathF.Max(1f, self.MoveSpeed));
        return ActionStatus.Running;
    }

    internal static ActionStatus BreakAway(in EnemyCtx ctx, ref ActionState action)
    {
        if (!ctx.SeenClearly) return ActionStatus.Done;
        action.Point = EscapeDirection(ctx, -ctx.DirToHero, diagonal: true);
        if (action.Point == Vector2.Zero) return ActionStatus.Done;
        action.Stage = EscapeStage;
        action.T = 0f;
        action.Hit = false;
        action.Dir = ctx.DirToHero;
        ctx.PlayClip(ClipKind.Attack, Duration);
        return ActionStatus.Running;
    }

    private static Vector2 EscapeDirection(in EnemyCtx ctx, Vector2 away, bool diagonal = false)
    {
        // 등 뒤가 막혀 있으면 대각선, 그다음 옆쪽의 열린 길을 고른다. 이동 자체는 일반 벽 충돌을 따른다.
        var from = ctx.Self.Pos;
        var chosen = Vector2.Zero;
        var angle = MathF.Atan2(away.Y, away.X);
        var best = 0f;
        ReadOnlySpan<int> turns = [0, 1, -1, 2, -2];
        foreach (var turn in turns)
        {
            var dir = MathX.FromAngle(angle + turn * MathF.PI / 4f);
            var end = PlacementResolver.Throw(ctx.World.Nav, from, dir, Speed * Duration, ctx.Self.Radius);
            float penalty = Math.Abs(Math.Abs(turn) - (diagonal ? 1 : 0));
            var score = Vector2.Distance(from, end) * (1f - .14f * penalty);
            if (score <= best) continue;
            best = score;
            chosen = dir;
        }
        return chosen;
    }

    public ActionStatus Tick(in EnemyCtx ctx, ref ActionState action) =>
        FireWhileMoving(ctx, ref action, p.Projectile.Def, p.Damage);

    internal static ActionStatus FireWhileMoving(in EnemyCtx ctx, ref ActionState action, ProjectileDef projectile, float? damage)
    {
        action.T += ctx.Dt;
        if (action.T >= Duration) return ActionStatus.Done;
        var self = ctx.Self;
        self.Intent = MoveIntent.Straight(action.Point, Speed / MathF.Max(1f, self.MoveSpeed));
        if (!action.Hit && ctx.SeenClearly)
        {
            action.Dir = ctx.DirToHero;
            if (action.T >= .22f && ctx.World.Nav.ProjectileLineClear(self.Pos, ctx.HeroPos))
                action.Hit = EnemyShots.FireClear(ctx, projectile, self.Pos, action.Dir, ctx.FinalDamage(damage), true, cue: true);
        }
        return ActionStatus.Running;
    }
}
