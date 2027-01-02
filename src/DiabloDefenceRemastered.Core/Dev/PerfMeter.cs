using System.Diagnostics;
using System.Globalization;

namespace DiabloDefenceRemastered.Core.Dev;

/// <summary>한 번에 읽은 기계 부하. 읽지 못한 값은 null. <paramref name="CpuSeconds"/> = 게임이 지금까지 쓴 CPU 시간(모든 코어 합), 그래픽 메모리는 다른 프로그램 몫까지 든 MB.</summary>
public readonly record struct MachineLoad(double? CpuSeconds = null, int? VramUsed = null, int? VramTotal = null);

/// <summary>
/// 실제로 그린 프레임으로 재는 성능. 게임 속도와 무관하다. 반 초마다 화면에 띄울 글(<see cref="Lines"/>)을 새로 쓰고, 방마다 기록(<see cref="Room"/>)을 모은다.
/// </summary>
public sealed class PerfMeter(int cores)
{
    private const double Window = 0.5;
    /// <summary>이보다 긴 장은 눈에 멈칫으로 보인다(ms).</summary>
    public const double HitchMs = 33;
    /// <summary>이보다 오래 그리지 않았으면 로딩이나 창 숨김이다(초).</summary>
    private const double Away = 1;

    private long? _last, _start;
    private bool _counted;
    private int _frames, _gpuFrames;
    private double _gpuSum;
    private double? _cpuSeconds;
    private readonly float[] _stageSum = new float[DrawStages.Count];

    public IReadOnlyList<string> Lines { get; private set; } = ["FPS --"];
    /// <summary>지난 반 초 동안 한 장에서 단계마다 쓴 GPU 시간(ms, <see cref="DrawStage"/> 차례). 아직 모르면 비어 있다.</summary>
    public IReadOnlyList<float> Stages { get; private set; } = [];
    public PerfRoom Room { get; private set; } = new();
    /// <summary>상세 기록이 필요한 이번 프레임의 길이(ms). 반 초 평균이 정상이어도 한 장이 오래 걸리면 남긴다.</summary>
    public double? HitchToLogMs { get; private set; }

    /// <summary>방이 바뀌었다. 지난 방의 기록을 돌려준다.</summary>
    public PerfRoom NextRoom()
    {
        var left = Room;
        Room = new();
        HitchToLogMs = null;
        _last = _start = null;
        return left;
    }

    /// <summary>프레임 하나. 첫 프레임은 재기 시작하는 자리다. <paramref name="counts"/> 가 거짓이면(창이 떠 멈춘 동안) 방 기록에는 넣지 않는다.</summary>
    /// <param name="stages"><paramref name="gpuMs"/> 를 단계로 나눈 것(<see cref="DrawStage"/> 차례). 모르면 비운다.</param>
    /// <returns>방 평균보다 크게 느려진 반 초였으면 참.</returns>
    public bool Frame(long now, float? gpuMs, Func<MachineLoad> read, bool counts = true, ReadOnlySpan<float> stages = default)
    {
        HitchToLogMs = null;
        var gap = _last is { } last ? Stopwatch.GetElapsedTime(last, now).TotalSeconds : 0;
        _last = now;
        // 캡처 파일 쓰기와 오버레이 그리기는 이 호출 뒤에 끝난다. 복귀 첫 간격에도 그 시간이 섞인다.
        bool resumed = counts && !_counted;
        _counted = counts;
        if (_start is not { } start || gap > Away || resumed)
        {
            (_start, _frames, _gpuFrames, _gpuSum, _cpuSeconds) = (now, 0, 0, 0, read().CpuSeconds);
            Array.Clear(_stageSum);
            return false;
        }
        _frames++;
        if (gpuMs is { } g) { _gpuFrames++; _gpuSum += g; }
        for (var i = 0; i < stages.Length; i++) _stageSum[i] += stages[i];
        if (counts && Room.Add(gap * 1000)) HitchToLogMs = gap * 1000;
        if (counts) Room.Add(stages);
        var seconds = Stopwatch.GetElapsedTime(start, now).TotalSeconds;
        if (seconds < Window) return false;

        var load = read();
        var fps = _frames / seconds;
        float? gpu = _gpuFrames > 0 ? (float)(_gpuSum / _gpuFrames) : null;
        double? cpu = load.CpuSeconds - _cpuSeconds is { } used ? Math.Clamp(used / (seconds * cores) * 100, 0, 100) : null;
        Lines =
        [
            string.Create(CultureInfo.InvariantCulture, $"FPS {fps:0} · CPU {Or(cpu, "0'%'")}"),
            $"GPU {Or(Busy(gpu, fps), "0'%'")} · {Or(gpu, "0.0'ms'")}",
            $"VRAM {Vram(load)}"
        ];
        Stages = gpu is null ? [] : [.. _stageSum.Select(ms => ms / _gpuFrames)];
        var dip = counts && Room.Window(seconds, fps, cpu, gpu, load);
        (_start, _frames, _gpuFrames, _gpuSum, _cpuSeconds) = (now, 0, 0, 0, load.CpuSeconds);
        Array.Clear(_stageSum);
        return dip;
    }

    /// <summary>GPU 가 일한 시간의 몫(%).</summary>
    internal static double? Busy(float? gpuMs, double fps) => gpuMs is { } ms ? Math.Min(100, ms * fps / 10) : null;

    internal static string Or(double? value, string format) => value is { } v ? v.ToString(format, CultureInfo.InvariantCulture) : "-";

    private static string Vram(MachineLoad l) => l is { VramUsed: { } used, VramTotal: > 0 and var total }
        ? string.Create(CultureInfo.InvariantCulture, $"{100.0 * used / total:0}% · {used / 1024.0:0.0}/{total / 1024.0:0.0}GB") : "-";
}

/// <summary>방 하나에서 그린 프레임의 기록. 들어선 직후 반 초는 방을 올리느라 늦으므로 뺀다.</summary>
public sealed class PerfRoom
{
    private const int StepsPerMs = 4, Steps = 1000;
    /// <summary>평균을 믿을 만큼 지난 뒤에만 느려졌다고 하고(초), 한 번 알리면 이만큼 쉰다(초).</summary>
    private const double Settled = 5, Quiet = 5;

    private readonly int[] _times = new int[Steps];   // 프레임 시간 분포(0.25ms 눈금, 끝 칸은 그보다 긴 것 모두)
    private double _warm, _cpuSum, _gpuSum, _cpuTime, _gpuTime, _quietUntil;
    private double _nextHitchLog;
    private MachineLoad _load;
    private readonly double[] _stageSum = new double[DrawStages.Count];
    private int _stageFrames;

    public int Frames { get; private set; }
    public double Seconds { get; private set; }
    public double WorstMs { get; private set; }
    public int Hitches { get; private set; }
    public double LastFps { get; private set; }
    public double? LastCpu { get; private set; }
    public float? LastGpuMs { get; private set; }

    public double Fps => Seconds > 0 ? Frames / Seconds : 0;

    /// <returns>33ms 넘은 장은 모두 센다. 낮은 프레임 제한 등으로 계속 느리면 상세 로그만 초당 한 번으로 줄인다.</returns>
    internal bool Add(double ms)
    {
        if (_warm < 500) { _warm += ms; return false; }
        Frames++;
        Seconds += ms / 1000;
        WorstMs = Math.Max(WorstMs, ms);
        _times[Math.Clamp((int)(ms * StepsPerMs), 0, Steps - 1)]++;
        if (ms <= PerfMeter.HitchMs) return false;
        Hitches++;
        if (Seconds < _nextHitchLog) return false;
        _nextHitchLog = Seconds + 1;
        return true;
    }

    internal void Add(ReadOnlySpan<float> stages)
    {
        if (Frames == 0 || stages.IsEmpty) return;   // 들어선 직후
        _stageFrames++;
        for (var i = 0; i < stages.Length; i++) _stageSum[i] += stages[i];
    }

    /// <summary>한 장에서 단계마다 쓴 GPU 시간의 방 평균을 오래 걸린 차례로(<see cref="DrawStages.Format"/>). 잰 것이 없으면 null.</summary>
    public string? Stages => _stageFrames == 0 ? null : DrawStages.Format([.. _stageSum.Select(ms => (float)(ms / _stageFrames))]);

    internal bool Window(double seconds, double fps, double? cpu, float? gpu, MachineLoad load)
    {
        (LastFps, LastCpu, LastGpuMs, _load) = (fps, cpu, gpu, load);
        if (Seconds <= 0) return false;   // 아직 방을 올린 직후
        if (cpu is { } c) { _cpuSum += c * seconds; _cpuTime += seconds; }
        if (gpu is { } g) { _gpuSum += g * seconds; _gpuTime += seconds; }
        // 60 을 넉넉히 넘는 방에서 조금 내려간 것은 보이지 않는다
        if (Seconds < Settled || Seconds < _quietUntil || fps >= 55 || fps >= Fps * .8) return false;
        _quietUntil = Seconds + Quiet;
        return true;
    }

    /// <summary>가장 느린 1% 프레임의 초당 프레임.</summary>
    public double Low
    {
        get
        {
            var left = Math.Max(1, Frames / 100);
            for (var i = Steps - 1; i > 0; i--)
                if ((left -= _times[i]) <= 0) return i == Steps - 1 ? 1000 / WorstMs : 1000.0 * StepsPerMs / (i + .5);
            return Fps;
        }
    }

    /// <summary><c>s=&lt;초&gt; fps=&lt;평균&gt; low=&lt;가장 느린 1%&gt; worst_ms=&lt;n&gt; hitches=&lt;33ms 를 넘은 장&gt; cpu=&lt;%|-&gt; gpu_ms=&lt;n|-&gt; gpu=&lt;%|-&gt; vram_mb=&lt;쓴 것&gt;/&lt;전체&gt;|-</c></summary>
    public override string ToString()
    {
        double? cpu = _cpuTime > 0 ? _cpuSum / _cpuTime : null, gpu = _gpuTime > 0 ? _gpuSum / _gpuTime : null;
        return string.Create(CultureInfo.InvariantCulture,
            $"s={Seconds:0} fps={Fps:0} low={Low:0} worst_ms={WorstMs:0} hitches={Hitches} cpu={PerfMeter.Or(cpu, "0")} gpu_ms={PerfMeter.Or(gpu, "0.0")} " +
            $"gpu={PerfMeter.Or(PerfMeter.Busy((float?)gpu, Fps), "0")} vram_mb={(_load is { VramUsed: { } used, VramTotal: { } total } ? $"{used}/{total}" : "-")}");
    }
}
