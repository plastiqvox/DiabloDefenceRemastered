using DiabloDefenceRemastered.Core.Art;

namespace DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

public sealed record RoyalComboParams
{
    public required float Damage { get; init; }
    /// <summary>3타의 구슬이 바닥을 찍은 자리의 이펙트와 화면 흔들림.</summary>
    public EffectRef? Impact { get; init; }
    public ShakeDef? Shake { get; init; }
}

/// <summary>
/// 지팡이 3연타. 부채꼴이나 반경 대신, 그림과 같은 궤적(<see cref="RoyalStaff"/>)으로 움직이는 지팡이가 실제로 몸을 지나간 타격만 맞는다.
/// 2타와 3타는 준비 앞부분에만 천천히 겨누고, 휘두르기 직전에 고정한 쪽으로 한 걸음 내딛는다.
/// </summary>
public sealed class RoyalCombo(RoyalComboParams p) : IEnemyAction, IDamageInfo
{
    private const int Strikes = 3;
    private const float TurnSpeed = 1.9f;   // 라디안/초
    public float? BaseDamage => p.Damage;
    public float? AreaRadius => null;
    public bool MultiTick => true;
    public bool OwnsState => true;

    // Count 는 현재 타수(1부터), Hit 은 이번 타격이 이미 몸을 지나갔는지. 시각은 RoyalStaff.Clock 하나로 잰다.
    public void Begin(in EnemyCtx ctx, ref ActionState action)
    {
        action.T = 0f;
        action.Count = 1;
        action.Hit = false;
        Sweep(ctx, ref action, -ctx.Dt, 0f);
    }

    public ActionStatus Tick(in EnemyCtx ctx, ref ActionState action)
    {
        action.T += ctx.Dt;
        float now = RoyalStaff.Clock(action, 0f), before = RoyalStaff.Clock(action, 0f, ctx.Dt);
        // 방향 보정은 정면에 한정한다. 등 뒤로 회피하면 남은 연격이 그대로 빗나간다.
        if (RoyalStaff.Aiming(now) && Vector2.Dot(action.Dir, ctx.DirToHero) > 0f)
            action.Dir = Turn(action.Dir, ctx.DirToHero, TurnSpeed * ctx.Dt);
        Lead(ctx, action.Dir, before, now);
        Sweep(ctx, ref action, before, now);
        if (action.Count == Strikes) return now >= RoyalStaff.End ? ActionStatus.Done : ActionStatus.Running;
        float next = action.Count == 1 ? RoyalStaff.Turnover : RoyalStaff.Second + RoyalStaff.Turnover;
        if (now < next) return ActionStatus.Running;

        action.Count++;
        // 두 번째 타격을 늦출지는 준비 시작 때 고정한다. 그림과 판정도 같은 시계를 쓴다.
        action.Sub = action.Count == 2 && ctx.Self.Tactics?.DelaySecond() == true ? (byte)1 : (byte)0;
        // 넘친 시간을 이어받아야 그림 한 장의 길이가 타수 경계에서도 같다.
        action.T = now - next;
        action.Hit = false;
        return ActionStatus.Running;
    }

    /// <summary>내딛는 걸음과 휘두르는 소리. 첫 타격의 준비 중에도 <see cref="PatternAbility"/> 가 부른다.</summary>
    /// <remarks>지팡이가 닿을 자리에서 멈추고, 옆이나 뒤로 피한 주인공은 쫓지 않는다.</remarks>
    public static void Lead(in EnemyCtx ctx, Vector2 dir, float before, float now)
    {
        var self = ctx.Self;
        bool step = RoyalStaff.Stepping(now) && now > before && Vector2.Dot(ctx.HeroPos - self.Pos, dir) > RoyalStaff.Stand(dir);
        self.Intent = step ? MoveIntent.Straight(dir, RoyalStaff.StepSpeed / MathF.Max(1f, self.MoveSpeed)) : MoveIntent.Hold;
        if (RoyalStaff.Swings(before, now))
            ctx.World.Presentation.Cue(new CueEvent(ctx.Tick, CueKind.EnemyAttack, self.Pos, self.Def, self.Id));
    }

    private void Sweep(in EnemyCtx ctx, ref ActionState action, float before, float now)
    {
        var self = ctx.Self;
        if (RoyalStaff.Lands(before, now))
        {
            EnemyFx.Effect(ctx.World, p.Impact, RoyalStaff.Impact(self.Pos, self.Def.Scale, action.Dir), 46f);
            if (p.Shake is { } s) ctx.World.Presentation.Shake(new ShakeEvent(ctx.Tick, s.Px, s.Duration));
        }
        float body = ctx.Decoy is { } decoy ? decoy.Radius * .5f : ctx.World.Hero.Radius;
        if (action.Hit || !RoyalStaff.Touches(self.Pos, self.Def.Scale, action.Dir, before, now, ctx.HeroPos, body)
            || !ctx.World.Nav.ProjectileLineClear(self.Pos, ctx.HeroPos)) return;
        action.Hit = true;
        var final = action.Count == Strikes;
        var damage = ctx.FinalDamage(p.Damage * (final ? 1.35f : 1f));
        if (ctx.Decoy is { } golem) Weapons.SummonPattern.Hurt(ctx.World, golem, damage);
        else ctx.HitHero(damage, action.Dir, final ? 28f : 0f);
    }

    // 화면이 아니라 바닥에서 잰 각도로 돈다.
    private static Vector2 Turn(Vector2 from, Vector2 to, float most)
    {
        var (a, b) = (MathF.Atan2(from.Y * 2f, from.X), MathF.Atan2(to.Y * 2f, to.X));
        float left = MathF.IEEERemainder(b - a, MathF.Tau);
        var (sin, cos) = MathF.SinCos(a + Math.Clamp(left, -most, most));
        return Vector2.Normalize(new Vector2(cos, sin * .5f));
    }
}
