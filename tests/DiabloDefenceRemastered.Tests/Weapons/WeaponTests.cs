using DiabloDefenceRemastered.Core.Sim.Weapons;
using DiabloDefenceRemastered.Tests.Combat;

namespace DiabloDefenceRemastered.Tests.Weapons;

/// <summary>10.1 <c>Weapons</c> — <c>WeaponStats.Resolve</c>·조준 5종·패턴별 발사 결과·관통·튕김·적별 타격 간격·레벨 표 검사(13.5-2).</summary>
public class WeaponTests
{
    private static StatBlock Stats(params (StatKey Key, float Value)[] values)
    {
        var s = new StatBlock();
        foreach (var (k, v) in values) s[k] = v;
        return s;
    }

    // ── Resolve ──────────────────────────────────────────────────

    [Fact]
    public void Resolve_CountAddsProjectileCount_DamageIgnoresDamagePct()
    {
        var mm = CombatKit.MagicMissile();
        var r = WeaponStats.Resolve(mm, 5, Stats((StatKey.ProjectileCount, 1), (StatKey.DamagePct, 0.5f)), FirePatterns.Of(mm));
        Assert.Equal(4, r.Count);                                   // 3 + 1
        Assert.Equal(14f, r.Damage);                                // damage_pct 는 DamageMath 에서만
        Assert.Equal(0.5f, r.DamagePct);
        Assert.Equal(330f, r.Speed);
        Assert.Equal(360f, r.TurnRate);
        Assert.Equal(0.08f, r.BurstInterval);
    }

    [Fact]
    public void Resolve_AreaPctOnlyOnDeclaredKeys()
    {
        var fb = CombatKit.Fireball();
        var r = WeaponStats.Resolve(fb, 1, Stats((StatKey.AreaPct, 0.2f)), FirePatterns.Of(fb));
        Assert.Equal(60f, r.Radius, 3);                             // radius 50 × 1.2
        var mm = CombatKit.MagicMissile();
        var m = WeaponStats.Resolve(mm, 1, Stats((StatKey.AreaPct, 0.2f)), FirePatterns.Of(mm));
        Assert.Equal(0f, m.Radius);                                 // homing 에 area 키 없음(그림 크기만)
        Assert.Equal(1.2f, m.AreaMul, 3);
        var orb = CombatKit.ArcaneOrbit();
        var o = WeaponStats.Resolve(orb, 1, Stats((StatKey.AreaPct, 0.2f), (StatKey.DurationPct, 0.5f)), FirePatterns.Of(orb));
        Assert.Equal(84f, o.OrbitRadius, 3);
        Assert.Equal(4.5f, o.Duration, 3);
    }

    [Fact]
    public void Resolve_CooldownCap_AndSurge()
    {
        var mm = CombatKit.MagicMissile();
        var p = FirePatterns.Of(mm);
        Assert.Equal(1.2f * 0.4f, WeaponStats.Resolve(mm, 1, Stats((StatKey.CooldownPct, 0.9f)), p).Cooldown, 4);
        Assert.Equal(1.2f * 0.2f, WeaponStats.Resolve(mm, 1, Stats((StatKey.CooldownPct, 0.5f)), p, surgePct: 0.5f).Cooldown, 4);
    }

    [Fact]
    public void Resolve_NullDuration_IsPermanent_NoDurationPct_NoCooldown()
    {
        var orb = CombatKit.ArcaneOrbit();
        var r = WeaponStats.Resolve(orb, 8, Stats((StatKey.DurationPct, 0.5f)), FirePatterns.Of(orb));
        Assert.True(r.Permanent);
        Assert.False(r.HasCooldown);
        Assert.Equal(5, r.Count);
    }

    [Fact]
    public void Resolve_Evolved_UsesBaseMaxLevelPlusOverride()
    {
        var mm = CombatKit.MagicMissile();
        var evo = new WeaponDef
        {
            Id = "t_storm", BaseWeapon = DefRef<WeaponDef>.To(mm),
            Override = new WeaponOverrideDef { Values = new Dictionary<string, System.Text.Json.JsonElement>
            {
                ["damage"] = System.Text.Json.JsonDocument.Parse("26").RootElement,
                ["turn_rate"] = System.Text.Json.JsonDocument.Parse("540").RootElement,
            } },
        };
        var r = WeaponStats.Resolve(evo, 1, Stats(), FirePatterns.Of(evo));
        Assert.Equal(26f, r.Damage);
        Assert.Equal(540f, r.TurnRate);
        Assert.Equal(4, r.Count);                                   // 재료 Lv8
    }

    // ── 조준 ─────────────────────────────────────────────────────

    [Fact]
    public void Targeting_Nearest_DistinctInOrder_ThenWraps_FallbackFacing()
    {
        var t = CombatKit.World();
        var w = t.World;
        var aim = Targetings.Create("nearest", 450f);
        var o = t.Hero.Pos;
        Assert.Equal(AimResult.Fallback, aim.Aim(w, o, 0, out var fp, out _));
        Assert.Equal(o + Vector2.Normalize(t.Hero.Facing) * 450f, fp);
        var far = t.AddEnemy(o + new Vector2(200, 0), CombatKit.Skeleton);
        var near = t.AddEnemy(o + new Vector2(0, 100), CombatKit.Skeleton);
        t.AddEnemy(o + new Vector2(500, 0), CombatKit.Skeleton);   // 반경 밖
        aim.Aim(w, o, 0, out _, out var a);
        aim.Aim(w, o, 1, out _, out var b);
        aim.Aim(w, o, 2, out _, out var c);
        Assert.Equal(near.Id, a);
        Assert.Equal(far.Id, b);
        Assert.Equal(near.Id, c);
    }

    [Fact]
    public void Targeting_Random_InRadius_Facing_None()
    {
        var t = CombatKit.World();
        var w = t.World;
        var o = t.Hero.Pos;
        var e1 = t.AddEnemy(o + new Vector2(100, 0), CombatKit.Skeleton);
        var e2 = t.AddEnemy(o + new Vector2(-100, 0), CombatKit.Skeleton);
        var random = Targetings.Create("random_in_radius", 400f);
        var seen = new HashSet<EntityId>();
        for (var i = 0; i < 20; i++)
        {
            Assert.Equal(AimResult.Target, random.Aim(w, o, i, out _, out var id));
            seen.Add(id);
        }
        Assert.Equal(new HashSet<EntityId> { e1.Id, e2.Id }, seen);
        Assert.Equal(AimResult.Fallback, Targetings.Create("facing", 300f).Aim(w, o, 0, out var fp, out _));
        Assert.Equal(o + Vector2.Normalize(t.Hero.Facing) * 300f, fp);
        Assert.Equal(AimResult.None, Targetings.Create("none", 0f).Aim(w, o, 0, out var np, out _));
        Assert.Equal(o, np);
    }

    [Fact]
    public void Targeting_Densest_Picks64pxCellWithMostEnemies()
    {
        var t = CombatKit.World();
        var w = t.World;
        var o = new Vector2(MathF.Floor(t.Hero.Pos.X / 64f) * 64f + 32f, MathF.Floor(t.Hero.Pos.Y / 64f) * 64f + 32f);
        t.PlaceHero(o);
        t.AddEnemy(o + new Vector2(128, 0), CombatKit.Skeleton);
        var cluster = o + new Vector2(-128, 64);
        for (var i = 0; i < 3; i++) t.AddEnemy(cluster + new Vector2(i * 8 - 8, 0), CombatKit.Skeleton);
        Assert.Equal(AimResult.Target, Targetings.Create("densest", 220f).Aim(w, o, 0, out var p, out _));
        Assert.Equal(cluster, p);
    }

    // ── 패턴 ─────────────────────────────────────────────────────

    private static List<Projectile> HeroShots(World w)
    {
        var list = new List<Projectile>();
        foreach (var p in w.Projectiles.Items) if (!p.Removed && p.Faction == Faction.Hero) list.Add(p);
        return list;
    }

    [Fact]
    public void Homing_NoTarget_Waits_ThenFiresWhenEnemyAppears()
    {
        var t = CombatKit.World();
        t.HoldSpells();   // 2026-11-29 자동 무기 없음 — 주문 키를 누른 채로
        t.Step(90);
        Assert.Empty(HeroShots(t.World));
        Assert.True(t.Hero.Weapons[0].Cooldown <= 0f);
        t.AddEnemy(t.Hero.Pos + new Vector2(300, 0), CombatKit.Skeleton);
        t.Step(2);
        Assert.Single(HeroShots(t.World));
    }

    [Fact]
    public void StraightExplode_CountShots_ExplosionHitsAllInRadiusOnce()
    {
        var t = CombatKit.World();
        t.HoldSpells();   // 2026-11-29 자동 무기 없음 — 주문 키를 누른 채로
        var w = t.World;
        CombatKit.ClearWeapons(w);
        CombatKit.SetWeapon(w, 0, CombatKit.Fb, 1);                // 반경 50, 피해 20
        var target = t.AddEnemy(t.Hero.Pos + new Vector2(200, 0), CombatKit.Skeleton);
        var side = t.AddEnemy(t.Hero.Pos + new Vector2(200, 40), CombatKit.Skeleton);
        var outside = t.AddEnemy(t.Hero.Pos + new Vector2(200, 120), CombatKit.Skeleton);
        t.Hero.Facing = new Vector2(1f, 0f);                        // 2026-11-29 소프트 타깃은 바라보는 쪽 — 정면의 target 을 고르게
        t.Step(1);
        Assert.Single(HeroShots(w));
        t.Step(40);
        Assert.Equal(0f, target.Hp);                                // 20 피해 = 죽음(첫 맞은 적도 폭발로 한 번)
        Assert.True(side.Hp <= 0f || side.Dead || side.Removed);
        Assert.Equal(20f, outside.Hp);
    }

    [Fact]
    public void Orbit_EvenSpacing_TangentVel_OffAfterDuration_ThenCooldown()
    {
        var t = CombatKit.World();
        t.HoldSpells();   // 2026-11-29 자동 무기 없음 — 주문 키를 누른 채로
        var w = t.World;
        CombatKit.ClearWeapons(w);
        CombatKit.SetWeapon(w, 0, CombatKit.Orbit, 1);             // 2개, 반경 70, 지속 3s, 쿨 4s
        t.Step(1);
        var orbs = HeroShots(w);
        Assert.Equal(2, orbs.Count);
        foreach (var p in orbs)
        {
            Assert.Equal(70f, Vector2.Distance(p.Pos, t.Hero.Pos), 2);
            Assert.Equal(0f, Vector2.Dot(Vector2.Normalize(p.Vel), Vector2.Normalize(p.Pos - t.Hero.Pos)), 3);   // 접선
        }
        Assert.Equal(-70f, Vector2.Dot(orbs[0].Pos - t.Hero.Pos, orbs[1].Pos - t.Hero.Pos) / 70f, 1);           // 맞은편
        t.Step(180);
        Assert.Empty(HeroShots(w));
        Assert.False(w.Hero.Weapons[0].Pattern.Active);
        t.Step(60 * 3);                                             // 쿨 4 × 0.95 = 3.8s 안
        Assert.Empty(HeroShots(w));
        t.Step(60);
        Assert.Equal(2, HeroShots(w).Count);
    }

    [Fact]
    public void Orbit_Permanent_NeverTurnsOff_LevelChangeRespawns()
    {
        var t = CombatKit.World();
        t.HoldSpells();   // 2026-11-29 자동 무기 없음 — 주문 키를 누른 채로
        var w = t.World;
        CombatKit.ClearWeapons(w);
        CombatKit.SetWeapon(w, 0, CombatKit.Orbit, 7);
        t.Step(1);
        Assert.Equal(5, HeroShots(w).Count);
        w.Hero.Weapons[0].Level = 8;                                // 상시
        t.Step(60 * 10);
        Assert.Equal(5, HeroShots(w).Count);
        Assert.True(w.Hero.Weapons[0].Pattern.Active);
        w.Hero.Stats[StatKey.ProjectileCount] = 0;
        w.Combat.Mods[(int)StatKey.ProjectileCount] = 1;            // 발 수 +1 → 그 자리에서 다시 띄움
        w.Combat.StatsDirty = true;
        t.Step(2);
        Assert.Equal(6, HeroShots(w).Count);
    }

    [Fact]
    public void Orbit_PerEnemyHitInterval()
    {
        var t = CombatKit.World();
        t.HoldSpells();   // 2026-11-29 자동 무기 없음 — 주문 키를 누른 채로
        var w = t.World;
        CombatKit.ClearWeapons(w);
        CombatKit.SetWeapon(w, 0, CombatKit.Orbit, 8);              // 피해 20, 적별 0.5s
        var e = t.AddEnemy(t.Hero.Pos + new Vector2(100, 0), CombatKit.Skeleton);
        e.Hp = e.MaxHp = 1000f;
        t.Step(60);                                                 // 1s 동안 5개가 지나가도 0.5s 마다 한 번
        var hits = (1000f - e.Hp) / 20f;
        Assert.InRange(hits, 2f, 3f);
    }

    [Fact]
    public void Pierce_NeverHitsSameEnemyTwice()
    {
        var t = CombatKit.World();
        var w = t.World;
        var shot = Core.Sim.Projectiles.HeroShots.Spawn(w, 0, w.Defs.Weapons.Get(CombatKit.Mm),
            WeaponStats.Resolve(w.Defs.Weapons.Get(CombatKit.Mm), 1, w.Hero.Stats, FirePatterns.Get("homing")), t.Hero.Pos, new Vector2(1, 0), 300f);
        shot.SpawnTick = w.Tick - 1;
        shot.PierceLeft = 5;
        CombatKit.ClearWeapons(w);
        var e = t.AddEnemy(t.Hero.Pos + new Vector2(60, 0), CombatKit.Skeleton);
        e.Hp = e.MaxHp = 1000f;
        t.Step(30);
        Assert.Equal(990f, e.Hp);
    }

    [Fact]
    public void Ricochet_BouncesToOtherEnemy_NotBack()
    {
        var t = CombatKit.World();
        var w = t.World;
        CombatKit.ClearWeapons(w);
        var arrow = CombatKit.MagicMissile() with { Id = "t_arrow", Pattern = "ricochet", Levels = new Dictionary<string, float?[]>
        {
            ["damage"] = [10], ["bounces"] = [2], ["cooldown"] = [5], ["count"] = [1],
        }, MaxLevel = 1, Base = new Dictionary<string, float> { ["speed"] = 500, ["lifetime"] = 3 } };
        var defs = CombatKit.Defs(extraWeapons: [arrow]);
        t = CombatKit.World(defs);
        t.HoldSpells();   // 2026-11-29 자동 무기 없음 — 주문 키를 누른 채로
        w = t.World;
        CombatKit.ClearWeapons(w);
        CombatKit.SetWeapon(w, 0, "t_arrow", 1);
        var a = t.AddEnemy(t.Hero.Pos + new Vector2(100, 0), CombatKit.Skeleton);
        var b = t.AddEnemy(t.Hero.Pos + new Vector2(150, 80), CombatKit.Skeleton);
        a.Hp = a.MaxHp = b.Hp = b.MaxHp = 1000f;
        t.Step(60);
        Assert.Equal(990f, a.Hp);
        Assert.Equal(990f, b.Hp);
    }

    [Fact]
    public void Fan_SpreadEvenly_AroundFacing()
    {
        var bow = CombatKit.MagicMissile() with { Id = "t_bow", Pattern = "fan", Targeting = Targetings.Part("facing", 300f), MaxLevel = 1,
            Levels = new Dictionary<string, float?[]> { ["damage"] = [8], ["count"] = [3], ["pierce"] = [2], ["cooldown"] = [5], ["spread"] = [30] },
            Base = new Dictionary<string, float> { ["speed"] = 520, ["lifetime"] = 0.9f } };
        var t = CombatKit.World(CombatKit.Defs(extraWeapons: [bow]));
        t.HoldSpells();   // 2026-11-29 자동 무기 없음 — 주문 키를 누른 채로
        var w = t.World;
        CombatKit.ClearWeapons(w);
        CombatKit.SetWeapon(w, 0, "t_bow", 1);
        t.Hero.Facing = new Vector2(1, 0);
        t.Step(1);
        var angles = HeroShots(w).Select(p => MathF.Atan2(p.Vel.Y, p.Vel.X) * 180f / MathF.PI).OrderBy(a => a).ToArray();
        Assert.Equal(3, angles.Length);
        Assert.Equal(-15f, angles[0], 2);
        Assert.Equal(0f, angles[1], 2);
        Assert.Equal(15f, angles[2], 2);
    }

    /// <summary>2026-11-29 stream(디아2 인페르노): 쏠 때 한 발 + burst_interval 마다 한 발씩 count 발, 발마다 spread 안에서 흔들림, 직선·관통·사거리.</summary>
    [Fact]
    public void Stream_EmitsOneFlamePerInterval_WobblesWithinSpread()
    {
        var flame = CombatKit.MagicMissile() with { Id = "t_flame", Pattern = "stream", Targeting = Targetings.Part("facing", 300f), MaxLevel = 1,
            Levels = new Dictionary<string, float?[]> { ["damage"] = [2], ["count"] = [6], ["pierce"] = [99], ["cooldown"] = [5], ["spread"] = [20] },
            Base = new Dictionary<string, float> { ["speed"] = 200, ["range"] = 150, ["burst_interval"] = 0.05f } };
        var t = CombatKit.World(CombatKit.Defs(extraWeapons: [flame]));
        t.HoldSpells();
        var w = t.World;
        CombatKit.ClearWeapons(w);
        CombatKit.SetWeapon(w, 0, "t_flame", 1);
        t.Hero.Facing = new Vector2(1, 0);
        t.Step(1);
        var first = HeroShots(w).Count();
        Assert.True(first >= 1);
        t.Step((int)MathF.Ceiling(6 * 0.05f / World.Dt) + 2);
        var shots = HeroShots(w).ToArray();
        Assert.Equal(6, shots.Length);
        Assert.All(shots, p => Assert.InRange(MathF.Abs(MathF.Atan2(p.Vel.Y, p.Vel.X) * 180f / MathF.PI), 0f, 10.01f));
        Assert.True(shots.Select(p => MathF.Round(MathF.Atan2(p.Vel.Y, p.Vel.X), 3)).Distinct().Count() > 1);   // 흔들림
        Assert.All(shots, p => Assert.Equal(99, p.PierceLeft));
    }

    /// <summary>
    /// 2026-12-02 채널 stream(사용자 "인페르노는 키를 누르는 동안 — 아우렐리온 솔처럼"): 누르는 동안 burst_interval 마다 한 발, 처음 mana_cost + 초당 mana_per_sec,
    /// 줄기는 이동 방향으로 turn_rate(도/초)씩 돌고, 떼면 멈추고 쿨이 돈다. 그동안 이동 배율은 channel_move_mul.
    /// </summary>
    [Fact]
    public void Stream_Channel_FiresWhileHeld_DrainsMana_TurnsTowardMove_StopsOnRelease()
    {
        var flame = CombatKit.MagicMissile() with { Id = "t_chan", Pattern = "stream", Targeting = Targetings.Part("facing", 300f), MaxLevel = 1, ManaCost = 10f,
            Levels = new Dictionary<string, float?[]> { ["damage"] = [1], ["count"] = [1], ["pierce"] = [99], ["cooldown"] = [0.5f], ["spread"] = [0] },
            Base = new Dictionary<string, float> { ["speed"] = 200, ["range"] = 150, ["burst_interval"] = 0.05f,
                                                   ["channel"] = 1, ["mana_per_sec"] = 20, ["channel_move_mul"] = 0.5f, ["turn_rate"] = 90 } };
        var t = CombatKit.World(CombatKit.Defs(extraWeapons: [flame]));
        var w = t.World;
        CombatKit.ClearWeapons(w);
        CombatKit.SetWeapon(w, 0, "t_chan", 1);
        w.Combat.Mods[(int)StatKey.MaxMana] = 100f;
        w.Combat.Mods[(int)StatKey.ManaRegen] = 0f;
        DiabloDefenceRemastered.Core.Sim.Heroes.HeroStats.Recompute(w);
        w.Hero.Mana = 100f;
        t.Hero.Facing = new Vector2(1, 0);
        void Step(Vector2 move, bool held)
        {
            w.Command = new PlayerCommand(move, held ? CommandButtons.Spell1 : CommandButtons.None);
            t.Step();
        }

        for (var i = 0; i < 60; i++) Step(Vector2.Zero, true);   // 1초
        ref var slot = ref w.Hero.Weapons[0];
        Assert.Equal(0, w.Hero.ChannelSlot);
        Assert.InRange(slot.Pattern.Counter, 19, 21);            // 0.05초마다 한 발
        Assert.Equal(100f - 10f - 20f, w.Hero.Mana, 0);          // 처음 10 + 초당 20
        Assert.Equal(0.5f, w.Hero.ChannelMoveMul);

        for (var i = 0; i < 30; i++) Step(new Vector2(0, 1), true);   // 아래로 걸으며 0.5초 — 초당 90도 → 45도
        Assert.Equal(45f, w.Hero.Weapons[0].Pattern.Angle * 180f / MathF.PI, 0);

        Step(Vector2.Zero, false);                                // 떼면 멈춤·쿨
        Assert.Equal(-1, w.Hero.ChannelSlot);
        Assert.False(w.Hero.Weapons[0].Pattern.Active);
        Assert.True(w.Hero.Weapons[0].Cooldown > 0f);
        var shots = w.Hero.Weapons[0].Pattern.Counter;
        for (var i = 0; i < 10; i++) Step(Vector2.Zero, false);
        Assert.Equal(shots, w.Hero.Weapons[0].Pattern.Counter);
    }

    /// <summary>2026-12-03 인페르노 "시전하는 동안 못 움직이게 — 천천히 걷는 것도 안 됨": channel_move_mul 0 이면 방향을 눌러도 제자리, 줄기만 그쪽으로 돈다. 떼면 다시 걷는다.</summary>
    [Fact]
    public void Stream_Channel_MoveMulZero_StandsButTurns()
    {
        var flame = CombatKit.MagicMissile() with { Id = "t_chan0", Pattern = "stream", Targeting = Targetings.Part("facing", 300f), MaxLevel = 1, ManaCost = 10f,
            Levels = new Dictionary<string, float?[]> { ["damage"] = [1], ["count"] = [1], ["pierce"] = [99], ["cooldown"] = [0.3f], ["spread"] = [0] },
            Base = new Dictionary<string, float> { ["speed"] = 200, ["range"] = 150, ["burst_interval"] = 0.05f,
                                                   ["channel"] = 1, ["mana_per_sec"] = 20, ["channel_move_mul"] = 0f, ["turn_rate"] = 90 } };
        var t = CombatKit.World(CombatKit.Defs(extraWeapons: [flame]));
        var w = t.World;
        CombatKit.ClearWeapons(w);
        CombatKit.SetWeapon(w, 0, "t_chan0", 1);
        w.Combat.Mods[(int)StatKey.MaxMana] = 100f;
        DiabloDefenceRemastered.Core.Sim.Heroes.HeroStats.Recompute(w);
        w.Hero.Mana = 100f;
        t.Hero.Facing = new Vector2(1, 0);
        void Step(Vector2 move, bool held)
        {
            w.Command = new PlayerCommand(move, held ? CommandButtons.Spell1 : CommandButtons.None);
            t.Step();
        }

        for (var i = 0; i < 10; i++) Step(Vector2.Zero, true);
        Assert.Equal(0, w.Hero.ChannelSlot);
        for (var i = 0; i < 30; i++) Step(new Vector2(0, 1), true);   // 아래를 눌러도 0.5초 제자리(이동 의도 Hold), 줄기는 45도
        Assert.Equal(MoveKind.Hold, w.Hero.Intent.Kind);
        Assert.Equal(45f, w.Hero.Weapons[0].Pattern.Angle * 180f / MathF.PI, 0);

        Step(Vector2.Zero, false);                                    // 떼면 짧은 쿨, 다시 걷는다
        Assert.Equal(-1, w.Hero.ChannelSlot);
        Assert.InRange(w.Hero.Weapons[0].Cooldown, 0.2f, 0.3f);
        Step(new Vector2(0, 1), false);
        Assert.Equal(MoveKind.Heading, w.Hero.Intent.Kind);
    }

    [Fact]
    public void GroundPool_HitsInRadius_PerEnemyInterval()
    {
        var pool = new WeaponDef { Id = "t_pool", Name = "t_pool", Pattern = "ground_pool", Targeting = Targetings.Part("densest", 220f), MaxLevel = 1,
            Levels = new Dictionary<string, float?[]> { ["tick_damage"] = [5], ["radius"] = [60], ["duration"] = [3], ["count"] = [1], ["cooldown"] = [10], ["slow_pct"] = [0] },
            Base = new Dictionary<string, float> { ["hit_interval"] = 0.5f } };
        var t = CombatKit.World(CombatKit.Defs(extraWeapons: [pool]));
        t.HoldSpells();   // 2026-11-29 자동 무기 없음 — 주문 키를 누른 채로
        var w = t.World;
        CombatKit.ClearWeapons(w);
        CombatKit.SetWeapon(w, 0, "t_pool", 1);
        var e = t.AddEnemy(t.Hero.Pos + new Vector2(100, 0), CombatKit.Skeleton);
        e.Hp = e.MaxHp = 1000f;
        t.Step(62);
        Assert.Equal(1000f - 3 * 5f, e.Hp);
    }

    // ── 13.5-2 ───────────────────────────────────────────────────

    [Fact]
    public void Validator_PassesOnSynthetic_FailsOnBadTables()
    {
        var ok = CombatKit.Defs();
        var ctx = new ValidationContext();
        new WeaponTableValidator().Validate(ok, ctx);
        Assert.Empty(ctx.Errors);

        var bad = CombatKit.MagicMissile() with { Id = "t_bad", Levels = new Dictionary<string, float?[]>
        {
            ["damage"] = [10, 9, 14, 14, 14, 18, 18, 22],                       // 줄어듦
            ["cooldown"] = [1.2f, 1.3f, 1.2f, 1.0f, 1.0f, 1.0f, 0.85f, null],   // 늘어남 + null
            ["count"] = [1, 2, 2],                                              // 길이
            ["pierce"] = [1, 1, 1, 1, 1, 2, 2, 2],
            ["radius"] = [1, 1, 1, 1, 1, 1, 1, 1],                              // 패턴 키 아님(speed 빠짐)
        } };
        var ctx2 = new ValidationContext();
        new WeaponTableValidator().Validate(CombatKit.Defs(extraWeapons: [bad]), ctx2);
        var messages = string.Join("\n", ctx2.Errors);
        Assert.Contains("t_bad", messages);
        Assert.Contains("줄었다", messages);
        Assert.Contains("늘었다", messages);
        Assert.Contains("null 은", messages);
        Assert.Contains("max_level", messages);
        Assert.Contains("'speed'", messages);
        Assert.Contains("levels.radius", messages);
    }
}
