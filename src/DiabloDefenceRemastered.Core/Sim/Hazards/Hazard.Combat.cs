namespace DiabloDefenceRemastered.Core.Sim;

/// <summary>장판 — WP3 조각(설계서 5.5·11.2): 틱 피해·간격·붙이는 버프·상한 그룹.</summary>
public sealed partial class Hazard
{
    /// <summary>틱 간격(초)·다음 틱까지 남은 초.</summary>
    public float TickInterval;
    public float NextTickIn;
    /// <summary>주인공 쪽: 원값(damage_pct 는 만든 순간 복사 — 2026-11-25 장판 틱은 치명 없음). 적 쪽: 최종 피해.</summary>
    public float TickDamage;
    internal bool ContactSoundPlayed;
    // 시전 당시의 줄 장판 여부. 이후 무기를 교체해도 이미 깔린 벽은 유지된다.
    internal bool SpellWall;
    public float DamagePct;
    /// <summary>주인공 무기 칸(−1 = 무기 아님). 칸이 있으면 적별 타격 간격(<c>Enemy.NextHitBySlot</c>)을 쓴다.</summary>
    public sbyte WeaponSlot = -1;
    public BuffDef? Buff;
    public float BuffDuration;
    /// <summary>동시 상한 묶음(독 웅덩이 20 등 — 넘으면 같은 묶음의 오래된 것부터 지움, 5.5).</summary>
    public string? CapGroup;
    /// <summary>
    /// 설치형 머리(2026-11-18 하이드라 — 사용자 "멀뚱멀뚱 서 있는 느낌", "여러 마리 못 소환하나"): 참이면 <c>TurretPattern</c> 이 이 장판 자리에서
    /// <see cref="BurstIn"/> 초마다 가까운 적에게 쏜다. <see cref="Facing"/> = 마지막으로 쏜 방향(그림 방향), <see cref="AttackTick"/> = 마지막으로 쏜 틱(공격 그림 — −1 없음).
    /// </summary>
    public bool Turret;
    public float BurstIn;
    public Vector2 Facing;
    public int AttackTick = -1;
    /// <summary>
    /// 끝날 때 터짐(2026-12-07 볼텍스 — 사용자 "끌어모아 터뜨림"): 장판이 다 되는 틱에 가운데 <see cref="BurstRadius"/> 안 적에게 <see cref="BurstDamage"/>(원값 — 무기 칸 피해·치명 없음,
    /// 장판 틱과 같음)와 띄우기 <see cref="BurstLift"/> 초, 그 자리에 <see cref="BurstEffect"/>. 0 이면 없음.
    /// </summary>
    public float BurstDamage, BurstRadius, BurstLift;
    public EffectDef? BurstEffect;

    partial void ResetCombat()
    {
        Turret = false;
        BurstIn = 0f;
        Facing = Vector2.Zero;
        AttackTick = -1;
        TickInterval = NextTickIn = 0f;
        TickDamage = DamagePct = 0f;
        ContactSoundPlayed = false;
        SpellWall = false;
        WeaponSlot = -1;
        Buff = null;
        BuffDuration = 0f;
        CapGroup = null;
        BurstDamage = BurstRadius = BurstLift = 0f;
        BurstEffect = null;
    }
}
