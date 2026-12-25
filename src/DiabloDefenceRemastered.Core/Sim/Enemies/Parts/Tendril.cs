namespace DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

public sealed record TendrilParams
{
    public required float Damage { get; init; }
    public required float Reach { get; init; }
    public required float Radius { get; init; }
}

/// <summary>예고를 시작한 방향의 앞쪽 반원을 채찍처럼 휩쓴다. 뿌리가 먼저 돌고 굽힘이 끝으로 전해져, 끝은 가장 늦게 출발해 가장 빠르게 지나간다.</summary>
public sealed class Tendril(TendrilParams p) : IEnemyAction, IDamageInfo
{
    public const float Sweep = .4f, Retract = .48f;
    public const int Segments = 80;
    /// <summary>끝 마디가 뿌리보다 늦게 출발하는 만큼(<see cref="Sweep"/>에 대한 비율). 곧은 막대가 도는 것과 채찍을 가르는 값이다.</summary>
    public const float Lag = .32f;
    /// <summary>끝이 정면을 지나는 시각. 채찍 소리와 끝의 번쩍임을 여기에 맞춘다.</summary>
    public const float Snap = Sweep * (Lag + (1f - Lag) * .5f);
    public bool MultiTick => true;
    public bool OwnsState => true;
    public float? BaseDamage => p.Damage;
    public float? AreaRadius => null;
    public float Radius => p.Radius;
    public float Reach => p.Reach;

    /// <summary>마디 <paramref name="u"/>(0 뿌리 ~ 1 끝)가 반원을 지나온 비율. 0 = 예고의 첫 변, 1 = 마지막 변.</summary>
    public static float Turn(float time, float u)
    {
        float t = Math.Clamp((time / Sweep - Lag * u) / (1f - Lag), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    // 렌더러도 같은 마디를 사용한다. 벽에 막힌 뒤의 마디는 판정하지 않는다.
    // 마디마다 뿌리까지의 거리는 그대로라, 휘는 동안에도 닿는 범위는 예고한 반원과 같다.
    public int Path(INavWorld nav, Vector2 origin, Vector2 forward, float time, Span<Vector2> path) =>
        Trace(nav, origin, forward, time, null, path);

    /// <summary>반원의 <paramref name="turn"/> 자리에 곧게 편 모습. 예고 외곽선이 쓴다.</summary>
    public int Ray(INavWorld nav, Vector2 origin, Vector2 forward, float turn, Span<Vector2> path) =>
        Trace(nav, origin, forward, 0f, turn, path);

    private int Trace(INavWorld nav, Vector2 origin, Vector2 forward, float time, float? turn, Span<Vector2> path)
    {
        var side = new Vector2(-forward.Y, forward.X);
        path[0] = origin;
        for (int i = 1; i <= Segments; i++)
        {
            float u = (float)i / Segments;
            var (sin, cos) = MathF.SinCos(((turn ?? Turn(time, u)) - .5f) * MathF.PI);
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
        if (previous < Snap && action.T >= Snap)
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
        // 끝이 한 틱에 100px 가까이 지나가므로 중간 자세도 검사한다.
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
