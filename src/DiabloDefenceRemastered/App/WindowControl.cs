using DiabloDefenceRemastered.Core.Dev;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace DiabloDefenceRemastered.App;

/// <summary>
/// 창·장치 설정 한 곳 (설계서 3.2·7.1·9절, WP7).
/// <list type="bullet">
/// <item>창을 만들기 전(<see cref="BeforeCreate"/>): <c>--background</c>·<c>--autoplay</c> 면 <c>SDL_WINDOW_NO_ACTIVATION_WHEN_SHOWN=1</c>(SDL2 는 힌트를 환경 변수에서도 읽는다 — P/Invoke 없음),
/// 개발 옵션 실행이고 <c>--sound-device default</c> 가 없으면 <c>ALSOFT_DRIVERS=null</c>(7.9 — 출력 없는 OpenAL 장치).</item>
/// <item>창(<see cref="Apply"/>): <see cref="GraphicsProfile.HiDef"/>, <c>IsFixedTimeStep = false</c>, vsync = <c>--vsync</c>, 크기 = <c>--window</c>(개발 옵션 실행 기본 1280×720, 보통 실행은 <see cref="DefaultWindow"/>),
/// 배경 실행은 <c>InactiveSleepTime = 0</c>·마우스를 가두지 않음, 보통 실행만 저장 설정의 전체 화면·해상도(<see cref="WindowSize"/>)·수직 동기화·프레임 제한(<see cref="ApplyFrameLimit"/>).</item>
/// </list>
/// </summary>
public static class WindowControl
{
    public const string NoActivationVar = "SDL_WINDOW_NO_ACTIVATION_WHEN_SHOWN";
    private const string DirectInputVar = "SDL_DIRECTINPUT_ENABLED";
    public const string OpenAlDriversVar = "ALSOFT_DRIVERS";

    public static void BeforeCreate(DevOptions o)
    {
        // 키보드·마우스만 쓰는 게임에서 SDL의 구형 패드 탐색이 창 생성을 수십 초 막을 수 있다.
        if (OperatingSystem.IsWindows() && Environment.GetEnvironmentVariable(DirectInputVar) is null)
            Environment.SetEnvironmentVariable(DirectInputVar, "0");
        if (o.EffectiveBackground) Environment.SetEnvironmentVariable(NoActivationVar, "1");
        if (o.NullAudioDevice || o.SoundDevice is { } device && device != "default" && !Audio.OutputDevice.Exists(device)) Environment.SetEnvironmentVariable(OpenAlDriversVar, "null");
    }

    /// <summary>장치 초기화 실패 뒤 다시 만들 때(7.9 — R21): 출력 없는 OpenAL 장치로. 이미 그렇다면 false.</summary>
    public static bool FallBackToNullAudio()
    {
        if (Environment.GetEnvironmentVariable(OpenAlDriversVar) is not null) return false;
        Environment.SetEnvironmentVariable(OpenAlDriversVar, "null");
        return true;
    }

    public static GraphicsDeviceManager Apply(Game game, AppOptions options, GameSettings settings)
    {
        var graphics = new GraphicsDeviceManager(game)
        {
            GraphicsProfile = GraphicsProfile.HiDef,
            SynchronizeWithVerticalRetrace = options.DevRun ? options.Vsync : settings.Vsync,
        };
        Display = DisplaySize();
        var size = options.Window ?? (options.DevRun ? new Point(DevOptions.DefaultDevWindow.Width, DevOptions.DefaultDevWindow.Height) : WindowSize(settings));
        graphics.PreferredBackBufferWidth = size.X;
        graphics.PreferredBackBufferHeight = size.Y;
        if (!options.DevRun) graphics.IsFullScreen = settings.Fullscreen;

        ApplyFrameLimit(game, options.DevRun ? 0 : settings.FrameLimit);
        game.IsMouseVisible = true;
        game.Window.Title = "Diablo Defence Reborn";
        if (options.Background) game.InactiveSleepTime = TimeSpan.Zero;
        return graphics;
    }

    /// <summary>
    /// 프레임 제한(2026-11-29 그래픽 설정): 0 이면 <c>IsFixedTimeStep = false</c>(매 프레임 실제 경과 시간 — 예전 그대로), 아니면 MonoGame 고정 시간 걸음으로 초당 그만큼만 돈다.
    /// 시뮬레이션은 <c>FrameLoop</c> 가 경과 시간을 모아 고정 틱으로 돌리므로 어느 쪽이든 같다(느려지면 MonoGame 이 Update 를 몰아 부름).
    /// </summary>
    public static void ApplyFrameLimit(Game game, int fps)
    {
        game.IsFixedTimeStep = fps > 0;
        if (fps > 0) game.TargetElapsedTime = TimeSpan.FromTicks(TimeSpan.TicksPerSecond / fps);
    }

    /// <summary>시작 때 모니터 크기(전체 화면이 모드를 바꾸기 전 — 해상도 목록의 상한). 모르면 null.</summary>
    public static Point? Display { get; private set; }

    /// <summary>해상도 고르기 후보(2026-11-23, 16:9 — 렌더 배율은 창 크기로 정해지므로 FHD·QHD·UHD 가 곧 그림 품질).</summary>
    public static readonly Point[] Resolutions = [new(1280, 720), new(1600, 900), new(1920, 1080), new(2560, 1440), new(3840, 2160)];

    /// <summary>이 모니터에 들어가는 후보(모니터를 모르면 전부).</summary>
    public static IReadOnlyList<Point> ResolutionChoices(Point? display) =>
        display is { X: > 0, Y: > 0 } d ? Resolutions.Where(r => r.X <= d.X && r.Y <= d.Y).ToArray() : Resolutions;

    /// <summary>저장 문자열 <c>"1920x1080"</c> → 크기(null·깨진 값 = 자동).</summary>
    public static Point? ParseResolution(string? text)
    {
        if (string.IsNullOrEmpty(text)) return null;
        var parts = text.Split('x');
        return parts.Length == 2 && int.TryParse(parts[0], out var w) && int.TryParse(parts[1], out var h) && w > 0 && h > 0 ? new Point(w, h) : null;
    }

    public static string ResolutionText(Point p) => $"{p.X}x{p.Y}";

    /// <summary>보통 실행의 창 크기: 저장한 해상도가 모니터에 들어가면 그것, 아니면(자동) <see cref="DefaultWindow"/>.</summary>
    public static Point WindowSize(GameSettings settings)
    {
        if (ParseResolution(settings.Resolution) is { } r && ResolutionChoices(Display).Contains(r)) return r;
        return DefaultWindow(Display);
    }

    /// <summary>기본 해상도(2026-11-23 사용자 결정 — FHD).</summary>
    public static readonly Point DefaultResolution = new(1920, 1080);

    /// <summary>
    /// 보통 실행의 기본 창(자동): FHD(<see cref="DefaultResolution"/>, 렌더 배율 2). 모니터가 FHD 보다 작으면 화면의 90% 안에서 16:9 를 지키며 줄인다
    /// (2026-11-13 의 "1280×720 × 화면 배율" 은 걷음). <c>app.manifest</c> 로 배율을 직접 다루므로 창 크기는 실제 픽셀이다. 개발 옵션 실행은 캡처가 같게 1280×720 그대로.
    /// </summary>
    public static Point DefaultWindow(Point? display)
    {
        if (display is not { X: > 0, Y: > 0 } d || (d.X >= DefaultResolution.X && d.Y >= DefaultResolution.Y)) return DefaultResolution;
        var baseSize = DevOptions.DefaultDevWindow;
        var w = Math.Max((int)MathF.Min(d.X * 0.9f, d.Y * 0.9f * 16f / 9f), baseSize.Width / 2);
        return new Point(w, (int)MathF.Round(w * 9f / 16f));
    }

    private static Point? DisplaySize()
    {
        try
        {
            var mode = GraphicsAdapter.DefaultAdapter.CurrentDisplayMode;
            return new Point(mode.Width, mode.Height);
        }
        catch (Exception)
        {
            return null;
        }
    }
}
