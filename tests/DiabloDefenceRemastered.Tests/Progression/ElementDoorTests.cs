using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Data.Loading;
using DiabloDefenceRemastered.Core.Modules;
using DiabloDefenceRemastered.Core.Sim.Heroes;
using DiabloDefenceRemastered.Core.Sim.Progression;
using DiabloDefenceRemastered.Core.Sim.Weapons;
using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Progression;

/// <summary>
/// 보상 문 재편(2026-12-04 — gdd 74.4, 사용자 "보상도 재설계"·74.9 3단계): 원소 표시 마법서·엘릭서(<c>cards.element_tag</c>), 원소의 성소(음산한 성소 대체),
/// 보급 상자(강화 없음). 실데이터.
/// </summary>
public class ElementDoorTests
{
    private static readonly Lazy<GameDefs> Defs = new(() =>
    {
        var ctx = GameModules.CreateContext();
        var r = DataLoader.Load(RealData.Dir, ctx.Parts, ctx.Validators);
        Assert.False(r.HasErrors, string.Join("\n", r.Errors));
        return r.Defs;
    });

    private static (World W, ProgressionService P) NewWorld(params (string Id, int Level)[] spells)
    {
        var w = new World(Defs.Value, 1);
        HeroSetup.Create(w);
        var p = new ProgressionService(w);
        w.Progression = p;
        for (var i = 0; i < WeaponSlots.SlotCount; i++) w.Hero.Weapons[i] = default;
        for (var i = 0; i < spells.Length; i++) w.Hero.Weapons[i] = new WeaponSlot { Def = w.Defs.Weapons.Get(spells[i].Id), Level = spells[i].Level };
        HeroStats.Recompute(w);
        return (w, p);
    }

    /// <summary>액트 1 의 7번 방 계획(서클 상한 5 — 문 위 원소·미리 보기의 다음 방).</summary>
    private static RoomPlan Room7() =>
        RunPlanner.PlanAct(Defs.Value.Stages.Get("stage_cathedral"), 1, 3, Defs.Value.Rules.Rooms!).Rooms.First(r => r.Number == 7);

    private static Element? CardElement(GameDefs d, LevelUpCard c) => c.Kind switch
    {
        CardKind.NewWeapon or CardKind.WeaponUpgrade => d.Weapons.Get(c.Id).Element,
        _ => d.Passives.Get(c.Id).Element,
    };

    [Fact]
    public void RealData_TomeElixirTagged_ElementPassives_Weights_Supply()
    {
        var d = Defs.Value;
        Assert.True(d.Rewards.Get("reward_tome").Cards!.ElementTag);
        Assert.True(d.Rewards.Get("reward_elixir").Cards!.ElementTag);
        Assert.False(d.Rewards.Get("reward_start_spell").Cards!.ElementTag);
        Assert.False(d.Rewards.Get("reward_upgrade").Cards!.ElementTag);
        Assert.Equal(0.7f, d.Rules.Rooms!.Rewards.ElementOwnedChance, 3);
        // 원소마다 숙련 하나
        foreach (var el in new[] { Element.Fire, Element.Cold, Element.Lightning })
            Assert.Equal(1, d.Passives.All.Count(p => p.Element == el));
        Assert.Null(d.Passives.Get("element_cross").Element);
        Assert.Null(d.Passives.Get("blink_mastery").Element);

        // 가중표: 빌드 문(마법서·엘릭서·성소) 약 55%
        var weights = d.Stages.Get("stage_cathedral").Rewards.Weights;
        var total = weights.Sum(x => x.Weight);
        var build = weights.Where(x => x.Ref.Def.Kind == RewardKind.Shrine || x.Ref.Def.Cards is { ElementTag: true }).Sum(x => x.Weight);
        Assert.InRange(build / total, 0.5f, 0.6f);
        Assert.DoesNotContain(weights, x => x.Ref.Id == "shrine_gloomy");
    }

    [Fact]
    public void TaggedTome_CardsOfThatElementFirst_TitleAndPreview()
    {
        var (w, p) = NewWorld(("firebolt", 2), ("ice_bolt", 2));
        var tome = w.Defs.Rewards.Get("reward_tome");
        w.Combat.Rewards.Add(new PendingReward(tome, OfferSource.Tome, null, Element.Fire));
        var offer = p.RewardOffer();
        Assert.Equal(3, offer.Cards.Count);
        Assert.All(offer.Cards, c => Assert.Equal(Element.Fire, CardElement(w.Defs, c)));   // 불 카드가 셋 이상이라 모두 불
        Assert.Equal(Element.Fire, offer.Tag);
        Assert.Equal("화염 마법서", GateSeals.TaggedName(tome, offer.Tag));

        var preview = p.PreviewCard(tome, Room7(), Element.Cold)!.Value;
        Assert.Equal(Element.Cold, w.Defs.Weapons.Get(preview.Id).Element);
    }

    [Fact]
    public void TaggedElixir_ElementPassivesThenNeutral()
    {
        var (w, p) = NewWorld(("firebolt", 2));
        var elixir = w.Defs.Rewards.Get("reward_elixir");
        // 이정표 전후 모두 냉기 패시브는 냉기 숙련 하나, 나머지 둘은 원소 없는 것
        w.Combat.Rewards.Add(new PendingReward(elixir, OfferSource.Tome, null, Element.Cold));
        var early = p.RewardOffer();
        Assert.Equal("cold_mastery", early.Cards[0].Id);
        Assert.All(early.Cards.Skip(1), c => Assert.Null(CardElement(w.Defs, c)));
        p.SkipReward();

        w.Options = w.Options with { Milestones = ["ms_blackash"] };
        for (var k = 0; k < 20; k++)
        {
            w.Combat.Rewards.Add(new PendingReward(elixir, OfferSource.Tome, null, Element.Cold));
            var offer = p.RewardOffer();
            Assert.Equal(3, offer.Cards.Count);
            Assert.Equal("cold_mastery", offer.Cards[0].Id);
            Assert.All(offer.Cards.Skip(1), c => Assert.Null(CardElement(w.Defs, c)));
            p.SkipReward();
        }
    }

    [Fact]
    public void DoorTag_OwnedRoll_OwnedElement_ElseUniformAmongCandidates()
    {
        var (_, p) = NewWorld(("firebolt", 2), ("fire_wall", 1));
        var d = Defs.Value;
        var next = Room7();
        var elixir = d.Rewards.Get("reward_elixir");
        var tome = d.Rewards.Get("reward_tome");
        Assert.Equal(Element.Fire, p.DoorTag(elixir, next, 0f, 0.99f));     // 0.7 아래 → 가진 주문의 원소
        Assert.Equal(Element.Fire, p.DoorTag(tome, next, 0.69f, 0.5f));
        // 0.7 이상 → 후보가 있는 원소 중 균등(화염·번개·냉기, 열거 순)
        Assert.Equal(Element.Fire, p.DoorTag(elixir, next, 0.9f, 0f));
        Assert.Equal(Element.Cold, p.DoorTag(elixir, next, 0.9f, 0.99f));
        var seen = new HashSet<Element>();
        for (var k = 0; k < 20; k++) seen.Add(p.DoorTag(tome, next, 0.9f, k / 20f)!.Value);
        Assert.Equal([Element.Fire, Element.Lightning, Element.Cold], seen.Order());
        Assert.Null(p.DoorTag(d.Rewards.Get("reward_chest"), next, 0f, 0f));
        Assert.Null(p.DoorTag(d.Rewards.Get("shrine_enchanted"), next, 0f, 0f));
    }

    [Fact]
    public void WindExcludedFromProgressionEvenAfterUnlocks_ExistingSkillsRemain()
    {
        var (w, p) = NewWorld(("twister", 2), ("firebolt", 2));
        w.Options = w.Options with { Milestones = ["ms_rotfeast", "ms_blackash", "ms_skeleton_king"] };
        w.Hero.Passives[0] = new PassiveSlot { Def = w.Defs.Passives.Get("wind_mastery"), Level = 2 };
        var blackash = w.Defs.Rules.Meta!.Milestones.Single(m => m.Id == "ms_blackash");
        Assert.DoesNotContain("돌개바람", MetaProgress.Opens(w.Defs, blackash));
        Assert.Single(SpellTree.Read(w), n => n.Spell.Element == Element.Wind && n.Learned);
        Assert.DoesNotContain(SpellTree.Read(w), n => n.Spell.Element == Element.Wind && !n.Learned);
        foreach (var id in new[] { "reward_tome", "reward_elixir", "reward_upgrade", "shrine_fascinating" })
        {
            var pool = p.RewardPool(w.Defs.Rewards.Get(id), 5);
            Assert.NotEmpty(pool);
            Assert.DoesNotContain(pool, c => (w.Defs.Weapons.TryGet(c.Id, out var spell)
                ? spell.Element : w.Defs.Passives.Get(c.Id).Element) == Element.Wind);
        }
        var shrine = w.Defs.Rewards.Get("shrine_elemental");
        Assert.False(p.RewardAvailable(shrine));
        w.Hero.Weapons[2] = new WeaponSlot { Def = w.Defs.Weapons.Get("ice_bolt"), Level = 2 };
        Assert.True(p.RewardAvailable(shrine));
        Assert.Equal(Element.Fire, p.DoorTag(shrine, Room7(), 0f, 0f));
        p.CollectReward(shrine);
        Assert.Equal((2, 3, 1), (w.Hero.Weapons[0].Level, w.Hero.Weapons[1].Level, w.Hero.Weapons[2].Level));
    }

    [Fact]
    public void BloodOath_PreviewShowsCost_CardsRespectCap_SkippingKeepsCost()
    {
        var (w, p) = NewWorld(("firebolt", 7), ("ice_bolt", 5));
        var oath = w.Defs.Rewards.Get("shrine_fascinating");
        var exit = new RoomExit("gate_ne", oath, RoomKind.Normal, null, false, null);
        Assert.Equal("피의 서약", GateSeals.Label(exit));
        Assert.Equal("획득 시 최대 체력 -10% · 주문 하나 최대 +2레벨", GateSeals.Desc(exit));
        var icon = Assert.Single(RewardOsd.Icons(oath, w, false, -1, 0));
        Assert.Equal(OsdIconKind.Oath, icon.Kind);
        Assert.Equal(oath.Name, icon.Label);
        Assert.Equal(GateSeals.Desc(exit), icon.Detail);
        Assert.Equal($"{oath.Name} · {icon.Detail}", GateSeals.Desc(exit with { NextKind = RoomKind.Boss }));
        Assert.Empty(RewardOsd.Icons(w.Defs.Rewards.Get("shrine_enchanted"), w, false, -1, 0));

        var reducedHp = MathF.Round(w.Hero.MaxHp * 0.9f, MidpointRounding.AwayFromZero);
        p.CollectReward(oath);
        var offer = p.RewardOffer();
        Assert.Same(oath, offer.Reward);
        Assert.Equal(reducedHp, w.Hero.MaxHp);
        Assert.Contains(offer.Cards, c => c.Id == "firebolt" && c.FromLevel == 7 && c.ToLevel == 8);
        Assert.Contains(offer.Cards, c => c.Id == "ice_bolt" && c.FromLevel == 5 && c.ToLevel == 7);
        p.SkipReward();
        Assert.Equal(reducedHp, w.Hero.MaxHp);
        Assert.Equal((7, 5), (w.Hero.Weapons[0].Level, w.Hero.Weapons[1].Level));
        Assert.False(p.RewardAvailable(oath));
    }

    [Fact]
    public void ElementShrine_NeedsTwoElements_RaisesTagElement_LowersOthers()
    {
        var shrine = Defs.Value.Rewards.Get("shrine_elemental");
        var (_, one) = NewWorld(("firebolt", 3), ("fire_wall", 2));
        Assert.False(one.RewardAvailable(shrine));                          // 원소가 하나뿐이면 대가 없는 +1 이라 안 나옴

        var (w, p) = NewWorld(("ice_bolt", 3), ("firebolt", 3), ("fire_wall", 1), ("charged_bolt", 1));
        Assert.True(p.RewardAvailable(shrine));
        Assert.Equal(Element.Fire, p.DoorTag(shrine, Room7(), 0f, 0.4f));   // 가진 주문 칸 중 하나(넷 중 둘째)
        p.CollectReward(shrine);                                            // 방 보상이 아니면 첫 칸의 원소(냉기)
        Assert.Equal((4, 2, 1, 1), (w.Hero.Weapons[0].Level, w.Hero.Weapons[1].Level, w.Hero.Weapons[2].Level, w.Hero.Weapons[3].Level));   // 냉기 +1, 다른 원소 −1(Lv1 은 그대로)
        Assert.Equal("화염 주문 레벨 +1 · 다른 원소 주문 레벨 -1", GateSeals.ElementShrineLine(shrine.Shrine!, Element.Fire));
        Assert.Equal("원소의 성소(화염)", GateSeals.TaggedName(shrine, Element.Fire));
    }

    [Fact]
    public void SupplyChest_PotionAndGold_NoUpgradeWindow()
    {
        var (w, p) = NewWorld(("firebolt", 2));
        var chest = w.Defs.Rewards.Get("reward_chest");
        var h = w.Hero;
        h.Potions = h.ManaPotions = h.RejuvPotions = 0;
        var gold = h.Gold;
        p.CollectReward(chest);
        Assert.Equal(0, p.PendingRewards);                                  // 강화 창 없음
        Assert.Equal(2, h.Weapons[0].Level);
        Assert.Equal(1, h.Potions + h.ManaPotions + h.RejuvPotions);
        Assert.InRange(h.Gold - gold, 45, 90);
    }
}
