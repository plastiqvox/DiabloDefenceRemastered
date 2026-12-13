using DiabloDefenceRemastered.Core.Data.Loading;
using DiabloDefenceRemastered.Core.Modules;
using DiabloDefenceRemastered.Core.Sim.Autoplay;
using DiabloDefenceRemastered.Core.Sim.Weapons;
using DiabloDefenceRemastered.Tests.Combat;
using DiabloDefenceRemastered.Tests.Data;
using DiabloDefenceRemastered.Tests.Heroes;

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
    public void Teleport_StrikesPathAndLandingOnce_WithoutSpendingDash()
    {
        var t = Setup("teleport", 1);
        t.World.Presentation.Enabled = true;
        t.Hero.Stamina = 34f;
        var start = t.Hero.Pos;
        var path = Target(t, 65);
        var both = Target(t, 165);
        var landing = Target(t, 200, 55);
        var outside = Target(t, 65, 80);
        t.HoldSpells();
        t.Step();
        Assert.Equal(start + Vector2.UnitX * 200f, t.Hero.Pos);
        Assert.Equal(t.Hero.Pos, t.Hero.PrevPos);
        Assert.Equal(30f, t.Hero.Stamina);
        Assert.Equal(70f, t.Hero.Mana);
        var spell = t.Hero.Weapons[0].Def!;
        var stats = WeaponStats.Resolve(spell, 1, t.Hero.Stats, FirePatterns.Of(spell));
        Assert.Equal(90f, stats.Damage);
        Assert.Equal(stats.Cooldown, t.Hero.Weapons[0].Cooldown);
        Assert.Equal(0f, t.Hero.DashTime);
        Assert.Equal(0, t.World.RunStats.Blinks);
        Assert.Equal(["fx_hero_teleport", "fx_hero_teleport_arrive"],
            t.World.Presentation.Effects.AsSpan().ToArray().Where(f => f.Def.Procedural == "teleport").Select(f => f.Def.Id));
        // 번개 피해량은 매번 달라지므로 타격 신호 수와 대상별 체력을 함께 본다.
        Assert.Equal(3, t.World.Presentation.Cues.AsSpan().ToArray().Count(c => c.Kind == CueKind.EnemyHit));
        foreach (var e in new[] { path, both, landing }) Assert.True(e.Hp < e.MaxHp);
        t.Step();
        Assert.Equal(start + Vector2.UnitX * 200f, t.Hero.Pos);
        Assert.Equal(outside.MaxHp, outside.Hp);
    }

    [Fact]
    public void Teleport_StopsBeforeWall_AndDoesNotShockThroughIt()
    {
        var t = Setup("teleport");
        var start = t.Hero.Pos;
        t.World.Nav = new ThinWallNav(t.World.Nav, start.X + 100f, 12f, false);
        t.Hero.Facing = -Vector2.UnitX;
        t.World.Command = new PlayerCommand(Vector2.UnitX, CommandButtons.Spell1);
        var near = Target(t, 55);
        var behind = Target(t, 130);
        t.Step();
        Assert.InRange(t.Hero.Pos.X - start.X, 16f, 100f - t.Hero.Radius);
        Assert.True(near.Hp < near.MaxHp);
        Assert.Equal(behind.MaxHp, behind.Hp);
    }

    [Fact]
    public void Teleport_BlockedAtStart_DoesNotSpendOrDelayRegen()
    {
        var t = Setup("teleport");
        t.World.Nav = new WallXNav(t.World.Nav, t.Hero.Pos.X + t.Hero.Radius + 8f);
        var start = t.Hero.Pos;
        t.Hero.Stamina = 60f;
        t.HoldSpells();
        t.Step(3);
        Assert.Equal(start, t.Hero.Pos);
        Assert.Equal(60f, t.Hero.Stamina);
        Assert.Equal(100f, t.Hero.Mana);
        Assert.Equal(0f, t.Hero.StaminaDelay);
        Assert.True(t.Hero.ManaIdle > 0f);
        Assert.Equal(0f, t.Hero.Weapons[0].Cooldown);
    }

    [Theory]
    [InlineData(100f, 97f)]
    [InlineData(31f, 30f)]
    [InlineData(30f, 30f)]
    [InlineData(12f, 12f)]
    public void Inferno_UsesStaminaOnlyOnce_ReservesOneDash(float before, float expected)
    {
        var t = Setup("inferno");
        t.Hero.Stamina = before;
        t.HoldSpells();
        t.Step(10);
        Assert.Equal(0, t.Hero.ChannelSlot);
        Assert.Equal(expected, t.Hero.Stamina);
        Assert.True(t.Hero.Mana < 95f);
    }

    [Fact]
    public void NoTarget_RefundsOnlyWhatWasPaid_AndOnlyOnce()
    {
        var t = Setup("bone_spirit");
        t.Hero.Stamina = 32f;
        t.HoldSpells();
        t.Step();
        Assert.Equal(30f, t.Hero.Stamina);
        Assert.Equal(2f, t.Hero.SpellStaminaPaid);
        t.World.Command = default;
        t.Step(35);
        Assert.Equal(0f, t.Hero.SpellStaminaPaid);
        Assert.Equal(32f, t.Hero.Stamina);
        Assert.Equal(0f, t.Hero.Weapons[0].Cooldown);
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

    [Fact]
    public void IceBlast_ClearsInterveningEnemyAndBurstsAfterBounce()
    {
        var t = Setup("ice_blast");
        var underFlight = Target(t, 90);
        var landing = Target(t, 240);
        var edge = Target(t, 240, 53);
        t.Hero.TargetId = landing.Id;
        t.Hero.TargetLocked = true;
        t.HoldSpells();
        t.Step(44); // 0.3초 시전 뒤 첫 착지를 지난 시점
        var lob = Assert.Single(t.World.Projectiles.Items.ToArray());
        Assert.Equal(MotionKind.IceLob, lob.Motion);
        Assert.InRange(lob.Age / lob.Duration, 0.7f, 0.99f);
        Assert.Equal(landing.MaxHp, landing.Hp);
        Assert.Equal(underFlight.MaxHp, underFlight.Hp);
        for (var i = 0; i < 10 && landing.Hp == landing.MaxHp; i++) t.Step();
        Assert.InRange(landing.FrozenTime, 1.45f, 1.5f);
        Assert.Equal(edge.MaxHp, edge.Hp);
        t.Step(8);
        Assert.Equal(65, landing.MaxHp - landing.Hp);
        Assert.Equal(26, edge.MaxHp - edge.Hp);
        Assert.Equal(0f, edge.FrozenTime);
    }

    [Fact]
    public void GlacialSpike_SpikesReachOuterTargetsLaterAndStopAtWalls()
    {
        var t = Setup("glacial_spike");
        var center = Target(t, 120);
        var edge = Target(t, 120, 56);
        var blocked = Target(t, 180);
        t.World.Nav = new WallNav(t.World.Nav!, t.Hero.Pos.X + 155);
        t.HoldSpells();
        for (var i = 0; i < 50 && center.Hp == center.MaxHp; i++) t.Step();
        Assert.Equal(156, center.MaxHp - center.Hp);
        Assert.Equal(edge.MaxHp, edge.Hp);
        t.Step(16);
        Assert.Equal(156, edge.MaxHp - edge.Hp);
        Assert.Equal(156, center.MaxHp - center.Hp);
        Assert.Equal(blocked.MaxHp, blocked.Hp);
    }

    [Theory]
    [InlineData(1, 26, 10, 36)]
    [InlineData(8, 65, 26, 54)]
    public void IceBlast_FreezesOnlyDirectHitAndSplashesOnce(int level, int damage, int splash, int radius)
    {
        var t = Setup("ice_blast", level);
        var direct = Target(t, 120);
        var near = Target(t, 120, radius - 1);
        var far = Target(t, 120, radius + 30);
        near.ColdStacks = Elements.FreezeStacks - 1;
        near.ColdTime = 3f;
        t.HoldSpells();
        t.Step(50);
        Assert.Equal(damage, direct.MaxHp - direct.Hp);
        Assert.True(direct.FrozenTime > 0);
        Assert.Equal(splash, near.MaxHp - near.Hp);
        Assert.Equal(0f, near.FrozenTime);
        Assert.Equal(Elements.FreezeStacks - 1, near.ColdStacks);
        Assert.Equal(far.MaxHp, far.Hp);
        Assert.Equal(damage + splash, t.World.RunStats.DamageByWeapon[0]);
    }

    [Fact]
    public void IceBlast_SplashDoesNotTriggerBossFreezeBonus()
    {
        var t = Setup("ice_blast");
        var direct = Target(t, 120);
        var boss = Target(t, 120, 50, "skeleton_king");
        t.Hero.TargetId = direct.Id;
        t.Hero.TargetLocked = true;
        t.HoldSpells();
        t.Step(50);
        Assert.Equal(26, boss.MaxHp - boss.Hp);
        Assert.Equal(0, boss.ColdStacks);
    }

    [Theory]
    [InlineData(95, 0)]
    [InlineData(140, 65)]
    public void IceBlast_WallDoesNotTriggerOrTransmitSplash(int wallX, int damage)
    {
        var t = Setup("ice_blast");
        var direct = Target(t, 120);
        var behind = Target(t, 160);
        t.World.Nav = new WallNav(t.World.Nav!, t.Hero.Pos.X + wallX);
        t.HoldSpells();
        t.Step(50);
        Assert.Equal(damage, direct.MaxHp - direct.Hp);
        Assert.Equal(behind.MaxHp, behind.Hp);
    }

    [Theory]
    [InlineData(1, 65, 76)]
    [InlineData(8, 156, 116)]
    public void GlacialSpike_FreezesWholeGroupAtFullDamage(int level, int damage, int radius)
    {
        var t = Setup("glacial_spike", level);
        var direct = Target(t, 120);
        var near = Target(t, 120, radius * 0.5f - 1);
        var far = Target(t, 120, radius * 0.5f + 24);
        var side = Target(t, 120 + radius - 1);
        var outside = Target(t, 120 + radius + 24);
        t.HoldSpells();
        t.Step(55);
        Assert.Equal(damage, direct.MaxHp - direct.Hp);
        Assert.Equal(damage, near.MaxHp - near.Hp);
        Assert.Equal(damage, side.MaxHp - side.Hp);
        Assert.Equal(outside.MaxHp, outside.Hp);
        Assert.True(direct.FrozenTime > 0 && near.FrozenTime > 0);
        Assert.Equal(far.MaxHp, far.Hp);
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
