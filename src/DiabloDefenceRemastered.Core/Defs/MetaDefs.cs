namespace DiabloDefenceRemastered.Core.Defs;

/// <summary>
/// 영구 성장(2026-11-15 사용자 결정 "로그라이트 요소 — 영구 재화로 하데스처럼 계속 죽어가면서 성장해서 끝까지 깨는 걸로", 재화는 "방 보상 선택지로",
/// 쓰는 곳은 "마을(트리스트럼) 허브" — M2 전까지는 타이틀의 임시 화면, 강화는 "하데스처럼 여러 가지 선택지를 해금"). 파일 <c>rules/meta.json</c>.
/// 해금 단계는 저장 파일(<c>save.json meta_ranks</c>)에 있고 판 시작 때 <c>RunOptions.MetaRanks</c> 로 들어온다.
/// </summary>
public sealed record MetaRulesDef
{
    public MetaCurrencyDef Currency { get; init; } = new();
    public IReadOnlyList<MetaUpgradeDef> Upgrades { get; init; } = [];
}

public sealed record MetaCurrencyDef
{
    public string Name { get; init; } = "영혼의 파편";
    public IconDef? Icon { get; init; }
}

/// <summary>
/// 해금 하나. 단계 수 = <see cref="Costs"/> 길이(단계마다 비용). 효과는 단계 × 값으로 판 시작 때 적용한다(<c>MetaProgress.ApplyStart</c>):
/// 능력치(짐 <c>Mods</c> — 판 끝까지), 시작 물약, 재추첨, 죽음 거부. <see cref="Unlocks"/> 는 1단계부터 그 무기·패시브(<c>meta_locked</c>)를 보상 후보에 넣는다.
/// <see cref="Requires"/> 가 있으면 그 해금이 1단계 이상이어야 살 수 있다.
/// </summary>
public sealed record MetaUpgradeDef
{
    public required string Id { get; init; }
    public string Name { get; init; } = "";
    public string Desc { get; init; } = "";
    /// <summary>묶음(화면 정렬·마을 NPC 배정 — stats·start·defiance·unlock).</summary>
    public string Category { get; init; } = "";
    public IReadOnlyList<int> Costs { get; init; } = [];
    public IReadOnlyDictionary<StatKey, float> Stats { get; init; } = new Dictionary<StatKey, float>();
    public int Potions { get; init; }
    public int Rerolls { get; init; }
    public int DeathDefiance { get; init; }
    public IReadOnlyList<string> Unlocks { get; init; } = [];
    public string? Requires { get; init; }
    public IconDef? Icon { get; init; }

    public int MaxRank => Costs.Count;
}
