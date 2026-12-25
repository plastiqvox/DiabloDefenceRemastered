using DiabloDefenceRemastered.Core.Art;

namespace DiabloDefenceRemastered.Tests.Art;

public class OrbSloshTests
{
    [Fact]
    public void StartsCalm_AtTheFirstRatio()
    {
        var s = new OrbSlosh();
        s.Update(100, 0.4f);
        for (var t = 101; t < 200; t++) s.Update(t, 0.4f);
        Assert.Equal(0f, s.Tilt);
        Assert.Equal(0f, s.Chop);
    }

    [Fact]
    public void Hit_TiltsBothWays_ThenSettles()
    {
        var s = new OrbSlosh();
        s.Update(0, 1f);
        float low = 0f, high = 0f;
        for (var t = 1; t <= 60; t++)
        {
            s.Update(t, 0.8f);
            low = Math.Min(low, s.Tilt);
            high = Math.Max(high, s.Tilt);
        }
        Assert.True(high > 0.1f && low < -0.05f, $"{low}~{high}");
        for (var t = 61; t <= 360; t++) s.Update(t, 0.8f);
        Assert.InRange(s.Tilt, -0.005f, 0.005f);
        Assert.InRange(s.Chop, 0f, 0.002f);
    }

    [Fact]
    public void RepeatedHits_StayInsideTheGlass()
    {
        var s = new OrbSlosh();
        s.Update(0, 1f);
        for (var t = 1; t <= 600; t++)
        {
            s.Update(t, 1f - t / 6 * 0.0099f);
            Assert.InRange(s.Tilt, -OrbSlosh.MaxTilt, OrbSlosh.MaxTilt);
            Assert.InRange(s.Chop, 0f, OrbSlosh.MaxChop);
        }
    }

    [Fact]
    public void SlowDrainAndRefill_DoNotShake()
    {
        var s = new OrbSlosh();
        s.Update(0, 1f);
        for (var t = 1; t <= 200; t++) s.Update(t, 1f - t * 0.002f);
        for (var t = 201; t <= 260; t++) s.Update(t, 0.6f + (t - 200) * 0.005f);
        Assert.Equal(0f, s.Tilt);
        Assert.Equal(0f, s.Chop);
    }

    [Fact]
    public void PausedTick_HoldsStill_AndNewStage_Resets()
    {
        var s = new OrbSlosh();
        s.Update(10, 1f);
        s.Update(11, 0.7f);
        var (tilt, chop) = (s.Tilt, s.Chop);
        Assert.NotEqual(0f, tilt);
        s.Update(11, 0.2f);
        Assert.Equal((tilt, chop), (s.Tilt, s.Chop));
        s.Update(0, 0.2f);
        Assert.Equal((0f, 0f), (s.Tilt, s.Chop));
    }
}
