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
}
