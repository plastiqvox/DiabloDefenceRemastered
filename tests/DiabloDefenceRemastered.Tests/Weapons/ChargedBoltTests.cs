using DiabloDefenceRemastered.Core.Data.Loading;
using DiabloDefenceRemastered.Core.Dev;
using DiabloDefenceRemastered.Core.Modules;
using DiabloDefenceRemastered.Core.Sim.Projectiles;
using DiabloDefenceRemastered.Core.Sim.Weapons;
using DiabloDefenceRemastered.Tests.Combat;
using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Weapons;

public class ChargedBoltTests
{
    private sealed record Flight(Vector2[][] Paths, int Hits, ulong Hash);

    private static Flight Fly(ulong seed = 7, int level = 1, bool presentation = true, bool single = false,
                              Vector2? target = null, bool straight = false)
    {
        var ctx = GameModules.CreateContext();
        var data = DataLoader.Load(RealData.Dir, ctx.Parts, ctx.Validators);
        Assert.False(data.HasErrors, string.Join("\n", data.Errors));
        var t = CombatKit.World(data.Defs, seed, b => b.WithPresentation(presentation));
        var w = t.World;
        CombatKit.ClearWeapons(w);
        w.Hero.Facing = Vector2.UnitX;
        if (target is { } point) t.AddEnemy(w.Defs.Enemies.Get("zombie"), point);
        var definition = w.Defs.Weapons.Get("charged_bolt");
        var values = definition.Base.ToDictionary(p => p.Key, p => p.Value);
        if (straight) values["wander_angle"] = 0f;   // 실데이터가 흔들림 각을 적으면(2026-12-03 — 80) fan 도 흔들리므로 직선 비교는 0
        var spell = definition with
        {
            Pattern = straight ? "fan" : "charged_bolt",
            Targeting = Targetings.Part("facing", 480f),
            Base = values,
        };
        w.Hero.Weapons[0] = new WeaponSlot { Def = spell, Level = level };
        var pattern = FirePatterns.Of(spell);
        var stats = WeaponStats.Resolve(spell, level, w.Hero.Stats, pattern);
        if (single) stats = stats with { Count = 1, Spread = 0f };
        Assert.True(pattern.Fire(w, 0, ref w.Hero.Weapons[0], stats));
        Assert.Equal(single ? 1 : new[] { 4, 4, 5, 5, 6, 6, 6, 7 }[level - 1], w.Projectiles.Count);   // 2026-12-03 전기 광역 늘림
        Assert.All(w.Projectiles.Items.ToArray(), p => Assert.Equal(straight ? MotionKind.Straight : MotionKind.Wander, p.Motion));
        var paths = w.Projectiles.Items.ToArray().ToDictionary(p => p.Id, p => new List<Vector2> { p.Pos });
        var system = new ProjectilesSystem();
        for (var tick = 1; tick < 100 && w.Projectiles.Count > 0; tick++)
        {
            w.Tick = tick;
            system.Tick(w);
            foreach (var p in w.Projectiles.Items) paths[p.Id].Add(p.Pos);
            w.Projectiles.Compact();
            w.Presentation.Clear();
        }
        Assert.Equal(0, w.Projectiles.Count);
        return new Flight(paths.Values.Select(p => p.ToArray()).ToArray(), w.Damage.Count, StateHasher.Room(w));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(8)]
    public void RealSpell_MultipleCurvedPaths_ConsumeActualTravelRange(int level)
    {
        var flight = Fly(level: level);
        foreach (var path in flight.Paths)
        {
            var traveled = path.Zip(path.Skip(1), Vector2.Distance).Sum();
            Assert.InRange(traveled, 299.9f, 304.1f);
        }
        Assert.Contains(flight.Paths, path => path.Zip(path.Skip(1), Vector2.Distance).Sum() - Vector2.Distance(path[0], path[^1]) > 20f);
    }

    [Fact]
    public void SameSeed_ExactReplay_WithOrWithoutPresentation()
    {
        var shown = Fly();
        var headless = Fly(presentation: false);
        Assert.Equal(shown.Hash, headless.Hash);
        for (var i = 0; i < shown.Paths.Length; i++) Assert.Equal(shown.Paths[i], headless.Paths[i]);
        Assert.False(shown.Paths[0].SequenceEqual(Fly(seed: 8).Paths[0]));
    }

    [Fact]
    public void Collision_FollowsCurvedPath_OffTheStraightAimLine()
    {
        var path = Fly(single: true).Paths[0];
        var origin = path[0];
        var target = path.Where(p => p.X - origin.X > 80f).MaxBy(p => MathF.Abs(p.Y - origin.Y));
        Assert.True(MathF.Abs(target.Y - origin.Y) > 40f);
        Assert.Equal(1, Fly(single: true, target: target).Hits);
        Assert.Equal(0, Fly(single: true, target: target, straight: true).Hits);
    }
}
