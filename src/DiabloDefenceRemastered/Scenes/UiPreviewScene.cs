using System.Globalization;
using DiabloDefenceRemastered.Core.Sim.Heroes;
using DiabloDefenceRemastered.Loading;
using DiabloDefenceRemastered.Scenes.Overlays;
using DiabloDefenceRemastered.UI;
using Color = Microsoft.Xna.Framework.Color;

namespace DiabloDefenceRemastered.Scenes;

/// <summary>
/// 화면 확인 씬(<c>--preview ui</c>, 단계 2 wp6 — 소유 WP6). 합성 상태로 HUD·상인 창·일시정지 장비 목록·결과 금화 줄을 쪽마다 1초(60 앱 틱)씩 차례로 그린다.
/// 쪽 k(1부터)는 앱 시간 k 초에 캡처하면 늘 같은 그림이다(<c>--capture-at 1,2,…</c>). 상인 물건은 실제 데이터로 <c>ShopStock.Create</c>(상인 전용 흐름 — 고정 씨앗)가 정한다.
/// <list type="number">
/// <item>HUD — 구슬 100%, 물약 0/2, 장비 줄 빈 것, 지갑 0, 순간이동 2/2(가득). 견본 빌드(키 주문·자동 무기·발동 패시브 넷 — 정복자 10중첩·주문 칼날 준비·감전 쿨·수호자 보호막), 자동 칸 스킬 설명.</item>
/// <item>HUD — 구슬 40%, 물약 2/2(가득), 장비 줄 찬 것(보통·마법), 지갑 1,240 번쩍, 순간이동 1/2(둘째 칸 반쯤 참). 같은 견본 빌드, 액티브 줄 첫 칸 스킬 설명.</item>
/// <item>HUD — 구슬 40% 마시는 중(차오름 띠 → 80%), 물약 3/5, 물약 칸 번쩍, 순간이동 0/3(숙련 Lv2 — 첫 칸 30%)·시전 중(쓰는 칸 맥동). 순간이동 칸 스킬 설명.</item>
/// <item>구울 넝마주이(액트 1 — 2026-11-28 던전 상인 하나로) — 카드 넷(장비 셋 + 물약 채우기), 산 것 하나·금화 모자란 카드.</item>
/// <item>구울 넝마주이(액트 2) — 접사 둘 카드가 나오는 씨앗.</item>
/// <item>구울 넝마주이 — 반지 둘이 찬 채 반지를 고름(<c>RingPending</c> — 바꿀 반지 두 장).</item>
/// <item>구울 넝마주이 — 물약 채우기(체력 1·마나 0, 칸 3), 금화가 모자람.</item>
/// <item>구울 넝마주이 — 물약 칸 가득(채우기 살 수 없음).</item>
/// <item>일시정지 빌드·장비 목록, 순간이동 1/2 "못 함"(칸 테 붉음 — 보스 묶음 B).</item>
/// <item>결과 화면(<c>얻은 금화 · 쓴 금화</c>·장비 여섯 칸).</item>
/// <item>마을(영구 성장 — 2026-11-20 메뉴형 마을).</item>
/// </list>
/// 쪽이 바뀔 때 <c>PREVIEW ui page=&lt;k&gt; …</c> 로그 한 줄.
/// </summary>
public sealed class UiPreviewScene(AppServices app) : IScene
{
    public const int PageTicks = 60;
    public const int Pages = 11;

    private readonly GameFlow _flow = GameFlow.Of(app);
    private readonly Hud _hud = new(app);
    private readonly ShopWindow _shopWindow = new(app);
    private World? _world;
    private ShopState? _shop;
    private MerchantDef? _merchant;
    private ResultScene? _result;
    /// <summary>11쪽 마을(영구 성장 — 2026-11-20 메뉴형 마을, 저장이 메모리면 재화 0·단계 0).</summary>
    private TownOverlay? _meta;
    private SceneStack? _stack;
    private int _page = -1;
    private long _now;

    public bool PausesBelow => false;
    public bool DrawsBelow => false;

    public void Enter(SceneStack stack)
    {
        _stack = stack;
        (app.Art as ArtServices)?.PreloadAll();
        _world = new World(app.Defs, app.Options.Seed, null, _flow.DefaultHero());
        _hud.Attach(_world);
        _hud.Minimap.Visible = false;
    }

    public void Exit() { }

    public void FixedTick(in AppTick t, InputFrame input)
    {
        _now = t.Value;
        if (_world is not { } w) return;
        var page = (int)Math.Clamp((_now - 1) / PageTicks, 0, Pages - 1);
        w.Tick = (int)_now;
        if (page == 8) w.Hero.BlinkDeniedTick = w.Tick;   // 못 함 붉은 테를 쪽 내내 켬(실제로는 0.2s)
        if (page == _page) return;
        _page = page;
        Setup(w, page);
        _hud.Attach(w);
        if (page == 1) _hud.FlashGold();
        if (page == 2) _hud.OnPotionDrink(w.Tick);
        app.Log.Info(string.Create(CultureInfo.InvariantCulture, $"PREVIEW ui page={page + 1} {PageName(page)}"));
    }

    private static string PageName(int page) => page switch
    {
        0 => "hud_full_empty",
        1 => "hud_40_full_equipment",
        2 => "hud_drinking",
        3 => "shop_peddler",
        4 => "shop_peddler_act2",
        5 => "shop_ring_pending",
        6 => "shop_refill",
        7 => "shop_refill_full",
        8 => "pause_equipment",
        10 => "meta",
        _ => "result",
    };

    // ── 합성 상태 ────────────────────────────────────

    private void Setup(World w, int page)
    {
        var defs = app.Defs;
        var hero = w.Hero;
        hero.MaxHp = 120f;
        hero.Hp = 120f;
        hero.Heal = default;
        hero.Potions = 0;
        hero.PotionSlotsLevel = 0;
        hero.PotionSpeedLevel = 0;
        hero.Gold = 0;
        Array.Clear(hero.Equipment);
        // 순간이동 충전 칸(보스 묶음 B): 기본 가득, 쪽마다 아래에서 바꿈
        hero.Stats.Clear();
        hero.BlinkCharges = HeroBlink.MaxCharges(hero, defs.Rules.Hero?.Blink);
        hero.BlinkRecharge = hero.BlinkCast = 0f;
        hero.BlinkDeniedTick = int.MinValue / 2;
        for (var i = 0; i < WeaponSlots.SlotCount; i++) hero.Weapons[i] = default;
        for (var i = 0; i < PassiveSlots.SlotCount; i++) hero.Passives[i] = default;
        hero.WeaponSlotsOpen = hero.PassiveSlotsOpen = 0;
        _shop = null;
        _merchant = null;
        _result = null;
        _meta = null;
        switch (page)
        {
            case 0:
                SampleBuild(hero);
                break;
            case 1:
                SampleBuild(hero);
                hero.Hp = 48f;
                hero.Potions = 2;
                hero.Gold = 1240;
                FullEquipment(hero);
                Blink(hero, charges: 0, fill: 0.5f);   // 1칸 — 다 써서 충전 중(짙은 덮개)
                break;
            case 2:
                hero.Hp = 48f;
                hero.Heal = HealOverTime.Start(48f, 180);
                hero.Potions = 3;
                hero.PotionSlotsLevel = 3;
                hero.Gold = 380;
                FullEquipment(hero);
                hero.Stats[StatKey.BlinkCharges] = 1;   // 숙련 Lv2 — 2칸
                Blink(hero, charges: 0, fill: 0.3f);
                hero.BlinkCast = 0.1f;
                break;
            case 3:
                hero.Hp = 90f;
                hero.Gold = 120;
                hero.Equipment[(int)EquipSlot.Head] = Item("eq_cap");
                OpenShop(Peddler, act: 1, room: 4, seed: 7);
                if (_shop is { Cards.Count: > 0 } first) first.Cards[0] = first.Cards[0] with { Bought = true };
                break;
            case 4:
                hero.Gold = 300;
                hero.Equipment[(int)EquipSlot.Staff] = Item("eq_short_staff");
                OpenShop(Peddler, act: 2, room: 3, seed: TwoAffixSeed(Peddler, 2, 3));
                break;
            case 5:
            {
                // 반지 둘을 낀 채 반지 카드(둘째 묶음 staff·ring 에서 반지가 나온 씨앗)를 고름
                hero.Gold = 500;
                var a = RingSeed(1, 4, 1);
                var b = RingSeed(1, 4, a + 1);
                hero.Equipment[(int)EquipSlot.Ring1] = RingCard(1, 4, a);
                hero.Equipment[(int)EquipSlot.Ring2] = RingCard(1, 4, b);
                var seed = RingSeed(1, 6, 1);
                OpenShop(Peddler, act: 1, room: 6, seed: seed);
                if (_shop is { } shop) shop.RingPending = 1;
                break;
            }
            case 6:
                hero.Gold = 20;
                hero.Potions = 1;
                hero.ManaPotions = 0;
                hero.PotionSlotsLevel = 1;
                OpenShop(Peddler, act: 1, room: 5, seed: 1);
                break;
            case 7:
                hero.Gold = 400;
                hero.PotionSlotsLevel = 3;
                hero.Potions = hero.ManaPotions = 5;
                OpenShop(Peddler, act: 2, room: 5, seed: 1);
                break;
            case 10:
                _meta = new TownOverlay(_flow);
                if (_stack is not null) _meta.Enter(_stack);
                break;
            case 8:
                hero.Hp = 100f;
                FullEquipment(hero);
                hero.Stats[StatKey.BlinkCharges] = 1;   // 2칸 중 1칸 — 다음 칸 충전 중(옅은 덮개)
                Blink(hero, charges: 1, fill: 0.6f);
                break;
            default:
            {
                FullEquipment(hero);
                var act = RunPlanner.Root(defs);
                if (act is null) break;
                var result = new RunResult(act.Id, _flow.DefaultHero()?.Id ?? "", false, new RunDepth(1, 6), act.Id, 612f, 14, 1534, 1240);
                var summary = new ResultSummary(result, app.Options.Seed, act, _flow.DefaultHero(), act, [], [], null, 980, [.. hero.Equipment]);
                _result = new ResultScene(_flow, summary);
                break;
            }
        }
    }

    /// <summary>
    /// 스킬 설명·발동 표시 견본 빌드(2026-11-18): 키 주문 1·자동 무기 1·발동 패시브 넷(정복자 10중첩 유지 중·주문 칼날 준비·감전 쿨 2.5초·수호자 보호막 켜짐 + 쿨 40초).
    /// 데이터에 없는 ID 는 건너뛴다.
    /// </summary>
    private void SampleBuild(Hero hero)
    {
        var defs = app.Defs;
        hero.WeaponSlotsOpen = 2;
        hero.PassiveSlotsOpen = 4;
        if (defs.Weapons.TryGet("blizzard", out var spell)) hero.Weapons[0] = new WeaponSlot { Def = spell, Level = 2 };
        if (defs.Weapons.TryGet("firebolt", out var auto)) hero.Weapons[1] = new WeaponSlot { Def = auto, Level = 3 };
        var k = 0;
        foreach (var (id, level) in (ReadOnlySpan<(string, int)>)[("conqueror", 3), ("spellblade", 2), ("electrocute", 1), ("guardian_rune", 2)])
            if (defs.Passives.TryGet(id, out var pd)) hero.Passives[k++] = new PassiveSlot { Def = pd, Level = level };
        hero.ConquerorStacks = Core.Sim.Weapons.Procs.ConquerorMax;
        hero.ConquerorTime = 2f;
        hero.SpellbladeTime = 1.2f;
        hero.ElectrocuteCooldown = 2.5f;
        hero.GuardCooldown = 40f;
        hero.Shield = 20f;
        hero.ShieldTime = 1.5f;
    }

    /// <summary>순간이동 칸 견본: 지금 칸·충전 중인 칸 진행(0..1).</summary>
    private void Blink(Hero hero, int charges, float fill)
    {
        hero.BlinkCharges = charges;
        hero.BlinkRecharge = app.Defs.Rules.Hero?.Blink is { } rules ? HeroBlink.RechargeTime(hero, rules) * fill : 0f;
    }

    private void OpenShop(string merchantId, int act, int room, ulong seed)
    {
        var defs = app.Defs;
        if (!defs.Merchants.TryGet(merchantId, out var m)) return;
        var hero = _world!.Hero;
        _merchant = m;
        _shop = ShopStock.Create(m, act, room, seed, defs, new ShopPotions(hero.Potions, hero.PotionSlotsLevel, hero.PotionSpeedLevel, hero.ManaPotions));
        _shop.Open = true;
        _shopWindow.Sync(null);
        _shopWindow.Sync(_shop);
    }

    /// <summary>던전 상인(2026-11-28 — 구울 넝마주이 하나).</summary>
    private const string Peddler = "peddler";

    /// <summary><paramref name="from"/> 부터 둘째 카드(staff·ring 묶음)가 반지인 첫 씨앗(없으면 <paramref name="from"/>).</summary>
    private ulong RingSeed(int act, int room, ulong from)
    {
        for (var s = from; s < from + 500; s++)
            if (RingCard(act, room, s) is not null) return s;
        return from;
    }

    private EquipItem? RingCard(int act, int room, ulong seed)
    {
        var defs = app.Defs;
        if (!defs.Merchants.TryGet(Peddler, out var m)) return null;
        var shop = ShopStock.Create(m, act, room, seed, defs, default);
        return shop.Cards.Count > 1 && shop.Cards[1].Item is { } item && defs.ItemBases.Get(item.BaseId).Kind == EquipKind.Ring ? item : null;
    }

    /// <summary>접사 둘인 카드가 나오는 첫 씨앗(1..500 — 없으면 1).</summary>
    private ulong TwoAffixSeed(string merchantId, int act, int room)
    {
        var defs = app.Defs;
        if (!defs.Merchants.TryGet(merchantId, out var m)) return 1;
        for (ulong s = 1; s <= 500; s++)
        {
            var shop = ShopStock.Create(m, act, room, s, defs, default);
            if (shop.Cards.Exists(c => c.Item is { Prefix: not null, Suffix: not null })) return s;
        }
        return 1;
    }

    private EquipItem? Item(string baseId, (string Id, float Value)? prefix = null, (string Id, float Value)? suffix = null)
    {
        if (!app.Defs.ItemBases.TryGet(baseId, out var b)) return null;
        RolledAffix? p = prefix is { } pp ? new RolledAffix(pp.Id, pp.Value) : null;
        RolledAffix? s = suffix is { } ss ? new RolledAffix(ss.Id, ss.Value) : null;
        return new EquipItem(baseId, p, s, b.Price);
    }

    /// <summary>장비 여섯 칸 견본(보통 둘·마법 넷 — 접사 둘 하나 포함).</summary>
    private void FullEquipment(Hero hero)
    {
        hero.Equipment[(int)EquipSlot.Head] = Item("eq_helm");
        hero.Equipment[(int)EquipSlot.Body] = Item("eq_ring_mail", ("af_fine", 2f), ("af_fox", 11f));
        hero.Equipment[(int)EquipSlot.Shield] = Item("eq_large_shield");
        hero.Equipment[(int)EquipSlot.Staff] = Item("eq_long_staff", suffix: ("af_jaguar", 20f));
        hero.Equipment[(int)EquipSlot.Ring1] = Item("eq_ring", ("af_jagged", 0.04f));
        hero.Equipment[(int)EquipSlot.Ring2] = Item("eq_ring", suffix: ("af_harmony", 0.5f));
    }

    // ── 그리기 ───────────────────────────────────────

    public void Draw(RenderContext rc, float alpha)
    {
        rc.Device.Clear(new Color(34, 30, 28));
        if (_meta is not null)
        {
            _meta.Draw(rc, 1f);
            return;
        }
        if (_result is not null)
        {
            _result.Draw(rc, 1f);
            return;
        }
        if (_flow.Canvas is not { } c || _world is not { } w) return;
        c.Begin(rc);
        // 스킬 설명 견본(2026-11-18): 1쪽 스킬 줄 자동 무기 칸, 2쪽 스킬 줄 첫 칸, 3쪽 순간이동 칸에 마우스를 둔 것처럼
        var hero = w.Hero;
        _hud.Mouse = _page switch
        {
            0 => Hud.ActiveBox(1, Math.Clamp(hero.WeaponSlotsOpen, 1, WeaponSlots.ActiveSlots)).Center,   // 견본 빌드의 자동 무기 = 둘째 칸(W 자리 — 2026-11-25 자동 칸이 스킬 줄로)
            1 => Hud.ActiveBox(0, Math.Clamp(hero.WeaponSlotsOpen, 1, WeaponSlots.ActiveSlots)).Center,
            2 => Hud.TeleportReserve.Center,
            _ => null,
        };
        _hud.Draw(c, rc, null, tips: true);
        if (_shop is { } shop) _shopWindow.Draw(c, new ShopView(shop, _merchant, w.Hero, app.Defs));
        if (_page == 8)
        {
            Ui.Backdrop(c, new RectF(PauseOverlay.PanelRight - 540, 110, PauseOverlay.PanelRight, PauseOverlay.BuildHeight(w.Hero) + 16f));
            PauseOverlay.DrawBuild(c, app, w.Hero);
        }
        c.Text($"--preview ui {_page + 1}/{Pages} — {PageName(_page)}", new Vector2(300, 524), Theme.SmallText, Theme.TextDim);
        c.End();
    }
}
