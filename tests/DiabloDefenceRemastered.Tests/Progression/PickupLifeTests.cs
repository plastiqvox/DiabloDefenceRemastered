using DiabloDefenceRemastered.Core.Sim.Pickups;
using DiabloDefenceRemastered.Tests.Art;
using DiabloDefenceRemastered.Tests.Combat;
using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Progression;

/// <summary>
/// 획득물 수명과 염력 해금(2026-11-24 사용자 "염력 — 근처만 가도 루팅되게 하는 것 정도"):
/// <c>life</c> 가 있으면 그 초 뒤 사라지고, 해금 <c>pickup_life</c> 가 늘리고, 수명 없는 것·문 보상 물체는 남는다.
/// 실제 데이터에는 수명이 있는 획득물이 없다(2026-12-25 사용자 "아이템들 일단 안 사라지게").
/// </summary>
public class PickupLifeTests
{
    private static World LifeWorld(float life)
    {
        var d = CombatKit.Defs();
        var pickups = d.Pickups.All.Select(p => p.Id == "t_potion" ? p with { Life = life } : p).ToList();
        var meta = new MetaRulesDef { Upgrades = [new MetaUpgradeDef { Id = "hold", Costs = [1, 1], PickupLife = 1f }] };
        var defs = new GameDefs
        {
            Rules = d.Rules with { Meta = meta },
            Sprites = d.Sprites, SpriteSets = d.SpriteSets, Effects = d.Effects, Projectiles = d.Projectiles,
            Weapons = d.Weapons, Passives = d.Passives, HeroClasses = d.HeroClasses,
            Tilesets = d.Tilesets, Maps = d.Maps, Stages = d.Stages, Enemies = d.Enemies, Rewards = d.Rewards, Pickups = new DefTable<PickupDef>(pickups),
        };
        return CombatKit.World(defs).World;
    }

    private static void Run(World w, float seconds)
    {
        var sys = new PickupsSystem();
        for (var i = 0; i < (int)(seconds * World.TicksPerSecond); i++) sys.Tick(w);
    }

    [Theory]
    [InlineData("healing_potion")]
    [InlineData("mana_potion")]
    [InlineData("rejuv_potion")]
    [InlineData("obj_elixir", "reward_elixir")]
    [InlineData("obj_tome", "reward_tome")]
    [InlineData("obj_shrine_fascinating", "shrine_fascinating")]
    public void Loot_PlaysEachDropStageOnceOnTheAnimationFrames(string id, string? rewardId = null)
    {
        var w = CombatKit.World(RealArtDefs.Defs, configure: b => b.WithPresentation()).World;
        var pos = w.Hero.Pos + new Vector2(200f, 0f);
        var item = w.Defs.Pickups.Get(id);
        var reward = rewardId is null ? null : w.Defs.Rewards.Get(rewardId);
        w.Spawner.SpawnPickup(new PickupSpawn(item, pos, Reward: reward));
        var sys = new PickupsSystem();
        var stages = new List<(int, CueKind)>();
        for (var frame = 0; frame <= 60; frame++)
        {
            if (frame > 0) sys.Tick(w);
            foreach (var cue in w.Presentation.Cues.AsSpan())
                if (ReferenceEquals(cue.Subject, item)) stages.Add((frame, cue.Kind));
            w.Presentation.Clear();
        }
        if (id is "obj_tome" or "obj_shrine_fascinating")
            Assert.Equal([(0, CueKind.PickupDropped), (36, CueKind.PickupLanded)], stages);
        else
            Assert.Equal([(0, CueKind.PickupDropped), (16, CueKind.PotionFalling), (36, CueKind.PickupLanded)], stages);
    }

    [Theory]
    [InlineData("shrine_enchanted")]
    [InlineData("shrine_elemental")]
    public void StationaryShrines_DoNotEmitBookLanding(string rewardId)
    {
        var w = CombatKit.World(RealArtDefs.Defs, configure: b => b.WithPresentation()).World;
        var reward = w.Defs.Rewards.Get(rewardId);
        CombatKit.Drop(w, reward.Object!.Id, w.Hero.Pos + new Vector2(200f, 0f), reward: reward);
        Run(w, 1f);
        Assert.Equal([CueKind.PickupDropped], w.Presentation.Cues.AsSpan().ToArray().Select(c => c.Kind));
    }

    [Fact]
    public void Potion_CollectedInFlightDoesNotClinkOnTheGround()
    {
        var w = CombatKit.World(configure: b => b.WithPresentation()).World;
        w.Hero.Potions = 0;
        var p = CombatKit.Drop(w, "t_potion", w.Hero.Pos + new Vector2(200f, 0f));
        Run(w, 0.4f);
        p.Pos = w.Hero.Pos;
        Run(w, 0.5f);
        Assert.Equal(1, w.Hero.Potions);
        Assert.Equal([CueKind.PickupDropped, CueKind.PotionFalling, CueKind.PickupCollected],
            w.Presentation.Cues.AsSpan().ToArray().Select(c => c.Kind));
    }

    [Theory]
    [InlineData("reward_elixir", CueKind.PickupDropped, CueKind.PotionFalling, CueKind.RewardCollected)]
    [InlineData("reward_tome", CueKind.PickupDropped, CueKind.RewardCollected)]
    [InlineData("shrine_fascinating", CueKind.PickupDropped, CueKind.RewardCollected)]
    public void CardReward_CollectedInFlightGivesRewardWithoutLandingSound(string rewardId, params CueKind[] expected)
    {
        var w = CombatKit.World(RealArtDefs.Defs, configure: b => b.WithPresentation()).World;
        CombatKit.SetWeapon(w, 0, "firebolt", 1);   // 피의 서약은 강화할 주문을 가지고 있어야 선택 창을 연다.
        var reward = w.Defs.Rewards.Get(rewardId);
        var p = CombatKit.Drop(w, reward.Object!.Id, w.Hero.Pos + new Vector2(200f, 0f), reward: reward);
        Run(w, 0.4f);
        p.Pos = w.Hero.Pos;
        Run(w, 0.5f);
        Assert.Same(reward, Assert.Single(w.Combat.Rewards).Reward);
        Assert.Equal(expected, w.Presentation.Cues.AsSpan().ToArray().Select(c => c.Kind));
    }

    [Fact]
    public void Potion_VanishesAfterLife_SurgeWithoutLifeStays()
    {
        var w = LifeWorld(2f);
        var far = w.Hero.Pos + new Vector2(600f, 0f);
        var potion = CombatKit.Drop(w, "t_potion", far);
        var surge = CombatKit.Drop(w, "t_surge", far + new Vector2(0f, 40f));
        Run(w, 1.5f);
        Assert.False(potion.Removed);
        Assert.InRange(PickupsSystem.LifeLeft(w, potion), 0.3f, 0.7f);
        Run(w, 1f);
        Assert.True(potion.Removed);
        Assert.False(surge.Removed);
        Assert.True(float.IsPositiveInfinity(PickupsSystem.LifeLeft(w, surge)));
    }

    [Fact]
    public void MetaPickupLife_AddsSecondsPerRank()
    {
        var w = LifeWorld(2f);
        w.Options = w.Options with { MetaRanks = new Dictionary<string, int> { ["hold"] = 2 } };
        var potion = CombatKit.Drop(w, "t_potion", w.Hero.Pos + new Vector2(600f, 0f));
        Run(w, 3.5f);
        Assert.False(potion.Removed);                                                     // 2 + 1 × 2 = 4초
        Run(w, 1f);
        Assert.True(potion.Removed);
    }

    /// <summary>실제 데이터: 떨어진 물약·룬은 오래 두어도 남아 있고 깜빡이지 않는다.</summary>
    [Theory]
    [InlineData("healing_potion")]
    [InlineData("mana_potion")]
    [InlineData("rejuv_potion")]
    [InlineData("magnet_rune")]
    public void RealData_DroppedItemStays(string id)
    {
        var w = CombatKit.World(RealArtDefs.Defs).World;
        var item = CombatKit.Drop(w, id, w.Hero.Pos + new Vector2(600f, 0f));
        Run(w, 120f);
        Assert.False(item.Removed);
        Assert.True(float.IsPositiveInfinity(PickupsSystem.LifeLeft(w, item)));
    }

    /// <summary>실제 데이터: 수명이 있는 획득물이 없다. 아드리아 염력(획득 반경)·보존의 주문(수명) 해금은 그대로 있다.</summary>
    [Fact]
    public void RealData_NoItemLives_AndAdriaUpgrades()
    {
        var pickups = RealData.Read("pickups.json")["pickups"]!.AsArray();
        Assert.All(pickups, p => Assert.Null(p!["life"]));
        var ups = RealData.Read("rules/meta.json")["rules"]!["meta"]!["upgrades"]!.AsArray();
        var reach = ups.Single(u => (string?)u!["id"] == "growth_tk_reach")!;
        Assert.Equal("adria", (string?)reach["npc"]);
        Assert.True((float)reach["stats"]!["pickup_pct"]! > 0f);
        var hold = ups.Single(u => (string?)u!["id"] == "growth_tk_hold")!;
        Assert.True((float)hold["pickup_life"]! > 0f);
    }
}
