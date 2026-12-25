using DiabloDefenceRemastered.Core.Sim.Weapons;
using DiabloDefenceRemastered.Tests.Combat;

namespace DiabloDefenceRemastered.Tests.Weapons;

/// <summary>
/// 디아2 주문용 투사체 동작(2026-11-17): 자식 뿌리기(<c>emit</c> — 프로즌 오브), 지연 낙하(패턴 <c>meteor</c>), 나선(패턴 <c>spiral</c> — 블레스드 해머). 합성 정의.
/// </summary>
public class D2SpellTests
{
    private static readonly ProjectileDef PjBolt = CombatKit.Projectile("t_pj_bolt", 4f, 300f, range: 100f);
    private static readonly ProjectileDef PjOrb = CombatKit.Projectile("t_pj_forb", 10f, range: 200f) with
    {
        Emit = new EmitDef { Projectile = DefRef<ProjectileDef>.To(PjBolt), Interval = 0.1f, Count = 2, EndCount = 4 },
    };
    private static readonly ProjectileDef PjMeteor = CombatKit.Projectile("t_pj_met", 4f, lifetime: 1f, blocked: false, explosion: new ExplosionDef());
    private static readonly ProjectileDef PjHammer = CombatKit.Projectile("t_pj_ham", 8f, lifetime: 2f, blocked: false);

    private static float?[] Row(float v) => [v, v, v, v, v, v, v, v];

    private static WeaponDef Weapon(string id, string pattern, ProjectileDef pj, Dictionary<string, float> b, Dictionary<string, float?[]> levels) => CombatKit.Fireball() with
    {
        Id = id, Pattern = pattern, Projectile = DefRef<ProjectileDef>.To(pj), Targeting = Targetings.Part("nearest", 450f), Base = b, Levels = levels,
    };

    private static TestWorld World(WeaponDef w)
    {
        var t = CombatKit.World();
        CombatKit.ClearWeapons(t.World);
        t.World.Hero.Weapons[0] = new WeaponSlot { Def = w, Level = 1, MaxedAtTick = -1 };
        t.HoldSpells();   // 2026-11-29 자동 무기 없음 — 주문 키를 누른 채로(쿨이 끝날 때마다 쏨)
        return t;
    }

    private static int Count(World w, ProjectileDef def) => w.Projectiles.Items.ToArray().Count(p => !p.Removed && p.Def == def);

    [Fact]
    public void Emit_OrbSpawnsChildrenWhileFlying_RingAtEnd_OrbNeverHits()
    {
        var w = Weapon("t_forb", "fan", PjOrb, new() { ["speed"] = 100, ["range"] = 200 },
            new() { ["damage"] = Row(10), ["cooldown"] = Row(99), ["count"] = Row(1), ["pierce"] = Row(1), ["spread"] = Row(0) });
        var t = World(w);
        var e = t.AddEnemy(t.World.Hero.Pos + new Vector2(0f, 400f));      // 멀리(조준만) — 오브 길 위에는 없음
        t.Step(15);
        Assert.Equal(1, Count(t.World, PjOrb));
        Assert.True(Count(t.World, PjBolt) >= 2);
        Assert.All(t.World.Projectiles.Items.ToArray().Where(p => p.Def == PjBolt), p => Assert.Equal(0, p.WeaponSlot));   // 자식은 무기 칸을 잇는다
        t.Step(110);                                                       // 사거리 200 / 100px/s = 2초 → 끝, 고리 4개
        Assert.Equal(0, Count(t.World, PjOrb));
        Assert.True(Count(t.World, PjBolt) >= 4);
        Assert.True(e.Hp > 0f);
    }

    [Fact]
    public void Meteor_WaitsLifetimeAtTarget_ThenExplodes()
    {
        var w = Weapon("t_met", "meteor", PjMeteor, new() { ["lifetime"] = 0.5f },
            new() { ["damage"] = Row(30), ["radius"] = Row(40), ["cooldown"] = Row(99), ["count"] = Row(1) });
        var t = World(w);
        var e = t.AddEnemy(t.World.Hero.Pos + new Vector2(200f, 0f));
        var hp = e.Hp;
        t.Step(3);
        var m = Assert.Single(t.World.Projectiles.Items.ToArray(), p => !p.Removed && p.Def == PjMeteor);
        Assert.True(Vector2.Distance(m.Pos, e.Pos) < 1f);                 // 대상 자리에
        Assert.Equal(hp, e.Hp);                                            // 아직 안 맞음
        t.Step(40);
        Assert.Equal(0, Count(t.World, PjMeteor));
        Assert.True(e.Hp < hp);                                            // 터짐
    }

    [Fact]
    public void Summon_GolemWalksToEnemyAndHits_RecastKeepsOne()
    {
        var pjGolem = CombatKit.Projectile("t_pj_golem", 30f, blocked: false);
        var w = Weapon("t_golem", "summon", pjGolem, new() { ["speed"] = 120, ["hit_interval"] = 0.5f },
            new() { ["damage"] = Row(20), ["duration"] = Row(10), ["cooldown"] = Row(99) });
        var t = World(w);
        var e = t.AddEnemy(t.World.Hero.Pos + new Vector2(250f, 0f));
        e.Hp = e.MaxHp = 10000f;
        t.Step(2);
        var golem = Assert.Single(t.World.Projectiles.Items.ToArray(), p => !p.Removed && p.Def == pjGolem);
        var d0 = Vector2.Distance(golem.Pos, e.Pos);
        t.Step(150);
        Assert.True(Vector2.Distance(golem.Pos, e.Pos) < d0);              // 걸어감
        Assert.True(e.Hp < 10000f);                                         // 때림
        t.World.Hero.Weapons[0].Cooldown = 0f;                              // 다시 씀 → 앞 골렘은 지우고 한 마리
        t.Step(2);
        Assert.Single(t.World.Projectiles.Items.ToArray(), p => !p.Removed && p.Def == pjGolem);
    }

    [Fact]
    public void Summon_GolemTauntsNearbyEnemies_MeleeBreaksIt()
    {
        var pjGolem = CombatKit.Projectile("t_pj_golem2", 30f, blocked: false);
        var w = Weapon("t_golem2", "summon", pjGolem, new() { ["speed"] = 0, ["hit_interval"] = 0.5f, ["hp"] = 40 },
            new() { ["damage"] = Row(1), ["duration"] = Row(30), ["cooldown"] = Row(99) });
        var t = World(w);
        var far = t.AddEnemy(t.World.Hero.Pos + new Vector2(0f, 600f));   // 조준만(골렘에서 멀다)
        t.Step(2);
        var golem = Assert.Single(t.World.Projectiles.Items.ToArray(), p => !p.Removed && p.Def == pjGolem);
        Assert.Equal(40f, golem.SummonHp);
        var near = t.AddEnemy(golem.Pos + new Vector2(40f, 0f));          // 골렘 곁, 주인공보다 골렘이 가까움
        var ctx = new Core.Sim.Enemies.EnemyCtx(t.World, near);
        Assert.Same(golem, ctx.Decoy);
        Assert.Equal(golem.Pos, ctx.HeroPos);
        Assert.Null(new Core.Sim.Enemies.EnemyCtx(t.World, far).Decoy);    // 멀면 주인공
        var hp = t.World.Hero.Hp;
        ctx.HitHero(25);
        Assert.Equal(15f, golem.SummonHp);
        Assert.Equal(hp, t.World.Hero.Hp);                                 // 주인공은 안 맞음
        ctx.HitHero(25);
        Assert.True(golem.Removed);                                        // 부서짐
        Assert.Null(t.World.Combat.Decoy);
    }

    [Fact]
    public void Summon_EnemyBulletHitsGolem_NotHero()
    {
        var pjGolem = CombatKit.Projectile("t_pj_golem3", 30f, blocked: false);
        var w = Weapon("t_golem3", "summon", pjGolem, new() { ["speed"] = 0, ["hit_interval"] = 0.5f, ["hp"] = 40 },
            new() { ["damage"] = Row(1), ["duration"] = Row(30), ["cooldown"] = Row(99) });
        var t = World(w);
        t.AddEnemy(t.World.Hero.Pos + new Vector2(0f, 600f));
        t.Step(2);
        var golem = Assert.Single(t.World.Projectiles.Items.ToArray(), p => !p.Removed && p.Def == pjGolem);
        Assert.Equal(40f, golem.SummonHpMax);
        var hp = t.World.Hero.Hp;
        var pj = CombatKit.Projectile("t_pj_bullet3", 5f, 600f, range: 900f, blocked: false);
        var id = t.World.Spawner.SpawnProjectile(new EnemyProjectileSpawn(pj, golem.Pos + new Vector2(-60f, 0f), new Vector2(1f, 0f), 9, EntityId.None));
        t.Step(10);                                                        // 10px/틱 — 골렘 몸(15 + 5)에 닿음
        Assert.Equal(31f, golem.SummonHp);
        Assert.Null(t.World.Projectiles.Get(id));                          // 탄은 골렘에서 끝
        Assert.Equal(hp, t.World.Hero.Hp);
        // 체력보다 센 탄이면 부서짐
        t.World.Spawner.SpawnProjectile(new EnemyProjectileSpawn(pj, golem.Pos + new Vector2(-60f, 0f), new Vector2(1f, 0f), 50, EntityId.None));
        t.Step(10);
        Assert.Equal(0, Count(t.World, pjGolem));                          // 부서짐(지운 투사체는 풀로 돌아가 칸이 비워지므로 개수로 본다)
        Assert.Null(t.World.Combat.Decoy);
    }

    [Fact]
    public void Spiral_RadiusGrowsAndTurnsAroundCastPoint()
    {
        var w = Weapon("t_ham", "spiral", PjHammer, new() { ["speed"] = 60, ["rotation"] = 180, ["lifetime"] = 2 },
            new() { ["damage"] = Row(10), ["count"] = Row(2), ["cooldown"] = Row(99) });
        var t = World(w);
        t.AddEnemy(t.World.Hero.Pos + new Vector2(300f, 0f));
        var center = t.World.Hero.Pos;
        t.Step(2);
        var hammers = t.World.Projectiles.Items.ToArray().Where(p => !p.Removed && p.Def == PjHammer).ToList();
        Assert.Equal(2, hammers.Count);
        var r0 = Vector2.Distance(hammers[0].Pos, center);
        var a0 = MathF.Atan2(hammers[0].Pos.Y - center.Y, hammers[0].Pos.X - center.X);
        t.Step(30);
        var r1 = Vector2.Distance(hammers[0].Pos, center);
        var a1 = MathF.Atan2(hammers[0].Pos.Y - center.Y, hammers[0].Pos.X - center.X);
        Assert.True(r1 > r0 + 20f);                                        // 0.5초 × 60px/s
        Assert.True(MathF.Abs(a1 - a0) > 0.5f);                           // 0.5초 × 180°/s = 90°
    }
}
