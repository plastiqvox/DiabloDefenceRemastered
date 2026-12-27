namespace DiabloDefenceRemastered.Core.Sim;

/// <summary>주인공 — WP3 조각(설계서 11.2): 최대 체력 비율 기억. v0.9.1: 허리띠 다음 허용 틱은 저절로 마심과 함께 없앰(WP1g).</summary>
public sealed partial class Hero
{
    /// <summary>마지막으로 계산한 (1 + max_hp_pct). 비율이 바뀌면 지금 체력도 같은 비율로(기획 4.1·11.4).</summary>
    public float MaxHpFactor = 1f;

    // ── 패시브 상태(Sim/Weapons/Procs — 2026-12-03 패시브 재편으로 정복자·주문 칼날·신속·감전·혜성 상태는 없앰). 방 사이에 넘기지 않는다(방마다 새로) ──
    /// <summary>수호자 보호막 양·남은 시간·쿨.</summary>
    public float Shield, ShieldTime, GuardCooldown;
    /// <summary>원소 교차(2026-12-03): 직전 주문 맞힘의 원소(<see cref="Element"/> 값, −1 = 아직 없음).</summary>
    public int LastHitElement = -1;
    public int CrossUntilTick;
    public int CrossSlot = -1;
    public readonly HashSet<EntityId> CrossTargets = [];
    public float ReductionCarry;
    public int HarvestReadyTick;
    /// <summary>대기 중인 발동 피해(불씨 터짐·산산조각·연쇄 감전 — 무기 단계 맨 앞에서 내보냄).</summary>
    public readonly List<PendingProc> PendingProcs = [];
    /// <summary>프로스트 실드·라이트닝 실드의 그리기용 기록(<see cref="GuardMark"/>). 함께 켜질 수 있어 따로 둔다.</summary>
    public GuardMark FrostGuard = GuardMark.None, SparkGuard = GuardMark.None;

    /// <summary>프리징 스트라이크의 지금 휘두르는 동작과 이번에 벤 적·얼음 폭발에 맞은 적(<see cref="Weapons.HeroStrike"/>).</summary>
    public StrikeState Strike = StrikeState.None;
    public readonly HashSet<EntityId> StrikeHits = [];

    /// <summary>이번에 휘두르는 동안 폭발에 맞은 적과 그 세기(<see cref="HeroStrike.Blast"/>).</summary>
    public readonly Dictionary<EntityId, float> StrikeBursts = [];

    /// <summary>등불 버프(2026-11-21 — <c>Lantern</c>): <c>rules.lantern.lamps.buffs</c> 번호(−1 = 없음)·영역을 나간 뒤 남은 시간. 방마다 새로.</summary>
    public int LampBuff = -1;
    public float LampBuffTime;

    partial void ResetCombat()
    {
        MaxHpFactor = 1f;
        LampBuff = -1;
        LampBuffTime = 0f;
        LastHitElement = -1;
        CrossUntilTick = 0;
        CrossSlot = -1;
        CrossTargets.Clear();
        ReductionCarry = 0f;
        HarvestReadyTick = 0;
        Shield = ShieldTime = GuardCooldown = 0f;
        PendingProcs.Clear();
        FrostGuard = SparkGuard = GuardMark.None;
        Strike = StrikeState.None;
        StrikeHits.Clear();
        StrikeBursts.Clear();
    }
}

/// <summary>
/// 방패 하나의 켠 틱·마지막으로 막거나 받아친 틱과 그쪽 방향·꺼진 틱(없으면 −1)·깨져서 꺼졌나. 그리기만 읽는다 — 판정 상태는 칸의 패턴 상태에 있다(<c>HeroGuard</c>).
/// </summary>
public record struct GuardMark
{
    public int Tick, HitTick, EndTick;
    public Vector2 HitDir;
    public bool Shattered;

    public static GuardMark None => new() { Tick = -1, HitTick = -1, EndTick = -1 };
}

/// <summary>
/// 지금 휘두르는 동작(2026-12-27 프리징 스트라이크). <c>Step</c> 0 = 휘두르지 않음, 1~3 = 몇 번째. <c>Time</c> 은 시작부터 흐른 초(휘두르는 빠르기가 이미 곱해짐)이고, <c>Forging</c>(제자리에서 검을 맺는 중)과 늦게 이어 검을 왼쪽으로 도로 넘기는 동안에는 음수다. <c>Wind</c> 는 그 음수로 시작한 길이.
/// <c>Cut</c> 은 지금 베거나 막 벤 타. 걸어서 끊어도 상체가 자세를 다 되돌릴 때까지 남는다(0 = 없음).
/// <c>Next</c> 는 박자에 맞춰 눌러 두어 몸이 풀리면 벨 것. <c>Spent</c> 는 검을 맺거나 깨뜨린 키를 아직 떼지 않은 것으로, 떼었다 다시 눌러야 새로 맺는다.
/// <c>Wave…</c> 는 <c>WaveStep</c> 번째가 놓은 얼음가루 검기로, 휘두르기가 끝난 뒤에도 혼자 날아간다(<c>WaveTime</c> 음수 = 없음).
/// <c>DrawTick</c>·<c>MeltTick</c> 은 검이 맺히기·녹기 시작한 틱(없으면 −1).
/// </summary>
public struct StrikeState
{
    public int Step, Cut, Slot, WaveStep;
    public float Time, Wind, Rate, Lunge, WaveTime;
    public Vector2 Dir, WaveFrom, WaveDir;
    public bool Next, Down, Forging, Spent;
    public int StartTick, BurstTick, DrawTick, MeltTick;

    public static StrikeState None => new() { Rate = 1f, WaveTime = -1f, StartTick = -1, BurstTick = -1, DrawTick = -1, MeltTick = -1 };
}

/// <summary>
/// 발동 피해 하나: <paramref name="Target"/> 이 있으면 그 적 하나, 없으면 <paramref name="Pos"/> 둘레 <paramref name="Radius"/> 안 적 모두. <paramref name="Delay"/> 초 뒤.
/// <paramref name="Flags"/>(2026-12-03): <c>Burn</c> = 불 원소(불씨 터짐 — 맞은 적에 탐을 옮겨 붙임), <c>Cold</c> = 냉기 원소(산산조각 조각 — 냉기가 쌓임). 없으면 비전.
/// </summary>
public record struct PendingProc(EntityId Target, Vector2 Pos, float Radius, float Damage, float Delay, string Effect, DamageFlags Flags = DamageFlags.None)
{
}
