using DiabloDefenceRemastered.Core.Art;

namespace DiabloDefenceRemastered.Tests.Art;

public class CorpsePaceTests
{
    /// <summary>함께 죽은 무리는 똑같이 맞아 꺾이고, 그 뒤 바닥에 닿는 때만 조금씩 갈린다.</summary>
    [Fact]
    public void Pack_IsStruckTogetherAndLandsApart()
    {
        const float fall = .9f;
        var paces = Enumerable.Range(100, 40).Select(i => CorpsePace.Of((uint)i)).ToArray();
        Assert.All(paces, p => Assert.InRange(p, 1f - CorpsePace.Spread, 1f + CorpsePace.Spread));
        Assert.All(paces, p => Assert.Equal(.2f, CorpsePace.At(.2f, fall, p)));
        var ends = paces.Select(p => CorpsePace.End(fall, p)).ToArray();
        Assert.All(ends, e => Assert.InRange(e, .75f, 1.1f));
        Assert.True(ends.Max() - ends.Min() > .15f);
        foreach (var p in paces)
        {
            Assert.Equal(fall, CorpsePace.At(CorpsePace.End(fall, p), fall, p), 4);
            for (float t = 0f; t < 1.4f; t += .02f) Assert.True(CorpsePace.At(t + .02f, fall, p) > CorpsePace.At(t, fall, p));
        }
        Assert.Equal(.5f, CorpsePace.At(.5f, fall, 1f), 5);
        Assert.Equal(CorpsePace.Of(7), CorpsePace.Of(7));
    }
}
