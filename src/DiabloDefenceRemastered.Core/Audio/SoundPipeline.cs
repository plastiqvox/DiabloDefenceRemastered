namespace DiabloDefenceRemastered.Core.Audio;

/// <summary>재생 쪽(게임 <c>SoundBank</c>·목소리 칸). 무음이면 <see cref="SoundPipeline"/> 이 부르지 않는다.</summary>
public interface ISoundSink
{
    void Play(in SoundPlay play);
    void StopOneShot(int id) { }
    void StopFuse(EntityId source) { }
    void SetCombatMix(float monsters, float effects) { }
    void StopDialogue() { }
    void StartLoop(SoundDef sound);
    void StopLoop(SoundDef sound);
    /// <summary>켜 둔 반복 소리의 크기 배율(0..1 — 2026-12-02 거리로 듣는 장판 반복). 기본은 아무것도 안 함.</summary>
    void SetLoopGain(SoundDef sound, float gain) { }
    /// <summary>켜 둔 반복 소리의 좌우(장판·횃불이 있는 쪽).</summary>
    void SetLoopPan(SoundDef sound, float pan) { }
    /// <summary>재생 중인 단발음(<see cref="SoundPlay.Id"/>)의 음량·좌우·잔향으로 보내는 양을 옮긴다. 이미 끝났으면 아무것도 안 한다.</summary>
    void Place(int id, float volume, float pan, float send) { }
}

/// <summary>
/// 신호 → 고르기 → 재생 한 줄 (설계서 7.9 — 순수 로직, 소유 WP8). 게임 <c>AudioSystem</c> 은 이것에 실제 재생(<see cref="ISoundSink"/>)만 붙인다.
/// <b>무음이어도 고르기를 그대로 돌린다</b>(<see cref="Muted"/> 는 재생만 끔) → 같은 신호 열이면 무음과 소리 켬의 <c>AUDIO</c> 수가 같다(10.1 <c>Audio</c>).
/// <para>
/// 시간은 앱 틱(<c>now</c>). 월드가 바뀌면(<see cref="Attach"/>, v0.7.1 <c>IWorldBound</c>) 장판 반복을 끄고 간격 기록을 비운다 — 대사 외의 단발음은 끊지 않는다.
/// </para>
/// </summary>
public sealed class SoundPipeline
{
    private readonly BossDialogue _dialogue;
    private readonly SoundRouter _router;
    private readonly SoundMixer _mixer;
    private readonly CreatureSounds _creatures = new();
    private readonly HeroSounds _heroSounds = new();
    private readonly ForestAmbience _forest;
    private readonly ShrineAmbience _shrine;
    private float _gateWind;
    private readonly HazardLoops _loops;
    private readonly SoundFollow _follow;
    private readonly ISoundSink? _sink;
    private readonly List<SoundDef> _started = [];
    private readonly List<SoundDef> _stopped = [];

    public SoundPipeline(GameDefs defs, AudioRulesDef rules, ISoundDurations durations, ulong seed, bool muted, ISoundSink? sink)
    {
        _router = new SoundRouter(defs);
        _dialogue = new BossDialogue(_router);
        _mixer = new SoundMixer(rules, durations, seed);
        _forest = new ForestAmbience(seed);
        _shrine = new ShrineAmbience(seed);
        _loops = new HazardLoops(_router);
        _follow = new SoundFollow(_mixer);
        Muted = muted || sink is null;
        _sink = sink;
    }

    public bool Muted { get; }
    public SoundRouter Router => _router;
    public SoundMixer Mixer => _mixer;
    public bool ForestOpening { get; set; }
    public AudioCounts Counts => _mixer.Counts;
    public int ActiveLoops => _loops.Count;

    /// <summary>마지막 고르기에서 보스 대사(<c>boss_voice</c>)를 골랐나 — 음악 줄이기(<c>voice_duck</c>) 신호.</summary>
    public bool BossVoicePlayed { get; private set; }

    public string? Subtitle { get; private set; }
    private long _subtitleTicks;
    private IReadOnlyList<DialogueCaption> _captions = [];
    private int _elapsed, _next;
    private long _warningUntil, _noticeUntil, _struckUntil;
    private float _monsters = 1f, _effects = 1f;
    public bool Speaking => _captions.Count > 0;

    /// <summary>상점에서도 흐르는 앱 틱으로 센다. 효과음을 일시정지한 동안은 호출하지 않는다.</summary>
    public void TickSubtitle()
    {
        _dialogue.Tick();
        if (_subtitleTicks <= 0) return;
        if (--_subtitleTicks == 0)
        {
            Subtitle = null;
            _captions = [];
            return;
        }
        _elapsed++;
        while (_next < _captions.Count && _elapsed >= _captions[_next].At * SoundMixer.TicksPerSecond)
            Subtitle = _captions[_next++].Text;
    }

    public void StopDialogue()
    {
        _dialogue.Reset();
        _mixer.StopDialogue();
        if (!Muted) _sink!.StopDialogue();
        _captions = [];
        Subtitle = null;
        _subtitleTicks = 0;
    }

    /// <summary>새 월드(방 이동·판 시작): 옛 월드의 장판 반복을 끄고 간격 기록을 비운다.</summary>
    public void Attach(World? destination = null)
    {
        StopDialogue();
        _stopped.Clear();
        _loops.Clear(_stopped, _gateWind > 0f && destination?.Stage?.Id == ShrineAmbience.Stage);
        _gateWind = 0f;
        if (!Muted)
            foreach (var s in _stopped) _sink!.StopLoop(s);
        _mixer.StopInactiveFuses(null, Muted ? null : _sink);
        _mixer.StopFieldSounds(Muted ? null : _sink);
        _warningUntil = _noticeUntil = _struckUntil = 0;
        _monsters = _effects = 1f;
        if (!Muted) _sink!.SetCombatMix(1f, 1f);
        _creatures.Reset();
        _heroSounds.Reset();
        _forest.Reset();
        _shrine.Reset();
        _left = false;
        (_lastStep, _stride) = (long.MinValue / 2, long.MaxValue);
        ForestOpening = false;
        _follow.Clear();   // 새 방의 좌표와 섞이지 않게 남은 소리는 마지막 자리에 둔다
        _mixer.ResetCooldowns();
    }

    /// <summary>
    /// 프레임 끝: 버퍼의 신호·이펙트·시체를 고르고(재생), 장판 반복을 맞춘다. 버퍼는 비우지 않는다.
    /// <paramref name="world"/> = 이 버퍼의 월드(직업·쏜 적·장판·카메라 시야). <paramref name="torches"/> = 화면에 켜진 횃불의 바닥 자리.
    /// </summary>
    public void Consume(PresentationBuffer buffer, World world, long now, IReadOnlyList<Vector2>? torches = null)
    {
        if (!Muted) _follow.Update(world, now, _sink!);
        _router.Route(buffer, world, _mixer, skipBossVoices: true);
        bool holdPhase = Speaking && _next > 0 && _captions[_next - 1].PhaseAfter is { } end && _elapsed < end * SoundMixer.TicksPerSecond;
        if (_dialogue.Select(buffer, world, holdPhase) is { } line) _mixer.Request(line);
        _creatures.Update(buffer, world, _router, _mixer);
        if (!ForestOpening) _heroSounds.Update(buffer, world, _router, _mixer);
        // 도입부에는 낙엽을 장면에 맞춘다. 바람은 재생을 이어 간다.
        _forest.Update(world, _router, _mixer, Muted ? null : _sink, ForestOpening || _gateWind > 0f);
        _shrine.Update(world, _router, _mixer);
        _mixer.StopInactiveFuses(world, Muted ? null : _sink);
        Flush(now, world.ViewRect, world);
        UpdateCombatMix(now);
        UpdateLoops(world, torches);
    }

    // 성문 컷신에는 월드가 멈춘다. 표시 이벤트는 다시 읽지 않고 반복음만 갱신한다.
    public void CrossGate(World world, float blend)
    {
        if (world.Stage?.Id != ForestAmbience.Stage) return;
        if (_gateWind == 0f && blend > 0f) _mixer.StopFieldSounds(Muted ? null : _sink);
        _gateWind = Math.Clamp(blend, 0f, 1f);
        UpdateLoops(world, null);
    }

    private void UpdateLoops(World world, IReadOnlyList<Vector2>? torches)
    {
        _started.Clear();
        _stopped.Clear();
        _loops.Update(world, _started, _stopped, torches, _gateWind);
        if (Muted) return;
        foreach (var s in _stopped) _sink!.StopLoop(s);
        // 첫 프레임부터 거리 감쇠와 좌우를 적용한다.
        foreach (var s in _loops.Active)
        {
            _sink!.SetLoopGain(s, _loops.Gain(s.Id));
            _sink!.SetLoopPan(s, _loops.Pan(s.Id));
        }
        foreach (var s in _started) _sink!.StartLoop(s);
    }

    /// <summary>씬 UI 소리(<see cref="SoundRouter.TryUi"/>). 연결이 없으면 아무것도 안 함(거짓).</summary>
    public bool PlayUi(string key, long now, RectF view)
    {
        if (!_router.TryUi(key, out var r)) return false;
        _mixer.Request(r);
        Flush(now, view);
        return true;
    }

    /// <summary>
    /// <see cref="PlayUi"/> 와 같은 연결 표 소리를 월드 자리 <paramref name="pos"/> 에서(좌우·화면 밖 버림·분류는 정의 그대로). 그림 쪽 사건용 — 블리자드 조각 착지(2026-12-01).
    /// </summary>
    public bool PlayUiAt(string key, Vector2 pos, long now, RectF view, World? world = null)
    {
        if (!_router.TryUi(key, out var r)) return false;
        bool step = key is UiKeys.StepLight or UiKeys.StepMedium or UiKeys.StepHeavy;
        bool cape = key is UiKeys.CapeSweep or UiKeys.CapeBrush or UiKeys.CapeRun or UiKeys.CapeWalk;
        bool stone = (step || cape) && world?.Stage?.Id == ShrineAmbience.Stage;
        // 망토는 발소리보다 앞서지 않는다. 숲길과 제사장의 발소리가 여린 만큼 함께 낮춘다
        float level = step || key == UiKeys.ForestStep ? StepLevel(stone, now, world?.Hero.Anim.Clip == ClipKind.Run) : cape && (stone || world?.Stage?.Id == ForestAmbience.Stage) ? .595f : 1f;
        _mixer.Request(r with { Pos = pos, StoneStep = stone, Level = level });
        Flush(now, view, world);
        return true;
    }

    private bool _left;
    private long _lastStep = long.MinValue / 2, _stride = long.MaxValue;

    // 두 발의 세기가 다르다. 같은 간격으로 똑같이 울리면 메트로놈처럼 들린다. 제사장에서는 곡의 여백에 발소리만 튀지 않게 낮춘다.
    // 짧게 왕복하거나 멈추며 고쳐 딛는 발은 앞 걸음에 바짝 붙는다. 둘이 똑같이 울리면 두 번씩 뭉쳐 들리므로 뒤의 것을 여리게 낸다.
    private float StepLevel(bool shrine, long now, bool running)
    {
        _left = !_left;
        long gap = now - _lastStep;
        // 쉬었다 나선 첫 간격은 그 걸음의 가장 긴 보폭(옆 걷기 0.67초, 옆 달리기 0.33초)으로 본다
        bool hasty = gap < .62f * Math.Min(_stride, running ? 20 : 40);
        (_lastStep, _stride) = (now, gap);
        return (hasty ? .58f : _left ? 1f : .82f) * (shrine ? .595f : 1f);
    }

    // 피할 틈이 짧은 일반 적의 예고. 이 순간에만 둘레를 비운다. 이어지는 달리기 소리까지 비우면 난전 내내 작아진다.
    private static bool Notice(SoundDef def) => def.Id is "snd_burning_fuse" or "snd_ghoul_pounce" or "snd_ghoul_leap";

    private void UpdateCombatMix(long now)
    {
        if (Muted) return;
        // 예고 직후 빠르게 비우고 서서히 복귀. 대사 중에는 주문도 자리를 내준다. 보스의 공격음은 말이 실제로 나는 순간에만 재생 쪽에서 낮춘다(SpeechDuck).
        static float Follow(float gain, float target) =>
            MathF.Abs(target - gain) < .001f ? target : gain + (target - gain) * (target < gain ? .6f : .11f);
        // 주인공이 맞은 순간도 짧게 비운다. 난전에서는 피격음을 키우는 것보다 둘레를 낮추는 쪽이 맞았다는 것을 알기 쉽다.
        bool warning = now < _warningUntil, notice = now < _noticeUntil, struck = now < _struckUntil;
        _monsters = Follow(_monsters, warning || Speaking ? .50f : notice || struck ? .60f : 1f);
        _effects = Follow(_effects, Speaking ? .45f : warning ? .65f : notice || struck ? .70f : 1f);
        _sink!.SetCombatMix(_monsters, _effects);
    }

    private void Flush(long now, RectF view, World? world = null)
    {
        BossVoicePlayed = false;
        foreach (var p in _mixer.Mix(now, view, world))
        {
            if (p.Def.Alert && p.Category == SoundRouter.BossCategory)
                _warningUntil = Math.Max(_warningUntil, Math.Min(now + 32, p.EndTick));
            else if (p.Def.Id == "snd_body_hit") _struckUntil = now + 8;
            else if (Notice(p.Def)) _noticeUntil = Math.Max(_noticeUntil, Math.Min(now + 18, p.EndTick));
            if (string.Equals(p.Category, SoundRouter.BossVoiceCategory, StringComparison.Ordinal)) BossVoicePlayed = true;
            if (p.Def.Captions.Count > 0)
            {
                _captions = p.Def.Captions;
                // 숨을 고르고 말하는 대사는 말이 나올 때 자막을 띄운다
                _next = _captions[0].At > 0f ? 0 : 1;
                _elapsed = 0;
                Subtitle = _next > 0 ? _captions[0].Text : null;
                _subtitleTicks = p.EndTick - p.StartTick;
                _dialogue.Started((int)_subtitleTicks);
            }
            else if (p.Def.Subtitles?.TryGetValue(p.File, out var text) == true)
            {
                // 직접 만든 WAV는 가져오기 색인에 없다. 짧은 대사도 2초는 읽을 수 있게 한다.
                _captions = [];
                Subtitle = text;
                _subtitleTicks = Math.Max(2 * SoundMixer.TicksPerSecond, p.EndTick - p.StartTick);
            }
            if (Muted) continue;
            _sink!.Play(p);
            if (world is not null) _follow.Add(p, world);
        }
    }

    /// <summary>종료 로그 한 줄(7.9): <c>AUDIO muted=… requested=… played=… dropped_cap=… dropped_interval=… dropped_offscreen=…</c>.</summary>
    public static string LogLine(bool muted, AudioCounts c) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"AUDIO muted={(muted ? "true" : "false")} requested={c.Requested} played={c.Played} dropped_cap={c.DroppedCap} dropped_interval={c.DroppedInterval} dropped_offscreen={c.DroppedOffscreen}");
}
