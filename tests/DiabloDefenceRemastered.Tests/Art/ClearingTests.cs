using DiabloDefenceRemastered.Core.Art;

namespace DiabloDefenceRemastered.Tests.Art;

/// <summary>몸을 덮는 불과 연기를 걷는 자리와 때.</summary>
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

    [Fact]
    public void Fallen_KeepsTheKillingFlash_ThenClears_ThenReturns()
    {
        float Keep(float age) => Clearing.Fallen(Foot, 90f, age).Keep(Foot - new Vector2(0f, 27f));
        Assert.Equal(1f, Keep(-1f));
        Assert.Equal(1f, Keep(Clearing.FallStart), 3);
        Assert.True(Keep(Clearing.FallClear) < .1f);
        Assert.True(Keep(Clearing.FallKeep) < .1f);
        Assert.Equal(1f, Keep(Clearing.FallEnd), 3);
    }

    [Fact]
    public void Fallen_NumbersLeave_BeforeLabelsArrive()
    {
        Assert.Equal(1f, Clearing.NumberAlpha(-1f));
        Assert.Equal(0f, Clearing.NumberAlpha(Clearing.NumberTicks));
        Assert.Equal(0f, Clearing.LabelAlpha(.5f));
        Assert.Equal(0f, Clearing.LabelAlpha(Clearing.LabelStart));
        Assert.Equal(1f, Clearing.LabelAlpha(Clearing.LabelStart + Clearing.LabelFade), 3);
        Assert.Equal(1f, Clearing.LabelAlpha(-1f));                                       // 시간이 되감기면 숨기지 않는다
    }
}
