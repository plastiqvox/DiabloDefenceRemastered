using System.Runtime.CompilerServices;

namespace DiabloDefenceRemastered.Core.Sim;

/// <summary>투사체 궤적(설계서 5.4) — 뜨거운 반복이라 가상 호출 대신 열거형 + switch. 새 궤적 = 값 하나 + 함수 하나.</summary>
public enum MotionKind : byte { Straight, Homing, Orbit, Ricochet, Spiral, Chase, Wander, NovaRing, IceLob, HoverBolt }

/// <summary>맞은 적 목록 16칸(관통·튕김이 같은 적을 두 번 때리지 않게, 넘치면 가장 오래된 것부터 덮음 — 5.4).</summary>
[InlineArray(Capacity)]
public struct HitList
{
    public const int Capacity = 16;
    private EntityId _e0;
}

/// <summary>투사체 — WP3 조각(설계서 5.4·11.2): 궤적·피해·관통·맞은 목록·폭발.</summary>
public sealed partial class Projectile
{
    public MotionKind Motion;
    /// <summary>얼음 화살의 좌우 간격(px)과 발사 시각(소환 후 초). 비행 중에도 그림의 높이를 계산할 때 쓴다.</summary>
    public float BoltOffset, BoltDelay;
    /// <summary>주인공 쪽: 무기 원값(damage_pct 없음). 적 쪽: 최종 피해(정수).</summary>
    public float Damage;
    /// <summary>발사 순간 복사한 damage_pct·치명 확률(주인공 쪽, 5.2 발사 시점 고정).</summary>
    public float DamagePct;
    public float CritChance;
    public float Knockback;
    /// <summary>적 탄: 쏜 적의 <c>Enemy.HitFlags</c>(생성 때 복사 — 냉기 강화 탄이 쏜 적이 죽은 뒤에도 둔화를 건다).</summary>
    public DamageFlags HitFlags;
    /// <summary>남은 관통 수(맞을 때마다 1 줄고 0 이면 끝). 궤도 구체는 무한.</summary>
    public int PierceLeft;
    /// <summary>유도·튕김 대상.</summary>
    public EntityId Target;
    /// <summary>유도 회전율(라디안/초).</summary>
    public float TurnRate;
    /// <summary>사거리로 끝나는 투사체의 남은 거리(px, +∞ = 수명만).</summary>
    public float RangeLeft;
    public float Speed;
    /// <summary>불규칙한 전기: 발사 때 고정한 바닥 방향·최대 편향(도)·궤적 씨앗. 대상을 따라 꺾지 않는다.</summary>
    public float WanderHeading;
    public float WanderAngle;
    public uint WanderSeed;
    /// <summary>노바의 실제 팽창 반경·보간용 이전 반경. 한 방전의 중복 명중은 16칸 순환 목록과 별도로 보존한다.</summary>
    public float NovaRadius, NovaPreviousRadius;
    public HashSet<EntityId>? NovaHits;
    public HitList Hits;
    public int HitCount;
    /// <summary>폭발 반경(0 = 폭발 없음)·폭발 피해 원값.</summary>
    public float ExplodeRadius;
    public float ExplodeDamage;
    /// <summary>한 시전의 폭발들이 공유하는 피격 목록. 다른 발이 남아 있을 수 있어 반납할 때 참조만 끊는다.</summary>
    public HashSet<EntityId>? ExplosionHits;
    public float RepeatDamageMul;
    /// <summary>궤도: 주인공 기준 각(라디안)·반경·각속도(라디안/초)·적별 타격 간격(초).</summary>
    public float OrbitAngle;
    public float OrbitRadius;
    public float AngularSpeed;
    public float HitInterval;
    /// <summary>튕김 남은 수·튕김 찾는 반경.</summary>
    public int BouncesLeft;
    public float BounceRange;
    /// <summary>쏜 무기(진화 추가 효과). 적 투사체는 null.</summary>
    public WeaponDef? Weapon;
    /// <summary>시야 조건 발사(적 쪽 — 공정성 수 세기에 쓴 값, 5.1).</summary>
    public bool SightGated;
    /// <summary>적 쪽 <c>on_end</c> 장판의 틱 피해(쏜 적의 배율로 발사 순간에 굳힌 최종 값, 5.2).</summary>
    public float OnEndDamage;
    /// <summary>적을 맞히지 않음(메테오 표시처럼 수명이 끝나야 터지는 것 — 2026-11-17).</summary>
    public bool NoHit;
    /// <summary>자식 뿌리기(<c>ProjectileDef.Emit</c>): 다음까지 남은 초·지금까지 뿌린 횟수. 지지기(<c>Zap</c>)는 앞 칸을 지난번부터 모인 초로 쓴다.</summary>
    public float EmitTimer;
    public int EmitIndex;
    /// <summary>나선(<see cref="MotionKind.Spiral"/>): 중심(쏜 자리)·반경 늘어나는 속도(px/s). 각·반경·각속도는 궤도 칸을 같이 쓴다.</summary>
    public Vector2 SpiralCenter;
    public float RadialSpeed;
    /// <summary>넓은 날(<c>ProjectileDef.Wave</c>): 떠난 자리와 갈래마다 벽까지의 거리.</summary>
    public Vector2 WaveFrom;
    public float[]? WaveLanes;
    /// <summary>소환수 체력(2026-11-18 골렘 도발 — 적 근접이 깎고 0 이면 사라짐). 소환수가 아니면 0.</summary>
    public float SummonHp;
    /// <summary>소환수 처음 체력(2026-11-18 — 골렘 발밑 체력 막대).</summary>
    public float SummonHpMax;

    /// <summary>이 적을 이미 맞혔나.</summary>
    public bool HasHit(EntityId id)
    {
        var n = Math.Min(HitCount, HitList.Capacity);
        for (var i = 0; i < n; i++)
            if (Hits[i] == id) return true;
        return false;
    }

    /// <summary>이 적을 몇 번째로 맞혔나(1부터, 클수록 최근). 목록에 없으면 0.</summary>
    public int LastHit(EntityId id)
    {
        for (var i = HitCount; i > Math.Max(0, HitCount - HitList.Capacity); i--)
            if (Hits[(i - 1) % HitList.Capacity] == id) return i;
        return 0;
    }

    public void AddHit(EntityId id)
    {
        Hits[HitCount % HitList.Capacity] = id;
        HitCount++;
    }

    partial void ResetCombat()
    {
        Motion = MotionKind.Straight;
        BoltOffset = BoltDelay = 0f;
        Damage = DamagePct = CritChance = Knockback = 0f;
        HitFlags = DamageFlags.None;
        PierceLeft = 0;
        Target = EntityId.None;
        TurnRate = 0f;
        RangeLeft = float.PositiveInfinity;
        Speed = 0f;
        WanderHeading = 0f;
        WanderAngle = 0f;
        WanderSeed = 0;
        NovaRadius = NovaPreviousRadius = 0f;
        NovaHits?.Clear();
        Hits = default;
        HitCount = 0;
        ExplodeRadius = ExplodeDamage = 0f;
        ExplosionHits = null;
        RepeatDamageMul = 1f;
        OrbitAngle = OrbitRadius = AngularSpeed = HitInterval = 0f;
        BouncesLeft = 0;
        BounceRange = 0f;
        Weapon = null;
        SightGated = false;
        OnEndDamage = 0f;
        NoHit = false;
        EmitTimer = 0f;
        EmitIndex = 0;
        SpiralCenter = Vector2.Zero;
        RadialSpeed = 0f;
        WaveFrom = Vector2.Zero;
        SummonHp = 0f;
        SummonHpMax = 0f;
    }
}
