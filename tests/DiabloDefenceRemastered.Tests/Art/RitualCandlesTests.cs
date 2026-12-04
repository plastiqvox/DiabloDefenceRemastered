using DiabloDefenceRemastered.Core.Art;

namespace DiabloDefenceRemastered.Tests.Art;

/// <summary>촛불 주술진 — 켜는 진행 ⅕ 마다 촛불 하나, 다음 심지 달아오름, 촛대 자리(2026-12-04).</summary>
public class RitualCandlesTests
{
    [Theory]
    [InlineData(0f, 0)]
    [InlineData(0.19f, 0)]
    [InlineData(0.2f, 1)]
    [InlineData(0.59f, 2)]
    [InlineData(0.81f, 4)]
    [InlineData(1f, 5)]
    [InlineData(1.5f, 5)]
    [InlineData(-1f, 0)]
    public void Lit_OnePerFifth(float ratio, int lit) => Assert.Equal(lit, RitualCandles.Lit(ratio));

    [Fact]
    public void Ember_RisesWithinSlice_ZeroWhenAllLit()
    {
        Assert.Equal(0f, RitualCandles.Ember(0f), 3);
        Assert.Equal(0.5f, RitualCandles.Ember(0.1f), 3);
        Assert.Equal(0.5f, RitualCandles.Ember(0.5f), 3);
        Assert.Equal(0f, RitualCandles.Ember(1f), 3);
    }

    [Fact]
    public void Seats_FiveOnOuterRing_TopFirstClockwise()
    {
        Assert.Equal(RitualCandles.Count, RitualCandles.Seats.Length);
        foreach (var s in RitualCandles.Seats) Assert.InRange(s.Length(), 0.78f, 0.84f);
        Assert.True(RitualCandles.Seats[0].Y < 0f && MathF.Abs(RitualCandles.Seats[0].X) < 0.05f);   // 맨 위
        Assert.True(RitualCandles.Seats[1].X > 0f);                                                     // 다음은 오른쪽(시계 방향)
    }
}
