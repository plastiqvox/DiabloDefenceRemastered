using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Combat;
using DiabloDefenceRemastered.Tests.Combat;

namespace DiabloDefenceRemastered.Tests.Weapons;

/// <summary>맞은 적의 움찔(그림만 밀림)과 큰 한 방의 짧은 멈춤.</summary>
public sealed class HitFeelTests
{
    private static (World World, Enemy Enemy) Make(EnemyRank rank = EnemyRank.Normal)
    {
        var t = CombatKit.World();
        CombatKit.ClearWeapons(t.World);
        CombatKit.SetWeapon(t.World, 0, CombatKit.Mm, 1);
        var e = t.AddEnemy(t.Hero.Pos + new Vector2(120f, 0f), CombatKit.Skeleton);
        e.Hp = e.MaxHp = 1000f;
        e.Rank = rank;
        return (t.World, e);
    }

    private static void Hit(World w, Enemy e, float amount, DamageFlags flags = DamageFlags.None)
    {
        w.Damage.Add(new DamageRequest(e.Id, EntityId.None, Faction.Hero, amount, 0f, 0f, 0, Vector2.UnitX, 0f, flags));
        new DamageResolveSystem().Tick(w);
    }

    [Fact]
    public void A_direct_hit_pushes_the_drawing_and_lets_it_settle_without_moving_the_enemy()
    {
        var (w, e) = Make();
        var at = e.Pos;
        Hit(w, e, 100f);
        Assert.Equal(at, e.Pos);
        var path = Enumerable.Range(0, Enemy.FlinchTicks + 1).Select(i => CryptCombatArt.Flinch(e, w.Tick + i)).ToArray();
        Assert.All(path, p => Assert.True(p.X >= 0f && p.Y == 0f));
        Assert.InRange(path.Max(p => p.X), 3.2f, 6f);
        Assert.Equal(path[1].X, path.Max(p => p.X));
        Assert.Equal(Vector2.Zero, path[^1]);
    }

    [Theory]
    [InlineData(DamageFlags.FromHazard)]
    [InlineData(DamageFlags.Burn)]
    [InlineData(DamageFlags.Poison)]
    [InlineData(DamageFlags.Splash)]
    public void Ground_fire_and_lasting_damage_do_not_shake_the_enemy(DamageFlags flags)
    {
        var (w, e) = Make(EnemyRank.Elite);
        Hit(w, e, 400f, flags);
        Assert.Equal(Vector2.Zero, CryptCombatArt.Flinch(e, w.Tick + 1));
        Assert.Equal(0, w.FreezeTicks);
    }

    /// <summary>무거운 한 방에는 졸개도 보스도 더 멀리 밀리고, 밀린 채 버티다가 늦게 돌아온다. 뒤이은 가벼운 직격이 그 자세를 끊지 않는다.</summary>
    [Theory]
    [InlineData(EnemyRank.Normal)]
    [InlineData(EnemyRank.Elite)]
    public void A_heavy_blow_pushes_further_and_holds(EnemyRank rank)
    {
        var (w, e) = Make(rank);
        Hit(w, e, 40f);
        float light = CryptCombatArt.Flinch(e, w.Tick + 1).X;
        (w, e) = Make(rank);
        Hit(w, e, 40f, DamageFlags.Heavy);
        var path = Enumerable.Range(0, Enemy.HeavyFlinchTicks + 1).Select(i => CryptCombatArt.Flinch(e, w.Tick + i).X).ToArray();
        Assert.True(path.Max() > light + 1.5f, $"{light} → {path.Max()}");
        Assert.True(path[7] > .95f * path.Max(), "밀리자마자 돌아왔다");
        Assert.True(path[Enemy.FlinchTicks] > .4f * path.Max());
        Assert.Equal(0f, path[^1]);
        w.Tick += 5;
        Hit(w, e, 40f);
        Assert.True(e.FlinchHeavy);
    }

    /// <summary>실시간 3D 보스는 발을 디딘 채 상체부터 넘어가고, 그 몸을 담는 자리도 함께 넓어진다.</summary>
    [Fact]
    public void A_heavy_blow_leans_a_boss_from_the_shoulders()
    {
        var (w, _) = Make();
        var boss = Enemies.Wp4Defs.Spawn(Enemies.Wp4Defs.World(Art.RealArtDefs.Defs), "blackash", new Vector2(200f, 0f), source: SpawnSource.Miniboss);
        boss.Flinch(Vector2.UnitX, .002f, w.Tick);
        float light = CryptCombatArt.Lean(boss, w.Tick + 1).X;
        boss.FlinchTick = -100;
        boss.Flinch(Vector2.UnitX, .002f, w.Tick, heavy: true);
        var lean = CryptCombatArt.Lean(boss, w.Tick + 1);
        Assert.True(lean.X > light * 2f && lean.Z > 0f, $"{light} → {lean}");
        var (low, high) = CryptCombatArt.Reach(lean, new(-10f, 0f), new(10f, 80f));
        Assert.True(low.X == -10f && high.X > 10f + lean.X);
    }

    /// <summary>운석은 몸으로 맞았을 때 무거운 한 방이다. 바닥에 남는 불은 아니다.</summary>
    [Fact]
    public void Meteor_is_a_heavy_blow() =>
        Assert.True(Art.RealArtDefs.Defs.Weapons.Get("meteor").Projectile?.Def.Explosion?.Heavy);

    /// <summary>쉬지 않고 맞히는 주문은 몸을 크게 밀지 않는다. 크게 밀면 맞는 내내 떨어 보인다.</summary>
    [Fact]
    public void A_stream_only_nudges_the_enemy()
    {
        var (_, e) = Make();
        e.Flinch(Vector2.UnitX, 0f, 100);
        Assert.InRange(e.FlinchPush.X, 1f, 2f);
        Assert.InRange(CryptCombatArt.Crouch(new Vector2(6f, 0f)), .02f, .05f);
        Assert.Equal(0f, CryptCombatArt.Crouch(default));
    }

    /// <summary>숲길의 순례자와 기사는 첫 주문(파이어 볼트)이 꽂힐 때마다 짧게 멈춘다. 체력에 견준 몫이 서로 달라 적마다 기준을 적는다.</summary>
    [Theory]
    [InlineData("pilgrim_staff")]
    [InlineData("pilgrim_bearer")]
    [InlineData("pilgrim_lantern")]
    [InlineData("gate_knight")]
    public void The_first_spell_is_felt_on_the_forest_road(string id)
    {
        var defs = Art.RealArtDefs.Defs;
        var (enemy, bolt) = (defs.Enemies.Get(id), defs.Weapons.Get("firebolt"));
        float damage = bolt.Levels["damage"][0]!.Value;
        Assert.True(damage / enemy.Hp >= enemy.HeavyHit, $"{id}: {damage} / {enemy.Hp} < {enemy.HeavyHit}");
    }

    /// <summary>주인공이 크게 맞으면 짧게 멈추고 크게 젖힌다. 작은 피해와 바닥의 불, 이어지는 화상은 멈추지 않고, 몰매를 맞아도 거듭 멈추지 않는다.</summary>
    [Fact]
    public void Only_a_heavy_blow_to_the_hero_stops_time()
    {
        var (w, _) = Make();
        float max = w.Hero.MaxHp;
        void Hurt(float share, DamageFlags flags = DamageFlags.None)
        {
            w.FreezeTicks = 0;
            w.Hero.InvulnTime = 0f;
            w.Hero.Hp = max;
            w.Damage.Add(new DamageRequest(EntityId.Hero, EntityId.None, Faction.Enemy, share * max, 0f, 0f, -1, Vector2.UnitX, 0f, flags));
            new DamageResolveSystem().Tick(w);
        }
        Hurt(.05f);
        Assert.Equal((0, false), (w.FreezeTicks, w.Hero.RecoilHeavy));
        Hurt(.3f, DamageFlags.FromHazard);
        Assert.Equal((0, false), (w.FreezeTicks, w.Hero.RecoilHeavy));
        Hurt(.3f, DamageFlags.Burn);
        Assert.Equal(0, w.FreezeTicks);
        Hurt(.12f);
        Assert.Equal((3, true), (w.FreezeTicks, w.Hero.RecoilHeavy));
        Hurt(.3f);
        Assert.Equal((0, true), (w.FreezeTicks, w.Hero.RecoilHeavy));
        w.Combat.HeroHitReadyTick = 0;
        Hurt(.3f);
        Assert.Equal(4, w.FreezeTicks);
    }

    /// <summary>한 방에 쓰러지는 무리에서는 멈추지 않고, 버티는 정예에게 꽂힌 큰 한 방에만 멈춘다. 곧바로 다시 멈추지 않는다.</summary>
    [Fact]
    public void Only_a_heavy_hit_on_a_tough_enemy_stops_time()
    {
        var (w, e) = Make();
        Hit(w, e, 600f);
        Assert.Equal(0, w.FreezeTicks);

        (w, e) = Make(EnemyRank.Elite);
        Hit(w, e, 50f);
        Assert.Equal(0, w.FreezeTicks);
        Hit(w, e, 200f);
        Assert.InRange(w.FreezeTicks, 1, 3);
        w.FreezeTicks = 0;
        Hit(w, e, 200f);
        Assert.Equal(0, w.FreezeTicks);
    }
}
