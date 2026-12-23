using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Heroes;
using DiabloDefenceRemastered.Core.Sim.Progression;
using DiabloDefenceRemastered.Tests.Art;
using DiabloDefenceRemastered.Tests.Combat;

namespace DiabloDefenceRemastered.Tests.Progression;

/// <summary>
/// 보급 상자에 든 것(2026-12-23 사용자 "보상상자도 내용물에 따라 보이면 좋겠는데"): 놓이는 틱에 물약 종류와 금화를 정하고, 상자·쏟아진 것의 그림과 글자가 그대로 보이며,
/// 집으면 그것을 받는다. 실데이터(<c>reward_chest</c> — 물약 1·금화 45~90, 위험 문 두 배).
/// </summary>
public class SupplyChestContentsTests
{
    private const PickupKind Heal = PickupKind.PotionStack, Mana = PickupKind.ManaPotionStack, Rejuv = PickupKind.RejuvPotionStack;

    private static (TestWorld T, Pickup Chest) Place(int heal, int mana, ulong seed = 1, bool risk = false)
    {
        var defs = RealArtDefs.Defs;
        var reward = defs.Rewards.Get("reward_chest");
        var t = risk
            ? new TestWorldBuilder().WithSeed(seed).WithDefs(defs).WithRoom(RoomPhase.Reward, reward: reward, fakeSpawner: false, risk: true).WithModules(CombatKit.Modules()).Build()
            : CombatKit.World(defs, seed);
        var w = t.World;
        (w.Hero.Potions, w.Hero.ManaPotions, w.Hero.RejuvPotions, w.Hero.Gold) = (heal, mana, 0, 0);
        return (t, CombatKit.Drop(w, reward.Object!.Id, w.Hero.Pos + new Vector2(20f, 0f), reward: reward));
    }

    private static Pickup Spilled(World w) => w.Pickups.Items.ToArray().Single(p => !p.Removed && p.Def.Id == "pk_supply");

    [Fact]
    public void DecidedWhenPlaced_SpillsAndGivesExactlyThat()
    {
        var seen = new HashSet<PickupKind>();
        for (ulong seed = 1; seed <= 40; seed++)
        {
            var (t, chest) = Place(1, 0, seed);
            var w = t.World;
            var kind = Assert.Single(chest.Potions!);
            Assert.Contains(kind, new[] { Mana, Rejuv });                                  // 모자란 쪽, 가끔 회복 물약
            seen.Add(kind);
            Assert.InRange(chest.Value, 45, 90);
            var label = kind == Mana ? "마나 물약" : "회복 물약";
            Assert.Equal(("보급 상자", $"{label} · 금화 {chest.Value}"), (RewardOsd.Icons(chest, w)[0].Label, RewardOsd.Icons(chest, w)[0].Detail));

            var rng = w.Rng.Drop.GetState();
            w.Hero.Potions = 0;                                                            // 놓인 뒤 마셔도 담긴 것은 그대로
            t.Step();
            var spilled = Spilled(w);
            Assert.Equal(chest.Potions, spilled.Potions);
            Assert.Equal(chest.Value, spilled.Value);
            Assert.Equal(("", $"{label} · 금화 {chest.Value}"), (RewardOsd.Icons(spilled, w)[0].Label, RewardOsd.Icons(spilled, w)[0].Detail));
            Assert.Empty(RewardOsd.Icons(chest, w));

            t.PlaceHero(spilled.Pos);
            t.Step();
            Assert.DoesNotContain(w.Pickups.Items.ToArray(), p => !p.Removed && p.Def.Id == "pk_supply");
            Assert.Equal((0, kind == Mana ? 1 : 0, kind == Rejuv ? 1 : 0), (w.Hero.Potions, w.Hero.ManaPotions, w.Hero.RejuvPotions));
            Assert.Equal(chest.Value, w.Hero.Gold);
            Assert.Equal(rng, w.Rng.Drop.GetState());                                      // 놓은 뒤에는 다시 뽑지 않는다
        }
        Assert.Equal(2, seen.Count);
    }

    /// <summary>위험 문의 방은 두 배: 물약 두 병과 금화 두 배가 한 상자에 담겨 보인다.</summary>
    [Fact]
    public void RiskRoom_HoldsTwoPotionsAndDoubleGold()
    {
        for (ulong seed = 1; seed <= 10; seed++)
        {
            var (t, chest) = Place(0, 0, seed, risk: true);
            var w = t.World;
            Assert.Equal(2, chest.Potions!.Length);
            Assert.InRange(chest.Value, 90, 180);
            Assert.Equal(0, chest.Value % 2);
            if (!chest.Potions.Contains(Rejuv))
            {
                Assert.Equal([Heal, Mana], chest.Potions);                                 // 한 병을 받은 셈으로 다음 병을 고름
                Assert.Equal($"체력·마나 물약 · 금화 {chest.Value}", RewardOsd.Icons(chest, w)[0].Detail);
            }
            ((ProgressionService)w.Progression!).CollectReward(chest.Reward!, chest);
            Assert.Equal(2, w.Hero.Potions + w.Hero.ManaPotions + w.Hero.RejuvPotions);
            Assert.Equal(chest.Value, w.Hero.Gold);
        }
    }

    [Fact]
    public void FullSlots_StillHoldsPotion_LabelSaysFull_TakesOtherKindIfRoom()
    {
        var full = HeroPotions.Capacity(Place(0, 0).T.World);
        for (ulong seed = 1; seed <= 20; seed++)
        {
            var (_, chest) = Place(full, full, seed);
            if (chest.Potions![0] == Rejuv) continue;
            Assert.Equal(Heal, chest.Potions[0]);
            var (t, same) = Place(full, full, seed);
            var w = t.World;
            Assert.Equal($"체력 물약 가득 참 · 금화 {same.Value}", RewardOsd.Icons(same, w)[0].Detail);
            w.Hero.ManaPotions = 0;                                                        // 마나를 마신 뒤 집으면 빈 쪽으로
            Assert.Equal($"체력 물약 · 금화 {same.Value}", RewardOsd.Icons(same, w)[0].Detail);
            ((ProgressionService)w.Progression!).CollectReward(same.Reward!, same);
            Assert.Equal((full, 1), (w.Hero.Potions, w.Hero.ManaPotions));
            return;
        }
        Assert.Fail("회복 물약만 나왔다");
    }

    /// <summary>담긴 것마다 다른 그림: 금화 양 두 단계와 두 배 상자, 병마다 자리와 종류.</summary>
    [Fact]
    public void Art_FollowsContents()
    {
        var defs = RealArtDefs.Defs;
        var chest = defs.Pickups.Get("obj_chest");
        foreach (var (gold, potions, sprite) in new[] { (45, 1, "loot_chest"), (67, 1, "loot_chest"), (68, 1, "loot_chest_more"), (90, 1, "loot_chest_more"), (90, 2, "loot_chest_two"), (180, 2, "loot_chest_two") })
        {
            Assert.Equal(sprite, PickupArt.Floor(chest, gold, potions: potions)!.Sprite.Id);
            Assert.Equal("loot_chest_empty", PickupArt.Floor(chest, gold, opened: true, potions)!.Sprite.Id);
        }
        var body = chest.Floor!.Sprite.Def;
        var bottle = chest.Bottles!.Sprite.Def;
        SpriteDef[] layers = [bottle, chest.Bottles.Light!.Def, .. chest.Heaps.Select(h => h.Sprite.Def)];
        Assert.All(layers, s =>
            Assert.Equal((body.Frame, body.Origin, body.Frames), (s.Frame, s.Origin, s.Frames)));   // 칸·원점·프레임이 같아야 겹친다
        Assert.Equal("bottle_light", chest.Bottles.Light!.Def.Action);
        var cells = new List<int>();
        foreach (var (gold, count) in new[] { (50, 1), (80, 1), (130, 2) })
            for (var i = 0; i < count; i++)
                cells.AddRange(new[] { Heal, Mana, Rejuv }.Select(k => PickupArt.BottleCell(PickupArt.Heap(chest, gold, count), i, k)));
        Assert.Equal(Enumerable.Range(0, bottle.Directions), cells);
        Assert.Equal(bottle.Directions, chest.Bottles.Light.Def.Directions);

        var supply = defs.Pickups.Get("pk_supply");                                        // 쏟아진 것: 금화 더미 + 물약마다 제 그림
        Assert.Null(supply.Bottles);
        Assert.Equal("loot_gold_pile", PickupArt.Floor(supply, 50, potions: 1)!.Sprite.Id);
        Assert.Equal("loot_gold_hoard", PickupArt.Floor(supply, 130, potions: 2)!.Sprite.Id);
        Assert.All(new[] { Heal, Mana, Rejuv }, k => Assert.NotNull(defs.Pickups.All.First(p => p.Kind == k).Floor));
    }
}
