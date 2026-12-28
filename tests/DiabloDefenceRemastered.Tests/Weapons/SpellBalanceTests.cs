using DiabloDefenceRemastered.Core.Audio;
using DiabloDefenceRemastered.Core.Data.Loading;
using DiabloDefenceRemastered.Core.Modules;
using DiabloDefenceRemastered.Core.Sim.Autoplay;
using DiabloDefenceRemastered.Core.Sim.Enemies;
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
        Assert.Equal(98f, stats.Damage);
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
        Assert.Equal(270 + 22 + 22, e.MaxHp - e.Hp);
        t.Step(150);
        Assert.Equal(2 * (270 + 22 + 22), e.MaxHp - e.Hp);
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
        Assert.All(enemies, e => Assert.Equal(270f, e.MaxHp - e.Hp));
    }

    [Fact]
    public void Inferno_PlaysHurtOnlyOnContactPerVictimAndRearmsAfterAGap()
    {
        var t = Setup("inferno", 1);
        var w = t.World;
        w.Presentation.Enabled = true;
        CombatKit.SetWeapon(w, 1, "firebolt", 1);
        var a = Target(t, 120, id: "zombie");
        var b = Target(t, 130, id: "zombie");

        int Hit(Enemy target, sbyte slot = 0)
        {
            w.Presentation.Clear();
            float hp = target.Hp;
            w.Damage.ToEnemy(target.Id, 2f, 0f, 0f, slot);
            t.Step();
            Assert.True(target.Hp < hp);
            return w.Presentation.Cues.AsSpan().ToArray().Count(c => c.Kind == CueKind.EnemyHit && c.Source == target.Id);
        }

        Assert.Equal(1, Hit(a));
        for (int i = 0; i < 60; i++) Assert.Equal(0, Hit(a));
        Assert.Equal(1, Hit(b));
        Assert.Equal(1, Hit(a, 1));
        Assert.Equal(0, Hit(a));
        t.Step(28);
        Assert.Equal(1, Hit(a));
        a.Reset();
        Assert.Equal(0, a.StreamHitSoundReadyTick);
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
    public void Autoplay_SecuresStarterVolleyThenInvestsInAHigherCircle()
    {
        var t = Setup("firebolt", 2);
        var policy = new AutoplayPolicy(AutoplayVisit.None);
        policy.Next(t.World);
        LevelUpCard Card(CardKind kind, string id) => new(kind, id, id, null, 0, 1, []);
        var starter = Card(CardKind.WeaponUpgrade, "firebolt");
        var blast = Card(CardKind.NewWeapon, "ice_blast");
        Assert.Equal(0, policy.PickCard(new LevelUpOffer(2, [starter, blast], 0)));
        t.Hero.Weapons[0].Level = 3;
        Assert.Equal(1, policy.PickCard(new LevelUpOffer(2, [starter, blast], 0)));
        var fireball = Card(CardKind.NewWeapon, "fireball");
        Assert.Equal(1, policy.PickCard(new LevelUpOffer(3, [blast, fireball], 0)));
        CombatKit.SetWeapon(t.World, 1, "lightning", 1);
        var upgrade = Card(CardKind.WeaponUpgrade, "lightning");
        Assert.Equal(2, policy.PickCard(new LevelUpOffer(3, [starter, blast, upgrade], 0)));
        Assert.Equal(0, policy.PickCard(new LevelUpOffer(4, [upgrade, fireball], 0)));
    }

    [Fact]
    public void Autoplay_UsesOneReadySpellAndSavesManaOnlyAtSafeDistance()
    {
        var t = Setup("firebolt");
        CombatKit.SetWeapon(t.World, 1, "nova", 1);
        var policy = new AutoplayPolicy(AutoplayVisit.None);
        var e = Target(t, 350);
        t.Hero.TargetId = e.Id;
        CommandButtons Spell() => policy.Next(t.World).Buttons & (CommandButtons.Spell1 | CommandButtons.Spell2);
        Assert.Equal(CommandButtons.Spell1, Spell());
        e.Pos = t.Hero.Pos + new Vector2(150, 0);
        Assert.Equal(CommandButtons.Spell2, Spell());
        t.Hero.Weapons[1].Cooldown = 1f;
        Assert.Equal(CommandButtons.Spell1, Spell());
        t.Hero.Weapons[1].Cooldown = 0f;
        t.Hero.Mana = 10;
        Assert.Equal(CommandButtons.None, Spell());
        e.Pos = t.Hero.Pos + new Vector2(65, 0);
        Assert.Equal(CommandButtons.Spell1, Spell());
        e.Pos = t.Hero.Pos + new Vector2(150, 0);
        t.Hero.Stats[StatKey.ManaRegen] = 0;
        Assert.Equal(CommandButtons.Spell1, Spell());
    }

    [Fact]
    public void Autoplay_ActiveHydraDoesNotBlockOtherSpells()
    {
        var t = Setup("firebolt");
        CombatKit.SetWeapon(t.World, 1, "hydra", 1);
        var policy = new AutoplayPolicy(AutoplayVisit.None);
        t.Hero.TargetId = Target(t, 150).Id;
        Assert.True(policy.Next(t.World).Buttons.HasFlag(CommandButtons.Spell2));
        t.Hero.Weapons[1].Pattern.Active = true;
        Assert.True(policy.Next(t.World).Buttons.HasFlag(CommandButtons.Spell1));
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
        CombatKit.SetWeapon(t.World, 1, "fireball", 1);
        t.Hero.Mana = 100;
        Assert.True(Held());
    }

    [Fact]
    public void Inferno_ReserveDiscountsStartButNotChannelDrain()
    {
        var t = Setup("inferno");
        t.World.Combat.Mods[(int)StatKey.ManaReserve] = 3f;
        t.World.Combat.StatsDirty = true;
        t.Step(WeaponStats.ReserveDelay);
        t.Hero.ManaIdle = 0f;   // 자연 회복과 비축 할인을 분리한다.
        t.Hero.Mana = 2f;
        t.HoldSpells();
        t.Step();
        Assert.Equal(0, t.Hero.ChannelSlot);
        Assert.Equal(0f, t.Hero.Mana);
        t.Step();
        Assert.Equal(-1, t.Hero.ChannelSlot);
        Assert.Equal(0, t.Hero.ReserveTicks);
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
    [InlineData("ice_bolt", "snd_d2_icebolt", "snd_cold_bolt_hit", "snd_cold_bolt_release")]
    [InlineData("ice_blast", "snd_cold_blast_throw", "snd_cold_blast_break", "snd_cold_blast_bounce")]
    [InlineData("frost_nova", "snd_frost_nova_ring", "snd_cold_nova_hit", null)]
    [InlineData("glacial_spike", "snd_cold_spike_lance", "snd_cold_spike_rise", null)]
    [InlineData("frozen_orb", "snd_d2_frozen_orb", "snd_cold_orb_burst", "snd_cold_orb_swirl")]
    public void ColdSpell_SoundsFollowOneCast(string spell, string cast, string hit, string? middle)
    {
        var t = Setup(spell);
        var target = Target(t, 180);
        t.Hero.TargetId = target.Id;
        t.Hero.TargetLocked = true;
        var buffer = t.World.Presentation;
        buffer.Enabled = true;
        var router = new SoundRouter(Defs.Value);
        var sounds = new List<string>();
        t.HoldSpells();
        for (var i = 0; i < 200; i++)
        {
            buffer.Clear();
            t.Step();
            foreach (var cue in buffer.Cues.AsSpan())
            {
                if (cue.Kind == CueKind.WeaponFired) t.World.Command = default;
                if (router.TryCue(cue, t.World, out var request)) sounds.Add(request.Def.Id);
            }
            foreach (var fx in buffer.Effects.AsSpan())
                if (router.TryEffect(fx, out var impact)) sounds.Add(impact.Def.Id);
        }
        Assert.Single(sounds, sound => sound == cast);
        Assert.True(sounds.IndexOf(hit) > sounds.IndexOf(cast), string.Join(", ", sounds));
        if (spell == "ice_bolt")
        {
            Assert.Equal(5, sounds.Count(sound => sound == middle));
            Assert.Single(sounds, sound => sound == "snd_cold_lock");
        }
        if (spell == "frozen_orb")
        {
            Assert.Single(sounds, sound => sound == hit);
            Assert.DoesNotContain(middle, sounds.Skip(sounds.IndexOf(hit)));
        }
        if (middle is null) return;
        Assert.InRange(sounds.IndexOf(middle), sounds.IndexOf(cast) + 1, sounds.IndexOf(hit) - 1);
        if (spell == "ice_blast") Assert.Single(sounds, sound => sound == middle);
    }

    [Fact]
    public void FreezeSound_SkipsEnemiesKilledBeforePlayback()
    {
        var t = Setup("frost_nova");
        var enemy = Target(t, 60);
        var router = new SoundRouter(Defs.Value);
        var cue = new CueEvent(t.World.Tick, CueKind.EnemyFrozen, enemy.Pos, enemy.Def, enemy.Id);
        Assert.True(router.TryCue(cue, t.World, out var sound));
        Assert.Equal("snd_cold_lock", sound.Def.Id);
        enemy.Dead = true;
        Assert.False(router.TryCue(cue, t.World, out _));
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
        Assert.Equal(84, landing.MaxHp - landing.Hp);
        Assert.Equal(34, edge.MaxHp - edge.Hp);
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
        Assert.Equal(198, center.MaxHp - center.Hp);
        Assert.Equal(edge.MaxHp, edge.Hp);
        t.Step(16);
        Assert.Equal(198, edge.MaxHp - edge.Hp);
        Assert.Equal(198, center.MaxHp - center.Hp);
        Assert.Equal(blocked.MaxHp, blocked.Hp);
    }

    [Theory]
    [InlineData(1, 29, 12, 36)]
    [InlineData(8, 84, 34, 54)]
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
        Assert.Equal(34, boss.MaxHp - boss.Hp);
        Assert.Equal(0, boss.ColdStacks);
    }

    [Theory]
    [InlineData(95, 0)]
    [InlineData(140, 84)]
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
    [InlineData(1, 72, 76)]
    [InlineData(8, 198, 116)]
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
    [InlineData(1, 2)]
    [InlineData(2, 2)]
    [InlineData(3, 3)]
    [InlineData(4, 3)]
    [InlineData(5, 4)]
    [InlineData(6, 4)]
    [InlineData(7, 5)]
    [InlineData(8, 5)]
    public void IceBolt_SummonsBoltsAndReleasesOneEverySixTicks(int level, int count)
    {
        var t = Setup("ice_bolt", level);
        t.HoldSpells();
        t.Step(13);
        t.World.Command = default;
        var bolts = t.World.Projectiles.Items.ToArray();
        Assert.Equal(count, bolts.Length);
        Assert.Equal(94f, t.Hero.Mana);
        t.Step(59);
        Assert.All(bolts, p => Assert.Equal(MotionKind.HoverBolt, p.Motion));
        Assert.Equal(count, bolts.Select(p => p.Pos.X).Distinct().Count());
        Assert.Equal(0f, t.Hero.SpellCast);
        for (int i = 0; i < count; i++)
        {
            t.Step();
            Assert.Equal(MotionKind.Straight, bolts[i].Motion);
            t.Step(5);
            Assert.Equal(count - i - 1, bolts.Count(p => p.Motion == MotionKind.HoverBolt));
        }
    }

    [Fact]
    public void Autoplay_IceBoltDoesNotForceOrCycleTargetLock()
    {
        var t = Setup("ice_bolt", 1);
        var policy = new AutoplayPolicy(AutoplayVisit.None);
        t.Hero.TargetId = Target(t, -110).Id;
        var first = policy.Next(t.World).Buttons;
        Assert.True(first.HasFlag(CommandButtons.Spell1));
        Assert.False(first.HasFlag(CommandButtons.TargetNext));
        t.Hero.TargetLocked = true;
        Assert.False(policy.Next(t.World).Buttons.HasFlag(CommandButtons.TargetNext));
    }

    [Fact]
    public void IceBolt_UsesSoftTargetEvenWhenFacingAway()
    {
        var t = Setup("ice_bolt", 1);
        var behind = Target(t, -55);
        var front = Target(t, 130);
        t.HoldSpells();
        t.Step(30);
        t.World.Command = default;
        var bolts = t.World.Projectiles.Items.ToArray();
        Assert.Equal(-Vector2.UnitX, t.Hero.Facing);
        t.Hero.Facing = Vector2.UnitX;
        t.Step(43);
        Assert.False(t.Hero.TargetLocked);
        Assert.Equal(behind.Id, t.Hero.TargetId);
        Assert.All(bolts, p => Assert.Equal(-Vector2.UnitX * p.Speed, p.Vel));
        t.Step(25);
        Assert.Equal(28f, behind.MaxHp - behind.Hp);
        Assert.Equal(front.MaxHp, front.Hp);
    }

    [Fact]
    public void IceBolt_LostLockRetargetsOnlyWaitingBolts_ThenFallsBackToFacing()
    {
        var t = Setup("ice_bolt", 3);
        var locked = Target(t, 0, -175);
        var nearby = Target(t, -65);
        t.Hero.TargetId = locked.Id;
        t.Hero.TargetLocked = true;
        t.HoldSpells();
        t.Step(13);
        t.World.Command = default;
        t.Step(60);
        var bolts = t.World.Projectiles.Items.ToArray();
        Assert.Equal(3, bolts.Length);
        Assert.All(bolts, p => Assert.Equal(-Vector2.UnitY * p.Speed, p.Vel));
        locked.Removed = true;
        t.Hero.Facing = Vector2.UnitX;
        t.Step(6);
        Assert.False(t.Hero.TargetLocked);
        Assert.Equal(nearby.Id, t.Hero.TargetId);
        Assert.Equal(-Vector2.UnitX * bolts[2].Speed, bolts[2].Vel);
        nearby.Removed = true;
        t.Step(6);
        Assert.Equal(EntityId.None, t.Hero.TargetId);
        Assert.Equal(Vector2.UnitX, t.Hero.Facing);
        Assert.All(bolts, p => Assert.Equal(MotionKind.Straight, p.Motion));
        Assert.Equal(-Vector2.UnitY * bolts[0].Speed, bolts[0].Vel);
        Assert.Equal(-Vector2.UnitX * bolts[1].Speed, bolts[1].Vel);
        Assert.Equal(Vector2.UnitX * bolts[2].Speed, bolts[2].Vel);
    }

    [Fact]
    public void IceBolt_FollowsMovementWithoutHitting_AndAimsAgainOnRelease()
    {
        var t = Setup("ice_bolt", 1);
        var crossed = Target(t, 60);
        t.HoldSpells();
        t.Step(30);
        t.World.Command = default;
        t.PlaceHero(t.Hero.Pos + Vector2.UnitX * 128f);
        var front = Target(t, 120);
        var rear = Target(t, 170);
        t.Hero.TargetId = front.Id;
        t.Hero.TargetLocked = true;
        t.Step(35);
        Assert.Equal(crossed.MaxHp, crossed.Hp);
        Assert.All(t.World.Projectiles.Items.ToArray(), p =>
        {
            Assert.Equal(480f, p.RangeLeft);
            Assert.Equal(t.Hero.Pos.X + p.BoltOffset, p.Pos.X);
        });
        t.Step(8);
        t.Hero.TargetId = crossed.Id;
        t.Step(25);
        Assert.Equal(14f, front.MaxHp - front.Hp);
        Assert.Equal(14f, crossed.MaxHp - crossed.Hp);
        Assert.Equal(rear.MaxHp, rear.Hp);
    }

    [Fact]
    public void IceBolt_LevelThreePiercesAndFreezesOnThirdBolt()
    {
        var t = Setup("ice_bolt", 3);
        var front = Target(t, 100);
        var back = Target(t, 155);
        t.HoldSpells();
        t.Step(105);
        foreach (var e in new[] { front, back })
        {
            Assert.Equal(3 * 16f, e.MaxHp - e.Hp);
            Assert.True(e.FrozenTime > 0f);
        }
    }

    [Fact]
    public void IceBolt_CannotFormOrFireThroughAWall()
    {
        var t = Setup("ice_bolt");
        t.World.Nav = new WallXNav(t.World.Nav, t.Hero.Pos.X + 10f);
        var behind = Target(t, 90);
        t.HoldSpells();
        t.Step(63);
        Assert.All(t.World.Projectiles.Items.ToArray(), p => Assert.True(p.Pos.X < t.Hero.Pos.X + 10f));
        t.Step(50);
        Assert.Equal(behind.MaxHp, behind.Hp);
    }

    [Fact]
    public void FrostNova_FreezesOnFirstRing_AndOnlyBonusesBossDamage()
    {
        // 빙결 표시와 실제 기절이 함께 풀리는지 보려면 적의 상태 시간도 진행해야 한다.
        var t = CombatKit.World(Defs.Value, configure: b => b.WithSystem(SimPhase.EnemyThink, new EnemyThinkSystem()));
        t.World.Options = t.World.Options with { FreezeAi = true };
        CombatKit.ClearWeapons(t.World);
        CombatKit.SetWeapon(t.World, 0, "frost_nova", 1);
        var normal = Target(t, 100);
        var boss = Target(t, -100, id: "skeleton_king");
        t.HoldSpells();
        t.Step(55);
        Assert.Equal(35, normal.MaxHp - normal.Hp);
        Assert.InRange(normal.FrozenTime, 0.4f, 0.8f);
        Assert.Equal(42, boss.MaxHp - boss.Hp);
        Assert.False(boss.Stunned);
        Assert.Equal(0f, boss.FrozenTime);
        t.Step(60);
        Assert.True(normal.FrozenTime <= 0f);
        Assert.False(normal.Stunned);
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
        t.Step((int)MathF.Round(t.Hero.Weapons[0].Def!.CastTime * World.TicksPerSecond) + 1);   // 시전이 끝나 쏜 틱
        var p = Assert.Single(t.World.Projectiles.Items.ToArray());
        Assert.Equal("pj_frozen_orb", p.Def.Id);
        Assert.Equal((float)expected, p.RangeLeft, 2);
    }
}
