using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using DiabloDefenceRemastered.Core.Dev;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 한 프레임을 그리는 데 GPU 가 쓴 시간(단계별 포함)과 그래픽 메모리. 그리는 사이사이에 시각을 찍게 시켜 두고 몇 프레임 뒤에 읽으므로 GPU 를 기다리지 않는다.
/// 드라이버가 지원하지 않는 값은 null(메모리는 NVIDIA 만).
/// </summary>
public sealed class GpuProbe
{
    private const int Timestamp = 0x8E28, Result = 0x8866, Available = 0x8867, DedicatedKb = 0x9047, FreeKb = 0x9049;
    /// <summary>결과를 기다리는 프레임 수와 한 프레임에 찍는 시각 수. 넘친 단계의 시간은 다음 단계에 붙는다.</summary>
    private const int Ring = 6, Marks = 64;
    /// <summary>끊긴 장 앞에서 함께 살피는 장 수. 화면 표시는 몇 장 앞의 GPU 가 늦어도 밀린다.</summary>
    private const int Before = 3;

    [DllImport("SDL2.dll", CallingConvention = CallingConvention.Cdecl)] private static extern nint SDL_GL_GetProcAddress([MarshalAs(UnmanagedType.LPStr)] string name);
    [DllImport("SDL2.dll", CallingConvention = CallingConvention.Cdecl)] private static extern int SDL_GL_ExtensionSupported([MarshalAs(UnmanagedType.LPStr)] string name);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate void GenQueries(int count, uint[] ids);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate void QueryCounter(uint id, int target);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate void GetQueryInt(uint id, int name, out int value);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate void GetQueryLong(uint id, int name, out ulong value);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate void GetInteger(int name, out int value);

    /// <summary>한 프레임에 찍은 시각과 그 프레임의 결과.</summary>
    private sealed class Slot
    {
        public readonly uint[] Ids = new uint[Marks];
        public readonly DrawStage[] Stages = new DrawStage[Marks];
        public readonly long[] Cpu = new long[Marks];
        public int Count;
        public string? Pending;
        public float? Total;
        public readonly float[] GpuMs = new float[DrawStages.Count], CpuMs = new float[DrawStages.Count];
    }

    private readonly Slot[] _slots = [.. Enumerable.Range(0, Ring).Select(_ => new Slot())];
    private readonly IAppLog _log;
    private QueryCounter? _mark;
    private GetQueryInt? _ready;
    private GetQueryLong? _read;
    private GetInteger? _integer;
    private int _at;

    /// <summary>가장 최근에 끝난 프레임의 GPU 시간(ms). 이번에 새로 읽은 것이 없으면 null.</summary>
    public float? FrameMs { get; private set; }

    /// <summary><see cref="FrameMs"/> 를 단계로 나눈 것(<see cref="DrawStage"/> 차례). 새로 읽은 것이 없으면 비어 있다.</summary>
    public ReadOnlySpan<float> StageMs => FrameMs is null ? default : _slots[_at].GpuMs;

    /// <summary>그래픽 메모리 사용량·전체(MB). 다른 프로그램이 쓰는 몫까지 들어 있다.</summary>
    public (int Used, int Total)? Memory
    {
        get
        {
            if (_integer is null) return null;
            _integer(DedicatedKb, out var total);
            _integer(FreeKb, out var free);
            return total > 0 ? ((total - free) / 1024, total / 1024) : null;
        }
    }

    public GpuProbe(IAppLog log)
    {
        _log = log;
        try
        {
            if (Find<GenQueries>("glGenQueries") is { } make && Find<QueryCounter>("glQueryCounter") is { } mark &&
                Find<GetQueryInt>("glGetQueryObjectiv") is { } ready && Find<GetQueryLong>("glGetQueryObjectui64v") is { } read)
            {
                foreach (var slot in _slots) make(Marks, slot.Ids);
                (_mark, _ready, _read) = (mark, ready, read);
            }
            if (SDL_GL_ExtensionSupported("GL_NVX_gpu_memory_info") != 0) _integer = Find<GetInteger>("glGetIntegerv");
            log.Info($"GPU timer={(_mark is null ? "off" : "on")} vram={(Memory is { } m ? $"{m.Total}MB" : "off")}");
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            log.Info($"GPU timer=off vram=off reason=\"{e.Message}\"");
        }
    }

    private static T? Find<T>(string name) where T : Delegate => SDL_GL_GetProcAddress(name) is not 0 and var at ? Marshal.GetDelegateForFunctionPointer<T>(at) : null;

    public void Begin()
    {
        if (_mark is null) return;
        _at = (_at + 1) % Ring;
        var slot = _slots[_at];
        FrameMs = slot.Total = Read(slot);
        if (slot.Pending is { } line)
        {
            _log.Info(line + Detail());
            slot.Pending = null;
        }
        slot.Count = 0;
        Stamp(slot, DrawStage.Setup);
    }

    /// <summary>앞의 표시부터 여기까지가 <paramref name="stage"/> 였다. 묶어 그리는 배치는 닫은 뒤에 부른다.</summary>
    public void Mark(DrawStage stage)
    {
        if (_mark is null) return;
        var slot = _slots[_at];
        if (slot.Count is > 0 and < Marks - 1) Stamp(slot, stage);
    }

    public void End()
    {
        if (_mark is null) return;
        var slot = _slots[_at];
        if (slot.Count > 0) Stamp(slot, DrawStage.Hud);
    }

    private void Stamp(Slot slot, DrawStage stage)
    {
        int i = slot.Count++;
        (slot.Stages[i], slot.Cpu[i]) = (stage, Stopwatch.GetTimestamp());
        _mark!(slot.Ids[i], Timestamp);
    }

    private float? Read(Slot slot)
    {
        if (slot.Count < 2) return null;
        _ready!(slot.Ids[slot.Count - 1], Available, out var done);
        if (done == 0) return null;
        Array.Clear(slot.GpuMs);
        Array.Clear(slot.CpuMs);
        _read!(slot.Ids[0], Result, out var first);
        ulong last = first;
        for (int i = 1; i < slot.Count; i++)
        {
            _read(slot.Ids[i], Result, out var now);
            slot.GpuMs[(int)slot.Stages[i]] += (now - last) / 1e6f;
            slot.CpuMs[(int)slot.Stages[i]] += (float)Stopwatch.GetElapsedTime(slot.Cpu[i - 1], slot.Cpu[i]).TotalMilliseconds;
            last = now;
        }
        return (last - first) / 1e6f;
    }

    /// <summary>이번 장의 GPU 시간이 돌아올 때 적는다. 이미 읽힌 FrameMs는 여섯 장 전의 값이다.</summary>
    public void LogWithFrameTime(string line)
    {
        if (_mark is null) _log.Info($"{line} gpu_ms=-");
        else _slots[_at].Pending = line;
    }

    // 끊긴 장과, 그 앞에서 GPU 가 더 오래 걸린 장이 있으면 그 장까지 오래 걸린 단계를 적는다.
    private string Detail()
    {
        var own = _slots[_at];
        if (own.Total is not { } total) return " gpu_ms=-";
        var text = string.Create(CultureInfo.InvariantCulture, $" gpu_ms={total:0.0} gpu_top={Top(own.GpuMs)} cpu_top={Top(own.CpuMs)}");
        int back = 0;
        for (int i = 1; i <= Before; i++)
            if (_slots[(_at - i + Ring) % Ring].Total is { } ms && ms > (_slots[(_at - back + Ring) % Ring].Total ?? 0)) back = i;
        if (back == 0) return text;
        var slow = _slots[(_at - back + Ring) % Ring];
        return text + string.Create(CultureInfo.InvariantCulture, $" before={back} before_gpu_ms={slow.Total:0.0} before_gpu_top={Top(slow.GpuMs)}");

        static string Top(float[] ms) => DrawStages.Format(ms, 4, .1f, ":", ",");
    }

    /// <summary>방을 떠날 때는 결과를 기다리지 않는다.</summary>
    public void FlushLogs()
    {
        for (var i = 1; i <= Ring; i++)
        {
            var slot = _slots[(_at + i) % Ring];
            if (slot.Pending is not { } line) continue;
            _log.Info($"{line} gpu_ms=-");
            slot.Pending = null;
        }
    }
}
