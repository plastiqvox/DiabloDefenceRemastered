using DiabloDefenceRemastered.Core.Assets;
using DiabloDefenceRemastered.Core.Sim.Autoplay;
using FontStashSharp;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Color = Microsoft.Xna.Framework.Color;
using Point = Microsoft.Xna.Framework.Point;

namespace DiabloDefenceRemastered.App.Contracts;

/// <summary>앱 로그(WP7 Log 가 구현). 판정용 고정 문장은 설계서 9절.</summary>
public interface IAppLog
{
    void Info(string line);
    void Warn(string line);
    void Error(string line);
}

/// <summary>
/// 설정(저장 파일의 일부, 설계서 8.3). 음량은 0~1(10% 단위). 음량 null = 저장 파일에 없음 → <c>rules.audio.defaults</c>(80·80·60%).
/// 기본값을 여기 두지 않는다 — 두 곳에 있으면 rules 를 바꿔도 옛 저장 파일 사용자는 조용히 옛 값을 받는다.
/// </summary>
public sealed record GameSettings
{
    public bool Fullscreen { get; init; }
    public bool ScreenShake { get; init; } = true;
    public bool ShowMinimap { get; init; } = true;
    public bool ShowDamageNumbers { get; init; } = true;
    /// <summary>리마스터 그림(2026-11-23 — 자원 폴더 <c>remaster/</c> 의 4배 스프라이트를 먼저 읽음). 다시 시작하면 적용.</summary>
    public bool RemasterSprites { get; init; } = true;
    /// <summary>
    /// 주인공을 가린 벽 반투명(2026-11-27 사용자 "벽이 투명해지지 말고 윤곽만 보이게 — 옵션으로 빼도 되고"). 끔(기본) = 벽은 불투명, 가려진 주인공은 윤곽선만(<c>UnitOutlines</c>).
    /// 켬 = 3D 방 메시에서 주인공 앞 벽을 격자 무늬로 걸러 냄(<c>RoomMeshRenderer.SetCutaway</c>). 바로 적용.
    /// </summary>
    public bool SeeThroughWalls { get; init; }
    /// <summary>주변광 가림(2026-11-29 사용자 "AO 랑 부드러운 그림자 옵션") — 3D 방 벽 밑·모서리·기둥 밑동의 바닥을 어둡게(<c>ShaderLight.AmbientOcclusion</c>). 바로 적용.</summary>
    public bool AmbientOcclusion { get; init; } = true;
    /// <summary>부드러운 그림자(2026-11-29) — 빛을 원반으로 보고 그림자 끝을 번지게(<c>LightAdd.fx</c> ShadowSoft). 바로 적용.</summary>
    public bool SoftShadows { get; init; } = true;
    /// <summary>수직 동기화(2026-11-29 그래픽 설정). 보통 실행만 — 개발 옵션 실행은 <c>--vsync</c>. 바로 적용.</summary>
    public bool Vsync { get; init; } = true;
    /// <summary>프레임 제한(초당, 0 = 없음 — 2026-11-29). 보통 실행만. 바로 적용(<c>IsFixedTimeStep</c>).</summary>
    public int FrameLimit { get; init; }
    /// <summary>밝기 −3..+3(0 = 기본 — 2026-11-29). 월드 그림에 감마(<c>Brightness.fx</c>, 0 도 조금 어둡게 — <c>WorldRenderer.BrightnessBase</c>), UI 는 그대로. 바로 적용.</summary>
    public int Brightness { get; init; }
    /// <summary>빛 번짐 0 = 끔, 1 = 약하게(절반), 2 = 보통(2026-11-29 — <c>BloomRenderer</c>). 바로 적용.</summary>
    public int Bloom { get; init; } = 2;
    /// <summary>가장자리 흐림(틸트 시프트·비네트, 2026-11-29 — <c>TiltShiftRenderer</c>). 바로 적용.</summary>
    public bool TiltShift { get; init; } = true;
    /// <summary>계단 줄이기(FXAA, 2026-11-29 — <c>FxaaRenderer</c>). 바로 적용.</summary>
    public bool Fxaa { get; init; } = true;
    /// <summary>필름 그레인(2026-11-30 — <c>Brightness.fx</c> ④). 바로 적용.</summary>
    public bool FilmGrain { get; init; } = true;
    /// <summary>해상도 <c>"1920x1080"</c>(2026-11-23). null = 자동(FHD, 모니터가 더 작으면 줄임 — <c>WindowControl.DefaultWindow</c>). 바로 적용.</summary>
    public string? Resolution { get; init; }
    public float? MasterVolume { get; init; }
    public float? SfxVolume { get; init; }
    public float? MusicVolume { get; init; }
    /// <summary>대사(2026-12-22). null = 효과음 음량을 따른다(<c>GameFlow.Volumes</c>).</summary>
    public float? VoiceVolume { get; init; }
}

/// <summary>
/// 한 판 결과(저장·<c>RESULT</c> 로그, v0.7 — 8.3). <paramref name="StartActId"/> = 시작 액트, <paramref name="HeroClassId"/> = <c>World.HeroClass.Id</c>,
/// <paramref name="Reached"/>·<paramref name="ReachedActId"/>·<paramref name="RunTime"/> = <c>RunSession.Conclude()</c> 뒤의 <c>RunState</c>(v0.7.1 — <c>Depth</c>·그 액트 ID·<c>ElapsedTicks</c> 초).
/// 방 종류·<c>rooms_hash</c> 는 저장 구현(WP7)이 <c>GameDefs</c> 에서 계산해 적는다.
/// </summary>
public sealed record RunResult(string StartActId, string HeroClassId, bool Victory, RunDepth Reached, string ReachedActId, float RunTime, int Level, int Kills, int Gold);

/// <summary>
/// 시작 액트 × 직업 하나의 최고 기록(v0.7 — v0.6.1 의 <c>StageRecord</c> 를 대신함, 8.3). <paramref name="BestDepth"/> null = 방 표가 바뀌어 비운 깊이(v0.7.1 — 어떤 판보다도 얕음).
/// 비교 키 = (깊이, 승리, −걸린 시간)의 사전순(v0.7.1).
/// </summary>
public sealed record RunRecord(RunDepth? BestDepth, bool Victory, float BestTime, int Level, int Kills);

/// <summary>
/// 저장(WP7 SaveStore 가 구현, 설계서 8.3). 개발 옵션 실행인데 --save-dir 가 없으면 사용자 파일을 읽지도 쓰지도 않고
/// 기본값(창 모드, 기록 없음)으로 메모리에만 둔다 — 그 판단은 구현 쪽.
/// 기록은 시작 액트 × 직업이다(v0.7 — 해금 없음, 깊이 기록 <c>best_depth</c>). 구현은 "늘 sorcerer" 를 가정하지 않는다 — 직업은 <see cref="RunResult.HeroClassId"/> 로 실려 온다.
/// 읽기 규칙(v0.7.1): 모르는 키 무시, 깨진 기록 한 줄만 버림, 높은 <c>version</c> 은 읽기 전용, 깨진 JSON 은 <c>save.json.bad</c> 로 옮기고 기본값.
/// </summary>
public interface ISaveService
{
    GameSettings Settings { get; }
    int TotalGold { get; }
    void SaveSettings(GameSettings settings);
    /// <summary>기록만 쓴다(<c>records.&lt;StartActId&gt;.&lt;HeroClassId&gt;</c>·금화 — 비교 키는 8.3). 마지막 직업은 <see cref="SetLastHero"/>.</summary>
    void RecordResult(RunResult result);
    /// <summary>저장의 <c>last_hero</c>(없으면 null). 데이터에 없거나 꺼진 직업이면 앱이 <c>rules.hero.class</c> 로 시작한다(기록은 지우지 않음).</summary>
    string? LastHero { get; }
    /// <summary>직업 고르기(WP9)·<c>--hero</c> 없는 판 시작 때.</summary>
    void SetLastHero(string heroClassId);
    /// <summary>타이틀 한 줄(WP6)의 시작 액트 × 직업 최고 기록. 없으면 null.</summary>
    RunRecord? BestRecord(string startActId, string heroClassId);

    // ── 영구 성장(2026-11-15 — 재화·해금 단계, save.json meta_shards·meta_ranks) ──
    int MetaShards { get; }
    IReadOnlyDictionary<string, int> MetaRanks { get; }
    /// <summary>판이 끝날 때(죽어도) 모은 재화를 더한다.</summary>
    void AddMetaShards(int amount);
    /// <summary>해금 단계·남은 재화를 바꾼다(사기).</summary>
    void SetMeta(IReadOnlyDictionary<string, int> ranks, int shards);
    /// <summary>액트를 이긴 판 수(save.json <c>act_clears</c> — 2026-11-20 마을 계층 열림). 기본 구현 = 0(시험용 가짜 저장).</summary>
    int ActClears(string actId) => 0;
    /// <summary>넘은 해금 이정표 ID(2026-12-04 — save.json <c>milestones</c>, gdd 74.5). 기본 구현 = 없음(시험용 가짜 저장).</summary>
    IReadOnlyCollection<string> Milestones => [];
    WeaponDef[] PendingSpells => [];
    bool ChooseSpell(string id) => false;
    bool ResetProgression() => false;
    /// <summary>끝난 판(죽음·승리) 기록이 하나라도 있나(2026-11-22 — 첫 판 개념 순서·마을 메뉴). 기본 구현 = 참(시험용 가짜 저장은 첫 판이 아님).</summary>
    bool AnyRunEnded => true;
    /// <summary>
    /// 판 끝 영구 재화(2026-11-18 — save.json <c>meta_shards</c>·<c>act_clears</c> 를 한 번에): 판에 모은 파편 + 이긴 판이면(<paramref name="clearedActId"/>) 클리어 수 +1·클리어 덩이.
    /// 기본 구현 = 파편만 더하고 클리어는 세지 않음(시험용 가짜 저장).
    /// </summary>
    /// <remarks>2026-12-04: <paramref name="milestones"/> = 이 판이 넘은 해금 이정표(저장 <c>milestones</c>). 기본 구현은 세지 않음.</remarks>
    /// <remarks>2026-12-26: <paramref name="fallen"/> = 죽은 판 한 줄(저장 <c>deaths</c>·<c>fallen</c>). 기본 구현은 남기지 않음.</remarks>
    Core.Save.RunEndSaved RecordRunEnd(int shards, string? clearedActId, IReadOnlyList<string>? milestones = null, Core.Save.FallenData? fallen = null)
    {
        AddMetaShards(shards);
        return new Core.Save.RunEndSaved(0, 0, true);
    }

    // ── 저장 슬롯(2026-12-28, 8.3 — 본문은 Core SaveShelf) ─────────────────────────
    // 설정은 모든 슬롯이 함께 쓰고, 나머지 진행은 위의 것까지 모두 지금 고른 슬롯의 것이다. 고른 슬롯이 없으면 메모리에만 있는 빈 저장이다.
    // 개발 옵션 실행은 --save-dir 가 없으면 읽지도 쓰지도 않는다.

    /// <summary>모든 슬롯(1번부터). 부를 때마다 파일을 읽으므로 화면은 열 때 한 번만 부른다.</summary>
    IReadOnlyList<Core.Save.SlotInfo> Slots { get; }
    /// <summary>지금 하는 슬롯. 고르지 않았으면 null.</summary>
    int? ActiveSlot { get; }
    /// <summary>이어 하기가 고르는 가장 최근 슬롯. 이어 할 것이 없으면 null. <see cref="Slots"/> 처럼 파일을 읽는다.</summary>
    int? LatestSlot { get; }
    /// <summary>슬롯을 비우고 새로 시작한다(묻는 것은 화면).</summary>
    void Create(int slot);
    /// <summary>슬롯을 고른다. 비었거나 읽을 수 없으면 거짓.</summary>
    bool Select(int slot);
    /// <summary>슬롯을 지운다(묻는 것은 화면).</summary>
    void Delete(int slot);

    /// <summary>이야기에서 멈춘 자리(숲길·제사장).</summary>
    Core.Save.PlaceData Place { get; }
    /// <summary>납골당으로 내려가는 문이 있는 곳(제사장).</summary>
    StageDef? Hub { get; }
    /// <summary>멈춘 자리를 남긴다. <paramref name="seconds"/> = 지난 저장 뒤로 플레이한 시간.</summary>
    void SavePlace(Core.Save.PlaceData place, int seconds);
    /// <summary>플레이한 시간만 더한다.</summary>
    void AddPlayTime(int seconds);

    /// <summary>납골당 안에서 멈춘 판이 있는가(읽을 수 없어도 참).</summary>
    bool HasRun { get; }
    /// <summary>멈춘 판. 없거나 읽을 수 없으면 null(파일은 건드리지 않음). 정의 불일치(<see cref="RunSnapshotMismatchException"/>)는 <c>RunSession</c> 생성자가 낸다.</summary>
    RunSnapshot? PeekRun();
    /// <summary>방에 들어설 때마다 멈춘 판을 덮어쓴다(<c>RunSession.Checkpoint</c>, 임시 파일 → 바꿔치기).</summary>
    void SaveRun(RunSnapshot snapshot, int seconds);
    /// <summary>끝난 판을 지운다. 주인공이 죽는 순간 부르므로 껐다 켜서 되돌릴 수 없다.</summary>
    void DiscardRun();
    /// <summary>이을 수 없는 판을 <c>run.json.bad</c> 로 치운다.</summary>
    void RejectRun(string why);
}

/// <summary>
/// 그림 하나를 그릴 때 필요한 것(<see cref="IArtServices.Sprite"/>): 페이지 텍스처(변종 적용) + 메타 + 동작.
/// atlas 는 사각형·<c>ox,oy</c> 없이는 못 그리므로 텍스처만으로는 부족하다(설계서 6.3). grid 는 <see cref="Meta"/>·<see cref="Action"/> 이 null.
/// </summary>
/// <param name="Pages">페이지 텍스처(0 = 첫 페이지). grid 는 한 장.</param>
/// <param name="Meta">atlas 페이지 메타. grid 는 null.</param>
/// <param name="Action">정의의 <c>action</c> 으로 고른 메타 동작. grid 는 null.</param>
public readonly record struct SpriteHandle(IReadOnlyList<Texture2D> Pages, SpriteMeta? Meta, SpriteMetaAction? Action)
{
    public Texture2D Texture => Pages[0];
}

/// <summary>그림 서비스(WP5 RenderServices 가 만든다): 텍스처·글꼴·커서.</summary>
public interface IArtServices
{
    /// <summary>
    /// 정의의 그림(그 변종 페이지). atlas = 페이지·메타·동작, grid = 색 키를 적용한 텍스처 한 장.
    /// 스테이지 시작 때 미리 읽은 것만 돌려준다(없으면 예외 — 미리 읽기 계산이 빠진 버그).
    /// </summary>
    SpriteHandle Sprite(SpriteDef sprite, string variant);

    /// <summary>
    /// 프레임 하나 그리기(WP6 처럼 WP5 밖에서 그리는 쪽용). <paramref name="dir"/> 는 열(0부터, <c>FacingMath.ToColumn</c>),
    /// <paramref name="frame"/> 은 <b>1부터</b>(6.1). 위치는 발(origin) 기준, 색은 premultiplied(<c>Rgb.ToXna(alpha)</c>).
    /// </summary>
    void DrawFrame(SpriteBatch batch, SpriteDef sprite, string variant, int dir, int frame, XnaVector2 pos, float scale, Color color);

    FontSystem Fonts { get; }
    MouseCursor? Cursor { get; }
}

/// <summary>
/// 소리 서비스 (설계서 7.9, 계약 WP1b, 구현 WP8 <c>Audio/AudioServices.cs</c> 가 만든다).
/// 무음(<see cref="AppOptions.Muted"/>)이어도 소리 색인으로 고르기를 그대로 돌려 <c>AUDIO</c> 수가 소리 켬과 같다.
/// v0.7.1: <see cref="IWorldBound"/> — 방 이동마다 개체 키 반복 소리를 멈추고 쿨다운을 비운다(곡은 액트가 같으면 이어 틂).
/// </summary>
public interface IAudioServices : IWorldBound, IDisposable
{
    bool Muted { get; }
    /// <summary>무음에서도 실제 고른 파일에 맞춰 표시하는 대사.</summary>
    string? Subtitle => null;
    void StopDialogue() { }
    void SetForestOpening(bool playing) { }
    void CrossGate(float blend) { }
    /// <summary>PlayScene 이 액트를 시작할 때만(v0.7 — 방마다가 아님): 그 액트에 쓸 소리·곡을 미리 읽는다.</summary>
    void PreloadStage(StageDef stage);
    /// <summary>PlayScene 프레임 끝: <c>FxSystem.Consume</c> 다음, <c>buffer.Clear</c> 전.</summary>
    void Consume(PresentationBuffer buffer, World world);
    /// <summary>"menu_move", "menu_select", "level_up", "chest_open" — 연결 표 <c>ui.&lt;키&gt;</c>.</summary>
    void PlayUi(string key);
    /// <summary>연결 표 <c>ui.&lt;키&gt;</c> 소리를 월드 자리에서(좌우·화면 밖 검사 — 그림 쪽 사건: 블리자드 조각 착지, 2026-12-01). 기본은 자리 없이.</summary>
    void PlayAt(string key, Vector2 pos) => PlayUi(key);
    /// <summary>화면에 켜진 횃불의 바닥 자리. 가장 가까운 거리로 크기를, 놓인 쪽으로 좌우를 정한다.</summary>
    void SetTorches(IReadOnlyList<Vector2> spots) { }
    void StopWorldAudio() { }
    /// <summary>타이틀·스테이지·보스 전투 음악 키 — 연결 표 <c>music.&lt;키&gt;</c>.</summary>
    void PlayMusic(string key);
    void SetPaused(bool paused);
    /// <summary>설정 화면·시작 때(0~1).</summary>
    void SetVolumes(float master, float sfx, float music, float voice);
    /// <summary>앱 틱마다: 페이드·덕킹(앱 틱으로 센다).</summary>
    void Update(AppTick now);
    /// <summary>
    /// 보상 창 소리(v0.9 WP1g — WP8 요청 2, 선택): 연결 표 <c>rewards.&lt;id&gt;.open</c>(창이 열림)·<c>.collect</c>(받음). 기본 구현은 지금의 <see cref="PlayUi"/> 문자열 경로 그대로.
    /// 끝내기(종료 <c>AUDIO</c> 줄)는 <see cref="IDisposable.Dispose"/>(v0.9 WP1g — WP8 요청 1, GameApp 이 종료 때 부름).
    /// </summary>
    void PlayReward(RewardDef reward, bool open) => PlayUi($"rewards.{reward.Id}.{(open ? "open" : "collect")}");
}

/// <summary>
/// 앱 개발 실행 훅(v0.9 WP1g — WP7 요청, 본문 WP7): 판을 가진 씬이 앱에 알리는 자리. 사람 실행에서는 null(<see cref="AppServices.DevHooks"/>).
/// </summary>
public interface IDevHooks
{
    /// <summary>화면이 다 열린 프레임(<c>--capture-on</c> 이름 — <c>levelup</c>·<c>chest</c>·<c>boss</c>·<c>result</c>·<c>doors</c>·<c>reward</c>·<c>shop</c>).</summary>
    void CaptureEvent(string kind);
    /// <summary>결과 화면이 열림(<c>--exit-on-result</c>·<c>RESULT</c>).</summary>
    void ResultShown(RunResult result);
    /// <summary>판의 시뮬레이션이 바뀜(방마다 — <c>--log-ticks</c> 의 월드 쪽 열).</summary>
    void AttachProfiler(Simulation simulation);
    /// <summary>판 해시 한 줄(<c>--log-hash</c>).</summary>
    void HashRow(World world, RunState run);
}

/// <summary>
/// 화면 신호·종료 요청·창 비활성 멈춤(v0.9 WP1g — WP6 요청 2: WP6 <c>GameFlow</c> 의 이벤트를 앱이 직접 부르던 우회를 계약으로). 구현 WP6(<c>GameFlow</c>), 받는 쪽 WP7(<c>GameApp</c>).
/// </summary>
public interface IAppSignals
{
    /// <summary>화면이 다 열린 순간(<c>--capture-on</c> 이름 그대로). 같은 이름이 여러 번 올 수 있다 — "처음" 은 받는 쪽이 고른다.</summary>
    event Action<string>? Moment;
    /// <summary>타이틀 <c>종료</c>·데이터 오류 화면에서 나감.</summary>
    event Action? QuitRequested;
    void Signal(string moment);
    void Quit();
    /// <summary>창이 비활성이 됨 → 사람 판이면 일시정지(3.3).</summary>
    void RequestPause();
}

/// <summary>
/// 앱이 쓰는 실행 옵션 (설계서 9절 중 화면·앱 쪽). WP7 DevOptions 가 파싱해 이것으로 넘긴다.
/// 시뮬레이션에 걸리는 옵션은 <see cref="Run"/>.
/// </summary>
public sealed record AppOptions
{
    /// <summary>개발 옵션 실행(--autoplay·--stage·--room·--map·--capture*·--preview·--validate-data·--stress·--reveal·--god·--level·--weapons·--passives·--hero 중 하나라도 — 9절, 판정은 WP7).</summary>
    public bool DevRun { get; init; }
    public bool Autoplay { get; init; }
    public bool Background { get; init; }
    /// <summary>로딩 화면 없이 한 번에 읽기(2026-11-23): --autoplay·--capture*·--quit-after — 로딩이 앱 틱을 밀면 캡처 시각·로그가 달라진다.</summary>
    public bool InstantLoad { get; init; }
    public ulong Seed { get; init; }
    /// <summary>--stage(v0.7): 판의 시작 액트(그 액트의 1번 방부터). null 이면 뿌리 액트.</summary>
    public string? StageId { get; init; }
    /// <summary>--room a:n(v0.7, 9절): 그 방부터. <c>RunPlanner.ActAt</c> → <c>RunStart.StartAct</c>·<c>StartRoomIndex</c>. <see cref="StageId"/> 와 같이 주면 옵션 오류.</summary>
    public RoomRef? StartRoom { get; init; }
    /// <summary>--map(v0.7): <c>--preview tiles</c>·<c>fog</c> 의 맵. 없으면 <see cref="StageId"/>(없으면 뿌리 액트)의 보스 맵.</summary>
    public string? Map { get; init; }
    /// <summary>
    /// --hero(v0.6): 그 직업으로 시작(직업 고르기 화면을 건너뜀). null 이면 저장의 last_hero → rules.hero.class.
    /// 없는 ID 는 옵션 오류(64, 데이터를 읽은 뒤), 꺼진 직업은 종료 코드 5(9절). 개발 옵션 판정에 든다.
    /// </summary>
    public string? HeroClass { get; init; }
    /// <summary>
    /// --autoplay-visit(v0.6): <see cref="AutoplayVisit.Rooms"/> 면 자동 조작이 방 기준점(room_*)을 차례로 들른다. --autoplay 와 함께만(아니면 옵션 오류).
    /// WP6 이 판마다 <c>new AutoplayPolicy(AutoplayVisit)</c> 를 만든다.
    /// </summary>
    public AutoplayVisit AutoplayVisit { get; init; }
    /// <summary>--autoplay-player: 사람처럼 움직이는 자동 조작의 솜씨(<see cref="HumanSkill"/>). null 이면 보통 자동 조작.</summary>
    public string? AutoplayPlayer { get; init; }
    public bool Cutscene { get; init; }
    /// <summary>--preview 대상(sprites / enemies / effects / tiles / blend / fog / ui / loot / monsters / hero).</summary>
    public string? Preview { get; init; }
    /// <summary>--meta none|t1half|t1|t2|half|max(2026-11-15 밸런스 측정, 2026-11-20 계층 묶음) — 영구 해금 단계를 저장 대신 이 묶음으로(MetaProgress.Preset).</summary>
    public string? MetaPreset { get; init; }
    /// <summary>--exit-on-result: 결과 화면에서 RESULT 를 쓴 뒤 바로 끝낸다(밸런스 측정 — 2026-11-16, 그 전엔 읽기만 하고 쓰지 않아 다음 판을 계속 돌았다).</summary>
    public bool ExitOnResult { get; init; }
    /// <summary>--cheat(2026-11-29): 판의 첫 틱에 실행할 치트 콘솔 명령(캡처 확인용 — <c>PlayScene</c>).</summary>
    public IReadOnlyList<string> Cheats { get; init; } = [];
    /// <summary>--press(2026-12-28): 그 앱 시각(초)에 누른 것으로 치는 버튼. 메뉴를 사람 없이 확인할 때 쓴다.</summary>
    public IReadOnlyList<(double Seconds, UiButtons Button)> Presses { get; init; } = [];
    /// <summary>--debug-nav 층(grid / flow / astar / shapes / entries / tiles / sight, 빈 목록 = 끔, "all" = 전부).</summary>
    public IReadOnlyList<string> DebugNav { get; init; } = [];
    /// <summary>
    /// --reveal(v0.5): 안개를 <b>그리기에서만</b> 끈다(땅은 빛 지도만, 시야 밖 대상도 그림, 미니맵 전체 — 7.10·8.2).
    /// <c>RunOptions</c> 가 아니다 — Core 는 이 값을 모르고 <c>World.Visibility</c> 와 규칙은 그대로라 같은 씨앗이면 해시가 같다. 개발 옵션 판정에 든다(9절).
    /// </summary>
    public bool Reveal { get; init; }
    public double TimeScale { get; init; } = 1;
    public bool Vsync { get; init; } = true;
    /// <summary>--window 크기 = 창 클라이언트 크기이자 캡처 크기.</summary>
    public Point? Window { get; init; }
    /// <summary>소리를 재생하지 않는다(--mute, 개발 옵션 실행의 기본값). 길이 색인으로 고르기 수는 그대로 센다(7.9).</summary>
    public bool Muted { get; init; }
    /// <summary>--sound-device 값("default" = 실제 기본 장치, 사용자 동의를 받고). null 이면 개발 옵션 실행은 출력 없는 장치(ALSOFT_DRIVERS=null).</summary>
    public string? SoundDevice { get; init; }
    public RunOptions Run { get; init; } = RunOptions.Default;
}

/// <summary>
/// 합성 뿌리(GameApp, WP7)가 한 번 조립해 씬에 넘기는 묶음: 정의·로그·저장·개발 옵션·그림·소리 서비스.
/// 그림 서비스는 그래픽 장치가 생긴 뒤 <c>RenderServices</c>(WP5)가 만들어 넣는다.
/// </summary>
public sealed class AppServices
{
    public required GameDefs Defs { get; init; }
    public required IReadOnlyList<DataError> DataErrors { get; init; }
    public required ModuleContext Modules { get; init; }
    public required AppOptions Options { get; init; }
    public required IAppLog Log { get; init; }
    public required ISaveService Save { get; init; }
    public IArtServices? Art { get; set; }
    /// <summary>소리 서비스. GameApp(WP7)이 <c>Audio.AudioServices.Create</c>(WP8)로 만들어 넣는다.</summary>
    public IAudioServices? Audio { get; set; }

    /// <summary>
    /// 그리기 맥락(<c>RenderServices.CreateContext</c> 결과). 그래픽 장치가 생긴 뒤 GameApp(WP7)이 넣는다.
    /// FixedTick 안에서 마우스 창 좌표를 월드로 바꿀 때(WP6 KeyboardMouseSource) <see cref="RenderContext.ScreenToWorld"/> 를 이것으로 부른다.
    /// </summary>
    public RenderContext? Render { get; set; }

    // ── v0.9 WP1g(WP7·WP8·WP6 요청 — 본문은 그 묶음) ─────────────────────────

    /// <summary>시작 검사(WP7)가 만든 있는 자원 묶음(6.17). 넣기 전엔 모두 있음.</summary>
    public ContentAvailability Content { get; set; } = ContentAvailability.All;
    /// <summary>시작 검사의 자원 문제(없거나 낡은 것 — 자원 없음 안내 화면의 줄). 문제가 없으면 빈 목록.</summary>
    public IReadOnlyList<string> AssetProblems { get; set; } = [];
    /// <summary>자원 폴더(manifest·소리 색인·그림이 있는 <c>Assets</c>). 넣기 전엔 null(쓰는 쪽이 실행 폴더 <c>Assets</c> 로).</summary>
    public string? AssetRoot { get; set; }
    /// <summary>개발 실행 훅(WP7). 사람 실행이면 null.</summary>
    public IDevHooks? DevHooks { get; set; }
    /// <summary>화면 신호·종료·비활성 멈춤(WP6 <c>GameFlow</c> 가 넣음 — 처음 만들 때).</summary>
    public IAppSignals? Signals { get; set; }

    public bool HasDataErrors
    {
        get
        {
            foreach (var e in DataErrors)
                if (e.Severity == DataSeverity.Error) return true;
            return false;
        }
    }
}
