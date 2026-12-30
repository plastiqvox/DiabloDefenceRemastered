using DiabloDefenceRemastered.Core.Sim.Combat;
using DiabloDefenceRemastered.Core.Sim.Projectiles;

namespace DiabloDefenceRemastered.Core.Sim.Weapons;

/// <summary>
/// 방패(2026-12-24 사용자 "방어 버튼을 만들어서 프로스트 실드는 몇 번 막거나 감쇄, 유지 시간 있음 / 전기 실드는 원거리 투사체 패링"):
/// 다른 주문처럼 스킬 줄(Q W E R)에 들어가고 그 칸의 키로 켠다. 처음에는 방어 칸과 C 키를 따로 두었다가 같은 날 사용자 "해당 스펠 위치의 키로"로 합쳤다. 두 방패를 함께 넣을 수도 있다.
/// 마나·스태미나·시전 시간이 없고 다른 주문을 시전하는 중에도 바로 켜진다 — 급할 때 누르는 버튼이라 기다리게 하지 않는다. 대신 쿨이 있다.
/// 켜진 동안 쿨은 멈춘다. 상태는 칸의 패턴 상태에 둔다: <c>Active</c> 켜짐, <c>Timer</c> 남은 시간, <c>BurstLeft</c> 남은 막기 수(얼음), <c>Counter</c> 받아친 수(번개).
/// </summary>
public static class HeroGuard
{
    /// <summary>그 패턴의 방패가 든 칸(없으면 −1). 같은 주문을 두 칸에 넣을 수 없어 많아야 하나다.</summary>
    public static int SlotOf(Hero hero, string pattern)
    {
        for (var i = 0; i < WeaponSlots.SlotCount; i++)
            if (hero.Weapons[i].Def?.Pattern == pattern) return i;
        return -1;
    }

    /// <summary>그 패턴의 방패가 켜진 칸(꺼져 있거나 없으면 −1).</summary>
    private static int ActiveSlot(Hero hero, string pattern) => SlotOf(hero, pattern) is >= 0 and var i && hero.Weapons[i].Pattern.Active ? i : -1;

    public static bool Holding(Hero hero) => ActiveSlot(hero, FrostShieldPattern.Name) >= 0;
    public static bool Parrying(Hero hero) => ActiveSlot(hero, SparkShieldPattern.Name) >= 0;

    /// <summary>그 방패의 그리기용 기록(<see cref="GuardMark"/>).</summary>
    public static ref GuardMark MarkOf(Hero hero, string? pattern)
    {
        if (pattern == SparkShieldPattern.Name) return ref hero.SparkGuard;
        return ref hero.FrostGuard;
    }

    /// <summary>받아치며 튄 투사체인가(그리기 — 지팡이가 아니라 막에서 떠난다).</summary>
    public static bool FromParry(Hero hero, Projectile p) =>
        p.WeaponSlot is >= 0 and < WeaponSlots.SlotCount && hero.Weapons[p.WeaponSlot].Def?.Pattern == SparkShieldPattern.Name;

    /// <summary>칸 <paramref name="i"/> 의 방패가 키를 누르면 바로 켜지나(꺼져 있고 쿨이 끝났고, 두 손에 얼음 검을 들지 않음).</summary>
    public static bool Ready(Hero hero, int i)
    {
        ref readonly var slot = ref hero.Weapons[i];
        return !hero.Dead && slot.Def is { Guard: true } && !slot.Pattern.Active && slot.Cooldown <= 1e-5f && !HeroStrike.Locks(hero, slot);
    }

    /// <summary>레벨 표에서 읽는 방패 값(막는 횟수·막은 피해 감소·받아치는 시간). 공통 수치 묶음에 없는 키라 따로 읽는다.</summary>
    public static float Value(WeaponDef def, string key, int level) =>
        def.Levels.TryGetValue(key, out var col) && col.Length > 0 ? col[Math.Clamp(level - 1, 0, col.Length - 1)] ?? 0f : def.Base.GetValueOrDefault(key, 0f);

    /// <summary>칸 <paramref name="i"/> 의 주문 키 처리. 켜지면 신호 <c>WeaponFired</c>(소리) 하나 — 시전 동작은 틀지 않는다(걷기·시전 그림을 끊지 않게).</summary>
    internal static void Press(World world, Hero hero, int i, ref WeaponSlot slot, WeaponDef def, IFirePattern pattern, in WeaponStats stats)
    {
        if (slot.Cooldown > 0f && !float.IsPositiveInfinity(slot.Cooldown) && !slot.Pattern.Active) slot.Cooldown = MathF.Max(0f, slot.Cooldown - World.Dt);
        var key = WeaponsSystem.SpellIndex(hero, i);
        if (key < 0 || (world.Command.Buttons & WeaponsSystem.SpellButtons[key]) == 0 || !Ready(hero, i)) return;
        slot.Cooldown = stats.HasCooldown ? stats.Cooldown : 0f;
        if (!pattern.Fire(world, i, ref slot, stats)) { slot.Cooldown = 0f; return; }
        MarkOf(hero, def.Pattern) = GuardMark.None with { Tick = world.Tick };
        world.RunStats.Cast(def, slot.Level);
        world.Presentation.Cue(new CueEvent(world.Tick, CueKind.WeaponFired, hero.Pos, def));
    }

    /// <summary>
    /// 프로스트 실드가 이 피해를 받아 내나. 막으면 횟수 하나를 쓰고 <paramref name="mul"/> = 남는 피해 비율.
    /// 발밑에서 계속 들어오는 피해(장판·불·독)는 막지 않는다 — 막으면 횟수가 순식간에 닳고, 장판은 걸어 나와야 한다.
    /// </summary>
    internal static bool TryHold(World world, in DamageRequest r, Vector2 from, out float mul)
    {
        mul = 1f;
        var hero = world.Hero;
        var i = ActiveSlot(hero, FrostShieldPattern.Name);
        if (i < 0 || r.Amount <= 0f || r.Cause == DamageCause.Hazard
            || (r.Flags & (DamageFlags.NoDamage | DamageFlags.FromHazard | DamageFlags.Burn | DamageFlags.Poison)) != 0) return false;
        ref var slot = ref hero.Weapons[i];
        var def = slot.Def!;
        mul = 1f - Math.Clamp(Value(def, "guard_reduction", slot.Level), 0f, 1f);
        slot.Pattern.BurstLeft--;
        hero.FrostGuard.HitTick = world.Tick;
        hero.FrostGuard.HitDir = from.LengthSquared() > 1e-6f ? Vector2.Normalize(from) : hero.Facing;
        // 몸으로 친 적은 얼음에 손이 언다
        if (r.Cause is DamageCause.Body or DamageCause.Charge && world.Enemies.TryGet(r.Attacker, out var e) && e.IsAlive)
            Elements.Chill(world, e, Elements.FreezeStacksOf(world, def));
        var broken = slot.Pattern.BurstLeft <= 0;
        world.Presentation.Cue(new CueEvent(world.Tick, broken ? CueKind.ShieldShatter : CueKind.ShieldHold, hero.Pos, def, r.Attacker));
        if (broken) Shatter(world, def, ref slot);
        return true;
    }

    /// <summary>횟수를 다 쓰면 얼음이 터지며 둘레를 잠깐 얼린다(피해 없음). 시간이 끝나 녹을 때는 아무 일도 없다.</summary>
    private static void Shatter(World world, WeaponDef def, ref WeaponSlot slot)
    {
        Close(world, ref slot);
        world.Hero.FrostGuard.Shattered = true;
        var radius = Value(def, "radius", slot.Level);
        var time = Value(def, "freeze", slot.Level);
        foreach (var e in world.Enemies.Items)
        {
            if (e.Removed || !e.IsAlive) continue;
            // 바닥은 세로가 반으로 눌린 등각이라 바닥 거리로 잰다
            var d = e.Pos - world.Hero.Pos;
            if (d.X * d.X + d.Y * d.Y * 4f > (radius + e.Radius) * (radius + e.Radius)) continue;
            Elements.Freeze(world, e, time, burst: false);
        }
    }

    internal static void Close(World world, ref WeaponSlot slot)
    {
        slot.Pattern.Active = false;
        slot.Pattern.Timer = 0f;
        slot.Pattern.BurstLeft = 0;
        ref var mark = ref MarkOf(world.Hero, slot.Def?.Pattern);
        mark.EndTick = world.Tick;
        mark.Shattered = false;
    }

    /// <summary>한 번 켜서 번개와 차지드 볼트를 내보내는 받아치기 수. 보스 탄막을 통째로 돌려보내면 한 번에 너무 아프다 — 그 뒤의 탄은 지우기만 한다.</summary>
    public const int MaxReturns = 6;

    /// <summary>
    /// 라이트닝 실드가 이 적 탄을 받아치나: 받아치는 시간 안에 둘레 <c>radius</c> 로 다가드는 탄이면 지우고, 그 자리에서 쏜 적에게 번개를 되돌리며 몸에서 사방으로 차지드 볼트를 튀긴다.
    /// 받아치면 시간이 조금 늘고(이어 오는 탄) 남은 쿨이 <c>parry_cooldown</c> 으로 줄어, 맞춰 누를수록 자주 쓴다.
    /// </summary>
    internal static bool TryParry(World world, Projectile p, Vector2 from, Vector2 to)
    {
        var hero = world.Hero;
        var i = ActiveSlot(hero, SparkShieldPattern.Name);
        if (i < 0 || hero.Dead || p.Faction != Faction.Enemy || p.Damage <= 0f || (p.HitFlags & DamageFlags.NoDamage) != 0 || p.HasHit(hero.Id)) return false;
        ref var slot = ref hero.Weapons[i];
        var def = slot.Def!;
        var reach = Value(def, "radius", slot.Level) + p.Radius;
        if (p.Def.Wave is { } wave)
        {
            // 날아오는 검기는 받아치지만 바닥을 가르는 균열은 막을 수 없다.
            if (wave.Ground || !BladeWave.Touches(p, from, to, hero.Pos, reach)) return false;
        }
        else if (MathX.DistanceSqToSegment(hero.Pos, from, to) > reach * reach || Vector2.Dot(p.Vel, hero.Pos - from) <= 0f) return false;   // 멀거나 이미 지나간 탄
        var side = p.Def.Wave is null ? from - hero.Pos : -p.Vel;
        side = side.LengthSquared() > 1e-6f ? Vector2.Normalize(side) : -Vector2.Normalize(p.Vel);
        var at = hero.Pos + side * MathF.Min(reach, p.Def.Wave is null ? Vector2.Distance(from, hero.Pos) : reach);
        if (slot.Pattern.Counter++ < MaxReturns)
        {
            var stats = WeaponStats.Resolve(def, slot.Level, hero.Stats, FirePatterns.Of(def));
            var shooter = world.Enemies.TryGet(p.Owner, out var e) && e.IsTargetable ? e : null;
            var dir = shooter is null ? -Vector2.Normalize(p.Vel) : FirePatterns.Dir(at, shooter.Pos, -p.Vel);
            var back = HeroShots.Spawn(world, i, def, stats, at, dir, stats.Speed);
            back.Motion = shooter is null ? MotionKind.Straight : MotionKind.Homing;
            back.Target = shooter?.Id ?? EntityId.None;
            back.TurnRate = stats.TurnRate * (MathF.PI / 180f);
            back.PierceLeft = stats.Pierce;
            Scatter(world, def, slot.Level, stats, back);
        }
        slot.Pattern.Timer = MathF.Max(slot.Pattern.Timer, Value(def, "parry_extend", slot.Level));
        slot.Cooldown = MathF.Min(slot.Cooldown, Value(def, "parry_cooldown", slot.Level));
        hero.SparkGuard.HitTick = world.Tick;
        hero.SparkGuard.HitDir = side;
        world.Presentation.Cue(new CueEvent(world.Tick, CueKind.Parry, at, def, p.Owner));
        return true;
    }

    /// <summary>
    /// 받아치면 몸에서 사방으로 차지드 볼트가 튄다(2026-12-24 사용자 "패링할 때 차지드 볼트가 나가게", "엘리트가 맞으면 전기를 방사하는 것처럼" — 적의 번개 강화 <c>SparkOnHurt</c> 와 같은 모양).
    /// 바닥에서 고르게 돌리고 조금씩 흔든다. 전투 난수는 쓰지 않는다. 되돌린 번개는 쏜 적을 쫓고, 볼트는 둘레의 적을 맡는다.
    /// </summary>
    private static void Scatter(World world, WeaponDef def, int level, in WeaponStats stats, Projectile back)
    {
        if (def.ParryProjectile?.Def is not { } bolt) return;
        var count = (int)MathF.Round(Value(def, "bolt_count", level));
        var damage = BoltDamage(def, level, stats);
        var seed = StableHash.Of(StableHash.Of(world.Seed), (uint)world.Tick, (uint)back.Id.Slot, (uint)back.Id.Gen);
        var start = MathF.Tau * StableHash.ToUnit(seed);
        for (var i = 0; i < count; i++)
        {
            var angle = start + MathF.Tau * i / count + 0.35f * StableHash.ToSigned(StableHash.Of(seed, (uint)i));
            var way = Vector2.Normalize(new Vector2(MathF.Cos(angle), MathF.Sin(angle) * 0.5f));   // 등각 바닥에서 고르게
            var p = HeroShots.SpawnChild(world, back, bolt, world.Hero.Pos, way, damage);
            p.Speed = Value(def, "bolt_speed", level);
            p.Vel = way * p.Speed;
            p.RangeLeft = Value(def, "bolt_range", level);
            p.Motion = MotionKind.Wander;
            FirePatterns.SetWander(world, p, way, Value(def, "wander_angle", level));
        }
    }

    /// <summary>차지드 볼트 한 발의 피해 — 되돌린 번개에 붙는 보정을 같은 비율로 받는다.</summary>
    public static float BoltDamage(WeaponDef def, int level, in WeaponStats stats)
    {
        var raw = Value(def, "damage", level);
        return Value(def, "bolt_damage", level) * (raw > 0f ? stats.Damage / raw : 1f);
    }
}

/// <summary>프로스트 실드: <c>duration</c> 초 동안 <c>guard_hits</c> 번까지 맞는 피해를 <c>guard_reduction</c> 만큼 줄인다(<see cref="HeroGuard.TryHold"/>). 다 쓰면 터지며 둘레를 얼린다.</summary>
public sealed class FrostShieldPattern : IFirePattern
{
    public const string Name = "frost_shield";
    public string Id => Name;
    public IReadOnlyList<string> LevelKeys { get; } = ["guard_hits", "guard_reduction", "duration", "cooldown"];
    public IReadOnlyList<string> NullableKeys { get; } = [];
    public string? CountKey => null;
    public IReadOnlyList<string> DurationKeys { get; } = ["duration"];
    public bool HoldsCooldownWhileActive => true;
    public float ActiveRatio(World world, int slotIndex, in WeaponSlot slot, in WeaponStats stats) => FirePatterns.TimerRatio(slot, stats.Duration);

    public bool Fire(World world, int slotIndex, ref WeaponSlot slot, in WeaponStats stats)
    {
        slot.Pattern.Active = true;
        slot.Pattern.Timer = stats.Duration;
        slot.Pattern.BurstLeft = Math.Max(1, (int)MathF.Round(HeroGuard.Value(slot.Def!, "guard_hits", slot.Level)));
        return true;
    }

    public void Tick(World world, int slotIndex, ref WeaponSlot slot, in WeaponStats stats)
    {
        if (!slot.Pattern.Active) return;
        slot.Pattern.Timer -= World.Dt;
        if (slot.Pattern.Timer <= 1e-5f) HeroGuard.Close(world, ref slot);
    }
}

/// <summary>라이트닝 실드: <c>window</c> 초 동안 다가드는 적 탄을 받아쳐 쏜 적에게 번개로 되돌리고 사방으로 차지드 볼트를 튀긴다(<see cref="HeroGuard.TryParry"/>). 몸으로 치는 공격과 장판은 막지 않는다.</summary>
public sealed class SparkShieldPattern : IFirePattern
{
    public const string Name = "spark_shield";
    public string Id => Name;
    public IReadOnlyList<string> LevelKeys { get; } = ["damage", "bolt_count", "bolt_damage", "window", "cooldown"];
    public IReadOnlyList<string> NullableKeys { get; } = [];
    public string? CountKey => null;
    public IReadOnlyList<string> DurationKeys { get; } = [];
    public bool HoldsCooldownWhileActive => true;
    public float ActiveRatio(World world, int slotIndex, in WeaponSlot slot, in WeaponStats stats) => FirePatterns.TimerRatio(slot, HeroGuard.Value(slot.Def!, "window", slot.Level));

    public bool Fire(World world, int slotIndex, ref WeaponSlot slot, in WeaponStats stats)
    {
        slot.Pattern.Active = true;
        slot.Pattern.Timer = HeroGuard.Value(slot.Def!, "window", slot.Level);
        slot.Pattern.Counter = 0;
        return true;
    }

    public void Tick(World world, int slotIndex, ref WeaponSlot slot, in WeaponStats stats)
    {
        if (!slot.Pattern.Active) return;
        slot.Pattern.Timer -= World.Dt;
        if (slot.Pattern.Timer <= 1e-5f) HeroGuard.Close(world, ref slot);
    }
}
