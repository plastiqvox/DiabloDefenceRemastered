using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using DiabloDefenceRemastered.Tests.Art;
using DiabloDefenceRemastered.Tests.Heroes;
using DiabloDefenceRemastered.Tests.Sim;

namespace DiabloDefenceRemastered.Tests.Enemies;

public sealed class OssuarySkillsTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Bride_materializes_behind_the_hero_only_in_clear_space(bool blocked)
    {
        var t = Wp4Defs.World(Wp4Data.Defs);
        t.Hero.Facing = -Vector2.UnitX;
        var p = t.Hero.Pos;
        if (blocked) t.World.Nav = new WallXNav(t.World.Nav, p.X + 48);
        var e = Wp4Defs.Spawn(t, "mourning_bride", p - Vector2.UnitX * 45);
        e.Life = LifeState.Active;
        t.Step(28);
        if (blocked)
        {
            Assert.Equal(LifeState.Active, e.Life);
            Assert.True(e.Pos.X < p.X + 48);
            return;
        }
        Assert.Equal(LifeState.Emerging, e.Life);
        Assert.Equal(p + Vector2.UnitX * 192, e.Pos);
        Assert.Empty(Wp4Defs.Spawner(t).Projectiles);
        t.Step(35);
        Assert.Equal(LifeState.Active, e.Life);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Archer_knife_can_be_sidestepped_and_does_not_shoot(bool dodge)
    {
        var t = Wp4Defs.World(Wp4Data.Defs);
        var e = Wp4Defs.Spawn(t, "skeleton_archer", t.Hero.Pos - Vector2.UnitX * 40);
        e.Life = LifeState.Active;
        t.Step(10);
        Assert.IsType<Knife>(e.Kit.Part(e.PhaseIdx, e.Action.PartIndex));
        if (dodge) t.PlaceHero(e.Pos + Vector2.UnitY * 40);
        float hp = t.Hero.Hp;
        t.Step(42);
        Assert.Equal(dodge, t.Hero.Hp == hp);
        Assert.Empty(Wp4Defs.Spawner(t).Projectiles);
    }

    [Fact]
    public void Ghoul_wall_impact_replaces_the_normal_standup_with_a_longer_fall()
    {
        var t = Wp4Defs.World(RealArtDefs.Defs);
        var e = Wp4Defs.Spawn(t, "ghoul", t.Hero.Pos - Vector2.UnitX * 140);
        e.Life = LifeState.Active;
        t.Step(35);
        Assert.Equal(1, e.Action.Stage);
        t.World.Nav = new WallXNav(t.World.Nav, e.Pos.X + e.Radius + 1);
        t.Step(55);
        Assert.Equal(LifeState.Stunned, e.Life);
        Assert.Equal(ClipKind.Idle, e.Anim.Clip);
        Assert.Equal(0, GhoulChargeArt.Sample(e).Frame);
        Assert.True(e.IsAlive);
        t.Step(45);
        Assert.Equal(LifeState.Active, e.Life);
    }
}
