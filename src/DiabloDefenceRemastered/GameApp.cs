using System.Globalization;
using DiabloDefenceRemastered.App;
using DiabloDefenceRemastered.Audio;
using DiabloDefenceRemastered.Core.Assets;
using DiabloDefenceRemastered.Core.Dev;
using DiabloDefenceRemastered.Input;
using DiabloDefenceRemastered.Rendering;
using DiabloDefenceRemastered.Scenes;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace DiabloDefenceRemastered;

/// <summary>
/// 합성 뿌리 (소유 WP7, 설계서 2.1). GameModules·Scenes/SceneFactory·Rendering/RenderServices·Audio/AudioServices 만 부른다.
/// 시작 판정(데이터·저장·자원·옵션)은 창을 띄우기 전 <see cref="Boot"/> 가 끝냈고, 여기서는 창·그래픽 장치·씬 스택·프레임 루프·개발 실행 감독을 잇는다.
/// 창·장치 설정은 <see cref="WindowControl"/>(HiDef·고정 틱 끔·vsync·크기·배경 실행).
/// 다른 묶음 본문이 아직 없으면(<see cref="NotImplementedException"/>) 빈 씬 <see cref="BlankScene"/> 과 <see cref="ShellRenderContext"/> 로 뜬다 — 앱 셸을 홀로 확인하는 길.
/// </summary>
public sealed class GameApp : Game
{
    private readonly GraphicsDeviceManager _graphics;
    private readonly AppServices _app;
    private readonly DevOptions _options;
    private readonly StartScreen _screen;
    private readonly int? _exitCodeAtQuit;
    private readonly SceneStack _stack = new();
    private FrameLoop? _loop;
    private DevRunner? _runner;
    private RenderContext? _render;
    private bool _quitting;
    private PerfLog? _perf;
    private readonly ContentAvailability? _content;
    private readonly InputMap _input = new();
    /// <summary>--press 에서 이미 누른 수.</summary>
    private int _pressed;

    public GameApp(AppServices app, DevOptions options, StartScreen screen, ContentAvailability? content = null)
    {
        _app = app;
        _content = content;
        _options = options;
        _screen = screen;
        _exitCodeAtQuit = screen == StartScreen.AssetGuide ? ExitCodes.MissingAssets : null;

        _graphics = WindowControl.Apply(this, app.Options, app.Save.Settings);
        if (options.LogTicks is { } csv) _perf = new PerfLog(csv);
    }

    /// <summary>끝 종료 코드(Run 이 돌아온 뒤 Program 이 읽는다). 창을 사람이 닫으면 0(안내 화면이면 5).</summary>
    public int ExitCode { get; private set; }

    protected override void LoadContent()
    {
        var log = _app.Log;
        log.Info(string.Create(CultureInfo.InvariantCulture,
            $"GRAPHICS profile={GraphicsDevice.GraphicsProfile} backbuffer={GraphicsDevice.PresentationParameters.BackBufferWidth}x{GraphicsDevice.PresentationParameters.BackBufferHeight} vsync={(_graphics.SynchronizeWithVerticalRetrace ? 1 : 0)} gpu=\"{GraphicsDevice.Adapter.Description}\""));
        UploadWait.Skip(log);
        CodeWarmup.Start(log);

        _app.Art = Try(() => RenderServices.CreateArt(GraphicsDevice, _app), "RenderServices.CreateArt");
        // 타이틀(TITLE·LOGO)은 액트 미리 읽기 전에 그린다 — 시작은 판 밖 그림만(2026-11-23, 로딩 화면), 첫 판이 시작되면 그 액트 목록으로 바꾼다
        var startJob = _screen == StartScreen.Normal && _app.Art is Loading.ArtServices art ? art.BeginMenuPreload() : null;
        _render = Try(() => RenderServices.CreateContext(GraphicsDevice, _app), "RenderServices.CreateContext") ?? new ShellRenderContext(GraphicsDevice);
        _render.Gpu = new GpuProbe(log);
        if (_app.Options.Window is { } w) _render.PresentSize = w;
        _app.Render = _render;
        _app.Audio = AudioServices.Create(_app);

        _stack.Entered = scene => log.Info($"SCENE {SceneName(scene)} app_tick={_loop?.Now.Value ?? 0}");
        // 한글 입력기가 켜져 있어도 키가 영문 자리로 들어오게 이 창의 입력기를 끈다(2026-11-15 — 치트 콘솔), 창이 앞으로 올 때마다 다시
        Input.ImeOff.Apply(log);
        Activated += (_, _) => Input.ImeOff.Apply(log);
        // 자동 조작 메뉴 넘김: 앱 틱마다 씬 스택의 FixedTick 뒤에 AutoplayDriver.Step(WP6 — 시각을 맞추고 맨 위 씬의 AutoStep). 사람 입력은 Update 의 InputMap.Sample.
        // GameFlow 의 종료 요청(타이틀 종료)은 창을 닫는다. 통합 때 이음(13장 WP7 구현 기록의 "잇지 않음" 자리)
        var flow = GameFlow.Of(_app);
        _loop = new FrameLoop(_stack, _app.Options.TimeScale);
        _loop.Ticked += t => _app.Audio?.Update(t);
        if (flow.Autoplay is { } bot) _loop.Ticked += t => bot.Step(_stack, t);
        flow.QuitRequested += () => Quit(_exitCodeAtQuit ?? 0);
        if (!_app.Options.DevRun)
        {
            // 전체 화면 설정(설정 창·F11)과 창이 뒤로 가면 멈춤(3.3) — 개발 실행은 창 크기·배경 실행을 옵션이 정하므로 건드리지 않는다
            flow.SettingsChanged += SetWindow;
            Deactivated += (_, _) => flow.RequestPause();
        }
        if (_options.DevRun || _options.QuitAfter is not null || _options.Timeout is not null)
        {
            _runner = new DevRunner(_options, _loop, log, _exitCodeAtQuit);
            flow.Moment += _runner.OnMoment;   // --capture-on(2026-12-03)
        }

        var start = _screen == StartScreen.Normal
            ? Try(() => SceneFactory.CreateStart(_app, _content), "SceneFactory.CreateStart")
            : Try(() => SceneFactory.CreateDataError(_app), "SceneFactory.CreateDataError");
        if (startJob is not null && start is not null && !LoadingScene.Instant(_app)) start = new LoadingScene(flow, startJob, next: start);
        else startJob?.RunToEnd();
        _stack.Reset(start ?? new BlankScene());
        if (_screen == StartScreen.AssetGuide) ExitCode = ExitCodes.MissingAssets;
    }

    /// <summary>다른 묶음의 연결 파일이 아직 빈 본문이면(단계 1) 경고만 남기고 null.</summary>
    private T? Try<T>(Func<T> make, string what) where T : class
    {
        try { return make(); }
        catch (NotImplementedException)
        {
            _app.Log.Warn($"SHELL {what} 본문 없음 — 앱 셸 대체로 뜬다");
            return null;
        }
    }

    private static string SceneName(IScene scene)
    {
        var name = scene.GetType().Name;
        return name.EndsWith("Scene", StringComparison.Ordinal) && name.Length > 5 ? name[..^5] : name;
    }

    protected override void Update(GameTime gameTime)
    {
        if (_loop is null) return;
        var start = Stopwatch.GetTimestamp();
        if (_render is { Presented: > 0 } shown)
        {
            shown.BetweenMs = Stopwatch.GetElapsedTime(shown.Presented, start).TotalMilliseconds;
            shown.Presented = 0;
        }
        var fullscreenHit = false;
        Action<InputFrame>? read = _app.Options.Autoplay
            ? null   // 자동 조작은 장치를 읽지 않는다(InputMap 머리말)
            : f =>
            {
                _input.Sample(f, new Point(Window.ClientBounds.Width, Window.ClientBounds.Height), IsActive && Environment.GetEnvironmentVariable("ARKEN_DATA") is null);
                while (_pressed < _app.Options.Presses.Count && _app.Options.Presses[_pressed] is var (at, button) && at * World.TicksPerSecond <= _loop.Now.Value)
                {
                    f.Pressed |= button;
                    _pressed++;
                    _app.Log.Info($"PRESS {button} app_tick={_loop.Now.Value}");
                }
                fullscreenHit = f.IsPressed(UiButtons.Fullscreen);
            };
        var frame = _loop.RunFrame(gameTime.ElapsedGameTime, read);
        if (fullscreenHit && !_app.Options.DevRun)
            GameFlow.Of(_app).ApplySettings(_app.Save.Settings with { Fullscreen = !_graphics.IsFullScreen });
        _runner?.AfterUpdate(frame);
        if (_runner?.QuitRequested is { } code) Quit(code);
        base.Update(gameTime);
        if (_render is not null) _render.UpdateMs += Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }

    protected override void Draw(GameTime gameTime)
    {
        if (_loop is null || _render is null) return;
        _render.DrawStart = Stopwatch.GetTimestamp();
        var capturing = _runner?.Capturing ?? false;
        if (_render.Crossing.Frame(_render.DrawStart, counts: !capturing) is { } crossed) _app.Log.Info(crossed);
        _render.AppTick = _loop.Now;
        _render.Capturing = capturing;
        // PresentRT 크기(설계서 7.1): --window 가 있으면 그 크기로 고정, 없으면 창(백버퍼) 크기 — 전체 화면·창 크기가 바뀌면 다음 프레임에 따라간다.
        // 가상 960×540 그대로 두면 사람 실행 창에서 그림이 왼쪽 위 3/4 에만 그려졌다
        if (_app.Options.Window is null)
        {
            var pp = GraphicsDevice.PresentationParameters;
            if (pp.BackBufferWidth > 0 && pp.BackBufferHeight > 0) _render.PresentSize = new Point(pp.BackBufferWidth, pp.BackBufferHeight);
        }
        _perf?.BeginDraw();
        _render.Gpu?.Begin();
        _stack.Draw(_render, capturing ? 1f : _loop.Accumulator.Alpha);
        _render.UpdateMs = 0;
        _render.Gpu?.End();
        _perf?.EndDraw(_loop.Now.Value, _loop.Accumulator.DroppedTicks, (int)GraphicsDevice.Metrics.DrawCount);
        _runner?.AfterDraw(GraphicsDevice);
        base.Draw(gameTime);
        if (_runner?.QuitRequested is { } code) Quit(code);
    }

    protected override void EndDraw()
    {
        var start = Stopwatch.GetTimestamp();
        base.EndDraw();
        if (_render is null) return;
        _render.PreviousRestMs = _render.Measured > 0 ? Stopwatch.GetElapsedTime(_render.Measured, start).TotalMilliseconds : 0;
        _render.PreviousPresentMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        (_render.Measured, _render.Presented) = (0, Stopwatch.GetTimestamp());
    }

    /// <summary>전체 화면·해상도·수직 동기화·프레임 제한 적용(설정 창·F11). 창 모드에서 크기가 바뀌면 모니터 가운데로 옮긴다.</summary>
    private void SetWindow(GameSettings s)
    {
        WindowControl.ApplyFrameLimit(this, s.FrameLimit);
        var size = WindowControl.WindowSize(s);
        var resized = _graphics.PreferredBackBufferWidth != size.X || _graphics.PreferredBackBufferHeight != size.Y;
        if (_graphics.IsFullScreen == s.Fullscreen && !resized && _graphics.SynchronizeWithVerticalRetrace == s.Vsync) return;
        _graphics.SynchronizeWithVerticalRetrace = s.Vsync;
        _graphics.IsFullScreen = s.Fullscreen;
        _graphics.PreferredBackBufferWidth = size.X;
        _graphics.PreferredBackBufferHeight = size.Y;
        _graphics.ApplyChanges();
        if (!s.Fullscreen && resized && WindowControl.Display is { } d)
            Window.Position = new Point(Math.Max(0, (d.X - size.X) / 2), Math.Max(0, (d.Y - size.Y) / 2));
        _app.Log.Info($"WINDOW size={size.X}x{size.Y} fullscreen={(s.Fullscreen ? 1 : 0)} vsync={(s.Vsync ? 1 : 0)} fps_limit={s.FrameLimit}");
    }

    private void Quit(int code)
    {
        if (_quitting) return;
        _quitting = true;
        ExitCode = code;
        _app.Log.Info(string.Create(CultureInfo.InvariantCulture,
            $"FRAMES app_tick={_loop?.Now.Value ?? 0} dropped_ticks={_loop?.Accumulator.DroppedTicks ?? 0}"));
        if (_perf is not null) _app.Log.Info(_perf.Profiler.Summary());
        Exit();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            foreach (var play in _stack.Scenes.OfType<PlayScene>()) play.LogPerf();   // 판 도중에 꺼도 마지막 방을 남긴다
            _app.Audio?.Dispose();   // 종료 AUDIO 줄(계약 IAudioServices : IDisposable — v0.9 WP1g, wp4/WP8 단계 2 이음새)
            _runner?.Dispose();
            _perf?.Dispose();
        }
        base.Dispose(disposing);
    }
}
