using DiabloDefenceRemastered.Core.Data.Loading;
using DiabloDefenceRemastered.Core.Dev;
using DiabloDefenceRemastered.Core.Modules;
using DiabloDefenceRemastered.Core.Sim.Projectiles;
using DiabloDefenceRemastered.Core.Sim.Weapons;
using DiabloDefenceRemastered.Tests.Combat;
using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Weapons;

public class LightningWanderTests
{
    private static (TestWorld Test, Projectile Bolt) Spawn(string id, ulong seed = 7, bool presentation = true, bool straight = false, int level = 1)
    {
        var context = GameModules.CreateContext();
        var data = DataLoader.Load(RealData.Dir, context.Parts, context.Validators);
        Assert.False(data.HasErrors, string.Join("\n", data.Errors));
        var test = CombatKit.World(data.Defs, seed, b => b.WithPresentation(presentation));
        var world = test.World;
        CombatKit.ClearWeapons(world);
        world.Hero.Facing = Vector2.UnitX;
        var definition = data.Defs.Weapons.Get(id);
        var values = definition.Base.ToDictionary(p => p.Key, p => p.Value);
        if (straight) values["wander_angle"] = 0f;
        var spell = definition with { Base = values, Targeting = Targetings.Part("facing", 480f) };
        world.Hero.Weapons[0] = new WeaponSlot { Def = spell, Level = level };
        var pattern = FirePatterns.Of(spell);
        var stats = WeaponStats.Resolve(spell, level, world.Hero.Stats, pattern);
        var rng = world.Rng.Weapon.GetState();
        Assert.True(pattern.Fire(world, 0, ref world.Hero.Weapons[0], stats));
        Assert.Equal(rng, world.Rng.Weapon.GetState());
        return (test, Assert.Single(world.Projectiles.Items.ToArray()));
    }

    private static (Vector2[] Points, int Hits, ulong Hash) Fly(string id, ulong seed = 7, bool presentation = true,
                                                              Vector2? target = null, bool straight = false)
    {
        var (test, bolt) = Spawn(id, seed, presentation, straight);
        var world = test.World;
        bolt.Radius = 1f;
        if (target is { } point)
        {
            var enemy = test.AddEnemy(point, "zombie");
            enemy.Radius = 1f;
        }
        var points = new List<Vector2> { bolt.Pos };
        var system = new ProjectilesSystem();
        var hash = 0ul;
        for (var tick = 1; tick < 100 && !bolt.Removed; tick++)
        {
            world.Tick = tick;
            system.Tick(world);
            points.Add(bolt.Pos);
            if (tick == 8) hash = StateHasher.Room(world);
            world.Presentation.Clear();
        }
        Assert.True(bolt.Removed);
        return (points.ToArray(), world.Damage.Count, hash);
    }

    [Theory]
    [InlineData("lightning", 32f)]
    [InlineData("chain_lightning", 24f)]
    public void RealSpell_BendsWithinConfiguredAngle_AndConsumesTravelRange(string id, float degrees)
    {
        var (test, bolt) = Spawn(id);
        Assert.Equal(degrees, bolt.WanderAngle);
        var range = bolt.RangeLeft;
        var points = new List<Vector2> { bolt.Pos };
        var system = new ProjectilesSystem();
        for (var tick = 1; tick < 100 && !bolt.Removed; tick++)
        {
            test.World.Tick = tick;
            system.Tick(test.World);
            var heading = MathF.Atan2(bolt.Vel.Y * 2f, bolt.Vel.X) * 180f / MathF.PI;
            Assert.InRange(MathF.Abs(heading), 0f, degrees + .001f);
            Assert.InRange(bolt.Vel.Length(), bolt.Speed - .001f, bolt.Speed + .001f);
            points.Add(bolt.Pos);
        }
        Assert.True(bolt.Removed);
        Assert.True(points.Max(p => MathF.Abs(p.Y - points[0].Y)) > 1f);
        Assert.InRange(points.Zip(points.Skip(1), Vector2.Distance).Sum(), range, range + bolt.Speed * World.Dt + .1f);
    }

    [Theory]
    [InlineData("lightning")]
    [InlineData("chain_lightning")]
    public void SameSeed_ExactReplay_WithOrWithoutPresentation(string id)
    {
        var shown = Fly(id);
        var headless = Fly(id, presentation: false);
        Assert.Equal(shown.Points, headless.Points);
        Assert.Equal(shown.Hash, headless.Hash);
        Assert.False(shown.Points.SequenceEqual(Fly(id, seed: 8).Points));
    }

    [Fact]
    public void Lightning_HitsActualCurve_OutsideStraightAimLine()
    {
        var path = Fly("lightning").Points;
        var target = path.Where(p => p.X > path[0].X + 100f).MaxBy(p => MathF.Abs(p.Y - path[0].Y));
        Assert.True(MathF.Abs(target.Y - path[0].Y) > 5f);
        Assert.Equal(1, Fly("lightning", target: target).Hits);
        Assert.Equal(0, Fly("lightning", target: target, straight: true).Hits);
    }

    [Theory]
    [InlineData(159f, true)]
    [InlineData(161f, false)]
    public void Chain_FirstHitEndsWander_AndOnlyBouncesInside160(float distance, bool shouldBounce)
    {
        var (test, bolt) = Spawn("chain_lightning");
        var world = test.World;
        Assert.Equal(160f, bolt.BounceRange);
        bolt.Radius = 1f;
        var first = test.AddEnemy(bolt.Pos + new Vector2(8f, 0f), "zombie");
        var second = test.AddEnemy(first.Pos + new Vector2(0f, distance), "zombie");
        first.Radius = second.Radius = 1f;
        world.Tick = 1;
        var system = new ProjectilesSystem();
        system.Tick(world);
        Assert.Equal(1, world.Damage.Count);
        Assert.Equal(!shouldBounce, bolt.Removed);
        if (!shouldBounce) return;
        Assert.Equal(0f, bolt.WanderAngle);
        Assert.Equal(MotionKind.Ricochet, bolt.Motion);
        Assert.Equal(second.Id, bolt.Target);
        var velocity = bolt.Vel;
        for (var tick = 2; tick <= 4; tick++)
        {
            world.Tick = tick;
            system.Tick(world);
            Assert.Equal(velocity, bolt.Vel);
        }
        for (var tick = 5; tick < 40 && !bolt.Removed; tick++)
        {
            world.Tick = tick;
            system.Tick(world);
        }
        Assert.Equal(2, world.Damage.Count);
    }

    [Fact]
    public void ActiveChainWander_IsHashed_AndClearedOnPoolReuse()
    {
        var (test, bolt) = Spawn("chain_lightning");
        var hash = StateHasher.Room(test.World);
        bolt.WanderAngle += 1f;
        Assert.NotEqual(hash, StateHasher.Room(test.World));
        test.World.Projectiles.Remove(bolt.Id);
        test.World.Projectiles.Compact();
        var next = test.World.Projectiles.Add();
        Assert.Same(bolt, next);
        Assert.Equal(0f, next.WanderAngle);
        Assert.Equal(0f, next.WanderHeading);
        Assert.Equal(0u, next.WanderSeed);
    }

    [Theory]
    [InlineData("lightning")]
    [InlineData("chain_lightning")]
    public void TraceAndImpact_KeepLaunchLevelAfterSlotChanges(string id)
    {
        var (test, bolt) = Spawn(id, level: 7);
        var w = test.World;
        CombatKit.ClearWeapons(w);
        test.AddEnemy(bolt.Pos + new Vector2(8f, 0f), "zombie");
        w.Tick = 1;
        new ProjectilesSystem().Tick(w);
        var trace = Assert.Single(w.Presentation.ProjectileTraces.AsSpan().ToArray());
        var hit = Assert.Single(w.Presentation.Effects.AsSpan().ToArray(), fx => fx.Def.Id == "fx_lightning_arc_hit");
        Assert.Equal(7, trace.Level);
        Assert.Equal((trace.Def.Id, trace.Level), (hit.ProjectileId, hit.Level));
        if (!bolt.Removed) w.Projectiles.Remove(bolt.Id);
        w.Projectiles.Compact();
        var next = w.Projectiles.Add();
        Assert.Same(bolt, next);
        Assert.Equal(1, next.VisualLevel);
    }

    [Theory]
    [InlineData(1, 8, 4)]
    [InlineData(2, 9, 5)]
    [InlineData(3, 10, 5)]
    [InlineData(4, 11, 6)]
    [InlineData(5, 12, 7)]
    [InlineData(6, 13, 8)]
    [InlineData(7, 14, 9)]
    [InlineData(8, 99, 10)]
    public void LightningPierces_OnlyChainLightningBounces(int level, int pierce, int bounces)
    {
        var (_, bolt) = Spawn("lightning", level: level);
        Assert.Equal((MotionKind.Wander, pierce, 0), (bolt.Motion, bolt.PierceLeft, bolt.BouncesLeft));

        var (_, chain) = Spawn("chain_lightning", level: level);
        Assert.Equal((MotionKind.Ricochet, 1, bounces, 160f),
                     (chain.Motion, chain.PierceLeft, chain.BouncesLeft, chain.BounceRange));
    }
}
