using DiabloDefenceRemastered.Core.Assets;
using DiabloDefenceRemastered.Core.Audio;
using Microsoft.Xna.Framework.Audio;

namespace DiabloDefenceRemastered.Audio;

/// <summary>
/// 음악 (소유 WP8, 설계서 7.9 "재생", 기획 12.7 "음악").
/// <list type="bullet">
/// <item>곡 고르기: 연결 표 <c>music.&lt;키&gt;</c>(타이틀·스테이지·보스 전투) → 그 곡의 <c>requires</c> 묶음이 없으면 <c>fallback</c>(6.15·6.17).
/// <b>지금 곡과 같은 곡이면 아무것도 안 한다</b>(v0.7 — 같은 액트의 방 이동에서 이어 틂, <c>PlayScene</c> 이 안 부르는 것과 이중 안전).</item>
/// <item>바뀔 때: 파일 읽기는 작업 스레드(<see cref="File.ReadAllBytes"/>), 옛 곡은 <c>music_fade</c> 에 걸쳐 줄인다. 읽기가 끝난 뒤 첫 <see cref="Update"/> 에
/// 주 스레드가 <see cref="SoundEffect.FromStream"/> 으로 만들어 튼다(OpenAL 버퍼 올리기는 주 스레드). 메모리에는 최대 두 곡(옛 곡·새 곡).</item>
/// <item>보스 대사 → <c>voice_duck</c>(50%, 2s), 일시정지 → <c>pause_music</c>(50%). 페이드·덕킹은 앱 틱으로 센다.</item>
/// <item>무음: 파일을 읽지 않고 곡 이름만 따라간다 — <c>AUDIO music=</c> 줄은 소리 켬과 같다(액트마다 한 줄 확인, 11.1 WP8).</item>
/// </list>
/// 로그: <c>AUDIO music=&lt;튼 곡&gt;</c>, 묶음이 없어 바꿨으면 <c>AUDIO music=&lt;튼 곡&gt; fallback=&lt;원래 곡&gt;</c>.
/// </summary>
public sealed class MusicPlayer : IDisposable
{
    private readonly MusicChoice _choice;
    private readonly AudioRulesDef _rules;
    private readonly string _root;
    private readonly bool _muted;
    private readonly MixBalance _mix;
    private readonly IAppLog _log;
    private readonly Dictionary<string, Task<Song?>> _reads = new(StringComparer.Ordinal);

    private Track? _current;
    private Track? _fading;
    private MusicDef? _pending;
    private long _fadeStart;
    private long _duckUntil = long.MinValue;
    private bool _paused;
    private float _volume = 1f;

    public MusicPlayer(SoundRouter router, AudioRulesDef rules, MixBalance mix, string assetRoot, ContentAvailability availability, bool muted, IAppLog log)
    {
        _choice = new MusicChoice(router, availability.Has);
        _rules = rules;
        _mix = mix;
        _root = assetRoot;
        _muted = muted;
        _log = log;
    }

    /// <summary>지금 틀고 있거나 틀려고 읽는 곡 ID(없으면 null).</summary>
    public string? Current => _choice.Current;

    /// <summary>설정 음량(전체 × 음악).</summary>
    public void SetVolume(float volume) => _volume = Math.Clamp(volume, 0f, 1f);

    public void SetPaused(bool paused) => _paused = paused;

    /// <summary>보스 대사가 난 프레임: <c>voice_duck.time</c> 동안 <c>voice_duck.to</c> 로 줄인다(다시 오면 늘린다).</summary>
    public void Duck(AppTick now) => _duckUntil = now.Value + Ticks(_rules.VoiceDuck.Time);

    /// <summary>액트 시작 전 그 스테이지 곡을 미리 읽는다(작업 스레드). 무음이면 아무것도 안 한다.</summary>
    public void Preload(string key)
    {
        if (_muted || _choice.Peek(key) is not { } music) return;
        StartRead(music.File);
    }

    public void Play(string key, AppTick now)
    {
        if (!_choice.TryChange(key, out var music, out var line, out var warning))
        {
            if (warning is not null) _log.Warn(warning);
            return;   // 같은 곡 — 이어 틂. 끈 채로 또 부르면 그대로 조용하다
        }
        _log.Info(line!);
        if (_muted) return;

        // 옛 곡을 줄이기 시작하고(이미 줄이는 곡은 버림) 새 곡을 읽는다
        if (_fading is { } old) old.Dispose();
        _fading = _current;
        _current = null;
        _fadeStart = now.Value;
        _pending = music;
        if (music is null) return;   // 음악 없는 스테이지: 옛 곡만 줄여 끈다
        StartRead(music.File);
        TrimReads(music.File);
    }

    /// <summary>곡 바꾸기와 바라는 음량까지만 정한다. 실제 음량은 <see cref="ApplyVolumes"/> 가 효과음과의 합을 보고 맞춘다.</summary>
    public void Update(AppTick now, long ticks)
    {
        if (_muted) return;
        _fading?.Levels.Advance(ticks);
        _current?.Levels.Advance(ticks);
        var fadeTicks = Ticks(_rules.MusicFade);
        var fadeLeft = fadeTicks <= 0 ? 0f : 1f - Math.Clamp((now.Value - _fadeStart) / (float)fadeTicks, 0f, 1f);

        if (_fading is { } fading)
        {
            if (fadeLeft <= 0f)
            {
                fading.Dispose();
                _fading = null;
            }
            else
            {
                fading.Volume = Mixed(fading, fadeLeft, now);
            }
        }

        // 읽기가 끝났고 옛 곡이 다 줄었으면 새 곡을 만든다(주 스레드)
        if (_pending is { } next && _fading is null && _reads.TryGetValue(next.File, out var read) && read.IsCompleted)
        {
            _pending = null;
            var song = read.Status == TaskStatus.RanToCompletion ? read.Result : null;
            if (song is null) _log.Warn($"AUDIO 곡 파일을 읽지 못했다: {next.File}");
            else _current = Create(next, song, now);
        }

        if (_current is { } cur) cur.Volume = Mixed(cur, 1f, now);
    }

    public void AddLevels()
    {
        Add(_fading);
        Add(_current);

        void Add(Track? t)
        {
            if (t is not null) _mix.Add(t.Levels.File, t.Volume * t.Levels.Level, _rules.Mix.MusicYield);
        }
    }

    public void ApplyVolumes()
    {
        Apply(_fading);
        Apply(_current);

        void Apply(Track? t)
        {
            if (t is null) return;
            t.Instance.Volume = t.Volume * _mix.Gain(_rules.Mix.MusicYield);
            AudioTape.Active?.Volume(t.Instance, t.Instance.Volume);
        }
    }

    public void Dispose()
    {
        _fading?.Dispose();
        _current?.Dispose();
        _fading = _current = null;
    }

    private Track? Create(MusicDef music, Song song, AppTick now)
    {
        try
        {
            using var stream = new MemoryStream(song.Bytes, writable: false);
            var effect = SoundEffect.FromStream(stream);
            var instance = effect.CreateInstance();
            instance.IsLooped = music.Loop;
            instance.Volume = 0f;
            instance.Play();
            DeviceSource.Prepare(instance);
            AudioTape.Active?.Start(instance, Path.Combine(_root, music.File), 0f, 0f, 0f, 0f, music.Loop);
            return new Track(effect, instance, new LevelCursor(music.File, song.Levels, looped: music.Loop, mono: false), music.Volume, now.Value, Ticks(music.FadeIn));
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or NotSupportedException or InstancePlayLimitException or NoAudioHardwareException)
        {
            _log.Warn($"AUDIO 곡을 틀지 못했다: {music.File} ({ex.Message})");
            return null;
        }
    }

    private float Mixed(Track track, float fade, AppTick now)
    {
        var v = MathF.Min(1f, _volume * track.Gain) * fade * track.Rise(now);
        if (now.Value < _duckUntil) v *= _rules.VoiceDuck.To;
        if (_paused) v *= _rules.PauseMusic;
        return Math.Clamp(v, 0f, 1f);
    }

    private void StartRead(string file)
    {
        if (_reads.ContainsKey(file)) return;
        var path = Path.Combine(_root, file);
        _reads[file] = Task.Run(() =>
        {
            try
            {
                var bytes = File.ReadAllBytes(path);
                return new Song(bytes, LevelEnvelope.FromWav(bytes) ?? new LevelEnvelope([]));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return (Song?)null; }
        });
    }

    /// <summary>읽어 둔 곡 바이트는 최대 둘(지금 곡 + 미리 읽은 다음 곡) — 가장 긴 곡이 약 15MB(7.9).</summary>
    private void TrimReads(string keep)
    {
        if (_reads.Count <= 2) return;
        foreach (var file in _reads.Keys.Where(f => f != keep && _reads[f].IsCompleted).ToList())
        {
            _reads.Remove(file);
            if (_reads.Count <= 2) break;
        }
    }

    private static long Ticks(float seconds) => (long)MathF.Round(seconds * SoundMixer.TicksPerSecond);

    private sealed record Song(byte[] Bytes, LevelEnvelope Levels);

    private sealed class Track(SoundEffect effect, SoundEffectInstance instance, LevelCursor levels, float gain, long startTick, long riseTicks) : IDisposable
    {
        /// <summary>곡마다 정한 배율(<see cref="MusicDef.Volume"/>).</summary>
        public float Gain => gain;
        public SoundEffectInstance Instance { get; } = instance;
        public LevelCursor Levels { get; } = levels;
        /// <summary>설정·페이드·덕킹까지 반영한 음량(합 조절 전).</summary>
        public float Volume { get; set; }

        /// <summary>켤 때 커지는 정도(0~1, <see cref="MusicDef.FadeIn"/>). 곡을 만든 프레임이 늦어 틱을 몇 개 건너뛰어도 튀지 않게 처음은 완만하다.</summary>
        public float Rise(AppTick now)
        {
            if (riseTicks <= 0) return 1f;
            var t = Math.Clamp((now.Value - startTick) / (float)riseTicks, 0f, 1f);
            return t * t * (3f - 2f * t);
        }

        public void Dispose()
        {
            AudioTape.Active?.Stop(Instance);
            Instance.Stop();
            Instance.Dispose();
            effect.Dispose();
        }
    }
}
