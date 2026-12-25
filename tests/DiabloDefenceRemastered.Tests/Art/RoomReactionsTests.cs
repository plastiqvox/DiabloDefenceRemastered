using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim;

namespace DiabloDefenceRemastered.Tests.Art;

public class RoomReactionsTests
{
    [Fact]
    public void Blast_TransientFissureKeepsGustWithoutPermanentChips()
    {
        var room = new RoomReactions();
        room.Blast(Vector2.Zero, 90, 0, fracture: false);
        Assert.Empty(room.Chips);
        Assert.True(room.Gust(new Vector2(78, 0), 0.19f).X > 0);
    }

    [Fact]
    public void Blast_PropagatesOutwardThenSettles()
    {
        var room = new RoomReactions();
        room.Blast(Vector2.Zero, 56, 0);
        var right = new Vector2(78, 0);
        Assert.Equal(Vector2.Zero, room.Gust(right, 0.08f));
        Assert.True(room.Gust(right, 0.19f).X > 0);
        Assert.Equal(-room.Gust(right, 0.19f), room.Gust(-right, 0.19f));
        Assert.Equal(room.Gust(right, 0.19f).X, room.Gust(new Vector2(0, 39), 0.19f).Y);
        Assert.Equal(Vector2.Zero, room.Gust(new Vector2(420, 0), 0.65f));
        Assert.Equal(Vector2.Zero, room.Gust(right, 1.4f));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OppositeElements_ReactInEitherOrder(bool fireFirst)
    {
        var room = new RoomReactions();
        room.ContactAt(Vector2.Zero, 30, 0, fireFirst);
        room.ContactAt(new Vector2(40, 0), 30, 0.1f, !fireFirst);
        var plume = Assert.Single(room.Steam, p => p.Kind == RoomReactions.Kind.MixedSteam);
        Assert.Equal(new Vector2(20, 0), plume.Pos);
        room.Advance(8 * World.TicksPerSecond);
        room.ContactAt(Vector2.Zero, 30, 8, !fireFirst);
        Assert.DoesNotContain(room.Steam, p => p.Kind == RoomReactions.Kind.MixedSteam);
    }

    [Fact]
    public void Footfalls_UseTravelDistanceAndSkipTeleport()
    {
        var room = new RoomReactions();
        var id = BloodFootprints.HeroKey;
        room.Walk(id, Vector2.Zero, new Vector2(110, 0), 1);
        room.Walk(id, new Vector2(110, 0), new Vector2(122, 0), 2);
        room.Walk(id, new Vector2(110, 0), new Vector2(122, 0), 2);
        Assert.Empty(room.Steps);
        room.Walk(id, new Vector2(130, 0), new Vector2(133, 0), 6);
        room.Walk(id, new Vector2(153, 0), new Vector2(156, 0), 12);
        Assert.Equal(2, room.Steps.Count);
        Assert.True(room.Steps[0].Pos.Y * room.Steps[1].Pos.Y < 0);
    }

    [Fact]
    public void Footfalls_VaryRippleSizeWithoutChangingDirection()
    {
        var room = new RoomReactions();
        var id = BloodFootprints.HeroKey;
        for (var tick = 1; tick <= 12; tick++)
            room.Walk(id, Vector2.UnitX * (23 * (tick - 1)), Vector2.UnitX * (23 * tick), tick);

        Assert.Equal(12, room.Steps.Count);
        Assert.All(room.Steps, s => Assert.InRange(s.Radius, 23f, 35f));
        Assert.True(room.Steps.Select(s => (int)s.Radius).Distinct().Count() > 1);
        Assert.All(room.Steps, s => Assert.Equal(0.5f, s.Seed)); // 밑창 방향은 진행 방향과 같다.
    }

    [Fact]
    public void Marks_MergeAndStayBoundedUntilRoomChange()
    {
        var room = new RoomReactions();
        room.Blast(Vector2.Zero, 54, 0);
        room.Blast(new Vector2(5, 2), 58, 0.7f);
        Assert.Single(room.Chips);
        room.Arc(Vector2.Zero, 0);
        room.Arc(new Vector2(10, 0), 0.04f);
        Assert.Single(room.Sparks);
        for (var i = 1; i <= 100; i++)
        {
            var pos = new Vector2(48 * i, 0);
            room.Arc(pos, 1);
            room.Blast(pos, 60, 1);
        }
        Assert.Equal(32, room.Sparks.Count);
        Assert.Equal(36, room.Chips.Count);
        room.Advance(30 * World.TicksPerSecond);
        Assert.Empty(room.Sparks);
        Assert.Equal(36, room.Chips.Count);
        room.ContactAt(Vector2.Zero, 30, 30, true);
        room.Blast(Vector2.Zero, 35, 30);
        Assert.True(room.HasGust);
        room.Clear();
        Assert.False(room.HasGust);
        Assert.False(room.HasWaterEffects);
        Assert.Empty(room.Chips);
    }
}
