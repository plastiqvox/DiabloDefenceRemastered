using DiabloDefenceRemastered.Core.Audio;
using Microsoft.Xna.Framework.Audio;

namespace DiabloDefenceRemastered.Audio;

/// <summary>
/// 효과음 재생 (소유 WP8, 설계서 7.9 "재생"). <see cref="SoundPipeline"/> 이 고른 소리(<see cref="SoundPlay"/>)만 튼다 — 고르기·제한은 여기서 하지 않는다.
/// <list type="bullet">
/// <item>WAV 는 <see cref="WavTrim"/> 이 다듬어 만든다(파이프라인 없음, 가져오기가 16비트 PCM 으로 바꿔 둠). 다듬는 방식마다 하나씩 담아 둔다. 액트 시작 때 <see cref="Preload"/>, 빠진 것은 처음 쓸 때 읽는다.</item>
/// <item>목소리 칸: 효과음 인스턴스 <c>voices</c> + 경보 여분 + 8 칸(고르기 수와 장치 상태가 어긋나도 새 소리를 받을 여유 — 고르기 결과와 무관) + 반복 소리 칸(소리 ID 마다 하나).
/// 칸이 실제로 아직 소리를 내고 있으면 그 칸만 건너뛴다(<see cref="SoundState"/> 는 재생에만 쓰고 고르기에 쓰지 않는다).</item>
/// <item>단발음은 재생 중에도 자리를 옮긴다(<see cref="Place"/>). 방 안에서 난 소리는 방 잔향으로도 보낸다(<see cref="DeviceReverb"/>). 반복음은 울림이 쌓여 뿌옇게 되므로 보내지 않는다.</item>
/// <item>음량 = 설정(전체 × 효과음, 말소리는 전체 × 대사) × 분류 × 정의 × 거리 × 전투 상황 × 합 조절(<see cref="MixBalance"/>), 높낮이 배율 → MonoGame 옥타브(log2), 좌우 −1..1.</item>
/// </list>
/// </summary>
public sealed class SoundBank : ISoundSink, IDisposable
{
    private const int SpareVoices = 8;
    /// <summary>반복 소리가 켜질 때 제 크기까지 커지는 틱(0.05초).</summary>
    private const float LoopRise = 3f;

    private readonly string _root;
    private readonly AudioRulesDef _rules;
    private readonly IAppLog _log;
    private readonly MixBalance _mix;
    private readonly Dictionary<(string File, float Start, RoomTone Tone, bool Soften, bool Loop, SoundEnvelope Envelope), Clip?> _effects = [];
    private readonly Voice[] _voices;
    private readonly Dictionary<string, Loop> _loops = new(StringComparer.Ordinal);
    /// <summary>끄는 중이라 잦아드는 반복 소리.</summary>
    private readonly List<Loop> _fading = [];
    /// <summary>반복 소리 크기 배율(거리로 듣는 장판 반복 — <see cref="SetLoopGain"/>, 없으면 1).</summary>
    private readonly Dictionary<string, float> _loopGain = new(StringComparer.Ordinal);
    /// <summary>반복 소리의 좌우(<see cref="SetLoopPan"/>).</summary>
    private readonly Dictionary<string, float> _loopPan = new(StringComparer.Ordinal);
    private readonly DeviceReverb? _reverb;
    private float _decay;
    private float _master = 1f, _sfx = 1f, _speech = 1f;
    private bool _paused;
    private long _deviceBusy;

    public SoundBank(string assetRoot, AudioRulesDef rules, MixBalance mix, IAppLog log)
    {
        _root = assetRoot;
        _rules = rules;
        _mix = mix;
        _log = log;
        _decay = rules.Reverb.Decay;
        DeviceSource.Initialize(log);
        _reverb = DeviceReverb.Create(rules.Reverb, log);
        _voices = new Voice[Math.Max(1, rules.Voices) + SoundMixer.AlertReserve + SpareVoices];
    }

    /// <summary>모든 칸이 실제로 아직 소리를 내고 있어 틀지 못한 수(고르기 수와 별개 — 로그용).</summary>
    public long DeviceBusy => _deviceBusy;

    /// <summary>소리들의 파일을 미리 읽는다(이미 읽은 것은 건너뜀).</summary>
    public void Preload(IEnumerable<SoundDef> sounds)
    {
        foreach (var s in sounds)
            foreach (var f in s.Files) Load(s, f);
    }

    private float _monsters = 1f, _effectsGain = 1f;
    private readonly SpeechDuck _duck = new();

    private float Volume(in Voice voice)
    {
        float gain = voice.Alert ? 1f : voice.Category switch
        {
            "monster" or "monster_hit" => _monsters,
            "weapon_hit" or "weapon_fire" => _effectsGain,
            _ => 1f,
        };
        gain *= _duck.Gain(voice.Category, voice.Alert);
        return Math.Clamp(voice.Volume * gain * _master * (voice.Spoken ? _speech : _sfx), 0f, 1f) * voice.Fade;
    }

    /// <summary>방이 바뀌었다. <paramref name="decay"/> = 그 방의 울림 길이(초).</summary>
    public void SetRoom(float decay)
    {
        _decay = decay;
        _reverb?.SetDecay(decay);
    }

    public void SetCombatMix(float monsters, float effects)
    {
        if ((_monsters, _effectsGain) == (monsters, effects)) return;
        (_monsters, _effectsGain) = (monsters, effects);
        ApplyVolumes();
    }

    public void StopFuse(EntityId source)
    {
        for (var i = 0; i < _voices.Length; i++)
            if (_voices[i].Fuse == source) StopVoice(i);
    }

    public void StopOneShot(int id)
    {
        for (var i = 0; i < _voices.Length; i++)
            if (_voices[i].Id == id) StopVoice(i);
    }

    // 파형 중간에서 끊으면 딱 소리가 나므로 짧게 잦아들게 한다. 멈춰 둔 소리는 다시 들리지 않게 바로 끊는다
    private void StopVoice(int index)
    {
        if (_voices[index].Instance is not { IsDisposed: false } instance) return;
        if (_paused) End(instance);
        else if (!_voices[index].Stopping) _voices[index] = _voices[index] with { Stopping = true };
    }

    private static void End(SoundEffectInstance instance)
    {
        AudioTape.Active?.Stop(instance);
        instance.Stop();
    }

    public void StopDialogue()
    {
        for (var i = 0; i < _voices.Length; i++)
            if (_voices[i].Category == SoundRouter.BossVoiceCategory) StopVoice(i);
    }

    public void Play(in SoundPlay play)
    {
        if (Load(play.Def, play.File, play.Tone) is not { } clip) return;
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
            var instance = clip.Effect.CreateInstance();
            var voice = new Voice(instance, play.Volume, play.Category, play.Def.Alert, play.Fuse,
                new LevelCursor(play.File, clip.Levels, play.Pitch, play.Pan, mono: clip.Mono), play.Def.Alert ? 0f : Yield(play.Category), play.Id, play.Def.Spoken, play.Def.Hush);
            instance.Volume = Volume(voice) * _mix.Gain(voice.Yield);
            instance.Pan = Math.Clamp(play.Pan, -1f, 1f);
            instance.Pitch = PitchOctaves(play.Pitch);
            instance.Play();   // 일시정지 중에 고른 소리(메뉴 이동 등 UI)는 멈추지 않는다
            DeviceSource.Prepare(instance);
            _voices[slot] = voice;
            AudioTape.Active?.Start(instance, Path.Combine(_root, play.File), play.Def.Start, instance.Volume, instance.Pan, instance.Pitch, looped: false, tone: play.Tone, shape: true, soften: play.Def.SoftenClicks, envelope: play.Def.Envelope);
            if (play.Send > 0f)
            {
                AudioTape.Active?.Room(_rules.Reverb, _decay);
                Send(instance, RoomAcoustics.Send(play.Send, play.Gain));
            }
        }
        catch (Exception ex) when (ex is InstancePlayLimitException or NoAudioHardwareException)
        {
            _deviceBusy++;
        }
    }

    public void Place(int id, float volume, float pan, float send)
    {
        for (var i = 0; i < _voices.Length; i++)
        {
            if (_voices[i].Id != id || _voices[i].Instance is not { IsDisposed: false } instance) continue;
            _voices[i] = _voices[i] with { Volume = volume };   // 음량은 뒤이은 합 조절이 함께 건다
            _voices[i].Levels.SetPan(pan);
            SetPan(instance, pan);
            if (send > 0f) Send(instance, send);
            return;
        }
    }

    private void Send(SoundEffectInstance instance, float amount)
    {
        _reverb?.Send(instance, amount);
        AudioTape.Active?.Send(instance, amount);
    }

    private static void SetPan(SoundEffectInstance instance, float pan)
    {
        pan = Math.Clamp(pan, -1f, 1f);
        if (MathF.Abs(instance.Pan - pan) < 1e-3f) return;
        instance.Pan = pan;
        AudioTape.Active?.Pan(instance, pan);
    }

    private int _loopVariant;

    public void StartLoop(SoundDef sound)
    {
        if (_loops.ContainsKey(sound.Id) || sound.Files.Count == 0) return;
        var file = sound.Files[sound.Files.Count == 1 ? 0 : _loopVariant++ % sound.Files.Count];
        if (Load(sound, file) is not { } clip) return;   // 못 읽으면 Load 가 경고
        _log.Info($"AUDIO loop start={sound.Id}");   // 2026-12-02 — 장판 반복이 켜졌는지 로그로 확인(파이어 월 불 타는 소리)
        var volume = CategoryVolume(sound.Category) * sound.Volume;
        try
        {
            var instance = clip.Effect.CreateInstance();
            var pan = _loopPan.GetValueOrDefault(sound.Id);
            // 반복음은 파형 중간에서 시작하므로 0 에서 키운다
            var loop = new Loop(instance, volume, new LevelCursor(file, clip.Levels, pan: pan, looped: true, mono: clip.Mono), Yield(sound.Category)) { Gain = LoopGain(sound.Id), Fade = 0f };
            instance.IsLooped = true;
            instance.Volume = Volume(loop) * _mix.Gain(loop.Yield);
            instance.Pan = pan;
            instance.Play();
            DeviceSource.Prepare(instance);
            if (_paused) instance.Pause();
            _loops[sound.Id] = loop;
            AudioTape.Active?.Start(instance, Path.Combine(_root, file), 0f, instance.Volume, pan, 0f, looped: true, shape: true, soften: sound.SoftenClicks);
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
        loop.Gain = gain;
        Set(loop.Instance, Volume(loop) * _mix.Gain(loop.Yield));
    }

    public void SetLoopPan(SoundDef sound, float pan)
    {
        _loopPan[sound.Id] = pan;
        if (!_loops.TryGetValue(sound.Id, out var loop)) return;
        loop.Levels.SetPan(pan);
        SetPan(loop.Instance, pan);
    }

    private float LoopGain(string id) => _loopGain.TryGetValue(id, out var g) ? g : 1f;

    public void StopLoop(SoundDef sound)
    {
        _loopGain.Remove(sound.Id);
        _loopPan.Remove(sound.Id);
        if (!_loops.Remove(sound.Id, out var loop)) return;
        // 파형 중간에서 끊으면 딱 소리가 나므로 짧게 잦아들게 한다. 멈춰 둔 소리는 다시 들리지 않게 바로 끊는다
        if (_paused) Release(loop);
        else _fading.Add(loop);
    }

    private static void Release(Loop loop)
    {
        End(loop.Instance);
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
        foreach (var l in _fading) Toggle(l.Instance, paused);
    }

    public void SetVolumes(float master, float sfx, float speech)
    {
        _master = master;
        _sfx = sfx;
        _speech = speech;
        ApplyVolumes();
    }

    /// <summary>지금 나는 소리의 크기를 합 조절에 보탠다(줄이기 전 값).</summary>
    public void AddLevels()
    {
        if (_paused) return;
        foreach (var v in _voices)
            if (v.Instance is not null) _mix.Add(v.Levels.File, Volume(v) * v.Levels.Level, v.Yield);
        foreach (var l in _loops.Values) _mix.Add(l.Levels.File, Volume(l) * l.Levels.Level, l.Yield);
        foreach (var l in _fading) _mix.Add(l.Levels.File, Volume(l) * l.Levels.Level, l.Yield);
    }

    public void ApplyVolumes()
    {
        foreach (var v in _voices)
            if (v.Instance is { IsDisposed: false } i) Set(i, Volume(v) * _mix.Gain(v.Yield));
        foreach (var l in _loops.Values) Set(l.Instance, Volume(l) * _mix.Gain(l.Yield));
        foreach (var l in _fading) Set(l.Instance, Volume(l) * _mix.Gain(l.Yield));
    }

    private float Volume(Loop loop) => Math.Clamp(loop.Volume * loop.Gain * _master * _sfx, 0f, 1f) * loop.Fade;

    private static void Set(SoundEffectInstance instance, float volume)
    {
        if (MathF.Abs(instance.Volume - volume) < 1e-4f) return;
        instance.Volume = volume;
        AudioTape.Active?.Volume(instance, volume);
    }

    /// <summary>앱 틱마다: 다 난 인스턴스를 놓아 칸을 비우고, 재생 위치와 켜고 끄는 중인 소리를 진행한다.</summary>
    public void Update(long ticks)
    {
        var step = ticks / MathF.Max(1f, _rules.Mix.LoopFade * SoundMixer.TicksPerSecond);
        for (var i = 0; i < _voices.Length; i++)
        {
            if (_voices[i].Instance is not { } inst) continue;
            if (!_paused) _voices[i].Levels.Advance(ticks);
            if (!_paused && _voices[i].Stopping)
            {
                _voices[i] = _voices[i] with { Fade = MathF.Max(0f, _voices[i].Fade - step) };
                if (_voices[i].Fade <= 0f) End(inst);
            }
            if (inst.State != SoundState.Stopped) continue;
            inst.Dispose();
            _voices[i] = default;
        }
        if (_paused) return;
        float speech = 0f, hush = 1f;
        foreach (var v in _voices)
            if (v.Instance is not null && v.Category == SoundRouter.BossVoiceCategory && v.Volume * v.Levels.Level * v.Fade is var loud && loud > speech) (speech, hush) = (loud, v.Hush);
        _duck.Tick(speech, ticks, hush);
        foreach (var l in _loops.Values)
        {
            l.Levels.Advance(ticks);
            l.Fade = MathF.Min(1f, l.Fade + ticks / LoopRise);
        }
        for (var i = _fading.Count - 1; i >= 0; i--)
        {
            var l = _fading[i];
            l.Levels.Advance(ticks);
            l.Fade -= step;
            if (l.Fade > 0f) continue;
            Release(l);
            _fading.RemoveAt(i);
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
        foreach (var l in _fading) l.Instance.Dispose();
        _loops.Clear();
        _fading.Clear();
        foreach (var e in _effects.Values) e?.Effect.Dispose();
        _effects.Clear();
        _reverb?.Dispose();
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

    /// <summary>정의대로 다듬은 소리. 못 읽으면 null(경고 한 번).</summary>
    private Clip? Load(SoundDef sound, string file, RoomTone tone = RoomTone.Dry)
    {
        var key = (file, sound.Start, tone, sound.SoftenClicks, sound.Loop, sound.Envelope);
        if (_effects.TryGetValue(key, out var e)) return e;
        try
        {
            var (effect, levels, mono) = WavTrim.Load(Path.Combine(_root, file), sound.Start, tone, sound.SoftenClicks, sound.Loop, sound.Envelope);
            e = new Clip(effect, levels, mono);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or NotSupportedException or NoAudioHardwareException or InvalidDataException)
        {
            _log.Warn($"AUDIO 소리 파일을 읽지 못했다: {file} ({ex.Message})");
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

    private float Yield(string category)
    {
        foreach (var c in _rules.Categories)
            if (string.Equals(c.Id, category, StringComparison.Ordinal)) return c.Yield;
        return 1f;
    }

    private static void Toggle(SoundEffectInstance i, bool pause)
    {
        if (pause && i.State == SoundState.Playing) i.Pause();
        else if (!pause && i.State == SoundState.Paused) i.Resume();
    }

    private sealed record Clip(SoundEffect Effect, LevelEnvelope Levels, bool Mono);

    private readonly record struct Voice(SoundEffectInstance? Instance, float Volume, string Category, bool Alert, EntityId Fuse,
        LevelCursor Levels, float Yield, int Id, bool Spoken, float Hush, float Fade = 1f, bool Stopping = false);

    private sealed class Loop(SoundEffectInstance instance, float volume, LevelCursor levels, float yield)
    {
        public SoundEffectInstance Instance => instance;
        public float Volume => volume;
        public LevelCursor Levels => levels;
        public float Yield => yield;
        /// <summary>거리로 듣는 배율(<see cref="SetLoopGain"/>).</summary>
        public float Gain { get; set; } = 1f;
        /// <summary>켜는 중(0 → 1)·끄는 중(1 → 0) 배율.</summary>
        public float Fade { get; set; } = 1f;
    }
}
