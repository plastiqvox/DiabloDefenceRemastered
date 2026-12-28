using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Defs;
using DiabloDefenceRemastered.Core.Sim;

namespace DiabloDefenceRemastered.Tests.Art;

public class FireWallSpanTests
{
    private static Hazard Pool(Vector2 pos, int tick = 10, sbyte slot = 0) => new()
    {
        Pos = pos, Radius = 24f, Effect = new EffectDef { Id = FireWallSpan.EffectId },
        SpawnTick = tick, WeaponSlot = slot, TimeLeft = 3f,
    };

    [Theory]
    [InlineData(3, 1, 0)]
    [InlineData(3, 0, 1)]
    [InlineData(3, -1, -1)]
    [InlineData(7, 1, -1)]
    [InlineData(7, 0, -1)]
    public void OneCastHasOneSpanAtAnyAngle(int count, int x, int y)
    {
        var step = Vector2.Normalize(new Vector2(x, y)) * (24f * 1.6f);
        var pools = Enumerable.Range(0, count).Select(i => Pool(i * step)).ToArray();
        List<FireWallSpan> walls = [];
        FireWallSpan.Collect(pools, 60, 0f, walls);
        var wall = Assert.Single(walls);
        Assert.Equal(Vector2.Zero, wall.Start);
        Assert.Equal((count - 1) * step, wall.End);
        Assert.Equal(1f, wall.Fade);
        Assert.Equal(1f, wall.Rise);
    }

    [Fact]
    public void GapsAndSeparateCastsStaySeparate()
    {
        var step = new Vector2(38.4f, 0f);
        Hazard[] pools = [Pool(Vector2.Zero), Pool(step), Pool(step * 2), Pool(step * 3, tick: 11), Pool(step * 4, tick: 11, slot: 1)];
        pools[1].Removed = true;
        List<FireWallSpan> walls = [];
        FireWallSpan.Collect(pools, 60, 0f, walls);
        Assert.Equal(4, walls.Count);
        Assert.All(walls, wall => Assert.Equal(wall.Start, wall.End));

        // 삭제된 칸이 저장소에서 빠진 뒤에도 빈 구간을 건너지 않는다.
        FireWallSpan.Collect([pools[0], pools[2]], 61, 0f, walls);
        Assert.Equal(2, walls.Count);
    }

    [Fact]
    public void WallRisesFullThenSettlesLowUntilItDies()
    {
        Hazard[] pools = [Pool(Vector2.Zero)];
        pools[0].TimeLeft = 5f;
        List<FireWallSpan> walls = [];
        float Rise(int tick)
        {
            FireWallSpan.Collect(pools, tick, 0f, walls);
            return Assert.Single(walls).Rise;
        }
        Assert.Equal(1f, Rise(32), 3);
        Assert.Equal(1f, Rise(70), 3);
        for (int tick = 71; tick <= 130; tick++) Assert.InRange(Rise(tick - 1) - Rise(tick), 0f, 0.012f);   // 튀지 않고 가라앉는다
        Assert.Equal(FireWallSpan.Settled, Rise(130), 3);
        Assert.Equal(FireWallSpan.Settled, Rise(260), 3);
    }

    [Fact]
    public void FadeFollowsLifetimeWithoutChangingDamagePools()
    {
        Hazard[] pools = [Pool(Vector2.Zero)];
        List<FireWallSpan> walls = [];
        FireWallSpan.Collect(pools, 10, 0.5f, walls);
        var start = Assert.Single(walls);
        Assert.InRange(start.Rise, 0.01f, 0.5f);
        pools[0].TimeLeft = 0.225f;
        FireWallSpan.Collect(pools, 60, 0f, walls);
        var end = Assert.Single(walls);
        Assert.Equal(start.Seed, end.Seed);
        Assert.Equal(0.5f, end.Fade);
        Assert.Equal(0.225f, pools[0].TimeLeft);
        pools[0].TimeLeft = 0f;
        FireWallSpan.Collect(pools, 61, 0f, walls);
        Assert.Empty(walls);
    }
}
