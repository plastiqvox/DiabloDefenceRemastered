namespace DiabloDefenceRemastered.Core.Defs;

/// <summary>PhaseAfter는 현재 문장을 마치고 페이즈 대사로 넘어갈 수 있는 원음 기준 시각(초).</summary>
public sealed record DialogueCaption(float At, string Text, float? PhaseAfter = null);

/// <summary>단발음의 재생 끝(앞을 자른 뒤 초)과 최대 진폭. 0인 항목은 원음을 유지한다.</summary>
public readonly record struct SoundEnvelope(float FadeEnd, float TargetPeak);

// 소리 데이터 (설계서 6.15, 계약 WP1b, 데이터·검사기·재생은 WP8). 시뮬레이션(Core Sim/)은 이 형들을 쓰지 않는다 —
// 시뮬레이션은 신호(CueEvent)만 내고, 게임 AudioSystem 이 연결 표로 소리를 고른다(7.9).

/// <summary>
/// 효과음 <c>sounds[]</c>. 파일은 가져오기 출력 이름(<c>d1/sound/…</c>, 원작 경로 소문자·'/').
/// 소리 길이는 정의에 적지 않고 소리 색인(<c>Assets/SoundIndex</c>)에서 읽는다.
/// </summary>
public sealed record SoundDef : IDef
{
    public required string Id { get; init; }
    /// <summary>여럿이면 무작위(게임 쪽 난수 — 시뮬레이션 난수와 따로).</summary>
    public IReadOnlyList<string> Files { get; init; } = [];
    /// <summary>파일이 여럿이면 직전에 실제로 재생된 파일을 다음 추첨에서 뺀다.</summary>
    public bool AvoidRepeat { get; init; }
    /// <summary>재생 파일 경로별 한국어 자막. 파일 순서가 바뀌어도 대사와 함께 간다.</summary>
    public IReadOnlyDictionary<string, string>? Subtitles { get; init; }
    public IReadOnlyList<DialogueCaption> Captions { get; init; } = [];
    /// <summary><c>rules.audio.categories</c> 의 ID. 우선순위는 그 목록 순서(앞이 높음).</summary>
    public required string Category { get; init; }
    /// <summary>자막이 있는 말소리인가. 설정의 대사 음량을 따른다.</summary>
    public bool Spoken => Subtitles is not null || Captions.Count > 0;
    /// <summary>분류 배율에 곱한다.</summary>
    public float Volume { get; init; } = 1f;
    /// <summary>이 말이 나는 동안 겹치는 전투음에 더 곱할 배율(0 초과 1 이하). 목소리가 작아 싸움에 묻히는 대사에만 쓴다(<see cref="Audio.SpeechDuck"/>).</summary>
    public float Hush { get; init; } = 1f;
    /// <summary>같은 소리 동시 재생 수(없으면 <c>rules.audio.same_sound</c>).</summary>
    public int? MaxInstances { get; init; }
    /// <summary>같은 소리 최소 간격(초, 없으면 <c>rules.audio.min_interval</c>).</summary>
    public float? MinInterval { get; init; }
    /// <summary>높낮이 ± 비율.</summary>
    public float PitchJitter { get; init; }
    /// <summary>위험 예고와 생존 신호. 일반 효과음이 꽉 차도 여분 자리를 사용한다.</summary>
    public bool Alert { get; init; }
    /// <summary>기본 높낮이 배율(2026-11-29 — 1 보다 작으면 낮고 길게: 메테오 충돌음을 묵직하게). ± 는 <see cref="PitchJitter"/> 를 이 위에 곱한다.</summary>
    public float Pitch { get; init; } = 1f;
    /// <summary>분류의 화면 밖 규칙 덮어쓰기.</summary>
    public bool? Offscreen { get; init; }
    public bool Loop { get; init; }
    /// <summary>
    /// 앞에서 건너뛸 초(2026-11-29 — 반복 소리 제외). 디아2 메테오 낙하음(3.5초, 2.5~3초가 가장 큼)은 디아2 낙하 시간에 맞춘 것이라 1.2초 만에 떨어지는 우리 메테오에서는
    /// 최고조가 착지 뒤에 와 충돌음을 덮었다 — 앞을 잘라 끝이 착지와 맞게 한다. 길이 계산(<c>SoundMixer</c>)도 그만큼 줄인다.
    /// </summary>
    public float Start { get; init; }
    public SoundEnvelope Envelope { get; init; }
    /// <summary>
    /// 장판 반복 소리의 들리는 거리(월드 px, 2026-12-02 사용자 "파이어월 주변에 가면 불 타는 소리"): 있으면 주인공과 가장 가까운 장판 가장자리 사이 거리가
    /// 0 이면 다 들리고 이 거리에서 0(부드럽게). 숲길의 단발 환경음은 소리가 난 지점부터 바닥 거리로 잰다.
    /// </summary>
    public float? HearRadius { get; init; }
    /// <summary>녹음에 박힌 짧은 '딱' 소리를 읽을 때 누른다(<see cref="Audio.ClickSoftener"/>). 원본 파일은 바꾸지 않는다.</summary>
    public bool SoftenClicks { get; init; }
    /// <summary>장판이 사라지기 전 반복음을 줄이는 시간(초). 0이면 바로 끈다.</summary>
    public float HazardFadeOut { get; init; }
}

/// <summary>음악 <c>music[]</c>.</summary>
public sealed record MusicDef : IDef
{
    public required string Id { get; init; }
    public required string File { get; init; }
    public bool Loop { get; init; } = true;
    /// <summary>켤 때 이만큼(초)에 걸쳐 커진다. 0 이면 처음부터 제 음량. 반복점을 맞추느라 파형 중간에서 시작하는 곡은 바로 켜면 톡 튄다.</summary>
    public float FadeIn { get; init; }
    /// <summary>설정 음량에 곱하는 이 곡만의 배율. 효과음 없이 홀로 들리는 곡을 싸우는 장면만큼 들리게 키운다. 곱한 값은 1을 넘지 않는다.</summary>
    public float Volume { get; init; } = 1f;
    /// <summary>이 곡이 쓰는 자원 묶음(v0.6, 6.15·6.17 — 헬파이어 음악은 <c>hfmusic</c>). 음악은 꺼지지 않고 <see cref="Fallback"/> 으로 바뀐다.</summary>
    public IReadOnlyList<ContentBundle> Requires { get; init; } = [];
    /// <summary>
    /// <see cref="Requires"/> 묶음이 없을 때 대신 트는 곡(v0.6, 기획 19.4: 지하실 → dlvla, 둥지 → dlvlc).
    /// 대체 곡은 <c>requires</c> 가 비고 다시 <c>fallback</c> 이 없어야 한다(13.5-20). 고르기는 게임 쪽(WP8 MusicPlayer)이라 시뮬레이션과 무관하다.
    /// </summary>
    public DefRef<MusicDef>? Fallback { get; init; }
}

/// <summary>
/// 소리 연결 표 <c>sound_bindings</c>(객체 하나, 데이터 파일 <c>audio/bindings.json</c>). 무엇이 일어나면 어느 소리를 내나.
/// 사전 키 = 그 종류의 정의 ID(무기·투사체·이펙트·그림 묶음·적·획득물·직업) — 키가 있는지는 WP8 검사기가 본다.
/// 값은 소리·음악 참조라 로더 연결 단계(6.2 의 5단계)가 채운다.
/// </summary>
public sealed record SoundBindingsDef
{
    public IReadOnlyDictionary<string, FireSoundsDef> Weapons { get; init; } = new Dictionary<string, FireSoundsDef>();
    public IReadOnlyDictionary<string, FireSoundsDef> Projectiles { get; init; } = new Dictionary<string, FireSoundsDef>();
    /// <summary>이펙트 ID → 소리(<c>FxEvent</c> 가 날 때).</summary>
    public IReadOnlyDictionary<string, DefRef<SoundDef>> Effects { get; init; } = new Dictionary<string, DefRef<SoundDef>>();
    /// <summary>이펙트 ID → 반복 소리(그 이펙트의 장판이 하나라도 살아 있는 동안 하나).</summary>
    public IReadOnlyDictionary<string, DefRef<SoundDef>> HazardLoops { get; init; } = new Dictionary<string, DefRef<SoundDef>>();
    /// <summary>그림 묶음 ID → 몬스터 소리. 같은 묶음을 쓰는 새 적은 소리도 따라온다.</summary>
    public IReadOnlyDictionary<string, UnitSoundsDef> SpriteSets { get; init; } = new Dictionary<string, UnitSoundsDef>();
    /// <summary>적 ID → 덮어쓰기와 보스 대사(<c>voice</c>).</summary>
    public IReadOnlyDictionary<string, EnemySoundsDef> Enemies { get; init; } = new Dictionary<string, EnemySoundsDef>();
    public IReadOnlyDictionary<string, PickupSoundsDef> Pickups { get; init; } = new Dictionary<string, PickupSoundsDef>();
    /// <summary>직업 ID → 주인공 소리(v0.6, 6.15 — v0.5 는 객체 하나). <c>AudioSystem</c> 이 <c>World.HeroClass.Id</c> 로 고른다. 직업마다 줄이 없으면 경고(13.5-21, WP8).</summary>
    public IReadOnlyDictionary<string, HeroSoundsDef> Hero { get; init; } = new Dictionary<string, HeroSoundsDef>();
    /// <summary>UI 소리 키(<c>menu_move</c>, <c>menu_select</c>, <c>level_up</c>, <c>chest_open</c>, <c>elite_pack</c>) → 소리.</summary>
    public IReadOnlyDictionary<string, DefRef<SoundDef>> Ui { get; init; } = new Dictionary<string, DefRef<SoundDef>>();
    /// <summary>음악 키(타이틀·스테이지·아르켄 전투) → 곡.</summary>
    public IReadOnlyDictionary<string, DefRef<MusicDef>> Music { get; init; } = new Dictionary<string, DefRef<MusicDef>>();
    /// <summary>문 보상 ID → 소리(v0.7, 6.15 — 줍기 <c>collect</c>·창 열기 <c>open</c>). 신호 <c>CueKind.RewardCollected</c>(Subject = <c>RewardDef</c>). 13.5-10 귀속: 그 보상.</summary>
    public IReadOnlyDictionary<string, RewardSoundsDef> Rewards { get; init; } = new Dictionary<string, RewardSoundsDef>();
}

public sealed record FireSoundsDef
{
    public DefRef<SoundDef>? Fire { get; init; }
    /// <summary>투사체 전용. 바닥에 튀는 순간과 적중·폭발 이펙트가 발생하는 순간을 구분한다.</summary>
    public DefRef<SoundDef>? Bounce { get; init; }
    public DefRef<SoundDef>? Impact { get; init; }
    /// <summary>채널 무기(2026-12-02 인페르노 — <c>base.channel</c>)를 누르고 있는 동안 반복하는 소리(<c>loop</c> 소리, 무기만). 장판 반복과 같은 칸(<c>HazardLoops</c>).</summary>
    public DefRef<SoundDef>? Loop { get; init; }
}

public sealed record UnitSoundsDef
{
    public DefRef<SoundDef>? Attack { get; init; }
    public DefRef<SoundDef>? Hit { get; init; }
    public DefRef<SoundDef>? Death { get; init; }
    public DefRef<SoundDef>? Special { get; init; }
}

public sealed record EnemySoundsDef
{
    public DefRef<SoundDef>? Attack { get; init; }
    public DefRef<SoundDef>? Hit { get; init; }
    public DefRef<SoundDef>? Death { get; init; }
    public DefRef<SoundDef>? Special { get; init; }
    /// <summary>보스 등장 대사. 전환 대사를 따로 두지 않으면 페이즈에도 쓴다.</summary>
    public DefRef<SoundDef>? Voice { get; init; }
    public DefRef<SoundDef>? PhaseVoice { get; init; }
    public IReadOnlyDictionary<string, DefRef<SoundDef>> Dialogue { get; init; } = new Dictionary<string, DefRef<SoundDef>>();
}

public sealed record PickupSoundsDef
{
    public DefRef<SoundDef>? Collect { get; init; }
    public DefRef<SoundDef>? Drop { get; init; }
    public DefRef<SoundDef>? Fall { get; init; }
    public DefRef<SoundDef>? Land { get; init; }
}

/// <summary>문 보상 소리(v0.7, 6.15): 물체를 주울 때·보상 창이 열릴 때.</summary>
public sealed record RewardSoundsDef
{
    public DefRef<SoundDef>? Collect { get; init; }
    public DefRef<SoundDef>? Open { get; init; }
}

public sealed record HeroSoundsDef
{
    public DefRef<SoundDef>? Hurt { get; init; }
    public DefRef<SoundDef>? Death { get; init; }
}

/// <summary>소리 규칙 <c>rules.audio</c>(WP8 파일 <c>rules/audio.json</c>, 기획 12.7).</summary>
public sealed record AudioRulesDef
{
    /// <summary>전체 동시 재생 수. 자리가 없으면 새 소리를 버린다.</summary>
    public int Voices { get; init; } = 24;
    public int SameSound { get; init; } = 3;
    public float MinInterval { get; init; } = 0.05f;
    public float MonsterHitInterval { get; init; } = 0.08f;
    public MonsterDeathAudioDef MonsterDeath { get; init; } = new();
    public CrowdAudioDef Crowd { get; init; } = new();
    /// <summary>화면 밖 판정 때 시야를 넓히는 값(px).</summary>
    public float OffscreenMargin { get; init; } = 100f;
    public float Pan { get; init; } = 0.5f;
    public VolumeDefaultsDef Defaults { get; init; } = new();
    public float MusicFade { get; init; } = 0.5f;
    public VoiceDuckDef VoiceDuck { get; init; } = new();
    /// <summary>일시정지 중 음악 배율.</summary>
    public float PauseMusic { get; init; } = 0.5f;
    public MixBalanceDef Mix { get; init; } = new();
    public ReverbDef Reverb { get; init; } = new();
    /// <summary>분류. 순서 = 우선순위(앞이 높음).</summary>
    public IReadOnlyList<SoundCategoryDef> Categories { get; init; } = [];
}

/// <summary>겹친 소리의 합이 출력 한계에 다가갈 때 덜 중요한 소리부터 줄이는 규칙(<see cref="Audio.MixBalance"/>).</summary>
public sealed record MixBalanceDef
{
    /// <summary>어림한 합이 이 크기(1 = 출력 한계)를 넘으면 줄이기 시작한다.</summary>
    public float Ceiling { get; init; } = 0.7f;
    /// <summary>양보 1 인 소리를 줄이는 한도(dB).</summary>
    public float MaxCut { get; init; } = 9f;
    /// <summary>줄인 소리가 되돌아오는 시간(초).</summary>
    public float Release { get; init; } = 0.3f;
    public float MusicYield { get; init; } = 0.35f;
    /// <summary>반복 소리를 끌 때 잦아드는 시간(초).</summary>
    public float LoopFade { get; init; } = 0.12f;
}

/// <summary>방 잔향(2026-12-22). 분류의 <see cref="SoundCategoryDef.Send"/> 만큼 보낸 소리가 함께 울린다.</summary>
public sealed record ReverbDef
{
    /// <summary>울림의 크기. 0 이면 잔향을 쓰지 않는다.</summary>
    public float Level { get; init; } = 0.3f;
    /// <summary>보통 방(하위 32×32)에서 울림이 60dB 줄어드는 시간(초). 방이 넓으면 그만큼 길어진다.</summary>
    public float Decay { get; init; } = 1.4f;
    /// <summary>고역이 잦아드는 시간의 비율(1 = 저역과 같음).</summary>
    public float HighDecay { get; init; } = 0.6f;
}

public sealed record MonsterDeathAudioDef
{
    public int Voices { get; init; } = 4;
    public float SameKindInterval { get; init; } = 0.1f;
}

/// <summary>몬스터가 맞고 죽는 소리가 몰릴 때 뒤의 것을 여리게 하는 규칙. 음량을 한꺼번에 낮추면 한 마리를 잡을 때도 힘이 빠져서 몰린 정도로만 줄인다.</summary>
public sealed record CrowdAudioDef
{
    /// <summary>이만큼은 줄이지 않는다.</summary>
    public float Free { get; init; } = 2f;
    /// <summary>넘은 하나마다 줄이는 몫. 0 이면 쓰지 않는다.</summary>
    public float Step { get; init; }
    public float Floor { get; init; } = 0.55f;
    /// <summary>쌓인 수가 e 분의 1로 줄어드는 시간(초).</summary>
    public float Fade { get; init; } = 0.45f;
}

/// <summary>저장 파일에 음량이 없을 때의 기본값(0~1).</summary>
public sealed record VolumeDefaultsDef
{
    public float Master { get; init; } = 0.8f;
    public float Sfx { get; init; } = 0.8f;
    public float Music { get; init; } = 0.6f;
    public float Voice { get; init; } = 0.8f;
}

public sealed record VoiceDuckDef
{
    public float To { get; init; } = 0.5f;
    public float Time { get; init; } = 2f;
}

public sealed record SoundCategoryDef
{
    public required string Id { get; init; }
    public float Volume { get; init; } = 1f;
    /// <summary>합이 넘칠 때 양보하는 정도(0 = 줄이지 않음, 1 = 가장 먼저).</summary>
    public float Yield { get; init; } = 1f;
    /// <summary>방 잔향으로 보내는 양(0 = 울리지 않음).</summary>
    public float Send { get; init; }
    /// <summary>false 면 시야(+ offscreen_margin) 밖에서 난 소리를 버린다.</summary>
    public bool Offscreen { get; init; }
}
