namespace DiabloDefenceRemastered.Core.Defs;

/// <summary>
/// 방 등불(파일 <c>rules/lantern.json</c>). 2026-11-21 사용자 결정 "횃불이 랜덤한 버프 영역을 제공하는 건, 빛·어둠이 아니라":
/// 1단계의 빛 게이지·시야 줄어듦·어둠 속 적 피해 × 0.5 를 걷고, 켠 등불 둘레가 무작위 버프 영역이 된다(<see cref="LampRulesDef"/>).
/// 대성당의 어두운 분위기(스테이지 조명)는 그대로다.
/// </summary>
public sealed record LanternRulesDef
{
    /// <summary>방 안 등불. 없으면 등불 없음.</summary>
    public LampRulesDef? Lamps { get; init; }
    /// <summary>
    /// 등불을 쓰는 액트(스테이지 ID — 2026-11-21 사용자 "성당 전용 기믹으로"). 빈 목록이면 모든 액트(시험). 목록 밖 액트는 등불 없음.
    /// </summary>
    public IReadOnlyList<string> Stages { get; init; } = [];
}

/// <summary>
/// 방 안 등불: 방마다 <see cref="Count"/> 개를 걸을 수 있는 바닥에 서로 떨어뜨려 놓고(처음엔 꺼짐),
/// 주인공이 <see cref="KindleRadius"/> 안에 <see cref="KindleTime"/> 초 머물면 켜진다(사용자 "반경 안에 오래 있어야" — 벗어나면 진행이 두 배로 줄어듦).
/// 버프는 방에 놓을 때 등불마다 <see cref="Buffs"/> 중 하나(저주 확률 → 묶음 안 가중치)로 정한다 — 켜기 전엔 모름(미리 보기 <see cref="RevealChance"/> 에 걸리면 보임). 켜진 동안 반경 <see cref="Radius"/> 안에 서면 그 버프를 받고,
/// 나가도 <see cref="Linger"/> 초 남는다(사용자 결정 "영역 안 + 나가도 3초").
/// <see cref="Burn"/> 초 타면 꺼지고 <see cref="Cooldown"/> 초 뒤 다시 켤 수 있다(다시 켜도 같은 버프 — 등불마다 처음 한 번 고름).
/// 적은 등불을 끄지 않는다(2026-11-21 사용자 "디펜스보단 서바이버로 — 지키는 건 스트레스" — 적 수만큼 꺼지던 douse 를 뺌).
/// </summary>
public sealed record LampRulesDef
{
    public int Count { get; init; } = 4;
    public float Radius { get; init; } = 160f;
    public float Burn { get; init; } = 30f;
    public float Cooldown { get; init; } = 10f;
    public float KindleRadius { get; init; } = 60f;
    public float KindleTime { get; init; } = 2f;
    /// <summary>등불끼리·주인공 시작 자리와의 최소 거리(px).</summary>
    public float Spacing { get; init; } = 280f;
    /// <summary>영역을 나간 뒤 버프가 남는 시간(초).</summary>
    public float Linger { get; init; } = 3f;
    /// <summary>첫 판(<c>RunOptions.FirstRun</c>)이면 이 방 번호부터 등불을 놓는다(2026-11-22 개념 순서 — 등불은 4번 방부터). 0 이면 늘.</summary>
    public int FirstRunFromRoom { get; init; }
    /// <summary>
    /// 저주(2026-11-24 사용자 "버프는 랜덤으로, 디버프도 나올 수 있는 조건도"): <see cref="CurseFromRoom"/> 번 방부터 등불마다 이 확률로 저주 불(<see cref="LampBuffDef.Curse"/>)을 고른다.
    /// 저주 불이 없거나 앞 방이면 늘 버프.
    /// </summary>
    public float CurseChance { get; init; }
    public int CurseFromRoom { get; init; }
    /// <summary>미리 보기(2026-11-24 "버프가 뭔지 미리 알 수 있는 확률"): 방에 놓을 때 등불마다 이 확률로 켜기 전에 불꽃 색·이름이 보인다.</summary>
    public float RevealChance { get; init; }
    /// <summary>등불 버프 종류(켤 때 가중치로 하나).</summary>
    public IReadOnlyList<LampBuffDef> Buffs { get; init; } = [];
}

/// <summary>등불 버프 하나 — 이름·불꽃 색·주인공 능력치 더하기(<c>HeroStats.Recompute</c> 가 버프가 있는 동안 더함)·뽑기 가중치.</summary>
public sealed record LampBuffDef
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public Rgb Color { get; init; } = Rgb.White;
    public int Weight { get; init; } = 100;
    /// <summary>저주 불(능력치를 깎음) — 저주 확률(<see cref="LampRulesDef.CurseChance"/>)에 걸렸을 때만 이 묶음에서 고른다.</summary>
    public bool Curse { get; init; }
    public IReadOnlyDictionary<StatKey, float> Stats { get; init; } = new Dictionary<StatKey, float>();
}
