using DiabloDefenceRemastered.UI;

namespace DiabloDefenceRemastered.Tests.Art;

public class ChoiceShadeTests
{
    /// <summary>창이 바로 이어 뜨면 그 사이에도 거의 그대로 어둡고, 잇는 순간 밝기가 튀지 않는다.</summary>
    [Fact]
    public void NextWindow_KeepsTheScreenDark()
    {
        var shade = new ChoiceShade();
        shade.Cover(100, .6f);
        Assert.Equal(0f, shade.Depth(100));
        Assert.Equal(.6f, shade.Depth(100 + ChoiceShade.Fall));
        shade.Uncover(200);
        for (long t = 200; t <= 203; t++) Assert.InRange(shade.Depth(t), .55f, .6f);
        float before = shade.Depth(203);
        shade.Cover(203, .6f);
        Assert.Equal(before, shade.Depth(203));
        Assert.Equal(.6f, shade.Depth(203 + ChoiceShade.Fall), 4);
    }

    [Fact]
    public void LastWindow_LiftsWithinAQuarterSecond()
    {
        var shade = new ChoiceShade();
        shade.Cover(0, .6f);
        shade.Uncover(60);
        for (long t = 60; t < 60 + ChoiceShade.Lift; t++) Assert.True(shade.Depth(t + 1) < shade.Depth(t));
        Assert.Equal(0f, shade.Depth(60 + ChoiceShade.Lift));
        Assert.True(ChoiceShade.Lift <= 16);
    }
}
