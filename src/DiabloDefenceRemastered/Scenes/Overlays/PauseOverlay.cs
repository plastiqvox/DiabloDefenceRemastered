using System.Globalization;
using DiabloDefenceRemastered.Core.Sim.Combat;
using DiabloDefenceRemastered.Core.Sim.Heroes;
using DiabloDefenceRemastered.Rendering;
using DiabloDefenceRemastered.UI;

namespace DiabloDefenceRemastered.Scenes.Overlays;

/// <summary>
/// 일시정지 (설계서 8.1, 기획 12.3). Esc/P 로 열고 닫는다. 납골당에서만 포기를 보이고 한 번 더 확인한다.
/// 가운데에 지금 빌드(무기·패시브·축복과 레벨, 능력치 요약), 오른쪽에 장비 여섯 칸(이름 등급 색 + 효과 한 줄 — v0.9, 단계 2 wp6). 들어오면 <c>Audio.SetPaused(true)</c>, 나가면 false(7.9).
/// 저장은 방에 들어설 때와 길에서 일이 있을 때마다 저절로 되므로(<see cref="PlayScene.Leave"/>) 나가기만 하면 된다.
/// </summary>
public sealed class PauseOverlay(GameFlow flow, PlayScene play) : IScene
{
    private readonly MenuList _menu = new(MenuCenter, 200, 34f, 260f);
    private readonly List<Item> _items = [];
    private ConfirmDialog? _confirm;
    private SceneStack? _stack;

    private enum Item { Resume, SpellTree, Settings, Leave, Forfeit }

    public bool PausesBelow => true;
    public bool DrawsBelow => true;
    public MenuList Menu => _menu;

    public void Enter(SceneStack stack)
    {
        _stack = stack;
        BuildMenu();
        flow.LogScene("Pause");
        flow.App.Audio?.SetPaused(true);
    }

    public void Exit() => flow.App.Audio?.SetPaused(false);

    private void BuildMenu()
    {
        _items.Clear();
        _items.Add(Item.Resume);
        _items.Add(Item.SpellTree);
        _items.Add(Item.Settings);
        _items.Add(Item.Leave);
        if (!play.OnRoad) _items.Add(Item.Forfeit);
        _menu.SetItems(_items.Select(i => new MenuItem(i switch
        {
            Item.Resume => "계속하기",
            Item.SpellTree => "스킬 트리  [K]",
            Item.Settings => "설정",
            Item.Leave => "타이틀로 나가기",
            _ => "포기",
        })));
    }

    public void FixedTick(in AppTick t, InputFrame input)
    {
        flow.Now = t;
        if (_confirm is { } dialog)
        {
            if (dialog.Update(input, flow.MouseVirtual(input), flow.App.Audio) is not { } accepted) return;
            _confirm = null;
            _menu.ResetMouse();
            if (accepted)
            {
                play.Forfeit();
                _stack?.Pop();
            }
            return;
        }
        if (input.IsPressed(UiButtons.SpellTree))
        {
            _stack?.Push(new SpellTreeOverlay(flow, play.World, alreadyPaused: true));
            return;
        }
        if (input.IsPressed(UiButtons.Pause) || input.IsPressed(UiButtons.Cancel))
        {
            _stack?.Pop();
            return;
        }
        var pick = _menu.Update(input, flow.MouseVirtual(input), out var moved);
        if (moved) flow.App.Audio?.PlayUi("menu_move");
        if (pick >= 0)
        {
            _menu.SetFocus(pick);
            Choose(pick);
        }
    }

    /// <summary>메뉴 줄 고르기(시험·자동 확인용으로 공개).</summary>
    public void Choose(int index)
    {
        flow.App.Audio?.PlayUi("menu_select");
        switch (_items[index])
        {
            case Item.Resume:
                _stack?.Pop();
                break;
            case Item.SpellTree:
                _stack?.Push(new SpellTreeOverlay(flow, play.World, alreadyPaused: true));
                break;
            case Item.Settings:
                _stack?.Push(new SettingsOverlay(flow));
                break;
            case Item.Leave:
                _stack?.Pop();
                play.Leave();
                break;
            case Item.Forfeit:
                _confirm = new ConfirmDialog("이번 판을 포기할까요?", "이번 판을 끝내고 결과 화면으로 이동합니다.",
                    "포기하면 되돌릴 수 없습니다.", "포기");
                break;
        }
    }

    public void Draw(RenderContext rc, float alpha)
    {
        if (flow.Canvas is not { } c) return;
        c.Begin(rc);
        // 바탕 판: 왼쪽 메뉴(알림 줄 포함)·가운데 빌드 목록·오른쪽 장비 여섯 칸을 한 판에 — 아래는 셋 중 긴 쪽
        var world = play.World;
        var menuBottom = _menu.Top + _items.Count * _menu.Spacing + (play.OnRoad ? 37 : 59);
        Ui.Backdrop(c, new RectF(MenuLeft, 110, PanelRight, MathF.Max(BuildHeight(world), menuBottom) + 16f));
        Ui.Centered(c, "일시정지", MenuCenter, 130, Theme.TitleText, Theme.Gold);
        _menu.Draw(c);
        DrawExitHelp(c);
        DrawBuild(c, flow.App, world);
        _confirm?.Draw(c);
        c.End();
    }

    private void DrawExitHelp(UiCanvas c)
    {
        var y = _menu.Top + _items.Count * _menu.Spacing + 5;
        Ui.Rule(c, 82, 338, y, Theme.Brass);
        Row(Item.Leave, "나가기", play.OnRoad ? "저장됨  ·  이 근처부터 이어 합니다." : "저장됨  ·  이 방 처음부터 이어 합니다.", y + 10);
        if (!play.OnRoad) Row(Item.Forfeit, "포기", "이번 판을 끝내고 결과 화면으로 갑니다.", y + 32);

        void Row(Item item, string label, string text, float top)
        {
            var focus = _items[_menu.Focus] == item;
            c.Text(label, new Vector2(87, top), 14, item == Item.Leave ? Theme.Gold : new Rgb(235, 151, 122));
            var line = Ui.FitLine(c, text, 200, 14);
            c.Text(line.Text, new Vector2(134, top), line.Size, focus ? Theme.Focus : Theme.TextDim);
        }
    }

    // 배치(가상 px, v0.9 단계 2 wp6 — 장비 칸이 들어갈 셋째 열을 위해 판을 넓힘)
    public const float MenuLeft = 70f;
    public const float MenuCenter = 210f;
    public const float BuildX = 380f;
    public const float EquipX = 640f;
    public const float PanelRight = 900f;

    /// <summary>빌드·장비 목록이 차지하는 아래 끝(바탕 판 높이).</summary>
    public static float BuildHeight(World world)
    {
        var hero = world.Hero;
        var named = 0;
        for (var i = 0; i < WeaponSlots.SlotCount; i++) if (hero.Weapons[i].Def is not null) named++;
        for (var i = 0; i < PassiveSlots.SlotCount; i++) if (hero.Passives[i].Def is not null) named++;
        for (var i = 0; i < BlessingSlots.SlotCount; i++) if (hero.Blessings[i].Def is not null) named++;
        var build = 120f + 32f + named * 20f + 10f + StatLines(world).Count() * 16f;
        var equip = 120f + 32f + EquipSlots.Count * EquipRow;
        return MathF.Max(build, equip);
    }

    private const float EquipRow = 36f;

    /// <summary>
    /// 지금 빌드(기획 12.3): 가운데 열 = 무기·패시브·축복과 레벨, 능력치 요약 / 오른쪽 열 = 장비 여섯 칸의 이름(등급 색 — 보통 흰·마법 파랑)과 효과 한 줄씩(v0.9 —
    /// 장비를 자세히 보는 곳은 여기와 상인 창뿐). 빈 칸은 칸 이름을 흐리게. <c>--preview ui</c> 도 부른다.
    /// </summary>
    public static void DrawBuild(UiCanvas c, AppServices app, World world)
    {
        var hero = world.Hero;
        var x = BuildX;
        var y = 120f;
        c.Text("빌드", new Vector2(x, y), Theme.MenuText, Theme.Gold);
        y += 32;
        for (var i = 0; i < WeaponSlots.SlotCount; i++)
            if (hero.Weapons[i].Def is { } w)
            {
                c.Text($"{w.Name} Lv {hero.Weapons[i].Level}{(hero.Weapons[i].Evolved ? " (진화)" : "")}", new Vector2(x, y), Theme.BodyText, Theme.WeaponBand);
                y += 20;
            }
        for (var i = 0; i < PassiveSlots.SlotCount; i++)
            if (hero.Passives[i].Def is { } p)
            {
                c.Text($"{p.Name} Lv {hero.Passives[i].Level}", new Vector2(x, y), Theme.BodyText, Theme.PassiveBand);
                y += 20;
            }
        for (var i = 0; i < BlessingSlots.SlotCount; i++)
            if (hero.Blessings[i].Def is { } b)
            {
                c.Text(b.Name, new Vector2(x, y), Theme.BodyText, Theme.Text);
                y += 20;
            }
        y += 10;
        foreach (var line in StatLines(world))
        {
            c.Text(line, new Vector2(x, y), Theme.SmallText, Theme.TextDim);
            y += 16;
        }

        // 장비 여섯 칸
        var defs = app.Defs;
        var rules = defs.Rules.Equipment;
        var ex = EquipX;
        var ey = 120f;
        c.Text("장비", new Vector2(ex, ey), Theme.MenuText, Theme.Gold);
        ey += 32;
        var width = PanelRight - 10f - (ex + 26f);
        for (var i = 0; i < EquipSlots.Count; i++)
        {
            var item = hero.Equipment[i];
            var icon = new RectF(ex - 3, ey + 1, ex + 21, ey + 25);
            HudInsignia.Equipment(c, app, (EquipSlot)i, item, icon);
            if (item is null)
            {
                c.Text(ItemText.SlotName((EquipSlot)i), new Vector2(ex + 26, ey), Theme.BodyText, Theme.Grey);
                ey += EquipRow;
                continue;
            }
            var name = Ui.FitLine(c, ItemText.Name(item, defs), width, 15);
            var effect = Ui.FitLine(c, ItemText.OneLine(item, defs, rules), width, Theme.SmallText);
            c.Text(name.Text, new Vector2(ex + 26, ey), name.Size, item.Magic ? ShopWindow.MagicText : Theme.White);
            c.Text(effect.Text, new Vector2(ex + 26, ey + 18), effect.Size, Theme.TextDim);
            ey += EquipRow;
        }
    }

    /// <summary>장비·패시브·레벨업을 합산한 전투 수치. 이동 속도는 걷기 기준이다.</summary>
    private static IEnumerable<string> StatLines(World world)
    {
        var hero = world.Hero;
        var s = hero.Stats;
        var inv = CultureInfo.InvariantCulture;
        yield return string.Create(inv, $"최대 체력 {hero.MaxHp:0}  ·  방어 {s[StatKey.Armor]:0.##}");
        yield return string.Create(inv, $"최대 마나 {s[StatKey.MaxMana]:0}  ·  회복 {s[StatKey.ManaRegen]:0.##}/초");
        if (world.Defs.Rules.Hero?.Blink is { } blink)
        {
            yield return string.Create(inv, $"최대 스태미나 {HeroBlink.MaxStamina(world):0}  ·  회복 {HeroBlink.Regen(hero, blink):0.##}/초");
            yield return string.Create(inv, $"이동 속도 {HeroStats.MoveSpeed(hero):0.#}  ·  대시 거리 {HeroBlink.Distance(hero, blink):0}");
        }
        else yield return string.Create(inv, $"이동 속도 {HeroStats.MoveSpeed(hero):0.#}");
        yield return string.Create(inv, $"피해 {s[StatKey.DamagePct] * 100:+0;-0;0}%");
        var surge = world.Combat.SurgeTicks > 0 ? world.Combat.SurgePct : 0f;
        var cd = (1f - DamageMath.FinalCooldown(1f, s[StatKey.CooldownPct], surge)) * 100f;
        yield return cd < 0 ? string.Create(inv, $"쿨다운 증가 +{-cd:0.#}%") : string.Create(inv, $"쿨다운 감소 {cd:+0.#;-0.#;0}%");
        yield return string.Create(inv, $"치명타 확률 {Math.Min(1f, s[StatKey.CritChance]) * 100:0.#}%  ·  피해 ×{DamageMath.CritBase + Math.Max(0f, s[StatKey.CritDamage]):0.###}");
        yield return string.Create(inv, $"획득 반경 {HeroStats.PickupRadius(hero):0.#}");
    }
}
