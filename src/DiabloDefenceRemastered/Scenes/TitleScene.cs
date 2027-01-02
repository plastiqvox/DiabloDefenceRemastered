using DiabloDefenceRemastered.Core.Assets;
using DiabloDefenceRemastered.Core.Save;
using DiabloDefenceRemastered.Scenes.Overlays;
using DiabloDefenceRemastered.UI;

namespace DiabloDefenceRemastered.Scenes;

/// <summary>
/// 타이틀. 이어하기는 가장 최근에 플레이한 슬롯의 저장 지점으로 돌아간다.
/// 새 게임과 불러오기는 슬롯 목록을 연다. 모두 비어 있으면 불러오기를 숨긴다.
/// 자동 조작은 슬롯을 고르지 않고 바로 납골당에 들어간다.
/// </summary>
public sealed class TitleScene(GameFlow flow) : IScene
{
    private readonly MenuList _menu = new(190, 274, spacing: 34, width: 250) { TextSize = 20 };
    private readonly TitleArt _art = new();
    private SceneStack? _stack;
    private SlotInfo? _latest;
    private bool _resumeFailed;
    private long _enterTick;

    private enum Item { Continue, NewGame, LoadGame, Lore, SoundCatalog, Settings, Quit }
    private readonly List<Item> _items = [];

    public bool PausesBelow => false;
    public bool DrawsBelow => false;
    public MenuList Menu => _menu;

    public void Enter(SceneStack stack)
    {
        flow.App.Audio?.StopDialogue();
        _stack = stack;
        _enterTick = flow.Now.Value;
        BuildMenu(flow.App.Save.Slots);
        flow.LogScene("Title");
        flow.App.Audio?.PlayMusic("title");
    }

    public void Exit() => _art.Dispose();

    private void BuildMenu(IReadOnlyList<SlotInfo> slots)
    {
        // LatestSlot도 파일을 읽으므로 같은 목록에서 최근 슬롯과 표시할 내용을 함께 고른다.
        _latest = slots.Where(s => s.State == SlotState.Ready).MaxBy(s => s.LastPlayed ?? DateTimeOffset.MinValue);
        _resumeFailed = false;
        var previous = _items.Count > 0 ? _items[_menu.Focus] : Item.Continue;
        _items.Clear();
        var labels = new List<MenuItem>();
        void Add(Item item, string label)
        {
            _items.Add(item);
            labels.Add(new MenuItem(label));
        }
        if (_latest is not null) Add(Item.Continue, "이어하기");
        Add(Item.NewGame, "새 게임");
        if (slots.Any(s => s.State != SlotState.Empty)) Add(Item.LoadGame, "불러오기");
        Add(Item.Lore, "로어");
#if TEMP_SOUND_CATALOG
        Add(Item.SoundCatalog, "사운드 표");
#endif
        Add(Item.Settings, "설정");
        Add(Item.Quit, "종료");
        _menu.SetItems(labels);
        _menu.SetFocus(Math.Max(0, _items.IndexOf(previous)));
        _menu.ResetMouse();
        _menu.Top = _latest is not null ? 258 : _items.Count >= 6 ? 254 : 268;
    }

    public void FixedTick(in AppTick t, InputFrame input)
    {
        flow.Now = t;
        var pick = _menu.Update(input, flow.MouseVirtual(input), out var moved);
        if (moved) flow.App.Audio?.PlayUi("menu_move");
        if (pick >= 0) Choose(_items[pick]);
    }

    /// <summary>자동 조작은 숲길과 제사장을 거치지 않고 바로 납골당에 들어간다.</summary>
    public void AutoStep(IAutoplayDriver bot)
    {
        if (bot.Ready(this)) _stack?.Replace(flow.Journey.Descend(flow.ResolveHero()));
    }

    private void Choose(Item item)
    {
        flow.App.Audio?.PlayUi("menu_select");
        switch (item)
        {
            case Item.Continue:
                if (_latest is { } slot && flow.Journey.Resume(slot.Slot) is { } scene) _stack?.Reset(scene);
                else _resumeFailed = true;
                break;
            case Item.NewGame:
            case Item.LoadGame:
                _stack?.Push(new SaveSlotsOverlay(flow, item == Item.NewGame, BuildMenu));
                break;
            case Item.Lore:
                _stack?.Push(new LoreOverlay(flow));
                break;
            case Item.SoundCatalog:
                _stack?.Push(new SoundCatalogOverlay(flow));
                break;
            case Item.Settings:
                _stack?.Push(new SettingsOverlay(flow));
                break;
            case Item.Quit:
                flow.Quit();
                break;
        }
    }

    /// <summary>
    /// 꺼진 내용 한 줄(기획 12.5, 설계서 1.4 끝 — <c>ContentAvailability.Disabled(defs).Any</c> 일 때만). 앞말은 건너뛴 이유로:
    /// <c>없음</c>·<c>--skip-bundles</c> → <c>헬파이어 자원 없음</c>, 그 밖(열 수 없음·판 다름) → <c>헬파이어 자원을 읽지 못함 — &lt;MPQ&gt;</c>.
    /// </summary>
    public static string? DisabledLine(ContentAvailability content, GameDefs defs)
    {
        var d = content.Disabled(defs);
        if (!d.Any) return null;
        var names = new List<string>();
        foreach (var h in d.Heroes) names.Add(h.Name.Length > 0 ? h.Name : h.Id);
        foreach (var s in d.Stages) names.Add(RunText.ActName(s));
        var unreadable = new List<string>();
        foreach (var b in d.Bundles)
            if (content.Skipped(b) is { } skip && skip.Reason is not (ManifestSkippedBundle.ReasonMissing or ManifestSkippedBundle.ReasonSkipped))
                unreadable.Add(skip.Mpq);
        var head = unreadable.Count > 0 ? $"헬파이어 원본 파일을 읽지 못함({string.Join(", ", unreadable)})" : "헬파이어 원본 파일 없음";
        return $"{head} — {string.Join("·", names)} 사용 불가";
    }

    public void Draw(RenderContext rc, float alpha)
    {
        if (flow.Canvas is not { } c) return;
        c.Begin(rc);
        _art.Draw(c, flow.App, _menu, (flow.Now.Value - _enterTick) / (double)World.TicksPerSecond);

        if (_latest is { } slot)
        {
            var label = _resumeFailed ? "저장을 읽을 수 없습니다. 불러오기에서 확인하세요."
                                      : $"슬롯 {slot.Slot}   ·   {RunText.SlotPlace(flow.Defs, slot)}";
            var line = Ui.FitLine(c, label, 320, _resumeFailed ? 15 : 13.5f);
            Ui.Centered(c, line.Text, _menu.CenterX, _menu.Top - 23, line.Size, _resumeFailed ? Theme.Focus : Theme.TextDim);
        }
        if (DisabledLine(flow.Content, flow.Defs) is { } off)
        {
            var line = Ui.FitLine(c, off, 680, Theme.SmallText);
            c.Text(line.Text, new Vector2(64, 506), line.Size, Theme.TextDim);
        }
        c.End();
    }
}
