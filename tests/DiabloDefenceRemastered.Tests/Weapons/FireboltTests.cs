using DiabloDefenceRemastered.Core.Data.Loading;
using DiabloDefenceRemastered.Core.Modules;
using DiabloDefenceRemastered.Core.Sim.Projectiles;
using DiabloDefenceRemastered.Core.Sim.Weapons;
using DiabloDefenceRemastered.Tests.Combat;
using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Weapons;

public class FireboltTests
{
    [Theory]
    [InlineData(1, 1, 1)]
    [InlineData(8, 2, 2)]
    public void Firebolt_HitsEachTargetWithFlightDirectionAndNoSpriteOrDotTrail(int level, int count, int pierce)
    {
        var context = GameModules.CreateContext();
        var data = DataLoader.Load(RealData.Dir, context.Parts, context.Validators);
        Assert.False(data.HasErrors, string.Join("\n", data.Errors));
        var test = CombatKit.World(data.Defs, 7, b => b.WithPresentation(true));
        var w = test.World;
        CombatKit.ClearWeapons(w);
        var spell = data.Defs.Weapons.Get("firebolt") with { Targeting = Targetings.Part("facing", 480f) };
        w.Hero.Weapons[0] = new WeaponSlot { Def = spell, Level = level };
        w.Hero.Facing = Vector2.UnitX;
        var pattern = FirePatterns.Of(spell);
        Assert.True(pattern.Fire(w, 0, ref w.Hero.Weapons[0], WeaponStats.Resolve(spell, level, w.Hero.Stats, pattern)));
        var bolts = w.Projectiles.Items.ToArray();
        Assert.Equal(count, bolts.Length);
        var bolt = bolts[0];
        Assert.Null(bolt.Def.Sprite);
        Assert.Equal(LightFx.None, bolt.Def.Light!.Fx);
        var first = test.AddEnemy(bolt.Pos + new Vector2(8f, 0f), "zombie");
        var second = test.AddEnemy(bolt.Pos + new Vector2(64f, 0f), "zombie");
        var system = new ProjectilesSystem();
        for (w.Tick = 1; w.Tick <= 10; w.Tick++) system.Tick(w);
        var hits = w.Presentation.Effects.AsSpan().ToArray().Where(fx => fx.ProjectileId == "pj_firebolt").ToArray();
        Assert.Equal(count * pierce, hits.Length);
        Assert.Equal(count, hits.Count(hit => hit.Pos == first.Pos));
        Assert.Equal(pierce == 2 ? count : 0, hits.Count(hit => hit.Pos == second.Pos));
        foreach (var hit in hits)
        {
            Assert.Equal("firebolt_hit", hit.Def.Procedural);
            Assert.Null(hit.Def.Sprite);
            Assert.Equal(LightFx.None, hit.Def.Light!.Fx);
            Assert.True(hit.Dir.X > 0.99f);
        }
    }
}
