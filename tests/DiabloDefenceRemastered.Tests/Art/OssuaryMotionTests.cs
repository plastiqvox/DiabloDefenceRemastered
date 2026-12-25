using DiabloDefenceRemastered.Core.Art;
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
}
