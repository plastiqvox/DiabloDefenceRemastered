namespace DiabloDefenceRemastered.Core.Sim;

/// <summary>
/// 방 안 등불 하나(<c>Lantern</c> — 2026-11-21 버프 영역). <see cref="Burn"/> &gt; 0 = 켜짐(남은 초), <see cref="Cooldown"/> &gt; 0 = 꺼진 뒤 다시 켜기까지,
/// <see cref="Kindle"/> = 켜는 중 진행(초 — 주인공이 둘레에 머문 시간),
/// <see cref="Buff"/> = 이 등불의 버프(<c>rules.lantern.lamps.buffs</c> 번호 — 방에 놓을 때 정함, 안 정했으면 −1이고 처음 켤 때), <see cref="Kindles"/> = 켠 횟수,
/// <see cref="Revealed"/> = 켜기 전에도 버프가 보임(2026-11-24 미리 보기 확률).
/// </summary>
public sealed class Lamp
{
    public Vector2 Pos;
    public float Burn;
    public float Cooldown;
    public float Kindle;
    public int Buff = -1;
    public int Kindles;
    public bool Revealed;
    public bool Lit => Burn > 0f;
    public bool Ready => Burn <= 0f && Cooldown <= 0f;
    /// <summary>켜기 전에도 버프를 아는가 — 미리 보기에 걸렸거나 한 번 켠 적이 있음(다시 켜도 같은 버프).</summary>
    public bool Known => Revealed || Kindles > 0;
}

/// <summary>월드 — 방 안 등불 조각. 방(월드) 수명이라 방이 바뀌면 새로 놓는다(<c>Lantern.Tick</c> 의 첫 틱 — <see cref="LampsPlaced"/>).</summary>
public sealed partial class World
{
    public List<Lamp> Lamps { get; } = [];
    public bool LampsPlaced;
    /// <summary>주인공이 마지막으로 켠 등불 번호(없으면 −1) — 그 등불이 타는 동안 버프가 영역 밖에서도 따라온다(2026-11-24 "횃불을 사수하면 영역을 벗어나도 유지").</summary>
    public int HeldLamp = -1;
    /// <summary><c>Lantern.LampRules</c> 캐시 — 데이터 규칙·판 설정이 같으면 해금을 더한 규칙을 다시 만들지 않는다.</summary>
    internal Defs.LampRulesDef? LampRulesFrom, LampRulesResolved;
    internal RunOptions? LampRulesOptions;
}
