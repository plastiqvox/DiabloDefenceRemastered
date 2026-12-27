using DiabloDefenceRemastered.Core.Sim.Progression;
using DiabloDefenceRemastered.Rendering;

namespace DiabloDefenceRemastered.UI;

/// <summary>한 열은 한 원소, 한 줄은 한 서클. 같은 서클에 주문이 여럿이면 나란히 놓는다.</summary>
internal sealed class SpellTreeView
{
    private static readonly Rgb Brass = new(159, 126, 76), Ink = new(13, 12, 14), Muted = new(181, 167, 143);
    private static readonly (Element Element, string Name, Rgb Color)[] AllSchools =
    [
        (Element.Fire, "화염", new(250, 139, 75)),
        (Element.Lightning, "번개", new(172, 157, 255)),
        (Element.Cold, "냉기", new(107, 200, 252)),
        (Element.Wind, "바람", new(110, 212, 175)),
    ];
    private readonly (Element Element, string Name, Rgb Color)[] _schools;
    private const float Row = 74;
    private float Pitch => 568f / Math.Max(1, _schools.Length);
    private float Axis(int column) => 73 + (column + 0.5f) * Pitch;
    private static float Y(int circle) => 128 + (circle - 1) * Row;
    public static readonly RectF Close = new(844, 27, 922, 57);
    private static readonly RectF SpellsTab = new(281, 23, 394, 61), PassivesTab = new(400, 23, 513, 61);

    private sealed record Node(SpellNode Data, int Column, float X, float Width)
    {
        public int Circle => Data.Spell.Circle;
        public RectF Hit => new(X - Width / 2, Y(Circle) - 24, X + Width / 2, Y(Circle) + 38);
    }

    private readonly World _world;
    private readonly List<PassiveNode> _passives;
    private SkillTip[] _passiveTips = [];
    private bool _showPassives;
    private int _passiveIndex;
    private const int Columns = 3;
    private readonly List<Node> _nodes = [];
    private Node? _focus;
    private bool _pinned;
    private int _level;
    private SkillTip? _tip;

    public SpellTreeView(World world, string? focusId = null)
    {
        _world = world;
        _passives = [.. SpellTree.ReadPassives(world)];
        var passive = _passives.FindIndex(n => n.Skill.Id == focusId);
        _showPassives = passive >= 0;
        if (_passives.Count > 0) SelectPassive(_showPassives ? passive : Math.Max(0, _passives.FindIndex(n => n.Learned)));
        var spells = SpellTree.Read(world);
        _schools = AllSchools.Where(s => spells.Any(n => n.Spell.Element == s.Element)).ToArray();
        for (var col = 0; col < _schools.Length; col++)
        {
            var school = _schools[col].Element;
            foreach (var group in spells.Where(n => n.Spell.Element == school).GroupBy(n => n.Spell.Circle))
            {
                var width = Pitch / group.Count();
                var x = Axis(col) - Pitch / 2 + width / 2;
                foreach (var item in group.OrderBy(n => n.Spell.Id, StringComparer.Ordinal))
                {
                    _nodes.Add(new Node(item, col, x, width));
                    x += width;
                }
            }
        }
        var initial = _nodes.Find(n => n.Data.Spell.Id == focusId) ?? _nodes.Find(n => n.Data.KeyIndex == 0)
            ?? _nodes.OrderBy(n => n.Circle).FirstOrDefault();
        if (initial is not null) Select(initial);
    }

    private void SelectPassive(int index)
    {
        _passiveIndex = index;
        var skill = _passives[index].Skill;
        _passiveTips = Enumerable.Range(1, skill.MaxLevel).Select(level => SkillInfo.PassiveAtLevel(_world, skill, level)).ToArray();
    }

    private void Select(Node node)
    {
        _focus = node;
        SetLevel(Math.Max(1, node.Data.Level));
    }

    private void SetLevel(int level)
    {
        _level = level;
        _tip = SkillInfo.WeaponAtLevel(_world, _focus!.Data.Spell, level);
    }

    private static RectF LevelBox(int level, int max)
    {
        var step = 248f / max;
        var x = 669 + (level - 1) * step;
        return new(x, 190, x + step - 3, 214);
    }

    public bool Update(InputFrame input, Vector2? mouse, bool moved)
    {
        var click = input.IsPressed(UiButtons.Click);
        var spells = input.IsPressed(UiButtons.Choice1) || click && mouse is { } a && SpellsTab.Contains(a);
        var passives = input.IsPressed(UiButtons.Choice2) || click && mouse is { } b && PassivesTab.Contains(b);
        if (spells || passives)
        {
            if (passives == _showPassives) return false;
            _showPassives = passives;
            _pinned = false;
            return true;
        }
        var dx = input.IsPressed(UiButtons.Left) ? -1 : input.IsPressed(UiButtons.Right) ? 1 : 0;
        var dy = input.IsPressed(UiButtons.Up) ? -1 : input.IsPressed(UiButtons.Down) ? 1 : 0;
        if (_showPassives)
        {
            if (_passives.Count == 0) return false;
            var index = _passiveIndex;
            if (dx != 0)
                index = (index + dx + _passives.Count) % _passives.Count;
            else if (dy != 0)
            {
                var col = index % Columns;
                var rows = (_passives.Count - 1 - col) / Columns + 1;
                index = col + ((index / Columns + dy + rows) % rows) * Columns;
            }
            else if (mouse is { } point && (click || moved))
                for (var i = 0; i < _passives.Count; i++)
                    if (PassiveBox(i).Contains(point)) { index = i; break; }
            if (index == _passiveIndex) return false;
            SelectPassive(index);
            return true;
        }
        if (_focus is not { } current) return false;
        var max = current.Data.Spell.MaxLevel;
        Node? next = null;
        if (mouse is { } pos && (click || moved && !_pinned))
        {
            next = _nodes.Find(n => n.Hit.Contains(pos));
            // 오른쪽 레벨 칸으로 커서를 옮기며 지나치는 다른 주문은 무시한다.
            if (click && next is not null) _pinned = next != current || !_pinned;
            if (click)
                for (var i = 1; i <= max; i++)
                    if (LevelBox(i, max).Contains(pos))
                    {
                        SetLevel(i);
                        return true;
                    }
        }
        if (dx != 0)
        {
            _pinned = true;
            var row = _nodes.Where(n => n.Circle == current.Circle).OrderBy(n => n.X).ToList();
            next = row[(row.IndexOf(current) + dx + row.Count) % row.Count];
        }
        else if (dy != 0)
        {
            _pinned = true;
            var circle = (current.Circle - 1 + dy + 5) % 5 + 1;
            next = _nodes.Where(n => n.Circle == circle).MinBy(n => Math.Abs(n.X - current.X));
        }
        else if (input.IsPressed(UiButtons.Minimap))
        {
            _pinned = true;
            SetLevel(_level % max + 1);
            return true;
        }
        if (next is null || next == current) return false;
        Select(next);
        return true;
    }

    public void Draw(UiCanvas c)
    {
        Ui.Dim(c, 0.80f);
        var frame = new RectF(20, 14, 940, 526);
        c.Fill(frame, Ink, 0.98f);
        Ui.Outline(c, frame, Brass);
        Ui.Outline(c, new RectF(24, 18, 936, 522), Theme.PanelEdge, 0.75f);
        c.Fill(new RectF(25, 19, 935, 65), new Rgb(36, 28, 21));
        c.Text("스킬 트리", new Vector2(43, 25), 25, Theme.Focus);
        var count = _showPassives ? $"{_passives.Count(n => n.Learned)} / {_passives.Count}"
                                  : $"{_nodes.Count(n => n.Data.Learned)} / {_nodes.Count}";
        c.Text($"습득  {count}", new Vector2(166, 34), 13, Theme.Gold);
        DrawTab(c, SpellsTab, "[1] 주문", !_showPassives);
        DrawTab(c, PassivesTab, "[2] 패시브", _showPassives);
        Ui.Centered(c, _showPassives ? "습득한 패시브는 자동으로 적용됩니다." : "선행 주문 없이도 열린 서클의 주문을 배울 수 있습니다.", 679, 34, 12, Muted);
        Ui.Outline(c, Close, Theme.PanelEdge);
        Ui.HintCentered(c, "[Esc] 닫기", Close.Center.X, 34, 13, Theme.Text);
        Rule(c, 65);
        Rule(c, 478);
        c.Fill(new RectF(650, 66, 651, 478), Theme.PanelEdge);
        c.Fill(new RectF(651, 66, 935, 478), new Rgb(26, 22, 20));
        if (_showPassives)
        {
            DrawPassives(c);
            Ui.HintCentered(c, "[방향키] 패시브 선택     [1] 주문 보기     [K] 닫기", 480, 491, 14, Theme.Text);
            return;
        }
        Ui.Centered(c, "서클", 51, 78, 12, Muted);
        for (var i = 1; i <= 5; i++)
        {
            var y = Y(i);
            c.Disc(new Vector2(51, y), 13, _focus?.Circle == i ? Theme.Gold : Theme.PanelEdge);
            c.Disc(new Vector2(51, y), 12, Ink);
            Ui.Centered(c, i.ToString(), 51, y - 9, 15, _focus?.Circle == i ? Theme.Focus : Muted);
        }
        for (var i = 0; i < _schools.Length; i++) DrawColumn(c, i);
        foreach (var node in _nodes) DrawNode(c, node);
        if (_focus is { } focus && _tip is { } tip) DrawDetails(c, focus, tip);
        Ui.HintCentered(c, _pinned
            ? "[방향키] 주문 선택     [클릭] 고정 해제     [Tab] 레벨 미리보기     [K] 닫기"
            : "[방향키] 주문 선택     [클릭] 주문 고정     [Tab] 레벨 미리보기     [K] 닫기", 480, 491, 14, Theme.Text);
    }

    private static void Rule(UiCanvas c, float y) => c.Fill(new RectF(25, y, 935, y + 1), Theme.PanelEdge);

    private static void DrawTab(UiCanvas c, RectF box, string label, bool selected)
    {
        c.Fill(box, selected ? Theme.Brass : Ink, selected ? 0.19f : 0.45f);
        Ui.Rule(c, box.X0, box.X1, box.Y1, selected ? Theme.Gold : Brass);
        if (selected) Ui.Stud(c, box.Center.X, box.Y1, Theme.Focus);
        Ui.HintCentered(c, label, box.Center.X, 32, 15, selected ? Theme.Focus : Muted);
    }

    private RectF PassiveBox(int index)
    {
        var rows = (_passives.Count + Columns - 1) / Columns;
        var height = 388f / Math.Max(4, rows);
        float x = 38 + index % Columns * 200;
        var y = 78 + index / Columns * height;
        return new(x, y, x + 198, y + height - 2);
    }

    private void DrawPassives(UiCanvas c)
    {
        if (_passives.Count == 0)
        {
            Ui.Centered(c, "표시할 패시브가 없습니다.", 338, 260, 16, Muted);
            return;
        }
        for (var i = 0; i < _passives.Count; i++)
        {
            var n = _passives[i];
            var cell = PassiveBox(i);
            var x = cell.X0 + 14;
            var y = cell.Center.Y;
            var selected = i == _passiveIndex;
            if (selected)
            {
                c.Fill(cell, Brass, 0.14f);
                Ui.Rule(c, cell.X0, cell.X1, cell.Y0, Theme.Gold);
                Ui.Stud(c, cell.X0 + 2, y, Theme.Focus);
            }
            Ui.Rule(c, cell.X0, cell.X1, cell.Y1, selected ? Theme.Gold : Brass, selected ? 1f : 0.45f);
            var box = new RectF(x, y - 26, x + 52, y + 26);
            UiRelief.Slot(c, box, !n.Learned, 1f);
            Ui.Icon(c, _world.Defs, n.Skill.Icon, box.Inflate(-4), n.Available || selected ? 1f : 0.4f);
            c.Text(n.Skill.Name, new Vector2(x + 64, y - 21), 16,
                selected ? Theme.Focus : n.Learned ? Theme.Gold : n.Available ? Theme.Text : Muted);
            var status = n.Learned ? $"Lv {n.Level} / {n.Skill.MaxLevel}" : n.Available ? "미습득" : "잠김";
            c.Text(status, new Vector2(x + 64, y + 5), 13, n.Learned ? Theme.Gold : Muted);
        }

        var node = _passives[_passiveIndex];
        var skill = node.Skill;
        var icon = new RectF(670, 84, 730, 144);
        UiRelief.Slot(c, icon, false, 1f);
        Ui.Icon(c, _world.Defs, skill.Icon, icon.Inflate(-4));
        c.Text(skill.Name, new Vector2(744, 87), 19, Theme.Focus);
        var state = node.Learned ? $"습득   Lv {node.Level}" : node.Available ? "보상 후보" : "잠김";
        c.Text(state, new Vector2(744, 116), 14, node.Learned ? Theme.Gold : Muted);
        var top = 158f;
        foreach (var line in Ui.Wrap(c, skill.Desc ?? "", 14, 246))
        {
            c.Text(line, new Vector2(670, top), 14, Theme.Text);
            top += 20;
        }
        if (node.Requirement is { } requirement)
            c.Text($"해금 조건   {requirement}", new Vector2(670, 206), 13, Theme.Gold);
        Ui.Rule(c, 669, 917, 234, Brass);
        c.Text("레벨별 누적 효과", new Vector2(670, 246), 15, Theme.Gold);
        for (var level = 1; level <= skill.MaxLevel; level++)
        {
            var tip = _passiveTips[level - 1];
            var y = 278 + (level - 1) * 62;
            var current = level == node.Level;
            if (current) c.Fill(new RectF(663, y, 923, y + 57), Brass, 0.16f);
            var color = current ? Theme.Focus : Theme.Text;
            c.Text($"Lv {level}", new Vector2(671, y + 17), 14, current ? Theme.Gold : Muted);
            var first = string.IsNullOrEmpty(skill.Desc) ? 0 : 1;
            var lineY = y + 17 - (tip.Lines.Count - first - 1) * 10;
            for (var j = first; j < tip.Lines.Count; j++, lineY += 20)
                c.Text(tip.Lines[j], new Vector2(722, lineY), 13, color);
            if (level < skill.MaxLevel) Ui.Rule(c, 669, 917, y + 59, Brass, 0.55f);
        }
    }

    private void DrawColumn(UiCanvas c, int col)
    {
        var (_, name, color) = _schools[col];
        var x = Axis(col);
        var selected = _focus?.Column == col;
        var half = Pitch / 2 - 2;
        c.Fill(new RectF(x - half, 67, x + half, 477), color, selected ? 0.065f : 0.023f);
        Ui.Centered(c, name, x, 74, 16, color);
        c.Fill(new RectF(x - 55, 85, x - 26, 86), color, 0.5f);
        c.Fill(new RectF(x + 26, 85, x + 55, 86), color, 0.5f);
        // 양쪽 갈래는 서클 경계에서 다시 합친다. 각 노드 아래 이름 자리는 비운다.
        foreach (var n in _nodes)
        {
            if (n.Column != col) continue;
            var y = Y(n.Circle);
            var a = n.Data.Available ? 0.72f : 0.28f;
            var left = Math.Min(x, n.X);
            var right = Math.Max(x, n.X);
            if (n.Circle > 1)
            {
                c.Fill(new RectF(left, y - 28, right + 1, y - 27), color, a);
                c.Fill(new RectF(n.X, y - 28, n.X + 1, y - 18), color, a);
            }
            if (n.Circle < 5)
            {
                c.Fill(new RectF(n.X, y + 38, n.X + 1, y + 43), color, a);
                c.Fill(new RectF(left, y + 42, right + 1, y + 43), color, a);
                c.Fill(new RectF(x, y + 42, x + 1, y + 47), color, a);
            }
        }
    }

    private void DrawNode(UiCanvas c, Node n)
    {
        var selected = _focus == n;
        var data = n.Data;
        var color = _schools[n.Column].Color;
        var x = n.X;
        var y = Y(n.Circle);
        var edge = data.Learned ? Theme.Gold : data.Available ? color : Theme.PanelEdge;
        if (selected)
        {
            c.Disc(new Vector2(x, y), 33, color, 0.12f);
            Ui.Outline(c, new RectF(x - 23, y - 23, x + 23, y + 23), Theme.Focus, 1f, 2f);
        }
        var rect = new RectF(x - 19, y - 19, x + 19, y + 19);
        c.Fill(rect, Theme.Black);
        Ui.Icon(c, _world.Defs, data.Spell.Icon, rect, data.Available || selected ? 1f : 0.48f);
        Ui.Outline(c, rect, edge, 1, data.Learned ? 2 : 1);
        if (data.Learned)
        {
            c.Fill(new RectF(x + 6, y + 6, x + 22, y + 20), Theme.Gold);
            Ui.Centered(c, data.Level.ToString(), x + 14, y + 5, 12, Ink);
        }
        else if (!data.Available)
        {
            c.Fill(new RectF(x + 6, y + 5, x + 21, y + 20), Ink);
            Ui.Outline(c, new RectF(x + 10, y + 7, x + 17, y + 14), Muted);
            c.Fill(new RectF(x + 8, y + 11, x + 19, y + 18), Muted);
            c.Fill(new RectF(x + 13, y + 13, x + 14, y + 16), Ink);
        }
        var size = 12f;
        while (size > 9f && c.MeasureText(data.Spell.Name, size).X > n.Width - 4) size--;
        Ui.Centered(c, data.Spell.Name, x, y + 22, size,
            selected ? Theme.Focus : data.Learned ? Theme.Gold : data.Available ? Theme.Text : Muted);
    }

    private void DrawDetails(UiCanvas c, Node n, SkillTip tip)
    {
        var data = n.Data;
        var spell = data.Spell;
        var school = _schools[n.Column];
        var box = new RectF(670, 79, 726, 135);
        Ui.Icon(c, _world.Defs, spell.Icon, box);
        Ui.Outline(c, box, school.Color);
        c.Text($"{school.Name}   /   서클 {n.Circle}", new Vector2(740, 81), 13, school.Color);
        c.Text(spell.Name, new Vector2(740, 103), 19, Theme.Focus);
        c.Text(Description(spell.Id), new Vector2(670, 143), 13, Theme.Text);
        var state = data.Learned ? $"습득   Lv {data.Level}" : data.Available ? "보상 후보" : "잠김";
        if (data.KeyIndex is >= 0 and < 4) state += $"   [{"QWER"[data.KeyIndex]}]";
        c.Text(state, new Vector2(670, 166), 14, data.Learned ? Theme.Gold : Muted);
        Ui.Right(c, spell.Guard ? "마나 없음" : $"마나  {Core.Sim.Weapons.WeaponStats.ManaCost(spell, _world.Hero.Stats):0.#}", 914, 166, 14, new Rgb(135, 192, 255));
        for (var level = 1; level <= spell.MaxLevel; level++)
        {
            var cell = LevelBox(level, spell.MaxLevel);
            c.Fill(cell, level == _level ? school.Color : level <= data.Level ? Theme.PanelEdge : Ink);
            Ui.Centered(c, level.ToString(), cell.Center.X, 194, 13, level == _level ? Ink : Theme.Text);
        }

        var y = 226f;
        if (data.Requirements.Length != 0)
        {
            c.Text("해금 조건", new Vector2(670, y), 13, Theme.Gold);
            y += 20;
            foreach (var condition in data.Requirements)
            {
                c.Text(condition, new Vector2(670, y), 13, Theme.Text);
                y += 17;
            }
            y += 5;
        }
        var preview = data.Level == _level ? "현재 효과" : "미리보기";
        c.Text($"Lv {_level}   {preview}", new Vector2(670, y), 14, school.Color);
        y += 22;
        // HUD 첫 줄의 서클·원소·마나는 위쪽에 따로 표시한다.
        var spacing = Math.Min(18f, (430f - y - tip.Next.Count * 18f) / Math.Max(1, tip.Lines.Count - 1));
        for (var i = 1; i < tip.Lines.Count; i++)
        {
            var line = tip.Lines[i];
            var size = c.MeasureText(line, 13).X > 246 ? 11 : 13;
            c.Text(line, new Vector2(670, y), size, Theme.Text);
            y += spacing;
        }
        y += 9;
        c.Fill(new RectF(669, y, 915, y + 1), Theme.PanelEdge);
        y += 10;
        if (tip.Next.Count == 0 && _level < spell.MaxLevel) return;
        c.Text(_level == spell.MaxLevel ? "최고 레벨" : $"Lv {_level + 1}   다음 단계", new Vector2(670, y), 14, Theme.Gold);
        foreach (var line in tip.Next)
        {
            y += 18;
            c.Text(line, new Vector2(670, y), 13, Theme.Text);
        }
    }

    private static string Description(string id) => id switch
    {
        "firebolt" => "목표를 향해 빠른 불화살을 쏩니다.",
        "fire_wall" => "목표 지점에 불길을 길게 세웁니다.",
        "inferno" => "키를 누르는 동안 불길을 내뿜습니다.",
        "fireball" => "적에게 닿으면 폭발하는 불덩이를 쏩니다.",
        "hydra" => "불을 쏘는 히드라를 소환합니다.",
        "meteor" => "운석을 떨어뜨려 땅을 불태웁니다.",
        "charged_bolt" => "여러 갈래의 전기가 땅을 타고 퍼집니다.",
        "lightning" => "굽이치는 번개가 적을 관통합니다.",
        "lightning_sentry" => "앞에 세운 구체 셋이 제자리에서 차례로 한 발씩 전류를 쏩니다.",
        "chain_lightning" => "번개가 주변의 다른 적에게 옮겨갑니다.",
        "frost_shield" => "얼음판을 둘러 몇 번의 공격을 받아 냅니다.",
        "lightning_shield" => "날아드는 투사체를 번개로 되돌리고 전기를 흩뿌립니다.",
        "nova" => "주위로 전기 고리가 퍼져 나갑니다.",
        "ball_lightning" => "천천히 나아가는 전류 뭉치가 둘레 적을 지지다 터집니다.",
        "teleport" => "이동 경로와 도착 지점에 번개 피해를 줍니다.",
        "lightning_wall" => "목표 지점에 번개 장벽을 세웁니다.",
        "thunder_storm" => "주변 적에게 주기적으로 벼락을 내립니다.",
        "ice_bolt" => "얼음 화살을 소환해 바라보는 쪽으로 차례로 날립니다.",
        "ice_blast" => "얼음덩이가 한 번 튄 뒤 깨져 직격한 적을 얼리고 파편을 뿌립니다.",
        "frost_nova" => "주위로 서리 고리가 퍼져 나갑니다.",
        "glacial_spike" => "얼음 창이 적중하면 주변에 가시가 솟아 적을 얼립니다.",
        "freezing_strike" => "지팡이에 얼음 검을 맺고, 박자에 맞춰 누르면 세 번까지 내디디며 벱니다. 박자를 놓치면 검이 부서집니다. 언 적을 베면 폭발합니다. 검을 든 동안 다른 주문은 쓸 수 없습니다.",
        "blizzard" => "얼음 폭풍으로 적을 느리게 만듭니다.",
        "frozen_orb" => "얼음 구체가 터지며 파편을 뿌립니다.",
        "twister" => "작은 회오리들이 적을 띄워 끌어당깁니다.",
        "cyclone_armor" => "바람 보호막이 피해를 대신 받습니다.",
        "tornado" => "큰 회오리가 적을 관통하며 끌어당깁니다.",
        "vortex" => "소용돌이가 적을 중심으로 끌어당깁니다.",
        "hurricane" => "몸 주위를 도는 회오리가 적을 휩씁니다.",
        _ => "",
    };
}
