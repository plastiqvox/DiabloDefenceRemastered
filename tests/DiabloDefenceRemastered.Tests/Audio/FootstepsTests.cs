using System.Numerics;
using DiabloDefenceRemastered.Core.Audio;

namespace DiabloDefenceRemastered.Tests.Audio;

public class FootstepsTests
{
    [Theory]
    [InlineData(1, 0)]
    [InlineData(0, 1)]
    [InlineData(-1, 1)]
    public void NormalWalk_LandsOncePerHalfCycle(int x, int y)
    {
        var steps = new Footsteps();
        var delta = Vector2.Normalize(new Vector2(x, y)) * (95f / 60f);
        var landings = Enumerable.Range(1, 96).Where(_ => steps.Advance(delta, true)).ToArray();
        Assert.Equal([6, 30, 54, 78], landings);
    }

    [Fact]
    public void FasterWalk_PreservesExcessDistance()
    {
        var steps = new Footsteps();
        var count = Enumerable.Range(1, 190).Count(_ => steps.Advance(new Vector2(3, 0), true));
        Assert.Equal(15, count);
    }

    [Fact]
    public void BlockedOrNotWalking_DoesNotPlay()
    {
        var steps = new Footsteps();
        for (var i = 0; i < 60; i++)
        {
            Assert.False(steps.Advance(Vector2.Zero, true));
            Assert.False(steps.Advance(Vector2.One, false));
        }
        Assert.False(steps.Advance(new Vector2(150, 0), true));
        Assert.False(steps.Advance(new Vector2(9, 0), true));
        Assert.True(steps.Advance(Vector2.UnitX, true));
    }

    [Fact]
    public void BriefStop_KeepsStrideButRoomChangeResetsIt()
    {
        var steps = new Footsteps();
        var move = new Vector2(5, 0);
        Assert.False(steps.Advance(move, true));
        Assert.False(steps.Advance(Vector2.Zero, false));
        Assert.True(steps.Advance(move, true));
        steps.Reset();
        Assert.False(steps.Advance(move, true));
        Assert.True(steps.Advance(move, true));
    }

    [Fact]
    public void Floor_SeparatesDryStoneAndBasin()
    {
        Assert.False(Footsteps.OnWetStone(0, 0));
        Assert.True(Footsteps.OnWetStone(2f / 0.45f, 0));
    }
}
