using DiabloDefenceRemastered.Core.Sim.Heroes;
using DiabloDefenceRemastered.Core.Sim.Progression;
using DiabloDefenceRemastered.Tests.Art;

namespace DiabloDefenceRemastered.Tests.Progression;

public class SpellTreeTests
{
    [Fact]
    public void PassiveListMatchesRewardsAndShowsBlackashLocks()
    {
        var world = new World(RealArtDefs.Defs, 1);
        world.Hero.PassiveSlotsOpen = 3;
        var nodes = SpellTree.ReadPassives(world);
        Assert.Equal(13, nodes.Count);
        Assert.DoesNotContain(nodes, n => n.Skill.Trait || n.Skill.Blessing || n.Skill.Element == Element.Wind);
        Assert.Equal(["element_cross", "guard", "mana_siphon"],
            nodes.Where(n => !n.Available).Select(n => n.Skill.Id).Order(StringComparer.Ordinal));
        Assert.All(nodes.Where(n => !n.Available), n => Assert.Equal("블랙애시 첫 처치", n.Requirement));
        world.Options = world.Options with { Milestones = ["ms_blackash"] };
        Assert.All(SpellTree.ReadPassives(world), n => Assert.True(n.Available));
    }

    [Fact]
    public void PassivePreviewShowsTotalsWithoutChangingEquippedLevel()
    {
        var world = new World(RealArtDefs.Defs, 1);
        world.Hero.PassiveSlotsOpen = 1;
        var skill = world.Defs.Passives.Get("cold_mastery");
        world.Hero.Passives[0] = new PassiveSlot { Def = skill, Level = 2 };
        var nodes = SpellTree.ReadPassives(world);
        Assert.Equal(2, Assert.Single(nodes, n => n.Learned).Level);
        Assert.True(nodes.Single(n => n.Skill.Id == "vitality").Available);
        foreach (var node in nodes)
            for (var level = 1; level <= node.Skill.MaxLevel; level++)
                Assert.True(SkillInfo.PassiveAtLevel(world, node.Skill, level).Lines.Count > 1);
        var max = SkillInfo.PassiveAtLevel(world, skill, 3);
        Assert.Contains("냉기 피해 +5%", max.Lines);
        Assert.Contains("빙결 지속시간 +12%", max.Lines);
        Assert.Empty(max.Next);
        Assert.Equal(2, world.Hero.Passives[0].Level);
        Assert.Equal(SkillInfo.Passive(world, 0)!.Lines, SkillInfo.PassiveAtLevel(world, skill, 2).Lines);
    }

    [Fact]
    public void FirstRoomShowsBothRoomAndMilestoneLocks()
    {
        var defs = RealArtDefs.Defs;
        var act = defs.Stages.Get("stage_cathedral");
        var plan = new RoomPlan(1, 0, act.Rooms[0], defs.Maps.Get("cathedral_arena"), "gate_sw", [], [], 1);
        var run = new RunState(1, act, null, new ActPlan(act, 1, [plan]));
        var world = new World(defs, new RoomStart(run, plan, null, 1f, false));
        HeroSetup.Create(world);
        var nodes = SpellTree.Read(world);
        Assert.DoesNotContain(nodes, n => n.Spell.Id == "stone_curse");
        Assert.True(nodes.Single(n => n.Spell.Id == "fire_wall").Available);
        Assert.Equal(["제3방 도달"], nodes.Single(n => n.Spell.Id == "fireball").Requirements);
        var teleport = nodes.Single(n => n.Spell.Id == "teleport");
        Assert.Equal(Element.Lightning, teleport.Spell.Element);
        Assert.Equal(4, teleport.Spell.Circle);
        Assert.False(teleport.Available);
        Assert.Equal(nodes.Single(n => n.Spell.Id == "lightning_wall").Requirements, teleport.Requirements);
        var meteor = nodes.Single(n => n.Spell.Id == "meteor");
        Assert.False(meteor.Available);
        Assert.Equal(["제7방 도달", "아르켄 첫 처치"], meteor.Requirements);
        world.Options = world.Options with { Milestones = ["ms_skeleton_king"] };
        Assert.Equal(["제7방 도달"], SpellTree.Read(world).Single(n => n.Spell.Id == "meteor").Requirements);
    }

    [Fact]
    public void ReadAndPreviewAllLevelsPreserveEquippedSpellAndKey()
    {
        var world = new World(RealArtDefs.Defs, 1);
        world.Hero.WeaponSlotsOpen = 4;
        var spell = world.Defs.Weapons.Get("blizzard");
        world.Hero.Weapons[2] = new WeaponSlot { Def = spell, Level = 2 };
        var nodes = SpellTree.Read(world);
        var owned = Assert.Single(nodes, n => n.Learned);
        Assert.Equal(0, owned.KeyIndex);
        Assert.Equal(2, owned.Level);
        Assert.Empty(owned.Requirements);
        foreach (var node in nodes)
            for (var level = 1; level <= node.Spell.MaxLevel; level++)
            {
                var tip = SkillInfo.WeaponAtLevel(world, node.Spell, level);
                Assert.Equal(node.Spell.Name, tip.Title);
                if (level == node.Spell.MaxLevel) Assert.Empty(tip.Next);
            }
        Assert.Same(spell, world.Hero.Weapons[2].Def);
        Assert.Equal(2, world.Hero.Weapons[2].Level);
        Assert.Equal(SkillInfo.Weapon(world, 2)!.Lines, SkillInfo.WeaponAtLevel(world, spell, 2).Lines);
    }
}
