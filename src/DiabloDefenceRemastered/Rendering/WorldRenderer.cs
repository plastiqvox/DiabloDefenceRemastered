using System.Globalization;
using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Assets;
using DiabloDefenceRemastered.Core.Dev;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using DiabloDefenceRemastered.Loading;
using DiabloDefenceRemastered.UI;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;
using Rectangle = Microsoft.Xna.Framework.Rectangle;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>프레임 하나의 그리기 수(로그 <c>FOG</c> 줄·측정 <c>draw_calls</c>).</summary>
public readonly record struct WorldDrawStats(int DrawCalls, int Lights, int EnemiesDrawn, int EnemiesHidden, int InSight, int Explored);

/// <summary>
/// 월드 그리기 (설계서 7, 소유 WP5): 원작 타일 아레나(바닥 조각·벽 기둥·가림, 7.6)·유닛 y 정렬·빛·안개·표시 이펙트·시체·피해 숫자.
/// PlayScene(WP6)이 만들고 프레임마다 <see cref="Fx"/>.Consume → <c>Audio.Consume</c>(7.9) → <c>world.Presentation.Clear()</c> → <see cref="Draw"/> 순으로 부른다.
/// <list type="bullet">
/// <item>층(7.3): 0 바닥 → 0b 맵 밖 뒤쪽 입장 유닛·뒷둘레 벽 → 1 장판·예고·발밑 원 → 2 시체 → 3 획득물(원작 바닥 그림·대체) → 4 y 정렬(유닛·안쪽 벽·바닥 위 조각·덧그림·상인·
/// 문 봉인 창살(단계 2 wp5) — 벽은 늘 불투명) → 5 앞둘레 턱·맵 밖 앞쪽 입장 유닛·창살 그림이 없는 문의 코드 봉인 → 6 빛·안개 곱하기 → 벽 뒤 유닛 윤곽선(<see cref="UnitOutlines"/>)
/// → 7 발광(투사체·이펙트·발광·번쩍임·예고 테두리·보석 빛) → 8 화면 효과 → (<c>PresentRT</c>) 9 월드 UI(보상 물체 둘레 아이콘·문 위 아이콘 포함).</item>
/// <item>그림 배율 s(7.1): <c>WorldRT</c> = (960·s)×(540·s), 월드 → 타깃 행렬에 s 를 곱하고 모든 월드 그리기는 <c>PointClamp</c>. 빛·안개 타깃은 480×270 그대로.</item>
/// <item>안개(7.10): <c>--reveal</c>(<see cref="AppOptions.Reveal"/>)이거나 시야가 꺼졌으면 건너뜀. 알파 0 인 대상은 항목을 아예 모으지 않는다.</item>
/// <item><see cref="Attach"/>(v0.7.1, 7.11): 새 월드 = 맵 그림 묶음·안개 텍스처·칸 바뀜 값을 다시 만든다. 액트가 바뀌면 그림을 다시 미리 읽는다(같은 액트면 그대로).
/// 표시 이펙트 버리기는 <see cref="FxSystem.Attach"/>(PlayScene 이 이 다음에 부름).</item>
/// </list>
/// </summary>
public sealed class WorldRenderer : IWorldBound, IDisposable
{
    private const float ProjectileFrameTime = 0.05f;
    private const float HydraBoltFrameTime = 1f / 30f;
    private static readonly Rgb EnemyRim = new(255, 60, 40);
    private static readonly Rgb CaptainCall = new(255, 48, 20);      // 해골 대장의 입에서 새는 빛
    private static readonly Rgb GraveEmber = new(236, 108, 44);   // 무덤지기의 평소 등불. 치기 직전에만 정의의 붉은 빛이 된다
    private static readonly Rgb EnemyHalo = new(255, 150, 60);

    private readonly AppServices _app;
    private readonly WorldFrame _frame = new();
    private readonly List<DrawItem> _items = new(1024);
    private readonly GraveSweep _graveSweep = new();
    private readonly TendrilArt _tendril = new();
    private readonly StaffArt _staff = new();
    private readonly OssuarySkillArt _skillArt = new();
    private readonly GraveDirtArt _graveDirt = new();
    private readonly List<GraveArt.Skull> _graveSkulls = new(4);
    private readonly List<GlowDraw> _glows = new(256);
    private readonly List<GlowDraw> _overs = [];      // 다른 몸에 가려도 보여야 하는 부분 그림. 빛을 얹기 바로 앞에 다시 그린다
    private readonly List<GlowDraw> _additive = new(256);
    private readonly List<GlowDraw> _alpha7 = new(256);
    private readonly List<WhirlwindArt.Puff> _whirl = new(64);
    private readonly List<BossMark> _bossMarks = new(32);
    private readonly UnitOutlines _outlines = new();
    private readonly LightningCastRibbon _castLightning = new();
    private readonly LightningCastRibbon _stormLightning = new();   // 먹구름 토네이도 번개(2026-12-06 — 회오리 연기 뒤에 그려 묻히지 않게)
    private readonly FireSpellArt _fireSpells = new();
    private FireballArt? _fireball;
    private readonly FireCastArt _fireCast = new();
    private readonly TeleportArt _teleport = new();
    private PoisonCloudArt? _poisonCloud;
    private RotAcidArt? _rotAcid;
    private LarvaArt? _larva;
    private GateKnightArt? _knight;
    private ArkenKingArt? _arken;
    private bool _arkenTried;
    private MordenFleshArt? _morden;   // 주인은 ArtServices 다
    private IsellaFleshArt? _isella;
    private GraveFleshArt? _grave;
    private GhoulFleshArt? _ghoul;
    private CaptainFleshArt? _captain;
    private readonly CaptainWake _captainWake = new();
    private LiveHero? _liveHero;
    private readonly EnemyMagic _enemyMagic = new();
    private readonly LanternAura _lanternAura = new();
    private MeteorArt? _meteors;
    private BladeWaveArt? _bladeWaves;
    private CinderArt? _cinders;
    private readonly FireWallArt _fireWall = new();
    /// <summary>입체 불을 그리지 못하면 파이어 월의 범위는 바닥에 표시한다.</summary>
    private VolumeFireArt? _volumeFire;
    private readonly List<FxEvent> _ballBursts = [];
    private LightningArcs? _arcsMesh;     // 번개의 심과 번짐(2026-12-24 — 벼락 줄기, 라이트닝·체인·차지드 볼트의 빛)
    private StormArt? _storm;             // 썬더 스톰 먹구름(2026-12-24)
    private StormOrbs? _stormOrbs;        // 라이트닝 센트리·볼 라이트닝·노바·라이트닝 실드의 폭풍 구체와 방전(2026-12-24)
    private WindVolumeArt? _windVolume;   // 입체 회오리(2026-12-04 — 바람 주문, 없으면 WhirlwindArt 점 띠)
    /// <summary>셰이더 포탈(2026-12-02 사용자 "디아2 레저렉션·디아4 같은 포탈 — 안에 다른 차원", <see cref="PortalArt"/>). 못 읽으면 null(원화 그림).</summary>
    private PortalArt? _portal;
    /// <summary>블리자드 원화(2026-12-01 — 바닥 눈보라 + 떨어지는 얼음 조각, <see cref="BlizzardArt"/>). 못 읽으면 null(예전 흩뿌림 그림).</summary>
    private BlizzardArt? _blizzard;
    private IceCrystalArt? _iceCrystals;
    private FrostBlade? _frostBlade;
    private readonly LootLightArt _lootLights = new();
    /// <summary>프로스트 노바의 바닥 서리. 셰이더가 없으면 김과 결정만 그린다.</summary>
    private FrostNovaArt? _frostNova;
    /// <summary>녹은 얼음 물웅덩이(2026-12-01 — 블리자드 결정 착지·얼어 죽은 적의 깨진 조각, <see cref="MeltPuddles"/> — 빛 곱한 뒤 투명한 물·밟기 물결). 못 읽으면 null(웅덩이 없음).</summary>
    private MeltPuddles? _puddles;
    /// <summary>이번 프레임 바닥에 닿은 블리자드 조각 자리(씬이 착지 소리를 튼다 — 2026-12-01).</summary>
    public IReadOnlyList<Vector2> BlizzardImpacts => _blizzard?.NewImpacts ?? [];
    /// <summary>이번 프레임에 새로 친 먹구름 벼락 자리(토네이도·볼텍스 — 2026-12-06 천둥 소리, <see cref="WindVolumeArt.NewStrikes"/>).</summary>
    public IReadOnlyList<Vector2> StormStrikes => _windVolume?.NewStrikes ?? [];
    private InfernoArt? _inferno;
    private readonly UiCanvas _ui;
    private World? _world;
    private ArenaRenderer? _arena;
    private LightRenderer? _light;
    /// <summary>셰이더 빛(7.7 — 셰이더 파일을 못 읽으면 null, 빛 텍스처로).</summary>
    private ShaderLight? _shaderLight;
    private RoomMeshRenderer? _roomRenderer;
    /// <summary>이번 프레임 방 메시(실시간 3D 배경 시험판 — 있으면 바닥·벽을 메시로, 유닛은 발 깊이로 가림).</summary>
    private RoomMesh? _room;
    /// <summary>지금 맵 그림에 2D 그림(바닥 조각·기둥 아틀라스)까지 읽었나(3D 방 맵은 거짓 — <see cref="Attach"/>).</summary>
    private bool _arenaFlat = true;
    /// <summary>3D 방 메시를 그릴 셰이더(방 메시·셰이더 빛)가 떴나.</summary>
    private bool RoomDrawable => _roomRenderer is not null && _shaderLight is not null;
    private static readonly DepthStencilState DepthRead = new() { Name = "Room3DRead", DepthBufferEnable = true, DepthBufferWriteEnable = false, DepthBufferFunction = CompareFunction.LessEqual };
    private bool _shaderTried;
    /// <summary>FP16 리니어 월드·Dual Kawase 블룸·ACES 출력. 필수 셰이더가 없으면 초기화 오류로 알린다.</summary>
    private HdrScene? _hdr;
    /// <summary>바닥 핏웅덩이(2026-11-15) — 셰이더를 못 읽으면 null. 자리는 월드마다 <see cref="_bloodPools"/>.</summary>
    private BloodPoolRenderer? _blood;
    /// <summary>틸트 시프트 + 비네트(2026-11-15 HD-2D 기법) — 셰이더를 못 읽으면 null.</summary>
    private TiltShiftRenderer? _tilt;
    /// <summary>계단 줄이기(<c>Fxaa.fx</c>, 2026-11-29 그래픽 설정). 못 읽으면 null.</summary>
    private FxaaRenderer? _fxaa;
    /// <summary>바닥 예고 불빛(2026-11-15) — 셰이더를 못 읽으면 null(빛 지도는 모양 텍스처, 테두리 선).</summary>
    private GroundGlowRenderer? _groundGlow;
    /// <summary>빛줄기·떠다니는 먼지(<c>VolumeLight.fx</c>, 2026-11-29). 못 읽으면 null.</summary>
    private LightShafts? _shafts;
    private Moonlight? _moonlight;   // 바깥 방(숲·섬)의 달빛
    private StillWater? _stillWater;   // 바깥 방의 고인 물
    /// <summary>바닥 안개(<c>VolumeLight.fx</c> GroundFog, 2026-11-29). 못 읽으면 null.</summary>
    private GroundFog? _groundFog;
    /// <summary>바닥 안개는 기본으로 끈다(2026-12-22 사용자 "바닥의 안개 없는게 나아보임"). 콘솔 <c>fog on</c> 으로만 켠다.</summary>
    private bool _groundFogEnabled;
    /// <summary>림라이트(<c>RimLight.fx</c>, 2026-11-29). 못 읽으면 null.</summary>
    private RimLight? _rim;
    private ClearingShade _shade;
    private (Texture2D Texture, RectI Source, RectF Dest)? _heroSprite;   // 이번 프레임에 그린 주인공. 앞의 적 너머로 다시 비출 때 쓴다
    /// <summary>열 왜곡·충격파(<c>Distortion.fx</c>, 2026-11-29). 못 읽으면 null.</summary>
    private Distortion? _distortion;
    /// <summary>냉기 김(2026-11-29 — 빙결 탄 꼬리·냉기 장판).</summary>
    private FrostMist? _mist;
    /// <summary>바닥에 깔리는 냉기 안개와 솟은 가시의 김(2026-12-24).</summary>
    private ColdFog? _coldFog;
    /// <summary>방의 작은 생명감 — 물방울·잔물결·쥐·사슬·거미줄(<see cref="AmbientLife"/>).</summary>
    private AmbientLife? _ambient;
    /// <summary>횃불 불씨·연기(2026-11-29).</summary>
    private TorchFx? _torchFx;
    /// <summary>타는 적 몸 잔불·연기(2026-11-30 — 횃불과 같은 장치, <see cref="TorchFx.Burning"/> 모양).</summary>
    private TorchFx? _burnFx;
    /// <summary>충격 때 천장 먼지·돌 부스러기(2026-11-30 — <see cref="CeilingDebris"/>).</summary>
    private readonly CeilingDebris _debris = new();
    private Func<Vector2, bool>? _debrisFloor;
    /// <summary>이번 프레임에 새로 터진 흔들림 붙은 이펙트의 가장 센 px(<see cref="NewImpactPx"/>) — 천장 부스러기·색수차가 같이 쓴다.</summary>
    private float _frameImpact;
    private Vector2? _frameImpactPos;
    private int _impactSeenTick = -1;

    /// <summary>
    /// 아직 세지 않은 새 이펙트 중 흔들림(<c>EffectDef.Shake</c> — 메테오 폭발·보스 쿵 등)이 가장 센 px(없으면 0).
    /// 이펙트 흔들림은 화면 흔들림 신호(<c>ShakeEvent</c>)로 오지 않아 <c>Fx.ShakePx</c> 만으로는 폭발을 놓쳤다.
    /// 이펙트는 프레임 끝에 들어와(FxSystem.Consume) 그 틱 그리기가 이미 지난 뒤일 수 있어, 지금 틱이 아니라 "센 이펙트의 가장 늦은 틱"을 기억한다.
    /// </summary>
    private float NewImpactPx(int tick)
    {
        if (tick < _impactSeenTick) _impactSeenTick = -1;   // 새 판·방
        var best = 0f;
        var latest = _impactSeenTick;
        foreach (var fx in Fx.Effects)
        {
            if (fx.Event.Tick <= _impactSeenTick) continue;
            latest = Math.Max(latest, fx.Event.Tick);
            if (fx.Event.Def.Shake is { } s && s.Px > best) (best, _frameImpactPos) = (s.Px, fx.Event.Pos);
        }
        _impactSeenTick = latest;
        return best;
    }
    /// <summary>마지막 출력 셰이더(<c>Brightness.fx</c> — 밝기 감마·색 보정·디더링·필름 그레인). 못 읽으면 null(보정 없이 그대로).</summary>
    private Effect? _brightness;
    private IReadOnlyList<BloodPool> _bloodPools = [];
    /// <summary>핏웅덩이 밟기 물결(표시 전용 — 월드마다 비움).</summary>
    private readonly BloodRipples _bloodRipples = new();
    /// <summary>핏자국 발자국(표시 전용 — 월드마다 비움).</summary>
    private readonly BloodFootprints _footprints = new();
    private RenderTarget2D? _worldRT;
    private RenderTarget2D? _upRT;
    private int _scale;
    private int _enemiesDrawn, _enemiesHidden;
    /// <summary>이번 프레임 주인공 그림 묶음(겉모습 — <see cref="HeroLookArt"/>, v0.9.1 V10). 직업이 없으면 null.</summary>
    private SpriteSetDef? _heroSet;
    /// <summary>문 봉인 창살 그림(액트마다 한 번 — <see cref="GateGrateArt.Build"/>). null 이면 모든 문이 코드 그림 봉인.</summary>
    private GateGrateArt? _grateArt;
    /// <summary>지금 방의 나무 문 그림(2026-11-13 — 있으면 창살 대신). 맵이 바뀔 때마다.</summary>
    private GateDoorArt? _doorArt;
    private StageDef? _grateArtStage;
    private bool _grateArtBuilt;
    private readonly List<GrateDraw> _grateDraws = new(32);

    /// <summary>상인 서기 반복 프레임 시간(초 — 원작 값을 원본으로 확인하지 못한 첫 값, 그림 묶음에 frame_time 을 적지 않음: 13장 WP5 단계 2 기록).</summary>
    public const float MerchantFrameTime = 0.15f;

    /// <summary>스테이지(월드) 하나에 하나. 맵 그림(<c>arena.json</c>)은 처음 그리는 월드의 <c>World.Arena</c> 를 보고 연다.</summary>
    public WorldRenderer(AppServices app)
    {
        _app = app;
        _ui = new UiCanvas(app);
    }

    /// <summary>이 렌더러가 그리는 표시 이펙트.</summary>
    public FxSystem Fx { get; } = new();

    /// <summary>마지막 프레임의 수(<c>FOG</c> 로그·<c>draw_calls</c>).</summary>
    public WorldDrawStats LastStats { get; private set; }

    /// <summary>마지막 프레임의 <c>LightRT</c>(<c>--preview fog</c> 의 <c>_light.png</c> — 7.7 ④ 뒤).</summary>
    public RenderTarget2D? LightTarget => _light?.LightRT;

    /// <summary>지금 맵 그리기(미리보기·디버그 겹침).</summary>
    public ArenaRenderer? Arena => _arena;

    /// <summary>화면에 켜진 횃불의 바닥 자리(소리용).</summary>
    internal IReadOnlyList<Vector2> TorchSpots => _torchSpots;
    private readonly List<Vector2> _torchSpots = [];

    internal Vector2? DripAt(Vector2 hero, float time) => Outdoors ? null : _ambient?.DripAt(hero, time);
    internal Vector2? ForestDrop { get; private set; }
    internal Vector2? ForestTakeoff { get; private set; }
    /// <summary>보이는 3D 주인공이 지금까지 디딘 걸음의 수. 3D 몸을 그리지 않으면 null.</summary>
    internal int? HeroFalls => _liveHero is { Shown: true } body ? body.Falls : null;
    /// <summary>그 몸의 망토 끝단이 공기를 가르는 빠르기(px/초).</summary>
    internal float HeroCape => _liveHero?.Sweep ?? 0f;
    /// <summary>이번 프레임에 문지기 기사가 디딘 발.</summary>
    internal IReadOnlyList<Vector2> KnightSteps => _knight?.Steps ?? [];
    /// <summary>벽 없는 바깥 방(숲·섬)이면 낙수·사슬·거미줄·쥐 같은 실내 기척을 두지 않는다.</summary>
    private bool Outdoors => _room?.Sky is not null;
    /// <summary>은하수 배경을 쓰는 방에서 켜진 별자리 수.</summary>
    internal int StarsLit { get; set; }

    /// <summary>싸우지 않고 머무는 주민 하나: 그림 묶음(서기 반복), 발 자리(월드 px), 보는 쪽.</summary>
    internal readonly record struct Resident(SpriteSetDef Set, Vector2 Pos, Vector2 Facing);
    /// <summary>섬에 머무는 주민들. 충돌과 말 걸기는 장면이 맡고 여기서는 그리기만 한다.</summary>
    internal List<Resident> Residents { get; } = [];
    private readonly List<PilgrimArt.HeldBolt> _heldBolts = [];
    /// <summary>싸우는 동안 길목을 막는 가시 울타리들. <c>World.Road</c> 의 구간마다 들어온 길목과 나가는 길목 둘씩이고, 문 앞의 마지막 구간에는 들어온 길목뿐이다.</summary>
    internal List<BrierGate> RoomGates { get; } = [];

    internal bool OnBones(Vector2 pos)
    {
        for (var i = 0; i < Fx.CorpseCount; i++)
        {
            ref readonly var corpse = ref Fx.CorpseAt(i);
            if (!corpse.Vanish && corpse.Mark == DeathMark.None && corpse.Enemy.Tags.Contains("skeleton") &&
                Vector2.DistanceSquared(corpse.Pos, pos) < 22f * 22f) return true;
        }
        return false;
    }

    public bool InWater(Vector2 pos, float now)
    {
        if (Outdoors) return _stillWater?.DepthAt(pos) > 0f;
        if (_puddles?.Contains(pos, now) == true) return true;
        if (_room is null || _arena is null) return false;
        var tile = _arena.Iso.ToTile(pos);
        return Core.Audio.Footsteps.OnWetStone(tile.Tx, tile.Ty, _room.Floor == 2);
    }

    private ArtServices Art => _app.Art as ArtServices ?? throw new InvalidOperationException("그림 서비스(RenderServices.CreateArt)가 없다");

    // 동작과 촉수 상태는 이 판에만 속한다. 읽기에 실패하면 같은 층에서 다시 시도하지 않고 기존 그림을 쓴다.
    private void LoadArken()
    {
        if (_arkenTried) return;
        _arkenTried = true;
        _arken = ArkenKingArt.TryLoad(Art.Store.Device, Art.Store.AssetRoot, _app.Log);
        if (_arken is null) Art.Bare("skeleton_king");
    }

    /// <summary>새 월드(7.11): 맵 그림·안개 텍스처를 다시 만들고, 액트가 바뀌었으면 그림을 미리 읽는다(같은 액트면 그대로).</summary>
    public void Attach(World world)
    {
        _world = world;
        _puddles?.Clear();
        _meteors?.ClearImpacts();
        _bladeWaves?.Clear();
        _cinders?.Clear();
        StaffLaunch.Clear();
        _lanternAura.Clear();
        _lampWasLit.Clear();
        _lampCandles.Clear();
        _lampPops.Clear();
        _lampSounds.Clear();
        foreach (var gate in RoomGates) gate.Dispose();
        RoomGates.Clear();
        DoorAjar = 0f;
        if (world.Road is { } road && world.Map is { } roadMap)
            foreach (var leg in road.Legs)
                foreach (var name in (ReadOnlySpan<string>)[leg.Def.In, leg.Def.Out])
                    if (name.Length > 0) RoomGates.Add(new BrierGate(name, roadMap.AnchorsTile[name], roadMap.AnchorsTile[name + "_to"], 41 + RoomGates.Count));
        var art = Art;
        art.PreloadStage(world.Stage, world.HeroClass, HeroLook.Key(world.Hero.Equipment, world.Defs));
        if (world.Stage is not null && ActPreload.HasBoss(world.Stage, art.Floor, "skeleton_king")) LoadArken();
        else if (_arkenTried)
        {
            _arken?.Dispose();
            _arken = null;
            _arkenTried = false;
        }
        // 3D 방 맵은 2D 바닥·기둥 그림 없이(메시가 그림). 셰이더를 못 띄운 것이 이미 드러났으면 2D 그림까지 — 첫 그리기에서 드러나면 그때 다시 읽는다(Draw)
        _torchSpots.Clear();
        _arenaFlat = world.Map is not { } fm || !art.HasRoom(fm) || (_shaderTried && !RoomDrawable);
        _arena = world.Arena is { } grid && world.Map is { } map ? new ArenaRenderer(grid, art.LoadMapArt(map, flat: _arenaFlat)) : null;
        _light?.Fog.Attach(world);
        _shaderLight?.Attach(world.Arena);
        // 창살 그림은 액트 맵 풀에서 빌려 오므로 액트마다 한 번(액트 없는 월드는 그 맵만 보고 매번)
        // 나무 문 그림은 그 방 맵 그림에 함께 구워 있으므로 맵마다(없으면 창살)
        _doorArt = world.Map is { } doorMap ? GateDoorArt.Build(doorMap, art) : null;
        if (!_grateArtBuilt || world.Stage is null || !ReferenceEquals(_grateArtStage, world.Stage))
        {
            _grateArt = GateGrateArt.Build(world, art);
            _grateArtStage = world.Stage;
            _grateArtBuilt = true;
        }
        // 핏웅덩이 자리: 방 씨앗 + 맵 ID(같은 방은 늘 같은 자리), 문(포탈) 칸은 피함
        _bloodPools = world.Arena is { } bloodGrid && world.Map is { } bloodMap && world.Stage?.BloodPools is { } bloodDef
            ? BloodPools.Place(bloodGrid, bloodDef, BloodPools.Key(world.Seed, bloodMap.Id),
                               world.Gates.Values.SelectMany(z => z.Cells).Select(c => bloodGrid.Iso.CellCenter(c.X, c.Y)))
            : [];
        _bloodRipples.Reset(_bloodPools.Count);
        // shop으로 이미 정리된 방에 붙으면 상인 앞에 입장 포탈과 푸른 빛을 만들지 않는다.
        _arrivalTick = world.Room is { Phase: RoomPhase.Enter } ? world.Tick : -1;
        _arrivalPos = world.Hero.Pos - new Vector2(0f, EmergeBack);   // 포탈은 시작 자리 뒤 — 주인공이 그 안에서 걸어 나옴(2026-12-03)
        _arrivalFacing = world.Hero.Facing;
        _arrivalCloseSound = false;
        _portalCloseSounds.Clear();
        _debugPortal = null;
        if (_arrivalTick >= 0 && world.Defs.Rules.Rooms?.Portals is { Arrival: > 0f }) _app.Audio?.PlayUi("door_open");
        _footprints.Reset();
    }

    private ForestLife? _forestLife;
    private Func<int, int, bool>? _walkable;

    /// <summary>바깥 방의 바람과 낙엽, 새와 하루살이. 풀은 가까운 이들의 발길에 헤쳐지고 까마귀는 주인공과 날아온 주문에 놀란다.</summary>
    private void StirForest(GraphicsDevice device, RoomMeshRenderer renderer, RoomMesh room, IsoMath iso, WorldFrame f, Vector2 heroDraw)
    {
        var walkers = renderer.Walkers;
        Array.Clear(walkers);
        var at = iso.ToTile(heroDraw);
        walkers[0] = new Microsoft.Xna.Framework.Vector4(at.Tx, at.Ty, 1f, 0f);
        var n = 1;
        foreach (var e in f.World.Enemies.Items)
        {
            if (n == walkers.Length) break;
            if (!e.IsAlive || Vector2.DistanceSquared(e.Pos, f.World.Hero.Pos) > 700f * 700f) continue;
            var t = iso.ToTile(Vector2.Lerp(e.PrevPos, e.Pos, _alphaInterp));
            walkers[n++] = new Microsoft.Xna.Framework.Vector4(t.Tx, t.Ty, 0.8f, 0f);
        }
        Span<Vector2> alarms = stackalloc Vector2[8];
        alarms[0] = new Vector2(at.Tx, at.Ty);
        var a = 1;
        foreach (var p in f.World.Projectiles.Items)
        {
            if (a == alarms.Length) break;
            if (p.Removed) continue;
            var t = iso.ToTile(p.Pos);
            alarms[a++] = new Vector2(t.Tx, t.Ty);
        }
        renderer.Life = _forestLife ??= new ForestLife(Art.Store.AssetRoot);
        _walkable ??= (x, y) => _world?.Arena?.IsWalkable(x, y) == true;
        _forestLife.Update(device, room, iso, f.View, (f.StageTick + _alphaInterp) * World.Dt, alarms[..a], _walkable);
        ForestTakeoff = _forestLife.Takeoff;
    }

    /// <summary>컷신에서 이미 밀어 둔 만큼(0~1). 판의 문은 여기서부터 열린다.</summary>
    internal float DoorAjar { get; set; }

    /// <summary>길목이 막히고 열린 틱을 울타리에, 문이 열리기 시작한 틱을 성문에 알린다.</summary>
    private void TickRoomGates(World world)
    {
        if (world.Road is not { } road) return;
        if (_room?.Door is { } door)
            door.Turn = road.DoorTick < 0 ? 0f : SwingGate.Opening(MathF.Max(0f, world.Tick + _alphaInterp - road.DoorTick) * World.Dt, DoorAjar);
        for (var i = 0; i < RoomGates.Count; i++)
        {
            var (gate, leg) = (RoomGates[i], road.Legs[i / 2]);
            if (leg.OpenTick >= 0) gate.Open(leg.OpenTick * World.Dt);
            else if (leg.ShutTick >= 0 && !gate.Blocks) gate.Close(leg.ShutTick * World.Dt);
        }
    }

    /// <summary>입장 연출과 시전 자세를 반영한 이번 프레임의 화면 방향.</summary>
    internal Vector2 HeroDrawFacing { get; private set; }
    internal RectF? BossScreenBounds { get; private set; }
    /// <summary>보스의 얼굴이 화면에서 차지하는 자리. 아르켄 시험에서만 채운다.</summary>
    internal RectF? BossFaceBounds { get; private set; }
    /// <summary>보스의 몸 밖으로 길게 나온 손의 자리(문이 된 기사). 체력 막대가 손의 모양을 가리지 않게 한다.</summary>
    internal RectF? BossHandBounds { get; private set; }
    internal RectF? HeroScreenBounds { get; private set; }
    internal List<RectF> VisibleBodies { get; } = [];

    private static RectF ScreenBounds(RectF dest, Vector2 camera) =>
        new(dest.X0 - camera.X, dest.Y0 - camera.Y, dest.X1 - camera.X, dest.Y1 - camera.Y);

    public void Draw(World world, RenderContext rc, float alpha)
    {
        ForestTakeoff = null;
        HeroDrawFacing = world.Hero.Facing;
        BossScreenBounds = BossFaceBounds = BossHandBounds = null;
        HeroScreenBounds = null;
        VisibleBodies.Clear();
        var g = rc as GameRenderContext ?? throw new InvalidOperationException("WorldRenderer 는 RenderServices.CreateContext 의 맥락에서만 그린다");
        if (!ReferenceEquals(world, _world)) Attach(world);
        var device = g.Device;
        var batch = g.Batch;
        var art = Art;
        var present = new Int2(g.PresentSize.X, g.PresentSize.Y);
        var s = ArtScale.ForDisplay(present, art.ArtScale);
        if (_worldRT is null || _scale != s)
            _app.Log.Info($"RENDER present={present.X}x{present.Y} world={ArtScale.WorldTarget(s).X}x{ArtScale.WorldTarget(s).Y} asset_scale={art.ArtScale} render_scale={s}");
        EnsureTargets(device, g.Primitives, s, world);
        var metricsBefore = device.Metrics.DrawCount;
        var gpu = rc.Gpu;
        if (_hdr is not null) _hdr.Gpu = gpu;
        if (_light is not null) _light.Gpu = gpu;
        _alphaInterp = Math.Clamp(alpha, 0f, 1f);
        float filmTime = Film?.Time(_alphaInterp) ?? 0f;
        float gameLight = Film is null ? 1f : Film.AtGate ? 0f : AwakeningFilm.Handover(filmTime);
        if (gameLight <= 0f && DrawFilm(g, filmTime, s))
        {
            gpu?.Mark(DrawStage.Film);
            return;
        }

        var f = _frame;
        // ── 카메라(7.2): 보간된 주인공, 생성 띠와 같은 함수, 타깃 픽셀로 내림, 흔들림은 정수 px ──
        var tick = world.Tick;
        var hero = world.Hero;
        var heroDraw = Vector2.Lerp(hero.PrevPos, hero.Pos, alpha);
        if (world.HeroClass is { } lookClass && lookClass.Looks.TryGetValue(HeroLook.Key(hero.Equipment, world.Defs), out var lookSet) && lookSet.IsBound)
            Art.EnsureSet(lookSet.Def);   // 장비가 바뀐 벌은 그때 읽는다(2026-11-23 — 미리 읽기는 지금 벌만)
        _heroSet = world.HeroClass is { } heroClass ? HeroLookArt.Pick(heroClass, hero, world.Defs, SetDrawable) : null;
        // 층이 진 방에서는 발이 올라선 만큼 카메라도 따라 올라간다
        f.HeroLift = LiftAt(world, heroDraw);
        var stand = heroDraw - new Vector2(0f, f.HeroLift);
        var view = _app.Save.Settings.ScreenShake ? Fx.CameraView(world, stand, tick + _alphaInterp) : CameraMath.ViewRect(stand, world.MapSize, world.ViewSize);
        var camBase = ArtScale.FloorToTarget(view.Min, s);
        var shake = _app.Save.Settings.ScreenShake ? ShakeMath.Offset(world.Seed, tick, Fx.ShakePx(tick)) : Int2.Zero;
        var cam = camBase + new Vector2(shake.X, shake.Y);
        g.SetCamera(camBase);
        // 포탈에서 걸어 나옴(2026-12-03): 카메라는 판 자리 그대로, 그리는 주인공(빛·그림자·가림 순서 포함)만 포탈 → 시작 자리
        _emerge = Emerge(world, heroDraw);
        if (_emerge is { } emerging) heroDraw = emerging.Foot;

        f.World = world;
        f.Camera = cam;
        f.HeroDraw = heroDraw;
        f.StageTick = tick;
        Fx.Surface.Prepare(device, f, _alphaInterp, Fx.Effects);
        _thunder = ThunderStormNow(world, heroDraw, tick);   // 썬더 스톰 먹구름(2026-12-07) — 구름 그리기·번개 시작 자리가 같이 씀
        f.Fog = !_app.Options.Reveal && world.Visibility.Enabled && !Art.Outdoors(world.Map);   // 벽 없는 바깥은 시야 안개 대신 어둠이 끝을 가린다
        f.View = new RectF(cam.X, cam.Y, cam.X + world.ViewSize.X, cam.Y + world.ViewSize.Y);
        f.Shapes.Clear();
        f.HeroTip = HeroTip(world, heroDraw);
        StaffLaunch.Begin(f.HeroTip, heroDraw, tick);
        f.ShortLights.Clear();
        f.HeatLights.Clear();
        f.GroundLights.Clear();
        f.LightStamps.Clear();
        _glows.Clear();
        _overs.Clear();
        _additive.Clear();
        _alpha7.Clear();
        _boneShards.Clear();
        _graveDirt.Begin(world);
        _captainWake.Begin(world);
        _graveSkulls.Clear();
        _graveSweep.Clear();
        _tendril.Clear();
        _staff.Clear();
        _ritualGlows.Clear();
        _lanternAura.Update(f, _alphaInterp);
        _enemiesDrawn = _enemiesHidden = 0;
        _outlines.Clear();
        _rim?.Clear();
        _torchFx?.BeginFrame();
        _burnFx?.BeginFrame();
        _shaderLight?.BeginFrame();
        _arena?.Prepare(f.View.Inflate(64));

        // z 는 배율을 곱하지 않는다(깊이 0..1 — 3D 방 메시·스프라이트 발 깊이·윤곽선 깊이가 2·4배 렌더에서도 그대로)
        var toTarget = Matrix.CreateTranslation(-cam.X, -cam.Y, 0f) * Matrix.CreateScale(s, s, 1f);
        var prim = g.Primitives;
        _lightTex = prim.Light;
        _fireSpells.Begin();
        _fireball?.Begin();
        _fireCast.Update(world, heroDraw, _alphaInterp);
        Fx.Particles.IceMeshes = _iceCrystals is not null && _room is not null;
        _iceCrystals?.Begin(_room is not null ? _arena?.Iso : null, (f.StageTick + _alphaInterp) * World.Dt);
        _frostBlade?.Begin(_arena?.Iso, (f.StageTick + _alphaInterp) * World.Dt);
        _poisonCloud?.Begin(Art.Store.Load(PoisonCloudArt.TextureFile));
        _skillArt.Begin(prim, Art.Store.Load(OssuaryPose.Wounds));
        _rotAcid?.Begin();
        _enemyMagic.Begin();
        _lootLights.Begin();
        _volumeFire?.Begin();
        _windVolume?.Begin();
        _storm?.Begin();
        _portal?.Begin();
        _blizzard?.Begin(Art.Store.Load(BlizzardArt.ShardFile), Art.Store.Load(BlizzardArt.GroundFile));
        _inferno?.Begin(Art.Store.Load(InfernoArt.TextureFile), world, _heroSet);
        _meteors?.Begin(prim.Pixel, Art.RockSurface);
        // 주인공의 머리와 어깨, 쓰러지는 보스를 덮는 불과 연기를 걷는다.
        _shade = new ClearingShade(Clearing.Hero(heroDraw - new Vector2(0f, f.HeroLift), !world.Hero.Dead),
            Fx.Fallen is { } fell ? Clearing.Fallen(fell.At, fell.Height, (f.StageTick - fell.Tick + _alphaInterp) * World.Dt) : Struck(world, _alphaInterp));
        if (_meteors is not null) _meteors.Shade = _shade;
        if (_volumeFire is not null) _volumeFire.Shade = _shade;
        if (_rim is not null)
        {
            _rim.Shade = _shade;
            _rim.Fray = false;
            foreach (var e in world.Enemies.Items) if (e.IsAlive && Vector2.DistanceSquared(e.Pos, heroDraw) < RimLight.FrayRange * RimLight.FrayRange) { _rim.Fray = true; break; }
        }
        if (_meteors is { } meteors)
            foreach (var projectile in world.Projectiles.Items)
            {
                meteors.AddProjectile(projectile, _alphaInterp, _shaderLight is not null && _arena is not null);
                _volumeFire?.AddMeteor(projectile, _alphaInterp);   // 꼬리 불씨·아지랑이 — 2026-12-02
            }
        while (Fx.Scrapes.TryDequeue(out var scrape)) _meteors?.AddSpill(scrape.Path, scrape.Tick, StableHash.Of((uint)scrape.Tick), world.Arena, late: .05f);
        _meteors?.AddSlams(Fx.Effects, Fx.Knocks, (f.StageTick + _alphaInterp) * World.Dt, world.Arena, _shaderLight is not null && _arena is not null);
        _bladeWaves?.Update(f, _alphaInterp, _meteors);
        _cinders?.Update(f, _alphaInterp, _graveSweep.Slash, _isella, _torchSpots);
        if (_volumeFire is not null)
            foreach (var omen in _cinders?.Omens ?? []) _volumeFire.Quench(omen.At, omen.Radius, omen.Level);
        _ringTex = prim.Ring;
        gpu?.Mark(DrawStage.Setup);
        _larva?.Prepare(device, batch, f, Fx, _alphaInterp, s);
        _knight?.Prepare(device, f, Fx, _alphaInterp, s);
        // 다른 층에서 콘솔로 불렀거나 미리보기에서 처음 나타난 왕.
        if (!_arkenTried)
            foreach (var e in world.Enemies.Items)
                if (!e.Removed && e.Def.Id == "skeleton_king") { LoadArken(); break; }
        _arken?.Prepare(device, world, Fx, s, _alphaInterp);
        _arken?.Rend(_bladeWaves, _meteors, world.Arena);
        _morden = Art.Morden(wake: MordenFleshArt.Present(world));
        _morden?.Prepare(device, batch, f, Fx, _alphaInterp, s);
        _isella = Art.Isella(wake: IsellaFleshArt.Present(world));
        _isella?.Prepare(device, batch, f, Fx, _alphaInterp, s);
        gpu?.Mark(DrawStage.Bosses);
        _grave = Art.Grave(wake: GraveFleshArt.Present(world));
        _grave?.Prepare(device, batch, f, Fx, _alphaInterp, s);
        _ghoul = Art.Ghoul(wake: GhoulFleshArt.Present(world));
        _ghoul?.Prepare(device, batch, f, Fx, _alphaInterp, s);
        _captain = Art.Captain(wake: CaptainFleshArt.Present(world));
        _captain?.Prepare(device, batch, f, Fx, _alphaInterp, s);
        gpu?.Mark(DrawStage.Foes);
        if (_liveHero is { } body && HeroFrame(world) is { } posed)
            body.Prepare(device, batch, posed.Sprite.Action, posed.Dir, posed.Frame, Vector2.Lerp(world.Hero.PrevPos, world.Hero.Pos, _alphaInterp), (f.StageTick + _alphaInterp) * World.Dt, s, posed.Hit, posed.HitShare, _emerge is null ? HeroBlade.Sample(world.Hero, _alphaInterp, (f.StageTick + _alphaInterp) * World.Dt) : null,
                _emerge is null && _room?.Sky?.Valley is not null && _arena is not null ? (_arena.Iso, f.HeroLift) : null,
                _emerge is null && world.Hero.Anim.Clip is ClipKind.Walk or ClipKind.Run && _heroSet!.Clips.Get(world.Hero.Anim.Clip)?.FrameTime is null or > 0f
                    ? ((world.Hero.Anim.Time - (1f - _alphaInterp) * World.Dt * world.Hero.Anim.Rate) / (_heroSet!.Clips.Get(world.Hero.Anim.Clip)?.FrameTime ?? _heroSet.FrameTime), world.Hero.Facing, _heroSet.BaseSpeed) : null, posed.Cast, world.Hero.SpellCast);
        if (_liveHero is { Shown: true } armed) _frostBlade?.Follow(f, armed, ArtScale.RoundToTarget(f.HeroDraw - new Vector2(0f, f.HeroLift), _scale), _alphaInterp);
        gpu?.Mark(DrawStage.Hero);

        // ── 0~5층 ───────────────────────────────────────────────
        device.SetRenderTarget(_worldRT);
        device.Clear(Color.Black);
        if (!_arenaFlat && !RoomDrawable && world.Arena is { } fg && world.Map is { } fm)
        {
            _arena = new ArenaRenderer(fg, Art.LoadMapArt(fm, flat: true));   // 셰이더를 못 띄움 — 2D 바닥·벽으로 돌아간다
            _arenaFlat = true;
            _arena.Prepare(f.View.Inflate(64));
        }
        _room = RoomDrawable && _arena is not null ? Art.RoomFor(world.Map) : null;   // 지금 방 하나만(방이 바뀌면 그때 읽음)
        if (_arena is not null) _stillWater?.Attach(_room, _arena.Iso);
        // 기둥·석관 그림자(2026-11-29 — 셰이더 그림자만): 2D 맵은 칸 기둥 그림 실루엣. 3D 방은 빛 셰이더가 방 메시 높이 지도로 가린다(RoomHeightMap)
        if (_shaderLight is not null && _room is null) _arena?.AddShadowCasters(f.View, f.Shapes);
        // 주인공 앞을 가린 벽·기둥 걸러 내기(2026-11-24) — 설정 "가린 벽 반투명"일 때만(2026-11-27, 기본은 벽 불투명 + UnitOutlines 윤곽만)
        _roomRenderer?.SetCutaway(_room is not null && _app.Save.Settings.SeeThroughWalls ? heroDraw : null, cam, s, f.HeroLift);
        if (_roomRenderer is not null)
        {
            _roomRenderer.SurfaceTime = (tick + _alphaInterp) * World.Dt;
            TickRoomGates(world);
            _roomRenderer.View = f.View;
            if (Outdoors && _room is not null && _arena is not null) StirForest(device, _roomRenderer, _room, _arena.Iso, f, heroDraw);
        }
        _shafts?.SetVault(_room?.Floor ?? 0, (tick + _alphaInterp) * World.Dt);
        if (_shafts is not null) (_shafts.Outdoors, _shafts.HeightMax, _shafts.Haze) = (Outdoors, _room?.HeightMax ?? RoomHeightMap.MaxZ, _room?.Sky?.Shafts ?? 1f);
        if (_shaderLight is not null) { _shaderLight.Room = _room; _shaderLight.RoomRenderer = _roomRenderer; if (_arena is not null) _shaderLight.RoomIso = _arena.Iso; }
        if (_shaderLight is not null) { _shaderLight.SoftShadows = _app.Save.Settings.SoftShadows; _shaderLight.Ao = _app.Save.Settings.AmbientOcclusion; }   // 설정 "조명"(2026-11-29) — 바로 적용
        var hall = _room is not null && _arena is not null ? RoyalHall.Prepare(f, _arena.Iso, _alphaInterp, Fx, _arken?.Jolt ?? -1f, _arken?.Torn) : null;
        if (_room is not null) _roomRenderer!.SetRoyalHall(_room, hall);
        if (_room is not null && _arena is not null)
            _roomRenderer!.Draw(device, _room, RoomMeshRenderer.Pass.Color, toTarget * Matrix.CreateOrthographicOffCenter(0, _worldRT!.Width, _worldRT.Height, 0, 0, -1), _arena.Iso, cam.Y, hall?.SealRed ?? 0f);
        gpu?.Mark(DrawStage.Room);
        if (_arken is null) _tendril.AddKing(f, hall, _alphaInterp);
        if (_arena is not null)
        {
            var target = new Int2(_worldRT!.Width, _worldRT.Height);
            _staff.Begin(toTarget, target, f, _arena.Iso);
            _tendril.DrawGrowth(device, toTarget, target, f, _arena.Iso, _room, hall);
        }
        // 셰이더 그림자면 원작 구운 그림자 픽셀을 버리고 그린다(그림자는 빛 지도에서 빛 반대쪽으로 다시 — ShaderLight.DrawShadows)
        var noShadow = _shaderLight?.NoShadowEffect(toTarget, new Int2(_worldRT!.Width, _worldRT.Height));
        if (_ambient is not null && world.Arena is { } grid && world.Map is { } map)
        {
            if (_room?.Sky is { } sky ? _ambient.SetupOutdoors(map, grid, sky.Webs) : _ambient.Setup(map, grid, _room?.Torches)) _app.Log.Info($"AMBIENT {_ambient.Summary} torches={_room?.Torches.Count ?? 0}");
        }
        batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, ArtSampler, _room is not null ? DepthRead : null, null, noShadow, toTarget);
        if (_room is null)
        {
            _arena?.DrawFloor(batch, f.View, prim);
            if (_shaderLight is not null) _arena?.AddFloorNormals(_shaderLight, f.View);   // 법선 빛(2026-11-22 3D 배경 A)
        }
        if (_blood is not null && (_bloodPools.Count > 0 || Fx.Marks.Count > 0 || Fx.Marks.Drags.Length > 0 || Fx.Surface.HasMarks))
        {
            // 핏웅덩이: 바닥 바로 뒤(벽·유닛 앞) — 셰이더가 달라 배치를 잠깐 닫는다. 걷는 주인공·적이 밟으면 물결, 나와서 걸으면 핏자국 발자국
            var bloodTime = tick / (float)World.TicksPerSecond;
            if (!hero.Dead)
            {
                _bloodRipples.Observe(_bloodPools, bloodTime, hero.Pos, hero.PrevPos);
                _footprints.Observe(BloodFootprints.HeroKey, _bloodPools, tick, hero.Pos, hero.PrevPos);
            }
            foreach (var e in world.Enemies.Items)
                if (e.IsAlive)
                {
                    _bloodRipples.Observe(_bloodPools, bloodTime, e.Pos, e.PrevPos);
                    if (!e.Downed) _footprints.Observe(e.Id, _bloodPools, tick, e.Pos, e.PrevPos);
                }
            _footprints.Expire(bloodTime);
            batch.End();
            // 그을음·피 자국(2026-11-29 — FloorMarks): 웅덩이 아래
            _blood.DrawMarks(batch, prim.Pixel, Fx.Marks.Items, (f.StageTick + _alphaInterp) * World.Dt, f.View, toTarget, new Int2(_worldRT!.Width, _worldRT.Height), _room is not null ? _arena?.Iso : null);
            _blood.DrawMarks(batch, prim.Pixel, Fx.Marks.Drags, (f.StageTick + _alphaInterp) * World.Dt, f.View, toTarget, new Int2(_worldRT!.Width, _worldRT.Height), _room is not null ? _arena?.Iso : null);
            _blood.DrawSpells(batch, prim.Pixel, Fx.Surface, (tick + _alphaInterp) * World.Dt, f.View, toTarget,
                              new Int2(_worldRT.Width, _worldRT.Height), _room is not null ? _arena?.Iso : null);
            _blood.Draw(batch, prim.Pixel, _bloodPools, _bloodRipples, bloodTime, f.View, toTarget, new Int2(_worldRT!.Width, _worldRT.Height), _room is not null ? _arena?.Iso : null);
            _blood.DrawFootprints(batch, prim.Pixel, _footprints.Prints, bloodTime, f.View, toTarget, new Int2(_worldRT.Width, _worldRT.Height), _room is not null ? _arena?.Iso : null);
            batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, ArtSampler, _room is not null ? DepthRead : null, null, noShadow, toTarget);
        }
        DrawOutsideEnemies(batch, f, prim, back: true);
        if (_room is null) _arena?.DrawGroup(batch, WallGroup.Back, prim, _shaderLight);
        DrawLayer1(batch, f, prim);
        if (_meteors is { HasGround: true } || _blizzard is { HasStorms: true })
        {
            batch.End();
            _meteors?.DrawGround(batch, toTarget, new Int2(_worldRT!.Width, _worldRT.Height));
            _blizzard?.DrawGround(batch, toTarget, new Int2(_worldRT!.Width, _worldRT.Height), _room is not null ? DepthRead : null, _room is not null ? _arena?.Iso : null);
            batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, ArtSampler, _room is not null ? DepthRead : null, null, noShadow, toTarget);
        }
        DrawCorpses(batch, f, prim, noShadow, toTarget);
        _arken?.Shade(batch, prim, f.World, _alphaInterp);
        DrawPickups(batch, f, prim);
        DrawLampStands(batch, f, prim);   // 방 등불 받침(2026-11-21 — 원작 큰 촛대, 바닥 조명을 받음) → 촛불 주술진(2026-12-04)
        DrawTorches(f, hall);
        if (_ambient is not null && !Outdoors && world.Arena is { } ambientGrid && world.Map is not null)
        {
            // 방의 작은 생명감(2026-12-03): 빛 곱하기 앞이라 횃불·주문 빛이 닿는 곳에서만 보임
            _ambient.Draw(batch, prim.Light, prim.Ring, f.View, (f.StageTick + _alphaInterp) * World.Dt, _room is not null, ambientGrid, f.HeroDraw, Fx.Reactions);
        }
        // 도착 포탈(2026-11-15) — 유닛(4층)보다 먼저: 주인공이 포탈 앞으로 걸어 나오게("포탈 뒤에 주인공이 있는 느낌"), 닫힐 때 줄어듦
        if (ArrivalPortal(f) is { } arrival)
        {
            var def = arrival.Fx.Effect.Def;
            if (_portal is not null)
            {
                // 셰이더 포탈은 7층 뒤에 그린다(바닥 y 버퍼로 앞에 선 주인공이 가림) — 닫힘(줄어든 비)은 셰이더가 조여 빨아들이고 터뜨림
                var baseScale = arrival.Fx.Scale ?? 1f;
                if (!_arrivalCloseSound && arrival.Scale < baseScale)
                {
                    _arrivalCloseSound = true;
                    _app.Audio?.PlayUi(Core.Audio.UiKeys.PortalClose);
                }
                _portal.Add(arrival.Pos - new Vector2(0f, ArrivalBehind), PortalArt.Opening(arrival.Age), 1f - arrival.Scale / baseScale, baseScale, 1f, IsRedPortal(def));
            }
            else DrawEffectSprite(batch, f, def, arrival.Age, arrival.Pos - new Vector2(0f, ArrivalBehind), arrival.Scale, arrival.Fx.Tint ?? def.Tint, Vector2.Zero, 0);
        }
        // 콘솔 시험 포탈(portal 명령) — 열림·닫힘 소리는 처음 보일 때·닫히기 시작할 때 한 번
        if (_portal is not null && _debugPortal is { } dp && DebugPortalPhase(f) is { } dpp)
        {
            _portal.Add(dp.Pos, dpp.Open, dpp.Close, 1f, 1f, dp.Red);
            if (!dp.OpenSound && dpp.Open > 0f)
            {
                dp.OpenSound = true;
                if (dp.Red) _app.Audio?.PlayAt(Core.Audio.UiKeys.PortalRedOpen, dp.Pos);
                else _app.Audio?.PlayUi(Core.Audio.UiKeys.DoorOpen);
            }
            if (!dp.CloseSound && dpp.Close > 0f)
            {
                dp.CloseSound = true;
                if (dp.Red) _app.Audio?.PlayAt(Core.Audio.UiKeys.PortalRedClose, dp.Pos);
                else _app.Audio?.PlayUi(Core.Audio.UiKeys.PortalClose);
            }
        }
        if (hall is { PhaseAge: >= 0f and < 1.6f } breaking && _ambient is not null)
            breaking.DrawCollapse(batch, _ambient.ChainLink, f, _arena!.Iso, _meteors);
        DrawLayer4(batch, f, prim);
        if (_room is null) _arena?.DrawGroup(batch, WallGroup.Front, prim, _shaderLight);
        DrawOutsideEnemies(batch, f, prim, back: false);
        DrawGateSeals(batch, f, prim);
        batch.End();

        // 천장 먼지·돌 부스러기(2026-11-30 — 큰 흔들림이 새로 걸린 순간): 빛 곱하기 앞이라 빛이 닿는 곳에서만 보임
        _frameImpact = NewImpactPx(tick);
        // 천장이 없는 바깥에서는 아무리 울려도 먼지가 떨어지지 않는다.
        _debris.Update(tick, Outdoors ? 0f : Fx.ShakePx(tick), Outdoors ? 0f : _frameImpact, _frameImpactPos, f.View, _debrisFloor ??= p => _arena?.Iso.IsInsideMap(p) ?? true);
        _debris.Draw(batch, toTarget, prim.Light, prim.Diamond, (f.StageTick + _alphaInterp) * World.Dt);
        gpu?.Mark(DrawStage.Sprites);

        // ── 셰이더 빛: 벽·유닛이 서 있는 바닥 y 버퍼(위에서 모은 그림을 같은 차례로) ───
        if (_shaderLight is not null && _arena is not null)
        {
            _shaderLight.DrawGround(batch, new Int2(_worldRT!.Width, _worldRT.Height), toTarget, cam);
            gpu?.Mark(DrawStage.Ground);
            _shaderLight.DrawNormals(batch, new Int2(_worldRT.Width, _worldRT.Height), toTarget);   // 법선 버퍼(2026-11-22 3D 배경 A)
            gpu?.Mark(DrawStage.Normals);
            if (_room is not null && Fx.Surface.Walls.Count > 0 && _blood is not null &&
                _shaderLight.GroundRT is { } ground && _shaderLight.NormalRT is { } normals)
            {
                device.SetRenderTarget(_worldRT);
                _blood.DrawWallMarks(batch, prim.Pixel, Fx.Surface, f, (tick + _alphaInterp) * World.Dt,
                    toTarget, ground, normals);
            }
        }
        device.SetRenderTarget(_worldRT);
        _tendril.DrawBody(device);
        _staff.DrawColor(device);

        gpu?.Mark(DrawStage.Sprites);
        _hdr?.DecodeAlbedo(batch, _worldRT!);

        // ── 6층 빛·안개 ─────────────────────────────────────────
        CollectEffectLights(f);
        var vista = _room is not null && _arena is not null
            ? OssuaryVista.Prepare(f, _arena.Iso, Art, (tick + _alphaInterp) * World.Dt) : null;
        _light!.Glow = _groundGlow;
        _light.Moon = _moonlight;
        // 예고 불빛을 바닥 면에 맞춤(2026-11-29 사용자 "스킬 붉은 궤적을 바닥 매쉬 면에 맞게"): 셰이더 빛의 바닥 y·법선 버퍼
        if (_groundGlow is not null)
            _groundGlow.Surface = _shaderLight?.GroundRT is { } glowGround
                ? new GroundGlowRenderer.GlowSurface(glowGround, _shaderLight.NormalRT, cam, world.ViewSize, vista?.Edge ?? default) : null;
        gpu?.Mark(DrawStage.Setup);
        _light!.Build(batch, f, _arena, _app.Options.Reveal, _worldRT!, _shafts);
        device.SetRenderTarget(_worldRT);
        batch.Begin(SpriteSortMode.Deferred, FogBlend.Multiply, SamplerState.LinearClamp, effect: _hdr?.LightEffect(_worldRT!));
        batch.Draw(_light.LightRT, new Rectangle(0, 0, _worldRT!.Width, _worldRT.Height), Color.White);
        batch.End();
        // 반사광(2026-11-29 — 젖은 바닥·쇠창살·석관 모서리에 맺히는 하이라이트, LightAdd.fx ⑦): 곱한 뒤 더해 바탕색을 넘어 반짝이고 블룸이 번진다
        if (_light.Specular is { } specular)
        {
            batch.Begin(SpriteSortMode.Deferred, BlendState.Additive, SamplerState.LinearClamp);
            batch.Draw(specular, new Rectangle(0, 0, _worldRT!.Width, _worldRT.Height), Color.White);
            batch.End();
        }
        // 그림 모양 빛 발광(2026-11-17): 곱하기만으로는 밝은 바닥이 안 물들어 약하게 한 번 더 가산 — 7층·블룸 앞이라 블룸이 함께 번지게 한다
        if (_light.Stamps is { } stamps)
        {
            batch.Begin(SpriteSortMode.Deferred, BlendState.Additive, SamplerState.LinearClamp);
            batch.Draw(stamps, new Rectangle(0, 0, _worldRT.Width, _worldRT.Height), new Color(StampEmissive, StampEmissive, StampEmissive, 1f));
            batch.End();
        }
        gpu?.Mark(DrawStage.ApplyLight);

        if (_room is not null && Outdoors && _arena is not null) DrawOutdoorLight(batch, prim.Pixel, _room, _arena.Iso, f, toTarget);

        // 공중에 걸린 실은 벽면의 그림자와 법선을 받지 않고, 기둥 가림과 시야를 따른다.
        if (_room is not null && _ambient is not null && _shaderLight is not null)
            _ambient.Details.Draw(device, prim.Light, _shaderLight.NoShadowEffect(toTarget, new Int2(_worldRT!.Width, _worldRT.Height)),
                DepthRead, f, _light.PickedLights, Fx.Reactions, (tick + _alphaInterp) * World.Dt);

        // 녹은 얼음 물웅덩이(2026-12-01 사용자 "투명한 물웅덩이", "지나가면 피웅덩이처럼 물결"): 빛 곱한 바닥을 사본으로 떠 굴절해 비친다 — 안개·김·7층 효과 앞.
        // 걷는 주인공·적이 웅덩이 안에서 움직이면 물결
        if (_puddles is { HasAny: true } puddles)
        {
            var puddleTime = (f.StageTick + _alphaInterp) * World.Dt;
            puddles.Observe(puddleTime, world.Hero.Pos, world.Hero.PrevPos);
            foreach (var e in world.Enemies.Items)
                if (e.IsAlive) puddles.Observe(puddleTime, e.Pos, e.PrevPos);
            puddles.Draw(batch, prim.Pixel, _worldRT!, toTarget, _shaderLight?.GroundRT, cam, world.ViewSize, puddleTime);
        }
        // 바깥 방의 고인 물: 빛 곱한 바닥이 비치고 하늘·나무·유닛·등불이 되비친다
        ForestDrop = null;
        if (_stillWater is not null && _hdr is not null && _room?.Sky?.Water is not null && _arena is not null && _shaderLight?.GroundRT is { } shoreGround)
        {
            var waterTime = (f.StageTick + _alphaInterp) * World.Dt;
            _stillWater.Observe(waterTime, world.Hero.Pos, world.Hero.PrevPos);
            foreach (var e in world.Enemies.Items)
                if (e.IsAlive) _stillWater.Observe(waterTime, e.Pos, e.PrevPos);
            _stillWater.Draw(batch, _hdr, _worldRT!, toTarget, _room, _arena.Iso, shoreGround, _light.LightRT, _light.PickedLights, ShaderLight.FlatLightHeight, cam, world.ViewSize, waterTime);
            ForestDrop = _stillWater.Drop;
        }
        // 바닥 안개(기본 끔, 콘솔 fog on) — 빛 곱한 뒤·빛줄기 앞, 색은 빛 지도라 횃불 둘레만 물듦
        if (_groundFogEnabled && _groundFog is not null && _shaderLight?.GroundRT is { } fogGround)
            _groundFog.Draw(batch, _worldRT!, _light.LightRT, cam, world.ViewSize, fogGround, prim.Pixel, (f.StageTick + _alphaInterp) * World.Dt, Fx.Surface);
        gpu?.Mark(DrawStage.Water);

        // 빛줄기·떠다니는 먼지(2026-11-29 — 3D 방만, 발광·블룸 앞이라 함께 번짐)
        if (_shafts is not null && _room?.Heights is { } heightMap && _shaderLight?.GroundRT is { } groundRt && _arena is not null)
        {
            var lights = _light.PickedLights;
            var shaftTime = (f.StageTick + _alphaInterp) * World.Dt;
            _shafts.DrawShafts(batch, _worldRT!, lights, cam, world.ViewSize, _arena.Iso, heightMap, _room.HeightCells, groundRt, prim.Pixel, shaftTime, ShaderLight.FlatLightHeight, _light.VisibilityMask);
            _arken?.Shine.Draw(batch, toTarget, new Int2(_worldRT!.Width, _worldRT.Height), cam, world.ViewSize, groundRt, prim.Pixel, shaftTime);
            _shafts.DrawMotes(batch, toTarget, new Int2(_worldRT!.Width, _worldRT.Height), lights, cam, world.ViewSize, groundRt, shaftTime, ShaderLight.FlatLightHeight, Fx.Reactions);
        }
        gpu?.Mark(DrawStage.Shafts);
        // ── 표시 색 구간(2026-12-02, HdrScene.ToDisplay): 여기부터 7층 끝까지는 HDR 전처럼 표시 색 기준으로 그린다(선형 월드에 그대로 그리면 옅고 뿌옇고 블룸을 잃었다) ───
        if (_hdr is not null && _arena is not null && _room?.Sky?.Valley is { } valley && _shaderLight is { NormalRT: { } valleyNormals, GroundRT: { } valleyGround })
            _hdr.ToValleyDisplay(batch, _worldRT!, valleyNormals, valleyGround, world.ViewSize, valley, cam, _arena.Iso, (f.StageTick + _alphaInterp) * World.Dt);
        else if (_hdr is not null && _arena is not null && _room?.Sky?.Stars is { } sea && _shaderLight is { NormalRT: { } voidNormals, GroundRT: { } voidGround })
        {
            sea.Lit = StarsLit;
            _hdr.ToStarDisplay(batch, _worldRT!, voidNormals, voidGround, world.ViewSize, sea, cam, _arena.Iso, (f.StageTick + _alphaInterp) * World.Dt);
        }
        else
            _hdr?.ToDisplay(batch, _worldRT!, _room is null ? null : _shaderLight?.NormalRT, _shaderLight?.GroundRT,
                world.ViewSize, vista);
        // 고인 물의 반사광이 파편을 덮지 않게 물 위, 불길 아래에 합성한다.
        if (_room is not null && Fx.Reactions.Chips.Count > 0 && _blood is not null &&
            _shaderLight?.GroundRT is { } stoneGround && _shaderLight.NormalRT is { } stoneNormals)
            _blood.DrawFractures(batch, prim.Pixel, Fx.Reactions, f, (tick + _alphaInterp) * World.Dt,
                toTarget, stoneGround, stoneNormals, _light.LightRT);
        if (_shaderLight?.GroundRT is { } floorMask)
        {
            _bladeWaves?.DrawFloor(batch, toTarget, new Int2(_worldRT!.Width, _worldRT.Height), floorMask, cam, world.ViewSize, _worldRT, (f.StageTick + _alphaInterp) * World.Dt);
            _meteors?.DrawFloor(batch, toTarget, new Int2(_worldRT!.Width, _worldRT.Height), floorMask, cam, world.ViewSize, _worldRT);
        }
        _enemyMagic.Draw(batch, prim, toTarget, new Int2(_worldRT!.Width, _worldRT.Height),
            _shaderLight?.GroundRT, cam, world.ViewSize, (f.StageTick + _alphaInterp) * World.Dt, vista?.Edge ?? default);
        _rotAcid?.Draw(batch, prim.Pixel, toTarget, _worldRT!,
            _shaderLight?.GroundRT, _shaderLight?.NormalRT, _light.LightRT, cam, world.ViewSize, (f.StageTick + _alphaInterp) * World.Dt, _room, _arena?.Iso);
        // 입체 불(2026-12-02 — 파이어 월): 빛 곱한 뒤 스스로 빛남, 방 깊이·바닥 y 버퍼로 가림
        _volumeFire?.Draw(batch, prim.Pixel, toTarget, new Int2(_worldRT!.Width, _worldRT.Height), _room is not null ? DepthRead : null, _room is not null ? _arena?.Iso : null,
            _shaderLight?.GroundRT, cam, world.ViewSize, (f.StageTick + _alphaInterp) * World.Dt, _fireWall, _worldRT);
        // 야광 독가스: 3D 높이로 퍼지는 입자, 빛 곱한 뒤·블룸 앞에 반투명 몸과 녹색 발광을 그린다.
        _poisonCloud?.Draw(batch, toTarget, new Int2(_worldRT!.Width, _worldRT.Height), _room is not null ? DepthRead : null, _room is not null ? _arena?.Iso : null);
        // 횃불 연기·불씨(2026-11-29 사용자 "횃불에서 불씨가 튀어 오르고 연기가 천장으로 흐름") — 빛 곱한 뒤: 연기는 색 그대로(불꽃 가까이 따뜻한 회색 → 위로 어둡게),
        // 불씨는 더하기라 스스로 빛나고 블룸을 받음
        if (_torchFx is not null)
        {
            var torchTime = (f.StageTick + _alphaInterp) * World.Dt;
            _torchFx.Update(f.StageTick);
            _torchFx.DrawSmoke(batch, toTarget, torchTime);
            _torchFx.DrawEmbers(batch, toTarget, prim.Light, torchTime);
        }
        // 앞벽 새는 빛(2026-12-03 사용자 "벽돌이 빠져 빛이 새게") — 빛 곱한 뒤 더하기, 방 깊이로 가려 틈·창 안에만 보인다
        if (_room is { Leaks.Count: > 0 } leakRoom && _arena is not null)
            DrawWallLeaks(batch, toTarget, prim.Light, leakRoom, (f.StageTick + _alphaInterp) * World.Dt, f.View, hall,
                _shaderLight?.NoShadowEffect(toTarget, new Int2(_worldRT!.Width, _worldRT.Height)));
        if (hall is { Backlight: > 0f } royal && _shaderLight?.NoShadowEffect(toTarget, new Int2(_worldRT!.Width, _worldRT.Height)) is { } throneFx)
            royal.DrawBacklight(batch, toTarget, prim.Light, throneFx, DepthRead);
        // 촛불 주술진 무늬 빛(2026-12-04) — 새는 빛과 같은 방식으로 방 깊이에 가림(앞벽·철창 위로 비치지 않게)
        DrawRitualGlows(batch, toTarget, _room is not null ? _shaderLight?.NoShadowEffect(toTarget, new Int2(_worldRT!.Width, _worldRT.Height)) : null);
        _lanternAura.Draw(batch, prim, toTarget, new Int2(_worldRT!.Width, _worldRT.Height), _shaderLight?.GroundRT, f);
        _lootLights.Draw(batch, prim, toTarget, new Int2(_worldRT!.Width, _worldRT.Height), _shaderLight?.GroundRT, cam, world.ViewSize, (f.StageTick + _alphaInterp) * World.Dt);
        // 타는 적 몸 잔불·연기(2026-11-30 사용자 "화염 마법 도트딜 들어갈 때 몸에 잔불과 연기") — 횃불과 같은 차례·방식(DrawEnemy 가 내는 곳을 알려 줌)
        if (_burnFx is not null)
        {
            var burnTime = (f.StageTick + _alphaInterp) * World.Dt;
            _burnFx.Update(f.StageTick);
            _burnFx.DrawSmoke(batch, toTarget, burnTime);
            _burnFx.DrawEmbers(batch, toTarget, prim.Light, burnTime);
        }
        // 냉기 김(2026-11-29 사용자 "빙결 마법 궤적 주변에 김이 나도록") — 빛 곱한 뒤 회청색 반투명: 어둠 속에서도 보이되 블룸 문턱 아래라 빛나지 않음.
        // 곱하기 앞에 그렸더니 빙결 탄 빛 반경 밖(꼬리 대부분)이 어두워 보이지 않았다
        if (_mist is not null)
        {
            _blizzard?.EmitMist(_mist, f.StageTick);   // 블리자드 원화 조각의 꼬리·착지 김(2026-12-01)
            _mist.Update(f.World, Fx.Effects, f.StageTick);
            _mist.Draw(batch, toTarget, (f.StageTick + _alphaInterp) * World.Dt);
        }
        gpu?.Mark(DrawStage.Effects);
        // 림라이트(2026-11-29 — 주인공·적의 빛 쪽 가장자리, 빛 지도 곱한 뒤라 어둠에 묻히지 않고 블룸과 함께 번짐)
        if (_rim is not null && _shaderLight?.GroundRT is { } rimGround)
            _rim.Draw(batch, toTarget, new Int2(_worldRT!.Width, _worldRT.Height), _light.PickedLights, cam, world.ViewSize, rimGround,
                      ShaderLight.FlatLightHeight, (f.StageTick + _alphaInterp) * World.Dt, !Art.Outdoors(world.Map),
                      _room?.Sky?.Valley is null ? 0f : f.HeroLift);
        gpu?.Mark(DrawStage.Rim);

        // ── 6층 뒤: 벽 뒤 유닛 윤곽선(빛에 어두워지지 않게 곱한 뒤, 발광 앞) ─────
        // 3D 방이면 방 메시 깊이로 가림 판정(2026-11-27) — 셰이더가 없으면 벽 칸 상자 깊이
        if (_arena is not null)
        {
            var size = new Int2(_worldRT!.Width, _worldRT.Height);
            UnitOutlines.RoomDepth? roomDepth = _room is not null && _roomRenderer is not null && _shaderLight?.OutlineMaskEffect(toTarget, size) is { } mask
                ? new(_roomRenderer, _room, toTarget * Matrix.CreateOrthographicOffCenter(0, size.X, size.Y, 0, 0, -1), _arena.Iso, cam.Y, mask)
                : null;
            _outlines.Draw(device, batch, prim, _arena, f.View, toTarget, _worldRT, roomDepth,
                (blend, stencil) =>
                {
                    _tendril.DrawBodyMask(device, blend, stencil);
                    _staff.DrawMask(device, blend, stencil);
                });
        }
        gpu?.Mark(DrawStage.Outline);

        // ── 7층 발광(알파 → 가산) ────────────────────────────────
        DrawLayer7(batch, f, prim, toTarget);
        // 셰이더 포탈(2026-12-02 — 출구·도착·적 포탈, 표시 색 구간 안 — 스스로 빛남·블룸)
        _portal?.Draw(batch, prim.Pixel, toTarget, new Int2(_worldRT!.Width, _worldRT.Height), _shaderLight?.GroundRT, cam, world.ViewSize, (f.StageTick + _alphaInterp) * World.Dt);
        // 입체 불 파이어볼 불덩이·터짐(7층에서 모음 — 표시 색 구간 안)
        _volumeFire?.DrawAir(batch, prim.Pixel, prim.Light, toTarget, new Int2(_worldRT!.Width, _worldRT.Height), _room is not null ? DepthRead : null, _room is not null ? _arena?.Iso : null,
            _shaderLight?.GroundRT, cam, world.ViewSize, f.HeroDraw, (f.StageTick + _alphaInterp) * World.Dt, _worldRT);   // _worldRT = 터진 자리 아지랑이 사본(2026-12-02)
        // 화염이 걷힌 뒤에도 뼈는 따로 굴러가며 방의 깊이를 따른다.
        Fx.Bones.Draw(batch, prim, f, _alphaInterp, toTarget, new Int2(_worldRT.Width, _worldRT.Height),
            _room, _shaderLight?.GroundRT, noShadow);
        // 화염을 먼저 그려 해골의 눈구멍과 턱이 불빛에 묻히지 않게 한다.
        if (_graveSkulls.Count > 0 && Art.Store.Load(GraveArt.SkullFile) is { } skull)
        {
            batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp,
                _room is not null ? DepthRead : null, RasterizerState.CullNone, noShadow, toTarget);
            foreach (var shot in _graveSkulls) GraveArt.DrawSkull(batch, skull, shot);
            batch.End();
        }
        // 수증기는 용암 위로 올라온다. 불과 물을 그린 뒤에도 지면·법선 버퍼로 유닛과 벽을 가린다.
        if (_room is not null && Fx.Reactions.HasWaterEffects && _blood is not null &&
            _shaderLight?.GroundRT is { } wetGround && _shaderLight.NormalRT is { } wetNormals)
            _blood.DrawWater(batch, prim.Pixel, Fx.Reactions, f, (tick + _alphaInterp) * World.Dt,
                toTarget, wetGround, wetNormals, _light.LightRT, _puddles?.WaterField, steps: false);
        _storm?.Draw(batch, prim.Pixel, toTarget, new Int2(_worldRT!.Width, _worldRT.Height), _room is not null ? DepthRead : null, _room is not null ? _arena?.Iso : null,
            (f.StageTick + _alphaInterp) * World.Dt);   // 벼락(7층) 다음 — 줄기 윗동이 구름 속에서 나온다
        // 셰이더 회오리(2026-12-04 — 바람 주문, 7층에서 모음): 2026-12-06 부터 회색 연기 고리 회오리(방 빛을 받음)
        _windVolume?.Draw(batch, prim.Pixel, toTarget, new Int2(_worldRT!.Width, _worldRT.Height), _room is not null ? DepthRead : null, _room is not null ? _arena?.Iso : null,
            _shaderLight?.GroundRT, _light.LightRT, cam, world.ViewSize, (f.StageTick + _alphaInterp) * World.Dt, _worldRT);   // _worldRT = 볼텍스 장판 빈 공간 판정 사본
        // 먹구름 토네이도 번개(2026-12-06 — 번개 계통 마법과 같은 리본·재질·색, 회오리 연기 다음에 그려 묻히지 않게)
        if (_windVolume is not null && Art.Store.Load(LightningCastRibbon.MaterialFile) is { } stormMaterial)
        {
            _stormLightning.Clear();
            _windVolume.BuildStorm(_stormLightning, stormMaterial, (f.StageTick + _alphaInterp) * World.Dt);
            _stormLightning.Draw(batch.GraphicsDevice, toTarget, new Int2(_worldRT!.Width, _worldRT.Height),
                _room is not null ? _shaderLight?.NoShadowEffect(toTarget, new Int2(_worldRT.Width, _worldRT.Height)) : null);
        }
        Fx.Impacts.Draw(batch, prim, f, _alphaInterp, toTarget, _room is not null ? DepthRead : null, noShadow);
        // ── 표시 색 구간 끝 — 선형으로 되돌린 뒤 HDR 발광(파이어볼 3D 화염)을 그린다 ───
        gpu?.Mark(DrawStage.Glow);
        _hdr?.FromDisplay(batch, _worldRT!);
        _fireball?.Draw(batch, toTarget, new Int2(_worldRT!.Width, _worldRT.Height), _room is not null ? _arena?.Iso : null, _room is not null ? DepthRead : null,
            _worldRT, _shaderLight?.GroundRT, f.Camera, world.ViewSize);
        gpu?.Mark(DrawStage.Fireball);
        _cinders?.Draw(batch.GraphicsDevice, toTarget, new Int2(_worldRT!.Width, _worldRT.Height), _shaderLight?.GroundRT, f.Camera, world.ViewSize);
        gpu?.Mark(DrawStage.Glow);

        // ── 7층 뒤 블룸(2026-11-14 사용자 요청 — 밝은 것만 번짐, 디버그 겹침·화면 효과는 번지지 않게 그 앞) ───
        var gfx = _app.Save.Settings;   // 그래픽 설정(2026-11-29) — 빛 번짐 끔·약하게·보통, 가장자리 흐림 켬/끔
        if (gfx.Bloom > 0) _hdr?.Bloom(batch, _worldRT!, gfx.Bloom == 1 ? 0.5f : 1f);
        gpu?.Mark(DrawStage.Bloom);

        // ── 블룸 뒤 열 왜곡·충격파(2026-11-29 — 빛 번짐까지 함께 일렁이게, 틸트 시프트 앞) ───
        _distortion?.Apply(batch, _worldRT!, toTarget, world.ViewSize, System.Runtime.InteropServices.CollectionsMarshal.AsSpan(f.HeatLights), Fx.Surface.Waves, ShaderLight.FlatLightHeight,
                           (f.StageTick + _alphaInterp) * World.Dt, prim.Pixel, toMap => _bladeWaves?.DrawBend(batch.GraphicsDevice, toMap, _shaderLight?.GroundRT, f.Camera, world.ViewSize, (f.StageTick + _alphaInterp) * World.Dt) == true | _graveSweep.DrawBend(batch.GraphicsDevice, toMap)
                               | _cinders?.DrawBend(batch.GraphicsDevice, toMap, _shaderLight?.GroundRT, f.Camera, world.ViewSize) == true);
        gpu?.Mark(DrawStage.Distortion);

        // 톤매핑부터 계단 줄이기까지는 앞 단계의 그림을 바로 읽고, 켜져 있는 마지막 단계가 월드에 쓴다.
        var smooth = gfx.Fxaa ? _fxaa : null;
        var shown = _hdr?.ToneMap(batch, _worldRT!, _fireball is { HasVisibleCore: true }) ?? _worldRT!;
        gpu?.Mark(DrawStage.Tone);

        // 블룸 뒤, HUD 앞에 배경만 흐린다. 현재 프레임의 유닛과 투사체는 초점에 남긴다.
        if (gfx.TiltShift && _tilt is not null)
            shown = _tilt.Apply(batch, shown, smooth is null && shown != _worldRT ? _worldRT : null, f, _alphaInterp, s, prim.Light);
        gpu?.Mark(DrawStage.Tilt);
        // 계단 줄이기(FXAA, 2026-11-29 — 월드 그림 마지막, UI 앞): 3D 방 테두리·패럴랙스 틈 가장자리의 계단
        if (smooth is not null) smooth.Apply(batch, shown, _worldRT!);
        else if (shown != _worldRT)
        {
            device.SetRenderTarget(_worldRT);
            batch.Begin(SpriteSortMode.Deferred, BlendState.Opaque, SamplerState.PointClamp);
            batch.Draw(shown, new Rectangle(0, 0, _worldRT!.Width, _worldRT.Height), Color.White);
            batch.End();
        }
        gpu?.Mark(DrawStage.Fxaa);

        if (Film is not null && gameLight < 1f)
        {
            device.SetRenderTarget(_worldRT);
            batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp);
            // 성문의 청회색 달빛을 남겼다가 숲의 등불 색으로 돌려준다.
            var night = Color.Lerp(Color.Black, new Color(15, 32, 55), gameLight * .85f);
            batch.Draw(prim.Pixel, new Rectangle(0, 0, _worldRT!.Width, _worldRT.Height), night * (1f - gameLight));
            batch.End();
        }

        // ── 디버그 화면(콘솔 view — 2026-12-03): 월드 그림을 버퍼로 덮거나(ao·light·normal·ground·height) 자리 표시를 겹친다(marks) ───
        if (_debugView != DebugViewMode.Off) DrawDebugView(batch, toTarget, prim);

        // ── --debug-nav 겹침(월드 px) ─────────────────────────────
        if (_app.Options.DebugNav.Count > 0)
        {
            batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, null, null, null, toTarget);
            DebugNavOverlay.Draw(batch, prim, world, _app.Options.DebugNav, f.View, heroDraw, tick);
            batch.End();
        }

        // ── 8층 화면 효과 ───────────────────────────────────────
        UpdateScreenEffects(world, tick);   // 그리기는 Present 의 출력 셰이더(색수차·붉은 비네트)

        // ── PresentRT 로: 정수 배율 점 확대 → 레터박스 선형 ──────────
        Present(g, s, world.Stage?.Lighting.Grade ?? GradeDef.Default);
        gpu?.Mark(DrawStage.Present);

        // ── 9층 월드 UI(PresentRT 해상도) ──────────────────────────
        DrawWorldUi(rc, f, art);

        var field = world.Visibility;
        LastStats = new WorldDrawStats((int)(device.Metrics.DrawCount - metricsBefore), _light.LightCount, _enemiesDrawn, _enemiesHidden,
                                       CountInSight(field), field.ExploredCount);
    }

    private Cinema? _cinema;
    private AwakeningFilm? _film;
    public AwakeningFilm? Film
    {
        get => _film;
        set
        {
            _film = value;
            if (value is not null) return;
            _cinema?.Dispose();
            _cinema = null;
        }
    }

    private bool DrawFilm(GameRenderContext g, float time, int scale)
    {
        _cinema ??= Cinema.TryLoad(g.Device, Art.Store.AssetRoot, _app.Log, Film!.AtGate);
        if (_cinema is null)
        {
            Film = null;
            return false;
        }
        _cinema.Draw(g.Batch, g.Primitives.Pixel, _worldRT!, time, _volumeFire);
        _aberration = _vignette = 0f;
        Present(g, scale, GradeDef.Default);   // 컷신은 원화 색 그대로라 장소의 색감을 입히지 않는다
        return true;
    }

    /// <summary>그림을 월드에 놓을 때의 표본 방식. 3배 화면은 4배 그림을 줄여 그리므로 점으로 고르면 네 줄에 한 줄이 빠진다.</summary>
    private SamplerState ArtSampler => _scale == 3 ? SamplerState.LinearClamp : SamplerState.PointClamp;

    private void EnsureTargets(GraphicsDevice device, Primitives prim, int s, World world)
    {
        if (_worldRT is null || _scale != s)
        {
            _worldRT?.Dispose();
            _upRT?.Dispose();
            _upRT = null;
            var size = ArtScale.WorldTarget(s);
            // 깊이·스텐실은 벽 뒤 윤곽선(UnitOutlines)만 쓴다
            _worldRT = new RenderTarget2D(device, size.X, size.Y, false, SurfaceFormat.HalfVector4, DepthFormat.Depth24Stencil8, 0, RenderTargetUsage.PreserveContents);
            _scale = s;
        }
        if (!_shaderTried)
        {
            _shaderTried = true;
            _shaderLight = ShaderLight.TryLoad(device, _app.Log) ?? throw new InvalidOperationException("GGX 환경 조명 셰이더를 읽지 못했습니다. 로그를 확인하세요.");
            _tendril.LoadGrowth(device, Art.Store.AssetRoot, _app.Log);
            _shaderLight.Growth = _tendril;
            _staff.Load(device);
            _shaderLight.Staff = _staff;
            _roomRenderer = RoomMeshRenderer.TryLoad(device, _app.Log);   // 실시간 3D 배경 시험판(2026-11-22)
            if (_roomRenderer is not null) _roomRenderer.Gates = RoomGates;
            _shaderLight?.Attach(world.Arena);
            _hdr = HdrScene.TryLoad(device, _app.Log, _app.Options.Preview == "fireball") ?? throw new InvalidOperationException("HDR 필수 셰이더를 읽지 못했습니다. 로그를 확인하세요.");
            _blood = BloodPoolRenderer.TryLoad(device, _app.Log);
            _tilt = TiltShiftRenderer.TryLoad(device, _app.Log);
            _fxaa = FxaaRenderer.TryLoad(device, _app.Log);
            _shafts = LightShafts.TryLoad(device, _app.Log);
            _moonlight = Moonlight.TryLoad(device, _app.Log);
            _stillWater = StillWater.TryLoad(device, _app.Log);
            _groundFog = GroundFog.TryLoad(device, _app.Log);
            _distortion = Distortion.TryLoad(device, _app.Log, _hdr.Copy);
            _mist = new FrostMist(device);
            _ambient = new AmbientLife(device);
            _torchFx = new TorchFx(device, TorchFx.Torch);
            _burnFx = new TorchFx(device, TorchFx.Burning);
            _fireball = FireballArt.TryLoad(device, _app.Log, _hdr.Copy) ?? throw new InvalidOperationException("파이어볼 필수 3D 셰이더를 읽지 못했습니다. 로그를 확인하세요.");
            Fx.Particles.FireballMeshes = _fireball is { Ready: true };
            _poisonCloud = PoisonCloudArt.TryLoad(device, _app.Log);
            _rotAcid = RotAcidArt.TryLoad(device, _app.Log);
            _larva = LarvaArt.TryLoad(device, Art.Store.AssetRoot, _app.Log);
            _knight = GateKnightArt.TryLoad(device, Art.Store.AssetRoot, _app.Log);
            _graveSweep.Load(device, _app.Log, _hdr.Copy);
            _liveHero = LiveHero.TryLoad(device, Art.Store.AssetRoot, _app.Log);
            if (_liveHero is null) Art.Bare(ArtServices.HeroBody);
            _volumeFire = VolumeFireArt.TryLoad(device, _app.Log, _hdr.Copy);
            _rim = RimLight.TryLoad(device, _app.Log, _volumeFire?.NoiseVolume);
            _tendril.Kindle(_volumeFire?.NoiseVolume);
            _groundGlow = GroundGlowRenderer.TryLoad(device, _app.Log, _volumeFire?.NoiseVolume);
            _meteors = MeteorArt.TryLoad(device, _volumeFire?.NoiseVolume, _app.Log, _hdr.Copy);
            _bladeWaves = BladeWaveArt.TryLoad(device, _volumeFire?.NoiseVolume, _app.Log, _hdr.Copy);
            _cinders = CinderArt.TryLoad(device, _volumeFire?.NoiseVolume, _app.Log);
            Fx.Particles.CinderMeshes = _cinders is not null;
            Fx.Bones.Load(device, Art.Store.AssetRoot, _app.Log);
            _fireSpells.Load(device, _app.Log, _volumeFire?.NoiseVolume);
            _enemyMagic.Load(device, _app.Log, _volumeFire?.NoiseVolume);
            _lanternAura.Load(device, _app.Log, _volumeFire?.NoiseVolume);
            _lootLights.Load(device, _app.Log, _volumeFire?.NoiseVolume);
            _windVolume = WindVolumeArt.TryLoad(device, _app.Log, _hdr.Copy);
            _arcsMesh = LightningArcs.TryLoad(device, _app.Log);
            _storm = StormArt.TryLoad(device, _volumeFire?.NoiseVolume, _app.Log);
            _stormOrbs = StormOrbs.TryLoad(device, _volumeFire?.NoiseVolume, _app.Log);
            _portal = PortalArt.TryLoad(device, _app.Log);
            Fx.LavaImpactId = _volumeFire is not null ? FireballArt.ImpactId : null;
            _blizzard = BlizzardArt.TryLoad(device, _app.Log, _hdr.Copy);
            _iceCrystals = IceCrystalArt.TryLoad(device, _app.Log, _hdr.Copy);   // 얼음 투사체 3D 결정(2026-12-03)
            if (_liveHero is not null) _frostBlade = FrostBlade.TryLoad(device, _app.Log, _hdr.Copy);
            _frostNova = FrostNovaArt.TryLoad(device, _app.Log);
            _coldFog = ColdFog.TryLoad(device, _volumeFire?.NoiseVolume, _app.Log);
            _puddles = MeltPuddles.TryLoad(device, _app.Log, _hdr.Copy);
            if (_blizzard is not null) _blizzard.Puddles = _puddles;
            _inferno = InfernoArt.TryLoad(device, _app.Log);
            try { _brightness = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "Brightness.mgfxo"))); }
            catch (Exception e) { _app.Log.Info($"BRIGHTNESS shader=off reason=\"{e.GetType().Name}: {e.Message}\""); }   // 없으면 밝기 설정이 효과 없음
        }
        // 셰이더 빛이면 LightRT 를 WorldRT 크기로(전체 해상도), 아니면 480×270
        var lightSize = _shaderLight is not null ? new Int2(_worldRT.Width, _worldRT.Height) : new Int2(LightRenderer.Width, LightRenderer.Height);
        if (_light is null || _light.LightSize != lightSize)
        {
            _light?.Dispose();
            _light = new LightRenderer(device, prim, lightSize, _shaderLight);
            _light.Fog.Attach(world);
        }
    }

    // ── 유닛 그림 ─────────────────────────────────────────────

    /// <summary>묶음의 클립 한 프레임을 그리고 사각형을 돌려준다(그림이 없으면 발 자리 십자 대신 작은 상자).</summary>
    private bool UnitFrame(SpriteSetDef set, ClipKind clip, in AnimClock anim, Vector2 facing, string variant, float scale, Vector2 foot,
                           out SpriteHandle handle, out int page, out RectI src, out RectF dest, int frameOverride = 0, SpriteDef? pose = null)
    {
        handle = default;
        page = 0;
        src = default;
        dest = default;
        var c = set.Clips.Get(clip) ?? set.Clips.Idle ?? set.Clips.Walk;
        if (c is null) return false;
        var sprite = pose ?? c.Sprite.Def;
        if (!Art.TryGetSprite(sprite, variant, out handle)) return false;
        var ft = c.FrameTime ?? set.FrameTime;
        var frame1 = frameOverride >= 1 ? Math.Min(frameOverride, sprite.Frames) : anim.Frame(ft, sprite.Frames) + 1;
        var dir = sprite.Directions > 1 ? FacingMath.ToColumn(facing, sprite.Directions) : 0;
        var pos = ArtScale.RoundToTarget(foot, _scale);
        return Art.Source(sprite, handle, dir, frame1, out page, out src, out dest, pos, scale);
    }

    /// <param name="footY">발 y(월드 px — 실시간 3D 배경 시험판: 방 메시와 깊이로 가림). NaN 이면 그림 아래끝.</param>
    private void DrawUnit(SpriteBatch batch, Texture2D tex, RectI src, RectF dest, Rgb tint, float alpha, float footY = float.NaN) =>
        BatchX.Blit(batch, tex, dest, new Rectangle(src.X0, src.Y0, src.Width, src.Height), tint.ToXna(alpha),
                    _room is null ? 0f : Math.Clamp((float.IsNaN(footY) ? dest.Y1 : footY) / 4096f, 1e-5f, 1f));

    /// <summary>발밑에 자체 광원을 내는 불 주문은 공통 시전 광원과 중복하지 않는다.</summary>
    private static WeaponDef? ModernFireSpell(Hero hero)
    {
        var spell = hero.SpellCastSlot is >= 0 and < WeaponSlots.SlotCount ? hero.Weapons[hero.SpellCastSlot].Def : hero.CastAnimSpell;
        return spell?.Element == Element.Fire && (hero.SpellCast > 0f || hero.Anim.Clip == spell.CastClip) ? spell : null;
    }

    private static bool HasCastLight(Hero hero) =>
        ModernFireSpell(hero) is not null || LightningCastArt.Active(hero) || Particles.CastElement(hero) == Element.Cold;

    /// <summary>주인공을 그릴 자세(클립·시계·방향·알파·단계 프레임 — 0 이면 시계대로). 포탈에서 나타나기 전이면 null.</summary>
    private (ClipKind Clip, AnimClock Anim, Vector2 Facing, float Alpha, int Frame)? HeroPose(World w, SpriteSetDef set)
    {
        var hero = w.Hero;
        var (clip, anim, facing, alpha) = (hero.Anim.Clip, hero.Anim, HeroCast.Toward(w), 1f);
        if (_emerge is { } em)
        {
            if (em.Alpha <= 0.01f) return null;   // 포탈이 열리는 동안은 아직 없음
            alpha = em.Alpha;
            facing = EmergeFacing;                 // 나타날 때부터 화면 앞쪽을 봄
            if (em.WalkTime >= 0f)
            {
                clip = ClipKind.Walk;              // 포탈에서 화면 앞쪽으로 걸어 나옴
                anim = new AnimClock { Clip = ClipKind.Walk, Time = em.WalkTime * EmergeWalkRate, Rate = 1f, Loop = true };
            }
        }
        // 걸어 나온 뒤 판의 시작 방향(방 시작 자리 방향 — 뒤쪽일 수 있음)으로 몸을 틀지 않는다(2026-12-03 사용자 "뒤로 트는 건 빼자"):
        // 처음 조작으로 방향이 바뀌거나 서 있기가 아닌 동작을 할 때까지 앞쪽을 본 채로 그린다(그리기만 — 판의 방향은 그대로)
        else if (_arrivalTick >= 0 && clip == ClipKind.Idle && hero.Facing == _arrivalFacing) facing = EmergeFacing;
        // 시전 중 바라본 쪽(발사 프레임 보장이 씀 — 쏜 틱에 바로 걸으면 판의 방향은 이미 걷는 쪽이다)
        (_castFacing, _castFired) = HeroCast.Look(hero, HeroCast.Toward(w), clip, anim.Done, (_castFacing, _castFired));
        if (set.Clips.Channel is not null && HeroCast.Opening(hero) is { } along)
        {
            _castFacing = along;
            return (ClipKind.Channel, new AnimClock { Clip = ClipKind.Channel, Rate = 1f, Loop = true }, _castFacing, alpha, 0);
        }
        // 발사 프레임 보장(2026-12-03): 쏜 직후 바로 걸어도 단계 시전 그림의 발사 프레임을 ReleaseHold 초 보인다(그리기만 — 판은 이미 걷기).
        // 방향은 시전 때 그대로 — 걷는 쪽으로 그리면 발사 자세가 번개·탄과 딴 데를 겨눴다(2026-12-03 번개 지팡이 끝 캡처)
        if (clip is ClipKind.Walk or ClipKind.Run or ClipKind.Idle && _emerge is null && hero.CastReleaseTick >= 0 && hero.CastAnimSpell is { } spell
            && (w.Tick - hero.CastReleaseTick + _alphaInterp) * World.Dt < ReleaseHold
            && set.Clips.Get(spell.CastClip) is { Phases: { IsCast: true } held })
            return (spell.CastClip, anim, _castFacing, alpha, held.Release!.Value);
        // 채널 주문을 서서 쏘는 중(2026-12-03 지팡이 주인공): 판은 그 주문의 시전 클립을 되풀이하고 있다 — 묶음에 채널 그림이 있으면 그것을 같은 시계로 되풀이
        if (hero.ChannelSlot >= 0 && anim.Loop && clip is ClipKind.CastFire or ClipKind.CastLightning or ClipKind.CastMagic && set.Clips.Channel is not null)
            return (ClipKind.Channel, anim with { Clip = ClipKind.Channel }, facing, alpha, 0);
        // 단계 시전 그림(2026-12-03 지팡이 주인공): 시뮬레이션이 센 시전 시작부터의 시간·발사 시각으로 프레임을 고른다(ClipPhases)
        var frame = set.Clips.Get(clip) is { Phases: { } phases } phased
            ? phases.Frame(anim.Time, hero.SpellCastTotal, phased.FrameTime ?? set.FrameTime, anim.Loop) : 0;
        return (clip, anim, facing, alpha, frame);
    }

    /// <summary>발사 프레임을 적어도 이만큼 보인다(초) — 쏘자마자 걸으면 발사 자세가 한 번도 안 보였다.</summary>
    private const float ReleaseHold = HeroResponse.ReleaseHold;
    /// <summary>마지막으로 시전하던 때 바라본 쪽(그리기만 — 발사 프레임 보장).</summary>
    private Vector2 _castFacing = new(0f, 1f);
    private int _castFired = -1;      // 그때 마지막으로 쏜 틱

    // 광원과 본체가 같은 칸을 읽어야 지팡이 보석과 주문 시작점이 분리되지 않는다.
    private (SpriteDef Sprite, SpriteHandle Handle, int Dir, int Frame, Vector2 Facing, float Alpha, int Hit, float HitShare, HeroCast.Shot? Cast)? HeroFrame(World w)
    {
        if (_heroSet is not { } set || HeroPose(w, set) is not { } pose) return null;
        int hit = 0;
        float hitShare = 0f;
        HeroCast.Shot? cast = null;
        if (_emerge is null && set.Clips.Dash?.Sprite.Id == "staff_dash")
        {
            float tick = w.Tick + _alphaInterp;
            HeroResponse? response, action;
            if (_liveHero is not null)
            {
                // 3D 몸은 나서고 돌아서고 쏘는 장을 따로 갖고 있어 사이 그림 대신 동작의 시계를 그대로 넘긴다
                var chosen = HeroBlend.Choose(w.Hero, pose.Clip, pose.Facing, tick, _castFacing);
                (response, action) = (chosen.Extra, null);
                (pose.Facing, hit, hitShare, cast) = (chosen.Facing, chosen.Hit, chosen.Share, chosen.Cast);
            }
            else
            {
                response = HeroResponse.Sample(w.Hero, tick, _castFacing);
                action = HeroAction.Sample(w.Hero, pose.Clip, pose.Frame, pose.Facing, tick, response);
            }
            if ((action ?? response) is { } pick
                && w.Defs.Sprites.TryGet(action.HasValue ? HeroAction.Sprite : HeroResponse.Sprite, out var extra)
                && Art.TryGetSprite(extra, "", out var sheet))
                return (extra, sheet, FacingMath.ToColumn(pick.Facing, extra.Directions), pick.Frame, pick.Facing, pose.Alpha, hit, hitShare, cast);
        }

        var c = set.Clips.Get(pose.Clip) ?? set.Clips.Idle ?? set.Clips.Walk;
        if (c is null || !c.Sprite.IsBound || !Art.TryGetSprite(c.Sprite.Def, "", out var handle)) return null;
        var sprite = c.Sprite.Def;
        var frame = pose.Frame >= 1 ? Math.Min(pose.Frame, sprite.Frames) : pose.Anim.Frame(c.FrameTime ?? set.FrameTime, sprite.Frames) + 1;
        var dir = sprite.Directions > 1 ? FacingMath.ToColumn(pose.Facing, sprite.Directions) : 0;
        return (sprite, handle, dir, frame, pose.Facing, pose.Alpha, hit, hitShare, cast);
    }

    private Vector2? HeroTip(World w, Vector2 heroDraw)
    {
        if (w.Hero.Dead || HeroFrame(w) is not { } f) return null;
        if (_liveHero?.Tip(f.Sprite.Action, f.Dir, f.Frame, HeroBlade.Sample(w.Hero, _alphaInterp, (_frame.StageTick + _alphaInterp) * World.Dt)) is not { } tip && (f.Handle.Action is not { } action || !action.TryTip(f.Dir, f.Frame, out tip))) return null;
        return heroDraw + tip - new Vector2(0f, _frame.HeroLift);
    }

    /// <summary>그 자리의 걷는 면 높이(월드 px). 평평한 방은 0.</summary>
    private float LiftAt(World w, Vector2 pos)
    {
        if (!RoomDrawable || w.Arena is not { } grid || Art.RoomFor(w.Map) is not { } room) return 0f;
        var tile = grid.Iso.ToTile(pos);
        return (room.Walk?.At(tile) ?? room.Door?.Lift(tile.Tx, tile.Ty) ?? 0f) * RoomHeightMap.ZPx;
    }

    private void DrawHero(SpriteBatch batch, WorldFrame f)
    {
        var w = f.World;
        var hero = w.Hero;
        if (_heroSet is not { } set || HeroFrame(w) is not { } pose) return;
        HeroDrawFacing = pose.Facing;
        var alpha = pose.Alpha;
        var h = pose.Handle;
        if (!Art.Source(pose.Sprite, h, pose.Dir, pose.Frame, out var page, out var src, out var dest,
            ArtScale.RoundToTarget(f.HeroDraw - new Vector2(0f, f.HeroLift), _scale), 1f)) return;
        var tex = h.Pages[page];
        _liveHero?.Apply(ArtScale.RoundToTarget(f.HeroDraw - new Vector2(0f, f.HeroLift), _scale), ref tex, ref src, ref dest);
        if (alpha > 0.25f)
        {
            // 망토·지팡이 동작용 여백이 큰 그림 칸 대신 발과 몸 높이로 가림을 잰다.
            var foot = f.HeroDraw - f.Camera - new Vector2(0, f.HeroLift);
            var reach = set.BodyHeight * .6f;
            HeroScreenBounds = new RectF(foot.X - reach, foot.Y - set.BodyHeight - 8, foot.X + reach, foot.Y + 10);
            VisibleBodies.Add(HeroScreenBounds.Value);
        }
        if (hero.DashTime > 0f && !hero.Dead)
        {
            var stride = hero.Pos - hero.PrevPos;
            var opacity = MathF.Min(1f, stride.Length() / 8f);
            for (var i = 3; i >= 1; i--)
            {
                var offset = stride * (i * 0.72f);
                var trail = new RectF(dest.X0 - offset.X, dest.Y0 - offset.Y, dest.X1 - offset.X, dest.Y1 - offset.Y);
                DrawUnit(batch, tex, src, trail, Rgb.White, alpha * opacity * (4 - i) * 0.045f, f.HeroDraw.Y);
            }
        }
        DrawUnit(batch, tex, src, dest, Rgb.White, alpha, f.HeroDraw.Y);
        if (alpha >= 1f)
        {
            if (!hero.Dead) _heroSprite = (tex, src, dest);
            // 나타나는 중(반투명)에는 테두리·가림 버퍼·윤곽을 빼 포탈 막이 몸 위에 덮인다 — "포탈 안에 있다"
            _rim?.Add(tex, new Rectangle(src.X0, src.Y0, src.Width, src.Height), dest, f.HeroDraw, 1f, hero: !hero.Dead);
            _shaderLight?.AddGround(tex, new Rectangle(src.X0, src.Y0, src.Width, src.Height), dest, f.HeroDraw.Y, normal: _liveHero?.Relief, unit: true, hero: true);
            if (_arena is not null)
                _outlines.Add(tex, new Rectangle(src.X0, src.Y0, src.Width, src.Height), dest, DrawOrder.UnitSortY(_arena.Table, _arena.Iso, f.HeroDraw), f.HeroDraw.Y, f.View, UnitOutlines.Kind.Hero,
                              hero.Dead ? 0f : (_room?.Sky?.Valley is not null ? 29f : UnitOutlines.HeroClear) + f.HeroLift);
        }
        var shape = new ShapeDraw(tex, new Rectangle(src.X0, src.Y0, src.Width, src.Height), dest, f.HeroDraw, alpha, Forced: true, MinLight: !FrontWallCovers(dest), FogShape: false, Caster: !hero.Dead) { Lift = f.HeroLift };
        f.Shapes.Add(shape);
        if (!hero.Dead && _room?.Sky?.Valley is not null && _liveHero is { Shown: true } walker && _lightTex is { } blot && _shaderLight is { } shadows)
        {
            var (right, left) = walker.Feet;
            void Contact(LiveHero.Footing foot)
            {
                if (foot.Weight <= 0f) return;
                shadows.AddDrop(blot, foot.Ground, new Vector2(12f, 5f), .64f * foot.Weight * alpha);
                shadows.AddDrop(blot, foot.Ground, new Vector2(7f, 2.7f), .62f * foot.Weight * alpha);
            }
            Contact(right);
            Contact(left);
        }
        else if (!hero.Dead) ForestContact(f.HeroDraw - new Vector2(0, f.HeroLift), 17f, alpha);
        if (_emerge is { Glow: > 0.01f } glowing)
        {
            // 포탈 빛을 두르고 나와 걸으며 식음
            _glows.Add(new GlowDraw(tex, src, dest, BlinkGlow, glowing.Glow * EmergeGlowAlpha));
            if (_lightTex is { } emergeLight)
            {
                var c = f.HeroDraw + new Vector2(0f, -set.BodyHeight * CastHaloRise);
                var half = set.BodyHeight * CastHaloRise;
                _additive.Add(new GlowDraw(emergeLight, new RectI(0, 0, emergeLight.Width, emergeLight.Height), new RectF(c.X - half, c.Y - half, c.X + half, c.Y + half), BlinkGlow, glowing.Glow * 0.5f));
            }
            return;
        }
        CastFrost(f, tex, src, dest);
        // 키 주문 시전(2026-11-15 사용자 결정 "강한 상위 마법일수록 모션이 크게"): 시전이 끝나 갈수록 몸 덧칠·둘레 빛이 차오르고,
        // 둘레 빛의 최대 크기는 시전 시간(센 주문일수록 김)에 비례 — 원소 색(불 주황·번개 파랑·그 밖 보라)
        if (!hero.Dead && hero.SpellCast > 0f && hero.SpellCastTotal > 0f)
        {
            var (color, p, size) = CastGlow(hero);
            var focusedCast = HasCastLight(hero);
            if (!focusedCast) _glows.Add(new GlowDraw(tex, src, dest, color, 0.08f + 0.2f * p));
            if (!focusedCast && _lightTex is { } light)
            {
                // 2026-11-29 사용자 "그림자가 발끝과 떨어져 공중부양한 느낌": 이 덧칠은 빛·그림자를 곱한 뒤 더해져 발 둘레 바닥의 등불 그림자를 지웠다 —
                // 가슴께에 두고 반경을 몸 높이 안으로 줄여 발·바닥에 닿지 않게(바닥은 시전 점 빛이 그림자와 함께 비춘다)
                var body = set.BodyHeight;
                var c = f.HeroTip ?? f.HeroDraw + new Vector2(0f, -body * CastHaloRise);   // 지팡이 끝이 있으면 거기서(2026-12-03)
                var half = MathF.Min(size * (0.45f + 0.55f * p), body * CastHaloRise);
                _additive.Add(new GlowDraw(light, new RectI(0, 0, light.Width, light.Height), new RectF(c.X - half, c.Y - half, c.X + half, c.Y + half), color, 0.2f + 0.35f * p));
            }
        }
        else if (hero.HitFlashTime > 0f) _glows.Add(new GlowDraw(tex, src, dest, HitTint, 0.25f * HitFade(hero.HitFlashTime)));
        // 수호자 보호막(2026-11-15): 금빛 덧칠
        // 사이클론 아머(2026-12-04)도 같은 막(Hero.Shield)이지만 금빛 대신 바람 띠(DrawLayer7)로 그린다
        else if (!hero.Dead && hero.Shield > 0f && !Core.Sim.Weapons.WardPattern.Active(hero)) _glows.Add(new GlowDraw(tex, src, dest, ShieldTint, 0.4f));
        else if (!hero.Dead && hero.GrabTime > 0f)
            _glows.Add(new GlowDraw(tex, src, dest, new Rgb(207, 99, 54), .48f * MathF.Min(1f, hero.GrabTime * 4)));
        // 냉기 둔화(2026-11-14, 기획 9.3): 둔화 동안 몸에 하늘색 덧칠 + 둘레 빛(붉은 옷 위에서도 보이게)
        else if (!hero.Dead && hero.ChillTime > 0f && f.World.Defs.Rules.Hero?.Chill is { } chill)
        {
            _glows.Add(new GlowDraw(tex, src, dest, chill.Tint, ChillGlowAlpha));
            if (_lightTex is { } light)
            {
                // 시전 빛과 같이 가슴께·몸 높이 안(2026-11-29 — 발 둘레 바닥의 등불 그림자를 지우지 않게)
                var c = f.HeroDraw + new Vector2(0f, -set.BodyHeight * CastHaloRise);
                var half = set.BodyHeight * CastHaloRise;
                _additive.Add(new GlowDraw(light, new RectI(0, 0, light.Width, light.Height), new RectF(c.X - half, c.Y - half, c.X + half, c.Y + half), chill.Tint, ChillGlowAlpha));
            }
        }
        // 앰플리파이 데미지(2026-11-18 "저주받은" 우두머리에게 맞음): 머리 위 디아2 저주 그림(적 저주와 같은 그림), 끝나기 1초 전부터 흐려짐 — 덧칠 사슬과 따로
        if (!hero.Dead && hero.AmplifyTime > 0f && f.World.Defs.Effects.TryGet("fx_curse_amplify", out var amp))
        {
            var start = _glows.Count;
            CollectEffect(amp, (f.StageTick - hero.AmplifyTick) * World.Dt, f.HeroDraw, amp.Scale ?? 1f, amp.Tint, Vector2.Zero, 0, _glows);
            for (var i = start; i < _glows.Count; i++) _glows[i] = _glows[i] with { Alpha = _glows[i].Alpha * MathF.Min(1f, hero.AmplifyTime) };
        }
    }

    private const float ChillGlowAlpha = 0.45f;

    /// <summary>포탈 입장 연출의 푸른빛.</summary>
    private static readonly Rgb BlinkGlow = new(150, 190, 255);

    /// <summary>띄우기 높이(월드 px — 몸 크기 비례). 떠 있는 시간 동안 반 사인으로 떴다 내려온다(뜬 순간·땅에 닿는 순간이 빠름).</summary>
    // 방금 무거운 한 방에 밀린 보스. 없으면 걷을 것도 없다
    private static Clearing Struck(World world, float interpolation)
    {
        foreach (var e in world.Enemies.Items)
            if (e.FlinchHeavy && e.IsAlive && !e.Removed && e.Def.Rank != DefRank.Normal && (world.Tick - e.FlinchTick) * World.Dt < Clearing.StruckEnd)
                return Clearing.Struck(e.Pos, e.CurrentSprites.BodyHeight * e.Def.Scale, (world.Tick - e.FlinchTick + interpolation) * World.Dt);
        return default;
    }

    private float LiftOffset(Enemy e)
    {
        if (e.LiftTime <= 0f || e.LiftTotal <= 0f) return 0f;
        var k = Math.Clamp(1f - (e.LiftTime - _alphaInterp * World.Dt) / e.LiftTotal, 0f, 1f);
        return LiftHeight * e.Def.Scale * MathF.Sin(MathF.PI * k);
    }

    /// <summary>띄우기 최고 높이(월드 px, 몸 크기 1 기준).</summary>
    private const float LiftHeight = 30f;

    // 같은 종 안에서만 색을 조금 달리한다. 정예 표식·보스·빙결의 고유색은 유지한다.
    // 무덤지기의 몸에 딸린 것: 던지는 갈고리와 사슬, 삽날과 해골에 옮겨붙은 불
    private void DrawGrave(SpriteBatch batch, WorldFrame f, Enemy e, Vector2 draw, float alpha)
    {
        if (Art.Store.Load(GraveHookArt.File) is { } chain) GraveHookArt.Draw(batch, chain, f, e, draw, alpha, _alphaInterp, _grave!, _room is not null);
        if (_volumeFire is null || alpha < .5f || _grave!.Burning(e.Id.Key) is not { } fire) return;
        float seed = StableHash.ToUnit(StableHash.Of(e.Id.Key, 53u));
        if (fire.Skull > 0f && _grave.Skull(e.Id.Key, e.Def.Scale) is { } skull) Burn(skull, 34f, fire.Skull, seed, rise: 14f);   // 얼굴을 가리지 않게 정수리에서 핀다
        if (fire.Blade > 0f && _grave.Shovel(e.Id.Key, e.Def.Scale) is { } blade) Burn(blade, 25f, fire.Blade * 1.1f, 1f - seed);

        void Burn(GraveFleshArt.Spot spot, float size, float power, float mark, float rise = -4f) =>
            _volumeFire.AddShovel(draw + spot.At - new Vector2(0f, rise * e.Def.Scale), draw.Y + spot.At.Y + spot.Lift + 3f, size * e.Def.Scale, power, fire.Alarm, mark);
    }

    // 몸에 가린 등불도 둘레의 먼지를 붉게 물들인다. 몸보다 먼저 그려 어느 방향에서나 실루엣 뒤로 비친다. 치기 직전과 등불이 깨지는 순간에만 보인다.
    private void GraveHaze(SpriteBatch batch, Primitives prim, Enemy e, Vector2 draw, float alpha)
    {
        if (_grave?.Light(e.Id.Key, e.Def.Scale) is not { } ember) return;
        ref readonly var a = ref e.Action;
        float since = Gravedigger.Acting(e, out var stage) && stage == Gravedigger.Burst ? a.T - (1f - _alphaInterp) * World.Dt - Gravedigger.LampBreaks : -1f;
        float flash = since is >= 0f and < .3f ? MathF.Pow(1f - since / .3f, 1.6f) : 0f, power = MathF.Max(ember.Alarm * (Gravedigger.Slot(e).Limp ? .5f : 1f), flash) * alpha;
        if (power < .02f) return;
        var color = flash > ember.Alarm ? new Color(255, 150, 70, 0) : new Color(255, 44, 16, 0);
        float depth = _room is null ? 0f : Math.Clamp((draw.Y - 1f) / 4096f, 1e-5f, 1f), size = 1f + .5f * flash;
        Glow(draw + ember.At, new Vector2(150f, 132f) * (e.Def.Scale * size), .48f);
        Glow(draw + new Vector2(ember.At.X * .6f, 0f), new Vector2(176f, 84f) * (e.Def.Scale * size), .42f);

        void Glow(Vector2 at, Vector2 wide, float k) =>
            batch.Draw(prim.Light, at.ToXna(), null, color * (k * power), 0f, new XnaVector2(prim.Light.Width, prim.Light.Height) * .5f, new XnaVector2(wide.X / prim.Light.Width, wide.Y / prim.Light.Height), SpriteEffects.None, depth);
    }

    // 해골 대장의 몸에 딸린 것: 부하를 끄는 사슬과, 다음 타격을 알리는 붉은 빛. 빛은 몸보다 먼저 그려 어느 방향에서나 둘레로 비친다.
    private void CaptainGear(SpriteBatch batch, Primitives prim, WorldFrame f, Enemy e, Vector2 draw, float aloft, float alpha, bool front)
    {
        if (!front && _captain!.Call(e.Id.Key, e.Def.Scale) is { } call)
        {
            float depth = _room is null ? 0f : Math.Clamp((draw.Y - 1f) / 4096f, 1e-5f, 1f);
            var up = new Vector2(0f, aloft);
            Glow(draw + call.Mouth.At - up, new Vector2(44f, 38f), .6f * call.Power);
            if (call.Roll is { } roll) Glow(draw + roll.At - up, new Vector2(66f, 58f), .34f * call.Power);

            void Glow(Vector2 at, Vector2 wide, float k) =>
                batch.Draw(prim.Light, at.ToXna(), null, new Color(255, 40, 14, 0) * (k * alpha), 0f, new XnaVector2(prim.Light.Width, prim.Light.Height) * .5f,
                    new XnaVector2(wide.X * e.Def.Scale / prim.Light.Width, wide.Y * e.Def.Scale / prim.Light.Height), SpriteEffects.None, depth);
        }
        if (Art.Store.Load(GraveHookArt.File) is { } chain) _captainWake.DrawChains(batch, chain, f, e, draw, aloft, alpha, _alphaInterp, _captain!, front, _room is not null);
    }

    private static Rgb MonsterTint(Enemy e)
    {
        var def = e.Def;
        if (e.Rank != EnemyRank.Normal || def.Rank is DefRank.Miniboss or DefRank.Boss) return def.Tint;
        var wear = ShaderLight.Wear(e);
        var tint = def.Id switch
        {
            "zombie" or "ghoul" => Lerp(new Rgb(255, 233, 217), new Rgb(188, 216, 179), wear),
            "skeleton" or "skeleton_archer" => Lerp(new Rgb(232, 243, 255), new Rgb(249, 211, 164), wear),
            "skeleton_captain" => Lerp(new Rgb(216, 236, 255), new Rgb(235, 181, 143), wear),
            "mourning_bride" => Lerp(new Rgb(213, 245, 242), new Rgb(244, 216, 255), wear),
            "burning_dead" => Lerp(Rgb.White, new Rgb(218, 182, 155), wear),
            _ => Rgb.White,
        };
        return Mul(def.Tint, tint);
    }

    private void DrawBride(SpriteBatch batch, WorldFrame f, Enemy e, Texture2D tex, RectI src, RectF dest, Rgb tint, float alpha, Vector2 foot)
    {
        // 실제 지나온 위치에만 짧은 잔상을 남긴다. 벽 뒤의 잔상도 각 위치의 깊이로 가린다.
        foreach (var echo in Fx.BrideEchoes)
        {
            if (echo.Id != e.Id) continue;
            var offset = echo.Pos - foot;
            var distance = offset.Length();
            if (distance is < 1f or > 36f) continue;
            var t = Math.Clamp((f.StageTick + _alphaInterp - echo.Tick) / 21f, 0f, 1f);
            var trail = new RectF(dest.X0 + offset.X, dest.Y0 + offset.Y, dest.X1 + offset.X, dest.Y1 + offset.Y);
            DrawUnit(batch, tex, src, trail, new Rgb(127, 203, 202), alpha * 0.16f * (1f - t) * Math.Min(1f, distance / 5f), echo.Pos.Y);
        }
        // 수의와 머리카락을 세로 결로 나눠 흩고 착지 때 역순으로 모은다.
        float dissolve = OssuarySkillArt.Veil(e, f.World.Tick);
        if (dissolve > 0f)
        {
            var sx = dest.Width / src.Width;
            int stride = Math.Max(1, (int)MathF.Round(1.6f / sx));
            for (var x = 0; x < src.Width; x += stride)
            {
                int end = Math.Min(src.Width, x + stride);
                var phase = (x / stride) * 2.4f;
                var drift = dissolve * (1.1f + .5f * MathF.Sin(phase));
                var dx = (x * sx - dest.Width * .5f) * drift + 7 * drift * MathF.Sin(phase + dissolve * 4);
                var dy = drift * (14 + 10 * MathF.Cos(phase * 2));
                DrawUnit(batch, tex, new RectI(src.X0 + x, src.Y0, src.X0 + end, src.Y1),
                    new RectF(dest.X0 + x * sx + dx, dest.Y0 - dy, dest.X0 + end * sx + dx, dest.Y1 - dy),
                    Lerp(tint, new Rgb(156, 212, 201), dissolve), alpha, foot.Y);
            }
            return;
        }
        var sy = dest.Height / src.Height;
        var row = src.Y0;
        var y = dest.Y0;
        var hem = foot.Y - 33f * e.Def.Scale;
        var step = Math.Max(1, (int)MathF.Round(2f / sy));
        while (row < src.Y1)
        {
            var next = Math.Min(src.Y1, row + Math.Max(step, (int)((hem - y) / sy)));
            var bottom = dest.Y0 + (next - src.Y0) * sy;
            var fade = Math.Clamp((foot.Y - (y + bottom) * 0.5f) / (foot.Y - hem), 0f, 1f);
            DrawUnit(batch, tex, new RectI(src.X0, row, src.X1, next), new RectF(dest.X0, y, dest.X1, bottom),
                tint, alpha * (0.12f + 0.88f * fade * fade * (3f - 2f * fade)), foot.Y);
            row = next;
            y = bottom;
        }
    }

    private static readonly Rgb EggGlow = new(255, 150, 42);

    /// <summary>알이나 틈에서 나오는 벌레가 지금 있는 바닥 자리와 높이. 아직 몸속이나 땅속이면 false. 3D 그림을 못 쓰면 떨어지거나 머리가 나온 뒤부터 보인다.</summary>
    private bool EggAt(World w, Enemy e, ref Vector2 ground, ref float lift) =>
        _larva is { } larva && e.Def.Id == LarvaArt.EnemyId ? larva.Place(e, ref ground, ref lift) : w.Tick >= (e.InEgg ? e.Egg.LandTick : e.Crawl.StartTick);

    private void DrawEnemy(SpriteBatch batch, WorldFrame f, Enemy e, Primitives prim)
    {
        var w = f.World;
        var firstGlow = _glows.Count;
        var draw = Vector2.Lerp(e.PrevPos, e.Pos, _alphaInterp);
        var eggLift = 0f;
        if ((e.InEgg || e.Crawling) && !EggAt(w, e, ref draw, ref eggLift)) return;
        var fogA = f.Fog ? FogMath.EnemyAlpha(w, e, f.StageTick, f.HeroDraw, draw) : 1f;
        // 대장이 보이면 사슬에 묶인 부하도 보인다. 등 뒤로 모으는 부하가 어둠에 묻히면 메치기를 읽을 수 없다.
        if (f.Fog && Captain.IsThrall(e) && Captain.Master(w, e) is { } holder) fogA = MathF.Max(fogA, FogMath.EnemyAlpha(w, holder, f.StageTick, f.HeroDraw, holder.Pos));
        // 반대로 메쳐진 부하가 보이면 대장도 보인다. 부하의 자세와 사슬을 대장 쪽에서 셈하므로 대장이 어둠에 들면 함께 굳는다.
        if (f.Fog && Captain.Is(e))
            foreach (var id in Captain.Slot(e).Men)
                if (w.Enemies.TryGet(id, out var man) && man.Aloft > 0f) fogA = MathF.Max(fogA, FogMath.EnemyAlpha(w, man, f.StageTick, f.HeroDraw, man.Pos));
        if (fogA <= 0f) { _enemiesHidden++; return; }
        var def = e.Def;
        var a = fogA * Math.Clamp(e.Visual.AlphaMul, 0f, 1f);
        // 띄우기(2026-12-07 바람 CC): 몸 그림만 위로(빠르게 떴다 떨어짐 — 반 사인), 깊이 순서·발 그림자·잔불은 땅 자리 그대로
        var charge = GhoulChargeArt.Sample(e);
        var bossPattern = e.Action.Active && def.Rank != DefRank.Normal ? BossWarningArt.Current(e, includeRecovery: true) : null;
        if (e.IsAlive && e.Action.Active && e.Kit.Part(e.PhaseIdx, e.Action.PartIndex) is ChaseMelee { Combo: true })
            _graveSweep.AddAxe(batch.GraphicsDevice, f, e, draw, a, _alphaInterp);
        else if (e.IsAlive && e.Action.Active && e.Anim.Clip == ClipKind.Attack &&
            e.Kit.Part(e.PhaseIdx, e.Action.PartIndex) is ChaseMelee { Maul: null, HalfArc: > 0 } melee)
            _graveSweep.Add(batch.GraphicsDevice, f, e, draw, a, _alphaInterp, melee: melee);
        else if (PilgrimArt.Is(def) && Pilgrim.Strikes(e) && (PilgrimMove)e.Action.Stage == PilgrimMove.Swing)
            _graveSweep.AddStaff(f, batch.GraphicsDevice, e, draw, a, _alphaInterp);
        else if (def.Id == GateKnight.Id)
            _graveSweep.Knight.Follow(f, e, draw, a, _alphaInterp);
        else if (e.IsAlive && _grave is not null && Gravedigger.Is(e))
            _graveDirt.Follow(f, e, draw, a, _alphaInterp, _grave, _graveSweep.Slash);
        var isella = def.Id == IsellaFleshArt.Boss;
        var captain = _captain is not null && Captain.Is(e);
        var warned = bossPattern?.Def.Telegraph?.Time ?? 0f;
        var aloft = def.Id == "rotfeast" ? MordenBody.Height(e) : isella ? IsellaBody.Height(e, warned) :
            captain && Captain.Acting(e, out _) ? CaptainBody.Aloft(e.Action, e.Action.T - (1f - _alphaInterp) * World.Dt) * def.Scale : _captainWake.Air(e) * def.Scale;
        if (captain && e.IsAlive) _captainWake.Follow(f, e, draw, aloft, a, _alphaInterp, _captain!.Rig, _graveSweep, _graveDirt);
        if (isella) a *= IsellaBody.Solid(e, warned);
        var lifted = draw - new Vector2(0f, LiftOffset(e) + charge.Height * def.Scale + eggLift + aloft);
        var master = _captain is not null && e.IsAlive && Captain.IsThrall(e) ? Captain.Master(w, e) : null;
        // 사슬이 팽팽해지는 순간 턱부터 대장 쪽으로 채인다.
        if (master is not null && aloft <= 0f) lifted += MathX.NormalizeOr(master.Pos - e.Pos, Vector2.Zero) * (5f * CaptainWake.Snap(Captain.Slot(master), (f.StageTick + _alphaInterp) * World.Dt));
        if (e.IsAlive && e.Action.Active && bossPattern is { } snipe && BossWarningArt.Drawing(new(w, e), snipe, out var pull))
            _enemyMagic.AddDrawn(e, draw, e.Action.Dir, pull, w.Tick - 1);
        if (def.Id == "skeleton_archer" && e.Action.Active && e.Kit.Part(e.PhaseIdx, e.Action.PartIndex) is Knife)
            lifted += e.Action.Dir * (7f * OssuarySkillArt.Thrust(e.Action.T));
        var clip = charge.Frame > 0 ? ClipKind.Dash : e.Anim.Clip;
        var facing = charge.Frame > 0 ? e.Action.Dir : e.Facing;
        var frame = charge.Frame;
        if (def.Id == "skeleton_captain" && e.Action.Active && e.Kit.Part(e.PhaseIdx, e.Action.PartIndex) is Rally)
        {
            clip = ClipKind.Attack;
            frame = OssuaryPose.RallyFrame(e.Action.T);
            facing = e.Action.Dir;
        }
        if (e.Order.Kind == Core.Sim.Enemies.OrderKind.Rush && !e.Action.Active &&
            (e.Order.UntilTick - w.Tick) * World.Dt > .57f)
        {
            // 해골과 방패병의 12장 베기 중 도끼를 치켜든 자세로 돌격한다.
            clip = ClipKind.Attack;
            frame = 4;
            facing = e.Order.Dir;
        }
        // 사슬에 끌리는 부하는 쓰러지는 그림으로 엎드리고, 메쳐진 부하는 도끼를 든 그림으로 떨어진다.
        var slump = master is not null ? _captainWake.Fallen(e, master) : null;
        if (slump is { } fallen) (clip, frame, facing) = (fallen.Clip, fallen.Frame, fallen.Facing);
        var pilgrim = PilgrimArt.Is(def);
        var stance = pilgrim ? PilgrimArt.Pose(e) : null;
        if (stance is { } held) frame = held.Frame;
        int phaseTick = Fx.RoyalPhase is { } phase && phase.Source == e.Id ? phase.Tick : -1;
        // EndTickSystem이 시계를 옮겼으므로 방금 처리한 발사·피격의 틱을 읽는다.
        var combat = CryptCombatArt.Sample(e, bossPattern, w.Tick - 1, phaseTick);
        // 돌진하는 왕은 꺾기 전에 몸부터 돌아선다. 제동하며 도는 자세는 그대로 둔다.
        if (combat.Sheet == CryptSheet.King && combat.Direction == e.Action.Dir && RoyalRush.TryHeading(w, e, bossPattern, out var heading, out _))
            combat = combat with { Direction = heading };
        var flinch = CryptCombatArt.Flinch(e, w.Tick - 1);
        var crawls = _ghoul is not null && def.Id == GhoulBody.Id;
        // 비틀거린 기록은 다 지난 뒤에도 남아 있으므로, 새로 움찔하면 늘 그쪽을 먼저 그린다.
        if (flinch == default && combat.Sheet == null && e.Beat.Kind is BodyCue.Stagger or BodyCue.Thaw)
            lifted += CryptCombatArt.Recoil(e, w.Tick - 1);
        // 실시간 3D 몸은 발을 두고 상체부터 밀린다. 몸을 그릴 때 이미 기울였다(CryptCombatArt.Lean, GateKnightBody.Jolt).
        else if (combat.Sheet == CryptSheet.Morden && _morden is not null || combat.Sheet == CryptSheet.Isella && _isella is not null || combat.Sheet == CryptSheet.Grave && _grave is not null || captain || crawls) { }
        else if (def.Id == GateKnight.Id) lifted += flinch * .3f;
        else if (def.Rank != DefRank.Normal && flinch.Length() is > CryptCombatArt.FlatPush and var far) lifted += flinch * (CryptCombatArt.FlatPush / far);
        else lifted += flinch;
        if (e.IsAlive && e.Beat.Kind == BodyCue.Thaw && e.FrozenTime <= 0)
            _iceCrystals?.Thaw(draw, (w.Tick - 1 - e.Beat.Tick + _alphaInterp) * World.Dt, def.Scale, a, e.Id.Key);
        if (!UnitFrame(e.CurrentSprites, clip, e.Anim, facing, def.Variant, def.Scale, lifted, out var h, out var page, out var src, out var dest, frame, stance?.Sprite)) return;
        var tex = h.Pages[page];
        var pose = OssuaryPose.Living(e, bossPattern, charge.AirStep);
        var direction = e.Action.Dir;
        var anchor = ArtScale.RoundToTarget(lifted, _scale);
        int cadence = pose < 0 && frame == 0 ? OssuaryCadence.Sample(e, clip) : -1;
        var marks = lifted;
        var floorY = draw.Y;
        Texture2D? relief = null;
        if (combat.Sheet == CryptSheet.Morden)
        {
            _morden?.Apply(e.Id.Key, anchor, def.Scale, ref tex, ref src, ref dest, ref relief);
            pose = combat.Index;
            marks += OssuaryPose.MarkOffset(combat) * def.Scale;
            // 엎드리거나 짚은 손은 발보다 앞에 놓인다. 바닥의 독물이 그 위를 덮지 않게 한다.
            floorY = MathF.Max(floorY, dest.Y1 - 2f);
        }
        else if (combat.Sheet == CryptSheet.Isella)
        {
            _isella?.Apply(e.Id.Key, anchor, def.Scale, ref tex, ref src, ref dest);
            marks += OssuaryPose.MarkOffset(combat) * def.Scale;
        }
        else if (combat.Sheet == CryptSheet.Grave && _grave?.Apply(e.Id.Key, anchor, def.Scale, ref tex, ref src, ref dest) == true)
            pose = -1;
        else if (captain && _captain!.Apply(e.Id.Key, anchor, def.Scale, ref tex, ref src, ref dest))
            pose = -1;
        else if (crawls && _ghoul!.Apply(e.Id.Key, anchor, def.Scale, ref tex, ref src, ref dest))
        {
            pose = -1;
            marks += _ghoul.Chest(e.Id.Key, def.Scale) + new Vector2(0f, OssuarySkillArt.WoundHeight * def.Sprites.Def.BodyHeight * def.Scale);
        }
        else if (combat.Sheet is { } layout && Art.Store.Meta(layout.MetaFile) is { } meta &&
            meta.Actions["combat"].Rect(FacingMath.ToColumn(combat.Direction, 8), combat.Index + 1) is var rect &&
            Art.FloorSheet(layout.Page(rect.Page)) is { } combatSheet)
        {
            OssuaryPose.ApplyCombat(combatSheet, layout, rect, anchor, def.Scale, ref tex, ref src, ref dest);
            marks += OssuaryPose.MarkOffset(combat) * def.Scale;
            if (layout == CryptSheet.Combo)
                _staff.Add(RoyalStaff.Clock(e.Action, bossPattern?.Def.Telegraph?.Time ?? 0f, (1f - _alphaInterp) * World.Dt),
                    combat.Index, combat.Direction, anchor, def.Scale, a, ShockRingArt.Gather(e, _alphaInterp, out _), bossPattern?.Actions is [RoyalCombo { ArcReach: > 0f }]);
        }
        else if (bossPattern is { Def.Id: "judgment" or "last_judgment", Def.Telegraph: { Time: > 0 } slam } &&
            Art.FloorSheet(OssuaryPose.ArkenSlam) is { } atlas)
            OssuaryPose.ApplySlam(atlas, e, slam.Time, ArtScale.RoundToTarget(lifted, _scale), ref tex, ref src, ref dest);
        else if (cadence >= 0)
        {
            if (Art.Store.Peek(cadence < OssuaryCadence.WailStart ? OssuaryPose.Heavy : OssuaryPose.Stride) is { } sheet)
                OssuaryPose.ApplyCadence(sheet, cadence, facing, anchor, def.Scale, ref tex, ref src, ref dest);
        }
        else if (pose >= OssuaryMotion.First)
        {
            if (Art.Store.Peek(OssuaryPose.Motion) is { } motion)
                OssuaryPose.ApplyMotion(motion, pose, direction, anchor, def.Scale, ref tex, ref src, ref dest);
        }
        else if (pose >= 0)
        {
            OssuaryPose.Apply(Art.FloorSheet(OssuaryPose.Troops), pose, direction, anchor, def.Scale, ref tex, ref src, ref dest);
        }
        if (def.Id == LarvaArt.EnemyId && _larva?.Apply(e, anchor, ref tex, ref src, ref dest, out var eggGlow) == true && eggGlow > 0f)
            _glows.Add(new GlowDraw(tex, src, dest, EggGlow, 0.42f * eggGlow * a));
        if (def.Id == "skeleton_king") _arken?.Apply(anchor, ref tex, ref src, ref dest, ref relief);
        GateKnightArt.Soles? soles = null;
        var reaches = false;
        if (def.Id == GateKnight.Id)
        {
            reaches = _knight?.Apply(e, anchor, ref tex, ref src, ref dest, out relief, out soles) == true;
            _knight?.AddSparks(e, _graveSweep.Slash, a, _alphaInterp);
        }
        if (flinch != default && def.Rank == DefRank.Normal && (combat.Sheet != CryptSheet.Grave || _grave is null) && !crawls && !captain)
        {
            // 몸을 쓰는 모든 층이 이 자리를 함께 읽으므로 테두리 빛과 그림자도 같이 움츠러든다.
            float crouch = CryptCombatArt.Crouch(flinch), wide = 1f + .5f * crouch;
            dest = new RectF(anchor.X + (dest.X0 - anchor.X) * wide, anchor.Y + (dest.Y0 - anchor.Y) * (1f - crouch), anchor.X + (dest.X1 - anchor.X) * wide, dest.Y1);
        }
        if (e.Igniting)
        {
            var (wide, high) = IgnitionPose.Shape(e.Visual.Ignition);
            float x = anchor.X + IgnitionPose.Shake(e.Visual.Ignition, w.Tick);
            dest = new RectF(x + (dest.X0 - anchor.X) * wide, anchor.Y + (dest.Y0 - anchor.Y) * high, x + (dest.X1 - anchor.X) * wide, anchor.Y + (dest.Y1 - anchor.Y) * high);
        }
        if (slump is { Glint: > 0f } axe)
        {
            // 곧 벨 부하는 들어 올린 도끼날만 붉게 켠다.
            float per = dest.Width / src.Width, half = 13f * def.Scale;
            var blade = lifted + axe.Axe - new Vector2(dest.X0, dest.Y0);
            int x0 = Math.Clamp((int)((blade.X - half) / per), 0, src.Width), x1 = Math.Clamp((int)((blade.X + half) / per), 0, src.Width),
                y0 = Math.Clamp((int)((blade.Y - half) / per), 0, src.Height), y1 = Math.Clamp((int)((blade.Y + half) / per), 0, src.Height);
            if (x1 > x0 && y1 > y0)
            {
                var part = new GlowDraw(tex, new RectI(src.X0 + x0, src.Y0 + y0, src.X0 + x1, src.Y0 + y1), new RectF(dest.X0 + x0 * per, dest.Y0 + y0 * per, dest.X0 + x1 * per, dest.Y0 + y1 * per), new Rgb(255, 62, 34), axe.Glint * a);
                _overs.Add(part with { Color = new Rgb(214, 96, 70) });          // 셋이 겹쳐 떨어져도 곧 벨 도끼는 다른 몸 위로 보인다
                for (int n = 0; n < 2; n++) _glows.Add(part);
            }
        }
        // 여덟 방향으로 그려진 엎드린 몸을 사슬이 당기는 쪽에 마저 맞춘다. 돌린 그림을 몸의 모든 층이 함께 쓴다.
        if (slump is { Turn: not 0f } low) _captain!.Swing(e.Id.Key, lifted + low.Jaw, low.Turn, ref tex, ref src, ref dest);
        if (slump is { Lit: > 0f } flying) _glows.Add(new GlowDraw(tex, src, dest, new Rgb(255, 214, 176), flying.Lit * a));      // 공중의 몸은 바닥의 그늘에 묻히지 않는다
        _enemiesDrawn++;
        // 냉기 몸 물들이기(2026-11-19 — 가산 덧칠만으로는 하얀 해골이 하얗게 날아가 얼어 보이지 않았다): 언 적은 몸 색 × 짙은 푸름, 둔화는 비율만큼 옅은 푸름
        var bodyTint = MonsterTint(e);
        if (e.FrozenTime > 0f) bodyTint = Mul(bodyTint, FrozenBody);
        else if (e.SlowTime > 0f) bodyTint = Mul(bodyTint, Lerp(Rgb.White, SlowBody, Math.Clamp(0.4f + e.SlowPct, 0.6f, 1f)));
        if (e.Igniting) bodyTint = Mul(bodyTint, Lerp(Rgb.White, IgnitionChar, IgnitionPose.Char(e.Visual.Ignition)));
        // 광란에 든 이셀라의 불은 무기와 눈으로 옮겨 간다(CinderArt.Arm). 몸은 재처럼 식어 화상과 헷갈리지 않고, 움직이면 불빛 잔상이 뒤따른다.
        if (isella && e.IsAlive && CinderArt.Rage(e, bossPattern) is > 0f and var rage)
        {
            bodyTint = Mul(bodyTint, Lerp(Rgb.White, AshBody, rage));
            if (e.Vel.LengthSquared() > 30f * 30f)
                for (var i = 1; i <= 3; i++)
                {
                    var back = e.Vel * (-.055f * i);
                    _glows.Add(new GlowDraw(tex, src, new RectF(dest.X0 + back.X, dest.Y0 + back.Y, dest.X1 + back.X, dest.Y1 + back.Y), new Rgb(255, 92, 30), (.34f - .09f * i) * rage * a));
                }
        }
        var bride = def.Id == "mourning_bride" && e.IsAlive;
        var king = def.Id == "skeleton_king" && e.IsAlive;
        if (king && _arken is null)
        {
            _skillArt.Socket = _tendril.Attach(f, Art, e.CurrentSprites, def.Variant, facing, anchor, def.Scale, tex, src, bodyTint);
            _skillArt.Sever = _tendril.Sever;
        }
        if (e.Action.Stage == 1 && bossPattern is { Actions: [Tendril lash] })
            _graveSweep.AddLash(batch.GraphicsDevice, f, e, draw, a, e.Action.T + _alphaInterp * World.Dt, lash);
        if (e.IsAlive && a > 0.25f)
        {
            var bounds = ScreenBounds(dest, f.Camera);
            VisibleBodies.Add(bounds);
            if (_room?.Sky?.Door is not null && aloft <= 0f && charge.Height <= 0f && LiftOffset(e) <= 0f)
            {
                if (soles is { } feet) KnightContact(draw, feet, a);
                else if (def.Id != GateKnight.Id) ForestContact(draw, Math.Clamp(e.Radius * 1.55f, 13f, 22f), a);
            }
            if (def.ShowBossBar && (BossScreenBounds is null || def.Rank == DefRank.Boss))
                BossScreenBounds = bounds;
            if (king && _arken?.Face is { } face) BossFaceBounds = ScreenBounds(face, f.Camera);
            if (reaches && _knight?.Hand(anchor) is { } hand) BossHandBounds = ScreenBounds(hand, f.Camera);
        }
        if (bride) DrawBride(batch, f, e, tex, src, dest, bodyTint, a, draw);
        else
        {
            // 날에 얹은 해골은 몸의 앞뒤에 맞춰 그린다.
            var load = e.IsAlive && _grave is not null && Gravedigger.Is(e) ? _grave.Skull(e.Id.Key, def.Scale) : null;
            if (e.IsAlive && combat.Sheet == CryptSheet.Grave) GraveHaze(batch, prim, e, draw, a);
            if (load is { } behind && behind.At.Y + behind.Lift < 0f) DrawLoad(behind);
            if (captain && e.IsAlive) CaptainGear(batch, prim, f, e, draw, aloft, a, front: false);
            // 대장보다 앞에 선 부하의 턱에 걸린 사슬. 등을 보이면 몸에 가린다.
            if (master is not null && e.Facing.Y < -.3f) Held(master);
            DrawUnit(batch, tex, src, dest, bodyTint, a, draw.Y);
            if (master is not null && e.Facing.Y >= -.3f) Held(master);
            if (captain && e.IsAlive) CaptainGear(batch, prim, f, e, draw, aloft, a, front: true);

            void Held(Enemy by)
            {
                float up = Captain.Acting(by, out _) ? CaptainBody.Aloft(by.Action, by.Action.T - (1f - _alphaInterp) * World.Dt) * by.Def.Scale : 0f;
                if (Art.Store.Load(GraveHookArt.File) is { } links) _captainWake.DrawChains(batch, links, f, by, Vector2.Lerp(by.PrevPos, by.Pos, _alphaInterp), up, a, _alphaInterp, _captain!, true, _room is not null, e);
            }
            if (load is { } before && before.At.Y + before.Lift >= 0f) DrawLoad(before);

            void DrawLoad(GraveFleshArt.Spot spot)
            {
                if (Art.Store.Load(GraveArt.SkullFile) is { } skull)
                    GraveArt.DrawSkull(batch, skull, new(draw + new Vector2(spot.At.X, spot.At.Y + spot.Lift), spot.Lift + 6f * def.Scale, new Vector2(e.Facing.X, 0f), 0f, 0f, 0f), a, _room is null ? 0f : draw.Y);
            }
        }
        if (e.IsAlive && _grave is not null && Gravedigger.Is(e)) DrawGrave(batch, f, e, draw, a);
        if (king) _arken?.Spray(batch, e, _room is null ? 0f : Math.Clamp(draw.Y / 4096f, 1e-5f, 1f), a, _alphaInterp);
        if (e.IsAlive)
            _skillArt.Draw(batch, f, e, marks, a, fogA, pose, bossPattern,
                _room is null ? 0f : Math.Clamp(draw.Y / 4096f, 1e-5f, 1f));
        int film = _rotAcid?.Gathered ?? 0;
        Vector2 maw = default, lip = default;
        bool gaping = combat.Sheet == CryptSheet.Morden && MordenBody.TryMouth(e, pose, out maw);
        if (gaping)
        {
            // 3D 몸을 그렸으면 표의 자리 대신 지금 보이는 입술을 쓴다.
            if (_morden?.Mouth(e.Id.Key, def.Scale, out var middle, out var lower) == true) (maw, lip) = (anchor + middle - draw, anchor + lower - draw);
            else lip = maw;
        }
        if (_rotAcid is not null && RotfeastArt.TryHeave(new(w, e), out var heave))
        {
            var u = _rotAcid.AddHeave(f, e, heave, draw, gaping ? lip : null, pose, a, _alphaInterp);
            _glows.Add(new GlowDraw(tex, src, dest, new Rgb(170, 200, 48), a * u * u * (0.26f + 0.08f * MathF.Sin(heave.Time * 38f))));
            // 배 밑과 주먹에 맺힌 담즙. 등을 보이면 몸 뒤로 넘어간다.
            if (heave.Kind != RotfeastArt.HeaveKind.Rush && gaping) _rotAcid.KeepInFront(film, floorY);
        }
        if (_rotAcid is not null && e.IsAlive && bossPattern is { Actions: [Submerge], Def.Telegraph: { } boil })
            _rotAcid.AddWade(e.Id.Key, draw, (f.StageTick + _alphaInterp) * World.Dt, e.Action switch
            {
                { Stage: 0 } => Math.Clamp(e.Action.T / boil.Time * 1.4f - 0.4f, 0f, 1f) * 0.6f,
                { Sub: Submerge.Sinking } => Math.Clamp((MordenBody.Sunk - e.Action.T) / 0.12f, 0f, 1f),
                _ => 0f
            });
        if (_rotAcid is not null && e.IsAlive && bossPattern is { Actions: [Submerge] } && e.Action is { Stage: 1, Sub: Submerge.Breaching })
            _rotAcid.AddTow(e.Id.Key, draw, e.Action.Dir * Submerge.Speed(e.Action), e.Action.T + (_alphaInterp - 1f) * World.Dt - MordenBody.Surface,
                MordenBody.Breach - MordenBody.Surface, t => MordenBody.EmergeHeight(t) * def.Scale);
        if (_rotAcid is not null && e.IsAlive && bossPattern is { Actions: [Vomit vomit, ..], Def.Telegraph: { } gag })
        {
            float since = (w.Tick - e.Action.BeginTick + _alphaInterp - 1f) * World.Dt, clock = (f.StageTick + _alphaInterp) * World.Dt;
            if (vomit.Path(e, e.Action, w.Tick) is { } path && since < path.End + 0.34f)
                _rotAcid.AddVomit(f, w.Nav, path with { Pos = draw }, StableHash.Of(e.Id.Key, (uint)e.Action.BeginTick), since, draw, maw, clock);
            else if (gaping) _rotAcid.AddDrool(e.Id.Key, draw, lip, 5f, e.Action.Stage == 0 ? e.Action.T : gag.Time, gag.Time);
            if (gaping) _rotAcid.KeepInFront(film, floorY);
        }
        // 흩어진 수의에 온전한 몸의 윤곽과 그림자가 남지 않게 한다.
        if (bride && OssuarySkillArt.Veil(e, w.Tick) > 0f) return;
        if (bossPattern is { Actions: [CinderDrop drop] } && e.Action.Stage == 1)
        {
            if (e.Action.Sub == CinderDrop.Hidden && _lightTex is { } gloom)
            {
                // 사라진 동안 표적의 발밑이 점점 어두워진다. 머리 위에서 내려오는 몸의 그림자다.
                var near = Math.Clamp((drop.HiddenFor(e, w.Tick) - (1f - _alphaInterp) * World.Dt) / drop.HideTime(e.Action), 0f, 1f);
                _shaderLight?.AddDrop(gloom, f.HeroDraw, new Vector2(46f, 24f) * def.Scale, .72f * near * near);
            }
            else if (e.Action.Sub == CinderDrop.Dropping && aloft > 0f)
                // 떨어지는 길에 불빛으로 남는 잔상
                for (var i = 1; i <= 3; i++)
                {
                    var up = MathF.Min(IsellaBody.DropHeight(-IsellaBody.Lead) * def.Scale - aloft, 26f * i * def.Scale);
                    if (up > 4f) _glows.Add(new GlowDraw(tex, src, new RectF(dest.X0, dest.Y0 - up, dest.X1, dest.Y1 - up), new Rgb(255, 118, 40), (.52f - .13f * i) * fogA));
                }
        }
        // 독늪에 잠긴 몸이 바닥 가림에 남으면 차오르는 늪을 제 모양으로 파낸다.
        if (e.HiddenUntilTick > 0 && a <= 0f) return;
        if (aloft > 0f && _lightTex is { } blot)
        {
            // 높이 뜰수록 넓고 옅고, 떨어질수록 몸통만 하게 짙어진다.
            var near = 1f - Math.Clamp(aloft / (52f * def.Scale), 0f, 1f);
            // 사슬에 들린 부하는 뛰어오르는 몸보다 마르다. 보스의 그늘을 그대로 쓰면 바닥과 함께 제 몸까지 검게 잠긴다.
            var thin = master is null ? 1f : .5f;
            var half = (38f + 10f * (1f - near)) * thin * def.Scale;
            _shaderLight?.AddDrop(blot, draw + facing * (6f * def.Scale), new Vector2(half, half * 0.52f),
                a * (0.76f + 0.17f * near) * (master is null ? 1f : .6f) * Math.Clamp(aloft / (7f * def.Scale), 0f, 1f));
        }
        var status = default(RimLight.Affliction);
        if (e.IsAlive && _rim is not null && _shaderLight?.GroundRT is not null)
        {
            var shock = e.StunFromShock ? Math.Clamp(e.StunTime * 16f, 0f, 1f) : 0f;
            // 입체 화염을 못 읽으면 기본 주황 덧칠과 잔불만 남긴다.
            var burn = _volumeFire is null ? 0f : BurnFade(e.BurnTime);
            var frost = e.FrozenTime > 0f ? 1f : Math.Min(0.85f, e.ColdStacks * 0.24f) * Math.Clamp(e.ColdTime * 4f, 0f, 1f);
            // 서리는 발에서 차오른다. 어깨의 혹까지 덮여야 촉수로 이어진다.
            if (king) frost = MathF.Min(1f, frost * 1.2f);
            var fold = RimLight.Fold.Of(def.Id, def.Scale);
            if (shock + burn + frost + charge.BodyGlow > 0f || fold.High > 0f)
                status = new RimLight.Affliction(shock, burn, frost, StableHash.ToUnit(e.Id.Key), GhoulGlow: charge.BodyGlow,
                    BurnAnchor: burn > 0f ? anchor : null, BurnScale: BurnScale(def), Soot: BurnSoot(def), Flare: BurnFlare(def),
                    Bare: king && e.TendrilExposed ? _skillArt.Socket : null, Fold: fold);
        }
        else if (charge.BodyGlow > 0f)
            _glows.Add(new GlowDraw(tex, src, dest, new Rgb(255, 174, 83), charge.BodyGlow * a));
        _rim?.Add(tex, new Rectangle(src.X0, src.Y0, src.Width, src.Height), dest, draw, a, status);
        _shaderLight?.AddGround(tex, new Rectangle(src.X0, src.Y0, src.Width, src.Height), dest, floorY, relief, unit: true, enemy: e, cloth: pilgrim, reach: reaches);
        // 벽 뒤 윤곽(안개에 반 넘게 가린 적·맵 밖 입장 중인 적은 뺌)
        if (_arena is not null && a >= 0.5f && _arena.Iso.IsInsideMap(e.Pos))
            _outlines.Add(tex, new Rectangle(src.X0, src.Y0, src.Width, src.Height), dest, DrawOrder.UnitSortY(_arena.Table, _arena.Iso, draw), draw.Y, f.View,
                          def.Rank is DefRank.Miniboss or DefRank.Boss ? UnitOutlines.Kind.Elite : UnitOutlines.Kind.Enemy);
        // 잡은 대상 = 몸 둘레 붉은 테 하나(2026-11-29 사용자 "타게팅 표시를 하나로 — 다른 버프와 겹치지 않게": 발밑 꺾쇠·머리 위 마름모·옆 F 키를 없앰)
        if (e.Id == w.Hero.TargetId && a > 0f)
            _outlines.SetFocus(tex, new Rectangle(src.X0, src.Y0, src.Width, src.Height), dest, w.Hero.TargetLocked);
        var forced = fogA >= 1f && f.Fog && (def.Rank is DefRank.Miniboss or DefRank.Boss || e.Visual.ForceShown);
        f.Shapes.Add(new ShapeDraw(tex, new Rectangle(src.X0, src.Y0, src.Width, src.Height), dest, draw, a, forced, !FrontWallCovers(dest), FogShape: true,
                                   Caster: _arena is not null && _arena.Iso.IsInsideMap(e.Pos), ShadowOpacity: bride ? 0.34f : 1f, Enemy: true));
        if (e.Visual.GlowAlpha > 0f)
            _glows.Add(new GlowDraw(tex, src, dest, e.Visual.GlowColor, e.Visual.GlowAlpha * fogA * (e.Rank == EnemyRank.Normal ? 1f : 0.36f)));
        if (e.Igniting && _lightTex is { } spark) DrawIgnition(e, lifted, spark, a);
        // 보스는 몸 후광을 유지한다. 정예와 우두머리는 몸을 두르는 오라를 쓴다.
        if (e.IsAlive && e.Rank == EnemyRank.Normal && RankLight(w, e) is { } rl)
        {
            if (e.Visual.GlowAlpha <= 0f) _glows.Add(new GlowDraw(tex, src, dest, rl.Color, BodyGlowAlpha * fogA));
            if (_lightTex is { } halo)
            {
                var c = dest.Center;
                var half = MathF.Max(dest.Width, dest.Height) * 0.65f;
                _additive.Add(new GlowDraw(halo, new RectI(0, 0, halo.Width, halo.Height), new RectF(c.X - half, c.Y - half, c.X + half, c.Y + half), rl.Color, HaloAlpha * rl.Intensity * fogA));
            }
        }
        // 맞음 번쩍임(2026-11-29 사용자 "몬스터들이 맞았을 때 이펙트가 눈이 아픔" — 0.8 흰 덧칠은 블룸까지 받아, 인페르노처럼 계속 맞히면 쉬지 않고 하얗게 번쩍였다)
        if (e.HitFlashTime > 0f && e.Aloft <= 0f) _glows.Add(new GlowDraw(tex, src, dest, HitTint, 0.16f * HitFade(e.HitFlashTime) * fogA));
        // CC(2026-11-15): 기절 = 노란 덧칠 깜빡임, 둔화 = 푸른 덧칠(셀수록 짙게)
        // 원소(2026-11-18): 얼음 = 짙은 하늘색(기절보다 먼저), 탐 = 주황 일렁임(둔화·기절과 겹치면 탐을 따로 한 겹)
        // 2026-11-18 사용자 "둔화 걸렸을 때 표시가 없나, 얼어 보이는 시각 효과": 맞음 번쩍임과 따로 그린다(계속 맞는 블리자드 안에서 번쩍임이 늘 덮어 안 보였다).
        // 가산 덧칠은 실제 세기 ≈ 알파²(가산 혼합)라 둔화를 0.5 + 0.4 × 비율로 올림(30% → 실제 ≈ 0.38). 언 적은 하늘색 후광도 둘러 몸이 얼음에 싸인 듯
        if (e.FrozenTime > 0f)
        {
            _glows.Add(new GlowDraw(tex, src, dest, FrozenTint, (status.Frost > 0f ? 0.65f : 0.95f) * fogA));
            if (_lightTex is { } ice)
            {
                var c = dest.Center;
                var half = MathF.Max(dest.Width, dest.Height) * 0.6f;
                _additive.Add(new GlowDraw(ice, new RectI(0, 0, ice.Width, ice.Height), new RectF(c.X - half, c.Y - half, c.X + half, c.Y + half), FrozenTint, FrozenHaloAlpha * fogA));
            }
        }
        else if (e.Stunned && e.LiftTime <= 0f && status.Shock == 0f) _glows.Add(new GlowDraw(tex, src, dest, StunTint, (0.35f + 0.2f * MathF.Sin(f.StageTick * 0.6f)) * fogA));
        else if (e.SlowTime > 0f) _glows.Add(new GlowDraw(tex, src, dest, SlowTint, MathF.Min(0.9f, 0.5f + 0.4f * e.SlowPct) * fogA));
        // 잔불·연기(2026-11-30): 발 위 몸 상자(가로 ±반지름, 위로 그림 높이의 절반 — 몸 그림 칸은 위에 빈 곳이 많다). 안개에 반 넘게 가리면 내지 않음
        if (e.BurnTime > 0f && e.IsAlive && a >= 0.5f)
        {
            _burnFx?.Source(new Vector2(draw.X, draw.Y - 4f), new Vector2(e.Radius * 0.8f, MathF.Min(dest.Height * 0.5f, e.Radius * 4f)));
            AddBurnLight(f, draw, e.Radius, BurnFade(e.BurnTime) * a * (0.4f + 0.6f * BurnFlare(def)), e.Id.Slot);
        }
        if (e.BurnTime > 0f && e.HitFlashTime <= 0f && status.BurnAnchor is null)
            _glows.Add(new GlowDraw(tex, src, dest, BurnTint, (0.16f + 0.08f * MathF.Sin(f.StageTick * 0.9f + e.Id.Slot)) * fogA));   // 2026-11-29 0.3±0.15 → 절반(눈부심)
        // 독(2026-11-18 네크로맨서): 초록 덧칠, 느리게 맥동
        if (e.PoisonTime > 0f && e.HitFlashTime <= 0f)
            _glows.Add(new GlowDraw(tex, src, dest, PoisonTint, (0.3f + 0.1f * MathF.Sin(f.StageTick * 0.3f + e.Id.Slot)) * fogA));
        _enemyMagic.AddAura(w, e, lifted, a);
        if (bride && clip == ClipKind.Attack && def.Sprites.Def.Clips.Attack is { } attack)
        {
            // 양팔을 드는 동안 세 조각이 모이고 손을 내미는 프레임에 실제 탄으로 바뀐다.
            var release = ((attack.EventFrame ?? 1) - 1) * (attack.FrameTime ?? def.Sprites.Def.FrameTime);
            if (e.Anim.Time < release)
            {
                var t = e.Anim.Time / release;
                for (int i = -1; i <= 1; i++)
                {
                    var offset = new Vector2(i * (28f - 21f * t), -EnemyMagic.ShardLaunchHeight - (1f - Math.Abs(i)) * 8f - 9f * MathF.Sin(t * MathF.PI));
                    var center = lifted + offset * def.Scale;
                    var dir = Vector2.Normalize(new Vector2(i * 0.45f, -1));
                    if (!_enemyMagic.AddShard(draw, center, dir, StableHash.ToUnit(StableHash.Of(e.Id.Key, (uint)(i + 1))), 0f, a * t))
                        MourningShard(center, dir, a * t);
                }
            }
        }
        // 저주(2026-11-18 네크로맨서): 머리 위 디아2 저주 그림(원점이 발 — 그림이 머리 위에 그려져 있다), 끝나기 1초 전부터 흐려짐
        if (e.CurseTime > 0f && e.CurseFx is { } curse)
        {
            var start = _glows.Count;
            CollectEffect(curse, (f.StageTick - e.CurseTick) * World.Dt, draw, curse.Scale ?? 1f, curse.Tint, Vector2.Zero, 0, _glows);
            for (var i = start; i < _glows.Count; i++) _glows[i] = _glows[i] with { Alpha = _glows[i].Alpha * MathF.Min(1f, e.CurseTime) * fogA };
        }
        if (charge.Alpha > 0f && _lightTex is { } light)
        {
            if (_ghoul?.Look(e.Id.Key, def.Scale) is { } gaze) DrawGhoulGaze(light, anchor, gaze, def.Scale, charge.Tint, charge.Alpha * a);
            else DrawGhoulEyes(light, dest, FacingMath.ToColumn(facing, 8), charge.Frame, def.Scale, charge.Tint, charge.Alpha * a);
        }
        else if (e.Visual.FlashAlpha > 0f && e.Def.Id != "ghoul") _glows.Add(new GlowDraw(tex, src, dest, e.Visual.FlashColor, e.Visual.FlashAlpha * fogA));
        // 몸에 얹은 빛과 서리, 화상은 어깨에서 자란 3D 촉수에도 같은 세기로 얹는다.
        if (king)
        {
            _tendril.Status = status;
            for (var i = firstGlow; i < _glows.Count; i++)
                if (ReferenceEquals(_glows[i].Texture, tex)) _tendril.Glow(_glows[i].Color, _glows[i].Alpha);
        }
    }

    private static readonly Rgb AshBody = new(196, 182, 184);
    // 점화하며 웅크린 몸. 가슴 불빛과 견주어 뼈의 윤곽이 검게 보인다.
    private static readonly Rgb IgnitionChar = new(104, 78, 74);

    /// <summary>화상이 끝날 때 불길과 검댕이 0.5초에 걸쳐 가신다.</summary>
    private static float BurnFade(float time) => Math.Clamp(time * 2f, 0f, 1f);
    /// <summary>불꽃 크기, 검댕의 짙기, 불길의 기세. 보스는 오래 타므로 살짝 그을리고 군데군데 잔불만 인다.</summary>
    private static float BurnScale(EnemyDef def) => def.Rank is DefRank.Miniboss or DefRank.Boss ? 1f : 0.62f;
    private static float BurnSoot(EnemyDef def) => def.Rank is DefRank.Miniboss or DefRank.Boss ? 0.5f : 0.74f;
    private static float BurnFlare(EnemyDef def) => def.Rank is DefRank.Miniboss or DefRank.Boss ? 0f : 1f;

    /// <summary>타는 몸이 발밑에 비추는 불빛. 여럿이 함께 타므로 점광원 자리(<c>LightMath.MaxLights</c>)를 쓰지 않는다.</summary>
    private void AddBurnLight(WorldFrame f, Vector2 foot, float radius, float strength, int seed)
    {
        if (_lightTex is not { } pool || strength <= 0f) return;
        var t = (f.StageTick + _alphaInterp) * World.Dt + seed * 1.7f;
        var glow = strength * (0.24f + 0.04f * MathF.Sin(t * 11f) + 0.03f * MathF.Sin(t * 17.3f + 1f));
        var half = 34f + radius * 2.2f;
        f.LightStamps.Add(new LightStamp(pool, new Rectangle(0, 0, pool.Width, pool.Height),
            new RectF(foot.X - half, foot.Y - half * 0.6f, foot.X + half, foot.Y + half * 0.5f), new Color(glow, glow * 0.40f, glow * 0.11f, 1f)));
    }

    /// <summary>언 적 하늘색 후광 알파(등급 후광 <c>HaloAlpha</c> 보다 조금 약하게).</summary>
    private const float FrozenHaloAlpha = 0.45f;
    /// <summary>냉기 몸 곱 색(언 적 = 짙은 푸름, 둔화 = 최대일 때 옅은 푸름 — 비율만큼 흰색에서 섞음).</summary>
    private static readonly Rgb FrozenBody = new(90, 150, 255), SlowBody = new(120, 170, 255);

    private static Rgb Lerp(Rgb a, Rgb b, float t) =>
        new((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    private static readonly Rgb StunTint = new(255, 230, 90), SlowTint = new(110, 170, 255), ShieldTint = new(255, 215, 120);
    private static readonly Rgb BurnTint = new(255, 120, 40), FrozenTint = new(100, 170, 255), PoisonTint = new(110, 230, 80);
    private static readonly Rgb HitTint = new(255, 215, 184);
    private static float HitFade(float remaining) => Math.Clamp(remaining / Core.Sim.Combat.DamageResolveSystem.HitFlash, 0f, 1f);

    /// <summary>보간 값(PlayScene 이 <see cref="Draw"/> 에 넘긴 alpha) — 그리는 함수들이 같은 값을 쓰게 프레임 머리에서 넣는다.</summary>
    private float _alphaInterp;

    /// <summary>맵 밖 입장 중 적: 뒤쪽 바깥(nw·ne 변 밖)은 0b 층(뒷벽보다 먼저), 앞쪽 바깥은 5층(앞 턱 뒤) — 7.3.</summary>
    private void DrawOutsideEnemies(SpriteBatch batch, WorldFrame f, Primitives prim, bool back)
    {
        if (_arena is null) return;
        var iso = _arena.Iso;
        foreach (var e in f.World.Enemies.Items)
        {
            if (e.Removed || e.Dead) continue;
            if (iso.IsInsideMap(e.Pos)) continue;
            var t = iso.ToTile(e.Pos);
            var isBack = t.Tx < -0.5f || t.Ty < -0.5f;
            if (isBack != back) continue;
            DrawEnemy(batch, f, e, prim);
        }
    }

    // ── 1층: 장판·예고 채움·발밑 원 ─────────────────────────────

    /// <summary>이펙트 <c>attack</c> 그림을 한 번 재생하는 이펙트로(정의마다 한 번 만들어 둠).</summary>
    private readonly Dictionary<EffectDef, EffectDef> _attackClips = new(ReferenceEqualityComparer.Instance);

    private EffectDef AttackClip(EffectDef def)
    {
        if (_attackClips.TryGetValue(def, out var clip)) return clip;
        var a = def.Attack!;
        clip = def with { Id = def.Id + "#attack", Sprite = a.Sprite, Frames = a.Frames, FrameTime = a.FrameTime ?? def.FrameTime, Loop = false, Intro = null, Attack = null, Scatter = null };
        _attackClips[def] = clip;
        return clip;
    }

    /// <summary>예고 빛 세기 = 예고 알파(기본 0.35) × 이 값.</summary>
    private const float TelegraphLight = 2.5f;
    /// <summary>예고 테두리(판정 경계) 알파 — 빛이 주, 테는 경계만 읽게.</summary>
    private const float TelegraphEdgeAlpha = 0.35f;

    private void DrawLayer1(SpriteBatch batch, WorldFrame f, Primitives prim)
    {
        var w = f.World;
        var tick = f.StageTick;
        _fireWall.Prepare(f, _alphaInterp, batch, prim.Pixel, _volumeFire is not null);
        foreach (var hz in w.Hazards.Items)
        {
            if (hz.Removed || hz.Effect is not { } def) continue;
            var pos = Vector2.Lerp(hz.PrevPos, hz.Pos, _alphaInterp);
            var age = (tick - hz.SpawnTick) * World.Dt;
            var scale = hz.EffectScale > 0f ? hz.EffectScale : EffectPlayback.Scale(def, hz.Radius, 1f);
            var tint = Mul(def.Tint, hz.Tint);
            var hydra = def.Id == HydraPose.EffectId;
            var meteor = def.Id == MeteorArt.FissureId;
            var links = (int)MathF.Ceiling(hz.Span.Length() / MathF.Max(1f, hz.Radius));   // 길게 깔린 장판은 원을 이어 놓는다
            if (meteor) _meteors?.AddIgnitions(f, hz, _alphaInterp, _volumeFire);
            var pulse = meteor && _meteors is not null
                ? _meteors.AddGround(hz, pos, _alphaInterp, _shaderLight is not null && _arena is not null) : 0f;
            var modernHazard = meteor || def.Id == FireWallSpan.EffectId
                || _rotAcid?.AddPool(f, hz, pos, age + _alphaInterp * World.Dt) == true
                || _blizzard?.Add(hz, pos, age + _alphaInterp * World.Dt) == true
                || _poisonCloud?.Add(hz, pos, age + _alphaInterp * World.Dt) == true;
            if (!modernHazard && def.Scatter is { } scatter)
            {
                var key = StableHash.Of((uint)hz.SpawnTick, hz.Id.Key);
                var count = ScatterLayout.Count(scatter, hz.Radius);
                var frames = EffectPlayback.Range(def.Frames, def.Sprite?.Def).Last;
                for (var i = 0; i < count; i++)
                    DrawEffectSprite(batch, f, def, age, pos + ScatterLayout.Offset(scatter, key, i, hz.Radius), scale, tint, Vector2.Zero,
                                     ScatterLayout.StartFrame(key, i, frames));
            }
            else if (!modernHazard)
            {
                // 머리마다 발사 직후 한 번만 공격 원화를 재생한다.
                var (show, showAge) = (def, age);
                var atkAge = hz.AttackTick < 0 ? 1f : (tick - hz.AttackTick) * World.Dt;
                if (hz.Turret && def.Attack is not null && hz.AttackTick >= 0)
                {
                    var atk = AttackClip(def);
                    if (!EffectPlayback.Sample(atk, atkAge, 0).Done) (show, showAge) = (atk, atkAge);
                }
                if (hydra) scale *= HydraPose.Scale;
                if (hydra && _volumeFire is not null)
                {
                    _scratch.Clear();
                    CollectEffect(show, showAge, pos, scale, tint, hz.Facing, 0, _scratch);
                    foreach (var d in _scratch)
                        _volumeFire.Hydra.Add(f, hz, pos, age + _alphaInterp * World.Dt, atkAge + _alphaInterp * World.Dt,
                            d.Texture, d.Src, d.Dest);
                }
                else
                    for (var i = 0; i <= links; i++)
                        DrawEffectSprite(batch, f, show, showAge, pos + hz.Span * (i / MathF.Max(1f, links)), scale, tint, hz.Turret ? hz.Facing : Vector2.Zero, 0);
            }
            if ((!hydra || _volumeFire is null) && def.Id != FireWallSpan.EffectId && def.Light is { } light)
            {
                if (_poisonCloud is { Ready: true } gas && def.Id == "fx_poison_cloud") gas.AddLights(f, hz, pos, age + _alphaInterp * World.Dt);
                else if (meteor)
                {
                    var heat = (0.29f + 0.16f * MathF.Sin(hz.Progress * MathF.PI) + 0.16f * pulse) * Math.Clamp(hz.TimeLeft / 0.32f, 0f, 1f);
                    f.ShortLights.Add(new PointLight(pos, hz.Radius * light.RadiusMul, new Rgb(255, 60, 15), light.Intensity * heat, 5f));
                }
                else f.ShortLights.Add(new PointLight(pos, hz.Radius * light.RadiusMul, light.Color, light.Intensity));
                if (!meteor) AddHeat(f);
                // 바닥 빛(흩뿌린 조각 장판은 점 빛만) — 2026-11-17 엔 불길·번개 기둥 그림을 키워 찍었는데 서 있는 불길 뒤에 흐린 큰 불길이 잔상처럼 남았다(FloorStamp)
                if (!meteor && def.Scatter is null)
                {
                    _scratch.Clear();
                    CollectEffect(def, age, pos, scale, tint, Vector2.Zero, 0, _scratch);
                    FloorStamp(f, _scratch, pos, light.Color, EffectStampGain * light.Intensity);
                }
            }
            for (var i = 0; i <= links; i++)
            {
                var at = pos + hz.Span * (i / MathF.Max(1f, links));
                f.Shapes.Add(new ShapeDraw(prim.Circle, new Rectangle(0, 0, prim.Circle.Width, prim.Circle.Height),
                                           new RectF(at.X - hz.Radius, at.Y - hz.Radius, at.X + hz.Radius, at.Y + hz.Radius), at, 1f, false, false, FogShape: true));
            }
        }
        _rotAcid?.AddSplashes(Fx.Splashes, tick + _alphaInterp);
        _rotAcid?.AddSplats(Fx.Splats, tick + _alphaInterp);
        foreach (var c in Fx.Crushes)
            _rotAcid?.AddCrush(f, c.Pos, c.Radius + w.Hero.Radius, (tick + _alphaInterp - c.Tick) * World.Dt, (uint)c.Tick);

        _bossMarks.Clear();
        foreach (var t in w.Telegraphs.Items)
        {
            if (t.Removed) continue;
            // 구울은 눈빛으로 예고한다. 자동 회피가 읽는 돌진 선은 시뮬레이션에만 남긴다.
            if (t.Effect?.Procedural == GhoulChargeArt.EyeEffect) continue;
            // 보스의 비폭발 예고는 실제 준비 동작에서만 그린다. 순간이동과 취소된 패턴에는 위험 원을 남기지 않는다.
            if (t.BossWarning && t.Blast.Radius <= 0f) continue;
            if ((t.Sprout || t.Gate) && _arken is not null) continue;      // 갈라지는 금은 ArkenSprouts 가 그린다
            if (AshRainArt.TryGet(t, _alphaInterp, out var arrow)) _enemyMagic.AddRainArrow(f, arrow);
            var color = t.Tint == default ? new Rgb(255, 40, 40) : t.Tint;
            if (GraveArt.IsThrow(t))
            {
                color = new Rgb(255, 126, 49);
                var shot = GraveArt.Flight(t, _alphaInterp);
                _graveSkulls.Add(shot);
                _volumeFire?.AddSkull(shot);
                f.ShortLights.Add(new PointLight(shot.Foot, 98f, new Rgb(255, 100, 24),
                    1.15f + .12f * MathF.Sin(shot.Age * 31f), shot.Lift));
            }
            var baseAlpha = t.Effect?.Alpha is > 0f and var ea ? ea : 0.35f;
            // 바닥 위 평면 칠 대신 빛 지도에 붉은 빛으로(2026-11-15 "붉은 궤적도 붉은 조명처럼", "바닥 메쉬에 맞게 3d로") — 바닥 무늬가 붉게 비침. 판정 모양은 그대로
            var blast = t.BossWarning && t.Shape == TelegraphShape.Circle;
            var radius = blast ? t.Blast.Radius + w.Hero.Radius : t.Size;
            // 폭발은 소유자가 먼저 죽어도 남으므로 터질 효과로 마법의 결을 고른다
            var burst = t.Blast.Effect?.Effect.Def.Procedural;
            // 저격이 지나간 길은 바닥이 갈라지는 그림이 알린다. 빛은 그 밑에 옅게만 깐다.
            var wake = _cinders is not null && burst != AshRainArt.Burst && CinderArt.Owns(t.Blast.Effect?.Effect.Def);
            var magic = wake ? WarningMagic.AshFire : burst switch
            {
                EnemyMagic.SentenceEffect => WarningMagic.Curse,
                AshRainArt.Burst => WarningMagic.AshFire,
                _ => WarningMagic.Ember,
            };
            f.GroundLights.Add(blast
                ? new GroundLight(false, t.Pos, t.End, radius, t.Progress, WarningPalette.Of(magic).Floor, wake ? 0.4f : 0.8f, BossMarkKind.Blast,
                    RoyalSeal: burst == EnemyMagic.SentenceEffect, Magic: magic)
                : new GroundLight(t.Shape != TelegraphShape.Circle, t.Pos, t.End, radius, t.Progress, color, baseAlpha * (wake ? .35f : TelegraphLight)));
            if (t.Shape == TelegraphShape.Circle)
            {
                f.Shapes.Add(new ShapeDraw(prim.Circle, new Rectangle(0, 0, prim.Circle.Width, prim.Circle.Height),
                                           new RectF(t.Pos.X - radius, t.Pos.Y - radius, t.Pos.X + radius, t.Pos.Y + radius), t.Pos, 1f, false, false, FogShape: true));
            }
        }

        // 별도 오라 효과가 없는 버프의 발밑 원. 적 안개 알파를 따른다.
        foreach (var e in w.Enemies.Items)
        {
            BossWarningArt.Collect(w, e, _bossMarks);
            if (e.Removed || e.Dead || e.Visual.FootRingAlpha <= 0f) continue;
            var draw = Vector2.Lerp(e.PrevPos, e.Pos, _alphaInterp);
            var fogA = f.Fog ? FogMath.EnemyAlpha(w, e, tick, f.HeroDraw, draw) : 1f;
            if (fogA <= 0f) continue;
            BatchX.Centered(batch, prim.Ring, draw, new Vector2(e.Radius * 2.6f, e.Radius * 1.3f), e.Visual.FootRingColor.ToXna(e.Visual.FootRingAlpha * fogA));
        }
        foreach (var m in _bossMarks)
        {
            if ((m.Magic == WarningMagic.AshFire ? _cinders is not null : _rotAcid is not null) && BossWarningArt.ShownOnBody(m)) continue;
            var floor = WarningPalette.Of(m.Magic).Floor;
            if (m.Kind == BossMarkKind.Lance)
            {
                // 처음부터 최종 판정 폭을 알리고 활 앞의 광원도 함께 달군다.
                // 길 자체는 달아오르는 금(CinderArt.Lane)이 보여 주고, 빛은 그 밑에 옅게만 깐다.
                f.GroundLights.Add(new GroundLight(true, m.From, m.To, m.Size, m.Progress,
                    floor, _cinders is null ? 1f : .30f, m.Kind, Magic: m.Magic));
                f.ShortLights.Add(new PointLight(m.From, 60f + 50f * m.Progress, floor,
                    .14f + .8f * m.Progress * m.Progress, 23f));
                continue;
            }
            f.GroundLights.Add(new GroundLight(m.Kind != BossMarkKind.Blast, m.From, m.To, m.Size, m.Progress,
                floor, m.Kind == BossMarkKind.Dash ? 0.78f : 1.05f, m.Kind, Magic: m.Magic));
        }
    }

    // ── 2층 시체·3층 획득물 ─────────────────────────────────────

    private void DrawCorpses(SpriteBatch batch, WorldFrame f, Primitives prim, Effect? noShadow, Matrix toTarget)
    {
        var w = f.World;
        var burning = false;
        void SetAshPass(bool active)
        {
            if (burning == active || noShadow is null) return;
            batch.End();
            noShadow.CurrentTechnique = noShadow.Techniques[active ? "Ash" : "Sprite"];
            batch.Begin(active ? SpriteSortMode.Immediate : SpriteSortMode.Deferred, BlendState.AlphaBlend,
                        ArtSampler, _room is not null ? DepthRead : null, null, noShadow, toTarget);
            burning = active;
        }
        DrawEggHusks(batch, f);
        // 해골 대장이 깃대를 뽑으며 버린 미늘창
        foreach (var relic in _captain?.Relics ?? [])
        {
            var seen = f.Fog ? FogMath.PosAlpha(w.Visibility, relic.At, f.StageTick, f.HeroDraw) : 1f;
            if (seen > 0f) DrawUnit(batch, relic.Plate, relic.Source, relic.Dest, Rgb.White, seen, relic.At.Y);
        }
        for (var i = 0; i < Fx.CorpseCount; i++)
        {
            ref readonly var c = ref Fx.CorpseAt(i);
            var fogA = f.Fog ? FogMath.PosAlpha(w.Visibility, c.Pos, f.StageTick, f.HeroDraw) : 1f;
            // 이셀라가 유언을 하며 무너지는 동안에는 주인공이 멀어져도 몸이 사라지지 않는다.
            if (c.Enemy.Id == IsellaFleshArt.Boss) fogA = MathF.Max(fogA, Math.Clamp(LastWords - (f.StageTick - c.Tick) * World.Dt, 0f, 1f));
            if (fogA <= 0f) continue;
            var set = c.Sprites;
            if (c.Vanish)
            {
                SetAshPass(false);
                DrawVanish(batch, f, c, fogA);
                continue;
            }
            if (c.Mark == DeathMark.Shatter)
            {
                SetAshPass(false);
                DrawShatter(batch, f, c, fogA, prim);
                continue;
            }
            if (_knight?.Keeps(c) == true) continue;     // 무릎 꿇고 굳은 채 서 있다(DrawStatue)
            var clip = set.Clips.Die;
            if (clip is null) continue;
            // 뒤로 무너지는 빠르기만 시체마다 조금 다르다. 큰 적은 소리와 연출이 그림의 박자에 맞춰져 있어 그대로 둔다.
            var fallTime = clip.Sprite.Def.Frames * (clip.FrameTime ?? set.FrameTime);
            var pace = c.Enemy.Rank == DefRank.Normal && c.Enemy.Id is not (Gravedigger.Id or Captain.Id) ? CorpsePace.Of(c.Id.Key) : 1f;
            var age0 = (f.StageTick - c.Tick) * World.Dt;
            var anim = new AnimClock { Clip = ClipKind.Die, Time = CorpsePace.At(age0, fallTime, pace), Rate = 1f, Loop = false };
            var foot = c.Pos;
            if (!UnitFrame(set, ClipKind.Die, anim, c.Facing, c.Variant, c.Scale, foot, out var h, out var page, out var src, out var dest)) continue;
            var a = fogA * Math.Clamp(c.Alpha <= 0f ? 1f : c.Alpha, 0f, 1f);
            var tint = c.Tint == default ? Rgb.White : c.Tint;
            var elapsed = age0 + _alphaInterp * World.Dt;
            var corpseTex = h.Pages[page];
            Texture2D? relief = null;
            if (c.Enemy.Id == MordenFleshArt.Boss) _morden?.Apply(c.Id.Key, foot, c.Scale, ref corpseTex, ref src, ref dest, ref relief);
            else if (c.Enemy.Id == IsellaFleshArt.Boss) _isella?.Apply(c.Id.Key, foot, c.Scale, ref corpseTex, ref src, ref dest);
            var dug = c.Enemy.Id == Gravedigger.Id && _grave?.Apply(c.Id.Key, foot, c.Scale, ref corpseTex, ref src, ref dest) == true;
            var slumped = c.Enemy.Id == GhoulBody.Id && _ghoul?.Apply(c.Id.Key, foot, c.Scale, ref corpseTex, ref src, ref dest) == true;
            if (slumped) fallTime = GhoulFleshArt.FallTime;
            if (c.Enemy.Id == Captain.Id && _captain?.Apply(c.Id.Key, foot, c.Scale, ref corpseTex, ref src, ref dest) == true) (dug, fallTime) = (true, CaptainBody.FallTime);
            if (c.Enemy.Id == "skeleton_king") _arken?.Apply(foot, ref corpseTex, ref src, ref dest, ref relief);
            var lie = (c.PoseTo - c.PoseFrom + 1) * ZombieBody.FrameTime;
            if (LieDown(c, CorpsePace.At(elapsed, lie, pace), ref corpseTex, ref src, ref dest)) fallTime = lie;
            fallTime = CorpsePace.End(fallTime, pace);
            var larva = false;
            if (c.Enemy.Id == LarvaArt.EnemyId && _larva is not null)
            {
                larva = _larva.Apply(c, ref corpseTex, ref src, ref dest, out var fade);
                a *= fade;
                if (larva) fallTime = LarvaArt.DeathTime;
            }
            if (a <= 0f) continue;
            if (c.Enemy.Rank is DefRank.Boss or DefRank.Miniboss && elapsed < 1.4f)
            {
                SetAshPass(false);
                _skillArt.Finale(batch, f, c, elapsed, a);
            }
            if (elapsed < 0.32f && c.KillingElement == Element.Lightning && c.Mark == DeathMark.None)
            {
                var progress = Math.Clamp(elapsed / 0.32f, 0f, 1f);
                var pulse = (1f - progress) * (0.78f + 0.22f * MathF.Cos(elapsed * 56f));
                var seed = StableHash.ToUnit(StableHash.Of((uint)c.Tick, (uint)(int)c.Pos.X, (uint)(int)c.Pos.Y));
                _rim?.Add(corpseTex, new Rectangle(src.X0, src.Y0, src.Width, src.Height), dest, c.Pos, a,
                          new RimLight.Affliction(pulse, 0f, 0f, seed, progress));
                f.ShortLights.Add(new PointLight(c.Pos, 52f*c.Scale, new Rgb(94, 164, 255), pulse*a*0.65f, 20f));
            }
            // 이셀라는 쓰러지는 몸짓과 유언이 보여야 하므로 덜 그을린다.
            var scorch = c.Enemy.Id == IsellaFleshArt.Boss ? .4f : 1f;
            if (c.Mark == DeathMark.None)
            {
                // 화상 전에 맞고 죽은 경우는 표면의 재만 떨어지고 시체는 남는다.
                if (c.KillingElement == Element.Fire)
                {
                    tint = Lerp(tint, CharredTint, 0.48f * scorch * MathF.Min(1f, elapsed / CharTime));
                    if (elapsed < 1.4f)
                    {
                        var height = set.BodyHeight * c.Scale;
                        var body = new RectF(c.Pos.X - height * 0.24f, c.Pos.Y - height * 0.85f,
                                             c.Pos.X + height * 0.24f, c.Pos.Y);
                        DrawAsh(c, elapsed, 0f, body, c.Scale, fogA, prim, impact: true);
                    }
                }
                // 쓰러지는 동안 원색을 유지한다. 피부는 핏기가 빠지고 뼈는 늦게 누렇게 변한다.
                var flesh = c.Enemy.Bleeds;
                var k = Math.Clamp((elapsed - 1.5f) / (flesh ? 17f : 28f), 0f, 1f);
                var aged = flesh ? new Rgb(153, 177, 172) : new Rgb(212, 193, 151);
                k = k * k * (3f - 2f * k);
                // 바닥에 누운 뒤에는 천천히 가라앉아 산 적과 헷갈리지 않는다. 쓰러지는 동안에는 바뀌지 않는다.
                if (c.Enemy.Rank == DefRank.Normal)
                {
                    var q = Math.Clamp((elapsed - fallTime) / CorpseSettleTime, 0f, 1f);
                    tint = Mul(tint, Lerp(Lerp(Rgb.White, new Rgb(150, 163, 170), q * q * (3f - 2f * q)), Mul(aged, new Rgb(178, 184, 188)), k));
                }
                else tint = Mul(tint, Lerp(Rgb.White, aged, k));
            }
            var front = default(Microsoft.Xna.Framework.Vector4);
            if (c.Mark == DeathMark.Burnt)
            {
                // 타 죽음(2026-11-30 원소 죽음 연출): 쓰러지며 검게 그을고, 한동안 잔불·연기가 오른다(타는 적과 같은 장치 — 누운 몸이라 낮고 넓게)
                var age = (f.StageTick - c.Tick + _alphaInterp) * World.Dt;
                tint = Lerp(tint, CharredTint, scorch * MathF.Min(1f, age / CharTime));
                if (age < BurntSmokeTime && fogA >= 0.5f)
                    _burnFx?.Source(c.Pos, new Vector2(16f * c.Scale, (age < 0.6f ? 34f : 10f) * c.Scale));
                // 재로 부서짐(2026-12-03 사용자 "적이 죽을 때 효과 — 불이면 재가 흩날리게"): 쓰러진 뒤 잠깐 두었다가 위에서부터 타 들어가며 사라지고 재가 흩날린다.
                // 중간 보스·보스는 그을린 채 쓰러져 남는다(사용자 "큰 적은 그냥 쓰러지게" — "중간 보스 보스". 우두머리 등급은 1.3배로 커져도 부서짐)
                var crumble0 = fallTime + AshHold;
                // 숨이 끊겨도 불은 바로 꺼지지 않는다. 쓰러지는 동안 잦아들고, 검댕은 시체의 그을음에 자리를 넘긴다.
                if (_volumeFire is not null && age < crumble0)
                {
                    var (ebb, dark) = (1f - age / crumble0, MathF.Min(1f, age / CharTime));
                    var status = new RimLight.Affliction(0f, 1f, 0f, StableHash.ToUnit(c.Id.Key), BurnAnchor: foot,
                        BurnScale: BurnScale(c.Enemy), Soot: BurnSoot(c.Enemy) * (1f - dark * dark), Flare: BurnFlare(c.Enemy));
                    _rim?.Add(corpseTex, new Rectangle(src.X0, src.Y0, src.Width, src.Height), dest, c.Pos, a * ebb, status);
                    if (c.Enemy.Id == "skeleton_king" && _arken?.Body is null) _tendril.Status = status with { Burn = ebb };
                    AddBurnLight(f, c.Pos, c.Enemy.Radius ?? 8f, a * ebb * (0.4f + 0.6f * BurnFlare(c.Enemy)), c.Id.Slot);
                }
                if (age > crumble0 && c.Enemy.Rank == DefRank.Normal)
                {
                    var scale = c.Scale > 0f ? c.Scale : 1f;
                    var k = MathF.Min(1f, (age - crumble0) / AshCrumble);
                    // 누운 몸이 그림 칸 어디에 있는지는 그림마다 달라(발 기준점 위로 한참 올라간 것도 있음) 그 프레임의 불투명한 상자로 — 칸 빈 곳에서 시간을 버리거나 한순간에 사라지지 않게
                    var body = larva ? LarvaArt.Body(dest) : dug || slumped ? dest : OpaqueBox(corpseTex, src, dest);
                    DrawAsh(c, age, crumble0, body, scale, fogA, prim);
                    if (k >= 1f) continue;
                    if (noShadow is null) a *= 1f - k;
                    else front = new(body.Y0, 1f / MathF.Max(1f, body.Y1 - body.Y0), k, 1f / scale);
                }
            }
            SetAshPass(front.Z > 0f);
            if (burning) noShadow!.Parameters["AshFront"].SetValue(front);
            // 누운 뒤에만 몸 윤곽을 따라 짧은 접촉 그림자. 재로 잘린 부분과 시야 알파도 그대로 따른다.
            if (_room is not null && _shaderLight is { Ao: true })
            {
                var settled = Math.Clamp((age0 - fallTime + (clip.FrameTime ?? set.FrameTime)) * 6f, 0f, 1f);
                if (settled > 0f)
                {
                    var d = Math.Clamp(c.Scale, 0.75f, 2f);
                    for (var side = -1; side <= 1; side += 2)
                    {
                        var dx = side * d;
                        DrawUnit(batch, corpseTex, src, new RectF(dest.X0 + dx, dest.Y0 + d, dest.X1 + dx, dest.Y1 + d),
                                 default, a * settled * 0.18f, dest.Y1);
                    }
                }
            }
            DrawUnit(batch, corpseTex, src, dest, tint, a);
            var corpseSrc = new Rectangle(src.X0, src.Y0, src.Width, src.Height);
            // 시체는 바닥으로 쳐서 돌바닥의 결과 젖은 반사를 받는다. 모르덴은 서서 무너지고 누워도 높이가 있어, 그대로 두면 바닥이 몸에 비쳐 유령처럼 보인다.
            if (dug || c.Enemy.Id is "rotfeast" or "blackash" || c.Enemy.Id == "skeleton_king" && _arken?.Body is not null || _bladeWaves?.Covers(c.Pos, c.Tick * World.Dt) == true)
                _shaderLight?.AddGround(corpseTex, corpseSrc, dest, c.Pos.Y, relief, unit: true, flesh: relief is not null);
            f.Shapes.Add(new ShapeDraw(corpseTex, corpseSrc, dest, c.Pos, a * (1f - front.Z), false, false, FogShape: true));
            // 시체는 바닥과 같은 빛을 받는다. 숨진 순간 갑자기 어두워지지 않도록 적의 최소 밝기를 쓰러지는 동안 서서히 뺀다.
            var dim = c.Enemy.Id == IsellaFleshArt.Boss && _isella is not null ? _isella.Fading(elapsed) : 1f - MathF.Min(1f, elapsed / CorpseDimTime);
            if (c.Enemy.Id == "skeleton_king" && _arken?.Body is null) _tendril.Attach(f, Art, set, c.Variant, c.Facing, foot, c.Scale, corpseTex, src, tint, MathF.Min(dim, .99f));
            if (dim > 0f)
                f.Shapes.Add(new ShapeDraw(corpseTex, corpseSrc, dest, c.Pos, a * (1f - front.Z) * dim, false, true, FogShape: false, Enemy: true));
        }
        SetAshPass(false);
    }

    /// <summary>기던 좀비의 시체. 선 자세에서 쓰러지는 그림 대신 엎드린 채 숨지는 장을 쓴다.</summary>
    private bool LieDown(in CorpseSpawned c, float elapsed, ref Texture2D tex, ref RectI src, ref RectF dest)
    {
        var layout = CryptSheet.Zombie;
        if (c.PoseFrom < 0 || Art.Store.Meta(layout.MetaFile) is not { } meta) return false;
        var frame = Math.Min(c.PoseTo, c.PoseFrom + (int)(elapsed / ZombieBody.FrameTime));
        var rect = meta.Actions["combat"].Rect(FacingMath.ToColumn(c.Facing, 8), frame + 1);
        if (Art.FloorSheet(layout.Page(rect.Page)) is not { } sheet) return false;
        OssuaryPose.ApplyCombat(sheet, layout, rect, c.Pos, c.Scale, ref tex, ref src, ref dest);
        return true;
    }

    /// <summary>새끼가 나가고 남은 알껍질. 시체처럼 바닥에 붙어 바닥과 같은 빛을 받는다.</summary>
    private void DrawEggHusks(SpriteBatch batch, WorldFrame f)
    {
        for (var i = 0; i < (_larva?.Husks ?? 0); i++)
        {
            Texture2D tex = null!;
            RectI src = default;
            RectF dest = default;
            if (!_larva!.Husk(i, out var pos, out var age, ref tex, ref src, ref dest, out var a)) continue;
            a *= f.Fog ? FogMath.PosAlpha(f.World.Visibility, pos, f.StageTick, f.HeroDraw) : 1f;
            if (a <= 0f) continue;
            DrawUnit(batch, tex, src, dest, Rgb.White, a);
            var source = new Rectangle(src.X0, src.Y0, src.Width, src.Height);
            f.Shapes.Add(new ShapeDraw(tex, source, dest, pos, a, false, false, FogShape: true));
            var dim = 1f - MathF.Min(1f, age / CorpseDimTime);
            if (dim > 0f) f.Shapes.Add(new ShapeDraw(tex, source, dest, pos, a * dim, false, true, FogShape: false, Enemy: true));
        }
    }

    /// <summary>시체에서 적의 최소 밝기를 빼는 시간(초).</summary>
    private const float CorpseDimTime = 1.2f;
    /// <summary>다 쓰러진 몸이 주변 돌바닥만큼 가라앉기까지(초).</summary>
    private const float CorpseSettleTime = 1.6f;

    /// <summary>타 죽은 시체 색(그을림)·그을는 시간·잔불과 연기가 오르는 시간(초).</summary>
    private static readonly Rgb CharredTint = new(62, 48, 40);
    private const float CharTime = 0.6f, BurntSmokeTime = 2.6f;

    /// <summary>재로 부서짐: 죽음 동작 뒤 기다림·사라지는 시간(초), 재 조각 수·떠 있는 시간(초).</summary>
    private const float AshHold = 0.35f, AshCrumble = 1.3f, AshLife = 1.6f;
    private const float LastWords = 8.4f;   // 이셀라의 유언(7.4초)이 끝나고 1초에 걸쳐 시야 규칙으로 돌아간다

    /// <summary><paramref name="src"/> 칸의 불투명한(알파 ≥ 0.3) 부분이 <paramref name="dest"/> 에서 차지하는 월드 사각형. 모르면 <paramref name="dest"/> 그대로.</summary>
    private RectF OpaqueBox(Texture2D tex, RectI src, RectF dest)
    {
        if (Art.Store.Opaque(tex)?.Find(src) is not { } box) return dest;
        var (kx, ky) = ((dest.X1 - dest.X0) / src.Width, (dest.Y1 - dest.Y0) / src.Height);
        return new RectF(dest.X0 + (box.X0 - src.X0) * kx, dest.Y0 + (box.Y0 - src.Y0) * ky, dest.X0 + (box.X1 - src.X0) * kx, dest.Y0 + (box.Y1 - src.Y0) * ky);
    }
    private const int AshFlakes = 30;
    private static readonly Rgb AshDark = new(58, 54, 50), AshPale = new(128, 120, 112), AshEmber = new(255, 140, 50);

    /// <summary>
    /// 재 조각(2026-12-03): 타 들어가는 경계선이 지나갈 때 그 높이에서 하나씩 떨어져 나와, 위로 떠오르며 느려지고 바람에 한쪽으로 흩날리다 흐려진다.
    /// 셋에 하나는 처음에 불씨처럼 빛나다 식는다(빛 곱한 뒤 더하기). 자리·속도는 죽은 틱·자리 해시라 프레임마다 같다.
    /// </summary>
    private void DrawAsh(in CorpseSpawned c, float age, float crumble0, RectF body, float scale, float fogA, Primitives prim, bool impact = false)
    {
        var key = StableHash.Of((uint)c.Tick, (uint)(int)c.Pos.X, (uint)(int)c.Pos.Y);
        var flake = prim.Diamond;
        var flakeSrc = new RectI(0, 0, flake.Width, flake.Height);
        var wind = StableHash.ToUnit(StableHash.Of(key, 99u)) < 0.5f ? -1f : 1f;   // 시체마다 한쪽으로
        for (var i = 0; i < (impact ? 12 : AshFlakes); i++)
        {
            var u = (uint)i;
            var hb = StableHash.ToUnit(StableHash.Of(key, u, 31u));
            var born = crumble0 + hb * (impact ? 0.32f : AshCrumble);
            var life = (impact ? 0.8f : AshLife) * (0.7f + 0.6f * StableHash.ToUnit(StableHash.Of(key, u, 32u)));
            var tau = age - born;
            if (tau < 0f || tau >= life) continue;
            var hx = StableHash.ToSigned(StableHash.Of(key, u, 33u));
            var hv = StableHash.ToUnit(StableHash.Of(key, u, 34u));
            var ph = StableHash.ToUnit(StableHash.Of(key, u, 35u)) * MathF.Tau;
            var y0 = MathX.Lerp(body.Y0, body.Y1, hb);
            var rise = (28f + 46f * hv) * scale * (1f - MathF.Exp(-tau * 1.6f)) / 1.6f;
            var drift = wind * (10f + 16f * hv) * tau + MathF.Sin(tau * 3.2f + ph) * 4f * scale;
            var pos = new Vector2((body.X0 + body.X1) * 0.5f + hx * (body.X1 - body.X0) * 0.45f + drift, y0 - rise);
            var lt = tau / life;
            var fade = fogA * (1f - lt * lt);
            var sz = (0.65f + 0.7f * StableHash.ToUnit(StableHash.Of(key, u, 36u))) * scale;
            var flat = 0.55f + 0.45f * MathF.Abs(MathF.Sin(tau * 5f + ph));   // 뒤집히며 납작해졌다 넓어짐
            var color = Lerp(AshDark, AshPale, StableHash.ToUnit(StableHash.Of(key, u, 37u)));
            _alpha7.Add(new GlowDraw(flake, flakeSrc, new RectF(pos.X - sz, pos.Y - sz * flat, pos.X + sz, pos.Y + sz * flat), color, 0.9f * fade));
            if (i % 3 == 0 && tau < 0.5f && _lightTex is { } glow)
            {
                var r = sz * 2.4f;
                _additive.Add(new GlowDraw(glow, new RectI(0, 0, glow.Width, glow.Height), new RectF(pos.X - r, pos.Y - r, pos.X + r, pos.Y + r), AshEmber, 0.9f * fade * (1f - tau / 0.5f)));
            }
        }
    }

    /// <summary>얼어 죽은 적이 깨져 흩어지는 시간(초)·조각 수·몸이 번쩍이며 사라지는 시간.</summary>
    public const float ShatterTime = 0.95f, ShatterFlash = 0.12f;
    /// <summary>깨진 적이 남기는 가운데 물웅덩이 가로 반지름(월드 px, 몸 크기 1 기준).</summary>
    public const float ShatterPuddle = 26f;
    private const int ShardCount = 18;
    private static readonly Rgb ShardLight = new(200, 232, 255), ShardDeep = new(105, 155, 225), ShatterMist = new(165, 190, 215);

    /// <summary>
    /// 얼어 죽음(2026-11-30 사용자 "그래픽 좋게 — 원소별 죽음 연출"): 시체 대신 언 몸(선 그림, 하늘색)이 <see cref="ShatterFlash"/> 동안 번쩍이며 사라지고
    /// 몸 높이 곳곳에서 3D 얼음 조각이 튀어나와 구르다 멈춘다. 메시를 쓸 수 없으면 평면 조각 <see cref="ShardCount"/> 개로 대신한다.
    /// 자리·속도는 죽은 틱·자리 해시 — 프레임마다 같다.
    /// </summary>
    private void DrawShatter(SpriteBatch batch, WorldFrame f, in CorpseSpawned c, float fogA, Primitives prim)
    {
        var age = (f.StageTick - c.Tick + _alphaInterp) * World.Dt;
        if (age >= ShatterTime) return;
        var t = age / ShatterTime;
        var scale = c.Scale > 0f ? c.Scale : 1f;
        if (age < ShatterFlash)
        {
            var anim = new AnimClock { Clip = ClipKind.Idle, Time = 0f, Rate = 0f, Loop = false };
            if (UnitFrame(c.Sprites, ClipKind.Idle, anim, c.Facing, c.Variant, c.Scale, c.Pos, out var h, out var page, out var src, out var dest))
            {
                var k = 1f - age / ShatterFlash;
                var body = h.Pages[page];
                if (c.Enemy.Id == LarvaArt.EnemyId) _larva?.Apply(c, ref body, ref src, ref dest, out _);
                LastLook(c, ref body, ref src, ref dest);
                LieDown(c, 0f, ref body, ref src, ref dest);
                DrawUnit(batch, body, src, dest, Mul(c.Tint == default ? Rgb.White : c.Tint, FrozenBody), fogA * k);
                _glows.Add(new GlowDraw(body, src, dest, FrozenTint, 0.95f * fogA * k));
            }
        }
        var key = StableHash.Of((uint)c.Tick, (uint)(int)c.Pos.X, (uint)(int)c.Pos.Y);
        if (_puddles is not null)
        {
            // 녹은 물웅덩이(2026-12-01 사용자 "얼음 알갱이가 녹고 나면 물웅덩이 — 블리자드뿐 아니라"): 조각이 흐려지기 시작할 무렵(ShatterTime 의 절반) 가운데 큰 것 하나와 둘레 작은 것 둘
            var born = c.Tick * World.Dt + ShatterTime * 0.5f;
            _puddles.Add((2UL << 40) | key, c.Pos, born, ShatterPuddle * scale);
            for (var i = 0; i < 2; i++)
            {
                var a = StableHash.ToUnit(StableHash.Of(key, (uint)i, 21u)) * MathF.Tau;
                var d = (14f + 10f * StableHash.ToUnit(StableHash.Of(key, (uint)i, 22u))) * scale;
                _puddles.Add((3UL << 40) | ((ulong)i << 36) | key, c.Pos + new Vector2(MathF.Cos(a) * d, MathF.Sin(a) * d * 0.5f), born + 0.1f * (i + 1),
                    ShatterPuddle * scale * (0.4f + 0.2f * StableHash.ToUnit(StableHash.Of(key, (uint)i, 23u))));
            }
        }
        var ft = Math.Clamp((t - 0.5f) / 0.5f, 0f, 1f);
        var fade = fogA * (1f - ft * ft * (3f - 2f * ft));
        var crystals = _iceCrystals?.Shatter(c.Pos, age, scale, fade, key) == true;
        var shard = prim.Diamond;   // 방 메시나 결정 셰이더를 쓸 수 없는 경우의 대체 그림
        var shardSrc = new RectI(0, 0, shard.Width, shard.Height);
        for (var i = 0; !crystals && i < ShardCount; i++)
        {
            var u = (uint)i;
            var hx = StableHash.ToSigned(StableHash.Of(key, u, 1u));
            var hy = StableHash.ToUnit(StableHash.Of(key, u, 2u));
            var hs = StableHash.ToUnit(StableHash.Of(key, u, 3u));
            var hv = StableHash.ToUnit(StableHash.Of(key, u, 4u));
            var start = c.Pos + new Vector2(hx * 10f, -(6f + hy * 36f)) * scale;
            var vel = new Vector2(hx * 85f + StableHash.ToSigned(StableHash.Of(key, u, 5u)) * 35f, -(30f + hv * 85f)) * scale;
            var floor = c.Pos.Y + StableHash.ToSigned(StableHash.Of(key, u, 6u)) * 9f * scale;
            var pos = start + vel * age + new Vector2(0f, 0.5f * 430f * age * age);
            if (pos.Y > floor)
            {
                // 바닥에 닿은 뒤로는 그 자리(닿은 때 x)에 머묾
                var a2 = 0.5f * 430f;
                var landT = (-vel.Y + MathF.Sqrt(MathF.Max(0f, vel.Y * vel.Y + 4f * a2 * (floor - start.Y)))) / (2f * a2);
                pos = new Vector2(start.X + vel.X * landT, floor);
            }
            var w = (1.8f + hs * 2.6f) * scale;
            var hgt = w * (1.4f + 1.2f * StableHash.ToUnit(StableHash.Of(key, u, 7u)));
            var color = Lerp(ShardLight, ShardDeep, hs);
            _alpha7.Add(new GlowDraw(shard, shardSrc, new RectF(pos.X - w * 0.5f, pos.Y - hgt * 0.5f, pos.X + w * 0.5f, pos.Y + hgt * 0.5f), color, 0.95f * fade));
            if (_lightTex is { } glint && i % 2 == 0)
            {
                var r = w * 1.8f;
                _additive.Add(new GlowDraw(glint, new RectI(0, 0, glint.Width, glint.Height), new RectF(pos.X - r, pos.Y - r, pos.X + r, pos.Y + r), ShardLight, 0.55f * fade * (1f - t)));
            }
        }
        if (_lightTex is not { } puff) return;
        for (var i = 0; i < 3; i++)
        {
            var hx = StableHash.ToSigned(StableHash.Of(key, (uint)i, 11u));
            var hy = StableHash.ToUnit(StableHash.Of(key, (uint)i, 12u));
            var pos = c.Pos + new Vector2(hx * 12f * scale, -(8f + hy * 24f) * scale - age * 18f);
            var s = 22f * scale * (0.6f + 0.8f * t + 0.3f * hy);
            var pa = fogA * 0.3f * MathF.Sin(MathF.PI * MathF.Min(1f, t * 1.1f));
            _alpha7.Add(new GlowDraw(puff, new RectI(0, 0, puff.Width, puff.Height), new RectF(pos.X - s, pos.Y - s * 0.75f, pos.X + s, pos.Y + s * 0.75f), ShatterMist, pa));
        }
    }

    /// <summary>얼어 깨지거나 무너진 적의 몸이 아직 보이는 동안인가.</summary>
    internal static bool Fading(in CorpseSpawned c, int tick) => (tick - c.Tick) * World.Dt < (c.Vanish ? VanishTime : ShatterFlash);

    /// <summary>얼어 깨지거나 무너져 사라지는 3D 몸은 마지막 모습으로 그린다.</summary>
    private void LastLook(in CorpseSpawned c, ref Texture2D tex, ref RectI src, ref RectF dest)
    {
        Texture2D? relief = null;
        switch (c.Enemy.Id)
        {
            case MordenFleshArt.Boss: _morden?.Apply(c.Id.Key, c.Pos, c.Scale, ref tex, ref src, ref dest, ref relief); break;
            case IsellaFleshArt.Boss: _isella?.Apply(c.Id.Key, c.Pos, c.Scale, ref tex, ref src, ref dest); break;
            case Gravedigger.Id: _grave?.Apply(c.Id.Key, c.Pos, c.Scale, ref tex, ref src, ref dest); break;
            case Captain.Id: _captain?.Apply(c.Id.Key, c.Pos, c.Scale, ref tex, ref src, ref dest); break;
            case GhoulBody.Id: _ghoul?.Apply(c.Id.Key, c.Pos, c.Scale, ref tex, ref src, ref dest); break;
            case "skeleton_king": _arken?.Apply(c.Pos, ref tex, ref src, ref dest, ref relief); break;
        }
    }

    /// <summary>무너진 적이 사라지는 시간(초) — 2026-11-15 사용자 결정 "연기처럼 사라지는건?".</summary>
    public const float VanishTime = 0.7f;
    private static readonly Rgb VanishGrey = new(150, 145, 140);
    private static readonly Rgb SmokeColor = new(85, 80, 76);   // 빛 곱하기 뒤라 어둠 속에서도 보임 — 어둡게

    /// <summary>
    /// 무너짐(정리 안전장치·보스 처치 — <c>KillCause.Collapse</c>)으로 사라지는 적: 시체 대신 선 그림이 잿빛으로 바래며 <see cref="VanishTime"/> 동안 흐려지고,
    /// 그 자리에 연기 덩이 넷(빛 텍스처, 알파 — 7층)이 위로 피어오르며 퍼진다. 덩이 자리·크기는 죽은 틱·자리 해시라 프레임마다 같다.
    /// </summary>
    private void DrawVanish(SpriteBatch batch, WorldFrame f, in CorpseSpawned c, float fogA)
    {
        var age = (f.StageTick - c.Tick) * World.Dt;
        if (age >= VanishTime) return;
        var t = age / VanishTime;
        var anim = new AnimClock { Clip = ClipKind.Idle, Time = 0f, Rate = 0f, Loop = false };
        if (UnitFrame(c.Sprites, ClipKind.Idle, anim, c.Facing, c.Variant, c.Scale, c.Pos, out var h, out var page, out var src, out var dest))
        {
            var baseTint = c.Tint == default ? Rgb.White : c.Tint;
            var tint = new Rgb((byte)MathX.Lerp(baseTint.R, VanishGrey.R, MathF.Min(1f, t * 2f)), (byte)MathX.Lerp(baseTint.G, VanishGrey.G, MathF.Min(1f, t * 2f)),
                               (byte)MathX.Lerp(baseTint.B, VanishGrey.B, MathF.Min(1f, t * 2f)));
            var a = fogA * Math.Clamp(c.Alpha <= 0f ? 1f : c.Alpha, 0f, 1f) * (1f - t) * (1f - t);
            var body = h.Pages[page];
            if (c.Enemy.Id == LarvaArt.EnemyId && _larva is { } larva)
            {
                larva.Apply(c, ref body, ref src, ref dest, out var shown);
                if (shown <= 0f) return;   // 보스가 먼저 무너져 몸 밖으로 나오지 못한 알
            }
            LastLook(c, ref body, ref src, ref dest);
            LieDown(c, 0f, ref body, ref src, ref dest);
            DrawUnit(batch, body, src, dest, tint, a);
        }
        if (_lightTex is not { } puff) return;
        var key = StableHash.Of((uint)c.Tick, (uint)(int)c.Pos.X, (uint)(int)c.Pos.Y);
        var size = 26f * c.Scale;
        for (var i = 0; i < 4; i++)
        {
            var hx = StableHash.ToSigned(StableHash.Of(key, (uint)i, 1u));
            var hy = StableHash.ToUnit(StableHash.Of(key, (uint)i, 2u));
            var pos = c.Pos + new Vector2(hx * 14f * c.Scale, -10f - hy * 30f * c.Scale - age * 40f);
            var s = size * (0.7f + 0.9f * t + 0.3f * hy);
            var pa = fogA * 0.35f * MathF.Sin(MathF.PI * MathF.Min(1f, t * 1.2f));
            _alpha7.Add(new GlowDraw(puff, new RectI(0, 0, puff.Width, puff.Height), new RectF(pos.X - s, pos.Y - s * 0.8f, pos.X + s, pos.Y + s * 0.8f), SmokeColor, pa));
        }
    }

    /// <summary>
    /// 3층 획득물(설계서 6.9·6.19, 기획 11.1·11.4): <see cref="PickupDef.Floor"/> 원작 그림이 있으면 그것(<see cref="PickupArt.FloorFrame"/> — 떨어짐 애니 → 마지막 프레임, 보석은 그 프레임 하나,
    /// 열린 상자는 빈 상자), 못 쓰면 <see cref="PickupDef.Draw"/> 대체(exe PNG·코드 마름모 — 열린 상자는 흐리게). 경험치 보석은 <c>draw.color</c> 가산 빛(7층, 원작 돌이면 0.6배).
    /// 금화는 놓인 뒤 작은 반사광을 반복한다. 시야 밖이면 빛까지 그리지 않는다(기획 11.1 시야 규칙).
    /// </summary>
    private const float PickupBlinkSeconds = 3f;

    private void DrawPickups(SpriteBatch batch, WorldFrame f, Primitives prim)
    {
        var w = f.World;
        foreach (var p in w.Pickups.Items)
        {
            if (p.Removed) continue;
            var pos = Vector2.Lerp(p.PrevPos, p.Pos, _alphaInterp);
            var fogA = f.Fog ? FogMath.PosAlpha(w.Visibility, pos, f.StageTick, f.HeroDraw) : 1f;
            if (fogA <= 0f) continue;
            // 사라지기 직전 깜빡임(2026-11-24 "일정 시간 지나면 사라지게") — 끝 몇 초, 남은 시간이 짧을수록 빠르게
            if (Core.Sim.Pickups.PickupsSystem.LifeLeft(w, p) is var left && left < PickupBlinkSeconds)
                fogA *= MathF.Sin(f.StageTick * World.Dt * (8f + 10f * (1f - left / PickupBlinkSeconds))) > 0f ? 1f : 0.25f;
            var opened = p.Emptied;
            var shapesBefore = f.Shapes.Count;
            // 쏟아진 물약은 금화 더미 옆에 제 그림으로 떨어진다. 더미보다 앞에 서므로 더미를 그린 뒤에 그린다.
            var potions = p.Potions ?? [];
            var floor = PickupArt.Floor(p.Def, p.Value, opened, potions.Length);
            var floorDrawn = DrawPickupFloor(batch, f, p.Def, floor, p.Age, p.Id.Key, pos, fogA, out var frame1, out var bodyY);
            if (!floorDrawn) DrawPickupFallback(batch, f, prim, p, pos, opened ? fogA * 0.45f : fogA);
            GemGlow(p.Def, pos, PickupArt.GlowScale(p.Def, floorDrawn) * fogA);
            if (p.Def.Kind == PickupKind.Gold && f.Shapes.Count > shapesBefore) GoldGlints(prim, p, f.Shapes[^1].Dest, fogA);
            // 그림자(2026-11-29 사용자 "그림자도 마찬가지로 — 포션이나 파편도", "금은 그림자만"): 야광 물체·shadow 물체는 이번에 넣은 모양이 빛 반대쪽으로 그림자를 드리운다
            if ((p.Def.Glow is not null || p.Def.Shadow) && f.Shapes.Count > shapesBefore && _arena is not null && _arena.Iso.IsInsideMap(pos))
                f.Shapes[^1] = f.Shapes[^1] with { Caster = true };
            if (p.Def.Glow is { } glow && !opened && p.Age >= glow.From) PickupGlow(f, p.Def, p.Age, p.Id.Key, pos, fogA, glow, PickupArt.Light(p.Def, p.Value, potions.Length), shapesBefore, floorDrawn ? floor : null, frame1);
            if (!opened && floorDrawn)
                for (var i = 0; i < potions.Length; i++)
                    if (p.Def.Bottles is { } bottles) DrawChestBottle(batch, f, p, bottles, PickupArt.BottleCell(PickupArt.Heap(p.Def, p.Value, potions.Length), i, potions[i]), floor!, frame1, pos, bodyY, fogA);
                    else DrawSpilledPotion(batch, f, p, potions[i], i, pos, fogA);
            if (p.Def.Beam is { } beam && p.Age >= PickupArt.LandTime) _lootLights.AddBeam(ArtScale.RoundToTarget(pos, _scale), beam, fogA, p.Age - PickupArt.LandTime, p.Id.Key);
        }
    }

    /// <summary>획득물 바닥 그림 한 장(<see cref="PickupArt.Floor"/>)과 그 모양(안개·그림자·입체 빛). 그림이 없으면 false.</summary>
    private bool DrawPickupFloor(SpriteBatch batch, WorldFrame f, PickupDef def, IconDef? floor, float age, uint key, Vector2 pos, float fogA, out int frame1, out float bodyY)
    {
        (frame1, bodyY) = (1, pos.Y);
        if (floor?.Sprite.Def is not { } fs || !Art.TryGetSprite(fs, "", out var fh)) return false;
        frame1 = PickupArt.FloorFrame(floor, fs.Frames, age, def.FloorFps);
        if (!Art.Source(fs, fh, PickupArt.Variant(floor, key), frame1, out var page, out var src, out var dest, ArtScale.RoundToTarget(pos, _scale), floor.Scale ?? 1f)) return false;
        // 떠 있는 동안에도 깊이는 떨어질 자리로 잰다. 그림 아래 끝으로 재면 뒤쪽 벽에 파묻힌다.
        bodyY = MathF.Max(dest.Y1, pos.Y);
        DrawUnit(batch, fh.Pages[page], src, dest, floor.Tint ?? Rgb.White, fogA, bodyY);
        f.Shapes.Add(new ShapeDraw(fh.Pages[page], new Rectangle(src.X0, src.Y0, src.Width, src.Height), dest, pos, fogA, false, true, FogShape: true));
        // 직접 구운 전리품은 유닛처럼 입체로 빛을 받고, 뒤에서 솟는 빛기둥을 제 모양대로 가린다.
        if (def.FloorFps is not null) _shaderLight?.AddGround(fh.Pages[page], new Rectangle(src.X0, src.Y0, src.Width, src.Height), dest, pos.Y, unit: true);
        // 보석 돌: 어두운 회색 돌에 색을 곱하면 탁해서(미리보기) 같은 그림을 등급 색으로 가산 한 겹 더 — 회색조 변종 대신(13장 WP5 단계 2 기록)
        if (def.Kind == PickupKind.Xp && floor.Tint is { } gemTint) _glows.Add(new GlowDraw(fh.Pages[page], src, dest, gemTint, GemLift * fogA));
        return true;
    }

    /// <summary>상자에 꽂힌 물약 한 병. 상자 그림과 칸·프레임이 같아 그대로 겹치고, 앞을 가리는 금화와 테두리는 그림에서 이미 빠져 있다.</summary>
    private void DrawChestBottle(SpriteBatch batch, WorldFrame f, Pickup p, PickupBottlesDef bottles, int cell, IconDef floor, int frame1, Vector2 pos, float bodyY, float fogA)
    {
        var at = ArtScale.RoundToTarget(pos, _scale);
        if (bottles.Sprite.Def is { } bs && Art.TryGetSprite(bs, "", out var bh) && Art.Source(bs, bh, cell, frame1, out var page, out var src, out var dest, at, floor.Scale ?? 1f))
            DrawUnit(batch, bh.Pages[page], src, dest, Rgb.White, fogA, bodyY);
        if (bottles.Light?.Def is { } ls && Art.TryGetSprite(ls, "", out var lh) && Art.Source(ls, lh, cell, frame1, out var lp, out var lightSrc, out var lightDest, at, floor.Scale ?? 1f))
            _lootLights.AddLiquid(lh.Pages[lp], lightSrc, lightDest, pos, bottles.Body * GlowPulseAt(f, StableHash.Of(p.Id.Key, (uint)cell)), fogA, StableHash.Of(p.Id.Key, (uint)cell));
    }

    /// <summary>보급 상자에서 쏟아진 물약 한 병 — 바닥에 떨어진 물약과 같은 그림·빛·그림자.</summary>
    private void DrawSpilledPotion(SpriteBatch batch, WorldFrame f, Pickup p, PickupKind kind, int index, Vector2 pos, float fogA)
    {
        PickupDef? def = null;
        foreach (var d in f.World.Defs.Pickups.All)
            if (d.Kind == kind) { def = d; break; }
        if (def is null) return;
        var (at, key, shapesBefore) = (pos + PickupArt.SpillSpot(index), StableHash.Of(p.Id.Key, 71u + (uint)index), f.Shapes.Count);
        var floor = PickupArt.Floor(def, 0);
        if (!DrawPickupFloor(batch, f, def, floor, p.Age, key, at, fogA, out var frame1, out _)) return;
        if (_arena is not null && _arena.Iso.IsInsideMap(at)) f.Shapes[^1] = f.Shapes[^1] with { Caster = true };
        if (def.Glow is { } glow) PickupGlow(f, def, p.Age, key, at, fogA, glow, glow.Light, shapesBefore, floor, frame1);
    }

    private static float GlowPulseAt(WorldFrame f, uint key) =>
        1f + GlowPulse * MathF.Sin(f.StageTick * World.Dt * GlowPulseSpeed + StableHash.ToUnit(StableHash.Of(key, 41u)) * MathF.Tau);

    /// <summary>야광 일렁임: 1 ± 이 값, 초당 각속도(물체마다 위상 엇갈림).</summary>
    private const float GlowPulse = 0.18f, GlowPulseSpeed = 2.4f;
    /// <summary>야광 바닥 빛 높이(월드 px — 병 높이쯤)·둘레 번짐 반경(바닥 빛 반경 배)·번짐 세기.</summary>
    private const float GlowLightHeight = 12f, GlowHaloScale = 0.35f, GlowHaloAlpha = 0.5f;

    /// <summary>
    /// 획득물 야광(2026-11-29 사용자 "포션, 파편 주변에 광원효과 — 야광 느낌"): 바닥을 비추는 점 빛(셰이더 빛 — 벽 그림자·법선을 탐) + 그림에 같은 색 덧칠 + 둘레 번짐,
    /// 병과 상자에 든 것은 덧칠 대신 약액과 마법서만 빛난다(2026-12-23 사용자 "포션은 액체에서 빛이 나면 좋겠음" — <see cref="PickupArt.Light"/>).
    /// 모두 천천히 숨 쉼. 그림자는 DrawPickups 가 켠다 — 자기 빛은 발과 같은 자리라 자기 그림자는 없다.
    /// </summary>
    private void PickupGlow(WorldFrame f, PickupDef def, float age, uint key, Vector2 pos, float fogA, PickupGlowDef glow, DefRef<SpriteDef>? shine, int shapesBefore, IconDef? floor, int frame1)
    {
        if (fogA <= 0f) return;
        var pulse = glow.Heartbeat ? PickupArt.Heartbeat(age - glow.From) : GlowPulseAt(f, key);
        if (def.Beam is not null)
        {
            // 빛기둥이 서는 물건: 떨어지는 동안은 어둡다가 닿는 순간 바닥이 한 번 환해진다.
            var landed = age - PickupArt.LandTime;
            pulse *= landed < 0f ? 0.25f : 1f + 1.1f * MathF.Exp(-landed * 5f);
        }
        else if (glow.From > 0f) pulse *= Math.Clamp((age - glow.From) * 5f, 0f, 1f);
        f.ShortLights.Add(new PointLight(pos, glow.Radius, glow.Color, glow.Intensity * pulse * fogA, GlowLightHeight));
        var liquid = false;
        if (floor is not null && shine?.Def is { } ls && Art.TryGetSprite(ls, "", out var lh)
            && Art.Source(ls, lh, PickupArt.Variant(floor, key), frame1, out var page, out var src, out var dest, ArtScale.RoundToTarget(pos, _scale), floor.Scale ?? 1f))
        {
            _lootLights.AddLiquid(lh.Pages[page], src, dest, pos, glow.Body * pulse, fogA, key);
            liquid = true;
        }
        var center = pos - new Vector2(0f, GlowLightHeight);
        if (f.Shapes.Count > shapesBefore)
        {
            var s = f.Shapes[^1];
            // 덧칠·번짐은 깊이를 안 보는 7층이라 앞 벽 뒤 물체면 벽 위로 비친다 — 앞 벽이 덮으면 뺀다(바닥 빛은 벽 그림자를 타니 그대로)
            if (FrontWallCovers(s.Dest)) return;
            center = s.Dest.Center;
            if (!liquid) _glows.Add(new GlowDraw(s.Texture, new RectI(s.Source.X, s.Source.Y, s.Source.Right, s.Source.Bottom), s.Dest, glow.Color, glow.Body * pulse * fogA));
        }
        if (_lightTex is { } light)
        {
            var half = glow.Radius * GlowHaloScale * pulse;
            _additive.Add(new GlowDraw(light, new RectI(0, 0, light.Width, light.Height), new RectF(center.X - half, center.Y - half, center.X + half, center.Y + half),
                                       glow.Color, GlowHaloAlpha * MathF.Min(1f, glow.Intensity / 0.8f) * fogA));
        }
    }

    /// <summary>놓인 금화의 작은 금빛 반사. 개체별 시차를 두고, 시야 알파를 따라 어둠 합성 뒤에 그린다.</summary>
    private void GoldGlints(Primitives prim, Pickup p, RectF heap, float alpha)
    {
        if (p.Age < PickupArt.LandTime + 0.3f) return;
        var color = new Rgb(255, 214, 122);
        Glow(prim, heap.Center, 4f + heap.Width * 0.55f, color, 0.11f * alpha);
        var phase = StableHash.ToUnit(StableHash.Of(p.Id.Key, 17u)) * 1.8f;
        var src = new RectI(0, 0, prim.Light.Width, prim.Light.Height);
        for (var i = 0; i < Math.Clamp((int)(heap.Width / 5f), 2, 5); i++)
        {
            var cycle = (p.Age + phase + i * 0.6f) % 2.4f;
            if (cycle >= 0.38f) continue;
            var pulse = MathF.Sin(MathF.PI * cycle / 0.38f);
            var a = pulse * pulse * alpha;
            var key = StableHash.Of(p.Id.Key, (uint)i, 29u);
            var c = heap.Center + new Vector2(StableHash.ToSigned(key) * heap.Width * 0.36f,
                StableHash.ToSigned(StableHash.Of(key, 3u)) * heap.Height * 0.3f);
            var size = 1.3f + 1.4f * pulse;
            _additive.Add(new GlowDraw(prim.Light, src, new RectF(c.X - size, c.Y - 0.45f, c.X + size, c.Y + 0.45f), color, a));
            _additive.Add(new GlowDraw(prim.Light, src, new RectF(c.X - 0.45f, c.Y - size, c.X + 0.45f, c.Y + size), Rgb.White, a));
            Glow(prim, c, 1.4f, color, 0.7f * a);
        }
    }

    /// <summary>대체 그림(<c>draw</c> — exe PNG 반복 그림 또는 코드 마름모). 단계 1 그대로.</summary>
    private void DrawPickupFallback(SpriteBatch batch, WorldFrame f, Primitives prim, Pickup p, Vector2 pos, float alpha)
    {
        var d = p.Def.Draw;
        var tint = d.Tint ?? d.Color ?? Rgb.White;
        if (d.Sprite?.Def is { } sprite && Art.TryGetSprite(sprite, "", out var h))
        {
            var frame1 = d.Frame ?? Math.Min(sprite.Frames, 1 + (int)(p.Age / ProjectileFrameTime));
            if (Art.Source(sprite, h, 0, frame1, out var page, out var src, out var dest, ArtScale.RoundToTarget(pos, _scale), d.Scale))
            {
                DrawUnit(batch, h.Pages[page], src, dest, tint, alpha);
                f.Shapes.Add(new ShapeDraw(h.Pages[page], new Rectangle(src.X0, src.Y0, src.Width, src.Height), dest, pos, alpha, false, true, FogShape: true));
            }
            return;
        }
        // 코드 그림(보석 "gem" 등): 작은 마름모
        var size = d.Size is { } sz ? new Vector2(sz.X, sz.Y) : new Vector2(10, 14);
        size *= d.Scale;
        var rect = new RectF(pos.X - size.X * 0.5f, pos.Y - size.Y, pos.X + size.X * 0.5f, pos.Y);
        BatchX.Blit(batch, prim.Diamond, rect, new Rectangle(0, 0, prim.Diamond.Width, prim.Diamond.Height), tint.ToXna(alpha));
        f.Shapes.Add(new ShapeDraw(prim.Diamond, new Rectangle(0, 0, prim.Diamond.Width, prim.Diamond.Height), rect, pos, alpha, false, true, FogShape: true));
    }

    /// <summary>
    /// 경험치 보석 가산 빛(7층 — 어둠·안개 곱하기 뒤라 어두운 바닥에서도 보인다). 크기 = 마름모 크기의 3.2배 지름, 밝기 0.8 — <paramref name="k"/> 배(원작 돌 0.6 × 안개 알파).
    /// 첫 값 — <c>--preview sprites</c> 로 맞춤(기획 v0.9.3 "은은하게").
    /// </summary>
    private void GemGlow(PickupDef def, Vector2 pos, float k)
    {
        if (k <= 0f || _lightTex is null || def.Draw.Color is not { } color) return;
        var size = def.Draw.Size is { } sz ? MathF.Max(sz.X, sz.Y) : 14f;
        var half = size * 1.6f * MathF.Sqrt(k);
        var c = pos - new Vector2(0f, size * 0.5f);
        _additive.Add(new GlowDraw(_lightTex!, new RectI(0, 0, _lightTex!.Width, _lightTex.Height), new RectF(c.X - half, c.Y - half, c.X + half, c.Y + half), color, 0.8f * k));
    }

    /// <summary>원작 돌 보석 위에 같은 그림을 등급 색으로 가산하는 세기(첫 값 — 미리보기로 맞춤).</summary>
    public const float GemLift = 1f;

    /// <summary>빛 텍스처(<see cref="Primitives.Light"/>) — 3층에서 7층 목록에 넣을 때 쓴다.</summary>
    private Texture2D? _lightTex;
    private Texture2D? _ringTex;

    // ── 4층 y 정렬 ────────────────────────────────────────────

    private void DrawLayer4(SpriteBatch batch, WorldFrame f, Primitives prim)
    {
        var w = f.World;
        _items.Clear();
        var heroSort = _arena is null ? f.HeroDraw.Y : DrawOrder.UnitSortY(_arena.Table, _arena.Iso, f.HeroDraw);
        _items.Add(new DrawItem(heroSort, -1, DrawKind.Hero, 0));
        var enemies = w.Enemies.Items;
        for (var i = 0; i < enemies.Length; i++)
        {
            var e = enemies[i];
            if (e.Removed || e.Dead) continue;
            if (_arena is not null && !_arena.Iso.IsInsideMap(e.Pos)) continue;   // 맵 밖 입장 중은 0b·5층
            var draw = Vector2.Lerp(e.PrevPos, e.Pos, _alphaInterp);
            var eggLift = 0f;
            if ((e.InEgg || e.Crawling) && !EggAt(w, e, ref draw, ref eggLift)) continue;
            if (draw.X < f.View.X0 - 200 || draw.X > f.View.X1 + 200 || draw.Y < f.View.Y0 - 100 || draw.Y > f.View.Y1 + 300) continue;
            var sort = _arena is null ? draw.Y : DrawOrder.UnitSortY(_arena.Table, _arena.Iso, draw);
            _items.Add(new DrawItem(sort, (int)e.Id.Key, DrawKind.Enemy, i));
        }
        if (_room is null) _arena?.CollectLayer4(f.View, _items);   // 3D 방이면 벽·기둥은 메시가 그림
        var doorY = float.NegativeInfinity;
        if (w.Room?.Shop?.Place is { } shopPlace)
        {
            // 상인 문은 전투 중에도 벽 바로 앞에 그린다.
            var doorSort = shopPlace.Door + shopPlace.Inward * 4f;
            doorY = _arena is null ? doorSort.Y : DrawOrder.UnitSortY(_arena.Table, _arena.Iso, doorSort);
            _items.Add(new DrawItem(doorY, int.MaxValue - 1, DrawKind.Merchant, 1));
        }
        if (MerchantSpot(w) is { } shopSpot)
        {
            // 발이 문턱에 걸친 첫 프레임에도 문 안쪽의 검은 면을 상인보다 먼저 그린다.
            var sort = _arena is null ? shopSpot.Y : DrawOrder.UnitSortY(_arena.Table, _arena.Iso, shopSpot);
            _items.Add(new DrawItem(MathF.Max(sort, doorY), int.MaxValue, DrawKind.Merchant, 0));
        }
        for (var i = 0; i < Residents.Count; i++)
            _items.Add(new DrawItem(_arena is null ? Residents[i].Pos.Y : DrawOrder.UnitSortY(_arena.Table, _arena.Iso, Residents[i].Pos), int.MaxValue - 2 - i, DrawKind.Resident, i));
        for (var i = 0; i < (_knight?.Pieces.Count ?? 0); i++)
            _items.Add(new DrawItem(_arena is null ? _knight!.Pieces[i].At.Y : DrawOrder.UnitSortY(_arena.Table, _arena.Iso, _knight!.Pieces[i].At), int.MinValue + 1 + i, DrawKind.Statue, i));
        for (var i = 0; i < (_arken?.Pieces.Count ?? 0); i++)
            _items.Add(new DrawItem(_arena is null ? _arken!.Pieces[i].At.Y : DrawOrder.UnitSortY(_arena.Table, _arena.Iso, _arken!.Pieces[i].At), int.MinValue + 1 + i, DrawKind.Statue, -1 - i));
        CollectGrates(f);
        _graveDirt.Settle((f.StageTick + _alphaInterp) * World.Dt);
        for (var i = 0; i < _graveDirt.Lumps.Count; i++)
            _items.Add(new DrawItem(_graveDirt.Lumps[i].Foot.Y, int.MinValue + 1000 + i, DrawKind.Clod, i));
        System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_items).Sort(DrawItem.Comparer.Compare);

        _heroSprite = null;
        var veiled = false;
        var through = Clearing.HeroThrough;
        foreach (var it in _items)
        {
            if (it.Kind == DrawKind.Enemy) veiled |= _heroSprite is not null && Clearing.Veils(f.HeroDraw, enemies[it.Index].Pos);
            else if (it.Kind == DrawKind.Statue && it.Index < 0 && _arken!.Sheer(-1 - it.Index)) (veiled, through) = (veiled || _heroSprite is not null, _heroSprite is not null ? .86f : through);   // 닫히는 문짝은 크고 어두워, 너머의 주인공을 더 또렷이 비춘다
            else if (it.Kind != DrawKind.Clod) ShowVeiled();   // 창살이나 문은 주인공을 그대로 가린다
            switch (it.Kind)
            {
                case DrawKind.Hero: DrawHero(batch, f); break;
                case DrawKind.Enemy: DrawEnemy(batch, f, enemies[it.Index], prim); break;
                case DrawKind.Merchant:
                    if (it.Index == 0) DrawMerchant(batch, f, prim);
                    else DrawShopDoor(batch, f, prim);
                    break;
                case DrawKind.Grate: DrawGrate(batch, it, _grateDraws); break;
                case DrawKind.Resident: DrawResident(batch, f, Residents[it.Index]); break;
                case DrawKind.Clod:
                    if (Art.Store.Load(GraveDirtArt.File) is { } clods) GraveDirtArt.DrawLump(batch, prim, clods, Art.Store.Load(GraveDirtArt.RubbleFile), _graveDirt.Lumps[it.Index], _room is not null);
                    break;
                case DrawKind.Statue: DrawStatue(batch, f, it.Index < 0 ? _arken!.Pieces[-1 - it.Index] : _knight!.Pieces[it.Index]); break;
                default:
                    // 벽은 늘 불투명(2026-11-13 — 가려진 유닛은 UnitOutlines 윤곽선)
                    _arena!.DrawItem(batch, it.Index, prim, 1f);
                    if (_shaderLight is not null) _arena.AddGround(_shaderLight, it.Index);
                    break;
            }
        }
        ShowVeiled();
        CollectEscorts(f);
        _graveSweep.Knight.Show(f, (f.StageTick + _alphaInterp) * World.Dt);

        // 앞을 막아선 적 너머로 주인공을 옅게 한 번 더 그린다. 가리지 않은 자리는 같은 그림이 겹쳐 그대로 보이고, 벽은 깊이 검사로 계속 가린다.
        void ShowVeiled()
        {
            if (veiled && _room is not null && _heroSprite is { } h) DrawUnit(batch, h.Texture, h.Source, h.Dest, Rgb.White, through, f.HeroDraw.Y);
            if (_heroSprite is not null) (veiled, _heroSprite) = (false, null);
        }
    }

    /// <summary>앞(화면 아래) 안쪽 벽·앞 턱이 겹친 유닛(7.7 ④ — 최소 밝기·발광을 건너뜀).</summary>
    private bool FrontWallCovers(RectF unit)
    {
        if (_arena is null) return false;
        foreach (var i in _arena.VisibleWalls)
        {
            var it = _arena.Items[i];
            if (it.Group == WallGroup.Back) continue;
            var r = _arena.ItemRect(it);
            if (_arena.SortY(it) > unit.Y1 && WallFade.Overlaps(r, unit)) return true;
        }
        return false;
    }

    // ── 4층 상인·창살(단계 2 wp5) ──────────────────────────────────

    /// <summary>
    /// 상인이 서는 자리(기획 11.7 "상인이 서는 자리"): 상인 방(<c>Room.Shop</c>)의 보상·문 단계에 <c>Room.RewardSpot</c>. 아니면 null.
    /// 2026-11-28 행상 문 자리(<c>ShopState.Place</c>)가 있으면 문에서 서는 자리로 걸어 나오는 자리(문이 반쯤 열리기 전엔 null — 안 보임).
    /// </summary>
    private Vector2? MerchantSpot(World w)
    {
        if (w.Room is not { Shop: { } shop, Phase: RoomPhase.Reward or RoomPhase.Doors } room) return null;
        return shop.Place is null ? room.RewardSpot : shop.MerchantPos(w.Tick + _alphaInterp);
    }

    /// <summary>
    /// 상인 서기 반복(충돌 없음 — 그림만). 행상이 문에서 걸어 나오는 동안은 걷기 클립(있으면 — 방 안쪽 방향). 그림이 없으면 코드 그림
    /// (2026-11-28 구울 넝마주이 자리 그림 — 구부정한 몸·등짐·머리, 걸을 때 흔들림).
    /// </summary>
    private void DrawMerchant(SpriteBatch batch, WorldFrame f, Primitives prim)
    {
        var w = f.World;
        if (MerchantSpot(w) is not { } spot || w.Room!.Shop is not { } shop) return;
        var fogA = f.Fog ? FogMath.PosAlpha(w.Visibility, spot, f.StageTick, f.HeroDraw) : 1f;
        if (fogA <= 0f) return;
        var tick = w.Tick + _alphaInterp;
        var walking = shop.Walking(tick);
        var set = w.Defs.Merchants.TryGet(shop.MerchantId, out var m) ? m.Sprite?.Def : null;
        // 문 안의 그늘에서 나올 때 몸과 허리 등불을 함께 밝힌다.
        var tint = Rgb.White;
        if (shop.Place is not null)
        {
            var reveal = Math.Clamp((tick - shop.DoorTick - ShopState.DoorOpenTicks * 0.5f) / ShopState.DoorOpenTicks, 0f, 1f);
            reveal *= reveal * (3f - 2f * reveal);
            tint = Lerp(new Rgb(96, 82, 72), Rgb.White, reveal);
            f.ShortLights.Add(new PointLight(spot, 76f, new Rgb(255, 163, 78), 0.23f * reveal * fogA, 24f));
        }
        // 걸어 나오는 동안 walk, 멈추면 greet 한 번 → idle 반복
        var clip = set?.Clips.Idle;
        var since = tick * World.Dt;   // 그 클립을 시작한 뒤 지난 초
        if (walking && set?.Clips.Walk is { } walkClip)
        {
            clip = walkClip;
            since = (tick - shop.DoorTick - ShopState.DoorOpenTicks * 0.5f) * World.Dt;
        }
        else if (shop.Place is not null && shop.DoorTick >= 0 && set is not null)
        {
            var after = (tick - shop.ArriveTick) * World.Dt;
            var greet = set.Clips.Greet;
            var greetLen = greet is null ? 0f : greet.Sprite.Def.Frames * (greet.FrameTime ?? set.FrameTime);
            if (greet is not null && after >= 0f && after < greetLen) (clip, since) = (greet, after);
            else since = after - greetLen;
        }
        if (clip?.Sprite.Def is { } sprite && Art.TryGetSprite(sprite, "", out var h))
        {
            var ft = clip.FrameTime ?? (set is null ? MerchantFrameTime : set.FrameTime);
            var frame1 = 1 + (int)(MathF.Max(0f, since) / MathF.Max(1e-3f, ft)) % Math.Max(1, sprite.Frames);
            // 문을 나와 손님 쪽을 본다.
            var dir = sprite.Directions > 1 && shop.Place is { } face ? FacingMath.ToColumn(face.Inward, sprite.Directions) : 0;
            if (Art.Source(sprite, h, dir, frame1, out var page, out var src, out var dest, ArtScale.RoundToTarget(spot, _scale), 1f))
            {
                // 2026-11-28 적과 같은 길: 발 깊이·빛 계산의 몸 자리(없으면 바닥 빛이 몸 위에 깔려 비쳐 보임)·그림자
                DrawUnit(batch, h.Pages[page], src, dest, tint, fogA, spot.Y);
                _shaderLight?.AddGround(h.Pages[page], new Rectangle(src.X0, src.Y0, src.Width, src.Height), dest, spot.Y, unit: true);
                f.Shapes.Add(new ShapeDraw(h.Pages[page], new Rectangle(src.X0, src.Y0, src.Width, src.Height), dest, spot, fogA, false, !FrontWallCovers(dest), FogShape: true,
                                           Caster: _arena is not null && _arena.Iso.IsInsideMap(spot)));
            }
            return;
        }
        var depth = _room is null ? 0f : Math.Clamp(spot.Y / 4096f, 1e-5f, 1f);
        var bob = walking ? MathF.Abs(MathF.Sin(tick * World.Dt * 9f)) * 2f : 0f;
        var p = spot - new Vector2(0f, bob);
        var px = new Rectangle(0, 0, 1, 1);
        BatchX.Blit(batch, prim.Pixel, new RectF(p.X - 13, p.Y - 50, p.X + 3, p.Y - 22), px, new Rgb(78, 58, 38).ToXna(fogA), depth);    // 등짐
        BatchX.Blit(batch, prim.Pixel, new RectF(p.X - 8, p.Y - 38, p.X + 9, p.Y), px, new Rgb(58, 66, 54).ToXna(fogA), depth);           // 구부정한 몸
        Disc(batch, prim.Circle, p - new Vector2(-6f, 40f), new Vector2(14f, 13f), new Rgb(104, 112, 90).ToXna(fogA), depth);          // 앞으로 내민 머리
        Disc(batch, prim.Circle, p - new Vector2(10f, 20f), new Vector2(7f, 7f), new Rgb(240, 190, 90).ToXna(fogA), depth);            // 허리 등불
    }

    private void DrawResident(SpriteBatch batch, WorldFrame f, Resident who)
    {
        if (who.Set.Clips.Idle is not { } clip || clip.Sprite.Def is not { } sprite || !Art.TryGetSprite(sprite, "", out var h)) return;
        var lift = LiftAt(f.World, who.Pos);
        var frame = 1 + (int)((f.World.Tick + _alphaInterp) * World.Dt / MathF.Max(1e-3f, clip.FrameTime ?? who.Set.FrameTime)) % Math.Max(1, sprite.Frames);
        var dir = sprite.Directions > 1 ? FacingMath.ToColumn(who.Facing, sprite.Directions) : 0;
        if (!Art.Source(sprite, h, dir, frame, out var page, out var src, out var dest, ArtScale.RoundToTarget(who.Pos - new Vector2(0f, lift), _scale), 1f)) return;
        if (dest.X1 < f.View.X0 || dest.X0 > f.View.X1 || dest.Y1 < f.View.Y0 || dest.Y0 > f.View.Y1) return;
        var part = new Rectangle(src.X0, src.Y0, src.Width, src.Height);
        DrawUnit(batch, h.Pages[page], src, dest, Rgb.White, 1f, who.Pos.Y);
        _shaderLight?.AddGround(h.Pages[page], part, dest, who.Pos.Y, unit: true);
        f.Shapes.Add(new ShapeDraw(h.Pages[page], part, dest, who.Pos, 1f, false, true, FogShape: true, Caster: true) { Lift = lift });
    }

    // 아르켄의 유령 호위대. 방패 해골의 그림을 푸른 빛으로 겹치고, 달릴 때는 지나온 자리에 옅은 꼬리를 남긴다.
    private void CollectEscorts(WorldFrame f)
    {
        foreach (var (at, much) in _arken?.Gleams ?? []) f.ShortLights.Add(new PointLight(at, 96f, new Rgb(255, 176, 84), .85f * much, 44f));
        _arken?.Shine.Lights(f.ShortLights);
        if (_arken is not { Escorts.Count: > 0 } || !f.World.Defs.Enemies.TryGet("skeleton_guard", out var guard)) return;
        float tick = f.World.Tick - 1 + _alphaInterp;
        foreach (var line in _arken.Escorts)
        {
            var way = MathX.NormalizeOr(new(line.Axis.X, line.Axis.Y / FacingMath.IsoYScale), Vector2.UnitX);
            float run = line.Go == 0 ? 0f : Math.Clamp((tick - line.Go) * World.Dt / .2f, 0f, 1f), clock = MathF.Max(0f, line.Go == 0 ? 0f : (tick - line.Go) * World.Dt) * 1.9f;
            ArkenCourtArt.Ghosts(line, tick, (at, much, rank, seed) =>
            {
                var anim = new AnimClock { Clip = ClipKind.Walk, Time = clock + StableHash.ToUnit(seed) * .5f, Rate = 1f, Loop = true };
                for (var i = run > 0f ? 1 : 0; i >= 0; i--)
                {
                    var foot = at - way * (17f * i * run) + new Vector2(0f, 9f * (1f - much));
                    if (!UnitFrame(guard.Sprites.Def, ClipKind.Walk, anim, way, guard.Variant, guard.Scale * 1.12f, foot, out var h, out var page, out var src, out var dest)) return;
                    _glows.Add(new GlowDraw(h.Pages[page], src, dest, i == 0 ? new Rgb(66, 156, 240) : new Rgb(28, 88, 184), much * (i == 0 ? .92f : .4f)));
                }
                if (rank == 0) f.ShortLights.Add(new PointLight(at, 74f, new Rgb(96, 164, 232), .42f * much, 20f));
            });
        }
    }

    // 긴 등불 그림자와 별개로 발에 가까운 흙만 눌러 준다. 수면과 포석 위에서도 같은 크기를 쓴다.
    private void ForestContact(Vector2 at, float width, float alpha)
    {
        if (_room?.Sky?.Door is null || _lightTex is not { } blot || _shaderLight is null) return;
        _shaderLight.AddDrop(blot, at, new Vector2(width, width * 0.44f), 0.58f * alpha);
        _shaderLight.AddDrop(blot, at, new Vector2(width * 0.63f, width * 0.22f), 0.56f * alpha);
    }

    private void KnightContact(Vector2 at, GateKnightArt.Soles feet, float alpha)
    {
        if (feet.Right.Weight > 0f) ForestContact(at + feet.Right.Offset, 15f, alpha * feet.Right.Weight);
        if (feet.Left.Weight > 0f) ForestContact(at + feet.Left.Offset, 15f, alpha * feet.Left.Weight);
    }

    // 성문 앞의 석상, 꽂힌 칼집, 솟는 손, 무릎 꿇고 굳은 기사
    private void DrawStatue(SpriteBatch batch, WorldFrame f, in GateKnightArt.Piece piece)
    {
        var dest = piece.Dest(ArtScale.RoundToTarget(piece.At, _scale));
        var part = piece.Source;
        if (piece.Feet is { } feet)
        {
            VisibleBodies.Add(ScreenBounds(dest, f.Camera));
            KnightContact(piece.At, feet, 1f);
        }
        DrawUnit(batch, piece.Color, new RectI(part.X, part.Y, part.Right, part.Bottom), dest, Rgb.White, 1f, piece.At.Y);
        _shaderLight?.AddGround(piece.Color, part, dest, piece.At.Y, piece.Relief, unit: true, reach: piece.Reach);
        f.Shapes.Add(new ShapeDraw(piece.Color, part, dest, piece.At, 1f, false, true, FogShape: true, Caster: piece.Caster));
    }

    /// <summary>행상 문 그림 정의 ID. 북서 벽에서는 좌우 반전한다.</summary>
    public const string ShopDoorSprite = "merchant_door";
    /// <summary>코드 그림 문의 폭 반(벽을 따라, px)·높이(px).</summary>
    private const float ShopDoorHalf = 20f, ShopDoorHeight = 72f;

    // 벽에 붙은 불꽃은 문보다 나중에 그린다. 문틀에 가려진 받침의 불꽃과 광원은 함께 뺀다.
    private static bool BehindShopDoor(ShopPlace? door, Vector2 floor, Vector2 flame)
    {
        if (door is null) return false;
        // merchant_door의 닫힌 문틀은 원점에서 좌우 32px, 벽의 기울기를 따라 높이 90px.
        var dx = floor.X - door.Door.X;
        if (MathF.Abs(dx) > 32f) return false;
        var sill = door.Door.Y + dx * door.Along.Y / door.Along.X;
        return floor.Y <= sill + 16f && sill - flame.Y is >= 0f and <= 90f;
    }

    /// <summary>정지 물체 그림 한 프레임(1방향)을 원점 <paramref name="at"/> 에 — <paramref name="flip"/> 이면 원점 기준 좌우 반전. 그림이 없으면 거짓.</summary>
    private bool DrawObject(SpriteBatch batch, World w, string spriteId, int frame1, Vector2 at, bool flip, Color tint, float depth)
    {
        if (!w.Defs.Sprites.TryGet(spriteId, out var sprite) || !Art.TryGetSprite(sprite, "", out var h)) return false;
        var anchor = ArtScale.RoundToTarget(at, _scale);
        if (!Art.Source(sprite, h, 0, frame1, out var page, out var src, out var dest, anchor, 1f) || src.Width <= 0 || src.Height <= 0) return false;
        if (flip) dest = new RectF(2f * anchor.X - dest.X1, dest.Y0, 2f * anchor.X - dest.X0, dest.Y1);
        // 3D 바닥에 문턱이 잘리지 않게 그림의 아래끝까지 깊이를 당긴다.
        if (_room is not null) depth = MathF.Max(depth, Math.Clamp(dest.Y1 / 4096f, 1e-5f, 1f));
        var source = new Rectangle(src.X0, src.Y0, src.Width, src.Height);
        var effects = flip ? SpriteEffects.FlipHorizontally : SpriteEffects.None;
        BatchX.Blit(batch, h.Pages[page], dest, source, tint, depth, effects);
        // 문 뒤 돌벽과 바닥의 명암이 비치지 않게 같은 방향으로 바닥 높이와 법선도 덮는다.
        _shaderLight?.AddGround(h.Pages[page], source, dest, at.Y, unit: true, effects: effects);
        return true;
    }

    /// <summary>
    /// 윗벽 안쪽 면의 행상 문. 그림(<see cref="ShopDoorSprite"/> — 닫힘 → 열림 6프레임)이면 문틀 안 어둠 위에 <c>ShopState.DoorOpen</c> 만큼의 프레임,
    /// 없으면 코드 그림(돌 문틀 + 어둠 + 나무 문짝·쇠띠 둘 — 방 안쪽으로 열림, 경첩 = 문 왼쪽 끝).
    /// </summary>
    private void DrawShopDoor(SpriteBatch batch, WorldFrame f, Primitives prim)
    {
        var w = f.World;
        if (w.Room?.Shop is not { Place: { } p } shop) return;
        if (f.Fog && FogMath.PosAlpha(w.Visibility, p.Door + p.Inward * 20f, f.StageTick, f.HeroDraw) <= 0f) return;
        var depth = _room is null ? 0f : Math.Clamp((p.Door.Y + 4f) / 4096f, 1e-5f, 1f);
        var up = new Vector2(0f, -ShopDoorHeight);
        if (w.Defs.Sprites.TryGet(ShopDoorSprite, out var doorDef))
        {
            var frame1 = 1 + Math.Min(doorDef.Frames - 1, (int)(shop.DoorOpen(w.Tick + _alphaInterp) * doorDef.Frames));
            var flip = p.Side == GateSide.Nw;
            // 닫힌 문의 윤곽만큼 통로를 어둡게 가려 열린 문틀 사이로 벽이 드러나지 않게 한다.
            if (frame1 > 1) DrawObject(batch, w, ShopDoorSprite, 1, p.Door, flip, new Color(12, 10, 8), depth);
            if (DrawObject(batch, w, ShopDoorSprite, frame1, p.Door, flip, Color.White, depth)) return;
        }
        var a = p.Door - p.Along * ShopDoorHalf;
        var b = p.Door + p.Along * ShopDoorHalf;
        var fa = p.Door - p.Along * (ShopDoorHalf + 5f);
        var fb = p.Door + p.Along * (ShopDoorHalf + 5f);
        FillQuad(batch, prim.Pixel, fa, fb, fb + up + new Vector2(0f, -7f), fa + up + new Vector2(0f, -7f), new Color(46, 41, 36), depth);   // 문틀
        FillQuad(batch, prim.Pixel, a, b, b + up, a + up, new Color(8, 6, 6), depth);                                                        // 안쪽 어둠
        var open = shop.DoorOpen(w.Tick + _alphaInterp);
        // 문짝: 경첩(a)에서 바깥 끝이 벽 면(b) → 방 안쪽(a + 안쪽 × 폭)으로 돈다
        var swing = open * MathF.PI * 0.5f;
        var free = a + (p.Along * MathF.Cos(swing) + p.Inward * MathF.Sin(swing)) * (ShopDoorHalf * 2f);
        var shade = 1f - 0.35f * open;   // 열리며 빛을 덜 받음
        var wood = new Rgb((byte)(92 * shade), (byte)(63 * shade), (byte)(40 * shade));
        FillQuad(batch, prim.Pixel, a, free, free + up, a + up, wood.ToXna(1f), depth);
        var band = new Color(36, 34, 32);
        foreach (var h in (ReadOnlySpan<float>)[0.22f, 0.72f])
        {
            var y0 = new Vector2(0f, -ShopDoorHeight * h);
            var y1 = new Vector2(0f, -ShopDoorHeight * h - 4f);
            FillQuad(batch, prim.Pixel, a + y0, free + y0, free + y1, a + y1, band, depth);
        }
    }

    /// <summary>가운데·크기로 원 그림(깊이값 — 3D 방에서 벽 뒤면 가림).</summary>
    private static void Disc(SpriteBatch batch, Texture2D circle, Vector2 center, Vector2 size, Color color, float depth) =>
        BatchX.Blit(batch, circle, new RectF(center.X - size.X / 2f, center.Y - size.Y / 2f, center.X + size.X / 2f, center.Y + size.Y / 2f),
                    new Rectangle(0, 0, circle.Width, circle.Height), color, depth);

    /// <summary>볼록 사각형(꼭짓점 차례대로)을 세로 1px 기둥으로 채운다 — 기울어진 벽 면·바닥 면 코드 그림.</summary>
    private static void FillQuad(SpriteBatch batch, Texture2D pixel, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color color, float depth)
    {
        Span<Vector2> q = [a, b, c, d];
        var x0 = MathF.Min(MathF.Min(a.X, b.X), MathF.Min(c.X, d.X));
        var x1 = MathF.Max(MathF.Max(a.X, b.X), MathF.Max(c.X, d.X));
        var px = new Rectangle(0, 0, 1, 1);
        for (var x = MathF.Floor(x0); x < x1; x++)
        {
            var cx = x + 0.5f;
            float lo = float.PositiveInfinity, hi = float.NegativeInfinity;
            for (var i = 0; i < 4; i++)
            {
                var e0 = q[i];
                var e1 = q[(i + 1) % 4];
                if ((cx < e0.X) == (cx < e1.X)) continue;   // 이 기둥을 지나지 않는 변(세로 변 포함)
                var y = e0.Y + (e1.Y - e0.Y) * (cx - e0.X) / (e1.X - e0.X);
                lo = MathF.Min(lo, y);
                hi = MathF.Max(hi, y);
            }
            if (hi > lo) BatchX.Blit(batch, pixel, new RectF(x, lo, x + 1f, hi), px, color, depth);
        }
    }

    /// <summary>창살 기둥 하나(이번 프레임 — <see cref="CollectGrates"/>): 원본 그림·자리(내려간 만큼 잘림)·적 드나듦.</summary>
    private readonly record struct GrateDraw(Texture2D Page, Rectangle Src, RectF Dest, bool EnemyPassing);

    /// <summary>
    /// 문 봉인 창살(v0.9.4 V13, 7.11)을 4층 정렬 목록에: 문 틈 메가마다 변의 조각(<see cref="GateGrates.PieceName"/>)의 기둥 그림을 그 하위 칸 자리에.
    /// 출구로 열린 문은 <see cref="GateGrates.Sink"/> 만큼 바닥선(기둥 그림 아래 끝)에서 잘려 아래로 내려간다. 그림이 없는 조각은 <see cref="DrawGateSeals"/> 의 코드 그림.
    /// </summary>
    private void CollectGrates(WorldFrame f)
    {
        _grateDraws.Clear();
        _placed.Clear();
        var w = f.World;
        if ((_grateArt is null && _doorArt is null) || _arena is null || w.Room is not { } room) return;
        var iso = _arena.Iso;
        foreach (var (id, gate) in w.Gates)
        {
            if (IsPortalGate(w, gate)) continue;   // 포탈 문(2026-11-15)은 벽 틈이 없다 — 문·창살 없음
            var from = _placed.Count;
            var sink = GateGrates.Sink(room, id, f.StageTick);
            var passing = GateGrates.EnemyPassing(gate, iso, w.Enemies.Items);   // 적이 드나드는 동안: 창살은 흐리게, 문은 열림
            if (_doorArt is not null && _doorArt.Place(gate, iso, open: sink > 0f || passing, _placed))
                passing = false;   // 나무 문(2026-11-13): 열린 문 그림으로 지나가므로 흐리게 하지 않는다
            else if (_grateArt is null || !_grateArt.Place(gate, iso, sink, _placed)) continue;
            if (_placed.Count == from) continue;
            for (var i = from; i < _placed.Count; i++)
            {
                var p = _placed[i];
                if (!WallFade.Overlaps(p.Full, f.View)) continue;
                _grateDraws.Add(new GrateDraw(p.Page, p.Src, p.Dest, passing));
                var sortY = DrawOrder.CellSortY(iso, new ArenaCell(p.Tx, p.Ty, p.Kind, 0));
                _items.Add(new DrawItem(sortY, DrawOrder.CellTiebreak(iso, p.Tx, p.Ty), DrawKind.Grate, _grateDraws.Count - 1));
            }
        }
    }

    private readonly List<GateGrateArt.Placed> _placed = new(32);

    /// <summary>포탈 문(2026-11-15 — 타일셋에 그 테두리 문 조각이 없어 벽 틈이 없는 문).</summary>
    private static bool IsPortalGate(World w, GateZone gate) =>
        w.Map is { } map && w.Arena is { } grid && GateZones.IsPortal(map, grid.Tileset, gate.Side);

    /// <summary>
    /// 열린 출구 푸른 포탈(2026-11-15 사용자 결정 "출구는 보상 선택지 수만큼 포탈"): 출구 단계부터 그 문 입구 진입점에 <c>rules.rooms.portals.exit</c> 이펙트를
    /// 열림 한 번 → 유지 반복으로(나이 = 출구 단계에 든 뒤 시간). 포탈 문이 아니면(문·창살 그림) 없음.
    /// </summary>
    /// <summary>
    /// 도착 포탈(2026-11-15 — 방에 들어오면 주인공 시작 자리(2026-12-03부터 그 뒤 EmergeBack — 주인공이 걸어 나옴)에 출구 포탈 그림이 <c>portals.arrival</c> 초 열려 있다가 <c>arrival_close</c> 초 동안 줄어들며 닫힘).
    /// 자리·틱은 <see cref="Attach"/> 때 정함. 표시 전용. 없으면 null.
    /// </summary>
    private (EffectRef Fx, Vector2 Pos, float Age, float Scale)? ArrivalPortal(WorldFrame f)
    {
        if (_arrivalTick < 0 || f.World.Room is null || f.World.Defs.Rules.Rooms?.Portals is not { Arrival: > 0f } portals) return null;
        var age = (f.StageTick - _arrivalTick) * World.Dt;
        if (age < 0f) return null;
        var close = MathF.Max(0.01f, portals.ArrivalClose);
        var scale = age <= portals.Arrival ? 1f : 1f - (age - portals.Arrival) / close;
        if (scale <= 0f) return null;
        return (portals.Exit, _arrivalPos, age, scale * (portals.Exit.Scale ?? 1f));
    }

    private Vector2 _arrivalPos;
    /// <summary>방에 들어올 때 판의 주인공 방향 — 이 방향 그대로 서 있는 동안은 걸어 나온 앞쪽(<see cref="EmergeFacing"/>)으로 그린다.</summary>
    private Vector2 _arrivalFacing;
    private static readonly Vector2 EmergeFacing = new(0f, 1f);
    private int _arrivalTick = -1;
    /// <summary>포탈 닫힘 소리(2026-12-02 — 닫히기 시작할 때 한 번): 도착 포탈은 이 방에서 틀었는지, 적 포탈은 튼 이펙트(틱·자리).</summary>
    private bool _arrivalCloseSound;
    private readonly HashSet<(int Tick, float X, float Y)> _portalCloseSounds = [];

    /// <summary>
    /// 콘솔 시험 포탈(2026-12-02 사용자 "콘솔에 타운 포탈 열고 닫게 하는 명령" — <c>portal [open|close] [red]</c>). 표시 전용(판에 영향 없음).
    /// 주인공 뒤에 열려 <c>close</c> 까지 열려 있다. 시각은 스테이지 틱이라 콘솔(판 멈춤)을 닫은 뒤 열리기 시작하고, 소리도 그때 낸다.
    /// </summary>
    private sealed class DebugPortalState
    {
        public Vector2 Pos;
        public int OpenTick, CloseTick = -1;
        public bool Red, OpenSound, CloseSound;
    }
    private DebugPortalState? _debugPortal;

    /// <summary>콘솔 <c>portal</c> 명령 — 결과 문구.</summary>
    /// <summary>디버그 화면 종류(콘솔 <c>view</c>).</summary>
    public enum DebugViewMode { Off, Ao, Light, Normal, Ground, Height, Marks }
    private DebugViewMode _debugView;

    /// <summary>콘솔 fog — 이 판의 바닥 안개만 전환한다. 시야와 마법 효과는 유지한다.</summary>
    public string DebugGroundFog(bool? enabled)
    {
        _groundFogEnabled = enabled ?? !_groundFogEnabled;
        return _groundFogEnabled ? "바닥 안개 켬" : "바닥 안개 끔";
    }

    /// <summary>
    /// 콘솔 <c>reload room</c>(2026-12-03 디버깅 도구): 지금 방 메시·질감·torches.json 을 내렸다 다음 그리기에서 새로 읽는다 — build_rooms.sh 결과를 게임을 끄지 않고 본다.
    /// 셰이더는 다시 읽지 않는다(효과 객체를 여러 그리기가 쥐고 있음).
    /// </summary>
    public string DebugReloadRoom()
    {
        if (_room is null) return "3D 방이 아니다";
        _room = null;
        Art.ReloadRoom();
        _ambient?.Forget();
        return "방 메시·질감·횃불 자리를 다시 읽음(다음 그리기)";
    }

    /// <summary>
    /// 콘솔 <c>view [ao|light|normal|ground|height|marks|off]</c>(2026-12-03 사용자 "디버깅이 쉽게"): 값이 없으면 지금 것과 목록.
    /// ao = 주변광 가림만(흰 바탕 — 설정 "조명"의 AO 가 꺼져 있거나 3D 방이 아니면 흰 화면), light = 빛 지도, normal = 법선 버퍼, ground = 바닥 y 버퍼(빨강·초록에 나눠 적은 값),
    /// height = 방 메시 높이 지도(오른쪽 위 작은 창 — 하위 칸 공간이라 마름모가 아닌 네모), marks = 화면 위에 횃불(주황)·새는 빛(하늘)·이번 프레임 빛(노랑 — 고리 = 반경) 자리.
    /// </summary>
    public string DebugView(string? mode)
    {
        if (mode is null) return $"view {_debugView.ToString().ToLowerInvariant()} — ao|light|normal|ground|height|marks|off";
        if (!Enum.TryParse<DebugViewMode>(mode, true, out var m) || mode.Length < 2) return $"모르는 화면 '{mode}' — ao|light|normal|ground|height|marks|off";
        _debugView = m;
        if (_light is not null) _light.DebugAo = m == DebugViewMode.Ao;
        var missing = m switch
        {
            DebugViewMode.Ao or DebugViewMode.Normal or DebugViewMode.Ground when _shaderLight is null => " (셰이더 빛이 없어 빈 화면)",
            DebugViewMode.Height or DebugViewMode.Marks when _room is null => " (3D 방이 아니라 표시할 것이 없음)",
            _ => "",
        };
        return $"view {m.ToString().ToLowerInvariant()}{missing}";
    }

    private void DrawDebugView(SpriteBatch batch, Matrix toTarget, Primitives prim)
    {
        var full = new Rectangle(0, 0, _worldRT!.Width, _worldRT.Height);
        Texture2D? cover = _debugView switch
        {
            DebugViewMode.Ao => _light?.AoDebug,
            DebugViewMode.Light => _light?.LightRT,
            DebugViewMode.Normal => _shaderLight?.NormalRT,
            DebugViewMode.Ground => _shaderLight?.GroundRT,
            _ => null,
        };
        if (cover is not null || _debugView is DebugViewMode.Ao or DebugViewMode.Normal or DebugViewMode.Ground)
        {
            batch.Begin(SpriteSortMode.Deferred, BlendState.Opaque, SamplerState.PointClamp);
            if (cover is not null) batch.Draw(cover, full, Color.White);
            else batch.Draw(prim.Pixel, full, Color.Black);
            batch.End();
            return;
        }
        if (_debugView == DebugViewMode.Height)
        {
            if (_room?.Heights is not { } heights) return;
            var side = Math.Min(full.Width, full.Height) / 2;
            batch.Begin(SpriteSortMode.Deferred, BlendState.Opaque, SamplerState.PointClamp);
            batch.Draw(prim.Pixel, new Rectangle(full.Width - side - 12, 8, side + 8, side + 8), Color.Black);
            batch.Draw(heights, new Rectangle(full.Width - side - 8, 12, side, side), Color.White);
            batch.End();
            return;
        }
        // marks: 월드 px 에 표시(카메라·배율은 toTarget)
        if (_arena is null) return;
        var iso = _arena.Iso;
        var h16 = iso.H + 16f;
        Vector2 Screen(float x, float y, float z) => new(32f * iso.N + 32f * (x - y), h16 + 16f * (x + y) - 39.1918f * z);
        batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, null, null, null, toTarget);
        void Ring(Vector2 p, float rx, float ry, Color c) => BatchX.Centered(batch, prim.Ring, p, new Vector2(rx * 2f, ry * 2f), c);
        foreach (var l in _light is not null ? _light.PickedLights : [])
        {
            Ring(l.Pos, l.Radius, l.Radius * 0.5f, new Color(255, 230, 80) * 0.5f);
            BatchX.Centered(batch, prim.Pixel, l.Pos - new Vector2(0f, l.Height), new Vector2(5f), new Color(255, 230, 80));
        }
        if (_room is { } room)
        {
            foreach (var t in room.Torches)
            {
                var p = Screen(t.X, t.Y, t.Z);
                Ring(p, 9f, 9f, new Color(255, 120, 30));
                BatchX.Centered(batch, prim.Pixel, p, new Vector2(4f), new Color(255, 120, 30));
            }
            foreach (var l in room.Leaks)
            {
                var p = Screen(l.At.X, l.At.Y, l.At.Z);
                BatchX.Centered(batch, prim.Pixel, p, new Vector2(l.Width * 32f, l.Height * 39.1918f), new Color(80, 220, 255) * 0.8f);
            }
        }
        batch.End();
    }

    public string DebugPortal(string action, bool red)
    {
        if (_world is not { } w) return "판이 없다";
        if (_portal is null) return "셰이더 포탈이 없다(Portal 셰이더를 못 읽음)";
        if (action == "close")
        {
            if (_debugPortal is not { CloseTick: < 0 } open) return "열린 시험 포탈이 없다";
            open.CloseTick = w.Tick;
            return "포탈 닫음";
        }
        _debugPortal = new DebugPortalState { Pos = w.Hero.Pos - new Vector2(0f, ArrivalBehind), OpenTick = w.Tick, Red = red };
        return red ? "붉은 포탈 엶 — portal close 로 닫기" : "푸른 포탈 엶 — portal close 로 닫기";
    }

    /// <summary>시험 포탈의 빛 정의(푸름 = 출구 포탈, 붉음 = 적 포탈 이펙트의 빛).</summary>
    private static EffectLightDef? DebugPortalLight(WorldFrame f, DebugPortalState dp) =>
        f.World.Defs.Rules.Rooms?.Portals is { } p ? (dp.Red ? p.Enemy : p.Exit).Effect.Def.Light : null;

    /// <summary>시험 포탈 닫힘 시간(초): 푸름 = 도착 포탈 닫힘(rules.rooms.portals.arrival_close), 붉음 = 적 포탈(<see cref="PortalArt.CloseTime"/>) — 닫힘 소리 길이와 같게.</summary>
    private float DebugPortalCloseTime(World w, bool red) => red ? PortalArt.CloseTime : MathF.Max(0.05f, w.Defs.Rules.Rooms?.Portals?.ArrivalClose ?? 0.8f);

    /// <summary>시험 포탈의 지금 (열림, 닫힘) — 다 닫혔으면 지우고 null.</summary>
    private (float Open, float Close)? DebugPortalPhase(WorldFrame f)
    {
        if (_debugPortal is not { } dp) return null;
        var now = f.StageTick + _alphaInterp;
        var age = (now - dp.OpenTick) * World.Dt;
        if (age < 0f) { _debugPortal = null; return null; }   // 방이 바뀌어 틱이 되돌아감
        var close = dp.CloseTick < 0 ? 0f : MathF.Max(0f, (now - dp.CloseTick) * World.Dt) / DebugPortalCloseTime(f.World, dp.Red);
        if (close >= 1f) { _debugPortal = null; return null; }
        return (PortalArt.Opening(age), close);
    }

    /// <summary>적 붉은 포탈인지(빛 색이 붉은 쪽) — 셰이더 포탈 색.</summary>
    private static bool IsRedPortal(EffectDef def) => def.Light is { } l && l.Color.R > l.Color.B;
    /// <summary>도착 포탈을 주인공 발보다 이만큼 뒤(위)에 세운다(px) — 주인공이 포탈 앞에 선 모양.</summary>
    private const float ArrivalBehind = 6f;

    /// <summary>
    /// 포탈에서 걸어 나옴(2026-12-03 사용자 "레벨에 진입할 때 포탈에서 주인공이 나오게") — 그리기만, 판의 주인공 자리·판정은 시작 자리 그대로
    /// (도착 대기 <c>RoomFlow.ArrivalHold</c> 동안 명령을 받지 않아 서 있다). 도착 포탈을 시작 자리보다 <see cref="EmergeBack"/> 뒤에 열고:
    /// <see cref="EmergeAppear"/> 초까지 포탈만 열림 → <see cref="EmergeFade"/> 초 동안 포탈 가운데에서 푸른 빛으로 나타남(반투명 — 포탈 막이 덮음) →
    /// <see cref="EmergeWalk"/> 초 동안 화면 앞쪽으로 걸어 나와 시작 자리에 섬(빛이 식음). 끝나는 1.4초는 포탈이 닫히기 시작하는 1.6초보다 앞.
    /// </summary>
    private const float EmergeBack = 30f, EmergeAppear = 0.35f, EmergeFade = 0.3f, EmergeWalk = 0.75f, EmergeGlowAlpha = 0.7f;
    /// <summary>걸어 나올 때 걷기 그림 재생 배율(36px / 0.75초 ≈ 48px/초 — 주인공 기본 걸음 95px/초의 약 절반).</summary>
    private const float EmergeWalkRate = 0.55f;
    /// <summary>이번 프레임 걸어 나옴: 그리는 발 자리, 몸 알파, 푸른 빛 세기, 걷기 시간(초, 걷기 전이면 −1).</summary>
    private (Vector2 Foot, float Alpha, float Glow, float WalkTime)? _emerge;

    private (Vector2 Foot, float Alpha, float Glow, float WalkTime)? Emerge(World w, Vector2 heroDraw)
    {
        if (_arrivalTick < 0 || w.Room is null || w.Defs.Rules.Rooms?.Portals is not { Arrival: > 0f } || w.Hero.Dead) return null;
        var age = (w.Tick - _arrivalTick + _alphaInterp) * World.Dt;
        if (age < 0f || age >= EmergeAppear + EmergeFade + EmergeWalk) return null;
        var portal = _arrivalPos;   // 포탈 발(그리기는 여기서 ArrivalBehind 더 뒤) — 주인공은 그 막 바로 앞에서 나타남
        if (age < EmergeAppear) return (portal, 0f, 0f, -1f);
        if (age < EmergeAppear + EmergeFade)
        {
            var k = (age - EmergeAppear) / EmergeFade;
            return (portal, k, MathF.Min(1f, k * 1.6f), -1f);
        }
        var walk = age - EmergeAppear - EmergeFade;
        var t = walk / EmergeWalk;
        var s = t * t * (3f - 2f * t);
        return (Vector2.Lerp(portal, heroDraw, s), 1f, 1f - t, walk);
    }

    private IEnumerable<(EffectRef Fx, Vector2 Pos, float Age)> ExitPortals(WorldFrame f)
    {
        var w = f.World;
        if (w.Room is not { Phase: >= RoomPhase.Doors } room || w.Resolved is not { } r || w.Defs.Rules.Rooms?.Portals is not { } portals) yield break;
        var age = (f.StageTick - room.PhaseTick) * World.Dt;
        foreach (var exit in room.Exits)
        {
            if (!w.Gates.TryGetValue(exit.GateId, out var gate) || !IsPortalGate(w, gate) || !r.TryGetEntry(exit.GateId, out var entry)) continue;
            yield return (exit.Risk ? portals.Enemy : portals.Exit, entry.Inside, age);   // 위험 문(2026-12-03)은 붉은 포탈
        }
    }

    /// <summary>
    /// 창살 기둥 하나 — 벽처럼 늘 불투명(2026-11-13 사용자 결정, 기획 10.7 — 가려진 유닛은 <see cref="UnitOutlines"/>).
    /// 적이 드나드는 문만 <see cref="WallFade.Alpha"/> 로 흐리게(<see cref="GateGrates.EnemyPassing"/>).
    /// </summary>
    private static void DrawGrate(SpriteBatch batch, in DrawItem it, List<GrateDraw> draws)
    {
        var g = draws[it.Index];
        var a = g.EnemyPassing ? WallFade.Alpha : 1f;
        BatchX.Blit(batch, g.Page, g.Dest, g.Src, new Color(a, a, a, a));
    }

    /// <summary>그 묶음을 그릴 수 있나(서기·걷기 클립 그림을 미리 읽었고 자원 파일이 있음 — 겉모습 고르기).</summary>
    private bool SetDrawable(SpriteSetDef set) =>
        (set.Clips.Idle ?? set.Clips.Walk)?.Sprite.Def is { } s && Art.TryGetSprite(s, "", out _);

    // ── 5층 문 봉인(7.11) ───────────────────────────────────────

    /// <summary>
    /// 단계 1 코드 그림 봉인(붉은 바닥 빛·낮은 창살·룬) — v0.9.4 V13 부터는 원작 창살 그림(<see cref="CollectGrates"/>)을 쓸 수 없는 문만(자원 없음·창살 맵이 없는 액트).
    /// </summary>
    private void DrawGateSeals(SpriteBatch batch, WorldFrame f, Primitives prim)
    {
        var w = f.World;
        if (w.Room is not { } room || w.Arena is not { } grid) return;
        var pulse = 0.85f + 0.15f * MathF.Sin(f.StageTick * World.Dt * 2.2f);
        var openFade = room.Phase >= RoomPhase.Doors ? Math.Clamp(1f - (f.StageTick - room.PhaseTick) / 18f, 0f, 1f) : 1f;
        foreach (var (id, gate) in w.Gates)
        {
            if (IsPortalGate(w, gate)) continue;                                                                // 포탈 문(2026-11-15) — 붉은 빛·창살 없음
            if (_doorArt is not null && _doorArt.Has(gate.Side)) continue;                                      // 원작 나무 문(4층 — CollectGrates)
            if (_grateArt is not null && _grateArt.TryGet(GateGrates.PieceName(gate.Side), out _)) continue;   // 원작 창살(4층 — CollectGrates)
            var sealedNow = GateSeals.IsSealed(room, id);
            var a = pulse * (sealedNow ? 1f : openFade);
            if (a <= 0.01f) continue;
            // ① 문 틈 바닥의 은은한 붉은 빛 — 칸마다 부드러운 방사형(칸보다 조금 커 이웃 칸과 이어진다). 칸마다 꽉 찬 마름모·벽 높이 사각형을 쌓던
            //    옛 그림은 문 자리에 계단 모양 붉은 덩어리로 보였다(플레이 관찰).
            var glow = SealGlow.ToXna(0.3f * a);
            foreach (var cell in gate.Cells)
                BatchX.Centered(batch, prim.Light, grid.Iso.CellCenter(cell.X, cell.Y), new Vector2(88f, 44f), glow);
            // ② 문턱의 낮은 창살(칸마다 둘 + 위 가로대)과 ③ 가운데 바닥 룬(작은 마름모 + 십자) — 모두 문 틈 칸 안
            var shape = GateSeals.Shape(gate, grid.Iso);
            var bar = SealBar.ToXna(0.55f * a);
            var up = new Vector2(0f, -SealBarHeight);
            for (var i = 0; i < shape.Bars.Count; i++)
            {
                BatchX.Line(batch, prim.Pixel, shape.Bars[i], shape.Bars[i] + up, 2f, bar);
                if (i > 0) BatchX.Line(batch, prim.Pixel, shape.Bars[i - 1] + up, shape.Bars[i] + up, 1.5f, bar);
            }
            if (shape.Bars.Count == 0) continue;
            var rune = SealBar.ToXna(0.45f * a);
            var (rc, rx, ry) = (shape.Center, new Vector2(12f, 0f), new Vector2(0f, 6f));
            BatchX.Line(batch, prim.Pixel, rc - rx, rc - ry, 1f, rune);
            BatchX.Line(batch, prim.Pixel, rc - ry, rc + rx, 1f, rune);
            BatchX.Line(batch, prim.Pixel, rc + rx, rc + ry, 1f, rune);
            BatchX.Line(batch, prim.Pixel, rc + ry, rc - rx, 1f, rune);
            BatchX.Line(batch, prim.Pixel, rc - rx * 0.5f, rc + rx * 0.5f, 1f, rune);
            BatchX.Line(batch, prim.Pixel, rc - ry * 0.5f, rc + ry * 0.5f, 1f, rune);
        }
    }

    private static readonly Rgb SealGlow = new(200, 28, 16);
    private static readonly Rgb SealBar = new(255, 70, 40);
    private const float SealBarHeight = 18f;

    // ── 6층 빛 모으기·7층 ───────────────────────────────────────

    // 주인공 주위에 불타는 해골이 몰리면 몸 빛과 폭발 빛이 겹쳐 발밑이 하얗게 날아간다.
    // 가까워질 때부터 겹치는 양을 세고 폭발 뒤에는 빛과 함께 줄인다. 한 마리까지는 원래 밝기다.
    private static float DetonationOverlap(WorldFrame f, Vector2 pos) =>
        Math.Clamp((100f - Vector2.Distance(pos, f.HeroDraw)) / 60f, 0f, 1f);

    private float DetonationLightGain(WorldFrame f)
    {
        var overlap = 0f;
        foreach (var e in f.World.Enemies.Items)
            if (e.IsAlive && e.Def.Id == "burning_dead") overlap += DetonationOverlap(f, e.Pos);
        foreach (var fx in Fx.Effects)
            if (fx.Event.Def.Procedural == VolumeFireArt.DetonationEffect)
                overlap += DetonationOverlap(f, fx.Event.Pos) * Math.Clamp(1f - (f.StageTick - fx.Event.Tick) * World.Dt / fx.Life, 0f, 1f);
        return 1f / (1f + MathF.Max(0f, overlap - 1f) * 0.55f);
    }

    private void CollectEffectLights(WorldFrame f)
    {
        var detonationGain = DetonationLightGain(f);
        _iceCrystals?.AddLights(f.ShortLights);
        _frostBlade?.AddLights(f);
        _blizzard?.AddLights(f);   // 블리자드 원화 조각마다 작은 푸른 빛(2026-12-01)
        _meteors?.AddLights(f);
        _bladeWaves?.AddLights(f, _alphaInterp);
        _volumeFire?.AddLights(f, (f.StageTick + _alphaInterp) * World.Dt);   // 파이어 볼 폭발과 바닥 잔열
        // 번개 섬광: 쏜 자리 위 흰푸른 빛. 차지드 볼트는 주변만, 상위 주문은 방 벽·기둥 그림자까지 넓게 비춘다.
        if (Fx.FlashLevel((f.StageTick + _alphaInterp) * World.Dt) is var flash and > 0.01f)
            f.ShortLights.Add(new PointLight(Fx.FlashPos, LightningFlashRadius * Fx.FlashRadiusMultiplier, LightningFlashColor, flash * LightningFlashIntensity, LightningFlashHeight));
        // 켜진 방 등불(2026-11-21): 바닥을 비추는 빛(반경 = rules.lantern.lamps.radius, 조금 일렁임, 색 = 버프 색)
        if (Core.Sim.Heroes.Lantern.LampRules(f.World) is { } lampRules)
            foreach (var lamp in f.World.Lamps)
                if (lamp.Lit)
                {
                    // 심지마다 작은 빛은 불꽃과 함께 모은다. 점화 완료 시 버프 영역을 넓게 비춘다.
                    var fade = MathF.Min(1f, lamp.Burn / LampFadeSeconds);
                    var flicker = 0.9f + 0.1f * MathF.Sin(f.StageTick * 0.21f + lamp.Pos.X * 0.01f);
                    var (r0, r1, r2, r3) = LightShake.Seeds(null, lamp.Pos);
                    var (shake, shakeLift) = LightShake.Offset((f.StageTick + _alphaInterp) * World.Dt, r0, r1, r2, r3);
                    var height = RitualSigil() is not null ? RitualLightHeight : LampFlameHeight;
                    f.ShortLights.Add(new PointLight(lamp.Pos + shake, lampRules.Radius, Lerp(LampLight, LampColor(f.World, lamp), 0.6f), fade * flicker, height + shakeLift));
                }
        foreach (var fx in Fx.Effects)
        {
            if (fx.Event.Def.Light is not { } light) continue;
            if (_meteors is not null && MeteorArt.AddSlamLight(f, fx, light, (f.StageTick - fx.Event.Tick + _alphaInterp) * World.Dt)) continue;
            if (_enemyMagic.AddImpact(f, fx, light, _alphaInterp)) continue;
            if (_rotAcid is not null && fx.Event.Def.Id == RotAcidMotion.CrushId) continue;   // 튀는 담즙과 함께 AddCrush 가 비춘다
            if (_fireball?.AddImpactLights(f, fx, _alphaInterp) == true) continue;
            if (TeleportArt.IsTarget(fx.Event.Def))
            {
                TeleportArt.AddLight(f, fx.Event, TeleportArt.Age(f, fx.Event, _alphaInterp));
                continue;
            }
            var age = (f.StageTick - fx.Event.Tick) * World.Dt;
            var duration = light.Duration ?? fx.Life;
            if (age > duration) continue;
            var radius = (fx.Event.Radius > 0f ? fx.Event.Radius : 48f * fx.Scale) * light.RadiusMul;
            var k = 1f - age / Math.Max(0.01f, duration);
            if (_meteors is not null && fx.Event.Def.Id == MeteorArt.ImpactId)
            {
                f.ShortLights.Add(new PointLight(fx.Event.Pos, radius * (1.32f - 0.45f * k), light.Color, k * k * 1.05f * light.Intensity, 18f + 28f * k));
                AddHeat(f);
                continue;
            }
            if (fx.Event.Def.Procedural == FireSpellArt.Impact)
            {
                f.ShortLights.Add(new PointLight(fx.Event.Pos, radius, light.Color, k * k * light.Intensity, StaffLaunch.HandHeight));
                continue;
            }
            if (fx.Event.Def.Procedural == VolumeFireArt.DetonationEffect)
                k *= float.Lerp(1f, detonationGain, DetonationOverlap(f, fx.Event.Pos));
            if (_iceCrystals?.Replaces(fx.Event) == true)
            {
                var chip = fx.Event.ProjectileId == "pj_frozen_bolt";
                var hit = fx.Event.Def.Id == "fx_ice_hit";
                f.ShortLights.Add(new PointLight(fx.Event.Pos, chip ? 36f : 52f + fx.Event.Radius,
                    IceCrystalArt.RootColor, k * k * (chip ? 0.16f : hit ? 0.30f : 0.50f), hit ? 24f : 15f));
                continue;
            }
            if (fx.Event.ProjectileId is "pj_chain_lightning" or "pj_lightning" or "pj_charged_bolt" or LightningSentryArt.BoltId or GuardArt.BoltId)
            {
                var chain = fx.Event.ProjectileId == "pj_chain_lightning";
                var small = fx.Event.ProjectileId == "pj_charged_bolt";
                f.ShortLights.Add(new PointLight(fx.Event.Pos, small ? 58f : (chain ? 94f : 80f) + 2f * fx.Event.Level,
                    chain ? LightningBoltArt.ChainLight : LightningBoltArt.BoltLight, k * k * (chain ? 0.85f : small ? 0.55f : 0.70f), small ? 24f : 38f));
                continue;
            }
            f.ShortLights.Add(new PointLight(fx.Event.Pos, radius, light.Color, k * light.Intensity) { Gloss = fx.Event.Def.Procedural == BallLightningArt.BurstEffect ? BallLightningArt.Gloss : 1f });
            AddHeat(f);
            // 적 붉은 포탈은 그림 모양 대신 바닥 번짐(서 있는 문 그림을 찍으면 경계 뚜렷한 빛 기둥)
            if (light.Fx == LightFx.Portal) { PortalLight(f, light.Color, fx.Event.Pos, fx.Scale, k); continue; }
            // 바닥 빛: 지금 프레임 그림 폭만큼 발 자리에 눕힌 타원(FloorStamp — 그림 모양 그대로 찍던 것은 폭발 뒤에 잔상처럼 남았다)
            if (fx.Event.Def.Sprite is not null)
            {
                _scratch.Clear();
                var tint = Mul(fx.Event.Def.Tint, fx.Event.Tint == default ? Rgb.White : fx.Event.Tint);
                CollectEffect(fx.Event.Def, age, fx.Event.Pos, fx.Scale, tint, fx.Event.Dir, 0, _scratch);
                FloorStamp(f, _scratch, fx.Event.Pos, light.Color, k * EffectStampGain * light.Intensity);
            }
        }
        // 열린 출구 푸른 포탈 빛(2026-11-15) — 꺼지지 않는다
        foreach (var (fx, pos, age) in ExitPortals(f))
            if (fx.Effect.Def.Light is { } pl)
            {
                f.ShortLights.Add(new PointLight(pos, 48f * (fx.Scale ?? 1f) * pl.RadiusMul, pl.Color, 1f));
                PortalLight(f, pl.Color, pos, fx.Scale ?? 1f, 1f);
            }
        if (ArrivalPortal(f) is { } arrive && arrive.Fx.Effect.Def.Light is { } al)
        {
            f.ShortLights.Add(new PointLight(arrive.Pos, 48f * arrive.Scale * al.RadiusMul, al.Color, arrive.Scale));
            PortalLight(f, al.Color, arrive.Pos - new Vector2(0f, ArrivalBehind), arrive.Scale, arrive.Scale);
        }
        if (_debugPortal is { } dbg && DebugPortalLight(f, dbg) is { } dl)
        {
            var k = DebugPortalPhase(f) is { } ph ? ph.Open * (1f - ph.Close) : 0f;
            f.ShortLights.Add(new PointLight(dbg.Pos, 48f * dl.RadiusMul, dl.Color, k));
            PortalLight(f, dl.Color, dbg.Pos, 1f, k);
        }
        _fireCast.Collect(f, _volumeFire, _liveHero?.PivotWeight ?? 0f);
        LightningCastArt.AddLight(f, _heroSet, (f.StageTick - 1 + _alphaInterp) * World.Dt);
        if (Art.Store.Load(LightningCastRibbon.MaterialFile) is not null)
            Fx.LightningBolts.AddLights(f, (f.StageTick - 1 + _alphaInterp) * World.Dt);
        Fx.LightningSentry.AddLights(f, (f.StageTick - 1 + _alphaInterp) * World.Dt);
        Fx.FrostShield.AddLights(f, (f.StageTick - 1 + _alphaInterp) * World.Dt);
        Fx.SparkShield.AddLights(f, (f.StageTick - 1 + _alphaInterp) * World.Dt);
        GateKnightArt.AddLights(f, _alphaInterp);
        // 불·전기·냉기는 전용 시전 효과가 비춘다. 나머지 원소는 기존 시전 점 빛을 사용한다.
        if (f.World.Hero is { Dead: false, SpellCast: > 0f, SpellCastTotal: > 0f } caster)
        {
            var (color, p, size) = CastGlow(caster);
            var focusedCast = HasCastLight(caster);
            if (!focusedCast) f.ShortLights.Add(new PointLight(Vector2.Lerp(caster.PrevPos, caster.Pos, _alphaInterp), size * 2f * (0.4f + 0.6f * p), color, 0.5f + 0.6f * p, 40f));
        }
        // 시전 오라 빛(2026-11-23 — 시전 그림에서 걷어낸 원소 효과를 광원으로): 원소 색, 시전 가운데에서 가장 밝고, 번개는 깜빡임
        if (f.World.Hero.SpellCast <= 0f && Particles.CastAura(f.World) is { } aura)   // 키 주문을 모으는 중이면 위 시전 빛이 맡음
        {
            var flicker = aura.Element == Element.Lightning ? 0.55f + 0.45f * MathF.Abs(MathF.Sin(f.StageTick * 2.3f)) : 1f;
            var focusedCast = HasCastLight(f.World.Hero);
            if (!focusedCast) f.ShortLights.Add(new PointLight(Vector2.Lerp(f.World.Hero.PrevPos, f.World.Hero.Pos, _alphaInterp), 60f + 50f * aura.Strength,
                                             Particles.CastColor(aura.Element), (0.3f + 0.9f * aura.Strength) * flicker, 35f));
        }
        // 순례자의 손끝과 등짐에서 타는 불. 불꽃은 그림에 있고 여기서는 둘레를 비추기만 한다.
        _heldBolts.Clear();
        foreach (var e in f.World.Enemies.Items)
        {
            if (!e.IsAlive || !PilgrimArt.Is(e.Def)) continue;
            var foot = Vector2.Lerp(e.PrevPos, e.Pos, _alphaInterp);
            AddBodyFlame(foot, e.Id.Slot, PilgrimArt.Glow(e.Def), e.Def);
            if (PilgrimArt.Held(e, foot, (_alphaInterp - 1f) * World.Dt) is { } bolt) _heldBolts.Add(bolt);
        }
        for (var i = 0; i < Fx.CorpseCount; i++)
        {
            ref readonly var c = ref Fx.CorpseAt(i);
            // 이셀라는 무릎을 꿇고 마지막 화살을 당기다 쓰러져 말을 남긴다. 보스의 몸 빛도 그동안 서서히 꺼진다.
            if (c.Enemy.Id == IsellaFleshArt.Boss && c.Mark != DeathMark.Shatter && _isella is not null && f.World.Defs.Rules.Ranks?.BossLight is { } last &&
                _isella.Fading((f.StageTick - c.Tick + _alphaInterp) * World.Dt) is > 0f and var left)
                f.ShortLights.Add(new PointLight(c.Pos, last.Radius, last.Color, last.Intensity * left, last.Height));
            if (PilgrimArt.Is(c.Enemy)) AddBodyFlame(c.Pos, c.Id.Slot, PilgrimArt.Glow(c.Enemy, (f.StageTick - c.Tick + _alphaInterp) * World.Dt), c.Enemy);
        }
        void AddBodyFlame(Vector2 foot, int seed, float glow, EnemyDef who)
        {
            if (glow <= 0.01f) return;
            var (a, b, c, d) = TorchSeeds(new(seed + 1f, 7f, 0f));
            var (heat, _) = TorchMotion((f.StageTick + _alphaInterp) * World.Dt, a, b, c, d);
            f.ShortLights.Add(new PointLight(foot, 84f * (0.92f + heat * 0.14f), Lerp(TorchLight, LampLight, heat), 0.55f * (0.75f + 0.25f * heat) * glow, who.Sprites.Def.BodyHeight + 14f));
        }
        // 순례자가 촉수 끝에 모으는 볼트. 불은 갈라진 끝 사이의 작은 불꽃이고, 얼음 결정은 투사체와 함께 그린다.
        foreach (var held in _heldBolts)
        {
            if (held.Cold) f.ShortLights.Add(new PointLight(held.Foot, 40f + 36f * held.Charge, IceCrystalArt.RootColor, 0.60f * held.Charge, held.Height + 5f));
            else AddCandle(f, new Vector2(held.Foot.X, held.Depth), new Vector2(held.Foot.X, held.Foot.Y - held.Height - 1f), held.Depth, 0.35f + 1.05f * held.Charge, 44f + 48f * held.Charge, 0.75f * held.Charge, Math.Clamp(held.Charge * 4f, 0f, 1f));
        }
        // 날아가는 투사체 빛(2026-11-13): 바닥 자리 위 light.height 에 뜬 점 빛 — 셰이더 빛이 3D 거리로 바닥·벽에 비춘다
        foreach (var p in f.World.Projectiles.Items)
        {
            if (p.Removed || p.Def.Light is not { } pl) continue;
            if (_meteors is not null && MeteorArt.IsTarget(p)) continue;
            if (_bladeWaves is not null && p.Def.Wave is not null) continue;
            if (_enemyMagic.AddProjectile(f, p, pl, _alphaInterp)) continue;
            if (_rotAcid is not null && RotAcidMotion.Draws(p.Def))
            {
                _rotAcid.AddGlob(f, p, _alphaInterp, pl);
                continue;
            }
            if (_volumeFire is not null && p.Def.Id == HydraPose.BoltId)
            {
                _volumeFire.AddHydraBolt(f, p, _alphaInterp, pl);
                AddHeat(f);
                continue;
            }
            if (_fireball is { Ready: true } fireball && FireballArt.IsTarget(p))
            {
                fireball.AddProjectileLights(f, p, _alphaInterp);
                continue;
            }
            if (NovaArt.IsTarget(p)) { NovaArt.AddLights(f, p, _alphaInterp); continue; }
            if (BallLightningArt.IsTarget(p)) { f.ShortLights.Add(BallLightningArt.Light(p, pl, _alphaInterp)); continue; }
            if (LightningSentryArt.IsTarget(p)) { f.ShortLights.Add(LightningSentryArt.Light(p, pl, _alphaInterp)); continue; }
            if (FrostNovaArt.IsRing(p)) { FrostNovaArt.AddLights(f, p, _alphaInterp); continue; }   // 고리 둘레 서리 빛(2026-12-03 — 고리 판정이 된 뒤)
            var modernFire = FireSpellArt.IsTarget(p.Def.Id);
            var modernInferno = _inferno is { Ready: true } && InfernoArt.IsTarget(p);
            var modernLightning = ProjectileTrace.Tracks(p);
            var chargedBolt = p.Def.Id == "pj_charged_bolt";
            var firePulse = chargedBolt ? 0.85f : modernLightning ? 0.42f : modernInferno ? 0.45f : modernFire ? 0.72f * (0.90f + 0.10f * MathF.Sin((p.Age + _alphaInterp * World.Dt) * 23f + p.Id.Slot)) : 1f;
            var color = modernInferno ? InfernoArt.LightColor(pl.Color, p.Age + _alphaInterp * World.Dt) : pl.Color;
            if (p.Def.Id == "pj_chain_lightning") color = LightningBoltArt.ChainLight;
            var age = p.Age - (1f - _alphaInterp) * World.Dt;
            var height = p.BoltDelay > 0f ? IceCrystalArt.BoltHeight(p, age)
                : p.Motion == MotionKind.IceLob ? IceCrystalArt.LobHeight(p, age)
                : p.Def.Id == EnemyMagic.ShardId ? EnemyMagic.ShardHeight(age) : pl.Height;
            var foot = StaffLaunch.Pos(p, _alphaInterp);
            var projectileLight = new PointLight(foot, pl.Radius * (p.Scale > 0f ? p.Scale : 1f) * (modernLightning && !chargedBolt ? 0.55f : 1f), color, pl.Intensity * firePulse, height);
            if (p.Def.Id == EnemyMagic.ShardId)
            {
                _enemyMagic.AddShard(foot, foot - Vector2.UnitY * height, MathX.NormalizeOr(p.Vel, Vector2.UnitY),
                    StableHash.ToUnit(StableHash.Of(p.Id.Key)), age, 1f);
            }
            if (chargedBolt && modernLightning)
                projectileLight = Fx.ChargedBolts.AdjustLight(p.Id, projectileLight, p.Age - (1f - _alphaInterp) * World.Dt, (f.StageTick - 1 + _alphaInterp) * World.Dt);
            f.ShortLights.Add(projectileLight);
            AddHeat(f);
            // 빙결 탄은 그림 모양 빛을 찍지 않는다(2026-11-29 사용자 "빙결 마법은 잔상에 광원보다 김이 나도록" — 파편마다 키운 그림이 빛 지도·발광·블룸으로 하얀 점 무리를 남겼다). 점 빛·김(FrostMist)은 그대로
            if (pl.Fx == LightFx.Frost) continue;
            // 셰이더가 없을 때 하이드라 화염탄은 원화가 희게 번지지 않도록 점 빛만 남긴다.
            if (p.Def.Id == HydraPose.BoltId || ProjectileTrace.Tracks(p)) continue;
            // 그림 모양 빛은 주문 탄만 — 소환수(골렘, 서서 때리는 그림이 있는 쫓는 투사체)는 몸 그림이 1.8배로 번져 둘레에 잔상처럼 남았다(2026-11-28 사용자 "골렘 주변에 잔상"). 점 빛은 그대로
            if (!modernFire && !modernInferno && p.Def.AttackSprite is null && ProjectileSprite(p) is { } draw) Stamp(f, draw, pl.Color, pl.Intensity * ProjectileStampGain);
            // 떨어지는 돌(메테오)도 빛 — 내려올수록 바닥이 밝아짐. 그림 모양 빛은 찍지 않는다(2026-11-29 사용자 "메테오가 잔상지는 것처럼": 공중의 돌을 키워 찍어 흐린 큰 돌이 따라다녔다)
            if (FallSprite(p) is { } fall)
            {
                f.ShortLights.Add(new PointLight(fall.Dest.Center, pl.Radius * 1.5f, pl.Color, pl.Intensity * 1.5f, 40f));
                AddHeat(f);
            }
        }
        // 몸에서 빛을 내는 적(불타는 해골 — 2026-11-13): 어둠 속에서 다가오는 게 바닥·벽에 비쳐 보인다
        // 우두머리 불꽃·냉기·번개 강화(2026-11-14)는 접두사 light — 정의 빛이 없을 때
        foreach (var e in f.World.Enemies.Items)
        {
            // 해골 대장은 다음 타격을 알릴 때만 이 사이와 명부의 붉은 빛이 바닥에 비친다.
            if (e.IsAlive && Captain.Is(e) && _captain?.Call(e.Id.Key, e.Def.Scale) is { } call)
            {
                var at = Vector2.Lerp(e.PrevPos, e.Pos, _alphaInterp) + new Vector2(call.Mouth.At.X, 0f);
                float up = Captain.Acting(e, out _) ? CaptainBody.Aloft(e.Action, e.Action.T - (1f - _alphaInterp) * World.Dt) * e.Def.Scale : 0f;
                f.ShortLights.Add(new PointLight(at, 84f, CaptainCall, .72f * call.Power, MathF.Max(14f, call.Mouth.Lift)));
                // 뛰어오른 몸은 바닥의 빛에서 벗어나 어두운 곳에 있다. 떠 있는 자리에도 비춰 신호가 묻히지 않게 한다.
                if (up > 8f) f.ShortLights.Add(new PointLight(at - new Vector2(0f, up + MathF.Max(0f, call.Mouth.Lift) * .5f), 76f, CaptainCall, 1.1f * call.Power * Math.Clamp(up / 40f, 0f, 1f), 30f));
            }
            if (!e.IsAlive || (e.Def.Light ?? AffixLight(f.World, e) ?? RankLight(f.World, e)) is not { } el) continue;
            // 무덤지기의 빛은 등불을 따라 죽고 살아난다. 바닥에 비친 붉은 빛이 다음 타격을 알린다.
            if (Gravedigger.Is(e) && _grave?.Light(e.Id.Key, e.Def.Scale) is { } ember)
            {
                f.ShortLights.Add(new PointLight(Vector2.Lerp(e.PrevPos, e.Pos, _alphaInterp) + new Vector2(ember.At.X, 0f), el.Radius * (1f + .25f * ember.Alarm), Lerp(GraveEmber, el.Color, ember.Alarm), el.Intensity * ember.Power * (1f + .8f * ember.Alarm), MathF.Max(12f, -ember.At.Y)));
                if (_grave.Glint(e.Id.Key, e.Def.Scale) is { } glint)
                    f.ShortLights.Add(new PointLight(Vector2.Lerp(e.PrevPos, e.Pos, _alphaInterp) + new Vector2(glint.At.At.X, glint.At.At.Y + glint.At.Lift + 12f), GraveFleshArt.GlintRadius, GraveEmber, el.Intensity * 1.8f * glint.Power, glint.At.Lift));
                continue;
            }
            // 점화하면 바닥을 비추던 불빛이 먼저 꺼지듯 줄었다가 몸과 함께 밝아진다.
            float heat = IgnitionPose.Heat(e.Visual.Ignition), dim = e.Igniting ? IgnitionPose.Char(e.Visual.Ignition) : 0f;
            var gain = e.Def.Id == "burning_dead" ? float.Lerp(1f, detonationGain, DetonationOverlap(f, e.Pos)) : 1f;
            f.ShortLights.Add(new PointLight(Vector2.Lerp(e.PrevPos, e.Pos, _alphaInterp), el.Radius, el.Color, el.Intensity * gain * (1f - 0.6f * dim + 0.75f * heat), el.Height - 20f * heat));
        }
        // 입자 빛(2026-11-17 사용자 요청 "맞아서 생기는 폭발 파티클도 광원으로"): 불티·빛점·전기 줄기마다 작은 빛을 그림 모양 빛 RT 에 —
        // 점 빛 상한과 따로라 수백 개도 가볍다. 꼬리는 이번에 미리 내 둔다(7층은 같은 틱이라 다시 내지 않음)
        if (_lightTex is { } lightTex)
        {
            Fx.Particles.Trails(f.World, f.StageTick);
            var src = new Rectangle(0, 0, lightTex.Width, lightTex.Height);
            Fx.Particles.ForEach((f.StageTick - 1 + _alphaInterp) * World.Dt,
                (pos, size, color, a, core) => ParticleLight(f, lightTex, src, pos, size * ParticleLightReach, color, a * (core ? 1f : 0.4f)),
                (p, a) => ParticleLight(f, lightTex, src, p.P0 + p.V * 0.5f, p.V.Length() * 0.7f + 8f, p.Color, a * 1.2f * p.Alpha));   // 전기 줄기 빛은 입자 알파만큼. 발밑 시전 빛은 LightningCastArt가 따로 보탠다.
        }
    }

    /// <summary>입자 하나의 빛 반경 = 입자 크기 × 이 값(px), 세기.</summary>
    private const float ParticleLightReach = 6f, ParticleLightGain = 0.7f;

    private static void ParticleLight(WorldFrame f, Texture2D tex, Rectangle src, Vector2 pos, float r, Rgb color, float k)
    {
        k *= ParticleLightGain;
        if (k <= 0.01f || r <= 0f) return;
        f.LightStamps.Add(new LightStamp(tex, src, new RectF(pos.X - r, pos.Y - r, pos.X + r, pos.Y + r),
            new Color(color.R / 255f * k, color.G / 255f * k, color.B / 255f * k, 1f)));
    }

    /// <summary>
    /// 그림 모양 빛 세기·크기(2026-11-17 사용자 요청 "광원으로 비슷한 모양으로"). 그림을 <see cref="StampGrow"/> 배 키워 빛 색 × 세기로 찍는다 —
    /// 그림 색 × 빛 색이라 불은 주황, 번개는 푸르게 모양대로 바닥을 비춘다. 이펙트(폭발·장판)는 크고 밝아 조금 약하게.
    /// </summary>
    private const float StampGrow = 1.8f, ProjectileStampGain = 1.2f, EffectStampGain = 0.8f;

    /// <summary>입자 하나 = 빛 색 번짐(크기 × <see cref="ParticleGlow"/>) + 흰 심(크기 그대로). 블룸이 한 번 더 번지게 한다.</summary>
    private const float ParticleGlow = 2.5f, ParticleAlpha = 0.55f, ParticleCoreAlpha = 0.7f;

    /// <summary>그림 모양 빛을 빛 곱하기 뒤 한 번 더 가산하는 세기(밝은 바닥도 물들게).</summary>
    private const float StampEmissive = 0.35f;

    /// <summary>
    /// 포탈(출구·도착·적 붉은 포탈) 바닥 빛 — 발 자리를 가운데로 한 부드러운 타원 번짐(2026-11-27 사용자 관찰 "바닥에 살짝 비치는 듯한 광원이면 좋겠는데 경계가 너무 뚜렷하다").
    /// 그 전(2026-11-18)에는 포탈 그림을 세로로 눌러 그림 모양 빛으로 찍었는데, 그림 테두리가 그대로 바닥에 고리 선으로 남았다.
    /// 그림에 기대지 않으니 포탈 그림을 바꿔 끼워도 같다.
    /// </summary>
    private void PortalLight(WorldFrame f, Rgb color, Vector2 pos, float scale, float k)
    {
        k *= PortalGlowGain;
        if (k <= 0.01f || _lightTex is not { } tex) return;
        var hw = PortalGlowReach * scale;
        var hh = hw * 0.5f;   // 등각 바닥
        f.LightStamps.Add(new LightStamp(tex, new Rectangle(0, 0, tex.Width, tex.Height), new RectF(pos.X - hw, pos.Y - hh, pos.X + hw, pos.Y + hh),
            new Color(color.R / 255f * k, color.G / 255f * k, color.B / 255f * k, 1f)));
    }

    /// <summary>포탈 바닥 빛 반지름(px, 배율 1 — 포탈 그림 폭 96 보다 조금 넓게)·세기.</summary>
    private const float PortalGlowReach = 80f, PortalGlowGain = 0.8f;

    /// <summary>빛점 하나(가산): 빛 색 번짐(크기 × <see cref="ParticleGlow"/>) + <paramref name="core"/> 면 흰 심.</summary>
    private void Mote(Primitives prim, Vector2 pos, float size, Rgb color, float a, bool core)
    {
        var src = new RectI(0, 0, prim.Light.Width, prim.Light.Height);
        var r = size * ParticleGlow;
        _additive.Add(new GlowDraw(prim.Light, src, new RectF(pos.X - r, pos.Y - r, pos.X + r, pos.Y + r), color, a * ParticleAlpha));
        if (core) _additive.Add(new GlowDraw(prim.Light, src, new RectF(pos.X - size, pos.Y - size, pos.X + size, pos.Y + size), Rgb.White, a * ParticleCoreAlpha));
    }

    /// <summary>
    /// 내리꽂는 번개(효과 <c>procedural: "strike"</c> — 감전 발동·썬더 스톰). 줄기·바닥 전류·불티는 <see cref="StormArt.Strike"/>, 여기서는 나오는 자리와 맞은 자리 섬광만 정한다.
    /// 썬더 스톰은 머리 위 먹구름 밑에서, 감전은 대상 위 <see cref="StrikeHeight"/> 에서 가늘게 내려온다.
    /// </summary>
    private void Strike(Primitives prim, in FxEvent e, float age)
    {
        var power = LightningArcs.Flash(age, StormArt.StrikeLife);
        if (power <= 0f) return;
        var thunder = e.Def.Id == ThunderStrikeFx;
        if (_arcsMesh is not null)
        {
            var sway = StableHash.ToSigned(StableHash.Of((uint)e.Tick)) * 40f;
            var (from, ground) = thunder && _thunder is { } storm ? StormArt.Root(e, storm.Foot, storm.Radius) : (e.Pos + new Vector2(sway, -StrikeHeight), e.Pos.Y);
            from.Y = MathF.Min(from.Y, e.Pos.Y - StrikeHeight * 0.45f);   // 화면 위쪽 적은 구름과 높이가 비슷해 번개가 옆으로 눕는다 — 늘 맞는 자리 위에서
            StormArt.Strike(_arcsMesh, e, from, ground, age, thunder ? 1f : 0.5f, thunder ? null : e.Def.Tint.ToXna(1f));
        }
        Mote(prim, e.Pos - new Vector2(0f, 6f), thunder ? 9f : 5f, e.Def.Tint, power * 0.8f, core: true);
        if (_lightTex is { } light)   // 맞은 돌바닥이 납작하게 빛난다
        {
            var r = (e.Radius > 0f ? e.Radius : 34f) * 1.25f;
            _additive.Add(new GlowDraw(light, new RectI(0, 0, light.Width, light.Height), new RectF(e.Pos.X - r, e.Pos.Y - r * 0.5f, e.Pos.X + r, e.Pos.Y + r * 0.5f), e.Def.Tint, power * 0.5f));
        }
    }

    /// <summary>방 등불 빛 색·불꽃 높이(발에서 px)·꺼지기 전 흐려지는 초.</summary>
    private static readonly Rgb LampLight = new(255, 180, 90), LampPost = new(48, 40, 34), LampPostEdge = new(90, 76, 60), LampFlame = new(255, 170, 70);
    private const float LampFlameHeight = 46f, LampFadeSeconds = 3f;

    private const string LampStandSprite = "obj_lamp_stand";
    /// <summary>큰 촛대 세 초 끝(발에서 px — 그림 픽셀로 잼, 사용자 "삼지창 세 개 끝에 붙어야"). 왼쪽 가장 높고 오른쪽 가장 낮다.</summary>
    private static readonly Vector2[] LampCandleTips = [new(-7f, -64f), new(-2f, -61f), new(4f, -59f)];

    /// <summary>대체 촛대의 버프 색과 진행 표시. 불꽃은 DrawLampStands에서 모은다.</summary>
    private void DrawLampCandles(Primitives prim, Lamp lamp, float time, LampRulesDef? rules)
    {
        var p = lamp.Pos;
        var w = _world!;
        var color = LampColor(w, lamp);
        var barAt = p + new Vector2(-2f, -64f);
        if (rules is not null)
        {
            if (lamp.Ready && lamp.KindleTicks > 0) LampBar(prim, barAt, lamp.KindleProgress(rules), LampFlame);
        }
        void Halo(Vector2 at, float alpha) => Glow(prim, at - new Vector2(0f, 4f), 8f, color, 0.7f * alpha);
        if (lamp.Lit)
        {
            var fade = MathF.Min(1f, lamp.Burn / LampFadeSeconds);
            var flick = 0.85f + 0.15f * MathF.Sin(time * 11f + p.X * 0.03f) * MathF.Sin(time * 7.3f + p.Y * 0.05f);
            foreach (var tip in LampCandleTips) Halo(p + tip, fade);
            Glow(prim, p + new Vector2(-2f, -66f), 26f * flick, color, 0.5f * fade);
            LampZone(prim, lamp, rules, color, fade, time);
        }
        else if (lamp.Ready)
        {
            var pulse = 0.5f + 0.5f * MathF.Sin(time * 2.5f + p.X * 0.01f);
            var kindle = rules is null ? 0f : lamp.KindleProgress(rules);
            var lit = (int)(kindle * LampCandleTips.Length);   // 켜는 중: ⅓ 마다 초 하나
            for (var i = 0; i < LampCandleTips.Length; i++)
            {
                var tip = p + LampCandleTips[i];
                if (i < lit) Halo(tip, 0.9f);
                else Glow(prim, tip, 3f + pulse, color, 0.8f);   // 숯불(어둠 속 길잡이 — 버프를 알면 그 색)
            }
            var src = new RectI(0, 0, prim.Light.Width, prim.Light.Height);
            _additive.Add(new GlowDraw(prim.Light, src, new RectF(p.X - 40f, p.Y - 14f, p.X + 40f, p.Y + 14f), color, 0.5f + 0.4f * pulse));
        }
    }

    private bool TryLampSprite(World w, string id, out SpriteDef def, out SpriteHandle handle)
    {
        handle = default!;
        return w.Defs.Sprites.TryGet(id, out def!) && Art.TryGetSprite(def, "", out handle);
    }

    /// <summary>벽 횃불과 화로, 방 촛불의 위치와 높이는 방 메시의 불씨 자리에서 읽는다.</summary>
    private void DrawTorches(WorldFrame f, RoyalHall? hall)
    {
        _torchSpots.Clear();
        if (_room is not { } room || _arena is null) return;
        var iso = _arena.Iso;
        var h16 = iso.H + 16f;
        var time = (f.StageTick + _alphaInterp) * World.Dt;
        var shopDoor = f.World.Room?.Shop?.Place;
        var hush = _cinders?.Hush ?? 1f;   // 이셀라가 2페이즈로 넘어가는 동안 방의 불이 잦아든다
        for (var i = 0; i < room.Torches.Count; i++)
        {
            var t = room.Torches[i];
            var flame = hall?.Flame(t) ?? 1f;
            if (flame < 0.05f) continue;
            var floor = new Vector2(32f * iso.N + 32f * (t.X - t.Y), h16 + 16f * (t.X + t.Y));
            var lift = 39.1918f * t.Z;
            var pos = floor - new Vector2(0f, lift);
            if (pos.X < f.View.X0 - 64f || pos.X > f.View.X1 + 64f || pos.Y < f.View.Y0 - 64f || pos.Y > f.View.Y1 + 64f) continue;
            if (BehindShopDoor(shopDoor, floor, pos)) continue;
            _torchSpots.Add(floor);
            var (r0, r1, r2, r3) = TorchSeeds(t);
            var depthY = h16 + 16f * (t.X + t.Y + 0.8165f * t.Z + TorchDepthBias);
            var (heat, lean) = TorchMotion(time, r0, r1, r2, r3);
            var gust = Fx.Reactions.Gust(floor, time);
            lean = Math.Clamp(lean + gust.X + 0.32f * gust.Y, -1f, 1f);
            heat *= 1f - 0.65f * Math.Min(1f, gust.Length());
            if (hall is not null && RoyalHall.IsBrazier(t))
            {
                // 잔의 안지름은 약 29px. 점화 때는 불길과 광원을 함께 키운다.
                var height = (40f + 16f * heat + 4f * r2) * flame;
                var foot = pos + Vector2.UnitY;
                var size = new Vector2(43f * MathF.Sqrt(flame), height);
                _volumeFire?.AddBrazier(foot, size, lean, r0, floor.Y, depthY);
                _torchFx?.Source(foot + new Vector2(lean * 2f, -height * 0.42f), scale: 0.62f * MathF.Min(flame, 1f));
                var glow = Lerp(new Rgb(255, 110, 32), new Rgb(255, 177, 82), heat);
                f.ShortLights.Add(new PointLight(floor + new Vector2(lean * 2f, 0f), TorchLightRadius * (0.96f + 0.2f * heat),
                    glow, (0.76f + 0.48f * heat) * flame, lift + height * 0.23f));
                continue;
            }
            var flameH = 34f * (0.78f + 0.28f * heat + 0.08f * r2) * (0.36f + 0.64f * MathF.Min(1.2f, hush));
            // 헝겊 끝에 1px 겹쳐 심지를 고정한다. 빛은 불길의 아래쪽 1/3을 따라간다.
            var wick = pos + Vector2.UnitY;
            _volumeFire?.AddWallTorch(wick, flameH, lean, r0, floor.Y, depthY);
            _torchFx?.Source(wick + new Vector2(lean * 3f, -flameH * 0.48f), scale: 0.5f);
            var center = floor + new Vector2(lean * 1.3f, 0f);
            var color = Lerp(new Rgb(255, 119, 43), new Rgb(255, 170, 83), heat);
            f.ShortLights.Add(new PointLight(center, TorchLightRadius * (0.92f + heat * 0.14f), color, (0.64f + heat * 0.42f) * hush, lift + flameH * 0.2f));
        }
        var shrine = room.Sky?.Valley is not null;
        var forest = room.Sky?.Door;
        // 납골당 소품의 켜진 심지. 상인 문 뒤의 불빛은 문이 열려도 제외한다.
        for (var i = 0; i < room.Candles.Count; i++)
        {
            var t = room.Candles[i];
            var floor = new Vector2(32f * iso.N + 32f * (t.X - t.Y), h16 + 16f * (t.X + t.Y));
            var lift = 39.1918f * t.Z;
            var pos = floor - new Vector2(0f, lift);
            if (pos.X < f.View.X0 - 64f || pos.X > f.View.X1 + 64f || pos.Y < f.View.Y0 - 64f || pos.Y > f.View.Y1 + 64f) continue;
            if (BehindShopDoor(shopDoor, floor, pos)) continue;
            var depthY = h16 + 16f * (t.X + t.Y + 0.8165f * t.Z + TorchDepthBias);
            var glow = room.CandleGlows[i];
            // 문턱 촛불만 작게 줄인다. 전투 이펙트와 다른 방의 블룸은 그대로 둔다.
            var threshold = forest is not null && Vector2.DistanceSquared(forest.At, new Vector2(t.X, t.Y)) < 16f;
            AddCandle(f, floor, pos, depthY, RoomCandleScale * (room.Sky?.Candle ?? 1f) * (threshold ? 0.9f : 1f),
                RoomCandleLightRadius * MathF.Sqrt(glow) * (shrine ? 1.22f : threshold ? 0.88f : 1f),
                RoomCandleLightIntensity * glow * hush, threshold ? 0.88f : 1f);
        }
        if (room.Sky is null) return;
        void AddLamp(RoomSky.Lamp lamp, float share)
        {
            var floor = new Vector2(32f * iso.N + 32f * (lamp.At.X - lamp.At.Y), h16 + 16f * (lamp.At.X + lamp.At.Y));
            var (r0, r1, r2, r3) = TorchSeeds(lamp.At);
            var (heat, _) = TorchMotion(time, r0, r1, r2, r3);
            f.ShortLights.Add(new PointLight(floor, lamp.Radius, lamp.Color, lamp.Power * share * (1f - lamp.Flicker * (1f - heat)), 39.1918f * lamp.At.Z)
                { FloorAspect = shrine ? 1.75f : 1f });
        }
        foreach (var lamp in room.Sky.Lamps) AddLamp(lamp, 1f);
        // 문 너머의 빛은 문이 열리는 만큼 새어 나온다
        if (room.Door is { Ajar: > 0f and var ajar })
            foreach (var lamp in room.Sky.Door!.Lamps) AddLamp(lamp, ajar);
        foreach (var fire in room.Sky.Fires)
        {
            var floor = new Vector2(32f * iso.N + 32f * (fire.At.X - fire.At.Y), h16 + 16f * (fire.At.X + fire.At.Y));
            var foot = floor - new Vector2(0f, 39.1918f * fire.At.Z);
            if (foot.X < f.View.X0 - 64f || foot.X > f.View.X1 + 64f || foot.Y < f.View.Y0 - 64f || foot.Y > f.View.Y1 + 64f) continue;
            _torchSpots.Add(floor);
            var (r0, r1, r2, r3) = TorchSeeds(fire.At);
            var (heat, lean) = TorchMotion(time, r0, r1, r2, r3);
            var height = (40f + 16f * heat + 4f * r2) * fire.Size;
            _volumeFire?.AddBrazier(foot, new Vector2(43f * fire.Size, height), lean, r0, floor.Y, h16 + 16f * (fire.At.X + fire.At.Y + 0.8165f * fire.At.Z + TorchDepthBias), fire.Haze, shrine || forest is not null);
            var spread = shrine ? new Vector2(10f, 7f) : forest is not null ? new Vector2(6f, 4f) : default;
            _torchFx?.Source(foot + new Vector2(lean * 2f, -height * 0.42f), spread, (shrine ? 1.22f : forest is not null ? 1.62f : 0.62f) * fire.Size);
            if (shrine && _rim is not null)
                _rim.Hearth = (floor, foot.Y - height * 0.30f, f.HeroLift, heat);
        }
    }

    /// <summary>바깥 방: 가지 사이로 떨어지는 빛줄기와 스스로 빛나는 면을 빛 곱한 월드에 더한다.</summary>
    private void DrawOutdoorLight(SpriteBatch batch, Texture2D pixel, RoomMesh room, IsoMath iso, WorldFrame f, Matrix toTarget)
    {
        if (_shaderLight?.GroundRT is not { } ground || _shaderLight.NormalRT is not { } normals) return;
        _moonlight?.Air(batch, pixel, _worldRT!, room, iso, f.Camera, f.World.ViewSize, ground, normals, (f.StageTick + _alphaInterp) * World.Dt);
        _roomRenderer!.DrawGlow(batch.GraphicsDevice, room, toTarget * Matrix.CreateOrthographicOffCenter(0, _worldRT!.Width, _worldRT.Height, 0, 0, -1), iso, DepthRead, _ => 1f);
    }

    /// <summary>방 촛불 불꽃 배율(주술진 촛불 판 크기 대비 — 방 초가 더 가늘다)·바닥 빛 반경·세기.</summary>
    private const float RoomCandleScale = 0.75f, RoomCandleLightRadius = 52f, RoomCandleLightIntensity = 0.55f;

    /// <summary>심지 끝은 고정하고 불꽃과 광원이 같은 박자로 기울고 밝아진다.</summary>
    private void AddCandle(WorldFrame f, Vector2 floor, Vector2 wick, float depthY, float scale, float radius, float intensity, float alpha = 1f)
    {
        if (scale <= 0f || alpha <= 0.01f) return;
        var (a, b, c, d) = TorchSeeds(new(wick.X, wick.Y, 0f));
        var (heat, lean) = TorchMotion((f.StageTick + _alphaInterp) * World.Dt, a, b, c, d);
        lean = Math.Clamp(lean + Fx.Reactions.Gust(floor, (f.StageTick + _alphaInterp) * World.Dt).X, -1f, 1f);
        var size = new Vector2(9f, 14f + heat * 5f + d * 2f) * scale;
        _volumeFire?.AddCandle(wick, size, lean, a, floor.Y, depthY, alpha);
        if (radius <= 0f || intensity <= 0f) return;
        var lift = floor.Y - wick.Y + size.Y * 0.26f;
        var center = new Vector2(wick.X + lean * scale * 0.55f, floor.Y);
        f.ShortLights.Add(new PointLight(center, radius * (0.92f + heat * 0.14f), Lerp(TorchLight, LampLight, heat),
            intensity * (0.7f + 0.3f * heat) * alpha, lift));
    }

    /// <summary>
    /// 앞벽 새는 빛(2026-12-03): 빠진 돌 틈·창살 창(<see cref="RoomMesh.Leaks"/>)마다 따뜻한 빛 덩이를 빛 곱한 뒤 더한다. 높이 지도에 틈이 없어 빛 셰이더로는 틈 안이 그림자였다.
    /// 빛 덩이는 틈보다 크게 그리되 방 깊이(<see cref="DepthRead"/>)로 둘레 돌·쇠막대 뒤에 가려 구멍 안에만 보인다 — 틈은 바깥 면 바로 안쪽, 창은 안쪽 면(쇠막대 뒤) 자리.
    /// 깊이는 <paramref name="depthFx"/>(SpriteNoShadow — 발 y ÷ 4096 을 그 자리에 세운 세로 판의 시선 깊이로)가 바꾼다. 일반 SpriteBatch 깊이는 방 메시 깊이와 단위가 달라 다 가려졌다.
    /// 세기는 같은 앞벽의 가장 가까운 횃불이 가까울수록 세고(<see cref="LeakReach"/> 밖이면 0) 그 횃불과 같은 박자로 일렁인다(벽 너머 방 안 횃불 빛이 새는 것처럼).
    /// </summary>
    private void DrawWallLeaks(SpriteBatch batch, Matrix toTarget, Texture2D glow, RoomMesh room, float time, RectF view, RoyalHall? hall, Effect? depthFx)
    {
        var iso = _arena!.Iso;
        var h16 = iso.H + 16f;
        var src = new Rectangle(0, 0, glow.Width, glow.Height);
        var origin = new XnaVector2(glow.Width * 0.5f, glow.Height * 0.5f);
        var begun = false;
        foreach (var l in room.Leaks)
        {
            var p = l.At;
            var pos = new Vector2(32f * iso.N + 32f * (p.X - p.Y), h16 + 16f * (p.X + p.Y) - 39.1918f * p.Z);
            if (pos.X < view.X0 - 64f || pos.X > view.X1 + 64f || pos.Y < view.Y0 - 64f || pos.Y > view.Y1 + 64f) continue;
            var best = float.MaxValue;
            var near = default(Microsoft.Xna.Framework.Vector3);
            foreach (var t in room.Torches)
            {
                // 같은 앞벽 횃불만(벽 두께 방향 좌표가 1.5칸 안) — 뒤 벽 모서리 횃불에 앞벽 끝 틈이 켜져 어두운 벽 위에 빛만 떠 보였다(2026-12-03 사용자 "5시쪽은?")
                if (MathF.Abs(l.AlongX ? t.Y - p.Y : t.X - p.X) > 1.5f) continue;
                var d2 = (t.X - p.X) * (t.X - p.X) + (t.Y - p.Y) * (t.Y - p.Y);
                if (d2 < best) { best = d2; near = t; }
            }
            var reach = 0f;
            var flicker = 1f;
            if (best < float.MaxValue)
            {
                reach = Math.Clamp(1f - MathF.Sqrt(best) / LeakReach, 0f, 1f);
                reach *= hall?.Flame(near) ?? 1f;
                var (r0, r1, r2, r3) = TorchSeeds(near);
                flicker = 0.64f + TorchMotion(time, r0, r1, r2, r3).Heat * 0.42f;
            }
            // 가까운 횃불이 없으면 새지 않는다 — 어두운 벽에 빛 덩이만 떠 벽 밖 횃불처럼 보였다(2026-12-03 사용자 "7시 5시 벽 바깥쪽 횃불은 제거")
            var a = (l.Window ? LeakWindow : LeakHole) * reach * flicker;
            if (a <= 0.01f) continue;
            if (!begun)
            {
                batch.Begin(SpriteSortMode.Deferred, BlendState.Additive, SamplerState.LinearClamp, depthFx is not null ? DepthRead : DepthStencilState.None, RasterizerState.CullNone, depthFx, toTarget);
                begun = true;
            }
            var depth = Math.Clamp((h16 + 16f * (p.X + p.Y)) / 4096f, 1e-5f, 1f);   // 빛 자리 바닥 y(세로 판 발) — 높이는 화면 y 로 셰이더가 넣음
            // 구멍 크기 안으로만(벽 방향 한 칸 = 화면 가로 32px, 높이 한 칸 = 39px). 번짐이 크면 벽 아래 빈 곳(방 메시가 없어 깊이가 비어 가리지 못함)까지 넘쳐
            // 벽 밖에 떠 있는 횃불처럼 보였다(2026-12-03 사용자 "7시 5시 벽 바깥쪽 횃불은 제거")
            var w = l.Width * 32f;
            var h = l.Height * 39.1918f;
            foreach (var (k, ka) in LeakLayers)   // 조금 큰 번짐 + 밝은 속
                batch.Draw(glow, new XnaVector2(pos.X, pos.Y), src, new Color(LeakColor.R / 255f * a * ka, LeakColor.G / 255f * a * ka, LeakColor.B / 255f * a * ka, 1f),
                           0f, origin, new XnaVector2(w * k / glow.Width, h * k / glow.Height), SpriteEffects.None, depth);
        }
        if (begun) batch.End();
    }

    /// <summary>새는 빛 세기(틈·창 — 가까운 횃불이 바로 옆일 때)·횃불이 닿는 거리(하위 칸)·색.</summary>
    private const float LeakHole = 2f, LeakWindow = 2.4f, LeakReach = 5f;
    private static readonly Rgb LeakColor = new(255, 150, 70);
    private static readonly (float Size, float Alpha)[] LeakLayers = [(1.25f, 0.45f), (0.9f, 1f)];

    /// <summary>횃불 자리(하위 칸)에서 뽑는 0..1 값 넷 — 순번이 아니라 자리라 방을 다시 지어도 같은 횃불은 같은 박자.</summary>
    private static (float, float, float, float) TorchSeeds(Microsoft.Xna.Framework.Vector3 t)
    {
        var h = (uint)MathF.Round(t.X * 100f) * 73856093u ^ (uint)MathF.Round(t.Y * 100f) * 19349663u;
        float Next() { h ^= h << 13; h ^= h >> 17; h ^= h << 5; return (h & 0xFFFFFF) / (float)0x1000000; }
        return (Next(), Next(), Next(), Next());
    }

    // 천천히 바뀌는 기류에 짧은 떨림이 섞인다. 같은 열기로 불꽃 높이와 벽·틈새 밝기를 정한다.
    private static (float Heat, float Lean) TorchMotion(float time, float a, float b, float c, float d)
    {
        var gust = MathF.Sin(time * (3.2f + c) + a * MathF.Tau);
        var flutter = MathF.Sin(time * (12f + 4f * b) + d * MathF.Tau + gust);
        var heat = 0.54f + 0.23f * MathF.Sin(time * (6f + 2f * d) + b * MathF.Tau)
            + 0.15f * flutter + 0.08f * MathF.Sin(time * 27f + c * MathF.Tau);
        return (heat, 0.64f * gust + 0.25f * MathF.Sin(time * 7.1f + c * MathF.Tau) + 0.11f * flutter);
    }

    /// <summary>깊이를 조금 앞으로(하위 칸) — 횃불이 붙은 벽기둥 앞면에 가리지 않게.</summary>
    private const float TorchDepthBias = 0.15f;
    private const float TorchLightRadius = 178f;
    private static readonly Rgb TorchLight = new(255, 150, 70);

    // ── 촛불 주술진(2026-12-04 사용자 "버프 촛불을 주술진으로"·"주술진 안에 있으면 불이 켜지고") ─────────────
    // 원작 큰 촛대 대신 바닥 주술진 무늬(직접 제작 — 실제 종교 상징 없음) + 촛대 자리 촛불 다섯. 진 안에 서면 켜는 진행 ⅕ 마다 촛불이 하나씩 붙고(RitualCandles),
    // 진 밖에서도 이미 켠 촛불은 남는다. 다 켜지면 무늬가 버프 색으로(저주면 핏빛으로 느리게 맥동) 빛난다.
    // 무늬 그림이 없으면 예전 촛대(obj_lamp_stand) → 코드 그림 순으로 돌아간다.

    internal const string RitualSigilFile = "own/objects/ritual_sigil.png";
    /// <summary>무늬 반폭 = 켜는 반경 × 이 값(테두리 고리가 켜는 둘레와 거의 겹침). 바닥이라 세로는 반.</summary>
    private const float RitualScale = 1.1f;
    /// <summary>무늬를 미리 줄인 크기(가로 — 세로는 반). 1024² 원본을 실제 표시 크기(1080p 에서 약 260×130px) 가까이 상자 평균으로 줄여 가는 선이 점 샘플링에 끊기지 않게.</summary>
    private const int RitualSigilWidth = 256;
    /// <summary>줄일 때 세기 배율(premultiplied 그대로 곱함 — 흰 선이라 색이 바래지 않는다).</summary>
    private const int RitualSigilGain = 3;
    /// <summary>바닥 분필 선(월드 층 — 바닥 빛을 받음)·저주 빛 색.</summary>
    private static readonly Rgb RitualChalk = new(176, 164, 142), RitualCurse = new(210, 30, 40);
    private const float RitualChalkAlpha = 0.55f;
    /// <summary>촛불 높이(월드 px — 녹은 정도가 달라 보이게 촛대마다 다름)·반폭.</summary>
    private static readonly float[] CandleHeights = [12f, 9f, 11f, 8f, 10f];
    private const float CandleHalfWidth = 2f;
    private static readonly Rgb CandleWax = new(214, 200, 160), CandleWaxDark = new(146, 126, 92), CandleWaxLight = new(242, 232, 204), CandleWick = new(40, 32, 26);
    /// <summary>심지 하나의 바닥 빛과 점화된 주술진의 중심광 높이.</summary>
    private const float CandleLightRadius = 44f, CandleLightIntensity = 0.5f, RitualLightHeight = 28f;
    private const float RitualLabelLift = 60f;

    private Texture2D? _ritualSigil;
    private bool _ritualSigilTried;

    /// <summary>줄인 주술진 무늬(처음 부를 때 한 번 만듦). 그림이 없으면 null.</summary>
    private Texture2D? RitualSigil()
    {
        if (_ritualSigilTried) return _ritualSigil;
        _ritualSigilTried = true;
        if (Art.Store.Load(RitualSigilFile) is not { } full) return null;
        _ritualSigil = ReduceRitualSigil(full, RitualSigilWidth, RitualSigilWidth / 2);
        _app.Log.Info($"RITUAL sigil={full.Width}x{full.Height} -> {_ritualSigil.Width}x{_ritualSigil.Height}");
        return _ritualSigil;
    }

    /// <summary><paramref name="full"/> 을 <paramref name="w"/>×<paramref name="h"/> 로 상자 평균 × <see cref="RitualSigilGain"/>(premultiplied 라 그대로 평균해도 테두리가 검게 번지지 않는다).</summary>
    internal static Texture2D ReduceRitualSigil(Texture2D full, int w, int h)
    {
        var src = new Color[full.Width * full.Height];
        full.GetData(src);
        int bx = Math.Max(1, full.Width / w), by = Math.Max(1, full.Height / h), n = bx * by;
        var dst = new Color[w * h];
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                int r = 0, g = 0, b = 0, a = 0;
                for (var yy = y * by; yy < (y + 1) * by && yy < full.Height; yy++)
                    for (var xx = x * bx; xx < (x + 1) * bx && xx < full.Width; xx++)
                    {
                        var c = src[yy * full.Width + xx];
                        r += c.R; g += c.G; b += c.B; a += c.A;
                    }
                // 선이 가늘어(원본 6px → 가로 1.5px·세로 0.75px) 평균만 하면 거의 안 보였다 — 세기를 키워 선 굵기만큼 다시 채움
                int Gain(int v) => Math.Min(255, v * RitualSigilGain / n);
                dst[y * w + x] = new Color((byte)Gain(r), (byte)Gain(g), (byte)Gain(b), (byte)Gain(a));
            }
        var t = new Texture2D(full.GraphicsDevice, w, h, false, SurfaceFormat.Color) { Name = full.Name + "#ritual" };
        t.SetData(dst);
        return t;
    }

    /// <summary>바닥 무늬 사각형(등각 — 세로 반).</summary>
    private static RectF RitualRect(Vector2 p, LampRulesDef rules)
    {
        var half = rules.KindleRadius * RitualScale;
        return new RectF(p.X - half, p.Y - half * 0.5f, p.X + half, p.Y + half * 0.5f);
    }

    /// <summary>촛불 <paramref name="i"/> 의 발(바닥 자리).</summary>
    private static Vector2 RitualSeat(Vector2 p, LampRulesDef rules, int i)
    {
        var half = rules.KindleRadius * RitualScale;
        var s = RitualCandles.Seats[i];
        return p + new Vector2(s.X * half, s.Y * half * 0.5f);
    }

    /// <summary>촛불 불꽃 크기 몫(0 = 꺼짐). 켜짐 = 모두(끄는 중이면 작아짐), 켜는 중 = 붙은 것만.</summary>
    private static float CandleFlame(Lamp lamp, LampRulesDef rules, int i)
    {
        if (lamp.Lit) return 0.55f + 0.45f * MathF.Min(1f, lamp.Burn / LampFadeSeconds);
        if (!lamp.Ready || rules.KindleTime <= 0f) return 0f;
        return i < RitualCandles.Lit(lamp.KindleProgress(rules)) ? 0.85f : 0f;
    }

    /// <summary>
    /// 주술진 바닥 층(월드 — 바닥 빛을 받고 안개에 가림): 분필 무늬 + 촛불 몸통·심지·촛농 웅덩이, 켜진 심지마다 입체 불꽃과 작은 광원.
    /// 입체 불은 빛 곱한 뒤 한꺼번에 그려지므로 여기(월드 층)서 모은다 — 7층(<see cref="DrawRitualGlow"/>)에서는 이미 늦다.
    /// </summary>
    private void DrawRitualFloor(SpriteBatch batch, WorldFrame f, Primitives prim, Texture2D sigil)
    {
        var w = f.World;
        if (Core.Sim.Heroes.Lantern.LampRules(w) is not { } rules) return;
        var src = new RectI(0, 0, sigil.Width, sigil.Height);
        var px = new RectI(0, 0, 1, 1);
        var lightSrc = new RectI(0, 0, prim.Light.Width, prim.Light.Height);
        var time = (f.StageTick - 1 + _alphaInterp) * World.Dt;   // 7층 등불 그리기와 같은 시계
        // 손에 들어온 순간만 작은 주술진이 발밑에 찍힌다. 지속 중에는 장판처럼 보이지 않게 거둔다.
        if (_lanternAura.Surge > 0f)
        {
            var p = f.HeroDraw;
            var r = 23f + 21f * _lanternAura.Surge;
            var seal = new RectF(p.X - r, p.Y - r * .5f, p.X + r, p.Y + r * .5f);
            _ritualGlows.Add(new GlowDraw(sigil, src, seal, _lanternAura.Color, _lanternAura.Surge));
            _ritualGlows.Add(new GlowDraw(prim.Light, lightSrc, seal, _lanternAura.Color, .48f * _lanternAura.Surge));
        }
        foreach (var lamp in w.Lamps)
        {
            // 다른 횃불이 타는 동안 분필 무늬와 꺼진 초만 남기고 심지·바닥 광원은 끈다.
            var showFire = lamp.Lit || lamp.CanKindle(w);
            if (showFire) CollectRitualGlow(w, prim, lamp, rules, sigil, time);
            var fogA = f.Fog ? FogMath.PosAlpha(w.Visibility, lamp.Pos, f.StageTick, f.HeroDraw) : 1f;
            if (fogA <= 0f) continue;
            DrawUnit(batch, sigil, src, RitualRect(lamp.Pos, rules), RitualChalk, RitualChalkAlpha * fogA);
            for (var i = 0; i < RitualCandles.Count; i++)
            {
                var foot = RitualSeat(lamp.Pos, rules, i);
                var h = CandleHeights[i];
                var x0 = foot.X - CandleHalfWidth;
                var x1 = foot.X + CandleHalfWidth;
                DrawUnit(batch, prim.Light, lightSrc, new RectF(foot.X - 5f, foot.Y - 2f, foot.X + 5f, foot.Y + 2f), CandleWaxDark, 0.8f * fogA, foot.Y);   // 촛농 웅덩이
                DrawUnit(batch, prim.Pixel, px, new RectF(x0, foot.Y - h, x1, foot.Y), CandleWax, fogA, foot.Y);
                DrawUnit(batch, prim.Pixel, px, new RectF(x0, foot.Y - h, x0 + 1f, foot.Y), CandleWaxDark, fogA, foot.Y);            // 그늘진 왼쪽
                DrawUnit(batch, prim.Pixel, px, new RectF(x1 - 1.5f, foot.Y - h, x1 - 0.5f, foot.Y), CandleWaxLight, 0.7f * fogA, foot.Y);   // 밝은 오른쪽
                DrawUnit(batch, prim.Pixel, px, new RectF(x0, foot.Y - h, x1, foot.Y - h + 1f), CandleWaxLight, 0.8f * fogA, foot.Y);     // 윗면
                DrawUnit(batch, prim.Pixel, px, new RectF(foot.X - 0.5f, foot.Y - h - 2f, foot.X + 0.5f, foot.Y - h), CandleWick, fogA, foot.Y);
                if (!showFire) continue;
                var flame = CandleFlame(lamp, rules, i);
                var fade = lamp.Lit ? MathF.Min(1f, lamp.Burn / LampFadeSeconds) : 1f;
                AddCandle(f, foot, foot - new Vector2(0f, h + 1f), foot.Y, flame, CandleLightRadius,
                    lamp.Lit ? 0.22f : CandleLightIntensity, fade * fogA);
            }
        }
    }

    /// <summary>
    /// 주술진 무늬 빛 모으기(월드 층에서 — 그리기는 빛 곱한 뒤 <see cref="DrawRitualGlows"/>): 켜짐 = 버프 색(저주면 핏빛 느린 맥동) + 진 안 엷은 빛,
    /// 켤 수 있음 = 엷게 숨 쉬다(어둠 속 길잡이 — 버프를 알면 그 색) 켜는 진행만큼 차오름. 꺼진 뒤 기다림 = 없음.
    /// </summary>
    private void CollectRitualGlow(World w, Primitives prim, Lamp lamp, LampRulesDef rules, Texture2D sigil, float time)
    {
        var color = LampColor(w, lamp);
        var src = new RectI(0, 0, sigil.Width, sigil.Height);
        var dest = RitualRect(lamp.Pos, rules);
        var phase = lamp.Pos.X * 0.01f;
        if (lamp.Lit)
        {
            var fade = MathF.Min(1f, lamp.Burn / LampFadeSeconds);
            var curse = Core.Sim.Heroes.Lantern.BuffDef(w, lamp.Buff) is { Curse: true };
            var pulse = 0.5f + 0.5f * MathF.Sin(time * (curse ? 1.3f : 2f) + phase);
            var glow = curse ? RitualCurse : color;
            _ritualGlows.Add(new GlowDraw(sigil, src, dest, glow, (0.6f + 0.3f * pulse) * fade));
            _ritualGlows.Add(new GlowDraw(prim.Light, new RectI(0, 0, prim.Light.Width, prim.Light.Height), dest, glow, (0.12f + 0.08f * pulse) * fade));
        }
        else if (lamp.Ready)
        {
            var ratio = lamp.KindleProgress(rules);
            var pulse = 0.5f + 0.5f * MathF.Sin(time * 2.5f + phase);
            _ritualGlows.Add(new GlowDraw(sigil, src, dest, color, 0.12f + 0.1f * pulse + 0.45f * ratio));
        }
    }

    /// <summary>
    /// 주술진 무늬 빛(빛 곱한 뒤 더하기 — 어둠 속에서도 보임). 7층에 그렸더니 진 안에 선 주인공 다리·앞 철창 위로 무늬가 덧칠돼(2026-12-04 캡처)
    /// 바닥 예고 불빛과 같은 판정(<see cref="GroundGlowRenderer.DrawDecals"/> — 바닥 y·법선 버퍼)으로 유닛·세로 벽 픽셀을 건너뛴다.
    /// 그 버퍼가 없으면 방 깊이로만 가린다: 바닥 무늬라 한 장(발 하나)으로는 무늬를 가로지르는 철창 뒤쪽을 못 가려, 가로 띠 <see cref="RitualStrips"/> 개로 잘라 띠마다 그 아랫변을 발 깊이로.
    /// </summary>
    private void DrawRitualGlows(SpriteBatch batch, Matrix toTarget, Effect? depthFx)
    {
        if (_ritualGlows.Count == 0) return;
        if (_groundGlow is not null)
        {
            _ritualDecals.Clear();
            foreach (var g in _ritualGlows)
                _ritualDecals.Add((g.Texture, new Rectangle(g.Src.X0, g.Src.Y0, g.Src.Width, g.Src.Height), g.Dest, g.Color.ToXna(g.Alpha)));
            if (_groundGlow.DrawDecals(batch, _ritualDecals, toTarget, new Int2(_worldRT!.Width, _worldRT.Height))) return;
        }
        batch.Begin(SpriteSortMode.Deferred, BlendState.Additive, SamplerState.LinearClamp, depthFx is not null ? DepthRead : DepthStencilState.None, RasterizerState.CullNone, depthFx, toTarget);
        foreach (var g in _ritualGlows)
        {
            var tex = g.Texture;
            var color = g.Color.ToXna(g.Alpha);
            var h = g.Dest.Y1 - g.Dest.Y0;
            var sx = (g.Dest.X1 - g.Dest.X0) / g.Src.Width;
            for (var k = 0; k < RitualStrips; k++)
            {
                var r0 = g.Src.Y0 + g.Src.Height * k / RitualStrips;
                var r1 = g.Src.Y0 + g.Src.Height * (k + 1) / RitualStrips;
                if (r1 <= r0) continue;
                var y0 = g.Dest.Y0 + h * (r0 - g.Src.Y0) / g.Src.Height;
                var y1 = g.Dest.Y0 + h * (r1 - g.Src.Y0) / g.Src.Height;
                batch.Draw(tex, new XnaVector2(g.Dest.X0, y0), new Rectangle(g.Src.X0, r0, g.Src.Width, r1 - r0), color, 0f, XnaVector2.Zero,
                           new XnaVector2(sx, (y1 - y0) / (r1 - r0)), SpriteEffects.None, Math.Clamp(y1 / 4096f, 1e-5f, 1f));
            }
        }
        batch.End();
    }

    private const int RitualStrips = 16;
    private readonly List<GlowDraw> _ritualGlows = new(8);
    private readonly List<(Texture2D Texture, Rectangle Source, RectF Dest, Color Color)> _ritualDecals = new(8);

    /// <summary>
    /// 주술진 촛불 빛(7층 — 안개 위 가산): 켜짐 = 촛불마다 버프 색 빛무리 + 영역 고리.
    /// 켤 수 있음 = 붙은 촛불은 따뜻한 빛무리, 다음 촛불 심지는 진행만큼 달아오르고, 나머지는 숯불(버프를 알면 그 색).
    /// 입체 불이 없으면 불꽃도 빛무리로 그린다. 무늬 빛은 <see cref="CollectRitualGlow"/>.
    /// </summary>
    private void DrawRitualGlow(Primitives prim, Lamp lamp, float time, LampRulesDef rules, Texture2D sigil)
    {
        var w = _world!;
        var color = LampColor(w, lamp);
        var phase = lamp.Pos.X * 0.01f;
        Vector2 Tip(int i) => RitualSeat(lamp.Pos, rules, i) - new Vector2(0f, CandleHeights[i] + 1f);
        void Flame(int i, float scale, Rgb halo, float alpha)
        {
            var tip = Tip(i);
            if (_volumeFire is null)
            {
                Glow(prim, tip - new Vector2(0f, 3f * scale), 5f * scale, LampFlame, alpha);
                Glow(prim, tip - new Vector2(0f, 2f * scale), 2f * scale, new Rgb(255, 236, 190), alpha);
            }
            Glow(prim, tip - new Vector2(0f, 4f), 9f * scale, halo, 0.45f * alpha);
        }
        if (lamp.Lit)
        {
            var fade = MathF.Min(1f, lamp.Burn / LampFadeSeconds);
            for (var i = 0; i < RitualCandles.Count; i++) Flame(i, CandleFlame(lamp, rules, i), color, fade);
            LampZone(prim, lamp, rules, color, fade, time);
        }
        else if (lamp.Ready)
        {
            var ratio = lamp.KindleProgress(rules);
            var lit = RitualCandles.Lit(ratio);
            var ember = RitualCandles.Ember(ratio);
            var pulse = 0.5f + 0.5f * MathF.Sin(time * 2.5f + phase);
            for (var i = 0; i < RitualCandles.Count; i++)
            {
                if (i < lit) Flame(i, 0.85f, LampFlame, 0.9f);
                else if (i == lit) Glow(prim, Tip(i), 2f + 4f * ember + pulse, Lerp(color, LampFlame, ember), 0.6f + 0.4f * ember);   // 다음 심지가 달아오름
                else Glow(prim, Tip(i), 2f + pulse, color, 0.6f);                                                                    // 숯불
            }
        }
    }

    /// <summary>방 등불 받침을 그리고 입체 불꽃을 모은다. 막대와 숯불은 <see cref="DrawLamp"/>에서 표시한다.</summary>
    private void DrawLampStands(SpriteBatch batch, WorldFrame f, Primitives prim)
    {
        var w = f.World;
        if (w.Lamps.Count == 0) return;
        if (RitualSigil() is { } sigil)
        {
            DrawRitualFloor(batch, f, prim, sigil);
            return;
        }
        var hasStand = TryLampSprite(w, LampStandSprite, out var sd, out var sh);
        var rules = Core.Sim.Heroes.Lantern.LampRules(w);
        foreach (var lamp in w.Lamps)
        {
            var fogA = f.Fog ? FogMath.PosAlpha(w.Visibility, lamp.Pos, f.StageTick, f.HeroDraw) : 1f;
            var fade = lamp.Lit ? MathF.Min(1f, lamp.Burn / LampFadeSeconds) : 1f;
            if (!hasStand)
            {
                if (lamp.Lit) AddCandle(f, lamp.Pos, lamp.Pos - Vector2.UnitY * LampFlameHeight, lamp.Pos.Y,
                    1.5f, CandleLightRadius, CandleLightIntensity, fade);
                continue;
            }
            var lit = lamp.Lit ? LampCandleTips.Length : lamp.CanKindle(w) && rules is { KindleTime: > 0f }
                ? (int)(lamp.KindleProgress(rules) * LampCandleTips.Length) : 0;
            for (var i = 0; i < lit; i++)
                AddCandle(f, lamp.Pos, lamp.Pos + LampCandleTips[i], lamp.Pos.Y, lamp.Lit ? 1f : 0.7f,
                    CandleLightRadius, CandleLightIntensity, fade);
            if (fogA <= 0f) continue;
            if (!Art.Source(sd, sh, 0, 1, out var page, out var src, out var dest, ArtScale.RoundToTarget(lamp.Pos, _scale), 1f)) continue;
            DrawUnit(batch, sh.Pages[page], src, dest, Rgb.White, fogA);
            f.Shapes.Add(new ShapeDraw(sh.Pages[page], new Rectangle(src.X0, src.Y0, src.Width, src.Height), dest, lamp.Pos, fogA, false, true, FogShape: true));
        }
    }

    private void DrawLamp(Primitives prim, Lamp lamp, float time, LampRulesDef? rules)
    {
        var p = lamp.Pos;
        var w = _world!;
        var showFire = lamp.Lit || lamp.CanKindle(w);
        if (RitualSigil() is { } sigil && rules is not null)
        {
            if (showFire) DrawRitualGlow(prim, lamp, time, rules, sigil);
            return;
        }
        if (TryLampSprite(w, LampStandSprite, out _, out _))
        {
            if (showFire) DrawLampCandles(prim, lamp, time, rules);
            return;
        }
        var px = new RectI(0, 0, 1, 1);
        _alpha7.Add(new GlowDraw(prim.Pixel, px, new RectF(p.X - 4f, p.Y - LampFlameHeight + 6f, p.X + 4f, p.Y), LampPostEdge, 1f));
        _alpha7.Add(new GlowDraw(prim.Pixel, px, new RectF(p.X - 3f, p.Y - LampFlameHeight + 6f, p.X + 3f, p.Y), LampPost, 1f));
        _alpha7.Add(new GlowDraw(prim.Pixel, px, new RectF(p.X - 10f, p.Y - LampFlameHeight + 2f, p.X + 10f, p.Y - LampFlameHeight + 8f), LampPostEdge, 1f));
        _alpha7.Add(new GlowDraw(prim.Pixel, px, new RectF(p.X - 9f, p.Y - LampFlameHeight + 3f, p.X + 9f, p.Y - LampFlameHeight + 7f), LampPost, 1f));
        _alpha7.Add(new GlowDraw(prim.Pixel, px, new RectF(p.X - 9f, p.Y - 3f, p.X + 9f, p.Y + 2f), LampPostEdge, 1f));
        if (showFire) DrawLampFire(prim, lamp, time, rules, p - new Vector2(0f, LampFlameHeight));
    }

    /// <summary>쇠기둥 대체 등불의 진행 막대와 숯불, 버프 색을 표시한다.</summary>
    private void DrawLampFire(Primitives prim, Lamp lamp, float time, LampRulesDef? rules, Vector2 top)
    {
        var p = lamp.Pos;
        var color = _world is { } cw ? LampColor(cw, lamp) : LampFlame;
        // 막대(2026-11-21): 켜는 중 = 주황이 참(둘레에 머문 시간)
        if (rules is not null)
        {
            if (lamp.Ready && lamp.KindleTicks > 0) LampBar(prim, top, lamp.KindleProgress(rules), LampFlame);
        }
        if (lamp.Lit)
        {
            var fade = MathF.Min(1f, lamp.Burn / LampFadeSeconds);
            var flick = 0.85f + 0.15f * MathF.Sin(time * 11f + p.X * 0.03f) * MathF.Sin(time * 7.3f + p.Y * 0.05f);
            Glow(prim, top - new Vector2(0f, 8f), 22f * flick, color, 0.6f * fade);
            LampZone(prim, lamp, rules, color, fade, time);
        }
        else if (lamp.Ready)
        {
            // 켤 수 있음: 숯불 + 바닥에 숨 쉬는 주황 고리(어둠 속에서 "여기 켜라")
            var pulse = 0.5f + 0.5f * MathF.Sin(time * 2.5f + p.X * 0.01f);
            var kindle = rules is null ? 0f : lamp.KindleProgress(rules);   // 켜는 중이면 숯불이 커짐
            Glow(prim, top, 10f + 2f * pulse + 14f * kindle, color, 0.8f);
            Glow(prim, top, 3f, new Rgb(255, 220, 160), 0.9f);
            var src = new RectI(0, 0, prim.Light.Width, prim.Light.Height);
            _additive.Add(new GlowDraw(prim.Light, src, new RectF(p.X - 40f, p.Y - 14f, p.X + 40f, p.Y + 14f), color, 0.5f + 0.4f * pulse));
        }
    }


    /// <summary>
    /// 등불 불꽃 색 — 켜진 동안 버프 색(2026-11-21 "횃불이 랜덤한 버프 영역": 색으로 버프를 읽음). 꺼졌어도 버프를 아는 등불(미리 보기·한 번 켬 — <see cref="Lamp.Known"/>)은 숯불도 버프 색,
    /// 모르면 주황.
    /// </summary>
    private static Rgb LampColor(World w, Lamp lamp) =>
        (lamp.Lit || lamp.Known) && Core.Sim.Heroes.Lantern.BuffDef(w, lamp.Buff) is { } buff ? buff.Color : LampFlame;

    /// <summary>
    /// 켜진 등불 버프 영역 테두리(바닥 고리, 반경 = <c>lamps.radius</c> — 아이소 납작, 천천히 숨 쉼). 이 안에 서면 버프.
    /// 주인공이 켜서 버프를 들고 있는 등불(<c>World.HeldLamp</c> — 영역 밖에서도 버프가 따라옴)은 그리지 않는다(2026-11-25 사용자 "버프 먹으면 아래 원은 사라지게").
    /// </summary>
    private void LampZone(Primitives prim, Lamp lamp, LampRulesDef? rules, Rgb color, float fade, float time)
    {
        if (rules is null || _ringTex is not { } ring) return;
        if (_world is { } hw && ReferenceEquals(Core.Sim.Heroes.Lantern.HeldLamp(hw), lamp)) return;
        var r = rules.Radius;
        var pulse = 0.5f + 0.5f * MathF.Sin(time * 2f + lamp.Pos.X * 0.01f);
        var src = new RectI(0, 0, ring.Width, ring.Height);
        _additive.Add(new GlowDraw(ring, src, new RectF(lamp.Pos.X - r, lamp.Pos.Y - r * 0.5f, lamp.Pos.X + r, lamp.Pos.Y + r * 0.5f), color, (0.35f + 0.2f * pulse) * fade));
    }

    /// <summary>등불 위 진행 막대(가로 32px, 0..1).</summary>
    private void LampBar(Primitives prim, Vector2 top, float ratio, Rgb color)
    {
        ratio = Math.Clamp(ratio, 0f, 1f);
        var px = new RectI(0, 0, 1, 1);
        var y = top.Y - 20f;
        _alpha7.Add(new GlowDraw(prim.Pixel, px, new RectF(top.X - 17f, y - 1f, top.X + 17f, y + 5f), Rgb.Black, 0.75f));
        _alpha7.Add(new GlowDraw(prim.Pixel, px, new RectF(top.X - 16f, y, top.X - 16f + 32f * ratio, y + 4f), color, 1f));
    }

    // 잘라낸 원화 왼쪽 위부터 잰 눈 위치(1배). 정면은 두 눈의 중점, 사선은 가까운 눈.
    private static readonly Vector2[] GhoulEyes =
    [
        new(14.5f, 5.75f), new(17, 6), new(16.75f, 6.25f),
        new(5, 7.25f), new(8.25f, 7.25f), new(10.5f, 9.5f),
        new(1.25f, 4.25f), new(2.75f, 5.5f), new(1.5f, 5.5f),
        new(0, 5.25f), new(2.75f, 5.25f), new(6.75f, 5.25f),
        new(15.75f, 0), new(16.75f, 0), new(19.75f, 0),
    ];

    private void DrawGhoulEyes(Texture2D light, RectF dest, int dir, int frame, float scale, Rgb tint, float alpha)
    {
        var view = Math.Min(dir, 8 - dir);
        var offset = GhoulEyes[view * 3 + frame - 1] * scale;
        var eye = new Vector2(dir > 4 ? dest.X1 - offset.X : dest.X0 + offset.X, dest.Y0 + offset.Y);
        var src = new RectI(0, 0, light.Width, light.Height);
        void Glow(Vector2 p, float w, float h, Rgb color, float strength)
        {
            w *= scale;
            h *= scale;
            _additive.Add(new GlowDraw(light, src, new RectF(p.X - w, p.Y - h, p.X + w, p.Y + h), color, alpha * strength));
        }

        // 뒤에서는 얼굴 앞쪽으로 새는 빛만 보인다.
        if (view >= 3)
        {
            var spill = view == 4 ? new Vector2(0, -2) : new Vector2(dir > 4 ? 2 : -2, 0);
            Glow(eye + spill * scale, 8, 6, tint, 0.72f);
            return;
        }
        Glow(eye, 8, 6, tint, 0.68f);
        void Pupil(Vector2 p, float strength)
        {
            Glow(p, 2.1f, 1.5f, tint, strength);
            Glow(p, 1.1f, 0.8f, new Rgb(255, 105, 48), strength);
        }
        if (view == 0)
        {
            Pupil(eye - Vector2.UnitX * (1.65f * scale), 1f);
            Pupil(eye + Vector2.UnitX * (1.65f * scale), 1f);
        }
        else
        {
            Pupil(eye, 1f);
            if (view == 1) Pupil(eye + Vector2.UnitX * ((dir > 4 ? 2 : -2) * scale), 0.65f);
        }
    }

    // 3D 몸의 눈빛. 눈이 보이는 만큼 켜고, 얼굴이 저쪽을 보면 그 앞으로 새는 빛만 남긴다.
    private void DrawGhoulGaze(Texture2D light, Vector2 foot, in GhoulFleshArt.Eyes eyes, float scale, Rgb tint, float alpha)
    {
        var src = new RectI(0, 0, light.Width, light.Height);
        void Glow(Vector2 p, float w, float h, Rgb color, float strength)
        {
            (p, w, h) = (foot + p, w * scale, h * scale);
            _additive.Add(new GlowDraw(light, src, new RectF(p.X - w, p.Y - h, p.X + w, p.Y + h), color, alpha * strength));
        }

        var (seen, middle) = (MathF.Max(eyes.RightSeen, eyes.LeftSeen), (eyes.Right + eyes.Left) * .5f);
        if (seen < 1f) Glow(middle + eyes.Ahead * (3f * scale), 8, 6, tint, .72f * (1f - seen));
        if (seen <= 0f) return;
        Glow(middle, 8, 6, tint, .68f * seen);
        Pupil(eyes.Right, eyes.RightSeen);
        Pupil(eyes.Left, eyes.LeftSeen);

        void Pupil(Vector2 p, float strength)
        {
            if (strength <= 0f) return;
            Glow(p, 2.1f, 1.5f, tint, strength);
            Glow(p, 1.1f, .8f, new Rgb(255, 105, 48), strength);
        }
    }

    // 팔 높이가 달라져도 불씨는 갈비뼈로 모인다. 점화가 중단되면 잔상도 남기지 않는다.
    private void DrawIgnition(Enemy e, Vector2 foot, Texture2D spark, float alpha)
    {
        var t = e.Visual.Ignition;
        var chest = foot - Vector2.UnitY * (OssuaryPose.IgnitionHeight(t) * IgnitionPose.Shape(t).High * e.Def.Scale);
        var src = new RectI(0, 0, spark.Width, spark.Height);
        void Ember(Vector2 p, float r, Rgb color, float intensity) =>
            _additive.Add(new GlowDraw(spark, src, new RectF(p.X - r, p.Y - r, p.X + r, p.Y + r), color, alpha * intensity));

        // 가슴의 빛은 웅크리는 동안 작게 뭉쳤다가 몸을 펴며 갈비뼈 밖으로 번진다. 작게 두어야 두개골과 팔이 빛에 묻히지 않는다.
        float heat = IgnitionPose.Heat(t), gather = Math.Clamp(t / IgnitionPose.Low, 0f, 1f);
        Ember(chest, float.Lerp(24f, 11f, gather) + 24f * heat, new Rgb(255, 74, 10), 0.55f + 0.4f * gather);
        Ember(chest, 3f + 5f * gather + 9f * heat, new Rgb(255, 226, 150), 0.35f + 0.65f * gather);
        var phase = StableHash.ToUnit(e.Id.Key) * MathF.Tau;
        for (var i = 0; i < 16; i++)
        {
            var u = Math.Clamp((t - (i % 4) * 0.075f) / 0.78f, 0f, 1f);
            if (u <= 0f || u >= 1f) continue;
            var angle = phase + i * 2.4f + u * 3.4f;
            var r = (40f + i % 5 * 4f) * (1f - u * u);
            var p = Vector2.Lerp(foot, chest, u) + new Vector2(MathF.Cos(angle), MathF.Sin(angle) * 0.5f) * r;
            Ember(p, 2.2f + i % 3, new Rgb(255, 170, 48), MathF.Sin(u * MathF.PI));
        }
    }

    /// <summary>둥근 빛무리 하나(가산, 기본 빛 텍스처 — 반지름 <paramref name="r"/>).</summary>
    private void Glow(Primitives prim, Vector2 c, float r, Rgb color, float alpha) =>
        _additive.Add(new GlowDraw(prim.Light, new RectI(0, 0, prim.Light.Width, prim.Light.Height), new RectF(c.X - r, c.Y - r, c.X + r, c.Y + r), color, alpha));

    /// <summary>내리꽂는 번개 높이(px)와 길이(초).</summary>
    private const float StrikeHeight = 240f;
    /// <summary>썬더 스톰 번개 이펙트(먹구름에서 시작 — <see cref="Strike"/>).</summary>
    private const string ThunderStrikeFx = "fx_thunder_strike";

    /// <summary><paramref name="c"/> 둘레에 <paramref name="count"/> 개의 짧은 지그재그(모양 = <paramref name="seed"/> — 틱마다 바뀜).</summary>
    private void Crackle(Vector2 c, float reach, uint seed, int count, Rgb color, float alpha)
    {
        for (var i = 0u; i < (uint)count; i++)
        {
            var h = StableHash.Of(seed, i);
            var a1 = StableHash.ToUnit(h) * MathF.Tau;
            var a2 = a1 + MathF.PI * (0.6f + 0.8f * StableHash.ToUnit(StableHash.Of(h)));
            Zigzag(c + new Vector2(MathF.Cos(a1), MathF.Sin(a1)) * reach * 0.4f, c + new Vector2(MathF.Cos(a2), MathF.Sin(a2)) * reach, h, color, alpha);
        }
    }

    /// <summary>
    /// 포탈 둘레 빛점(2026-11-17 사용자 요청 "포탈도 광원화"): 저장 없이 시간으로 바로 — 빛점 <see cref="PortalMoteCount"/> 개가 바닥 둘레 넓은 고리에서
    /// 나선으로 돌며 포탈 가운데(발에서 <see cref="PortalCenterHeight"/> 위)로 빨려 들어가고, 들어갈수록 밝았다가 사라진다.
    /// </summary>
    private void PortalMotes(Primitives prim, Vector2 foot, float scale, Rgb color, float time, float fade)
    {
        if (fade <= 0f) return;
        var center = foot - new Vector2(0f, PortalCenterHeight * scale);
        var reach = 46f * scale;
        for (var i = 0; i < PortalMoteCount; i++)
        {
            var phase = (time * 0.55f + i / (float)PortalMoteCount) % 1f;
            var a = i * 2.39996f + time * 2.4f;   // 황금각 — 고르게 흩어짐
            var r = reach * (1f - phase);
            var from = Vector2.Lerp(foot, center, phase);
            var pos = from + new Vector2(MathF.Cos(a) * r, MathF.Sin(a) * r * 0.5f);
            Mote(prim, pos, 2.2f * scale + 0.6f, color, fade * MathF.Sin(MathF.PI * phase), core: true);
        }
    }

    private const int PortalMoteCount = 16;
    /// <summary>포탈 그림 가운데의 발 위 높이(px, 배율 1 — 원작 portal 그림 고리 가운데).</summary>
    private const float PortalCenterHeight = 48f;

    /// <summary>전기 줄기 선분(가산 — 빛 색 번짐 + 흰 심).</summary>
    private readonly record struct ArcLine(Vector2 A, Vector2 B, float Width, Rgb Color, float Alpha);
    private readonly List<ArcLine> _arcs = new(256);
    private readonly List<ArcLine> _boneShards = new(32);
    private static readonly Rgb ArcCore = new(210, 235, 255);

    /// <summary>
    /// <paramref name="a"/> → <paramref name="b"/> 지그재그 전기 줄기(마디 4, 옆 흔들림 = 길이 × 0.22, 모양 = <paramref name="seed"/>).
    /// 세 겹 — 빛 색 5px 엷은 번짐, 빛 색 2px 몸, 옅은 하늘색 1px 심(흰 심이 세면 폭죽처럼 보였다 — 2026-11-17 사용자 관찰). 블룸이 한 번 더 번지게 한다.
    /// </summary>
    /// <summary>
    /// 벼락(2026-11-23 사용자 관찰 "흰 선 같고 번개 느낌이 없다"): 5px 마다 꺾이는 누적 흔들림(끝은 제자리) + 잔가지 하나·둘,
    /// 모양은 입자 씨앗으로 고정하고 재질을 리본 메시에 입힌다. 재질이 없으면 남색 번짐·하늘색 몸통·흰 심 세 겹으로 그린다.
    /// </summary>
    private void Bolt(Vector2 a, Vector2 b, uint seed, float alpha, float footY = 0f, bool groundPlane = false)
    {
        var d = b - a;
        var len = d.Length();
        if (len < 1e-3f || alpha <= 0f) return;
        var filament = Art.Store.Load(LightningCastRibbon.MaterialFile);
        var n = new Vector2(-d.Y, d.X) / len;
        var segs = Math.Clamp((int)(len / 5f), 5, 16);
        Span<Vector2> pts = stackalloc Vector2[17];
        var off = 0f;
        for (var i = 0; i <= segs; i++)
        {
            if (i > 0 && i < segs)
            {
                off += (StableHash.ToUnit(StableHash.Of(seed, (uint)i)) * 2f - 1f) * len * 0.13f;
                off = Math.Clamp(off, -len * 0.2f, len * 0.2f) * (1f - MathF.Pow(i / (float)segs, 6f));   // 끝으로 갈수록 제자리로
            }
            pts[i] = i == segs ? b : a + d * (i / (float)segs) + n * off;
        }
        // 굵기(2026-11-23 사용자 관찰 "굵기가 똑같아 흰 선으로 보임"): 줄기마다 0.7~1.3배, 밑동 1.5 → 끝 0.5, 마디마다 0.6~1.4배
        var boltWidth = 0.7f + 0.6f * StableHash.ToUnit(StableHash.Of(seed, 99u));
        Span<float> widths = stackalloc float[16];
        for (var i = 1; i <= segs; i++)
        {
            var t = (i - 0.5f) / segs;
            var jitter = 0.6f + 0.8f * StableHash.ToUnit(StableHash.Of(seed, 600u + (uint)i));
            widths[i - 1] = boltWidth * (1.5f - t) * jitter;
            if (filament is null) BoltLine(pts[i - 1], pts[i], alpha, widths[i - 1]);
        }
        if (filament is not null) _castLightning.Add(pts[..(segs + 1)], widths[..segs], filament, alpha, seed, footY, groundPlane);
        // 잔가지: 몸통 가운데쯤에서 비스듬히 갈라짐(씨앗으로 하나 또는 둘)
        var branches = 1 + (int)(StableHash.ToUnit(StableHash.Of(seed, 101u)) * 1.8f);
        Span<Vector2> branch = stackalloc Vector2[4];
        Span<float> branchWidths = stackalloc float[3];
        for (var k = 0; k < branches; k++)
        {
            var at = 1 + (int)(StableHash.ToUnit(StableHash.Of(seed, 200u + (uint)k)) * (segs - 2));
            var side = StableHash.ToUnit(StableHash.Of(seed, 300u + (uint)k)) < 0.5f ? -1f : 1f;
            var dir = Vector2.Normalize(d) * 0.75f + n * side * 0.66f;
            var bl = len * (0.18f + 0.15f * StableHash.ToUnit(StableHash.Of(seed, 400u + (uint)k)));
            var prev = pts[at];
            branch[0] = prev;
            for (var j = 1; j <= 3; j++)
            {
                var next = pts[at] + dir * bl * (j / 3f) + n * ((StableHash.ToUnit(StableHash.Of(seed, 500u + (uint)(k * 8 + j))) * 2f - 1f) * bl * 0.25f);
                branch[j] = next;
                branchWidths[j - 1] = boltWidth * (0.55f - 0.12f * j);
                if (filament is null) BoltLine(prev, next, alpha * 0.8f, branchWidths[j - 1]);
                prev = next;
            }
            if (filament is not null) _castLightning.Add(branch, branchWidths, filament, alpha * 0.8f, StableHash.Of(seed, (uint)k), footY, groundPlane);
        }
    }

    private void BoltLine(Vector2 p, Vector2 q, float alpha, float width)
    {
        // 넓은 남색 번짐이 "전기" 색을 정하고 흰 심은 가운데만 가늘게(흰 심이 굵으면 흰 선으로 읽혔음)
        // 굵기(월드 px — QHD 면 화면 약 2.7배)는 번짐·몸통이 주로 따라가고 흰 심은 늘 가늘게(굵은 마디가 겹치면 네모 덩어리로 하얗게 탔음). 기존 번개 줄기 5·2·1 과 비슷한 폭
        _arcs.Add(new ArcLine(p, q, 2.5f + 2f * width, BoltGlow, alpha * 0.3f));
        _arcs.Add(new ArcLine(p, q, 0.6f + 0.9f * width, BoltBody, alpha * 0.85f));
        _arcs.Add(new ArcLine(p, q, 0.5f + 0.2f * width, BoltCore, alpha * 0.75f));
    }

    private static readonly Rgb BoltGlow = new(40, 70, 255), BoltBody = new(110, 160, 255), BoltCore = new(230, 240, 255);

    /// <summary>
    /// 마법 시전의 소용돌이(2026-11-23 — 원작 마법 시전의 파란·흰 기운이 몸을 감아 돎, 엔진이 그림): 몸 둘레 높이가 다른 곡선 띠 셋이
    /// 서로 다른 속도로 돈다. 반지름·밝기는 시전 세기(가운데에서 가장 셈)를 따른다. 띠 = 남색 번짐 → 하늘색 몸통 → 흰 심(벼락과 같은 세 겹, 더 넓고 옅게).
    /// </summary>
    private void CastSwirl(WorldFrame f)
    {
        if (Particles.CastAura(f.World) is not { Element: Element.Magic or Element.Poison or Element.Wind } aura || aura.Strength < 0.05f) return;
        var k = aura.Strength;
        var (glow, body) = aura.Element switch { Element.Poison => (PoisonGlow, PoisonBody), Element.Wind => (WindGlow, WindBody), _ => (SwirlGlow, SwirlBody) };   // 바람(2026-12-04) = 잿빛 초록 바람
        var time = (f.StageTick - 1 + _alphaInterp) * World.Dt;
        var foot = Vector2.Lerp(f.World.Hero.PrevPos, f.World.Hero.Pos, _alphaInterp);
        ReadOnlySpan<(float Height, float Radius, float Speed, float Phase)> bands = [(-12f, 1f, 5.5f, 0f), (-30f, 0.85f, -4.2f, 2.1f), (-48f, 0.65f, 6.8f, 4.2f)];
        const int Segs = 12;
        const float Sweep = 2.4f;
        foreach (var (height, radius, speed, phase) in bands)
        {
            var rx = (14f + 20f * k) * radius;
            var start = time * speed + phase;
            var prev = Vector2.Zero;
            for (var i = 0; i <= Segs; i++)
            {
                var t = i / (float)Segs;
                var a = start + t * Sweep * MathF.Sign(speed);
                var pt = foot + new Vector2(MathF.Cos(a) * rx, height + MathF.Sin(a) * rx * 0.45f);
                if (i > 0)
                {
                    var taper = MathF.Sin(t * MathF.PI) * k;   // 띠 양 끝은 가늘고 옅게
                    _arcs.Add(new ArcLine(prev, pt, 12f * taper + 2f, glow, 0.35f * taper));
                    _arcs.Add(new ArcLine(prev, pt, 4f * taper + 1f, body, 0.8f * taper));
                    _arcs.Add(new ArcLine(prev, pt, 1.2f, BoltCore, 0.6f * taper));
                }
                prev = pt;
            }
        }
    }

    private static readonly Rgb SwirlGlow = new(50, 60, 230), SwirlBody = new(150, 170, 255), PoisonGlow = new(40, 160, 40), PoisonBody = new(150, 240, 120),
                                WindGlow = new(70, 105, 90), WindBody = new(200, 220, 205);

    /// <summary>냉기 주문의 실제 시전 시간에 맞춰 서리와 얼음 결정을 띄운다. 발사 뒤에만 짧게 흩어진다.</summary>
    private void CastFrost(WorldFrame f, Texture2D page, RectI src, RectF dest)
    {
        var hero = f.World.Hero;
        if (hero.Dead || hero.SpellCastTotal <= 0f) return;
        var release = 0f;
        if (hero.SpellCast > 0f)
        {
            if (Particles.CastElement(hero) != Element.Cold) return;
        }
        else
        {
            if (hero.CastAnimSpell?.Element != Element.Cold || hero.CastReleaseTick < 0) return;
            release = (f.World.Tick - hero.CastReleaseTick + _alphaInterp) * World.Dt / IceCrystalArt.CastRelease;
            if (release is < 0f or >= 1f) return;
        }
        var elapsed = Math.Clamp(hero.SpellCastTotal - hero.SpellCast + _alphaInterp * World.Dt, 0f, hero.SpellCastTotal);
        var progress = elapsed / hero.SpellCastTotal;
        var strength = Math.Clamp(progress * 4f, 0f, 1f) * (1f - release);
        _glows.Add(new GlowDraw(page, src, dest, FrostTint, 0.16f * strength));
        f.ShortLights.Add(new PointLight(f.HeroDraw, 54f + 22f * progress, IceCrystalArt.HaloColor,
            (0.52f + 0.38f * progress) * strength, 10f + 22f * progress));
        _iceCrystals?.AddCast(f.HeroDraw, elapsed, progress, release, strength);
    }

    private static readonly Rgb FrostTint = new(170, 225, 255);

    private void Zigzag(Vector2 a, Vector2 b, uint seed, Rgb color, float alpha)
    {
        const int Segments = 4;
        var d = b - a;
        var len = d.Length();
        if (len < 1e-3f || alpha <= 0f) return;
        var n = new Vector2(-d.Y, d.X) / len;
        var prev = a;
        for (var i = 1; i <= Segments; i++)
        {
            var next = i == Segments ? b : a + d * (i / (float)Segments) + n * ((StableHash.ToUnit(StableHash.Of(seed, (uint)i)) * 2f - 1f) * len * 0.22f);
            _arcs.Add(new ArcLine(prev, next, 5f, color, alpha * 0.35f));
            _arcs.Add(new ArcLine(prev, next, 2f, color, alpha * 0.9f));
            _arcs.Add(new ArcLine(prev, next, 1f, ArcCore, alpha * 0.6f));
            prev = next;
        }
    }

    /// <summary>방금 넣은 짧은 빛이 따뜻한 색(불)이면 열 왜곡 원천으로도(<see cref="WorldFrame.HeatLights"/> — 불 마법만, 냉기·번개는 색으로 걸러짐).</summary>
    private static void AddHeat(WorldFrame f)
    {
        var l = f.ShortLights[^1];
        if (Distortion.Warmth(l.Color) >= Distortion.MinWarmth) f.HeatLights.Add(l);
    }

    /// <summary>
    /// 장판·이펙트 바닥 빛(2026-11-29 사용자 "메테오·파이어월이 잔상지는 것처럼 보임"): 그림들(<paramref name="draws"/>)이 <paramref name="foot"/> 에서 좌우로 뻗은 폭 × <see cref="FloorStampReach"/> 만큼
    /// 바닥에 눕힌 부드러운 타원. 예전(2026-11-17)엔 그림을 1.8배로 키워 그 모양대로 찍었는데, 서 있는 불길·폭발 그림이 빛 지도와 발광 가산에 위로 키 큰 흐린 사본으로 남았다
    /// (포탈 바닥 빛 <see cref="PortalLight"/> 과 같은 문제·같은 풀이).
    /// </summary>
    private void FloorStamp(WorldFrame f, List<GlowDraw> draws, Vector2 foot, Rgb color, float k)
    {
        if (draws.Count == 0 || _lightTex is not { } tex) return;
        float reach = 0f, alpha = 0f;
        foreach (var d in draws)
        {
            reach = MathF.Max(reach, MathF.Max(foot.X - d.Dest.X0, d.Dest.X1 - foot.X));
            alpha = MathF.Max(alpha, d.Alpha);
        }
        k *= FloorStampGain * Math.Clamp(alpha, 0f, 1f);
        if (k <= 0.01f || reach <= 0f) return;
        var hw = reach * FloorStampReach;
        var hh = hw * 0.5f;   // 등각 바닥
        f.LightStamps.Add(new LightStamp(tex, new Rectangle(0, 0, tex.Width, tex.Height), new RectF(foot.X - hw, foot.Y - hh, foot.X + hw, foot.Y + hh),
            new Color(color.R / 255f * k, color.G / 255f * k, color.B / 255f * k, 1f)));
    }

    /// <summary>바닥 빛 폭 배율(그림 반폭 기준)·세기.</summary>
    private const float FloorStampReach = 1.4f, FloorStampGain = 1.2f;

    private static void Stamp(WorldFrame f, in GlowDraw d, Rgb color, float k)
    {
        if (k <= 0f) return;
        k *= Math.Clamp(d.Alpha, 0f, 1f);
        // 빛 색을 반쯤 섞음(흰 빛이면 그림 색 그대로) — 그림 색만 쓰면 어두운 그림은 빛이 거의 안 나고, 빛 색만 쓰면 모양 안 무늬가 사라짐
        var c = new Color((0.5f + 0.5f * color.R / 255f) * k, (0.5f + 0.5f * color.G / 255f) * k, (0.5f + 0.5f * color.B / 255f) * k, 1f);
        f.LightStamps.Add(new LightStamp(d.Texture, new Rectangle(d.Src.X0, d.Src.Y0, d.Src.Width, d.Src.Height), Grow(d.Dest, StampGrow), c));
    }

    /// <summary>
    /// 떨어지는 그림(<c>ProjectileDef.Fall</c> — 2026-11-17 디아2 메테오): 수명 비율 t 만큼 내려와 끝에 투사체 자리. 프레임은 나이로 반복. 없거나 다 내려왔으면 null.
    /// </summary>
    private GlowDraw? FallSprite(Projectile p)
    {
        if (p.Def.Fall is not { } fall || p.Duration <= 0f || float.IsPositiveInfinity(p.Duration)) return null;
        var t = Math.Clamp((p.Age + _alphaInterp * World.Dt) / p.Duration, 0f, 1f);
        if (t >= 1f) return null;
        var sprite = fall.Sprite.Def;
        if (!Art.TryGetSprite(sprite, "", out var h)) return null;
        var pos = ArtScale.RoundToTarget(Vector2.Lerp(p.PrevPos, p.Pos, _alphaInterp) - new Vector2(0f, fall.Height * (1f - t)), _scale);
        var frame1 = 1 + (int)(p.Age / ProjectileFrameTime) % Math.Max(1, sprite.Frames);
        if (!Art.Source(sprite, h, 0, frame1, out var page, out var src, out var dest, pos, fall.Scale)) return null;
        return new GlowDraw(h.Pages[page], src, dest, Rgb.White, 1f);
    }

    /// <summary>투사체 그림 한 장(7층과 같은 계산 — 속도 방향 열, 나이 프레임, 배율). 그림이 없으면 null.</summary>
    private GlowDraw? ProjectileSprite(Projectile p)
    {
        // 쫓는 소환수(골렘)가 서 있으면(속도가 방향만) 공격 그림 — 2026-11-18
        var sprite = p.Motion == MotionKind.Chase && p.Def.AttackSprite is { } atk && p.Vel.LengthSquared() < 1f ? atk.Def : p.Def.Sprite?.Def;
        if (sprite is null || !Art.TryGetSprite(sprite, "", out var h)) return null;
        var age = p.Age - (1f - _alphaInterp) * World.Dt;
        var height = p.BoltDelay > 0f ? IceCrystalArt.BoltHeight(p, age)
            : p.Motion == MotionKind.IceLob ? IceCrystalArt.LobHeight(p, age) : StaffLaunch.Rise(p, 0f);
        var pos = ArtScale.RoundToTarget(StaffLaunch.Pos(p, _alphaInterp) - new Vector2(0f, height), _scale);
        if (p.Def.Id == HydraPose.BoltId) pos += HydraPose.BoltOffset(p.Vel, p.Age);
        var dir = sprite.Directions > 1 && p.Vel.LengthSquared() > 1e-6f ? FacingMath.ToColumn(p.Vel, sprite.Directions) : 0;
        var frameTime = p.Def.Id == HydraPose.BoltId ? HydraBoltFrameTime : ProjectileFrameTime;
        var frame1 = 1 + (int)(p.Age / frameTime) % Math.Max(1, sprite.Frames);
        var scale = p.Def.Scale * (p.Scale > 0f ? p.Scale : 1f);
        if (!Art.Source(sprite, h, dir, frame1, out var page, out var src, out var dest, pos, scale)) return null;
        var tint = Mul(p.Def.Tint, p.Tint == default ? Rgb.White : p.Tint);
        return new GlowDraw(h.Pages[page], src, dest, tint, 1f);
    }

    /// <summary>등급 몸 빛(정예·우두머리 — <c>ranks.*.light</c>) 또는 보스·중간 보스 몸 빛(<c>ranks.boss_light</c>). 없으면 null.</summary>
    private static CarriedLightDef? RankLight(World w, Enemy e) =>
        Core.Sim.Enemies.EnemyFactory.RankOf(w, e.Rank)?.Light ?? (e.Def.Rank is DefRank.Miniboss or DefRank.Boss ? w.Defs.Rules.Ranks?.BossLight : null);

    /// <summary>등급 몸 빛 후광 알파(× 빛 세기)·등급 덧칠이 없는 보스의 몸 덧칠 알파.</summary>
    private const float HaloAlpha = 0.55f, BodyGlowAlpha = 0.3f;

    private static CarriedLightDef? AffixLight(World w, Enemy e)
    {
        for (var i = 0; i < AffixSlots.MaxAffixes; i++)
            if (e.AffixIdx[i] >= 0 && w.Defs.Affixes[e.AffixIdx[i]].Light is { } light) return light;
        return null;
    }

    /// <summary>사이클론 아머 띠가 가장 진할 때의 막 크기(최대 체력 비율) — 이보다 깎이면 띠가 옅어진다(<see cref="WhirlwindArt.AddArmor"/>).</summary>
    private const float ArmorFullPct = 0.3f;

    /// <summary>주인공 바람 장판(볼텍스 — 장판 effect 없이 코드 소용돌이로 그림): 쏜 칸의 무기가 바람 원소 장판 패턴.</summary>
    /// <summary>이번 프레임 썬더 스톰 먹구름(켜져 있지 않으면 null) — 발(주인공 그리는 자리)·구름 반지름·세기·뭉친 정도·켜진 뒤 초(시전 중이면 0)·켜진 스테이지 틱·다음 벼락까지 초·씨앗.</summary>
    private readonly record struct ThunderState(Vector2 Foot, float Radius, float Fade, float Rise, float Age, int StartTick, float UntilStrike, uint Seed);
    private ThunderState? _thunder;
    /// <summary>먹구름 반지름 = 번개가 떨어지는 둘레(<c>base.range</c>)의 이 몫 — 구름이 화면을 다 덮지 않게.</summary>
    private const float ThunderCloudShare = 0.3f;   // 0.55 는 화면 위쪽을 다 덮어 안개처럼 보였다(2026-12-07 캡처)

    /// <summary>주인공 무기 칸 중 켜져 있는 폭풍(패턴 <c>storm</c> — 썬더 스톰). 시전하는 동안 구름이 뭉치고(첫 벼락이 켜지자마자 치므로), 끝나기 0.6초 전부터 걷힌다.</summary>
    private static ThunderState? ThunderStormNow(World w, Vector2 heroDraw, int tick)
    {
        var hero = w.Hero;
        if (hero.Dead) return null;
        for (var i = 0; i < WeaponSlots.SlotCount; i++)
        {
            ref readonly var slot = ref hero.Weapons[i];
            if (slot.Def is not { Pattern: "storm" } def) continue;
            var casting = hero.SpellCast > 0f && hero.SpellCastSlot == i && hero.SpellCastTotal > 0f;
            if (!slot.Pattern.Active && !casting) continue;
            var pattern = Core.Sim.Weapons.FirePatterns.Of(def);
            var stats = Core.Sim.Weapons.WeaponStats.Resolve(def, slot.Level, hero.Stats, pattern);
            var range = stats.Range > 0f ? stats.Range : 320f;   // StormPattern.DefaultRange
            var seed = 0x57A2u + (uint)i;
            if (!slot.Pattern.Active)
            {
                var k = 1f - hero.SpellCast / hero.SpellCastTotal;
                return new ThunderState(heroDraw, range * ThunderCloudShare, Math.Clamp(k / 0.35f, 0f, 1f), 0.85f * k, 0f, tick, hero.SpellCast, seed);
            }
            var age = MathF.Max(0f, stats.Duration - slot.Pattern.Timer);
            return new ThunderState(heroDraw, range * ThunderCloudShare, Math.Clamp(slot.Pattern.Timer / 0.6f, 0f, 1f), Math.Clamp(0.85f + age * 0.5f, 0f, 1f), age,
                tick - (int)MathF.Round(age * World.TicksPerSecond), slot.Pattern.BurstTimer, seed);
        }
        return null;
    }

    private static bool IsWindPool(World w, Hazard hz) =>
        hz.Faction == Faction.Hero && hz.Effect is null && hz.WeaponSlot is >= 0 and < WeaponSlots.SlotCount
        && w.Hero.Weapons[hz.WeaponSlot].Def is { Element: Element.Wind, Pattern: "ground_pool" };

    /// <summary>모은 바람 덩이(<see cref="_whirl"/>)를 부드러운 빛 그림으로 — 가산이면 가산 목록, 아니면 알파 목록. 비운다.</summary>
    private void FlushWhirl(Primitives prim)
    {
        var lightSrc = new RectI(0, 0, prim.Light.Width, prim.Light.Height);
        foreach (var puff in _whirl)
            (puff.Additive ? _additive : _alpha7).Add(new GlowDraw(prim.Light, lightSrc,
                new RectF(puff.Center.X - puff.HalfW, puff.Center.Y - puff.HalfH, puff.Center.X + puff.HalfW, puff.Center.Y + puff.HalfH), puff.Color, puff.Alpha));
        _whirl.Clear();
    }

    // 상아색 뼛조각의 갈라진 밑동과 청록색 잔광. 예고와 발사에 같은 형상을 쓴다.
    private void MourningShard(Vector2 center, Vector2 dir, float alpha)
    {
        var side = new Vector2(-dir.Y, dir.X);
        var root = center - 6f * dir;
        var tip = center + 9f * dir;
        var ridge = center - 2f * dir - 0.7f * side;
        var jade = new Rgb(80, 211, 174);
        if (_lightTex is { } light)
            _additive.Add(new GlowDraw(light, new RectI(0, 0, light.Width, light.Height),
                new RectF(center.X - 17f, center.Y - 17f, center.X + 17f, center.Y + 17f), jade, alpha * 0.46f));
        var shadow = new Rgb(42, 49, 40);
        var ivory = new Rgb(245, 226, 184);
        _boneShards.Add(new ArcLine(root, ridge, 4.6f, shadow, alpha));
        _boneShards.Add(new ArcLine(ridge, tip, 2.9f, shadow, alpha));
        _boneShards.Add(new ArcLine(root + side * 2f, ridge, 2f, new Rgb(159, 145, 109), alpha));
        _boneShards.Add(new ArcLine(root - side * 1.5f, ridge, 2.4f, ivory, alpha));
        _boneShards.Add(new ArcLine(ridge, tip, 1.45f, ivory, alpha));
        _boneShards.Add(new ArcLine(ridge - side, center + 4f * dir, 0.8f, Rgb.White, alpha));
    }

    private void DrawLayer7(SpriteBatch batch, WorldFrame f, Primitives prim, Matrix toTarget)
    {
        var lightSrc = new RectI(0, 0, prim.Light.Width, prim.Light.Height);
        var w = f.World;
        var lightningMaterial = Art.Store.Load(LightningCastRibbon.MaterialFile);
        // 투사체(속도 방향 열, 주인공 투사체는 가산 한 겹 더, 적 투사체는 붉은 테)
        // 바람 장판·막(2026-12-04 볼텍스·사이클론 아머): 바닥 소용돌이·몸 둘레 바람 — 입체 회오리(WindVolumeArt)가 있으면 그것, 없으면 코드 점 띠
        _whirl.Clear();
        foreach (var hz in w.Hazards.Items)
        {
            if (hz.Removed || !IsWindPool(w, hz)) continue;
            var at = Vector2.Lerp(hz.PrevPos, hz.Pos, _alphaInterp);
            var hzAge = (f.StageTick - hz.SpawnTick + _alphaInterp) * World.Dt;
            if (_windVolume is not null)
            {
                _windVolume.AddFunnel(WhirlwindArt.VortexRing(at, hz.Radius, hzAge, hz.TimeLeft, hz.Id.Key));   // 둘레를 도는 잔해만(2026-12-07 — 먹구름·벼락·비·물웅덩이는 썬더 스톰으로)
            }
            else WhirlwindArt.AddVortex(at, hz.Radius, hzAge, hz.TimeLeft, hz.Id.Key, _whirl);
        }
        // 썬더 스톰 먹구름·비·물웅덩이(2026-12-07 사용자 "볼텍스가 전기의 썬더 스톰으로 가는 게 맞다 — 벼락 칠 때마다 딜로"): 켜진 동안 주인공 위에 떠 따라다님.
        // 벼락은 구름이 저절로 치지 않고, 실제로 피해를 준 번개(fx_thunder_strike)를 Strike 가 이 구름 밑에서 내리꽂는다
        if (_thunder is { } storm)
        {
            _storm?.Set(storm.Foot, storm.Radius, storm.Fade, storm.Rise, storm.Seed, storm.UntilStrike, (f.StageTick + _alphaInterp) * World.Dt, Fx.Effects, ThunderStrikeFx);
            _windVolume?.AddFunnel(WhirlwindArt.StormRain(storm.Foot, storm.Radius, storm.Fade, storm.Rise * storm.Rise, storm.Seed));
            if (_puddles is not null && storm.Age > 0f) WhirlwindArt.StormPuddles(_puddles, storm.Foot, storm.Radius, storm.StartTick * World.Dt, storm.Age, (uint)storm.StartTick ^ 0x7357u);
        }
        if (!w.Hero.Dead && Core.Sim.Weapons.WardPattern.Active(w.Hero))
        {
            var armor = w.Hero.Shield / MathF.Max(1f, w.Hero.MaxHp * ArmorFullPct);
            if (_windVolume is not null) _windVolume.AddFunnel(WhirlwindArt.ArmorFunnel(f.HeroDraw, armor));
            else WhirlwindArt.AddArmor(f.HeroDraw, (f.StageTick + _alphaInterp) * World.Dt, armor, _whirl);
        }
        FlushWhirl(prim);
        var hurricaneRadius = 0f;
        var hurricaneAlpha = 0f;
        foreach (var p in w.Projectiles.Items)
        {
            if (_meteors is not null && MeteorArt.IsTarget(p)) continue;
            if (NovaArt.IsTarget(p)) continue;
            if (_volumeFire is not null && p.Def.Id == HydraPose.BoltId && p.Def.Light is not null) continue;
            if (_rotAcid is not null && RotAcidMotion.Draws(p.Def) && p.Def.Light is not null) continue;
            if (FrostNovaArt.IsRing(p)) continue;   // 서리와 가시는 _frostNova 가 고리를 따라가며 그린다
            if (lightningMaterial is not null && ProjectileTrace.Tracks(p)) continue;
            if (!p.Removed && p.Def.Id == EnemyMagic.ShardId)
            {
                if (_enemyMagic.HasShader) continue;
                var center = StaffLaunch.Pos(p, _alphaInterp) - Vector2.UnitY * EnemyMagic.ShardHeight(p.Age - (1f - _alphaInterp) * World.Dt);
                MourningShard(center, MathX.NormalizeOr(p.Vel, Vector2.UnitY), 1f);
                continue;
            }
            if (!p.Removed && FallSprite(p) is { } fall) (p.Def.Fall!.Blend == BlendKind.Additive ? _additive : _alpha7).Add(fall);
            if (!p.Removed && FireSpellArt.IsTarget(p.Def.Id))
            {
                _fireSpells.AddProjectile(p, _alphaInterp);
                continue;
            }
            if (_volumeFire?.AddFireball(p, _alphaInterp) == true) continue;   // 입체 불 불덩이(2026-12-02 — 3D 화염 메시 대신)
            if (_fireball?.AddProjectile(p, _alphaInterp) == true) continue;
            if (InfernoArt.IsTarget(p)) _volumeFire?.AddHaze(p, _alphaInterp);   // 인페르노 불길 둘레 열 아지랑이(2026-12-02)
            if (_inferno?.AddProjectile(p, _alphaInterp) == true) continue;
            if (!p.Removed && p.Motion == MotionKind.IceLob)
            {
                var baseAt = StaffLaunch.Pos(p, _alphaInterp);
                var lift = IceCrystalArt.LobHeight(p, p.Age - (1f - _alphaInterp) * World.Dt);
                var half = 16f + 0.14f * lift;
                _alpha7.Add(new GlowDraw(prim.Light, lightSrc, new RectF(baseAt.X - half, baseAt.Y - half * 0.45f,
                    baseAt.X + half, baseAt.Y + half * 0.45f), Rgb.Black, 0.82f - 0.007f * lift));
            }
            if (_iceCrystals?.Add(p, _alphaInterp) == true) continue;   // 얼음 탄은 3D 결정(3D 방만 — 아니면 원화)
            if (WhirlwindArt.IsTarget(p))
            {
                // 바람 주문 회오리(2026-12-04): 투사체 정의에 그림이 없다 — 입체 회오리(셰이더), 없으면 코드 바람 띠·흙먼지
                if (_windVolume is not null)
                {
                    if (WhirlwindArt.TryFunnel(p, _alphaInterp, out var funnel))
                    {
                        // 허리케인: 회오리는 그리지 않고 주인공 둘레 투명 원통 하나만(가장 먼 궤도·가장 진한 세기 — 루프 뒤에 더함, 2026-12-06 사용자 "토네이도들은 빼자")
                        if (WhirlwindArt.IsHurricane(p))
                        {
                            hurricaneRadius = MathF.Max(hurricaneRadius, Vector2.Distance(Vector2.Lerp(p.PrevPos, p.Pos, _alphaInterp), f.HeroDraw));
                            hurricaneAlpha = MathF.Max(hurricaneAlpha, funnel.Alpha);
                        }
                        else _windVolume.AddFunnel(funnel);
                    }
                    continue;
                }
                _whirl.Clear();
                WhirlwindArt.Add(p, _alphaInterp, _whirl);
                FlushWhirl(prim);
                continue;
            }
            if (p.Removed || ProjectileSprite(p) is not { } draw) continue;
            var dest = draw.Dest;
            (p.Def.Blend == BlendKind.Additive ? _additive : _alpha7).Add(draw);
            if (p.Faction == Faction.Enemy)
            {
                _additive.Add(draw with { Dest = Grow(dest, 1.15f), Color = EnemyRim, Alpha = 0.35f });
                _additive.Add(draw with { Color = EnemyHalo, Alpha = 0.8f });   // 탄 그림 자체를 따뜻한 색으로 한 겹 더 — 어두운 화살대가 바닥과 갈리게
                // 적 탄 둘레 빛 — 가는 화살이 바닥 무늬에 묻히지 않게(플레이 관찰). 크기는 판정 반경을 따르고, 자리는 그림 가운데(띄워 그린 높이 포함)
                var half = Math.Max(16f, p.Def.Radius * 3.5f);
                var c = dest.Center;
                _additive.Add(new GlowDraw(prim.Light, new RectI(0, 0, prim.Light.Width, prim.Light.Height),
                    new RectF(c.X - half, c.Y - half, c.X + half, c.Y + half), EnemyHalo, 0.6f));
            }
            else _additive.Add(draw with { Alpha = 0.5f });
        }
        if (_windVolume is not null && hurricaneRadius > 1f && !w.Hero.Dead)
            _windVolume.AddFunnel(WhirlwindArt.HurricaneShell(f.HeroDraw, hurricaneRadius, hurricaneAlpha, 0x4855u));   // 허리케인 둘레 투명 원통 + 도는 잔해(2026-12-06)
        _frostNova?.Track(w, _alphaInterp, (f.StageTick + _alphaInterp) * World.Dt);
        // 얼음 맞음 파편(2026-12-03 사용자 "얼음 맞음 효과") — 효과 나이는 보간된 스테이지 시간 기준
        if (_iceCrystals is not null)
        {
            var fxNow = (f.StageTick + _alphaInterp) * World.Dt;
            foreach (var fx in Fx.Effects) _iceCrystals.AddBurst(fx.Event, fxNow - fx.Event.Tick * World.Dt);
            _iceCrystals.AddStanding(w.Nav);
            foreach (var held in _heldBolts)
                if (held.Cold) _iceCrystals.AddHeld(new Vector2(held.Foot.X, held.Depth), held.Height + held.Depth - held.Foot.Y, held.Dir, held.Charge, held.Age, held.Seed);
            foreach (var wave in _frostNova?.Waves ?? []) _iceCrystals.AddNova(wave, w.Enemies.Items);
            foreach (var (at, r, strength) in _iceCrystals.Roots)
                _additive.Add(new GlowDraw(prim.Light, lightSrc, new RectF(at.X - r, at.Y - r * 0.5f, at.X + r, at.Y + r * 0.5f),
                    IceCrystalArt.RootColor, strength));
        }
        _frostBlade?.Build(f, _room is not null ? _iceCrystals : null, Fx.Impacts.Cuts);
        Fx.FrostShield.Track(w, f.HeroDraw, (f.StageTick - 1 + _alphaInterp) * World.Dt);
        Fx.SparkShield.Track(w, f.HeroDraw, (f.StageTick - 1 + _alphaInterp) * World.Dt);
        Fx.FrostShield.BuildFrost(_iceCrystals, w);
        // 얼음 탄 둘레의 옅은 냉기 번짐
        if (_iceCrystals is not null)
            foreach (var (c, r) in _iceCrystals.Halos)
                _additive.Add(new GlowDraw(prim.Light, lightSrc, new RectF(c.X - r, c.Y - r, c.X + r, c.Y + r), IceCrystalArt.HaloColor, IceCrystalArt.HaloAlpha));
        // 주문 입자(2026-11-17 — light.fx 종류대로, 가산). 그리는 시간 = 보간된 스테이지 시간(투사체 그림과 같은 순간)
        Fx.Particles.Trails(w, f.StageTick);
        _arcs.Clear();
        _castLightning.Clear();
        _arcsMesh?.Clear();
        _stormOrbs?.Clear();
        var now = (f.StageTick - 1 + _alphaInterp) * World.Dt;
        if (_stormOrbs is not null) Fx.Nova.Build(_stormOrbs, _arcsMesh, w, now, _alphaInterp);
        else NovaArt.BuildRing(_castLightning, lightningMaterial, f, _alphaInterp,
            lightningMaterial is null ? (a, b, alpha) => BoltLine(a, b, alpha, 1.3f) : null);
        if (lightningMaterial is not null)
        {
            Fx.LightningBolts.Build(_castLightning, lightningMaterial, now, _arcsMesh);
            Fx.ChargedBolts.Build(_castLightning, lightningMaterial, now, _arcsMesh);
            foreach (var fx in Fx.Effects)
                if (fx.Event.Def.Procedural == "lightning_arc_hit")
                    LightningBoltArt.BuildImpact(_castLightning, lightningMaterial, fx.Event, now - fx.Event.Tick * World.Dt);
        }
        _ballBursts.Clear();
        foreach (var fx in Fx.Effects)
            if (fx.Event.Def.Procedural == BallLightningArt.BurstEffect) _ballBursts.Add(fx.Event);
        Fx.BallLightning.Build(_stormOrbs, _arcsMesh, w, _ballBursts, now, _alphaInterp);
        Fx.LightningSentry.Build(_stormOrbs, _arcsMesh, w, now, _alphaInterp);
        Fx.SparkShield.BuildSpark(_stormOrbs, _arcsMesh);
        foreach (var glow in Fx.BallLightning.Glows.Concat(Fx.LightningSentry.Glows).Concat(Fx.FrostShield.Glows).Concat(Fx.SparkShield.Glows))
            _additive.Add(new GlowDraw(prim.Light, lightSrc, new RectF(glow.Center.X - glow.HalfWidth, glow.Center.Y - glow.HalfHeight,
                glow.Center.X + glow.HalfWidth, glow.Center.Y + glow.HalfHeight), glow.Color, glow.Alpha));
        Fx.Particles.ForEach(now, (pos, size, color, a, core) => Mote(prim, pos, size, color, a, core), (p, a) => { if (p.Size >= Particles.BoltSize) Bolt(p.P0, p.P0 + p.V, p.Seed, a); else Zigzag(p.P0, p.P0 + p.V, p.Seed, p.Color, a); });
        DrawLightningCast(f, prim, now);
        CastSwirl(f);
        // 번개 투사체 둘레 지지직(꼬리 대신 — 사용자 관찰 "흰 꼬리는 폭죽 같다"): 틱마다 모양이 바뀌는 짧은 줄기 둘
        foreach (var p in w.Projectiles.Items)
        {
            if (p.Removed || p.Def.Light is not { Fx: LightFx.Arcs } pl) continue;
            if (NovaArt.IsTarget(p)) continue;
            if (LightningSentryArt.IsTarget(p) || _stormOrbs is not null && BallLightningArt.IsTarget(p)) continue;
            if (lightningMaterial is not null && ProjectileTrace.Tracks(p)) continue;
            var c = StaffLaunch.Pos(p, _alphaInterp) - new Vector2(0f, pl.Height * 0.5f);
            var reach = MathF.Max(10f, p.Def.Radius * 2.2f) * (p.Scale > 0f ? p.Scale : 1f);
            Crackle(c, reach, StableHash.Of((uint)f.StageTick, (uint)p.Id.Slot, (uint)p.Id.Gen), 2, pl.Color, 0.8f);
        }
        // 번개 장판 기둥마다 지지직 하나
        foreach (var hz in w.Hazards.Items)
        {
            if (hz.Removed || hz.Effect?.Light is not { Fx: LightFx.Arcs } hl) continue;
            var c = Vector2.Lerp(hz.PrevPos, hz.Pos, _alphaInterp) - new Vector2(0f, hz.Radius * 0.8f);
            Crackle(c, hz.Radius * 1.4f, StableHash.Of((uint)f.StageTick, hz.Id.Key), 1, hl.Color, 0.7f);
        }
        // 포탈 둘레 빛점(출구·도착·적 붉은 포탈)
        foreach (var (fx, pos, _) in ExitPortals(f))
            if (fx.Effect.Def.Light is { Fx: LightFx.Portal } el) PortalMotes(prim, pos, fx.Scale ?? 1f, el.Color, now, 1f);
        if (ArrivalPortal(f) is { } arrival && arrival.Fx.Effect.Def.Light is { Fx: LightFx.Portal } al)
            PortalMotes(prim, arrival.Pos - new Vector2(0f, ArrivalBehind), arrival.Scale, al.Color, now, arrival.Scale);
        if (_debugPortal is { } dbgPortal && DebugPortalLight(f, dbgPortal) is { } dbgLight && DebugPortalPhase(f) is { } dbgPhase)
            PortalMotes(prim, dbgPortal.Pos, 1f, dbgLight.Color, now, dbgPhase.Open * (1f - dbgPhase.Close));
        foreach (var fx in Fx.Effects)
        {
            if (fx.Event.Def.Light is not { Fx: LightFx.Portal } rl) continue;
            var age = (f.StageTick - fx.Event.Tick) * World.Dt;
            var fade = Math.Clamp(MathF.Min(age / 0.3f, (fx.Life - age) / 0.3f), 0f, 1f);
            PortalMotes(prim, fx.Event.Pos, fx.Scale, rl.Color, now, fade);
        }
        // 방 등불(2026-11-21 — 불꽃·막대·영역 고리, 받침 그림이 없으면 코드 그림)
        foreach (var lamp in f.World.Lamps) DrawLamp(prim, lamp, now, Core.Sim.Heroes.Lantern.LampRules(f.World));
        // 코드로 그리는 내리꽂는 번개(감전 발동 — 2026-11-19)
        foreach (var fx in Fx.Effects)
            if (fx.Event.Def.Procedural == "strike")
                Strike(prim, fx.Event, now - fx.Event.Tick * World.Dt);
        // 돌개바람(2026-12-04 바람 연계): 휘말린 채 죽은 자리 짧은 회오리 — 코드 바람 띠(WhirlwindArt.AddBurst)
        _whirl.Clear();
        foreach (var fx in Fx.Effects)
        {
            if (fx.Event.Def.Procedural != "whirl") continue;
            var burstAge = (f.StageTick - fx.Event.Tick + _alphaInterp) * World.Dt;
            var burstRadius = fx.Event.Radius > 0f ? fx.Event.Radius : Core.Sim.Weapons.Procs.WhirlRadius;
            if (_windVolume is not null)
            {
                // 입체: 가운데 회오리가 솟고, 바닥 소용돌이가 끌어당긴 범위에서 가운데로 오므라듦
                if (WhirlwindArt.TryBurstFunnel(fx.Event.Pos, burstAge, (uint)fx.Event.Tick, out var burst))
                {
                    _windVolume.AddFunnel(burst);
                    _windVolume.AddFloor(fx.Event.Pos, burstRadius * (1f - 0.6f * burstAge / WhirlwindArt.BurstTime), 7f, StableHash.ToUnit((uint)fx.Event.Tick), burst.Alpha * 0.8f);
                }
            }
            else WhirlwindArt.AddBurst(fx.Event.Pos, burstRadius, burstAge, (uint)fx.Event.Tick, _whirl);
        }
        FlushWhirl(prim);
        // 표시 이펙트(늘 그림 — 안개 위)
        foreach (var fx in Fx.Effects)
        {
            var def = fx.Event.Def;
            if (def.Procedural == FireSpellArt.Impact)
            {
                _fireSpells.AddImpact(fx.Event, (f.StageTick - fx.Event.Tick + _alphaInterp) * World.Dt);
                continue;
            }
            if (_cinders is not null && CinderArt.Owns(def)) continue;
            if (_volumeFire?.AddExplosion(fx, (f.StageTick - fx.Event.Tick + _alphaInterp) * World.Dt) == true) continue;
            if (_fireball?.AddImpact(fx, (f.StageTick - fx.Event.Tick + _alphaInterp) * World.Dt) == true) continue;
            if (_meteors?.AddImpact(fx, (f.StageTick - fx.Event.Tick + _alphaInterp) * World.Dt, _volumeFire, f.World.Arena) == true) continue;
            if (_portal is not null && def.Light is { Fx: LightFx.Portal })
            {
                var pAge = (f.StageTick - fx.Event.Tick + _alphaInterp) * World.Dt;
                var close = 1f - Math.Clamp((fx.Life - pAge) / PortalArt.CloseTime, 0f, 1f);
                _portal.Add(fx.Event.Pos, PortalArt.Opening(pAge), close, fx.Scale, 1f, IsRedPortal(def));
                if (close > 0f && _portalCloseSounds.Add((fx.Event.Tick, fx.Event.Pos.X, fx.Event.Pos.Y)))
                {
                    if (_portalCloseSounds.Count > 64) { _portalCloseSounds.Clear(); _portalCloseSounds.Add((fx.Event.Tick, fx.Event.Pos.X, fx.Event.Pos.Y)); }
                    _app.Audio?.PlayAt(IsRedPortal(def) ? Core.Audio.UiKeys.PortalRedClose : Core.Audio.UiKeys.PortalClose, fx.Event.Pos);
                }
                continue;
            }
            if (def.Sprite is null || _iceCrystals?.Replaces(fx.Event) == true) continue;
            if (_rotAcid is not null && def.Id == RotAcidMotion.CrushId) continue;
            var age = (f.StageTick - fx.Event.Tick) * World.Dt;
            var tint = Mul(def.Tint, fx.Event.Tint == default ? Rgb.White : fx.Event.Tint);
            CollectEffect(def, age, fx.Event.Pos, fx.Scale, tint, fx.Event.Dir, 0, def.Blend == BlendKind.Additive ? _additive : _alpha7);
        }
        // 열린 출구 푸른 포탈(2026-11-15) — 방이 끝날 때까지 반복
        foreach (var (fx, pos, age) in ExitPortals(f))
        {
            var def = fx.Effect.Def;
            if (_portal is not null) _portal.Add(pos, PortalArt.Opening(age), 0f, fx.Scale ?? 1f, 1f, IsRedPortal(def));
            else CollectEffect(def, age, pos, fx.Scale ?? 1f, fx.Tint ?? def.Tint, Vector2.Zero, 0, def.Blend == BlendKind.Additive ? _additive : _alpha7);
        }

        // 젖은 발자국과 언 바닥, 그 위에 깔린 냉기 안개(2026-12-24)가 7층의 맨 밑이다 — 투사체·예고·숫자를 안개가 가리지 않게 한다
        if (_room is not null && Fx.Reactions.Steps.Count > 0 && _blood is not null && _light?.LightRT is { } stepLight &&
            _shaderLight?.GroundRT is { } stepGround && _shaderLight.NormalRT is { } stepNormals)
            _blood.DrawWater(batch, prim.Pixel, Fx.Reactions, f, (w.Tick + _alphaInterp) * World.Dt, toTarget, stepGround, stepNormals, stepLight, _puddles?.WaterField, steps: true);
        _frostNova?.Draw(batch, prim.Pixel, toTarget, new Int2(_worldRT!.Width, _worldRT.Height), _shaderLight?.GroundRT, _light?.LightRT, f.Camera, w.ViewSize);
        _iceCrystals?.DrawFrost(batch, prim.Pixel, _worldRT!, toTarget, _shaderLight?.GroundRT, f.Camera, w.ViewSize);
        if (_iceCrystals is not null && _light?.LightRT is { } fogLight)
            _coldFog?.Draw(_iceCrystals.Fog, _worldRT!, toTarget, _shaderLight?.GroundRT, fogLight, f.Camera, w.ViewSize, (f.StageTick + _alphaInterp) * World.Dt);

        batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, ArtSampler, null, null, null, toTarget);
        foreach (var d in _alpha7) BatchX.Blit(batch, d.Texture, d.Dest, new Rectangle(d.Src.X0, d.Src.Y0, d.Src.Width, d.Src.Height), d.Color.ToXna(d.Alpha));
        foreach (var l in _boneShards) BatchX.Line(batch, prim.Pixel, l.A, l.B, l.Width, l.Color.ToXna(l.Alpha));
        _tendril.DrawVenom(batch, prim);
        var earth = _room is not null && _arena is not null ? _meteors : null;
        _graveDirt.Draw(batch, prim, (f.StageTick + _alphaInterp) * World.Dt);
        foreach (var shot in _graveSkulls)
            BatchX.Centered(batch, prim.Light, shot.Foot, new Vector2(44, 21), Color.Black * .64f);
        foreach (var fx in Fx.Effects)
            if (fx.Event.Def.Procedural is GraveArt.Impact or GraveArt.SkullImpact && !(fx.Event.Def.Id == GraveArt.Dug && _grave is not null))
                GraveArt.Burst(batch, prim, earth, fx.Event, (f.StageTick - fx.Event.Tick + _alphaInterp) * World.Dt, _arken is null ? null : _arken.Veil);
        // 예고 테두리 한 번 더(2px 선) — 벽 위에서도 범위가 보이게(7.3). 불빛 셰이더가 있으면 경계의 잉걸과 불꽃이 대신한다(2026-11-15 "그림판으로 그린 느낌")
        if (_groundGlow is null)
        foreach (var t in f.GroundLights)
        {
            var color = t.Color.ToXna(TelegraphEdgeAlpha);
            if (!t.Line) BatchX.Centered(batch, prim.Ring, t.A, new Vector2(t.Size * 2f), color);
            else if (t.Mark is BossMarkKind.Shot or BossMarkKind.Wall)
                BatchX.Line(batch, prim.Pixel, t.A, t.B, 1.5f, color);
            else
            {
                var n = MathX.NormalizeOr(new Vector2(-(t.B - t.A).Y, (t.B - t.A).X), Vector2.Zero) * t.Size;
                if (t.Mark == BossMarkKind.Lance)
                    BatchX.Line(batch, prim.Pixel, t.A, t.B, t.Size * 2 * float.Lerp(.05f, 1f, t.Progress), color);
                BatchX.Line(batch, prim.Pixel, t.A + n, t.B + n, 2f, color);
                BatchX.Line(batch, prim.Pixel, t.A - n, t.B - n, 2f, color);
            }
        }
        // 판정 점(보스 묶음 A 이음새, 6.20 ⑤): hero_hit_radius 가 있는 적 탄이 주인공 120px 안에 있으면 발 자리에 흰 점(r3)과 엷은 테(r6) — "판정만 작게" 를 읽게
        if (HitDotVisible(w))
        {
            BatchX.Centered(batch, prim.Circle, f.HeroDraw, new Vector2(6f), Rgb.White.ToXna(0.9f));
            BatchX.Centered(batch, prim.Ring, f.HeroDraw, new Vector2(12f), Rgb.White.ToXna(0.45f));
        }
        batch.End();

        if (_overs.Count > 0)
        {
            batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, ArtSampler, null, null, null, toTarget);
            foreach (var d in _overs) BatchX.Blit(batch, d.Texture, d.Dest, new Rectangle(d.Src.X0, d.Src.Y0, d.Src.Width, d.Src.Height), d.Color.ToXna(d.Alpha));
            batch.End();
        }
        batch.Begin(SpriteSortMode.Deferred, BlendState.Additive, ArtSampler, null, null, null, toTarget);
        foreach (var d in _additive) BatchX.Blit(batch, d.Texture, d.Dest, new Rectangle(d.Src.X0, d.Src.Y0, d.Src.Width, d.Src.Height), d.Color.ToXna(d.Alpha));
        foreach (var d in _glows) BatchX.Blit(batch, d.Texture, d.Dest, new Rectangle(d.Src.X0, d.Src.Y0, d.Src.Width, d.Src.Height), d.Color.ToXna(d.Alpha));
        foreach (var l in _arcs) BatchX.Line(batch, prim.Pixel, l.A, l.B, l.Width, l.Color.ToXna(l.Alpha));
        batch.End();
        _tendril.DrawBodyGlow(batch.GraphicsDevice);
        _staff.DrawTrail(batch.GraphicsDevice);
        var targetSize = new Int2(_worldRT!.Width, _worldRT.Height);
        _bladeWaves?.DrawAir(batch.GraphicsDevice, toTarget, targetSize, _shaderLight?.GroundRT, f.Camera, w.ViewSize, (f.StageTick + _alphaInterp) * World.Dt);
        var ribbonDepth = _room is not null ? _shaderLight?.NoShadowEffect(toTarget, targetSize) : null;
        _castLightning.Draw(batch.GraphicsDevice, toTarget, targetSize, ribbonDepth);
        _stormOrbs?.Draw(batch.GraphicsDevice, toTarget, targetSize, _room is not null ? _arena?.Iso : null, _room is not null ? DepthRead : null, _shaderLight?.GroundRT, f.Camera, w.ViewSize);
        _arcsMesh?.Draw(batch.GraphicsDevice, toTarget, targetSize, _room is not null ? _arena?.Iso : null, _room is not null ? DepthRead : null);
        _graveSweep.Draw(batch.GraphicsDevice, toTarget, targetSize, ribbonDepth);
        _teleport.Draw(batch.GraphicsDevice, Fx.Effects, f, _alphaInterp, toTarget, targetSize, ribbonDepth);
        _fireSpells.Draw(batch, prim.Pixel, toTarget, targetSize, _shaderLight?.GroundRT, f.Camera, w.ViewSize);
        _inferno?.Draw(batch, toTarget, new Int2(_worldRT.Width, _worldRT.Height));
        _meteors?.DrawAir(batch, toTarget, new Int2(_worldRT.Width, _worldRT.Height), _room is not null ? _arena?.Iso : null, _room is not null ? DepthRead : null,
            (f.StageTick + _alphaInterp) * World.Dt, _shaderLight?.GroundRT, _light?.LightRT, f.Camera, w.ViewSize, f.HeroDraw, Art.RockSurface);
        _graveSweep.Slash.Draw(batch, toTarget, _worldRT, ribbonDepth is not null ? _arena?.Iso : null);   // 불길과 튀는 돌도 문지기 기사의 궤적에 꺾여 비친다
        _blizzard?.DrawShards(batch, toTarget, new Int2(_worldRT.Width, _worldRT.Height), _room is not null ? _arena?.Iso : null, _room is not null ? DepthRead : null,
            _worldRT, prim.Pixel, _shaderLight?.GroundRT, f.Camera, w.ViewSize, (f.StageTick + _alphaInterp) * World.Dt);   // 3D 결정 굴절·바닥 서리(2026-12-02)
        _iceCrystals?.Draw(batch, _worldRT, toTarget, _room is not null ? DepthRead : null, _shaderLight?.GroundRT, _coldFog?.Field, f.Camera, w.ViewSize);   // 얼음 탄·솟은 결정
        _frostBlade?.Draw(batch, _worldRT, toTarget, _room is not null ? DepthRead : null, _shaderLight?.GroundRT, f.Camera, w.ViewSize);   // 얼음 검과 냉기 궤적
        if (_iceCrystals is not null) _coldFog?.DrawVapors(_iceCrystals.Vapors, _worldRT!, toTarget, _shaderLight?.GroundRT, f.Camera, w.ViewSize, (f.StageTick + _alphaInterp) * World.Dt);   // 가시 몸의 김

        // 바닥에서 올라오는 예고 불빛(2026-11-15 "바닥에서 붉은 불빛이 나는 느낌으로") — 빛 곱하기 뒤 가산이라 밝은 바닥 위에서도 보이고, 블룸이 번지게 한다
        _groundGlow?.Draw(batch, prim.Pixel, f.GroundLights, toTarget, new Int2(_worldRT!.Width, _worldRT.Height), BlendState.Additive, filter: false,
                          TelegraphEmissive, f.StageTick / (float)World.TicksPerSecond, occlude: true);   // 발광은 바닥·윗면에만(유닛·벽 위에 덧칠하지 않음)
        _groundGlow?.DrawSparks(batch, prim.Light, f.GroundLights, toTarget, targetSize, (f.StageTick + _alphaInterp) * World.Dt);
    }

    private void DrawLightningCast(WorldFrame f, Primitives prim, float time)
    {
        if (!LightningCastArt.Sample(f, _heroSet, time, out var cast)) return;
        var foot = f.HeroDraw.Y;
        for (var i = 0; i < 4; i++)
        {
            if (!LightningCastArt.Strand(cast, f.HeroDraw, i, out var start, out var end, out var alpha, out var rising)) continue;
            Bolt(start, end, StableHash.Of(cast.Seed, 70u + (uint)i), alpha, foot, groundPlane: !rising);
            Mote(prim, end, 1.8f, new Rgb(150, 205, 255), alpha * 0.35f, core: true);
        }
    }

    /// <summary>예고 발광 세기(빛 지도 세기에 곱함).</summary>
    private const float TelegraphEmissive = 0.1f;

    /// <summary>판정 점을 그릴까: <c>hero_hit_radius</c> 가 있는 적 탄이 주인공에서 120px 안(6.20 ⑤). 시뮬레이션과 무관.</summary>
    private static bool HitDotVisible(World w)
    {
        if (w.Hero.Dead) return false;
        foreach (var p in w.Projectiles.Items)
            if (!p.Removed && p.Faction == Faction.Enemy && p.Def.HeroHitRadius is not null && Vector2.DistanceSquared(p.Pos, w.Hero.Pos) <= 120f * 120f) return true;
        return false;
    }

    private void DrawEffectSprite(SpriteBatch batch, WorldFrame f, EffectDef def, float age, Vector2 pos, float scale, Rgb tint, Vector2 dir, int start)
    {
        _scratch.Clear();
        CollectEffect(def, age, pos, scale, tint, dir, start, _scratch);
        foreach (var d in _scratch) BatchX.Blit(batch, d.Texture, d.Dest, new Rectangle(d.Src.X0, d.Src.Y0, d.Src.Width, d.Src.Height), d.Color.ToXna(d.Alpha));
    }

    private readonly List<GlowDraw> _scratch = new(16);

    private void CollectEffect(EffectDef def, float age, Vector2 pos, float scale, Rgb tint, Vector2 dir, int start, List<GlowDraw> into)
    {
        var sample = EffectPlayback.Sample(def, age, start);
        if (sample.Done) return;
        var sprite = sample.Intro ? def.Intro!.Sprite.Def : def.Sprite?.Def;
        if (sprite is null || !Art.TryGetSprite(sprite, "", out var h)) return;
        var col = sprite.Directions > 1 && dir.LengthSquared() > 1e-6f ? FacingMath.ToColumn(dir, sprite.Directions) : 0;
        if (!Art.Source(sprite, h, col, sample.Frame1, out var page, out var src, out var dest, ArtScale.RoundToTarget(pos, _scale), scale)) return;
        into.Add(new GlowDraw(h.Pages[page], src, dest, tint, Math.Clamp(def.Alpha, 0f, 1f)));
    }

    // ── 8층 ───────────────────────────────────────────────────

    /// <summary>번개 섬광 빛: 반경(월드 px — 화면 넘게)·색·세기 배율·높이(위에서 비춰 기둥 그림자가 짧고 진하게).</summary>
    private const float LightningFlashRadius = 1300f, LightningFlashIntensity = 0.55f, LightningFlashHeight = 140f;
    private static readonly Rgb LightningFlashColor = new(200, 215, 255);

    /// <summary>색수차: 주인공이 한 번에 최대 체력의 이만큼 넘게 잃으면 번짐(비율 × 2.5 배 세기, 최소 0.35)·사그라드는 시간(초)·모서리 최대 어긋남(uv).</summary>
    private const float HeroHitFraction = 0.06f, AberrationTime = 0.35f, AberrationMax = 0.012f;
    /// <summary>흔들림 px 당 색수차(메테오 같은 큰 폭발 — 흔들림 8px 이면 절반 세기).</summary>
    private const float AberrationPerShakePx = AberrationMax * 0.5f / 8f;
    /// <summary>붉은 비네트: 체력 비율이 이 아래면 켜짐, 박동 주기(초 — 체력이 낮을수록 빠름).</summary>
    private const float LowHpFraction = 0.3f, HeartSlow = 1.1f, HeartFast = 0.6f;

    private World? _screenWorld;
    private float _heroHpSeen;
    private float _impactTime = -99f, _impactPx;
    private float _hitPulseTime = -99f, _hitPulseK;
    private float _aberration, _vignette;

    /// <summary>
    /// 화면 효과 값(2026-11-30 사용자 "타격 화면 효과 — 체력 낮을 때 가장자리 붉은 테두리는 빼자"): 그리기는 마지막 출력 셰이더(<c>Brightness.fx</c> ⓪·⑤)가 한다.
    /// <list type="bullet">
    /// <item>색수차: 주인공이 큰 타격을 받은 순간(<see cref="HeroHitFraction"/>)과 큰 흔들림(폭발) — 설정 "화면 흔들림" 을 끄면 같이 꺼짐.</item>
    /// <item>붉은 비네트: 체력 <see cref="LowHpFraction"/> 아래에서 가장자리가 붉게 물들며 심장 박동(쿵·쿵)으로 뜀. 예전 4겹 붉은 띠는 뺐다.</item>
    /// </list>
    /// </summary>
    private void UpdateScreenEffects(World w, int tick)
    {
        var hero = w.Hero;
        var now = (tick + _alphaInterp) * World.Dt;
        if (!ReferenceEquals(w, _screenWorld) || hero.Hp > _heroHpSeen)   // 새 판·방이거나 회복 — 기준만 새로
        {
            _screenWorld = w;
            _heroHpSeen = hero.Hp;
            if (now < _hitPulseTime) _hitPulseTime = -99f;
        }
        if (hero.MaxHp > 0f && _heroHpSeen - hero.Hp >= HeroHitFraction * hero.MaxHp)
        {
            _hitPulseTime = now;
            _hitPulseK = Math.Clamp((_heroHpSeen - hero.Hp) / hero.MaxHp * 2.5f, 0.35f, 1f);
        }
        _heroHpSeen = hero.Hp;
        var hitAge = now - _hitPulseTime;
        var hit = hitAge is >= 0f and < AberrationTime ? _hitPulseK * (1f - hitAge / AberrationTime) * (1f - hitAge / AberrationTime) : 0f;
        // 폭발 이펙트(흔들림 붙은 것)도 큰 흔들림과 같이 — 터진 뒤 0.25초 사그라듦
        if (_frameImpact > 0f) (_impactTime, _impactPx) = (now, _frameImpact);
        var impactAge = now - _impactTime;
        var impact = impactAge is >= 0f and < 0.25f ? _impactPx * (1f - impactAge / 0.25f) : 0f;
        _aberration = _app.Save.Settings.ScreenShake
            ? MathF.Min(AberrationMax, MathF.Max(hit * AberrationMax, MathF.Max(Fx.ShakePx(tick), impact) * AberrationPerShakePx)) : 0f;

        _vignette = 0f;
        if (hero.Dead || hero.MaxHp <= 0f || hero.Hp / hero.MaxHp >= LowHpFraction) return;
        var low = (LowHpFraction - hero.Hp / hero.MaxHp) / LowHpFraction;
        var period = HeartSlow + (HeartFast - HeartSlow) * low;
        var phase = now % period / period;
        static float Beat(float x, float at) => MathF.Exp(-(x - at) * (x - at) / (0.045f * 0.045f));
        var pulse = MathF.Max(Beat(phase, 0.06f), 0.65f * Beat(phase, 0.24f));
        _vignette = (0.35f + 0.5f * low) * (0.6f + 0.4f * pulse);
    }

    // ── PresentRT 로 ──────────────────────────────────────────

    private void Present(GameRenderContext g, int s, GradeDef tone)
    {
        var device = g.Device;
        var present = new Int2(g.PresentSize.X, g.PresentSize.Y);
        var k = PresentMath.IntegerScale(present, s);
        var box = g.Letterbox;
        Texture2D src = _worldRT!;
        if (k > 1)
        {
            var size = ArtScale.WorldTarget(s);
            if (_upRT is null || _upRT.Width != size.X * k)
            {
                _upRT?.Dispose();
                _upRT = new RenderTarget2D(device, size.X * k, size.Y * k, false, SurfaceFormat.HalfVector4, DepthFormat.None, 0, RenderTargetUsage.DiscardContents);
            }
            device.SetRenderTarget(_upRT);
            g.Batch.Begin(SpriteSortMode.Deferred, BlendState.Opaque, SamplerState.PointClamp);
            g.Batch.Draw(_worldRT, new Rectangle(0, 0, _upRT.Width, _upRT.Height), Color.White);
            g.Batch.End();
            src = _upRT;
        }
        g.RestorePresent();
        // 마지막 출력 셰이더(Brightness.fx — 월드만, UI 는 이 뒤에 그려 그대로): 밝기 감마(설정 0 = BrightnessBase 단계) + 색 보정 + 디더링 + 필름 그레인(설정)
        var brightness = _app.Save.Settings.Brightness + BrightnessBase;
        Effect? grade = null;
        if (_brightness is { } fx)
        {
            var vp = device.Viewport;
            var p = fx.Parameters;
            p["MatrixTransform"]?.SetValue(Matrix.CreateOrthographicOffCenter(0, vp.Width, vp.Height, 0, 0, -1));
            p["Gamma"]?.SetValue(MathF.Pow(BrightnessGammaStep, brightness));
            p["ShadowTint"]?.SetValue(new XnaVector3(tone.Shadow.X, tone.Shadow.Y, tone.Shadow.Z));
            p["HighTint"]?.SetValue(new XnaVector3(tone.High.X, tone.High.Y, tone.High.Z));
            p["Saturation"]?.SetValue(tone.Saturation);
            p["Contrast"]?.SetValue(tone.Contrast);
            p["PixelSize"]?.SetValue(new XnaVector2(box.Width, box.Height));
            p["Source"]?.SetValue(s == 3 ? new XnaVector2(src.Width, src.Height) : XnaVector2.Zero);
            p["Seed"]?.SetValue((float)(_gradeFrame = (_gradeFrame + 1) % 997));
            p["Grain"]?.SetValue(_app.Save.Settings.FilmGrain ? FilmGrainStrength : 0f);
            p["Aberration"]?.SetValue(_aberration);
            p["Vignette"]?.SetValue(_vignette);
            grade = fx;
        }
        g.Batch.Begin(SpriteSortMode.Immediate, BlendState.Opaque, SamplerState.LinearClamp, null, null, grade);
        g.Batch.Draw(src, box, Color.White);
        g.Batch.End();
    }

    /// <summary>밝기 한 단계의 감마 배율(출력 = 색^감마 — +1 이면 0.88 로 어두운 쪽이 밝아짐, −1 이면 1/0.88).</summary>
    public const float BrightnessGammaStep = 0.88f;
    /// <summary>
    /// 설정 밝기 0 의 실제 단계(2026-11-29 사용자 "기본 밝기 −1 이 분위기도 좋다" → "−1 이 0 수치가 되게"): 옛 −1 을 기본으로 — 감마 1/0.88 로 어두운 쪽이 한 단계 가라앉는다.
    /// 설정 −3..+3 은 옛 −4..+2. 셰이더를 못 읽으면 예전 밝기(감마 없음).
    /// </summary>
    public const int BrightnessBase = -1;

    /// <summary>필름 그레인 세기(밝기 0..1 기준 잡음 폭 — 중간 밝기에서 이것 × 약 1).</summary>
    private const float FilmGrainStrength = 0.035f;
    /// <summary>그레인·디더링 잡음 씨앗(프레임마다 — 멈춤 화면에서도 잡음이 흐른다).</summary>
    private int _gradeFrame;

    // ── 9층 월드 UI ───────────────────────────────────────────

    /// <summary>등불이 켜진 순간 주인공 머리 위에 떠오르는 버프 이름(버프 색 — 2026-11-21 "횃불이 랜덤한 버프 영역"). 등불 켜짐 바뀜을 그리기에서 잡는다.</summary>
    private readonly Dictionary<Lamp, bool> _lampWasLit = new(ReferenceEqualityComparer.Instance);
    private readonly List<(Vector2 Pos, int Tick, int Buff, float Heal)> _lampPops = [];
    private const float LampPopSeconds = 1.55f, LampPopRise = 16f;

    /// <summary>
    /// 이번 프레임 촛불 주술진 소리(2026-12-06 사용자 "촛불 켜질 때·활성화될 때 효과음" — 씬이 틀어 줌): 켜는 중 촛불 수가 늘면 그 촛대 자리에 <see cref="Core.Audio.UiKeys.LampCandle"/>,
    /// 다 켜지면 진 가운데에 <see cref="Core.Audio.UiKeys.LampLit"/>(저주 불이면 <see cref="Core.Audio.UiKeys.LampCursed"/>). 다 켜지는 순간의 마지막 촛불은 켜짐 소리만.
    /// </summary>
    public IReadOnlyList<(string Key, Vector2 Pos)> LampSounds => _lampSounds;
    private readonly List<(string Key, Vector2 Pos)> _lampSounds = [];
    private readonly Dictionary<Lamp, int> _lampCandles = new(ReferenceEqualityComparer.Instance);

    private void LampPops(World w, WorldFrame f)
    {
        _lampSounds.Clear();
        if (w.Lamps.Count == 0 && _lampPops.Count == 0) return;
        var rules = Core.Sim.Heroes.Lantern.LampRules(w);
        foreach (var lamp in w.Lamps)
        {
            var was = _lampWasLit.TryGetValue(lamp, out var v) && v;
            if (lamp.Lit && !was)
            {
                _lampPops.Add((f.HeroDraw, f.StageTick, lamp.Buff, lamp.LastHeal));
                var curse = Core.Sim.Heroes.Lantern.BuffDef(w, lamp.Buff) is { Curse: true };
                _lampSounds.Add((curse ? Core.Audio.UiKeys.LampCursed : Core.Audio.UiKeys.LampLit, lamp.Pos));
            }
            _lampWasLit[lamp] = lamp.Lit;
            // 잠시 꺼 둔 초가 돌아올 때 점화음을 다시 내지 않도록 실제 달성 단계로 비교한다.
            var candles = lamp.Ready && rules is not null ? RitualCandles.Lit(lamp.KindleProgress(rules)) : 0;
            if (_lampCandles.TryGetValue(lamp, out var before) && candles > before && candles < RitualCandles.Count && rules is not null)
                _lampSounds.Add((Core.Audio.UiKeys.LampCandle, RitualSeat(lamp.Pos, rules, candles - 1)));
            _lampCandles[lamp] = candles;
        }
        for (var i = _lampPops.Count - 1; i >= 0; i--)
        {
            var (pos, tick, buffIndex, heal) = _lampPops[i];
            if (Core.Sim.Heroes.Lantern.BuffDef(w, buffIndex) is not { } buff) { _lampPops.RemoveAt(i); continue; }
            var text = LampBuffLabel(buff);
            var age = (f.StageTick - tick + _alphaInterp) * World.Dt;
            if (age > LampPopSeconds || age < 0f) { _lampPops.RemoveAt(i); continue; }
            var k = age / LampPopSeconds;
            var a = Math.Clamp(Math.Min(age / .16f, (1f - k) / .3f), 0f, 1f);
            const float size = 15f;
            var m = _ui.MeasureText(text, size);
            var at = pos - f.Camera - new Vector2(m.X * .5f, (heal > 0f ? 116f : 98f) + LampPopRise * k);
            if (_app.Render is GameRenderContext render)
            {
                var light = render.Primitives.Light;
                _ui.Texture(light, new RectI(0, 0, light.Width, light.Height),
                    new RectF(at.X - 51, at.Y - 15, at.X + m.X + 51, at.Y + 34), Rgb.Black, a);
            }
            Hud.DrawWings(_ui, _app, at.X, at.X + m.X, at.Y + 9, a);
            _ui.Text(text, at + Vector2.One, size, Rgb.Black, a);
            _ui.Text(text, at, size, Lerp(buff.Color, buff.Curse ? new Rgb(255, 176, 153) : Theme.Focus, .72f), a);
            if (heal > 0f) LampLine($"체력 +{heal:0.##}", at + new Vector2(m.X * .5f, 20f), 13f, new Rgb(164, 237, 159), a);
        }
        // 진 안에서는 주인공 위에 두 효과를 함께 보여 준다. 벗어나면 등불 위에 이름만 남긴다.
        if (w.Hero.Dead || w.HasLitLamp) return;
        foreach (var lamp in w.Lamps)
        {
            var kindling = lamp == w.KindlingLamp;
            var center = f.HeroDraw - f.Camera;
            if (kindling && lamp.KindleDamage > 0 && rules is not null)
            {
                var gain = Core.Sim.Heroes.Lantern.PendingHeal(w, lamp, rules);
                if (gain > 0f) LampLine($"점화 시 체력 +{gain:0.##}", center - new Vector2(0, 95), 12f, new Rgb(164, 237, 159), .95f);
            }
            if (!lamp.Known || Core.Sim.Heroes.Lantern.BuffDef(w, lamp.Buff) is not { } buff) continue;
            var text = LampBuffLabel(buff);
            var ink = buff.Curse ? new Rgb(244, 151, 130) : Lerp(buff.Color, Theme.Focus, .58f);
            if (kindling)
            {
                LampLine(text, center - new Vector2(0, 133), 14f, ink, 1f);
                LampLine(Core.Sim.Progression.SkillInfo.LampBuffEffect(w, buff), center - new Vector2(0, 113), 12f, Theme.Text, 1f);
            }
            else
                LampLine(text, lamp.Pos - f.Camera - new Vector2(0, RitualSigil() is not null ? RitualLabelLift : LampLabelLift), 14f, ink, lamp.Ready ? .9f : .5f);
        }

        void LampLine(string text, Vector2 center, float size, Rgb ink, float alpha)
        {
            var at = center - new Vector2(_ui.MeasureText(text, size).X * .5f, 0);
            foreach (var o in CritOutline) _ui.Text(text, at + o, size, Rgb.Black, alpha * .85f);
            _ui.Text(text, at, size, ink, alpha);
        }
    }

    private const float LampLabelLift = 100f;

    private static string LampBuffLabel(LampBuffDef buff) => buff.Curse ? buff.Name + " (저주)" : buff.Name;

    private void DrawWorldUi(RenderContext rc, WorldFrame f, ArtServices art)
    {
        var w = f.World;
        _ui.Begin(rc);
        // 피해 숫자(설정에서 끄면 그리지 않음)
        if (_app.Save.Settings.ShowDamageNumbers)
            foreach (ref readonly var n in Fx.Numbers.Items)
            {
                if (!n.Active) continue;
                var age = f.StageTick - n.StartTick + _alphaInterp;
                var a = DamageNumberPool.Alpha(age);
                if (!n.ToHero && f.Fog)
                    a *= w.Enemies.TryGet(n.Target, out var e) ? FogMath.EnemyAlpha(w, e, f.StageTick, f.HeroDraw, e.Pos)
                                                                : FogMath.PosAlpha(w.Visibility, n.Pos, f.StageTick, f.HeroDraw);
                if (Fx.Fallen is { } fell && !n.ToHero && n.Target != fell.Id && _shade.Fallen.Holds(n.Pos) && f.StageTick - fell.Tick < Clearing.FallKeep * World.TicksPerSecond)
                    a *= Clearing.NumberAlpha(f.StageTick - fell.Tick + _alphaInterp);
                if (a <= 0f) continue;
                var text = n.Value.ToString(CultureInfo.InvariantCulture);
                // 치명(2026-11-15 사용자 결정 "크리티컬 데미지는 글씨를 좀 더 굵고 크게"): 18 → 24, 처음 9틱(0.15초) 1.4배에서 줄어드는 튐,
                // 굵게 = 검은 외곽 여덟 방향 + 1px 옆에 한 번 더(글꼴에 굵은 꼴이 없어 겹쳐 그림)
                var weak = n.WeakPoint != WeakPoint.None;
                var crit = (n.Crit || weak) && !n.ToHero;
                if (weak) text += n.Crit ? "!!" : "!";
                var size = crit ? CritNumberSize * (1f + CritPop * MathF.Max(0f, 1f - age / CritPopTicks)) : 14f;
                var color = n.ToHero ? new Rgb(255, 70, 60) : n.Crit ? new Rgb(255, 210, 60) : Rgb.White;
                if (weak) color = new Rgb(255, 131, 92);
                var p = DamageNumberPool.DrawPos(n, age) - f.Camera;
                if (weak) p += new Vector2(18, -73);
                var m = _ui.MeasureText(text, size);
                var at = new Vector2(p.X - m.X * 0.5f, p.Y - 40f - (crit ? 6f : 0f));
                if (crit)
                {
                    foreach (var o in CritOutline) _ui.Text(text, at + o, size, Rgb.Black, a * 0.85f);
                    _ui.Text(text, at + new Vector2(1f, 0f), size, color, a);
                }
                _ui.Text(text, at, size, color, a);
            }
        LampPops(w, f);
        // 주인공 발밑 체력·마나 막대는 2026-11-29 뺐다(사용자 "캐릭터 하단에 체력, 마나바는 제거해도 될 듯" — 왼쪽 아래 구슬이 같은 값)
        // 골렘 발밑 체력 막대(2026-11-18 골렘 정식 아군 — 적 근접·탄이 깎는다). 32×4, 녹색
        if (w.Combat.Decoy is { Removed: false, SummonHp: > 0f, SummonHpMax: > 0f } golem)
        {
            var hp = Math.Clamp(golem.SummonHp / golem.SummonHpMax, 0f, 1f);
            var p = Vector2.Lerp(golem.PrevPos, golem.Pos, _alphaInterp) - f.Camera + new Vector2(-16, 6);
            _ui.Fill(new RectF(p.X, p.Y, p.X + 32, p.Y + 4), Rgb.Black, 0.7f);
            _ui.Fill(new RectF(p.X, p.Y, p.X + 32 * hp, p.Y + 4), new Rgb(70, 190, 70), 0.95f);
        }
        // 잡은 대상 표시는 몸 둘레 붉은 테 하나(2026-11-29 — DrawEnemy 의 UnitOutlines.SetFocus). 키 안내는 HUD 왼쪽 한 곳
        DrawRewardOsd(f);
        DrawGateIcons(f, art);
        _ui.End();
    }

    /// <summary>키 주문 시전 빛: 색(시전 그림 원소), 진행 0..1, 둘레 빛 최대 반폭(시전 0.15초 ≈ 36, 0.6초 이상 ≈ 90).</summary>
    /// <summary>시전 몸 둘레 빛의 가운데 높이·반경 상한(몸 높이 배 — 발에 닿지 않게, 2026-11-29).</summary>
    private const float CastHaloRise = 0.6f;

    private static (Rgb Color, float Progress, float Size) CastGlow(Hero hero)
    {
        var color = Particles.CastColor(Particles.CastElement(hero));   // 원소 색(2026-11-23 — 빙결 주문도 번개 시전 동작이라 동작 이름으로는 파랑이 됐음)
        var p = Math.Clamp(1f - hero.SpellCast / hero.SpellCastTotal, 0f, 1f);
        var tier = Math.Clamp(hero.SpellCastTotal / 0.6f, 0f, 1f);
        return (color, p, 24f + 66f * tier);
    }

    /// <summary>
    /// 보상 물체 둘레 아이콘(v0.9.1 V8, 기획 11.4 — <see cref="RewardOsd"/>): 방 안 보상 물체·정예 상자 위쪽 호, 주인공이 300px 안이면 짧은 글자. 시야 밖이면 그리지 않는다.
    /// </summary>
    private void DrawRewardOsd(WorldFrame f)
    {
        var w = f.World;
        foreach (var p in w.Pickups.Items)
        {
            if (p.Removed || (p.Reward is null && p.Def.Kind != PickupKind.Chest)) continue;
            var pos = Vector2.Lerp(p.PrevPos, p.Pos, _alphaInterp);
            var fogA = f.Fog ? FogMath.PosAlpha(w.Visibility, pos, f.StageTick, f.HeroDraw) : 1f;
            if (Fx.Fallen is { } fell && _shade.Fallen.Holds(pos)) fogA *= Clearing.LabelAlpha((f.StageTick - fell.Tick + _alphaInterp) * World.Dt);
            if (fogA <= 0f) continue;
            var icons = RewardOsd.Icons(p, w);
            if (icons.Count == 0) continue;
            var anchor = pos - f.Camera - new Vector2(0f, RewardOsd.ArcLift);
            RewardIcons.Osd(_ui, _app, icons, anchor, f.StageTick, Vector2.Distance(f.HeroDraw, pos) <= RewardOsd.LabelRange, fogA);
        }
    }


    /// <summary>치명 피해 숫자 크기·처음 튐(배율 +0.4 가 이 틱 동안 줄어듦)·검은 외곽 자리(2026-11-15).</summary>
    private const float CritNumberSize = 24f, CritPop = 0.4f, CritPopTicks = 9f;
    private static readonly Vector2[] CritOutline =
        [new(-2f, 0f), new(3f, 0f), new(0f, -2f), new(0f, 2f), new(-1.5f, -1.5f), new(2.5f, -1.5f), new(-1.5f, 1.5f), new(2.5f, 1.5f)];

    private void DrawGateIcons(WorldFrame f, ArtServices art)
    {
        var w = f.World;
        if (w.Room is not { } room || room.Phase < RoomPhase.Doors || w.Arena is not { } grid) return;
        foreach (var (id, gate) in w.Gates)
        {
            if (!GateSeals.TryGetExit(room, id, out var exit) || gate.Cells.Count == 0) continue;
            var center = Vector2.Zero;
            foreach (var cell in gate.Cells) center += grid.Iso.CellCenter(cell.X, cell.Y);
            center /= gate.Cells.Count;
            var foot = center - f.Camera;
            if (!PortalLabel.Visible(foot)) continue;
            PortalLabel.Draw(_ui, _app, art, exit, foot, Vector2.Distance(f.HeroDraw, center));
        }
    }

    // ── 도우미 ────────────────────────────────────────────────

    private static int CountInSight(VisibilityField f)
    {
        if (!f.Enabled) return 0;
        var n = 0;
        for (var ty = 0; ty < f.Size; ty++)
            for (var tx = 0; tx < f.Size; tx++)
                if (f.InSight(tx, ty)) n++;
        return n;
    }

    private static Rgb Mul(Rgb a, Rgb b) => new((byte)(a.R * b.R / 255), (byte)(a.G * b.G / 255), (byte)(a.B * b.B / 255));

    private static RectF Grow(RectF r, float k)
    {
        var c = r.Center;
        var hw = r.Width * 0.5f * k;
        var hh = r.Height * 0.5f * k;
        return new RectF(c.X - hw, c.Y - hh, c.X + hw, c.Y + hh);
    }

    public void Dispose()
    {
        // 월드 셰이더가 쓰던 s0~s6을 비운다. 타이틀 효과가 방의 밉맵 질감을 복원하면 새 글꼴이 네모로 그려진다.
        if (_app.Render is GameRenderContext render)
            for (var i = 0; i <= 6; i++) render.Device.Textures[i] = null;
        _worldRT?.Dispose();
        _upRT?.Dispose();
        _light?.Dispose();
        _outlines.Dispose();
        _castLightning.Dispose();
        _graveSweep.Dispose();
        _tendril.Dispose();
        _staff.Dispose();
        _skillArt.Dispose();
        _stormLightning.Dispose();
        _fireSpells.Dispose();
        _fireball?.Dispose();
        _teleport.Dispose();
        _poisonCloud?.Dispose();
        _rotAcid?.Dispose();
        _larva?.Dispose();
        _knight?.Dispose();
        _arken?.Dispose();
        _liveHero?.Dispose();
        _enemyMagic.Dispose();
        _lanternAura.Dispose();
        _meteors?.Dispose();
        _bladeWaves?.Dispose();
        _cinders?.Dispose();
        Fx.Bones.Dispose();
        _volumeFire?.Dispose();
        _windVolume?.Dispose();
        _arcsMesh?.Dispose();
        _storm?.Dispose();
        _stormOrbs?.Dispose();
        _ritualSigil?.Dispose();
        _portal?.Dispose();
        _blizzard?.Dispose();
        _iceCrystals?.Dispose();
        _frostBlade?.Dispose();
        _lootLights.Dispose();
        _frostNova?.Dispose();
        Fx.Surface.Dispose();
        _puddles?.Dispose();
        _inferno?.Dispose();
        _shaderLight?.Dispose();
        _roomRenderer?.Dispose();
        _hdr?.Dispose();
        _blood?.Dispose();
        _tilt?.Dispose();
        _fxaa?.Dispose();
        _groundGlow?.Dispose();
        _shafts?.Dispose();
        _moonlight?.Dispose();
        _stillWater?.Dispose();
        _forestLife?.Dispose();
        _cinema?.Dispose();
        _groundFog?.Dispose();
        _rim?.Dispose();
        _distortion?.Dispose();
        _mist?.Dispose();
        _coldFog?.Dispose();
        _ambient?.Dispose();
        _torchFx?.Dispose();
        _burnFx?.Dispose();
        _brightness?.Dispose();
    }

    /// <summary>7층 그리기 하나(텍스처·원본·자리·색·알파).</summary>
    private readonly record struct GlowDraw(Texture2D Texture, RectI Src, RectF Dest, Rgb Color, float Alpha);
}
