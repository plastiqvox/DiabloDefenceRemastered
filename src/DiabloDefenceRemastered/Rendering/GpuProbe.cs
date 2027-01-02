using System.Runtime.InteropServices;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 한 프레임을 그리는 데 GPU 가 쓴 시간과 그래픽 메모리. 그리기 앞뒤에 시각을 찍게 시켜 두고 몇 프레임 뒤에 읽으므로 GPU 를 기다리지 않는다.
/// 드라이버가 지원하지 않는 값은 null(메모리는 NVIDIA 만).
/// </summary>
public sealed class GpuProbe
{
    private const int Timestamp = 0x8E28, Result = 0x8866, Available = 0x8867, DedicatedKb = 0x9047, FreeKb = 0x9049, Ring = 6;

    [DllImport("SDL2.dll", CallingConvention = CallingConvention.Cdecl)] private static extern nint SDL_GL_GetProcAddress([MarshalAs(UnmanagedType.LPStr)] string name);
    [DllImport("SDL2.dll", CallingConvention = CallingConvention.Cdecl)] private static extern int SDL_GL_ExtensionSupported([MarshalAs(UnmanagedType.LPStr)] string name);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate void GenQueries(int count, uint[] ids);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate void QueryCounter(uint id, int target);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate void GetQueryInt(uint id, int name, out int value);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate void GetQueryLong(uint id, int name, out ulong value);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate void GetInteger(int name, out int value);

    private readonly uint[] _ids = new uint[Ring * 2];
    private readonly bool[] _asked = new bool[Ring];
    private readonly string?[] _pending = new string?[Ring];
    private readonly IAppLog _log;
    private QueryCounter? _mark;
    private GetQueryInt? _ready;
    private GetQueryLong? _read;
    private GetInteger? _integer;
    private int _at;

    /// <summary>가장 최근에 끝난 프레임의 GPU 시간(ms). 이번에 새로 읽은 것이 없으면 null.</summary>
    public float? FrameMs { get; private set; }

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
                make(_ids.Length, _ids);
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
        FrameMs = null;
        if (_asked[_at])
        {
            _ready!(_ids[_at * 2 + 1], Available, out var done);
            if (done != 0)
            {
                _read!(_ids[_at * 2], Result, out var from);
                _read(_ids[_at * 2 + 1], Result, out var to);
                FrameMs = (to - from) / 1e6f;
            }
        }
        if (_pending[_at] is { } line)
        {
            _log.Info($"{line} gpu_ms={FrameMs?.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) ?? "-"}");
            _pending[_at] = null;
        }
        _mark(_ids[_at * 2], Timestamp);
    }

    /// <summary>이번 장의 GPU 시간이 돌아올 때 적는다. 이미 읽힌 FrameMs는 여섯 장 전의 값이다.</summary>
    public void LogWithFrameTime(string line)
    {
        if (_mark is null) _log.Info($"{line} gpu_ms=-");
        else _pending[_at] = line;
    }

    /// <summary>방을 떠날 때는 결과를 기다리지 않는다.</summary>
    public void FlushLogs()
    {
        for (var i = 1; i <= Ring; i++)
        {
            int slot = (_at + i) % Ring;
            if (_pending[slot] is not { } line) continue;
            _log.Info($"{line} gpu_ms=-");
            _pending[slot] = null;
        }
    }

    public void End()
    {
        if (_mark is null) return;
        _mark(_ids[_at * 2 + 1], Timestamp);
        _asked[_at] = true;
    }
}
