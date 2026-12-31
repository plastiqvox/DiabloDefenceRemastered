using DiabloDefenceRemastered.Core.Nav;

namespace DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

internal static class MinibossTactics
{
    // 후보를 살펴볼 때는 쿨다운이나 한 번뿐인 소환을 소비하지 않는다. 동점이면 가장 오래 쓰지 않은 공격이다.
    public static int PickPattern(in EnemyCtx ctx, int[] abilities)
    {
        var self = ctx.Self;
        var distance = ctx.DistToHero;
        int best = -1, high = int.MinValue, oldest = 0;
        foreach (int i in abilities)
        {
            if (self.Kit.Part(self.PhaseIdx, i) is not PatternAbility p || !p.CanBegin(ctx, self.Parts[i])) continue;
            if (p.Def.HpOnce is not null) return i;
            if (ctx.Tick < self.RestUntil) continue;
            // 바닥의 독물과 탄막을 한꺼번에 피하게 하지 않는다. 앞의 것이 사라질 때쯤 뒤의 것이 나온다.
            if (p.Actions is [Barrage, ..] && Vomit.Drying(ctx, p.Def.Telegraph?.Time ?? 0f) ||
                p.Actions is [Vomit, ..] && Barrage.Flying(ctx, (p.Def.Telegraph?.Time ?? 0f) + Art.MordenBody.Soon)) continue;
            // 벌레가 줄었으면 알부터 토한다. 배가 터지며 쏟아진 첫 무리 뒤에는 한 주기를 기다린다.
            if (p.Actions is [Vomit vomit, ..] && self.RuptureTick >= 0 && (ctx.Tick - self.RuptureTick) * World.Dt >= p.Def.Cooldown && vomit.Hungry(ctx)) return i;
            if (self.Tactics is not null && p.Actions is [Dash dash] && BossTactics.Blocked(ctx, dash)) continue;
            if (p.Actions is [Pounce leap] && !leap.Clear(ctx) || p.Actions is [Submerge] && !Submerge.Clear(ctx) || p.Actions is [CinderDrop drop] && !drop.Clear(ctx)) continue;
            // 번갈아 내려치기와 담즙 내려찍기는 같은 자세로 시작한다. 순서를 섞어야 몸을 보고 피하게 된다.
            var score = p.Actions is [FistBlow] ? self.Tactics?.Fist(p.Def.Id, i) ?? 0 : self.Tactics?.Priority(p.Def.Id, ctx) ?? 0;
            if (p.Def.PreferredRange is [var near, var far] && distance >= near && distance <= far) score += 4;
            int used = self.Tactics?.LastUsed(p.Def.Id) ?? -1;
            if (score < high || score == high && used >= oldest) continue;
            best = i;
            high = score;
            oldest = used;
        }
        return best;
    }
}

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
    public const float GrabTime = .8f, SwallowTime = 1.07f;
    public const float Haste = 1.25f;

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
        ctx.PlayClip(ClipKind.Special, pattern: "devour");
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
        self.DevourHasteUntil = ctx.Tick + 6 * World.TicksPerSecond;
        ctx.World.Presentation.Cue(new CueEvent(ctx.Tick, CueKind.DevourHeal, self.Pos, self.Def, self.Id));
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
    // 뜬 시간, 화살을 놓는 때, 손을 짚고 미끄러져 일어서기까지. 그림(IsellaBody.Leap)의 박자다.
    public const float Duration = Art.IsellaBody.LeapLand, Shot = Art.IsellaBody.LeapShot, Landed = 14f * Art.IsellaBody.F;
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
        if (!ctx.ShotOpen) return ActionStatus.Done;
        action.Point = EscapeDirection(ctx, -ctx.DirToHero, diagonal: true);
        if (action.Point == Vector2.Zero) return ActionStatus.Done;
        action.Stage = EscapeStage;
        action.T = 0f;
        action.Hit = false;
        action.Dir = ctx.DirToHero;
        ctx.PlayClip(ClipKind.Attack, Duration, "backstep");
        return ActionStatus.Running;
    }

    private static Vector2 EscapeDirection(in EnemyCtx ctx, Vector2 away, bool diagonal = false)
    {
        // 착지 후에도 사선과 다음 퇴로가 열려 있는 쪽을 고른다. 이동 자체는 일반 벽 충돌을 따른다.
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
            var length = Vector2.Distance(from, end);
            if (length <= 0f) continue;
            var nav = ctx.World.Nav;
            var score = length * (1f - .14f * penalty);
            if (!nav.ProjectileLineClear(end, ctx.HeroPos)) score *= .45f;
            if (!nav.HasClearLine(end, end + dir * 64f, ctx.Self.Radius)) score *= .72f;
            if (ctx.Self.Tactics is { } tactics)
                score -= Vector2.Dot(dir, tactics.Dodge) * 24f;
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
        if (action.T >= Landed) return ActionStatus.Done;
        var self = ctx.Self;
        // 발이 닿은 뒤에는 남은 기세로 짧게 미끄러진다.
        float slide = action.T < Duration ? 1f : MathF.Pow(Math.Clamp(1f - (action.T - Duration) / .2f, 0f, 1f), 2f) * .7f;
        self.Intent = slide > 0f ? MoveIntent.Straight(action.Point, slide * Speed / MathF.Max(1f, self.MoveSpeed)) : MoveIntent.Hold;
        if (!action.Hit && ctx.ShotOpen)
        {
            action.Dir = ctx.DirToHero;
            if (action.T >= Shot && action.T < Duration && ctx.World.Nav.ProjectileLineClear(self.Pos, ctx.HeroPos))
                action.Hit = EnemyShots.FireClear(ctx, projectile, self.Pos, action.Dir, ctx.FinalDamage(damage), true, cue: true);
        }
        return ActionStatus.Running;
    }
}
