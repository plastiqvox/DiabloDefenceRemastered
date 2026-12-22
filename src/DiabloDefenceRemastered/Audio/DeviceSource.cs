using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.Xna.Framework.Audio;

namespace DiabloDefenceRemastered.Audio;

/// <summary>
/// 재생 중인 인스턴스의 OpenAL 소스. MonoGame 이 내주지 않는 설정(보간 방식·잔향)을 걸 때만 쓴다.
/// <para>
/// 보간(2026-12-22 사용자 "해골궁수가 활 쏠 때 딱딱소리"): OpenAL Soft 의 기본값(3차 곡선)은 22kHz 원작 효과음을 48kHz 로 늘리면서 11kHz 위에 원본에 없는 소리를 만든다
/// (활 당김 −21dB, 해골 피격 −29dB). 긴 Sinc 보간으로 바꾸면 −76dB 아래로 사라지고 원래 대역은 그대로다.
/// </para>
/// </summary>
internal static class DeviceSource
{
    private const int ResamplerCount = 0x1210, SourceResampler = 0x1212, ResamplerName = 0x1213;
    private const string Wanted = "23rd order Sinc";

    private static int _resampler = -1;

    /// <summary>보간 방식을 고른다. 없으면 장치 기본값을 그대로 쓴다.</summary>
    public static void Initialize(IAppLog log)
    {
        _resampler = -1;
        try
        {
            if (alGetProcAddress("alGetStringiSOFT") is var at && at != IntPtr.Zero)
            {
                var name = Marshal.GetDelegateForFunctionPointer<GetStringi>(at);
                for (int i = 0, n = alGetInteger(ResamplerCount); i < n && _resampler < 0; i++)
                    if (Marshal.PtrToStringUTF8(name(ResamplerName, i)) == Wanted) _resampler = i;
            }
            alGetError();
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
        }
        if (_resampler >= 0) log.Info($"AUDIO resampler=\"{Wanted}\"");
        else log.Warn("AUDIO resampler=default — 22kHz 효과음에 잡음 섞인 고음이 들릴 수 있다");
    }

    /// <summary>재생을 시작한 직후 부른다(소스는 재생할 때 정해진다).</summary>
    public static void Prepare(SoundEffectInstance instance)
    {
        if (_resampler < 0 || !TryGet(instance, out var source)) return;
        alSourcei(source, SourceResampler, _resampler);
        if (alGetError() != 0) _resampler = -1;   // 남긴 오류는 다음 MonoGame 호출이 예외로 던진다
    }

    public static bool TryGet(SoundEffectInstance instance, out uint source)
    {
        source = 0;
        try
        {
            if (!HasSource(instance)) return false;
            source = (uint)Source(instance);
            return true;
        }
        catch (MissingFieldException)
        {
            return false;
        }
    }

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "SourceId")]
    private static extern ref int Source(SoundEffectInstance instance);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "HasSourceId")]
    private static extern ref bool HasSource(SoundEffectInstance instance);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr GetStringi(int name, int index);

    [DllImport("openal", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
    private static extern IntPtr alGetProcAddress(string name);

    [DllImport("openal", CallingConvention = CallingConvention.Cdecl)]
    private static extern int alGetInteger(int name);

    [DllImport("openal", CallingConvention = CallingConvention.Cdecl)]
    private static extern int alGetError();

    [DllImport("openal", CallingConvention = CallingConvention.Cdecl)]
    private static extern void alSourcei(uint source, int name, int value);
}
