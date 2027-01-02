namespace DiabloDefenceRemastered.Core.Sim.Contracts;

// 표시 이벤트(시뮬레이션 → 화면, 설계서 3.4·3.5·5.6). 모두 생긴 스테이지 틱(Tick)을 싣고,
// 그릴 때 나이 = 현재 스테이지 틱 − Tick 으로 계산한다(진행량을 누적하지 않는다).

/// <summary>
/// 규칙에 영향 없는 이펙트 한 번(폭발·맞음 불꽃·빛 기둥 …).
/// 크기: <paramref name="Radius"/> &gt; 0 이고 정의가 fit_radius 를 가지면 배율 = Radius / fit_radius, 아니면 정의 scale. 거기에 <paramref name="Scale"/> 을 곱한다.
/// </summary>
public readonly record struct FxEvent(int Tick, EffectDef Def, Vector2 Pos, float Scale, Rgb Tint, float Radius = 0f, Vector2 Dir = default,
                                      string? ProjectileId = null, int Level = 1);

/// <summary>투사체가 막힌 마지막 지면 좌표. 벽 표면 효과에만 쓴다.</summary>
public readonly record struct WallImpact(int Tick, Vector2 Pos, Element Element, float Radius, uint Seed);

public enum WeakPoint : byte { None, Tendril }

/// <summary>피해 숫자. 같은 대상 0.1s 합치기는 게임 쪽.</summary>
public readonly record struct DamageNumber(int Tick, EntityId Target, Vector2 Pos, int Value, bool Crit, bool ToHero)
{
    // 한 방에 죽으면 그리는 시점에는 대상이 없으므로 맞은 순간의 몸 크기와 방향을 남긴다.
    public HitImpact Impact { get; init; }
    public bool GuardBreak { get; init; }
    public WeakPoint WeakPoint { get; init; }
    public Vector2 WeakOffset { get; init; }
    // 메테오 균열로 실제 피해를 받은 적의 발밑에만 불티를 낸다. 직격이나 탐에는 0.
    public float FissureHitRadius { get; init; }
}

public readonly record struct HitImpact(Vector2 Direction, float Height, float Radius, Element Element, bool Bleeds)
{
    /// <summary>얼음 검이나 검기에 직접 베였는지, 무거운 한 방인지(<see cref="DamageFlags"/>).</summary>
    public bool Blade { get; init; }
    public bool Heavy { get; init; }

    public static HitImpact Direct(in DamageRequest hit, Vector2 direction, float height, float radius, Element element, bool bleeds)
    {
        if ((hit.Flags & (DamageFlags.FromHazard | DamageFlags.Burn | DamageFlags.Poison)) != 0) return default;
        return new(direction, height > 0f ? height : radius * 4f, radius, element, bleeds)
        {
            Blade = (hit.Flags & DamageFlags.Blade) != 0,
            Heavy = (hit.Flags & DamageFlags.Heavy) != 0
        };
    }
}

/// <summary>
/// 적 시체(죽음 애니메이션). 그 순간의 색조·알파·발광을 복사해 간다. Culled 는 내지 않는다.
/// <paramref name="Id"/> 는 살아 있을 때의 자세를 이어받을 때, <paramref name="Egg"/> 는 깨기 전에 터진 알인지.
/// 0 이상인 <paramref name="PoseFrom"/>·<paramref name="PoseTo"/> 는 기던 좀비가 엎드린 채 숨지는 장(<see cref="Art.ZombieBody"/>).
/// <paramref name="Enemy"/> 는 죽음 소리 연결(<c>enemies.&lt;id&gt;</c> → 그림 묶음, 7.9), <paramref name="Variant"/> 는 시체 그림의 TRN 변종 페이지.
/// </summary>
public readonly record struct CorpseSpawned(int Tick, EnemyDef Enemy, SpriteSetDef Sprites, string Variant, Vector2 Pos, Vector2 Facing, Rgb Tint,
                                            float Scale, float Alpha, Rgb GlowColor, float GlowAlpha, DeathStyle Death, bool Vanish = false, DeathMark Mark = DeathMark.None,
                                            Element KillingElement = Element.Magic, EntityId Id = default, bool Egg = false,
                                            int PoseFrom = -1, int PoseTo = -1);

/// <summary>
/// 죽을 때 몸 상태(2026-11-30 원소 죽음 연출 — <see cref="Enemy.DeathMark"/>): 얼어 있었으면 깨져 흩어짐(시체 없음), 타고 있었으면 그을린 시체에 잔불·연기.
/// 둘 다면 얼음이 먼저(언 몸은 불이 붙어 있어도 깨진다). 둘 다 시체 폭발·포이즌 익스플로전에 쓸 시체를 남기지 않는다.
/// </summary>
public enum DeathMark : byte { None, Burnt, Shatter }

/// <summary>화면 흔들림. 지금 남은 것 중 가장 센 것을 쓴다(7.2).</summary>
public readonly record struct ShakeEvent(int Tick, float Px, float Duration);

/// <summary>소리 신호 종류 (설계서 7.9). 내는 곳·연결 키는 7.9 표.</summary>
public enum CueKind : byte
{
    /// <summary>WP3 Weapons — 발동 한 번에 하나(여러 발이어도). Subject = WeaponDef.</summary>
    WeaponFired,
    /// <summary>WP4 EnemyThink — attack 클립을 시작할 때. Subject = EnemyDef.</summary>
    EnemyAttack,
    /// <summary>WP4 EnemyThink — special 클립을 시작할 때. Subject = EnemyDef.</summary>
    EnemySpecial,
    /// <summary>휘두를 때마다 <see cref="EnemyAttack"/> 을 따로 내는 패턴의 준비 시작. 대사만 고르고 효과음은 없다. Subject = EnemyDef.</summary>
    EnemyWindup,
    /// <summary>WP3 DamageResolve — 적에게 실제로 들어간 피해. Subject = EnemyDef.</summary>
    EnemyHit,
    /// <summary>WP4 shoot_projectile·projectile_spread. Subject = ProjectileDef.</summary>
    EnemyShot,
    /// <summary>WP3 DamageResolve — 피격 무적이 아닐 때 한 번. Subject 없음.</summary>
    HeroHurt,
    /// <summary>WP3 죽음 처리. Subject 없음.</summary>
    HeroDied,
    /// <summary>WP3 Pickups. Subject = PickupDef.</summary>
    PickupCollected,
    /// <summary>WP3 드롭 생성. Subject = PickupDef.</summary>
    PickupDropped,
    /// <summary>WP4 boss·miniboss 이벤트. Subject = EnemyDef.</summary>
    BossArrived,
    /// <summary>WP4 PhaseController(페이즈 voice: true). Subject = EnemyDef.</summary>
    BossPhase,
    /// <summary>v0.7 <c>RoomFlow</c> — 방이 정리됨(보상 단계 시작). Subject 없음, Pos = 보상 자리.</summary>
    RoomCleared,
    /// <summary>v0.7 <c>RoomFlow</c> — 출구 문이 열림. Subject 없음, Pos = 보상 자리.</summary>
    DoorsOpened,
    /// <summary>v0.7 WP3 Pickups — 문 보상 물체를 주움. Subject = RewardDef.</summary>
    RewardCollected,
    /// <summary>v0.9.1 WP3 — <c>Drink</c> 로 물약 하나를 마심(서서히 회복 시작). Subject 없음, Pos = 주인공. 소리 원작 <c>invpot</c>(WP8)·HUD 물약 칸(WP6). v0.8 의 <c>BeltPotion</c>(저절로 마심)을 바꿈.</summary>
    PotionDrink,
    /// <summary>v0.9.1 WP3 — <c>Drink</c> 를 받았지만 못 마심(창·회복 중·물약 0·체력 가득). Subject 없음. "못 함" 소리.</summary>
    PotionDenied,
    /// <summary>v0.9 <c>RoomFlow</c> — 회복 문을 지나 들어온 방의 첫 틱에 최대 체력 × <c>rules.rooms.rewards.heal_amount</c>(0.5, 최대를 넘지 않음 — 2026-11-12 사용자 결정, v0.9 는 체력 전부). Subject = 그 <c>RewardDef</c>, Pos = 주인공.</summary>
    HealOnEnter,
    /// <summary>v0.9 WP3 — 상인 창이 열림(상인에 닿음). Subject = <c>MerchantDef</c>. 인사 대사(WP8).</summary>
    ShopOpen,
    /// <summary>v0.9 WP3 — 상인 카드를 삼(장비면 끼움). Subject = 산 장비의 <c>ItemBaseDef</c>(끼우기 소리를 칸 종류로 고름), 페핀 카드면 <c>MerchantDef</c>(WP3 단계 2 — 13장). 금화·끼우기 소리.</summary>
    ShopBuy,
    /// <summary>v0.9 WP3 — 금화가 모자라 못 삼(다시 굴리기 포함). Subject = <c>MerchantDef</c>. "못 함" 소리.</summary>
    ShopDenied,
    /// <summary>v0.9.1 V8 WP3 — 보물 상자가 열려 책이 떨어짐(<c>RewardDef.Drop</c>). Subject = 그 <c>RewardDef</c>, Pos = 책 자리.</summary>
    ChestDrop,
    /// <summary>회피 시작. Pos는 출발 지점이고 ui.blink 소리를 한 번 낸다.</summary>
    Blink,
    /// <summary>회피 중이거나 스태미나·이동 공간이 부족해 대시할 수 없다. HUD만 표시한다.</summary>
    BlinkDenied,
    /// <summary>장판 투사체 착지 또는 보스 탄의 벽 충돌. Subject = 착탄음에 대응하는 EffectDef. 모르덴이 튀긴 독물은 소리 없이 자국만 남기며 Subject = 그 ProjectileDef.</summary>
    ProjectileLanded,
    KnifeDraw, WallCrash, RallyCry, BellyRupture, TendrilSever, TendrilHit,
    /// <summary>소환한 탄이 대기를 마치거나 모체에서 분리됨. Subject = 발사된 ProjectileDef.</summary>
    ProjectileReleased,
    /// <summary>곡사 투사체가 첫 착지에서 튀어 오름. Subject = ProjectileDef.</summary>
    ProjectileBounced,
    /// <summary>좀비가 죽지 않고 쓰러짐. 정말 죽은 줄 알게 죽는 소리를 낸다. Subject = EnemyDef.</summary>
    EnemyToppled,
    BurningFuse, GuardBlock, ZombieGrab, GraveFlight, LancePass, DevourHeal, DeathDefiance,
    ArkenEye, LarvaSpawn, RallyArmor,
    IsellaLock, GhoulPounce, GuardBreak, TendrilSweep, TendrilSnap, StaffArc, VeilVanish, VeilReturn, JudgmentDraw, IsellaDraw,
    LavaIgnition, MorgDoor,
    /// <summary>모르덴의 돌진길에서 독늪이 솟기 시작함 / 독늪을 디딘 한 걸음. Subject = EnemyDef, Pos = 발 자리.</summary>
    SwampRise, SwampStep,
    /// <summary>뿜어낸 알이 바닥에 떨어짐 / 알에서 벌레가 나오기 시작함 / 알이 맞았지만 버팀 / 깨기 전에 알이 터짐. Subject = 알 속 적의 EnemyDef.</summary>
    EggLanded, EggHatched, EggHit, EggBurst,
    /// <summary>프로스트 실드가 한 번 막음 / 마지막 한 번을 막고 터짐 / 라이트닝 실드가 탄을 받아침. Subject = 방패 WeaponDef, Pos = 주인공(Parry 는 받아친 자리), Source = 때리거나 쏜 적.</summary>
    ShieldHold, ShieldShatter, Parry,
    /// <summary>물약·엘릭서가 정점을 지나 내려오기 시작함. Subject = PickupDef.</summary>
    PotionFalling,
    /// <summary>물약·엘릭서·마법서·피의 서약이 바닥에 처음 닿음. Subject = PickupDef.</summary>
    PickupLanded,
    /// <summary>길목이 막히기 시작함 · 다시 열리기 시작함(<c>RoadFlow</c> — 길목마다 하나, Subject 없음).</summary>
    RoadShut, RoadOpened,
    /// <summary>비석을 보거나 빌던 순례자가 주인공을 알아챔.</summary>
    PilgrimWake,
    /// <summary>순례자가 지팡이를 휘두르기 직전 힘을 짜낸다.</summary>
    PilgrimEffort,
    /// <summary>문지기 기사. 석상 균열 · 발도 · 칼바람 · 지면 충격(Pos = 착지점, Pattern = 칼집·발·투구를 구분하는 동작명) · 투구 파열 · 지면 전조(Pos) · 솟는 손(Pos).</summary>
    KnightStir, KnightDraw, KnightSwing, KnightSlam, KnightBurst, KnightSwell, KnightSpike,
    DashLanded, ManaShort, LampRestored, LampExpired,
    /// <summary>문지기 기사가 달려들며 칼끝을 끌거나 목의 손을 휘두른다.</summary>
    KnightDrag, KnightLash,
    /// <summary>문지기 기사의 손이 치기 전에 사슬이 당겨짐 · 손톱이 바닥을 긁음 · 벗겨진 투구가 바닥에 떨어짐 · 목에서 팔이 펴져 나옴.</summary>
    KnightReady, KnightRake, KnightHelmet, KnightEmerge,
    /// <summary>문지기 기사의 대검 찌르기와 내려베기. 바닥에 닿는 소리는 KnightSlam이 맡는다.</summary>
    KnightThrust, KnightCleave,
    /// <summary>이셀라의 재장전·불비 낙하·기습·두 번째 페이즈 점화. 착지와 칼자국 폭발은 별개다.</summary>
    IsellaRedraw, IsellaIncoming, IsellaVanish, IsellaFall, IsellaCut, IsellaLand, IsellaBurst, IsellaPhase,
    /// <summary>모르덴의 돌진 시작, 잠수, 표적 밑에서 독늪이 차오르는 순간, 수면 돌파, 토사물 분출.</summary>
    MordenCharge, MordenDive, MordenRise, MordenBreach, MordenPour,
    /// <summary>아르켄이 돌진을 박차고 나가는 순간.</summary>
    ArkenLaunch,
    /// <summary>적이 새로 얼어붙음. 둔화와 이미 걸린 빙결의 연장은 제외한다.</summary>
    EnemyFrozen,
    /// <summary>프리징 스트라이크의 베기(두 번째 return, 세 번째 heavy) / 폭발(둔화만 걸렸으면 chilled) / 검이 부서짐(이른 입력은 hasty).</summary>
    StrikeSwing, StrikeBurst, StrikeMelt,
    /// <summary>검이 굳음 / 머리 위로 넘김 / 발 디딤 / 검기 분리 / 첫 타격. 발과 검기의 heavy는 세 번째 타다.</summary>
    StrikeReady, StrikeCarry, StrikeStep, StrikeWave, StrikeHit,
    /// <summary>무덤지기. 흙을 끼얹음 / 갈고리를 던짐 / 갈고리가 몸에 박힘(방패에 걸리면 shield) / 배의 쇠고리가 풀림(떨어지면 drop) / 가슴 등불이 깨짐.</summary>
    GraveDirt, GraveHook, GraveCatch, GraveBand, GraveLamp,
    /// <summary>
    /// 해골 대장의 한 동작. Pattern 이 무엇인지 말한다: snap(타격 0.45초 전의 "딱", 이어지는 타는 0.30초 전), cut·last_cut·sweep·lash(베는 소리), charge·wall(출발·벽에 박힘),
    /// leap·land(뛰어오름·찍음), flail·flail_wall(부하를 휘두름·벽에 부딪힘), bell·stab(종·나란히 찌름), reap·jaw(사슬을 당김·턱이 갈비뼈에 걸림),
    /// nail_out·answer(못이 빠짐·외침), hop(사슬로 비킴).
    /// </summary>
    Captain,
}

/// <summary>
/// 소리 신호 — "무엇이 일어났나" 만 싣는다(7.9). 시뮬레이션은 소리를 모르고, 게임 AudioSystem(WP8)이 연결 표로 소리를 고른다.
/// </summary>
/// <param name="Subject">신호의 대상 정의(무기·적·투사체·획득물). 없는 신호는 null.</param>
/// <param name="Source">낸 개체(보스·적 ID 등, 없으면 default).</param>
public readonly record struct CueEvent(int Tick, CueKind Kind, Vector2 Pos, IDef? Subject, EntityId Source = default, string? Pattern = null);

/// <summary>실제 이동·충돌로 확정된 번개 경로. 프레임 사이의 튕김도 표시 쪽에 전달한다.</summary>
public readonly record struct ProjectileTrace(int Tick, EntityId Id, ProjectileDef Def, Vector2 From, Vector2 To, bool Turn, bool End, int Level = 1)
{
    public static bool Tracks(Projectile p) => p.Faction == Faction.Hero && p.Def.Id is "pj_lightning" or "pj_chain_lightning" or "pj_charged_bolt" or "pj_sentry_bolt" or "pj_parry_bolt";
}

/// <summary>날아가는 투사체가 적 하나를 지진 순간(<c>ProjectileDef.Zap</c>). 자리는 모두 바닥 좌표.</summary>
public readonly record struct ProjectileZap(int Tick, EntityId Id, Vector2 From, Vector2 To);

// 알림 문구는 표시 이벤트가 아니다: HUD 문구의 출처는 World.Banner(BannerState) 하나다(WP4 가 쓰고 WP6 이 읽는다).

/// <summary>
/// 표시 이벤트 버퍼. <b>틱마다 비우지 않는다</b> — 한 프레임에 여러 틱이 돌아도 앞 틱의 이벤트가 남고,
/// 프레임 끝에 게임이 소비(FxSystem.Consume 등)한 뒤 <see cref="Clear"/> 한다.
/// 그래픽 없는 실행(시험·시나리오)은 <see cref="Enabled"/> = false 로 쌓지 않는다.
/// </summary>
public sealed class PresentationBuffer
{
    public bool Enabled { get; set; } = true;

    public EventList<FxEvent> Effects { get; } = new(64);
    public EventList<DamageNumber> DamageNumbers { get; } = new(64);
    public EventList<CorpseSpawned> Corpses { get; } = new(32);
    public EventList<ShakeEvent> Shakes { get; } = new(8);
    /// <summary>소리 신호(7.9). 프레임 끝 PlayScene: FxSystem.Consume → Audio.Consume → Clear.</summary>
    public EventList<CueEvent> Cues { get; } = new(64);
    public EventList<ProjectileTrace> ProjectileTraces { get; } = new(32);
    public EventList<ProjectileZap> ProjectileZaps { get; } = new(16);
    public EventList<WallImpact> WallImpacts { get; } = new(16);

    public void Effect(in FxEvent e) { if (Enabled) Effects.Add(e); }
    public void Damage(in DamageNumber e) { if (Enabled) DamageNumbers.Add(e); }
    public void Corpse(in CorpseSpawned e) { if (Enabled) Corpses.Add(e); }
    public void Shake(in ShakeEvent e) { if (Enabled) Shakes.Add(e); }
    public void Cue(in CueEvent e) { if (Enabled) Cues.Add(e); }
    public void Trace(in ProjectileTrace e) { if (Enabled) ProjectileTraces.Add(e); }
    public void Zap(in ProjectileZap e) { if (Enabled) ProjectileZaps.Add(e); }

    public void Clear()
    {
        Effects.Clear();
        DamageNumbers.Clear();
        Corpses.Clear();
        Shakes.Clear();
        Cues.Clear();
        ProjectileTraces.Clear();
        ProjectileZaps.Clear();
        WallImpacts.Clear();
    }
}
