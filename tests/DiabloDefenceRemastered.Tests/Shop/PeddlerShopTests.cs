using DiabloDefenceRemastered.Core.Sim.Heroes;
using DiabloDefenceRemastered.Core.Sim.Progression;
using DiabloDefenceRemastered.Core.Sim.Shops;
using DiabloDefenceRemastered.Tests.Combat;

namespace DiabloDefenceRemastered.Tests.Shops;

/// <summary>
/// 2026-11-28 사용자 "그리스월드·아드리아·페핀은 마을에서, 던전 상인은 따로 — 셋을 합친 한 상인(구울 넝마주이)":
/// 섞은 상인(<see cref="MerchantStock.Mixed"/>) 카드 = 장비(<c>pools</c> 에서 칸 종류) + 물약 채우기, 넷째 카드(<c>Choice4</c>), 다시 굴리기는 장비만.
/// 물약 주머니·빠른 물약은 마을 해금(<see cref="MetaUpgradeDef.PotionSlots"/>·<see cref="MetaUpgradeDef.PotionSpeed"/>).
/// </summary>
public class PeddlerShopTests
{
    private const string PeddlerId = "t_peddler";

    private static readonly MerchantDef Peddler = new()
    {
        Id = PeddlerId, Name = "무덤뒤짐이 모르그", Stock = MerchantStock.Mixed,
        Pools = [[EquipKind.Head, EquipKind.Body, EquipKind.Shield], [EquipKind.Staff, EquipKind.Ring], [EquipKind.Ring]],
        Upgrades = [new PotionUpgradeDef { Kind = PotionUpgrade.Refill, PerSlot = 25 }],
    };

    private static GameDefs Defs()
    {
        var d = ShopKit.Defs();
        var reward = new RewardDef { Id = "t_reward_peddler", Name = "무덤뒤짐이 모르그", Kind = RewardKind.Merchant, Merchant = DefRef<MerchantDef>.To(Peddler) };
        return new GameDefs
        {
            Rules = d.Rules, Sprites = d.Sprites, SpriteSets = d.SpriteSets, Projectiles = d.Projectiles, Weapons = d.Weapons, Passives = d.Passives,
            HeroClasses = d.HeroClasses, Tilesets = d.Tilesets, Maps = d.Maps, Stages = d.Stages, Enemies = d.Enemies,
            Rewards = new DefTable<RewardDef>([.. d.Rewards.All, reward]), Pickups = d.Pickups,
            ItemBases = d.ItemBases, ItemAffixes = d.ItemAffixes,
            Merchants = new DefTable<MerchantDef>([.. d.Merchants.All, Peddler]),
        };
    }

    [Fact]
    public void Create_EquipFromPools_ThenRefill_Deterministic()
    {
        var defs = Defs();
        var shop = ShopStock.Create(Peddler, 1, 4, 77, defs, new ShopPotions(0, 0, 0, 0));
        Assert.Equal([ShopCardKind.Equip, ShopCardKind.Equip, ShopCardKind.Equip, ShopCardKind.Potion], shop.Cards.Select(c => c.Kind));
        for (var i = 0; i < 3; i++)
        {
            var item = Assert.IsType<EquipItem>(shop.Cards[i].Item);
            Assert.Contains(defs.ItemBases.Get(item.BaseId).Kind, Peddler.Pools[i]);
        }
        Assert.Equal((PotionUpgrade.Refill, 4 * 25, false), (shop.Cards[3].Upgrade, shop.Cards[3].Price, shop.Cards[3].Bought));   // 체력 2 + 마나 2 빈 칸

        var again = ShopStock.Create(Peddler, 1, 4, 77, defs, new ShopPotions(0, 0, 0, 0));
        Assert.Equal(shop.Cards.Select(c => c.Item?.BaseId), again.Cards.Select(c => c.Item?.BaseId));
    }

    /// <summary>반지 묶음 카드끼리는 접사가 겹치지 않는다(아드리아의 반지 둘 규칙을 칸 종류 대신 굴린 장비로 본다).</summary>
    [Fact]
    public void TwoRingCards_DifferentAffixes()
    {
        var defs = Defs();
        var ringy = Peddler with { Pools = [[EquipKind.Ring], [EquipKind.Ring]] };
        for (var seed = 1ul; seed <= 20; seed++)
        {
            var shop = ShopStock.Create(ringy, 1, 4, seed, defs, default);
            var a = shop.Cards[0].Item!;
            var b = shop.Cards[1].Item!;
            var ids = new[] { a.Prefix?.Id, a.Suffix?.Id }.Where(x => x is not null).ToHashSet();
            Assert.DoesNotContain(b.Prefix?.Id ?? "-", ids);
            Assert.DoesNotContain(b.Suffix?.Id ?? "-", ids);
        }
    }

    [Fact]
    public void Choice4_BuysRefill_RefreshesFourthCard_RerollKeepsPotionCard()
    {
        var t = ShopKit.Room(merchantId: PeddlerId, defs: Defs());
        var w = t.World;
        w.Hero.Gold = 1000;
        w.Hero.Potions = 0;
        w.Hero.ManaPotions = 0;
        var shop = ShopKit.OpenReady(t);
        Assert.Equal(4, shop.Cards.Count);
        var price = shop.Cards[3].Price;
        Assert.True(price > 0);

        t.AppTick(ShopKit.Press(CommandButtons.Choice4));
        Assert.Equal(HeroPotions.Capacity(w), w.Hero.Potions);
        Assert.Equal(HeroPotions.Capacity(w), w.Hero.ManaPotions);
        Assert.True(shop.Cards[3].Bought);                                   // 가득 — 살 수 없음(넷째 자리를 다시 셈)
        Assert.Equal(1000 - price, w.Hero.Gold);

        var equip = shop.Cards.Take(3).Select(c => c.Item).ToArray();
        t.AppTick(ShopKit.Press(CommandButtons.Reroll));
        Assert.Equal(1, shop.Rerolls);
        Assert.NotEqual(equip, shop.Cards.Take(3).Select(c => c.Item).ToArray());
        Assert.Equal(ShopCardKind.Potion, shop.Cards[3].Kind);               // 물약 카드는 자리를 지킴
    }

    [Fact]
    public void MetaPotionSlotsSpeed_ApplyAtStart_ClampToRules()
    {
        var slots = new MetaUpgradeDef { Id = "m_slots", Costs = [1, 1, 1, 1, 1], PotionSlots = 1 };
        var speed = new MetaUpgradeDef { Id = "m_speed", Costs = [1, 1, 1, 1], PotionSpeed = 1 };
        var pot = new MetaUpgradeDef { Id = "m_pot", Costs = [1], Potions = 1 };
        var d = CombatKit.Defs();
        var defs = new GameDefs
        {
            Rules = d.Rules with { Meta = new MetaRulesDef { Upgrades = [pot, slots, speed] } },   // 시작 물약이 앞에 있어도 칸이 먼저 늘어남
            Sprites = d.Sprites, SpriteSets = d.SpriteSets, Effects = d.Effects, Projectiles = d.Projectiles, Weapons = d.Weapons, Passives = d.Passives,
            HeroClasses = d.HeroClasses, Tilesets = d.Tilesets, Maps = d.Maps, Stages = d.Stages, Enemies = d.Enemies, Rewards = d.Rewards, Pickups = d.Pickups,
        };
        var rules = defs.Rules.Hero!.Potions!;
        var t = CombatKit.World(defs);
        var w = t.World;
        w.Options = w.Options with { MetaRanks = new Dictionary<string, int>(StringComparer.Ordinal) { ["m_slots"] = 5, ["m_speed"] = 4, ["m_pot"] = 1 } };
        MetaProgress.ApplyStart(w);
        Assert.Equal(rules.SlotsMax, HeroPotions.Capacity(w));                        // 상한에서 멈춤
        Assert.Equal(rules.Durations.Count - 1, w.Hero.PotionSpeedLevel);
        Assert.True(w.Hero.Potions >= 1);
    }
}
