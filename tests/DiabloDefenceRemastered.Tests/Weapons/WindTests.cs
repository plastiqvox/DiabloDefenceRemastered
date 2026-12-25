using DiabloDefenceRemastered.Core.Data.Loading;
using DiabloDefenceRemastered.Core.Modules;
using DiabloDefenceRemastered.Core.Sim.Projectiles;
using DiabloDefenceRemastered.Core.Sim.Weapons;
using DiabloDefenceRemastered.Tests.Combat;
using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Weapons;

/// <summary>
/// 바람 원소(2026-12-04 사용자 "드루이드 바람 마법을 다른 원소처럼 계층적으로"): 트위스터(서클 1)·토네이도(3)·허리케인(5),
/// 맞으면 밀치지 않고 회오리 쪽으로 끌어당김(<see cref="Elements.Pull"/>), 가벼운 해골은 약하고 무거운 좀비는 강함.
/// 2026-12-04 서클 2 사이클론 아머(막 — 패턴 ward)·서클 4 볼텍스(끌어당기는 장판).
/// </summary>
public class WindTests
{
    private static GameDefs RealDefs()
    {
        var context = GameModules.CreateContext();
        var data = DataLoader.Load(RealData.Dir, context.Parts, context.Validators);
        Assert.False(data.HasErrors, string.Join("\n", data.Errors));
        return data.Defs;
    }

    [Fact]
    public void RealData_WindLadder_Circles1To5_PullFromBase()
    {
        var defs = RealDefs();
        var ladder = defs.Weapons.All.Where(w => w.Element == Element.Wind).OrderBy(w => w.Circle).Select(w => (w.Id, w.Circle)).ToArray();
        Assert.Equal([("twister", 1), ("cyclone_armor", 2), ("tornado", 3), ("vortex", 4), ("hurricane", 5)], ladder);   // 2026-12-04 서클 2·4 채움
        Assert.Equal(10f, Elements.Pull(defs.Weapons.Get("twister")));
        Assert.Equal(18f, Elements.Pull(defs.Weapons.Get("tornado")));
        Assert.Equal(16f, Elements.Pull(defs.Weapons.Get("hurricane")));
        Assert.Equal(26f, Elements.Pull(defs.Weapons.Get("vortex")));   // 2026-12-07 끌어모아 터뜨림 — 1초 동안 세게
        Assert.Equal(0f, Elements.Pull(defs.Weapons.Get("firebolt")));          // 바람이 아니면 끌지 않음
        Assert.Equal(0f, Elements.Pull(null));
        Assert.Equal(Elements.WindPull, Elements.Pull(defs.Weapons.Get("twister") with { Base = new Dictionary<string, float>() }));   // pull 이 없으면 기본값
    }

    [Fact]
    public void RealData_SkeletonsWeak_ZombiesResist()
    {
        var defs = RealDefs();
        Assert.True(defs.Enemies.Get("skeleton").Resist!.Of(Element.Wind) < 0f);
        Assert.True(defs.Enemies.Get("burning_dead").Resist!.Of(Element.Wind) < 0f);
        Assert.True(defs.Enemies.Get("zombie").Resist!.Of(Element.Wind) > 0f);
        Assert.True(defs.Enemies.Get("skeleton_king").Resist!.Of(Element.Wind) > 0f);
    }

    /// <summary>회오리가 옆을 스치면 적은 회오리 가운데 쪽(길 안쪽)으로 끌리고, 끄는 거리는 pull 이하. 같은 탄을 바람이 아니게 하면 주인공 반대쪽으로 밀친다.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Twister_PullsTowardItsCenter_NonWindPushesAway(bool wind)
    {
        var defs = RealDefs();
        var t = CombatKit.World(defs, 7);
        var w = t.World;
        CombatKit.ClearWeapons(w);
        w.Hero.Facing = Vector2.UnitX;
        var real = defs.Weapons.Get("twister");
        var values = real.Base.ToDictionary(p => p.Key, p => p.Value);
        values["wander_angle"] = 0f;                                             // 곧게 — 스치는 자리를 정하려고
        values["stun"] = 0f;
        var spell = real with { Base = values, Targeting = Targetings.Part("facing", 480f), Element = wind ? Element.Wind : Element.Magic };
        w.Hero.Weapons[0] = new WeaponSlot { Def = spell, Level = 1 };
        var pattern = FirePatterns.Of(spell);
        var stats = WeaponStats.Resolve(spell, 1, w.Hero.Stats, pattern) with { Count = 1 };
        var enemy = t.AddEnemy(w.Hero.Pos + new Vector2(80f, 14f), "zombie");   // 길에서 아래로 14px 비켜 섬
        Assert.True(pattern.Fire(w, 0, ref w.Hero.Weapons[0], stats));
        var system = new ProjectilesSystem();
        for (var tick = 1; tick < 60 && w.Damage.Count == 0; tick++)
        {
            w.Tick = tick;
            system.Tick(w);
        }
        var hit = Assert.Single(w.Damage.Requests.AsSpan().ToArray(), r => r.Target == enemy.Id);
        if (wind)
        {
            Assert.True(hit.KnockbackDir.Y < 0f, $"{hit.KnockbackDir}");          // 위(회오리 길) 쪽으로
            Assert.InRange(hit.KnockbackDist, 0.01f, 10f);
        }
        else Assert.True(hit.KnockbackDir.X > 0f && hit.KnockbackDist == stats.Knockback, $"{hit.KnockbackDir} {hit.KnockbackDist}");
    }

    /// <summary>사이클론 아머: 최대 체력 × shield_pct 막이 피해를 먼저 받고, 다 깎이면 꺼져 그때부터 쿨이 흐른다(켜진 동안은 쿨이 멈춤).</summary>
    [Fact]
    public void CycloneArmor_AbsorbsUntilBroken_ThenCoolsDown()
    {
        var defs = RealDefs();
        var t = CombatKit.World(defs, 5);
        var w = t.World;
        CombatKit.ClearWeapons(w);
        CombatKit.SetWeapon(w, 0, "cyclone_armor", 1);
        t.HoldSpells();
        for (var i = 0; i < 40 && !w.Hero.Weapons[0].Pattern.Active; i++) t.Step();
        w.Command = default;
        Assert.True(w.Hero.Weapons[0].Pattern.Active);
        Assert.True(WardPattern.Active(w.Hero));
        var full = w.Hero.MaxHp * 0.25f;
        Assert.Equal(full, w.Hero.Shield, 0.01f);
        var hp = w.Hero.Hp;
        t.Step(30);
        Assert.True(w.Hero.Weapons[0].Cooldown > 0f);
        var held = w.Hero.Weapons[0].Cooldown;
        t.Step(30);
        Assert.Equal(held, w.Hero.Weapons[0].Cooldown);                 // 켜진 동안 쿨이 멈춤

        w.Damage.ToHero(EntityId.None, full + 10f, default, 0f);          // 막보다 10 큰 피해 — 막이 다 깎이고 나머지만 체력
        t.Step();
        Assert.Equal(0f, w.Hero.Shield);
        Assert.InRange(hp - w.Hero.Hp, 1f, 10f);
        t.Step();
        Assert.False(w.Hero.Weapons[0].Pattern.Active);
        t.Step(30);
        Assert.True(w.Hero.Weapons[0].Cooldown < held);                 // 꺼진 뒤 쿨이 흐름
    }

    /// <summary>볼텍스: 1초 동안 장판 안 적을 가운데로 끌어당기고(넉백 방향이 가운데, 거리 ≤ base.pull) 끝에 터져 피해·띄우기(HazardsSystem.EndBurst — 2026-12-07).</summary>
    [Fact]
    public void Vortex_PullsEnemiesTowardCenter_ThenBursts()
    {
        // 2026-12-07 사용자 "볼텍스는 끌어모아 터뜨림": 1초 동안 가운데로 끌어당기고(넉백이 가운데 쪽·pull 26 이하), 다 되는 틱에 가운데 반경(장판 × 0.55)에서 터져
        // burst_damage 를 주고 띄운다
        var defs = RealDefs();
        var t = CombatKit.World(defs, 5);
        var w = t.World;
        CombatKit.ClearWeapons(w);
        CombatKit.SetWeapon(w, 0, "vortex", 1);
        var still = defs.Enemies.Get("skeleton") with { Resist = null, Speed = 0f };
        var center = w.Hero.Pos + new Vector2(200f, 0f);
        var aim = t.AddEnemy(still, center);                               // 잡은 대상 = 장판 가운데
        var enemy = t.AddEnemy(still, center + new Vector2(60f, 20f));     // 옆에 선 적이 끌려 들어오나
        enemy.Hp = 1e6f;
        aim.Hp = 1e6f;
        w.Hero.TargetId = aim.Id;
        t.HoldSpells();
        var start = enemy.Pos;
        Vector2? at = null;
        var pulled = false;
        for (var i = 0; i < 3 * World.TicksPerSecond && enemy.LiftTime <= 0f; i++)
        {
            w.Hero.Hp = 100f;
            t.Step();
            foreach (var h in w.Hazards.Items)
                if (!h.Removed && h.WeaponSlot == 0)
                {
                    at = h.Pos;
                    Assert.True(h.BurstDamage > 0f && h.BurstRadius > 60f);
                }
            // 모으는 동안: 시험 월드엔 이동 시스템이 없어 자리는 그대로 — 넉백 속도가 장판 가운데를 향하고 pull(26) 이하
            if (at is { } c && enemy.KnockbackTime > 0f && enemy.LiftTime <= 0f && !pulled)
            {
                Assert.True(Vector2.Dot(enemy.KnockbackVel, c - start) > 0f, $"{enemy.KnockbackVel} 가운데 쪽 {c - start}");
                Assert.InRange(enemy.KnockbackVel.Length() * enemy.KnockbackTime, 1f, 26.01f);
                pulled = true;
            }
        }
        Assert.True(pulled);
        Assert.True(enemy.LiftTime > 0f);                                   // 터짐 — 띄움
        Assert.True(1e6f - enemy.Hp > 50f, $"{1e6f - enemy.Hp}");           // 터짐 피해(Lv1 60) — 모으는 동안은 피해 없음
    }

    /// <summary>바람 숙련(2026-12-04 사용자 "각 원소별 숙련 패시브"): 레벨마다 바람 피해 +8%·끌어당김 +2px. 끌어당김 보너스는 바람 무기에만(숙련만으로 다른 원소가 끌지 않음).</summary>
    [Fact]
    public void WindMastery_AddsWindDamageAndPull_OnlyForWind()
    {
        var defs = RealDefs();
        var mastery = defs.Passives.Get("wind_mastery");
        Assert.Equal(Element.Wind, mastery.Element);
        Assert.Equal(0.08f, mastery.PerLevel[StatKey.WindPct], 5);
        Assert.Equal(2f, mastery.PerLevel[StatKey.WindPull], 5);
        // 원소 숙련 넷이 모두 있음(불·냉기·번개·바람)
        Assert.All(new[] { "fire_mastery", "cold_mastery", "lightning_mastery", "wind_mastery" }, id => Assert.NotNull(defs.Passives.Get(id).Element));

        var w = CombatKit.World(defs, 7).World;
        w.Hero.Stats[StatKey.WindPull] = 10f;
        Assert.Equal(20f, Elements.Pull(w, defs.Weapons.Get("twister")));       // 10 + 10
        Assert.Equal(0f, Elements.Pull(w, defs.Weapons.Get("firebolt")));       // 바람이 아니면 0 그대로
        Assert.Equal(10f, Elements.Pull(defs.Weapons.Get("twister")));          // 정의만 보는 쪽은 숙련을 모름
    }

    /// <summary>
    /// 돌개바람(2026-12-04 사용자 "바람 원소 연계 패시브도"): 바람에 맞으면 휘말림(<c>CaughtTime</c>), 휘말린 적은 caught_pct 만큼 더 받고(어느 원소든),
    /// 휘말린 채 죽으면 그 자리에 바람 터짐 — 둘레 적이 피해를 받고 가운데로 끌린다(밖으로 밀지 않음).
    /// </summary>
    [Fact]
    public void WhirlBurst_CaughtTakesMore_DeathPullsNeighborsInward()
    {
        var defs = RealDefs();
        var passive = defs.Passives.Get("whirl_burst");
        Assert.Equal((Element.Wind, true), (passive.Element!.Value, passive.MetaLocked));
        Assert.DoesNotContain("whirl_burst", defs.Rules.Meta!.Milestones.First(m => m.Id == "ms_blackash").Unlocks);

        var t = CombatKit.World(defs, 9);
        var w = t.World;
        CombatKit.ClearWeapons(w);
        var still = defs.Enemies.Get("skeleton") with { Resist = null, Speed = 0f };
        var dead = t.AddEnemy(still, w.Hero.Pos + new Vector2(200f, 0f));
        var near = t.AddEnemy(still, w.Hero.Pos + new Vector2(250f, 10f));
        near.Hp = 1e6f;

        // 바람에 맞으면 휘말림, 휘말린 적은 다른 원소 피해도 caught_pct 만큼 더
        var hit = new DamageRequest(dead.Id, EntityId.None, Faction.Hero, 10f, 0f, 0f, -1, Vector2.Zero, 0f, DamageFlags.None);
        Elements.OnHit(w, dead, hit, Element.Wind);
        Assert.Equal(Elements.CaughtWindow, dead.CaughtTime);
        var plain = Elements.DamageMul(w, dead, hit, Element.Magic);
        w.Hero.Stats[StatKey.CaughtPct] = 0.25f;
        Assert.Equal(plain * 1.25f, Elements.DamageMul(w, dead, hit, Element.Magic), 4);

        // 휘말린 채 죽음 → 바람 터짐 예약(바람 원소) → 둘레 적은 가운데(죽은 자리) 쪽으로
        w.Hero.Stats[StatKey.WhirlBurst] = 30f;
        Procs.OnKill(w, dead);
        var proc = Assert.Single(w.Hero.PendingProcs);
        Assert.Equal((DamageFlags.Wind, Procs.WhirlEffect, Procs.WhirlRadius), (proc.Flags, proc.Effect, proc.Radius));
        t.Step(12);
        Assert.True(near.Hp < 1e6f);
        Assert.True(near.KnockbackTime > 0f && near.KnockbackVel.X < 0f, $"{near.KnockbackVel}");   // 죽은 자리(왼쪽)로 끌림

        // 휘말리지 않았으면 터지지 않음
        w.Hero.PendingProcs.Clear();
        dead.CaughtTime = 0f;
        Procs.OnKill(w, dead);
        Assert.Empty(w.Hero.PendingProcs);
    }

    /// <summary>
    /// 띄우기(2026-12-07 사용자 원소 역할 "바람은 맞히기 쉽고 사거리가 짧고 화력은 약간 낮게, 바람에 어울리는 CC"): 트위스터·토네이도는 기절 대신 <c>base.lift</c>.
    /// 일반 적은 맞으면 뜬다(기절과 같이 멈춤 + 뜬 시간), 보스는 뜨지 않고 둔화, 풀린 뒤 기절 면역 동안은 다시 뜨지 않는다. 사거리는 번개보다 짧다.
    /// </summary>
    [Fact]
    public void RealData_WindLifts_InsteadOfStun_ShortRange()
    {
        var defs = RealDefs();
        var twister = defs.Weapons.Get("twister");
        Assert.Equal(0.45f, twister.Base["lift"]);
        Assert.False(twister.Base.ContainsKey("stun"));
        Assert.Equal(0.6f, defs.Weapons.Get("tornado").Base["lift"]);
        Assert.False(defs.Weapons.Get("chain_lightning").Base.ContainsKey("stun"));   // CC 는 바람 몫(번개는 감전 확률만)
        Assert.True(twister.Base["range"] < defs.Weapons.Get("charged_bolt").Base["range"]);
        Assert.True(defs.Weapons.Get("tornado").Base["range"] < defs.Weapons.Get("chain_lightning").Base["range"]);

        var t = CombatKit.World(defs, 7);
        var w = t.World;
        CombatKit.ClearWeapons(w);
        CombatKit.SetWeapon(w, 0, "twister", 1);
        var zombie = t.AddEnemy(w.Hero.Pos + new Vector2(100f, 0f), "zombie");
        zombie.Hp = zombie.MaxHp = 1e6f;
        var hit = new DamageRequest(zombie.Id, EntityId.None, Faction.Hero, 1f, 0f, 0f, 0, Vector2.Zero, 0f, DamageFlags.None);
        Procs.OnHit(w, zombie, hit);
        Assert.True(zombie.Stunned);
        Assert.Equal(0.45f, zombie.LiftTime, 4);
        Assert.Equal(zombie.LiftTotal, zombie.LiftTime);
        zombie.StunTime = zombie.LiftTime = 0f;                       // 내려옴(이 시험 월드엔 기절을 줄이는 적 생각 단계가 없다) — 기절 면역은 남음
        Procs.OnHit(w, zombie, hit);                                  // 기절 면역 동안은 다시 뜨지 않고 둔화
        Assert.True(zombie.LiftTime <= 0f);
        Assert.Equal(Elements.LiftSlowPct, zombie.SlowPct, 4);

        var boss = t.AddEnemy(defs.Enemies.Get("zombie") with { Rank = DefRank.Boss }, w.Hero.Pos + new Vector2(-100f, 0f));
        Elements.Lift(boss, 0.45f);
        Assert.False(boss.Stunned);
        Assert.Equal(0f, boss.LiftTime);
        Assert.True(boss.SlowTime > 0f);
    }
}
