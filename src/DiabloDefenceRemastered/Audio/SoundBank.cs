using DiabloDefenceRemastered.Core.Audio;
using Microsoft.Xna.Framework.Audio;

namespace DiabloDefenceRemastered.Audio;

/// <summary>
/// 효과음 재생 (소유 WP8, 설계서 7.9 "재생"). <see cref="SoundPipeline"/> 이 고른 소리(<see cref="SoundPlay"/>)만 튼다 — 고르기·제한은 여기서 하지 않는다.
/// <list type="bullet">
/// <item>WAV 는 <see cref="SoundEffect.FromFile"/>(파이프라인 없음, 가져오기가 16비트 PCM 으로 바꿔 둠). 액트 시작 때 <see cref="Preload"/>, 빠진 것은 처음 쓸 때 읽는다.
/// 정의에 <c>start</c> 가 있으면 PCM 을 그만큼 잘라 따로 만든다(<see cref="Trimmed"/> — 파일·초마다 하나).</item>
/// <item>목소리 칸: 효과음 인스턴스 <c>voices</c> + 경보 여분 + 8 칸(고르기 수와 장치 상태가 어긋나도 새 소리를 받을 여유 — 고르기 결과와 무관) + 반복 소리 칸(소리 ID 마다 하나).
/// 칸이 실제로 아직 소리를 내고 있으면 그 칸만 건너뛴다(<see cref="SoundState"/> 는 재생에만 쓰고 고르기에 쓰지 않는다).</item>
/// <item>음량 = 설정(전체 × 효과음) × 분류 × 정의 × 거리 × 전투 상황, 높낮이 배율 → MonoGame 옥타브(log2), 좌우 −1..1.</item>
/// </list>
/// </summary>
public sealed class SoundBank : ISoundSink, IDisposable
{
    private const int SpareVoices = 8;

    private readonly string _root;
    private readonly AudioRulesDef _rules;
    private readonly IAppLog _log;
    private readonly Dictionary<string, SoundEffect?> _effects = new(StringComparer.Ordinal);
    private readonly Voice[] _voices;
    private readonly SortedDictionary<string, Loop> _loops = new(StringComparer.Ordinal);
    /// <summary>반복 소리 크기 배율(거리로 듣는 장판 반복 — <see cref="SetLoopGain"/>, 없으면 1).</summary>
    private readonly Dictionary<string, float> _loopGain = new(StringComparer.Ordinal);
    private float _master = 1f, _sfx = 1f;
    private bool _paused;
    private long _deviceBusy;

    public SoundBank(string assetRoot, AudioRulesDef rules, IAppLog log)
    {
        _root = assetRoot;
        _rules = rules;
        _log = log;
        _voices = new Voice[Math.Max(1, rules.Voices) + SoundMixer.AlertReserve + SpareVoices];
    }

    /// <summary>모든 칸이 실제로 아직 소리를 내고 있어 틀지 못한 수(고르기 수와 별개 — 로그용).</summary>
    public long DeviceBusy => _deviceBusy;

    /// <summary>파일들을 미리 읽는다(이미 읽은 것은 건너뜀).</summary>
    public void Preload(IEnumerable<string> files)
    {
        foreach (var f in files) Effect(f);
    }

    private float _monsters = 1f, _effectsGain = 1f, _dialogue = 1f;

    private float Volume(in Voice voice)
    {
        float gain = voice.Alert ? 1f : voice.Category switch
        {
            SoundRouter.BossVoiceCategory => _dialogue,
            "monster" or "monster_hit" => _monsters,
            "weapon_hit" or "weapon_fire" or "boss" => _effectsGain,
            _ => 1f,
        };
        return Math.Clamp(voice.Volume * gain * _master * _sfx, 0f, 1f);
    }

    public void SetCombatMix(float monsters, float effects, float dialogue)
    {
        if ((_monsters, _effectsGain, _dialogue) == (monsters, effects, dialogue)) return;
        (_monsters, _effectsGain, _dialogue) = (monsters, effects, dialogue);
        SetVolumes(_master, _sfx);
    }

    public void StopFuse(EntityId source)
    {
        foreach (var v in _voices)
            if (v.Fuse == source && v.Instance is { } instance)
            {
                AudioTape.Active?.Stop(instance);
                instance.Stop();
            }
    }

    public void StopDialogue()
    {
        foreach (var voice in _voices)
            if (voice.Category == SoundRouter.BossVoiceCategory && voice.Instance is { } previous)
            {
                AudioTape.Active?.Stop(previous);
                previous.Stop();
            }
    }

    public void Play(in SoundPlay play)
    {
        var effect = play.Def.Start > 0f || play.Tone != RoomTone.Dry
            ? Trimmed(play.File, play.Def.Start, play.Tone)
            : Effect(play.File);
        if (effect is null) return;
        var dialogue = play.Category == SoundRouter.BossVoiceCategory;
        if (dialogue) StopDialogue();
        var slot = FreeSlot();
        if (slot < 0)
        {
            _deviceBusy++;
            return;
        }
        try
        {
            var instance = effect.CreateInstance();
            var voice = new Voice(instance, play.Volume, play.Category, play.Def.Alert, play.Fuse);
            instance.Volume = Volume(voice);
            instance.Pan = Math.Clamp(play.Pan, -1f, 1f);
            instance.Pitch = PitchOctaves(play.Pitch);
            instance.Play();   // 일시정지 중에 고른 소리(메뉴 이동 등 UI)는 멈추지 않는다
            _voices[slot] = voice;
            AudioTape.Active?.Start(instance, Path.Combine(_root, play.File), play.Def.Start, instance.Volume, instance.Pan, instance.Pitch, looped: false, tone: play.Tone);
        }
        catch (Exception ex) when (ex is InstancePlayLimitException or NoAudioHardwareException)
        {
            _deviceBusy++;
        }
    }

    private int _loopVariant;

    public void StartLoop(SoundDef sound)
    {
        if (_loops.ContainsKey(sound.Id) || sound.Files.Count == 0) return;
        var file = sound.Files[sound.Files.Count == 1 ? 0 : _loopVariant++ % sound.Files.Count];
        if (Effect(file) is not { } effect) return;   // 못 읽으면 Effect 가 경고
        _log.Info($"AUDIO loop start={sound.Id}");   // 2026-12-02 — 장판 반복이 켜졌는지 로그로 확인(파이어 월 불 타는 소리)
        var volume = CategoryVolume(sound.Category) * sound.Volume;
        try
        {
            var instance = effect.CreateInstance();
            instance.IsLooped = true;
            instance.Volume = Math.Clamp(volume * LoopGain(sound.Id) * _master * _sfx, 0f, 1f);
            instance.Play();
            if (_paused) instance.Pause();
            _loops[sound.Id] = new Loop(instance, volume);
            AudioTape.Active?.Start(instance, Path.Combine(_root, file), 0f, instance.Volume, 0f, 0f, looped: true);
        }
        catch (Exception ex) when (ex is InstancePlayLimitException or NoAudioHardwareException)
        {
            _deviceBusy++;
        }
    }

    public void SetLoopGain(SoundDef sound, float gain)
    {
        gain = Math.Clamp(gain, 0f, 1f);
        _loopGain[sound.Id] = gain;
        if (!_loops.TryGetValue(sound.Id, out var loop)) return;
        loop.Instance.Volume = Math.Clamp(loop.Volume * gain * _master * _sfx, 0f, 1f);
        AudioTape.Active?.Volume(loop.Instance, loop.Instance.Volume);
    }

    private float LoopGain(string id) => _loopGain.TryGetValue(id, out var g) ? g : 1f;

    public void StopLoop(SoundDef sound)
    {
        _loopGain.Remove(sound.Id);
        if (!_loops.Remove(sound.Id, out var loop)) return;
        AudioTape.Active?.Stop(loop.Instance);
        loop.Instance.Stop();
        loop.Instance.Dispose();
    }

    /// <summary>일시정지 오버레이(기획 12.3): 효과음 인스턴스를 멈췄다가 되돌린다.</summary>
    public void SetPaused(bool paused)
    {
        if (_paused == paused) return;
        _paused = paused;
        foreach (var v in _voices)
            if (v.Instance is { IsDisposed: false } i) Toggle(i, paused);
        foreach (var l in _loops.Values) Toggle(l.Instance, paused);
    }

    public void SetVolumes(float master, float sfx)
    {
        _master = master;
        _sfx = sfx;
        foreach (var v in _voices)
            if (v.Instance is { IsDisposed: false } i)
            {
                i.Volume = Volume(v);
                AudioTape.Active?.Volume(i, i.Volume);
            }
        foreach (var (id, l) in _loops)
        {
            l.Instance.Volume = Math.Clamp(l.Volume * LoopGain(id) * _master * _sfx, 0f, 1f);
            AudioTape.Active?.Volume(l.Instance, l.Instance.Volume);
        }
    }

    /// <summary>앱 틱마다: 다 난 인스턴스를 놓아 칸을 비운다.</summary>
    public void Update()
    {
        for (var i = 0; i < _voices.Length; i++)
        {
            if (_voices[i].Instance is not { } inst || inst.State != SoundState.Stopped) continue;
            inst.Dispose();
            _voices[i] = default;
        }
    }

    public void Dispose()
    {
        for (var i = 0; i < _voices.Length; i++)
        {
            _voices[i].Instance?.Dispose();
            _voices[i] = default;
        }
        foreach (var l in _loops.Values) l.Instance.Dispose();
        _loops.Clear();
        foreach (var e in _effects.Values) e?.Dispose();
        _effects.Clear();
        if (_deviceBusy > 0) _log.Info($"AUDIO device_busy={_deviceBusy}");
    }

    /// <summary>재생 배율(1 = 그대로) → MonoGame 높낮이(옥타브, −1..1).</summary>
    public static float PitchOctaves(float ratio) => ratio > 0f ? Math.Clamp(MathF.Log2(ratio), -1f, 1f) : 0f;

    private int FreeSlot()
    {
        for (var i = 0; i < _voices.Length; i++)
        {
            var inst = _voices[i].Instance;
            if (inst is null) return i;
            if (inst.State == SoundState.Stopped)
            {
                inst.Dispose();
                _voices[i] = default;
                return i;
            }
        }
        return -1;
    }

    private SoundEffect? Effect(string file)
    {
        if (_effects.TryGetValue(file, out var e)) return e;
        try
        {
            e = SoundEffect.FromFile(Path.Combine(_root, file));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or NotSupportedException or NoAudioHardwareException)
        {
            _log.Warn($"AUDIO 소리 파일을 읽지 못했다: {file} ({ex.Message})");
            e = null;
        }
        _effects[file] = e;
        return e;
    }

    /// <summary>앞 <paramref name="start"/> 초를 잘라 낸 소리(16비트 PCM WAV 의 data 덩어리를 블록 단위로 자름). 못 읽으면 null(경고 한 번).</summary>
    private SoundEffect? Trimmed(string file, float start, RoomTone tone)
    {
        var key = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{file}@{start}/{tone}");
        if (_effects.TryGetValue(key, out var e)) return e;
        try
        {
            e = WavTrim.Load(Path.Combine(_root, file), start, tone);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or NotSupportedException or NoAudioHardwareException or InvalidDataException)
        {
            _log.Warn($"AUDIO 소리 파일을 읽지 못했다: {file} start={start} ({ex.Message})");
            e = null;
        }
        _effects[key] = e;
        return e;
    }

    private float CategoryVolume(string category)
    {
        foreach (var c in _rules.Categories)
            if (string.Equals(c.Id, category, StringComparison.Ordinal)) return c.Volume;
        return 1f;
    }

    private static void Toggle(SoundEffectInstance i, bool pause)
    {
        if (pause && i.State == SoundState.Playing) i.Pause();
        else if (!pause && i.State == SoundState.Paused) i.Resume();
    }

    private readonly record struct Voice(SoundEffectInstance? Instance, float Volume, string Category, bool Alert, EntityId Fuse);

    private readonly record struct Loop(SoundEffectInstance Instance, float Volume);
}
