using DiabloDefenceRemastered.Core.Modules;
using DiabloDefenceRemastered.Core.Save;
using DiabloDefenceRemastered.Core.Sim.Road;
using DiabloDefenceRemastered.Tests.Art;

namespace DiabloDefenceRemastered.Tests.Save;

/// <summary>저장 슬롯(2026-12-28, 설계서 8.3): 따로 쌓이는 진행, 가장 최근 슬롯, 옛 저장 옮기기, 깨진 슬롯.</summary>
public sealed class SaveShelfTests : IDisposable
{
    private readonly TempDir _dir = new();
    private DateTimeOffset _now = new(2026, 12, 28, 9, 0, 0, TimeSpan.Zero);

    private static GameDefs Defs => RealArtDefs.Defs;

    public void Dispose() => _dir.Dispose();

    private SaveShelf Open()
    {
        return SaveShelf.Open(_dir.Path, Defs, () => _now);
    }

    private string File(int slot, string name) => Path.Combine(_dir.Path, "slots", slot.ToString(), name);

    private static RunSnapshot Run(int room = 0) =>
        new RunSession(Defs, GameModules.CreateContext(), new RunStart(3, Defs.Stages.Get("stage_cathedral"), Defs.HeroClasses.Get("sorcerer"), RunOptions.Default, room)).Checkpoint!;

    [Fact]
    public void Fresh_HasThreeEmptySlots_AndNothingToContinue()
    {
        var shelf = Open();
        Assert.Equal([1, 2, 3], shelf.Slots.Select(s => s.Slot));
        Assert.All(shelf.Slots, s => Assert.Equal(SlotState.Empty, s.State));
        Assert.Null(shelf.Latest);
        Assert.Null(shelf.Active);
        Assert.False(shelf.Select(1));
        Assert.False(Directory.Exists(Path.Combine(_dir.Path, "slots")));   // 고르기 전에는 아무것도 쓰지 않는다
    }

    [Fact]
    public void Slots_KeepTheirProgressApart_AndLatestIsTheLastPlayed()
    {
        var shelf = Open();
        shelf.Create(1);
        Assert.Equal("stage_forest", shelf.Book.Place.Stage);
        Assert.False(shelf.Book.Place.Awake);
        shelf.Book.AddMetaShards(40);
        shelf.SavePlace(new PlaceData { Stage = "stage_forest", Awake = true, Leg = 1 }, 65);
        _now = _now.AddMinutes(5);
        shelf.Create(3);
        shelf.SavePlace(new PlaceData { Stage = "stage_shrine", Awake = true }, 10);

        var again = Open();
        Assert.Equal(3, again.Latest);
        var (one, two, three) = (again.Slots[0], again.Slots[1], again.Slots[2]);
        Assert.Equal((SlotState.Ready, "stage_forest", 40, 65), (one.State, one.StageId, one.Shards, one.PlaySeconds));
        Assert.Equal(SlotState.Empty, two.State);
        Assert.Equal((SlotState.Ready, "stage_shrine", 0, 10), (three.State, three.StageId, three.Shards, three.PlaySeconds));

        _now = _now.AddMinutes(5);
        Assert.True(again.Select(1));
        Assert.Equal(1, again.Book.Place.Leg);
        again.Touch(5);
        Assert.Equal(1, Open().Latest);
        Assert.Equal(70, Open().Slots[0].PlaySeconds);
    }

    [Fact]
    public void ReachingTheShrine_FinishesTheTutorial_AndTheRunComesFirst()
    {
        var shelf = Open();
        shelf.Create(2);
        Assert.False(shelf.Book.Data.TutorialDone);
        shelf.SavePlace(new PlaceData { Stage = "stage_shrine", Awake = true, Returned = true }, 0);
        Assert.True(shelf.Book.Data.TutorialDone);
        shelf.SaveRun(Run(3), 0);
        var info = Open().Slots[1];
        Assert.Equal(("stage_cathedral", 4), (info.StageId, info.Room));

        // 죽은 판을 지우면 제사장에서 이어진다
        shelf.Book.DiscardRun();
        Assert.Equal(("stage_shrine", 0), (Open().Slots[1].StageId, Open().Slots[1].Room));
    }

    [Fact]
    public void Create_OverwritesTheSlot_AndDeleteTouchesOnlyOwnFiles()
    {
        var shelf = Open();
        shelf.Create(1);
        shelf.Book.AddMetaShards(9);
        shelf.SaveRun(Run(), 0);
        shelf.Create(1);
        Assert.Equal(0, shelf.Book.MetaShards);
        Assert.False(shelf.Book.HasRun);

        System.IO.File.WriteAllText(File(1, "memo.txt"), "내 메모");
        shelf.Delete(1);
        Assert.Null(shelf.Active);
        Assert.Equal(SlotState.Empty, shelf.Slots[0].State);
        Assert.True(System.IO.File.Exists(File(1, "memo.txt")));
        shelf.Book.AddMetaShards(5);   // 고른 슬롯이 없으면 어디에도 쓰지 않는다
        Assert.False(System.IO.File.Exists(File(1, "save.json")));
    }

    [Fact]
    public void OldSave_MovesToTheFirstSlot_OnlyOnce_AndSettingsStayShared()
    {
        var old = SaveBook.Open(_dir.Path, Defs);
        old.SaveSettings(new SettingsData { ShowMinimap = false, MusicVolume = 0.2f });
        old.AddMetaShards(120);
        var text = System.IO.File.ReadAllText(old.SavePath!);
        System.IO.File.WriteAllText(old.SavePath!, text.Replace("\"tutorial_done\": false", "\"tutorial_done\": true"));

        var shelf = Open();
        Assert.Equal(1, shelf.Latest);
        Assert.Equal((SlotState.Ready, "stage_shrine", 120), (shelf.Slots[0].State, shelf.Slots[0].StageId, shelf.Slots[0].Shards));
        Assert.True(shelf.Select(1));
        Assert.True(shelf.Book.Place.Returned);
        Assert.False(shelf.Common.Settings.ShowMinimap);
        Assert.Equal(0.2f, shelf.Common.Settings.MusicVolume);
        Assert.True(System.IO.File.Exists(old.SavePath));

        shelf.Delete(1);
        Assert.Null(Open().Latest);   // 지운 진행이 옛 저장에서 되살아나지 않는다
    }

    [Fact]
    public void SettingsOnly_IsNotAProgress()
    {
        SaveBook.Open(_dir.Path, Defs).SaveSettings(new SettingsData { Fullscreen = true });
        Assert.Null(Open().Latest);
        Assert.True(Open().Common.Settings.Fullscreen);
    }

    [Fact]
    public void BrokenAndNewerSlots_AreNotContinued()
    {
        var shelf = Open();
        for (var slot = 1; slot <= 3; slot++)
        {
            shelf.Create(slot);
            shelf.SavePlace(new PlaceData { Stage = "stage_shrine", Awake = true }, 1);
        }
        System.IO.File.WriteAllText(File(2, "save.json"), "{ 깨짐");
        var newer = System.IO.File.ReadAllText(File(3, "save.json")).Replace($"\"version\": {SaveData.CurrentVersion}", $"\"version\": {SaveData.CurrentVersion + 1}");
        System.IO.File.WriteAllText(File(3, "save.json"), newer);

        for (var i = 0; i < 2; i++)   // 깨진 것을 .bad 로 옮긴 뒤 다시 켜도 같다
        {
            var again = Open();
            Assert.Equal([SlotState.Ready, SlotState.Damaged, SlotState.Newer], again.Slots.Select(s => s.State));
            Assert.Equal(1, again.Latest);
            Assert.False(again.Select(2));
            Assert.False(again.Select(3));
        }
        Assert.Equal(newer, System.IO.File.ReadAllText(File(3, "save.json")));
        var last = Open();
        last.Delete(2);
        Assert.Equal(SlotState.Empty, last.Slots[1].State);
    }

    [Fact]
    public void InMemory_KeepsSlotsWithoutFiles()
    {
        var shelf = SaveShelf.InMemory(Defs, () => _now);
        shelf.Create(1);
        shelf.SavePlace(new PlaceData { Stage = "stage_forest", Awake = true, Leg = 1 }, 3);
        shelf.Create(2);
        Assert.Equal([SlotState.Ready, SlotState.Ready, SlotState.Empty], shelf.Slots.Select(s => s.State));
        Assert.True(shelf.Select(1));
        Assert.Equal(1, shelf.Book.Place.Leg);
        Assert.Empty(Directory.GetFileSystemEntries(_dir.Path));
    }
}
