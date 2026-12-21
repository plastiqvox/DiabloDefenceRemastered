namespace DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

public sealed record TendrilParams
{
    public required float Damage { get; init; }
    public required float Reach { get; init; }
    public required float Radius { get; init; }
}

/// <summary>예고를 시작한 방향의 앞쪽 반원을 휩쓴다. 뿌리부터 돌아가고 끝이 한 박자 늦게 따라온다.</summary>
public sealed class Tendril(TendrilParams p) : IEnemyAction, IDamageInfo
{
    public const float Sweep = .4f, Retract = .48f;
    public const int Segments = 80;
    public bool MultiTick => true;
    public bool OwnsState => true;
    public float? BaseDamage => p.Damage;
    public float? AreaRadius => null;
    public float Radius => p.Radius;
    public float Reach => p.Reach;

    // 렌더러도 같은 마디를 사용한다. 벽에 막힌 뒤의 마디는 그리지도, 판정하지도 않는다.
    public int Path(INavWorld nav, Vector2 origin, Vector2 forward, float time, Span<Vector2> path)
    {
        float t = Math.Clamp(time / Sweep, 0f, 1f);
        float phase = t * (.6f + .4f * t * (3f - 2f * t));
        float lead = .19f * MathF.Sin(phase * MathF.PI);
        var side = new Vector2(-forward.Y, forward.X);
        path[0] = origin;
        for (int i = 1; i <= Segments; i++)
        {
            float u = (float)i / Segments;
            float angle = (phase + lead * (1 - u) - .5f) * MathF.PI;
            var (sin, cos) = MathF.SinCos(angle);
            var point = origin + (forward * cos + side * sin) * (u * Reach);
            if (nav.Clearance(point) < Radius) return i;
            path[i] = point;
        }
        return Segments + 1;
    }

    public void Begin(in EnemyCtx ctx, ref ActionState action)
    {
        action.T = 0f;
        action.Hit = false;
        ctx.World.Presentation.Cue(new CueEvent(ctx.Tick, CueKind.EnemyAttack, ctx.Self.Pos, ctx.Self.Def, ctx.Self.Id));
        TipCue(ctx, action.Dir, 0f, CueKind.TendrilSweep);
    }

    // 두 소리 모두 해당 순간 벽에 잘린 촉수 끝에서 난다. 피격 여부와 무관하다.
    private void TipCue(in EnemyCtx ctx, Vector2 dir, float time, CueKind kind)
    {
        if (!ctx.World.Presentation.Enabled) return;
        Span<Vector2> path = stackalloc Vector2[Segments + 1];
        int count = Path(ctx.World.Nav, ctx.Self.Pos, dir, time, path);
        ctx.World.Presentation.Cue(new CueEvent(ctx.Tick, kind, path[count - 1], ctx.Self.Def, ctx.Self.Id));
    }

    public ActionStatus Tick(in EnemyCtx ctx, ref ActionState action)
    {
        float previous = action.T;
        action.T += ctx.Dt;
        const float snap = Sweep * .625f;
        if (previous < snap && action.T >= snap)
            TipCue(ctx, action.Dir, action.T, CueKind.TendrilSnap);
        if (previous < Sweep && !action.Hit)
        {
            var origin = ctx.Self.Pos;
            var target = ctx.HeroPos;
            var width = p.Radius + (ctx.Decoy?.Radius ?? ctx.World.Hero.Radius);
            if (Vector2.Dot(target - origin, action.Dir) >= 0 && ctx.DistToHero <= Reach + width &&
                ctx.World.Nav.ProjectileLineClear(origin, target) && Crosses(ctx, action.Dir, previous, action.T, target, width))
            {
                action.Hit = true;
                var damage = ctx.FinalDamage(p.Damage * (ctx.Self.TendrilBroken ? .6f : 1f));
                if (ctx.Decoy is { } golem) Weapons.SummonPattern.Hurt(ctx.World, golem, damage);
                else
                {
                    var radial = ctx.DirToHero;
                    var tangent = new Vector2(-radial.Y, radial.X);
                    ctx.HitHero(damage, Vector2.Normalize(tangent + radial * .55f), 24f);
                }
            }
        }
        return action.T >= Sweep + Retract ? ActionStatus.Done : ActionStatus.Running;
    }

    private bool Crosses(in EnemyCtx ctx, Vector2 dir, float from, float to, Vector2 target, float width)
    {
        // 끝이 한 틱에 50px 이상 지나가므로 중간 자세도 검사한다.
        Span<Vector2> path = stackalloc Vector2[Segments + 1];
        for (int k = 0; k <= 4; k++)
        {
            int count = Path(ctx.World.Nav, ctx.Self.Pos, dir, float.Lerp(from, to, k * .25f), path);
            for (int i = 1; i < count; i++)
                if (MathX.DistanceSqToSegment(target, path[i - 1], path[i]) <= width * width) return true;
        }
        return false;
    }
}
