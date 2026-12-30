using DiabloDefenceRemastered.Core.Assets;
using DiabloDefenceRemastered.Core.Audio;

namespace DiabloDefenceRemastered.Audio;

/// <summary>
/// 소리 서비스 본문 (소유 WP8, 설계서 7.9). 신호 → 소리 고르기는 Core <see cref="SoundPipeline"/>(시험 대상)이 하고, 여기는 시간(앱 틱)·재생·음악만 붙인다.
/// <list type="bullet">
/// <item><see cref="Consume"/>: <c>PlayScene</c> 프레임 끝(<c>FxSystem.Consume</c> 다음, <c>buffer.Clear</c> 전). 시간은 마지막 <see cref="Update"/> 의 앱 틱.</item>
/// <item><see cref="Attach"/>(v0.7.1 <c>IWorldBound</c>): 방 이동 — 장판 반복을 끄고 간격 기록을 비운다. 나는 효과음·곡은 끊지 않는다(곡은 액트가 같으면 이어 틂).</item>
/// <item><see cref="PreloadStage"/>: 액트를 시작할 때만(v0.7) — 그 액트의 소리(<see cref="AudioReach"/>)와 곡을 미리 읽는다. 무음이면 효과음은 읽지 않는다.</item>
/// <item>소리를 새로 튼 프레임과 앱 틱마다 효과음·음악의 합을 어림해 넘칠 만큼만 나눠 줄인다(<see cref="MixBalance"/>). 남은 피크는 장치의 <see cref="OutputLimiter"/> 가 막는다.</item>
/// <item>보스 대사를 고른 프레임에 음악을 <c>voice_duck</c>(50%, 2s)로 줄인다.</item>
/// </list>
/// 끝낼 때 <see cref="Dispose"/>(계약 <c>IAudioServices : IDisposable</c> — v0.9 WP1g)가 <c>AUDIO muted=…</c> 요약 줄을 쓴다. GameApp 이 종료 때 부른다.
/// </summary>
public sealed class AudioSystem : IAudioServices
{
    private readonly GameDefs _defs;
    private readonly SoundPipeline _pipeline;
    private readonly SoundBank? _bank;
    private readonly MusicPlayer _music;
    private readonly MixBalance _mix;
    private readonly AudioRulesDef _rules;
    private readonly IAppLog _log;
    private readonly HashSet<string> _warnedUi = new(StringComparer.Ordinal);
    private World? _world;
    private RectF _view;
    private AppTick _now;
    private bool _paused;
    private bool _disposed;

    public AudioSystem(GameDefs defs, AudioRulesDef rules, string assetRoot, ISoundDurations durations, ContentAvailability availability,
                       ulong seed, bool muted, IAppLog log)
    {
        _defs = defs;
        _rules = rules;
        _log = log;
        _mix = new MixBalance(rules.Mix);
        _bank = muted ? null : new SoundBank(assetRoot, rules, _mix, log);
        _pipeline = new SoundPipeline(defs, rules, durations, seed, muted, _bank);
        _music = new MusicPlayer(_pipeline.Router, rules, _mix, assetRoot, availability, muted, log);
        Muted = muted;
        var d = rules.Defaults;
        SetVolumes(d.Master, d.Sfx, d.Music, d.Voice);
    }

    public bool Muted { get; }
    public void StopDialogue() => _pipeline.StopDialogue();
    public string? Subtitle => _pipeline.Subtitle;

    /// <summary>지금까지 고르기 수(로그·검증용).</summary>
    public AudioCounts Counts => _pipeline.Counts;

    public void PreloadStage(StageDef stage)
    {
        _bank?.Preload(AudioReach.Sounds(_defs, stage));
        _music.Preload(stage.Id);
    }

    private IReadOnlyList<Vector2>? _torches;

    public void SetTorches(IReadOnlyList<Vector2> spots) => _torches = spots;

    public void StopWorldAudio()
    {
        _torches = null;
        _world = null;
        _pipeline.Attach();
    }

    public void Attach(World world)
    {
        _torches = null;
        _pipeline.Attach(world);
        _world = world;
        _view = world.ViewRect;
        _bank?.SetRoom(RoomAcoustics.Decay(_rules.Reverb, world.MapSize.X));
    }

    public void Consume(PresentationBuffer buffer, World world)
    {
        _view = world.ViewRect;
        _pipeline.Consume(buffer, world, _now.Value, _torches);
        if (_pipeline.BossVoicePlayed) _music.Duck(_now);
        Balance(0);
    }

    private void Balance(long ticks)
    {
        if (_bank is null) return;
        _bank.AddLevels();
        _music.AddLevels();
        _mix.Solve(ticks);
        _bank.ApplyVolumes();
        _music.ApplyVolumes();
    }

    public void PlayUi(string key)
    {
        if (!_pipeline.PlayUi(key, _now.Value, _view) && !_warnedUi.Contains(key))
        {
            _warnedUi.Add(key);
            _log.Warn($"AUDIO ui 소리 '{key}' 연결이 없다");
        }
    }

    public void PlayAt(string key, Vector2 pos)
    {
        if (!_pipeline.PlayUiAt(key, pos, _now.Value, _view, _world) && !_warnedUi.Contains(key))
        {
            _warnedUi.Add(key);
            _log.Warn($"AUDIO ui 소리 '{key}' 연결이 없다");
        }
    }

    public void PlayMusic(string key) => _music.Play(key, _now);

    public void SetForestOpening(bool playing) => _pipeline.ForestOpening = playing;
    public void CrossGate(float blend)
    {
        if (_world is { } world) _pipeline.CrossGate(world, blend);
    }

    public void SetPaused(bool paused)
    {
        _paused = paused;
        _bank?.SetPaused(paused);
        _music.SetPaused(paused);
    }

    public void SetVolumes(float master, float sfx, float music, float voice)
    {
        master = Math.Clamp(master, 0f, 1f);
        _bank?.SetVolumes(master, Math.Clamp(sfx, 0f, 1f), Math.Clamp(voice, 0f, 1f));
        _music.SetVolume(master * Math.Clamp(music, 0f, 1f));
    }

    public void Update(AppTick now)
    {
        var ticks = Math.Max(0, now.Value - _now.Value);
        _now = now;
        if (!_paused) _pipeline.TickSubtitle();
        if (_pipeline.Speaking) _music.Duck(now);
        _bank?.Update(ticks);
        _music.Update(now, ticks);
        Balance(ticks);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _log.Info(SoundPipeline.LogLine(Muted, _pipeline.Counts));
        _music.Dispose();
        _bank?.Dispose();
    }
}
