using DiabloDefenceRemastered.Core.Art;

namespace DiabloDefenceRemastered.Tests.Art;

/// <summary>몸을 덮는 불과 연기를 걷는 자리.</summary>
public class ClearingTests
{
    [Fact]
    public void OnlyEnemiesStandingInFrontAndClose_VeilTheHero()
    {
        var hero = new Vector2(400f, 300f);
        Assert.True(Clearing.Veils(hero, hero + new Vector2(20f, 30f)));
        Assert.False(Clearing.Veils(hero, hero + new Vector2(20f, -30f)));   // 뒤에 선 적
        Assert.False(Clearing.Veils(hero, hero + new Vector2(140f, 30f)));   // 옆으로 비켜 선 적
        Assert.False(Clearing.Veils(hero, hero + new Vector2(0f, 200f)));    // 키가 닿지 않는 적
    }

    private static readonly Vector2 Foot = new(400f, 300f);

    [Fact]
    public void Hero_ClearsHeadAndShoulders_LeavesFeetAndDistance()
    {
        var c = Clearing.Hero(Foot, alive: true);
        Assert.Equal(1f - Clearing.HeroAmount, c.Keep(Foot - new Vector2(0f, 55f)), 3);   // 머리와 어깨
        Assert.True(c.Keep(Foot) > .95f);                                                 // 발밑 예고는 그대로
        Assert.Equal(1f, c.Keep(Foot + new Vector2(80f, -55f)), 3);
        Assert.InRange(c.Keep(Foot + new Vector2(34f, -55f)), .6f, .95f);                 // 둘레는 서서히 돌아온다
    }

    [Fact]
    public void Hero_Dead_ClearsNothing() => Assert.Equal(1f, Clearing.Hero(Foot, alive: false).Keep(Foot - new Vector2(0f, 55f)));
}
