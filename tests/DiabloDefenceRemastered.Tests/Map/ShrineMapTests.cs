using DiabloDefenceRemastered.Core.Nav;
using DiabloDefenceRemastered.Core.Sim.Movement;
using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Map;

/// <summary>
/// 절벽 위 제사장(<c>isle</c>). 미리보기의 걷기는 벽을 무시하므로 막힌 칸이 길을 끊어도 화면에서는 드러나지 않는다.
/// 층참 밑의 벽감을 막던 원이 같은 칸 위의 나선 계단까지 끊은 적이 있다(2026-12-27).
/// </summary>
public sealed class ShrineMapTests
{
    private static TestWorld Build()
    {
        var modules = new ModuleContext();
        new NavModule().Register(modules);
        return new TestWorldBuilder().WithDefs(RealData.World(RealData.Map("isle")).World.Defs).WithModules(modules).Build();
    }

    [Theory]
    [InlineData(5f, .92f, 1.60f)]
    [InlineData(53f, 1.60f, 2.72f)]
    [InlineData(101f, 2.72f, 3.80f)]
    [InlineData(150f, 3.80f, 4.92f)]
    [InlineData(197f, 4.92f, 5.60f)]
    public void Stairs_SlowOnlyAlongTheClimb(float angle, float low, float high)
    {
        float a = (angle - 212f) * MathF.PI / 180f;
        var radial = new Vector2(MathF.Cos(a), MathF.Sin(a));
        var step = ShrineStairs.At(radial * 12.55f);
        Assert.InRange(step.Height, low, high);
        var up = new Vector2(-radial.Y, .5f * radial.X);
        Assert.Equal(.90f, step.Speed(up), 4);
        Assert.Equal(.95f, step.Speed(-up), 4);
        Assert.Equal(1f, step.Speed(radial * new Vector2(1f, .5f)), 4);
    }

    [Fact]
    public void StairPace_UsesTheSameIntentAsWalking_AndEndsOnTheLanding()
    {
        var w = Build().World;
        var iso = w.Arena!.Iso;
        var hero = w.Hero;
        var control = new DiabloDefenceRemastered.Core.Sim.Heroes.HeroControlSystem();
        var center = new Vector2(32f * iso.N, iso.H + 16f * iso.N);
        hero.Pos = center + new Vector2(4.65f * 32f * MathF.Sqrt(2f), 0f);
        w.Command = new PlayerCommand(Vector2.UnitX, CommandButtons.None);
        control.Tick(w);
        Assert.Equal(.9f, hero.Intent.SpeedMul, 4);
        Assert.Equal(.92f / 3f, ShrineStairs.At(ShrineStairs.Floor(iso, hero.Pos)).Height, 4);
        hero.Pos = Anchor(w, "door");
        control.Tick(w);
        Assert.Equal(1f, hero.Intent.SpeedMul);
        hero.Pos = Anchor(w, "altar");
        control.Tick(w);
        Assert.Equal(1f, hero.Intent.SpeedMul);
    }

    private static Vector2 Anchor(World w, string name) => w.Arena!.Iso.ToWorld(w.Map!.AnchorsTile[name]);

    /// <summary>다리에서 나선 계단을 올라 탑의 문 앞까지, 벽에 부딪히며 실제로 걷는다. 지나는 길에 비석 열둘과 문이 모두 손 닿는 거리에 든다.</summary>
    [Fact]
    public void Hero_WalksUpTheSpiralToTheDoor_PastEveryStone()
    {
        var t = Build();
        var w = t.World;
        var hero = t.Hero;
        var left = Enumerable.Range(1, 12).Select(i => $"stone_{i}").Append("door").ToHashSet();
        var stops = Enumerable.Range(1, 99).Select(i => $"walk_{i}").TakeWhile(w.Map!.AnchorsTile.ContainsKey).Append("door").ToArray();
        foreach (var stop in stops)
        {
            var goal = Anchor(w, stop);
            for (var i = 0; i < 600 && Vector2.Distance(hero.Pos, goal) > 24f; i++)
            {
                hero.MoveSpeed = 66f;
                hero.Intent = MoveIntent.SeekPoint(goal);
                t.Step();
                left.RemoveWhere(name => Vector2.Distance(hero.Pos, Anchor(w, name)) < 80f);
            }
            Assert.True(Vector2.Distance(hero.Pos, goal) <= 24f, $"{stop} 에 닿지 못했다: {hero.Pos} → {goal}");
        }
        Assert.Empty(left);
    }
}
