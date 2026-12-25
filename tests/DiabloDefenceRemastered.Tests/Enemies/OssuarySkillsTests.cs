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
    public void Captain_signals_a_limited_rush_to_the_original_target_and_releases_it()
    {
        var t = Wp4Defs.World(Wp4Data.Defs);
        var p = t.Hero.Pos;
        t.World.Presentation.Enabled = true;
        var captain = Wp4Defs.Spawn(t, "skeleton_captain", p - Vector2.UnitX * 200);
        var pack = Enumerable.Range(0, 5).Select(i =>
            Wp4Defs.Spawn(t, i == 0 ? "skeleton_guard" : "skeleton", p + new Vector2(-160, 32 * (i - 2)))).ToArray();
        t.Step(20);
        Assert.IsType<Rally>(captain.Kit.Part(captain.PhaseIdx, captain.Action.PartIndex));
        Assert.DoesNotContain(pack, e => e.Order.Kind == OrderKind.Rush);
        t.PlaceHero(p + Vector2.UnitY * 100);
        t.Step(30);
        Assert.Single(t.World.Presentation.Cues.AsSpan().ToArray(), x => x.Kind == CueKind.RallyArmor);
        var charging = pack.Where(e => e.Order.Kind == OrderKind.Rush).ToArray();
        Assert.Equal(4, charging.Length);
        Assert.All(charging, e => Assert.Equal(p, e.Order.Target));
        t.Step(50);
        Assert.DoesNotContain(pack, e => e.Order.Kind == OrderKind.Rush);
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

    [Fact]
    public void Gravedigger_delays_only_the_return_then_only_the_slam()
    {
        var t = Wp4Defs.World(RealArtDefs.Defs);
        t.Hero.Hp = t.Hero.MaxHp = 1000;
        var e = Wp4Defs.Spawn(t, "gravedigger", t.Hero.Pos - new Vector2(56, 0));
        var hits = new List<int>();
        for (int i = 0; i < 630; i++)
        {
            t.Step();
            foreach (var hit in t.World.Events.Current.HitLanded.AsSpan())
                if (hit.Attacker == e.Id && hit.Target == EntityId.Hero) hits.Add(i);
        }
        Assert.True(hits.Count == 9, string.Join(", ", hits));
        Assert.InRange(hits[4] - hits[3], 47, 49);
        Assert.Equal(hits[2] - hits[1], hits[5] - hits[4]);
        Assert.Equal(hits[1] - hits[0], hits[7] - hits[6]);
        Assert.InRange(hits[8] - hits[7], 80, 82);
    }
}
