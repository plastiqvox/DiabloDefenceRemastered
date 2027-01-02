using DiabloDefenceRemastered.Core.Audio;
using DiabloDefenceRemastered.Core.Save;
using DiabloDefenceRemastered.Core.Sim.Autoplay;
using DiabloDefenceRemastered.Input;
using DiabloDefenceRemastered.Rendering;
using DiabloDefenceRemastered.Scenes.Overlays;
using DiabloDefenceRemastered.UI;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace DiabloDefenceRemastered.Scenes;

/// <summary>
/// 플레이 (설계서 8.1 — v0.7: <see cref="RunSession"/> 소유, 3.6). 앱 틱마다 명령(사람 = <see cref="KeyboardMouseSource"/>, 자동 = <c>AutoplayPolicy.Next</c>)으로
/// <see cref="StageStepper.AppTick"/> 을 한 번 부르고 결과대로:
/// <list type="bullet">
/// <item>선택 대기(레벨업·상자·보상) — 스텝 직후에 보면 <b>같은 앱 틱 안에서</b> 오버레이를 올린다(3.3).</item>
/// <item><see cref="StageStep.RoomExit"/> — <c>rules.rooms.transition</c>(층이 바뀌는 문은 <c>transition_floor</c>) 어두워짐을 앱 틱으로 세고, 가운데 앱 틱에
/// 옛 월드 표시 이벤트 소비·<c>Clear</c> → <c>RunSession.Advance()</c> → <see cref="IWorldBound.Attach"/>(<c>WorldRenderer → FxSystem → Hud·미니맵 → 소리</c>, 7.11) → 액트가 바뀌었으면 미리 읽기·음악.</item>
/// <item><see cref="StageStep.Finished"/> 를 처음 받은 앱 틱 — <c>RunSession.Conclude()</c> 한 번 → 결과 화면(<c>RESULT</c>·<c>RecordResult</c> 는 결과 화면이 그 뒤의 <c>RunState</c> 로).</item>
/// </list>
/// 자동 저장(2026-12-28, <see cref="Store"/>): 납골당에서는 방에 들어설 때마다, 길에서는 있었던 일이 달라질 때마다 지금 슬롯에 남긴다. 주인공이 죽는 순간 납골당의 판은 지운다.
/// 표시 이벤트는 스텝마다 <c>FxSystem.Consume → Audio.Consume → Presentation.Clear</c> 순서로 소비한다(3.5·7.9 — 프레임 끝이 아니라 스텝 끝: 그리지 않는 앱 틱·방 이동 앞에서도 빠지지 않게).
/// 로그: 방이 끝날 때마다 <c>ROOM</c>·<c>INNER_ROOMS</c>, 자동 조작 정책의 새 기록마다 <c>DOOR_SKIP</c>·<c>REWARD_STALL</c>·<c>VISIT</c>·<c>VISIT_SKIP</c>, 판 끝 <c>VISITS</c>(9절).
/// <para>상인 창(단계 2 wp6, 기획 12.8): <c>Room.Shop.Open</c> 인 동안 이 씬 위에 <see cref="ShopWindow"/> 를 그린다 — 판을 멈추는 오버레이가 아니다(시간 멈춤·사기는
/// Core <c>StageStepper</c>·<c>ShopInput</c>, 이 씬은 앱 틱마다 명령을 계속 넘김). 창이 열리면 <c>SCENE Shop</c> 한 줄. 창이 열린 동안 <c>Esc</c> 는 떠나기(<c>X</c> 와 같음)이고
/// 일시정지는 <c>P</c>·창 비활성으로만 연다(13장 WP6 단계 2 기록).</para>
/// </summary>
public sealed class PlayScene : IScene
{
    private readonly GameFlow _flow;
    private readonly RunSession _session;
    private readonly bool _continued;
    private readonly Hud _hud;
    private string? _subtitleLine;
    private float _subtitleY;
    private CombatFade _subtitleFade = new();
    private readonly ShopWindow _shop;
    private SceneStack? _stack;
    private WorldRenderer? _renderer;
    private readonly HeroMovementAudio _movementAudio = new();
    private KeyboardMouseSource? _keys;
    private AutoplayPolicy? _policy;
    private readonly IInputSource? _input;
    private StageDef? _musicAct;
    /// <summary>길 스테이지의 조작 안내. 쓰러졌다 다시 깨어나도 익힌 것은 다시 묻지 않는다.</summary>
    private readonly RoadGuide? _guide;
    /// <summary>숲길 슬로모션 중 판 틱 사이에 누른 대시 방향. 다음 판 틱에 한 번만 넘긴다.</summary>
    private Vector2? _pendingRoadDash;
    /// <summary>관에서 눈을 뜨거나 성문을 여는 컷신. 끝나거나 건너뛰면 null.</summary>
    private AwakeningFilm? _film;
    /// <summary>문이 열리기 시작한 것을 이미 본 길.</summary>
    private Core.Sim.Road.RoadState? _opened;
    /// <summary>컷신 뒤나 제사장에서 내려온 뒤에 화면이 밝아지기까지 남은 틱. 그동안에도 판은 돈다.</summary>
    private int _dawn;

    private int _loggedRooms;
    private int _loggedDoorSkips;
    private int _loggedStalls;
    private int _loggedVisits;
    private RoomPhase _lastPhase;
    // ROOM 줄의 RoomRecord 밖 값(RunLog.RoomLogExtra): 방 시작 때 처치·얻은 금화·최대 체력
    private int _killsBase;
    private int _goldBase;
    private int _blinksBase;
    private float _damageBase;
    /// <summary>방 시작 때 칸별 누적 피해(2026-11-21 — ROOM dmg_key).</summary>
    private float[] _weaponDamageBase = [];
    private float _maxHpIn;

    /// <summary>숲길의 여는 컷신을 보았다.</summary>
    private bool _awake;
    /// <summary>마지막으로 저장한 길의 모습과, 그 뒤로 플레이한 틱.</summary>
    private (int, ulong, int, int, bool) _storedRoad;
    private int _playTicks;
    /// <summary>끝난 판을 저장에서 지웠다.</summary>
    private bool _dropped;

    private int _transitionTicks;
    private int _transitionAge = -1;
    private bool _advanced;
    /// <summary>화면이 가장 어두울 때 할 일.</summary>
    private Action? _between;
    private bool _finished;
    /// <summary>--cheat 명령을 실행했나(판의 첫 틱 한 번 — 2026-11-29).</summary>
    private bool _startCheatsRun;
    private float _lastAlpha = 1f;
    /// <summary>콘솔 pause 로 이번 틱을 돌리지 않았나 — 그리기가 보간 값을 고정한다(누적기 값이 흔들려 앞뒤 자리 사이를 떨지 않게).</summary>
    private bool _cheatFrozen;

    /// <param name="continued">멈춘 자리에서 이어 하는 판 — 여는 컷신을 다시 보이지 않고 <c>SetLastHero</c> 를 다시 쓰지 않는다.</param>
    /// <param name="input">명령 출처를 바꿔 끼움(그래픽 없는 흐름 시험·다시 보기). null 이면 자동 조작 정책 또는 키보드·마우스.</param>
    public PlayScene(GameFlow flow, RunSession session, bool continued = false, IInputSource? input = null)
    {
        _flow = flow;
        _session = session;
        _continued = continued;
        _input = input;
        _hud = new Hud(flow.App);
        _shop = new ShopWindow(flow.App);
        _guide = session.World.Road is { Legs.Count: > 0 } ? new RoadGuide() : null;
        _loggedRooms = session.Run.Rooms.Count;   // 이어 하기면 앞 판의 방 줄은 이미 로그에 있다
        _killsBase = session.Run.Stats.Kills;
        _goldBase = session.Run.Stats.Gold;
        _blinksBase = session.Run.Stats.Blinks;
        _damageBase = session.Run.Stats.DamageTaken;
        _weaponDamageBase = (float[])session.Run.Stats.DamageByWeapon.Clone();
        _maxHpIn = session.World.Hero.MaxHp;
    }

    public bool PausesBelow => false;
    public bool DrawsBelow => false;

    public RunSession Session => _session;
    /// <summary>월드 그리기(콘솔 표시 전용 명령 — <c>portal</c>). 그림 자원이 없으면 null.</summary>
    public WorldRenderer? Renderer => _renderer;
    public World World => _session.World;
    public Hud Hud => _hud;
    public ShopWindow Shop => _shop;
    /// <summary>방 이동 어두워짐 중(앱 틱 수, 아니면 −1).</summary>
    public int TransitionAge => _transitionAge;
    /// <summary>판이 끝나 결과 화면으로 넘겼음.</summary>
    public bool Finished => _finished;
    /// <summary>길 스테이지(숲길·제사장)인가. 아니면 납골당이다.</summary>
    public bool OnRoad => World.Road is not null;
    /// <summary>하던 판을 이을 수 없어 제사장에서 시작했다. 화면이 한 번 알린다.</summary>
    public bool LostRun { get; init; }
    /// <summary>마지막으로 자동 저장한 앱 틱. 아직이면 −1.</summary>
    public long SavedTick { get; private set; } = -1;
    /// <summary>제단 앞이라 <c>F</c> 로 어둠 파편을 바칠 수 있는가. 납골당에서 한 번이라도 돌아온 뒤부터다.</summary>
    public bool AtAltar => World.Road is { } road && road.AtAltar(World.Hero.Pos) && _policy is null && _film is null && _transitionAge < 0 && !_finished
        && World.Defs.Rules.Meta is not null && (_flow.App.Save.AnyRunEnded || _flow.App.Save.MetaShards > 0);

    public void Enter(SceneStack stack)
    {
        _stack = stack;
        _flow.LogScene("Play");
        var app = _flow.App;
        if (_input is null)
        {
            if (_flow.Autoplay is { } bot) _policy = bot.BeginRun();
            else _keys = new KeyboardMouseSource(app) { Shop = _shop, MouseVirtual = _flow.MouseVirtual };
        }
        if (app.Art is not null) _renderer = new WorldRenderer(app);
        if (!_continued && HasFilm(World)) _renderer!.Film = _film = new AwakeningFilm();
        _awake = _film is null;
        _hud.Minimap.Visible = app.Save.Settings.ShowMinimap;
        _flow.SettingsChanged += OnSettings;
        AttachWorld();

        if (!_continued && app.Options.HeroClass is null && World.HeroClass is { } hero) app.Save.SetLastHero(hero.Id);
        Store();
        if (_policy is { Visit: AutoplayVisit.Rooms } && World.InnerRooms.Rooms.Count == 0)
            app.Log.Warn("--autoplay-visit rooms: 이 방 맵에 방 기준점(room_*)이 없다 — 보통 자동 조작");
    }

    public void Exit()
    {
        LogPerf();
        _flow.SettingsChanged -= OnSettings;
        if (_film is not null) _flow.App.Audio?.SetForestOpening(false);
        _flow.App.Audio?.StopWorldAudio();
        _renderer?.Dispose();   // 안 버린 렌더 타깃이 남으면, 바로 이어 게임을 끌 때 정리 스레드가 화면 스레드를 기다리느라 프로세스가 안 끝난다
    }

    /// <summary>판 중 설정에서 미니맵을 켜고 끔(Tab 과 같은 값).</summary>
    private void OnSettings(GameSettings s) => _hud.Minimap.Visible = s.ShowMinimap;

    public void FixedTick(in AppTick t, InputFrame input)
    {
        var pendingDash = _pendingRoadDash;
        _pendingRoadDash = null;
        _flow.Now = t;
        _hud.Mouse = _keys is not null ? _flow.MouseVirtual(input) : null;   // 스킬 설명(사람 판만)
        if (_finished) return;
        if (_transitionAge >= 0)
        {
            TickTransition();
            return;
        }

        if (_film is not null)
        {
            TickFilm(input);
            return;
        }
        if (_dawn > 0) _dawn--;

        // --cheat: 첫 틱에 콘솔 명령을 차례로 실행한다. 방 이동은 상인 확인용 shop만 허용한다.
        // 첫 방에서 시작 주문을 고르기 전에는 방 이동용 짐을 담을 수 없다.
        if (!_startCheatsRun && !(World.Progression is { PendingRewards: > 0 } &&
            _flow.App.Options.Cheats.Any(line => line.Equals("shop", StringComparison.OrdinalIgnoreCase))))
        {
            _startCheatsRun = true;
            foreach (var line in _flow.App.Options.Cheats)
            {
                if (ConsoleOverlay.RunPortal(this, line) is { } portal)   // 그림 쪽 시험 포탈(2026-12-02)
                {
                    _flow.Log.Info($"CHEAT \"{line.Trim()}\" → {portal}");
                    continue;
                }
                var r = Core.Dev.CheatCommands.Run(_session, line);
                if (r.WarpTo is { } index && r.ShopReward is { } shopReward) CheatWarp(index, shopReward);
                _flow.Log.Info($"CHEAT \"{line.Trim()}\" → {(r.WarpTo is null || r.ShopReward is not null ? r.Message : "방 옮기기는 --cheat 에서 건너뜀")}");
            }
        }
        // 치트 콘솔(2026-11-15 임시 — ` 로 연다, 자동 조작 판에서는 열지 않음)
        if (_policy is null && input.IsPressed(UiButtons.Console))
        {
            _stack?.Push(new ConsoleOverlay(_flow, this));
            return;
        }
        if (World.BossBars.Count == 0 && input.IsPressed(UiButtons.Minimap)) _hud.Minimap.Visible = !_hud.Minimap.Visible;
        // 상인 창이 열린 동안 Esc(Pause|Cancel)는 창의 떠나기로 간다 — 일시정지는 P·창 비활성만
        var shopOpen = World.Room?.Shop is { Open: true };
        var pause = input.IsPressed(UiButtons.Pause) && !(shopOpen && input.IsPressed(UiButtons.Cancel));
        if (_policy is null && (pause || _flow.PauseRequested))
        {
            _flow.PauseRequested = false;
            _stack?.Push(new PauseOverlay(_flow, this));
            return;
        }
        if (input.IsPressed(UiButtons.TargetNext) && AtAltar)
        {
            _stack?.Push(new TownOverlay(_flow));
            return;
        }
        if (_policy is null && !shopOpen && input.IsPressed(UiButtons.SpellTree))
        {
            _stack?.Push(new SpellTreeOverlay(_flow, World));
            return;
        }

        var world = World;
        // 콘솔 pause·step(2026-12-03 디버깅): 멈춘 동안 명령도 읽지 않는다(재생 입력·자동 조작이 앞서 나가지 않게). step 이 남았으면 한 틱씩 소모
        if (_session.CheatPaused)
        {
            if (_session.CheatSteps <= 0)
            {
                _cheatFrozen = true;
                return;
            }
            _session.CheatSteps--;
        }
        _cheatFrozen = false;
        PlayerCommand command;
        if (_input is not null) command = _input.Next(world);
        else if (_policy is not null)
        {
            command = _policy.Next(world);
            // 콘솔 hold(2026-12-03 디버깅): 같은 자리에서 연출을 비교하게 이동·대시만 뺀다(주문은 그대로)
            if (_session.CheatHold) command = command with { Move = default, Buttons = command.Buttons & ~CommandButtons.Blink };
        }
        else
        {
            _keys!.Frame = input;
            command = _keys.Next(world);
            if (pendingDash is { } dir && !input.IsPressed(UiButtons.Blink))
                command = command with { Move = dir, Buttons = command.Buttons | CommandButtons.Blink };
        }

        // 콘솔 mana(2026-12-03): 판 틱 앞에 마나를 가득 — 시전·채널이 마나로 막히지 않는다
        if (_session.CheatMana) world.Hero.Mana = MathF.Max(world.Hero.Mana, world.Hero.Stats[Core.Defs.StatKey.MaxMana]);
        // 콘솔 slow(2026-12-03): 보스 처치 슬로모션과 같은 길 — 남은 앱 틱을 늘 2 이상으로 두어 풀 때(off)는 두 틱 뒤 제 빠르기
        if (_session.CheatSlow is { } slow)
        {
            world.SlowMoScale = slow;
            world.SlowMoAppTicks = Math.Max(world.SlowMoAppTicks, 2);
        }
        var step = StageStepper.AppTick(world, command);
        // FrameLoop은 판이 쉬는 앱 틱에도 Space 눌림을 비운다. 입력한 방향까지 함께 보존한다.
        if (step == StageStep.Stretched && _guide is not null && _keys is not null && (command.Buttons & CommandButtons.Blink) != 0)
            _pendingRoadDash = command.Move;
        if (step == StageStep.Stepped)
        {
            Consume(world);
            _guide?.Tick(world);
            _movementAudio.Tick(world, _flow.App.Audio, _renderer);
            // 창을 그냥 닫아도 플레이 시간이 1분 넘게 빠지지 않게 한다
            if (++_playTicks >= 60 * World.TicksPerSecond)
            {
                var start = Stopwatch.GetTimestamp();
                _flow.App.Save.AddPlayTime(TakeSeconds());
                _playSaveMs += Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            }
        }
        if (world.Road is not null && _storedRoad != Marks) Store();
        else if (world is { Road: null, Outcome: RunOutcome.Defeat }) DropRun();
        LogPolicy();
        _hud.Tick();
        if (_shop.Sync(world.Room?.Shop)) _flow.LogScene("Shop");

        switch (step)
        {
            case StageStep.Finished when world.Road is not null:
                EndRoad(world);
                return;
            case StageStep.Finished:
                Conclude();
                return;
            case StageStep.RoomExit:
                BeginTransition(world);
                return;
        }
        if (world.Road is { DoorTick: >= 0 } road && road != _opened)
        {
            _opened = road;
            OpenGate(world);
            return;
        }

        var phase = world.Room?.Phase ?? RoomPhase.Enter;
        if (phase != _lastPhase)
        {
            _lastPhase = phase;
            // 중간 보스 처치 직후 남은 적을 정리하는 동안에는 다시 일반 전투곡을 튼다.
            if (phase == RoomPhase.Cleanup && world.Room?.Plan.Kind == Core.Defs.RoomKind.Elite)
                StartActAudio();
            if (phase == RoomPhase.Doors) _flow.Signal("doors");
        }

        // 길에는 음악이 없다. 문지기 기사가 쓰러져 체력 막대가 사라지면 전용곡을 끈다.
        if (world is { Road: not null, BossBars.Count: 0 }) StartActAudio();

        // 선택 대기 — 이번 스텝이 켰든 앞에서 남았든 같은 앱 틱에 올린다(3.3)
        if (world.AwaitingChoice != ChoiceKind.None) OpenChoice(world);
    }

    /// <summary>상영 중엔 판에 명령을 보내지 않는다. Space를 1초간 누르면 건너뛴다.</summary>
    private void TickFilm(InputFrame input)
    {
        // 성문에서는 판을 멈춰 두고 컷신 시계와 건너뛰기만 진행한다.
        var film = _film!;
        if (!film.AtGate && StageStepper.AppTick(World, default) == StageStep.Stepped) Consume(World);
        var audio = _flow.App.Audio;
        var cue = film.Tick(_policy is null && input.SpaceHeld, input.IsPressed(UiButtons.Blink));
        if (film.Cut == FilmCut.Through)
            audio?.CrossGate(AwakeningFilm.Ease(AwakeningFilm.Through, AwakeningFilm.Pass + .9f, film.Time(0f)));
        if (cue is not null) audio?.PlayUi(cue);
        if (!film.Done && _renderer?.Film is not null) return;
        audio?.SetForestOpening(false);
        _film = null;
        if (_renderer is not null) _renderer.Film = null;
        if (!film.AtGate)
        {
            _awake = true;
            Store();
            return;
        }
        if (film.Cut == FilmCut.Through) Advance();
        else
        {
            // 컷신에서 민 만큼 열린 문이 판에서 마저 열린다. 밀기 전에 건너뛰었으면 여는 소리부터 낸다.
            if (_renderer is not null) _renderer.DoorAjar = SwingGate.Pushed(AwakeningFilm.DoorSwing * AwakeningFilm.DoorOpening(film.Time(0f)));
            if (film.Time(0f) < AwakeningFilm.Heave) audio?.PlayAt(UiKeys.GateOpen, World.Road!.End);
        }
        _dawn = DawnTicks;
    }

    /// <summary>숲길의 컷신을 보여 주는 판인가. 자동 조작은 <c>--cutscene</c> 일 때만이다.</summary>
    private bool HasFilm(World world) => _renderer is not null && world.Stage?.Id == ForestAmbience.Stage && (_policy is null || _flow.App.Options.Cutscene);

    private void ShowFilm(FilmCut cut)
    {
        _transitionAge = -1;
        _renderer!.Film = _film = new AwakeningFilm(cut);
        _flow.Log.Info($"ROAD film cut={cut} app_tick={_flow.Now.Value} tick={World.Tick}");
    }

    /// <summary>문지기가 무릎 꿇고 굳은 뒤 성문이 열린다. 열쇠를 얻어 문을 미는 데까지 컷신으로 보이고, 끝나면 주인공은 열리는 문 앞에 서 있다.</summary>
    private void OpenGate(World world)
    {
        if (HasFilm(world))
            Darken(GateDarkness, () =>
            {
                Core.Sim.Road.RoadFlow.StandAtDoor(world);
                ShowFilm(FilmCut.Unlock);
            });
        else _flow.App.Audio?.PlayAt(UiKeys.GateOpen, world.Road!.End);
    }

    private void OpenChoice(World world)
    {
        IScene overlay = world.AwaitingChoice switch
        {
            ChoiceKind.Chest => new ChestOverlay(_flow, world),
            ChoiceKind.Reward => new LevelUpOverlay(_flow, world, reward: true),
            _ => new LevelUpOverlay(_flow, world, reward: false),
        };
        _stack?.Push(overlay);
    }

    /// <summary>
    /// 표시 이벤트 소비(7.9): <c>FxSystem.Consume</c> → <c>Audio.Consume</c> → <c>Clear</c>. 그 전에 HUD 가 볼 신호만 읽는다 —
    /// 보스 등장이면 화면 신호 <c>boss</c>, 허리띠 물약이면 허리띠 칸 번쩍임(8.2).
    /// </summary>
    private void Consume(World world)
    {
        var buffer = world.Presentation;
        var boss = false;
        foreach (var cue in buffer.Cues.AsSpan())
        {
            if (cue.Kind == CueKind.BossArrived) boss = true;
            else if (cue.Kind == CueKind.PotionDrink) _hud.OnPotionDrink(cue.Tick);
            if (cue.Kind is CueKind.BossArrived or CueKind.BossPhase or CueKind.KnightBurst &&
                SoundRouter.BossMusicKey(cue, world.Options.BossHp) is { } key)
            {
                _flow.App.Audio?.PlayMusic(key);
                _musicAct = null; // 같은 액트의 다른 방으로 이동해도 기본 곡을 복원한다.
            }
        }
        if (boss) _flow.Signal("boss");
        // 적 죽음(2026-12-03 사용자 "디버깅이 쉽게"): 개발 실행이면 시체마다 KILL 한 줄(종류·자리·죽을 때 몸 상태), 그리고 --capture-on kill 신호
        if (buffer.Corpses.Count > 0 && _flow.App.Options.DevRun)
        {
            foreach (ref readonly var c in buffer.Corpses.AsSpan())
                _flow.Log.Info(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                    $"KILL tick={c.Tick} enemy={c.Enemy.Id} x={c.Pos.X:0} y={c.Pos.Y:0} mark={c.Mark.ToString().ToLowerInvariant()} vanish={(c.Vanish ? 1 : 0)} scale={c.Scale:0.##}"));
            _flow.Signal("kill");
        }
        _renderer?.Fx.Consume(buffer, world.Tick);
        _flow.App.Audio?.Consume(buffer, world);
        buffer.Clear();
    }

    /// <summary>
    /// 새 월드에 붙이기(7.11 순서): <c>WorldRenderer</c>(WP5) → <c>FxSystem</c> → <c>Hud</c> → 미니맵 → 소리(WP8).
    /// <c>WorldRenderer</c>·<c>FxSystem</c> 은 WP5 가 단 <see cref="IWorldBound"/> 로 불린다(합친 뒤 — 13장 WP6 구현 기록의 요청이 들어옴).
    /// </summary>
    private void AttachAll(World world)
    {
        _movementAudio.Reset();
        if ((object?)_renderer is IWorldBound r) r.Attach(world);
        if ((object?)_renderer?.Fx is IWorldBound fx) fx.Attach(world);
        _hud.Attach(world);
        _subtitleLine = null;
        _hud.Minimap.Attach(world);
        _flow.App.Audio?.Attach(world);
    }

    /// <summary>지금 구역(방은 원판 맵, 길은 스테이지 ID). 다음 <c>PERF_CROSS</c> 의 <c>from</c>.</summary>
    private string _zone = "-";

    /// <summary>
    /// 새 월드 붙이기 + 액트 음악. 액트나 납골당 층이 바뀌면 먼저 로딩 화면(<see cref="LoadingScene.Run"/>)을 올리고 끝난 뒤 붙인다
    /// (그동안 이 씬은 멈추고 그리지 않음 — 방 이동 어두워짐은 로딩 뒤에 이어짐).
    /// </summary>
    private void AttachWorld()
    {
        LogPerf();
        _flow.App.Render?.Crossing.Start(_zone, Stopwatch.GetTimestamp());
        var look = Core.Sim.Items.HeroLook.Key(World.Hero.Equipment, World.Defs);   // 겉모습은 지금 벌만 — 바뀌면 WorldRenderer 가 그때 읽음
        var job = (_flow.App.Art as Loading.ArtServices)?.BeginPreload(World.Stage, World.HeroClass, look, World.Map, World.Room?.Plan);
        LoadingScene.Run(_flow, _stack, job, () =>
        {
            AttachAll(World);
            if (_film is not null) _flow.App.Audio?.SetForestOpening(true);
            StartActAudio();
            _lastPhase = World.Room?.Phase ?? RoomPhase.Enter;
            _perf.NextRoom();
            _perfRoom = World.Room?.Plan is { } plan ? $"act={plan.Act} room={plan.Number} map={plan.MapId}" : $"stage={World.Stage?.Id}";
            _zone = World.Room?.Plan?.MapId ?? World.Stage?.Id ?? "-";
            _flow.App.Render?.Crossing.Arrive(_zone, job is null ? "none" : LoadingScene.Instant(_flow.App) ? "instant" : "screen", Stopwatch.GetTimestamp());
        });
    }

    private void StartActAudio()
    {
        var act = _session.Run.Act.Act;
        if (ReferenceEquals(act, _musicAct)) return;
        _musicAct = act;
        _flow.App.Audio?.PreloadStage(act);
        _flow.App.Audio?.PlayMusic(act.Id);
    }

    // ── 방 이동 ──────────────────────────────────────

    private void BeginTransition(World world)
    {
        var rules = world.Defs.Rules.Rooms ?? throw new InvalidOperationException("rules.rooms 없음");
        var floor = world.Room?.ChosenExitInfo is { NextFloor: not 0 };
        if (world.Room?.ChosenExitInfo is { Stairs: false }) _flow.App.Audio?.PlayUi(UiKeys.PortalEnter);
        if (world.Road?.Next is { Road: null } act) Darken(rules.TransitionFloor, () => Descend(act));
        // 성문을 지나는 모습까지 컷신으로 보이고 나서 제사장으로 넘어간다
        else if (HasFilm(world)) Darken(rules.TransitionFloor, () => ShowFilm(FilmCut.Through));
        else Darken(floor || world.Road is not null ? rules.TransitionFloor : rules.Transition, Advance);
    }

    /// <summary>제사장에서 액트로 내려간다. 길의 판은 여기서 끝나고 새 판이 1번 방부터 시작한다. 그 판이 끝나면 관 곁에서 깨어난다.</summary>
    private void Descend(StageDef act)
    {
        Consume(World);
        _finished = true;
        _flow.Log.Info($"ROAD descend act={act.Id}");
        _flow.App.Save.SavePlace(new PlaceData { Stage = _session.Run.Act.Act.Id, Awake = true, Returned = true }, TakeSeconds());
        var run = _flow.Journey.Descend(_session.Run.HeroClass, act);
        run._dawn = DawnTicks;
        _stack?.Replace(run);
    }

    /// <summary>화면을 어둡게 했다가 되돌린다. 가장 어두울 때 <paramref name="between"/> 을 한 번 부른다.</summary>
    private void Darken(float seconds, Action between)
    {
        _transitionTicks = Math.Max(2, (int)MathF.Round(seconds * World.TicksPerSecond));
        _transitionAge = 0;
        _advanced = false;
        _between = between;
        TickTransition();
    }

    /// <summary>길에서 쓰러졌다 깨어나거나 그만두고 나갈 때, 성문 컷신으로 넘어갈 때 화면이 어두워졌다 밝아지는 시간(초).</summary>
    private const float RoadDarkness = 2.4f, GateDarkness = 1.6f;
    private const int DawnTicks = World.TicksPerSecond;

    /// <summary>
    /// 길에서 쓰러지면 가까운 관에서 다시 깨어난다.
    /// </summary>
    private void EndRoad(World world)
    {
        if (world.Outcome == RunOutcome.Defeat && world.Hero.Dead) Darken(RoadDarkness, Rewake);
        else Darken(RoadDarkness, ReturnToTitle);
    }

    // ── 자동 저장 ────────────────────────────────────

    /// <summary>지금 슬롯에 멈춘 자리를 남긴다. 납골당이면 이 방에 들어설 때의 판, 길이면 지금 구간과 쓰러뜨린 적이다.</summary>
    private void Store()
    {
        if (_session.Checkpoint is { } run) _flow.App.Save.SaveRun(run, TakeSeconds());
        else _flow.App.Save.SavePlace(PlaceData.Of(_session.Run.Act.Act.Id, _session.Run.Road, _awake), TakeSeconds());
        _storedRoad = Marks;
        SavedTick = _flow.Now.Value;
    }

    /// <summary>길에서 있었던 일이 저장한 뒤로 달라졌는지 가르는 값.</summary>
    private (int, ulong, int, int, bool) Marks => _session.Run.Road is var r ? (r.Leg, r.Falls, r.Fallen.Count, r.Woken.Count, r.Slowed) : default;

    /// <summary>지난 저장 뒤로 플레이한 초. 남는 틱은 다음으로 넘긴다.</summary>
    private int TakeSeconds()
    {
        var seconds = _playTicks / World.TicksPerSecond;
        _playTicks -= seconds * World.TicksPerSecond;
        return seconds;
    }

    /// <summary>끝난 판을 저장에서 지운다. 죽는 순간 지우므로 껐다 켜서 되돌릴 수 없다.</summary>
    private void DropRun()
    {
        if (_dropped) return;
        _dropped = true;
        _flow.App.Save.DiscardRun();
        _flow.App.Save.AddPlayTime(TakeSeconds());
    }

    /// <summary>
    /// 일시정지 메뉴에서 타이틀로 나간다. 납골당이면 이 방의 처음부터, 길이면 이 구간부터 이어 할 수 있다. 판이 이미 끝나 가면 거짓.
    /// </summary>
    public bool Leave()
    {
        if (_finished || World.Outcome != RunOutcome.Running) return false;
        if (OnRoad) Store();
        else _flow.App.Save.AddPlayTime(TakeSeconds());
        _flow.App.Audio?.StopDialogue();
        Darken(RoadDarkness, ReturnToTitle);
        return true;
    }

    private void ReturnToTitle()
    {
        _finished = true;
        _stack?.Reset(new TitleScene(_flow));
    }

    private void Rewake()
    {
        Consume(World);
        _session.Rewake();
        _flow.Log.Info(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"ROAD rewake leg={_session.Run.Road.Leg} fallen={_session.Run.Road.Fallen.Count}"));
        _maxHpIn = World.Hero.MaxHp;
        AttachWorld();
        Store();
    }

    private void TickTransition()
    {
        _transitionAge++;
        if (!_advanced && _transitionAge >= _transitionTicks / 2)
        {
            _advanced = true;
            _between?.Invoke();
        }
        if (_transitionAge >= _transitionTicks) _transitionAge = -1;
    }

    private void Advance()
    {
        var old = World;
        Consume(old);                    // 옛 월드의 남은 표시 이벤트(나감 틱 것)는 옛 월드 틱으로 소비하고 비운다(7.11)
        LogInnerRooms(old);
        _session.Advance();
        LogRooms(old);
        var world = World;
        _maxHpIn = world.Hero.MaxHp;
        _shop.Sync(null);
        AttachWorld();
        Store();
    }

    /// <summary>치트 콘솔 줄(열고 닫아도 남음).</summary>
    public List<string> ConsoleLog { get; } = [];

    /// <summary>치트 콘솔에서 실행한 명령(오래된 것부터 — ↑/↓ 로 다시 불러옴, 2026-11-28). 열고 닫아도 남음.</summary>
    public List<string> ConsoleHistory { get; } = [];

    /// <summary>콘솔 <c>perf</c> 로 켠 성능 표시. 재는 일은 늘 한다.</summary>
    internal bool ShowPerf { get; set; }
    /// <summary>콘솔 <c>perf gpu</c> 로 켠 단계별 GPU 시간 표.</summary>
    internal bool ShowStages { get; set; }
    private readonly Core.Dev.PerfMeter _perf = new(Environment.ProcessorCount);
    private string? _perfRoom;
    private double _playSaveMs;
    private (long Bytes, int Gen0, int Gen1, int Gen2, TimeSpan Pause) _lastFrame;
    private Func<Core.Dev.MachineLoad>? _readLoad;

    /// <summary>치트 방 이동(콘솔 <c>next</c>·<c>room</c>·<c>boss</c>·<c>shop</c>): <see cref="Advance"/> 와 같은 붙이기를 어두워짐 없이 바로.</summary>
    public void CheatWarp(int index, RewardDef? shopReward = null)
    {
        var old = World;
        Consume(old);
        LogInnerRooms(old);
        _session.Warp(index, shopReward);
        LogRooms(old);
        var world = World;
        _maxHpIn = world.Hero.MaxHp;
        _shop.Sync(null);
        AttachWorld();
        Store();
    }

    // ── 판 끝 ────────────────────────────────────────

    private void Conclude()
    {
        if (_finished) return;
        _finished = true;
        DropRun();
        var world = World;
        LogInnerRooms(world);
        var run = _session.Conclude();
        LogRooms(world);
        LogPolicy();
        if (_policy is { } p)
            foreach (var s in p.RoomStats) _flow.Log.Info(RunLog.Visits(s));
        _stack?.Replace(new ResultScene(_flow, ResultSummary.From(_flow, run, world)));
    }

    /// <summary>일시정지 메뉴 <c>포기</c> → 패배 처리(8.1). 다음 앱 틱의 <c>StageStepper</c> 가 <c>Finished</c> → <c>Conclude</c>(같은 길).</summary>
    public void Forfeit()
    {
        var world = World;
        if (world.Outcome is RunOutcome.Victory or RunOutcome.Defeat) return;
        _flow.App.Audio?.StopDialogue();
        world.Outcome = RunOutcome.Defeat;
        world.OutcomeTick = world.Tick;
    }

    // ── 로그 ─────────────────────────────────────────

    /// <summary>끝난 방의 <c>ROOM</c> 줄. <paramref name="leaving"/> = 그 방 월드(나간 뒤에도 그대로 남음) — 창 수·스킬 레벨(2026-11-18)을 읽는다.</summary>
    private void LogRooms(World leaving)
    {
        var rooms = _session.Run.Rooms;
        var stats = _session.Run.Stats;
        var (skillSum, skillMax) = RoomLogExtra.SkillLevels(leaving.Hero);
        var windows = leaving.Progression?.WindowsClosed ?? 0;
        for (; _loggedRooms < rooms.Count; _loggedRooms++)
        {
            var dmgKey = RoomLogExtra.KeyDamage(leaving.Hero, stats.DamageByWeapon, _weaponDamageBase);
            _flow.Log.Info(RunLog.Room(rooms[_loggedRooms], new RoomLogExtra(_maxHpIn, stats.Kills - _killsBase, stats.Gold - _goldBase,
                                                                              stats.Blinks - _blinksBase, stats.DamageTaken - _damageBase,
                                                                              windows, skillSum, skillMax, dmgKey,
                                                                              leaving.Combat.KeyReadyTicks > 0 ? leaving.Combat.KeyManaShortTicks / (float)leaving.Combat.KeyReadyTicks : -1f,
                                                                              leaving.Combat.KeyCasts)));
            _weaponDamageBase = (float[])stats.DamageByWeapon.Clone();
            _killsBase = stats.Kills;
            _goldBase = stats.Gold;
            _blinksBase = stats.Blinks;
            _damageBase = stats.DamageTaken;
        }
    }

    /// <summary>지난 방의 성능 <c>PERF_ROOM act=&lt;n&gt; room=&lt;n&gt; map=&lt;id&gt; …</c>(<see cref="Core.Dev.PerfRoom.ToString"/>)와 단계별 GPU 시간 <c>PERF_GPU …</c>(<see cref="Core.Dev.PerfRoom.Stages"/>). 제대로 그리지 않은 방은 건너뛴다.</summary>
    public void LogPerf()
    {
        if (_flow.App.Render?.Crossing.Finish() is { } crossed) _flow.Log.Info(crossed);
        _flow.App.Render?.Gpu?.FlushLogs();
        if (_perfRoom is { } name && _perf.NextRoom() is { Seconds: >= 1 } room)
        {
            _flow.Log.Info($"PERF_ROOM {name} {room}");
            if (room.Stages is { } stages) _flow.Log.Info($"PERF_GPU {name} {stages}");
        }
        _perfRoom = null;
    }

    /// <summary>단계별 GPU 시간 표. 오래 걸린 것부터 보이고 나머지는 한 줄로 더한다.</summary>
    private void DrawStageTable(UiCanvas c)
    {
        const float left = 8, width = 128, line = 12, size = 11;
        var ms = _perf.Stages.ToArray();
        var slowest = Core.Dev.DrawStages.Slowest(ms, StageRows);
        var rows = slowest.Select(i => (Name: Core.Dev.DrawStages.Name((Core.Dev.DrawStage)i), Ms: ms[i])).ToList();
        if (ms.Length == 0) rows.Add(("GPU 시간을 알 수 없음", 0));
        else rows.Add(("나머지", ms.Sum() - rows.Sum(r => r.Ms)));
        var top = 148f;
        c.Fill(new RectF(left, top - 4, left + width, top + rows.Count * line + 4), Theme.Black, 0.7f);
        foreach (var (name, value) in rows)
        {
            var text = value.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
            c.Text(name, new Vector2(left + 6, top), size, Theme.Text);
            if (ms.Length > 0) c.Text(text, new Vector2(left + width - 6 - c.MeasureText(text, size).X, top), size, Theme.Focus);
            top += line;
        }
    }

    private const int StageRows = 16;

    /// <summary>느린 한 장은 PERF_HITCH, 방 평균보다 크게 느려진 반 초는 PERF_DIP으로 따로 남긴다.</summary>
    private void MeasurePerf(RenderContext rc)
    {
        var now = Stopwatch.GetTimestamp();
        var prev = _lastFrame;
        _lastFrame = (GC.GetAllocatedBytesForCurrentThread(), GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2), GC.GetTotalPauseDuration());
        var loads = (_flow.App.Art as Loading.ArtServices)?.Store.TakeLoads() ?? default;
        var slow = _perf.Frame(now, rc.Gpu?.FrameMs, _readLoad ??= Load, counts: _stack?.Top == this && !rc.Capturing, stages: rc.Gpu is { } probe ? probe.StageMs : default);
        if (_perf.HitchToLogMs is { } ms)
        {
            var stats = _renderer?.LastStats ?? default;
            var line = string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"PERF_HITCH {_perfRoom} at={_perf.Room.Seconds:0.000} frame_ms={ms:0.0} update_ms={rc.UpdateMs:0.0} draw_ms={Stopwatch.GetElapsedTime(rc.DrawStart, now).TotalMilliseconds:0.0} prev_present_ms={rc.PreviousPresentMs:0.0} prev_rest_ms={rc.PreviousRestMs:0.0} between_ms={rc.BetweenMs:0.0} " +
                $"alloc_b={_lastFrame.Bytes - prev.Bytes} gc={_lastFrame.Gen0 - prev.Gen0}/{_lastFrame.Gen1 - prev.Gen1}/{_lastFrame.Gen2 - prev.Gen2} pause_ms={(_lastFrame.Pause - prev.Pause).TotalMilliseconds:0.0} " +
                $"texture_ms={loads.Total.TotalMilliseconds:0.0} slowest_texture={loads.File ?? "-"} slowest_ms={loads.Longest.TotalMilliseconds:0.0} play_save_ms={_playSaveMs:0.0} " +
                $"enemies={World.Enemies.Count} shots={World.Projectiles.Count} lights={stats.Lights} draws={stats.DrawCalls}");
            if (rc.Gpu is { } gpu) gpu.LogWithFrameTime(line);
            else _flow.Log.Info($"{line} gpu_ms=-");
        }
        rc.Measured = now;
        _playSaveMs = 0;
        if (!slow) return;
        var (room, drawn) = (_perf.Room, _renderer?.LastStats ?? default);
        _flow.Log.Info(string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"PERF_DIP {_perfRoom} at={room.Seconds:0.0} fps={room.LastFps:0} avg={room.Fps:0} cpu={room.LastCpu:0} gpu_ms={room.LastGpuMs:0.0} " +
            $"enemies={World.Enemies.Count} shots={World.Projectiles.Count} lights={drawn.Lights} draws={drawn.DrawCalls}"));

        Core.Dev.MachineLoad Load()
        {
            var memory = _flow.App.Render?.Gpu?.Memory;
            return new(Environment.CpuUsage.TotalTime.TotalSeconds, memory?.Used, memory?.Total);
        }
    }

    private void LogInnerRooms(World world)
    {
        foreach (var line in RunLog.InnerRooms(world)) _flow.Log.Info(line);
    }

    private void LogPolicy()
    {
        if (_policy is not { } p) return;
        var skips = p.DoorSkips;
        for (; _loggedDoorSkips < skips.Count; _loggedDoorSkips++) _flow.Log.Info(RunLog.DoorSkip(skips[_loggedDoorSkips]));
        var stalls = p.RewardStalls;
        for (; _loggedStalls < stalls.Count; _loggedStalls++) _flow.Log.Info(RunLog.RewardStall(stalls[_loggedStalls]));
        var visits = p.Events;
        for (; _loggedVisits < visits.Count; _loggedVisits++) _flow.Log.Info(RunLog.Visit(visits[_loggedVisits]));
    }

    // ── 그리기 ───────────────────────────────────────

    private long _lastHintTick = -1;
    private float _altarShown, _saveShown;
    private long _lostSince = -1;

    private void DrawHints(UiCanvas c)
    {
        var now = _flow.Now.Value;
        var elapsed = _lastHintTick < 0 ? 1 : now - _lastHintTick;
        _lastHintTick = now;
        _altarShown = Math.Clamp(_altarShown + (AtAltar ? elapsed : -elapsed), 0, RoadGuide.FadeTicks);
        if (_altarShown > 0) RoadGuide.DrawAltar(c, _flow.App, _altarShown);
        else if (World.Road is { Legs.Count: > 0 }) _guide?.Draw(c, _flow.App);

        // 길에서 잇달아 저장하면 지금 밝기에서 이어 간다. 마지막 저장 뒤에만 서서히 지운다.
        var recent = SavedTick >= 0 && now - SavedTick < 90;
        _saveShown = Math.Clamp(_saveShown + (recent ? elapsed / 9f : -elapsed / 30f), 0f, 1f);
        if (_saveShown > 0)
        {
            const string label = "자동 저장";
            var width = c.MeasureText(label, 14).X;
            c.Fill(new RectF(910 - width, 496, 944, 524), Theme.Black, .68f * _saveShown);
            Ui.Stud(c, 922 - width, 510, Theme.Gold, _saveShown);
            Ui.Right(c, label, 934, 501, 14, Theme.Text, _saveShown);
        }

        if (!LostRun) return;
        if (_lostSince < 0) _lostSince = now;
        var age = now - _lostSince;
        if (age >= 5 * World.TicksPerSecond) return;
        var opacity = Math.Clamp(MathF.Min((age + 1) / 14f, (5 * World.TicksPerSecond - age) / 36f), 0f, 1f);
        const string message = "하던 판을 이어 할 수 없어 제사장에서 시작합니다.";
        var half = c.MeasureText(message, 16).X / 2 + 24;
        c.Fill(new RectF(480 - half, 90, 480 + half, 131), Theme.Black, .84f * opacity);
        Ui.Rule(c, 480 - half, 480 + half, 131, Theme.Brass, opacity);
        Ui.Centered(c, message, 480, 100, 16, Theme.Focus, opacity);
    }

    internal static void DrawSubtitle(UiCanvas c, string? line, float y, float clear = 1f)
    {
        if (line is null) return;
        var size = c.MeasureText(line, 20f);
        var pos = new Vector2(Theme.Width / 2 - size.X / 2, y - size.Y / 2);
        c.Fill(new RectF(pos.X - 12, pos.Y - 3, pos.X + size.X + 12, pos.Y + size.Y + 3), Theme.Black, .28f + .55f * clear);
        if (clear < 1f)
        {
            c.Text(line, pos - Vector2.UnitX, 20f, Theme.Black, 1f - clear);
            c.Text(line, pos + Vector2.UnitX, 20f, Theme.Black, 1f - clear);
            c.Text(line, pos - Vector2.UnitY, 20f, Theme.Black, 1f - clear);
            c.Text(line, pos + Vector2.UnitY, 20f, Theme.Black, 1f - clear);
        }
        c.Text(line, pos, 20f, Theme.Focus);
    }

    private void DrawCombatSubtitle(UiCanvas c, string? line)
    {
        if (line is null)
        {
            _subtitleLine = null;
            return;
        }
        var half = c.MeasureText(line, 20f) / 2 + new Vector2(12, 3);
        float Space(float y) => _hud.CombatClearance(new RectF(Theme.Width / 2 - half.X, y - half.Y, Theme.Width / 2 + half.X, y + half.Y));
        // 자리는 문장이 뜰 때 한 번 고르고 사라질 때까지 지킨다. 읽는 중에 옮기면 눈이 자막을 놓친다. 누가 그 자리로 들어오면 글자 테두리를 남기고 바탕만 걷는다.
        const float bottom = 429f;
        if (line != _subtitleLine)
        {
            var upper = _hud.TopHudBottom + half.Y + 10;
            (_subtitleLine, _subtitleFade) = (line, new());
            _subtitleY = Space(bottom) < .25f && Space(upper) == 1f ? upper : bottom;
        }
        DrawSubtitle(c, line, _subtitleY, _subtitleFade.Step(Space(_subtitleY), World.Tick));
    }

    public void Draw(RenderContext rc, float alpha)
    {
        var world = World;
        // 보간: 캡처는 1, 오버레이·콘솔 pause 로 멈춰 있으면 마지막 값 고정(3.2), 아니면 슬로모션 늘임 값 또는 누적기 값
        var a = rc.Capturing ? 1f : _stack?.Top == this && !_cheatFrozen ? StageStepper.Alpha(world, alpha) : _lastAlpha;
        _lastAlpha = a;
        _renderer?.Draw(world, rc, a);
        // 블리자드 조각 착지 소리(2026-12-01 사용자 "알갱이 떨어질 때마다 둥둥") — 조각 시간표는 그림 쪽이라 그린 뒤 그 자리에 튼다.
        if (_renderer is { } drawn && _flow.App.Audio is { } audio)
        {
            foreach (var p in drawn.BlizzardImpacts) audio.PlayAt(Core.Audio.UiKeys.BlizzardImpact, p);
            if (world.Stage?.Id == Core.Audio.ForestAmbience.Stage && drawn.ForestDrop is { } drop)
                audio.PlayAt(Core.Audio.UiKeys.ForestDrop, drop);
            if (_film is null && world.Stage?.Id == ForestAmbience.Stage && drawn.ForestTakeoff is { } wing)
                audio.PlayAt(UiKeys.ForestWings, wing);
            foreach (var p in drawn.KnightSteps) audio.PlayAt(UiKeys.KnightStep, p);
            foreach (var p in drawn.StormStrikes) audio.PlayAt(Core.Audio.UiKeys.StormStrike, p);   // 먹구름 벼락 천둥(2026-12-06 사용자 "토네이도 번개 칠 때도 천둥소리")
            foreach (var (key, p) in drawn.LampSounds) audio.PlayAt(key, p);   // 촛불 주술진 촛불 붙음·켜짐(2026-12-06 사용자 "촛불 켜질 때·활성화될 때 효과음")
        }
        if (_flow.Canvas is not { } c) return;
        if (_film is { } film)
        {
            if (_policy is not null || film.Hint <= 0) return;
            c.Begin(rc);
            const string label = "Space  길게 눌러 건너뛰기";
            float width = c.MeasureText(label, Theme.SmallText).X, left = Theme.Width - 24f - width;
            c.Text(label, new Vector2(left, 501), Theme.SmallText, Theme.Text, film.Hint);
            c.Fill(new RectF(left, 522, left + width, 523), Theme.Bronze, film.Hint);
            if (film.Progress > 0)
                c.Fill(new RectF(left, 521, left + width * film.Progress, 523), Theme.Focus);
            c.End();
            return;
        }
        c.Begin(rc);
        var shopOpen = world.Room?.Shop is { Open: true };
        _hud.Minimap.PlayerFacing = _renderer?.HeroDrawFacing ?? world.Hero.Facing;
        _hud.BossScreenBounds = _renderer?.BossScreenBounds;
        _hud.BossFaceBounds = _renderer?.BossFaceBounds;
        _hud.BossHandBounds = _renderer?.BossHandBounds;
        _hud.HeroScreenBounds = _renderer?.HeroScreenBounds;
        _hud.VisibleBodies = _renderer?.VisibleBodies;
        _hud.Draw(c, rc, _session.Run, tips: _stack?.Top == this && _transitionAge < 0 && !_finished && !shopOpen);
        if (world.Room?.Shop is { Open: true } shop)
            _shop.Draw(c, new ShopView(shop, world.Defs.Merchants.TryGet(shop.MerchantId, out var merchant) ? merchant : null, world.Hero, world.Defs));
        if (_stack?.Top == this && _transitionAge < 0 && !_finished && !shopOpen) DrawHints(c);
        if (_stack?.Top == this && _flow.Shade.Depth(_flow.Now.Value) is var shade and > 0f) Ui.Dim(c, shade);
        // 상점을 닫아도 인사는 계속된다. 고르는 창이 뜨면 그 창이 어두운 바탕 위에 자막을 이어 그린다.
        if (_stack?.Top is not (LevelUpOverlay or ChestOverlay)) DrawCombatSubtitle(c, _flow.App.Audio?.Subtitle);
        if (_transitionAge >= 0 && _transitionTicks > 0)
        {
            // 어두워짐: 가운데(Advance)에서 가장 어둡다
            var half = _transitionTicks / 2f;
            var dark = 1f - MathF.Abs(_transitionAge - half) / half;
            c.Fill(Ui.Screen, Theme.Black, Math.Clamp(dark, 0f, 1f));
        }
        else if (_dawn > 0) c.Fill(Ui.Screen, Theme.Black, _dawn / (float)DawnTicks);
        MeasurePerf(rc);
        if (ShowPerf)
        {
            // 보스 체력바와 미니맵·처치 수 사이의 빈자리
            c.Fill(new RectF(688, 4, 896, 50), Theme.Black, 0.7f);
            for (var i = 0; i < _perf.Lines.Count; i++) Ui.Centered(c, _perf.Lines[i], 792, 6 + i * 14, 13f, Theme.Focus);
        }
        if (ShowStages) DrawStageTable(c);
        c.End();
    }
}
