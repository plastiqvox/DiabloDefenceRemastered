using System.Numerics;
using DiabloDefenceRemastered.Core.Audio;

namespace DiabloDefenceRemastered.Tests.Audio;

public class FootstepsTests
{
    [Fact]
    public void SprintBreathing_IntervalsSurviveKeyTaps_AndCoolDownOnce()
    {
        var b = new SprintBreathing();
        for (var i = 0; i < 35; i++) Assert.Null(b.Advance(true, 1f));
        Assert.Equal(UiKeys.BreathLight, b.Advance(true, 1f));
        Assert.Null(b.Advance(false, 0.3f));
        for (var i = 0; i < 81; i++) Assert.Null(b.Advance(true, 0.3f));
        Assert.Equal(UiKeys.BreathHard, b.Advance(true, 0.3f));
        for (var i = 0; i < 62; i++) Assert.Null(b.Advance(false, 0.3f));
        Assert.Equal(UiKeys.BreathLight, b.Advance(false, 0.3f));
        for (var i = 0; i < 120; i++) Assert.Null(b.Advance(false, 1f));
        b.Reset();
        Assert.Null(b.Advance(true, 0.2f));
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(0, 1)]
    [InlineData(-1, 1)]
    public void NormalWalk_LandsOncePerHalfCycle(int x, int y)
    {
        var steps = new Footsteps();
        var delta = Vector2.Normalize(new Vector2(x, y)) * (95f / 60f);
        var landings = Enumerable.Range(1, 96).Where(_ => steps.Advance(delta, true)).ToArray();
        Assert.Equal([7, 35, 63, 91], landings);
    }

    [Theory]
    [InlineData(false, 13)]
    [InlineData(true, 12)]
    public void FasterWalk_PreservesExcessDistance(bool running, int landings)
    {
        var steps = new Footsteps();
        var count = Enumerable.Range(1, 190).Count(_ => steps.Advance(new Vector2(3, 0), true, running));
        Assert.Equal(landings, count);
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
        Assert.False(steps.Advance(new Vector2(10.5f, 0), true));
        Assert.True(steps.Advance(Vector2.UnitX, true));
    }

    [Fact]
    public void BriefStop_KeepsStrideButRoomChangeResetsIt()
    {
        var steps = new Footsteps();
        var move = new Vector2(6, 0);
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

    [Fact]
    public void FloodedFloor_AddsShallowsAndPreservesDeepWater()
    {
        int extra = 0;
        for (int y = 1; y < 30; y++)
        for (int x = 1; x < 30; x++)
        {
            bool wet = Footsteps.OnWetStone(x, y, flooded: true);
            if (Footsteps.OnWetStone(x, y)) Assert.True(wet);
            else if (wet) extra++;
        }
        Assert.True(extra > 0);
        Assert.False(Footsteps.OnWetStone(0, 0, flooded: true));
    }
}
