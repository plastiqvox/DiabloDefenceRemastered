using DiabloDefenceRemastered.Core.Sim.Projectiles;

namespace DiabloDefenceRemastered.Core.Sim.Weapons;

/// <summary>
/// 발사 패턴 (설계서 5.3, 기획 13.2 — WP3 소유 형). 키 목록 선언이 13.2 표를 코드 한 곳에 둔다(<see cref="WeaponStats.Resolve"/> 가 읽음, 검사 13.5-2 도 이것).
/// 패턴 객체는 상태가 없다 — 칸 상태는 <see cref="WeaponSlot.Pattern"/> 에 있다.
/// </summary>
public interface IFirePattern
{
    string Id { get; }
    /// <summary>검증 13.5-2: 레벨 표 열 이름 = 이것뿐.</summary>
    IReadOnlyList<string> LevelKeys { get; }
    /// <summary>null(상시/없음)을 허용하는 열.</summary>
    IReadOnlyList<string> NullableKeys { get; }
    /// <summary><c>projectile_count</c> 가 더해지는 키.</summary>
    string? CountKey { get; }
    IReadOnlyList<string> DurationKeys { get; }

    /// <summary>쿨다운이 끝났을 때. 쏘지 않았으면(유도형의 대상 없음) false — 칸은 다음 틱에 다시 시도한다.</summary>
    bool Fire(World world, int slotIndex, ref WeaponSlot slot, in WeaponStats stats);

    /// <summary>매 틱(간격 발사의 남은 발·궤도 관리). 쿨다운과 상관없이 부른다.</summary>
    void Tick(World world, int slotIndex, ref WeaponSlot slot, in WeaponStats stats) { }

    /// <summary>켜져 있는 동안 쿨다운이 흐르지 않는 패턴(궤도 — "꺼진 뒤 쿨만큼 쉼").</summary>
    bool HoldsCooldownWhileActive => false;

    /// <summary>쓰면 한동안 이어지는 주문의 남은 시간 / 전체 시간(1 → 0). 이어지는 것이 없거나 꺼져 있거나 끝이 없으면(상시) 0. HUD 칸의 노란 테가 읽는다(<see cref="WeaponsSystem.ActiveRatio"/>).</summary>
    float ActiveRatio(World world, int slotIndex, in WeaponSlot slot, in WeaponStats stats) => 0f;
}

/// <summary>발사 패턴(homing·straight_explode·orbit·ricochet·fan·charged_bolt·nova·ground_pool·turret·meteor·spiral·curse·corpse_explosion·summon·stream·storm·ward·teleport·sentry·frost_shield·spark_shield·strike). 등록 이름 = <see cref="IFirePattern.Id"/>.</summary>
public static class FirePatterns
{
    public static readonly IReadOnlyList<IFirePattern> All =
    [
        new HomingPattern(), new StraightExplodePattern(), new OrbitPattern(), new RicochetPattern(), new FanPattern(), new FanPattern("charged_bolt", wander: true), new IceBoltPattern(), new GroundPoolPattern(), new TurretPattern(),
        new MeteorPattern(), new SpiralPattern(), new CursePattern(), new CorpseExplosionPattern(), new SummonPattern(), new StreamPattern(), new NovaPattern(), new StormPattern(), new WardPattern(), new TeleportPattern(), new SentryPattern(),
        new FrostShieldPattern(), new SparkShieldPattern(), new StrikePattern(),
    ];

    public static IFirePattern Get(string id)
    {
        foreach (var p in All)
            if (p.Id == id) return p;
        throw new KeyNotFoundException($"발사 패턴 '{id}' 가 없다");
    }

    public static bool TryGet(string? id, out IFirePattern pattern)
    {
        foreach (var p in All)
            if (p.Id == id) { pattern = p; return true; }
        pattern = null!;
        return false;
    }

    /// <summary>무기의 패턴(진화 무기는 재료 무기 것).</summary>
    public static IFirePattern Of(WeaponDef def) => Get(def.Pattern ?? def.BaseWeapon?.Def.Pattern ?? throw new InvalidOperationException($"무기 '{def.Id}' 에 패턴이 없다"));

    /// <summary>무기의 투사체(진화 덮어쓰기 → 자기 → 재료 무기).</summary>
    internal static ProjectileDef ProjectileOf(WeaponDef def) =>
        def.Override?.Projectile?.Def ?? def.Projectile?.Def ?? def.BaseWeapon?.Def.Projectile?.Def
        ?? throw new InvalidOperationException($"무기 '{def.Id}' 에 투사체가 없다");

    internal static ITargeting? TargetingOf(WeaponDef def) =>
        (def.Targeting ?? def.BaseWeapon?.Def.Targeting)?.Instance as ITargeting;

    /// <summary>칸의 남은 시간(<c>Pattern.Timer</c>)으로 재는 지속 비율. 꺼져 있거나 끝이 없으면(상시) 0.</summary>
    internal static float TimerRatio(in WeaponSlot slot, float total) =>
        slot.Pattern.Active && total > 0f && !float.IsPositiveInfinity(total) ? slot.Pattern.Timer / total : 0f;

    internal static Vector2 Dir(Vector2 from, Vector2 to, Vector2 fallback)
    {
        var d = to - from;
        return d.LengthSquared() > 1e-6f ? Vector2.Normalize(d) : fallback.LengthSquared() > 1e-6f ? Vector2.Normalize(fallback) : new Vector2(0, 1);
    }

    /// <summary>발사 방향을 등각 바닥 면으로 되돌리고, 전투 난수와 독립된 전기 흔들림을 고정한다.</summary>
    internal static void SetWander(World world, Projectile p, Vector2 direction, float angle)
    {
        p.WanderHeading = MathF.Atan2(direction.Y * 2f, direction.X);
        p.WanderAngle = angle;
        p.WanderSeed = StableHash.Of(StableHash.Of(world.Seed), (uint)world.Tick, (uint)p.Id.Slot, (uint)p.Id.Gen);
    }
}

/// <summary>유도(본 스피릿 등): 대상이 없으면 쏘지 않고 대기. 여러 발은 <c>base.burst_interval</c> 간격.</summary>
internal sealed class HomingPattern : IFirePattern
{
    public string Id => "homing";
    public IReadOnlyList<string> LevelKeys { get; } = ["damage", "cooldown", "count", "pierce", "speed"];
    public IReadOnlyList<string> NullableKeys { get; } = [];
    public string? CountKey => "count";
    public IReadOnlyList<string> DurationKeys { get; } = [];

    public bool Fire(World world, int slotIndex, ref WeaponSlot slot, in WeaponStats stats)
    {
        if (!Shoot(world, slotIndex, ref slot, stats, 0)) return false;
        slot.Pattern.Counter = 1;
        slot.Pattern.BurstLeft = stats.Count - 1;
        slot.Pattern.BurstTimer = stats.BurstInterval;
        // 간격 0 이면 한 번에 모두
        while (slot.Pattern.BurstLeft > 0 && stats.BurstInterval <= 0f) Next(world, slotIndex, ref slot, stats);
        return true;
    }

    public void Tick(World world, int slotIndex, ref WeaponSlot slot, in WeaponStats stats)
    {
        if (slot.Pattern.BurstLeft <= 0) return;
        slot.Pattern.BurstTimer -= World.Dt;
        while (slot.Pattern.BurstLeft > 0 && slot.Pattern.BurstTimer <= 1e-5f)
        {
            Next(world, slotIndex, ref slot, stats);
            slot.Pattern.BurstTimer += stats.BurstInterval;
        }
    }

    private static void Next(World world, int slotIndex, ref WeaponSlot slot, in WeaponStats stats)
    {
        Shoot(world, slotIndex, ref slot, stats, slot.Pattern.Counter);   // 대상이 없으면 그 발은 버린다
        slot.Pattern.Counter++;
        slot.Pattern.BurstLeft--;
    }

    private static bool Shoot(World world, int slotIndex, ref WeaponSlot slot, in WeaponStats stats, int shot)
    {
        var def = slot.Def!;
        var aim = FirePatterns.TargetingOf(def);
        var origin = world.Hero.Pos;
        if (aim is null || aim.Aim(world, origin, shot, out var point, out var target) != AimResult.Target) return false;
        var dir = FirePatterns.Dir(origin, point, world.Hero.Facing);
        var p = HeroShots.Spawn(world, slotIndex, def, stats, origin, dir, stats.Speed);
        p.Motion = MotionKind.Homing;
        p.Target = target;
        p.TurnRate = stats.TurnRate * (MathF.PI / 180f);
        p.PierceLeft = stats.Pierce;
        return true;
    }
}

/// <summary>직선 + 폭발(파이어볼): 맞거나 사거리 끝에서 반경 안 모든 적(처음 맞은 적 포함, 한 번씩). 대상이 없으면 바라보는 방향.</summary>
internal sealed class StraightExplodePattern : IFirePattern
{
    public string Id => "straight_explode";
    public IReadOnlyList<string> LevelKeys { get; } = ["damage", "radius", "cooldown", "count"];
    public IReadOnlyList<string> NullableKeys { get; } = [];
    public string? CountKey => "count";
    public IReadOnlyList<string> DurationKeys { get; } = [];

    public bool Fire(World world, int slotIndex, ref WeaponSlot slot, in WeaponStats stats)
    {
        var def = slot.Def!;
        var aim = FirePatterns.TargetingOf(def);
        var origin = world.Hero.Pos;
        var repeat = def.Base.GetValueOrDefault("repeat_damage_mul", 1f);
        HashSet<EntityId>? hits = stats.Count > 1 && repeat < 1f ? [] : null;
        for (var i = 0; i < stats.Count; i++)
        {
            var point = Targetings.FacingPoint(world, origin, 1f);
            var target = EntityId.None;
            aim?.Aim(world, origin, i, out point, out target);
            var dir = FirePatterns.Dir(origin, point, world.Hero.Facing);
            var p = HeroShots.Spawn(world, slotIndex, def, stats, origin, dir, stats.Speed);
            p.Motion = MotionKind.Straight;
            p.PierceLeft = 1;
            p.ExplodeRadius = stats.Radius;
            p.ExplodeDamage = stats.Damage;
            p.ExplosionHits = hits;
            p.RepeatDamageMul = repeat;
            if (stats.Range > 0f) p.RangeLeft = stats.Range;
            if (p.Def.Id == "pj_ice_blast")
                IceBurst.Launch(p, target, point);
        }
        return stats.Count > 0;
    }
}

/// <summary>
/// 지연 낙하(2026-11-17 디아2 메테오): 조준 자리에 맞히지 않는 표시 투사체를 두고 <c>lifetime</c> 초 뒤 그 자리에서 폭발(반경 <c>radius</c>, + 무기 <c>on_explode</c> — 불 장판).
/// 떨어지는 돌은 투사체 정의 <c>fall</c> 로 그리기만.
/// </summary>
internal sealed class MeteorPattern : IFirePattern
{
    public string Id => "meteor";
    public IReadOnlyList<string> LevelKeys { get; } = ["damage", "radius", "cooldown", "count"];
    public IReadOnlyList<string> NullableKeys { get; } = [];
    public string? CountKey => "count";
    public IReadOnlyList<string> DurationKeys { get; } = [];

    public bool Fire(World world, int slotIndex, ref WeaponSlot slot, in WeaponStats stats)
    {
        var def = slot.Def!;
        var aim = FirePatterns.TargetingOf(def);
        var origin = world.Hero.Pos;
        for (var i = 0; i < stats.Count; i++)
        {
            var point = Targetings.FacingPoint(world, origin, 1f);
            aim?.Aim(world, origin, i, out point, out _);
            var p = HeroShots.Spawn(world, slotIndex, def, stats with { Lifetime = MathF.Max(World.Dt, stats.Lifetime > 0f ? stats.Lifetime : 1f) }, point, new Vector2(0f, 1f), 0f);
            p.Motion = MotionKind.Straight;
            p.NoHit = true;
            p.RangeLeft = float.PositiveInfinity;
            p.ExplodeRadius = stats.Radius;
            p.ExplodeDamage = stats.Damage;
        }
        return stats.Count > 0;
    }
}

/// <summary>
/// 저주(2026-11-18 네크로맨서): 조준 자리 반경 <c>radius</c> 안 적 모두에게 <c>duration</c> 초(한 번에 하나 — 새 저주가 덮음). 효과는 무기 <c>base</c> —
/// <c>amp_pct</c>(받는 피해 +)·<c>weaken_pct</c>(주는 피해 −)·<c>resist_down</c>(불·번개·냉기 저항 −)·<c>slow_pct</c>(둔화). 머리 위 그림 = 무기 <c>effect</c>.
/// 피해는 없다. 걸 적이 없어도 쏜 것으로 친다(마나·쿨을 씀).
/// </summary>
internal sealed class CursePattern : IFirePattern
{
    public string Id => "curse";
    public IReadOnlyList<string> LevelKeys { get; } = ["radius", "duration", "cooldown"];
    public IReadOnlyList<string> NullableKeys { get; } = [];
    public string? CountKey => null;
    public IReadOnlyList<string> DurationKeys { get; } = ["duration"];

    public bool Fire(World world, int slotIndex, ref WeaponSlot slot, in WeaponStats stats)
    {
        var def = slot.Def!;
        var aim = FirePatterns.TargetingOf(def);
        var origin = world.Hero.Pos;
        var point = Targetings.FacingPoint(world, origin, 1f);
        aim?.Aim(world, origin, 0, out point, out _);
        float B(string k) => def.Base.GetValueOrDefault(k, 0f);
        var buf = world.Combat.Query;
        var n = Math.Min(world.Spatial.Query(point, stats.Radius + Projectiles.ProjectilesSystem.MaxEnemyRadius, buf), buf.Length);
        for (var k = 0; k < n; k++)
        {
            var e = world.Enemies[buf[k]];
            if (!e.IsTargetable || Vector2.Distance(e.Pos, point) > stats.Radius + e.Radius) continue;
            Elements.Curse(world, e, stats.Duration, B("amp_pct"), B("weaken_pct"), B("resist_down"), B("slow_pct"), def.Effect?.Effect.Def);
        }
        return true;
    }
}

/// <summary>
/// 시체 폭발(2026-11-18 네크로맨서 — 코프스·포이즌 익스플로전): 조준 자리(<c>cast_range</c> 가 있으면 주인공에서 그 거리 안으로 당김 — 2026-11-25)에서 <c>corpse_range</c>(기본 160) 안 가장 가까운 시체(<c>CombatState.Corpses</c>)를 터뜨려
/// 반경 <c>radius</c> 안 적 모두에게 <c>damage</c> + 시체 최대 체력 × <c>corpse_pct</c>(원소는 무기 — 독이면 대부분 독 틱). 터짐 그림 = 무기 <c>effect</c>.
/// 시체가 없으면 못 쏨(마나·쿨을 돌려줌).
/// </summary>
internal sealed class CorpseExplosionPattern : IFirePattern
{
    public string Id => "corpse_explosion";
    public IReadOnlyList<string> LevelKeys { get; } = ["damage", "radius", "cooldown"];
    public IReadOnlyList<string> NullableKeys { get; } = [];
    public string? CountKey => null;
    public IReadOnlyList<string> DurationKeys { get; } = [];

    /// <summary>독 구름(<c>base.cloud</c>) 틱 간격(초).</summary>
    public const float CloudTick = 0.5f;

    public bool Fire(World world, int slotIndex, ref WeaponSlot slot, in WeaponStats stats)
    {
        var def = slot.Def!;
        var aim = FirePatterns.TargetingOf(def);
        var origin = world.Hero.Pos;
        var point = Targetings.FacingPoint(world, origin, 1f);
        aim?.Aim(world, origin, 0, out point, out _);
        // 시전 거리(2026-11-25 사용자 "시폭 계열 화력이 너무 좋다 — 사거리 너프"): 잡은 대상은 멀어도 잡혀 있어(locked) 그 자리를 주인공에서 base.cast_range 안으로 당긴다
        if (def.Base.TryGetValue("cast_range", out var castRange) && Vector2.Distance(origin, point) > castRange)
            point = origin + FirePatterns.Dir(origin, point, world.Hero.Facing) * castRange;
        var corpses = world.Combat.Corpses;
        var range = def.Base.GetValueOrDefault("corpse_range", 160f);
        var best = -1;
        var bestD = range * range;
        for (var i = 0; i < corpses.Count; i++)
        {
            var d = Vector2.DistanceSquared(corpses[i].Pos, point);
            if (d <= bestD) { bestD = d; best = i; }
        }
        if (best < 0) return false;
        var (pos, maxHp) = corpses[best];
        corpses.RemoveAt(best);
        var amount = stats.Damage + maxHp * def.Base.GetValueOrDefault("corpse_pct", 0f);
        // 독 구름(2026-11-18 사용자 "포이즌 익스플로전은 시체에서 독을 발생시켜 독 데미지로 죽이는 건데 시체 폭발처럼 데미지가 들어감"):
        // base.cloud 초가 있으면 바로 꽂지 않고 그 자리에 구름 장판 — CloudTick 마다 안의 적에게 원소 피해(독이면 맞는 순간 조금 + 독 틱을 새로 걸음).
        // 틱 하나 = 구름 안에 끝까지 선 적의 합이 예전 한 방(amount)과 같게: 틱 수 × 즉시 몫 + (구름 + 독 시간) × 독 몫 / 독 시간
        var cloud = def.Base.GetValueOrDefault("cloud", 0f);
        if (cloud > 0f)
        {
            var ticks = MathF.Max(1f, cloud / CloudTick);
            var per = amount / (ticks * Elements.PoisonInstant + (cloud + Elements.PoisonTime) * Elements.PoisonShare / Elements.PoisonTime);
            HeroShots.Pool(world, slotIndex, def.Effect, pos, stats.Radius, cloud, CloudTick, per, stats.DamagePct);
            return true;
        }
        var buf = world.Combat.Query;
        var n = Math.Min(world.Spatial.Query(pos, stats.Radius + Projectiles.ProjectilesSystem.MaxEnemyRadius, buf), buf.Length);
        for (var k = 0; k < n; k++)
        {
            var e = world.Enemies[buf[k]];
            if (!e.IsTargetable || Vector2.Distance(e.Pos, pos) > stats.Radius + e.Radius) continue;
            var dir = e.Pos - pos;
            world.Damage.ToEnemy(e.Id, amount, stats.DamagePct, stats.CritChance, (sbyte)slotIndex,
                                 dir.LengthSquared() > 1e-6f ? Vector2.Normalize(dir) : new Vector2(0f, 1f), stats.Knockback);
        }
        if (def.Effect is { } fx) Combat.CombatFx.Effect(world, fx, pos, stats.Radius, default);
        return true;
    }
}

/// <summary>
/// 소환(2026-11-18 네크로맨서 골렘 — 사용자 "골렘만 만들자"): 주인공 앞에 쫓는 투사체 하나(<see cref="MotionKind.Chase"/>)를 <c>duration</c> 초 — 가까운 적에게 걸어가
/// 붙어서 반경 안 적 모두를 <c>hit_interval</c> 초마다 <c>damage</c>. 같은 무기 칸의 앞 소환수는 지운다(한 마리). 적은 소환수를 공격하지 않는다(아군 엔티티가 아님).
/// </summary>
internal sealed class SummonPattern : IFirePattern
{
    public string Id => "summon";
    public IReadOnlyList<string> LevelKeys { get; } = ["damage", "duration", "cooldown"];
    public IReadOnlyList<string> NullableKeys { get; } = [];
    public string? CountKey => null;
    public IReadOnlyList<string> DurationKeys { get; } = ["duration"];

    public bool Fire(World world, int slotIndex, ref WeaponSlot slot, in WeaponStats stats)
    {
        var def = slot.Def!;
        var store = world.Projectiles;
        for (var i = store.Count - 1; i >= 0; i--)
            if (!store[i].Removed && store[i].Motion == MotionKind.Chase && store[i].WeaponSlot == slotIndex) store.RemoveAt(i);
        var hero = world.Hero;
        var facing = hero.Facing.LengthSquared() > 1e-6f ? Vector2.Normalize(hero.Facing) : new Vector2(0f, 1f);
        var p = HeroShots.Spawn(world, slotIndex, def, stats with { Lifetime = MathF.Max(1f, stats.Duration) }, hero.Pos + facing * 40f, facing, stats.Speed);
        p.Motion = MotionKind.Chase;
        p.RangeLeft = float.PositiveInfinity;
        p.PierceLeft = int.MaxValue;
        p.HitInterval = stats.HitInterval;
        p.Vel = facing * 1e-2f;
        // 체력·도발(2026-11-18 "골렘 정식 아군화"): base.hp × (1 + 0.2 × (레벨 − 1)), 적이 노리는 대상
        p.SummonHp = p.SummonHpMax = def.Base.GetValueOrDefault("hp", 0f) * (1f + 0.2f * (slot.Level - 1));
        if (p.SummonHp > 0f) world.Combat.Decoy = p;
        return true;
    }

    /// <summary>
    /// 골렘이 맞음(2026-11-18 정식 아군): 적 근접(<c>EnemyCtx.HitHero</c>)·적 탄(<c>ProjectilesSystem</c>) 둘 다 여기로. 체력이 0 이하면 지우고 도발을 끈다.
    /// 피해 = 요청 그대로(주인공 쪽 방어·막기·약화 저주는 거치지 않음).
    /// </summary>
    internal static void Hurt(World world, Projectile golem, float amount)
    {
        golem.SummonHp -= amount;
        if (golem.SummonHp > 0f) return;
        world.Projectiles.Remove(golem.Id);
        if (ReferenceEquals(world.Combat.Decoy, golem)) world.Combat.Decoy = null;
    }
}

/// <summary>
/// 나선(2026-11-17 디아2 블레스드 해머): 쏜 자리를 중심으로 <c>count</c> 개가 같은 간격에서 시작해 <c>rotation</c>°/초로 돌며 반경이 <c>speed</c> px/초로 커진다.
/// 장애물을 지나고(투사체 정의 blocked_by_obstacles 거짓), 관통하며 같은 적은 한 번, <c>lifetime</c> 초 뒤 끝.
/// </summary>
internal sealed class SpiralPattern : IFirePattern
{
    public string Id => "spiral";
    public IReadOnlyList<string> LevelKeys { get; } = ["damage", "count", "cooldown"];
    public IReadOnlyList<string> NullableKeys { get; } = [];
    public string? CountKey => "count";
    public IReadOnlyList<string> DurationKeys { get; } = [];

    public bool Fire(World world, int slotIndex, ref WeaponSlot slot, in WeaponStats stats)
    {
        var def = slot.Def!;
        var origin = world.Hero.Pos;
        var facing = world.Hero.Facing.LengthSquared() > 1e-6f ? world.Hero.Facing : new Vector2(0f, 1f);
        var start = MathF.Atan2(facing.Y, facing.X);
        for (var i = 0; i < stats.Count; i++)
        {
            var p = HeroShots.Spawn(world, slotIndex, def, stats with { Lifetime = stats.Lifetime > 0f ? stats.Lifetime : 2f }, origin, facing, stats.Speed);
            p.Motion = MotionKind.Spiral;
            p.SpiralCenter = origin;
            p.OrbitAngle = start + MathF.Tau * i / Math.Max(1, stats.Count);
            p.OrbitRadius = 8f;
            p.AngularSpeed = stats.Rotation * MathX.DegToRad;
            p.RadialSpeed = stats.Speed;
            p.PierceLeft = int.MaxValue;
            p.RangeLeft = float.PositiveInfinity;
            ProjectileMotion.PlaceOrbit(p, origin);
            p.PrevPos = p.Pos;
        }
        return stats.Count > 0;
    }
}

/// <summary>
/// 회전(비전 구체): 켜지면 N 개가 같은 간격으로 주인공 둘레를 돈다. 지속이 끝나면 지우고 쿨만큼 쉰다(켜진 동안 쿨이 흐르지 않음).
/// 상시(지속 null)면 끄지 않고 다시 쏘지 않는다. 주문 레벨이 바뀌어 수·반경이 달라지면 그 자리에서 다시 띄운다(같은 각에서).
/// </summary>
internal sealed class OrbitPattern : IFirePattern
{
    public string Id => "orbit";
    public IReadOnlyList<string> LevelKeys { get; } = ["damage", "count", "orbit_radius", "duration", "cooldown"];
    public IReadOnlyList<string> NullableKeys { get; } = ["duration", "cooldown"];
    public string? CountKey => "count";
    public IReadOnlyList<string> DurationKeys { get; } = ["duration"];
    public bool HoldsCooldownWhileActive => true;
    public float ActiveRatio(World world, int slotIndex, in WeaponSlot slot, in WeaponStats stats) => FirePatterns.TimerRatio(slot, stats.Duration);

    public bool Fire(World world, int slotIndex, ref WeaponSlot slot, in WeaponStats stats)
    {
        slot.Pattern.Active = true;
        slot.Pattern.Timer = stats.Duration;
        Spawn(world, slotIndex, ref slot, stats);
        return true;
    }

    public void Tick(World world, int slotIndex, ref WeaponSlot slot, in WeaponStats stats)
    {
        if (!slot.Pattern.Active) return;
        slot.Pattern.Angle += stats.Rotation * (MathF.PI / 180f) * World.Dt;
        if (stats.Permanent) slot.Pattern.Timer = float.PositiveInfinity;
        else
        {
            if (float.IsPositiveInfinity(slot.Pattern.Timer)) slot.Pattern.Timer = stats.Duration;   // 상시였다가 바뀐 경우는 없지만 지킴
            slot.Pattern.Timer -= World.Dt;
            if (slot.Pattern.Timer <= 1e-5f)
            {
                Clear(world, slotIndex);
                slot.Pattern.Active = false;
                slot.Cooldown = stats.HasCooldown ? stats.Cooldown : 0f;
                return;
            }
        }
        var (count, radius) = Orbs(world, slotIndex);
        if (count != stats.Count || radius != stats.OrbitRadius) Spawn(world, slotIndex, ref slot, stats);
    }

    /// <summary>이 칸이 지금 띄운 구체 수·반경(주문 레벨이 바뀌었는지 보려고 — 칸 상태에 필드를 더하지 않는다).</summary>
    private static (int Count, float Radius) Orbs(World world, int slotIndex)
    {
        var n = 0;
        var r = 0f;
        foreach (var p in world.Projectiles.Items)
        {
            if (p.Removed || p.Faction != Faction.Hero || p.Motion != MotionKind.Orbit || p.WeaponSlot != slotIndex) continue;
            n++;
            r = p.OrbitRadius;
        }
        return (n, r);
    }

    private static void Spawn(World world, int slotIndex, ref WeaponSlot slot, in WeaponStats stats)
    {
        Clear(world, slotIndex);
        var def = slot.Def!;
        var n = Math.Max(0, stats.Count);
        var w = stats.Rotation * (MathF.PI / 180f);
        for (var i = 0; i < n; i++)
        {
            var angle = slot.Pattern.Angle + MathF.Tau * i / n;
            var p = HeroShots.Spawn(world, slotIndex, def, stats, world.Hero.Pos, Vector2.UnitX, 0f);
            p.Motion = MotionKind.Orbit;
            p.OrbitAngle = angle;
            p.OrbitRadius = stats.OrbitRadius;
            p.AngularSpeed = w;
            p.HitInterval = stats.HitInterval;
            p.PierceLeft = int.MaxValue;
            p.TimeLeft = p.Duration = float.PositiveInfinity;
            ProjectileMotion.PlaceOrbit(p, world.Hero.Pos);
        }
    }

    /// <summary>이 칸의 구체를 지운다.</summary>
    private static void Clear(World world, int slotIndex)
    {
        var projectiles = world.Projectiles;
        for (var i = 0; i < projectiles.Count; i++)
        {
            var p = projectiles[i];
            if (!p.Removed && p.Faction == Faction.Hero && p.Motion == MotionKind.Orbit && p.WeaponSlot == slotIndex) projectiles.RemoveAt(i);
        }
    }
}

/// <summary>튕김(유령 화살): 맞으면 근처(<c>base.bounce_range</c>, 기본 200) 다른 적에게. 대상이 없으면 바라보는 방향.</summary>
internal sealed class RicochetPattern : IFirePattern
{
    public string Id => "ricochet";
    public IReadOnlyList<string> LevelKeys { get; } = ["damage", "bounces", "cooldown", "count"];
    public IReadOnlyList<string> NullableKeys { get; } = [];
    public string? CountKey => "count";
    public IReadOnlyList<string> DurationKeys { get; } = [];

    public bool Fire(World world, int slotIndex, ref WeaponSlot slot, in WeaponStats stats)
    {
        var def = slot.Def!;
        var aim = FirePatterns.TargetingOf(def);
        var origin = world.Hero.Pos;
        for (var i = 0; i < stats.Count; i++)
        {
            var point = Targetings.FacingPoint(world, origin, 1f);
            var target = EntityId.None;
            aim?.Aim(world, origin, i, out point, out target);
            var direction = FirePatterns.Dir(origin, point, world.Hero.Facing);
            var p = HeroShots.Spawn(world, slotIndex, def, stats, origin, direction, stats.Speed);
            p.Motion = MotionKind.Ricochet;
            var wanderAngle = def.Base.GetValueOrDefault("wander_angle", 0f);
            if (wanderAngle > 0f) FirePatterns.SetWander(world, p, direction, wanderAngle);
            p.Target = target;
            p.PierceLeft = 1;
            p.BouncesLeft = stats.Bounces;
            p.BounceRange = stats.BounceRange;
        }
        return stats.Count > 0;
    }
}

/// <summary>지면으로 퍼지는 노바 한 겹. 발 수·관통 수 대신 한 방전이 적마다 한 번 명중한다.</summary>
internal sealed class NovaPattern : IFirePattern
{
    public string Id => "nova";
    public IReadOnlyList<string> LevelKeys { get; } = ["damage", "cooldown"];
    public IReadOnlyList<string> NullableKeys { get; } = [];
    public string? CountKey => null;
    public IReadOnlyList<string> DurationKeys { get; } = [];

    public bool Fire(World world, int slotIndex, ref WeaponSlot slot, in WeaponStats stats)
    {
        var range = Math.Max(1f, stats.Radius);
        var speed = Math.Max(1f, stats.Speed);
        var p = HeroShots.Spawn(world, slotIndex, slot.Def!, stats, world.Hero.Pos, Vector2.Zero, speed);
        p.Motion = MotionKind.NovaRing;
        p.NovaRadius = p.NovaPreviousRadius = 0f;
        (p.NovaHits ??= []).Clear();
        p.RangeLeft = range;
        p.TimeLeft = p.Duration = range / speed;
        return true;
    }
}

/// <summary>각 화살은 발사 직전까지 표시된 표적을 조준하고 발사한 뒤에는 직진한다.</summary>
internal sealed class IceBoltPattern : IFirePattern
{
    public string Id => "ice_volley";
    public IReadOnlyList<string> LevelKeys { get; } = ["damage", "count", "pierce", "cooldown"];
    public IReadOnlyList<string> NullableKeys { get; } = [];
    public string? CountKey => "count";
    public IReadOnlyList<string> DurationKeys { get; } = [];

    public bool Fire(World world, int slotIndex, ref WeaponSlot slot, in WeaponStats stats)
    {
        var def = slot.Def!;
        var halfWidth = 18f + 6f * (stats.Count - 2);
        var dir = Aim(world, stats.Range);
        for (var i = 0; i < stats.Count; i++)
        {
            var p = HeroShots.Spawn(world, slotIndex, def, stats, world.Hero.Pos, dir, stats.Speed);
            p.Motion = MotionKind.HoverBolt;
            p.BoltOffset = stats.Count == 1 ? 0f : halfWidth * (2f * i / (stats.Count - 1) - 1f);
            p.BoltDelay = def.Base["launch_delay"] + i * def.Base["launch_interval"];
            p.PierceLeft = stats.Pierce;
        }
        return stats.Count > 0;
    }

    private static Vector2 Aim(World world, float range)
    {
        var hero = world.Hero;
        // TargetLockSystem이 고정 대상 → 예비 표적 순으로 고른다. 표시된 대상이 없으면 정면으로 쏜다.
        if (Targetings.Locked(world, hero.Pos, range) is { } target)
            return FirePatterns.Dir(hero.Pos, target.Pos, hero.Facing);
        return MathX.NormalizeOr(hero.Facing, Vector2.UnitY);
    }

    public static bool Waiting(World world, Projectile p)
    {
        var origin = world.Hero.Pos;
        // 대기 중 속도는 그림의 조준 방향으로만 쓴다. 각 발을 중앙으로 모아 상하로 쏠 때도 정면의 적을 맞힌다.
        p.Vel = Aim(world, p.RangeLeft) * p.Speed;
        var spread = Math.Min(1f, p.Age / 0.2f) * Math.Clamp((p.BoltDelay - p.Age) / 0.1f, 0f, 1f);
        var to = origin + new Vector2(p.BoltOffset * spread, 0f);
        // 벽 너머에 화살을 놓지 않는다. 이동·대시한 거리는 비행 거리나 충돌에 포함하지 않는다.
        p.Pos = world.Nav is { } nav && !nav.ProjectileLineClear(origin, to) ? origin : to;
        if (p.Age + 1e-5f < p.BoltDelay) return true;

        p.PrevPos = p.Pos = origin;
        p.Motion = MotionKind.Straight;
        world.Presentation.Cue(new CueEvent(world.Tick, CueKind.ProjectileReleased, origin, p.Def));
        return false;
    }
}

/// <summary>부채꼴 관통: 바라보는 방향으로 spread 안에 같은 간격으로 발사한다.</summary>
internal sealed class FanPattern(string id = "fan", bool wander = false) : IFirePattern
{
    public string Id => id;
    public IReadOnlyList<string> LevelKeys { get; } = ["damage", "count", "pierce", "cooldown", "spread"];
    public IReadOnlyList<string> NullableKeys { get; } = [];
    public string? CountKey => "count";
    public IReadOnlyList<string> DurationKeys { get; } = [];

    public bool Fire(World world, int slotIndex, ref WeaponSlot slot, in WeaponStats stats)
    {
        var def = slot.Def!;
        var aim = FirePatterns.TargetingOf(def);
        var origin = world.Hero.Pos;
        var point = Targetings.FacingPoint(world, origin, 1f);
        var aimed = aim?.Aim(world, origin, 0, out point, out _) == AimResult.Target;
        // 프로즌 오브는 발사 순간의 표적 거리에서 터진다. 허공에 쏘면 최대 사거리까지 간다.
        var range = stats.Range;
        if (aimed && def.Base.TryGetValue("burst_min_range", out var minRange))
            range = Math.Clamp(Vector2.Distance(origin, point), minRange, stats.Range);
        var center = FirePatterns.Dir(origin, point, world.Hero.Facing);
        var baseAngle = MathF.Atan2(center.Y, center.X);
        var spread = stats.Spread * (MathF.PI / 180f);
        var n = stats.Count;
        var wanderAngle = def.Base.GetValueOrDefault("wander_angle", wander ? 65f : 0f);
        for (var i = 0; i < n; i++)
        {
            var a = n <= 1 ? baseAngle : baseAngle - spread / 2f + spread * i / (n - 1);
            var direction = new Vector2(MathF.Cos(a), MathF.Sin(a));
            var p = HeroShots.Spawn(world, slotIndex, def, stats, origin, direction, stats.Speed);
            p.Motion = wanderAngle > 0f ? MotionKind.Wander : MotionKind.Straight;
            if (wanderAngle > 0f) FirePatterns.SetWander(world, p, direction, wanderAngle);
            p.PierceLeft = stats.Pierce;
            if (range > 0f) p.RangeLeft = range;
        }
        return n > 0;
    }
}

/// <summary>
/// 화염 줄기(2026-11-29 사용자 "디아2 방식의 인페르노로"): 디아2 인페르노처럼 불길을 줄줄이 뿜는다 — 쏠 때 한 발, 그 뒤 <c>base.burst_interval</c> 마다 한 발씩 모두 <c>count</c> 발.
/// 발마다 그 순간 주인공 자리에서 다시 조준하고(대상이 없으면 바라보는 쪽 — 걸으며 뿜으면 줄기가 따라 움직임), <c>spread</c>(도) 안에서 결정적으로 흔들려 줄기가 일렁인다.
/// 직선·관통, 사거리 <c>base.range</c>.
/// </summary>
internal sealed class StreamPattern : IFirePattern
{
    public string Id => "stream";
    public IReadOnlyList<string> LevelKeys { get; } = ["damage", "count", "pierce", "cooldown", "spread"];
    public IReadOnlyList<string> NullableKeys { get; } = [];
    public string? CountKey => "count";
    public IReadOnlyList<string> DurationKeys { get; } = [];

    public bool Fire(World world, int slotIndex, ref WeaponSlot slot, in WeaponStats stats)
    {
        if (stats.Count <= 0) return false;
        Shoot(world, slotIndex, slot.Def!, stats, 0);
        slot.Pattern.Counter = 1;
        slot.Pattern.BurstLeft = stats.Count - 1;
        slot.Pattern.BurstTimer = stats.BurstInterval;
        while (slot.Pattern.BurstLeft > 0 && stats.BurstInterval <= 0f) Next(world, slotIndex, ref slot, stats);
        return true;
    }

    public void Tick(World world, int slotIndex, ref WeaponSlot slot, in WeaponStats stats)
    {
        if (stats.Channel)
        {
            if (slot.Pattern.Active && world.Hero.ChannelSlot == slotIndex) Channel(world, slotIndex, ref slot, stats);
            return;
        }
        if (slot.Pattern.BurstLeft <= 0) return;
        slot.Pattern.BurstTimer -= World.Dt;
        while (slot.Pattern.BurstLeft > 0 && slot.Pattern.BurstTimer <= 1e-5f)
        {
            Next(world, slotIndex, ref slot, stats);
            slot.Pattern.BurstTimer += stats.BurstInterval;
        }
    }

    /// <summary>
    /// 채널(2026-12-02 사용자 "키를 누르는 동안 발사, 이동 가능, 한쪽 방향만 말고 — 아우렐리온 솔처럼"): 키를 누르는 동안(멈춤은 <c>WeaponsSystem</c>)
    /// <c>burst_interval</c> 마다 한 발. 줄기 방향(<c>Pattern.Angle</c>)은 원하는 쪽으로 <c>turn_rate</c>(도/초)만큼씩 돈다 —
    /// 원하는 쪽 = 조준 입력(오른쪽 스틱·자동 조작) → 이동 방향 → 잡은 대상(사거리 1.3배 안) → 그대로.
    /// </summary>
    private static void Channel(World world, int slotIndex, ref WeaponSlot slot, in WeaponStats stats)
    {
        var hero = world.Hero;
        var cmd = world.Command;
        Vector2? want = null;
        if (cmd.Aim.LengthSquared() > 0.01f) want = cmd.Aim;
        else if (cmd.Move.LengthSquared() > 0.01f) want = cmd.Move;
        else if (world.Enemies.Get(hero.TargetId) is { IsTargetable: true } e
                 && Vector2.DistanceSquared(e.Pos, hero.Pos) <= MathF.Pow(MathF.Max(stats.Range, 1f) * 1.3f, 2f)
                 && Vector2.DistanceSquared(e.Pos, hero.Pos) > 1f)
            want = e.Pos - hero.Pos;
        if (want is { } dir)
        {
            var target = MathF.Atan2(dir.Y, dir.X);
            var diff = MathF.IEEERemainder(target - slot.Pattern.Angle, MathF.Tau);
            var step = (stats.TurnRate > 0f ? stats.TurnRate : 360f) * (MathF.PI / 180f) * World.Dt;
            slot.Pattern.Angle += Math.Clamp(diff, -step, step);
        }
        slot.Pattern.BurstTimer -= World.Dt;
        while (slot.Pattern.BurstTimer <= 1e-5f)
        {
            ShootAt(world, slotIndex, slot.Def!, stats, slot.Pattern.Counter, slot.Pattern.Angle);
            slot.Pattern.Counter++;
            slot.Pattern.BurstTimer += MathF.Max(stats.BurstInterval, World.Dt);
        }
    }

    private static void Next(World world, int slotIndex, ref WeaponSlot slot, in WeaponStats stats)
    {
        Shoot(world, slotIndex, slot.Def!, stats, slot.Pattern.Counter);
        slot.Pattern.Counter++;
        slot.Pattern.BurstLeft--;
    }

    /// <summary>발 번호 <paramref name="shot"/> 의 흔들림(−1..1) — 두 사인을 섞어 줄기가 한쪽으로 쏠리지 않고 일렁인다.</summary>
    public static float Wobble(int shot) => 0.65f * MathF.Sin(shot * 1.9f) + 0.35f * MathF.Sin(shot * 4.7f + 1f);

    private static void Shoot(World world, int slotIndex, WeaponDef def, in WeaponStats stats, int shot)
    {
        var origin = world.Hero.Pos;
        var point = Targetings.FacingPoint(world, origin, 1f);
        FirePatterns.TargetingOf(def)?.Aim(world, origin, shot, out point, out _);
        var center = FirePatterns.Dir(origin, point, world.Hero.Facing);
        ShootAt(world, slotIndex, def, stats, shot, MathF.Atan2(center.Y, center.X));
    }

    /// <summary>줄기 가운데 각 <paramref name="angle"/>(라디안)에서 발 번호만큼 spread 안 흔들림을 얹어 한 발.</summary>
    private static void ShootAt(World world, int slotIndex, WeaponDef def, in WeaponStats stats, int shot, float angle)
    {
        var a = angle + stats.Spread * 0.5f * (MathF.PI / 180f) * Wobble(shot);
        var p = HeroShots.Spawn(world, slotIndex, def, stats, world.Hero.Pos, new Vector2(MathF.Cos(a), MathF.Sin(a)), stats.Speed);
        p.Motion = MotionKind.Straight;
        p.PierceLeft = stats.Pierce;
        if (stats.Range > 0f) p.RangeLeft = stats.Range;
    }
}

/// <summary>장판(지옥불 장판): 조준 자리(<c>densest</c>)에 장판, 여러 개면 그 둘레에. 틱 간격 = <c>base.hit_interval</c>(적별 타격 간격과 같음).</summary>
internal sealed class GroundPoolPattern : IFirePattern
{
    public string Id => "ground_pool";
    public IReadOnlyList<string> LevelKeys { get; } = ["tick_damage", "radius", "duration", "count", "cooldown", "slow_pct", "burst_damage"];
    public IReadOnlyList<string> NullableKeys { get; } = [];
    public string? CountKey => "count";
    public IReadOnlyList<string> DurationKeys { get; } = ["duration"];

    /// <summary>장판은 칸에 켜짐을 두지 않으므로 이 칸이 깐 장판에서 읽는다. 앞서 깐 것이 남아 있으면 가장 새것 기준.</summary>
    public float ActiveRatio(World world, int slotIndex, in WeaponSlot slot, in WeaponStats stats)
    {
        var ratio = 0f;
        foreach (var h in world.Hazards.Items)
            if (!h.Removed && h.Faction == Faction.Hero && h.WeaponSlot == slotIndex && h.Duration > 0f)
                ratio = MathF.Max(ratio, h.TimeLeft / h.Duration);
        return ratio;
    }

    public bool Fire(World world, int slotIndex, ref WeaponSlot slot, in WeaponStats stats)
    {
        var def = slot.Def!;
        var aim = FirePatterns.TargetingOf(def);
        var origin = world.Hero.Pos;
        var point = origin;
        aim?.Aim(world, origin, 0, out point, out _);
        var dir = FirePatterns.Dir(origin, point, world.Hero.Facing);
        var across = new Vector2(-dir.Y, dir.X);
        for (var i = 0; i < stats.Count; i++)
        {
            var at = point;
            if (stats.Line)
                at += across * ((i - (stats.Count - 1) * 0.5f) * stats.Radius * 1.6f);   // 파이어 월(2026-11-15): 대상 자리에 수직 한 줄
            else if (i > 0)
            {
                var a = MathF.Tau * (i - 1) / Math.Max(1, stats.Count - 1);
                at += new Vector2(MathF.Cos(a), MathF.Sin(a)) * stats.Radius;
            }
            var h = HeroShots.Pool(world, slotIndex, def.Effect ?? def.BaseWeapon?.Def.Effect, at, stats.Radius, stats.Duration, stats.HitInterval,
                                   stats.Damage, stats.DamagePct);
            h.SpellWall = stats.Line;
            if (stats.BurstDamage > 0f)
            {
                // 끝날 때 터짐(2026-12-07 볼텍스 — 사용자 "끌어모아 터뜨림"): 끌어모은 가운데에서 바람 터짐(돌개바람 그림)
                h.BurstDamage = stats.BurstDamage;
                h.BurstRadius = stats.BurstRadius;
                h.BurstLift = stats.BurstLift;
                h.BurstEffect = world.Defs.Effects.TryGet(Procs.WhirlEffect, out var whirl) ? whirl : null;
            }
        }
        return stats.Count > 0;
    }
}

/// <summary>
/// 설치형(2026-11-15 가디언 — 사용자 결정 "자동 발사 스킬"): 쏘면 주인공 → 조준 자리 쪽으로 최대 <c>base.place</c>(기본 80)px 떨어진 곳에 <c>duration</c> 초 동안 서서,
/// <c>burst_interval</c> 마다 그 자리에서 가장 가까운 적(<c>base.range</c> 안)에게 투사체를 쏜다. 켜진 동안 쿨이 흐르지 않는다(사라진 뒤 쿨).
/// 그림은 피해 없는 작은 장판(무기 <c>effect</c> — 나타남 → 서서 쏨 반복)으로 그린다. 2026-11-18: 머리마다 장판 하나(<c>base.heads</c> — 하이드라 3)이고
/// 머리마다 따로 노려 쏘며(<c>Hazard.Turret</c>), 쏜 방향을 보고 이펙트 <c>attack</c> 그림을 한 번 재생한다.
/// </summary>
internal sealed class TurretPattern : IFirePattern
{
    public string Id => "turret";
    public IReadOnlyList<string> LevelKeys { get; } = ["damage", "duration", "cooldown"];
    public IReadOnlyList<string> NullableKeys { get; } = [];
    public string? CountKey => null;
    public IReadOnlyList<string> DurationKeys { get; } = ["duration"];
    public bool HoldsCooldownWhileActive => true;
    public float ActiveRatio(World world, int slotIndex, in WeaponSlot slot, in WeaponStats stats) => FirePatterns.TimerRatio(slot, stats.Duration);

    public bool Fire(World world, int slotIndex, ref WeaponSlot slot, in WeaponStats stats)
    {
        var def = slot.Def!;
        var origin = world.Hero.Pos;
        var point = Targetings.FacingPoint(world, origin, 1f);
        FirePatterns.TargetingOf(def)?.Aim(world, origin, 0, out point, out _);
        var dir = FirePatterns.Dir(origin, point, world.Hero.Facing);
        var place = MathF.Min(Vector2.Distance(origin, point), def.Base.TryGetValue("place", out var pl) ? pl : 80f);
        var at = origin + dir * place;
        var arena = world.Arena;
        if (arena is not null && !arena.Iso.IsInsideMap(at)) at = origin;
        slot.Pattern.Active = true;
        slot.Pattern.Pos = at;
        slot.Pattern.Timer = stats.Duration;
        // 머리 수(2026-11-18 사용자 "여러 마리 못 소환하나" — base.heads, 기본 1): 둘 이상이면 조준 자리 둘레 HeadSpread px 에 고르게(맵 밖이면 가운데).
        // 머리마다 따로 노리고 쏜다(Hazard.Turret) — 첫 발은 나타나는 동안 조금 뒤, 머리끼리 HeadStagger 씩 어긋나게
        var heads = Math.Max(1, (int)MathF.Round(def.Base.GetValueOrDefault("heads", 1f)));
        for (var i = 0; i < heads; i++)
        {
            var p = at;
            if (heads > 1)
            {
                var ang = MathF.Atan2(dir.Y, dir.X) + MathF.Tau * i / heads;
                p = at + new Vector2(MathF.Cos(ang), MathF.Sin(ang)) * HeadSpread;
                if (arena is not null && !arena.Iso.IsInsideMap(p)) p = at;
            }
            var h = HeroShots.Pool(world, slotIndex, def.Effect, p, 4f, stats.Duration, 999f, 0f, 0f);
            h.Turret = true;
            h.BurstIn = 0.3f + i * HeadStagger;
            h.Facing = dir;
        }
        return true;
    }

    /// <summary>머리 둘 이상일 때 조준 자리에서 떨어진 거리(px)·머리끼리 첫 발 어긋남(초).</summary>
    public const float HeadSpread = 40f, HeadStagger = 0.15f;

    public void Tick(World world, int slotIndex, ref WeaponSlot slot, in WeaponStats stats)
    {
        if (!slot.Pattern.Active) return;
        slot.Pattern.Timer -= World.Dt;
        if (slot.Pattern.Timer <= 0f)
        {
            slot.Pattern.Active = false;
            return;
        }
        var range = stats.Range > 0f ? stats.Range : 360f;
        var hazards = world.Hazards;
        for (var i = 0; i < hazards.Count; i++)
        {
            var hz = hazards[i];
            if (hz.Removed || !hz.Turret || hz.WeaponSlot != slotIndex) continue;
            hz.BurstIn -= World.Dt;
            if (hz.BurstIn > 0f) continue;
            hz.BurstIn = MathF.Max(0.1f, stats.BurstInterval);
            var from = hz.Pos;
            if (Targetings.Create("nearest", range).Aim(world, from, 0, out var point, out _) != AimResult.Target) continue;
            var d = FirePatterns.Dir(from, point, Vector2.UnitY);
            var p = HeroShots.Spawn(world, slotIndex, slot.Def!, stats, from, d, stats.Speed);
            p.Motion = MotionKind.Straight;
            p.PierceLeft = Math.Max(1, stats.Pierce);
            if (stats.Range > 0f) p.RangeLeft = stats.Range;
            hz.Facing = d;
            hz.AttackTick = world.Tick;
        }
    }
}

/// <summary>
/// 센트리(2026-12-24 사용자 "시전자 앞에 삼각형으로 동그란 구체를 소환하고 구체에서 일렬로 전기가 세 번 나가는 방식, 시전자가 이동해도 그 자리에", "세 번이 각 구에서 하나씩 나가는 거"):
/// 주인공 앞 바닥에 투사체 셋을 정삼각형으로 세운다. 하나씩 차례로 <c>emit</c> 을 곧게 쏘고 사라진다. 주인공을 따라가지 않고, 쏘는 순간에 적을 다시 본다(<c>EmitDef.Aimed</c>).
/// 자리·간격은 <c>base</c> 의 <c>place</c>(가운데까지 바닥 거리)·<c>size</c>(가운데에서 꼭짓점까지)·<c>launch_delay</c>(첫 발까지)·<c>launch_interval</c>(다음 구체까지)·<c>linger</c>(쏜 뒤 남는 초).
/// </summary>
internal sealed class SentryPattern : IFirePattern
{
    public const int Orbs = 3;
    public string Id => "sentry";
    public IReadOnlyList<string> LevelKeys { get; } = ["damage", "cooldown"];
    public IReadOnlyList<string> NullableKeys { get; } = [];
    public string? CountKey => null;
    public IReadOnlyList<string> DurationKeys { get; } = [];

    public bool Fire(World world, int slotIndex, ref WeaponSlot slot, in WeaponStats stats)
    {
        var def = slot.Def!;
        var emit = FirePatterns.ProjectileOf(def).Emit ?? throw new InvalidOperationException($"무기 '{def.Id}' 의 투사체에 emit 이 없다");
        var origin = world.Hero.Pos;
        var point = Targetings.FacingPoint(world, origin, 1f);
        var target = EntityId.None;
        var aimed = FirePatterns.TargetingOf(def)?.Aim(world, origin, 0, out point, out target) == AimResult.Target;
        var dir = FirePatterns.Dir(origin, point, world.Hero.Facing);
        // 바닥은 화면 세로가 절반으로 눌려 보인다 — 바닥에서 정삼각형이 되게 펴서 놓고 다시 누른다
        var ahead = Vector2.Normalize(new Vector2(dir.X, dir.Y * 2f));
        var side = new Vector2(-ahead.Y, ahead.X);
        var size = def.Base["size"];
        var place = def.Base["place"];
        // 코앞의 적은 구체가 넘어가지 않게 당겨 세운다(넘어가면 전류가 적 뒤에서 시작한다)
        if (aimed) place = Math.Clamp(new Vector2(point.X - origin.X, (point.Y - origin.Y) * 2f).Length() - size, 0f, place);
        for (var i = 0; i < Orbs; i++)
        {
            var (sin, cos) = MathF.SinCos(MathF.Tau * i / Orbs);
            var at = ahead * (place + size * cos) + side * (size * sin);
            var pos = origin + new Vector2(at.X, at.Y * 0.5f);
            if (world.Nav is { } nav && !nav.ProjectileLineClear(origin, pos)) pos = Projectiles.ProjectilesSystem.LastClear(nav, origin, pos);
            var first = def.Base["launch_delay"] + i * def.Base["launch_interval"];
            var p = HeroShots.Spawn(world, slotIndex, def, stats with { Lifetime = first + (emit.Shots - 1) * emit.Interval + def.Base["linger"] }, pos, dir, 1e-2f);   // 속도는 보는 쪽만 남긴다
            p.Motion = MotionKind.Straight;
            p.NoHit = true;
            p.RangeLeft = float.PositiveInfinity;
            p.EmitTimer = first;
            if (aimed) p.Target = target;
        }
        return true;
    }
}

/// <summary>
/// 폭풍(2026-12-04 사용자 "썬더 스톰" — 디아2 소서리스 썬더 스톰): 쓰면 <c>duration</c> 초 동안 켜져 <c>burst_interval</c> 마다 주인공 둘레 <c>base.range</c> 안
/// 아무 적 하나(<c>random_in_radius</c> — 고정 대상을 먼저 노리지 않음)에 하늘에서 번개가 떨어진다. 떨어진 자리 반경 <c>radius</c> 안 적 모두 피해(메테오처럼 맞히지 않는
/// 표시 투사체가 곧바로 터짐 — 그림은 투사체 정의 <c>explosion.effect</c>). 폭풍은 주인공을 따라다닌다. 켜진 동안 쿨이 흐르지 않는다(끝난 뒤 쿨).
/// 둘레에 적이 없으면 그 틱은 쉬고 다음 틱에 다시 찾는다(헛번개 없음).
/// </summary>
internal sealed class StormPattern : IFirePattern
{
    public string Id => "storm";
    public IReadOnlyList<string> LevelKeys { get; } = ["damage", "radius", "duration", "cooldown", "burst_interval"];
    public IReadOnlyList<string> NullableKeys { get; } = [];
    public string? CountKey => null;
    public IReadOnlyList<string> DurationKeys { get; } = ["duration"];
    public bool HoldsCooldownWhileActive => true;
    public float ActiveRatio(World world, int slotIndex, in WeaponSlot slot, in WeaponStats stats) => FirePatterns.TimerRatio(slot, stats.Duration);

    /// <summary>쓴 뒤 첫 번개까지(초) — 시전 동작이 끝나자마자 한 번 떨어지게 짧게.</summary>
    public const float FirstStrike = 0.15f;
    /// <summary><c>base.range</c> 가 없을 때 번개가 떨어지는 둘레 반경(px).</summary>
    public const float DefaultRange = 320f;

    public bool Fire(World world, int slotIndex, ref WeaponSlot slot, in WeaponStats stats)
    {
        slot.Pattern.Active = true;
        slot.Pattern.Timer = stats.Duration;
        slot.Pattern.BurstTimer = FirstStrike;
        return true;
    }

    public void Tick(World world, int slotIndex, ref WeaponSlot slot, in WeaponStats stats)
    {
        if (!slot.Pattern.Active) return;
        slot.Pattern.Timer -= World.Dt;
        if (slot.Pattern.Timer <= 0f)
        {
            slot.Pattern.Active = false;
            return;
        }
        slot.Pattern.BurstTimer -= World.Dt;
        if (slot.Pattern.BurstTimer > 0f) return;
        var range = stats.Range > 0f ? stats.Range : DefaultRange;
        if (Targetings.Create("random_in_radius", range).Aim(world, world.Hero.Pos, 1, out var point, out _) != AimResult.Target) return;
        slot.Pattern.BurstTimer = MathF.Max(0.1f, stats.BurstInterval);
        var p = HeroShots.Spawn(world, slotIndex, slot.Def!, stats with { Lifetime = World.Dt }, point, new Vector2(0f, 1f), 0f);
        p.Motion = MotionKind.Straight;
        p.NoHit = true;
        p.RangeLeft = float.PositiveInfinity;
        p.ExplodeRadius = stats.Radius;
        p.ExplodeDamage = stats.Damage;
    }
}

/// <summary>
/// 보호막(2026-12-04 사용자 "바람 서클 2·4 채워줘" — 디아2 드루이드 사이클론 아머): 쓰면 최대 체력의 <c>shield_pct</c> 만큼 피해를 대신 받는 막(<c>Hero.Shield</c> —
/// 수호자 보호막과 같은 칸, 더 큰 쪽)을 <c>duration</c> 초 동안 두른다. 막이 다 깎이거나 시간이 끝나면 꺼지고 그때부터 쿨이 흐른다.
/// 디아2 는 원소 피해만 막지만 여기 적은 대부분 몸으로 치므로 모든 피해를 막는다. 그림은 주인공 둘레를 도는 바람 띠(<c>WhirlwindArt.AddArmor</c>).
/// </summary>
public sealed class WardPattern : IFirePattern
{
    public string Id => "ward";
    public IReadOnlyList<string> LevelKeys { get; } = ["shield_pct", "duration", "cooldown"];
    public IReadOnlyList<string> NullableKeys { get; } = [];
    public string? CountKey => null;
    public IReadOnlyList<string> DurationKeys { get; } = ["duration"];
    public bool HoldsCooldownWhileActive => true;
    public float ActiveRatio(World world, int slotIndex, in WeaponSlot slot, in WeaponStats stats) =>
        slot.Pattern.Active && stats.Duration > 0f ? world.Hero.ShieldTime / stats.Duration : 0f;

    /// <summary>그 레벨 막 크기 = 최대 체력 × <c>shield_pct</c>.</summary>
    public static float Amount(Hero hero, WeaponDef def, int level) =>
        def.Levels.TryGetValue("shield_pct", out var col) && col.Length > 0 ? hero.MaxHp * (col[Math.Clamp(level - 1, 0, col.Length - 1)] ?? 0f) : 0f;

    public bool Fire(World world, int slotIndex, ref WeaponSlot slot, in WeaponStats stats)
    {
        var hero = world.Hero;
        var amount = Amount(hero, slot.Def!, slot.Level);
        if (amount <= 0f) return false;
        hero.Shield = MathF.Max(hero.Shield, amount);
        hero.ShieldTime = MathF.Max(hero.ShieldTime, stats.Duration);
        slot.Pattern.Active = true;
        return true;
    }

    public void Tick(World world, int slotIndex, ref WeaponSlot slot, in WeaponStats stats)
    {
        if (slot.Pattern.Active && (world.Hero.Shield <= 0f || world.Hero.ShieldTime <= 0f || world.Hero.Dead)) slot.Pattern.Active = false;
    }

    /// <summary>이 주인공이 지금 바람 막(이 패턴 칸이 켜짐)을 두르고 있나 — 그리기가 수호자 금빛 덧칠 대신 바람 띠를 그린다.</summary>
    public static bool Active(Hero hero)
    {
        for (var i = 0; i < WeaponSlots.SlotCount; i++)
            if (hero.Weapons[i].Def is { Pattern: "ward" } && hero.Weapons[i].Pattern.Active) return true;
        return false;
    }
}
