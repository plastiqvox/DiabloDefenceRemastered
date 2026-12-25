using DiabloDefenceRemastered.Core.Art;

namespace DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

public sealed record RoyalComboParams
{
    public required float Damage { get; init; }
    /// <summary>3타의 구슬이 바닥을 찍은 자리의 이펙트와 화면 흔들림.</summary>
    public EffectRef? Impact { get; init; }
    public ShakeDef? Shake { get; init; }
    /// <summary>1·2타에 지팡이 궤적을 따라 더 길게 뻗는 날의 끝(왕에게서 바닥으로 잰 px). 0 이면 지팡이만 닿는다.</summary>
    public float ArcReach { get; init; }
    /// <summary>1·2타가 날려 보내는 검기와 3타가 찍은 자리에서 달려 나가는 균열.</summary>
    public DefRef<ProjectileDef>? Slash { get; init; }
    public DefRef<ProjectileDef>? Rift { get; init; }
    /// <summary>균열과 번갈아 나오는 마무리. 찍은 자리에서 사방으로 퍼지는 파장이다.</summary>
    public DefRef<ProjectileDef>? Ring { get; init; }
    /// <summary>지팡이에 직접 맞은 피해 대비 궤적의 날·검기·균열·파장의 피해.</summary>
    public float WaveDamage { get; init; } = 1f;
    /// <summary>있으면 균열이 열어 놓은 틈에서 벌레가 기어 나온다.</summary>
    public RiftBroodParams? Brood { get; init; }
}

/// <summary>
/// 지팡이 3연타. 부채꼴이나 반경 대신, 그림과 같은 궤적(<see cref="RoyalStaff"/>)으로 움직이는 지팡이가 실제로 몸을 지나간 타격만 맞는다.
/// 2타와 3타는 준비 앞부분에만 천천히 겨누고, 휘두르기 직전에 고정한 쪽으로 한 걸음 내딛는다.
/// 1·2타의 궤적은 지팡이보다 길게 뻗은 날이 되어 함께 휘둘린다(2026-12-24 사용자 "검기도 휘두르는 궤적을 의미하는 거였음"). 2페이즈에는 그 궤적에서 검기가 날아간다. 한 타는 무엇에 닿든 한 번만 맞는다.
/// 마무리는 균열과 파장이 번갈아 나온다(같은 날 사용자 "땅 갈라지는 패턴이 아닐 때 파장이 퍼지면서 공격"). 균열은 옆으로 비키고 파장은 굴러 넘는다. 어느 쪽인지는 3타를 젖힐 때 드러난다.
/// </summary>
public sealed class RoyalCombo(RoyalComboParams p) : IEnemyAction, IDamageInfo
{
    private const int Strikes = 3;
    private const float Finisher = 1.35f;   // 3타 피해 배율
    private const float TurnSpeed = 1.9f;   // 라디안/초
    public float? BaseDamage => p.Damage;
    public float? AreaRadius => null;
    public bool MultiTick => true;
    public bool OwnsState => true;

    /// <summary>순서표의 접근 거리. 날아가는 검기가 없으면 궤적이 넉넉히 닿는 자리까지 다가간다. 그 거리는 보는 방향마다 다르다.</summary>
    public float StartRange(float approach, Vector2 dir) => p.Slash is not null ? approach : MathF.Min(approach, MathF.Max(RoyalStaff.Approach(dir), Arc(dir) - ArcMargin));

    private const float ArcMargin = 60f;
    /// <summary>궤적의 날이 그쪽으로 닿는 거리(화면 px).</summary>
    private float Arc(Vector2 dir) => p.ArcReach / new Vector2(dir.X, dir.Y * 2f).Length();
    /// <summary>1·2타가 그쪽으로 닿는 거리(화면 px).</summary>
    public float Reach(Vector2 dir) => MathF.Max(RoyalStaff.Reach(dir), Arc(dir));
    public float ArcReach => p.ArcReach;
    /// <summary>1·2타의 궤적에서 검기가 날아가는지.</summary>
    public bool Throws => p.Slash is not null;

    // Count 는 현재 타수(1부터), Hit 은 이번 타격이 이미 몸을 지나갔는지, Target 은 이번 타격의 검기. 시각은 RoyalStaff.Clock 하나로 잰다.
    public void Begin(in EnemyCtx ctx, ref ActionState action)
    {
        action.T = 0f;
        action.Count = 1;
        action.Hit = false;
        action.Target = EntityId.None;
        // 첫 타의 날은 예고가 끝나기 직전부터 휘둘린다. 그 사이 지나온 자리를 여기서 마저 잰다.
        Slice(ctx, ref action, RoyalStaff.Slices[0].On, -ctx.Dt);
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
        // 2타를 늦출지, 3타가 파장인지는 준비 시작 때 고정한다. 그림과 판정도 같은 값을 읽는다.
        bool twist = action.Count == 2 ? ctx.Self.Tactics?.DelaySecond() == true
            : p.Ring is not null && (p.Rift is null || ctx.Self.Tactics?.RingFinisher(ctx.Self.PhaseIdx) == true);
        action.Sub = twist ? (byte)1 : (byte)0;
        // 넘친 시간을 이어받아야 그림 한 장의 길이가 타수 경계에서도 같다.
        action.T = now - next;
        action.Hit = false;
        action.Target = EntityId.None;
        return ActionStatus.Running;
    }

    /// <summary>파장이 퍼지는 바닥 반지름. 전조도 이만큼만 들썩인다.</summary>
    public float RingRange => p.Ring?.Def.Range ?? 0f;

    /// <summary>파장으로 끝나는 3타인가.</summary>
    public static bool Rings(in ActionState a) => a is { Stage: 1, Count: Strikes, Sub: 1 };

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
            EnemyFx.Effect(ctx.World, p.Impact, RoyalStaff.Impact(self.Pos, self.Def.Scale, action.Dir), 46f, action.Dir);
            if (p.Shake is { } s) ctx.World.Presentation.Shake(new ShakeEvent(ctx.Tick, s.Px, s.Duration));
        }
        var victim = ctx.Decoy?.Id ?? ctx.World.Hero.Id;
        if (ctx.World.Projectiles.TryGet(action.Target, out var flying) && flying.HasHit(victim)) action.Hit = true;
        float body = ctx.Decoy is { } decoy ? decoy.Radius * .5f : ctx.World.Hero.Radius;
        var final = action.Count == Strikes;
        if (!action.Hit && RoyalStaff.Touches(self.Pos, self.Def.Scale, action.Dir, before, now, ctx.HeroPos, body)
            && ctx.World.Nav.ProjectileLineClear(self.Pos, ctx.HeroPos))
        {
            action.Hit = true;
            var damage = ctx.FinalDamage(p.Damage * (final ? Finisher : 1f));
            if (ctx.Decoy is { } golem) Weapons.SummonPattern.Hurt(ctx.World, golem, damage);
            else ctx.HitHero(damage, action.Dir, final ? 28f : 0f);
        }
        if (!final) Slice(ctx, ref action, before, now);
        if (final ? RoyalStaff.Lands(before, now) : RoyalStaff.Cuts(before, now)) Launch(ctx, ref action, final, victim);
    }

    // 지팡이에 이미 맞은 타의 날에는 다시 맞지 않는다.
    private void Slice(in EnemyCtx ctx, ref ActionState action, float before, float now)
    {
        if (p.ArcReach <= 0f) return;
        var self = ctx.Self;
        if (p.Slash is null && RoyalStaff.Cuts(before, now)) ctx.World.Presentation.Cue(new CueEvent(ctx.Tick, CueKind.StaffArc, self.Pos, self.Def, self.Id));
        float body = ctx.Decoy is { } decoy ? decoy.Radius * .5f : ctx.World.Hero.Radius;
        if (action.Hit || !RoyalStaff.Slashes(self.Pos, self.Def.Scale, action.Dir, before, now, ctx.HeroPos, body, p.ArcReach)
            || !ctx.World.Nav.ProjectileLineClear(self.Pos, ctx.HeroPos)) return;
        action.Hit = true;
        var damage = ctx.FinalDamage(p.Damage * p.WaveDamage);
        if (ctx.Decoy is { } golem) Weapons.SummonPattern.Hurt(ctx.World, golem, damage);
        else ctx.HitHero(damage, action.Dir, 0f);
    }

    /// <summary>왕에게서 이 자리까지 벽에 막히지 않고 가는 비율(0~1). 그림이 날을 벽에서 자를 때 쓴다.</summary>
    public static float Open(World world, Vector2 king, Vector2 end) => world.Nav.ProjectileLineClear(king, end) ? 1f
        : Vector2.Distance(king, Projectiles.ProjectilesSystem.LastClear(world.Nav, king, end)) / MathF.Max(1f, Vector2.Distance(king, end));

    private void Launch(in EnemyCtx ctx, ref ActionState action, bool final, EntityId victim)
    {
        bool ring = Rings(action);
        if ((ring ? p.Ring : final ? p.Rift : p.Slash) is not { } wave) return;
        var self = ctx.Self;
        var from = final ? RoyalStaff.Impact(self.Pos, self.Def.Scale, action.Dir) : RoyalStaff.Release(self.Pos, self.Def.Scale, action.Dir);
        var damage = ctx.FinalDamage(p.Damage * (final ? Finisher : 1f) * p.WaveDamage);
        var dir = action.Dir;
        if (final && !ring)
        {
            // 구슬은 겨눈 줄에서 조금 비켜 찍힌다. 균열이 상대가 선 거리에서 그 줄과 만나게 튼다.
            var meet = self.Pos + dir * MathF.Max(Vector2.Distance(self.Pos, ctx.HeroPos), RoyalStaff.Reach(dir) + 40f);
            dir = Vector2.Normalize(meet - from);
        }
        action.Target = ctx.World.Spawner.SpawnProjectile(new EnemyProjectileSpawn(wave.Def, from, dir, damage, self.Id, EntityId.Hero));
        EnemyShots.Cue(ctx, wave.Def);
        if (!ctx.World.Projectiles.TryGet(action.Target, out var flying)) return;
        // 지팡이에 이미 맞은 상대는 같은 타의 검기에 다시 맞지 않는다.
        if (action.Hit) flying.AddHit(victim);
        if (final && !ring && p.Brood is { } brood) RiftBrood.Hatch(ctx, brood, flying);
    }

    // 화면이 아니라 바닥에서 잰 각도로 돈다.
    internal static Vector2 Turn(Vector2 from, Vector2 to, float most)
    {
        var (a, b) = (MathF.Atan2(from.Y * 2f, from.X), MathF.Atan2(to.Y * 2f, to.X));
        float left = MathF.IEEERemainder(b - a, MathF.Tau);
        var (sin, cos) = MathF.SinCos(a + Math.Clamp(left, -most, most));
        return Vector2.Normalize(new Vector2(cos, sin * .5f));
    }
}
