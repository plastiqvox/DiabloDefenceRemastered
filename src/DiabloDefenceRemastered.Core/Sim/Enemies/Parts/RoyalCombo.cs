namespace DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

public sealed record RoyalComboParams
{
    public required int Count { get; init; }
    public required float Damage { get; init; }
    public required float Reach { get; init; }
}

/// <summary>첫 타격은 패턴 이벤트 프레임에, 후속타는 다시 지팡이를 드는 시점에 방향을 고정한다.</summary>
public sealed class RoyalCombo(RoyalComboParams p) : IEnemyAction, IDamageInfo
{
    private const float ResetTime = .22f;
    public const float HalfArc = MathF.PI / 2f;
    public float Reach => p.Reach;
    public float? BaseDamage => p.Damage;
    public float? AreaRadius => null;
    public bool MultiTick => true;
    public bool OwnsState => true;

    // Count는 현재 타수(1부터). 마지막 3타는 회피를 서두르면 맞도록 한 박자 늦춘다.
    private static float Windup(in ActionState a) => a.Count == 3 ? .66f : a.Sub == 1 ? .56f : .36f;
    public static float SinceImpact(in ActionState a, float firstWindup) =>
        a.Stage == 0 ? a.T - firstWindup : a.Count == 1 ? a.T : a.T - Windup(a);

    public void Begin(in EnemyCtx ctx, ref ActionState action)
    {
        action.T = 0f;
        action.Count = 1;
        Strike(ctx, ref action);
    }

    public ActionStatus Tick(in EnemyCtx ctx, ref ActionState action)
    {
        action.T += ctx.Dt;
        var since = SinceImpact(action, 0f);
        if (!action.Hit && since >= -1e-5f) Strike(ctx, ref action);
        if (action.Count == p.Count)
            return action.Hit && ctx.Self.Anim.Done ? ActionStatus.Done : ActionStatus.Running;
        if (since < ResetTime) return ActionStatus.Running;

        // 방향 보정은 정면에 한정한다. 등 뒤로 회피하면 남은 연격이 그대로 빗나간다.
        var dir = ctx.DirToHero;
        if (Vector2.Dot(action.Dir, dir) > 0f)
            action.Dir = Vector2.Normalize(Vector2.Lerp(action.Dir, dir, .35f));
        action.Count++;
        // 두 번째 타격을 늦출지는 준비 시작 때 고정한다. 궤적과 타격도 같은 시계를 쓴다.
        action.Sub = action.Count == 2 && ctx.Self.Tactics?.DelaySecond() == true ? (byte)1 : (byte)0;
        action.T = 0f;
        action.Hit = false;
        ctx.PlayClip(ClipKind.Attack);
        ctx.Self.Anim.Rate = ctx.EventTime(ClipKind.Attack, 5) / Windup(action);
        return ActionStatus.Running;
    }

    private void Strike(in EnemyCtx ctx, ref ActionState action)
    {
        action.Hit = true;
        if (ctx.DistToHero > p.Reach || Vector2.Dot(ctx.DirToHero, action.Dir) < MathF.Cos(HalfArc)
            || !ctx.World.Nav.ProjectileLineClear(ctx.Self.Pos, ctx.HeroPos)) return;
        var final = action.Count == p.Count;
        var damage = ctx.FinalDamage(p.Damage * (final ? 1.35f : 1f));
        if (ctx.Decoy is { } golem) Weapons.SummonPattern.Hurt(ctx.World, golem, damage);
        else ctx.HitHero(damage, action.Dir, final ? 28f : 0f);
    }
}
