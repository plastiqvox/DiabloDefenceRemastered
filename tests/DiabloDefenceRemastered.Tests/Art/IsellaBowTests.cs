using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using DiabloDefenceRemastered.Tests.Enemies;
using DiabloDefenceRemastered.Tests.Sim;

namespace DiabloDefenceRemastered.Tests.Art;

/// <summary>이셀라의 화살이 활 쥔 손에서 나가 판정 경로로 내려앉는지 본다.</summary>
public sealed class IsellaBowTests
{
    [Theory]
    [InlineData(1, .5f)]
    [InlineData(1, 0)]
    [InlineData(1, -.5f)]
    public void Mirrored_directions_mirror_the_hand(float x, float y)
    {
        var archer = Archer();
        foreach (var lance in new[] { false, true })
        {
            var left = IsellaBow.Hand(archer, Vector2.Normalize(new(-x, y)), lance);
            var right = IsellaBow.Hand(archer, Vector2.Normalize(new(x, y)), lance);
            Assert.True(left.X < 0 && right.X > 0, $"{left} / {right}");
            Assert.Equal(-left.X, right.X, 3);
            Assert.Equal(left.Y, right.Y, 3);
        }
    }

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

    [Fact]
    public void Leap_begins_and_ends_on_the_ground()
    {
        Assert.Equal(0f, IsellaBow.Jump(0f), 3);
        Assert.Equal(30f, IsellaBow.Jump(RetreatShot.Duration / 2f), 3);
        Assert.Equal(0f, IsellaBow.Jump(RetreatShot.Duration), 3);
    }

    private static Enemy Archer()
    {
        var t = Wp4Defs.World(Wp4Data.Defs);
        return Wp4Defs.Spawn(t, "blackash", t.Hero.Pos + Vector2.UnitX * 250, source: SpawnSource.Miniboss);
    }
}
