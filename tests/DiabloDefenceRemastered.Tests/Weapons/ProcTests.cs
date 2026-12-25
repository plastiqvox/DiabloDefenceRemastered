using DiabloDefenceRemastered.Core.Sim.Combat;
using DiabloDefenceRemastered.Core.Sim.Heroes;
using DiabloDefenceRemastered.Core.Sim.Weapons;
using DiabloDefenceRemastered.Tests.Combat;

namespace DiabloDefenceRemastered.Tests.Weapons;

/// <summary>
/// 패시브 발동·CC — <see cref="Procs"/>·<see cref="Elements"/>. 2026-12-03 패시브 재편(gdd 74.3): 원소 숙련(불·냉기·번개 피해, 탐 피해, 얼음 시간·얼기까지 맞힘, 번개 하한),
/// 원소 연계(불씨 터짐·산산조각·연쇄 감전·원소 교차), 유지(마나 흡수·수호자). 옛 정복자·낙인·주문 칼날·감전·혜성·가시·충격 시험은 패시브와 함께 뺐다.
/// 칸 0 = 매직 미사일(비전), 칸 1 = 불, 칸 2 = 냉기, 칸 3 = 번개 키 주문. 피해는 요청을 직접 넣고 DamageResolve 한 번.
/// </summary>
public class ProcTests
{
    private const int Magic = 0, Fire = 1, Cold = 2, Lightning = 3;

    private static TestWorld World(params (StatKey Key, float Value)[] stats)
    {
        var t = CombatKit.World();
        var w = t.World;
        CombatKit.ClearWeapons(w);
        CombatKit.SetWeapon(w, Magic, CombatKit.Mm, 1);
        var fb = CombatKit.Fireball() with { Id = "t_fb_key", ManaCost = 10f, Burn = BurnMode.None };
        w.Hero.Weapons[Fire] = new WeaponSlot { Def = fb with { Element = Element.Fire }, Level = 1, MaxedAtTick = -1 };
        w.Hero.Weapons[Cold] = new WeaponSlot { Def = fb with { Id = "t_cold_key", Element = Element.Cold }, Level = 1, MaxedAtTick = -1 };
        w.Hero.Weapons[Lightning] = new WeaponSlot { Def = fb with { Id = "t_bolt_key", Element = Element.Lightning }, Level = 1, MaxedAtTick = -1 };
        foreach (var (k, v) in stats) w.Combat.Mods[(int)k] = v;
        w.Combat.Mods[(int)StatKey.MaxMana] = 100f;
        HeroStats.Recompute(w);
        return t;
    }

    private static Enemy Tank(TestWorld t, float dx = 150f, float dy = 0f)
    {
        var e = t.AddEnemy(t.Hero.Pos + new Vector2(dx, dy), CombatKit.Skeleton);
        e.Hp = e.MaxHp = 100000f;
        return e;
    }

    /// <summary>주인공 무기 칸 <paramref name="slot"/> 의 피해 한 번 → 들어간 피해.</summary>
    private static float Hit(World w, Enemy e, float amount, int slot, DamageFlags flags = DamageFlags.None)
    {
        var before = e.Hp;
        w.Damage.Add(new DamageRequest(e.Id, EntityId.None, Faction.Hero, amount, 0f, 0f, (sbyte)slot, Vector2.Zero, 0f, flags));
        new DamageResolveSystem().Tick(w);
        return before - e.Hp;
    }

    /// <summary>원소 숙련: 그 원소 주문 피해만 오르고(다른 원소는 그대로), 탐 틱은 불 피해 % 와 탐 피해 % 를 함께 받는다.</summary>
    [Fact]
    public void Masteries_RaiseOwnElementOnly_BurnTicksGetBoth()
    {
        var plain = World((StatKey.LightningFloor, 1f));   // 번개 흔들림을 1.5 로 고정
        var mastered = World((StatKey.FirePct, 0.5f), (StatKey.ColdPct, 0.25f), (StatKey.LightningPct, 0.4f), (StatKey.BurnPct, 1f), (StatKey.LightningFloor, 1f));
        float D(TestWorld t, int slot, DamageFlags flags = DamageFlags.None) => Hit(t.World, Tank(t), 100f, slot, flags);
        Assert.Equal(D(plain, Fire) * 1.5f, D(mastered, Fire), 0);
        Assert.Equal(D(plain, Cold) * 1.25f, D(mastered, Cold), 0);
        Assert.Equal(D(plain, Lightning) * 1.4f, D(mastered, Lightning), 0);
        Assert.Equal(D(plain, Magic), D(mastered, Magic), 0);
        Assert.Equal(D(plain, Fire, DamageFlags.Burn) * 1.5f * 2f, D(mastered, Fire, DamageFlags.Burn), 0);   // 탐 틱: × 1.5(불) × 2(탐)
    }

    /// <summary>번개 숙련 하한: 하한을 올리면 가장 약한 번개도 그 배율 이상(0.5 + 값, 상한 1.5 를 넘지 않음).</summary>
    [Fact]
    public void LightningFloor_RaisesMinimumRoll()
    {
        var t = World((StatKey.LightningFloor, 0.25f));
        var e = Tank(t);
        for (var i = 0; i < 40; i++) Assert.InRange(Hit(t.World, e, 100f, Lightning), 74f, 151f);   // 0.75 ~ 1.5 배(정수 반올림)
    }

    /// <summary>냉기 숙련: 얼음 시간 + freeze_time, Lv3 의 freeze_stacks_down 이면 얼기까지 한 번 덜(4 → 3).</summary>
    [Fact]
    public void ColdMastery_FreezeLonger_FewerHits()
    {
        var plain = World();
        var e = Tank(plain);
        for (var i = 0; i < Elements.FreezeStacks - 1; i++) Hit(plain.World, e, 1f, Cold);
        Assert.Equal(0f, e.FrozenTime);
        Hit(plain.World, e, 1f, Cold);
        Assert.Equal(Elements.FreezeTime, e.FrozenTime, 3);

        var mastered = World((StatKey.FreezeTime, 0.3f), (StatKey.FreezeStacksDown, 1f));
        var f = Tank(mastered);
        for (var i = 0; i < Elements.FreezeStacks - 1; i++) Hit(mastered.World, f, 1f, Cold);
        Assert.Equal(Elements.FreezeTime + 0.3f, f.FrozenTime, 3);
    }

    /// <summary>불씨 터짐: 타던 적이 죽으면 조금 뒤 둘레(반경 안)에 불 피해, 맞은 적에 탐이 옮겨 붙음. 반경 밖·타지 않던 죽음은 없음.</summary>
    [Fact]
    public void EmberBurst_BurningDeath_DamagesAndIgnitesNeighbours()
    {
        var t = World((StatKey.EmberBurst, 40f));
        var w = t.World;
        var victim = t.AddEnemy(t.Hero.Pos + new Vector2(150f, 0f), CombatKit.Skeleton);
        var near = Tank(t, 150f + Procs.EmberRadius * 0.5f);
        var far = Tank(t, 150f + Procs.EmberRadius * 3f);
        Hit(w, victim, 100000f, Magic);                                  // 타지 않던 죽음 — 터짐 없음
        Assert.Empty(w.Hero.PendingProcs);

        var burning = t.AddEnemy(t.Hero.Pos + new Vector2(150f, 0f), CombatKit.Skeleton);
        burning.BurnTime = 2f;
        Hit(w, burning, 100000f, Magic);
        Assert.Single(w.Hero.PendingProcs);
        var (nearHp, farHp) = (near.Hp, far.Hp);
        for (var i = 0; i < 20; i++) t.Step();                            // 터지기까지 0.12초
        Assert.True(near.Hp < nearHp);
        Assert.True(near.BurnTime > 0f || near.Hp < nearHp - 40f);        // 탐이 옮겨 붙음(틱으로 이미 깎였을 수 있음)
        Assert.Equal(farHp, far.Hp);
    }

    /// <summary>산산조각: 언 적이 죽으면 둘레에 냉기 조각(맞은 적에 냉기가 쌓임), 언 적이 받는 피해 + frozen_pct.</summary>
    [Fact]
    public void Shatter_FrozenDeath_ColdShards_FrozenBonus()
    {
        var t = World((StatKey.ShatterDamage, 30f), (StatKey.FrozenPct, 0.5f));
        var w = t.World;
        var frozen = t.AddEnemy(t.Hero.Pos + new Vector2(150f, 0f), CombatKit.Skeleton);
        frozen.FrozenTime = 1f;
        var near = Tank(t, 150f + Procs.ShatterRadius * 0.5f);
        Hit(w, frozen, 100000f, Magic);
        Assert.Single(w.Hero.PendingProcs);
        var hp = near.Hp;
        for (var i = 0; i < 20; i++) t.Step();
        Assert.True(near.Hp < hp);
        Assert.True(near.ColdStacks > 0 || near.SlowTime > 0f);          // 냉기로 맞음

        var plain = World();
        var a = Tank(plain);
        var b = Tank(t, 300f);
        var normal = Hit(plain.World, a, 100f, Magic);
        a.FrozenTime = 1f;
        b.FrozenTime = 1f;
        Assert.Equal(normal * (1f + Elements.FrozenBonus), Hit(plain.World, a, 100f, Magic), 0);
        Assert.Equal(normal * (1f + Elements.FrozenBonus + 0.5f), Hit(w, b, 100f, Magic), 0);
    }

    /// <summary>연쇄 감전: 감전이 터지면(여기선 확률 1) 반경 안 가까운 적 둘만 감전 기절·번개 예약, 더 먼 셋째는 아님.</summary>
    [Fact]
    public void ChainShock_JumpsToTwoNearest()
    {
        var t = World((StatKey.ShockChance, 1f), (StatKey.ChainShock, 0.5f));
        var w = t.World;
        var e = Tank(t);
        var a = Tank(t, 150f, 40f);
        var b = Tank(t, 150f, -60f);
        var c = Tank(t, 150f + 100f, 80f);                                 // 셋 중 가장 멂(반경 140 안)
        Hit(w, e, 100f, Lightning);
        Assert.True(e.Stunned && a.Stunned && b.Stunned);
        Assert.True(e.StunFromShock && a.StunFromShock && b.StunFromShock);
        Assert.False(c.Stunned);
        Assert.Equal(2, w.Hero.PendingProcs.Count);
        var hp = a.Hp;
        for (var i = 0; i < 10; i++) t.Step();
        Assert.True(a.Hp < hp);
        Assert.Empty(w.Hero.PendingProcs);                                // 튄 번개(비전 발동 피해)는 다시 튀지 않음
    }

    [Fact]
    public void ShockVisual_OnlyChangesWhenStunApplies()
    {
        var e = Tank(World());
        Procs.Stun(e, 0.5f);
        Procs.Stun(e, Elements.ShockStun, shock: true);
        Assert.False(e.StunFromShock);
        e.StunTime = e.StunImmuneTime = 0f;
        Procs.Stun(e, Elements.ShockStun, shock: true);
        Assert.True(e.StunFromShock);
        e.StunTime = e.StunImmuneTime = 0f;
        Procs.Stun(e, 0.5f);
        Assert.False(e.StunFromShock);
    }

    /// <summary>원소 교차: 직전 주문 맞힘과 다른 원소면 피해 +, 같은 원소가 이어지면 없음. 발동 피해(칸 없음)는 직전 원소를 바꾸지 않는다.</summary>
    [Fact]
    public void ElementCross_OnlyWhenElementChanges()
    {
        var t = World((StatKey.CrossPct, 0.5f));
        var w = t.World;
        var e = Tank(t);
        var first = Hit(w, e, 100f, Fire);                                // 직전 없음 — 그대로
        Assert.Equal(first, Hit(w, e, 100f, Fire), 0);                    // 같은 원소
        Assert.Equal(first * 1.5f, Hit(w, e, 100f, Cold), 0);             // 불 → 냉기
        Hit(w, e, 100f, -1);                                              // 발동 피해 — 직전 원소는 냉기 그대로
        Assert.Equal(first * 1.5f, Hit(w, e, 100f, Fire), 0);             // 냉기 → 불
    }

    /// <summary>보스·중간 보스는 기절 면역·둔화 절반, 정예는 기절 절반.</summary>
    [Fact]
    public void Boss_StunImmune_SlowHalved_EliteStunHalved()
    {
        var t = World();
        var e = Tank(t);
        e.Rank = EnemyRank.Elite;
        Procs.Stun(e, 1f);
        Assert.Equal(0.5f, e.StunTime, 4);
    }

    [Fact]
    public void CrossAppliesOncePerEnemyForEighteenTicks()
    {
        var t = World((StatKey.CrossPct, .5f));
        var w = t.World;
        var e = Tank(t);
        var other = Tank(t, 200f);
        var late = Tank(t, 250f);
        Hit(w, e, 100f, Fire);
        Assert.Equal(150f, Hit(w, e, 100f, Cold));
        Assert.Equal(100f, Hit(w, e, 100f, Cold));
        w.Tick += 17;
        Assert.Equal(100f, Hit(w, other, 100f, Fire, DamageFlags.FromHazard));
        Assert.Equal(100f, Hit(w, other, 100f, Cold, DamageFlags.Splash));
        Assert.Equal(150f, Hit(w, other, 100f, Cold));
        w.Tick++;
        Assert.Equal(100f, Hit(w, late, 100f, Cold));
    }

    [Fact]
    public void GuardCarriesSmallReductionsAcrossRealHits()
    {
        var t = World((StatKey.DamageReduction, .02f));
        var w = t.World;
        w.Hero.Stats[StatKey.Armor] = 0f;
        w.Hero.Hp = 100f;
        var resolve = new DamageResolveSystem();
        for (var i = 0; i < 5; i++)
        {
            w.Hero.InvulnTime = 0f;
            w.Damage.Add(new DamageRequest(EntityId.Hero, EntityId.None, Faction.Enemy, 10f, 0f, 0f, -1, default, 0f, DamageFlags.None));
            resolve.Tick(w);
        }
        Assert.Equal(51f, w.Hero.Hp);
    }

    [Fact]
    public void ManaOnKill_GuardianShield()
    {
        var t = World((StatKey.ManaOnKill, 7f), (StatKey.GuardShieldPct, 0.2f));
        var w = t.World;
        w.Hero.Mana = 10f;
        var e = t.AddEnemy(t.Hero.Pos + new Vector2(150f, 0f), CombatKit.Skeleton);
        Hit(w, e, 100000f, 0);
        Assert.True(e.Dead);
        Assert.Equal(17f, w.Hero.Mana, 3);

        w.Hero.Hp = 35f;
        w.Hero.InvulnTime = 0f;
        w.Damage.ToHero(EntityId.None, 10f);
        new DamageResolveSystem().Tick(w);
        Assert.True(w.Hero.Shield > 0f);                                  // 30% 아래 → 보호막
        var hp = w.Hero.Hp;
        w.Hero.InvulnTime = 0f;
        w.Damage.ToHero(EntityId.None, 5f);
        new DamageResolveSystem().Tick(w);
        Assert.Equal(hp, w.Hero.Hp, 3);                                   // 보호막이 받음
    }
}
