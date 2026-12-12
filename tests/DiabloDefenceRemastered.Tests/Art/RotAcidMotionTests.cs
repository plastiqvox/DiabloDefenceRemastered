using DiabloDefenceRemastered.Core.Art;

namespace DiabloDefenceRemastered.Tests.Art;

public class RotAcidMotionTests
{
    [Theory]
    [InlineData(40f)]
    [InlineData(150f)]
    [InlineData(360f)]
    public void GlobLandsAtTheEndOfItsOwnRange(float range)
    {
        Assert.Equal(50f, RotAcidMotion.Height(0f, range));
        for (var i = 1; i < 60; i++)
        {
            var distance = range * i / 60f;
            Assert.InRange(RotAcidMotion.Height(distance, range - distance), 0.01f, 57f);
        }
        Assert.Equal(0f, RotAcidMotion.Height(range, 0f));
    }

    [Fact]
    public void ShorterGlobIsLowerAtTheSameDistance()
    {
        Assert.True(RotAcidMotion.Height(60f, 10f) < RotAcidMotion.Height(60f, 70f));
        Assert.Equal(0f, RotAcidMotion.Height(0f, 0f));
    }

    [Fact]
    public void LiquidSpreadsBeforeNextDamageTick()
    {
        Assert.Equal(0f, RotAcidMotion.Spread(0f, 0f));
        Assert.True(RotAcidMotion.Spread(0.12f, 0f) > RotAcidMotion.Spread(0.12f, 1f));
        Assert.Equal(1f, RotAcidMotion.Spread(0.42f, 1f));
        Assert.Equal(1f, RotAcidMotion.Spread(5f, 0.5f));
    }
}
