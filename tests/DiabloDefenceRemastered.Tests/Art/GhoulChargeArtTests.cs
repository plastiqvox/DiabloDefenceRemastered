using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Tests.Enemies;

namespace DiabloDefenceRemastered.Tests.Art;

public sealed class GhoulChargeArtTests
{
    [Fact]
    public void Charge_LowersLoopsThenRecovers()
    {
        var t = Wp4Defs.World(RealArtDefs.Defs);
        var e = Wp4Defs.Spawn(t, "ghoul", t.Hero.Pos + new Vector2(100, 0));
        var set = e.Def.Sprites.Def;
        var dash = set.Clips.Dash!.Sprite.Def;
        Assert.Equal(11, dash.Frames);
        Assert.Equal(8, dash.Directions);
        Assert.Equal(set.Clips.Walk!.Sprite.Def.Origin, dash.Origin);
        var idle = GhoulChargeArt.Sample(e);
        Assert.Equal(0, idle.Frame);
        Assert.True(idle.BodyGlow > 0f);

        int Frame(byte stage, float time)
        {
            e.Action = new ActionState { PartIndex = 0, Stage = stage, T = time };
            return GhoulChargeArt.Sample(e).Frame;
        }

        Assert.Equal(1, Frame(0, 0f));
        var start = GhoulChargeArt.Sample(e);
        Assert.Equal([1, 2, 3], new[] { Frame(0, 0.1f), Frame(0, 0.2f), Frame(0, 0.4f) });
        var ready = GhoulChargeArt.Sample(e);
        Assert.True(ready.Alpha > start.Alpha && start.Alpha > 0f);
        Assert.True(ready.BodyGlow > start.BodyGlow && start.BodyGlow > idle.BodyGlow);
        e.FrozenTime = 1f;
        Assert.Equal(ready with { BodyGlow = 0f, Alpha = 0f }, GhoulChargeArt.Sample(e));
        e.FrozenTime = 0f;
        for (var i = 0; i < 12; i++)
            Assert.Equal(4 + i % 6, Frame(1, (i + 0.5f) / 24f));
        var running = GhoulChargeArt.Sample(e);
        Assert.Equal(0f, running.Alpha);
        Assert.True(running.BodyGlow >= ready.BodyGlow);
        Frame(2, 0.09f);
        Assert.InRange(GhoulChargeArt.Sample(e).BodyGlow, idle.BodyGlow, running.BodyGlow);
        Assert.Equal([3, 2, 1, 0], new[] { Frame(2, 0f), Frame(2, 0.4f), Frame(2, 0.6f), Frame(2, 0.75f) });
        Assert.Equal(idle.BodyGlow, GhoulChargeArt.Sample(e).BodyGlow);

        Frame(0, 0.15f);
        e.Action = ActionState.None;
        var cancelled = GhoulChargeArt.Sample(e);
        Assert.Equal(0, cancelled.Frame);
        Assert.Equal(0f, cancelled.Alpha);
        Assert.Equal(idle.BodyGlow, cancelled.BodyGlow);
    }

    [Fact]
    public void Pounce_LandsAtPredictedContact_EvenIfHeroMoves()
    {
        var t = Wp4Defs.World(RealArtDefs.Defs);
        var e = Wp4Defs.Spawn(t, "ghoul", t.Hero.Pos + new Vector2(180, 0), source: SpawnSource.Escort);
        for (var i = 0; i < 20 && !e.ChargeWarn; i++) t.Step();
        Assert.True(e.ChargeWarn);
        var arrival = e.Action.Point.Length() / 280f;
        Assert.InRange(arrival, 0.45f, 0.6f);
        t.Hero.Pos += new Vector2(0, 200);
        e.Action.Stage = 1;
        var poses = new HashSet<int>();
        for (var i = 0; i < 20; i++)
        {
            e.Action.T = arrival - .34f + (i + .5f) / 60;
            var pose = GhoulChargeArt.Sample(e);
            var extra = OssuaryMotion.Air(pose.AirStep);
            poses.Add(extra < 0 ? pose.Frame : extra);
        }
        Assert.Equal(5, poses.Count);
        e.Action.T = arrival - 0.25f;
        var rising = GhoulChargeArt.Sample(e);
        Assert.Equal(10, rising.Frame);
        Assert.True(rising.Height > 0f);
        e.Action.T = arrival - 0.17f;
        var diving = GhoulChargeArt.Sample(e);
        Assert.Equal(11, diving.Frame);
        Assert.True(diving.Height > rising.Height);
        Assert.True(diving.BodyGlow > rising.BodyGlow);
        e.Action.T = arrival;
        var landed = GhoulChargeArt.Sample(e);
        Assert.Equal(3, landed.Frame);
        Assert.Equal(0f, landed.Height);
        Assert.True(landed.BodyGlow > 0f && landed.BodyGlow < diving.BodyGlow);
    }

    [Fact]
    public void Zombie_SharingSpriteSet_KeepsMeleeAnimation()
    {
        var t = Wp4Defs.World(RealArtDefs.Defs);
        var e = Wp4Defs.Spawn(t, "zombie", t.Hero.Pos + new Vector2(20, 0));
        e.Action = new ActionState { PartIndex = 0, Stage = 1 };
        Assert.Equal(0, GhoulChargeArt.Sample(e).Frame);
        Assert.Equal(0f, GhoulChargeArt.Sample(e).BodyGlow);
    }
}
