namespace DiabloDefenceRemastered.Core.Defs;

/// <summary>
/// 등불(2026-11-20 사용자 결정 "이 게임만의 특징 — 빛과 어둠", 1단계): 주인공 빛을 자원으로. 파일 <c>rules/lantern.json</c>.
/// 게이지 0..<see cref="Max"/> 가 빛 반경(= 시야 반경)을 정한다 — 반경 = 스테이지 빛 반경 × (<see cref="MinRadiusFrac"/> → 1, 게이지 비율로).
/// 방(생존·정리 단계)에서 초당 <see cref="Decay"/> 씩 줄고, 방 안 등불(<see cref="Lamps"/>)을 켜거나 그 빛 안에 서면 찬다. 방마다 <see cref="Start"/> 로 시작.
/// 어떤 빛도 닿지 않은 적은 받는 피해 × <see cref="DarkTakenMul"/>(<c>Lantern.IsLit</c> — 주인공 시야 안·켜진 방 등불·불 장판 둘레·타는 적·언 적).
/// </summary>
public sealed record LanternRulesDef
{
    public float Max { get; init; } = 100f;
    public float Start { get; init; } = 100f;
    /// <summary>초당 줄어드는 양(생존·정리 단계에서만).</summary>
    public float Decay { get; init; } = 2f;
    /// <summary>게이지 0 일 때 빛 반경 = 스테이지 빛 반경 × 이 값.</summary>
    public float MinRadiusFrac { get; init; } = 0.6f;
    /// <summary>빛이 닿지 않은 적이 받는 피해 배율.</summary>
    public float DarkTakenMul { get; init; } = 0.5f;
    /// <summary>주인공 빛 중심부 = 시야 반경 × 이 값(2026-11-21 — 이 안만 밝음, 그 밖 시야 테두리는 보이지만 어둑함: 어둠의 손해가 화면에 보이게).</summary>
    public float LitCoreFrac { get; init; } = 0.6f;
    /// <summary>주인공 불 장판(불 원소 무기의 장판)이 밝히는 둘레 = 장판 반경 + 이 값(px).</summary>
    public float FireLightPad { get; init; } = 40f;
    /// <summary>방 안 등불(2026-11-21 사용자 "내가 등불을 돌아다니면서 켠다면"). 없으면 방 등불 없음.</summary>
    public LampRulesDef? Lamps { get; init; }
    /// <summary>
    /// 등불을 쓰는 액트(스테이지 ID — 2026-11-21 사용자 "불·어둠은 성당 전용 기믹으로"). 빈 목록이면 모든 액트(시험). 목록 밖 액트는 빛 반경 고정·등불·어둠 규칙 없음.
    /// </summary>
    public IReadOnlyList<string> Stages { get; init; } = [];
}

/// <summary>
/// 방 안 등불(2026-11-21 — 경험치 보석은 11-15 에 없앴으므로 빛을 채우는 주된 길): 방마다 <see cref="Count"/> 개를 걸을 수 있는 바닥에 서로 떨어뜨려 놓고(처음엔 꺼짐),
/// 주인공이 <see cref="KindleRadius"/> 안에 <see cref="KindleTime"/> 초 머물면 켜진다(사용자 "불이 너무 빨리 켜짐 — 반경 안에 오래 있어야" — 벗어나면 진행이 두 배로 줄어듦).
/// 켜는 순간 게이지 +<see cref="Light"/>, 켜진 동안 반경 <see cref="Radius"/> 가 밝고(그 안 적은 빛 안) 그 안에 서 있으면 초당 +<see cref="Recharge"/>.
/// 켜진 등불 <see cref="DouseRadius"/> 안의 적은 적 수만큼 꺼짐 진행을 채워 <see cref="DouseTime"/> 이면 끈다(사용자 "몬스터에 의해 다시 꺼지는" — 적이 없으면 줄어듦).
/// <see cref="Burn"/> 초 타거나 꺼지면 <see cref="Cooldown"/> 초 뒤 다시 켤 수 있다(등불 사이를 돌게).
/// </summary>
public sealed record LampRulesDef
{
    public int Count { get; init; } = 4;
    public float Light { get; init; } = 35f;
    public float Radius { get; init; } = 160f;
    public float Recharge { get; init; } = 6f;
    public float Burn { get; init; } = 30f;
    public float Cooldown { get; init; } = 10f;
    public float KindleRadius { get; init; } = 60f;
    public float KindleTime { get; init; } = 2f;
    public float DouseRadius { get; init; } = 50f;
    public float DouseTime { get; init; } = 3f;
    /// <summary>등불끼리·주인공 시작 자리와의 최소 거리(px).</summary>
    public float Spacing { get; init; } = 280f;
}
