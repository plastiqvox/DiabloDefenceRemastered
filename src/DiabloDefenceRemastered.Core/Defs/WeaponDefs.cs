using System.Text.Json;
using System.Text.Json.Serialization;

namespace DiabloDefenceRemastered.Core.Defs;

/// <summary>
/// 무기 <c>weapons[]</c> (설계서 6.8). 레벨 표는 열 방식(키마다 길이 max_level 배열, 값 float?).
/// null 은 패턴의 NullableKeys 에서만: duration null = 상시, cooldown null = 발동 없음.
/// 진화 무기는 <see cref="BaseWeapon"/> 의 최고 레벨 값 위에 <see cref="Override"/> 와 추가 효과를 얹고 레벨 표가 없다.
/// </summary>
public sealed record WeaponDef : IDef
{
    // 무기 = 키 주문(2026-11-29 사용자 "자동스킬 없애고" — 예전 active 구분과 저절로 쏘는 자동 무기를 없앰): 쿨이 차도 저절로 쏘지 않고
    // 주문 칸 키(무기 칸 순서의 N 번째, Q W E R)를 누르면 ManaCost 를 내고 쏜다.
    /// <summary>키로 쓸 때 드는 마나.</summary>
    public float ManaCost { get; init; }
    /// <summary>
    /// 키 주문 시전 시간(초, 2026-11-15 사용자 결정 "캐스팅 모션", "강한 상위 마법일수록 모션이 크게", "시전 중 제자리"). 누른 틱에 마나·쿨을 내고
    /// 이 시간 동안 제자리에서 시전 그림 → 끝나는 틱에 쏜다. 0 이면 누른 틱에 바로.
    /// </summary>
    public float CastTime { get; init; }
    /// <summary>영구 해금 전엔 보상 후보에 나오지 않음(2026-11-15 — <c>rules.meta.upgrades[].unlocks</c>).</summary>
    public bool MetaLocked { get; init; }
    /// <summary>
    /// 플레이어 후보(2026-12-04 사용자 "코프스·플레임 웨이브 제외, 독·비전 등은 일단 제외 — 나중에 적들이 쓰는 마법으로 둘지도"): false 면 레벨업·상자·시작 마법서·해금 후보에서 빠진다.
    /// 정의·그림·소리는 남겨 둔다(치트 <c>learn</c> 은 그대로 배움 — 미리보기·시험용).
    /// </summary>
    public bool Offered { get; init; } = true;
    /// <summary>
    /// 주문 서클 1~5(2026-11-17 사용자 결정). 높을수록 늦게 열리고(<c>rules.rooms.circle_from</c> — 방 깊이) 마나·쿨·시전이 크다.
    /// 같은 서클끼리는 힘 예산을 맞추고 모양(한 대상·범위·제어·지속)만 다르게 — 고를 때 고민이 생기게.
    /// </summary>
    public int Circle { get; init; } = 1;
    /// <summary>원소(2026-11-18 사용자 결정 "불·전기·얼음 차별성" — <c>Elements</c>): 불 = 탐, 번개 = 피해 폭·감전, 냉기 = 둔화·얼음, 비전 = 없음. 적 저항이 원소별로 깎는다.</summary>
    public Element Element { get; init; }
    /// <summary>
    /// 불 원소의 탐(2026-11-30 사용자 "모든 불 마법이 타면 안 될 듯" → 지속형만): <see cref="BurnMode.None"/> = 맞힘 피해만(파이어볼트·파이어볼·플레임 웨이브·하이드라·시체 폭발),
    /// <see cref="BurnMode.Ground"/> = 장판 틱만(메테오 떨어진 자리 불 — 돌 폭발은 안 태움), <see cref="BurnMode.All"/> = 모든 맞힘(파이어월·인페르노). 기본 None.
    /// </summary>
    public BurnMode Burn { get; init; }
    public required string Id { get; init; }
    public string Name { get; init; } = "";
    public IconDef? Icon { get; init; }
    /// <summary>
    /// 발동할 때 주인공이 재생할 시전 그림(기획 5.1). cast_fire / cast_lightning / cast_magic, 근접 무기는 attack(v0.6, 직업 단계).
    /// 클립은 고른 직업의 그림 묶음에서 찾는다(5.3).
    /// </summary>
    public ClipKind CastClip { get; init; } = ClipKind.CastMagic;
    /// <summary>이 무기를 고를 수 있는 직업(v0.6, 6.8). 비면 모든 직업. 레벨업 후보·<c>--weapons</c> 가 <c>World.HeroClass</c> 로 거른다.</summary>
    public IReadOnlyList<DefRef<HeroClassDef>> Classes { get; init; } = [];
    /// <summary>
    /// 이 무기가 쓰는 자원 묶음(v0.6, 6.17 — 헬파이어 마법 그림). 레벨업 후보는 <c>requires ⊆ 스테이지 requires ∪ 직업 requires</c> 인 무기만 —
    /// PC 의 묶음이 아니라 정의로 거르므로 후보가 묶음 유무로 바뀌지 않는다(결정성).
    /// </summary>
    public IReadOnlyList<ContentBundle> Requires { get; init; } = [];
    /// <summary>
    /// 발사 패턴 type(<see cref="PartKind.FirePattern"/> 등록 이름). 진화 무기는 비워 재료 무기 것을 쓴다.
    /// 로더는 등록 여부만 검사하고, 레벨 표 키·단조성(13.5-2)은 WP3 검사기가 본다.
    /// </summary>
    [PartType(PartKind.FirePattern)]
    public string? Pattern { get; init; }

    /// <summary>방패(2026-12-24): 스킬 줄의 키로 쓰지만 마나·시전 시간 없이 바로 켜지고, 다른 주문을 시전하는 중에도 켜진다(<c>HeroGuard</c>).</summary>
    [JsonIgnore]
    public bool Guard => Pattern is "frost_shield" or "spark_shield";

    /// <summary>프리징 스트라이크(2026-12-27): 처음 누르면 검을 들고, 든 동안 같은 키가 한 번씩 휘두르기가 된다(<c>HeroStrike</c>).</summary>
    [JsonIgnore]
    public bool Strike => Pattern is "strike";

    [PartKind(PartKind.Targeting)]
    public PartDef? Targeting { get; init; }
    public DefRef<ProjectileDef>? Projectile { get; init; }
    /// <summary>받아치면 몸에서 사방으로 튀는 투사체(2026-12-24 라이트닝 실드 — <c>HeroGuard.TryParry</c>). 수와 피해는 레벨 표 <c>bolt_count</c>·<c>bolt_damage</c>.</summary>
    public DefRef<ProjectileDef>? ParryProjectile { get; init; }
    /// <summary>장판 패턴처럼 투사체 대신 이펙트를 쓰는 무기.</summary>
    public EffectRef? Effect { get; init; }
    public int MaxLevel { get; init; }
    /// <summary>레벨 무관 고정값(turn_rate, lifetime, burst_interval, knockback, hit_interval, rotation …).</summary>
    public IReadOnlyDictionary<string, float> Base { get; init; } = new Dictionary<string, float>();
    public IReadOnlyDictionary<string, float?[]> Levels { get; init; } = new Dictionary<string, float?[]>();

    public DefRef<WeaponDef>? BaseWeapon { get; init; }
    public WeaponOverrideDef? Override { get; init; }

    [PartKind(PartKind.WeaponEffect)]
    public IReadOnlyList<PartDef> OnHit { get; init; } = [];
    [PartKind(PartKind.WeaponEffect)]
    public IReadOnlyList<PartDef> OnExplode { get; init; } = [];
    [PartKind(PartKind.WeaponEffect)]
    public IReadOnlyList<PartDef> OnCrit { get; init; } = [];
}

/// <summary>
/// 진화 무기의 덮어쓰기. 투사체·이펙트 참조는 이름 있는 속성, 나머지 수치 키(레벨 표 키·base 키)는 <see cref="Values"/> 에 모인다.
/// 받을 수 있는 수치 키인지는 WP3 이 검사한다.
/// </summary>
public sealed record WeaponOverrideDef
{
    public DefRef<ProjectileDef>? Projectile { get; init; }
    public EffectRef? ExplosionEffect { get; init; }
    public EffectRef? HitEffect { get; init; }
    public EffectRef? Effect { get; init; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Values { get; init; }
}

/// <summary>패시브 <c>passives[]</c>. per_level 키 ∈ <see cref="StatKey"/>(13.5-9).</summary>
public sealed record PassiveDef : IDef
{
    /// <summary>영구 해금 전엔 보상 후보에 나오지 않음(2026-11-15 — <c>rules.meta.upgrades[].unlocks</c>).</summary>
    public bool MetaLocked { get; init; }
    public required string Id { get; init; }
    public string Name { get; init; } = "";
    /// <summary>카드 첫 줄 설명(2026-11-15 발동 패시브 — "적을 맞힐 때마다 중첩" 처럼 조건을 알려 줌). 없으면 수치 줄만.</summary>
    public string? Desc { get; init; }
    public IconDef? Icon { get; init; }
    public int MaxLevel { get; init; }
    public IReadOnlyDictionary<StatKey, float> PerLevel { get; init; } = new Dictionary<StatKey, float>();
    /// <summary>
    /// 레벨별 효과(v0.9.4, 6.20 ⑯ — 계약, JSON <c>levels</c>, 선택): <c>Levels[k]</c> = Lv(k+1) 에 더하는 값. 레벨 L 의 효과 = 앞 L 개의 합.
    /// <see cref="PerLevel"/> 와 함께 쓰면 오류, 길이 ≠ <see cref="MaxLevel"/> 이면 오류(13.5 보탬). 카드 효과 줄 = 다음 레벨의 항목(<c>Build.PassiveLines</c>).
    /// </summary>
    public IReadOnlyList<IReadOnlyDictionary<StatKey, float>>? Levels { get; init; }
    public OnAcquireDef? OnAcquire { get; init; }
    /// <summary>
    /// 직업 특성(v0.6.1, 6.16): 참이면 레벨업·상자·<c>--passives</c> 후보에 안 나오고 직업 <c>traits</c> 로만 붙는다(1레벨, 슬롯을 쓰지 않음).
    /// 13.5-21: 특성은 <c>max_level</c> 1·진화의 짝 패시브가 아님.
    /// </summary>
    public bool Trait { get; init; }
    /// <summary>이 패시브를 고를 수 있는 직업(v0.6.1). 비면 모든 직업.</summary>
    public IReadOnlyList<DefRef<HeroClassDef>> Classes { get; init; } = [];
    /// <summary>
    /// 축복 패시브(v0.7, 6.9 — 기획 6절): 패시브 칸을 쓰지 않고 <c>Hero.Blessings</c>(8칸)에, 성소 창에만 나온다(레벨업·채움·마법서·상자 후보 밖).
    /// 레벨 있음, 진화의 짝이 아님, <see cref="Trait"/> 와 함께 참이면 오류(13.5-23).
    /// </summary>
    public bool Blessing { get; init; }
    /// <summary>
    /// 마법서 새 패시브 후보에 나오는가(2026-11-18 육성 개편 1단계 — 능력치형 패시브 활력·마력 증폭·정신 집중은 레벨업 능력치 카드와 같은 키라 후보에서 뺌, JSON <c>offer: false</c>).
    /// 정의는 남는다(<c>--passives</c>·가진 것의 강화는 그대로).
    /// </summary>
    public bool Offer { get; init; } = true;
    /// <summary>
    /// 이 패시브가 붙는 원소(2026-12-04 보상 문 재편 — gdd 74.4, JSON <c>element</c>). 원소 표시 엘릭서(<c>cards.element_tag</c>)가 그 원소 패시브를 먼저 낸다.
    /// null = 원소 없는 패시브(회피 숙련 등 — 어느 엘릭서에서나 나옴).
    /// </summary>
    public Element? Element { get; init; }
}

public sealed record OnAcquireDef
{
    public float Heal { get; init; }
    public int Gold { get; init; }
}

/// <summary>진화 <c>evolutions[]</c>. JSON 에 id 가 없어 결과 무기 ID 를 ID 로 쓴다.</summary>
public sealed record EvolutionDef : IDef
{
    public required DefRef<WeaponDef> Weapon { get; init; }
    public required DefRef<PassiveDef> Passive { get; init; }
    public required DefRef<WeaponDef> Result { get; init; }
    /// <summary>이 진화를 쓸 수 있는 직업(v0.6.1). 비면 모든 직업.</summary>
    public IReadOnlyList<DefRef<HeroClassDef>> Classes { get; init; } = [];

    [JsonIgnore]
    public string Id => Result.Id;
}

/// <summary>
/// 획득물 종류. <see cref="Reward"/>(v0.7, JSON <c>reward</c>) = 문 보상 물체 — 몸에 닿아야 먹히고 끌어당김·수명·상한 정리 밖, 상태와 상관없이 늘 집힌다(6.9·6.18).
/// v0.9.1(V9, 6.19 "물약 칸"): <see cref="PotionStack"/>(JSON <c>potion_stack</c>) = 체력 물약 — 닿으면 물약 칸에 하나 쌓인다(바로 마시지 않음). 칸이 가득이면 안 집힌다(그대로 남음).
/// v0.8 까지의 <c>heal</c>(닿는 순간 <c>amount</c> 회복)을 바꿨다 — 6.19 의 <c>PickupEffect.PotionStack</c> 은 이 열거형 값이다(13장 WP1g 구현 기록).
/// </summary>
/// <summary>주문 원소(2026-11-18, JSON <c>magic</c>·<c>fire</c>·<c>lightning</c>·<c>cold</c>·<c>poison</c>·<c>wind</c> — 독 2026-11-18, 바람 2026-12-04). 기본 비전.</summary>
public enum Element : byte { Magic, Fire, Lightning, Cold, Poison, Wind }

/// <summary>불 무기가 탐을 거는 맞힘(2026-11-30, JSON <c>burn</c>: <c>none</c>·<c>ground</c>·<c>all</c> — <see cref="WeaponDef.Burn"/>).</summary>
public enum BurnMode : byte { None, Ground, All }

/// <summary>적 원소 저항(2026-11-18): 받는 피해 × (1 − 값). 음수면 약점(−0.25 = 25% 더). 범위 −1..0.9.</summary>
public sealed record ResistDef
{
    public float Magic { get; init; }
    public float Fire { get; init; }
    public float Lightning { get; init; }
    public float Cold { get; init; }
    public float Poison { get; init; }
    public float Wind { get; init; }

    public float Of(Element e) => e switch { Element.Fire => Fire, Element.Lightning => Lightning, Element.Cold => Cold, Element.Poison => Poison, Element.Wind => Wind, _ => Magic };
}

public enum PickupKind : byte { Xp, Gold, PotionStack, Surge, Magnet, Chest, Reward, ManaPotionStack, RejuvPotionStack }   // 끝 둘 2026-11-15 마나·회복 물약

/// <summary>획득물 <c>pickups[]</c> (기획 11.1). 경험치 보석은 드롭 표가 아니라 규칙(죽으면 항상 1개).</summary>
public sealed record PickupDef : IDef
{
    public required string Id { get; init; }
    public PickupKind Kind { get; init; }
    public required PickupDrawDef Draw { get; init; }
    /// <summary>[최소, 최대] — 경험치 보석 색 고르기(값 범위).</summary>
    public int[]? ValueRange { get; init; }
    /// <summary>획득 반경·끌어당김 룬에 반응하는지. false 면 몸에 닿아야 먹힌다.</summary>
    public bool Magnet { get; init; }
    /// <summary>가득이면 안 집힘(v0.9.1: <c>potion_stack</c> = 물약 칸이 가득일 때. v0.8 까지는 체력이 가득일 때).</summary>
    public bool SkipWhenFull { get; init; }
    /// <summary>효과량(회복량, 쿨 감소 비율 …).</summary>
    public float? Amount { get; init; }
    public float? Duration { get; init; }
    /// <summary>
    /// 바닥에 남는 시간(초 — 2026-11-24 사용자 "템은 직접 먹어야 함, 일정 시간 지나면 사라지게"). null 이면 늘 남음.
    /// 영구 해금 <c>pickup_life</c> 가 늘린다(<c>MetaProgress.PickupLife</c>). 방 보급·문 보상 물체는 사라지지 않는다.
    /// </summary>
    public float? Life { get; init; }
    /// <summary>
    /// 바닥 그림(v0.9.1 V8 — 원작 <c>items\*</c> 떨어짐 애니 전부를 한 번 돌리고 마지막 프레임에서 멈춤, 프레임 0.05s). 가져오기 확인 전에는 null 이고 <see cref="Draw"/> 가 정식 대체.
    /// 그리기 WP5.
    /// </summary>
    public IconDef? Floor { get; init; }
    /// <summary>떨어짐 그림의 초당 프레임. 없으면 원작 간격(<c>PickupArt.FrameTime</c>). 직접 구운 전리품은 60.</summary>
    public float? FloorFps { get; init; }
    /// <summary>값이 클수록 많이 담긴 그림으로 바꿈(금화·보급 상자·정예 상자). 뒤 단계가 이기고, 가장 작은 단계는 <see cref="Floor"/>.</summary>
    public IReadOnlyList<PickupHeapDef> Heaps { get; init; } = [];
    /// <summary>담긴 물약(<c>Pickup.Potions</c>)을 물체에 겹쳐 그리는 그림(보급 상자). 없으면 물약마다 제 바닥 그림을 물체 옆에 떨어뜨린다(쏟아진 것).</summary>
    public PickupBottlesDef? Bottles { get; init; }
    /// <summary>비운 상자의 그림. 두 단계 보상의 상자는 없으면 <see cref="Floor"/> 그대로, 정예 상자는 이 그림이 있을 때만 연 뒤에 남는다.</summary>
    public IconDef? Opened { get; init; }
    /// <summary>바닥에 떨어진 자리에서 솟는 빛기둥의 색(2026-12-23 — 마법서·엘릭서). 없으면 빛기둥도 없음.</summary>
    public Rgb? Beam { get; init; }
    /// <summary>
    /// 야광(2026-11-29 사용자 "포션, 파편 주변에 광원효과 — 야광 느낌", "그림자도 마찬가지로"): 바닥을 비추는 작은 빛 + 그림 덧칠·둘레 번짐(천천히 숨 쉼),
    /// 빛이 있는 물체는 다른 빛(등불)에 그림자도 드리운다. 그리기 WP5. null 이면 없음.
    /// </summary>
    public PickupGlowDef? Glow { get; init; }
    /// <summary>빛 없이 그림자만 드리움(2026-11-29 사용자 "금은 그림자만"). <see cref="Glow"/> 가 있으면 그림자는 늘 드리운다.</summary>
    public bool Shadow { get; init; }
}

/// <summary>
/// 든 것의 단계(<see cref="PickupDef.Heaps"/>): 값(금화·정예 상자의 강화 횟수)이 <see cref="From"/> 이상이고 담긴 물약이 <see cref="Potions"/> 병 이상이면 이 그림.
/// <see cref="Light"/> = 이 단계의 빛 그림(없으면 <see cref="PickupGlowDef.Light"/>).
/// </summary>
public sealed record PickupHeapDef
{
    public int From { get; init; }
    public int Potions { get; init; }
    public required DefRef<SpriteDef> Sprite { get; init; }
    public DefRef<SpriteDef>? Light { get; init; }
}

/// <summary>
/// 물체에 꽂힌 물약(<see cref="PickupDef.Bottles"/>). 물체 그림과 칸·원점·프레임이 같고, 방향 칸에 자리와 종류를 넣는다(<c>PickupArt.BottleCell</c>).
/// <see cref="Light"/> = 약액의 빛만 찍은 그림, <see cref="Body"/> = 그 세기.
/// </summary>
public sealed record PickupBottlesDef
{
    public required DefRef<SpriteDef> Sprite { get; init; }
    public DefRef<SpriteDef>? Light { get; init; }
    public float Body { get; init; } = 0.8f;
}

/// <summary>
/// 획득물 야광(<see cref="PickupDef.Glow"/>): 빛 색·바닥 빛 반경(월드 px)·세기, 그림에 덧칠하는 세기.
/// <see cref="Light"/> 가 있으면 그림 전체 덧칠 대신 스스로 빛나는 부분(병 속 약액, 상자 속 마법서)만 구운 그림을 같은 프레임으로 더한다.
/// </summary>
public sealed record PickupGlowDef
{
    public required Rgb Color { get; init; }
    public float Radius { get; init; } = 56f;
    public float Intensity { get; init; } = 0.8f;
    public float Body { get; init; } = 0.45f;
    public DefRef<SpriteDef>? Light { get; init; }
    /// <summary>빛이 켜지는 나이(초). 상자는 뚜껑이 열린 뒤에 빛이 샌다.</summary>
    public float From { get; init; }
    /// <summary>피의 서약처럼 강약 두 번씩 뛰는 빛.</summary>
    public bool Heartbeat { get; init; }
}

public sealed record PickupDrawDef
{
    /// <summary>코드 그림(<c>"gem"</c>). 있으면 sprite 없음.</summary>
    public string? Procedural { get; init; }
    public Int2? Size { get; init; }
    public Rgb? Color { get; init; }
    public DefRef<SpriteDef>? Sprite { get; init; }
    public float Scale { get; init; } = 1f;
    public Rgb? Tint { get; init; }
    /// <summary>멈춰 둘 프레임(1부터). 없으면 재생 후 마지막 프레임.</summary>
    public int? Frame { get; init; }
}

/// <summary>드롭 표 <c>drop_tables[]</c>. elite_chest 의 value 는 강화 횟수(설계서 6.9).</summary>
public sealed record DropTableDef : IDef
{
    public required string Id { get; init; }
    public IReadOnlyList<DropEntryDef> Entries { get; init; } = [];
}

public sealed record DropEntryDef
{
    public required DefRef<PickupDef> Pickup { get; init; }
    public float Chance { get; init; }
    /// <summary>[최소, 최대].</summary>
    public int[]? Value { get; init; }
    /// <summary>강한 적의 표에만 쓴다. 잇달아 이만큼 안 나왔으면 다음에는 반드시 나온다(0 = 없음).</summary>
    public int SureAfter { get; init; }
}
