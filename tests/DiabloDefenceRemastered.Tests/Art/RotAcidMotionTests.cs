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

    [Theory]
    [InlineData(2f, 0.16f)] // 용암 위에 독액이 새로 떨어짐
    [InlineData(0.52f, 3f)] // 먼저 깔린 독늪에 운석이 떨어짐
    public void IgnitionIsInsideBothPoolsAndDoesNotRestart(float lavaAge, float acidAge)
    {
        var acid = new Hazard { Radius = 32, Age = acidAge, Effect = new EffectDef { Id = RotAcidMotion.PoolId } };
        var lava = new Hazard { Pos = new Vector2(36, 48), Radius = 45, Age = lavaAge, Effect = new EffectDef { Id = RotAcidMotion.LavaId } };
        Assert.True(RotAcidMotion.TryIgnition(acid, lava, 0, out var point, out var age));
        Assert.InRange(age, 0f, 0.1f);
        Assert.True(Vector2.Distance(point, acid.Pos) < acid.Radius);
        Assert.True(Vector2.Distance(point, lava.Pos) < lava.Radius);
        acid.Age += 1f;
        lava.Age += 1f;
        Assert.False(RotAcidMotion.TryIgnition(acid, lava, 0, out _, out _));
    }

    [Theory]
    [InlineData("fx_fire_wall", 0f, 0.6f)]
    [InlineData(RotAcidMotion.LavaId, 78f, 0.6f)]
    [InlineData(RotAcidMotion.LavaId, 0f, 0.1f)]
    public void OnlyOpenOverlappingLavaIgnites(string id, float distance, float age)
    {
        var acid = new Hazard { Radius = 32, Age = 1f, Effect = new EffectDef { Id = RotAcidMotion.PoolId } };
        var other = new Hazard { Radius = 45, Age = age, Pos = new Vector2(distance, 0), Effect = new EffectDef { Id = id } };
        Assert.False(RotAcidMotion.TryIgnition(acid, other, 0, out _, out _));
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
