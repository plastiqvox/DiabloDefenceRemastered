using DiabloDefenceRemastered.Core.Art;
using static DiabloDefenceRemastered.Tests.Heroes.BlinkKit;

namespace DiabloDefenceRemastered.Tests.Art;

public class HeroActionTests
{
    [Fact]
    public void ActionSheet_IsSharedAndOnlyLoadedDuringPlay()
    {
        var defs = RealArtDefs.Defs;
        var sprite = defs.Sprites.Get(HeroAction.Sprite);
        Assert.Equal(HeroAction.Count, sprite.Frames);
        Assert.Equal(8, sprite.Directions);
        Assert.DoesNotContain(ActPreload.MenuSprites(defs), u => u.Sprite == sprite);
        Assert.Contains(ActPreload.Sprites(defs, null, null), u => u.Sprite == sprite);
    }

    [Fact]
    public void StartAndBrake_DoNotAddTravelOrDelayInput()
    {
        var t = World();
        var h = t.Hero;
        HeroResponse? At(int age) => h.Footwork.Sample(h.Anim.Clip, h.Facing, h.Footwork.Tick + age);
        Assert.Null(At(0));
        float start = h.Pos.X;
        t.AppTick(new PlayerCommand(Vector2.UnitX, CommandButtons.Sprint));
        Assert.True(h.Pos.X > start);
        Assert.Equal(HeroAction.Launch, At(0)?.Frame);
        Assert.Null(At(5));
        float stop = h.Pos.X;
        t.AppTick();
        Assert.Equal(stop, h.Pos.X);
        Assert.Equal(HeroAction.Brake, At(0)?.Frame);
        Assert.Equal(HeroAction.Settle, At(4)?.Frame);
        Assert.Null(At(7));
        t.AppTick(Walk(-Vector2.UnitX));
        Assert.True(h.Pos.X < stop);
        Assert.Null(At(0));
    }

    [Fact]
    public void Reversing_TurnsThroughAdjacentColumnsButMovesImmediately()
    {
        for (int i = 0; i < 8; i++)
        {
            var t = World();
            var h = t.Hero;
            var dir = FacingMath.FromColumn(i, 8);
            t.AppTick(Walk(dir));
            var p = h.Pos;
            t.AppTick(Walk(-dir));
            Assert.True(Vector2.Dot(h.Pos - p, dir) < 0);
            var turn = h.Footwork;
            int previous = i;
            for (int age = 0; age < 8; age += 2)
            {
                var pose = turn.Sample(ClipKind.Walk, -dir, turn.Tick + age);
                Assert.NotNull(pose);
                int col = FacingMath.ToColumn(pose.Value.Facing, 8);
                Assert.True((col - previous + 8) % 8 is 1 or 7);
                previous = col;
            }
            Assert.Equal((i + 4) % 8, previous);
            Assert.Null(turn.Sample(ClipKind.Walk, -dir, turn.Tick + 8));
            Assert.Null(turn.Sample(ClipKind.Dash, -dir, turn.Tick));
        }
    }

    [Theory]
    [InlineData("firebolt", HeroAction.Fire)]
    [InlineData("ice_bolt", HeroAction.Cold)]
    [InlineData("blizzard", HeroAction.Cold)]
    [InlineData("lightning", HeroAction.Lightning)]
    [InlineData("charged_bolt", HeroAction.Lightning)]
    public void Cast_UsesElementAndKeepsReleaseAndRecoil(string id, int first)
    {
        var spell = RealArtDefs.Defs.Weapons.Get(id);
        var h = new Hero { CastAnimSpell = spell, SpellCastTotal = .15f, SpellCast = .15f };
        int? At(int f, HeroResponse? response = null) =>
            HeroAction.Sample(h, spell.CastClip, f, Vector2.UnitX, 0, response)?.Frame;
        Assert.Equal(first, At(2));
        h.SpellCast = .10f;
        Assert.Equal(first, At(3));
        h.SpellCast = .04f;
        Assert.Equal(first + 1, At(9));
        h.SpellCast = 0;
        Assert.Equal(first + 2, At(10));
        Assert.Equal(first + 3, At(12));
        Assert.Equal(first + 3, At(0, new(HeroResponse.Retract, Vector2.UnitX)));
        Assert.Null(At(12, new(HeroResponse.Recoil, Vector2.UnitX)));
        Assert.Null(At(12, new(HeroResponse.Rise, Vector2.UnitX)));
        h.ChannelSlot = 0;
        Assert.Null(At(10));
    }

    [Fact]
    public void LongCast_KeepsChargeLoopUntilElementWindup()
    {
        var spell = RealArtDefs.Defs.Weapons.Get("blizzard");
        var h = new Hero { CastAnimSpell = spell, SpellCastTotal = 1f, SpellCast = .5f };
        HeroResponse? At() => HeroAction.Sample(h, spell.CastClip, 6, Vector2.UnitY, 0, null);
        Assert.Null(At());
        h.SpellCast = .24f;
        Assert.Equal(HeroAction.Cold, At()?.Frame);
        h.SpellCast = .12f;
        Assert.Equal(HeroAction.Cold + 1, At()?.Frame);
    }
}
