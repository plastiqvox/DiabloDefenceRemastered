using DiabloDefenceRemastered.Core.Art;
using static DiabloDefenceRemastered.Tests.Heroes.BlinkKit;

namespace DiabloDefenceRemastered.Tests.Art;

public class HeroResponseTests
{
    [Fact]
    public void Atlas_OnlyNeededInPlay()
    {
        var defs = RealArtDefs.Defs;
        var sprite = defs.Sprites.Get(HeroResponse.Sprite);
        Assert.Equal(HeroResponse.Count, sprite.Frames);
        Assert.Equal(8, sprite.Directions);
        Assert.DoesNotContain(ActPreload.MenuSprites(defs), u => u.Sprite == sprite);
        Assert.Contains(ActPreload.Sprites(defs, null, null), u => u.Sprite == sprite);
    }

    [Theory]
    [InlineData(0, 0, 0)]   // 남쪽을 보다 남쪽으로 밀리면 앞으로
    [InlineData(0, 1, 1)]   // 서쪽은 남쪽을 보는 몸의 오른쪽
    [InlineData(0, 2, 2)]
    [InlineData(0, 3, 3)]
    [InlineData(2, 1, 0)]   // 서쪽을 보다 서쪽으로
    [InlineData(4, 1, 3)]   // 등을 보일 때의 서쪽은 왼쪽
    [InlineData(6, 0, 1)]
    [InlineData(7, 0, 0)]   // 비스듬히 볼 때는 가까운 앞이나 뒤로 친다
    [InlineData(5, 0, 2)]
    public void Hit_SideAsSeenFromTheBody(int dir, int push, int body)
    {
        for (int step = 0; step < HeroResponse.Steps; step++)
            Assert.Equal(HeroResponse.Recoil + body * HeroResponse.Steps + step, HeroResponse.OnBody(HeroResponse.Recoil + push * HeroResponse.Steps + step, dir));
        for (int frame = 1; frame < HeroResponse.Recoil; frame++) Assert.Equal(frame, HeroResponse.OnBody(frame, dir));
    }

    [Theory]
    [InlineData(ClipKind.Walk, 1)]
    [InlineData(ClipKind.Run, 5)]
    public void Release_HoldThenRecoverWithoutDelayingTheStride(ClipKind clip, int first)
    {
        var h = new Hero { Facing = Vector2.UnitX, CastReleaseTick = 10, CastAnimSpell = RealArtDefs.Defs.Weapons.Get("firebolt") };
        h.Anim.Play(clip, true);
        HeroResponse? At(float tick) => HeroResponse.Sample(h, tick, -Vector2.UnitX);
        Assert.Null(At(14.7f));
        for (int i = 0; i < 4; i++) Assert.Equal(first + i, At(15 + 2*i)?.Frame);
        Assert.Equal(-Vector2.UnitX, At(15)?.Facing);
        Assert.Equal(Vector2.UnitX, At(21)?.Facing);
        Assert.Null(At(23));
        Assert.Equal(clip, h.Anim.Clip);
        Assert.Equal(0f, h.Anim.Time);
        h.SpellCast = .1f;
        Assert.Null(At(17));
    }

    [Theory]
    [InlineData(0, 22)]
    [InlineData(1, 26)]
    [InlineData(2, 30)]
    [InlineData(3, 34)]
    public void OnlyDamagingHitsCauseRecoil(int side, int first)
    {
        var t = World();
        var h = t.Hero;
        var dir = FacingMath.FromColumn(side, 4);
        t.World.Damage.ToHero(EntityId.None, 10f, dir, 0);
        t.AppTick();
        int tick = h.RecoilTick;
        Assert.True(tick >= 0);
        Assert.Equal(first, HeroResponse.Sample(h, tick, default)?.Frame);
        Assert.Equal(first + 3, HeroResponse.Sample(h, tick + 7, default)?.Frame);
        Assert.Null(HeroResponse.Sample(h, tick + 8, default));
        t.World.Damage.ToHero(EntityId.None, 10f, -dir, 0);
        t.AppTick();
        Assert.Equal(tick, h.RecoilTick);
        h.Dead = true;
        Assert.Null(HeroResponse.Sample(h, tick + 3, default));
        h.Reset();
        Assert.Equal(-1, h.RecoilTick);
        Assert.Equal(-1, h.LandingTick);
    }

    [Theory]
    [InlineData(DamageFlags.Burn)]
    [InlineData(DamageFlags.Poison)]
    [InlineData(DamageFlags.NoDamage)]
    public void TicksAndPushes_DoNotStartRecoil(DamageFlags flag)
    {
        var t = World();
        t.World.Damage.ToHero(EntityId.None, 10f, Vector2.UnitX, 0, flag);
        t.AppTick();
        Assert.Equal(-1, t.Hero.RecoilTick);
    }

    [Fact]
    public void NewCastsAndDashesTakePriorityOverRecoil()
    {
        var h = new Hero { RecoilTick = 10, RecoilDir = Vector2.UnitY, RecoilFacing = Vector2.UnitX };
        h.Anim.Play(ClipKind.CastMagic, false);
        h.SpellCast = .2f;
        Assert.Null(HeroResponse.Sample(h, 11, default));
        h.SpellCast = 0;
        h.ChannelSlot = 0;
        Assert.Null(HeroResponse.Sample(h, 12, default));
        h.ChannelSlot = -1;
        h.Anim.Play(ClipKind.Dash, false);
        h.DashTime = .3f;
        Assert.Null(HeroResponse.Sample(h, 13, default));
    }

    [Fact]
    public void TouchdownAndRise_AllowImmediateMovement()
    {
        var t = World();
        var h = t.Hero;
        t.AppTick(Blink(Vector2.UnitX));
        for (int i = 1; i < 18; i++) t.AppTick();
        Assert.Equal(HeroResponse.Touchdown, HeroResponse.Sample(h, t.World.Tick, default)?.Frame);
        var x = h.Pos.X;
        t.AppTick(Walk(-Vector2.UnitX));
        Assert.True(h.Pos.X < x);
        Assert.Equal(0, h.BlinkInvulnTime);
        Assert.True(h.LandingTick >= 0);
        Assert.Equal(HeroResponse.Rise + HeroResponse.Steps, HeroResponse.Sample(h, h.LandingTick, default)?.Frame);
        Assert.Null(HeroResponse.Sample(h, h.LandingTick + 8, default));
    }
}
