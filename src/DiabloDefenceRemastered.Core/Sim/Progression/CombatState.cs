namespace DiabloDefenceRemastered.Core.Sim.Progression;

/// <summary>
/// 대기 중인 보상 창 하나(마법서 = Tome, 피의 서약 = Shrine — 6.18, 강화 창 = Upgrade — 2026-11-18). <paramref name="Preview"/> = 문 위에 보인 카드(첫 카드 묶음에 반드시 넣음).
/// <paramref name="Tag"/> = 원소 표시 문의 원소(2026-12-04 — 그 원소 카드를 먼저 뽑음).
/// </summary>
public readonly record struct PendingReward(RewardDef Reward, OfferSource Source, CardPreview? Preview = null, Element? Tag = null);

/// <summary>
/// WP3 의 방 수명 상태(<see cref="World.Combat"/>). 판 수명 값(레벨·경험치·재추첨·<c>Mods</c>·<c>Shrines</c>·시간 효과)은 방을 나갈 때
/// <see cref="HeroCarrier.Capture"/> 가 짐에 담고 새 방에서 <see cref="HeroCarrier.Restore"/> 가 되살린다 — 모듈 인스턴스·정적 필드에는 두지 않는다(11.2).
/// </summary>
public sealed class CombatState
{
    /// <summary>시간 효과 ID: 마력 폭주(짐 <c>Effects</c> 의 이름 — WP3 가 정함).</summary>
    public const string SurgeEffectId = "mana_surge";
    /// <summary>시간 효과 ID: 마시던 물약의 서서히 회복(v0.9.1 — 짐 <c>Effects</c> 의 남은 틱·남은 양, 보통 문을 넘을 때. 계단 문은 <c>RunSession</c> 이 바로 채움).</summary>
    public const string PotionHealEffectId = "potion_heal";

    public int Level = 1;
    public int Xp;
    public int PendingLevelUps;
    public int RerollsLeft;
    /// <summary>대기 중인 상자들의 강화 횟수(먼저 연 순서).</summary>
    public readonly List<int> Chests = [];
    /// <summary>대기 중인 보상 창(주운 순서).</summary>
    public readonly List<PendingReward> Rewards = [];
    /// <summary>
    /// 이 방의 시체(2026-11-18 네크로맨서 시체 폭발 — 적이 죽은 자리·그 적의 최대 체력, 죽은 순서). 상한 <see cref="CorpseCap"/>(넘치면 오래된 것부터 버림).
    /// 그리기의 시체(FxSystem)와 따로 — 시체를 터뜨려도 그림 시체는 남는다.
    /// </summary>
    public readonly List<(Vector2 Pos, float MaxHp)> Corpses = [];
    /// <summary>적을 끌어당기는 소환수(2026-11-18 골렘 도발 — <c>EnemyCtx.Decoy</c>). 소환이 넣고, 부서지면 비움. 지워진 투사체면 무시.</summary>
    public Projectile? Decoy;
    public const int CorpseCap = 48;
    /// <summary>판 끝까지 가는 능력치 더하기(<c>단련</c>·성소 대가 — 짐 <c>Mods</c>). <see cref="StatKey"/> 번호로.</summary>
    public readonly float[] Mods = new float[StatKeys.Count];
    /// <summary>이 판에 받은 성소 ID(짐 <c>Shrines</c>).</summary>
    public readonly List<string> Shrines = [];
    /// <summary>마력 폭주 남은 틱·쿨 감소 비율(시간 효과 — <c>World.TimedEffectsRun</c> 일 때만 줄어든다).</summary>
    public int SurgeTicks;
    public float SurgePct;
    /// <summary>선택 창이 닫혔다 — 다음 스테이지 틱 <c>HeroControl</c> 이 밀어내기(<c>level_up_push</c>)를 한다.</summary>
    public bool PushPending;
    /// <summary>지금 보여 주는 레벨업 창·보상 창(처음 부를 때 만들고 고르기·재추첨·건너뛰기가 지운다).</summary>
    public LevelUpOffer? LevelOffer;
    public LevelUpOffer? RewardOffer;
    /// <summary>이번 틱 <c>DamageQueue</c> 에서 WP3(투사체·장판·예고)가 넣은 적 쪽 요청이 시작하는 자리(공정성 <c>hidden_hits</c> 가르기).</summary>
    public int OwnEnemyRequestsFrom = int.MaxValue;

    /// <summary>큰 한 방에 다시 멈출 수 있는 틱(<c>DamageResolveSystem</c>). 앞은 적이 맞을 때, 뒤는 주인공이 맞을 때.</summary>
    public int HeavyHitReadyTick, HeroHitReadyTick;
    internal readonly List<Projectiles.IceBurst> IceBursts = [];
    /// <summary>
    /// 만렙 시각의 밑(v0.9 — <see cref="HeroCarrier.Restore"/> 가 짐의 만렙 순번 수로 둠, 첫 방 0). 이 방에서 만렙이 된 무기의 <c>MaxedAtTick</c> = <c>Tick + MaxedBase</c>
    /// (<see cref="Build.MaxedStamp"/>) — 짐에서 푼 순번(0..MaxedBase−1)보다 늘 뒤라 새 방 첫 틱에 만렙이 되어도 "먼저 만렙이 된 무기" 순서가 섞이지 않는다.
    /// </summary>
    public int MaxedBase;
    /// <summary>상인 창 선택 입력 잠금 남은 앱 틱(v0.9 — 열 때 <c>rules.level_up.input_lock</c> × 60, <see cref="Shops.ShopInput"/> 이 앱 틱마다 줄임).</summary>
    public int ShopLockTicks;
    /// <summary>주인공이 상인 여는 거리 밖에 섰음(v0.9 — 닫은 뒤에는 밖으로 나갔다 다시 들어와야 다시 연다). 방 처음엔 참.</summary>
    public bool ShopAway = true;
    /// <summary>이 방에서 닫은 선택 창 수(2026-11-18 — 로그 <c>ROOM windows</c>, 고르기·건너뛰기 모두).</summary>
    public int WindowsClosed;
    /// <summary>
    /// 마나 집계(2026-11-21 조작 정체성 A — 로그 <c>ROOM mana_short·casts</c>, 이 방): 키 주문 칸이 쿨이 끝나고 다른 시전이 없는 틱(칸마다, 키 입력과 무관),
    /// 그중 마나가 모자란 틱, 키 주문 시전 수.
    /// </summary>
    public int KeyReadyTicks, KeyManaShortTicks, KeyCasts;
    /// <summary>능력치를 다시 계산해야 함(칸·레벨·덧값이 바뀜).</summary>
    public bool StatsDirty = true;

    /// <summary>공간 질의 결과 버퍼(할당 0).</summary>
    internal readonly int[] Query = new int[1024];
    /// <summary>벤 적을 돌아보는 도중에 터진 얼음의 둘레를 찾을 때 쓴다(<see cref="Query"/> 를 덮지 않게).</summary>
    internal readonly int[] BurstQuery = new int[1024];
}
