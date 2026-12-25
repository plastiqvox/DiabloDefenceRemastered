using System.Runtime.InteropServices;
using Microsoft.Xna.Framework.Audio;

namespace DiabloDefenceRemastered.Audio;

/// <summary>
/// 최종 출력 리미터(2026-12-22). MonoGame 이 연 OpenAL 장치는 Float32 로 내보내는데, OpenAL Soft 는 이 형식에서 리미터를 기본으로 끈다
/// (한계를 넘은 합이 그대로 장치로 간다). 효과음·음악을 모두 합친 뒤의 신호를 막아야 하므로 인스턴스 음량이 아니라 장치에서 켠다.
/// </summary>
internal static class OutputLimiter
{
    private const string Extension = "ALC_SOFT_output_limiter";
    private const int LimiterAttribute = 0x199A;   // ALC_OUTPUT_LIMITER_SOFT

    /// <summary>켜졌으면 참. 못 켜도 소리는 그대로 난다. 소리를 틀기 전에 부른다(장치를 한 번 다시 맞춘다).</summary>
    public static bool Enable(IAppLog log)
    {
        var reason = "";
        try
        {
            SoundEffect.Initialize();   // MonoGame 은 첫 소리를 만들 때에야 장치를 연다
            var context = alcGetCurrentContext();
            var device = context == IntPtr.Zero ? IntPtr.Zero : alcGetContextsDevice(context);
            if (device == IntPtr.Zero) reason = "장치 없음";
            else if (alcIsExtensionPresent(device, Extension) == 0 || alcGetProcAddress(device, "alcResetDeviceSOFT") is var reset && reset == IntPtr.Zero)
                reason = $"{Extension} 없음";
            else
            {
                Marshal.GetDelegateForFunctionPointer<ResetDevice>(reset)(device, [LimiterAttribute, 1, 0]);
                var value = new int[1];
                alcGetIntegerv(device, LimiterAttribute, 1, value);
                if (value[0] == 1)
                {
                    log.Info("AUDIO limiter=on");
                    return true;
                }
                reason = "장치가 켜지 않음";
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException or NoAudioHardwareException)
        {
            reason = ex.GetType().Name;
        }
        log.Warn($"AUDIO limiter=off reason=\"{reason}\" — 소리가 많이 겹치면 출력이 넘칠 수 있다");
        return false;
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate byte ResetDevice(IntPtr device, int[] attributes);

    [DllImport("openal", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr alcGetCurrentContext();

    [DllImport("openal", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr alcGetContextsDevice(IntPtr context);

    [DllImport("openal", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
    private static extern byte alcIsExtensionPresent(IntPtr device, string name);

    [DllImport("openal", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
    private static extern IntPtr alcGetProcAddress(IntPtr device, string name);

    [DllImport("openal", CallingConvention = CallingConvention.Cdecl)]
    private static extern void alcGetIntegerv(IntPtr device, int name, int size, int[] values);
}
