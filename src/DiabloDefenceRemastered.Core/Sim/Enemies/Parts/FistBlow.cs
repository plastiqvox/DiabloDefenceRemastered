using DiabloDefenceRemastered.Core.Art;

namespace DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

public sealed record FistBlowParams
{
    public FistMotion Motion { get; init; }
    public required float Damage { get; init; }
    public float Knockback { get; init; }
    /// <summary>주먹이 찍은 자리에서 터지는 반경. 없으면 주먹과 팔뚝이 실제로 지나간 몸만 맞는다.</summary>
    public float? Radius { get; init; }
    public EffectRef? Impact { get; init; }
    public ShakeDef? Shake { get; init; }
}

/// <summary>
/// 모르덴의 맨손 공격. 부채꼴이나 몸 둘레 대신 그림과 같은 궤적(<see cref="MordenBody"/>)으로 움직이는 주먹이 몸을 지나간 때만 맞는다.
/// 전조의 앞부분에만 천천히 겨누고, 주먹이 떨어지기 직전부터는 방향을 고정한다. 헛친 뒤에는 자세를 되찾을 때까지 서 있어 반격할 틈이 된다.
/// </summary>
public sealed class FistBlow(FistBlowParams p) : IEnemyAction, IDamageInfo
{
    private const float TurnSpeed = 1.7f;   // 라디안/초

    public FistBlowParams Params => p;
    public float? BaseDamage => p.Damage;
    public float? AreaRadius => p.Radius;
    public bool MultiTick => true;
    public bool OwnsState => true;

    /// <summary>이보다 가까우면 시작한다. 제자리에 서 있으면 맞는 거리다.</summary>
    public float StartRange(in EnemyCtx ctx) => MathF.Max(ctx.Contact + 6f, Reach(ctx.Self, ctx.DirToHero, ctx.World.Hero.Radius) - 14f);
    public float Reach(Enemy e, Vector2 dir, float heroRadius) => MordenBody.Reach(p.Motion, dir, e.Def.Scale, heroRadius, p.Radius);

    // Count 는 몇 번째 주먹인지(1부터), Hit 은 이번 주먹에 이미 맞았는지.
    public void Begin(in EnemyCtx ctx, ref ActionState action)
    {
        action.T = 0f;
        action.Count = 1;
        action.Hit = false;
        // 첫 주먹은 예고가 끝나기 직전부터 움직인다. 그 사이 지나온 자리를 여기서 마저 잰다.
        Strike(ctx, ref action, -.07f, 0f);
    }

    public ActionStatus Tick(in EnemyCtx ctx, ref ActionState action)
    {
        float before = action.T;
        action.T += ctx.Dt;
        ctx.Self.Intent = MoveIntent.Hold;
        if (action.Count == 1 && p.Motion == FistMotion.Hammer && action.T >= MordenBody.NextFist)
        {
            action.Count = 2;
            action.Hit = false;
        }
        Aim(ctx, ref action, before, action.T);
        Strike(ctx, ref action, before, action.T);
        return action.T >= MordenBody.End(p.Motion) ? ActionStatus.Done : ActionStatus.Running;
    }

    /// <summary>겨누기와 휘두르는 소리. 첫 주먹의 준비 중에도 <see cref="PatternAbility"/> 가 부른다.</summary>
    public void Aim(in EnemyCtx ctx, ref ActionState action, float before, float now)
    {
        // 등 뒤로 돌아가면 쫓아 돌지 않는다.
        if (MordenBody.Aiming(p.Motion, now) && Vector2.Dot(action.Dir, ctx.DirToHero) > 0f)
            action.Dir = RoyalCombo.Turn(action.Dir, ctx.DirToHero, TurnSpeed * ctx.Dt);
        if (MordenBody.Swings(p.Motion, before, now))
            ctx.World.Presentation.Cue(new CueEvent(ctx.Tick, CueKind.EnemyAttack, ctx.Self.Pos, ctx.Self.Def, ctx.Self.Id));
    }

    private void Strike(in EnemyCtx ctx, ref ActionState action, float before, float now)
    {
        var self = ctx.Self;
        float scale = self.Def.Scale;
        int hand = MordenBody.Lands(p.Motion, before, now);
        if (hand > 0)
        {
            EnemyFx.Effect(ctx.World, p.Impact, MordenBody.Impact(p.Motion, hand, self.Pos, scale, action.Dir, drawn: true), p.Radius ?? 40f, action.Dir);
            if (p.Shake is { } s) ctx.World.Presentation.Shake(new ShakeEvent(ctx.Tick, s.Px, s.Duration));
        }
        if (action.Hit) return;
        float body = ctx.Decoy is { } decoy ? decoy.Radius * .5f : ctx.World.Hero.Radius;
        bool hit = p.Radius is { } radius
            ? hand > 0 && MordenBody.Within(MordenBody.Impact(p.Motion, hand, self.Pos, scale, action.Dir, drawn: false), radius, ctx.HeroPos, body)
            : MordenBody.Touches(p.Motion, self.Pos, scale, action.Dir, before, now, ctx.HeroPos, body);
        if (!hit || !ctx.World.Nav.ProjectileLineClear(self.Pos, ctx.HeroPos)) return;
        action.Hit = true;
        Hurt(ctx, ctx.FinalDamage(p.Damage), ctx.DirToHero, p.Knockback);
    }

    /// <summary>몸에서 떨어진 충격도 골렘에게 닿게 한다.</summary>
    internal static void Hurt(in EnemyCtx ctx, int damage, Vector2 dir, float knockback)
    {
        if (ctx.Decoy is { } golem) Weapons.SummonPattern.Hurt(ctx.World, golem, damage);
        else ctx.HitHero(damage, dir, knockback);
    }
}

public sealed record LingerParams { public float Time { get; init; } }

/// <summary>동작이 나간 뒤 이만큼 제자리에서 자세를 되찾는다. 다른 동작과 함께 돌며 상태를 쓰지 않는다. 패턴의 마지막에 둔다.</summary>
public sealed class Linger(LingerParams p) : IEnemyAction
{
    public bool MultiTick => true;
    public void Begin(in EnemyCtx ctx, ref ActionState action) { }
    public ActionStatus Tick(in EnemyCtx ctx, ref ActionState action) =>
        (ctx.Tick - action.BeginTick) * ctx.Dt >= p.Time ? ActionStatus.Done : ActionStatus.Running;
}
