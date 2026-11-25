using DiabloDefenceRemastered.Core.Sim.Heroes;
using DiabloDefenceRemastered.Core.Sim.Weapons;
using DiabloDefenceRemastered.Tests.Combat;

namespace DiabloDefenceRemastered.Tests.Weapons;

/// <summary>
/// 키로 쓰는 주문·마나·잡은 대상(2026-11-15 사용자 결정 "파이어볼은 키입력으로", "강한 주문만 키·마나", "마나는 기력 같은 느낌으로",
/// "키보드나 게임패드로 — 타게팅으로"): active 칸은 저절로 쏘지 않고 주문 키로만, 마나를 내고, 마지막으로 쓴 뒤 대기가 지나야 마나가 찬다.
/// 대상은 범위 안 가장 가까운 적, 다음 대상 키로 가까운 순 다음.
/// </summary>
public class ActiveSpellTests
{
    private static WeaponDef ActiveFireball() => CombatKit.Fireball() with
    {
        Id = "t_fb_active", Active = true, ManaCost = 25f, Targeting = Targetings.Part("locked", 480f),
    };

    private static TestWorld World(float maxMana = 100f, float regen = 50f)
    {
        var t = CombatKit.World();
        var w = t.World;
        CombatKit.ClearWeapons(w);
        w.Hero.Weapons[0] = new WeaponSlot { Def = ActiveFireball(), Level = 1, MaxedAtTick = -1 };
        w.Combat.Mods[(int)StatKey.MaxMana] = maxMana;
        w.Combat.Mods[(int)StatKey.ManaRegen] = regen;
        HeroStats.Recompute(w);
        return t;
    }

    private static int Shots(World w)
    {
        var n = 0;
        foreach (var p in w.Projectiles.Items) if (!p.Removed) n++;
        return n;
    }

    private static void Step(TestWorld t, CommandButtons b = CommandButtons.None)
    {
        t.World.Command = new PlayerCommand(Vector2.Zero, b);
        t.Step();
        t.World.Command = PlayerCommand.None;
    }

    [Fact]
    public void Active_NoAutoFire_CastsOnKey_CostsMana_ThenCooldown()
    {
        var t = World();
        var w = t.World;
        t.AddEnemy(w.Hero.Pos + new Vector2(200f, 0f));
        Assert.Equal(100f, w.Hero.Mana);
        for (var i = 0; i < 120; i++) Step(t);
        Assert.Equal(0, Shots(w));                                    // 저절로 쏘지 않음

        Step(t, CommandButtons.Spell1);
        Assert.Equal(1, Shots(w));
        Assert.Equal(75f, w.Hero.Mana, 3);
        Step(t, CommandButtons.Spell1);                                // 쿨 중
        Assert.Equal(1, Shots(w));
        Assert.Equal(0, WeaponsSystem.SpellIndex(w.Hero, 0));
        Step(t, CommandButtons.Spell2);                                // 다른 칸 키는 아무것도 안 함
        Assert.Equal(1, Shots(w));
    }

    /// <summary>
    /// 2026-11-25 사용자 "자동 스킬 슬롯 빼고 QWER 에 할당, E 에 들어가면 E 는 자동 스킬 슬롯": 자동 무기도 스킬 줄 한 칸(키 자리)을 차지하고,
    /// 줄 4칸이 차면 새 무기는 교체 — 새 키 주문은 아무 칸, 새 자동 무기는 자동 무기 칸만(자동 1개 상한).
    /// </summary>
    [Fact]
    public void AutoWeapon_TakesKeySlot_RowSharedWithKeySpells()
    {
        var t = World();
        var w = t.World;
        var hero = w.Hero;
        hero.Weapons[1] = hero.Weapons[0];
        CombatKit.SetWeapon(w, 0, CombatKit.Mm, 1);   // Q = 자동
        HeroStats.Recompute(w);
        t.AddEnemy(hero.Pos + new Vector2(200f, 0f));
        Assert.Equal(1, WeaponsSystem.SpellIndex(hero, 1));          // 키 주문은 W
        var mana = hero.Mana;
        Step(t, CommandButtons.Spell1);                              // Q 는 자동 칸 — 키 주문을 쓰지 않음
        Assert.Equal(mana, hero.Mana, 3);
        Step(t, CommandButtons.Spell2);
        Assert.True(hero.Mana < mana);

        hero.WeaponSlotsOpen = 4;
        var fb = ActiveFireball();
        for (var i = 2; i < 4; i++) hero.Weapons[i] = new WeaponSlot { Def = fb with { Id = $"t_key{i}" }, Level = 1, MaxedAtTick = -1 };
        Assert.Equal(4, Core.Sim.Progression.Build.SkillCount(hero));
        Assert.True(Core.Sim.Progression.Build.RowFull(hero, fb with { Id = "t_new_key" }));
        Assert.Equal(-1, Core.Sim.Progression.Build.FirstEmptyWeapon(hero, fb with { Id = "t_new_key" }));
        hero.Weapons[3] = default;
        Assert.False(Core.Sim.Progression.Build.RowFull(hero, fb with { Id = "t_new_key" }));
        Assert.Equal(3, Core.Sim.Progression.Build.FirstEmptyWeapon(hero, fb with { Id = "t_new_key" }));
        Assert.True(Core.Sim.Progression.Build.RowFull(hero, CombatKit.Extra("t_new_auto")));   // 자동은 이미 하나
    }

    [Fact]
    public void Mana_NotEnough_NoCast_RegenAfterDelay()
    {
        var t = World(maxMana: 30f, regen: 60f);
        var w = t.World;
        t.AddEnemy(w.Hero.Pos + new Vector2(200f, 0f));
        Step(t, CommandButtons.Spell1);
        Assert.Equal(5f, w.Hero.Mana, 3);
        for (var i = 0; i < 60; i++) Step(t);                          // 쿨은 끝났지만 마나 모자람 → 쏘지 않음(대기 0.6초 뒤부터 참)
        var before = Shots(w);
        w.Hero.Mana = 5f;
        w.Hero.ManaIdle = 0f;
        Step(t, CommandButtons.Spell1);
        Assert.Equal(before, Shots(w));
        for (var i = 0; i < 30; i++) Step(t);                          // 0.5초 — 아직 대기 중
        Assert.Equal(5f, w.Hero.Mana, 3);
        for (var i = 0; i < 30; i++) Step(t);                          // 대기를 넘어 차기 시작
        Assert.True(w.Hero.Mana > 5f);
    }

    [Fact]
    public void TargetLock_NearestKeeps_NextCyclesByDistance()
    {
        var t = World();
        var w = t.World;
        var near = t.AddEnemy(w.Hero.Pos + new Vector2(100f, 0f));
        var mid = t.AddEnemy(w.Hero.Pos + new Vector2(-200f, 0f));
        t.AddEnemy(w.Hero.Pos + new Vector2(2000f, 0f));              // 범위 밖
        Step(t);
        Assert.Equal(near.Id, w.Hero.TargetId);
        Step(t, CommandButtons.TargetNext);
        Assert.Equal(mid.Id, w.Hero.TargetId);
        Step(t);
        Assert.Equal(mid.Id, w.Hero.TargetId);                         // 더 가까운 적이 있어도 지금 대상 유지
        Step(t, CommandButtons.TargetNext);
        Assert.Equal(near.Id, w.Hero.TargetId);                        // 끝이면 처음
        near.Dead = true;
        mid.Dead = true;
        Step(t);
        Assert.Equal(EntityId.None, w.Hero.TargetId);
    }

    [Fact]
    public void TargetNext_CyclesFacingSideByDistance_SkipsBehind()
    {
        // 2026-11-18 "f 를 눌렀을 때 바라보는 방향에서 가까운 순으로": 동쪽을 볼 때 뒤(서쪽)의 더 가까운 적은 건너뜀
        var t = World();
        var w = t.World;
        var behind = t.AddEnemy(w.Hero.Pos + new Vector2(-50f, 0f));
        var front1 = t.AddEnemy(w.Hero.Pos + new Vector2(100f, 0f));
        var front2 = t.AddEnemy(w.Hero.Pos + new Vector2(300f, 20f));
        Step(t);
        Assert.Equal(behind.Id, w.Hero.TargetId);                      // 저절로 잡을 때는 가장 가까운 적
        w.Hero.Facing = new Vector2(1f, 0f);
        Step(t, CommandButtons.TargetNext);
        Assert.Equal(front1.Id, w.Hero.TargetId);
        w.Hero.Facing = new Vector2(1f, 0f);
        Step(t, CommandButtons.TargetNext);
        Assert.Equal(front2.Id, w.Hero.TargetId);
        w.Hero.Facing = new Vector2(1f, 0f);
        Step(t, CommandButtons.TargetNext);
        Assert.Equal(front1.Id, w.Hero.TargetId);                      // 끝이면 앞쪽 처음 — 뒤는 건너뜀
    }

    /// <summary>시전 시간(2026-11-15 "캐스팅 모션", "시전 중 제자리"): 누른 틱에 마나·쿨을 내고 제자리, 시전이 끝나는 틱에 쏜다. 순간이동은 시전을 끊는다.</summary>
    [Fact]
    public void CastTime_PaysOnPress_HoldsStill_FiresAtEnd_BlinkCancels()
    {
        var t = World();
        var w = t.World;
        w.Hero.Weapons[0].Def = ActiveFireball() with { CastTime = 0.3f };
        t.AddEnemy(w.Hero.Pos + new Vector2(200f, 0f));
        Step(t);

        Step(t, CommandButtons.Spell1);
        Assert.Equal(75f, w.Hero.Mana, 3);                            // 누른 틱에 냄
        Assert.Equal(0, w.Hero.SpellCastSlot);
        Assert.Equal(0, Shots(w));
        var start = w.Hero.Pos;
        for (var i = 0; i < 10; i++)
        {
            w.Command = new PlayerCommand(new Vector2(1f, 0f), CommandButtons.None);   // 걸으려 해도 제자리
            t.Step();
        }
        Assert.Equal(start, w.Hero.Pos);
        Assert.Equal(0, Shots(w));
        var ticks = 10;
        while (w.Hero.SpellCastSlot >= 0 && ticks < 40) { Step(t); ticks++; }
        Assert.InRange(ticks, 17, 19);                                 // 0.3초(18틱) 시전
        Assert.Equal(1, Shots(w));                                     // 끝나는 틱에 쏨

        // 시전 중 순간이동 → 끊김(HeroBlink 가 CancelCast — 낸 마나는 돌려주지 않고 쏘지도 않음)
        w.Hero.Weapons[0].Cooldown = 0f;
        Step(t, CommandButtons.Spell1);
        Assert.Equal(0, w.Hero.SpellCastSlot);
        var mana = w.Hero.Mana;
        var before = Shots(w);
        WeaponsSystem.CancelCast(w.Hero);
        for (var i = 0; i < 30; i++) Step(t);
        Assert.Equal(-1, w.Hero.SpellCastSlot);
        Assert.True(Shots(w) <= before);
        Assert.True(w.Hero.Mana <= mana + 50f * 0.5f + 1e-3f);         // 돌려받지 않음(대기 0.6초 뒤 회복만)
    }

    /// <summary>2026-11-15 "대상 전환도 자동 공격 스킬도 따라가게": nearest·random 조준은 고정 대상이 반경 안이면 첫 발을 그 적에게, nearest 의 다음 발은 그 적을 뺀 가까운 순.</summary>
    [Fact]
    public void AutoTargeting_FollowsLockedTarget()
    {
        var t = World();
        var w = t.World;
        var near = t.AddEnemy(w.Hero.Pos + new Vector2(100f, 0f));
        var far = t.AddEnemy(w.Hero.Pos + new Vector2(300f, 0f));
        w.Hero.TargetId = far.Id;
        var nearest = Targetings.Create("nearest", 450f);
        Assert.Equal(AimResult.Target, nearest.Aim(w, w.Hero.Pos, 0, out _, out var t0));
        Assert.Equal(far.Id, t0);
        nearest.Aim(w, w.Hero.Pos, 1, out _, out var t1);
        Assert.Equal(near.Id, t1);
        Targetings.Create("random_in_radius", 450f).Aim(w, w.Hero.Pos, 0, out _, out var r0);
        Assert.Equal(far.Id, r0);

        // 고정 대상이 반경 밖이면 예전처럼 가장 가까운 적
        Targetings.Create("nearest", 200f).Aim(w, w.Hero.Pos, 0, out _, out var short0);
        Assert.Equal(near.Id, short0);
    }
}
