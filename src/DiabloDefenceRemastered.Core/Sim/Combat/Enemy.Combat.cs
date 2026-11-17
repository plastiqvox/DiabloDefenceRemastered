namespace DiabloDefenceRemastered.Core.Sim;

/// <summary>적 — WP3 조각(설계서 5.4·11.2): 주인공 무기 칸별 다음 허용 시각(회전 구체·장판의 적별 타격 간격), 마지막으로 맞은 틱.</summary>
public sealed partial class Enemy
{
    /// <summary>무기 칸별 다음 타격 허용 스테이지 시각(초). 칸 번호로 바로 찾는다(사전 없음). 길이 = <see cref="WeaponSlots.SlotCount"/>(v0.8 — 설계 표의 4 는 그릇 6 에 맞춤).</summary>
    public readonly float[] NextHitBySlot = new float[WeaponSlots.SlotCount];

    /// <summary>마지막으로 피해가 들어간 스테이지 틱(−1 = 아직 없음). 정예 이름판을 맞은 뒤 잠깐만 보이게 그리기가 읽는다(2026-11-14, 기획 9.1).</summary>
    public int LastHurtTick = -1;

    // ── CC·중첩(2026-11-15 "슬로우나 스턴, CC기", "스택이 쌓이면") — Procs 가 쓰고 Navigator·EnemyThink 가 읽음 ──
    /// <summary>둔화 남은 시간(초)·이동 감소 비율(0..0.6). 더 센 둔화가 덮는다.</summary>
    public float SlowTime, SlowPct;
    /// <summary>기절 남은 시간(초) — 이동·생각을 멈춘다. <see cref="StunImmuneTime"/> 동안은 새 기절이 안 걸림.</summary>
    public float StunTime, StunImmuneTime;
    /// <summary>낙인 중첩(0..5)·남은 시간(초).</summary>
    public int MarkStacks;
    public float MarkTime;
    /// <summary>감전: 3초 창 안에 맞힌 무기 칸 비트·창 남은 시간.</summary>
    public int ElectrocuteSlots;
    public float ElectrocuteTime;

    /// <summary>기절 중인가(CC — 이동·행동 멈춤).</summary>
    public bool Stunned => StunTime > 0f;

    partial void ResetCombat()
    {
        Array.Clear(NextHitBySlot);
        LastHurtTick = -1;
        SlowTime = SlowPct = StunTime = StunImmuneTime = MarkTime = ElectrocuteTime = 0f;
        MarkStacks = ElectrocuteSlots = 0;
    }
}
