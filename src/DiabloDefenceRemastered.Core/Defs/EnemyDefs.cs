using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace DiabloDefenceRemastered.Core.Defs;

public enum MovementKind : byte { Flow, Astar, Direct }

/// <summary>정의 자체의 등급. 정예·우두머리는 정의가 아니라 생성 때 붙는 등급(<c>EnemyRank</c>).</summary>
public enum DefRank : byte { Normal, Miniboss, Boss }

/// <summary>죽음 연출. anim(죽기 클립 재생)만 남았다 — v0.2 의 knight_fade(원작 exe 검사 그림)는 없앴다.</summary>
public enum DeathStyle : byte { Anim }

/// <summary>
/// 몬스터 <c>enemies[]</c> (설계서 6.5). <c>extends</c>·<c>abstract</c>·<c>*_add</c>·<c>*_patch</c> 는 로딩 3단계에서 풀리고 지워진다.
/// 적 하나 = 이동 방식 1개 + 부품 여러 개(<see cref="Behaviors"/>·<see cref="Patterns"/>) + 인스턴스 상태.
/// </summary>
public sealed record EnemyDef : IDef
{
    public required string Id { get; init; }
    public string Name { get; init; } = "";
    /// <summary>원소 저항(2026-11-18 사용자 결정 "몬스터 원소 저항도"). 없으면 모두 0.</summary>
    public ResistDef? Resist { get; init; }
    public IReadOnlyList<string> Tags { get; init; } = [];
    public required DefRef<SpriteSetDef> Sprites { get; init; }
    /// <summary>그림 묶음의 원작 TRN 변종 이름(<c>""</c> = 원색). 묶음 <c>variants</c> 안에 있어야 한다. 변종이 다르면 다른 페이지 파일이다(7.5).</summary>
    public string Variant { get; init; } = "";
    /// <summary>덧입힘(색조·발광·알파·크기)은 정예·우두머리·접두사 표시와 원작에 없는 변형에 쓴다. 일반 몬스터는 될 수 있으면 TRN 만.</summary>
    public Rgb Tint { get; init; } = Rgb.White;
    public GlowDef? Glow { get; init; }
    /// <summary>몸에서 내는 빛(2026-11-13 — 불타는 해골 등, 셰이더 빛이 바닥·벽에 비춤). 없으면 빛 없음. 그리기만 바뀐다.</summary>
    public CarriedLightDef? Light { get; init; }
    public float Scale { get; init; } = 1f;
    public float Alpha { get; init; } = 1f;
    /// <summary>몸 반경. 없으면 round(그림 묶음 base_radius × scale).</summary>
    public float? Radius { get; init; }
    public float Hp { get; init; }
    public float Speed { get; init; }
    public float Damage { get; init; }
    public float Armor { get; init; }
    public float KnockbackResist { get; init; }
    public int Xp { get; init; }
    public MovementKind Movement { get; init; } = MovementKind.Flow;

    [PartKind(PartKind.EnemyBehavior)]
    public IReadOnlyList<PartDef> Behaviors { get; init; } = [];
    public IReadOnlyList<PatternDef> Patterns { get; init; } = [];
    public IReadOnlyList<PhaseDef> Phases { get; init; } = [];
    /// <summary>첫 페이즈의 정해진 순서(v0.9.4, 6.20 ③ — 계약). 페이즈마다 따로 적는다(<see cref="PhaseDef.Sequence"/>, 물려받지 않음).</summary>
    public SequenceDef? Sequence { get; init; }

    /// <summary>중간 보스가 공격 하나를 마치고 다음 공격을 시작하기까지 쉬는 시간(초). 첫 페이즈에만 쓰고, 뒤의 페이즈는 <see cref="PhaseDef.Rest"/> 로 따로 적는다. 체력 문턱에서 나오는 공격은 기다리지 않는다.</summary>
    public float Rest { get; init; }

    /// <summary>멀어진 주인공을 쫓을 때 재촉하는 걸음(보스). 없으면 늘 제 속도로 걷는다.</summary>
    public HurryDef? Hurry { get; init; }

    public DeathStyle Death { get; init; } = DeathStyle.Anim;
    /// <summary>큰 타격에 바닥 피 자국을 남기나(2026-11-29 그을음·피 자국 — 표시 전용). 해골·불타는 시체는 거짓.</summary>
    public bool Bleeds { get; init; } = true;
    /// <summary>직격 하나가 최대 체력의 이만큼을 깎으면 큰 한 방으로 보고 화면을 아주 짧게 멈춘다. 없으면 보스 4%, 정예와 우두머리 15%, 나머지는 멈추지 않는다.</summary>
    public float? HeavyHit { get; init; }
    /// <summary>방패를 들고 있을 때 정면 직격 피해의 감소 비율.</summary>
    public float FrontGuard { get; init; }
    /// <summary>방패 파괴 후 사용할 그림. 없으면 기존의 영구 방어를 유지한다.</summary>
    public DefRef<SpriteSetDef>? BrokenGuardSprites { get; init; }
    public DefRef<DropTableDef>? DropTable { get; init; }
    /// <summary>죽을 때 드롭을 등 뒤로 이만큼(px) 비켜 놓는다. 쓰러진 몸과 유언하는 얼굴을 가리지 않아야 하는 보스가 쓴다. 0이면 그 자리.</summary>
    public float DropBehind { get; init; }
    public DefRank Rank { get; init; } = DefRank.Normal;
    /// <summary>보스는 아니지만 제 공격 규칙을 가진 강한 적. 한 번에 하나만 문으로 들어오고, 살아 있는 동안 일반 적이 덜 나오며, 상자를 떨군다.</summary>
    public bool Strong { get; init; }
    /// <summary>확률 정예 무리의 종류 뽑기에 쓰던 값. 정예 무리를 없애 지금은 읽는 곳이 없다.</summary>
    public bool EliteEligible { get; init; } = true;
    /// <summary>[최소, 최대] 일반 생성 무리 크기(없으면 rules.spawn.group).</summary>
    public int[]? SpawnGroup { get; init; }
    /// <summary>일반 생성에서 이 종류를 더 뽑을 수 있는 동시 생존 상한. 이벤트와 소환은 직접 제한하지 않는다.</summary>
    public int? IntervalLimit { get; init; }
    public float AnimSpeed { get; init; } = 1f;
    public EnrageDef? Enrage { get; init; }
    public ArrivalDef? Arrival { get; init; }
    /// <summary><c>knockback</c>, <c>slow</c> … 버프 <c>debuff</c> 이름과 같은 말.</summary>
    public IReadOnlyList<string> Immunities { get; init; } = [];
    public bool ShowBossBar { get; init; }
    /// <summary>시간 배율 적용 여부(중간 보스·보스 false).</summary>
    public bool TimeScaling { get; init; } = true;
    /// <summary>
    /// 이 적이 쓰는 자원 묶음(v0.6, 6.17 — 헬파이어 몬스터는 <c>hellfire</c>). 꺼짐 단위는 스테이지·직업이라 적은 직접 꺼지지 않고,
    /// 13.5-20 이 "이 적을 내는 스테이지의 <c>requires</c> ⊇ 이것" 을 지킨다(<c>StageReach</c>).
    /// </summary>
    public IReadOnlyList<ContentBundle> Requires { get; init; } = [];
}

/// <summary>
/// 패턴(데코레이터, 6.6): 조건 → 클립 → 예고 → 이벤트 프레임에서 <see cref="Actions"/> 를 순서대로.
/// 여러 틱 동작(dash)은 목록 마지막에만(검증).
/// </summary>
public sealed record PatternDef
{
    public string? Id { get; init; }
    /// <summary>중간 보스가 여러 공격을 쓸 수 있을 때 우선하는 거리. 실제 사거리는 RangeBand로 제한한다.</summary>
    public float[]? PreferredRange { get; init; }
    /// <summary>[최소, 최대] 거리.</summary>
    public float[]? RangeBand { get; init; }
    public float? Cooldown { get; init; }
    /// <summary>HP 비율 문턱 1회.</summary>
    public float? HpOnce { get; init; }
    public ClipKind? Clip { get; init; }
    /// <summary>1부터.</summary>
    public int? EventFrame { get; init; }
    public TelegraphDef? Telegraph { get; init; }
    /// <summary>예고 후 반드시 발사하는 탄막이 조준을 멈추는 시점(발사 전 초).</summary>
    public float AimLockLead { get; init; } = .18f;
    /// <summary>
    /// 패턴 조건(<c>clear_sight</c>): 시작·이벤트 프레임에 표적이 보이는지 본다(<c>PatternAbility.Sighted</c>). 일반 적은 또렷이 보일 때만이고,
    /// 방 전체를 보는 보스는 곧게 쏘는 공격만 벽과 화면 밖에 막힌다.
    /// 직선 예고가 있는 단발 몸통 돌진은 시작할 때만 본다. 꼬리 탄·끝 내려찍기가 붙으면 두 번 모두 검사한다.
    /// 이 패턴이 만드는 투사체는 <see cref="EnemyProjectileSpawn.SightGated"/> 가 참(공정성 <c>unseen_shots</c> 가 센다, 10.1).
    /// </summary>
    public bool ClearSight { get; init; }

    [PartKind(PartKind.EnemyAction)]
    public IReadOnlyList<PartDef> Actions { get; init; } = [];
}

/// <summary>
/// 페이즈. 원본 <see cref="Patch"/>(패턴 ID 별 깊은 병합, 패턴 안 동작은 <c>actions_patch</c>)·<see cref="Add"/>·<see cref="Remove"/> 를
/// <b>로더(WP7)가 푼다</b>: 3단계에서 <c>*_patch</c> 와 같은 깊은 병합으로 페이즈마다 완성된 패턴 JSON 목록을 만들고,
/// 4단계(부품 매개변수 역직렬화·부품 생성)·5단계(DefRef 연결)를 거쳐 <see cref="Patterns"/> 에 채운다.
/// WP4 는 <see cref="Patterns"/> 만 읽어 슬롯 번호 표를 만든다(JSON 을 다시 풀지 않는다).
/// </summary>
public sealed record PhaseDef
{
    public string? Id { get; init; }
    public float HpBelow { get; init; }
    public float Invulnerable { get; init; }
    public ShakeDef? Shake { get; init; }
    public GlowDef? Glow { get; init; }
    public float? Speed { get; init; }
    /// <summary>이 페이즈에서 공격 사이에 쉬는 시간(초). <see cref="EnemyDef.Rest"/> 를 물려받지 않는다.</summary>
    public float Rest { get; init; }
    /// <summary>이 페이즈에 들어설 때 대사를 한 번 더 낸다(신호 <c>BossPhase</c>, 도살자 2페이즈, 7.9).</summary>
    public bool Voice { get; init; }
    public JsonObject? Patch { get; init; }
    public IReadOnlyList<PatternDef> Add { get; init; } = [];
    public IReadOnlyList<string> Remove { get; init; } = [];
    /// <summary>이 페이즈의 정해진 순서(v0.9.4, 6.20 ③ — 계약). <c>patch</c> 로 물려받지 않는다 — 없으면 그 페이즈는 순서 없음.</summary>
    public SequenceDef? Sequence { get; init; }
    /// <summary>전환 틱에 이 적이 쏜 적 투사체를 모두 지운다(v0.9.4, 6.20 ④ — 계약, 해골왕).</summary>
    public bool ClearProjectiles { get; init; }
    /// <summary>페이즈가 바뀔 때 이 적이 소환한 부하만 보상 없이 거둔다.</summary>
    public bool ClearSummons { get; init; }

    /// <summary>
    /// 이 페이즈에서 쓰는 완성된 패턴 목록(로더가 채움, JSON 에 적지 않는다). 정의 <c>patterns</c> 에서 시작해
    /// 첫 페이즈부터 이 페이즈까지의 patch → add → remove 를 차례로 적용한 결과다. 같은 ID 패턴은 원래 자리를 지킨다.
    /// </summary>
    [JsonIgnore]
    public IReadOnlyList<PatternDef> Patterns { get; init; } = [];
}

/// <summary>
/// 정해진 순서(설계 6.20 ③, 기획 9.5). <see cref="Start"/>는 등장·페이즈 전환부터 첫 칸까지 쉬는 시간(초)이다.
/// <see cref="Steps"/> = 칸(패턴 ID + 끝나고 쉬는 초). 끝 칸 다음은 첫 칸. 순서 패턴은 조건 키를 두지 않고 슬롯을 쓰지 않는다(시퀀서 하나가 슬롯 하나).
/// </summary>
public sealed record SequenceDef
{
    public float Start { get; init; }
    public IReadOnlyList<SequenceStepDef> Steps { get; init; } = [];
    /// <summary>걸어서 근접 사거리에 닿지 못할 때 그 칸 앞에 끼우는 돌진. 붙으면 미뤄 둔 칸을 바로 잇는다.</summary>
    public SequenceStepDef? Pursuit { get; init; }
    /// <summary>근접 사거리까지 접근하지 못할 때 해당 칸을 대신하는 공격.</summary>
    public SequenceStepDef? Ranged { get; init; }

    public IEnumerable<SequenceStepDef> AllSteps()
    {
        foreach (var step in Steps) yield return step;
        if (Pursuit is not null) yield return Pursuit;
        if (Ranged is not null) yield return Ranged;
    }
}

/// <summary>순서 한 칸: 패턴 ID(그 페이즈 완성 목록 안) + 끝나고 쉬는 초.</summary>
public sealed record SequenceStepDef
{
    /// <summary>다음 칸과 짝지어 가까울 때 근접기, 멀 때 원거리기를 먼저 쓴다.</summary>
    public bool PairNext { get; init; }
    public required string Pattern { get; init; }
    public float Wait { get; init; }
    /// <summary>근접 동작을 시작할 거리. 추격 한도에 닿으면 원거리 패턴을 쓰거나 다음 칸으로 넘긴다.</summary>
    public float Approach { get; init; }
    /// <summary>동작을 끝낸 뒤 wait 동안 추격도 멈춘다.</summary>
    public bool Rest { get; init; }
}

/// <summary>재촉하는 걸음 <c>{ "speed_mul", "from", "full" }</c>: 거리가 <see cref="From"/>을 넘으면 빨라지기 시작해 <see cref="Full"/>부터 <see cref="SpeedMul"/>배다. 벽을 돌아가야 하면 가까워도 재촉한다.</summary>
public sealed record HurryDef
{
    public float SpeedMul { get; init; } = 1f;
    public float From { get; init; }
    public float Full { get; init; }
}

/// <summary>광폭화. after 는 등장 시각부터 센다.</summary>
public sealed record EnrageDef
{
    public ClockTime After { get; init; }
    public float DamageMul { get; init; } = 1f;
    public float SpeedMul { get; init; } = 1f;
}

public sealed record ArrivalDef
{
    public string Banner { get; init; } = "";
    public float Time { get; init; }
    public ShakeDef? Shake { get; init; }
}

/// <summary>
/// 접두사 <c>affixes[]</c> (설계서 6.7). JSON 의 <c>behaviors_add</c> 는 부모가 없으므로 로딩 때 <see cref="Behaviors"/> 가 된다.
/// 정의 부품 뒤 슬롯에 붙는다.
/// </summary>
public sealed record AffixDef : IDef
{
    public required string Id { get; init; }
    public string Name { get; init; } = "";
    public IReadOnlyDictionary<EnemyStatKey, float> Stats { get; init; } = new Dictionary<EnemyStatKey, float>();
    public IReadOnlyList<string> Immunities { get; init; } = [];
    public Rgb? Glow { get; init; }
    public IReadOnlyList<string> ExcludeTags { get; init; } = [];
    public IReadOnlyList<string> ExcludeParts { get; init; } = [];

    // ── 2026-11-14 디아2식 정예·우두머리(기획 9.1~9.3) ──
    /// <summary>우두머리 이름 밑 접두사 줄에 쓰는 짧은 이름(없으면 <see cref="Name"/>). 정예는 <see cref="Name"/> 을 종류 이름 앞에 붙인다.</summary>
    public string Label { get; init; } = "";
    /// <summary>받을 수 있는 등급: <c>elite</c>(정예 무리 공통 형)·<c>unique</c>(우두머리). 비면 둘 다.</summary>
    public IReadOnlyList<string> Ranks { get; init; } = [];
    /// <summary>같은 무리 이름(<c>aura</c>·<c>enchant</c>)끼리는 한 적에 하나만.</summary>
    public string? Group { get; init; }
    /// <summary>이 부품 종류 중 하나가 정의 <c>behaviors</c> 에 있어야 붙는다(다중 사격 = <c>shoot_projectile</c>). 비면 조건 없음.</summary>
    public IReadOnlyList<string> RequireParts { get; init; } = [];
    /// <summary>몸 알파 배율(유령 0.6). null = 그대로.</summary>
    public float? Alpha { get; init; }
    /// <summary>몸에 지닌 빛(불꽃·냉기·번개 강화 — 셰이더 빛, 정의 <c>light</c> 가 없을 때).</summary>
    public CarriedLightDef? Light { get; init; }
    /// <summary>우두머리 오라의 표시 효과. 판정과 무관하다.</summary>
    public EffectRef? Overlay { get; init; }
    /// <summary>주인공을 맞히면 냉기 둔화(<c>DamageFlags.Chill</c>, 근접·이 적의 탄 모두).</summary>
    public bool Chill { get; init; }
    /// <summary>주인공을 맞히면 앰플리파이 데미지 저주(<c>DamageFlags.Amplify</c> — 2026-11-18 "저주받은", 근접·이 적의 탄 모두).</summary>
    public bool Amplify { get; init; }
    /// <summary><c>shoot_projectile</c> 한 번에 더 쏘는 탄 수(다중 사격 — 부채꼴).</summary>
    public int ExtraShots { get; init; }

    /// <summary>이 등급이 받을 수 있는가(<see cref="Ranks"/> 가 비면 둘 다).</summary>
    public bool AllowsRank(string rank)
    {
        if (Ranks.Count == 0) return true;
        foreach (var r in Ranks)
            if (string.Equals(r, rank, StringComparison.Ordinal)) return true;
        return false;
    }

    [PartKind(PartKind.EnemyBehavior)]
    public IReadOnlyList<PartDef> Behaviors { get; init; } = [];
}

/// <summary>버프 <c>buffs[]</c>. 같은 버프는 큰 값 하나만, 다른 버프는 더한다. debuff 이름이 정의 immunities 에 있으면 안 붙는다.</summary>
public sealed record BuffDef : IDef
{
    public required string Id { get; init; }
    public IReadOnlyDictionary<EnemyStatKey, float> Stats { get; init; } = new Dictionary<EnemyStatKey, float>();
    public Rgb? FootRing { get; init; }
    /// <summary>
    /// 오라를 받는 동안 약하게 표시한다. 주인은 자기 오라만 표시하며 <see cref="FootRing"/>보다 우선한다.
    /// </summary>
    public EffectRef? Overlay { get; init; }
    public string? Debuff { get; init; }
}
