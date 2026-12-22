namespace DiabloDefenceRemastered.Core.Sim;

/// <summary>
/// 방 안 등불 하나(<c>Lantern</c> — 2026-11-21 버프 영역). <see cref="Burn"/> &gt; 0 = 켜짐(남은 초), <see cref="Cooldown"/> &gt; 0 = 꺼진 뒤 다시 켜기까지,
/// <see cref="Kindle"/> = 켜는 중 진행(초 — 주인공이 둘레에 머문 시간),
/// <see cref="Buff"/> = 이 등불의 버프(<c>rules.lantern.lamps.buffs</c> 번호 — 배치할 때 정하고, 미지정이면 첫 촛불에서 정함), <see cref="Kindles"/> = 켠 횟수,
/// <see cref="Revealed"/> = 불점 또는 첫 촛불로 효과가 드러남.
/// </summary>
public sealed class Lamp
{
    public Vector2 Pos;
    public float Burn;
    public float Cooldown;
    public const int CandleCount = 5;
    public int KindleTicks;
    public float Kindle => KindleTicks / (float)World.TicksPerSecond;
    internal static int RequiredTicks(Defs.LampRulesDef rules) =>
        Math.Max(1, (int)MathF.Round(rules.KindleTime * World.TicksPerSecond));
    // 초를 거치면 3초 진의 세 번째 촛불이 1.8 / 3 < 0.6으로 계산되어 꺼져 보인다.
    public float KindleProgress(Defs.LampRulesDef rules) => Math.Clamp(KindleTicks / (float)RequiredTicks(rules), 0f, 1f);
    /// <summary>이 진에서 점화 중 잃은 체력과 직전 점화로 실제 돌려받은 체력.</summary>
    public int KindleDamage;
    public float LastHeal;
    public int Buff = -1;
    public int Kindles;
    public bool Revealed;
    public bool Lit => Burn > 0f;
    /// <summary>이 횃불 자체의 대기 시간이 끝났는지. 방 전체의 점화 제한은 <see cref="CanKindle"/>에서 확인한다.</summary>
    public bool Ready => Burn <= 0f && Cooldown <= 0f;
    public bool CanKindle(World world) => Ready && !world.HasLitLamp;
    /// <summary>미리 보기에 걸렸거나 촛불을 하나라도 켜서 버프를 안다.</summary>
    public bool Known => Revealed || Kindles > 0;
}

/// <summary>월드 — 방 안 등불 조각. 방(월드) 수명이라 방이 바뀌면 새로 놓는다(<c>Lantern.Tick</c> 의 첫 틱 — <see cref="LampsPlaced"/>).</summary>
public sealed partial class World
{
    public List<Lamp> Lamps { get; } = [];
    /// <summary>다른 횃불의 점화를 막는 시간은 불이 타는 동안뿐이다. 잔여 버프와 개별 재사용 시간은 제외한다.</summary>
    public bool HasLitLamp => Lamps.Exists(static lamp => lamp.Lit);
    public bool LampsPlaced;
    /// <summary>이번 틱 실제 점화를 진행한 진. 점화 완료·이탈 시 즉시 비운다.</summary>
    public Lamp? KindlingLamp;
    /// <summary>주인공이 마지막으로 켠 등불 번호(없으면 −1) — 그 등불이 타는 동안 버프가 영역 밖에서도 따라온다(2026-11-24 "횃불을 사수하면 영역을 벗어나도 유지").</summary>
    public int HeldLamp = -1;
    /// <summary><c>Lantern.LampRules</c> 캐시 — 데이터 규칙·방 번호·판 설정이 같으면 해금을 더한 규칙을 다시 만들지 않는다.</summary>
    internal Defs.LampRulesDef? LampRulesFrom, LampRulesResolved;
    internal int LampRulesRoom;
    internal RunOptions? LampRulesOptions;
}
