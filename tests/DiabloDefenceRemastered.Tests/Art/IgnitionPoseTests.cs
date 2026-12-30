using DiabloDefenceRemastered.Core.Art;

namespace DiabloDefenceRemastered.Tests.Art;

public class IgnitionPoseTests
{
    /// <summary>웅크렸다가 평소보다 크게 펴진다. 달려오는 자세와 크기만으로 갈린다.</summary>
    [Fact]
    public void Body_HunchesThenSwellsBeyondRunningSize()
    {
        var (wide, high) = IgnitionPose.Shape(0f);
        Assert.Equal((1f, 1f), (wide, high));
        var low = IgnitionPose.Shape(IgnitionPose.Low);
        Assert.InRange(low.High, .72f, .82f);
        Assert.True(low.Wide > 1.08f);
        var tall = IgnitionPose.Shape(IgnitionPose.Tall);
        Assert.InRange(tall.High, 1.05f, 1.15f);
        Assert.True(IgnitionPose.Shape(1f).Wide > tall.Wide + .1f);
    }

    /// <summary>몸이 검을 때는 빛나지 않고, 뼈가 달아오르는 것은 뒤쪽뿐이라 앞 절반은 자세가 그대로 읽힌다.</summary>
    [Fact]
    public void CharAndHeat_DoNotOverlap()
    {
        Assert.Equal(1f, IgnitionPose.Char(IgnitionPose.Low), 3);
        for (float t = 0f; t <= .5f; t += .05f) Assert.True(IgnitionPose.Heat(t) < .05f);
        Assert.Equal((0f, 1f), (IgnitionPose.Char(1f), IgnitionPose.Heat(1f)));
        for (int i = 0; i <= 36; i++) Assert.True(IgnitionPose.Char(i / 36f) * IgnitionPose.Heat(i / 36f) < .05f);
    }

    /// <summary>한 틱 사이에 몸이 튀지 않는다. 떨림은 웅크린 뒤에만 생긴다.</summary>
    [Fact]
    public void Shape_MovesSmoothly()
    {
        for (int i = 1; i <= 36; i++)
        {
            var (a, b) = (IgnitionPose.Shape((i - 1) / 36f), IgnitionPose.Shape(i / 36f));
            Assert.True(MathF.Abs(a.High - b.High) < .045f && MathF.Abs(a.Wide - b.Wide) < .045f);
        }
        Assert.Equal(0f, IgnitionPose.Shake(IgnitionPose.Low, 0));
        Assert.True(MathF.Abs(IgnitionPose.Shake(1f, 0)) > 2f);
    }
}
