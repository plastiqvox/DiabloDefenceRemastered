using System.Globalization;
using DiabloDefenceRemastered.Core.Dev;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;

namespace DiabloDefenceRemastered.App;

/// <summary>
/// 개발 실행 감독 (설계서 9절, WP7): 캡처(<c>--capture-at</c> 멈춤 지점), <c>--quit-after</c>, 벽시계 감시(<c>--timeout</c>, 종료 코드 4), 끝 종료 코드(캡처 없음 3).
/// 일정 계산은 Core <see cref="DevSchedule"/>(시험됨), 여기서는 멈춤 지점을 걸고 백 버퍼를 PNG 로 쓰고 끝을 요청한다.
/// <c>--capture-on</c>(2026-12-03 연결): 앱 신호(<see cref="OnMoment"/> — GameFlow.Signal)가 그 이름으로 처음 오면 그 프레임을 찍는다. <c>--exit-on-result</c> 는 아직 걸지 않는다.
/// <c>--capture-rect</c>(2026-12-03): 백 버퍼에서 그 사각형만 PNG 로.
/// <c>--record</c>(2026-12-04): 녹화 틱마다 멈춰 그 프레임을 <see cref="VideoRecorder"/> 에 넘기고, 마지막 프레임 뒤 파일을 마무리한다.
/// </summary>
public sealed class DevRunner : IDisposable
{
    private readonly DevSchedule _schedule;
    private readonly FrameLoop _loop;
    private readonly IAppLog _log;
    private readonly Timer? _watchdog;
    private readonly System.Diagnostics.Stopwatch _wall = System.Diagnostics.Stopwatch.StartNew();
    private CaptureSlot? _pending;
    private readonly string? _captureOn;
    private bool _onEventDone;
    private readonly IReadOnlyList<int>? _rect;
    private readonly VideoRecorder? _recorder;
    private bool _recordPending;

    /// <param name="exitCodeAtQuit">끝 종료 코드를 덮어쓴다(자원 안내 화면 캡처 실행은 5, 1.4 끝). null 이면 <see cref="DevSchedule.ExitCode"/>.</param>
    public DevRunner(DevOptions options, FrameLoop loop, IAppLog log, int? exitCodeAtQuit = null)
    {
        _schedule = new DevSchedule(options);
        _captureOn = options.CaptureOn;
        _rect = options.CaptureRect;
        _loop = loop;
        _log = log;
        ExitCodeAtQuit = exitCodeAtQuit;
        foreach (var c in _schedule.Captures) loop.Accumulator.AddStop(c.AppTick);
        if (_schedule.RecordPath is { } record)
        {
            _recorder = new VideoRecorder(record, _schedule.RecordFps, log);
            // 소리 테이프: 소리 쪽이 틀고·바꾸고·멈춘 앱 틱을 적는다(무음 --mute 면 적을 것도 없음)
            if (!options.Muted) Audio.AudioTape.Active = new Audio.AudioTape(() => loop.Accumulator.AppTick);
            foreach (var t in _schedule.RecordTicks) loop.Accumulator.AddStop(t);
        }
        // 끝 틱에도 멈춘다 — 한 프레임에 틱이 여럿 돌아도 끝나는 앱 틱이 프레임 묶음과 상관없이 같게
        if (_schedule.QuitTick is { } quit) loop.Accumulator.AddStop(quit);
        if (options.EffectiveTimeout is { } seconds)
            _watchdog = new Timer(_ => OnTimeout(seconds), null, TimeSpan.FromSeconds(seconds), Timeout.InfiniteTimeSpan);
        log.Info("DEV " + _schedule);
    }

    public int? ExitCodeAtQuit { get; }

    /// <summary>끝내자고 정했으면 종료 코드(아니면 null). GameApp 이 Update 끝에 보고 <c>Exit()</c> 한다.</summary>
    public int? QuitRequested { get; private set; }

    /// <summary>프레임을 돈 뒤: 멈춤 지점이면 이번 Draw 에 캡처한다. 캡처가 없으면 끝 틱을 본다.</summary>
    public void AfterUpdate(FrameTicks frame)
    {
        var tick = _loop.Accumulator.AppTick;
        if (frame.Stopped && _recorder is not null && _schedule.RecordAt(tick)) _recordPending = true;
        if (frame.Stopped && _schedule.CaptureAt(tick) is { } slot)
        {
            _pending = slot;
            return;
        }
        if (_recordPending) return;
        CheckQuit();
    }

    /// <summary>
    /// 앱 신호(<c>GameFlow.Signal</c> — <c>levelup</c>·<c>chest</c>·<c>boss</c>·<c>result</c>·<c>doors</c>·<c>reward</c>·<c>kill</c>): <c>--capture-on</c> 과 같은 이름이 처음 오면
    /// 이번 프레임을 찍는다(한 번만 — <see cref="DevSchedule.OnEventPath"/>).
    /// </summary>
    public void OnMoment(string kind)
    {
        if (_onEventDone || _captureOn != kind || _schedule.OnEventPath is not { } path) return;
        _onEventDone = true;
        var tick = _loop.Accumulator.AppTick;
        _pending = new CaptureSlot(tick, tick / 60.0, path);
        _log.Info($"CAPTURE_ON kind={kind} app_tick={tick}");
    }

    /// <summary>이번 프레임이 캡처 프레임인가(alpha = 1, 커서 없음).</summary>
    public bool Capturing => _pending is not null || _recordPending;

    /// <summary>Draw 끝(Present 전): 녹화 프레임을 넘기고, 백 버퍼를 PNG 로 쓴다.</summary>
    public void AfterDraw(GraphicsDevice device)
    {
        if (_recordPending)
        {
            _recordPending = false;
            WriteRecordFrame(device);
            if (_pending is null) CheckQuit();
        }
        if (_pending is not { } slot) return;
        _pending = null;
        try
        {
            Capture(device, slot.Path, _rect);
            _schedule.MarkWritten(slot.Path);
            _log.Info(string.Create(CultureInfo.InvariantCulture, $"CAPTURE path=\"{Path.GetFullPath(slot.Path)}\" app_tick={slot.AppTick} at={slot.Seconds}"));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            _log.Error($"CAPTURE path=\"{slot.Path}\" 실패: {e.Message}");
        }
        CheckQuit();
    }

    private void WriteRecordFrame(GraphicsDevice device)
    {
        var recorder = _recorder!;
        recorder.Write(device);
        if (_loop.Accumulator.AppTick < _schedule.RecordTicks[^1]) return;
        var tape = Audio.AudioTape.Active;
        Audio.AudioTape.Active = null;
        var ok = recorder.Finish(tape, _schedule.RecordTicks[0]);
        if (ok) _schedule.MarkWritten(_schedule.RecordPath!);
        _log.Info(string.Create(CultureInfo.InvariantCulture,
            $"RECORD {(ok ? "done" : "failed")} path=\"{Path.GetFullPath(_schedule.RecordPath!)}\" frames={recorder.Frames}/{_schedule.RecordTicks.Count} fps={_schedule.RecordFps} wall_s={_wall.Elapsed.TotalSeconds:0.0}"));
    }

    private void CheckQuit()
    {
        if (QuitRequested is not null || _pending is not null) return;
        // 자원 안내 화면 캡처 실행(1.4 끝)은 --quit-after 가 없어도 캡처를 다 찍으면 끝낸다 — 벽시계 감시(4)까지 기다리지 않게
        var guideDone = ExitCodeAtQuit is not null && _schedule.QuitTick is null && _schedule.Captures.Count > 0 && _schedule.Missing().Count == 0;
        if (!guideDone && !_schedule.ShouldQuit(_loop.Accumulator.AppTick)) return;
        foreach (var m in _schedule.Missing()) _log.Error($"CAPTURE 안 생김 path=\"{m}\"");
        QuitRequested = ExitCodeAtQuit ?? _schedule.ExitCode();
    }

    /// <summary>백 버퍼 → PNG(알파는 255 로 — 창 바탕이 투명하게 찍히지 않게). <paramref name="rect"/> = x,y,w,h(백 버퍼 안으로 잘림)면 그 사각형만.</summary>
    public static void Capture(GraphicsDevice device, string path, IReadOnlyList<int>? rect = null)
    {
        var pp = device.PresentationParameters;
        var bw = pp.BackBufferWidth;
        var bh = pp.BackBufferHeight;
        if (bw <= 0 || bh <= 0) throw new InvalidOperationException($"백 버퍼 크기 {bw}x{bh}");
        var (x0, y0, w, h) = (0, 0, bw, bh);
        if (rect is { Count: 4 })
        {
            x0 = Math.Clamp(rect[0], 0, bw - 1);
            y0 = Math.Clamp(rect[1], 0, bh - 1);
            w = Math.Clamp(rect[2], 1, bw - x0);
            h = Math.Clamp(rect[3], 1, bh - y0);
        }
        var pixels = new Color[w * h];
        device.GetBackBufferData(new Microsoft.Xna.Framework.Rectangle(x0, y0, w, h), pixels, 0, pixels.Length);
        for (var i = 0; i < pixels.Length; i++) pixels[i].A = 255;
        using var tex = new Texture2D(device, w, h, false, SurfaceFormat.Color);
        tex.SetData(pixels);
        var dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        using var fs = File.Create(path);
        tex.SaveAsPng(fs, w, h);
    }

    /// <summary>벽시계 감시: 마지막 앱 틱·씬·스택 요약을 쓰고 종료 코드 4(교착·무한 루프 대비 — 감시 스레드에서 프로세스를 끝낸다).</summary>
    private void OnTimeout(double seconds)
    {
        string stack;
        try { stack = string.Join(",", _loop.Stack.Scenes.ToArray().Select(s => s.GetType().Name)); }
        catch (InvalidOperationException) { stack = "?"; }
        _log.Error(string.Create(CultureInfo.InvariantCulture,
            $"TIMEOUT wall_s={_wall.Elapsed.TotalSeconds:0.0} limit_s={seconds} app_tick={_loop.Accumulator.AppTick} dropped_ticks={_loop.Accumulator.DroppedTicks} scene={_loop.Stack.Top?.GetType().Name ?? "-"} stack=[{stack}]"));
        if (_log is Log l) l.Exit(ExitCodes.Timeout);
        Environment.Exit(ExitCodes.Timeout);
    }

    public void Dispose()
    {
        _watchdog?.Dispose();
        _recorder?.Dispose();
    }
}
