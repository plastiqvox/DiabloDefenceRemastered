namespace DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

// 우두머리 접두사 부품 (2026-11-14 디아2식 정예·우두머리, 기획 9.3 — 번개 강화·흡혈·순간이동). 레지스트리 종류 EnemyBehavior.
// 불꽃 강화(죽음 폭발)·냉기 강화(죽음 서리 고리)는 기존 동작을 on_death 로 감싸고, 오라는 command_aura 를 쓴다(Data/affixes.json).

// ── spark_on_hurt ──────────────────────────────────────────────────

public sealed record SparkOnHurtParams
{
    public required DefRef<ProjectileDef> Projectile { get; init; }
    public int Count { get; init; } = 3;
    /// <summary>한 번 튄 뒤 다시 튀기까지(초). 주인공 무기가 초당 여러 번 맞히므로 꼭 둔다.</summary>
    public float Cooldown { get; init; } = 0.5f;
    /// <summary>기본 피해(없으면 그 적의 damage) — 등급·시간 배율을 거친다.</summary>
    public float? Damage { get; init; }
    public float Speed { get; init; }
}

/// <summary>
/// 번개 강화(기획 9.3, 디아2 "맞으면 전기 튐"): 맞을 때(쿨 지나면) 몸에서 사방으로 탄 <c>count</c> 개(첫 방향은 난수, 고르게 돌림 + 조금 흔듦).
/// 생성 금지를 지킨다(<see cref="EnemyShots.FireClear"/> — 주인공 발 48px 안이면 그 탄만 안 만듦).
/// </summary>
public sealed class SparkOnHurt(SparkOnHurtParams p) : IHurtHookPart
{
    public SparkOnHurtParams Params => p;

    public void OnHurt(in EnemyCtx ctx, ref PartSlot slot, in HitLanded hit)
    {
        if (slot.Cooldown > 0f || !p.Projectile.IsBound || hit.Applied <= 0) return;
        slot.Cooldown = p.Cooldown;
        var damage = ctx.FinalDamage(p.Damage);
        var n = Math.Max(1, p.Count);
        var start = ctx.Rng.Angle();
        for (var i = 0; i < n; i++)
        {
            var a = start + MathF.Tau * i / n + ctx.Rng.Range(-0.35f, 0.35f);
            EnemyShots.FireClear(ctx, p.Projectile.Def, ctx.Self.Pos, MathX.FromAngle(a), damage, sightGated: false, p.Speed, cue: i == 0, reactive: true);
        }
    }
}

// ── life_steal ─────────────────────────────────────────────────────

public sealed record LifeStealParams
{
    /// <summary>주인공에게 실제로 들어간 피해의 몇 배를 회복(1 = 100%).</summary>
    public float Pct { get; init; } = 1f;
}

/// <summary>흡혈(기획 9.3): 지난 틱 주인공에게 들어간 피해 × pct 만큼 회복(최대 체력까지). 근접·탄 모두(<c>HitLanded.Attacker</c> = 쏜 적).</summary>
public sealed class LifeSteal(LifeStealParams p) : IHitModifierPart
{
    public LifeStealParams Params => p;

    public void ModifyOutgoing(in EnemyCtx ctx, ref DamageRequest request) { }

    public void OnHitLanded(in EnemyCtx ctx, in HitLanded hit)
    {
        if (hit.Target != EntityId.Hero || hit.Applied <= 0) return;
        var self = ctx.Self;
        self.Hp = MathF.Min(self.MaxHp, self.Hp + hit.Applied * p.Pct);
    }
}

// ── teleport_ability ───────────────────────────────────────────────

public sealed record TeleportAbilityParams
{
    public float Cooldown { get; init; } = 7f;
    /// <summary>주인공 거리 [최소, 최대] 안일 때만(가까이 붙어 있으면 안 씀).</summary>
    public float[] RangeBand { get; init; } = [200f, 900f];
    /// <summary>순간이동 동작 매개변수(보스 <c>teleport</c> 와 같음 — 나타날 자리 예고 원 필수).</summary>
    public TeleportParams Teleport { get; init; } = new();
}

/// <summary>
/// 순간이동 접두사(기획 9.3, 디아2 Teleportation): 쿨이 지났고 주인공이 거리 띠 안이면 보스 순간이동(<see cref="Parts.Teleport"/>)을 독점 행동으로 —
/// 사라짐 → 주인공 둘레 min~max 자리 예고 원 → 나타남(그동안 무적). 패턴(클립) 없이 바로 시작한다.
/// </summary>
public sealed class TeleportAbility(TeleportAbilityParams p) : IAbilityPart
{
    private readonly Teleport _teleport = new(p.Teleport);

    public TeleportAbilityParams Params => p;

    public bool TryBegin(in EnemyCtx ctx, ref PartSlot slot, ref ActionState action)
    {
        if (slot.Cooldown > 0f || ctx.DistToHero < p.RangeBand[0] || ctx.DistToHero > p.RangeBand[1]) return false;
        slot.Cooldown = ctx.Cooldown(p.Cooldown);
        action.BeginTick = ctx.Tick;
        _teleport.Begin(ctx, ref action);
        return true;
    }

    public ActionStatus Tick(in EnemyCtx ctx, ref PartSlot slot, ref ActionState action) => _teleport.Tick(ctx, ref action);

    public void Interrupt(in EnemyCtx ctx, ref PartSlot slot, ref ActionState action, InterruptReason why) => _teleport.Interrupt(ctx, ref action);
}

// ── hostile_aura ───────────────────────────────────────────────────

public sealed record HostileAuraParams
{
    public float Radius { get; init; } = 220f;
    /// <summary>펄스 간격(초)·펄스 기본 피해(그 적의 damage 배율·버프를 거침, 0 이면 펄스 없음)·주인공 자리에 낼 이펙트.</summary>
    public float Interval { get; init; } = 1.5f;
    public float Damage { get; init; }
    public EffectRef? HitEffect { get; init; }
    /// <summary>참이면 반경 안 주인공을 늘 냉기 둔화(<c>rules.hero.chill</c> — 홀리 프리즈).</summary>
    public bool Chill { get; init; }
    /// <summary>반경 안 주인공의 방어를 이만큼 깎음(컨빅션).</summary>
    public float ArmorDown { get; init; }
}

/// <summary>
/// 주인공을 해치는 오라(2026-11-18 사용자 "오라 스킬은 유니크 몹들이 쓰는 걸로" — 디아2 성기사 오라): 반경 안에 주인공이 있으면
/// <c>interval</c> 마다 펄스 피해(홀리 파이어·홀리 쇼크), 늘 냉기 둔화(홀리 프리즈), 방어 감소(컨빅션). 펄스는 오라에 들어온 뒤 첫 간격이 지나야 — 들어오자마자 맞지 않게.
/// </summary>
public sealed class HostileAura(HostileAuraParams p) : IAuraPart
{
    public HostileAuraParams Params => p;

    public void Tick(in EnemyCtx ctx, ref PartSlot slot)
    {
        var w = ctx.World;
        var hero = w.Hero;
        if (hero.Dead || Vector2.DistanceSquared(hero.Pos, ctx.Self.Pos) > p.Radius * p.Radius)
        {
            slot.Timer = 0f;
            return;
        }
        if (p.Chill && w.Defs.Rules.Hero?.Chill is not null) hero.ChillTime = MathF.Max(hero.ChillTime, 0.25f);
        if (p.ArmorDown > 0f)
        {
            hero.AuraArmorDown = MathF.Max(hero.AuraArmorDown, p.ArmorDown);
            hero.AuraArmorTime = 0.25f;
        }
        if (p.Damage <= 0f) return;
        slot.Timer += World.Dt;
        if (slot.Timer < p.Interval) return;
        slot.Timer -= p.Interval;
        w.Damage.ToHero(ctx.Self.Id, ctx.FinalDamage(p.Damage));
        EnemyFx.Effect(w, p.HitEffect, hero.Pos, 0f);
    }
}

// ── thorns ─────────────────────────────────────────────────────────

public sealed record ThornsParams
{
    /// <summary>되돌려 주는 기본 피해(그 적의 damage 배율을 거침 — 주인공 무기 피해 비율이 아니라 고정: 한 방이 큰 주문에 죽지 않게).</summary>
    public float Damage { get; init; } = 4f;
    /// <summary>한 번 되돌린 뒤 다시까지(초) — 주인공 무기가 초당 여러 번 맞히므로 꼭 둔다.</summary>
    public float Cooldown { get; init; } = 0.6f;
    public EffectRef? HitEffect { get; init; }
}

/// <summary>손즈 오라(2026-11-18 유니크 오라): 이 적이 맞으면(쿨 지나면) 주인공에게 가시 피해를 되돌린다(거리 무관 — 원작처럼 때린 쪽이 다침).</summary>
public sealed class Thorns(ThornsParams p) : IHurtHookPart
{
    public ThornsParams Params => p;

    public void OnHurt(in EnemyCtx ctx, ref PartSlot slot, in HitLanded hit)
    {
        if (slot.Cooldown > 0f || hit.Applied <= 0 || ctx.World.Hero.Dead) return;
        slot.Cooldown = p.Cooldown;
        ctx.World.Damage.ToHero(ctx.Self.Id, ctx.FinalDamage(p.Damage), cause: DamageCause.Reflect);   // 되돌린 피해 — 어둠 속 기습으로 세지 않음(2026-11-21)
        EnemyFx.Effect(ctx.World, p.HitEffect, ctx.World.Hero.Pos, 0f);
    }
}
