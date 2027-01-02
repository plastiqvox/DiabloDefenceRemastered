using DiabloDefenceRemastered.Core.Defs;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using DiabloDefenceRemastered.Loading;
using DiabloDefenceRemastered.Rendering;
using DiabloDefenceRemastered.UI;

namespace DiabloDefenceRemastered.Scenes.Overlays;

/// <summary>타이틀의 로어 열람실. 진행 기록과 무관하게 열고 장마다 마지막으로 읽던 쪽을 기억한다.</summary>
public sealed class LoreOverlay(GameFlow flow) : IScene
{
    private static readonly RectF Back = new(36, 18, 154, 55);
    private static readonly RectF Plate = new(250, 119, 527, 462);
    private static readonly RectF Gallery = new(60, 15, 900, 485);
    private static readonly IReadOnlyList<LoreChapter> Chapters = MonsterLore.Chapters;
    private static RectF Tab(int i) => new(65 + i * 166, 66, 229 + i * 166, 98);
    private static RectF Row(int i) => new(59, 128 + i * 25, 223, 153 + i * 25);
    private static RectF PhaseTab(int i, int count) => new(643 + i * 168f / count, 361, 643 + (i + 1) * 168f / count, 384);

    private readonly int[] _pages = new int[Chapters.Count];
    private int _chapter, _phase;
    private SceneStack? _stack;
    private TextureStore? _portraits;
    private Vector2? _mouse;
    private bool _zoom;
    private List<string>? _tactic;
    private LoreChapter Chapter => Chapters[_chapter];
    private int Page => _pages[_chapter];
    private string PhaseHint => Chapter.Entries[Page].Tactics.Length > 1 ? "       [Tab] 페이즈" : "";
    private bool Hover(RectF box) => _mouse is { } p && box.Contains(p);

    public bool PausesBelow => true;
    public bool DrawsBelow => false;

    public void Enter(SceneStack stack)
    {
        _stack = stack;
        // 원화는 열람 중에만 보관한다. 게임에 진입할 때 전투 자원과 함께 메모리를 차지하지 않는다.
        if (flow.App.Art is ArtServices art)
            _portraits = new TextureStore(art.Store.Device, art.Store.AssetRoot);
        Prefetch();
        flow.LogScene("Lore");
    }

    public void Exit() => _portraits?.Dispose();

    private static string Portrait(LoreEntry entry, int phase = 0) => $"own/ui/lore/{entry.EnemyId}{(phase > 0 ? $"_{phase + 1}" : "")}.png";

    private void Prefetch()
    {
        var entries = Chapter.Entries;
        if (_portraits is null || entries.Length == 0) return;
        for (var i = 0; i < entries[Page].Tactics.Length; i++) _portraits.Prefetch(Portrait(entries[Page], i));
        _portraits.Prefetch(Portrait(entries[(Page + 1) % entries.Length]));
        _portraits.Prefetch(Portrait(entries[(Page + entries.Length - 1) % entries.Length]));
    }

    public void FixedTick(in AppTick t, InputFrame input)
    {
        flow.Now = t;
        _mouse = flow.MouseVirtual(input);
        var click = input.IsPressed(UiButtons.Click);
        if (input.IsPressed(UiButtons.Cancel) || input.IsPressed(UiButtons.Pause) || click && Hover(Back))
        {
            if (_zoom) _zoom = false;
            else _stack?.Pop();
            return;
        }
        var before = (_chapter, Page, _phase);
        var count = Chapter.Entries.Length;
        var phases = count > 0 ? Chapter.Entries[Page].Tactics.Length : 1;
        if (count > 0 && (input.IsPressed(UiButtons.Confirm) || click && (_zoom || Hover(Plate))))
        {
            _zoom = !_zoom;
            flow.App.Audio?.PlayUi("menu_select");
            return;
        }
        if (click)
        {
            for (var i = 0; i < Chapters.Count; i++)
                if (Hover(Tab(i))) _chapter = i;
            for (var i = 0; i < Chapter.Entries.Length; i++)
                if (Hover(Row(i))) _pages[_chapter] = i;
            if (phases > 1)
                for (var i = 0; i < phases; i++)
                    if (Hover(PhaseTab(i, phases))) _phase = i;
        }
        else if (input.IsPressed(UiButtons.Minimap)) _phase = (_phase + 1) % phases;
        else if (!_zoom && (input.IsPressed(UiButtons.Left) || input.IsPressed(UiButtons.Right)))
        {
            var step = input.IsPressed(UiButtons.Left) ? -1 : 1;
            _chapter = (_chapter + Chapters.Count + step) % Chapters.Count;
        }
        else if (count > 0)
        {
            var step = input.IsPressed(UiButtons.Up) ? -1 : input.IsPressed(UiButtons.Down) ? 1 : 0;
            _pages[_chapter] = (Page + count + step) % count;
        }
        if (before != (_chapter, Page, _phase))
        {
            if ((before._chapter, before.Page) != (_chapter, Page)) _phase = 0;
            _tactic = null;
            Prefetch();
            flow.App.Audio?.PlayUi("menu_move");
        }
    }

    public void Draw(RenderContext rc, float alpha)
    {
        if (flow.Canvas is not { } c) return;
        c.Begin(rc);
        OssuaryBackdrop.Draw(c, flow.App, (float)flow.Now.Value / World.TicksPerSecond);
        Ui.Dim(c, _zoom ? .82f : .28f);
        if (_zoom)
        {
            DrawPortrait(c, Chapter.Entries[Page], Gallery);
            Ui.HintCentered(c, $"[↑] [↓] 원화 넘기기{PhaseHint}       [Esc] 도감으로", 480, 505, 13, Theme.Text);
        }
        else
        {
            DrawHeader(c);
            if (Chapter.Entries.Length > 0) DrawRecord(c);
            else
            {
                Ui.Centered(c, Chapter.Name, 480, 219, 26, Theme.Focus);
                Ui.Centered(c, Chapter.Clue, 480, 276, 16, Theme.Text);
                Ui.Stud(c, 480, 324, Theme.Brass);
                Ui.Centered(c, "아직 이곳에서 돌아온 이가 없다.", 480, 352, 14, Theme.TextDim);
            }
            Ui.Rule(c, 59, 901, 480, Theme.Brass);
            Ui.HintCentered(c, Chapter.Entries.Length > 0
                ? $"[←] [→] 챕터       [↑] [↓] 몬스터{PhaseHint}       [Enter] 원화 확대"
                : "[←] [→] 챕터", 480, 502, 13, Theme.Text);
        }
        c.End();
    }

    private void DrawHeader(UiCanvas c)
    {
        Ui.HintCentered(c, "[Esc] 돌아가기", Back.Center.X, 29, 13, Hover(Back) ? Theme.Focus : Theme.TextDim);
        Ui.Rule(c, 236, 376, 36, Theme.Brass);
        Ui.Stud(c, 376, 36, Theme.Gold);
        Ui.Centered(c, "몬스터 도감", 480, 18, 28, Theme.Focus);
        Ui.Stud(c, 584, 36, Theme.Gold);
        Ui.Rule(c, 584, 724, 36, Theme.Brass);
        Ui.Rule(c, 59, 901, 98, Theme.Brass);
        for (var i = 0; i < Chapters.Count; i++)
        {
            var tab = Tab(i);
            var active = i == _chapter;
            if (active)
            {
                c.Fill(tab, Theme.DarkRed, .35f);
                Ui.Rule(c, tab.X0, tab.X1, tab.Y1, Theme.Gold);
                Ui.Stud(c, tab.Center.X, tab.Y1, Theme.Focus);
            }
            Ui.Centered(c, $"{(i == 0 ? "서장" : $"{i}장")}  {Chapters[i].Name}", tab.Center.X, 72, 15,
                active || Hover(tab) ? Theme.Focus : Theme.TextDim);
        }
    }

    private void DrawRecord(UiCanvas c)
    {
        Ui.Panel(c, new RectF(50, 116, 232, 465));
        for (var i = 0; i < Chapter.Entries.Length; i++)
        {
            var row = Row(i);
            var current = i == Page;
            var def = flow.Defs.Enemies.Get(Chapter.Entries[i].EnemyId);
            if (current)
            {
                c.Fill(row, Theme.DarkRed, .45f);
                Ui.Rule(c, row.X0, row.X1, row.Y0, Theme.Brass);
                Ui.Rule(c, row.X0, row.X1, row.Y1, Theme.Brass);
                Ui.Stud(c, row.X1 - 11, row.Center.Y, Theme.Focus);
            }
            var boss = def.Rank != DefRank.Normal;
            c.Text($"{i + 1:00}", new(row.X0 + 11, row.Y0 + 5), 12, current ? Theme.Focus : Theme.Brass);
            // 보스는 칭호를 떼고 이름만 적는다. '문이 된 기사'는 이름이 따로 없으므로 그대로 둔다.
            var label = boss && def.Id != GateKnight.Id && def.Name.AsSpan().Count(' ') > 1 ? def.Name[(def.Name.LastIndexOf(' ') + 1)..] : def.Name;
            c.Text(label, new(row.X0 + 40, row.Y0 + 4), 14, current || Hover(row) ? Theme.Focus : boss ? Theme.Gold : Theme.Text);
        }

        var entry = Chapter.Entries[Page];
        var enemy = flow.Defs.Enemies.Get(entry.EnemyId);
        DrawPortrait(c, entry, Plate);
        c.Text(Chapter.Clue, new(555, 125), 13, Theme.Brass);
        c.Text(enemy.Name, new(554, 151), 23, Theme.Focus);
        Ui.Rule(c, 555, 811, 193, Theme.Brass);
        Ui.Stud(c, 555, 193, Theme.Brass);
        var y = 208;
        foreach (var line in entry.Lines)
        {
            c.Text(line, new(555, y), 16, Theme.Text);
            y += line.Length > 0 ? 24 : 12;
        }
        Ui.Rule(c, 555, 811, 348, Theme.Brass);
        c.Text("전투 요령", new(555, 365), 14, Theme.Brass);
        for (var i = 0; i < entry.Tactics.Length && entry.Tactics.Length > 1; i++)
        {
            var tab = PhaseTab(i, entry.Tactics.Length);
            if (i == _phase)
            {
                c.Fill(tab, Theme.DarkRed, .35f);
                Ui.Rule(c, tab.X0, tab.X1, tab.Y1, Theme.Gold);
            }
            Ui.Centered(c, $"{i + 1}페이즈", tab.Center.X, 365, 13, i == _phase || Hover(tab) ? Theme.Focus : Theme.TextDim);
        }
        y = 389;
        foreach (var line in _tactic ??= Ui.Wrap(c, entry.Tactics[_phase], 14, 245))
        {
            c.Text(line, new(555, y), 14, Theme.Text);
            y += 20;
        }
        var res = enemy.Resist;
        var x = 555f;
        void Element(string name, float value)
        {
            if (value == 0) return;
            var text = name + (value < 0 ? " 약점" : " 저항");
            c.Text(text, new(x, 444), 13, value < 0 ? Theme.Gold : Theme.TextDim);
            x += c.MeasureText(text, 13).X + 24;
        }
        if (res is not null)
        {
            Element("화염", res.Fire);
            Element("냉기", res.Cold);
            Element("번개", res.Lightning);
        }
    }

    private void DrawPortrait(UiCanvas c, LoreEntry entry, RectF box)
    {
        if ((_portraits?.Load(Portrait(entry, _phase)) ?? _portraits?.Load(Portrait(entry))) is not { } image) return;
        // 앞뒤 시안은 본문에서 정면만, 확대할 때는 원본 전체를 보여 준다.
        var width = !_zoom && (entry.EnemyId is "blackash" or "zombie" or "gravedigger" || entry.EnemyId == "skeleton_captain" && _phase == 0) ? image.Width / 2 : image.Width;
        var height = image.Height;
        var scale = MathF.Min(box.Width / width, box.Height / height);
        var size = new Vector2(width, height) * scale * .5f;
        var dest = new RectF(box.Center.X - size.X, box.Center.Y - size.Y, box.Center.X + size.X, box.Center.Y + size.Y);
        Ui.Panel(c, dest.Inflate(6));
        c.Texture(image, new RectI(0, 0, width, height), dest, Rgb.White);
        if (!_zoom && Hover(box)) Ui.Stud(c, box.Center.X, dest.Y1 + 6, Theme.Focus);
    }
}
