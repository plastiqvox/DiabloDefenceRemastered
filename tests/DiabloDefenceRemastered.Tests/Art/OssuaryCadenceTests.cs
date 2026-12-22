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

    [Theory]
    [InlineData("skeleton", false, 12, .0875f)]
    [InlineData("skeleton_guard", false, 12, .105f)]
    [InlineData("skeleton_guard", true, 12, .105f)]
    [InlineData("zombie", false, 14, .115f)]
    public void Denser_melee_keeps_the_hit_and_finish_ticks(string id, bool broken, int frames, float oldStep)
    {
        var t = Wp4Defs.World(RealArtDefs.Defs);
        var enemy = Wp4Defs.Spawn(t, id, t.Hero.Pos - Vector2.UnitX * 60);
        enemy.GuardBroken = broken;
        var set = enemy.CurrentSprites;
        var clip = set.Clips.Attack!;
        float step = clip.FrameTime ?? set.FrameTime;
        Assert.Equal(frames, clip.Sprite.Def.Frames);
        Assert.Equal(oldStep * 4, (clip.EventFrame!.Value - 1) * step, 6);
        Assert.Equal(oldStep * 8, frames * step, 6);

        var original = new AnimClock();
        original.Play(ClipKind.Attack, false);
        enemy.Anim.Play(ClipKind.Attack, false);
        for (int tick = 0; tick < 60; tick++)
            Assert.Equal(original.Advance(1f / 60, oldStep, 8, 5),
                enemy.Anim.Advance(1f / 60, step, frames, clip.EventFrame.Value));
        Assert.True(enemy.Anim.Done);
    }

    [Theory]
    [InlineData("skeleton", ClipKind.Die, 10, .75f)]
    [InlineData("skeleton_guard", ClipKind.Die, 10, .75f)]
    [InlineData("zombie", ClipKind.Die, 10, .75f)]
    [InlineData("zombie", ClipKind.Walk, 16, 1.2f)]
    [InlineData("mourning_bride", ClipKind.Idle, 12, 1.2f)]
    [InlineData("mourning_bride", ClipKind.Walk, 12, .96f)]
    [InlineData("mourning_bride", ClipKind.Die, 8, .56f)]
    [InlineData("blackash", ClipKind.Walk, 12, .8f)]
    [InlineData("skeleton_king", ClipKind.Die, 10, .8f)]
    public void Extra_poses_preserve_clip_length(string id, ClipKind kind, int frames, float length)
    {
        var t = Wp4Defs.World(RealArtDefs.Defs);
        var set = Wp4Defs.Spawn(t, id, t.Hero.Pos - Vector2.UnitX * 96).CurrentSprites;
        var clip = set.Clips.Get(kind)!;
        Assert.Equal(frames, clip.Sprite.Def.Frames);
        Assert.Equal(length, frames * (clip.FrameTime ?? set.FrameTime), 6);
    }

    [Fact]
    public void King_slam_lands_on_the_hit_and_returns_to_rest()
    {
        var windup = Enumerable.Range(0, 63).Select(i => OssuaryCadence.ArkenSlam(true, i / 63f, 0));
        var recoil = Enumerable.Range(0, 24).Select(i => OssuaryCadence.ArkenSlam(false, 0, .4f + i / 60f));
        Assert.Equal([0, 1, 2, 3, 4], windup.Distinct());
        Assert.Equal([5, 6, 7, 0], recoil.Distinct());
        Assert.Equal(5, recoil.First());
    }

    [Fact]
    public void Rush_uses_eight_poses_before_the_recovery_sheet()
    {
        var t = Wp4Defs.World(RealArtDefs.Defs);
        var rot = Wp4Defs.Spawn(t, "rotfeast", t.Hero.Pos - Vector2.UnitX * 100);
        var poses = Enumerable.Range(0, 25).Select(i => RotfeastArt.RushPose(i / 24f)).Distinct();
        Assert.Equal(Enumerable.Range(RotfeastArt.Rush, 8), poses);
        Assert.All(poses, pose => Assert.True(RotfeastArt.BellyOffset(rot, pose).Y < 0));
        Assert.Equal(RotfeastArt.Down - 1, RotfeastArt.RushPose(1f));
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
