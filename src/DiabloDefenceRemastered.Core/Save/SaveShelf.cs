using DiabloDefenceRemastered.Core.Sim.Run;

namespace DiabloDefenceRemastered.Core.Save;

public enum SlotState : byte
{
    Empty,
    /// <summary>이어 할 수 있다.</summary>
    Ready,
    /// <summary>파일이 깨져 읽지 못한다. 지우거나 새로 시작할 수만 있다.</summary>
    Damaged,
    /// <summary>더 새로운 게임이 쓴 저장이라 건드리지 않는다.</summary>
    Newer,
}

/// <summary>저장 슬롯 한 칸을 고르는 데 필요한 것. 파일을 바꾸지 않고 읽은 값이다.</summary>
/// <param name="Slot">1부터.</param>
/// <param name="StageId">이어질 곳의 스테이지(숲길·제사장·납골당). 이어 할 수 없으면 빈 글.</param>
/// <param name="Room">납골당 안에서 멈췄으면 그 방 번호, 아니면 0.</param>
/// <param name="Level">납골당 안에서 멈췄으면 그때 레벨, 아니면 0.</param>
/// <param name="Shards">쓰지 않은 어둠 파편.</param>
/// <param name="Clears">액트의 마지막 보스를 이긴 횟수.</param>
public sealed record SlotInfo(int Slot, SlotState State, string StageId = "", int Room = 0, int Level = 0, string? HeroId = null,
                              int PlaySeconds = 0, DateTimeOffset? LastPlayed = null, int Deaths = 0, int Clears = 0, int Shards = 0);

/// <summary>
/// 저장 슬롯(2026-12-28). 저장 폴더의 <c>save.json</c> 은 모든 슬롯이 함께 쓰는 설정이고, 진행은 <c>slots/&lt;번호&gt;/</c> 의 <c>save.json</c>·<c>run.json</c> 에 슬롯마다 따로 둔다.
/// <list type="bullet">
/// <item>슬롯이 없던 때의 저장은 처음 열 때 1번 슬롯으로 옮긴다(<see cref="Migrate"/>). 원래 파일은 설정으로 계속 쓰므로 남는다.</item>
/// <item>고른 슬롯이 없으면 <see cref="Book"/> 은 메모리에만 있는 빈 저장이다. 폴더가 null 인 개발 옵션 실행은 모든 슬롯이 메모리에만 있다.</item>
/// </list>
/// </summary>
public sealed class SaveShelf
{
    public const int SlotCount = 3;
    public const string SlotsFolder = "slots";

    private readonly string? _dir;
    private readonly GameDefs _defs;
    private readonly Action<string> _log;
    private readonly Func<DateTimeOffset> _clock;
    private readonly SaveBook?[] _memory = new SaveBook?[SlotCount];

    private SaveShelf(string? dir, GameDefs defs, Func<DateTimeOffset> clock, Action<string>? log)
    {
        _dir = dir;
        _defs = defs;
        _log = log ?? (_ => { });
        _clock = clock;
        Common = dir is null ? SaveBook.InMemory(defs, log) : SaveBook.Open(dir, defs, log);
        Book = SaveBook.InMemory(defs, log);
        if (dir is not null) Migrate();
    }

    public static SaveShelf InMemory(GameDefs defs, Func<DateTimeOffset> clock, Action<string>? log = null) => new(null, defs, clock, log);
    public static SaveShelf Open(string dir, GameDefs defs, Func<DateTimeOffset> clock, Action<string>? log = null) => new(dir, defs, clock, log);

    /// <summary>모든 슬롯이 함께 쓰는 설정.</summary>
    public SaveBook Common { get; }
    /// <summary>지금 하는 슬롯의 진행.</summary>
    public SaveBook Book { get; private set; }
    /// <summary>지금 하는 슬롯(1부터). 고르지 않았으면 null.</summary>
    public int? Active { get; private set; }

    public IReadOnlyList<SlotInfo> Slots => [.. Enumerable.Range(1, SlotCount).Select(Peek)];

    /// <summary>가장 최근에 한 슬롯. 이어 할 수 있는 슬롯이 없으면 null.</summary>
    public int? Latest => Slots.Where(s => s.State == SlotState.Ready).OrderByDescending(s => s.LastPlayed ?? DateTimeOffset.MinValue).FirstOrDefault()?.Slot;

    /// <summary>슬롯을 비우고 새로 시작한다. 있던 진행은 지워진다(묻는 것은 화면).</summary>
    public void Create(int slot)
    {
        Delete(slot);
        Book = _dir is null ? _memory[Index(slot)] = SaveBook.InMemory(_defs, _log) : SaveBook.Open(Folder(slot), _defs, _log);
        Active = slot;
        Book.Touch(0, _clock());
        _log($"SAVE slot={slot} 새로 시작");
    }

    /// <summary>슬롯을 골라 이어 한다. 이어 할 수 없는 슬롯이면 거짓이고 지금 슬롯은 그대로다.</summary>
    public bool Select(int slot)
    {
        if (Peek(slot).State != SlotState.Ready) return false;
        Book = _memory[Index(slot)] ?? SaveBook.Open(Folder(slot), _defs, _log);
        Active = slot;
        _log($"SAVE slot={slot} 고름");
        return true;
    }

    public void Delete(int slot)
    {
        _memory[Index(slot)] = null;
        if (Active == slot)
        {
            Active = null;
            Book = SaveBook.InMemory(_defs, _log);
        }
        if (_dir is null || !Directory.Exists(Folder(slot))) return;
        // 저장이 쓰는 파일만 지운다. 사람이 둔 다른 파일이 있으면 폴더째 남긴다.
        foreach (var name in (string[])[SaveBook.SaveFileName, SaveBook.RunFileName])
            foreach (var suffix in (string[])["", SaveBook.BadSuffix, ".tmp"])
                File.Delete(Path.Combine(Folder(slot), name + suffix));
        if (!Directory.EnumerateFileSystemEntries(Folder(slot)).Any()) Directory.Delete(Folder(slot));
        _log($"SAVE slot={slot} 지움");
    }

    /// <summary>지금 하는 슬롯에 멈춘 자리를 남긴다.</summary>
    public void SavePlace(PlaceData place, int seconds) => Book.SavePlace(place, seconds, _clock());

    /// <summary>지금 하는 슬롯에 멈춘 판을 남긴다.</summary>
    public void SaveRun(RunSnapshot run, int seconds)
    {
        Book.SaveRun(run);
        Book.Touch(seconds, _clock());
    }

    /// <summary>지금 하는 슬롯에 플레이 시간만 더한다.</summary>
    public void Touch(int seconds) => Book.Touch(seconds, _clock());

    private SlotInfo Peek(int slot)
    {
        SaveBook book;
        if (Active == slot) book = Book;
        else if (_dir is null)
        {
            if (_memory[Index(slot)] is not { } kept) return new SlotInfo(slot, SlotState.Empty);
            book = kept;
        }
        else
        {
            var path = Path.Combine(Folder(slot), SaveBook.SaveFileName);
            if (!File.Exists(path)) return new SlotInfo(slot, File.Exists(path + SaveBook.BadSuffix) ? SlotState.Damaged : SlotState.Empty);
            book = SaveBook.Open(Folder(slot), _defs, _log);
            if (!File.Exists(path)) return new SlotInfo(slot, SlotState.Damaged);   // 여는 동안 깨진 것을 알고 .bad 로 옮겼다
        }

        var d = book.Data;
        var (stage, room, level) = (book.Place.Stage, 0, 0);
        if (book.PeekRun() is { } run && _defs.Stages.TryGet(run.NextActId, out var act))
        {
            var index = run.Room?.Index ?? 0;
            (stage, room, level) = (act.Id, index < act.Rooms.Count ? act.Rooms[index].Number : index + 1, run.Carry?.Level ?? 1);
        }
        return new SlotInfo(slot, book.ReadOnly ? SlotState.Newer : SlotState.Ready, stage, room, level, d.LastHero, d.PlaySeconds, d.LastPlayed,
                            d.Deaths, d.ActClears.Values.Sum(), d.MetaShards);
    }

    /// <summary>
    /// 슬롯이 없던 때의 저장을 1번 슬롯으로 옮긴다. <c>slots</c> 폴더가 한 번이라도 생겼으면 다시 하지 않는다. 그래서 슬롯을 지워도 옛 진행이 되살아나지 않는다.
    /// </summary>
    private void Migrate()
    {
        var slots = Path.Combine(_dir!, SlotsFolder);
        if (Common.ReadOnly || Directory.Exists(slots) || Common.SavePath is not { } save || !File.Exists(save)) return;
        var d = Common.Data;
        if (d.Records.Count == 0 && d.MetaShards == 0 && d.MetaRanks.Count == 0 && d.Milestones.Count == 0 && d.Deaths == 0) return;
        // 옮기다 꺼져도 반만 옮긴 슬롯이 남지 않게, 다 옮긴 폴더의 이름을 마지막에 바꾼다
        var half = slots + ".tmp";
        if (Directory.Exists(half)) Directory.Delete(half, recursive: true);
        Directory.CreateDirectory(Path.Combine(half, "1"));
        File.Copy(save, Path.Combine(half, "1", SaveBook.SaveFileName));
        Directory.Move(half, slots);
        SaveBook.Open(Folder(1), _defs, _log).Touch(0, new DateTimeOffset(File.GetLastWriteTimeUtc(save)));
        _log("SAVE 슬롯이 없던 때의 저장을 slot=1 로 옮겼다");
    }

    private string Folder(int slot) => Path.Combine(_dir!, SlotsFolder, (Index(slot) + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));

    private static int Index(int slot) => slot is >= 1 and <= SlotCount ? slot - 1 : throw new ArgumentOutOfRangeException(nameof(slot), slot, $"슬롯은 1~{SlotCount}");
}
