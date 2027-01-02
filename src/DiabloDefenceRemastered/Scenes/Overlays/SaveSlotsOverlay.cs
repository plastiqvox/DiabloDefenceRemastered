using System.Globalization;
using DiabloDefenceRemastered.Core.Save;
using DiabloDefenceRemastered.Rendering;
using DiabloDefenceRemastered.UI;

namespace DiabloDefenceRemastered.Scenes.Overlays;

/// <summary>새 게임과 불러오기가 같은 자리에서 세 슬롯을 보여 준다. 삭제는 불러오기에서만 한다.</summary>
public sealed class SaveSlotsOverlay(GameFlow flow, bool newGame, Action<IReadOnlyList<SlotInfo>> refreshTitle) : IScene
{
    private static readonly RectF Back = new(762, 57, 856, 89);
    private static readonly Rgb Warning = new(235, 151, 122);
    private readonly MenuList _menu = new(480, 110, spacing: 101, width: 768);
    private IReadOnlyList<SlotInfo> _slots = [];
    private SceneStack? _stack;
    private ConfirmDialog? _confirm;
    private long _ignoreClickUntil;
    private Vector2? _mouse;
    private string? _notice;

    public bool PausesBelow => true;
    public bool DrawsBelow => false;

    public void Enter(SceneStack stack)
    {
        _stack = stack;
        Refresh();
        flow.LogScene("SaveSlots");
    }

    public void Exit() { }

    private void Refresh()
    {
        _slots = flow.App.Save.Slots;
        refreshTitle(_slots);
        _menu.SetItems(_slots.Select(s => new MenuItem("", CanFocus(s))));
        // 새 게임은 빈 곳을 먼저 가리킨다. 손상된 저장도 삭제할 수 있어야 한다.
        var first = newGame ? SlotState.Empty : SlotState.Ready;
        for (var i = 0; i < _slots.Count; i++)
            if (_slots[i].State == first) { _menu.SetFocus(i); break; }
    }

    private bool CanFocus(SlotInfo slot) => slot.State switch
    {
        SlotState.Empty => newGame,
        SlotState.Ready or SlotState.Damaged => true,
        _ => false,
    };

    private SlotInfo? Selection => _menu.Items.Count > 0 && _menu.Items[_menu.Focus].Enabled ? _slots[_menu.Focus] : null;
    private bool Hover(RectF box) => _mouse is { } p && box.Contains(p);
    private static RectF DeleteBox(RectF row) => new(774, row.Center.Y - 16, 846, row.Center.Y + 16);

    public void FixedTick(in AppTick t, InputFrame input)
    {
        flow.Now = t;
        _mouse = flow.MouseVirtual(input);
        var click = input.IsPressed(UiButtons.Click);
        if (_confirm is { } dialog)
        {
            // 슬롯을 더블클릭한 자리에 덮어쓰기 버튼이 나타나도 곧장 확정하지 않는다.
            if (click && t.Value < _ignoreClickUntil && !input.IsPressed(UiButtons.Cancel)) return;
            if (dialog.Update(input, _mouse, flow.App.Audio) is not { } accepted) return;
            _confirm = null;
            _menu.ResetMouse();
            if (accepted && Selection is { State: SlotState.Ready or SlotState.Damaged } target)
            {
                if (newGame) _stack?.Reset(flow.Journey.Begin(target.Slot));
                else
                {
                    flow.App.Save.Delete(target.Slot);
                    Refresh();
                }
            }
            return;
        }

        if (input.IsPressed(UiButtons.Cancel) || click && Hover(Back))
        {
            _stack?.Pop();
            return;
        }
        var pick = _menu.Update(input, _mouse, out var moved);
        if (moved) flow.App.Audio?.PlayUi("menu_move");
        if (pick >= 0) _menu.SetFocus(pick);
        if (moved || pick >= 0) _notice = null;
        if (Selection is not { } slot) return;
        var delete = !newGame && (input.IsPressed(UiButtons.Skip) || click && Hover(DeleteBox(_menu.ItemRect(_menu.Focus))));
        if (!delete && (pick < 0 || !newGame && slot.State != SlotState.Ready)) return;

        flow.App.Audio?.PlayUi("menu_select");
        if (delete || newGame && slot.State != SlotState.Empty)
        {
            _ignoreClickUntil = newGame && click ? t.Value + 20 : 0;
            _notice = null;
            var detail = slot.State == SlotState.Damaged ? "손상된 저장" : RunText.SlotPlace(flow.Defs, slot);
            _confirm = new ConfirmDialog(delete ? $"{slot.Slot}번 슬롯을 삭제할까요?" : $"{slot.Slot}번 슬롯을 덮어쓸까요?",
                detail, "이 슬롯의 모든 진행 기록이 사라집니다. 되돌릴 수 없습니다.", delete ? "삭제" : "덮어쓰고 시작");
        }
        else if (newGame) _stack?.Reset(flow.Journey.Begin(slot.Slot));
        else if (flow.Journey.Resume(slot.Slot) is { } scene) _stack?.Reset(scene);
        else _notice = "저장을 읽을 수 없습니다. 슬롯 목록을 다시 열어 주세요.";
    }

    public void Draw(RenderContext rc, float alpha)
    {
        if (flow.Canvas is not { } c) return;
        c.Begin(rc);
        OssuaryBackdrop.Draw(c, flow.App, (float)flow.Now.Seconds);
        Ui.Backdrop(c, new RectF(76, 40, 884, 500), .38f);
        var title = newGame ? "새 게임" : "불러오기";
        Ui.FadingLines(c, 480, 69, c.MeasureText(title, 26).X / 2 + 17, 182);
        Ui.Centered(c, title, 480, 69 - Ui.TextCenter(c, 26), 26, Theme.Focus);
        Ui.Centered(c, newGame ? "새로 시작할 슬롯을 선택하세요." : "이어 할 슬롯을 선택하세요.", 480, 86, 14, Theme.TextDim);
        var back = _confirm is null && Hover(Back);
        if (back) Ui.MenuFocus(c, Back, c.MeasureText("돌아가기", 14).X);
        Ui.Centered(c, "돌아가기", Back.Center.X, Back.Center.Y - Ui.TextCenter(c, 14), 14, back ? Theme.Focus : Theme.TextDim);
        for (var i = 0; i < _slots.Count; i++) DrawSlot(c, _slots[i], _menu.ItemRect(i));
        DrawHints(c);
        _confirm?.Draw(c);
        c.End();
    }

    private void DrawSlot(UiCanvas c, SlotInfo slot, RectF row)
    {
        var focus = Selection == slot;
        var tint = focus ? Theme.Focus : slot.State == SlotState.Empty ? Theme.TextDim : Theme.Text;
        var y = row.Center.Y;
        // 구분선은 고정하고 선택한 줄의 번호와 장소만 밝힌다.
        if (slot.Slot > 1) c.Fill(new RectF(row.X0 + 8, row.Y0 - 2, row.X1 - 8, row.Y0 - 2 + 1f / c.Scale), Theme.PanelEdge, .55f);
        if (focus)
        {
            if (c.Primitives?.Light is { } light)
            {
                // 왼쪽에 빛의 중심을 두고 오른쪽 기록까지 서서히 흐려진다.
                var mid = light.Width / 2;
                var glow = new Rgb(112, 39, 24);
                c.Texture(light, new RectI(0, 0, mid, light.Height), new RectF(row.X0, row.Y0, 196, row.Y1), glow, .54f);
                c.Texture(light, new RectI(mid, 0, light.Width, light.Height), new RectF(196, row.Y0, row.X1, row.Y1), glow, .54f);
            }
            Ui.Jewel(c, row.X0 + 11, y);
        }
        Ui.Centered(c, $"{slot.Slot:00}", 139, y - Ui.TextCenter(c, 26), 26, focus ? Theme.PaleGold : Theme.Brass, focus ? 1 : .7f);
        c.Fill(new RectF(175, y - 19, 175 + 1f / c.Scale, y + 19), Theme.Brass, focus ? .65f : .28f);

        switch (slot.State)
        {
            case SlotState.Empty:
                c.Text("빈 슬롯", new Vector2(196, y - Ui.TextCenter(c, 18)), 18, tint, CanFocus(slot) ? 1 : .65f);
                return;
            case SlotState.Newer:
                Line("새 버전에서 저장됨", 18, 19, Theme.TextDim);
                Line("현재 버전에서는 열거나 변경할 수 없습니다.", 55, 14, Theme.TextDim);
                return;
            case SlotState.Damaged:
                Line("손상된 저장", 18, 20, Warning);
                Line(newGame ? "기존 기록을 덮어쓰고 새로 시작할 수 있습니다." : "이어 할 수 없습니다. 삭제만 가능합니다.", 55, 14, Theme.TextDim);
                break;
            case SlotState.Ready:
                Line(RunText.SlotPlace(flow.Defs, slot), 18, 22, tint);
                var seconds = Math.Max(0, slot.PlaySeconds);
                var time = $"{seconds / 3600}:{seconds / 60 % 60:00}:{seconds % 60:00}";
                var last = slot.LastPlayed?.ToLocalTime().ToString("yyyy.MM.dd  HH:mm", CultureInfo.InvariantCulture) ?? "—";
                Line($"플레이  {time}    ·    {last}", 55, 14, Theme.TextDim);
                Stat("사망", slot.Deaths, 554, Theme.Text);
                Stat("승리", slot.Clears, 634, Theme.Text);
                Stat("어둠 파편", slot.Shards, 719, Theme.Shards, Insignia.Shards);
                break;
        }
        if (!newGame)
        {
            var box = DeleteBox(row);
            var over = _confirm is null && Hover(box);
            // 행 중심이 반 픽셀에 걸려도 960×540에서 위아래 테가 사라지지 않게 한다.
            box = box with { Y0 = MathF.Floor(box.Y0), Y1 = MathF.Ceiling(box.Y1) };
            if (over) c.Fill(box, Theme.DarkRed, .48f);
            Ui.Outline(c, box, over ? Warning : Theme.PanelEdge, over ? 1 : .56f);
            Ui.Centered(c, "삭제", box.Center.X, y - Ui.TextCenter(c, 15), 15, over ? Theme.Focus : Theme.TextDim);
        }

        void Line(string text, float y, float size, Rgb color)
        {
            var line = Ui.FitLine(c, text, 313, size);
            c.Text(line.Text, new Vector2(196, row.Y0 + y), line.Size, color);
        }

        void Stat(string label, int value, float center, Rgb color, Insignia? icon = null)
        {
            var labelX = center;
            if (icon is { } mark && HudInsignia.Sheet(flow.App) is { } sheet)
            {
                var x = center - c.MeasureText(label, 14).X * .5f - 2;
                HudInsignia.Draw(c, sheet, mark, new Vector2(x, row.Y0 + 21 + Ui.TextCenter(c, 14)), 16, Rgb.White);
                labelX += 9;
            }
            Ui.Centered(c, label, labelX, row.Y0 + 21, 14, Theme.TextDim);
            var line = Ui.FitLine(c, RunText.Number(value), 76, 18);
            Ui.Centered(c, line.Text, center, row.Y0 + 51, line.Size, color);
        }
    }

    private void DrawHints(UiCanvas c)
    {
        var slot = Selection;
        var note = _notice ?? slot switch
        {
            null => newGame ? "새로 시작할 수 있는 슬롯이 없습니다." : "불러올 수 있는 저장이 없습니다.",
            { State: SlotState.Empty } => "숲길에서 시작합니다. 진행 상황은 자동으로 저장됩니다.",
            _ when newGame => "새로 시작하면 선택한 슬롯의 기록을 덮어씁니다.",
            { State: SlotState.Damaged } => "손상된 저장은 삭제할 수 있습니다.",
            { Room: > 0 } => "이 방의 처음부터 이어 합니다.",
            _ => "마지막으로 저장된 곳에서 이어 합니다.",
        };
        var warn = _notice is not null || slot?.State == SlotState.Damaged || newGame && slot?.State == SlotState.Ready;
        Ui.Centered(c, note, 480, 420, 14, warn ? Warning : Theme.TextDim);
        Ui.FadingLines(c, 480, 451, 0, 324, .72f);
        var hints = slot is null ? "" : "[↑] [↓] 슬롯 선택      ";
        if (slot is not null && newGame) hints += slot.State == SlotState.Empty ? "[Enter] 시작      " : "[Enter] 덮어쓰기      ";
        if (!newGame && slot?.State == SlotState.Ready) hints += "[Enter] 이어하기      ";
        if (!newGame && slot is not null) hints += "[X] 삭제      ";
        Ui.HintCentered(c, hints + "[Esc] 뒤로", 480, 464, 14, Theme.Text);
    }
}
