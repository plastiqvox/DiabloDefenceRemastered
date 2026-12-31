namespace DiabloDefenceRemastered.Core.Sim;

/// <summary>적 — WP3 조각(설계서 5.4·11.2): 주인공 무기 칸별 다음 허용 시각(회전 구체·장판의 적별 타격 간격), 마지막으로 맞은 틱.</summary>
public sealed partial class Enemy
{
    /// <summary>무기 칸별 다음 타격 허용 스테이지 시각(초). 칸 번호로 바로 찾는다(사전 없음). 길이 = <see cref="WeaponSlots.SlotCount"/>(v0.8 — 설계 표의 4 는 그릇 6 에 맞춤).</summary>
    public readonly float[] NextHitBySlot = new float[WeaponSlots.SlotCount];

    /// <summary>마지막으로 피해가 들어간 스테이지 틱(−1 = 아직 없음). 정예 이름판을 맞은 뒤 잠깐만 보이게 그리기가 읽는다(2026-11-14, 기획 9.1).</summary>
    public int LastHurtTick = -1;
    public float GuardDamage;
    public bool GuardBroken;
    public int RuptureTick = -1, SeverTick = -1;
    public int DevourHasteUntil;
    public Vector2 SeverPos, SeverFacing;
    public int DamageStage, DamageTick;
    public float TendrilDamage;
    public bool TendrilBroken => SeverTick >= 0;
    public bool TendrilExposed => !TendrilBroken && PhaseIdx > 0 && Def.Id == "skeleton_king" &&
        Action.Active && Action.Stage <= 1 &&
        Kit.Part(PhaseIdx, Action.PartIndex) is Enemies.Parts.PatternSequence seq &&
        seq.Current(Parts[Action.PartIndex]).Def.Id is "lash" or "venom";
    public SpriteSetDef CurrentSprites => GuardBroken && Def.BrokenGuardSprites is { } broken ? broken.Def : Def.Sprites.Def;

    // ── CC·중첩(2026-11-15 "슬로우나 스턴, CC기", "스택이 쌓이면") — Procs 가 쓰고 Navigator·EnemyThink 가 읽음 ──
    /// <summary>둔화 남은 시간(초)·이동 감소 비율(0..0.6). 더 센 둔화가 덮는다.</summary>
    public float SlowTime, SlowPct;
    /// <summary>기절 남은 시간(초) — 이동·생각을 멈춘다. <see cref="StunImmuneTime"/> 동안은 새 기절이 안 걸림.</summary>
    public float StunTime, StunImmuneTime;
    /// <summary>표시 전용. 기절 중에만 감전 전류를 그린다.</summary>
    public bool StunFromShock;
    // ── 원소(2026-11-18 사용자 결정 "불·전기·얼음 차별성") — Elements 가 쓰고 DamageResolve·그리기가 읽음 ──
    /// <summary>탐: 남은 시간(초)·초당 피해(무기 원값 기준 — 탐 틱 요청의 Amount)·다음 틱까지(초)·건 무기 칸.</summary>
    public float BurnTime, BurnDps, BurnTickIn, BurnPct;
    public sbyte BurnSlot = -1;
    /// <summary>인페르노가 이 적에게 준 피해의 반올림 오차. 다음 직격에 이월한다.</summary>
    public float StreamRemainder;
    /// <summary>인페르노가 끊긴 뒤 피격음을 다시 허용할 틱. 피해 판정과는 무관하다.</summary>
    public int StreamHitSoundReadyTick;

    /// <summary>
    /// 지금 죽으면 남는 몸 상태(2026-11-30 원소 죽음): 얼어 있으면 깨짐, 타고 있으면 그을림(둘 다면 얼음 먼저). 시체 그림(<c>DeathHooksSystem</c>)과
    /// 시체 폭발이 쓰는 시체 목록(<c>DamageResolveSystem</c> — 깨지거나 탄 몸은 남기지 않음)이 같은 판단을 쓴다.
    /// </summary>
    public Contracts.DeathMark DeathMark => FrozenTime > 0f || ShatterKill ? Contracts.DeathMark.Shatter : BurnTime > 0f ? Contracts.DeathMark.Burnt : Contracts.DeathMark.None;

    /// <summary>
    /// 죽인 한 방이 "죽이면 깨짐" 무기(<c>base.shatter_kill</c> — 블리자드, 2026-12-01 사용자 "블리자드로 죽을 땐 깨지게, 한 번에 죽어도")였나.
    /// 얼어 있지 않아도 <see cref="DeathMark"/> 가 깨짐 — 그림·소리·시체 폭발 제외가 얼어 죽은 것과 같다. <c>DamageResolveSystem</c> 이 처치 순간 켠다.
    /// </summary>
    public bool ShatterKill;
    /// <summary>마지막 일격의 연출 전용. 발동 효과와 시체 판정은 DeathMark를 유지한다.</summary>
    public Element KillingElement;
    /// <summary>독(2026-11-18 네크로맨서): 탐과 같은 칸 구성.</summary>
    public float PoisonTime, PoisonDps, PoisonTickIn, PoisonPct;
    public sbyte PoisonSlot = -1;
    /// <summary>냉기 중첩(창 안 맞은 수)·창 남은 시간·얼어 있는 남은 시간(이동 멈춤은 기절로, 받는 피해 증가는 이것으로).</summary>
    public int ColdStacks;
    public float ColdTime, FrozenTime;
    /// <summary>휘말림(2026-12-04 바람 연계 돌개바람): 바람에 맞은 뒤 남은 시간(<c>Elements.CaughtWindow</c>). 이 동안 죽으면 돌개바람, 받는 피해 + <c>caught_pct</c>.</summary>
    public float CaughtTime;
    /// <summary>
    /// 띄우기(2026-12-07 사용자 "바람에 어울리는 CC"): 바람(무기 <c>base.lift</c>)에 맞아 공중에 뜬 남은 시간·처음 길이. 뜬 동안은 기절(이동·행동 멈춤)과 같고,
    /// 그림이 몸을 위로 띄웠다 내린다(<c>WorldRenderer</c>). 기절이 막히면(보스·면역) 뜨지 않는다 — <c>Elements.Lift</c>.
    /// </summary>
    public float LiftTime, LiftTotal;
    /// <summary>
    /// 저주(2026-11-18 네크로맨서 — 패턴 <c>curse</c>, 한 번에 하나 — 새 저주가 덮음): 남은 시간·받는 피해 증가·주는 피해 감소·불·번개·냉기 저항 감소, 머리 위 그림·건 틱.
    /// </summary>
    public float CurseTime, CurseAmp, CurseWeaken, CurseResistDown;
    public EffectDef? CurseFx;
    public int CurseTick;

    /// <summary>기절 중인가(CC — 이동·행동 멈춤).</summary>
    public bool Stunned => StunTime > 0f;

    partial void ResetCombat()
    {
        Array.Clear(NextHitBySlot);
        LastHurtTick = -1;
        Beat = default;
        Turn = default;
        FlinchTick = -FlinchTicks;
        FlinchPush = default;
        FlinchHeavy = false;
        GuardDamage = 0f;
        GuardBroken = false;
        RuptureTick = SeverTick = -1;
        DevourHasteUntil = 0;
        SeverPos = SeverFacing = default;
        DamageStage = DamageTick = 0;
        TendrilDamage = 0;
        SlowTime = SlowPct = StunTime = StunImmuneTime = 0f;
        StunFromShock = false;
        BurnTime = BurnDps = BurnTickIn = BurnPct = ColdTime = FrozenTime = CaughtTime = LiftTime = LiftTotal = 0f;
        BurnSlot = -1;
        StreamRemainder = 0f;
        StreamHitSoundReadyTick = 0;
        PoisonTime = PoisonDps = PoisonTickIn = PoisonPct = 0f;
        PoisonSlot = -1;
        ColdStacks = 0;
        ShatterKill = false;
        KillingElement = Element.Magic;
        CurseTime = CurseAmp = CurseWeaken = CurseResistDown = 0f;
        CurseFx = null;
        CurseTick = 0;
    }
}
