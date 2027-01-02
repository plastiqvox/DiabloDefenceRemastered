using System.Globalization;
using DiabloDefenceRemastered.Core.Sim.Heroes;
using DiabloDefenceRemastered.Core.Sim.Progression;
using DiabloDefenceRemastered.Loading;
using DiabloDefenceRemastered.Scenes.Overlays;
using DiabloDefenceRemastered.UI;
using Color = Microsoft.Xna.Framework.Color;

namespace DiabloDefenceRemastered.Scenes;

/// <summary>
/// 화면 확인 씬(<c>--preview ui</c>, 단계 2 wp6 — 소유 WP6). 합성 상태로 HUD·상인 창·일시정지 장비 목록·결과 금화 줄을 쪽마다 1초(60 앱 틱)씩 차례로 그린다.
/// 쪽 k(1부터)는 앱 시간 k 초에 캡처하면 늘 같은 그림이다(<c>--capture-at 1,2,…</c>). 상인 물건은 실제 데이터로 <c>ShopStock.Create</c>(상인 전용 흐름 — 고정 씨앗)가 정한다.
/// <list type="number">
/// <item>HUD — 구슬 100%, 물약 0/2, 장비 줄 빈 것, 지갑 0, 스태미나 100%. 견본 빌드(키 주문 둘·패시브 넷 — 화염 숙련·불씨 터짐·원소 교차·수호자 보호막, 2026-12-03 패시브 재편), 둘째 칸 스킬 설명.</item>
/// <item>HUD — 구슬 40%, 물약 2/2(가득), 장비 줄 찬 것(보통·마법), 지갑 1,240 번쩍, 스태미나 50%. 같은 견본 빌드, 액티브 줄 첫 칸 스킬 설명.</item>
/// <item>HUD — 구슬 40% 마시는 중(차오름 띠 → 80%), 물약 3/5, 물약 칸 번쩍, 스태미나 70%·회피 중. 대시 칸 설명.</item>
/// <item>구울 넝마주이(액트 1 — 2026-11-28 던전 상인 하나로) — 카드 넷(장비 셋 + 물약 채우기), 산 것 하나·금화 모자란 카드.</item>
/// <item>구울 넝마주이(액트 2) — 접사 둘 카드가 나오는 씨앗.</item>
/// <item>구울 넝마주이 — 반지 둘이 찬 채 반지를 고름(<c>RingPending</c> — 바꿀 반지 두 장).</item>
/// <item>구울 넝마주이 — 물약 채우기(체력 1·마나 0, 칸 3), 금화가 모자람.</item>
/// <item>구울 넝마주이 — 물약 칸 가득(채우기 살 수 없음).</item>
/// <item>일시정지 빌드·장비 목록, 스태미나 15% "못 함"(칸 테 붉음 — 보스 묶음 B).</item>
/// <item>결과 화면(방 메달·전투 기록·주문별 피해·장비 여섯 칸).</item>
/// <item>마을(영구 성장 — 2026-11-20 메뉴형 마을).</item>
/// <item>체력·마나 구슬 — 가득·일부·빈 상태와 회복 예정량 비교.</item>
/// <item>보스 체력바 — 네 줄 배치와 우두머리 등급.</item>
/// <item>보스 체력바 — 중간 보스의 피격 잔량과 빈 상태 반복.</item>
/// <item>등불 — 실제 HUD에서 점차 작아지는 불길·잔불과 버프별 색상 비교.</item>
/// <item>스킬 트리 — 습득한 주문의 현재 레벨과 다음 단계.</item>
/// <item>스킬 트리 — 잠긴 주문의 해금 조건과 레벨 미리보기.</item>
/// <item>결과 화면 주문 분석.</item>
/// <item>결과 화면 성장 기록.</item>
/// <item>결과 화면 방 메달 설명.</item>
/// <item>스킬 트리 — 습득한 패시브의 누적 효과.</item>
/// <item>스킬 트리 — 잠긴 패시브의 해금 조건.</item>
/// </list>
/// 쪽이 바뀔 때 <c>PREVIEW ui page=&lt;k&gt; …</c> 로그 한 줄.
/// </summary>
public sealed class UiPreviewScene(AppServices app) : IScene
{
    public const int PageTicks = 60;
    public const int Pages = 22;

    private readonly GameFlow _flow = GameFlow.Of(app);
    private readonly Hud _hud = new(app);
    private readonly ShopWindow _shopWindow = new(app);
    private World? _world;
    private ShopState? _shop;
    private MerchantDef? _merchant;
    private ResultScene? _result;
    /// <summary>11쪽 마을(영구 성장 — 2026-11-20 메뉴형 마을, 저장이 메모리면 재화 0·단계 0).</summary>
    private TownOverlay? _meta;
    private SpellTreeView? _tree;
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
        11 => "orb_levels",
        12 => "boss_stack",
        13 => "boss_damage",
        14 => "lantern_flame",
        15 => "spell_tree",
        16 => "spell_tree_locked",
        17 => "result_spells",
        18 => "result_growth",
        19 => "result_room",
        20 => "passive_tree",
        21 => "passive_tree_locked",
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
        w.RunStats.Kills = 0;
        w.RunStats.Shards = 0;
        Array.Clear(hero.Equipment);
        // 스태미나: 기본 가득, 쪽마다 아래에서 바꿈
        hero.Stats.Clear();
        HeroBlink.Fill(w);
        hero.BlinkDeniedTick = int.MinValue / 2;
        for (var i = 0; i < WeaponSlots.SlotCount; i++) hero.Weapons[i] = default;
        for (var i = 0; i < PassiveSlots.SlotCount; i++) hero.Passives[i] = default;
        hero.WeaponSlotsOpen = hero.PassiveSlotsOpen = 0;
        _shop = null;
        _merchant = null;
        _result = null;
        _meta = null;
        _tree = null;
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
                w.RunStats.Kills = 1354;
                w.RunStats.Shards = 35;
                FullEquipment(hero);
                hero.Stamina *= 0.5f;
                break;
            case 2:
                hero.Hp = 48f;
                hero.Heal = HealOverTime.Start(48f, 180);
                hero.Potions = 3;
                hero.PotionSlotsLevel = 3;
                hero.Gold = 380;
                FullEquipment(hero);
                hero.Stamina *= 0.7f;
                hero.DashTime = 0.1f;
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
            case 11:
            case 12:
            case 13:
            case 14:
                break;
            case 15:
            case 16:
                SampleBuild(hero);
                _tree = new SpellTreeView(w, page == 15 ? "firebolt" : "frozen_orb");
                break;
            case 20:
            case 21:
                hero.PassiveSlotsOpen = 3;
                hero.Passives[0] = new PassiveSlot { Def = w.Defs.Passives.Get("cold_mastery"), Level = 2 };
                hero.Passives[1] = new PassiveSlot { Def = w.Defs.Passives.Get("vitality"), Level = 1 };
                _tree = new SpellTreeView(w, page == 20 ? "cold_mastery" : "mana_siphon");
                break;
            case 8:
                hero.Hp = 100f;
                FullEquipment(hero);
                SampleBuild(hero);
                HeroStats.Recompute(w);
                hero.Stamina *= 0.15f;
                break;
            default:
            {
                FullEquipment(hero);
                SampleBuild(hero);
                var act = RunPlanner.Root(defs);
                if (act is null) break;
                var result = new RunResult(act.Id, _flow.DefaultHero()?.Id ?? "", false, new RunDepth(1, 6), act.Id, 612f, 14, 1534, 1240);
                string[] rewards = ["reward_tome", "reward_chest", "reward_potion", "reward_peddler", "reward_elixir", "reward_shards"];
                var rooms = rewards.Select((id, i) => new RoomRecord(1, i + 1, "", "", id, null, 0, 0, 6120, 14,
                    HpIn: 130, Kills: 251, DamageTaken: 87, HpOut: i == 5 ? 0 : 63, CombatTicks: 4980, RewardCollected: i < 5)).ToArray();
                List<WeaponDamageLine> spells = [];
                foreach (var (id, damage) in new[] { ("firebolt", 68724), ("charged_bolt", 39680), ("chain_lightning", 21728), ("blizzard", 8450) })
                    if (defs.Weapons.TryGet(id, out var def)) spells.Add(new WeaponDamageLine(def, damage, damage / result.RunTime, 5 - spells.Count, 103 - spells.Count * 29, damage / 100));
                var stats = new RunStats { GoldSpent = 980, Shards = 35, EliteKills = 15, DamageTaken = 542, Healing = 412,
                    Blinks = 58, PerfectDodges = 19, LongestSafeTicks = 4270, PotionsDrunk = 12, MaxHit = 1275,
                    DamageDealt = spells.Sum(s => s.Damage), Crits = 560, Hits = 2300 };
                var summary = new ResultSummary(result, app.Options.Seed, act, _flow.DefaultHero(), act, rooms, spells, null,
                    stats, ResultSummary.PassiveLines(w), "구울의 돌진", [.. hero.Equipment]);
                _result = new ResultScene(_flow, summary);
                if (page is 17 or 18) _result.PreviewTab(page - 16);
                if (page == 19) _result.PreviewTab(0, RoomPathArt.Box(4, act.Rooms.Count, 102).Center);
                break;
            }
        }
    }

    /// <summary>
    /// 스킬 설명·발동 표시 견본 빌드(2026-11-18): 키 주문 2(2026-11-29 자동 무기를 없애 파이어볼트도 키 주문)·발동 패시브 넷(정복자 10중첩 유지 중·주문 칼날 준비·감전 쿨 2.5초·수호자 보호막 켜짐 + 쿨 40초).
    /// 데이터에 없는 ID 는 건너뛴다.
    /// </summary>
    private void SampleBuild(Hero hero)
    {
        var defs = app.Defs;
        hero.WeaponSlotsOpen = 2;
        hero.PassiveSlotsOpen = 4;
        if (defs.Weapons.TryGet("blizzard", out var spell)) hero.Weapons[0] = new WeaponSlot { Def = spell, Level = 2 };
        if (defs.Weapons.TryGet("firebolt", out var bolt)) hero.Weapons[1] = new WeaponSlot { Def = bolt, Level = 3 };
        var k = 0;
        foreach (var (id, level) in (ReadOnlySpan<(string, int)>)[("fire_mastery", 3), ("mana_saving", 2), ("element_cross", 1), ("guard", 2)])
            if (defs.Passives.TryGet(id, out var pd)) hero.Passives[k++] = new PassiveSlot { Def = pd, Level = level };
        hero.GuardCooldown = 40f;
        hero.Shield = 20f;
        hero.ShieldTime = 1.5f;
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
        hero.Equipment[(int)EquipSlot.Ring2] = Item("eq_ring", suffix: ("af_protection", 1f));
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
        if (_tree is not null)
        {
            _tree.Draw(c);
            c.End();
            return;
        }
        if (_page == 11)
        {
            c.Text("체력 · 마나 — 수위와 회복 예정량", new Vector2(48, 46), Theme.BodyText, Theme.Text);
            float[] ratios = [1f, 0.65f, 0.4f, 0.15f, 0f, 0.4f];
            string[] labels = ["100%", "65%", "40%", "15%", "0%", "40% → 80%"];
            for (var i = 0; i < ratios.Length; i++)
            {
                var x = 70f + i * 145f;
                var healthBox = new RectF(x, 150, x + 72, 222);
                var manaBox = new RectF(x, 310, x + 72, 382);
                var target = i == 5 ? 0.8f : -1f;
                Hud.DrawOrb(c, app, healthBox, Hud.OrbCell, ratios[i], target, w.Tick, Theme.Red, Theme.DarkRed);
                Hud.DrawOrb(c, app, manaBox, Hud.ManaOrbCell, ratios[i], target, w.Tick, Theme.Focus, Theme.DarkRed);
                Ui.Centered(c, labels[i], x + 36f, 240, Theme.SmallText, Theme.Text);
                Ui.Centered(c, labels[i], x + 36f, 400, Theme.SmallText, Theme.Text);
            }
            c.End();
            return;
        }
        if (_page == 14)
        {
            _hud.Mouse = null;
            _hud.Draw(c, rc, null, tips: false);
            if (app.Defs.Rules.Lantern?.Lamps is { Buffs.Count: > 0 } rules)
            {
                var phase = MathF.Max(0f, _now / 60f - 14f) % 8f;
                var buff = rules.Buffs[0];
                _hud.DrawBossBars(c, [new("몰락한 현왕 아르켄", 0.76f, true, true)], 62f);
                Lamp? lamp = phase < 6f ? new Lamp { Burn = rules.Burn * (1f - phase / 6f) } : null;
                var linger = rules.Linger * Math.Clamp((8f - phase) / 2f, 0f, 1f);
                Hud.DrawLampBuff(c, app, buff, SkillInfo.LampBuffEffect(w, buff), lamp, rules, linger, w.Tick);
                c.Text("등불 — 불길 크기와 버프 색상", new Vector2(290, 115), 18f, Theme.Text);
                float[] levels = [1f, 0.75f, 0.5f, 0.25f, 0.1f, 0f];
                for (var col = 0; col < levels.Length; col++)
                    Ui.Centered(c, $"{levels[col]:P0}", 413 + col * 80, 147, 11f, Theme.TextDim);
                for (var row = 0; row < rules.Buffs.Count; row++)
                {
                    var b = rules.Buffs[row];
                    var y = 167 + row * 38;
                    c.Text(b.Name, new Vector2(290, y + 11), Theme.SmallText, Theme.Text);
                    for (var col = 0; col < levels.Length; col++)
                        LanternFlameArt.Draw(c, app, new RectF(400 + col * 80, y, 426 + col * 80, y + 36), levels[col], b.Color, w.Tick);
                }
            }
            c.End();
            return;
        }
        if (_page is 12 or 13)
        {
            _hud.Mouse = null;
            _hud.Draw(c, rc, null, tips: false);
            var phase = Math.Max(0, w.Tick - 13 * PageTicks) / 60f % 3.6f;
            var ratio = phase < 0.8f ? 1f : phase < 1.6f ? 0.72f : phase < 2.5f ? 0.35f : phase < 2.9f ? 0.12f : 0f;
            var morden = w.Defs.Enemies.Get("rotfeast").Name;
            var isella = w.Defs.Enemies.Get("blackash").Name;
            BossBarLine[] bars = _page == 12
                ? [new("몰락한 현왕 아르켄", 1f, true, true), new(morden, 0.66f, false), new(isella, 0.38f, false), new("해골 대장", 0.15f, false)]
                : [new(isella, ratio, true), new(morden, 0.6f, false)];
            _hud.DrawBossBars(c, bars, 48f);
            Ui.Centered(c, _page == 12 ? "우두머리 · 중간 보스 동시 표시" : $"중간 보스 · 체력 {ratio:P0} · 피격 잔량 반복", Theme.Width / 2, 240f, Theme.SmallText, Theme.TextDim);
            c.End();
            return;
        }
        // 첫 두 쪽 전반부에는 빈 갑옷 칸과 착용한 갑옷을, 후반부에는 기존 주문 설명을 보여 준다.
        var hero = w.Hero;
        _hud.Mouse = _page switch
        {
            0 or 1 when (_now - 1) % PageTicks < PageTicks / 2 => new Vector2(52, 24),
            0 => Hud.ActiveBox(1, Math.Clamp(hero.WeaponSlotsOpen, 1, WeaponSlots.ActiveSlots)).Center,   // 견본 빌드의 파이어볼트 = 둘째 칸(W 자리)
            1 => Hud.ActiveBox(0, Math.Clamp(hero.WeaponSlotsOpen, 1, WeaponSlots.ActiveSlots)).Center,
            2 => Hud.DashBox.Center,
            _ => null,
        };
        _hud.Draw(c, rc, null, tips: true);
        if (_page is >= 0 and <= 2)
        {
            var current = _page == 0 ? 0 : _page == 1 ? 4 : 8;
            string[] rewards = ["reward_tome", "reward_chest", "reward_potion", "reward_peddler", "reward_elixir", "shrine_enchanted", "reward_shards", "shrine_elemental"];
            var cells = new RoomStripCell[9];
            for (var i = 0; i < cells.Length; i++)
                cells[i] = new RoomStripCell(i + 1, i == 8 ? RoomKind.Boss : i is 4 or 6 ? RoomKind.Elite : RoomKind.Normal,
                    i < current, i == current, i < current ? rewards[i] : null);
            Ui.Centered(c, $"납골당 {current + 1} / 9", Theme.Width / 2, 12f, Theme.BodyText, Theme.Text);
            Vector2? pathMouse = _page == 1 ? RoomPathArt.Box(3, cells.Length, 32f).Center : null;
            RoomPathArt.Draw(c, app, cells, 32f, pathMouse, out var hovered);
            Ui.Centered(c, "일반: 교차한 검 · 정예: 해골 · 우두머리: 왕관 해골", Theme.Width / 2, 95f, Theme.SmallText, Theme.TextDim);
            Ui.Centered(c, "지나온 방은 보상과 체크 · 현재 방은 붉은 바탕과 황동 테", Theme.Width / 2, 115f, Theme.SmallText, Theme.TextDim);
            if (hovered >= 0) Hud.DrawTip(c, RoomPathArt.Tip(app, cells[hovered]), RoomPathArt.Box(hovered, cells.Length, 32f));
        }
        if (_shop is { } shop) _shopWindow.Draw(c, new ShopView(shop, _merchant, w.Hero, app.Defs));
        if (_page == 8)
        {
            Ui.Backdrop(c, new RectF(PauseOverlay.PanelRight - 540, 110, PauseOverlay.PanelRight, PauseOverlay.BuildHeight(w) + 16f));
            PauseOverlay.DrawBuild(c, app, w);
        }
        c.Text($"--preview ui {_page + 1}/{Pages} — {PageName(_page)}", new Vector2(300, 524), Theme.SmallText, Theme.TextDim);
        c.End();
    }
}
