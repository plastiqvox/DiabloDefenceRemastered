using DiabloDefenceRemastered.Core.Save;

namespace DiabloDefenceRemastered.Tests.Combat;

/// <summary>10.1 <c>Combat</c> — 피격 무적·<c>--god</c>·승리 대기·입장 중 적·<c>on_end</c> 장판 세 경우·신호(WP3 완료 기준).</summary>
public class CombatTests
{
    private static int Cues(World w, CueKind kind)
    {
        var n = 0;
        foreach (var c in w.Presentation.Cues.AsSpan()) if (c.Kind == kind) n++;
        return n;
    }

    private static TestWorld Quiet(bool presentation = true)
    {
        var t = CombatKit.World(configure: b => b.WithPresentation(presentation));
        CombatKit.ClearWeapons(t.World);
        return t;
    }

    [Fact]
    public void HeroHurt_OncePerHit_NotDuringInvuln()
    {
        var t = Quiet();
        var w = t.World;
        Assert.Equal(100f, t.Hero.Hp);
        w.Damage.ToHero(EntityId.None, 10f);
        w.Damage.ToHero(EntityId.None, 10f);                       // 같은 틱 — 피격 무적
        t.Step();
        Assert.Equal(90f, t.Hero.Hp);
        Assert.Equal(1, Cues(w, CueKind.HeroHurt));
        w.Damage.ToHero(EntityId.None, 10f);                       // 0.25s 안
        t.Step();
        Assert.Equal(90f, t.Hero.Hp);
        Assert.Equal(1, Cues(w, CueKind.HeroHurt));
        t.Step(20);
        w.Damage.ToHero(EntityId.None, 10f);
        t.Step();
        Assert.Equal(80f, t.Hero.Hp);
        Assert.Equal(2, Cues(w, CueKind.HeroHurt));
    }

    [Fact]
    public void God_NoDamage_ButKnockback()
    {
        var t = Quiet();
        t.World.Options = new RunOptions { God = true };
        t.World.Damage.ToHero(EntityId.None, 50f, new Vector2(1, 0), 40f);
        t.Step();
        Assert.Equal(100f, t.Hero.Hp);
        Assert.True(t.Hero.KnockbackTime > 0f);
        Assert.True(t.Hero.KnockbackVel.X > 0f);
    }

    [Fact]
    public void VictoryPending_IgnoresHeroDamage()
    {
        var t = Quiet();
        t.World.Outcome = RunOutcome.VictoryPending;
        t.World.Damage.ToHero(EntityId.None, 50f);
        t.Step();
        Assert.Equal(100f, t.Hero.Hp);
    }

    [Fact]
    public void Armor_SubtractsMin1_AndDeathSignals()
    {
        var t = Quiet();
        t.Hero.Hp = 5f;
        t.World.Damage.ToHero(EntityId.None, 3f);
        t.Step();
        Assert.Equal(2f, t.Hero.Hp);
        t.Step(20);
        t.World.Damage.ToHero(EntityId.None, 30f);
        t.Step();
        Assert.True(t.Hero.Dead);
        Assert.Equal(1, Cues(t.World, CueKind.HeroDied));
        Assert.Equal(ClipKind.Die, t.Hero.Anim.Clip);
    }

    [Fact]
    public void EnteringEnemiesOnly_MissileWaits_PoolDoesNothing()
    {
        var t = CombatKit.World(configure: b => b.WithPresentation());
        var w = t.World;
        CombatKit.ClearWeapons(w);
        CombatKit.SetWeapon(w, 0, CombatKit.Mm, 8);
        var e = t.AddEnemy(t.Hero.Pos + new Vector2(80, 0), CombatKit.Skeleton, LifeState.Entering);
        Core.Sim.Projectiles.HeroShots.Pool(w, 1, null, e.Pos, 60f, 5f, 0.5f, 10f, 0f);
        t.Step(120);
        Assert.Equal(0, w.Projectiles.LiveCount);
        Assert.Equal(0, Cues(w, CueKind.WeaponFired));
        Assert.Equal(20f, e.Hp);
    }

    [Fact]
    public void WeaponFired_OnePerActivation_EvenWithBurst()
    {
        var t = CombatKit.World(configure: b => b.WithPresentation());
        t.HoldSpells();   // 2026-11-29 자동 무기 없음 — 주문 키를 누른 채로
        var w = t.World;
        CombatKit.ClearWeapons(w);
        CombatKit.SetWeapon(w, 0, CombatKit.Mm, 8);                // 4발, 0.08s 간격
        for (var i = 0; i < 4; i++) t.AddEnemy(t.Hero.Pos + new Vector2(300 + i * 5, 0), CombatKit.Skeleton);
        t.Step(30);                                                 // 0.5s — 쿨 0.85 × 0.95 안
        Assert.Equal(1, Cues(w, CueKind.WeaponFired));
        Assert.Equal(1, Assert.Single(w.RunStats.Spells).Casts);
        var shots = 0;
        foreach (var p in w.Projectiles.Items) if (!p.Removed && p.Faction == Faction.Hero) shots++;
        Assert.Equal(4, shots);
    }

    [Fact]
    public void CastClip_AutoWeaponDoesNotPlay()
    {
        // 2026-11-17: 시전 동작은 키 주문만 — 자동 무기(매직 미사일)가 쏴도 서 있는 그림 그대로
        var t = CombatKit.World();
        t.AddEnemy(t.Hero.Pos + new Vector2(100, 0), CombatKit.Skeleton);
        t.Step(2);
        Assert.NotEqual(ClipKind.CastLightning, t.Hero.Anim.Clip);
    }

    // ── on_end(맞음·사거리 끝·장애물 — 셋 다 장판 하나) ─────────────────

    private static int EnemyHazards(World w)
    {
        var n = 0;
        foreach (var h in w.Hazards.Items) if (!h.Removed && h.Faction == Faction.Enemy) n++;
        return n;
    }

    [Fact]
    public void OnEnd_PoolLandingCueOnlyOnceAtImpact()
    {
        var t = Quiet();
        var w = t.World;
        var pool = new EffectDef { Id = "fx_poison_pool" };
        var glob = CombatKit.PjAcid with
        {
            OnEnd = CombatKit.PjAcid.OnEnd! with { Effect = new EffectRef { Effect = DefRef<EffectDef>.To(pool) } }
        };
        w.Spawner.SpawnProjectile(new EnemyProjectileSpawn(glob, t.Hero.Pos + new Vector2(100, 0), -Vector2.UnitX, 5, EntityId.None));
        Assert.Equal(0, Cues(w, CueKind.ProjectileLanded));
        t.Step(60);
        Assert.Equal(1, Cues(w, CueKind.ProjectileLanded));
        var landed = w.Presentation.Cues.AsSpan().ToArray().Single(c => c.Kind == CueKind.ProjectileLanded);
        Assert.Same(pool, landed.Subject);
        Assert.Equal(w.Hazards.Items[0].Pos, landed.Pos);
    }

    [Fact]
    public void OnEnd_OnHeroHit_OneHazard()
    {
        var t = Quiet(presentation: false);
        var w = t.World;
        w.Spawner.SpawnProjectile(new EnemyProjectileSpawn(CombatKit.PjAcid, t.Hero.Pos + new Vector2(100, 0), new Vector2(-1, 0), 5, EntityId.None));
        t.Step(30);                                                 // (100 − 21)px / 200 ≈ 0.4s 에 맞음 — 장판 첫 틱은 피격 무적 안
        Assert.Equal(95f, t.Hero.Hp);
        Assert.Equal(0, w.Projectiles.LiveCount);
        Assert.Equal(1, EnemyHazards(w));
        var h = w.Hazards.Items.ToArray().Single(x => !x.Removed);
        Assert.Equal(3f, h.TickDamage);                             // 쏜 적이 없으면 정의 피해 그대로
        Assert.True(Vector2.Distance(h.Pos, t.Hero.Pos) < 30f);
    }

    [Fact]
    public void OnEnd_AtRangeEnd_OneHazard()
    {
        var t = Quiet(presentation: false);
        var w = t.World;
        var start = t.Hero.Pos + new Vector2(0, 40);
        w.Spawner.SpawnProjectile(new EnemyProjectileSpawn(CombatKit.PjAcid, start, new Vector2(0, 1), 5, EntityId.None));
        t.Step(120);                                                // 340px / 200 = 1.7s
        Assert.Equal(0, w.Projectiles.LiveCount);
        Assert.Equal(1, EnemyHazards(w));
        var h = w.Hazards.Items.ToArray().Single(x => !x.Removed);
        Assert.InRange(Vector2.Distance(h.Pos, start), 335f, 345f);
        Assert.Equal(100f, t.Hero.Hp);
    }

    [Fact]
    public void OnEnd_AtObstacle_OneHazard_BeforeWall()
    {
        TestWorld? t = null;
        t = CombatKit.World(configure: b => b.Setup(w => w.Nav = new WallNav(w.Nav, w.Hero.Pos.X - 120f)));
        var world = t.World;
        CombatKit.ClearWeapons(world);
        var start = t.Hero.Pos + new Vector2(-40, 0);
        world.Spawner.SpawnProjectile(new EnemyProjectileSpawn(CombatKit.PjAcid, start, new Vector2(-1, 0), 5, EntityId.None));
        t.Step(60);
        Assert.Equal(0, world.Projectiles.LiveCount);
        Assert.Equal(1, EnemyHazards(world));
        var h = world.Hazards.Items.ToArray().Single(x => !x.Removed);
        Assert.True(h.Pos.X >= t.Hero.Pos.X - 120f - 0.5f);
        Assert.InRange(h.Pos.X, t.Hero.Pos.X - 125f, t.Hero.Pos.X - 70f);
    }

    [Theory]
    [InlineData(Element.Fire)]
    [InlineData(Element.Cold)]
    [InlineData(Element.Lightning)]
    [InlineData(Element.Magic)]
    [InlineData(Element.Fire, true)]
    [InlineData(Element.Cold, false, false)]
    public void WallImpact_OnlyWhenElementReachesWall(Element element, bool enemyFirst = false, bool presentation = true)
    {
        var t = Quiet(presentation);
        var w = t.World;
        var origin = t.Hero.Pos;
        w.Nav = new WallNav(w.Nav, origin.X + 120f);
        if (enemyFirst) t.AddEnemy(origin + new Vector2(65f, 0f), CombatKit.Skeleton);
        var p = w.Projectiles.Add();
        p.Def = CombatKit.PjMm;
        p.Weapon = CombatKit.MagicMissile() with { Element = element };
        p.Faction = Faction.Hero;
        p.Pos = p.PrevPos = origin;
        p.Motion = MotionKind.Straight;
        p.Vel = new Vector2(150f / World.Dt, 0f);
        p.Radius = 6f;
        p.RangeLeft = 300f;
        p.TimeLeft = p.Duration = 1f;
        p.PierceLeft = 1;
        p.Damage = 1f;
        t.Step(2);
        Assert.Equal(0, w.Projectiles.LiveCount);
        var marks = w.Presentation.WallImpacts.AsSpan();
        if (enemyFirst || !presentation || element == Element.Magic)
        {
            Assert.True(marks.IsEmpty);
            return;
        }
        Assert.Equal(1, marks.Length);
        Assert.Equal(element, marks[0].Element);
        Assert.InRange(marks[0].Pos.X - origin.X, 118f, 120f);
        w.Presentation.Clear();
        Assert.True(w.Presentation.WallImpacts.AsSpan().IsEmpty);
    }

    [Fact]
    public void OnEnd_DamageFixedAtFire_FromOwnerMultiplier()
    {
        var t = Quiet(presentation: false);
        var w = t.World;
        var archer = t.AddEnemy(t.Hero.Pos + new Vector2(300, 300), CombatKit.Skeleton);
        archer.DamageMul = 2f;
        w.Spawner.SpawnProjectile(new EnemyProjectileSpawn(CombatKit.PjAcid, t.Hero.Pos + new Vector2(0, 40), new Vector2(0, 1), 5, archer.Id));
        archer.DamageMul = 10f;                                     // 날아가는 동안 바뀌어도 발사 순간 값
        t.Step(120);
        var h = w.Hazards.Items.ToArray().Single(x => !x.Removed);
        Assert.Equal(6f, h.TickDamage);
    }

    private static EffectRef GroundEffect(string id) => new() { Effect = DefRef<EffectDef>.To(new EffectDef { Id = id }) };

    [Fact]
    public void AcidIgnitesOnceEvenWithTwoOverlappingLavaPools()
    {
        var t = Quiet();
        var w = t.World;
        var pos = t.Hero.Pos + new Vector2(100, 0);
        w.Spawner.SpawnHazard(new HazardSpawn(GroundEffect("fx_poison_pool"), pos, 40, 3, .5f, 0, Faction.Enemy, EntityId.None));
        var lava = new HazardSpawn(GroundEffect("fx_meteor_fire"), pos + new Vector2(40, 0), 40, 3, .5f, 1, Faction.Hero, EntityId.None);
        w.Spawner.SpawnHazard(lava);
        t.Step(15);
        Assert.Equal(0, Cues(w, CueKind.LavaIgnition));
        w.Spawner.SpawnHazard(lava);
        t.Step(60);
        Assert.Equal(1, Cues(w, CueKind.LavaIgnition));
        var cue = w.Presentation.Cues.AsSpan().ToArray().Single(c => c.Kind == CueKind.LavaIgnition);
        Assert.Equal(pos + new Vector2(20, 0), cue.Pos);
    }

    [Fact]
    public void LightningWallArcsOnceAcrossSegmentsEnemiesAndDamageTicks()
    {
        var t = Quiet();
        var w = t.World;
        var pos = t.Hero.Pos + new Vector2(100, 0);
        var wall = new HazardSpawn(GroundEffect("fx_lightning_wall"), pos, 40, 3, .3f, 1, Faction.Hero, EntityId.None);
        w.Spawner.SpawnHazard(wall);
        w.Spawner.SpawnHazard(wall with { Pos = pos + new Vector2(20, 0) });
        t.Step(3);
        Assert.Equal(0, Cues(w, CueKind.WallArc));
        t.AddEnemy(pos, CombatKit.Skeleton);
        t.AddEnemy(pos + new Vector2(20, 0), CombatKit.Skeleton);
        t.Step(45);
        Assert.Equal(1, Cues(w, CueKind.WallArc));
        w.Spawner.SpawnHazard(wall);
        t.Step(3);
        Assert.Equal(2, Cues(w, CueKind.WallArc));
    }

    [Fact]
    public void Hazard_EnemySide_TicksOnHero()
    {
        var t = Quiet(presentation: false);
        var w = t.World;
        w.Spawner.SpawnHazard(new HazardSpawn(null, t.Hero.Pos, 40f, 2f, 0.5f, 4, Faction.Enemy, EntityId.None));
        t.Step(62);                                                 // 만든 다음 틱부터: 틱 1·31·61(간격 0.5s > 무적 0.25s)
        Assert.Equal(100f - 3 * 4f, t.Hero.Hp);
    }

    // 길게 깔린 장판은 어디에 서 있어도 한 번씩만 맞고, 다 차오르기 전에는 다치지 않는다.
    [Theory]
    [InlineData(0f, 0f, true)]
    [InlineData(100f, 30f, true)]
    [InlineData(200f, 0f, true)]
    [InlineData(100f, 60f, false)]
    [InlineData(260f, 0f, false)]
    public void Hazard_LongPool_RisesThenTicksAlongItsLength(float along, float aside, bool hit)
    {
        var t = Quiet(presentation: false);
        var w = t.World;
        w.Spawner.SpawnHazard(new HazardSpawn(null, t.Hero.Pos - new Vector2(along, aside), 30f, 2f, 0.5f, 4, Faction.Enemy, EntityId.None,
            Span: new Vector2(200f, 0f), Rise: 0.5f));
        t.Step(29);
        Assert.Equal(100f, t.Hero.Hp);
        t.Step(20);
        Assert.Equal(hit ? 96f : 100f, t.Hero.Hp);
        t.Step(110);
        Assert.Equal(0, w.Hazards.LiveCount);
    }

    [Fact]
    public void Telegraph_BlastAtEnd_HitsHeroInside()
    {
        var t = Quiet(presentation: false);
        var w = t.World;
        w.Spawner.SpawnTelegraph(new TelegraphSpawn(null, TelegraphShape.Circle, t.Hero.Pos + new Vector2(20, 0), default, 60f, 0.5f, Faction.Enemy,
                                                    EntityId.None, new BlastSpec(60f, 25)));
        t.Step(20);
        Assert.Equal(100f, t.Hero.Hp);
        t.Step(20);
        Assert.Equal(75f, t.Hero.Hp);
        Assert.Equal(0, w.Telegraphs.LiveCount);
    }

    [Fact]
    public void HostileQuery_ReturnsHeroOnly_ForEnemySide()
    {
        var t = Quiet(presentation: false);
        var w = t.World;
        Assert.True(w.Hostiles.TryNearestHostile(Faction.Enemy, t.Hero.Pos + new Vector2(10, 0), 50f, out var id, out var pos));
        Assert.Equal(EntityId.Hero, id);
        Assert.Equal(t.Hero.Pos, pos);
        Assert.False(w.Hostiles.TryNearestHostile(Faction.Enemy, t.Hero.Pos + new Vector2(100, 0), 50f, out _, out _));
        Assert.False(w.Hostiles.TryNearestHostile(Faction.Hero, t.Hero.Pos, 50f, out _, out _));
    }

    [Fact]
    public void HeroHit_UsesAttackerWhenKnockbackIsMissing()
    {
        var t = Quiet();
        var e = t.AddEnemy(t.Hero.Pos + new Vector2(200, 0), CombatKit.Skeleton);
        t.World.Damage.ToHero(e.Id, 7f, flags: DamageFlags.Chill);
        t.Step();
        var hit = t.World.Presentation.DamageNumbers.AsSpan()[0];
        Assert.True(hit.ToHero && hit.Impact.Bleeds);
        Assert.Equal(Element.Cold, hit.Impact.Element);
        Assert.True(hit.Impact.Direction.X < -0.9f);
        Assert.True(hit.Impact.Height > 0f);
    }

    [Fact]
    public void LethalHit_PreservesImpactAfterRemoval()
    {
        var t = Quiet();
        var e = t.AddEnemy(t.Hero.Pos + new Vector2(200, 0), CombatKit.Skeleton);
        var target = e.Id;
        e.BodyTop = 84f;
        var bleeds = e.Def.Bleeds;
        t.World.Damage.ToEnemy(target, 100f, 0f, 0f, 0, new Vector2(0f, -3f), flags: DamageFlags.Cold);
        t.Step();
        Assert.False(t.World.Enemies.TryGet(target, out _));
        var hit = t.World.Presentation.DamageNumbers.AsSpan()[0];
        Assert.Equal(target, hit.Target);
        Assert.Equal(-Vector2.UnitY, hit.Impact.Direction);
        Assert.Equal(84f, hit.Impact.Height);
        Assert.Equal(Element.Cold, hit.Impact.Element);
        Assert.Equal(bleeds, hit.Impact.Bleeds);
    }

    [Theory]
    [InlineData("meteor", true)]
    [InlineData("ground_pool", false)]
    public void FissureHit_OnlyOnMeteorPoolTicks(string pattern, bool showEmbers)
    {
        var t = Quiet();
        var w = t.World;
        w.Hero.Weapons[0] = new WeaponSlot { Def = CombatKit.Fireball() with { Pattern = pattern }, Level = 1, Cooldown = 999f };
        var e = t.AddEnemy(t.Hero.Pos + new Vector2(200, 0), CombatKit.Skeleton);
        e.Hp = e.MaxHp = 1000f;
        Core.Sim.Projectiles.HeroShots.Pool(w, 0, null, e.Pos, 45f, 3f, 0.5f, 18f, 0f);
        t.Step(); // 생성 틱에는 장판 판정이 없다.
        Assert.Empty(w.Presentation.DamageNumbers.AsSpan().ToArray());
        t.Step();
        var hit = Assert.Single(w.Presentation.DamageNumbers.AsSpan().ToArray());
        Assert.True(e.Radius > 0f);
        Assert.Equal(showEmbers ? e.Radius : 0f, hit.FissureHitRadius);
        Assert.Equal(default, hit.Impact);
    }

    [Fact]
    public void FirePoolAndBurn_KeepFirstContactAndDirectHitWithoutRepeatingHurt()
    {
        var t = Quiet();
        var w = t.World;
        var fire = CombatKit.Fireball() with { Element = Element.Fire, Burn = BurnMode.All };
        w.Hero.Weapons[0] = new WeaponSlot { Def = fire, Level = 1, Cooldown = 999f };
        var e = t.AddEnemy(t.Hero.Pos + new Vector2(200, 0), CombatKit.Skeleton);
        e.Hp = e.MaxHp = 1000f;
        void Hit(DamageFlags flags, int sounds)
        {
            w.Presentation.Clear();
            float before = e.Hp;
            w.Damage.ToEnemy(e.Id, 12f, 0f, 0f, 0, flags: flags);
            t.Step();
            Assert.True(e.Hp < before);
            Assert.Single(w.Presentation.DamageNumbers.AsSpan().ToArray());
            Assert.Equal(sounds, Cues(w, CueKind.EnemyHit));
        }
        Hit(DamageFlags.FromHazard, 1);
        Hit(DamageFlags.Burn, 0);
        Hit(DamageFlags.FromHazard, 0);
        Hit(DamageFlags.None, 1);
        e.BurnTime = 0;
        Hit(DamageFlags.FromHazard, 1);
    }

    [Theory]
    [InlineData(DamageFlags.FromHazard)]
    [InlineData(DamageFlags.Burn)]
    [InlineData(DamageFlags.Poison)]
    public void PeriodicDamage_ShowsNumberWithoutImpact(DamageFlags flags)
    {
        var t = Quiet();
        var e = t.AddEnemy(t.Hero.Pos + new Vector2(200, 0), CombatKit.Skeleton);
        t.World.Damage.ToEnemy(e.Id, 7f, 0f, 0f, 0, flags: flags);
        t.Step();
        var hit = t.World.Presentation.DamageNumbers.AsSpan()[0];
        Assert.True(hit.Value > 0);
        Assert.Equal(default, hit.Impact);
    }

    [Fact]
    public void PerfectDodge_RequiresDamageAndCountsOncePerDash()
    {
        var t = Quiet();
        var w = t.World;
        w.RunStats.Blinks++;
        t.Hero.BlinkInvulnTime = 0.2f;
        w.Damage.ToHero(EntityId.None, 12f, flags: DamageFlags.NoDamage);
        t.Step();
        Assert.Equal(0, w.RunStats.PerfectDodges);
        w.Damage.ToHero(EntityId.None, 12f);
        w.Damage.ToHero(EntityId.None, 8f);
        t.Step();
        w.Damage.ToHero(EntityId.None, 12f);
        t.Step();
        Assert.Equal(1, w.RunStats.PerfectDodges);
        Assert.Equal(100f, t.Hero.Hp);
        w.RunStats.Blinks++;
        w.Damage.ToHero(EntityId.None, 5f, flags: DamageFlags.IgnoreInvuln);
        t.Step();
        Assert.Equal(1, w.RunStats.PerfectDodges);
        Assert.Equal(5f, w.RunStats.DamageTaken);
    }

    [Fact]
    public void SpellTotals_AreSeparateWhenSlotIsReused()
    {
        var t = Quiet();
        var w = t.World;
        var enemy = t.AddEnemy(t.Hero.Pos + new Vector2(200, 0), CombatKit.Skeleton);
        CombatKit.SetWeapon(w, 0, CombatKit.Mm, 2);
        w.Damage.ToEnemy(enemy.Id, 7f, 0f, 0f, 0);
        t.Step();
        CombatKit.SetWeapon(w, 0, CombatKit.Fb, 1);
        w.Damage.ToEnemy(enemy.Id, 24f, 0f, 1f, 0);
        t.Step();
        var stats = w.RunStats;
        Assert.Equal(new SpellTally(CombatKit.Mm, 2, 0, 0, 7), stats.Spells[0]);
        Assert.Equal(CombatKit.Fb, stats.Spells[1].Id);
        Assert.Equal(1, stats.Spells[1].Kills);
        Assert.Equal(2, stats.Hits);
        Assert.Equal(1, stats.Crits);
        Assert.Equal(stats.Spells[1].Damage, stats.MaxHit);
        Assert.Equal(stats.DamageByWeapon[0], stats.DamageDealt);
    }

    [Fact]
    public void FatalHit_OnlyRecordedAfterDeathDefianceIsSpent()
    {
        var t = Quiet();
        var w = t.World;
        var enemy = t.AddEnemy(t.Hero.Pos + new Vector2(200, 0), CombatKit.Skeleton);
        w.RunStats.DeathDefiance = 1;
        w.Damage.ToHero(enemy.Id, 200, cause: DamageCause.Projectile);
        t.Step();
        Assert.Null(w.FatalEnemy);
        Assert.Null(FallenData.From(w, "act", 1, 1));
        Assert.Equal(40f, w.RunStats.Healing);
        w.Damage.ToHero(enemy.Id, 90, flags: DamageFlags.IgnoreInvuln, cause: DamageCause.Charge);
        t.Step();
        Assert.Equal(enemy.Def.Name, w.FatalEnemy);
        Assert.Equal(DamageCause.Charge, w.FatalCause);
        var fallen = FallenData.From(w, "act", 3, 7)!;
        Assert.Equal((enemy.Def.Id, "act", 3, 7), (fallen.Killer, fallen.Act, fallen.Room, fallen.Level));
        Assert.Equal(HeroLook.Key(w.Hero.Equipment, w.Defs), fallen.Look);
        Assert.Empty(fallen.Spells);
    }

    [Fact]
    public void FallenData_KeepsSpellsInSlotOrder()
    {
        var w = CombatKit.World().World;
        var held = Enumerable.Range(0, WeaponSlots.SlotCount).Select(i => w.Hero.Weapons[i]).Where(s => s.Def is not null).ToArray();
        Assert.NotEmpty(held);
        w.Hero.Dead = true;
        Assert.Equal(held.Select(s => new FallenSpell(s.Def!.Id, s.Level)), FallenData.From(w, "act", 1, 1)!.Spells);
    }

    [Fact]
    public void DamageByWeapon_SumsPerSlot()
    {
        var t = Quiet(presentation: false);
        var e = t.AddEnemy(t.Hero.Pos + new Vector2(200, 0), CombatKit.Skeleton);
        t.World.Damage.ToEnemy(e.Id, 7f, 0f, 0f, 4);
        t.Step();
        Assert.Equal(7f, t.World.RunStats.DamageByWeapon[4]);
        Assert.Equal(13f, e.Hp);
    }

    /// <summary>페이즈 전환 무적(WP4 <c>InvulnUntilTick</c>) 동안은 피해 요청을 버린다 — 그 틱이 지나면 다시 받는다(통합 때 이음).</summary>
    [Fact]
    public void EnemyPhaseInvuln_IgnoresDamageUntilTick()
    {
        var t = Quiet(presentation: false);
        var e = t.AddEnemy(t.Hero.Pos + new Vector2(200, 0), CombatKit.Skeleton);
        e.InvulnUntilTick = t.World.Tick + 2;
        t.World.Damage.ToEnemy(e.Id, 7f, 0f, 0f, 0);
        t.Step();
        Assert.Equal(20f, e.Hp);
        Assert.Equal(0f, t.World.RunStats.DamageByWeapon[0]);
        t.Step();
        t.World.Damage.ToEnemy(e.Id, 7f, 0f, 0f, 0);
        t.Step();
        Assert.Equal(13f, e.Hp);
    }
}
