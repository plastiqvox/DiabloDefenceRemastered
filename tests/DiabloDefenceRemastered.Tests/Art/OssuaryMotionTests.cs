using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using DiabloDefenceRemastered.Tests.Enemies;

namespace DiabloDefenceRemastered.Tests.Art;

public sealed class OssuaryMotionTests
{
    private static int[] Sample(float duration, Func<float, int> pose) =>
        Enumerable.Range(0, (int)MathF.Ceiling(duration * 60)).Select(i => pose(i / 60f)).Distinct().ToArray();

    [Fact]
    public void Extra_poses_preserve_impact_and_rest()
    {
        Assert.Equal(10, Sample(Knife.End, OssuaryMotion.Stab).Length);
        Assert.Equal(2, OssuaryMotion.Stab(Knife.Impact));
        Assert.Equal(12, Sample(1.55f, t => OssuaryMotion.Recover(t, .8f)).Length);
        Assert.Equal(6, OssuaryMotion.Recover(.79f, .8f));
        Assert.Equal(12, Sample(1, RotfeastArt.Death).Length);
        Assert.Equal(11, RotfeastArt.Death(.53f));
    }

    [Fact]
    public void Backstep_only_shows_release_when_fired()
    {
        var ready = Sample(.55f, t => OssuaryMotion.Backstep(true, t, false));
        var flight = Sample(RetreatShot.Duration, t => OssuaryMotion.Backstep(false, t, t >= .22f));
        Assert.Equal(10, ready.Union(flight).Count());
        Assert.Equal(11, OssuaryMotion.Backstep(false, .23f, true));
        Assert.Equal(10, OssuaryMotion.Backstep(false, .23f, false));
    }

    [Fact]
    public void Rotfeast_walk_and_slam_use_full_pose_sequences()
    {
        var t = Wp4Defs.World(RealArtDefs.Defs);
        var rot = Wp4Defs.Spawn(t, "rotfeast", t.Hero.Pos - Vector2.UnitX * 38);
        rot.Anim.Play(ClipKind.Walk, loop: true);
        var walk = Sample(1.2f, time =>
        {
            rot.Anim.Time = time;
            return RotfeastArt.Pose(rot, null);
        });
        Assert.Equal(12, walk.Length);
        rot.Life = LifeState.Active;
        var slam = new HashSet<int>();
        for (int i = 0; i < 90; i++)
        {
            t.Step();
            if (BossWarningArt.Current(rot, includeRecovery: true) is not { Def.Id: "slam" } pattern) continue;
            var pose = RotfeastArt.Pose(rot, pattern);
            slam.Add(pose);
            Assert.True(float.IsFinite(RotfeastArt.BellyOffset(rot, pose).Y));
        }
        Assert.Equal(9, slam.Count);
    }
}
