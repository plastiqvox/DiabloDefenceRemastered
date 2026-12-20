using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using DiabloDefenceRemastered.Tests.Enemies;

namespace DiabloDefenceRemastered.Tests.Art;

public sealed class OssuaryCadenceTests
{
    [Theory]
    [InlineData("gravedigger")]
    [InlineData("mourning_bride")]
    [InlineData("zombie")]
    [InlineData("blackash")]
    [InlineData("skeleton_king")]
    public void Walk_keeps_one_sheet_across_loop_boundary(string id)
    {
        var t = Wp4Defs.World(RealArtDefs.Defs);
        var enemy = Wp4Defs.Spawn(t, id, t.Hero.Pos - Vector2.UnitX * 96);
        var set = enemy.CurrentSprites;
        var walk = set.Clips.Walk!;
        float cycle = walk.Sprite.Def.Frames * (walk.FrameTime ?? set.FrameTime);
        enemy.Anim.Play(ClipKind.Walk, true);
        for (int tick = 0; tick < 120 * cycle; tick++)
        {
            enemy.Anim.Time = tick / 60f % cycle;
            Assert.Equal(-1, OssuaryCadence.Sample(enemy, ClipKind.Walk));
        }
    }

    [Theory]
    [InlineData("mourning_bride", ClipKind.Attack, 31, 36)]
    [InlineData("zombie", ClipKind.Special, 40, 43)]
    public void Strike_advances_in_sheet_order_and_lands_on_event(string id, ClipKind kind, int first, int hit)
    {
        var t = Wp4Defs.World(RealArtDefs.Defs);
        var enemy = Wp4Defs.Spawn(t, id, t.Hero.Pos - Vector2.UnitX * 96);
        var set = enemy.CurrentSprites;
        var clip = set.Clips.Get(kind)!;
        float step = clip.FrameTime ?? set.FrameTime;
        float impact = (clip.EventFrame!.Value - 1) * step;
        enemy.Anim.Play(kind, false);
        int previous = first - 1;
        for (int tick = 0; tick / 60f < step * clip.Sprite.Def.Frames; tick++)
        {
            enemy.Anim.Time = tick / 60f;
            int pose = OssuaryCadence.Sample(enemy, kind);
            Assert.InRange(pose, previous, previous + 1);
            Assert.Equal(enemy.Anim.Time >= impact, pose >= hit);
            previous = pose;
        }
        Assert.Equal(hit + 3, previous);
        enemy.Anim.Time = impact;
        Assert.Equal(hit, OssuaryCadence.Sample(enemy, kind));
    }

    [Theory]
    [InlineData(Gravedigger.Slam, 0, 0, 6)]
    [InlineData(Gravedigger.Slam, 2, 0, 6)]
    [InlineData(Gravedigger.Dig, 0, 11, 18)]
    public void Shovel_impact_follows_the_hit_tick(byte stage, byte sub, int first, int hit)
    {
        var a = new ActionState { Stage = stage, Sub = sub };
        float impact = Gravedigger.Windup(a);
        var poses = new List<int>();
        for (int i = 0; i / 60f < impact + Gravedigger.Recovery(stage); i++)
        {
            a.T = i / 60f;
            a.Hit = a.T + 1e-5f >= impact;
            int pose = OssuaryCadence.Shovel(a);
            Assert.Equal(a.Hit, pose >= hit);
            if (poses.Count == 0 || poses[^1] != pose) poses.Add(pose);
        }
        Assert.Equal(Enumerable.Range(first, 11), poses);
    }

    [Fact]
    public void Rush_recovery_returns_to_idle_with_a_valid_sac_position()
    {
        var t = Wp4Defs.World(RealArtDefs.Defs);
        var rot = Wp4Defs.Spawn(t, "rotfeast", t.Hero.Pos - Vector2.UnitX * 100);
        var poses = new List<int>();
        for (int tick = 0; tick < 87; tick++)
        {
            int pose = RotfeastArt.Recovery(tick / 87f);
            if (poses.Count == 0 || poses[^1] != pose) poses.Add(pose);
            Assert.True(RotfeastArt.BellyOffset(rot, pose).Y < 0);
        }
        Assert.Equal(Enumerable.Range(OssuaryMotion.GetUp, 9).Append(0), poses);
    }
}
