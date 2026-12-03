using System.Text.Json.Serialization;

namespace DiabloDefenceRemastered.Core.Defs;

/// <summary>
/// 주인공 능력치 키 (기획 4.1 표 그대로, JSON 이름 = 키). 패시브 <c>per_level</c>·<c>rules.hero.stats</c> 가 쓰고,
/// 목록에 없는 키는 로딩 오류다(13.5-9). <c>_pct</c> 키는 같은 키끼리 더한 뒤 한 번 곱한다.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<StatKey>))]
public enum StatKey : byte
{
    [JsonStringEnumMemberName("max_hp")] MaxHp,
    [JsonStringEnumMemberName("move_speed")] MoveSpeed,
    [JsonStringEnumMemberName("armor")] Armor,
    [JsonStringEnumMemberName("regen")] Regen,
    [JsonStringEnumMemberName("damage_pct")] DamagePct,
    [JsonStringEnumMemberName("cooldown_pct")] CooldownPct,
    [JsonStringEnumMemberName("area_pct")] AreaPct,
    [JsonStringEnumMemberName("projectile_count")] ProjectileCount,
    [JsonStringEnumMemberName("duration_pct")] DurationPct,
    [JsonStringEnumMemberName("crit_chance")] CritChance,
    [JsonStringEnumMemberName("pickup_radius")] PickupRadius,
    [JsonStringEnumMemberName("move_pct")] MovePct,
    [JsonStringEnumMemberName("pickup_pct")] PickupPct,
    [JsonStringEnumMemberName("knockback_taken_pct")] KnockbackTakenPct,
    [JsonStringEnumMemberName("gold_pct")] GoldPct,
    /// <summary>최대 체력 비율(v0.8, 6.10 — 매혹의 성소 대가 −10%). 최대 체력 = (기본 + 더하기) × (1 + 합), 지금 체력도 같은 비율로(WP3).</summary>
    [JsonStringEnumMemberName("max_hp_pct")] MaxHpPct,
    /// <summary>순간이동 칸(v0.9.5 기획 4.1, 6.20 ⑮) — 최대 칸 = <c>rules.hero.blink.charges</c> + round(값). 숙련 Lv2 가 +1(1 → 2칸).</summary>
    [JsonStringEnumMemberName("blink_charges")] BlinkCharges,
    /// <summary>순간이동 시전(초) — 시전 = <c>cast</c> + 값, 0 아래는 0. 숙련 Lv5 가 −0.05(2026-11-18 — 시전 0.05 → 0).</summary>
    [JsonStringEnumMemberName("blink_cast")] BlinkCast,
    /// <summary>순간이동 충전 비율 — 한 칸 = <c>recharge</c> × (1 + max(−0.5, 값)). 지금 주는 출처 없음(2026-11-18 숙련 Lv3 를 도착 무적으로 바꿈 — 장비 옵션 몫).</summary>
    [JsonStringEnumMemberName("blink_recharge_pct")] BlinkRechargePct,
    /// <summary>순간이동 거리(px) — 거리 = max(<c>min_distance</c>, <c>rules.hero.blink.distance</c> + 값). 숙련 Lv1·4 가 +24(2026-11-13 사용자 결정 — 첫 거리가 길다).</summary>
    [JsonStringEnumMemberName("blink_distance")] BlinkDistance,
    /// <summary>최대 마나(2026-11-15 — 기력처럼 빠르게 차는 작은 통, 키로 쓰는 주문이 씀).</summary>
    [JsonStringEnumMemberName("max_mana")] MaxMana,
    /// <summary>마나 회복(초당 — 마지막으로 쓴 뒤 <c>rules.hero.mana_delay</c> 초가 지나야 참).</summary>
    [JsonStringEnumMemberName("mana_regen")] ManaRegen,
    /// <summary>마나 실드(2026-11-15 패시브): 받는 피해 중 이 비율을 마나로 대신 받는다(마나가 남아 있는 만큼, 상한 0.8).</summary>
    [JsonStringEnumMemberName("mana_shield")] ManaShield,
    // ── 발동 패시브·CC(2026-11-15 사용자 결정 "롤 같은 패시브", "스택이 쌓이면 데미지가 올라간다던지", "슬로우나 스턴, CC기") — 효과는 Sim/Weapons/Procs ──
    /// <summary>주문 칼날: 키 주문을 쓴 뒤 2초 안, 다른 칸 키 주문의 첫 명중 피해 × (1 + 값)(쿨 4초 — 2026-11-29 자동 무기를 없애며 번갈아 쓰기 연계로).</summary>
    [JsonStringEnumMemberName("spellblade_pct")] SpellbladePct,
    /// <summary>정복자: 맞힐 때마다 주인공 중첩(최대 10, 3초), 중첩당 피해 + 값.</summary>
    [JsonStringEnumMemberName("conqueror_pct")] ConquerorPct,
    /// <summary>낙인: 맞은 적 중첩(최대 5, 4초), 중첩당 그 적이 받는 피해 + 값.</summary>
    [JsonStringEnumMemberName("mark_pct")] MarkPct,
    /// <summary>감전: 같은 적을 3초 안에 서로 다른 무기 3개로 맞히면 번개 강타 피해(쿨 4초).</summary>
    [JsonStringEnumMemberName("electrocute_damage")] ElectrocuteDamage,
    /// <summary>비전 혜성: 키 주문이 맞으면 0.8초 뒤 그 자리 범위 피해(쿨 6초).</summary>
    [JsonStringEnumMemberName("comet_damage")] CometDamage,
    /// <summary>마나 흡수: 처치마다 마나 + 값.</summary>
    [JsonStringEnumMemberName("mana_on_kill")] ManaOnKill,
    /// <summary>수호자: 체력이 30% 아래가 되면 최대 체력 × 값 보호막 3초(쿨 60초).</summary>
    [JsonStringEnumMemberName("guard_shield_pct")] GuardShieldPct,
    /// <summary>신속: 서로 다른 키 주문 2개를 3초 안에 맞히면 2초간 이동 + 값.</summary>
    [JsonStringEnumMemberName("phase_rush_pct")] PhaseRushPct,
    /// <summary>마무리 일격: 체력 40% 아래 적에게 피해 + 값.</summary>
    [JsonStringEnumMemberName("execute_pct")] ExecutePct,
    /// <summary>충격: 키 주문에 맞은 적 기절(초, 같은 적은 2초 면역).</summary>
    [JsonStringEnumMemberName("shock_stun")] ShockStun,
    /// <summary>순간이동 도착 무적(초) — 무적 = <c>rules.hero.blink.invuln</c> + 값, 0 아래는 0. 숙련 Lv3 가 +0.1(2026-11-18 구르기처럼 충전이 짧아져 충전 −15% 를 바꿈).</summary>
    [JsonStringEnumMemberName("blink_invuln")] BlinkInvuln,
    /// <summary>가시(2026-11-21 패시브 — 옛 우두머리 오라 손즈를 옮김): 몸으로 때린 적(근접·돌진)에게 되돌리는 피해(주인공 피해 % 를 거침).</summary>
    [JsonStringEnumMemberName("thorns_damage")] ThornsDamage,
    /// <summary>치명 피해 더하기(2026-12-03 육성 재설계 74.2 — 정밀 카드): 치명 배율 = 2 + 값.</summary>
    [JsonStringEnumMemberName("crit_damage")] CritDamage,
}

/// <summary>
/// 적 능력치 키 (설계서 6.7). 접두사 <c>stats</c> 와 버프 <c>stats</c> 가 같은 키를 쓰고, 목록에 없는 키는 로딩 오류다.
/// hp_pct·armor·knockback_resist 는 생성 때 한 번(접두사만), speed_pct·damage_pct 는 매 틱(버프 포함),
/// attack_cooldown_pct 는 모든 능력 부품·패턴의 cooldown 에 × (1 + 합)(최소 ×0.3).
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<EnemyStatKey>))]
public enum EnemyStatKey : byte
{
    [JsonStringEnumMemberName("hp_pct")] HpPct,
    [JsonStringEnumMemberName("armor")] Armor,
    [JsonStringEnumMemberName("speed_pct")] SpeedPct,
    [JsonStringEnumMemberName("damage_pct")] DamagePct,
    [JsonStringEnumMemberName("attack_cooldown_pct")] AttackCooldownPct,
    [JsonStringEnumMemberName("knockback_resist")] KnockbackResist,
}

/// <summary>
/// 주인공 능력치의 출처(v0.9, 6.19 — 4.1 "능력치 키 적용 규칙" 의 합산 차례). 절댓값 키는 출처마다 더하고 <c>_pct</c> 는 같은 키끼리 더해 한 번 곱한다.
/// <see cref="Equipment"/>(v0.9)는 끼운 장비의 기본 능력치 + 굴린 접사 + 방어구 무게 이동(<c>EquipStats.Sum</c>). 방어 상한·이동 하한은 모든 출처를 합친 <b>뒤</b> 자른다(<c>EquipStats.Clamp</c>).
/// </summary>
public enum StatSources : byte
{
    /// <summary><c>rules.hero.stats</c> 를 직업 <c>stats</c> 가 덮어쓴 값.</summary>
    Base,
    /// <summary>직업 특성(<c>trait</c> 패시브).</summary>
    Traits,
    /// <summary>패시브 칸·축복 칸.</summary>
    Passives,
    /// <summary>판 끝까지 가는 더하기(짐 <c>Mods</c> — <c>단련</c>·성소 대가).</summary>
    Mods,
    /// <summary>장비(v0.9 — 6.19).</summary>
    Equipment,
}

public static class StatKeys
{
    public const int Count = 36;   // 2026-12-03 crit_damage(육성 재설계 74.2), 2026-11-29 frost_slow 없앰, 2026-11-21 thorns_damage, 2026-11-18 blink_invuln, 2026-11-15 max_mana·mana_regen·mana_shield, 발동 패시브·CC 11
    public const int EnemyCount = 6;

    private static readonly Dictionary<string, StatKey> HeroByName = BuildNames<StatKey>();
    private static readonly Dictionary<string, EnemyStatKey> EnemyByName = BuildNames<EnemyStatKey>();

    /// <summary>JSON 이름("max_hp") → 키. 레벨 표 열 이름·카드 문구 라벨에서 쓴다.</summary>
    public static bool TryParse(string name, out StatKey key) => HeroByName.TryGetValue(name, out key);

    public static bool TryParse(string name, out EnemyStatKey key) => EnemyByName.TryGetValue(name, out key);

    public static string JsonName(StatKey key) => NameOf(key);
    public static string JsonName(EnemyStatKey key) => NameOf(key);

    private static string NameOf<TEnum>(TEnum value) where TEnum : struct, Enum
    {
        var member = typeof(TEnum).GetField(value.ToString())!;
        var attr = (JsonStringEnumMemberNameAttribute?)Attribute.GetCustomAttribute(member, typeof(JsonStringEnumMemberNameAttribute));
        return attr?.Name ?? value.ToString();
    }

    private static Dictionary<string, TEnum> BuildNames<TEnum>() where TEnum : struct, Enum
    {
        var map = new Dictionary<string, TEnum>(StringComparer.Ordinal);
        foreach (var v in Enum.GetValues<TEnum>()) map[NameOf(v)] = v;
        return map;
    }
}
