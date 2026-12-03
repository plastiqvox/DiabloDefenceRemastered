using DiabloDefenceRemastered.Core.Data.Loading;
using DiabloDefenceRemastered.Core.Modules;
using DiabloDefenceRemastered.Core.Save;
using DiabloDefenceRemastered.Core.Sim.Heroes;
using DiabloDefenceRemastered.Core.Sim.Progression;
using DiabloDefenceRemastered.Tests.Combat;
using DiabloDefenceRemastered.Tests.Data;
using DiabloDefenceRemastered.Tests.Shops;

namespace DiabloDefenceRemastered.Tests.Progression;

/// <summary>
/// 육성 개편 1단계(2026-11-18, <c>docs/reviews/progression-review.md</c> 7절): 강화 창(보물 상자 책·정예 상자 → 고르는 창, 같은 횟수)·능력치형 패시브 후보 제외·
/// 시작 마법서의 시체 주문 제외·문 위 카드 미리 보기·방 정리 기본 파편·클리어 파편 덩이·저장 <c>act_clears</c>.
/// </summary>
public class ProgressionStage1Tests
{
    private const string UpgradeId = "t_reward_upgrade";

    /// <summary>합성 정의 + 강화 창(<c>rules.rooms.upgrade_reward</c> — 가진 주문·패시브 강화만).</summary>
    private static GameDefs UpgradeDefs()
    {
        var d = ShopKit.Defs();
        var upgrade = d.Rewards.Get(TestDefs.RewardTomeId) with
        {
            Id = UpgradeId, Name = "강화", Cards = new RewardCardsDef { OwnedWeapon = 100, OwnedPassive = 100 },
        };
        return Copy(d, rules: d.Rules with { Rooms = d.Rules.Rooms! with { UpgradeReward = DefRef<RewardDef>.To(upgrade) } },
                    rewards: new DefTable<RewardDef>([.. d.Rewards.All, upgrade]));
    }

    /// <summary>GameDefs 는 record 가 아니라 칸을 하나씩 옮긴다(주어진 칸만 바꿈).</summary>
    private static GameDefs Copy(GameDefs d, RulesDef? rules = null, DefTable<RewardDef>? rewards = null, DefTable<PassiveDef>? passives = null, DefTable<StageDef>? stages = null,
                                 DefTable<WeaponDef>? weapons = null, DefTable<EvolutionDef>? evolutions = null) => new()
    {
        Rules = rules ?? d.Rules, Sprites = d.Sprites, SpriteSets = d.SpriteSets, Effects = d.Effects, Projectiles = d.Projectiles, Tilesets = d.Tilesets, Maps = d.Maps,
        Enemies = d.Enemies, Affixes = d.Affixes, Buffs = d.Buffs, Weapons = weapons ?? d.Weapons, Passives = passives ?? d.Passives, Evolutions = evolutions ?? d.Evolutions, Pickups = d.Pickups,
        DropTables = d.DropTables, Stages = stages ?? d.Stages, Sounds = d.Sounds, Music = d.Music, SoundBindings = d.SoundBindings, HeroClasses = d.HeroClasses,
        Rewards = rewards ?? d.Rewards, ItemBases = d.ItemBases, ItemAffixes = d.ItemAffixes, Merchants = d.Merchants,
    };

    private static (TestWorld T, ProgressionService P) World(GameDefs defs, ulong seed = 1)
    {
        var t = CombatKit.World(defs, seed, b => b.WithPresentation());
        var w = t.World;
        CombatKit.ClearWeapons(w);
        CombatKit.SetWeapon(w, 0, CombatKit.Mm, 2);
        CombatKit.SetWeapon(w, 2, CombatKit.Fb, 1);
        w.Hero.Facing = new Vector2(0f, 1f);
        return (t, (ProgressionService)w.Progression!);
    }

    private static int Levels(World w) =>
        Enumerable.Range(0, WeaponSlots.SlotCount).Sum(i => w.Hero.Weapons[i].Level) + Enumerable.Range(0, PassiveSlots.SlotCount).Sum(i => w.Hero.Passives[i].Level);

    [Fact]
    public void EliteChest_UpgradeMode_ThreeWindows_OwnedUpgradesOnly_EachPlusOne()
    {
        var (t, p) = World(UpgradeDefs());
        var w = t.World;
        CombatKit.Drop(w, TestDefs.EliteChestId, w.Hero.Pos, value: 3);
        t.Step();
        Assert.Equal(0, p.PendingChests);                                               // 예전 상자 대기(무작위)는 없음
        Assert.Equal(3, p.PendingRewards);
        for (var k = 0; k < 3; k++)
        {
            var offer = p.RewardOffer();
            Assert.Equal(OfferSource.Upgrade, offer.Source);
            Assert.Equal("강화", offer.Reward!.Name);
            Assert.NotEmpty(offer.Cards);
            Assert.All(offer.Cards, c => Assert.True(c.Kind is CardKind.WeaponUpgrade or CardKind.PassiveUpgrade));
            var before = Levels(w);
            p.ChooseReward(0);
            Assert.Equal(before + 1, Levels(w));
        }
        Assert.Equal(0, p.PendingRewards);
        Assert.Equal(3, p.WindowsClosed);
    }

    [Fact]
    public void TreasureBook_UpgradeMode_BookStillDrops_WindowInsteadOfRandom_PotionAndGold()
    {
        var defs = UpgradeDefs();
        var (t, p) = World(defs, 4);
        var w = t.World;
        var reward = defs.Rewards.Get(ShopKit.ChestBookId);
        var chest = CombatKit.Drop(w, ShopKit.ChestObjId, w.Hero.Pos, reward: reward);
        t.Step();
        Assert.Equal(RewardPickupStage.Dropped, chest.RewardStage);
        Assert.Equal(-1, chest.RewardChosen);                                           // 올릴 칸을 뽑지 않음(창에서 고름)
        var book = w.Pickups.Items.ToArray().Single(x => !x.Removed && x.Def.Id == ShopKit.BookId);
        var gold = book.Value;
        Assert.InRange(gold, 30, 60);
        var levels = Levels(w);
        t.PlaceHero(book.Pos);
        t.Step();
        Assert.Equal(levels, Levels(w));                                                // 무작위 +1 없음
        Assert.Equal(1, p.PendingRewards);
        Assert.Equal(OfferSource.Upgrade, p.RewardOffer().Source);
        Assert.Equal(gold, w.Hero.Gold);
        Assert.Equal(1, w.Hero.Potions + w.Hero.ManaPotions + w.Hero.RejuvPotions);
        p.ChooseReward(0);
        Assert.Equal(levels + 1, Levels(w));
    }

    [Fact]
    public void Upgrades_NothingToUpgrade_TemperWithoutWindow()
    {
        var (t, p) = World(UpgradeDefs());
        var w = t.World;
        CombatKit.ClearWeapons(w);
        CombatKit.SetWeapon(w, 0, CombatKit.Mm, 8);
        var mods = w.Combat.Mods[(int)StatKey.MaxHp];
        p.QueueUpgrades(2);
        Assert.Equal(0, p.PendingRewards);
        Assert.Equal(mods + 10f, w.Combat.Mods[(int)StatKey.MaxHp]);                    // 단련 ×2
        Assert.True(w.Banner.IsActive(w.Tick));                                          // 창이 없으니 알림(리뷰 L4)
        Assert.Equal($"{ProgressionService.TemperBanner} ×2", w.Banner.Text);
    }

    [Fact]
    public void EliteChest_UpgradeMode_WithEvolution_EvolveOnceThenUpgradeWindows()
    {
        // 리뷰 L1: 진화할 것이 있으면 진화 1회만 예전 상자, 나머지 2번은 강화 창(무작위 +1 이 섞이지 않음)
        var u = UpgradeDefs();
        var mm = u.Weapons.Get(CombatKit.Mm);
        var storm = new WeaponDef { Id = "t_storm", Name = "비전 폭풍", BaseWeapon = DefRef<WeaponDef>.To(mm) };
        var defs = Copy(u, weapons: new DefTable<WeaponDef>([.. u.Weapons.All, storm]),
                        evolutions: new DefTable<EvolutionDef>([new EvolutionDef { Weapon = DefRef<WeaponDef>.To(mm), Passive = DefRef<PassiveDef>.To(u.Passives.Get(CombatKit.Power)), Result = DefRef<WeaponDef>.To(storm) }]));
        var (t, p) = World(defs);
        var w = t.World;
        CombatKit.SetWeapon(w, 0, CombatKit.Mm, 8);
        w.Hero.Passives[0] = new PassiveSlot { Def = defs.Passives.Get(CombatKit.Power), Level = 1 };
        p.QueueChest(3);
        Assert.Equal(1, p.PendingChests);
        Assert.Equal(2, p.PendingRewards);
        var r = p.OpenChest();
        Assert.Equal(ChestItemKind.Evolution, Assert.Single(r.Items).Kind);
        Assert.Equal(OfferSource.Upgrade, p.RewardOffer().Source);
    }

    [Fact]
    public void UpgradeWindow_FewCandidates_RerollBlockedAndNotSpent()
    {
        // 리뷰 L5: 후보가 카드 수(3) 이하면 재추첨해도 같은 카드 — 막고 횟수를 쓰지 않는다
        var (t, p) = World(UpgradeDefs());
        t.World.Combat.RerollsLeft = 3;
        p.QueueUpgrades(1);
        var offer = p.RewardOffer();
        Assert.False(offer.Rerollable);                                                 // 매직 미사일·파이어볼 둘
        var left = t.World.Combat.RerollsLeft;
        p.RerollReward();
        Assert.Equal(left, t.World.Combat.RerollsLeft);
    }

    [Fact]
    public void Upgrades_LaterWindowEmptiedByEarlierPick_BecomesTemper()
    {
        var (t, p) = World(UpgradeDefs());
        var w = t.World;
        CombatKit.ClearWeapons(w);
        CombatKit.SetWeapon(w, 0, CombatKit.Mm, 7);                                     // 한 번 올리면 만렙
        p.QueueUpgrades(2);
        Assert.Equal(2, p.PendingRewards);
        var mods = w.Combat.Mods[(int)StatKey.MaxHp];
        p.ChooseReward(0);
        Assert.Equal(8, w.Hero.Weapons[0].Level);
        Assert.Equal(0, p.PendingRewards);                                              // 둘째 창은 올릴 것이 없어 단련
        Assert.Equal(mods + 5f, w.Combat.Mods[(int)StatKey.MaxHp]);
    }

    [Fact]
    public void NoUpgradeRule_EliteChest_OldChestQueue()
    {
        var (t, p) = World(ShopKit.Defs());
        var w = t.World;
        CombatKit.Drop(w, TestDefs.EliteChestId, w.Hero.Pos, value: 3);
        t.Step();
        Assert.Equal(1, p.PendingChests);
        Assert.Equal(0, p.PendingRewards);
    }

    [Fact]
    public void StartSpell_RealData_ChargedBoltEligible_LaterLightningExcluded()
    {
        var ctx = GameModules.CreateContext();
        var loaded = DataLoader.Load(RealData.Dir, ctx.Parts, ctx.Validators);
        Assert.False(loaded.HasErrors, string.Join("\n", loaded.Errors));
        var t = CombatKit.World(loaded.Defs);
        CombatKit.ClearWeapons(t.World);
        var progression = (ProgressionService)t.World.Progression!;
        var pool = progression.RewardPool(loaded.Defs.Rewards.Get("reward_start_spell"));
        Assert.Contains(pool, c => c.Kind == CardKind.NewWeapon && c.Id == "charged_bolt");
        Assert.DoesNotContain(pool, c => c.Id is "lightning" or "chain_lightning");
    }

    [Fact]
    public void StartSpell_ExcludesCorpseAndCurse()
    {
        var bolt = CombatKit.Extra("t_bolt");
        var corpse = CombatKit.Extra("t_poison_explosion") with { Pattern = "corpse_explosion" };
        var curse = CombatKit.Extra("t_weaken") with { Pattern = "curse" };
        var defs = CombatKit.Defs(extraWeapons: [bolt, corpse, curse]);
        var start = new RewardDef
        {
            Id = "t_start", Name = "시작 마법서", Kind = RewardKind.WeaponCards, Object = defs.Rewards.Get(TestDefs.RewardTomeId).Object,
            Cards = new RewardCardsDef { NewWeapon = 100, ActiveOnly = true },
        };
        for (ulong seed = 1; seed <= 8; seed++)
        {
            var (t, p) = World(defs, seed);
            p.CollectReward(start);
            // 2026-11-29 자동 무기를 없애 키트의 다른 주문(비전 구체 등)도 후보 — 이 시험이 보는 건 저주·시체 주문이 빠짐
            var ids = p.RewardPool(start).Select(c => c.Id).ToList();
            Assert.Contains("t_bolt", ids);
            Assert.DoesNotContain("t_poison_explosion", ids);
            Assert.DoesNotContain("t_weaken", ids);
            Assert.All(p.RewardOffer().Cards, c => Assert.Contains(c.Id, ids));
            Assert.Null(p.PreviewCard(start, new RoomPlan(1, 1, TestDefs.Room(RoomKind.Normal, 60f, 120f, 2), t.World.Defs.Maps.All.First(), "gate_sw", [], [], 1)));
        }
    }

    /// <summary>2026-11-28 시작 마법서 서클 1 만: <c>max_circle</c> 이 방 깊이 상한(1번 방 = 서클 2)보다 작으면 그 값으로 거른다.</summary>
    [Fact]
    public void StartSpell_MaxCircle_CapsBelowRoomCap()
    {
        var c1 = CombatKit.Extra("t_c1") with { Circle = 1 };
        var c2 = CombatKit.Extra("t_c2") with { Circle = 2 };
        var defs = CombatKit.Defs(extraWeapons: [c1, c2]);
        RewardDef Start(int? max) => new()
        {
            Id = "t_start", Name = "시작 마법서", Kind = RewardKind.WeaponCards, Object = defs.Rewards.Get(TestDefs.RewardTomeId).Object,
            Cards = new RewardCardsDef { NewWeapon = 100, ActiveOnly = true, MaxCircle = max },
        };
        var (_, p) = World(defs);
        var all = p.RewardPool(Start(null)).Select(c => c.Id).ToList();
        Assert.Contains("t_c1", all);
        Assert.Contains("t_c2", all);
        var capped = p.RewardPool(Start(1)).Select(c => c.Id).ToList();
        Assert.Contains("t_c1", capped);
        Assert.DoesNotContain("t_c2", capped);
    }

    /// <summary>시작 마법서는 서클 안 공격 주문 모두가 후보(2026-11-29 자동 스킬을 없애 줄 거르기도 없음) — 저주·시체 주문은 뺀다.</summary>
    [Fact]
    public void StartSpell_AllCircleSpells_StillExcludesCurse()
    {
        var c1 = CombatKit.Extra("t_c1") with { Circle = 1 };
        var c1b = CombatKit.Extra("t_c1b") with { Circle = 1 };
        var c2 = CombatKit.Extra("t_c2") with { Circle = 2 };
        var curse = CombatKit.Extra("t_weaken") with { Pattern = "curse", Circle = 1 };
        var defs = CombatKit.Defs(extraWeapons: [c1, c1b, c2, curse]);
        var start = new RewardDef
        {
            Id = "t_start", Name = "시작 마법서", Kind = RewardKind.WeaponCards, Object = defs.Rewards.Get(TestDefs.RewardTomeId).Object,
            Cards = new RewardCardsDef { NewWeapon = 100, ActiveOnly = true, MaxCircle = 1 },
        };
        var (t, p) = World(defs);
        CombatKit.ClearWeapons(t.World);
        var ids = p.RewardPool(start).Select(c => c.Id).ToList();
        Assert.Contains("t_c1", ids);
        Assert.Contains("t_c1b", ids);
        Assert.DoesNotContain("t_c2", ids);                                             // 서클 2
        Assert.DoesNotContain("t_weaken", ids);
        Assert.All(p.RewardPool(start), c => Assert.Equal(CardKind.NewWeapon, c.Kind));
    }

    [Fact]
    public void Passive_OfferFalse_NotANewCandidate_ButOwnedStillUpgrades()
    {
        var c = CombatKit.Defs();
        var passives = c.Passives.All.Select(x => x.Id is CombatKit.Vitality or CombatKit.Power ? x with { Offer = false } : x).ToList();
        var defs = Copy(c, passives: new DefTable<PassiveDef>(passives));
        var tome = new RewardDef
        {
            Id = "t_tome_passive", Name = "마법서", Kind = RewardKind.WeaponCards, Object = defs.Rewards.Get(TestDefs.RewardTomeId).Object,
            Cards = new RewardCardsDef { OwnedPassive = 100, NewPassive = 100 },
        };
        var (t, p) = World(defs);
        p.CollectReward(tome);
        Assert.Equal([CombatKit.Runner], p.RewardOffer().Cards.Select(x => x.Id));      // 새 패시브 = 질주뿐
        p.SkipReward();

        t.World.Hero.Passives[0] = new PassiveSlot { Def = defs.Passives.Get(CombatKit.Vitality), Level = 1 };   // 이미 가진 것(--passives 등)은 강화 후보
        p.CollectReward(tome);
        Assert.Contains(p.RewardOffer().Cards, x => x.Id == CombatKit.Vitality && x.Kind == CardKind.PassiveUpgrade);
    }

    [Fact]
    public void Preview_AlwaysInFirstOffer_NotForcedAfterReroll()
    {
        var defs = CombatKit.Defs(extraWeapons: [CombatKit.Extra("t_x1"), CombatKit.Extra("t_x2"), CombatKit.Extra("t_x3"), CombatKit.Extra("t_x4")]);
        var tome = defs.Rewards.Get(TestDefs.RewardTomeId);
        var next = new RoomPlan(1, 1, TestDefs.Room(RoomKind.Normal, 60f, 120f, 2), defs.Maps.All.First(), "gate_sw", [], [], 1);
        for (ulong seed = 1; seed <= 20; seed++)
        {
            var (t, p) = World(defs, seed);
            var pv = p.PreviewCard(tome, next);
            Assert.NotNull(pv);
            Assert.False(string.IsNullOrEmpty(pv.Value.Tag));
            t.World.Combat.Rewards.Add(new PendingReward(tome, OfferSource.Tome, pv));
            Assert.Contains(p.RewardOffer().Cards, c => c.Id == pv.Value.Id && c.Kind == pv.Value.Kind);
        }
    }

    [Fact]
    public void Preview_CarriedFromRoomToTomePending()
    {
        var defs = CombatKit.Defs(extraWeapons: [CombatKit.Extra("t_x1"), CombatKit.Extra("t_x2")]);
        var tome = defs.Rewards.Get(TestDefs.RewardTomeId);
        var t = CombatKit.RoomWorld(RoomPhase.Reward, defs, reward: tome);
        var w = t.World;
        var p = (ProgressionService)w.Progression!;
        var pv = new CardPreview(CardKind.NewWeapon, "t_x2", "t_x2", null, "비전");
        w.Room!.Preview = pv;
        p.CollectReward(tome);
        Assert.Equal(pv, Assert.Single(w.Combat.Rewards).Preview);
        Assert.Contains(p.RewardOffer().Cards, c => c.Id == "t_x2");
    }

    [Fact]
    public void RoomShards_BasicIncome_OnRoomClear()
    {
        var basic = TestDefs.Basic();
        var st = basic.Stages[0];
        var defs = Copy(basic, stages: new DefTable<StageDef>([st with { Rewards = st.Rewards with { RoomShards = new RoomShardsDef { Base = 2f, PerRoom = 1f } } }]));
        var t = new TestWorldBuilder().WithDefs(defs).WithRoom(RoomPhase.Cleanup, room: TestDefs.Room(RoomKind.Normal, 0f, 60f, 1), next: TestDefs.Room(RoomKind.Normal, 60f, 120f, 2)).Build();
        Assert.Equal(0, t.World.RunStats.Shards);
        t.Step();
        Assert.Equal(RoomPhase.Reward, t.World.Room!.Phase);
        Assert.Equal(2, t.World.RunStats.Shards);                                       // 2 + 1 × 자리 0
    }

    [Fact]
    public void RealData_Stage1Values()
    {
        var rules = RealData.Read("rules/hero.json")["rules"]!;
        var cards = rules["level_up"]!["stat_cards"]!.AsArray();
        Assert.Equal(["stat_dexterity", "stat_mana", "stat_reach", "stat_precision", "stat_vitality"],
                     cards.Select(c => (string)c!["id"]!));                                 // 10 → 8 → 5(2026-12-03 gdd 74.2 — 순수 피해 카드 없음)
        Assert.DoesNotContain(cards, c => c!["stats"]!["damage_pct"] is not null);
        var vit = cards.First(c => (string)c!["id"]! == "stat_vitality")!["stats"]!;
        Assert.Null(vit["regen"]);                                                          // 2026-12-03 체력 자동 회복 뺌
        Assert.Equal(1f, (float)vit["armor"]!, 3);                                          // 강인을 합침
        var mana = cards.First(c => (string)c!["id"]! == "stat_mana")!["stats"]!;
        Assert.Equal(3f, (float)mana["mana_regen"]!, 3);
        Assert.Equal(0.04f, (float)cards.First(c => (string)c!["id"]! == "stat_dexterity")!["stats"]!["move_pct"]!, 3);   // 기민을 합침
        Assert.Equal(0.05f, (float)rules["level_up"]!["per_level"]!["damage_pct"]!, 3);     // 피해는 레벨이 올림
        Assert.Equal(2f, (float)rules["level_up"]!["rare"]!["mul"]!, 3);
        Assert.Equal(0.4f, (float)rules["hero"]!["mana_delay"]!, 3);                         // 사용자 결정 B4
        Assert.Equal(18f, (float)rules["hero"]!["stats"]!["mana_regen"]!, 3);                   // 2026-11-21 조작 정체성 A: 12 → 18(gdd 48.4)

        var rooms = RealData.Read("rules/rooms.json")["rules"]!["rooms"]!;
        Assert.Equal("reward_upgrade", (string)rooms["upgrade_reward"]!);
        Assert.Equal(3, (int)rooms["rewards"]!["shrine_first_room"]!);

        var stage = RealData.Read("stages/stage_cathedral.json")["stages"]![0]!["rewards"]!;
        // 2026-12-04 보상 문 재편(gdd 74.4): 성소 셋 합쳐 9(한 문 단계에 하나), 음산한 → 원소의 성소
        Assert.Equal(3f, (float)stage["weights"]!["shrine_enchanted"]!);
        Assert.Equal(3f, (float)stage["weights"]!["shrine_fascinating"]!);
        Assert.Equal(3f, (float)stage["weights"]!["shrine_elemental"]!);
        Assert.Null(stage["weights"]!["shrine_gloomy"]);
        Assert.Equal([200, 40, 15], stage["clear_shards"]!.AsArray().Select(x => (int)x!));

        var start = RealData.Read("rewards.json")["rewards"]!.AsArray().First(r => (string?)r!["id"] == "reward_start_spell")!;
        Assert.Equal("시작 마법서", (string)start["name"]!);
        Assert.False((bool)start["skip"]!["allowed"]!);   // 2026-11-28 자동 스킬 없이 시작 — 건너뛰면 공격 수단이 없음
    }

    /// <summary>실제 데이터를 로더로(검사기 포함) 읽어 성소 셋·강화 창이 묶이고, 실제 문 뽑기에서 성소가 3번 방으로 가는 문부터만 나온다.</summary>
    [Fact]
    public void RealData_Loads_ShrinesOnDoorsFromRoom3_UpgradeBound()
    {
        var ctx = GameModules.CreateContext();
        var r = DataLoader.Load(RealData.Dir, ctx.Parts, ctx.Validators);
        Assert.False(r.HasErrors, string.Join("\n", r.Errors));
        var defs = r.Defs;
        Assert.Equal("reward_upgrade", defs.Rules.Rooms!.UpgradeReward!.Def.Id);
        Assert.Equal(0f, defs.Rules.Rooms.BossHeal);   // 2026-11-24 "전투가 끝나면 회복 없음"
        var elemental = defs.Rewards.Get("shrine_elemental").Shrine!;   // 2026-12-04 음산한 성소 대체
        Assert.Equal((1, -1), (elemental.ElementWeapons, elemental.OtherWeapons));
        Assert.Equal(-0.10f, defs.Rewards.Get("shrine_fascinating").Shrine!.Stats[StatKey.MaxHpPct], 5);
        Assert.Equal(-1, defs.Rewards.Get("shrine_enchanted").Shrine!.RandomWeapon);
        var act = defs.Stages.Get("stage_cathedral");
        var rules = defs.Rules.Rooms;
        var early = 0;
        var later = 0;
        for (ulong seed = 0; seed < 200; seed++)
        {
            var plan = RunPlanner.PlanAct(act, 1, seed, rules);
            for (var i = 0; i + 1 < plan.Rooms.Count; i++)
            {
                var picks = RewardDraw.Pick(act, plan.Rooms[i], plan.Rooms[i + 1], plan.Rooms[i].ExitGates.Count, new RewardDrawState(1f, 1, [], 0, true, false), rules, _ => true);
                var n = picks.Count(x => x.Kind == RewardKind.Shrine);
                Assert.True(n <= 1, $"씨앗 {seed} 방 {plan.Rooms[i].Number}: 성소 문 {n}");   // 2026-12-04 한 문 단계에 성소 하나
                if (plan.Rooms[i + 1].Number < 3) early += n;
                else later += n;
            }
        }
        Assert.Equal(0, early);
        Assert.True(later > 50, $"성소 문 {later}");
    }

    [Fact]
    public void ClearShardsFor_FirstSecondThenRepeatLast()
    {
        var r = new StageRewardsDef { ClearShards = [200, 40, 15] };
        Assert.Equal([0, 200, 40, 15, 15, 15], new[] { 0, 1, 2, 3, 4, 9 }.Select(r.ClearShardsFor));
        Assert.Equal(0, new StageRewardsDef().ClearShardsFor(1));
    }

    [Fact]
    public void SaveBook_ActClears_CountsAndPersists_V1FileReadsEmpty()
    {
        var defs = TestDefs.Basic();
        var dir = Path.Combine(Path.GetTempPath(), "ddr-s1-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, SaveBook.SaveFileName), """{ "version": 1, "meta_shards": 7 }""");
            var book = SaveBook.Open(dir, defs);
            Assert.False(book.ReadOnly);
            Assert.Equal(0, book.ActClears("act_x"));
            Assert.Equal(new RunEndSaved(0, 0, true), book.RecordRunEnd(3, null));            // 진 판: 파편만
            Assert.Equal(1, book.RecordRunEnd(0, "act_x").ClearNth);                         // 정의에 없는 액트 — 덩이 0, 수는 셈
            Assert.Equal(2, book.RecordRunEnd(0, "act_x").ClearNth);
            var again = SaveBook.Open(dir, defs);
            Assert.Equal(2, again.ActClears("act_x"));
            Assert.Equal(10, again.MetaShards);
            Assert.Equal(SaveData.CurrentVersion, again.Data.Version);
            Assert.Contains("\"act_clears\"", File.ReadAllText(Path.Combine(dir, SaveBook.SaveFileName)));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void SaveBook_RecordRunEnd_ClearBonusFromStage_OneWrite_ReadOnlyReported()
    {
        var basic = TestDefs.Basic();
        var st = basic.Stages[0];
        var defs = Copy(basic, stages: new DefTable<StageDef>([st with { Rewards = st.Rewards with { ClearShards = [200, 40, 15] } }]));
        var dir = Path.Combine(Path.GetTempPath(), "ddr-s1-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var book = SaveBook.Open(dir, defs);
            Assert.Equal(new RunEndSaved(1, 200, true), book.RecordRunEnd(5, st.Id));
            Assert.Equal(new RunEndSaved(2, 40, true), book.RecordRunEnd(0, st.Id));
            Assert.Equal(new RunEndSaved(3, 15, true), book.RecordRunEnd(0, st.Id));
            var again = SaveBook.Open(dir, defs);
            Assert.Equal(260, again.MetaShards);
            Assert.Equal(3, again.ActClears(st.Id));

            File.WriteAllText(Path.Combine(dir, SaveBook.SaveFileName), """{ "version": 99 }""");   // 더 높은 판 = 읽기 전용
            var ro = SaveBook.Open(dir, defs);
            Assert.False(ro.RecordRunEnd(0, st.Id).Saved);
        }
        finally { Directory.Delete(dir, true); }
    }
}
