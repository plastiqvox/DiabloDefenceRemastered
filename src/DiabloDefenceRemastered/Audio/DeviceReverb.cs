using System.Runtime.InteropServices;
using DiabloDefenceRemastered.Core.Audio;
using Microsoft.Xna.Framework.Audio;

namespace DiabloDefenceRemastered.Audio;

/// <summary>
/// 방 잔향(2026-12-22 사용자 승인). OpenAL 의 잔향 하나를 방 안의 모든 단발음이 나눠 쓴다. 소리마다 보내는 양만 다르므로 겹쳐도 비용이 늘지 않고,
/// 직접음은 건드리지 않는다. MonoGame 은 소리마다 보내는 양을 정하는 길이 없어 소스에 직접 건다(<see cref="DeviceSource"/>).
/// 못 만들면 잔향만 빠지고 나머지 소리는 그대로 난다.
/// </summary>
internal sealed class DeviceReverb : IDisposable
{
    private const int EffectType = 0x8001, EaxReverb = 0x8000;
    private const int Density = 0x0001, Diffusion = 0x0002, Gain = 0x0003, GainHf = 0x0004, GainLf = 0x0005, DecayTime = 0x0006, DecayHfRatio = 0x0007,
        ReflectionsGain = 0x0009, LateGain = 0x000C, LateDelay = 0x000D;
    private const int SlotEffect = 0x0001;
    private const int FilterType = 0x8001, LowPass = 0x0001, LowPassGain = 0x0001;
    private const int AuxiliarySend = 0x20006;

    private readonly IAppLog _log;
    private readonly uint[] _effect = new uint[1], _slot = new uint[1], _filter = new uint[1];
    private float _decay;
    private bool _failed;

    private DeviceReverb(ReverbDef rules, IAppLog log)
    {
        _log = log;
        alGetError();
        Load<Generate>("alGenEffects")(1, _effect);
        Load<Generate>("alGenAuxiliaryEffectSlots")(1, _slot);
        Load<Generate>("alGenFilters")(1, _filter);
        _effectf = Load<SetFloat>("alEffectf");
        _sloti = Load<SetInt>("alAuxiliaryEffectSloti");
        _filterf = Load<SetFloat>("alFilterf");
        Load<SetInt>("alEffecti")(_effect[0], EffectType, EaxReverb);
        Load<SetInt>("alFilteri")(_filter[0], FilterType, LowPass);
        _effectf(_effect[0], Density, 1f);
        _effectf(_effect[0], Diffusion, 1f);
        _effectf(_effect[0], Gain, rules.Level);
        _effectf(_effect[0], GainHf, ReverbTail.HighGain);
        _effectf(_effect[0], GainLf, 1f);
        _effectf(_effect[0], DecayHfRatio, rules.HighDecay);
        _effectf(_effect[0], ReflectionsGain, 0f);   // 짧은 반사는 RoomAcoustics 가 소리마다 섞어 둔다
        _effectf(_effect[0], LateGain, 1f);
        _effectf(_effect[0], LateDelay, ReverbTail.Delay);
    }

    /// <summary>장치가 잔향을 지원하지 않으면 null.</summary>
    public static DeviceReverb? Create(ReverbDef rules, IAppLog log)
    {
        if (rules.Level <= 0f) return null;
        var reason = "";
        try
        {
            var reverb = new DeviceReverb(rules, log);
            reverb.SetDecay(rules.Decay);
            if (alGetError() is var error && error == 0)
            {
                log.Info("AUDIO reverb=on");
                return reverb;
            }
            reason = $"0x{error:X}";
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            reason = ex.GetType().Name;
        }
        log.Warn($"AUDIO reverb=off reason=\"{reason}\" — 방 울림 없이 계속");
        return null;
    }

    /// <summary>울림 길이(초). 바뀔 때 OpenAL 이 앞 울림과 이어 준다.</summary>
    public void SetDecay(float seconds)
    {
        if (_failed || MathF.Abs(seconds - _decay) < .01f) return;
        _decay = seconds;
        _effectf(_effect[0], DecayTime, Math.Clamp(seconds, .1f, 20f));
        _sloti(_slot[0], SlotEffect, (int)_effect[0]);
        Check();
    }

    /// <summary>재생 중인 소리가 잔향으로 보내는 양(0..1, 그 소리의 음량에 곱해진다). 멈추면 MonoGame 이 연결을 끊는다.</summary>
    public void Send(SoundEffectInstance instance, float amount)
    {
        if (_failed || !DeviceSource.TryGet(instance, out var source)) return;
        _filterf(_filter[0], LowPassGain, Math.Clamp(amount, 0f, 1f));
        alSource3i(source, AuxiliarySend, (int)_slot[0], 0, (int)_filter[0]);
        Check();
    }

    // 남긴 오류는 다음 MonoGame 호출이 예외로 던지므로 여기서 비운다
    private void Check()
    {
        if (alGetError() is not (var error and not 0)) return;
        _failed = true;
        _log.Warn($"AUDIO reverb=off reason=\"0x{error:X}\" — 방 울림 없이 계속");
    }

    /// <summary>소리를 모두 멈춘 뒤에 부른다.</summary>
    public void Dispose()
    {
        Load<Generate>("alDeleteAuxiliaryEffectSlots")(1, _slot);
        Load<Generate>("alDeleteEffects")(1, _effect);
        Load<Generate>("alDeleteFilters")(1, _filter);
        alGetError();
    }

    private readonly SetFloat _effectf, _filterf;
    private readonly SetInt _sloti;

    private static T Load<T>(string name) where T : Delegate =>
        alGetProcAddress(name) is var at && at != IntPtr.Zero ? Marshal.GetDelegateForFunctionPointer<T>(at) : throw new EntryPointNotFoundException(name);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Generate(int count, uint[] ids);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void SetInt(uint id, int name, int value);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void SetFloat(uint id, int name, float value);

    [DllImport("openal", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
    private static extern IntPtr alGetProcAddress(string name);

    [DllImport("openal", CallingConvention = CallingConvention.Cdecl)]
    private static extern int alGetError();

    [DllImport("openal", CallingConvention = CallingConvention.Cdecl)]
    private static extern void alSource3i(uint source, int name, int x, int y, int z);
}
