using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

namespace DiabloDefenceRemastered.Core.Audio;

/// <summary>
/// 신호·표시 이벤트 → 소리 요청 (설계서 7.9 표, 6.15 연결 표 — 순수 로직, 소유 WP8). 게임 <c>AudioSystem</c> 이 프레임 끝에 부르고,
/// 같은 규칙을 시험이 그래픽 없이 확인한다. 시뮬레이션은 이 형을 모른다(<c>Sim/</c> 은 <c>Core.Audio</c> 를 참조하지 않음).
/// <para>
/// 연결 키: 무기 <c>weapons.&lt;id&gt;.fire</c>, 적 <c>enemies.&lt;id&gt;</c> → 없으면 <c>sprite_sets.&lt;그림 묶음&gt;</c>, 적 투사체 <c>projectiles.&lt;id&gt;.fire</c>,
/// 주인공 <c>hero.&lt;World.HeroClass.Id&gt;</c>, 획득물 <c>pickups.&lt;id&gt;</c>, 문 보상 <c>rewards.&lt;id&gt;.collect</c>, 보스 대사 <c>enemies.&lt;id&gt;.voice</c>,
/// 문 열림 <c>ui.door_open</c>, 방 정리 <c>ui.room_clear</c>, 물약 마심 <c>ui.potion_drink</c>(v0.9.1 <see cref="CueKind.PotionDrink"/> — v0.8 의 <c>belt_potion</c> 을 바꿈),
/// v0.9 의 새 신호(wp4 — WP8 단계 2): 못 마심 <c>ui.potion_denied</c>, 회복 문 <c>ui.heal_on_enter</c>, 상인 인사 <c>rewards.&lt;그 상인 보상&gt;.open</c>, 사기 <c>ui.shop_buy</c> + 장비면 끼우기 <c>ui.equip_&lt;칸&gt;</c>,
/// 못 삼 <c>ui.shop_denied</c>, 상자 → 책 <c>ui.chest_drop</c>(그 책의 <c>PickupDropped</c> 는 내지 않음 — 둘이 겹치지 않게),
/// 이펙트 <c>effects.&lt;id&gt;</c>, 시체 → 그 적의 <c>death</c>. 연결이 없는 신호는 소리 없음(화살 맞음처럼 — 기획 12.7).
/// </para>
/// <para>
/// 보스·중간 보스(정의 <c>rank</c>)가 낸 몬스터 소리는 분류를 <c>boss</c> 로 올린다(화면 밖이어도 냄). 몬스터 맞음·죽음의 따로 센 제한은 일반 적에만 —
/// 보스 죽음이 몬스터 죽음 4자리에 밀려 사라지지 않게 한다(보스 맞음은 같은 소리 간격만).
/// </para>
/// </summary>
public sealed class SoundRouter(GameDefs defs)
{
    /// <summary>보스·중간 보스가 낸 몬스터 소리의 분류.</summary>
    public const string BossCategory = "boss";
    /// <summary>문지기 석상이 깨어나는 틱에 닫히는 길목 소리의 세기.</summary>
    public const float KnightShut = .74f;
    /// <summary>문이 된 기사의 손바닥 덧치기에 맞은 틱의 신음 세기. 짧은 손바닥이 신음에 묻히지 않게 물러선다.</summary>
    public const float SlapHurt = .8f;

    /// <summary>보스 대사 분류 — 고르면 음악을 줄인다(<c>voice_duck</c>).</summary>
    public const string BossVoiceCategory = "boss_voice";

    public const string MordenMusic = "morden_battle";
    public const string IsellaMusic = "isella_battle";
    public const string ArkenArrivalMusic = "arken_arrival";
    public const string ArkenPhaseMusic = "arken_phase";
    public const string GateKnightMusic = "gate_knight_battle";
    public const string GateKnightUnhelmMusic = "gate_knight_unhelm";

    /// <summary><see cref="TryUi"/> 의 보상 소리 키 머리(<c>rewards.&lt;보상 ID&gt;.open</c> / <c>.collect</c>).</summary>
    public const string RewardKeyPrefix = "rewards.";

    private SoundBindingsDef Bindings => defs.SoundBindings;
    private readonly HashSet<(int Tick, EntityId Id)> _fallen = [];
    private int _slapTick = -1;

    public GameDefs Defs => defs;

    /// <summary>
    /// 버퍼 하나의 소리를 요청으로 바꿔 <paramref name="mixer"/> 에 넣는다. 순서: 신호 → 이펙트 → 시체(같은 분류·같은 틱 안의 들어온 순서).
    /// <paramref name="world"/> = 이 버퍼를 만든 월드(직업·투사체 쏜 적의 등급을 본다). 버퍼는 비우지 않는다(부르는 쪽이 Clear).
    /// </summary>
    public void Route(PresentationBuffer buffer, World world, SoundMixer mixer, bool skipBossVoices = false)
    {
        // 막타에는 쓰러지는 소리만 낸다. 피격음까지 겹치면 난전에서 자갈을 쏟는 소리가 된다. 한 프레임에 여러 틱이 모이므로 틱과 개체를 함께 본다.
        _fallen.Clear();
        foreach (ref readonly var corpse in buffer.Corpses.AsSpan())
            if (!corpse.Vanish && !corpse.Id.IsNone && TryCorpse(corpse, out _))
                _fallen.Add((corpse.Tick, corpse.Id));

        foreach (ref readonly var cue in buffer.Cues.AsSpan())
        {
            if (cue.Kind == CueKind.EnemyHit && _fallen.Contains((cue.Tick, cue.Source))) continue;
            if (skipBossVoices && cue.Kind is CueKind.BossArrived or CueKind.BossPhase) continue;
            if (cue.Kind == CueKind.BurningFuse && world.Enemies.Get(cue.Source) is not { Igniting: true, Dead: false }) continue;
            if (TryCue(cue, world, out var r)) mixer.Request(r);
            if (TryEquip(cue, out var equip)) mixer.Request(equip);   // 상인에게 산 장비: 금화 소리에 더해 끼우는 소리(기획 12.8)
        }
        foreach (ref readonly var fx in buffer.Effects.AsSpan())
            if (TryEffect(fx, out var r)) mixer.Request(r);
        foreach (ref readonly var corpse in buffer.Corpses.AsSpan())
            if (!corpse.Vanish && TryCorpse(corpse, out var r)) mixer.Request(r);   // 무너짐(연기처럼 사라짐)은 죽음 소리 없음 — 한꺼번에 수십 마리
    }

    /// <summary>신호 하나 → 요청. 연결이 없거나 대상 형이 맞지 않으면 거짓.</summary>
    public bool TryCue(in CueEvent cue, World? world, out SoundRequest request)
    {
        request = default;
        var b = Bindings;
        SoundDef? sound = null;
        string? category = null;
        var limit = SoundLimit.None;
        Vector2? pos = cue.Pos;
        var level = 1f;

        switch (cue.Kind)
        {
            case CueKind.KnifeDraw: sound = Ui(UiKeys.KnifeDraw); break;
            case CueKind.WallCrash: sound = Ui(UiKeys.WallCrash); break;
            case CueKind.RallyCry: sound = Ui(UiKeys.RallyCry); break;
            case CueKind.BellyRupture: sound = Ui(UiKeys.BellyRupture); break;
            case CueKind.TendrilSever: sound = Ui(UiKeys.TendrilSever); break;
            case CueKind.TendrilHit: sound = Ui(UiKeys.TendrilHit); break;
            case CueKind.BurningFuse: sound = Ui(UiKeys.BurningFuse); break;
            case CueKind.GuardBlock: sound = Ui(UiKeys.GuardBlock); break;
            case CueKind.ZombieGrab: sound = Ui(cue.Pattern == "tendril" ? UiKeys.ArkenStir : UiKeys.ZombieGrab); break;
            case CueKind.GraveFlight: sound = Ui(UiKeys.GraveFlight); break;
            case CueKind.GraveDirt: sound = Ui(cue.Pattern == "dig" ? UiKeys.GraveDelve : UiKeys.GraveDirt); break;
            case CueKind.GraveHook: sound = Ui(UiKeys.GraveHook); break;
            case CueKind.GraveCatch: sound = Ui(cue.Pattern switch { "shield" => UiKeys.GuardBlock, "loose" => UiKeys.GraveLoose, _ => UiKeys.GraveCatch }); break;
            case CueKind.GraveBand: sound = Ui(UiKeys.GraveBand); break;
            case CueKind.GraveLamp: sound = Ui(UiKeys.GraveLamp); break;
            case CueKind.Captain:
                sound = Ui(cue.Pattern switch
                {
                    "cut" => UiKeys.CaptainCut,
                    "last_cut" => UiKeys.CaptainLast,
                    "sweep" => UiKeys.CaptainSweep,
                    "rubble" => UiKeys.CaptainRubble,
                    "lunge" => UiKeys.CaptainLunge,
                    "ram" => UiKeys.CaptainRam,
                    "leap" => UiKeys.CaptainLeap,
                    "heave" => UiKeys.CaptainHeave,
                    "land" => UiKeys.CaptainLand,
                    "drop" => UiKeys.CaptainDrop,
                    "gather" => UiKeys.CaptainGather,
                    "hurl" => UiKeys.CaptainHurl,
                    "slam" => UiKeys.CaptainSlam,
                    "axe" => UiKeys.CaptainAxe,
                    "chop" => UiKeys.CaptainChop,
                    "haul" => UiKeys.CaptainHaul,
                    "flail" => UiKeys.CaptainFlail,
                    "flail_wall" => UiKeys.CaptainCrush,
                    "bell" => UiKeys.CaptainBell,
                    "stab" => UiKeys.CaptainStab,
                    "reap" => UiKeys.CaptainReap,
                    "jaw" => UiKeys.CaptainJaw,
                    "nail_out" => UiKeys.CaptainNail,
                    "answer" => UiKeys.CaptainAnswer,
                    "hop" => UiKeys.CaptainHop,
                    "taut" => UiKeys.CaptainTaut,
                    "slip" => UiKeys.CaptainSlip,
                    _ => UiKeys.CaptainSnap,
                });
                break;
            case CueKind.LancePass: sound = Ui(UiKeys.LancePass); break;
            case CueKind.DevourHeal: sound = Ui(UiKeys.DevourHeal); break;
            case CueKind.DeathDefiance: sound = Ui(UiKeys.DeathDefiance); break;
            case CueKind.ArkenEye: sound = Ui(UiKeys.ArkenEye); break;
            case CueKind.LarvaSpawn: sound = Ui(UiKeys.LarvaSpawn); break;
            case CueKind.EggLanded: sound = Ui(UiKeys.EggLand); break;
            case CueKind.EggHatched: sound = Ui(UiKeys.EggHatch); break;
            case CueKind.EggHit: sound = Ui(UiKeys.EggHit); break;
            case CueKind.EggBurst: sound = Ui(UiKeys.EggBurst); break;
            case CueKind.ShieldHold: sound = Ui(UiKeys.ShieldHold); break;
            case CueKind.ShieldShatter: sound = Ui(UiKeys.ShieldShatter); break;
            case CueKind.EnemyFrozen:
                // 같은 틱에 죽은 적은 파괴음만 낸다.
                if (world is not null && world.Enemies.Get(cue.Source) is not { IsAlive: true }) return false;
                sound = Ui(UiKeys.EnemyFrozen);
                break;
            case CueKind.Parry: sound = Ui(UiKeys.Parry); break;
            case CueKind.StrikeReady: sound = Ui(UiKeys.StrikeReady); break;
            case CueKind.StrikeCarry: sound = Ui(UiKeys.StrikeCarry); break;
            case CueKind.StrikeStep: sound = Ui(cue.Pattern == "heavy" ? UiKeys.StrikeStomp : UiKeys.StrikeStep); break;
            case CueKind.StrikeSwing:
                sound = Ui(cue.Pattern switch
                {
                    "return" => UiKeys.StrikeReturn,
                    "heavy" => UiKeys.StrikeHeavy,
                    _ => UiKeys.StrikeSwing,
                });
                break;
            case CueKind.StrikeWave: sound = Ui(cue.Pattern == "heavy" ? UiKeys.StrikeGale : UiKeys.StrikeWave); break;
            case CueKind.StrikeHit: sound = Ui(UiKeys.StrikeHit); break;
            case CueKind.StrikeBurst: sound = Ui(cue.Pattern == "chilled" ? UiKeys.StrikeChilled : UiKeys.StrikeBurst); break;
            case CueKind.StrikeMelt: sound = Ui(cue.Pattern == "hasty" ? UiKeys.StrikeSnap : UiKeys.StrikeMelt); break;
            case CueKind.LavaIgnition: sound = Ui(UiKeys.LavaIgnition); break;
            case CueKind.MorgDoor: sound = Ui(UiKeys.MorgDoor); break;
            case CueKind.SwampRise: sound = Ui(UiKeys.SwampRise); break;
            case CueKind.SwampStep: sound = Ui(UiKeys.SwampStep); break;
            case CueKind.RallyArmor: sound = Ui(UiKeys.RallyArmor); break;
            case CueKind.MordenCharge: sound = Ui(UiKeys.MordenCharge); break;
            case CueKind.ArkenLaunch: sound = Ui(UiKeys.ArkenLaunch); break;
            case CueKind.MordenDive: sound = Ui(UiKeys.MordenDive); break;
            case CueKind.MordenRise: sound = Ui(UiKeys.MordenRise); break;
            case CueKind.MordenBreach: sound = Ui(UiKeys.MordenBreach); break;
            case CueKind.MordenPour: sound = Ui(UiKeys.MordenPour); break;
            case CueKind.IsellaDraw: sound = Ui(UiKeys.IsellaDraw); break;
            case CueKind.IsellaRedraw: sound = Ui(UiKeys.IsellaRedraw); break;
            case CueKind.IsellaIncoming: sound = Ui(UiKeys.IsellaIncoming); break;
            case CueKind.IsellaVanish: sound = Ui(UiKeys.IsellaVanish); break;
            case CueKind.IsellaFall: sound = Ui(UiKeys.IsellaFall); break;
            case CueKind.IsellaCut: sound = Ui(UiKeys.IsellaCut); break;
            case CueKind.IsellaLand: sound = Ui(UiKeys.IsellaLand); break;
            case CueKind.IsellaBurst: sound = Ui(UiKeys.IsellaBurst); break;
            case CueKind.IsellaPhase: sound = Ui(UiKeys.IsellaPhase); break;
            case CueKind.IsellaLock: sound = Ui(UiKeys.IsellaLock); break;
            case CueKind.GhoulPounce: sound = Ui(UiKeys.GhoulPounce); break;
            case CueKind.GuardBreak: sound = Ui(UiKeys.GuardBreak); break;
            case CueKind.TendrilSweep: sound = Ui(UiKeys.TendrilSweep); break;
            case CueKind.TendrilSnap: sound = Ui(UiKeys.TendrilSnap); break;
            case CueKind.StaffArc: sound = Ui(UiKeys.StaffArc); break;
            case CueKind.VeilVanish: sound = Ui(UiKeys.VeilVanish); break;
            case CueKind.VeilReturn: sound = Ui(UiKeys.VeilReturn); break;
            case CueKind.JudgmentDraw: sound = Ui(UiKeys.JudgmentDraw); break;
            case CueKind.RoadShut:
                sound = Ui(UiKeys.RoadShut);
                // 마지막 길목이 닫히는 틱에 문지기 석상도 깨어난다. 두 소리가 겹쳐 조용하던 길이 갑자기 커지지 않게 문 소리만 물러선다.
                if (world?.Road?.Legs is [.., { Out: null } gate] && gate.ShutTick == cue.Tick) level = KnightShut;
                break;
            case CueKind.RoadOpened: sound = Ui(UiKeys.RoadOpened); break;
            case CueKind.PilgrimWake: sound = Ui(UiKeys.PilgrimWake); break;
            case CueKind.PilgrimEffort: sound = Ui(UiKeys.PilgrimEffort); break;
            case CueKind.KnightStir: sound = Ui(UiKeys.KnightStir); break;
            case CueKind.KnightDraw: sound = Ui(UiKeys.KnightDraw); break;
            case CueKind.KnightSwing: sound = Ui(UiKeys.KnightSwing); break;
            case CueKind.KnightThrust: sound = Ui(UiKeys.KnightThrust); break;
            case CueKind.KnightCleave: sound = Ui(UiKeys.KnightCleave); break;
            case CueKind.KnightDrag: sound = Ui(UiKeys.KnightDrag); break;
            case CueKind.KnightLash: sound = Ui(cue.Pattern is nameof(KnightEncore.Slap) or nameof(KnightEncore.Rake) or nameof(KnightMove.Sweep) ? UiKeys.KnightLashLight : UiKeys.KnightLash); break;
            case CueKind.KnightReady: sound = Ui(UiKeys.KnightReady); break;
            case CueKind.KnightRake: sound = Ui(UiKeys.KnightRake); break;
            case CueKind.KnightHelmet: sound = Ui(UiKeys.KnightHelm); break;
            case CueKind.KnightEmerge: sound = Ui(UiKeys.KnightEmerge); break;
            case CueKind.KnightSlam:
                if (cue.Pattern == nameof(KnightEncore.Slap)) _slapTick = cue.Tick;
                // 아르켄이 노크한 땅이 터지는 소리는 그 자리의 효과가 낸다.
                sound = cue.Pattern is "burst" or "burst_wide" ? null : Ui(cue.Pattern switch
                {
                    nameof(KnightMove.Wake) or "knock" => UiKeys.KnightPlant,
                    "thud" => UiKeys.ArkenStaff,
                    "paw" => UiKeys.ArkenPaw,
                    "bite" => UiKeys.ArkenBite,
                    nameof(KnightMove.Stomp) or "aftershock" => UiKeys.KnightStomp,
                    nameof(KnightMove.Flail) => UiKeys.KnightPalm,
                    nameof(KnightMove.Burrow) => UiKeys.KnightDig,
                    nameof(KnightEncore.Slap) => UiKeys.KnightSlap,
                    "answer" => UiKeys.ArkenSlap,
                    "pounce" => UiKeys.ArkenPounce,
                    "door" => UiKeys.RoadShut,
                    _ => UiKeys.KnightSlam,
                });
                break;
            case CueKind.KnightBurst: sound = Ui(UiKeys.KnightBurst); break;
            // 아르켄의 땅속 촉수는 같은 신호를 쓰되 소리는 제 것을 낸다
            case CueKind.KnightSwell: sound = Ui(cue.Pattern switch { "jab" or "gate" or "knock" or "gore" => UiKeys.ArkenStir, "escort" => UiKeys.VeilReturn, "inhale" => UiKeys.ArkenInhale, "shine" => UiKeys.ArkenBeam, "shine_back" => UiKeys.ArkenBeamBack, GateKnight.Following => UiKeys.KnightSwellNext, _ => UiKeys.KnightSwell }); break;
            case CueKind.KnightSpike: sound = Ui(cue.Pattern switch { "jab" => UiKeys.ArkenSprout, "vein" or "gore" or "door" => UiKeys.ArkenRend, _ => UiKeys.KnightSpike }); break;
            case CueKind.WeaponFired:
                if (cue.Subject is WeaponDef w && b.Weapons.TryGetValue(w.Id, out var wf)) sound = Resolve(wf.Fire);
                break;
            case CueKind.EnemyAttack:
            case CueKind.EnemySpecial:
            case CueKind.EnemyHit:
            case CueKind.EnemyToppled:
                if (cue.Subject is EnemyDef e)
                {
                    var role = cue.Kind switch
                    {
                        CueKind.EnemyAttack => UnitRole.Attack,
                        CueKind.EnemySpecial => UnitRole.Special,
                        CueKind.EnemyToppled => UnitRole.Death,
                        _ => UnitRole.Hit,
                    };
                    // 모르덴의 준비 동작은 같은 클립을 공유한다. 잠수 전조는 발밑의 늪에서 이미 소리가 난다.
                    sound = (e.Id, cue.Kind, cue.Pattern) switch
                    {
                        ("rotfeast", CueKind.EnemyAttack, "sweep") => Ui(UiKeys.MordenSweep),
                        ("rotfeast", CueKind.EnemyAttack, "pounce" or "belly_flop") => Ui(UiKeys.MordenJump),
                        ("rotfeast", CueKind.EnemyAttack, "belly_rush") => Ui(UiKeys.MordenBrace),
                        ("rotfeast", CueKind.EnemyAttack, "spit") => Ui(UiKeys.MordenSpit),
                        ("rotfeast", CueKind.EnemyAttack, "belly_spray") => Ui(UiKeys.MordenGather),
                        ("rotfeast", CueKind.EnemySpecial, "rupture") => Ui(UiKeys.MordenRoar),
                        ("rotfeast", CueKind.EnemySpecial, "submerge") => null,
                        // 아르켄의 돌진은 다른 공격과 같은 소리로 시작해 귀로 구별할 수 없었다. 숨을 들이켜듯 차오르는 소리로 따로 알린다.
                        ("skeleton_king", CueKind.EnemyAttack, "charge" or "cross_charge" or "lunge") => Ui(UiKeys.ArkenCharge),
                        _ => EnemySound(e, role),
                    };
                    if (e.Rank != DefRank.Normal) category = BossCategory;
                    else if (role == UnitRole.Hit) limit = SoundLimit.MonsterHit;
                }
                break;
            case CueKind.ProjectileLanded:
                if (cue.Subject is EffectDef impact && b.Effects.TryGetValue(impact.Id, out var landing))
                    sound = Resolve(landing);
                break;
            case CueKind.ProjectileReleased:
            case CueKind.ProjectileBounced:
                if (cue.Subject is ProjectileDef shot && b.Projectiles.TryGetValue(shot.Id, out var sounds))
                    sound = Resolve(cue.Kind == CueKind.ProjectileReleased ? sounds.Fire : sounds.Bounce);
                break;
            case CueKind.EnemyShot:
                if (cue.Subject is ProjectileDef p && b.Projectiles.TryGetValue(p.Id, out var pf))
                {
                    sound = p.Id == "pj_ash_arrow" && cue.Pattern is "fire_fan" or "frenzy"
                        ? Ui(UiKeys.IsellaFan) ?? Resolve(pf.Fire) : Resolve(pf.Fire);
                    if (world is not null && world.Enemies.Get(cue.Source) is { } shooter && shooter.Def is { Rank: not DefRank.Normal }) category = BossCategory;
                }
                break;
            case CueKind.HeroHurt:
            case CueKind.HeroDied:
                if (cue.Kind == CueKind.HeroHurt && cue.Tick == _slapTick) level = SlapHurt;
                if (world?.HeroClass is { } hc && b.Hero.TryGetValue(hc.Id, out var hs))
                    sound = Resolve(cue.Kind == CueKind.HeroHurt ? hs.Hurt : hs.Death);
                break;
            case CueKind.PickupCollected:
            case CueKind.PickupDropped:
            case CueKind.PotionFalling:
            case CueKind.PickupLanded:
                // 보물 상자를 열면 책(보상 Drop 획득물)의 PickupDropped 와 ChestDrop 이 같은 틱에 둘 다 난다(WP3 단계 2) — 책 떨어짐은 ChestDrop(ui.chest_drop) 하나로 낸다
                if (cue.Kind == CueKind.PickupDropped && cue.Subject is PickupDef dropped && IsRewardDrop(dropped)) break;
                if (cue.Subject is PickupDef pk && b.Pickups.TryGetValue(pk.Id, out var ps))
                    sound = Resolve(cue.Kind switch
                    {
                        CueKind.PickupDropped => ps.Drop,
                        CueKind.PotionFalling => ps.Fall,
                        CueKind.PickupLanded => ps.Land,
                        _ => ps.Collect,
                    });
                break;
            case CueKind.BossArrived:
            case CueKind.BossPhase:
                if (cue.Subject is EnemyDef boss && b.Enemies.TryGetValue(boss.Id, out var bs))
                {
                    // 낮은 체력으로 바로 시작하면 입장 직후 첫 음절에서 전환 대사로 잘린다.
                    if (cue.Kind == CueKind.BossArrived && bs.PhaseVoice is not null &&
                        StartsInPhaseTwo(boss, world?.Options.BossHp))
                        break;
                    sound = Resolve(cue.Kind == CueKind.BossPhase ? bs.PhaseVoice ?? bs.Voice : bs.Voice);
                    if (sound?.Subtitles is not null || sound?.Captions.Count > 0) pos = null; // 화면 밖 입구에서도 대사를 중앙에서 들려준다.
                }
                break;
            case CueKind.RewardCollected:
                if (cue.Subject is RewardDef rw && b.Rewards.TryGetValue(rw.Id, out var rs)) sound = Resolve(rs.Collect);
                break;
            case CueKind.RoomCleared:
                sound = Ui(UiKeys.RoomClear);
                pos = null;
                break;
            case CueKind.DoorsOpened:
                sound = Ui(UiKeys.DoorOpen);
                pos = null;
                break;
            case CueKind.PotionDrink:
                sound = Ui(UiKeys.PotionDrink);
                pos = null;
                break;
            // v0.9 새 신호(wp4 — WP8 단계 2): 못 함·회복 문·상인·상자 → 책. 대상 형은 WP3 약속(ShopOpen·ShopDenied = MerchantDef, ShopBuy = ItemBaseDef 또는 페핀 MerchantDef, ChestDrop = RewardDef)
            case CueKind.PotionDenied:
                sound = Ui(UiKeys.PotionDenied);
                pos = null;
                break;
            case CueKind.HealOnEnter:
                sound = Ui(UiKeys.HealOnEnter);
                pos = null;
                break;
            case CueKind.ShopOpen:
                // 인사 대사 = 그 상인을 가리키는 문 보상의 rewards.<보상 ID>.open(상인 창이 보상 창이다 — 기획 11.4 표의 "창 열림")
                if (cue.Subject is MerchantDef m && MerchantReward(m) is { } mr && b.Rewards.TryGetValue(mr.Id, out var ms)) sound = Resolve(ms.Open);
                pos = null;
                break;
            case CueKind.ShopBuy:
                if (cue.Subject is ItemBaseDef or MerchantDef)
                    sound = cue.Pattern == "double_affix" ? Ui(UiKeys.FineEquip) ?? Ui(UiKeys.ShopBuy) : Ui(UiKeys.ShopBuy);
                pos = null;
                break;
            case CueKind.ShopDenied:
                if (cue.Subject is MerchantDef) sound = Ui(UiKeys.ShopDenied);
                pos = null;
                break;
            case CueKind.ChestDrop:
                if (cue.Subject is RewardDef) sound = Ui(UiKeys.ChestDrop);
                break;
            // 벽에 막히거나 회피가 진행 중이면 탈진음을 내지 않는다.
            case CueKind.BlinkDenied when world?.Defs.Rules.Hero?.Blink is { } rules &&
                world.Hero.DashTime <= 0 && world.Hero.Stamina + Sim.Heroes.HeroBlink.Eps < Sim.Heroes.HeroBlink.Cost(world.Hero, rules):
                sound = Ui(UiKeys.DashTired);
                pos = null;
                break;
            case CueKind.DashLanded: sound = Ui(UiKeys.DashLand); break;
            case CueKind.LampRestored: sound = Ui(UiKeys.LampHeal); break;
            case CueKind.LampExpired: sound = Ui(UiKeys.LampOut); break;
            case CueKind.Blink:
                sound = Ui(UiKeys.Blink);
                pos = null;
                break;
        }

        if (sound is null) return false;
        var source = cue.Kind switch
        {
            CueKind.StrikeReady or CueKind.StrikeCarry or CueKind.StrikeSwing or CueKind.StrikeMelt => EntityId.Hero,
            CueKind.WeaponFired or CueKind.ShieldHold or CueKind.ShieldShatter or CueKind.Parry or CueKind.HeroHurt or CueKind.HeroDied or CueKind.DeathDefiance => EntityId.Hero,
            CueKind.ProjectileLanded => default,   // 쏜 쪽이 아니라 떨어진 자리에서 난다
            CueKind.KnightSlam or CueKind.KnightSwell or CueKind.KnightSpike or CueKind.KnightHelmet => default,   // 지면의 소리는 기사를 따라가지 않는다
            _ => cue.Source.IsHero ? default : cue.Source,
        };
        request = new SoundRequest(sound, cue.Tick, pos, category, limit,
            Fuse: cue.Kind == CueKind.BurningFuse ? cue.Source : default, Source: source) { Level = level };
        return true;
    }

    /// <summary>
    /// 장비 끼우기(v0.9 — 기획 11.6·12.8): <c>ShopBuy</c> 의 대상이 <c>ItemBaseDef</c> 면 칸 종류의 <c>ui.equip_&lt;칸&gt;</c>(<see cref="UiKeys.Equip"/>), 그 키가 없으면 <c>ui.equip</c>.
    /// 페핀 카드(<c>MerchantDef</c>)는 끼우는 것이 없어 거짓.
    /// </summary>
    public bool TryEquip(in CueEvent cue, out SoundRequest request)
    {
        request = default;
        if (cue.Kind != CueKind.ShopBuy || cue.Subject is not ItemBaseDef item) return false;
        var sound = Ui(UiKeys.Equip(item.Kind, item.Weight)) ?? Ui(UiKeys.EquipOther);
        if (sound is null) return false;
        request = new SoundRequest(sound, cue.Tick, null);
        return true;
    }

    private HashSet<string>? _rewardDrops;

    /// <summary>보상의 <c>drop</c>(보물 상자 → 책)이 가리키는 획득물인가(정의 표에서 한 번 모음).</summary>
    private bool IsRewardDrop(PickupDef pickup)
    {
        _rewardDrops ??= [.. defs.Rewards.All.Where(r => r.Drop is not null).Select(r => r.Drop!.Id)];
        return _rewardDrops.Contains(pickup.Id);
    }

    /// <summary>그 상인을 가리키는 문 보상(표 순서의 첫 것). 없으면 null.</summary>
    private RewardDef? MerchantReward(MerchantDef merchant)
    {
        foreach (var r in defs.Rewards.All)
            if (r.Merchant is { } rm && string.Equals(rm.Id, merchant.Id, StringComparison.Ordinal)) return r;
        return null;
    }

    /// <summary>투사체별 적중음을 우선하고 없으면 공통 이펙트 소리를 쓴다.</summary>
    public bool TryEffect(in FxEvent fx, out SoundRequest request)
    {
        request = default;
        if (fx.Def is null) return false;
        var sound = fx.ProjectileId is { } id && Bindings.Projectiles.TryGetValue(id, out var projectile)
            ? Resolve(projectile.Impact) : null;
        if (sound is null && Bindings.Effects.TryGetValue(fx.Def.Id, out var r)) sound = Resolve(r);
        if (sound is null) return false;
        request = new SoundRequest(sound, fx.Tick, fx.Pos);
        return true;
    }

    /// <summary>시체 → 그 적의 <c>death</c>(일반 적은 몬스터 죽음 제한 — 같은 종 = 같은 음원. 해골류는 이름이 달라도 뼈 무너지는 소리가 하나다).</summary>
    public bool TryCorpse(in CorpseSpawned corpse, out SoundRequest request)
    {
        request = default;
        // 얼어 죽거나 블리자드로 죽을 때는 몬스터 사망음 대신 얼음 파괴음을 낸다.
        if (corpse.Mark == DeathMark.Shatter && corpse.Enemy is { } frozen && Bindings.Ui.TryGetValue(UiKeys.EnemyShatter, out var shatter))
        {
            request = new SoundRequest(shatter.Def, corpse.Tick, corpse.Pos, null, SoundLimit.MonsterDeath, frozen.Id);
            return true;
        }
        if (corpse.Egg) return false;   // 터진 알은 EggBurst 가 소리를 낸다
        if (corpse.Enemy is not { } e || EnemySound(e, UnitRole.Death) is not { } sound) return false;
        request = e.Rank != DefRank.Normal
            ? new SoundRequest(sound, corpse.Tick, corpse.Pos, BossCategory)
            : new SoundRequest(sound, corpse.Tick, corpse.Pos, null, SoundLimit.MonsterDeath, sound.Files.Count > 0 ? Path.GetFileName(sound.Files[0]) : e.Id);
        return true;
    }

    /// <summary>
    /// 씬이 부르는 UI 소리(<c>IAudioServices.PlayUi</c>): <c>ui.&lt;키&gt;</c>. 문 보상 창 소리는 연결 표 경로 그대로
    /// <c>rewards.&lt;보상 ID&gt;.open</c>(또는 <c>.collect</c>) — 계약 <c>PlayUi(string)</c> 하나로 받는다(WP8 구현 기록).
    /// </summary>
    public bool TryUi(string key, out SoundRequest request)
    {
        request = default;
        SoundDef? sound;
        if (key.StartsWith(RewardKeyPrefix, StringComparison.Ordinal))
        {
            var rest = key.AsSpan(RewardKeyPrefix.Length);
            var dot = rest.LastIndexOf('.');
            if (dot <= 0) return false;
            var id = rest[..dot].ToString();
            var which = rest[(dot + 1)..];
            if (!Bindings.Rewards.TryGetValue(id, out var rs)) return false;
            sound = which.SequenceEqual("open") ? Resolve(rs.Open) : which.SequenceEqual("collect") ? Resolve(rs.Collect) : null;
        }
        else sound = Ui(key);

        if (sound is null) return false;
        request = new SoundRequest(sound, 0);
        return true;
    }

    private static bool StartsInPhaseTwo(EnemyDef boss, float? hp) =>
        boss.Phases is [{ Voice: true } first, ..] && hp < first.HpBelow || boss.Behaviors is [{ Params: Sim.Enemies.Parts.ArkenKingParams king }, ..] && hp < king.Wake;

    /// <summary>대사 재생 여부와 무관하게 등장·전환 신호로 전용곡을 바꾼다. 중간 보스는 페이즈 전환에도 같은 곡을 이어 튼다. 문지기 기사는 칼을 뽑을 때와 투구가 떨어질 때 바꾼다.</summary>
    public static string? BossMusicKey(in CueEvent cue, float? startingHp)
    {
        if (cue.Subject is not EnemyDef boss) return null;
        return (boss.Id, cue.Kind) switch
        {
            ("rotfeast", CueKind.BossArrived) => MordenMusic,
            ("blackash", CueKind.BossArrived) => IsellaMusic,
            ("skeleton_king", CueKind.BossArrived) when !StartsInPhaseTwo(boss, startingHp) => ArkenArrivalMusic,
            ("skeleton_king", CueKind.BossArrived or CueKind.BossPhase) => ArkenPhaseMusic,
            ("gate_knight", CueKind.BossArrived) => GateKnightMusic,
            ("gate_knight", CueKind.KnightBurst) => GateKnightUnhelmMusic,
            _ => null,
        };
    }

    /// <summary>음악 키(타이틀·스테이지·보스 전투) → 곡. 없으면 null.</summary>
    public MusicDef? Music(string key) =>
        Bindings.Music.TryGetValue(key, out var r) ? r.IsBound ? r.Def : defs.Music.TryGet(r.Id, out var m) ? m : null : null;

    /// <summary>
    /// 묶음을 보고 실제로 틀 곡(6.15·6.17): <c>requires</c> 가 모두 있으면 그 곡, 아니면 <c>fallback</c>(없으면 null — 13.5-20 이 막음).
    /// <paramref name="has"/> = 묶음이 있나(게임은 <c>ContentAvailability.Has</c>).
    /// </summary>
    public MusicDef? Playable(MusicDef music, Func<ContentBundle, bool> has)
    {
        foreach (var b in music.Requires)
            if (!has(b))
                return music.Fallback is { } f ? f.IsBound ? f.Def : defs.Music.TryGet(f.Id, out var m) ? m : null : null;
        return music;
    }

    /// <summary>적 소리: <c>enemies.&lt;id&gt;</c> 의 그 칸 → 없으면 그 적 그림 묶음의 <c>sprite_sets.&lt;묶음&gt;</c>.</summary>
    public SoundDef? EnemySound(EnemyDef enemy, UnitRole role)
    {
        var b = Bindings;
        if (b.Enemies.TryGetValue(enemy.Id, out var es) && Resolve(Pick(es, role)) is { } own) return own;
        return b.SpriteSets.TryGetValue(enemy.Sprites.Id, out var ss) ? Resolve(Pick(ss, role)) : null;
    }

    public SoundDef? Ui(string key) => Bindings.Ui.TryGetValue(key, out var r) ? Resolve(r) : null;

    /// <summary>연결된 참조는 그대로, 아직 연결 안 된 참조(시험이 형으로만 읽은 JSON)는 ID 로 찾는다.</summary>
    public SoundDef? Resolve(DefRef<SoundDef>? r) =>
        r is null ? null : r.IsBound ? r.Def : defs.Sounds.TryGet(r.Id, out var s) ? s : null;

    private static DefRef<SoundDef>? Pick(EnemySoundsDef s, UnitRole role) => role switch
    {
        UnitRole.Attack => s.Attack,
        UnitRole.Hit => s.Hit,
        UnitRole.Death => s.Death,
        _ => s.Special,
    };

    private static DefRef<SoundDef>? Pick(UnitSoundsDef s, UnitRole role) => role switch
    {
        UnitRole.Attack => s.Attack,
        UnitRole.Hit => s.Hit,
        UnitRole.Death => s.Death,
        _ => s.Special,
    };
}

/// <summary>몬스터 소리 칸(원작 <c>a</c>·<c>h</c>·<c>d</c>·<c>s</c>).</summary>
public enum UnitRole : byte { Attack, Hit, Death, Special }

/// <summary>연결 표 <c>ui</c> 키(6.15). 씬이 부르는 것과 신호가 부르는 것.</summary>
public static class UiKeys
{
    public const string MenuMove = "menu_move";
    public const string ForestWaking = "forest_waking";
    public const string ForestLid = "forest_lid";
    public const string ForestGust = "forest_gust";
    public const string ForestGlove = "forest_glove";
    public const string GateChest = "forest_gate_chest", GateTake = "forest_gate_take", GateInsert = "forest_gate_insert";
    public const string GateTurn = "forest_gate_turn", GateBolt = "forest_gate_bolt", GatePull = "forest_gate_pull";
    public const string GateChuckle = "forest_gate_chuckle", GatePush = "forest_gate_push", GateOpen = "forest_gate_open";
    public const string ForestLanding = "forest_landing";
    public const string ForestFeathers = "forest_feathers";
    public const string ForestWings = "forest_wings";
    public const string ForestPile = "forest_pile";
    public const string PilgrimGear = "forest_pilgrim_gear";
    public const string ForestSlow = "forest_slow";
    public const string DashLand = "dash_land";
    public const string DashTired = "dash_tired";
    public const string ManaShort = "mana_short";
    public const string LowPulse = "low_pulse";
    public const string BodyHit = "body_hit";
    public const string HeavyHit = "heavy_hit";
    public const string CriticalHit = "critical_hit";
    public const string LampHeal = "lamp_heal";
    public const string PortalEnter = "portal_enter";
    public const string TomeFire = "tome_fire";
    public const string TomeCold = "tome_cold";
    public const string TomeLightning = "tome_lightning";
    public const string ShardSpend = "shard_spend";
    public const string BoneFall = "bone_fall";
    public const string CryptChains = "crypt_chains";
    public const string LampOut = "lamp_out";
    public const string FineEquip = "fine_equip";
    public const string MenuSelect = "menu_select";
    public const string LevelUp = "level_up";
    public const string ChestOpen = "chest_open";
    public const string DoorOpen = "door_open";
    public const string RoomClear = "room_clear";
    /// <summary>물약 하나를 마심(v0.9.1 — v0.8 의 <c>belt_potion</c>, 저절로 마심을 바꿈).</summary>
    public const string PotionDrink = "potion_drink";

    /// <summary>물약을 못 마심(v0.9.1 <c>PotionDenied</c> — 창·회복 중·물약 0·체력 가득, 기획 3절 "못 함" 소리).</summary>
    public const string PotionDenied = "potion_denied";
    /// <summary>회복 문으로 들어온 방의 첫 틱(v0.9 <c>HealOnEnter</c>).</summary>
    public const string HealOnEnter = "heal_on_enter";
    /// <summary>상인 카드를 삼(v0.9 <c>ShopBuy</c> — 원작 금화 소리, 기획 12.8).</summary>
    public const string ShopBuy = "shop_buy";
    /// <summary>금화가 모자라거나 살 수 없음(v0.9 <c>ShopDenied</c>).</summary>
    public const string ShopDenied = "shop_denied";
    /// <summary>보물 상자가 열려 책이 떨어짐(v0.9.1 <c>ChestDrop</c>).</summary>
    public const string ChestDrop = "chest_drop";
    /// <summary>회피 대시 시작.</summary>
    public const string Blink = "blink";
    public const string EnemyFrozen = "enemy_frozen";
    /// <summary>적이 깨져 죽음(시체 <c>DeathMark.Shatter</c>). 몬스터 죽음 소리 대신.</summary>
    public const string EnemyShatter = "enemy_shatter";
    /// <summary>블리자드 얼음 조각이 바닥에 닿음(그림 쪽 시간표, 자리 있음).</summary>
    public const string BlizzardImpact = "blizzard_impact";
    /// <summary>먹구름 벼락이 침(토네이도·볼텍스 — 그림 쪽 시간표, 2026-12-06 디아2 천둥, 자리 있음).</summary>
    public const string StormStrike = "storm_strike";
    public const string BreathLight = "breath_light";
    public const string BreathHard = "breath_hard";
    public const string KnifeDraw = "knife_draw";
    public const string WallCrash = "wall_crash";
    public const string RallyCry = "rally_cry";
    public const string BellyRupture = "belly_rupture";
    public const string TendrilSever = "tendril_sever";
    public const string TendrilHit = "tendril_hit";
    public const string BurningStep = "burning_step";
    public const string BurningFuse = "burning_fuse";
    public const string GuardBlock = "guard_block";
    public const string ZombieGrab = "zombie_grab";
    public const string GraveFlight = "grave_flight";
    public const string LancePass = "lance_pass";
    public const string DevourHeal = "devour_heal";
    public const string DeathDefiance = "death_defiance";
    public const string ArkenShift = "arken_shift";
    /// <summary>아르켄의 돌진 예고와 출발.</summary>
    public const string ArkenCharge = "arken_charge", ArkenLaunch = "arken_launch";
    public const string TendrilPulse = "tendril_pulse";
    public const string ArkenEye = "arken_eye";
    public const string VenomSlosh = "venom_slosh";
    public const string LarvaSpawn = "larva_spawn";
    public const string LarvaCrawl = "larva_crawl";
    public const string EggLand = "egg_land";
    public const string EggHatch = "egg_hatch";
    public const string EggHit = "egg_hit";
    public const string EggBurst = "egg_burst";
    /// <summary>방패(2026-12-24): 얼음이 한 번 막음·다 막고 터짐·번개로 받아침.</summary>
    public const string ShieldHold = "shield_hold", ShieldShatter = "shield_shatter", Parry = "parry";
    /// <summary>프리징 스트라이크. 검이 자라기 시작하는 소리는 주문의 시전 소리다.</summary>
    public const string StrikeReady = "strike_ready", StrikeCarry = "strike_carry", StrikeStep = "strike_step", StrikeStomp = "strike_stomp";
    public const string StrikeSwing = "strike_swing", StrikeReturn = "strike_return", StrikeHeavy = "strike_heavy";
    public const string StrikeWave = "strike_wave", StrikeGale = "strike_gale", StrikeHit = "strike_hit";
    public const string StrikeBurst = "strike_burst", StrikeChilled = "strike_chilled", StrikeMelt = "strike_melt", StrikeSnap = "strike_snap";
    public const string GraveChain = "grave_chain";
    /// <summary>무덤지기: 흙을 끼얹음 · 갈고리를 던짐 · 갈고리가 박혀 사슬이 팽팽해짐 · 배의 쇠고리가 풀림 · 가슴 등불이 깨짐.</summary>
    public const string GraveDirt = "grave_dirt", GraveDelve = "grave_delve", GraveHook = "grave_hook", GraveCatch = "grave_catch", GraveLoose = "grave_loose", GraveBand = "grave_band", GraveLamp = "grave_lamp";
    /// <summary>해골 대장: 모든 타격을 알리는 턱 소리 · 걸을 때 잘게 부딪히는 이와 틀어막은 종.</summary>
    public const string CaptainSnap = "captain_snap", CaptainChatter = "captain_chatter", CaptainClonk = "captain_clonk";
    /// <summary>베기 · 몸이 끌려가는 마지막 베기 · 종 망치로 끌어 쓸기 · 그때 튄 바닥돌 · 내달리기 · 솟구침 · 내리찍기.</summary>
    public const string CaptainCut = "captain_cut", CaptainLast = "captain_last", CaptainSweep = "captain_sweep", CaptainRubble = "captain_rubble", CaptainLunge = "captain_lunge", CaptainLeap = "captain_leap", CaptainLand = "captain_land", CaptainDrop = "captain_drop";
    /// <summary>사슬 메치기: 미늘창을 꽂고 사슬을 어깨에 멤 · 메침 · 떨어지는 부하의 내려찍기 · 부하가 도끼를 듦 · 부하의 도끼질.</summary>
    public const string CaptainGather = "captain_gather", CaptainHurl = "captain_hurl", CaptainSlam = "captain_slam", CaptainAxe = "captain_axe", CaptainChop = "captain_chop";
    /// <summary>부하를 휘두름 · 그 부하가 벽에 부서짐 · 점호의 종 · 부하들의 찌르기 · 턱을 거둠 · 갈비뼈에 검 · 입의 못이 빠짐 · 대답 · 사슬에 끌려 비킴 · 비키기 전에 그 사슬이 팽팽해짐.</summary>
    public const string CaptainHaul = "captain_haul", CaptainFlail = "captain_flail", CaptainCrush = "captain_crush", CaptainBell = "captain_bell", CaptainStab = "captain_stab", CaptainReap = "captain_reap", CaptainJaw = "captain_jaw", CaptainNail = "captain_nail", CaptainAnswer = "captain_answer", CaptainHop = "captain_hop", CaptainTaut = "captain_taut";
    /// <summary>종 망치를 든 둘째 단계: 벽을 침 · 종에 딸려 솟음 · 종에 끌려 비킴. 이어서 공격의 신호가 아니라 보이는 장을 따라 나는 것(<see cref="Art.CaptainBody.Toil"/>): 종이 바닥을 긁음 · 발 구르기 · 종을 끌고 내달리는 걸음 · 박힌 종을 당김 · 빠짐 · 내려놓음 · 처박힘 · 몸이 무너짐 · 가로대에 쇠가 엉겨 종이 됨 · 깃대가 등뼈에서 뽑힘.</summary>
    public const string CaptainRam = "captain_ram", CaptainHeave = "captain_heave", CaptainSlip = "captain_slip", CaptainRake = "captain_rake", CaptainStomp = "captain_stomp", CaptainGallop = "captain_gallop", CaptainTug = "captain_tug", CaptainFree = "captain_free", CaptainSet = "captain_set", CaptainPound = "captain_pound", CaptainSlump = "captain_slump", CaptainForm = "captain_form", CaptainPluck = "captain_pluck";
    public const string BrideWeep = "bride_weep";
    public const string LavaIgnition = "lava_ignition";
    public const string MorgDoor = "morg_door";
    /// <summary>모르덴의 돌진길에서 독늪이 솟음 · 독늪을 첨벙 디딤.</summary>
    public const string SwampRise = "swamp_rise";
    public const string SwampStep = "swamp_step";
    public const string RallyArmor = "rally_armor";
    public const string MordenSweep = "morden_sweep";
    public const string MordenJump = "morden_jump";
    public const string MordenBrace = "morden_brace";
    public const string MordenRoar = "morden_roar";
    public const string MordenSpit = "morden_spit";
    public const string MordenGather = "morden_gather";
    public const string MordenCharge = "morden_charge";
    public const string MordenDive = "morden_dive";
    public const string MordenRise = "morden_rise";
    public const string MordenBreach = "morden_breach";
    public const string MordenPour = "morden_pour";
    public const string IsellaDraw = "isella_draw";
    public const string IsellaFan = "isella_fan";
    public const string IsellaRedraw = "isella_redraw";
    public const string IsellaIncoming = "isella_incoming";
    public const string IsellaVanish = "isella_vanish";
    public const string IsellaFall = "isella_fall";
    public const string IsellaCut = "isella_cut";
    public const string IsellaLand = "isella_land";
    public const string IsellaBurst = "isella_burst";
    public const string IsellaPhase = "isella_phase";
    public const string IsellaLock = "isella_lock";
    /// <summary>구울 돌진: 웅크리며 으르렁(<see cref="CueKind.GhoulPounce"/>) · 네 발로 달리는 맨발 · 뛰어오르며 포효(뒤의 둘은 <see cref="CreatureSounds"/>).</summary>
    public const string GhoulPounce = "ghoul_pounce";
    public const string GhoulStep = "ghoul_step";
    public const string GhoulLeap = "ghoul_leap";
    public const string GuardBreak = "guard_break";
    public const string TendrilSweep = "arken_tendril_sweep";
    public const string TendrilSnap = "arken_snap";
    /// <summary>아르켄의 땅속 촉수: 솟기 전의 기척 · 하나가 솟음 · 크게 찢고 나옴 · 등의 촉수가 바닥을 침.</summary>
    public const string ArkenStir = "arken_stir", ArkenSprout = "arken_sprout", ArkenRend = "arken_rend", ArkenSlap = "arken_slap", ArkenPounce = "arken_pounce";
    public const string ArkenStaff = "arken_staff", ArkenPaw = "arken_paw", ArkenInhale = "arken_inhale", ArkenBite = "arken_bite", ArkenBeam = "arken_beam", ArkenBeamBack = "arken_beam_back";
    /// <summary>아르켄의 지팡이 궤적이 붉은 날로 뻗어 휘둘림(1페이즈).</summary>
    public const string StaffArc = "arken_arc";
    public const string VeilVanish = "bride_veil";
    public const string VeilReturn = "bride_step";
    public const string JudgmentDraw = "judgment_draw";
    /// <summary>길목의 덤불이 솟아 막음 · 도로 땅속으로 물러남 · 순례자가 돌아봄.</summary>
    public const string RoadShut = "forest_road_shut", RoadOpened = "forest_road_opened", PilgrimWake = "forest_pilgrim_wake";
    public const string PilgrimEffort = "forest_pilgrim_effort";
    /// <summary>문지기 기사: 석상이 갈라짐 · 칼을 뽑음 · 칼이나 손이 바람을 가름 · 땅을 침 · 목이 터짐 · 땅이 들썩임 · 손이 솟음 · 쇠 발을 디딤(그림 쪽 시간표) · 손의 사슬이 당겨짐 · 손바닥이 크게 · 짧게 떨어짐 · 손톱이 긁음 · 팔이 펴져 나옴 · 손을 땅에 박음.</summary>
    public const string KnightStir = "knight_stir", KnightDraw = "knight_draw", KnightSwing = "knight_swing", KnightSlam = "knight_slam";
    public const string KnightBurst = "knight_burst", KnightSwell = "knight_swell", KnightSwellNext = "knight_swell_next", KnightSpike = "knight_spike", KnightStep = "knight_step";
    public const string KnightDrag = "knight_drag", KnightLash = "knight_lash", KnightLashLight = "knight_lash_light", KnightPlant = "knight_plant";
    public const string KnightThrust = "knight_thrust", KnightCleave = "knight_cleave";
    public const string KnightStomp = "knight_stomp", KnightHelm = "knight_helm";
    public const string KnightReady = "knight_ready", KnightPalm = "knight_palm", KnightSlap = "knight_slap", KnightRake = "knight_rake", KnightEmerge = "knight_emerge", KnightDig = "knight_dig";
    public const string CryptDrip = "crypt_drip";
    public const string ForestWind = "forest_wind", ForestWood = "forest_wood", ForestLeaves = "forest_leaves";
    public const string ForestBrush = "forest_brush", ForestCrow = "forest_crow", ForestDrop = "forest_drop";
    public const string ForestStep = "forest_step", ForestMurmur = "forest_murmur";
    public const string TorchLow = "torch_low";
    public const string CoffinKnock = "coffin_knock";
    public const string LidKnock = "forest_lid_knock";
    public const string ForestSummon = "forest_summon";
    public const string ShrineWind = "shrine_wind", ShrineBrazier = "shrine_brazier", ShrineGrate = "shrine_grate";
    public const string BoneStep = "bone_step";
    public const string ShardGain = "shard_gain";
    public const string PassiveSeal = "passive_seal";
    public const string StepLight = "step_light";
    public const string StepMedium = "step_medium";
    public const string StepHeavy = "step_heavy";
    public const string StepWater = "step_water";
    /// <summary>주인공의 깃 망토: 크게 쓸고 지나감(뛰어나갈 때·돌아설 때) · 깃이 비벼지며 눕음(걸어 나설 때·멎을 때·쏠 때) · 뛰는 걸음과 걷는 걸음에 뒤따름(<see cref="CapeRustle"/>).</summary>
    public const string CapeSweep = "cape_sweep", CapeBrush = "cape_brush", CapeRun = "cape_run", CapeWalk = "cape_walk";
    /// <summary>촛불 주술진 촛불 하나가 붙음 · 다 켜져 버프가 걸림 · 저주 불이 걸림(2026-12-06 — 그림 쪽이 촛불 수 바뀜을 잡음, 자리 있음).</summary>
    public const string LampCandle = "lamp_candle";
    public const string LampLit = "lamp_lit";
    public const string LampCursed = "lamp_cursed";
    /// <summary>포탈이 조여 터지며 닫힘(2026-12-02 — 그림 쪽 시간표): 도착 푸른 포탈·적 붉은 포탈(자리 있음).</summary>
    public const string PortalClose = "portal_close";
    public const string PortalRedClose = "portal_red_close";
    /// <summary>붉은 포탈 열림을 이펙트 없이 틀 때(콘솔 시험 포탈 — 적 포탈은 이펙트 fx_portal_red 소리).</summary>
    public const string PortalRedOpen = "portal_red_open";
    /// <summary>장비 끼우기(칸 종류를 모르거나 그 칸 키가 없을 때).</summary>
    public const string EquipOther = "equip";
    public const string EquipHead = "equip_head";
    public const string EquipBody = "equip_body";
    /// <summary>판금 갑옷(무게 heavy — 원작 갑옷 소리가 경·판금 둘이다).</summary>
    public const string EquipBodyHeavy = "equip_body_heavy";
    public const string EquipShield = "equip_shield";
    public const string EquipStaff = "equip_staff";
    public const string EquipRing = "equip_ring";

    public static string Step(ArmorWeight weight) => weight switch
    {
        ArmorWeight.Medium => StepMedium,
        ArmorWeight.Heavy => StepHeavy,
        _ => StepLight,
    };

    /// <summary>장비 칸 종류(·무게)의 끼우기 키.</summary>
    public static string Equip(EquipKind kind, ArmorWeight weight) => kind switch
    {
        EquipKind.Head => EquipHead,
        EquipKind.Body => weight == ArmorWeight.Heavy ? EquipBodyHeavy : EquipBody,
        EquipKind.Shield => EquipShield,
        EquipKind.Staff => EquipStaff,
        EquipKind.Ring => EquipRing,
        _ => EquipOther,
    };

    /// <summary>알려진 키(검사기가 모르는 키를 경고).</summary>
    public static IReadOnlyList<string> All { get; } =
    [
        MenuMove, MenuSelect, LevelUp, ChestOpen, DoorOpen, RoomClear, PotionDrink,
        ForestWaking, ForestLid, ForestGust, ForestGlove, ForestLanding,
        GateChest, GateTake, GateInsert, GateTurn, GateBolt, GatePull, GateChuckle, GatePush, GateOpen,
        ForestFeathers, ForestWings, ForestPile, PilgrimGear, ForestSlow,
        DashLand, DashTired, ManaShort, LowPulse, BodyHit, HeavyHit,
        CriticalHit, LampHeal, PortalEnter, TomeFire, TomeCold,
        TomeLightning, ShardSpend, BoneFall, CryptChains, LampOut, FineEquip,
        CryptDrip, TorchLow, CoffinKnock, LidKnock, BoneStep, ShardGain, PassiveSeal,
        ForestWind, ForestWood, ForestLeaves, ForestBrush, ForestCrow, ForestDrop, ForestStep, ForestMurmur, ForestSummon,
        ShrineWind, ShrineBrazier, ShrineGrate,
        StepLight, StepMedium, StepHeavy, StepWater, CapeSweep, CapeBrush, CapeRun, CapeWalk, BreathLight, BreathHard,
        KnifeDraw, WallCrash, RallyCry, BellyRupture, TendrilSever, TendrilHit,
        BurningStep, BurningFuse, GuardBlock, ZombieGrab, GraveFlight, LancePass, DevourHeal, DeathDefiance,
        LavaIgnition, MorgDoor, SwampRise, SwampStep,
        ArkenShift, ArkenCharge, ArkenLaunch, TendrilPulse, ArkenEye, VenomSlosh, LarvaSpawn, LarvaCrawl, EggLand, EggHatch, EggHit, EggBurst, GraveChain, GraveDirt, GraveDelve, GraveHook, GraveCatch, GraveLoose, GraveBand, GraveLamp, BrideWeep, RallyArmor,
        CaptainSnap, CaptainCut, CaptainLast, CaptainSweep, CaptainRubble, CaptainLunge, CaptainLeap, CaptainLand, CaptainDrop, CaptainGather, CaptainHurl, CaptainSlam, CaptainAxe, CaptainChop, CaptainHaul, CaptainFlail, CaptainCrush, CaptainBell, CaptainStab, CaptainReap, CaptainJaw, CaptainNail, CaptainAnswer, CaptainHop, CaptainTaut, CaptainChatter, CaptainClonk,
        CaptainRam, CaptainHeave, CaptainSlip, CaptainRake, CaptainStomp, CaptainGallop, CaptainTug, CaptainFree, CaptainSet, CaptainPound, CaptainSlump, CaptainForm, CaptainPluck,
        MordenSweep, MordenJump, MordenBrace, MordenRoar, MordenSpit, MordenGather, MordenCharge, MordenDive, MordenRise, MordenBreach, MordenPour,
        IsellaFan, IsellaRedraw, IsellaIncoming, IsellaVanish, IsellaFall, IsellaCut, IsellaLand, IsellaBurst, IsellaPhase,
        IsellaDraw, IsellaLock, GhoulPounce, GhoulStep, GhoulLeap, GuardBreak, TendrilSweep, TendrilSnap, ArkenStir, ArkenSprout, ArkenRend, ArkenSlap, ArkenPounce, ArkenStaff, ArkenPaw, ArkenInhale, ArkenBite, ArkenBeam, ArkenBeamBack, StaffArc, VeilVanish, VeilReturn, JudgmentDraw,
        RoadShut, RoadOpened, PilgrimWake, PilgrimEffort,
        KnightStir, KnightDraw, KnightSwing, KnightSlam, KnightBurst, KnightSwell, KnightSwellNext, KnightSpike, KnightStep,
        KnightDrag, KnightLash, KnightLashLight, KnightPlant, KnightStomp, KnightHelm,
        KnightReady, KnightPalm, KnightSlap, KnightRake, KnightEmerge, KnightDig,
        KnightThrust, KnightCleave,
        StrikeReady, StrikeCarry, StrikeStep, StrikeStomp, StrikeSwing, StrikeReturn, StrikeHeavy,
        StrikeWave, StrikeGale, StrikeHit, StrikeBurst, StrikeChilled, StrikeMelt, StrikeSnap,
        ShieldHold, ShieldShatter, Parry, PotionDenied, HealOnEnter, ShopBuy, ShopDenied, ChestDrop, Blink, EnemyFrozen, EnemyShatter, BlizzardImpact, StormStrike, LampCandle, LampLit, LampCursed, PortalClose, PortalRedClose, PortalRedOpen, EquipOther, EquipHead, EquipBody, EquipBodyHeavy, EquipShield, EquipStaff, EquipRing,
    ];
}
