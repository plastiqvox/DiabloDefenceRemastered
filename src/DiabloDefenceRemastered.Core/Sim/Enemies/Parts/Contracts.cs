using System.Runtime.CompilerServices;

namespace DiabloDefenceRemastered.Core.Sim.Enemies;

// 행동 부품 계약 (설계서 6.6, 소유 WP4). 부품 객체는 정의당 하나(매개변수만 가진 불변 객체)이고,
// 적마다 다른 값은 슬롯(PartSlot)·행동 상태(ActionState)·이동 지시(MoveOrder)에 둔다.

/// <summary>모든 행동 부품의 표시 인터페이스.</summary>
public interface IEnemyBehavior { }

/// <summary>독점 행동이 진행 중인가.</summary>
public enum ActionStatus : byte { Running, Done }

/// <summary>독점 행동이 끊긴 까닭.</summary>
public enum InterruptReason : byte { Death, Collapse, Culled, Fear, Phase }

/// <summary>능력(독점 행동): 조건 확인 후 시작, 끝날 때까지 그 부품의 <see cref="Tick"/> 만 돈다.</summary>
public interface IAbilityPart : IEnemyBehavior
{
    /// <summary>조건(거리·쿨·길 트임·또렷이 보임·HP 문턱) 확인 후 시작. 시작했으면 참.</summary>
    bool TryBegin(in EnemyCtx ctx, ref PartSlot slot, ref ActionState action);
    ActionStatus Tick(in EnemyCtx ctx, ref PartSlot slot, ref ActionState action);
    void Interrupt(in EnemyCtx ctx, ref PartSlot slot, ref ActionState action, InterruptReason why) { }
}

/// <summary>위치 잡기. false 면 다음 부품·기본 이동.</summary>
public interface IPositioningPart : IEnemyBehavior
{
    bool TryPosition(in EnemyCtx ctx, ref PartSlot slot, out MoveIntent intent);
}

/// <summary>지속 효과(오라·공포). 매 틱 한 번.</summary>
public interface IAuraPart : IEnemyBehavior
{
    void Tick(in EnemyCtx ctx, ref PartSlot slot);
}

/// <summary>생성 직후 한 번(<see cref="SpawnContext"/> 로 출처를 본다).</summary>
public interface ISpawnHookPart : IEnemyBehavior
{
    void OnSpawn(in EnemyCtx ctx, in SpawnContext spawn);
}

/// <summary>죽음 훅. <see cref="KillCause.Damage"/> 일 때만 불린다.</summary>
public interface IDeathHookPart : IEnemyBehavior
{
    void OnDeath(in EnemyCtx ctx);
}

/// <summary>나가는 피해 고치기(heavy_strike 넉백)·맞힌 뒤(흡혈, 다음 틱).</summary>
public interface IHitModifierPart : IEnemyBehavior
{
    void ModifyOutgoing(in EnemyCtx ctx, ref DamageRequest request);
    void OnHitLanded(in EnemyCtx ctx, in HitLanded hit) { }
}

/// <summary>
/// 맞음 훅(2026-11-14 번개 강화, 기획 9.3): 지난 틱 이 적이 실제로 맞은 피해(<see cref="HitLanded"/> Target == 자기)마다 다음 틱 EnemyThink 가 부른다.
/// 주인공 무기는 초당 여러 번 맞히므로 부품이 슬롯 쿨로 간격을 둔다.
/// </summary>
public interface IHurtHookPart : IEnemyBehavior
{
    void OnHurt(in EnemyCtx ctx, ref PartSlot slot, in HitLanded hit);
}

/// <summary>동작(패턴·훅 안쪽). 이벤트 프레임(또는 훅 순간)에 한 번 <see cref="Begin"/>, 여러 틱 동작만 <see cref="Tick"/>.</summary>
public interface IEnemyAction
{
    void Begin(in EnemyCtx ctx, ref ActionState action);
    ActionStatus Tick(in EnemyCtx ctx, ref ActionState action) => ActionStatus.Done;
    /// <summary>
    /// 여러 틱 걸리는 동작인가(v0.9.4, 6.20 ②): <c>barrage</c>(파도 여럿)는 한 패턴에 몇 개든 함께 돈다.
    /// 상태를 쓰는 것(<see cref="OwnsState"/> — <c>dash</c>·<c>teleport</c>)은 <c>actions</c> 의 마지막 하나이고 다른 여러 틱 동작과 같이 둘 수 없다(검사).
    /// </summary>
    bool MultiTick => false;
    /// <summary><see cref="ActionState"/> 의 <c>T</c>·<c>Count</c>·<c>Sub</c>·<c>Point</c>·<c>From</c> 를 쓰는 여러 틱 동작(<c>dash</c>·<c>teleport</c>).</summary>
    bool OwnsState => false;
    /// <summary>진행 중에 끊김(페이즈·공포·죽음) — 표시 상태 되돌리기.</summary>
    void Interrupt(in EnemyCtx ctx, ref ActionState action) { }
}

/// <summary><c>trigger: cooldown</c> 으로 감쌀 수 있는 동작(매개변수 <c>cooldown</c>).</summary>
public interface ITriggerCooldown
{
    float Cooldown { get; }
}

/// <summary>예고 검사(13.5-13)가 읽는 동작의 피해·범위 정보.</summary>
public interface IDamageInfo
{
    /// <summary>기본 피해(null = 그 적의 damage).</summary>
    float? BaseDamage { get; }
    /// <summary>범위 피해 반경(null = 단일 대상).</summary>
    float? AreaRadius { get; }
}

public enum PairOrder : byte { Normal, SecondFirst, DeferredFirst }

/// <summary>순서의 칸 대신 쓰는 공격: 없음, 따라붙는 돌진, 원거리 대체.</summary>
public enum SequenceStead : byte { None, Pursuit, Ranged }

/// <summary>부품 슬롯 하나(적마다 12칸).</summary>
public struct PartSlot
{
    public float Cooldown;
    public float Timer;
    public int Counter;
    public bool Fired;
    public bool LastRanged;
    /// <summary>이 칸 앞에서 이미 따라붙는 돌진을 썼다.</summary>
    public bool Pursued;
    public SequenceStead Stead;
    public PairOrder Pair;
    public EntityId Ref;
    /// <summary><c>arken_king</c>: 몇 번째 페이즈(0부터), 촉수가 처져 있음, 빈틈에 쌓인 피해와 지난번에 본 체력, 싸움을 시작할 때의 체력.</summary>
    public byte Form;
    public bool Limp;
    public float Wound, Seen, Start;
    /// <summary><c>arken_king</c>: 왕의 동작과 따로 도는 것들의 때(틱) — 다음 촉수가 솟을 때와 이번 줄에 남은 수, 다음 호위가 일어날 때.</summary>
    public int NextJab, NextRise;
    public byte JabsLeft;
    /// <summary><c>arken_king</c>: 이때부터 다시 땅속으로 다닐 수 있다(틱). 3페이즈에서는 문빛을 다시 쓸 수 있는 때다.</summary>
    public int NextSink;
    /// <summary><c>gravedigger</c>: 얼음에 갇혀 있었다(풀린 뒤 첫 진행에서 예고를 되돌리고 끈다).</summary>
    public bool Field;
    /// <summary><c>arken_king</c>: 왕이 불러낸 문과 유령 호위대. 처음 부를 때 만든다.</summary>
    public Parts.ArkenCourt? Court;
    /// <summary><c>arken_king</c>: 마법 뒤로 걸어 들어와 칠 동작(없으면 0)과, 그때까지 닿지 못하면 그만두는 때(틱).</summary>
    public byte Next;
    public int NextBy;
    /// <summary><c>arken_king</c>: 왕이 제 가슴을 붙드는 것을 이미 보였다. 싸움에 한 번뿐이다. <c>gravedigger</c>: 지난번에 볼 때 어둠 속에 있었다.</summary>
    public bool Held;
    /// <summary><c>gravedigger</c>: 파내기로 해골이 올라올 자리.</summary>
    public Parts.GraveSites Sites;
    /// <summary><c>captain</c>: 부하와 턱, 사슬의 상태. 처음 읽을 때 만든다.</summary>
    public Parts.CaptainState? Captain;
}

/// <summary>적마다 부품 슬롯 12칸(정의 부품 + 모든 페이즈 패턴의 합집합 + 접두사 부품).</summary>
[InlineArray(SlotCount)]
public struct PartSlots
{
    public const int SlotCount = 12;
    private PartSlot _e0;

    public void Clear()
    {
        for (var i = 0; i < SlotCount; i++) this[i] = default;
    }
}

/// <summary>진행 중인 독점 행동. <see cref="PartIndex"/> −1 = 없음.</summary>
public struct ActionState
{
    public sbyte PartIndex;
    public sbyte ActionIndex;
    public byte Stage;
    public float T;
    public Vector2 Dir;
    public Vector2 Point;
    /// <summary>포식할 부하, 또는 <c>royal_combo</c> 의 이번 타격이 날린 검기.</summary>
    public EntityId Target;
    /// <summary>이번 동작이 피해를 한 번 냈음(돌진 닿음).</summary>
    public bool Hit;
    /// <summary>예고 때 정한 이번 돌진의 전체 길이(px)와 남은 선회각(도). 연속 돌진은 매번 새로 정한다.</summary>
    public float DashLength;
    public float DashTurnLeft;
    /// <summary>이 행동이 만드는 투사체가 시야 조건을 지켜야 함(<c>shoot_projectile</c>·<c>clear_sight</c> 패턴 — <c>EnemyProjectileSpawn.SightGated</c>).</summary>
    public bool SightGated;
    /// <summary>패턴 이벤트 프레임의 틱(v0.9.4, 6.20 ① — <c>barrage</c> 파도 k 의 틱 = 이것 + round(k × interval / Dt), 상태 없음).</summary>
    public int BeginTick;
    /// <summary>몇 번째 돌진(<c>dash</c> 연속, 0부터) 또는 탄막 준비·연사 중 후퇴한 틱 수.</summary>
    public int Count;
    /// <summary>여러 틱 동작의 안쪽 단계(dash는 0 줄 예고 / 1 달림, royal_combo는 1이면 늦춘 2타).</summary>
    public byte Sub;
    /// <summary>
    /// 지난 틱 자리(돌진 몸통의 지나간 길 판정 — <c>Enemy.PrevPos</c> 는 BeginTick 이 EnemyThink 앞에서 지금 자리로 덮어 쓰므로 따로 둔다) /
    /// 빈틈 벽의 줄 기준 주인공 자리(첫 파도 틱) / 무덤지기 투척·블랙애시 저격의 조준 보정량.
    /// </summary>
    public Vector2 From;

    public readonly bool Active => PartIndex >= 0;

    public static ActionState None => new() { PartIndex = -1, ActionIndex = -1 };
}

/// <summary>이동 지시 종류(6.6). 공포만 능력을 막는다.</summary>
public enum OrderKind : byte { None, March, Follow, Flee, Rush }

/// <summary>이동 지시. 위치 잡기만 대신한다.</summary>
public struct MoveOrder
{
    public OrderKind Kind;
    public Vector2 Dir;
    public EntityId Leader;
    public Vector2 Offset;
    public int UntilTick;
    /// <summary>문 행진의 진입점 또는 호령 때 고정한 돌격 지점(월드 px).</summary>
    public Vector2? Target;
}
