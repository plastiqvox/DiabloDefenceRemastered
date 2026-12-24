using DiabloDefenceRemastered.Core.Data.Loading;
using DiabloDefenceRemastered.Core.Dev;
using DiabloDefenceRemastered.Core.Modules;
using DiabloDefenceRemastered.Core.Sim.Projectiles;
using DiabloDefenceRemastered.Core.Sim.Weapons;
using DiabloDefenceRemastered.Tests.Combat;
using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Weapons;

public class NovaTests
{
    private static TestWorld Create(bool presentation = true)
    {
        var ctx = GameModules.CreateContext();
        var data = DataLoader.Load(RealData.Dir, ctx.Parts, ctx.Validators);
        Assert.False(data.HasErrors, string.Join("\n", data.Errors));
        var t = CombatKit.World(data.Defs, 7, b => b.WithPresentation(presentation));
        CombatKit.ClearWeapons(t.World);
        return t;
    }

    private static Projectile Fire(World w, int level = 1)
    {
        var spell = w.Defs.Weapons.Get("nova");
        var pattern = FirePatterns.Of(spell);
        var stats = WeaponStats.Resolve(spell, level, w.Hero.Stats, pattern);
        w.Hero.Weapons[0] = new WeaponSlot { Def = spell, Level = level };
        Assert.True(pattern.Fire(w, 0, ref w.Hero.Weapons[0], stats));
        var p = Assert.Single(w.Projectiles.Items.ToArray());
        Assert.Equal(MotionKind.NovaRing, p.Motion);
        return p;
    }

    private static void Advance(World w, int ticks)
    {
        var system = new ProjectilesSystem();
        for (var i = 0; i < ticks; i++)
        {
            w.Tick++;
            system.Tick(w);
            w.Projectiles.Compact();
            w.Presentation.Clear();
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(8)]
    public void FullGroundRing_HitsAllDirectionsOnce_ThenExpires(int level)
    {
        var t = Create();
        var w = t.World;
        var origin = w.Hero.Pos;
        for (var i = 0; i < 40; i++)
            t.AddEnemy(origin + NovaWave.Offset(120f, i * MathF.Tau / 40f), "zombie");
        t.AddEnemy(origin, "zombie");
        t.AddEnemy(origin + new Vector2(240f, 0f), "zombie");   // 기본 반경 200 바깥
        t.AddEnemy(origin + new Vector2(0f, 190f), "zombie");
        var p = Fire(w, level);
        w.Hero.Pos += new Vector2(400f, 400f);
        Advance(w, 15);
        Assert.Equal(origin, p.Pos);
        Assert.InRange(p.NovaRadius, 139.9f, 140.1f);
        Assert.Equal(41, w.Damage.Count);
        Advance(w, 16);
        Assert.Equal(0, w.Projectiles.Count);
        Assert.Equal(41, w.Damage.Count);
        w.Hero.Pos = origin;
        Fire(w, level);
        Advance(w, 31);
        Assert.Equal(82, w.Damage.Count);
    }

    [Fact]
    public void WallBlocksOnlyOccludedSide()
    {
        var t = Create();
        var w = t.World;
        var origin = w.Hero.Pos;
        w.Nav = new WallNav(w.Nav!, origin.X + 40f);
        t.AddEnemy(origin + new Vector2(120f, 0f), "zombie");
        t.AddEnemy(origin - new Vector2(120f, 0f), "zombie");
        Fire(w);
        Advance(w, 31);
        Assert.Equal(1, w.Damage.Count);
    }

    [Fact]
    public void AlreadyPassedInterior_DoesNotBecomePersistentDamageArea()
    {
        var t = Create();
        var w = t.World;
        Fire(w);
        Advance(w, 18);
        t.AddEnemy(w.Hero.Pos, "zombie");
        Advance(w, 13);
        Assert.Equal(0, w.Damage.Count);
    }

    [Fact]
    public void SameWave_WithOrWithoutPresentation_HasSameCombatState()
    {
        var shown = Create();
        var headless = Create(false);
        foreach (var t in new[] { shown, headless })
        {
            t.AddEnemy(t.Hero.Pos + new Vector2(120f, 0f), "zombie");
            Fire(t.World);
            Advance(t.World, 16);
        }
        Assert.Equal(1, shown.World.Damage.Count);
        Assert.Equal(1, headless.World.Damage.Count);
        Assert.Equal(StateHasher.Room(shown.World), StateHasher.Room(headless.World));
        Assert.InRange(NovaWave.Distance(NovaWave.Offset(120f, 0.7f)), 119.99f, 120.01f);
    }
}
