using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using static DiabloDefenceRemastered.Tests.Enemies.Wp4Defs;

namespace DiabloDefenceRemastered.Tests.Enemies;

/// <summary>
/// 접두사 부품이 하는 일: 등급 발광이 접두사에 덮이지 않음·번개 튐·흡혈·다중 사격·냉기. 접두사를 붙여 내보내는 적은 2027-01-01 에 없앴다.
/// </summary>
public sealed class EliteAffixTests
{
    private static readonly ProjectileDef Spark = new() { Id = "pj_t_spark", Sprite = DefRef<SpriteDef>.To(TestDefs.Sprite("spark")), Speed = 170f };

    private static AffixDef Unique(string id, string? group = null, params PartDef[] behaviors) => new()
    {
        Id = id, Name = id + "의", Label = id + "_label", Ranks = ["unique"], Group = group, Behaviors = behaviors,
    };

    private static readonly AffixDef BerserkElite = Berserk with { Label = "광폭" };
    private static readonly AffixDef Multi = Unique("multi") with { RequireParts = ["shoot_projectile"], ExtraShots = 2 };


    private static GameDefs DefsWith(IEnumerable<EnemyDef> enemies, IEnumerable<AffixDef> affixes) => Defs(enemies, affixes: affixes);

    [Fact]
    public void RankGlow_NotOverriddenByAffixGlow()
    {
        var melee = Enemy("t_melee", B("chase_melee", new ChaseMeleeParams()));
        var t = World(DefsWith([melee], [BerserkElite]));
        var elite = EnemyFactory.Create(t.World, melee, EnemyRank.Elite, [0], t.Hero.Pos + new Vector2(300f, 0f), new SpawnContext(SpawnSource.ElitePack, EntityId.None));
        var unique = EnemyFactory.Create(t.World, melee, EnemyRank.Unique, [0], t.Hero.Pos + new Vector2(-300f, 0f), new SpawnContext(SpawnSource.ElitePack, EntityId.None));
        t.Step(2);
        Assert.Equal(new Rgb(90, 140, 255), elite.Visual.GlowColor);    // 광폭 붉은 발광이 아니라 정예 파랑
        Assert.Equal(new Rgb(255, 200, 80), unique.Visual.GlowColor);   // 우두머리 금
    }

    [Fact]
    public void SparkOnHurt_FiresOnHit_WithCooldown()
    {
        var def = Enemy("t_spark", B("spark_on_hurt", new SparkOnHurtParams { Projectile = DefRef<ProjectileDef>.To(Spark), Count = 3, Cooldown = 0.5f }));
        var t = World(Defs([def]));
        var e = Spawn(t, def.Id, t.Hero.Pos + new Vector2(200f, 0f));
        t.Step();
        var spawner = Spawner(t);
        t.World.Damage.ToEnemy(e.Id, 1f, 0f, 0f, -1);
        t.Step(2);   // 맞음(이번 틱) → 다음 틱 EnemyThink 가 튐
        Assert.Equal(3, spawner.Projectiles.Count(p => p.Def == Spark));
        t.World.Damage.ToEnemy(e.Id, 1f, 0f, 0f, -1);
        t.Step(2);   // 쿨 0.5s 안 — 더 안 튐
        Assert.Equal(3, spawner.Projectiles.Count(p => p.Def == Spark));
        t.Step(30);
        t.World.Damage.ToEnemy(e.Id, 1f, 0f, 0f, -1);
        t.Step(2);
        Assert.Equal(6, spawner.Projectiles.Count(p => p.Def == Spark));
    }

    [Fact]
    public void SparkOnHurt_SkipsWhenHeroTooClose()
    {
        var def = Enemy("t_spark", B("spark_on_hurt", new SparkOnHurtParams { Projectile = DefRef<ProjectileDef>.To(Spark), Count = 3, Cooldown = 0.5f }));
        var t = World(Defs([def]));
        var e = Spawn(t, def.Id, t.Hero.Pos + new Vector2(20f, 0f));   // 생성 금지 48px 안
        t.Step();
        t.World.Damage.ToEnemy(e.Id, 1f, 0f, 0f, -1);
        t.Step(2);
        Assert.DoesNotContain(Spawner(t).Projectiles, p => p.Def == Spark);
    }

    [Fact]
    public void LifeSteal_HealsByDamageDealtToHero()
    {
        var def = Enemy("t_vamp", B("chase_melee", new ChaseMeleeParams { Cooldown = 0.5f }), B("life_steal", new LifeStealParams { Pct = 1f }));
        var t = World(Defs([def]));
        var e = Spawn(t, def.Id, t.Hero.Pos + new Vector2(25f, 0f));
        e.Hp = e.MaxHp - 50f;
        var before = e.Hp;
        t.Step(120);
        Assert.True(t.Hero.Hp < 100f, "근접이 주인공을 맞혀야 한다");
        Assert.True(e.Hp > before, $"흡혈로 회복해야 한다({before} → {e.Hp})");
    }

    [Fact]
    public void Multishot_FiresFanOfThree()
    {
        var archer = Enemy("t_archer", B("shoot_projectile", new ShootProjectileParams { Projectile = DefRef<ProjectileDef>.To(Spark), Range = 400f, Cooldown = 5f }));
        var t = World(DefsWith([archer], [Multi]));
        var e = EnemyFactory.Create(t.World, archer, EnemyRank.Unique, [0], t.Hero.Pos + new Vector2(200f, 0f), new SpawnContext(SpawnSource.ElitePack, EntityId.None));
        Assert.Equal(2, e.ExtraShots);
        t.Step(120);
        var shots = Spawner(t).Projectiles.Where(p => p.Owner == e.Id).ToList();
        Assert.Equal(3, shots.Count);   // 쿨 5s — 한 번 쏨, 세 발
        var angles = shots.Select(s => MathF.Atan2(s.Dir.Y, s.Dir.X)).Order().ToList();
        Assert.Equal(ShootProjectile.MultiShotStep, angles[1] - angles[0], 3);
    }

    [Fact]
    public void ChillAffix_SetsHitFlags_AndBodyHitCarriesIt()
    {
        var def = Enemy("t_cold", B("chase_melee", new ChaseMeleeParams { Cooldown = 0.5f }));
        var cold = new AffixDef { Id = "cold", Name = "얼어붙은", Ranks = ["unique"], Chill = true };
        var t = World(DefsWith([def], [cold]));
        var e = EnemyFactory.Create(t.World, def, EnemyRank.Unique, [0], t.Hero.Pos + new Vector2(200f, 0f), new SpawnContext(SpawnSource.ElitePack, EntityId.None));
        Assert.Equal(DamageFlags.Chill, e.HitFlags);
        new EnemyCtx(t.World, e).HitHero(5);   // 근접·자폭·돌진이 모두 지나는 한 곳
        var r = t.World.Damage.Requests[t.World.Damage.Count - 1];
        Assert.Equal(DamageFlags.Chill, r.Flags & DamageFlags.Chill);
    }
}
