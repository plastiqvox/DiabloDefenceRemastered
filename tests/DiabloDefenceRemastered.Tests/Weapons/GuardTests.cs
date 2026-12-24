using DiabloDefenceRemastered.Core.Data.Loading;
using DiabloDefenceRemastered.Core.Modules;
using DiabloDefenceRemastered.Core.Sim.Progression;
using DiabloDefenceRemastered.Core.Sim.Weapons;
using DiabloDefenceRemastered.Tests.Combat;
using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Weapons;

/// <summary>
/// 방패(2026-12-24 — 방어 키와 방어 칸, <see cref="HeroGuard"/>): 프로스트 실드는 정해진 횟수까지 피해를 줄이고, 라이트닝 실드는 날아든 적 투사체를 받아쳐 쏜 적에게 되돌린다.
/// </summary>
public class GuardTests
{
    private const string Frost = "frost_shield", Spark = "lightning_shield", Return = "pj_parry_bolt";

    private static readonly Lazy<GameDefs> Defs = new(() =>
    {
        var context = GameModules.CreateContext();
        var data = DataLoader.Load(RealData.Dir, context.Parts, context.Validators);
        Assert.False(data.HasErrors, string.Join("\n", data.Errors));
        return data.Defs;
    });

    private static float Value(string id, string key, int level) => HeroGuard.Value(Defs.Value.Weapons.Get(id), key, level);

    private static TestWorld Setup(string id, int level = 1)
    {
        var t = CombatKit.World(Defs.Value);
        CombatKit.ClearWeapons(t.World);
        CombatKit.SetWeapon(t.World, WeaponSlots.GuardSlot, id, level);
        t.World.Presentation.Enabled = true;
        t.Step();
        return t;
    }

    /// <summary>방어 키를 한 틱 누른다.</summary>
    private static void Press(TestWorld t)
    {
        t.World.Command = new PlayerCommand(Vector2.Zero, CommandButtons.Guard);
        t.Step();
        t.World.Command = default;
    }

    private static Enemy Foe(TestWorld t, float x, float y = 0f, string id = "skeleton")
    {
        var e = t.AddEnemy(Defs.Value.Enemies.Get(id) with { Armor = 0, Resist = null, Speed = 0f, Damage = 0f }, t.Hero.Pos + new Vector2(x, y));
        e.Hp = e.MaxHp = 1e6f;
        return e;
    }

    /// <summary>적 화살 하나. 지워진 탄 객체는 다시 쓰이므로 남았는지는 id 로 본다(<see cref="Alive"/>).</summary>
    private static EntityId Shoot(TestWorld t, Enemy owner, Vector2 from, Vector2 dir, float speed = 300f, int damage = 10)
    {
        return t.World.Spawner.SpawnProjectile(new EnemyProjectileSpawn { Def = Defs.Value.Projectiles.Get("pj_enemy_arrow"), Pos = from, Dir = dir, Damage = damage, Owner = owner.Id, Speed = speed });
    }

    private static bool Alive(TestWorld t, EntityId shot) => t.World.Projectiles.TryGet(shot, out _);

    private static Projectile[] Returned(TestWorld t) => t.World.Projectiles.Items.ToArray().Where(p => !p.Removed && p.Def.Id == Return).ToArray();

    private static Projectile[] Bolts(TestWorld t) => t.World.Projectiles.Items.ToArray().Where(p => !p.Removed && p.Def.Id == "pj_charged_bolt").ToArray();

    /// <summary>한 대 맞고 줄어든 체력(피격 무적은 지운다).</summary>
    private static float Hit(TestWorld t, float amount, DamageFlags flags = DamageFlags.None, DamageCause cause = DamageCause.Body, EntityId from = default)
    {
        t.Hero.InvulnTime = 0f;
        var hp = t.Hero.Hp;
        t.World.Damage.ToHero(from, amount, Vector2.UnitX, 0f, flags, cause);
        t.Step();
        return hp - t.Hero.Hp;
    }

    [Fact]
    public void Hero_StartsWithFrostShield_InTheGuardSlot_AndNoSpellKey()
    {
        var t = CombatKit.World(Defs.Value);
        ref readonly var slot = ref t.Hero.Weapons[WeaponSlots.GuardSlot];
        Assert.Equal((Frost, 1), (slot.Def?.Id, slot.Level));
        Assert.Equal(-1, WeaponsSystem.SpellIndex(t.Hero, WeaponSlots.GuardSlot));
        Assert.Equal(0, Build.SkillCount(t.Hero));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(8)]
    public void Frost_ReducesHits_ThenShattersAndFreezesAround(int level)
    {
        var bare = Hit(Setup(Frost, level), 40f);
        Assert.True(bare > 0f);
        var t = Setup(Frost, level);
        t.Hero.Hp = t.Hero.MaxHp;
        var near = Foe(t, 60f);
        var far = Foe(t, 260f);
        Press(t);
        Assert.True(HeroGuard.Holding(t.Hero));
        var hits = (int)Value(Frost, "guard_hits", level);
        for (var i = 0; i < hits; i++)
        {
            Assert.True(HeroGuard.Holding(t.Hero), $"{i}번째 전에 꺼짐");
            Assert.InRange(Hit(t, 40f), 0f, bare * (1f - Value(Frost, "guard_reduction", level)) + 1f);
        }
        Assert.False(HeroGuard.Holding(t.Hero));
        Assert.True(t.Hero.GuardShattered);
        Assert.True(near.FrozenTime > 0f);
        Assert.Equal(0f, far.FrozenTime);
        Assert.Equal(bare, Hit(t, 40f));   // 다 쓰면 그대로 맞는다
    }

    [Fact]
    public void Frost_Expires_AfterDuration_WithoutFreezing_AndCooldownStartsThen()
    {
        var t = Setup(Frost);
        var near = Foe(t, 60f);
        Press(t);
        var duration = Value(Frost, "duration", 1);
        t.Step((int)(duration * World.TicksPerSecond) - 2);
        Assert.True(HeroGuard.Holding(t.Hero));
        var cooldown = t.Hero.Weapons[WeaponSlots.GuardSlot].Cooldown;
        Assert.True(cooldown > Value(Frost, "cooldown", 1) * 0.8f);   // 켜진 동안 쿨은 멈춘다
        t.Step(4);
        Assert.False(HeroGuard.Holding(t.Hero));
        Assert.False(t.Hero.GuardShattered);
        Assert.Equal(0f, near.FrozenTime);
        Press(t);
        Assert.False(HeroGuard.Holding(t.Hero));   // 쿨 중에는 다시 켜지지 않는다
        t.Step((int)(cooldown * World.TicksPerSecond) + 2);
        Press(t);
        Assert.True(HeroGuard.Holding(t.Hero));
    }

    [Fact]
    public void Frost_IgnoresHazardAndBurnDamage_ButStopsGrabAndCurse()
    {
        var t = Setup(Frost);
        Press(t);
        var left = t.Hero.Weapons[WeaponSlots.GuardSlot].Pattern.BurstLeft;
        var hazard = Hit(t, 20f, DamageFlags.FromHazard, DamageCause.Hazard);
        var burn = Hit(t, 20f, DamageFlags.Burn, DamageCause.None);
        Assert.Equal(left, t.Hero.Weapons[WeaponSlots.GuardSlot].Pattern.BurstLeft);
        Assert.True(hazard > 10f && burn > 10f, $"{hazard} {burn}");
        Hit(t, 20f, DamageFlags.Grab | DamageFlags.Chill | DamageFlags.Amplify);
        Assert.Equal((0f, 0f, 0f), (t.Hero.GrabTime, t.Hero.ChillTime, t.Hero.AmplifyTime));
        Assert.Equal(left - 1, t.Hero.Weapons[WeaponSlots.GuardSlot].Pattern.BurstLeft);
    }

    [Fact]
    public void Frost_ChillsTheBodyThatHits()
    {
        var t = Setup(Frost, 8);
        var foe = Foe(t, 30f);
        Press(t);
        Hit(t, 10f, from: foe.Id);
        Assert.Equal(0f, foe.FrozenTime);
        Hit(t, 10f, from: foe.Id);
        Assert.True(foe.FrozenTime > 0f);
    }

    [Fact]
    public void Spark_ReturnsTheShot_ToItsShooter()
    {
        var t = Setup(Spark);
        var archer = Foe(t, 200f);
        var hp = t.Hero.Hp;
        var arrow = Shoot(t, archer, t.Hero.Pos + new Vector2(60f, 0f), -Vector2.UnitX);
        Press(t);
        for (var i = 0; i < 12 && Alive(t, arrow); i++) t.Step();
        Assert.False(Alive(t, arrow));
        Assert.Equal(hp, t.Hero.Hp);
        var back = Assert.Single(Returned(t));
        Assert.Equal(archer.Id, back.Target);
        Assert.InRange(t.Hero.Weapons[WeaponSlots.GuardSlot].Cooldown, 0.01f, Value(Spark, "parry_cooldown", 1));   // 받아치면 쿨이 줄어든다
        t.Step(World.TicksPerSecond / 2);
        Assert.InRange(1e6f - archer.Hp, Value(Spark, "damage", 1) * 0.8f, Value(Spark, "damage", 1) * 2.5f);
        Assert.Equal(hp, t.Hero.Hp);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(8)]
    public void Spark_ScattersChargedBolts_AllAround(int level)
    {
        var t = Setup(Spark, level);
        var archer = Foe(t, 200f);
        var arrow = Shoot(t, archer, t.Hero.Pos + new Vector2(60f, 0f), -Vector2.UnitX);
        Press(t);
        for (var i = 0; i < 12 && Alive(t, arrow); i++) t.Step();
        var bolts = Bolts(t);
        Assert.Equal((int)Value(Spark, "bolt_count", level), bolts.Length);
        Assert.All(bolts, b =>
        {
            Assert.Equal((MotionKind.Wander, (sbyte)WeaponSlots.GuardSlot, Faction.Hero), (b.Motion, b.WeaponSlot, b.Faction));
            Assert.Equal(Value(Spark, "bolt_damage", level), b.Damage, 1);
            Assert.Equal(t.Hero.Pos, b.Pos);
        });
        // 바닥에서 고르게 돈다: 어느 쪽에도 큰 빈틈이 없다
        var turns = bolts.Select(b => MathF.Atan2(b.Vel.Y * 2f, b.Vel.X)).Order().ToArray();
        var gaps = turns.Select((a, i) => (i + 1 < turns.Length ? turns[i + 1] : turns[0] + MathF.Tau) - a);
        Assert.All(gaps, gap => Assert.InRange(gap, 0f, MathF.Tau / bolts.Length + 0.71f));
    }

    [Fact]
    public void Spark_Missed_KeepsTheFullCooldown_AndLateShotsLand()
    {
        var t = Setup(Spark);
        var archer = Foe(t, 200f);
        Press(t);
        t.Step((int)(Value(Spark, "window", 1) * World.TicksPerSecond) + 2);
        Assert.False(HeroGuard.Parrying(t.Hero));
        Assert.True(t.Hero.Weapons[WeaponSlots.GuardSlot].Cooldown > Value(Spark, "cooldown", 1) * 0.8f);
        var hp = t.Hero.Hp;
        Shoot(t, archer, t.Hero.Pos + new Vector2(60f, 0f), -Vector2.UnitX);
        t.Step(20);
        Assert.True(t.Hero.Hp < hp);
        Assert.Empty(Returned(t));
    }

    [Fact]
    public void Spark_DoesNotStopBodyHits_NorShotsThatFlyAway()
    {
        var t = Setup(Spark);
        var archer = Foe(t, 200f);
        var away = Shoot(t, archer, t.Hero.Pos + new Vector2(20f, 0f), Vector2.UnitX);
        Press(t);
        Assert.True(Alive(t, away));
        Assert.True(Hit(t, 20f) > 0f);
        Assert.Empty(Returned(t));
    }

    [Fact]
    public void Spark_ClearsAVolley_ButReturnsOnlyAFew()
    {
        var t = Setup(Spark, 8);
        var boss = Foe(t, 0f, 300f);
        var hp = t.Hero.Hp;
        var shots = Enumerable.Range(0, HeroGuard.MaxReturns + 6)
            .Select(i => MathX.FromAngle(i * MathF.Tau / (HeroGuard.MaxReturns + 6)))
            .Select(d => Shoot(t, boss, t.Hero.Pos + d * 70f, -d)).ToArray();
        t.World.Presentation.Clear();
        Press(t);
        var (most, bolts) = (0, 0);
        for (var i = 0; i < 15; i++) { (most, bolts) = (Math.Max(most, Returned(t).Length), Math.Max(bolts, Bolts(t).Length)); t.Step(); }
        Assert.All(shots, s => Assert.False(Alive(t, s)));
        Assert.Equal(hp, t.Hero.Hp);
        Assert.InRange(most, 1, HeroGuard.MaxReturns);
        Assert.InRange(bolts, 1, HeroGuard.MaxReturns * (int)Value(Spark, "bolt_count", 8));
        Assert.Equal(shots.Length, t.Hero.Weapons[WeaponSlots.GuardSlot].Pattern.Counter);
    }

    [Fact]
    public void Guard_OpensWithoutMana_AndWhileCasting()
    {
        var t = Setup(Frost);
        CombatKit.SetWeapon(t.World, 0, "meteor", 1);
        Foe(t, 160f);
        t.HoldSpells();
        for (var i = 0; i < 30 && t.Hero.SpellCastSlot != 0; i++) t.Step();
        Assert.Equal(0, t.Hero.SpellCastSlot);
        t.Hero.Mana = 0f;
        Press(t);
        Assert.True(HeroGuard.Holding(t.Hero));
        Assert.Equal(0, t.Hero.SpellCastSlot);   // 시전을 끊지 않는다
    }

    [Fact]
    public void Swap_KeepsTheLevel_AsksNothing_AndLeavesSpellsAlone()
    {
        var t = Setup(Frost, 5);
        for (var i = 0; i < 4; i++) CombatKit.SetWeapon(t.World, i, new[] { "firebolt", "ice_bolt", "charged_bolt", "nova" }[i], 1);
        var spark = Defs.Value.Weapons.Get(Spark);
        var card = new LevelUpCard(CardKind.NewWeapon, Spark, spark.Name, spark.Icon, 0, 5, []);
        Assert.False(Build.NeedsReplace(t.World, card));
        Build.Apply(t.World, card);
        ref readonly var slot = ref t.Hero.Weapons[WeaponSlots.GuardSlot];
        Assert.Equal((Spark, 5), (slot.Def?.Id, slot.Level));
        Assert.Equal(4, Build.SkillCount(t.Hero));
    }

    [Fact]
    public void Carry_BringsTheShield_AndOldSavesKeepTheStartingOne()
    {
        var carrier = new HeroCarrier();
        var carry = carrier.Capture(Setup(Spark, 3).World);
        Assert.Null(carrier.Validate(carry, Defs.Value));
        var next = CombatKit.World(Defs.Value);
        carrier.Restore(next.World, carry);
        Assert.Equal((Spark, 3), (next.Hero.Weapons[WeaponSlots.GuardSlot].Def?.Id, next.Hero.Weapons[WeaponSlots.GuardSlot].Level));

        var old = CombatKit.World(Defs.Value);
        carrier.Restore(old.World, carry with { Weapons = [.. carry.Weapons.Take(WeaponSlots.GuardSlot)] });
        Assert.Equal(Frost, old.Hero.Weapons[WeaponSlots.GuardSlot].Def?.Id);
    }

    [Fact]
    public void Tips_SpellOutWhatEachShieldDoes()
    {
        var w = Setup(Frost).World;
        Assert.Contains(SkillInfo.WeaponAtLevel(w, Defs.Value.Weapons.Get(Frost), 1).Lines, l => l.Contains("3번까지") && l.Contains("60%"));
        Assert.Contains(SkillInfo.WeaponAtLevel(w, Defs.Value.Weapons.Get(Spark), 1).Lines, l => l.Contains("받아침"));
        Assert.Contains(SkillInfo.WeaponAtLevel(w, Defs.Value.Weapons.Get(Spark), 1).Lines, l => l.Contains("사방으로 차지드 볼트 6발"));
    }
}
