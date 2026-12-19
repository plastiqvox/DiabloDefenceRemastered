using DiabloDefenceRemastered.Core.Nav;

namespace DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

public sealed record TendrilParams
{
    public required float Damage { get; init; }
    public required float Reach { get; init; }
    public required float Radius { get; init; }
}

/// <summary>순간이동 뒤 어깨에서 촉수를 내지른다. 예고한 직선으로 뻗을 때만 한 번 타격한다.</summary>
public sealed class Tendril(TendrilParams p) : IEnemyAction, IDamageInfo
{
    public const float Extend = .22f, Retract = .48f;
    public bool MultiTick => true;
    public bool OwnsState => true;
    public float? BaseDamage => p.Damage;
    public float? AreaRadius => null;
    public float Radius => p.Radius;
    public float Reach => p.Reach;

    internal Vector2 EndPoint(in EnemyCtx ctx, Vector2 dir) =>
        PlacementResolver.Throw(ctx.World.Nav, ctx.Self.Pos, dir, p.Reach, p.Radius);

    public static float LengthFraction(float t)
    {
        if (t <= Extend) return Math.Clamp(t / Extend, 0f, 1f);
        float u = Math.Clamp((t - Extend) / Retract, 0f, 1f);
        return 1 - u * u * (3 - 2 * u);
    }

    public void Begin(in EnemyCtx ctx, ref ActionState action)
    {
        action.Point = EndPoint(ctx, action.Dir);
        action.T = 0f;
    }

    public ActionStatus Tick(in EnemyCtx ctx, ref ActionState action)
    {
        var stretching = action.T < Extend;
        action.T += ctx.Dt;
        if (stretching && !action.Hit)
        {
            var origin = ctx.Self.Pos;
            var tip = Vector2.Lerp(origin, action.Point, MathF.Min(action.T / Extend, 1f));
            var width = p.Radius + (ctx.Decoy?.Radius ?? ctx.World.Hero.Radius);
            if (MathX.DistanceSqToSegment(ctx.HeroPos, origin, tip) <= width * width &&
                ctx.World.Nav.ProjectileLineClear(origin, ctx.HeroPos))
            {
                action.Hit = true;
                var damage = ctx.FinalDamage(p.Damage * (ctx.Self.TendrilBroken ? .6f : 1f));
                if (ctx.Decoy is { } golem) Weapons.SummonPattern.Hurt(ctx.World, golem, damage);
                else ctx.HitHero(damage, action.Dir, 24f);
            }
        }
        return action.T >= Extend + Retract ? ActionStatus.Done : ActionStatus.Running;
    }
}
