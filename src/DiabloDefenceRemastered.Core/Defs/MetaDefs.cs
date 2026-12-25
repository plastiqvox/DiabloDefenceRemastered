namespace DiabloDefenceRemastered.Core.Defs;

/// <summary>
/// 영구 성장(2026-11-15 사용자 결정 "로그라이트 요소 — 영구 재화로 하데스처럼 계속 죽어가면서 성장해서 끝까지 깨는 걸로", 재화는 "방 보상 선택지로",
/// 쓰는 곳은 "마을(트리스트럼) 허브", 강화는 "하데스처럼 여러 가지 선택지를 해금"). 파일 <c>rules/meta.json</c>.
/// 해금 단계는 저장 파일(<c>save.json meta_ranks</c>)에 있고 판 시작 때 <c>RunOptions.MetaRanks</c> 로 들어온다.
/// 2026-11-20 육성 2단계(사용자 결정 "마을이랑 영구 재화가 끝나야 밸런스 가능", "메뉴형 마을 먼저", "계획대로"): 해금을 마을 NPC 다섯(<see cref="Npcs"/>)에게 묶고
/// 계층 둘(<see cref="Tiers"/> — 2계층은 해골왕 첫 클리어 뒤)로 나눈다. 능력치 해금은 레벨업 능력치 카드를 판 시작에 받는 꼴(<see cref="MetaUpgradeDef.StartCards"/>).
/// </summary>
public sealed record MetaRulesDef
{
    public MetaCurrencyDef Currency { get; init; } = new();
    /// <summary>마을 NPC(화면 탭 순서). 해금의 <see cref="MetaUpgradeDef.Npc"/> 가 가리킨다.</summary>
    public IReadOnlyList<MetaNpcDef> Npcs { get; init; } = [];
    /// <summary>1 보다 높은 계층이 열리는 조건. 없는 계층(1 포함)은 늘 열림.</summary>
    public IReadOnlyList<MetaTierDef> Tiers { get; init; } = [];
    public IReadOnlyList<MetaUpgradeDef> Upgrades { get; init; } = [];
    /// <summary>해금 이정표(2026-12-04 — gdd 74.5): 판에서 그 방을 처음 넘으면 주문 서클·잠긴 주문·패시브·마을 계층이 열린다(파편으로 사지 않음).</summary>
    public IReadOnlyList<MetaMilestoneDef> Milestones { get; init; } = [];
    /// <summary>없앤 해금(2026-12-04 — 케인 주문 해금을 이정표로 옮김): 저장에 단계가 남아 있으면 쓴 파편을 돌려주고 지운다(<c>SaveBook</c> 읽을 때).</summary>
    public IReadOnlyList<MetaRetiredDef> Retired { get; init; } = [];
}

/// <summary>
/// 해금 이정표(2026-12-04 보상·해금 재설계 — gdd 74.5, 사용자 "액트를 깨야 어둠파편 업글요소 해금되게할것, 스펠도 해금??"):
/// 판이 액트 <see cref="Stage"/> 의 <see cref="Room"/> 번 방(중간 보스·보스 방)을 넘으면(그 방을 정리하고 다음 방에 닿거나, 마지막 방이면 이김) 저장 <c>milestones</c> 에 남는다.
/// 넘은 이정표의 <see cref="Circles"/> 서클 새 주문과 <see cref="Unlocks"/>(<c>meta_locked</c> 무기·패시브)가 보상 후보에 나온다. 마을 계층은 <see cref="MetaTierDef.Milestone"/> 이 가리킨다.
/// 어느 이정표에도 없는 서클은 처음부터 열림.
/// </summary>
public sealed record MetaMilestoneDef
{
    public required string Id { get; init; }
    /// <summary>결과 화면·마을에 보이는 이름(<c>로트피스트 첫 처치</c>).</summary>
    public string Name { get; init; } = "";
    public required string Stage { get; init; }
    public int Room { get; init; }
    public IReadOnlyList<int> Circles { get; init; } = [];
    public int FirstShards { get; init; }
    public int RepeatShards { get; init; }
    public int ChoiceCircle { get; init; }
    public IReadOnlyList<string> Unlocks { get; init; } = [];
}

/// <summary>없앤 해금 하나: 저장에 남은 단계만큼 <see cref="Costs"/> 앞쪽 합을 돌려준다(그 해금이 있던 때의 비용).</summary>
public sealed record MetaRetiredDef
{
    public required string Id { get; init; }
    public IReadOnlyList<int> Costs { get; init; } = [];
}

public sealed record MetaCurrencyDef
{
    public string Name { get; init; } = "어둠 파편";
    public IconDef? Icon { get; init; }
}

/// <summary>마을 NPC 하나(메뉴형 마을의 탭 — 걷는 마을이 생기면 같은 데이터를 그 자리 NPC 에 붙인다). <see cref="Empty"/> = 해금이 아직 없을 때 하는 말.</summary>
public sealed record MetaNpcDef
{
    public required string Id { get; init; }
    public string Name { get; init; } = "";
    /// <summary>한 줄 역할(예: "치유사 — 생존").</summary>
    public string Role { get; init; } = "";
    public string Greeting { get; init; } = "";
    public string Empty { get; init; } = "";
    public IconDef? Icon { get; init; }
}

/// <summary>
/// 계층 열림 조건: 액트(스테이지 정의 ID) <see cref="Clear"/> 를 한 번 이상 이김(저장 <c>act_clears</c>), 또는 이정표 <see cref="Milestone"/> 을 넘음(2026-12-04 — 저장 <c>milestones</c>).
/// 둘 중 하나만 적는다. <see cref="Label"/> = 잠겼을 때 보이는 말.
/// </summary>
public sealed record MetaTierDef
{
    public int Tier { get; init; }
    public string? Clear { get; init; }
    public string? Milestone { get; init; }
    public string Label { get; init; } = "";
}

/// <summary>
/// 해금 하나. 단계 수 = <see cref="Costs"/> 길이(단계마다 비용). 효과는 단계 × 값으로 판 시작 때 적용한다(<c>MetaProgress.ApplyStart</c>):
/// 시작 카드(레벨업 능력치 카드의 능력치를 장 수만큼 — 짐 <c>Mods</c>, 판 끝까지), 능력치, 시작 물약, 재추첨, 죽음 거부.
/// <see cref="Unlocks"/> 는 1단계부터 그 무기·패시브(<c>meta_locked</c>)를 보상 후보에 넣는다. <see cref="UpgradeCards"/> 는 강화 창 카드 수(단계마다 +n). <see cref="LampKindle"/>·<see cref="LampBurn"/>·<see cref="LampCurse"/>·<see cref="LampReveal"/> 은 방 등불 켜는·타는 시간·저주·미리 보기 확률(<c>MetaProgress.Lamp</c>).
/// <see cref="Requires"/> 가 있으면 그 해금이 1단계 이상이어야 살 수 있다. <see cref="Tier"/> 가 열리지 않았으면 살 수 없다.
/// </summary>
public sealed record MetaUpgradeDef
{
    public required string Id { get; init; }
    public string Name { get; init; } = "";
    public string Desc { get; init; } = "";
    /// <summary>묶음(stats·start·defiance·unlock — 옛 화면 정렬, 2단계부터는 <see cref="Npc"/> 가 묶음).</summary>
    public string Category { get; init; } = "";
    /// <summary>맡은 마을 NPC(<see cref="MetaRulesDef.Npcs"/> ID). 없으면 마을 화면의 첫 NPC.</summary>
    public string? Npc { get; init; }
    /// <summary>계층(1 = 처음부터, 2 = <see cref="MetaRulesDef.Tiers"/> 조건 뒤).</summary>
    public int Tier { get; init; } = 1;
    public IReadOnlyList<int> Costs { get; init; } = [];
    /// <summary>단계마다 받는 시작 카드(<c>rules.level_up.stat_cards</c> ID → 장 수).</summary>
    public IReadOnlyDictionary<string, int> StartCards { get; init; } = new Dictionary<string, int>();
    public IReadOnlyDictionary<StatKey, float> Stats { get; init; } = new Dictionary<StatKey, float>();
    public int Potions { get; init; }
    /// <summary>
    /// 단계마다 물약 주머니 단계(<c>Hero.PotionSlotsLevel</c> — 칸 +1)·빠른 물약 단계(<c>PotionSpeedLevel</c>)를 판 시작에 더함
    /// (2026-11-28 사용자 "치유사 관련 업그레이드는 마을에서" — 던전 페핀이 금화로 팔던 것을 마을 페핀 해금으로). <c>rules.hero.potions</c> 의 상한까지.
    /// </summary>
    public int PotionSlots { get; init; }
    public int PotionSpeed { get; init; }
    public int Rerolls { get; init; }
    public int DeathDefiance { get; init; }
    public int UpgradeCards { get; init; }
    /// <summary>단계당 방에 추가할 횃불 수와 점화 시 돌려받을 체력 피해의 비율(0~1).</summary>
    public int LampCount { get; init; }
    public float LampHealPct { get; init; }
    /// <summary>방 등불(2026-11-24 사용자 "등불 버프 얻는 시간을 영구 재화로 업그레이드" — 버프 시간·켜는 시간·좋은 등불·미리 보기): 단계마다 켜는 시간에 더할 초(음수 = 빨리 켬)·타는 시간에 더할 초.</summary>
    public float LampKindle { get; init; }
    public float LampBurn { get; init; }
    /// <summary>단계마다 등불 저주 확률에 더할 값(음수 = 좋은 등불이 잘 나옴)·미리 보기 확률에 더할 값.</summary>
    public float LampCurse { get; init; }
    public float LampReveal { get; init; }
    /// <summary>단계마다 떨어진 물약·룬(<c>PickupDef.Life</c> 가 있는 것)이 사라지기까지 더할 초(2026-11-24 사용자 "일정 시간 지나면 사라지게, 이것도 투자하는 요소로").</summary>
    public float PickupLife { get; init; }
    public IReadOnlyList<string> Unlocks { get; init; } = [];
    public string? Requires { get; init; }
    public IconDef? Icon { get; init; }

    public int MaxRank => Costs.Count;
}
