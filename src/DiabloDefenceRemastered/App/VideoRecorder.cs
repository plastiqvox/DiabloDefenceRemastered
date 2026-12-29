using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using DiabloDefenceRemastered.Audio;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;

namespace DiabloDefenceRemastered.App;

/// <summary>
/// <c>--record</c> 동영상(2026-12-04): 백 버퍼를 RGBA 그대로 ffmpeg 표준 입력에 넘겨 H.264 로 굽는다(PNG 를 거치지 않음).
/// 휴대폰에서도 열리게 yuv420p·<c>+faststart</c>(내려받는 중 재생). 홀수 크기는 짝수로 줄인다(yuv420p 조건).
/// 화면은 먼저 <c>&lt;이름&gt;.video.mp4</c> 로 굽고, 끝에 <see cref="AudioTape"/> 를 WAV 로 섞어(<c>&lt;이름&gt;.audio.wav</c>) AAC 로 합친 뒤 임시 파일을 지운다(소리가 없으면 화면만).
/// ffmpeg 는 환경 변수 <c>DDR_FFMPEG</c>(실행 파일 경로), 없으면 PATH 의 <c>ffmpeg</c>. 첫 프레임에서 크기를 보고 띄운다.
/// </summary>
public sealed class VideoRecorder(string path, int fps, IAppLog log) : IDisposable
{
    private const int Crf = 18;   // 눈으로 원본과 거의 구분 안 되는 화질(파일은 10초 720p 에 몇 MB)
    private readonly string _full = Path.GetFullPath(path);
    private Process? _ffmpeg;
    private Stream? _stdin;
    private Color[] _pixels = [];
    private int _width, _height;
    private readonly Queue<string> _errTail = new();
    private bool _failed;
    private int _missed;

    public int Frames { get; private set; }
    public bool Failed => _failed;

    private static string Exe => Environment.GetEnvironmentVariable("DDR_FFMPEG") is { Length: > 0 } env ? env : "ffmpeg";
    private string VideoPart => _full + ".video.mp4";
    private string AudioPart => _full + ".audio.wav";

    /// <summary>백 버퍼 한 장을 넘긴다. 실패하면 로그를 남기고 그 뒤 프레임은 버린다.</summary>
    public void Write(GraphicsDevice device)
    {
        if (_failed) return;
        var pp = device.PresentationParameters;
        var (w, h) = (pp.BackBufferWidth, pp.BackBufferHeight);
        if (_ffmpeg is null && !Start(w, h)) return;
        if (w != _width || h != _height)
        {
            Fail($"백 버퍼 크기가 녹화 중에 바뀜 {_width}x{_height} → {w}x{h}");
            return;
        }
        // 그래픽 장치가 바쁘면 읽기가 조용히 실패해 앞 장이 그대로 남고, 그것이 한 번 더 뒤집힌다. 네 귀퉁이에 표를 해 두고 남아 있으면 다시 읽는다
        int[] corners = [0, w - 1, (h - 1) * w, h * w - 1];
        var mark = new Color(1, 2, 3, 4);
        for (var attempt = 0; ; attempt++)
        {
            foreach (var i in corners) _pixels[i] = mark;
            device.GetBackBufferData(_pixels);
            if (!corners.All(i => _pixels[i] == mark)) break;
            _missed++;
            if (attempt == 100)
            {
                Fail("백 버퍼를 읽지 못함");
                return;
            }
            Thread.Sleep(10);
        }
        try { _stdin!.Write(MemoryMarshal.AsBytes(_pixels.AsSpan())); }
        catch (IOException e)
        {
            Fail($"ffmpeg 에 쓰기 실패: {e.Message}");
            return;
        }
        Frames++;
        if (_missed > 0) { log.Warn($"RECORD 화면을 {_missed}번 다시 읽음(장 {Frames})"); _missed = 0; }
    }

    /// <summary>
    /// 입력을 닫고 화면 파일을 마무리한 뒤, <paramref name="tape"/> 에 소리가 있으면 앱 틱 <paramref name="fromTick"/> 을 0초로 섞어 합친다. 성공하면 true.
    /// 소리만 실패하면 화면만 남기고(경고) true.
    /// </summary>
    public bool Finish(AudioTape? tape = null, long fromTick = 0)
    {
        if (_ffmpeg is not { } p) return false;
        _ffmpeg = null;
        try { _stdin?.Dispose(); } catch (IOException) { }
        _stdin = null;
        if (!p.WaitForExit(120_000))
        {
            try { p.Kill(); } catch (InvalidOperationException) { }
            Fail("ffmpeg 가 2분 안에 끝나지 않음");
            p.Dispose();
            return false;
        }
        p.WaitForExit();   // 표준 오류 비동기 읽기까지 끝나게
        var code = p.ExitCode;
        p.Dispose();
        if (code != 0)
        {
            Fail($"ffmpeg 종료 코드 {code}");
            return false;
        }
        if (_failed) return false;

        if (tape is { Voices: > 0 } && MuxAudio(tape, fromTick)) return true;
        File.Move(VideoPart, _full, overwrite: true);
        return true;
    }

    private bool MuxAudio(AudioTape tape, long fromTick)
    {
        var warnings = new List<string>();
        var seconds = Frames / (double)fps;
        int mixed;
        float peak;
        try { (mixed, peak) = tape.Render(fromTick, seconds, AudioPart, warnings); }
        catch (IOException e)
        {
            log.Warn($"RECORD 소리 WAV 를 못 씀 — 화면만: {e.Message}");
            return false;
        }
        foreach (var w in warnings.Take(5)) log.Warn($"RECORD 소리 파일 건너뜀: {w}");
        var (exit, tail) = Run(["-hide_banner", "-loglevel", "error", "-y", "-i", VideoPart, "-i", AudioPart,
            "-map", "0:v", "-map", "1:a", "-c:v", "copy", "-c:a", "aac", "-b:a", "192k", "-shortest", "-movflags", "+faststart", _full]);
        if (exit != 0)
        {
            log.Warn($"RECORD 소리 합치기 실패(종료 코드 {exit}) — 화면만: {tail}");
            TryDelete(AudioPart);
            return false;
        }
        TryDelete(VideoPart);
        TryDelete(AudioPart);
        log.Info(string.Create(CultureInfo.InvariantCulture, $"RECORD audio voices={tape.Voices} mixed={mixed} skipped_files={warnings.Count} peak_db={20f * MathF.Log10(MathF.Max(peak, 1e-6f)):0.00}"));
        return true;
    }

    private static (int Exit, string Tail) Run(IEnumerable<string> args)
    {
        var psi = new ProcessStartInfo(Exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        var err = p.StandardError.ReadToEndAsync();
        _ = p.StandardOutput.ReadToEndAsync();
        if (!p.WaitForExit(120_000))
        {
            try { p.Kill(); } catch (InvalidOperationException) { }
            return (-1, "2분 안에 끝나지 않음");
        }
        p.WaitForExit();
        var text = err.Result.Trim();
        return (p.ExitCode, text.Length > 400 ? text[^400..] : text);
    }

    private static void TryDelete(string file)
    {
        try { File.Delete(file); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private bool Start(int w, int h)
    {
        if (w <= 0 || h <= 0)
        {
            Fail($"백 버퍼 크기 {w}x{h}");
            return false;
        }
        var exe = Exe;
        if (Path.GetDirectoryName(_full) is { Length: > 0 } dir) Directory.CreateDirectory(dir);
        var psi = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
        };
        foreach (var a in (string[])[
            "-hide_banner", "-loglevel", "error", "-y",
            "-f", "rawvideo", "-pix_fmt", "rgba", "-s", $"{w}x{h}", "-r", fps.ToString(CultureInfo.InvariantCulture), "-i", "-",
            "-vf", "scale=trunc(iw/2)*2:trunc(ih/2)*2",
            "-c:v", "libx264", "-preset", "medium", "-crf", Crf.ToString(CultureInfo.InvariantCulture),
            "-pix_fmt", "yuv420p", "-movflags", "+faststart", VideoPart])
            psi.ArgumentList.Add(a);
        try
        {
            var p = Process.Start(psi) ?? throw new InvalidOperationException("Process.Start 가 null");
            p.ErrorDataReceived += (_, e) =>
            {
                if (e.Data is not { Length: > 0 } line) return;
                lock (_errTail)
                {
                    _errTail.Enqueue(line);
                    while (_errTail.Count > 8) _errTail.Dequeue();
                }
            };
            p.BeginErrorReadLine();
            p.OutputDataReceived += (_, _) => { };
            p.BeginOutputReadLine();
            _ffmpeg = p;
            _stdin = p.StandardInput.BaseStream;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Fail($"ffmpeg 를 못 띄움('{exe}' — 환경 변수 DDR_FFMPEG 에 실행 파일 경로를 주거나 PATH 에 둔다): {e.Message}");
            return false;
        }
        (_width, _height) = (w, h);
        _pixels = new Color[w * h];
        log.Info($"RECORD start path=\"{_full}\" size={w}x{h} fps={fps} ffmpeg=\"{exe}\" audio={(AudioTape.Active is null ? 0 : 1)}");
        return true;
    }

    private void Fail(string message)
    {
        if (_failed) return;
        _failed = true;
        string tail;
        lock (_errTail) tail = string.Join(" | ", _errTail);
        log.Error($"RECORD path=\"{path}\" 실패: {message}{(tail.Length > 0 ? " — ffmpeg: " + tail : "")}");
    }

    public void Dispose()
    {
        if (_ffmpeg is null) return;
        Finish();   // 중간에 끝나도(창 닫힘) 그때까지 찍은 화면은 파일로(소리 없이)
    }
}
