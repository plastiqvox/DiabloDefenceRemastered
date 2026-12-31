using System.Runtime.CompilerServices;

namespace DiabloDefenceRemastered.Core.Sim;

/// <summary>주인공 능력치 합(<see cref="StatKey"/> 마다 값 하나). 패시브·영구 강화가 더한 결과(WP3 가 쓴다).</summary>
public sealed class StatBlock
{
    private readonly float[] _values = new float[StatKeys.Count];

    public float this[StatKey key]
    {
        get => _values[(int)key];
        set => _values[(int)key] = value;
    }

    public void Clear() => Array.Clear(_values);

    public void CopyFrom(StatBlock other) => Array.Copy(other._values, _values, _values.Length);
}

/// <summary>
/// 무기 패턴이 칸에 들고 다니는 상태(간격 발사 남은 발 수, 궤도 각도 …). 뜻은 패턴(WP3)이 정한다.
/// partial 이다: WP3 은 자기 폴더 조각(<c>Sim/Weapons/WeaponPatternState.Combat.cs</c>, namespace <c>…Core.Sim</c>)에 필드를 더한다.
/// 빈 칸·새 무기는 <c>default</c> 로 지워지므로 더한 필드도 기본값이 "상태 없음" 이어야 한다.
/// </summary>
public partial struct WeaponPatternState
{
    public int BurstLeft;
    public float BurstTimer;
    public float Timer;
    public float Angle;
    public int Counter;
    public bool Active;
    /// <summary>설치형(가디언 <c>turret</c>, 2026-11-15)의 자리.</summary>
    public Vector2 Pos;
}

/// <summary>무기 칸 하나 (설계서 5.3). Def 가 null 이면 빈 칸.</summary>
public struct WeaponSlot
{
    public WeaponDef? Def;
    public int Level;
    /// <summary>쿨다운 남은 시간(초).</summary>
    public float Cooldown;
    // 정신 통일로 줄어든 소수 틱은 같은 주문의 다음 시전으로 넘긴다.
    public float CastTickCredit;
    public WeaponPatternState Pattern;
    public bool Evolved;
    /// <summary>얻은 스테이지 틱(결과 화면 초당 피해의 분모).</summary>
    public int AcquiredTick;
    /// <summary>최대 레벨이 된 틱. -1 = 아직("먼저 만렙이 된 무기를 진화").</summary>
    public int MaxedAtTick;

    public readonly bool IsEmpty => Def is null;
}

/// <summary>
/// 무기 칸 그릇(v0.8 — 4 → 6, 설계서 6.10).
/// <para>2026-11-15 사용자 결정 "액티브 4개, 패시브 4개만", "자동 무기 = 패시브 칸", "꽉 차면 교체": 6 → 8(키 주문 4 + 자동 무기 4).
/// 그릇 자리는 섞여 있고 줄은 세어서 정한다 — 액티브 줄 = 키 주문(<c>Active</c>, 칸 수 <see cref="Hero.WeaponSlotsOpen"/>, 그릇 순서대로 Q·W·E·R),
/// 패시브 줄 = 자동 무기 + 패시브(칸 수 <see cref="Hero.PassiveSlotsOpen"/>). 새 것은 첫 빈자리, 교체는 버린 자리에 넣어 키 순서가 바뀌지 않는다(<c>Build</c>).</para>
/// <para>2026-11-18·11-25: 자동 무기는 자동 칸 1개 → 스킬 줄(Q W E R)의 한 칸. 패시브 줄 = 패시브만.</para>
/// <para>2026-11-29 사용자 "자동스킬 없애고": 저절로 쏘는 자동 무기를 없앴다. 스킬 줄 = 키 주문 4칸, 키 = 그릇 순서로 몇 번째 스킬인가(<c>WeaponsSystem.SpellIndex</c>).</para>
/// </summary>
[InlineArray(SlotCount)]
public struct WeaponSlots
{
    public const int SlotCount = 8;
    /// <summary>스킬 줄 최대 칸 수(키 Q W E R).</summary>
    public const int ActiveSlots = 4;
    private WeaponSlot _e0;
}

public struct PassiveSlot
{
    public PassiveDef? Def;
    public int Level;
    public int AcquiredTick;

    public readonly bool IsEmpty => Def is null;
}

/// <summary>패시브 칸 그릇(v0.8 — 4 → 6). 열린 칸 수는 <see cref="Hero.PassiveSlotsOpen"/>(<see cref="WeaponSlots"/> 와 같은 규칙).</summary>
[InlineArray(SlotCount)]
public struct PassiveSlots
{
    public const int SlotCount = 6;
    private PassiveSlot _e0;
}

/// <summary>축복 칸 8(v0.7, 6.9 — <c>blessing</c> 패시브, 패시브 칸 밖). 쓰기 WP3(성소 창), 읽기 WP6(일시정지 빌드 목록)·WP7(해시).</summary>
[InlineArray(SlotCount)]
public struct BlessingSlots
{
    public const int SlotCount = 8;
    private PassiveSlot _e0;
}

/// <summary>
/// 서서히 회복 하나(v0.9.1 V9, 6.19 "물약 칸"): 남은 틱과 남은 양. 틱마다 <c>남은 양 / 남은 틱</c>(마지막 틱에 나머지 전부 — 합이 정확히 처음 양).
/// </summary>
public readonly record struct HealOverTime(int TicksLeft, float Remaining)
{
    public bool Active => TicksLeft > 0 && Remaining > 0f;

    /// <summary><paramref name="ticks"/> 틱 동안 <paramref name="total"/> 을 고르게(틱 ≥ 1).</summary>
    public static HealOverTime Start(float total, int ticks) => new(Math.Max(1, ticks), MathF.Max(0f, total));

    /// <summary>한 틱: 이번 틱에 채울 양과 다음 상태.</summary>
    public (float Amount, HealOverTime Next) Step()
    {
        if (!Active) return (0f, default);
        if (TicksLeft == 1) return (Remaining, default);
        var amount = Remaining / TicksLeft;
        return (amount, new HealOverTime(TicksLeft - 1, Remaining - amount));
    }
}

/// <summary>
/// 주인공 — 공통 조각 (WP1, 설계서 11.2). 저장소에 없고 핸들은 <see cref="EntityId.Hero"/>.
/// 재생·무기 내부 상태는 <c>Sim/Hero/Hero.Combat.cs</c>(WP3, <see cref="ResetCombat"/>).
/// </summary>
public sealed partial class Hero
{
    public EntityId Id => EntityId.Hero;

    // 쓰기 WP2(이동)·WP3(시작 위치)
    public Vector2 Pos;
    public Vector2 PrevPos;
    public Vector2 Vel;
    public float Radius = 14f;

    // 쓰기 WP3 / 읽기 모두
    /// <summary>바라보는 방향 = 마지막 이동 방향(단위 벡터, 기획 3).</summary>
    public Vector2 Facing = new(0, 1);
    public AnimClock Anim;
    public Art.HeroFootwork Footwork;
    public float Hp;
    public float MaxHp;
    /// <summary>마나(2026-11-15 — 기력 방식). 방마다 가득 찬 채로 시작(<see cref="ManaReady"/> 거짓이면 첫 계산에서 채움).</summary>
    public float Mana;
    public bool ManaReady;
    /// <summary>마지막으로 마나를 쓴 뒤 지난 시간(초) — <c>rules.hero.mana_delay</c> 를 넘어야 찬다.</summary>
    public float ManaIdle;
    public int ReserveTicks;   // 마나 회복 대기와 별개로, 시전·채널 중에는 충전하지 않는다.
    public float SpellManaPaid;
    /// <summary>잡은 대상(2026-11-15 — 키로 쓰는 주문의 조준 <c>locked</c>). 없으면 <see cref="EntityId.None"/>.</summary>
    public EntityId TargetId;
    /// <summary>대상을 잠갔나(2026-11-29 소프트 타깃 + 잠금 — <c>TargetLockSystem</c>). 거짓이면 대상은 틱마다 소프트로 고른다.</summary>
    public bool TargetLocked;
    /// <summary>
    /// 키 주문 시전(2026-11-15 — <c>WeaponDef.CastTime</c>): 남은 시간(초, 0 = 시전 중 아님)·전체 시간·쏠 무기 칸(없으면 −1). 방 사이에 넘기지 않음.
    /// 전체 시간은 쏜 뒤에도 남겨 둔다 — 단계 시전 그림(<c>ClipDef.Phases</c>)이 발사 시각으로 읽는다(곧바로 쏘는 주문·채널은 0).
    /// </summary>
    public float SpellCast;
    public float SpellCastTotal;
    public float SpellStaminaPaid;   // 대상이 없어 발사하지 못하면 시전 시작 때 낸 만큼만 환불
    public int SpellCastSlot = -1;
    /// <summary>
    /// 채널 주문(2026-12-02 사용자 "인페르노는 키를 누르는 동안 발사 — 아우렐리온 솔처럼"): 누르고 있는 무기 칸(없으면 −1)·그동안의 이동 배율(<c>base.channel_move_mul</c>).
    /// 방 사이에 넘기지 않음.
    /// </summary>
    public int ChannelSlot = -1;
    public float ChannelMoveMul = 1f;
    /// <summary>
    /// 지금 시전 그림을 튼 주문(2026-11-29 사용자 "빙결 계열 마법을 들고 있으면 전기 마법을 써도 캐릭터 주변에 빙결 광원" — 시전이 끝난 뒤에도 그림이 이어지는 동안
    /// 같은 시전 동작을 쓰는 첫 무기로 원소를 정해, 번개 동작을 같이 쓰는 빙결 주문이 앞 칸이면 번개 주문에 빙결 빛이 났다). 그리기만 읽는다.
    /// </summary>
    public WeaponDef? CastAnimSpell;
    /// <summary>마지막으로 주문을 쏜 틱(없으면 −1) — 그리기가 쏜 직후 걸어도 발사 프레임을 잠깐 보이는 데 쓴다(2026-12-03 지팡이 주인공). 판 진행엔 쓰지 않음.</summary>
    public int CastReleaseTick = -1;
    public bool Dead;
    public float InvulnTime;
    /// <summary>냉기 둔화 남은 시간(2026-11-14, 기획 9.3 냉기 강화 — <c>DamageFlags.Chill</c> 피해가 들어가면 <c>rules.hero.chill.duration</c> 으로 채움, 이동 × <c>move_mul</c>).</summary>
    public float ChillTime;
    public float GrabTime;
    /// <summary>컨빅션 오라(2026-11-18 유니크 오라 — <c>hostile_aura</c> 의 armor_down): 받는 피해 계산의 방어에서 뺄 값·남은 시간(오라 안이면 매 틱 다시 채움).</summary>
    public float AuraArmorDown, AuraArmorTime;
    /// <summary>앰플리파이 데미지 저주(2026-11-18 "저주받은" 우두머리에게 맞음): 남은 시간·건 틱(머리 위 그림). 받는 피해 × (1 + <c>Elements.HeroAmplify</c>).</summary>
    public float AmplifyTime;
    public int AmplifyTick;
    public float HitFlashTime;
    // 그리기 전용. 피격 순간의 몸 방향과 힘의 방향은 이후 입력이 바뀌어도 유지한다.
    public int RecoilTick = -1, LandingTick = -1;
    public Vector2 RecoilDir, RecoilFacing;
    /// <summary>마지막으로 맞은 것이 큰 한 방인가. 젖힌 상체가 더 크고 오래 남는다(<see cref="Art.HeroResponse"/>).</summary>
    public bool RecoilHeavy;
    public MoveIntent Intent;
    public float MoveSpeed;
    /// <summary>받은 넉백(WP3 DamageResolve 가 쓰고 WP2 Locomotion 이 적분).</summary>
    public Vector2 KnockbackVel;
    /// <summary>빨려 들거나 떠밀리는 속도(px/초). 걷는 속도에 더하고, 한 틱을 쓰면 지운다(<c>arken_king</c> 의 들이켜기).</summary>
    public Vector2 Drift;
    public float KnockbackTime;
    /// <summary>갈고리에 끌려가는 남은 시간(그동안 조작이 듣지 않음), 일반 적의 몸에 막히지 않는 남은 시간, 끌려가다 미리 누른 구르기.</summary>
    public float HaulTime, FreeTime;
    public bool HaulDash;

    /// <summary>끌려가기 시작한다. 하던 구르기는 끊기고, 끝난 뒤에도 <paramref name="free"/>초 동안 무리에 걸리지 않는다.</summary>
    public void Haul(Vector2 velocity, float time, float free)
    {
        KnockbackVel = velocity;
        // 부동소수 나머지 때문에 한 틱 더 끌려가지 않게 반 틱을 뺀다.
        KnockbackTime = time - World.Dt * .5f;
        HaulTime = time;
        FreeTime = time + free;
        HaulDash = Sprinting = false;
        DashTime = GrabTime = 0f;
    }

    /// <summary>끌던 쪽이 놓쳤다. 그 자리에서 바로 조작이 돌아온다.</summary>
    public void Release()
    {
        if (HaulTime <= 0f) return;
        HaulTime = KnockbackTime = 0f;
        KnockbackVel = Vector2.Zero;
    }

    // 쓰기 WP3 / 읽기 WP4(자동 조작)·WP6(HUD)
    public StatBlock Stats { get; } = new();
    public WeaponSlots Weapons;
    public PassiveSlots Passives;
    /// <summary>축복(v0.7 — <c>blessing</c> 패시브, 슬롯 밖 8칸). 방 사이에는 <c>HeroCarry.Blessings</c> 로 넘긴다.</summary>
    public BlessingSlots Blessings;
    /// <summary>
    /// 열린 무기 칸 수(v0.8 — 짐으로 넘김, 3.6). <see cref="Reset"/> 은 0 — 주인공 만들기(WP3)가 <c>RunSlots.OpenAt(World.Room?.Plan.Act ?? 1, …)</c> 로 정하고 짐 <c>Restore</c> 가 덮는다.
    /// 읽기 WP4(자동 조작 문 우선순위)·WP6(HUD 칸)·WP7(해시).
    /// </summary>
    public int WeaponSlotsOpen;
    /// <summary>열린 패시브 칸 수(v0.8 — <see cref="WeaponSlotsOpen"/> 과 같은 규칙).</summary>
    public int PassiveSlotsOpen;
    /// <summary>
    /// 물약 칸의 체력 물약 수(v0.9.1 V9, 6.19 — v0.8 의 <c>Belt</c> 를 바꿈. 0..<c>rules.hero.potions.Capacity(PotionSlotsLevel)</c>).
    /// 쓰기 WP3(줍기·마시기·페핀), 읽기 WP6 HUD(<c>2/3</c>)·WP4 자동 조작·문 보상 뽑기(<c>RewardDraw</c> — 페핀 가중)·WP7 해시. 짐 <c>Potions</c> 로 방·액트 사이에 이어진다.
    /// </summary>
    public int Potions;
    /// <summary>
    /// 마나 물약·회복 물약 수(2026-11-15 사용자 결정 "마나 포션도 헬스 포션처럼, 마나·헬스 둘 다 회복하는 포션도", "종류마다 칸 따로").
    /// 마나 칸 = 체력 칸과 같은 수(<c>Capacity</c> — 물약 주머니가 함께 늘림), 회복 칸 = <c>rules.hero.potions.rejuv_slots</c>. 짐 <c>ManaPotions</c>·<c>RejuvPotions</c>.
    /// </summary>
    public int ManaPotions;
    public int RejuvPotions;
    /// <summary>마나 서서히 회복(마나·회복 물약 — 체력 <see cref="Heal"/> 과 같은 방식).</summary>
    public HealOverTime ManaHeal;
    /// <summary>물약 주머니 단계(v0.9.1 V11 — 칸 = <c>slots</c> + 이 값, 상한 <c>slots_max</c>). 쓰기 WP3(페핀), 짐 <c>PotionSlotsLevel</c>.</summary>
    public int PotionSlotsLevel;
    /// <summary>빠른 물약 단계(v0.9.1 V11 — <c>rules.hero.potions.durations</c> 번호). 쓰기 WP3(페핀), 짐 <c>PotionSpeedLevel</c>.</summary>
    public int PotionSpeedLevel;
    /// <summary>
    /// 마시는 중인 서서히 회복(v0.9.1 V9, 6.19 — 비었으면 <c>default</c>). 쓰기 WP3(<c>Drink</c> 명령·<c>HeroSystem</c> 차례에서 틱마다 <see cref="HealOverTime.Step"/>),
    /// 읽기 WP6(HUD 구슬 위 옅은 띠 = <see cref="HealOverTime.Remaining"/>)·<c>RunSession.Suspend</c>(계단 저장 때 남은 회복을 바로 채움 — 짐에 넣지 않음)·WP7 해시.
    /// 판 시간이 멈추면(창·넘김) 틱이 돌지 않으므로 같이 멈춘다. 피해로 끊기지 않는다.
    /// </summary>
    public HealOverTime Heal;
    /// <summary>판 안 지갑(v0.9 V3, 6.19 — 상인에게 쓸 금화). 쓰기 WP3(금화 줍기·상자·상인), 읽기 WP6(HUD 금화·상인 창)·WP7 해시. 짐 <c>Gold</c>. 얻은 금화 누적은 <c>RunStats.Gold</c>.</summary>
    public int Gold;
    /// <summary>
    /// 장비 칸 여섯(v0.9 V4, 6.19 — <see cref="EquipSlot"/> 번호, 빈 칸 null). 쓰기 WP3(상인 <c>Buy</c>·짐 <c>Restore</c>), 읽기 WP3(<c>EquipStats</c>)·WP5(<c>HeroLook.Key</c>)·WP6(HUD 장비 줄·상인 카드 견주기)·WP7 해시.
    /// 짐 <c>Equipment</c>(빈 칸은 담지 않음)로 방·액트 사이에 이어진다.
    /// </summary>
    public EquipItem?[] Equipment { get; } = new EquipItem?[EquipSlots.Count];

    // 방마다 가득 채우는 이동 자원. 계단 저장에는 넣지 않는다.
    public float Stamina;
    public float StaminaDelay;
    public bool Sprinting;
    public bool Exhausted;
    public float DashTime;
    public float DashDistance;
    public Vector2 BlinkDir;
    /// <summary>회피 무적 남은 시간(초) — BeginTick 이 피격 무적과 같은 자리에서 줄인다. 이 동안 적 탄이 몸을 지나가고 피해·넉백은 버려진다.</summary>
    public float BlinkInvulnTime;
    /// <summary>마지막 "못 함" 틱(HUD 대시 칸 붉은 테 0.2s).</summary>
    public int BlinkDeniedTick = int.MinValue / 2;

    // 쓰기 WP2 / 읽기 WP3
    /// <summary>몸이 닿은 적 수(3 이상이면 다음 틱 이동 ×0.6).</summary>
    public int TouchingCount;

    public void Reset()
    {
        Pos = PrevPos = Vel = Vector2.Zero;
        Radius = 14f;
        Facing = new Vector2(0, 1);
        Anim = default;
        Footwork = default;
        Hp = MaxHp = 0f;
        Dead = false;
        InvulnTime = HitFlashTime = ChillTime = GrabTime = 0f;
        Intent = MoveIntent.Hold;
        MoveSpeed = 0f;
        KnockbackVel = Drift = Vector2.Zero;
        KnockbackTime = HaulTime = FreeTime = 0f;
        HaulDash = false;
        Stats.Clear();
        for (var i = 0; i < WeaponSlots.SlotCount; i++) Weapons[i] = new WeaponSlot { MaxedAtTick = -1 };
        for (var i = 0; i < PassiveSlots.SlotCount; i++) Passives[i] = default;
        for (var i = 0; i < BlessingSlots.SlotCount; i++) Blessings[i] = default;
        WeaponSlotsOpen = PassiveSlotsOpen = 0;   // 규칙을 받지 않는다 — 주인공 만들기(WP3)가 RunSlots.OpenAt 로, 짐 Restore 가 덮는다
        Potions = PotionSlotsLevel = PotionSpeedLevel = 0;
        ManaPotions = RejuvPotions = 0;
        Heal = default;
        ManaHeal = default;
        Gold = 0;
        Array.Clear(Equipment);
        Stamina = StaminaDelay = DashTime = DashDistance = BlinkInvulnTime = 0f;
        Sprinting = Exhausted = false;
        ReserveTicks = 0;
        SpellCast = SpellCastTotal = SpellStaminaPaid = SpellManaPaid = 0f;
        CastReleaseTick = -1;
        RecoilTick = LandingTick = -1;
        RecoilDir = RecoilFacing = Vector2.Zero;
        RecoilHeavy = false;
        SpellCastSlot = -1;
        ChannelSlot = -1;
        ChannelMoveMul = 1f;
        CastAnimSpell = null;
        BlinkDir = Vector2.Zero;
        BlinkDeniedTick = int.MinValue / 2;
        TouchingCount = 0;
        ResetCombat();
    }

    /// <summary>WP3 조각(Hero.Combat.cs)의 상태 지우기.</summary>
    partial void ResetCombat();
}
