using DiabloDefenceRemastered.Core.Art;

namespace DiabloDefenceRemastered.Tests.Art;

/// <summary>이셀라의 화살이 활 쥔 손에서 나가 판정 경로로 내려앉는지 본다. 손의 자리는 IsellaBodyTests 가 본다.</summary>
public sealed class IsellaBowTests
{
    [Fact]
    public void Arrow_starts_at_the_hand_and_settles_on_its_path()
    {
        Vector2 offset = new(14, -40), dir = Vector2.UnitX;
        const float reach = 400f;
        Assert.Equal(offset, IsellaBow.Settle(offset, dir, 0f, reach, out _));
        float last = offset.Length();
        for (float travel = 20f; travel <= reach; travel += 20f)
        {
            var left = IsellaBow.Settle(offset, dir, travel, reach, out var heading);
            Assert.True(left.Length() < last, $"{travel}px");
            Assert.InRange(heading.X, .95f, 1f);    // 휘어 보이지 않게 경로와 거의 나란하다
            last = left.Length();
        }
        Assert.Equal(Vector2.Zero, IsellaBow.Settle(offset, dir, reach + 50f, reach, out var level));
        Assert.Equal(dir, level);
    }
}
