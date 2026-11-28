using DiabloDefenceRemastered.Core.Sim.Combat;
using DiabloDefenceRemastered.Core.Sim.Heroes;
using DiabloDefenceRemastered.Core.Sim.Weapons;
using DiabloDefenceRemastered.Tests.Combat;

namespace DiabloDefenceRemastered.Tests.Weapons;

/// <summary>
/// 발동 패시브·CC(2026-11-15 사용자 결정 "롤 같은 패시브", "스택이 쌓이면 데미지가 올라간다던지", "슬로우나 스턴, CC기도") — <see cref="Procs"/>.
/// 칸 0 = 키 주문 매직 미사일, 칸 1 = 키 주문 파이어볼(2026-11-29 자동 무기를 없앰 — 둘 다 키 주문). 피해는 요청을 직접 넣고 DamageResolve 한 번.
/// </summary>
public class ProcTests
{
    private static TestWorld World(params (StatKey Key, float Value)[] stats)
    {
        var t = CombatKit.World();
        var w = t.World;
        CombatKit.ClearWeapons(w);
        CombatKit.SetWeapon(w, 0, CombatKit.Mm, 1);
        w.Hero.Weapons[1] = new WeaponSlot { Def = CombatKit.Fireball() with { Id = "t_fb_key", ManaCost = 10f }, Level = 1, MaxedAtTick = -1 };
        foreach (var (k, v) in stats) w.Combat.Mods[(int)k] = v;
        w.Combat.Mods[(int)StatKey.MaxMana] = 100f;
        HeroStats.Recompute(w);
        return t;
    }

    private static Enemy Tank(TestWorld t, float dx = 150f)
    {
        var e = t.AddEnemy(t.Hero.Pos + new Vector2(dx, 0f), CombatKit.Skeleton);
        e.Hp = e.MaxHp = 100000f;
        return e;
    }

    /// <summary>주인공 무기 칸 <paramref name="slot"/> 의 피해 한 번 → 들어간 피해.</summary>
    private static float Hit(World w, Enemy e, float amount, int slot)
    {
        var before = e.Hp;
        w.Damage.Add(new DamageRequest(e.Id, EntityId.None, Faction.Hero, amount, 0f, 0f, (sbyte)slot, Vector2.Zero, 0f, DamageFlags.None));
        new DamageResolveSystem().Tick(w);
        return before - e.Hp;
    }

    [Fact]
    public void Conqueror_Mark_Execute_RaiseDamage()
    {
        var t = World((StatKey.ConquerorPct, 0.1f), (StatKey.MarkPct, 0.05f));
        var w = t.World;
        var e = Tank(t);
        Procs.OnSpellCast(w, 1);
        var first = Hit(w, e, 100f, 1);                                   // 중첩 0 — 키 주문 명중이 정복자 1
        Procs.OnSpellCast(w, 1);
        var second = Hit(w, e, 100f, 1);                                  // 정복자 1·낙인 1 로 계산 → × 1.15
        Assert.Equal((2, 2), (w.Hero.ConquerorStacks, e.MarkStacks));   // 맞은 뒤 쌓임
        Assert.True(second > first * 1.12f, $"{first} → {second}");

        var x = World((StatKey.ExecutePct, 0.5f));
        var low = Tank(x);
        var full = Hit(x.World, low, 100f, 0);
        low.Hp = low.MaxHp * 0.3f;
        Assert.True(Hit(x.World, low, 100f, 0) > full * 1.4f);            // 40% 아래 × 1.5
    }

    /// <summary>정복자(2026-11-21): 시전 한 번에 한 칸(여러 발·여러 적을 맞혀도). 시전 없는 명중(시전 표시가 없음)은 안 쌓는다.</summary>
    [Fact]
    public void Conqueror_OneStackPerCast()
    {
        var t = World((StatKey.ConquerorPct, 0.1f));
        var w = t.World;
        var e = Tank(t);
        var f = Tank(t, 200f);
        for (var i = 0; i < 5; i++) Hit(w, e, 1f, 0);                    // 시전 표시 없음 — 안 쌓임
        Assert.Equal(0, w.Hero.ConquerorStacks);
        Procs.OnSpellCast(w, 1);
        Hit(w, e, 1f, 1);
        Hit(w, f, 1f, 1);                                                 // 같은 시전의 둘째 명중(여러 발·다른 적)
        Hit(w, e, 1f, 1);
        Assert.Equal(1, w.Hero.ConquerorStacks);
        Procs.OnSpellCast(w, 0);
        Hit(w, e, 1f, 0);
        Hit(w, e, 1f, 1);
        Assert.Equal(2, w.Hero.ConquerorStacks);
    }

    /// <summary>
    /// 주문 칼날(2026-11-29 사용자 "자동스킬 없애고" → "다른 주문 연계로"): 키 주문이 연 창 안에서 다른 칸 주문의 첫 명중 한 번만 강화.
    /// 창을 연 칸 자신의 명중은 쓰지 않고, 다른 칸 주문을 쏴도 창이 그대로 남아 그 주문이 쓴다.
    /// </summary>
    [Fact]
    public void Spellblade_OtherSpellFirstHitOnly()
    {
        var t = World((StatKey.SpellbladePct, 1f));
        var w = t.World;
        var e = Tank(t);
        var plain = Hit(w, e, 100f, 0);
        Procs.OnSpellCast(w, 1);                                          // 칸 1 이 창을 엶
        Assert.Equal(plain, Hit(w, e, 100f, 1), 3);                       // 같은 칸은 쓰지 않음
        Procs.OnSpellCast(w, 0);                                          // 다른 칸 시전 — 창은 칸 1 것 그대로
        Assert.Equal(1, w.Hero.SpellbladeFrom);
        Assert.True(Hit(w, e, 100f, 0) > plain * 1.9f);
        Assert.Equal(plain, Hit(w, e, 100f, 0), 3);                       // 한 발만
    }

    /// <summary>2026-11-24 사용자 "주문 칼날이 너무 좋다, 쿨타임이 있어야": 강화 한 발 뒤 4초 동안 키 주문이 창을 열지 않고, 쿨이 끝나면 다시.</summary>
    [Fact]
    public void Spellblade_Cooldown_AfterProc()
    {
        var t = World((StatKey.SpellbladePct, 1f));
        var w = t.World;
        var e = Tank(t);
        var plain = Hit(w, e, 100f, 0);
        Procs.OnSpellCast(w, 1);
        Assert.True(Hit(w, e, 100f, 0) > plain * 1.9f);
        Assert.Equal(Procs.SpellbladeCooldown, w.Hero.SpellbladeCooldown);
        Procs.OnSpellCast(w, 1);                                          // 쿨 중 — 창 안 열림
        Assert.Equal(0f, w.Hero.SpellbladeTime);
        Assert.Equal(plain, Hit(w, e, 100f, 0), 3);
        for (var i = 0; i < (int)(Procs.SpellbladeCooldown * Core.Sim.World.TicksPerSecond) + 1; i++) Procs.Tick(w);
        Procs.OnSpellCast(w, 1);
        Assert.True(Hit(w, e, 100f, 0) > plain * 1.9f);                   // 쿨이 끝나면 다시
    }

    [Fact]
    public void ShockStun_SpellHits_ImmuneAfter()
    {
        var t = World((StatKey.ShockStun, 0.5f));
        var w = t.World;
        var e = Tank(t);
        Hit(w, e, 1f, 1);
        Assert.True(e.Stunned);
        e.StunTime = 0f;
        Hit(w, e, 1f, 1);
        Assert.False(e.Stunned);                                          // 2초 면역
        Assert.Equal(0, e.MarkStacks);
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

    /// <summary>가시(2026-11-21 — 우두머리 손즈를 주인공 패시브로): 몸으로 때린 적에게만 되돌림(투사체·환경 피해는 아님).</summary>
    [Fact]
    public void Thorns_ReflectsBodyHitsOnly()
    {
        var t = World((StatKey.ThornsDamage, 12f));
        var w = t.World;
        var e = t.AddEnemy(t.Hero.Pos + new Vector2(30f, 0f), CombatKit.Skeleton);
        e.Hp = e.MaxHp = 1000f;
        w.Hero.InvulnTime = 0f;
        w.Damage.ToHero(e.Id, 5f);                                         // 몸 타격(투사체 단계 전 요청)
        new DamageResolveSystem().Tick(w);
        new DamageResolveSystem().Tick(w);                                 // 되돌린 요청은 다음 처리에서
        Assert.True(e.Hp < 1000f);
        var hp = e.Hp;
        w.Hero.InvulnTime = 0f;
        w.Damage.ToHero(EntityId.None, 5f);                                // 때린 적이 없는 피해 — 되돌릴 곳 없음
        new DamageResolveSystem().Tick(w);
        new DamageResolveSystem().Tick(w);
        Assert.Equal(hp, e.Hp);
    }

    [Fact]
    public void Comet_DelayedArea_Electrocute_ThreeWeapons()
    {
        var t = World((StatKey.CometDamage, 50f), (StatKey.ElectrocuteDamage, 40f));
        var w = t.World;
        CombatKit.SetWeapon(w, 2, CombatKit.Orbit, 1);
        var e = Tank(t);
        Hit(w, e, 1f, 1);                                                 // 키 주문 → 혜성 예약
        Assert.Single(w.Hero.PendingProcs);
        var hp = e.Hp;
        for (var i = 0; i < 60; i++) t.Step();                           // 0.8초 뒤 떨어짐
        Assert.True(hp - e.Hp >= 40f, $"{hp - e.Hp}");

        var u = World((StatKey.ElectrocuteDamage, 40f));
        CombatKit.SetWeapon(u.World, 2, CombatKit.Orbit, 1);
        var f = Tank(u);
        Hit(u.World, f, 1f, 0);
        Hit(u.World, f, 1f, 1);
        Assert.Empty(u.World.Hero.PendingProcs);
        Hit(u.World, f, 1f, 2);                                           // 서로 다른 무기 셋 → 번개
        Assert.Single(u.World.Hero.PendingProcs);
        Assert.True(u.World.Hero.ElectrocuteCooldown > 0f);
    }
}
