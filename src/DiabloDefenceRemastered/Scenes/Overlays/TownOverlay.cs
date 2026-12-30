using System.Globalization;
using DiabloDefenceRemastered.Core.Sim.Progression;
using DiabloDefenceRemastered.Rendering;
using DiabloDefenceRemastered.UI;

namespace DiabloDefenceRemastered.Scenes.Overlays;

/// <summary>
/// 메뉴형 마을(2026-11-20 육성 2단계 — 사용자 결정 "메뉴형 마을 먼저", 2026-11-15 임시 '성장' 화면을 바꿈). 제사장의 제단에서 <c>F</c> 로 연다(2026-12-28).
/// 왼쪽 = 마을 NPC 탭(<c>rules.meta.npcs</c>), 오른쪽 = 고른 NPC 의 해금을 계층별로(1계층 → 2계층, 잠긴 계층은 조건 말과 함께 흐리게).
/// 한 줄 = 아이콘·이름·단계(지금/최대)·설명·다음 비용. 고르면(Enter·클릭) <see cref="MetaProgress.Buy"/> → 저장(<c>SetMeta</c>). ←/→ 사람 바꾸기, Esc 닫기.
/// 해금이 없는 NPC 는 <c>empty</c> 말. 걷는 마을이 생기면 같은 데이터를 그 자리 NPC 에 붙인다(데이터 주도 — 그림 교체 가능).
/// </summary>
public sealed class TownOverlay(GameFlow flow) : IScene
{
    public const float TabLeft = 40f, TabRight = 236f, TabTop = 112f, TabRow = 50f;
    public const float Left = 262f, Right = 920f, Top = 70f, ListTop = 124f, Row = 33f;   // Row 30 → 33(2026-11-28 UI 리뷰 — 설명 줄이 다음 줄 이름에 붙고 선택 띠가 설명 가운데를 잘랐다. 케인 11줄이 알림 줄 위에 들게 33)

    /// <summary>오른쪽 목록의 한 줄: 계층 머리(<see cref="Upgrade"/> null) 또는 해금.</summary>
    private readonly record struct Line(int Tier, MetaUpgradeDef? Upgrade);

    private readonly MenuList _menu = new((Left + Right) / 2f, ListTop, Row, Right - Left);
    private readonly List<Line> _lines = [];
    private readonly SpellChoice _choice = new(flow);
    private static readonly RectF ResetButton = new(TabLeft, 420, TabRight, 458);
    private readonly MenuList _resetMenu = new(480, 303, spacing: 36, width: 288);
    private bool _confirmReset;
    private SceneStack? _stack;
    private string? _notice;

    public bool PausesBelow => true;
    public bool DrawsBelow => true;

    /// <summary>고른 NPC 탭(시험·미리보기용으로 공개).</summary>
    public int Npc { get; private set; }

    public void Enter(SceneStack stack)
    {
        _stack = stack;
        SelectNpc(0);
        _choice.Open();
        flow.LogScene("Town");
    }

    public void Exit() { }

    private MetaRulesDef? Meta => flow.App.Defs.Rules.Meta;
    private int NpcCount => Meta?.Npcs.Count ?? 0;

    private bool TierOpen(int tier) => Meta is not { } m || MetaProgress.TierOpen(m, tier, flow.App.Save.ActClears, flow.App.Save.Milestones);

    /// <summary>NPC 탭 바꾸기(시험·미리보기용으로 공개). 해금 줄을 계층 순(같은 계층은 데이터 순)으로, 계층마다 머리 줄.</summary>
    public void SelectNpc(int index)
    {
        _lines.Clear();
        _notice = null;
        _refundAllArmed = false;   // 모두 되돌리기 확인은 같은 탭에서만(탭을 바꾸면 확인 문구가 지워지므로)
        if (Meta is not { } meta || meta.Npcs.Count == 0)
        {
            Npc = 0;
            if (Meta is { } m0) foreach (var u in m0.Upgrades) _lines.Add(new Line(u.Tier, u));
        }
        else
        {
            Npc = (index % meta.Npcs.Count + meta.Npcs.Count) % meta.Npcs.Count;
            var id = meta.Npcs[Npc].Id;
            var mine = meta.Upgrades.Where(u => (u.Npc ?? meta.Npcs[0].Id) == id).ToList();
            foreach (var tier in mine.Select(u => u.Tier).Distinct().Order())
            {
                _lines.Add(new Line(tier, null));
                foreach (var u in mine.Where(u => u.Tier == tier)) _lines.Add(new Line(tier, u));
            }
        }
        _menu.SetItems(_lines.Select(l => new MenuItem("", l.Upgrade is not null)));   // 잠긴 줄도 고를 수 있게(사기 실패는 알림 줄), 머리 줄은 건너뜀
    }

    private bool CanBuy(MetaUpgradeDef u, IReadOnlyDictionary<string, int> ranks, int shards) =>
        TierOpen(u.Tier) && MetaProgress.NextCost(u, ranks) is { } cost && cost <= shards && MetaProgress.RequiresMet(u, ranks);

    private string RequiredName(MetaUpgradeDef u) =>
        Meta?.Upgrades.FirstOrDefault(x => x.Id == u.Requires)?.Name ?? "선행 강화";

    private static string UpgradeLabel(MetaUpgradeDef u, int rank)
    {
        var label = $"{u.Name}  {rank}/{u.MaxRank}";
        if (u.LampCount == 0 && u.LampHealPct == 0f) return label;
        string Amount(int n) => u.LampCount > 0 ? $"{u.LampCount * n}개"
            : (u.LampHealPct * n).ToString("0%", CultureInfo.InvariantCulture);
        var next = rank < u.MaxRank ? $" → {Amount(rank + 1)}" : "";
        return $"{label}   ·   {Amount(rank)}{next}";
    }

    public void FixedTick(in AppTick t, InputFrame input)
    {
        flow.Now = t;
        var mouse = flow.MouseVirtual(input);
        if (_confirmReset)
        {
            HandleReset(input, mouse);
            return;
        }
        if (_choice.Handle(input, mouse)) return;
        if (input.IsPressed(UiButtons.Pause) || input.IsPressed(UiButtons.Cancel))
        {
            _stack?.Pop();
            return;
        }
        if (input.IsPressed(UiButtons.Minimap) || (input.IsPressed(UiButtons.Click) && mouse is { } pos && ResetButton.Contains(pos)))
        {
            _refundAllArmed = false;
            _notice = null;
            if (flow.App.Save.HasRun)
            {
                _notice = "이어 할 모험이 남아 있습니다. 모험을 마친 뒤 초기화하세요.";
                return;
            }
            _resetMenu.SetItems([new MenuItem("취소"), new MenuItem("성장 초기화")]);
            _resetMenu.SetFocus(0);
            _confirmReset = true;
            return;
        }
        if (NpcCount > 1)
        {
            var step = (input.IsPressed(UiButtons.Right) ? 1 : 0) - (input.IsPressed(UiButtons.Left) ? 1 : 0);
            var tab = -1;
            if (mouse is { } m && m.X >= TabLeft && m.X < TabRight && m.Y >= TabTop && m.Y < TabTop + NpcCount * TabRow)
            {
                var hover = (int)((m.Y - TabTop) / TabRow);
                if (input.IsPressed(UiButtons.Click)) tab = hover;
            }
            if (step != 0 || (tab >= 0 && tab != Npc))
            {
                SelectNpc(tab >= 0 ? tab : Npc + step);
                flow.App.Audio?.PlayUi("menu_move");
                return;
            }
        }
        var pick = _menu.Update(input, mouse, out var moved);
        if (moved) { flow.App.Audio?.PlayUi("menu_move"); _refundAllArmed = false; }
        if (pick >= 0) Buy(pick);
        // 투자 되돌리기(2026-12-03 사용자 "어둠 파편 투자 제거도"): X = 고른 줄 한 단계(전액 환불), R 두 번 = 모두
        if (input.IsPressed(UiButtons.Skip)) Refund(_menu.Focus);
        if (input.IsPressed(UiButtons.Reroll)) RefundAll();
    }

    /// <summary>줄 하나 사기(시험·자동 확인용으로 공개). 머리 줄·범위 밖이면 거짓.</summary>
    public bool Buy(int index)
    {
        _refundAllArmed = false;
        if ((uint)index >= (uint)_lines.Count || _lines[index].Upgrade is not { } u) return false;
        var save = flow.App.Save;
        var open = TierOpen(u.Tier);
        if (!MetaProgress.Buy(u, save.MetaRanks, save.MetaShards, out var ranks, out var shards, open))
        {
            _notice = !open ? Meta is { } m ? MetaProgress.TierLabel(m, u.Tier) ?? "아직 열리지 않았다" : "아직 열리지 않았다"
                : MetaProgress.NextCost(u, save.MetaRanks) is null ? "이미 최대 단계"
                : !MetaProgress.RequiresMet(u, save.MetaRanks) ? $"{RequiredName(u)} 1단계 필요" : "파편이 모자란다";
            return false;
        }
        save.SetMeta(ranks, shards);
        flow.App.Audio?.PlayUi(Core.Audio.UiKeys.ShardSpend);
        flow.Log.Info($"META buy={u.Id} rank={ranks[u.Id]} shards={shards}");
        _notice = $"{u.Name} {ranks[u.Id]}단계";
        return true;
    }

    /// <summary>R 을 한 번 눌러 "모두 되돌리기" 확인을 기다리는 중.</summary>
    private bool _refundAllArmed;

    /// <summary>줄 하나 한 단계 되돌리기(시험·자동 확인용으로 공개 — 전액 환불). 머리 줄·0 단계·선행 막힘이면 거짓.</summary>
    public bool Refund(int index)
    {
        _refundAllArmed = false;
        if ((uint)index >= (uint)_lines.Count || _lines[index].Upgrade is not { } u || Meta is not { } meta) return false;
        var save = flow.App.Save;
        if (!MetaProgress.Refund(meta, u, save.MetaRanks, save.MetaShards, out var ranks, out var shards))
        {
            _notice = MetaProgress.Rank(save.MetaRanks, u.Id) <= 0 ? "올린 단계가 없다" : "이것이 필요한 다른 해금부터 되돌리라";
            return false;
        }
        var back = shards - save.MetaShards;
        save.SetMeta(ranks, shards);
        flow.App.Audio?.PlayUi("menu_select");
        flow.Log.Info($"META refund={u.Id} rank={MetaProgress.Rank(ranks, u.Id)} shards={shards}");
        _notice = $"{u.Name} {MetaProgress.Rank(ranks, u.Id)}단계 — 파편 +{back}";
        return true;
    }

    /// <summary>모두 되돌리기(공개 — 시험용): 첫 호출은 확인 문구만, 바로 다시 부르면 모든 단계를 비우고 전부 돌려준다.</summary>
    public bool RefundAll()
    {
        if (Meta is not { } meta) return false;
        var save = flow.App.Save;
        var back = MetaProgress.RefundAll(meta, save.MetaRanks);
        if (save.MetaRanks.Count == 0)
        {
            _notice = "되돌릴 것이 없다";
            return false;
        }
        if (!_refundAllArmed)
        {
            _refundAllArmed = true;
            _notice = $"[R] 한 번 더 — 모두 되돌리고 파편 +{back}";
            return false;
        }
        _refundAllArmed = false;
        save.SetMeta(new Dictionary<string, int>(StringComparer.Ordinal), save.MetaShards + back);
        flow.App.Audio?.PlayUi("menu_select");
        flow.Log.Info($"META refund_all shards={save.MetaShards}");
        _notice = $"모두 되돌림 — 파편 +{back}";
        return true;
    }

    private void HandleReset(InputFrame input, Vector2? mouse)
    {
        if (input.IsPressed(UiButtons.Pause) || input.IsPressed(UiButtons.Cancel))
        {
            _confirmReset = false;
            return;
        }
        var pick = _resetMenu.Update(input, mouse, out var moved);
        if (moved) flow.App.Audio?.PlayUi("menu_move");
        if (pick < 0) return;
        _confirmReset = false;
        if (pick == 0) return;
        if (!flow.App.Save.ResetProgression())
        {
            _notice = "성장을 초기화하지 못했습니다. 저장 상태를 확인하세요.";
            return;
        }
        SelectNpc(0);
        _notice = "성장이 초기화되었습니다.";
        flow.App.Audio?.PlayUi("menu_select");
    }

    private void DrawReset(UiCanvas c)
    {
        Ui.Backdrop(c, new RectF(231, 132, 729, 407), 0.8f);
        Ui.Centered(c, "성장을 초기화하시겠습니까?", 480, 153, 22, Theme.Gold);
        Ui.Rule(c, 263, 697, 191, Theme.Brass);
        Ui.Centered(c, "보스와 챕터 진행도, 주문과 패시브 해금이 사라집니다.", 480, 204, 15, Theme.Text);
        Ui.Centered(c, "투자한 파편과 보유 중인 어둠 파편도 모두 사라집니다.", 480, 227, 15, Theme.Text);
        Ui.Centered(c, "최고 기록과 누적 금화, 설정은 유지됩니다.", 480, 250, 14, Theme.TextDim);
        Ui.Centered(c, "이 선택은 되돌릴 수 없습니다.", 480, 275, 15, Theme.Gold);
        _resetMenu.Draw(c);
        Ui.HintCentered(c, "[Esc] 취소", 480, 380, 13, Theme.TextDim);
    }

    public void Draw(RenderContext rc, float alpha)
    {
        if (flow.Canvas is not { } c) return;
        var defs = flow.App.Defs;
        var meta = Meta;
        var ranks = flow.App.Save.MetaRanks;
        var shards = flow.App.Save.MetaShards;
        c.Begin(rc);
        Ui.Backdrop(c, new RectF(TabLeft - 16f, Top - 30f, Right + 16f, Theme.Height - 8f));
        c.Text("절벽 위 제단", new Vector2(TabLeft, Top - 26f), Theme.TitleText, Theme.Gold);   // 왼쪽 맞춤(2026-11-28 UI 리뷰 — 제목만 가운데라 정렬이 섞였다)
        var currency = meta?.Currency;
        var amount = $"{currency?.Name ?? "어둠 파편"} {shards.ToString(CultureInfo.InvariantCulture)}";
        Ui.Right(c, amount, Right, Top + 16f, Theme.MenuText, new Rgb(200, 160, 255));
        // 재화 그림(2026-11-29 — 영혼의 파편 그림 rules.meta.currency.icon): 글자 왼쪽, 글자 높이보다 조금 크게
        var amountSize = c.MeasureText(amount, Theme.MenuText);
        var iconSide = amountSize.Y + 8f;
        var iconX1 = Right - amountSize.X - 4f;
        Ui.Icon(c, defs, currency?.Icon, new RectF(iconX1 - iconSide, Top + 16f + amountSize.Y * 0.5f - iconSide * 0.5f, iconX1, Top + 16f + amountSize.Y * 0.5f + iconSide * 0.5f));

        // 왼쪽 NPC 탭
        if (meta is not null)
            for (var i = 0; i < meta.Npcs.Count; i++)
            {
                var n = meta.Npcs[i];
                var y = TabTop + i * TabRow;
                var on = i == Npc;
                if (on) c.Fill(new RectF(TabLeft, y, TabRight, y + TabRow - 6f), Theme.DarkRed, 0.45f);
                Ui.Outline(c, new RectF(TabLeft, y, TabRight, y + TabRow - 6f), on ? Theme.Gold : Theme.PanelEdge, on ? 1f : 0.5f);
                Ui.Icon(c, defs, n.Icon, new RectF(TabLeft + 6f, y + 6f, TabLeft + 38f, y + 38f), on ? 1f : 0.7f);
                c.Text(n.Name, new Vector2(TabLeft + 46f, y + 4f), Theme.BodyText, on ? Theme.Focus : Theme.Text);
                c.Text(n.Role, new Vector2(TabLeft + 46f, y + 24f), Theme.SmallText, Theme.TextDim);
            }

        Ui.Outline(c, ResetButton, Theme.Brass, 0.7f);
        Ui.HintCentered(c, "[Tab] 성장 초기화", ResetButton.Center.X, ResetButton.Y0 + 10f, Theme.BodyText, Theme.Text);

        // 오른쪽 — 고른 NPC
        if (meta is { Npcs.Count: > 0 })
        {
            var npc = meta.Npcs[Npc];
            c.Text(npc.Name, new Vector2(Left, Top + 10f), Theme.MenuText, Theme.Gold);
            if (npc.Greeting.Length > 0) c.Text($"\"{npc.Greeting}\"", new Vector2(Left, Top + 40f), Theme.SmallText, Theme.TextDim);
            if (_lines.Count == 0 && npc.Empty.Length > 0) c.Text(npc.Empty, new Vector2(Left, ListTop + 4f), Theme.BodyText, Theme.Text);
        }
        for (var i = 0; i < _lines.Count; i++)
        {
            var line = _lines[i];
            var y = ListTop + i * Row;
            var open = TierOpen(line.Tier);
            if (line.Upgrade is not { } u)
            {
                var head = $"{line.Tier}계층";
                if (!open && meta is not null && MetaProgress.TierLabel(meta, line.Tier) is { } label) head += $" — {label}";
                c.Text(head, new Vector2(Left, y + 8f), Theme.SmallText, open ? Theme.Gold : Theme.TextDim);
                c.Fill(new RectF(Left, y + Row - 6f, Right, y + Row - 5f), Theme.PanelEdge, 0.6f);
                continue;
            }
            var focus = i == _menu.Focus;
            var can = CanBuy(u, ranks, shards);
            var dim = !open ? 0.55f : can || focus ? 1f : 0.6f;   // 잠긴 줄 0.4 → 0.55(2026-11-28 UI 리뷰 — 거의 안 읽혔다)
            if (focus) c.Fill(new RectF(Left, y - 2f, Right, y + Row - 1f), Theme.Focus, 0.08f);   // 설명 줄까지 덮음
            Ui.Icon(c, defs, u.Icon, new RectF(Left + 4f, y + 1f, Left + 30f, y + 27f), dim);
            var rank = Math.Min(MetaProgress.Rank(ranks, u.Id), u.MaxRank);
            c.Text(UpgradeLabel(u, rank), new Vector2(Left + 40f, y), Theme.BodyText, focus ? Theme.Focus : Theme.Text, dim);
            c.Text(u.Desc, new Vector2(Left + 40f, y + 17f), Theme.SmallText, Theme.TextDim, dim);
            var cost = MetaProgress.NextCost(u, ranks);
            var right = !open ? "잠김" : cost is { } k ? k.ToString(CultureInfo.InvariantCulture) : "최대";
            if (open && !MetaProgress.RequiresMet(u, ranks)) right = $"{RequiredName(u)} 필요";
            Ui.Right(c, right, Right - 8f, y + 6f, Theme.BodyText, can ? new Rgb(200, 160, 255) : Theme.TextDim, dim);
        }
        var bottom = Theme.Height - 46f;
        if (_notice is { } note) Ui.HintCentered(c, note, (Left + Right) / 2f, bottom, Theme.BodyText, Theme.Gold);   // "[R] 한 번 더" 의 [R] 도 키캡(2026-12-04 문구 정리)
        Ui.HintCentered(c, "[←/→] 사람 바꾸기   [↑/↓] 고르기   [Enter] 사기   [X] 되돌리기   [R] 모두 되돌리기   [Esc] 닫기", (TabLeft + Right) / 2f, bottom + 22f, Theme.SmallText, Theme.TextDim);   // 키캡(2026-11-28 UI 리뷰)
        if (_confirmReset) DrawReset(c);
        else _choice.Draw(c);
        c.End();
    }
}
