namespace DiabloDefenceRemastered.Core.Sim.Autoplay;

/// <summary>
/// 사람처럼 조작하는 자동 조작의 솜씨(2026-12-25 — <c>--autoplay-player</c>). 숫자는 "눈으로 본 뒤 손이 움직이기까지" 를 흉내 낸 값이고,
/// <see cref="Average"/> 는 사용자가 직접 한 판의 방별 기록(받은 피해·대시·시전·죽은 방)에 맞췄다.
/// </summary>
public sealed record HumanSkill
{
    public required string Id { get; init; }
    /// <summary>위협이 보인 뒤 알아차리기까지 평균(초)과 그 표준편차 비율.</summary>
    public required float Reaction { get; init; }
    public float ReactionSpread { get; init; } = 0.25f;
    /// <summary>이동 방향을 다시 정하는 간격(초). 그동안은 누른 키를 유지한다.</summary>
    public required float Think { get; init; }
    /// <summary>한꺼번에 챙기는 위협 수. 급한 것부터 센다.</summary>
    public required int Attention { get; init; }
    /// <summary>거리 어림의 오차(px, 표준편차). 스치게 피하거나 넉넉히 피하는 차이가 여기서 난다.</summary>
    public required float Judge { get; init; }
    /// <summary>대시를 누르는 때의 오차(초, 표준편차).</summary>
    public required float DashTiming { get; init; }
    /// <summary>걸어서는 못 피할 위협 앞에서 대시를 떠올릴 확률.</summary>
    public required float DashSense { get; init; }
    /// <summary>시전을 시작해도 된다고 보는 위험의 한도. 클수록 욕심을 낸다.</summary>
    public required float Greed { get; init; }
    /// <summary>주문이 준비된 뒤 누르기까지 평균(초).</summary>
    public required float CastDelay { get; init; }
    /// <summary>물약을 떠올리는 체력 비율.</summary>
    public required float PotionAt { get; init; }

    public static HumanSkill Novice { get; } = new()
    {
        Id = "novice", Reaction = 0.52f, Think = 0.33f, Attention = 3, Judge = 17f, DashTiming = 0.13f, DashSense = 0.35f, Greed = 2.6f, CastDelay = 0.85f, PotionAt = 0.3f,
    };

    public static HumanSkill Average { get; } = new()
    {
        Id = "average", Reaction = 0.38f, Think = 0.23f, Attention = 4, Judge = 12f, DashTiming = 0.09f, DashSense = 0.7f, Greed = 1.8f, CastDelay = 0.55f, PotionAt = 0.45f,
    };

    public static HumanSkill Expert { get; } = new()
    {
        Id = "expert", Reaction = 0.22f, Think = 0.11f, Attention = 9, Judge = 4f, DashTiming = 0.035f, DashSense = 0.95f, Greed = 1.1f, CastDelay = 0.15f, PotionAt = 0.45f,
    };

    public static IReadOnlyList<HumanSkill> All { get; } = [Novice, Average, Expert];

    public static HumanSkill? Find(string id) => All.FirstOrDefault(s => s.Id == id);
}
