using DiabloDefenceRemastered.Core.Sim.Progression;
using DiabloDefenceRemastered.Rendering;
using DiabloDefenceRemastered.UI;

namespace DiabloDefenceRemastered.Scenes;

/// <summary>승리 직후와 마을 입장 시 같은 미사용 해금 기회를 보여 준다. 두 번 확인해야 저장한다.</summary>
internal sealed class SpellChoice(GameFlow flow)
{
    private readonly MenuList _menu = new(480, 157, spacing: 56, width: 432);
    private WeaponDef[] _options = [];
    private int _armed = -1;
    private string? _error;
    private string? _learned;
    private long _noticeEnd;

    public void Open()
    {
        _options = flow.App.Save.PendingSpells;
        _armed = -1;
        _error = null;
        _menu.Top = 270 - _options.Length * _menu.Spacing / 2;
        _menu.SetItems(_options.Select(w => new MenuItem(w.Name)));
    }

    public bool Handle(InputFrame input, Vector2? mouse)
    {
        if (_options.Length == 0) return false;
        if (input.IsPressed(UiButtons.Pause) || input.IsPressed(UiButtons.Cancel))
        {
            _options = [];
            return true;
        }
        var pick = _menu.Update(input, mouse, out var moved);
        if (moved)
        {
            _armed = -1;
            _error = null;
            flow.App.Audio?.PlayUi("menu_move");
        }
        if (pick < 0) return true;
        _menu.SetFocus(pick);
        flow.App.Audio?.PlayUi("menu_select");
        if (_armed != pick) _armed = pick;
        else if (flow.App.Save.ChooseSpell(_options[pick].Id))
        {
            _learned = $"{_options[pick].Name} 영구 해금";
            _noticeEnd = flow.Now.Value + 2 * World.TicksPerSecond;
            Open();
        }
        else _error = "저장에 실패했습니다. 다시 선택하세요.";
        return true;
    }

    private static string Effect(WeaponDef spell) => spell.Id switch
    {
        "meteor" => "운석이 떨어진 자리에 용암이 남습니다.",
        "blizzard" => "눈보라가 범위 안의 적을 거듭 공격합니다.",
        "frozen_orb" => "날아가는 구체가 사방에 얼음 화살을 쏩니다.",
        "thunder_storm" => "주변 적에게 주기적으로 벼락을 내립니다.",
        _ => SkillInfo.ElementName(spell.Element),
    };

    public void Draw(UiCanvas c)
    {
        if (_options.Length == 0)
        {
            if (_learned is not null && flow.Now.Value < _noticeEnd)
            {
                Ui.Panel(c, new RectF(350, 242, 610, 294));
                Ui.Centered(c, _learned, 480, 256, 17, Theme.Focus);
            }
            return;
        }
        var top = _menu.Top;
        var bottom = Theme.Height - top;
        Ui.Backdrop(c, new RectF(237, top - 90, 723, bottom + 80), 0.78f);
        Ui.Centered(c, $"제{_options[0].Circle}서클의 비전", 480, top - 75, 23, Theme.Gold);
        Ui.Centered(c, "영구 해금할 주문을 고르세요. 다음 도전부터 마법서에 등장합니다.", 480, top - 39, 13, Theme.Text);
        for (var i = 0; i < _options.Length; i++)
        {
            var spell = _options[i];
            var row = _menu.ItemRect(i);
            var selected = _menu.Focus == i;
            if (selected)
            {
                c.Fill(row, Theme.DarkRed, 0.46f);
                Ui.Stud(c, row.X1 - 15, row.Center.Y, Theme.Focus);
            }
            Ui.Rule(c, row.X0, row.X1, row.Y0, selected ? Theme.Brass : Theme.PanelEdge);
            var icon = new RectF(row.X0 + 8, row.Y0 + 5, row.X0 + 50, row.Y0 + 47);
            UiRelief.Slot(c, icon, selected, 1);
            Ui.Icon(c, flow.Defs, spell.Icon, icon.Inflate(-2));
            c.Text(spell.Name, new Vector2(row.X0 + 63, row.Y0 + 5), 16, selected ? Theme.Focus : Theme.Text);
            Ui.Right(c, SkillInfo.ElementName(spell.Element), row.X1 - 32, row.Y0 + 7, 13, Theme.Gold);
            c.Text(Effect(spell), new Vector2(row.X0 + 63, row.Y0 + 28), 13, Theme.TextDim);
        }
        Ui.Rule(c, 264, 696, bottom - 4, Theme.Brass);
        var hint = _armed < 0 ? "[Enter] 선택" : $"[Enter] {_options[_armed].Name} 영구 해금 확정";
        Ui.HintCentered(c, _error ?? hint, 480, bottom + 9, 15, Theme.Focus);
        Ui.HintCentered(c, "[Esc] 나중에 마을에서 선택", 480, bottom + 37, 13, Theme.TextDim);
    }
}
