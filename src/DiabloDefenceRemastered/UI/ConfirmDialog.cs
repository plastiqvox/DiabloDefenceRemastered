using DiabloDefenceRemastered.Rendering;

namespace DiabloDefenceRemastered.UI;

/// <summary>되돌릴 수 없는 선택은 창을 열 때마다 취소에서 시작한다.</summary>
internal sealed class ConfirmDialog(string question, string detail, string warning, string action)
{
    private readonly MenuList _menu = Choices(action);

    private static MenuList Choices(string action)
    {
        var menu = new MenuList(480, 269, 35, 240) { TextSize = 18 };
        menu.SetItems([new MenuItem("취소"), new MenuItem(action)]);
        return menu;
    }

    /// <summary>아직 고르지 않았으면 null, 취소하면 false.</summary>
    public bool? Update(InputFrame input, Vector2? mouse, IAudioServices? audio)
    {
        if (input.IsPressed(UiButtons.Cancel | UiButtons.Pause)) return false;
        var pick = _menu.Update(input, mouse, out var moved);
        if (moved) audio?.PlayUi("menu_move");
        if (pick < 0) return null;
        audio?.PlayUi("menu_select");
        return pick == 1;
    }

    public void Draw(UiCanvas c)
    {
        Ui.Backdrop(c, new RectF(246, 155, 714, 385), .78f);
        Line(question, 173, 23, Theme.Focus);
        Line(detail, 207, 16, Theme.Text);
        Line(warning, 231, 15, new Rgb(240, 154, 124));
        Ui.Rule(c, 278, 682, 257, Theme.Brass);
        _menu.Draw(c);
        Ui.HintCentered(c, "[↑] [↓] 이동     [Enter] 선택     [Esc] 취소", 480, 350, 14, Theme.TextDim);

        void Line(string text, float y, float size, Rgb color)
        {
            var line = Ui.FitLine(c, text, 428, size);
            Ui.Centered(c, line.Text, 480, y, line.Size, color);
        }
    }
}
