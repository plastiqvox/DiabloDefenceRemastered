using DiabloDefenceRemastered.Core.Data.Loading;
using DiabloDefenceRemastered.Core.Modules;
using DiabloDefenceRemastered.Core.Sim.Autoplay;
using DiabloDefenceRemastered.Core.Sim.Weapons;
using DiabloDefenceRemastered.Tests.Combat;
using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Weapons;

public class SpellBalanceTests
{
    private static readonly Lazy<GameDefs> Defs = new(() =>
    {
        var ctx = GameModules.CreateContext();
        var data = DataLoader.Load(RealData.Dir, ctx.Parts, ctx.Validators);
        Assert.False(data.HasErrors, string.Join("\n", data.Errors));
        return data.Defs;
    });

    private static TestWorld Setup(string spell, int level = 8)
    {
        var t = CombatKit.World(Defs.Value);
        CombatKit.ClearWeapons(t.World);
        CombatKit.SetWeapon(t.World, 0, spell, level);
        t.Hero.Facing = Vector2.UnitX;
        return t;
    }

    private static Enemy Target(TestWorld t, float x, float y = 0, string id = "skeleton")
    {
        var def = Defs.Value.Enemies.Get(id) with { Armor = 0, Resist = null, Speed = 0f };
        var e = t.AddEnemy(def, t.Hero.Pos + new Vector2(x, y));
        e.Hp = e.MaxHp = 10000;
        return e;
    }

    [Fact]
    public void Fireball_OverlapIsDiscountedPerTargetAndCast()
    {
        var t = Setup("fireball");
        var e = Target(t, 120);
        t.HoldSpells();
        t.Step(80);
        Assert.Equal(285 + 23 + 23, e.MaxHp - e.Hp);
        t.Step(120);
        Assert.Equal(2 * (285 + 23 + 23), e.MaxHp - e.Hp);
    }

    [Fact]
    public void Fireball_ExtraShotsPreferOtherTargetsAndDealFullFirstHits()
    {
        var t = Setup("fireball");
        var enemies = new[] { Target(t, 160), Target(t, 0, 120), Target(t, 0, -120) };
        t.Hero.TargetId = enemies[0].Id;
        t.Hero.TargetLocked = true;
        t.HoldSpells();
        t.Step(80);
        Assert.All(enemies, e => Assert.Equal(285f, e.MaxHp - e.Hp));
    }

    [Fact]
    public void Inferno_FractionsStayWithEachVictim()
    {
        var t = Setup("inferno", 1);
        var a = Target(t, 120);
        var b = Target(t, 130);
        for (var i = 0; i < 5; i++)
        {
            t.World.Damage.ToEnemy(a.Id, 2.2f, 0f, 0f, 0);
            if (i == 1) t.World.Damage.ToEnemy(b.Id, 2.2f, 0f, 0f, 0);
        }
        t.Step();
        Assert.Equal(11f, a.MaxHp - a.Hp);
        Assert.Equal(2f, b.MaxHp - b.Hp);
        b.Reset();
        Assert.Equal(0f, b.StreamRemainder);
    }

    [Fact]
    public void Autoplay_InfernoUsesRangeAndOnlyChecksUpfrontCostAtStart()
    {
        var t = Setup("inferno");
        var policy = new AutoplayPolicy(AutoplayVisit.None);
        var e = Target(t, 230);
        t.Hero.TargetId = e.Id;
        bool Held() => (policy.Next(t.World).Buttons & CommandButtons.Spell1) != 0;
        Assert.False(Held());
        e.Pos = t.Hero.Pos + new Vector2(120, 0);
        Assert.True(Held());
        t.Hero.Mana = 6;
        t.World.Command = policy.Next(t.World);
        t.Step();
        Assert.Equal(0, t.Hero.ChannelSlot);
        Assert.True(Held());
    }

    [Fact]
    public void Inferno_EmptyManaWaitsForRecoveryThenResumes()
    {
        var t = Setup("inferno");
        t.Hero.Mana = 5;
        t.HoldSpells();
        t.Step(2);
        Assert.Equal(-1, t.Hero.ChannelSlot);
        Assert.Equal(2.4f, t.Hero.Weapons[0].Cooldown);
        t.Step(72);
        Assert.Equal(0.5f, WeaponsSystem.CooldownRatio(t.World, 0), 2);
        Assert.Equal(1, t.World.Combat.KeyCasts);
        t.Step(80);
        Assert.Equal(0, t.Hero.ChannelSlot);
        Assert.Equal(2, t.World.Combat.KeyCasts);
        t.World.Command = default;
        t.Step();
        Assert.InRange(t.Hero.Weapons[0].Cooldown, 0.2f, 0.25f);
    }

    [Theory]
    [InlineData("skeleton_king")]
    [InlineData("rotfeast")]
    public void Cold_BossBonusOnlyOnFreezeHitAndNeverDoubleCounts(string id)
    {
        var t = Setup("blizzard");
        var boss = Target(t, 120, id: id);
        void Hit()
        {
            t.World.Damage.ToEnemy(boss.Id, 100f, 0f, 0f, 0);
            t.Step();
        }
        Hit();
        Hit();
        Assert.Equal(200f, boss.MaxHp - boss.Hp);
        Hit();
        Assert.Equal(320f, boss.MaxHp - boss.Hp);
        CombatKit.SetWeapon(t.World, 0, "ice_blast", 1);
        for (var i = 0; i < 4; i++) Hit();
        Assert.Equal(800f, boss.MaxHp - boss.Hp);
        Assert.False(boss.Stunned);
        Assert.Equal(0f, boss.FrozenTime);
    }

    [Theory]
    [InlineData(0, 380)]
    [InlineData(50, 100)]
    [InlineData(160, 160)]
    public void FrozenOrb_BurstDistanceIsFixedAtLaunch(int distance, int expected)
    {
        var t = Setup("frozen_orb");
        if (distance > 0) Target(t, distance);
        t.HoldSpells();
        t.Step(55);
        var p = Assert.Single(t.World.Projectiles.Items.ToArray());
        Assert.Equal("pj_frozen_orb", p.Def.Id);
        Assert.Equal((float)expected, p.RangeLeft, 2);
    }
}
