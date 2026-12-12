using DiabloDefenceRemastered.Core.Art;

namespace DiabloDefenceRemastered.Tests.Art;

public class HydraPoseTests
{
    [Theory]
    [InlineData(0, 1, -34)]
    [InlineData(1, -11, -32)]
    [InlineData(2, -12, -33)]
    [InlineData(3, -10, -40)]
    [InlineData(4, 0, -51)]
    [InlineData(5, 10, -40)]
    [InlineData(6, 12, -33)]
    [InlineData(7, 11, -32)]
    public void BoltStartsAtTheFirstAttackFrameMouth(int column, int x, int y)
    {
        var direction = FacingMath.FromColumn(column, 8);
        var expected = new Vector2(x, y) * HydraPose.Scale;
        Assert.Equal(expected, HydraPose.BoltOffset(direction * 460f, 0f));
        Assert.Equal(HydraPose.Mouth(direction), HydraPose.BoltOffset(direction * 460f, 0f));
    }

    [Fact]
    public void AllDirectionsReachTheSameFlightHeight()
    {
        for (var i = 0; i < 8; i++)
        {
            var offset = HydraPose.BoltOffset(FacingMath.FromColumn(i, 8) * 460f, 0.45f);
            Assert.Equal(new Vector2(0f, -23f * HydraPose.Projection), offset);
        }
    }

    [Fact]
    public void EmergesBeforeFirstShotAndCoolsBeforeNextShot()
    {
        Assert.Equal(0f, HydraPose.Visibility(0f, 8f));
        Assert.Equal(1f, HydraPose.Visibility(0.3f, 7.7f));
        Assert.Equal(0f, HydraPose.Visibility(8f, 0f));
        Assert.Equal(1f, HydraPose.Flash(0f));
        Assert.Equal(0f, HydraPose.Flash(0.5f));
    }
}
