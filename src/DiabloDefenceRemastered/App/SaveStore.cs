using DiabloDefenceRemastered.Core.Save;

namespace DiabloDefenceRemastered.App;

/// <summary>
/// 저장 서비스 (설계서 8.3, 계약 <see cref="ISaveService"/>, WP7). 본문은 Core <see cref="SaveShelf"/>(슬롯)와 <see cref="SaveBook"/>(슬롯 하나)이고, 여기서는 위치와 계약 형 옮기기만 한다.
/// 위치: <c>--save-dir</c> 또는 <c>%LOCALAPPDATA%\DiabloDefenceRemastered</c>. 개발 옵션 실행인데 <c>--save-dir</c> 가 없으면 메모리에만(읽지도 쓰지도 않음).
/// </summary>
public sealed class SaveStore : ISaveService
{
    private readonly SaveShelf _shelf;

    private SaveStore(SaveShelf shelf) => _shelf = shelf;

    /// <summary>지금 하는 슬롯의 진행.</summary>
    private SaveBook Book => _shelf.Book;

    /// <summary>사용자 저장 폴더(<c>%LOCALAPPDATA%\DiabloDefenceRemastered</c>).</summary>
    public static string UserDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DiabloDefenceRemastered");

    /// <param name="saveDir"><c>--save-dir</c>(없으면 null).</param>
    /// <param name="protect">개발 옵션 실행이고 <c>--save-dir</c> 가 없음 — 메모리에만.</param>
    public static SaveStore Create(string? saveDir, bool protect, GameDefs defs, IAppLog log)
    {
        if (protect)
        {
            log.Info("SAVE memory_only=1 (개발 옵션 실행 — 사용자 저장을 읽지도 쓰지도 않는다)");
            return new SaveStore(SaveShelf.InMemory(defs, () => DateTimeOffset.UtcNow, log.Info));
        }
        var dir = saveDir ?? UserDir;
        var shelf = SaveShelf.Open(dir, defs, () => DateTimeOffset.UtcNow, log.Info);
        log.Info($"SAVE dir=\"{dir}\" read_only={(shelf.Common.ReadOnly ? 1 : 0)}");
        return new SaveStore(shelf);
    }

    public GameSettings Settings
    {
        get
        {
            var s = _shelf.Common.Settings;
            return new GameSettings
            {
                Fullscreen = s.Fullscreen,
                ScreenShake = s.ScreenShake,
                ShowMinimap = s.ShowMinimap,
                ShowDamageNumbers = s.ShowDamageNumbers,
                RemasterSprites = s.RemasterSprites,
                SeeThroughWalls = s.SeeThroughWalls,
                AmbientOcclusion = s.AmbientOcclusion,
                SoftShadows = s.SoftShadows,
                Vsync = s.Vsync,
                FrameLimit = s.FrameLimit,
                Brightness = s.Brightness,
                Bloom = s.Bloom,
                TiltShift = s.TiltShift,
                Fxaa = s.Fxaa,
                FilmGrain = s.FilmGrain,
                Resolution = s.Resolution,
                MasterVolume = s.MasterVolume,
                SfxVolume = s.SfxVolume,
                MusicVolume = s.MusicVolume,
                VoiceVolume = s.VoiceVolume,
            };
        }
    }

    public int TotalGold => Book.TotalGold;
    public string? LastHero => Book.LastHero;

    public void SaveSettings(GameSettings settings) => _shelf.Common.SaveSettings(new SettingsData
    {
        Fullscreen = settings.Fullscreen,
        ScreenShake = settings.ScreenShake,
        ShowMinimap = settings.ShowMinimap,
        ShowDamageNumbers = settings.ShowDamageNumbers,
        RemasterSprites = settings.RemasterSprites,
        SeeThroughWalls = settings.SeeThroughWalls,
        AmbientOcclusion = settings.AmbientOcclusion,
        SoftShadows = settings.SoftShadows,
        Vsync = settings.Vsync,
        FrameLimit = settings.FrameLimit,
        Brightness = settings.Brightness,
        Bloom = settings.Bloom,
        TiltShift = settings.TiltShift,
        Fxaa = settings.Fxaa,
        FilmGrain = settings.FilmGrain,
        Resolution = settings.Resolution,
        MasterVolume = settings.MasterVolume,
        SfxVolume = settings.SfxVolume,
        MusicVolume = settings.MusicVolume,
        VoiceVolume = settings.VoiceVolume,
    });

    public void RecordResult(RunResult result) => Book.RecordResult(new RunResultData(
        result.StartActId, result.HeroClassId, result.Victory, result.Reached, result.ReachedActId, result.RunTime, result.Level, result.Kills, result.Gold));

    public void SetLastHero(string heroClassId) => Book.SetLastHero(heroClassId);

    public int MetaShards => Book.MetaShards;
    public int ActClears(string actId) => Book.ActClears(actId);
    public bool AnyRunEnded => Book.AnyRecord;
    public IReadOnlyDictionary<string, int> MetaRanks => Book.MetaRanks;
    public void AddMetaShards(int amount) => Book.AddMetaShards(amount);
    public void SetMeta(IReadOnlyDictionary<string, int> ranks, int shards) => Book.SetMeta(ranks, shards);
    public IReadOnlyCollection<string> Milestones => Book.Milestones;
    public WeaponDef[] PendingSpells => Book.PendingSpells;
    public bool ChooseSpell(string id) => Book.ChooseSpell(id);
    public bool ResetProgression() => Book.ResetProgression();
    public RunEndSaved RecordRunEnd(int shards, string? clearedActId, IReadOnlyList<string>? milestones = null, FallenData? fallen = null) =>
        Book.RecordRunEnd(shards, clearedActId, milestones, fallen);

    public RunRecord? BestRecord(string startActId, string heroClassId) =>
        Book.BestRecord(startActId, heroClassId) is { } r ? new RunRecord(r.BestDepth, r.Victory, r.BestTime, r.Level, r.Kills) : null;

    public IReadOnlyList<SlotInfo> Slots => _shelf.Slots;
    public int? ActiveSlot => _shelf.Active;
    public int? LatestSlot => _shelf.Latest;
    public void Create(int slot) => _shelf.Create(slot);
    public bool Select(int slot) => _shelf.Select(slot);
    public void Delete(int slot) => _shelf.Delete(slot);

    public PlaceData Place => Book.Place;
    public StageDef? Hub => Book.Hub;
    public void SavePlace(PlaceData place, int seconds) => _shelf.SavePlace(place, seconds);
    public void AddPlayTime(int seconds) => _shelf.Touch(seconds);

    public bool HasRun => Book.HasRun;
    public RunSnapshot? PeekRun() => Book.PeekRun();
    public void SaveRun(RunSnapshot snapshot, int seconds) => _shelf.SaveRun(snapshot, seconds);
    public void DiscardRun() => Book.DiscardRun();
    public void RejectRun(string why) => Book.RejectRun(why);
}
