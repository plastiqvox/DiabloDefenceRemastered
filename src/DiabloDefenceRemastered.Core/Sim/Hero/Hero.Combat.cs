namespace DiabloDefenceRemastered.Core.Sim;

/// <summary>주인공 — WP3 조각(설계서 11.2): 최대 체력 비율 기억. v0.9.1: 허리띠 다음 허용 틱은 저절로 마심과 함께 없앰(WP1g).</summary>
public sealed partial class Hero
{
    /// <summary>마지막으로 계산한 (1 + max_hp_pct). 비율이 바뀌면 지금 체력도 같은 비율로(기획 4.1·11.4).</summary>
    public float MaxHpFactor = 1f;

    // ── 발동 패시브 상태(2026-11-15 "롤 같은 패시브" — Sim/Weapons/Procs). 방 사이에 넘기지 않는다(방마다 새로) ──
    /// <summary>정복자 중첩(0..10)·남은 시간·이번 키 주문 시전이 아직 한 칸을 안 줬나(2026-11-21 — 시전당 한 칸).</summary>
    public int ConquerorStacks;
    public float ConquerorTime;
    public bool ConquerorArmed;
    /// <summary>주문 칼날: 키 주문을 쓴 뒤 남은 창(초)·그 창을 연 무기 칸 — 다른 칸 주문의 첫 명중이 씀(2026-11-29).</summary>
    public float SpellbladeTime;
    public int SpellbladeFrom = -1;
    /// <summary>주문 칼날 쿨(2026-11-24 사용자 "너무 좋다, 쿨타임이 있어야") — 강화 한 발을 쓰면 켜지고, 도는 동안 키 주문이 창을 열지 않는다.</summary>
    public float SpellbladeCooldown;
    /// <summary>신속: 이동 증가 남은 시간, 맞힌 키 주문 칸 비트·그 창.</summary>
    public float HasteTime;
    public int PhaseRushSlots;
    public float PhaseRushTime;
    /// <summary>수호자 보호막 양·남은 시간·쿨.</summary>
    public float Shield, ShieldTime, GuardCooldown;
    /// <summary>감전·비전 혜성 쿨.</summary>
    public float ElectrocuteCooldown, CometCooldown;
    /// <summary>대기 중인 발동 피해(감전 = 다음 무기 단계, 혜성 = 0.8초 뒤).</summary>
    public readonly List<PendingProc> PendingProcs = [];

    /// <summary>등불 버프(2026-11-21 — <c>Lantern</c>): <c>rules.lantern.lamps.buffs</c> 번호(−1 = 없음)·영역을 나간 뒤 남은 시간. 방마다 새로.</summary>
    public int LampBuff = -1;
    public float LampBuffTime;

    partial void ResetCombat()
    {
        MaxHpFactor = 1f;
        LampBuff = -1;
        LampBuffTime = 0f;
        SpellbladeFrom = -1;
        ConquerorStacks = PhaseRushSlots = 0;
        ConquerorArmed = false;
        ConquerorTime = SpellbladeTime = SpellbladeCooldown = HasteTime = PhaseRushTime = Shield = ShieldTime = GuardCooldown = ElectrocuteCooldown = CometCooldown = 0f;
        PendingProcs.Clear();
    }
}

/// <summary>발동 피해 하나: <paramref name="Target"/> 이 있으면 그 적 하나, 없으면 <paramref name="Pos"/> 둘레 <paramref name="Radius"/> 안 적 모두. <paramref name="Delay"/> 초 뒤.</summary>
public record struct PendingProc(EntityId Target, Vector2 Pos, float Radius, float Damage, float Delay, string Effect)
{
}
