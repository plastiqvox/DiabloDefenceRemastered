using System.Runtime.InteropServices;
using Microsoft.Xna.Framework.Audio;

namespace DiabloDefenceRemastered.Audio;

/// <summary>
/// 시험 실행의 소리를 사용자가 쓰는 스피커가 아닌 장치로 보낸다(<c>--sound-device 이름</c>, 2026-12-29).
/// MonoGame 은 늘 기본 장치를 열므로, 아무것도 틀기 전에 OpenAL Soft 의 <c>alcReopenDeviceSOFT</c> 로 옮긴다. 옮기지 못하면 소리를 내지 않는다.
/// </summary>
internal static class OutputDevice
{
    private const int AllDevices = 0x1013;   // ALC_ALL_DEVICES_SPECIFIER

    /// <summary>켜진 출력 장치 가운데 이름에 <paramref name="name"/> 이 든 것이 있다. OpenAL 이 드라이버를 고르기 전에 물어야 해서 Windows 에 직접 묻는다(이름은 31자까지만 준다).</summary>
    public static bool Exists(string name)
    {
        if (!OperatingSystem.IsWindows()) return false;
        for (uint i = 0; i < waveOutGetNumDevs(); i++)
            if (waveOutGetDevCaps(i, out var caps, (uint)Marshal.SizeOf<Caps>()) == 0 && caps.Name.Contains(name, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    public static bool Switch(string name, IAppLog log)
    {
        try
        {
            SoundEffect.Initialize();
            var device = alcGetContextsDevice(alcGetCurrentContext());
            var reopen = alcGetProcAddress(device, "alcReopenDeviceSOFT");
            var found = Names().FirstOrDefault(n => n.Contains(name, StringComparison.OrdinalIgnoreCase));
            if (found is not null && reopen != IntPtr.Zero && Marshal.GetDelegateForFunctionPointer<ReopenDevice>(reopen)(device, Marshal.StringToCoTaskMemUTF8(found), [0]) != 0)
            {
                log.Info($"AUDIO output=\"{found}\"");
                return true;
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException or NoAudioHardwareException)
        {
        }
        log.Warn($"AUDIO output=\"{name}\" 로 옮기지 못했다 — 무음으로 계속");
        return false;
    }

    // 이름마다 0 으로 끝나고, 빈 이름이 끝이다.
    private static IEnumerable<string> Names()
    {
        for (var at = alcGetString(IntPtr.Zero, AllDevices); at != IntPtr.Zero && Marshal.ReadByte(at) != 0;)
        {
            yield return Marshal.PtrToStringUTF8(at)!;
            while (Marshal.ReadByte(at) != 0) at++;
            at++;
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Caps
    {
        public ushort Maker, Product;
        public uint Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        public uint Formats;
        public ushort Channels, Reserved;
        public uint Support;
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate byte ReopenDevice(IntPtr device, IntPtr name, int[] attributes);

    [DllImport("winmm")]
    private static extern uint waveOutGetNumDevs();

    [DllImport("winmm", EntryPoint = "waveOutGetDevCapsW", CharSet = CharSet.Unicode)]
    private static extern uint waveOutGetDevCaps(nuint id, out Caps caps, uint size);

    [DllImport("openal", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr alcGetCurrentContext();

    [DllImport("openal", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr alcGetContextsDevice(IntPtr context);

    [DllImport("openal", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
    private static extern IntPtr alcGetProcAddress(IntPtr device, string name);

    [DllImport("openal", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr alcGetString(IntPtr device, int name);
}
