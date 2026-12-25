using DiabloDefenceRemastered.Core.Data.Loading;
using DiabloDefenceRemastered.Core.Modules;
using DiabloDefenceRemastered.Core.Sim.Projectiles;
using DiabloDefenceRemastered.Tests.Combat;
using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Weapons;

public class FireballPresentationTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ImpactAnchor_ChangesOnlyFireballVisualPosition_DamageKeepsCollisionCenter(bool fireball)
    {
        var context = GameModules.CreateContext();
        var data = DataLoader.Load(RealData.Dir, context.Parts, context.Validators);
        Assert.False(data.HasErrors, string.Join("\n", data.Errors));
        var t = CombatKit.World(data.Defs, 7, b => b.WithPresentation(true));
        var w = t.World;
        var origin = w.Hero.Pos;
        var victim = t.AddEnemy(w.Defs.Enemies.Get("zombie"), origin + new Vector2(60, 0));
        victim.Radius = 18;
        var side = t.AddEnemy(w.Defs.Enemies.Get("zombie"), origin + new Vector2(35, 10));
        side.Radius = 1;
        (w.Spatial as Core.Spatial.SpatialHash)?.Rebuild();
        var p = w.Projectiles.Add();
        p.Def = w.Defs.Projectiles.Get("pj_fireball") with { Id = fireball ? "pj_fireball" : "test_other_explosion" };
        p.Faction = Faction.Hero;
        p.Pos = p.PrevPos = origin + new Vector2(35, 0);
        p.Vel = new Vector2(120, 0);
        p.Speed = 120;
        p.Radius = 5;
        p.TimeLeft = p.Duration = 1;
        p.RangeLeft = 100;
        p.ExplodeRadius = 10;
        p.ExplodeDamage = 20;
        p.SpawnTick = 0;
        w.Tick = 1;

        new ProjectilesSystem().Tick(w);

        Assert.True(p.Removed);
        Assert.Equal(origin + new Vector2(37, 0), p.Pos);
        Assert.Equal(2, w.Damage.Count); // 피해 중심을 몬스터 발로 옮기면 옆 적은 맞지 않는다.
        var fx = Assert.Single(w.Presentation.Effects.AsSpan().ToArray());
        Assert.Equal(fireball ? victim.Pos : p.Pos, fx.Pos);
        Assert.Equal(10f, fx.Radius);
    }
}
