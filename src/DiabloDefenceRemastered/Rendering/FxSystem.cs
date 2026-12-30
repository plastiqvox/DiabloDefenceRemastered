using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>재생 중인 표시 이펙트 하나(<see cref="FxEvent"/> 를 그대로 — 나이 = 지금 스테이지 틱 − <see cref="FxEvent.Tick"/>).</summary>
public readonly record struct ActiveFx(FxEvent Event, float Scale, float Life);

/// <summary>
/// 표시 이펙트 (설계서 5.6·7.8, 소유 WP5). 표시 이벤트 버퍼의 이펙트·피해 숫자·시체·흔들림을 가져가 풀에서 재생한다(나이 = stageTick − 항목 Tick).
/// 인스턴스는 <see cref="WorldRenderer.Fx"/>. 버퍼 비우기는 부르는 쪽(PlayScene)이 Consume 뒤에 한다.
/// <list type="bullet">
/// <item>이펙트 풀 256(가득 차면 가장 오래된 것을 바꿈). 반복 이펙트는 표시 이벤트로 오면 intro + 한 바퀴(빛 지속이 더 길면 그만큼)만 — 오래 남는 반복은 장판(Hazard)이 그린다.</item>
/// <item>피해 숫자 120(<see cref="DamageNumberPool"/> — 같은 대상 0.1s 합침), 시체 150(가장 오래된 것부터 바꿈), 흔들림은 남은 것 중 가장 센 것(<see cref="ShakeMath"/>).</item>
/// <item><see cref="Attach"/>(v0.7.1, 7.11): 새 월드 = 남은 항목을 모두 버림(옛 방의 "생긴 틱" 이 새 <c>World.Tick</c> 0 에서 음수 나이가 되지 않게).</item>
/// </list>
/// </summary>
public sealed class FxSystem : IWorldBound
{
    public const int EffectCapacity = 256;
    public const int CorpseCapacity = 150;

    private readonly ActiveFx[] _effects = new ActiveFx[EffectCapacity];
    private int _effectCount;
    private readonly CorpseSpawned[] _corpses = new CorpseSpawned[CorpseCapacity];
    private int _corpseCount;
    private int _corpseNext;
    private readonly List<ShakeEvent> _shakes = [];
    /// <summary>마지막으로 쓰러진 보스의 자리, 몸 높이(월드 px), 스테이지 틱. 그 몸을 덮는 효과와 글자를 비킨다(<see cref="Clearing"/>).</summary>
    internal (Vector2 At, float Height, int Tick, EntityId Id)? Fallen { get; private set; }
    private CueEvent? _bossFocus;
    internal CueEvent? RoyalPhase => _bossFocus is { Kind: CueKind.BossPhase, Subject.Id: "skeleton_king" } cue ? cue : null;
    internal Vector2 PhaseCenter { get; private set; }
    /// <summary>왕의 첫 전환 틱. 다음 전환에서 신호가 새로 와도 벽을 덮은 촉수의 시계는 여기서부터 이어진다.</summary>
    internal int RoyalSince { get; private set; }
    private Vector2 _previousPan;
    private Vector2 _bossGoal;
    private float _bossWatch;   // 이 틱까지는 더 멀리 본다
    private BossGaze _gaze;
    internal readonly record struct Echo(EntityId Id, Vector2 Pos, int Tick);
    internal Queue<Echo> BrideEchoes { get; } = new(48);
    /// <summary>모르덴이 독늪을 디딘 자리(<see cref="CueKind.SwampStep"/>). 멈춰 고꾸라지는 마지막 한 번은 더 크게 튄다.</summary>
    public readonly record struct Splash(Vector2 Pos, Vector2 Dir, int Tick, float Strength);
    internal Queue<Splash> Splashes { get; } = new(8);

    /// <summary>튄 독물이 바닥이나 몸에 맞아 터진 자리. 알이 떨어지거나 터진 자리도 같은 점액이 튄다.</summary>
    public readonly record struct Splat(Vector2 Pos, int Tick, float Size = 1f);
    internal Queue<Splat> Splats { get; } = new(48);

    /// <summary>모르덴이 돌진 끝에 내려찍은 자리. 차올라 있던 담즙이 튀었다가 빠질 때까지 남긴다.</summary>
    public readonly record struct Crush(Vector2 Pos, float Radius, int Tick);
    internal Queue<Crush> Crushes { get; } = new(2);

    /// <summary>문지기 기사가 땅을 울린 자리와, 손이 밀어 올리고 솟는 자리. 그리는 쪽이 저마다 한 번씩 읽게 잠깐만 남긴다.</summary>
    internal Queue<CueEvent> KnightCues { get; } = new(8);
    internal Queue<Knock> Knocks { get; } = new(8);
    /// <param name="Clear">찍은 손이 덮고 있어 돌과 먼지가 나지 않는 반경(px). 칼과 발은 0 이다.</param>
    /// <param name="Settle">0 보다 크면 밀려난 돌먼지가 그때(초)까지 걷힌다.</param>
    internal readonly record struct Knock(Vector2 At, Vector2 Dir, float Radius, int Tick, float Clear = 0f, float Settle = 0f);
    /// <summary>기사의 손톱이 바닥을 긁고 가는 길. 자리마다 <c>Delay</c> 초 뒤에 잔돌이 밀려난다.</summary>
    internal Queue<Scrape> Scrapes { get; } = new(2);
    internal readonly record struct Scrape((Vector2 Foot, Vector2 Dir, float Delay)[] Path, int Tick);

    public DamageNumberPool Numbers { get; } = new();
    internal HitImpactArt Impacts { get; } = new();
    internal BurningBones Bones { get; } = new();
    public SpellSurface Surface { get; } = new();
    public RoomReactions Reactions { get; } = new();

    public ReadOnlySpan<ActiveFx> Effects => _effects.AsSpan(0, _effectCount);

    /// <summary>시체(오래된 순 — 링 버퍼를 펼친 순서는 <see cref="CorpseAt"/>).</summary>
    public int CorpseCount => _corpseCount;

    /// <summary>오래된 순 i 번째 시체.</summary>
    public ref readonly CorpseSpawned CorpseAt(int i)
    {
        var start = _corpseCount < CorpseCapacity ? 0 : _corpseNext;
        return ref _corpses[(start + i) % CorpseCapacity];
    }

    /// <summary>담즙이 덮은 바닥인가. 젖은 돌을 밟은 맑은 물결이 독 위에 뜨지 않게 한다.</summary>
    private static bool InBile(World world, Vector2 pos)
    {
        foreach (var h in world.Hazards.Items)
            if (!h.Removed && h.Effect?.Id == RotAcidMotion.PoolId && Vector2.DistanceSquared(h.Nearest(pos), pos) < h.Radius * h.Radius) return true;
        return false;
    }

    public void Consume(PresentationBuffer buffer, int stageTick)
    {
        var now = stageTick * World.Dt;
        Reactions.Advance(stageTick);
        if (_world is { } world)
        {
            var hero = world.Hero;
            Surface.MoveHero(hero, now);
            if (!hero.Dead && !InBile(world, hero.Pos)) Reactions.Walk(BloodFootprints.HeroKey, hero.PrevPos, hero.Pos, stageTick);
            while (BrideEchoes.TryPeek(out var old) && stageTick - old.Tick >= 21) BrideEchoes.Dequeue();
            foreach (var enemy in world.Enemies.Items)
            {
                if (enemy.Def.Id == "mourning_bride")
                {
                    if (enemy.IsAlive && (stageTick + enemy.Id.Slot) % 4 == 0 && enemy.Pos != enemy.PrevPos)
                    {
                        if (BrideEchoes.Count >= 48) BrideEchoes.Dequeue();
                        BrideEchoes.Enqueue(new(enemy.Id, enemy.Pos, stageTick));
                    }
                    continue; // 떠다니는 망령은 바닥을 밟지 않는다.
                }
                if (enemy.Downed)
                {
                    if (enemy.IsAlive && enemy.Def.Bleeds) Marks.AddDrag(enemy.Id, enemy.Pos, now);
                    continue; // 기는 몸은 발자국을 남기지 않는다.
                }
                if (enemy.IsAlive && enemy.LiftTime <= 0f && Vector2.DistanceSquared(hero.Pos, enemy.Pos) < 480f * 480f && !InBile(world, enemy.Pos))
                    Reactions.Walk(enemy.Id, enemy.PrevPos, enemy.Pos, stageTick);
            }
            // 불길과 뜨거운 균열은 서리와 닿으면 순서에 상관없이 반응한다.
            foreach (var h in world.Hazards.Items)
                if (!h.Removed && h.Effect?.Id is FireWallSpan.EffectId or MeteorArt.FissureId &&
                    (stageTick - h.SpawnTick) % 33 == 0)
                    Reactions.ContactAt(h.Pos, h.Radius, now, true);
        }
        foreach (ref readonly var impact in buffer.WallImpacts.AsSpan())
        {
            Surface.HitWall(impact);
            if (impact.Element == Element.Lightning) Reactions.Arc(impact.Pos, now);
            else Reactions.ContactAt(impact.Pos, 24f, now, impact.Element == Element.Fire);
        }
        foreach (ref readonly var trace in buffer.ProjectileTraces.AsSpan())
        {
            Reactions.Arc(trace.To, now);
            if (trace.Def.Id == "pj_charged_bolt")
                ChargedBolts.Add(trace, _world is { } from && from.Projectiles.TryGet(trace.Id, out var bolt) && Core.Sim.Weapons.HeroGuard.FromParry(from.Hero, bolt) ? GuardArt.BoltLift : null);
            else if (trace.Def.Id is LightningSentryArt.BoltId or GuardArt.BoltId) LightningSentry.Add(trace);   // 바닥 그을음은 남기지 않는다 — 한 시전의 세 줄이 같은 적 앞에서 겹쳐 검은 띠가 된다
            else
            {
                LightningBolts.Add(trace);
                Surface.Track(trace);
            }
        }
        foreach (ref readonly var zap in buffer.ProjectileZaps.AsSpan()) BallLightning.Add(zap);
        LightningBolts.Expire(now);
        ChargedBolts.Expire(now);
        BallLightning.Expire(now);
        LightningSentry.Expire(now);
        foreach (ref readonly var e in buffer.Effects.AsSpan())
        {
            AddEffect(e);
            if (e.Def.Id == RotAcidMotion.CrushId) Crushes.Enqueue(new(e.Pos, e.Radius, e.Tick));
            if (e.Def.Procedural == VolumeFireArt.DetonationEffect && _world?.Arena is { } arena)
                Bones.Burst(e, arena);
            Surface.Impact(e);
            if (e.Def.Light is { Fx: LightFx.Embers } && e.Def.Shake is not null)
            {
                var radius = e.Radius > 0f ? e.Radius : 48f;
                // 메테오의 균열은 피해 구역과 함께 사라져야 하므로 영구 균열은 생략한다. 식은 그을음만 잠시 남긴다.
                var meteor = e.Def.Id == MeteorArt.ImpactId;
                Reactions.Blast(e.Pos, radius, now, fracture: !meteor);
                Reactions.ContactAt(e.Pos, radius, now, true);
                // 파이어볼은 석판 균열과 파편만 남긴다.
                if (meteor) Marks.AddScorch(e.Pos, radius, now, life: 11f);
                else if (e.Def.Id != LavaImpactId)
                    Marks.AddScorch(e.Pos, e.Radius > 0f ? e.Radius : 40f * (e.Scale > 0f ? e.Scale : 1f), now);
            }
            else if (e.Def.Light is { Fx: LightFx.Frost } || e.Def.Procedural == FrostNovaArt.Impact)
                Reactions.ContactAt(e.Pos, Math.Max(27f, e.Radius), now, false);
        }
        foreach (ref readonly var d in buffer.DamageNumbers.AsSpan())
        {
            Numbers.Add(d);
            Impacts.Add(d);
            if (d.Impact.Element == Element.Lightning) Reactions.Arc(d.Pos, now);
            if (d.Impact.Element is Element.Fire or Element.Cold)
                Reactions.ContactAt(d.Pos, 18f, now, d.Impact.Element == Element.Fire);
            // 피 자국(2026-11-29): 피가 나는 적의 큰 타격
            if (!d.ToHero && _world?.Enemies.Get(d.Target) is { Def.Bleeds: true } hit)
                Marks.AddHit(d.Target, d.Pos, d.Value, hit.MaxHp, d.Crit, now);
        }
        foreach (ref readonly var c in buffer.Corpses.AsSpan())
        {
            AddCorpse(c);
            if (!c.Vanish && c.Enemy.Rank is DefRank.Boss or DefRank.Miniboss) Fallen = (c.Pos, c.Sprites.BodyHeight * (c.Scale > 0f ? c.Scale : 1f), c.Tick, c.Id);
            // 죽인 한 방도 큰 타격 — 한 방에 죽은 적은 피해 숫자를 처리할 때 이미 목록에서 빠져 있어 시체 자리에 남긴다.
            // 원소 죽음(2026-11-30): 타 죽으면 피 대신 그을음, 얼어 깨지면 자국 없음
            if (c.Mark == DeathMark.Burnt) Marks.AddScorch(c.Pos, BurntScorchRadius * (c.Scale > 0f ? c.Scale : 1f), now);
            else if (c.Enemy.Bleeds && !c.Vanish && c.Mark == DeathMark.None) Marks.AddDeath(c.Pos, now);
        }
        foreach (ref readonly var s in buffer.Shakes.AsSpan()) _shakes.Add(s);
        // 번개 섬광: 차지드 볼트 < 라이트닝 < 체인 라이트닝. 더 센 섬광은 직전의 약한 섬광을 덮는다.
        foreach (ref readonly var cue in buffer.Cues.AsSpan())
            if (cue.Kind == CueKind.BossArrived || cue is { Kind: CueKind.BossPhase, Subject.Id: "skeleton_king" })
            {
                // 등장 도중 페이즈가 바뀌어도 이전 구도에서 이어 간다.
                _previousPan = _world is { } w ? CameraFocus(w.Hero.Pos, cue.Tick) - w.Hero.Pos : Vector2.Zero;
                if (cue.Kind == CueKind.BossPhase && RoyalPhase is null) RoyalSince = cue.Tick;
                _bossFocus = cue;
                if (cue.Kind == CueKind.BossPhase)
                    PhaseCenter = _world is { } stage ? Vector2.Lerp(stage.Hero.Pos, cue.Pos, .24f) : cue.Pos;
            }
            else if (cue.Kind == CueKind.WeaponFired && cue.Subject is WeaponDef { Element: Element.Lightning } wd)
            {
                if (wd.Id == "charged_bolt" && _world is not null) ChargedBolts.Launch(_world.Hero.Facing);
                var profile = FlashProfile(wd);
                if (stageTick - _flashTick < FlashGapTicks && profile.Strength <= _flashStrength) continue;
                _flashTick = stageTick;
                FlashPos = cue.Pos;
                _flashStrength = profile.Strength;
                FlashRadiusMultiplier = profile.Radius;
            }
            else if (cue.Kind == CueKind.Parry && _world is not null) SparkShield.Parried(cue.Pos - _world.Hero.Pos, cue.Tick);
            else if (cue.Kind == CueKind.SwampStep && _world?.Enemies.Get(cue.Source) is { } wader)
                Splashes.Enqueue(new(cue.Pos, wader.Action.Dir, cue.Tick, wader.Action.Sub == 1 ? 1f : 1.6f));
            else if (cue.Kind is CueKind.KnightSlam or CueKind.KnightSwell or CueKind.KnightSpike)
            {
                bool royal = cue.Subject?.Id == "skeleton_king";
                if (royal && cue is { Kind: CueKind.KnightSpike, Pattern: "gore" })
                    for (var i = 0; i < 7; i++) Marks.AddDeath(cue.Pos + (i == 0 ? Vector2.Zero : MathX.FromAngle(i * 1.05f) * new Vector2(58f, 29f)), now);
                if (cue.Kind != CueKind.KnightSlam && !royal) KnightCues.Enqueue(cue);
                if (cue.Kind == CueKind.KnightSwell)
                {
                    if (!royal) Knocks.Enqueue(new(cue.Pos, Vector2.Zero, 18f, cue.Tick, 12f));      // 손이 솟을 자리가 먼저 갈라진다
                }
                else if (_world?.Enemies.Get(cue.Source) is { } knight)
                {
                    var (size, points) = royal ? ArkenKing.Crater(cue.Pattern) : GateKnight.Crater(knight.Action);
                    float palm = cue.Pattern switch { nameof(KnightMove.Flail) => 27f, nameof(KnightEncore.Slap) => 23f, nameof(KnightMove.Burrow) => 25f, _ => 0f };
                    if (size > 0f) Knocks.Enqueue(new(cue.Pos, points ? knight.Action.Dir : Vector2.Zero, size, cue.Tick, palm, royal && cue.Pattern is "quake" or "bite" ? ArkenBody.CalmBy : 0f));
                }
            }
            else if (cue.Kind == CueKind.ProjectileLanded && RotAcidMotion.Small(cue.Subject?.Id))
                Splats.Enqueue(new(cue.Pos, cue.Tick));
            else if (cue.Kind is CueKind.EggLanded or CueKind.EggHatched or CueKind.EggBurst)
                Splats.Enqueue(new(cue.Pos, cue.Tick, cue.Kind == CueKind.EggBurst ? 1.6f : 0.75f));
        while (Splats.TryPeek(out var splat) && (stageTick - splat.Tick >= 60 || Splats.Count > 48)) Splats.Dequeue();
        while (Crushes.TryPeek(out var crush) && stageTick - crush.Tick >= 90) Crushes.Dequeue();
        while (KnightCues.TryPeek(out var knock) && stageTick - knock.Tick >= 30) KnightCues.Dequeue();
        while (Knocks.TryPeek(out var crater) && stageTick - crater.Tick >= 30) Knocks.Dequeue();
        while (Splashes.TryPeek(out var splash) && (stageTick - splash.Tick >= 90 || Splashes.Count > 8)) Splashes.Dequeue();
        Expire(stageTick);
    }

    /// <summary>새 월드: 남은 이펙트·피해 숫자·시체·흔들림·바닥 자국을 버린다(7.11).</summary>
    public void Attach(World world)
    {
        _world = world;
        Clear();
    }

    /// <summary>피격 대상의 출혈 여부와 발사 순간의 주인공 방향을 읽을 월드.</summary>
    private World? _world;

    /// <summary>그을음 대신 바닥 용암(<see cref="VolumeFireArt"/>)이 남는 폭발 이펙트 id — 입체 불 셰이더가 없으면 null(그을음 그대로).</summary>
    public string? LavaImpactId { get; set; }

    /// <summary>그을음·피 자국(2026-11-29 — 그리기는 <c>BloodPoolRenderer.DrawMarks</c>).</summary>
    public FloorMarks Marks { get; } = new();
    public LightningBoltArt LightningBolts { get; } = new();
    public ChargedBoltArt ChargedBolts { get; } = new();
    public BallLightningArt BallLightning { get; } = new();
    public LightningSentryArt LightningSentry { get; } = new();
    public NovaArt Nova { get; } = new();
    public GuardArt FrostShield { get; } = new(spark: false);
    public GuardArt SparkShield { get; } = new(spark: true);

    /// <summary>같은 세기 이하의 번개 섬광 사이 최소 간격(틱 — 0.45초). 더 센 주문은 즉시 덮는다.</summary>
    public const int FlashGapTicks = 27;
    /// <summary>섬광이 끝나는 시간(초).</summary>
    public const float FlashTime = 0.3f;
    private int _flashTick = int.MinValue / 2;
    private float _flashStrength;
    /// <summary>마지막 번개 섬광 자리(쏜 자리).</summary>
    public Vector2 FlashPos { get; private set; }

    /// <summary>방을 비추는 섬광의 반경 배율. 차지드 볼트는 시전자 주변만 작게 비춘다.</summary>
    public float FlashRadiusMultiplier { get; private set; } = 1f;

    public static (float Strength, float Radius) FlashProfile(WeaponDef weapon) => weapon.Id switch
    {
        "charged_bolt" => (0.18f, 0.35f),
        "lightning_shield" => (0.16f, 0.3f),   // 자주 켜는 방패라 약하게
        "teleport" => (0.32f, 0.5f),   // 이동 직후에도 착지한 곳의 바닥과 적을 구분할 수 있게 한다.
        "lightning" => (0.55f, 0.75f),
        "ball_lightning" or "lightning_sentry" => (0.35f, 0.5f),   // 센 빛은 구체가 따로 낸다
        "chain_lightning" => (0.90f, 1f),
        _ => (Math.Clamp(0.55f + 0.1f * weapon.Circle, 0.6f, 1f), 1f),
    };

    /// <summary>
    /// 지금 번개 섬광 세기(0 = 없음). 두 번 번쩍: 처음 0.05초 1 → 0.04초 0.2 로 꺼졌다 → 0.05초 0.7 → <see cref="FlashTime"/> 까지 사그라듦. 주문별 세기는 <see cref="FlashProfile"/>.
    /// <paramref name="time"/> = 스테이지 초(보간 포함).
    /// </summary>
    public float FlashLevel(float time)
    {
        var age = time - _flashTick * World.Dt;
        if (age < 0f || age >= FlashTime) return 0f;
        var k = age < 0.05f ? 1f : age < 0.09f ? 0.2f : age < 0.14f ? 0.7f : 0.7f * (1f - (age - 0.14f) / (FlashTime - 0.14f));
        return k * _flashStrength;
    }
    /// <summary>타 죽은 시체 밑 그을음 반경(이펙트 반경 — <see cref="FloorMarks.ScorchRadiusMul"/> 를 곱한다).</summary>
    public const float BurntScorchRadius = 34f;

    public void Clear()
    {
        Array.Clear(_effects);
        _effectCount = 0;
        Array.Clear(_corpses);
        _corpseCount = 0;
        _corpseNext = 0;
        Fallen = null;
        _shakes.Clear();
        _bossFocus = null;
        _previousPan = _bossGoal = Vector2.Zero;
        _bossWatch = 0f;
        _gaze = default;
        BrideEchoes.Clear();
        Splashes.Clear();
        Splats.Clear();
        Crushes.Clear();
        KnightCues.Clear();
        Knocks.Clear();
        Scrapes.Clear();
        _flashTick = int.MinValue / 2;
        _flashStrength = 0f;
        FlashRadiusMultiplier = 1f;
        Numbers.Clear();
        Impacts.Clear();
        Bones.Clear();
        Marks.Clear();
        Surface.Clear();
        Reactions.Clear();
        LightningBolts.Clear();
        ChargedBolts.Clear();
        BallLightning.Clear();
        LightningSentry.Clear();
        Nova.Clear();
        FrostShield.Clear();
        SparkShield.Clear();
        Particles.Clear();
    }

    /// <summary>주문 입자(꼬리·불티 — 2026-11-17, 그리기 전용).</summary>
    public Particles Particles { get; } = new();

    /// <summary>지금 흔들림 세기(px, 남은 것 중 가장 센 것).</summary>
    public float ShakePx(int stageTick) => ShakeMath.Strength(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_shakes), stageTick);

    internal Vector2 CameraFocus(Vector2 hero, float tick)
    {
        if (_bossFocus is not { } cue || _world is null) return hero;
        // 전환 중 순간이동을 따라 화면이 튀지 않도록 신호가 난 위치를 쓴다.
        return CameraMath.BossFocus(hero, cue.Pos, _world.ViewSize, (tick - cue.Tick) * World.Dt,
            cue.Kind == CueKind.BossPhase, _previousPan);
    }

    /// <summary>
    /// 보스전의 화면. 보스의 몸이 화면 끝이나 HUD 뒤로 넘어가면 그만큼 시선을 옮긴다. 생성 띠와 시야 판정이 쓰는 <c>World.ViewRect</c> 는 그대로다.
    /// 등장·전환 연출(<see cref="CameraFocus"/>)이 옮긴 화면에서 이어 재므로, 연출이 끝나며 돌아올 때 시선이 두 번 움직이지 않는다.
    /// </summary>
    internal RectF CameraView(World world, Vector2 hero, float tick)
    {
        var view = CameraMath.ViewRect(CameraFocus(hero, tick), world.MapSize, world.ViewSize);
        if (FightingBoss(world) is not { } boss) _bossGoal = Vector2.Zero;
        // 땅속이나 어둠에 숨은 동안에는 그 자리를 알려 주지 않는다. 마지막으로 보던 쪽에 머문다.
        else if ((boss.HiddenUntilTick <= 0 || world.Tick >= boss.WakeTick) && boss.Visual.AlphaMul > .25f)
        {
            // 왕관과 촉수, 치켜든 무기는 몸 높이보다 위로 솟는다
            float half = boss.Radius * 1.6f + 10f, tall = boss.BodyTop * 1.25f;
            var body = new RectF(boss.Pos.X - half, boss.Pos.Y - tall, boss.Pos.X + half, boss.Pos.Y + 8f);
            // 등장 연출이 끝나고 첫 공격이 나올 때까지, 그리고 공격이 끝난 뒤 잠깐은 시선을 거두지 않는다. 공격마다 화면이 들락거리지 않는다.
            if (boss.Action.Active) _bossWatch = tick + 1.2f / World.Dt;
            else if (_bossFocus is { Kind: CueKind.BossArrived } arrival && tick - arrival.Tick < 4f / World.Dt) _bossWatch = MathF.Max(_bossWatch, tick);
            _bossGoal = GateKnight.Unhelming(boss) is >= 0f and < GateKnightArt.Revealed ? CameraMath.BossTurn(view, body) : CameraMath.BossSight(view, body, tick <= _bossWatch);
        }
        var sight = _gaze.Step(_bossGoal, tick * World.Dt);
        return sight == Vector2.Zero ? view : CameraMath.ViewRect(view.Center + sight, world.MapSize, world.ViewSize);
    }

    private static Enemy? FightingBoss(World world)
    {
        Enemy? best = null;
        foreach (var bar in world.BossBars)
            if (world.Enemies.Get(bar.Id) is { IsAlive: true } e && (best is null || e.Def.Rank > best.Def.Rank)) best = e;
        return best;
    }

    private void AddEffect(in FxEvent e)
    {
        var def = e.Def;
        var life = EffectPlayback.IntroLength(def) + EffectPlayback.CycleLength(def);
        if (def.Procedural is not null) life = Math.Max(life, 0.5f);
        if (def.Light?.Duration is { } d) life = Math.Max(life, d);
        var item = new ActiveFx(e, EffectPlayback.Scale(def, e.Radius, e.Scale), life);
        Particles.Burst(e, e.Radius > 0f ? e.Radius : 24f * item.Scale);   // 빛 있는 이펙트가 생길 때 불티(2026-11-17)
        if (_effectCount < EffectCapacity) { _effects[_effectCount++] = item; return; }
        var oldest = 0;
        for (var i = 1; i < _effectCount; i++)
            if (_effects[i].Event.Tick < _effects[oldest].Event.Tick) oldest = i;
        _effects[oldest] = item;
    }

    private void AddCorpse(in CorpseSpawned c)
    {
        _corpses[_corpseNext] = c;
        _corpseNext = (_corpseNext + 1) % CorpseCapacity;
        if (_corpseCount < CorpseCapacity) _corpseCount++;
    }

    private void Expire(int stageTick)
    {
        var w = 0;
        for (var i = 0; i < _effectCount; i++)
        {
            var age = (stageTick - _effects[i].Event.Tick) * World.Dt;
            if (age < 0f || age > _effects[i].Life) continue;
            _effects[w++] = _effects[i];
        }
        for (var i = w; i < _effectCount; i++) _effects[i] = default;
        _effectCount = w;
        _shakes.RemoveAll(s => stageTick - s.Tick >= s.Duration * World.TicksPerSecond || stageTick < s.Tick);
        Numbers.Expire(stageTick);
    }
}
