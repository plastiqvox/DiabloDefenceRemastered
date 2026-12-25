using DiabloDefenceRemastered.Core.Sim.Combat;

namespace DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

public sealed record GravediggerParams
{
    public required EffectRef Impact { get; init; }
    public required EffectRef ThrowImpact { get; init; }
    public float ThrowCooldown { get; init; } = 6f;
    public float ThrowRange { get; init; } = 285f;
    public float ThrowDamage { get; init; } = 12f;
    public float SlamDamage { get; init; } = 18f;
}

// Stage별로 방향을 한 번만 정한다. 콤보 도중 사거리를 벗어나도 빗나간 동작과 후딜을 끝까지 소화한다.
public sealed class Gravedigger(GravediggerParams p) : IAbilityPart
{
    public const byte Sweep = 0, Return = 1, Slam = 2, Dig = 3;
    public const float ThrowMin = 142f, Crater = 38f;
    public static float Windup(byte stage) => stage switch { Sweep => .70f, Return => .30f, Slam => .75f, _ => .85f };
    public static float Delay(in ActionState a) => (a.Sub, a.Stage) switch
    {
        (1, Return) => .32f, (2, Slam) => .4f, _ => 0f
    };
    public static float Windup(in ActionState a) => Windup(a.Stage) + Delay(a);
    public static float Recovery(byte stage) => stage switch { Sweep => .18f, Return => .20f, Slam => 1.25f, _ => .80f };
    public static float Reach(byte stage) => stage == Slam ? 98f : 80f;
    public static float HalfArc(byte stage) => (stage == Slam ? 32f : 65f) * MathF.PI / 180f;

    public bool TryBegin(in EnemyCtx ctx, ref PartSlot slot, ref ActionState action)
    {
        var dist = ctx.DistToHero;
        if (dist > Reach(Sweep) - 10f)
        {
            // 근거리 추격은 투척 재사용 대기 시간에 막히지 않는다.
            if (slot.Cooldown > 0f || dist < ThrowMin || dist > p.ThrowRange || !ctx.SeenClearly) return false;
            action.Stage = Dig;
        }
        if (!ctx.World.Nav.ProjectileLineClear(ctx.Self.Pos, ctx.HeroPos)) return false;
        if (action.Stage == Dig)
        {
            slot.Cooldown = ctx.Cooldown(p.ThrowCooldown);
            // 전열을 피하는 방향은 삽을 들 때 고정한다. 착탄점의 마지막 0.3초는 기존과 같이 잠근다.
            action.From = PackTactics.CoverPoint(ctx, 32f) - ctx.HeroPos;
        }
        else action.Sub = (byte)(slot.Counter++ % 3);
        action.Dir = ctx.DirToHero;
        Begin(ctx, ref action);
        if (action.Stage == Dig) Aim(ctx, ref action);
        return true;
    }

    private void Aim(in EnemyCtx ctx, ref ActionState a)
    {
        var at = ctx.HeroPos + a.From;
        a.Point = a.From != default && ctx.Decoy == null && Vector2.Distance(ctx.Self.Pos, at) <= p.ThrowRange &&
            ctx.World.Nav.HasClearLine(ctx.HeroPos, at, ctx.World.Hero.Radius) && ctx.World.Nav.ProjectileLineClear(ctx.Self.Pos, at)
            ? at : ctx.HeroPos;
        a.Dir = MathX.NormalizeOr(a.Point - ctx.Self.Pos, ctx.DirToHero);
    }

    private static void Begin(in EnemyCtx ctx, ref ActionState a)
    {
        a.T = 0f;
        a.Hit = false;
        a.Point = ctx.HeroPos;
        // 가로 휘두르기와 되치기는 같은 끝 자세에서 이어지고, 머리 위에서 모으는 막타는 별도 클립을 쓴다.
        if (a.Stage == Dig) ctx.PlayClip(ClipKind.Special);
        else ctx.Self.Anim.Play(a.Stage == Slam ? ClipKind.Channel : ClipKind.Attack, loop: false);
        Pose(ctx, a);
    }

    public ActionStatus Tick(in EnemyCtx ctx, ref PartSlot slot, ref ActionState action)
    {
        ref var a = ref action;
        a.T += ctx.Dt;
        float windup = Windup(a);
        // 긴 준비 자세가 끝나고 삽이 가속할 때만 소리를 낸다.
        float swing = windup - .11f;
        if (a.T >= swing && a.T - ctx.Dt < swing)
            ctx.World.Presentation.Cue(new CueEvent(ctx.Tick, CueKind.EnemyAttack, ctx.Self.Pos, ctx.Self.Def, ctx.Self.Id));
        // 사거리·시야를 벗어난 뒤에는 마지막으로 던질 수 있던 자리만 기억한다.
        if (a.Stage == Dig && a.T < windup - .30f && ctx.SeenClearly && ctx.DistToHero <= p.ThrowRange &&
            ctx.World.Nav.ProjectileLineClear(ctx.Self.Pos, ctx.HeroPos))
        {
            Aim(ctx, ref a);
        }
        if (!a.Hit && a.T + 1e-5f >= windup)
        {
            a.Hit = true;
            if (a.Stage == Dig) Throw(ctx, a.Point);
            else Strike(ctx, a);
        }
        Pose(ctx, a);
        if (a.T + 1e-5f < windup + Recovery(a.Stage)) return ActionStatus.Running;
        if (a.Stage is Slam or Dig) return ActionStatus.Done;

        // 옆으로 이동한 상대는 조금 따라가되, 등 뒤로 구른 상대를 향해 돌아서지 않는다.
        var dir = ctx.DirToHero;
        if (Vector2.Dot(dir, a.Dir) > 0f)
            a.Dir = Vector2.Normalize(Vector2.Lerp(a.Dir, dir, .26f));
        a.Stage++;
        Begin(ctx, ref a);
        return ActionStatus.Running;
    }

    // 삽날이 정면을 통과하는 시각이 타격 시점이다. 궤적과 동작은 같은 시계를 사용한다.
    public static float SwingPhase(byte stage, float time) =>
        Math.Clamp(.5f + (time - Windup(stage)) / (stage == Sweep ? .32f : .28f), 0f, 1f);

    private static void Pose(in EnemyCtx ctx, in ActionState a)
    {
        float t = a.T / Windup(a);
        float phase = SwingPhase(a.Stage, a.T - Delay(a));
        int frame = a.Stage switch
        {
            Sweep => t < .20f ? 0 : t < .46f ? 1 : t < .76f ? 2 :
                phase < .25f ? 3 : phase < .54f ? 4 : phase < .74f ? 5 : phase < .9f ? 6 : 7,
            Return => phase < .08f ? 7 : phase < .30f ? 6 : phase < .48f ? 5 :
                phase < .66f ? 4 : phase < .84f ? 3 : phase < 1f ? 2 : a.T < Windup(a) + .17f ? 1 : 0,
            Slam => a.Hit ? (a.T < Windup(a) + .48f ? 3 : 4) : t < .14f ? 0 : t < .46f ? 1 : 2,
            _ => a.Hit ? (a.T < Windup(Dig) + .30f ? 3 : 4) : t < .17f ? 0 : t < .78f ? 1 : 2
        };
        ctx.Self.Anim.Time = (frame + .5f) * ctx.ClipInfo(ctx.Self.Anim.Clip).FrameTime;
    }

    private void Strike(in EnemyCtx ctx, in ActionState a)
    {
        bool slam = a.Stage == Slam;
        if (slam)
        {
            var at = ctx.Self.Pos + a.Dir * 52f;
            if (ctx.World.Nav.ProjectileLineClear(ctx.Self.Pos, at))
                CombatFx.Effect(ctx.World, p.Impact, at, 24f, a.Dir);
        }
        if (ctx.DistToHero > Reach(a.Stage) || Vector2.Dot(ctx.DirToHero, a.Dir) < MathF.Cos(HalfArc(a.Stage))
            || !ctx.World.Nav.ProjectileLineClear(ctx.Self.Pos, ctx.HeroPos)) return;
        int damage = ctx.FinalDamage(slam ? p.SlamDamage : null);
        if (ctx.Decoy is { } golem) Weapons.SummonPattern.Hurt(ctx.World, golem, damage);
        else ctx.HitHero(damage, a.Dir, slam ? 22f : 0f);
    }

    private void Throw(in EnemyCtx ctx, Vector2 target)
    {
        var from = ctx.Self.Pos;
        float distance = Vector2.Distance(from, target);
        if (!ctx.World.Nav.ProjectileLineClear(from, target)) return;
        ctx.World.Presentation.Cue(new CueEvent(ctx.Tick, CueKind.GraveFlight, Vector2.Lerp(from, target, .65f), ctx.Self.Def, ctx.Self.Id));
        // 원형 예고의 중심이 착탄점, End는 투척 원점이다. 발사 후에는 시전자와 독립적으로 진행한다.
        ctx.World.Spawner.SpawnTelegraph(new TelegraphSpawn(null, TelegraphShape.Circle, target, from,
            Crater + ctx.World.Hero.Radius, .55f + distance * .001f, Faction.Enemy, ctx.Self.Id,
            new BlastSpec(Crater, ctx.FinalDamage(p.ThrowDamage), p.ThrowImpact, 12f)));
    }
}
