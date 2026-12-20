using DiabloDefenceRemastered.Core.Data.Loading;
using DiabloDefenceRemastered.Core.Modules;
using DiabloDefenceRemastered.Core.Sim.Progression;
using DiabloDefenceRemastered.Core.Sim.Projectiles;
using DiabloDefenceRemastered.Core.Sim.Weapons;
using DiabloDefenceRemastered.Tests.Combat;
using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Weapons;

public class FireboltTests
{
    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 1)]
    [InlineData(3, 2)]
    [InlineData(4, 2)]
    [InlineData(5, 3)]
    [InlineData(6, 3)]
    [InlineData(7, 3)]
    [InlineData(8, 3)]
    public void Firebolt_EachBoltStopsAtFirstTargetWithDirectionalImpact(int level, int count)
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
        if (count == 3) Assert.Contains(bolts, b => MathF.Abs(b.Vel.Y) < .001f && b.Vel.X > 0f);
        var bolt = bolts[0];
        var baseDamage = bolt.Damage;
        Assert.Null(bolt.Def.Sprite);
        Assert.Equal(LightFx.None, bolt.Def.Light!.Fx);
        var first = test.AddEnemy(bolt.Pos + new Vector2(8f, 0f), "zombie");
        test.AddEnemy(bolt.Pos + new Vector2(64f, 0f), "zombie");
        var system = new ProjectilesSystem();
        for (w.Tick = 1; w.Tick <= 15; w.Tick++)
        {
            system.Tick(w);
            w.Projectiles.Compact();
        }
        var hits = w.Presentation.Effects.AsSpan().ToArray().Where(fx => fx.ProjectileId == "pj_firebolt").ToArray();
        Assert.Equal(0, w.Projectiles.Items.Length);
        Assert.Equal(count, hits.Length);
        var damage = w.Damage.Requests.AsSpan().ToArray();
        Assert.Equal(count, damage.Length);
        Assert.All(damage, d =>
        {
            Assert.Equal(first.Id, d.Target);
            Assert.Equal(baseDamage, d.Amount);
        });
        Assert.DoesNotContain(SkillInfo.Weapon(w, 0)!.Lines, line => line.Contains("관통"));
        foreach (var hit in hits)
        {
            Assert.Equal(first.Pos, hit.Pos);
            Assert.Equal("firebolt_hit", hit.Def.Procedural);
            Assert.Null(hit.Def.Sprite);
            Assert.Equal(LightFx.None, hit.Def.Light!.Fx);
            Assert.True(hit.Dir.X > 0.99f);
        }
    }
}
