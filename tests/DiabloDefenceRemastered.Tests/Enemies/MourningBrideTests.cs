using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using DiabloDefenceRemastered.Tests.Art;

namespace DiabloDefenceRemastered.Tests.Enemies;

public sealed class MourningBrideTests
{
    [Fact]
    public void Cathedral_OnlyInRoomsSixThroughEight()
    {
        var stage = RealArtDefs.Defs.Stages.Get("stage_cathedral");
        var intervals = stage.SpawnIntervals.Where(i => i.Weights.Any(w => w.Ref.Id == "mourning_bride" && w.Weight > 0)).ToArray();
        Assert.NotEmpty(intervals);
        Assert.All(intervals, i =>
        {
            Assert.True(i.From!.Value.Seconds >= stage.Rooms[5].From.Seconds);
            Assert.True(i.To!.Value.Seconds <= stage.Rooms[8].From.Seconds);
        });
        foreach (var room in stage.Rooms.Skip(5).Take(3))
            Assert.Contains(intervals, i => i.From == room.From);
    }

    [Fact]
    public void Wail_ThreeShardsAfterWindup()
    {
        var t = Wp4Defs.World(RealArtDefs.Defs);
        var e = Wp4Defs.Spawn(t, "mourning_bride", t.Hero.Pos - new Vector2(90, 0));
        var shots = Wp4Defs.Spawner(t).Projectiles;
        t.Step(30);
        Assert.DoesNotContain(shots, p => p.Owner == e.Id);
        t.Step(30);
        var fan = shots.Where(p => p.Owner == e.Id).ToArray();
        Assert.Equal(3, fan.Length);
        for (int i = 0; i < fan.Length; i++)
        {
            Assert.Equal("pj_mourning_shard", fan[i].Def.Id);
            Assert.True(fan[i].SightGated && fan[i].Def.BlockedByObstacles);
            Assert.Equal((i - 1) * ShootProjectile.MultiShotStep, MathF.Atan2(fan[i].Dir.Y, fan[i].Dir.X), 3);
        }
    }
}
