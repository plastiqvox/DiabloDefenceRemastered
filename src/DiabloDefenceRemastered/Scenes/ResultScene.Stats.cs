using DiabloDefenceRemastered.Core.Sim.Progression;
using DiabloDefenceRemastered.Rendering;
using DiabloDefenceRemastered.UI;

namespace DiabloDefenceRemastered.Scenes;

public sealed partial class ResultScene
{
    private static readonly string[] Tabs = ["전투 기록", "주문 분석", "성장 기록"];
    private const int SpellRows = 5;
    private int _tab, _page;
    private int Pages => Math.Max(1, (summary.Weapons.Count + SpellRows - 1) / SpellRows);
    private static RectF TabBox(int i) => new(240 + i * 160, 136, 400 + i * 160, 165);
    private static RectF ArrowBox(int dir) => dir < 0 ? new(208, 136, 240, 165) : new(720, 136, 752, 165);
    private static readonly RectF PageBox = new(310, 284, 650, 311);

    internal void PreviewTab(int tab, Vector2? mouse = null)
    {
        _tab = tab;
        _mouse = mouse;
    }

    private bool ChangeTab(InputFrame input)
    {
        var next = _tab;
        bool Arrow(int dir) => input.IsPressed(UiButtons.Click) && _mouse is { } pos && ArrowBox(dir).Contains(pos);
        if (input.IsPressed(UiButtons.Left) || Arrow(-1)) next = (_tab + Tabs.Length - 1) % Tabs.Length;
        if (input.IsPressed(UiButtons.Right) || Arrow(1)) next = (_tab + 1) % Tabs.Length;
        if (input.IsPressed(UiButtons.Click) && _mouse is { } m)
            for (var i = 0; i < Tabs.Length; i++)
                if (TabBox(i).Contains(m)) next = i;

        if (next != _tab) (_tab, _page) = (next, 0);
        else if (_tab == 1 && Pages > 1 && (input.IsPressed(UiButtons.Minimap) ||
                 input.IsPressed(UiButtons.Click) && _mouse is { } p && PageBox.Contains(p)))
            _page = (_page + 1) % Pages;
        else return false;
        flow.App.Audio?.PlayUi("menu_move");
        return true;
    }

    private static float Fit(UiCanvas c, string text, float size, float width) =>
        size * MathF.Min(1, width / MathF.Max(1, c.MeasureText(text, size).X));

    private static string Number(float value) => RunText.Number((long)MathF.Round(value));
    private static string Percent(float part, float total) =>
        total > 0 ? FormattableString.Invariant($"{100f * part / total:0.#}%") : "—";

    private void DrawStats(UiCanvas c)
    {
        Ui.Rule(c, 208, 746, 164, Theme.Brass, 0.65f);
        for (var dir = -1; dir <= 1; dir += 2)
        {
            var box = ArrowBox(dir);
            var color = _mouse is { } at && box.Contains(at) ? Theme.Focus : Theme.Brass;
            var center = box.Center;
            for (var j = -5; j <= 5; j++)
            {
                var x = center.X + dir * (2 - Math.Abs(j));
                c.Fill(new RectF(x, center.Y + j, x + 2, center.Y + j + 1), color);
            }
        }
        for (var i = 0; i < Tabs.Length; i++)
        {
            var box = TabBox(i);
            var x = box.Center.X;
            var selected = _tab == i;
            var hover = _mouse is { } m && box.Contains(m);
            var color = selected ? Theme.Focus : hover ? Theme.Text : Theme.TextDim;
            if (selected || hover)
            {
                Ui.Rule(c, x - 68, x + 68, 164, color);
                Ui.Stud(c, x, 164, color);
            }
            Ui.Centered(c, Tabs[i], x, 138, 16, color);
        }

        if (_tab == 0) DrawRecord(c);
        else if (_tab == 1) DrawSpells(c);
        else DrawGrowth(c);
        if (summary.Stats.PartialHistory)
            Ui.Centered(c, "새 통계는 이전 저장에서 이어 한 시점부터 집계됩니다.", 480, 418, 12, Theme.TextDim);
    }

    private void DrawRecord(UiCanvas c)
    {
        var s = summary.Stats;
        void Pair(int row, string a, string av, string b, string bv)
        {
            var y = 174 + 22.5f * row;
            c.Text(a, new Vector2(219, y), 14, Theme.TextDim);
            Ui.Right(c, av, 446, y, 15, Theme.Text);
            c.Text(b, new Vector2(514, y), 14, Theme.TextDim);
            Ui.Right(c, bv, 738, y, 15, Theme.Text);
        }
        c.Fill(new RectF(479.5f, 180, 480.5f, 297), Theme.Brass, 0.28f);
        Ui.Stud(c, 480, 238, Theme.Brass);
        Pair(0, "플레이 시간", RunText.ClockSeconds(summary.Result.RunTime), "받은 피해", Number(s.DamageTaken));
        Pair(1, "처치 수", RunText.Number(summary.Result.Kills), "체력 회복량", Number(s.Healing));
        Pair(2, "강한 적 처치", RunText.Number(s.EliteKills), "물약 사용", $"{s.PotionsDrunk}회");
        Pair(3, "가한 피해", Number(s.DamageDealt), "대시", $"{s.Blinks}회");
        Pair(4, "최대 단일 피해", Number(s.MaxHit), "완벽 회피", $"{s.PerfectDodges}회");
        Pair(5, "치명타 비율", Percent(s.Crits, s.Hits), "최장 무피격", RunText.Clock(s.LongestSafeTicks));
    }

    private void DrawSpells(UiCanvas c)
    {
        c.Text("주문", new Vector2(216, 171), 13, Engraving);
        Ui.Right(c, "시전", 422, 171, 13, Engraving);
        Ui.Right(c, "처치", 478, 171, 13, Engraving);
        Ui.Right(c, "총 피해", 575, 171, 13, Engraving);
        Ui.Right(c, "초당 피해", 664, 171, 13, Engraving);
        Ui.Right(c, "비중", 739, 171, 13, Engraving);
        if (summary.Weapons.Count == 0)
        {
            Ui.Centered(c, "배운 주문이 없습니다", 480, 235, 15, Theme.TextDim);
            return;
        }

        var total = summary.Weapons.Sum(w => w.Damage);
        var first = _page * SpellRows;
        var count = Math.Min(SpellRows, summary.Weapons.Count - first);
        var step = MathF.Min(32, (Pages > 1 ? 98f : 118f) / count);
        for (var i = 0; i < count; i++)
        {
            var w = summary.Weapons[first + i];
            var y = 192 + i * step;
            var box = new RectF(216, y, 216 + step - 4, y + step - 4);
            UiRelief.Slot(c, box, false, 1);
            Ui.Icon(c, flow.Defs, w.Weapon.Icon, box.Inflate(-1.5f));
            var left = box.X1 + 6;
            var textY = box.Center.Y - 9;
            c.Text(w.Weapon.Name, new Vector2(left, textY), Fit(c, w.Weapon.Name, 13, 341 - left), Theme.Text);
            Ui.Right(c, $"Lv {w.Level}", 374, textY, 12, Engraving);
            if (total > 0 && step > 22)
                Ui.Bar(c, new RectF(left, box.Y1 - 2, 374, box.Y1), w.Damage / total, Theme.Brass, Theme.PanelEdge);
            Ui.Right(c, RunText.Number(w.Casts), 422, textY, 13, Theme.TextDim);
            Ui.Right(c, RunText.Number(w.Kills), 478, textY, 13, Theme.TextDim);
            Ui.Right(c, Number(w.Damage), 575, textY, 14, Theme.Text);
            Ui.Right(c, Number(w.PerSecond), 664, textY, 13, Theme.TextDim);
            Ui.Right(c, Percent(w.Damage, total), 739, textY, 13, Theme.Focus);
        }
        if (Pages > 1)
            Ui.Centered(c, $"{_page + 1} / {Pages}     Tab   다음 쪽", 480, 291, 12, Theme.Focus);
    }

    private void DrawGrowth(UiCanvas c)
    {
        var r = summary.Result;
        void Entry(float x, string title, string value)
        {
            c.Text(title, new Vector2(x, 176), 13, Engraving);
            Ui.Right(c, value, x + 146, 175, 15, Theme.Text);
        }
        Entry(217, "최종 레벨", RunText.Number(r.Level));
        Entry(405, "획득 금화", RunText.Number(r.Gold));
        Entry(593, "사용한 금화", RunText.Number(summary.GoldSpent));
        Ui.Rule(c, 217, 739, 201, Theme.Brass, 0.4f);
        c.Text("패시브", new Vector2(217, 207), 13, Engraving);
        if (summary.Passives.Count == 0) Ui.Centered(c, "습득한 패시브가 없습니다", 480, 251, 14, Theme.TextDim);
        (SkillTip Tip, RectF Box)? hovered = null;
        for (var i = 0; i < summary.Passives.Count; i++)
        {
            var p = summary.Passives[i];
            var x = 217 + i % 3 * 178;
            var y = 231 + i / 3 * 38;
            var box = new RectF(x, y, x + 30, y + 30);
            var over = _mouse is { } m && new RectF(x, y, x + 165, y + 30).Contains(m);
            if (over) hovered = (p.Tip, box);
            UiRelief.Slot(c, box, over, 1);
            Ui.Icon(c, flow.Defs, p.Def.Icon, box.Inflate(-1.5f));
            c.Text(p.Def.Name, new Vector2(x + 37, y + 5), Fit(c, p.Def.Name, 13, 94), over ? Theme.Focus : Theme.Text);
            Ui.Right(c, $"Lv {p.Level}", x + 165, y + 6, 12, Engraving);
        }
        if (hovered is { } hit) _tip = hit;
    }

    private (SkillTip Tip, RectF Box)? _tip;

    private void DrawStatTip(UiCanvas c)
    {
        if (_tab == 0 && _mouse is { } m)
        {
            var box = new RectF(514, 264, 738, 285);
            if (box.Contains(m))
                _tip = (new SkillTip("완벽 회피", "", ["대시 무적으로 공격을 피한 횟수입니다.", "여러 공격을 피해도 대시 한 번에 한 번만 셉니다."], []), box);
        }
        if (_tip is { } hit) Hud.DrawTip(c, hit.Tip, hit.Box);
        _tip = null;
    }

    private List<string> RoomLines(RoomStripCell cell)
    {
        var room = summary.Rooms.FirstOrDefault(r => r.Act == summary.Result.Reached.Act && r.Number == cell.Number);
        var lines = new List<string>();
        if (room.HpOut >= 0)
        {
            lines.Add($"전투 시간   {RunText.Clock(room.CombatTicks)}");
            lines.Add($"처치   {RunText.Number(room.Kills)}     받은 피해   {Number(room.DamageTaken)}");
            lines.Add($"입장 체력   {Number(room.HpIn)}     {(cell.Current ? "종료" : "퇴장")} 체력   {Number(room.HpOut)}");
            if (room.Drunk > 0) lines.Add($"물약 사용   {room.Drunk}회");
        }
        if (cell.RewardId is { } id && flow.Defs.Rewards.TryGet(id, out var reward))
        {
            var label = room.RewardCollected ? "획득" : "방 보상";
            lines.Add(reward.Kind == RewardKind.Merchant ? $"상인 거래   {RunText.Number(room.GoldSpent)} 금화" : $"{label}   {reward.Name}");
        }
        return lines;
    }
}
