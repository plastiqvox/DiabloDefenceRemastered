using DiabloDefenceRemastered.UI;

namespace DiabloDefenceRemastered.Tests.Art;

public class CombatLayoutTests
{
    [Fact]
    public void Guide_TracksTheSlotAndKeepsTheBeltClear()
    {
        var row = new Vector2(480, 446);
        var cast = RoadHintLayout.Center(row, new RectF(391, 446, 431, 486), 84, false);
        Assert.Equal(new Vector2(411, 421), cast);
        Assert.Equal(new Vector2(480, 421), RoadHintLayout.Center(row, null, 90, false));
        var heal = RoadHintLayout.Center(row, new RectF(168, 490, 196, 518), 80, true);
        var mana = RoadHintLayout.Center(row, new RectF(202, 490, 230, 518), 80, true);
        Assert.Equal(168f, heal.X - 80 - 54);
        Assert.Equal(34f, mana.X - heal.X);
        Assert.True(heal.Y + 16 < 444);
    }

    [Fact]
    public void Room_KeepsTextLegibleAndWaitsBeforeRestoringTheStrip()
    {
        var fade = new CombatFade();
        Assert.Equal((1f, 1f), fade.Room(1f, 0));
        var first = fade.Room(0f, 1);
        Assert.InRange(first.Strip, .8f, .99f);
        var covered = fade.Room(0f, 8);
        Assert.Equal((.65f, .22f), covered);
        Assert.Equal(covered, fade.Room(1f, 14));
        Assert.Equal(covered, fade.Room(0f, 15));
        Assert.Equal(covered, fade.Room(1f, 33));
        Assert.InRange(fade.Room(1f, 45).Strip, .6f, .62f);
        Assert.Equal((1f, 1f), fade.Room(1f, 57));
    }

    [Fact]
    public void Plate_BriefObstructionsDoNotMoveItToADistantOpening()
    {
        var motion = new PlateMotion();
        Assert.Equal(-90f, motion.Step(0, false, -90, 9));
        for (var tick = 1; tick <= 60; tick++)
        {
            var blocked = tick % 6 != 0;
            Assert.Equal(-90f, motion.Step(tick, blocked, blocked ? -200 : -90, 9));
        }
    }

    [Fact]
    public void Plate_CompletesTheSlideBeforeReturningEvenIfTheWayClears()
    {
        var motion = new PlateMotion();
        motion.Step(0, false, -91, 9);
        for (var tick = 1; tick <= 7; tick++)
            Assert.Equal(-91f, motion.Step(tick, true, -180, 9));
        Assert.Equal(-41f, motion.Step(12, false, -91, 9));
        Assert.Equal(-41f, motion.Step(12, false, -91, 9));
        Assert.Equal(9f, motion.Step(17, false, -91, 9));
        Assert.Equal(9f, motion.Step(30, false, -91, 9));
        Assert.Equal(9f, motion.Step(31, false, -91, 9));
        Assert.Equal(-41f, motion.Step(36, false, -91, 9));
        Assert.Equal(-91f, motion.Step(41, false, -91, 9));
    }

    [Fact]
    public void Plate_StartsOnTheFreeSideAndLimitsSameSideDisplacement()
    {
        var motion = new PlateMotion();
        Assert.Equal(9f, motion.Step(250, true, -120, 9));
        Assert.Equal(13f, motion.Step(251, true, -120, 50));
        Assert.Equal(13f, motion.Step(251, true, -120, 50));
        Assert.Equal(9f, motion.Step(252, true, -120, 9));
    }
}
