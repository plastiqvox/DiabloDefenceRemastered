namespace DiabloDefenceRemastered.Core.Defs;

/// <summary>
/// 문 보상 종류(v0.8 → v0.9 WP1g, 설계서 6.18·6.19). JSON <c>weapon_cards</c> / <c>weapon_bundle</c> / <c>heal_next_room</c> / <c>shrine</c> / <c>merchant</c>.
/// v0.7 의 <c>blessing_cards</c>·<c>level_up</c>·<c>full_heal</c> 은 없앴다(기획 v0.8.1 11.4 — 레벨업 창과 같거나 위험이 지난 뒤에 오던 것).
/// v0.9: v0.8 의 <c>belt_potions</c>(허리띠 물약)를 없애고 <see cref="HealNextRoom"/>(회복 문 — 그 문을 지나 다음 방에 들어오는 첫 틱에 회복, 사용자 결정 V1 — 양은 2026-11-12 사용자 결정으로 체력 전부에서 최대 체력 × <c>rules.rooms.rewards.heal_amount</c>(0.5))·
/// <see cref="Merchant"/>(상인 방 — 정리 뒤 보상 자리에 상인이 선다, V3·V11)를 더했다.
/// </summary>
public enum RewardKind : byte { WeaponCards, WeaponBundle, HealNextRoom, Shrine, Merchant, MetaShards }

/// <summary>
/// 문 보상 <c>rewards[]</c> (v0.7 → v0.8 WP1f → v0.9 WP1g, 설계서 6.18·6.19, 기획 11.4·13.1). 파일 <c>Data/rewards.json</c> 은 WP3 소유.
/// 정예 상자 보상(기획 <c>reward_elite</c>)은 정의를 두지 않는다 — 중간 보스·보스가 떨군 정예 상자를 <c>RoomFlow</c> 가 <c>GatesExit</c> 로 묶는다.
/// v0.8: 정예·보스 방에도 덤 보상(그 방으로 들어온 문의 보상 — <c>RoomState.Reward</c>)이 있다.
/// 받는 길(WP3): 물체를 주우면 <see cref="Kind"/> 마다 — 마법서 = 보상 대기 +1, 무기 강화 꾸러미 = 무작위 무기 +<c>weapon_levels</c>(2026-11-18: 강화 창 규칙이 있으면 강화 창)·물약·금화,
/// 성소 = 무기 레벨·짐 <c>Mods</c>·<c>Shrines</c>(<c>pick_weapon</c> 이면 창). 줄 카드가 0장이면 <c>단련</c>(<c>rules.level_up.temper</c>)으로 바로 처리한다.
/// v0.9: 회복 문(<see cref="RewardKind.HealNextRoom"/>)은 방 안 물체가 없고(<see cref="Object"/> null 허용 — 들어올 때 회복), 상인(<see cref="RewardKind.Merchant"/>)은
/// <see cref="Merchant"/> 가 가리키는 상인이 보상 자리에 선다(물체 대신 <c>RoomState.Shop</c> — 6.19).
/// 종류마다 필요한 칸이 없거나 다른 종류의 칸이 있으면 로딩 오류(13.5-23 ④, WP7 — <c>DataRules</c>).
/// </summary>
public sealed record RewardDef : IDef
{
    public required string Id { get; init; }
    public string Name { get; init; } = "";
    /// <summary>포탈 위 한 줄 설명(2026-11-15 사용자 결정 "포탈 위에 보상을 대략적으로"). 없으면 이름만.</summary>
    public string? Desc { get; init; }
    public required RewardKind Kind { get; init; }
    /// <summary>방 안 물체(<c>kind: reward</c> 획득물). v0.9: <c>heal_next_room</c>·<c>merchant</c> 만 null(그 밖은 로딩 오류).</summary>
    public DefRef<PickupDef>? Object { get; init; }
    /// <summary>문 위 아이콘(48px)·HUD 방 줄.</summary>
    public IconDef? Icon { get; init; }
    /// <summary><c>weapon_cards</c>: 후보 가중(<c>owned_weapon</c>·<c>new_weapon</c>).</summary>
    public RewardCardsDef? Cards { get; init; }
    /// <summary>창의 건너뛰기 = 회복(<c>heal</c>, 체력 값). v0.8: <c>gold</c> 없앰.</summary>
    public RewardSkipDef? Skip { get; init; }
    /// <summary><c>weapon_bundle</c>: 무작위 무기 레벨·체력 물약·금화(고르지 않음).</summary>
    public RewardBundleDef? Bundle { get; init; }
    /// <summary><c>shrine</c>: 원작 성소 효과(대가 있음, 한 판에 한 번 — 짐 <c>Shrines</c>).</summary>
    public ShrineDef? Shrine { get; init; }
    /// <summary><c>merchant</c>(v0.9): 보상 자리에 서는 상인(그리스월드·아드리아·페핀 — 6.19). 다른 종류에는 적으면 로딩 오류.</summary>
    public DefRef<MerchantDef>? Merchant { get; init; }
    /// <summary>
    /// 물체에 닿으면 열리고 이 물체가 떨어지는 보상(v0.9.1 V8 — 보물 상자 → 책 <c>items\fbook</c>). 두 단계 상태는 <c>Pickup.RewardStage</c>(<c>Closed</c> → <c>Dropped</c>),
    /// 올릴 무기는 여는 틱에 정해 <c>Pickup.RewardChosen</c>(6.19 "보상 물체 둘레 아이콘"). null 이면 한 번 닿기로 받는다.
    /// </summary>
    public DefRef<PickupDef>? Drop { get; init; }
    /// <summary><c>meta_shards</c>(2026-11-15 영구 재화 — 사용자 결정 "방 보상 선택지로"): 주우면 이 판에 모은 영구 재화 +양(<see cref="RewardShardsDef.Amount"/>).</summary>
    public RewardShardsDef? Shards { get; init; }
    public IReadOnlyList<ContentBundle> Requires { get; init; } = [];
}

/// <summary>마법서 카드 후보 가중(6.18).</summary>
public sealed record RewardCardsDef
{
    public float OwnedWeapon { get; init; }
    public float NewWeapon { get; init; }
    /// <summary>가진 패시브 강화·새 패시브 가중(2026-11-15 — 레벨업이 능력치 카드가 되어 패시브도 방 보상에서 얻음).</summary>
    public float OwnedPassive { get; init; }
    public float NewPassive { get; init; }
    /// <summary>
    /// 새 공격 주문 카드만(2026-11-18 판 시작 주문 고르기 — 저주·시체 주문은 뺌, 서클은 <see cref="MaxCircle"/>). 다른 가중은 무시.
    /// </summary>
    public bool ActiveOnly { get; init; }
    /// <summary>새 주문 서클 상한(2026-11-28 사용자 "시작 마법서는 서클 1만") — 방 깊이 상한(<c>circle_from</c>)과 둘 중 작은 쪽. null = 방 깊이 상한만.</summary>
    public int? MaxCircle { get; init; }
    /// <summary>
    /// 문 위 원소 표시(2026-12-04 보상 문 재편 — gdd 74.4, JSON <c>element_tag</c>): 문을 여는 틱에 원소 하나를 붙인다(<c>rules.rooms.rewards.element_owned_chance</c> 로 가진 주문의 원소, 나머지는 후보가 있는 원소 중 균등).
    /// 창은 그 원소 카드(주문 = 주문 원소, 패시브 = <c>PassiveDef.Element</c>)를 먼저 뽑고, 모자라면 원소 없는 패시브 → 나머지로 채운다.
    /// </summary>
    public bool ElementTag { get; init; }
    // 2026-11-29 사용자 "자동스킬 없애고": 무기 줄 거르기(weapon_row — 마법서 = 키 주문, 엘릭서 = 자동 스킬 + 패시브)를 없앴다. 모든 무기가 키 주문이라
    // 마법서는 무기 가중, 엘릭서는 패시브 가중만 둔다.

    /// <summary>주문 카드만 나옴(마법서 — 패시브 가중 0).</summary>
    public bool SpellsOnly => (OwnedWeapon > 0f || NewWeapon > 0f || ActiveOnly) && OwnedPassive <= 0f && NewPassive <= 0f;
    /// <summary>패시브 카드만 나옴(엘릭서 — 무기 가중 0).</summary>
    public bool PassivesOnly => !ActiveOnly && OwnedWeapon <= 0f && NewWeapon <= 0f && (OwnedPassive > 0f || NewPassive > 0f);
}

/// <summary>보상 창 건너뛰기(6.18) — 회복(체력 값). v0.8: 금화(<c>gold</c>)는 없앴다.</summary>
public sealed record RewardSkipDef
{
    public float Heal { get; init; }
    /// <summary>
    /// 건너뛸 수 있나(2026-11-28 — 시작 마법서는 <c>false</c>: 주문 없이 시작하므로 건너뛰면 공격 수단이 없다). 고를 카드가 없는 창은 막혀 있어도 닫힌다.
    /// </summary>
    public bool Allowed { get; init; } = true;
}

/// <summary>
/// 보물 상자 <c>bundle</c>(v0.8 → v0.9, 6.18): 진화 아니고 만렙 아닌 가진 무기·패시브(2026-11-17) 중 무작위 하나 +<see cref="WeaponLevels"/>(없으면 <c>단련</c>) —
/// 2026-11-18 육성 개편 1단계: <c>rules.rooms.upgrade_reward</c> 가 있으면 무작위 대신 강화 창 <see cref="WeaponLevels"/> 번(<c>ProgressionService.QueueUpgrades</c>)
/// + 체력 물약 <see cref="Potions"/>(v0.9.1 — 물약 칸에 쌓임, 가득이면 빠짐. v0.8 의 <c>belt_potions</c>) + 금화 <see cref="Gold"/> [최소, 최대] × 액트 <c>gold_scale</c>.
/// </summary>
public sealed record RewardBundleDef
{
    public int WeaponLevels { get; init; } = 1;
    /// <summary>
    /// 물약 수(v0.9.1 — 물약 칸, 6.19). 칸이 가득이면 넘는 만큼은 빠진다(마시지 않는다).
    /// 2026-11-15 마나 물약: 한 병마다 체력·마나 물약 중 적게 가진 쪽(같으면 체력, 그쪽이 가득이면 다른 쪽) — <see cref="RejuvChance"/> 확률로 대신 회복 물약.
    /// </summary>
    public int Potions { get; init; }
    /// <summary>물약 한 병이 회복 물약이 될 확률(2026-11-15, 상자 0.1 — 회복 칸이 가득이면 그냥 체력·마나).</summary>
    public float RejuvChance { get; init; }
    /// <summary>[최소, 최대] × 액트 <c>gold_scale</c>. null 이면 금화 없음.</summary>
    public int[]? Gold { get; init; }
}

/// <summary>
/// 성소 효과(v0.8, 6.18 — 기획 v0.8.1 11.4 원작 성소). 칸 이름은 기획 13.1 과 같다. 2026-12-04 원소의 성소 칸(<see cref="ElementWeapons"/>·<see cref="OtherWeapons"/>)을 더했다.
/// </summary>
public sealed record ShrineDef
{
    /// <summary>진화 아닌 가진 무기 모두 +n(만렙은 안 오름).</summary>
    public int AllWeapons { get; init; }
    /// <summary>0 이 아니면 그중 무작위 하나는 <see cref="AllWeapons"/> 대신 이 값(Lv1 무기는 고르지 않음, 방 난수 Drop).</summary>
    public int RandomWeapon { get; init; }
    /// <summary>0 이 아니면 고른 무기 하나 +n — 창(<c>LevelUpOffer.Source = Shrine</c>), 후보 = <see cref="PickMaxLevel"/> 이하 진화 아닌 무기.</summary>
    public int PickWeapon { get; init; }
    public int PickMaxLevel { get; init; }
    /// <summary>
    /// 원소의 성소(2026-12-04 — 음산한 성소를 대체, gdd 74.4): 문의 원소(<c>RoomState.Tag</c> — 가진 진화 아닌 주문의 원소 중 하나) 주문 모두 +n.
    /// 0 이 아니면 진화 아닌 주문의 원소가 둘 이상일 때만 나온다(하나뿐이면 대가 없는 +1 이라).
    /// </summary>
    public int ElementWeapons { get; init; }
    /// <summary>원소의 성소: 그 원소가 아닌 진화 아닌 주문 모두 +n(음수 — Lv1 주문은 내려가지 않음).</summary>
    public int OtherWeapons { get; init; }
    /// <summary>판 끝까지 가는 능력치 더하기(짐 <c>Mods</c>).</summary>
    public IReadOnlyDictionary<StatKey, float> Stats { get; init; } = new Dictionary<StatKey, float>();
}

/// <summary>
/// 영구 재화 보상의 양(2026-11-15): round((<see cref="Base"/> + <see cref="PerRoom"/> × 방 자리) × 방 종류 배율). 깊은 방일수록, 정예·보스 방은 더 많다.
/// 모은 양은 판 기록(<c>RunStats.Shards</c>)에 쌓이고 판이 끝나면(죽어도) 저장 파일로 들어간다.
/// </summary>
public sealed record RewardShardsDef
{
    public float Base { get; init; } = 10f;
    public float PerRoom { get; init; } = 2f;
    public float EliteMul { get; init; } = 1.5f;
    public float BossMul { get; init; } = 2f;

    public int Amount(int roomIndex, RoomKind kind)
    {
        var mul = kind switch { RoomKind.Elite => EliteMul, RoomKind.Boss => BossMul, _ => 1f };
        return (int)MathF.Round((Base + PerRoom * Math.Max(0, roomIndex)) * mul, MidpointRounding.AwayFromZero);
    }
}
