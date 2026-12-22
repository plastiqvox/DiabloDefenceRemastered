namespace DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

public sealed record CounterParams
{
    public required float Cooldown { get; init; }
}

public sealed class VeilStep(CounterParams p) : IAbilityPart
{
    public const float Vanish = .38f, Appear = .52f;

    private static bool Landing(in EnemyCtx ctx, out Vector2 point)
    {
        var w = ctx.World;
        var rear = -MathX.NormalizeOr(w.Hero.Facing, Vector2.UnitY);
        var angle = MathF.Atan2(rear.Y, rear.X);
        var radius = ctx.Self.Radius;
        // 등 뒤 60도 안에서 전열과 사격 각도가 가장 크게 벌어지는 빈자리를 찾는다.
        var front = PackTactics.Front(ctx);
        var best = float.NegativeInfinity;
        point = default;
        ReadOnlySpan<int> turns = [0, 1, -1, 2, -2];
        foreach (var turn in turns)
        {
            var pos = w.Hero.Pos + MathX.FromAngle(angle + turn * MathF.PI / 6) * 192f;
            if (!w.Nav.IsInsideMap(pos) || w.Nav.Clearance(pos) < radius ||
                !w.Nav.HasClearLine(w.Hero.Pos, pos, radius) ||
                !w.Nav.HasClearLine(ctx.Self.Pos, pos, radius)) continue;
            bool occupied = false;
            foreach (var other in w.Enemies.Items)
            {
                if (other == ctx.Self || !other.IsAlive) continue;
                var gap = other.Radius + radius + 8f;
                if (Vector2.DistanceSquared(other.Pos, pos) < gap * gap) { occupied = true; break; }
            }
            if (occupied || !w.Nav.ProjectileLineClear(pos, w.Hero.Pos)) continue;
            var score = -Vector2.Dot(front, pos - w.Hero.Pos);
            if (score <= best) continue;
            point = pos;
            best = score;
            if (front == default) break;
        }
        return best > float.NegativeInfinity;
    }

    public bool TryBegin(in EnemyCtx ctx, ref PartSlot slot, ref ActionState action)
    {
        if (slot.Cooldown > 0 || ctx.DistToHero > 72 || ctx.Decoy != null || !ctx.SeenClearly ||
            !Landing(ctx, out _)) return false;
        slot.Cooldown = ctx.Cooldown(p.Cooldown);
        action.Dir = ctx.DirToHero;
        ctx.Self.FadeOutTick = ctx.Tick;
        ctx.Self.FadeOutTicks = MathX.SecondsToTicks(Vanish, World.Dt);
        ctx.World.Presentation.Cue(new CueEvent(ctx.Tick, CueKind.VeilVanish, ctx.Self.Pos, ctx.Self.Def, ctx.Self.Id));
        ctx.Self.Anim.Play(ClipKind.Idle, loop: true);
        return true;
    }

    public ActionStatus Tick(in EnemyCtx ctx, ref PartSlot slot, ref ActionState action)
    {
        var e = ctx.Self;
        action.T += ctx.Dt;
        if (ctx.Tick < e.FadeOutTick + e.FadeOutTicks) return ActionStatus.Running;
        e.FadeOutTick = e.FadeOutTicks = 0;
        if (!Landing(ctx, out var point)) return ActionStatus.Done;
        e.Pos = e.PrevPos = point;
        e.Vel = Vector2.Zero;
        e.Life = LifeState.Emerging;
        e.HiddenUntilTick = ctx.Tick;
        e.WakeTick = ctx.Tick + MathX.SecondsToTicks(Appear, World.Dt);
        ctx.World.Presentation.Cue(new CueEvent(ctx.Tick, CueKind.VeilReturn, point, e.Def, e.Id));
        return ActionStatus.Done;
    }

    public void Interrupt(in EnemyCtx ctx, ref PartSlot slot, ref ActionState action, InterruptReason why)
        => ctx.Self.FadeOutTick = ctx.Self.FadeOutTicks = 0;
}

public sealed class Knife(CounterParams p) : IAbilityPart
{
    public const float Impact = .38f, End = .93f;
    public bool TryBegin(in EnemyCtx ctx, ref PartSlot slot, ref ActionState action)
    {
        if (slot.Cooldown > 0 || ctx.DistToHero > 54 || !ctx.SeenClearly ||
            !ctx.World.Nav.ProjectileLineClear(ctx.Self.Pos, ctx.HeroPos)) return false;
        slot.Cooldown = ctx.Cooldown(p.Cooldown);
        action.Dir = ctx.DirToHero;
        ctx.Self.Anim.Play(ClipKind.Idle, loop: true);
        ctx.World.Presentation.Cue(new CueEvent(ctx.Tick, CueKind.KnifeDraw, ctx.Self.Pos, ctx.Self.Def, ctx.Self.Id));
        return true;
    }

    public ActionStatus Tick(in EnemyCtx ctx, ref PartSlot slot, ref ActionState action)
    {
        action.T += ctx.Dt;
        if (!action.Hit && action.T >= Impact)
        {
            action.Hit = true;
            if (ctx.DistToHero <= 60 && Vector2.Dot(action.Dir, ctx.DirToHero) > .65f &&
                ctx.World.Nav.ProjectileLineClear(ctx.Self.Pos, ctx.HeroPos))
            {
                var damage = ctx.FinalDamage(7f);
                if (ctx.Decoy is { } golem) Weapons.SummonPattern.Hurt(ctx.World, golem, damage);
                else ctx.HitHero(damage, action.Dir, 12f);
            }
        }
        return action.T >= End ? ActionStatus.Done : ActionStatus.Running;
    }
}

public sealed class Rally(CounterParams p) : IAbilityPart
{
    public const float Signal = .75f;

    private static int Command(in EnemyCtx ctx, Vector2 target, bool issue)
    {
        // 호령이 끝난 시점에 길을 다시 확인하고, 멀쩡한 방패를 가진 해골을 먼저 보낸다.
        if (!issue) return Recruit(ctx, target, null, 2);
        var shields = Recruit(ctx, target, true, 4);
        return shields == 4 ? shields : shields + Recruit(ctx, target, false, 4 - shields, firstGroup: shields == 0);
    }

    private static int Recruit(in EnemyCtx ctx, Vector2 target, bool? shield, int limit, bool firstGroup = true)
    {
        int count = 0;
        foreach (var ally in ctx.World.Enemies.Items)
        {
            if (ally.Def.Id is not ("skeleton" or "skeleton_guard") || !ally.IsAlive ||
                shield.HasValue && shield.Value != (ally.Def.FrontGuard > 0f && !ally.GuardBroken) ||
                ally.Life != LifeState.Active || ally.WakeTick > ctx.Tick ||
                ally.Action.Active || ally.Stunned || ally.FrozenTime > 0 ||
                ally.Order.Kind is not (OrderKind.None or OrderKind.Follow) ||
                Vector2.DistanceSquared(ally.Pos, ctx.Self.Pos) > 200 * 200 ||
                Vector2.DistanceSquared(ally.Pos, target) < 80 * 80 ||
                !ctx.World.Nav.HasClearLine(ally.Pos, target, ally.Radius) ||
                !ctx.World.Nav.ProjectileLineClear(ctx.Self.Pos, ally.Pos)) continue;
            if (shield.HasValue)
            {
                if (firstGroup && count == 0)
                    ctx.World.Presentation.Cue(new CueEvent(ctx.Tick, CueKind.RallyArmor, ally.Pos, ally.Def, ally.Id));
                ally.Order = new MoveOrder
                {
                    Kind = OrderKind.Rush, Leader = ctx.Self.Id, Target = target,
                    Dir = Vector2.Normalize(target - ally.Pos), UntilTick = ctx.Tick + MathX.SecondsToTicks(.78f, World.Dt)
                };
            }
            if (++count == limit) break;
        }
        return count;
    }

    public bool TryBegin(in EnemyCtx ctx, ref PartSlot slot, ref ActionState action)
    {
        if (slot.Cooldown > 0 || ctx.DistToHero is < 84 or > 260 || !ctx.SeenClearly ||
            Command(ctx, ctx.HeroPos, false) < 2) return false;
        slot.Cooldown = ctx.Cooldown(p.Cooldown);
        action.Dir = ctx.DirToHero;
        action.Point = ctx.HeroPos;
        ctx.Self.Anim.Play(ClipKind.Idle, loop: true);
        return true;
    }

    public ActionStatus Tick(in EnemyCtx ctx, ref PartSlot slot, ref ActionState action)
    {
        action.T += ctx.Dt;
        if (!action.Hit && action.T >= Signal)
        {
            action.Hit = true;
            Command(ctx, action.Point, true);
            ctx.World.Presentation.Cue(new CueEvent(ctx.Tick, CueKind.RallyCry, ctx.Self.Pos, ctx.Self.Def, ctx.Self.Id));
        }
        return action.T >= Signal + .48f ? ActionStatus.Done : ActionStatus.Running;
    }
}
