using System.Diagnostics;
using DiabloDefenceRemastered.Core.Dev;

namespace DiabloDefenceRemastered.Tests.Dev;

public class FpsCounterTests
{
    [Fact]
    public void Sample_CountsDrawIntervalsAndUsesActualElapsedTime()
    {
        var fps = new FpsCounter();
        var second = Stopwatch.Frequency;
        for (var i = 0; i < 30; i++)
            Assert.Equal("FPS --", fps.Sample(i * second / 60));
        Assert.Equal("FPS 60", fps.Sample(second / 2));
        Assert.Equal("FPS 60", fps.Sample(second * 3 / 4));
        Assert.Equal("FPS 2", fps.Sample(second * 3 / 2));
    }
}
