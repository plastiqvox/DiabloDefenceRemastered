using System.Globalization;
using DiabloDefenceRemastered.Core.Sim.Progression;
using DiabloDefenceRemastered.Rendering;
using DiabloDefenceRemastered.UI;

namespace DiabloDefenceRemastered.Scenes.Overlays;

/// <summary>
/// 영구 성장 화면(2026-11-15 — 마을(트리스트럼) 허브가 생기기 전까지의 임시 화면, 타이틀 <c>성장</c>). <c>rules.meta.upgrades</c> 를 묶음 순으로 한 줄씩:
/// 아이콘·이름·단계(지금/최대)·설명·다음 비용. 고르면(Enter·클릭) <see cref="MetaProgress.Buy"/> → 저장(<c>SetMeta</c>). Esc 로 닫음.
/// 살 수 없는 줄(만렙·재화 모자람·선행 해금 없음)은 흐리게.
/// </summary>
public sealed class MetaOverlay(GameFlow flow) : IScene
{
    public const float Left = 150f, Right = 810f, Top = 96f, Row = 40f;

    private readonly MenuList _menu = new((Left + Right) / 2f, Top + 48f, Row, Right - Left);
    private readonly List<MetaUpgradeDef> _rows = [];
    private SceneStack? _stack;
    private string? _notice;

    public bool PausesBelow => true;
    public bool DrawsBelow => true;

    public void Enter(SceneStack stack)
    {
        _stack = stack;
        _rows.Clear();
        if (flow.App.Defs.Rules.Meta is { } meta)
            _rows.AddRange(meta.Upgrades.OrderBy(u => CategoryOrder(u.Category)));   // 같은 묶음 안은 데이터 순서
        Rebuild();
        flow.LogScene("Meta");
    }

    public void Exit() { }

    private static int CategoryOrder(string c) => c switch { "stats" => 0, "start" => 1, "defiance" => 2, "unlock" => 3, _ => 4 };

    private void Rebuild()
    {
        var focus = _menu.Focus;
        var ranks = flow.App.Save.MetaRanks;
        var shards = flow.App.Save.MetaShards;
        _menu.SetItems(_rows.Select(_ => new MenuItem("")));   // 잠긴 줄도 고를 수 있게(사기 실패는 알림 줄)
        if (_rows.Count > 0) _menu.SetFocus(Math.Clamp(focus, 0, _rows.Count - 1));
    }

    private static bool CanBuy(MetaUpgradeDef u, IReadOnlyDictionary<string, int> ranks, int shards) =>
        MetaProgress.NextCost(u, ranks) is { } cost && cost <= shards && MetaProgress.RequiresMet(u, ranks);

    public void FixedTick(in AppTick t, InputFrame input)
    {
        flow.Now = t;
        if (input.IsPressed(UiButtons.Pause) || input.IsPressed(UiButtons.Cancel))
        {
            _stack?.Pop();
            return;
        }
        var pick = _menu.Update(input, flow.MouseVirtual(input), out var moved);
        if (moved) flow.App.Audio?.PlayUi("menu_move");
        if (pick >= 0) Buy(pick);
    }

    /// <summary>줄 하나 사기(시험·자동 확인용으로 공개).</summary>
    public bool Buy(int index)
    {
        if ((uint)index >= (uint)_rows.Count) return false;
        var u = _rows[index];
        var save = flow.App.Save;
        if (!MetaProgress.Buy(u, save.MetaRanks, save.MetaShards, out var ranks, out var shards))
        {
            _notice = MetaProgress.NextCost(u, save.MetaRanks) is null ? "이미 최대 단계" : !MetaProgress.RequiresMet(u, save.MetaRanks) ? "먼저 해금할 것이 있다" : "재화가 모자란다";
            return false;
        }
        save.SetMeta(ranks, shards);
        flow.App.Audio?.PlayUi("menu_select");
        flow.Log.Info($"META buy={u.Id} rank={ranks[u.Id]} shards={shards}");
        _notice = $"{u.Name} {ranks[u.Id]}단계";
        Rebuild();
        return true;
    }

    public void Draw(RenderContext rc, float alpha)
    {
        if (flow.Canvas is not { } c) return;
        var defs = flow.App.Defs;
        var ranks = flow.App.Save.MetaRanks;
        var shards = flow.App.Save.MetaShards;
        c.Begin(rc);
        Ui.Backdrop(c, new RectF(Left - 20f, Top - 20f, Right + 20f, Top + 60f + _rows.Count * Row + 40f));
        Ui.Centered(c, "성장", (Left + Right) / 2f, Top, Theme.TitleText, Theme.Gold);
        var currency = defs.Rules.Meta?.Currency;
        var head = $"{currency?.Name ?? "재화"} {shards.ToString(CultureInfo.InvariantCulture)}";
        c.Text(head, new Vector2(Right - 220f, Top + 10f), Theme.MenuText, new Rgb(200, 160, 255));
        for (var i = 0; i < _rows.Count; i++)
        {
            var u = _rows[i];
            var y = Top + 48f + i * Row;
            var focus = i == _menu.Focus;
            var can = CanBuy(u, ranks, shards);
            var dim = can || focus ? 1f : 0.55f;
            if (focus) c.Fill(new RectF(Left, y - 4f, Right, y + Row - 6f), Theme.Focus, 0.08f);
            Ui.Icon(c, defs, u.Icon, new RectF(Left + 4f, y, Left + 34f, y + 30f), dim);
            var rank = MetaProgress.Rank(ranks, u.Id);
            c.Text($"{u.Name}  {rank}/{u.MaxRank}", new Vector2(Left + 44f, y), Theme.BodyText, focus ? Theme.Focus : Theme.Text, dim);
            c.Text(u.Desc, new Vector2(Left + 44f, y + 17f), Theme.SmallText, Theme.TextDim, dim);
            var cost = MetaProgress.NextCost(u, ranks);
            var right = cost is { } n ? n.ToString(CultureInfo.InvariantCulture) : "최대";
            if (cost is not null && !MetaProgress.RequiresMet(u, ranks)) right = "잠김";
            c.Text(right, new Vector2(Right - 70f, y + 6f), Theme.BodyText, cost is { } k && k <= shards ? new Rgb(200, 160, 255) : Theme.TextDim, dim);
        }
        var bottom = Top + 60f + _rows.Count * Row;
        if (_notice is { } note) Ui.Centered(c, note, (Left + Right) / 2f, bottom, Theme.BodyText, Theme.Gold);
        Ui.Centered(c, "[Enter] 사기   [Esc] 닫기", (Left + Right) / 2f, bottom + 22f, Theme.SmallText, Theme.TextDim);
        c.End();
    }
}
