using DiabloDefenceRemastered.Core.Sim.Heroes;
using DiabloDefenceRemastered.Core.Sim.Weapons;
using DiabloDefenceRemastered.Tests.Combat;

namespace DiabloDefenceRemastered.Tests.Weapons;

/// <summary>
/// 키로 쓰는 주문·마나·잡은 대상(2026-11-15 사용자 결정 "파이어볼은 키입력으로", "강한 주문만 키·마나", "마나는 기력 같은 느낌으로",
/// "키보드나 게임패드로 — 타게팅으로"): 칸은 저절로 쏘지 않고 주문 키로만(2026-11-29 자동 무기를 없애 모든 칸), 마나를 내고, 마지막으로 쓴 뒤 대기가 지나야 마나가 찬다.
/// 대상은 범위 안 가장 가까운 적, 다음 대상 키로 가까운 순 다음.
/// </summary>
public class ActiveSpellTests
{
    private static WeaponDef ActiveFireball() => CombatKit.Fireball() with
    {
        Id = "t_fb_active", ManaCost = 25f, Targeting = Targetings.Part("locked", 480f),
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

    [Theory]
    [InlineData(.20f, .00f, 120)]
    [InlineData(.20f, .05f, 114)]
    [InlineData(.20f, .07f, 112)]
    [InlineData(.15f, .07f, 84)]
    public void ShortCastCarriesFractionalTicks(float duration, float reduction, int expected)
    {
        var t = World();
        var hero = t.Hero;
        hero.Weapons[0].Def = ActiveFireball() with { CastTime = duration };
        t.World.Combat.Mods[(int)StatKey.CastTimePct] = reduction;
        HeroStats.Recompute(t.World);
        var elapsed = 0;
        for (var i = 0; i < 10; i++)
        {
            hero.Mana = 100f;
            hero.Weapons[0].Cooldown = 0f;
            Step(t, CommandButtons.Spell1);
            Assert.Equal(0, hero.SpellCastSlot);
            var ticks = 0;
            while (hero.SpellCastSlot >= 0 && ticks < 30) { Step(t); ticks++; }
            Assert.Equal(ticks * DiabloDefenceRemastered.Core.Sim.World.Dt, hero.SpellCastTotal, 4);
            elapsed += ticks;
        }
        Assert.Equal(expected, elapsed);
    }

    [Fact]
    public void ReserveDiscountsOnlyNextCastAndDoesNotChargeWhileCasting()
    {
        var t = World(regen: 0f);
        var hero = t.Hero;
        hero.Weapons[0].Def = ActiveFireball() with { CastTime = .2f };
        t.World.Combat.Mods[(int)StatKey.ManaReserve] = 3;
        HeroStats.Recompute(t.World);
        hero.Mana = 22f;
        for (var i = 0; i < 119; i++) Step(t);
        Assert.False(WeaponsSystem.CanCast(hero, hero.Weapons[0]));
        Step(t);
        Assert.True(WeaponsSystem.CanCast(hero, hero.Weapons[0]));
        Step(t, CommandButtons.Spell1);
        Assert.Equal(0f, hero.Mana);
        Assert.Equal(22f, hero.SpellManaPaid);
        for (var i = 0; i < 10; i++) Step(t);
        Assert.Equal(0, hero.ReserveTicks);
        Assert.Equal(25f, WeaponStats.NextManaCost(hero.Weapons[0].Def!, hero));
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

    /// <summary>
    /// 적이 없을 때(2026-12-02 사용자 "메테오·블리자드를 허공에 쓰면 엉뚱한 곳 — 주인공 둘레에"): <c>fallback_distance</c> 가 있으면 바라보는 방향 그 거리,
    /// 없으면 전처럼 반경 끝.
    /// </summary>
    [Fact]
    public void Locked_NoEnemies_FallsBackNearHero_WhenFallbackDistanceSet()
    {
        var t = World();
        var w = t.World;
        var hero = w.Hero.Pos;

        var near = Targetings.Create("locked", 480f, 60f).Aim(w, hero, 0, out var nearPoint, out _);
        var far = Targetings.Create("locked", 480f).Aim(w, hero, 0, out var farPoint, out _);

        Assert.Equal(AimResult.Fallback, near);
        Assert.Equal(60f, Vector2.Distance(hero, nearPoint), 2);
        Assert.Equal(AimResult.Fallback, far);
        Assert.Equal(480f, Vector2.Distance(hero, farPoint), 2);
    }

    /// <summary>
    /// 소프트 대상과 반경(2026-12-02 사용자 "파이어월이 뜬금없는 장소에"): 자동으로 잡힌 대상이 주문 반경 밖이면 쓰지 않고 주인공 앞(fallback_distance),
    /// F 로 잠근 대상은 반경 밖이어도 그 자리.
    /// </summary>
    [Fact]
    public void Locked_SoftTargetOutsideRadius_Ignored_LockedTargetKept()
    {
        var t = World();
        var w = t.World;
        var hero = w.Hero.Pos;
        var far = t.AddEnemy(hero + new Vector2(400f, 0f));
        w.Hero.TargetId = far.Id;
        w.Hero.TargetLocked = false;
        var aim = Targetings.Create("locked", 300f, 80f);

        Assert.Equal(AimResult.Fallback, aim.Aim(w, hero, 0, out var soft, out _));
        Assert.Equal(80f, Vector2.Distance(hero, soft), 2);

        w.Hero.TargetLocked = true;
        Assert.Equal(AimResult.Target, aim.Aim(w, hero, 0, out var locked, out var id));
        Assert.Equal(far.Pos, locked);
        Assert.Equal(far.Id, id);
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
    /// 키 = 그릇 순서로 몇 번째 스킬인가(Q W E R), 줄 4칸이 차면 새 주문은 교체(아무 칸). 2026-11-29 자동 무기·자동 상한을 없앰.
    /// </summary>
    [Fact]
    public void Keys_FollowSlotOrder_FullRowReplaces()
    {
        var t = World();
        var w = t.World;
        var hero = w.Hero;
        hero.Weapons[1] = hero.Weapons[0];
        CombatKit.SetWeapon(w, 0, CombatKit.Mm, 1);   // Q = 매직 미사일
        HeroStats.Recompute(w);
        t.AddEnemy(hero.Pos + new Vector2(200f, 0f));
        Assert.Equal(1, WeaponsSystem.SpellIndex(hero, 1));          // 파이어볼은 W
        var mana = hero.Mana;
        Step(t, CommandButtons.Spell2);
        Assert.True(hero.Mana < mana);

        hero.WeaponSlotsOpen = 4;
        var fb = ActiveFireball();
        for (var i = 2; i < 4; i++) hero.Weapons[i] = new WeaponSlot { Def = fb with { Id = $"t_key{i}" }, Level = 1, MaxedAtTick = -1 };
        Assert.Equal(4, Core.Sim.Progression.Build.SkillCount(hero));
        Assert.True(Core.Sim.Progression.Build.RowFull(hero));
        Assert.Equal(-1, Core.Sim.Progression.Build.FirstEmptyWeapon(hero, fb with { Id = "t_new_key" }));
        hero.Weapons[3] = default;
        Assert.False(Core.Sim.Progression.Build.RowFull(hero));
        Assert.Equal(3, Core.Sim.Progression.Build.FirstEmptyWeapon(hero, fb with { Id = "t_new_key" }));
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

    /// <summary>
    /// 2026-11-29 사용자 "대상 전환 매커니즘을 바꾸고 싶네 — 나중에 게임패드": 소프트 타깃 + 잠금. 잠금 전엔 바라보는 쪽 비용이 낮은 적을 틱마다 고르고,
    /// F 짧게 = 그 적을 잠금 → 바라보는 쪽이 바뀌어도 그대로 → 잠근 채 F 짧게 = 앞쪽 다음 적, F 길게(<c>TargetUnlock</c>) = 해제. 잠근 적이 죽으면 저절로 풀림.
    /// </summary>
    [Fact]
    public void SoftFollowsFacing_TapLocks_NextWhileLocked_UnlockAndDeathRelease()
    {
        var t = World();
        var w = t.World;
        var east = t.AddEnemy(w.Hero.Pos + new Vector2(300f, 0f));    // 둘 다 붙은 거리(150 + 100) 밖 — 방향을 본다
        var west = t.AddEnemy(w.Hero.Pos + new Vector2(-400f, 0f));
        t.AddEnemy(w.Hero.Pos + new Vector2(2000f, 0f));              // 범위 밖
        void Face(float x) => w.Hero.Facing = new Vector2(x, 0f);
        Face(1f);
        Step(t);
        Assert.Equal(east.Id, w.Hero.TargetId);
        Assert.False(w.Hero.TargetLocked);
        Face(-1f);
        Step(t);
        Assert.Equal(west.Id, w.Hero.TargetId);                        // 소프트 = 바라보는 쪽(더 먼 적이라도)
        Face(-1f);
        Step(t, CommandButtons.TargetNext);
        Assert.True(w.Hero.TargetLocked);
        Assert.Equal(west.Id, w.Hero.TargetId);                        // 짧게 = 지금 대상 잠금
        Face(1f);
        Step(t);
        Assert.Equal(west.Id, w.Hero.TargetId);                        // 잠긴 동안 바라보는 쪽이 바뀌어도 그대로
        Face(1f);
        Step(t, CommandButtons.TargetNext);
        Assert.Equal(east.Id, w.Hero.TargetId);                        // 잠근 채 짧게 = 앞쪽 다음
        Assert.True(w.Hero.TargetLocked);
        Step(t, CommandButtons.TargetUnlock);
        Assert.False(w.Hero.TargetLocked);
        Face(1f);
        Step(t, CommandButtons.TargetNext);                            // 다시 잠그고
        east.Dead = true;
        Step(t);
        Assert.False(w.Hero.TargetLocked);                             // 잠근 적이 죽으면 풀리고 소프트로
        Assert.Equal(west.Id, w.Hero.TargetId);
        west.Dead = true;
        Step(t);
        Assert.Equal(EntityId.None, w.Hero.TargetId);
    }

    /// <summary>
    /// 2026-11-29 사용자 "빙결 계열 마법을 들고 있으면 전기 마법을 써도 빙결 광원": 같은 시전 동작(cast_lightning)을 쓰는 주문 둘 중 뒤 칸을 쏘면
    /// 시전 그림 원소의 근거(Hero.CastAnimSpell)가 그 주문이다(앞 칸 빙결이 아니라).
    /// </summary>
    [Fact]
    public void CastAnimSpell_IsTheSpellJustFired_NotFirstWithSameClip()
    {
        var t = World();
        var w = t.World;
        var hero = w.Hero;
        var ice = ActiveFireball() with { Id = "t_ice", Element = Element.Cold, CastClip = ClipKind.CastLightning, CastTime = 0f, ManaCost = 1f };
        var bolt = ActiveFireball() with { Id = "t_bolt", Element = Element.Lightning, CastClip = ClipKind.CastLightning, CastTime = 0f, ManaCost = 1f };
        hero.Weapons[0] = new WeaponSlot { Def = ice, Level = 1, MaxedAtTick = -1 };
        hero.Weapons[1] = new WeaponSlot { Def = bolt, Level = 1, MaxedAtTick = -1 };
        t.AddEnemy(hero.Pos + new Vector2(200f, 0f));
        Step(t, CommandButtons.Spell2);
        Assert.Same(bolt, hero.CastAnimSpell);
        Assert.Equal(ClipKind.CastLightning, hero.Anim.Clip);
    }

    /// <summary>명령의 조준 방향(PlayerCommand.Aim — 나중 오른쪽 스틱·자동 조작)이 있으면 바라보는 방향 대신 그쪽으로 고른다.</summary>
    [Fact]
    public void Soft_AimOverridesFacing()
    {
        var t = World();
        var w = t.World;
        w.Hero.Facing = new Vector2(1f, 0f);
        t.AddEnemy(w.Hero.Pos + new Vector2(300f, 0f));
        var west = t.AddEnemy(w.Hero.Pos + new Vector2(-400f, 0f));
        w.Command = new PlayerCommand(Vector2.Zero, CommandButtons.None, 0, new Vector2(-1f, 0f));
        t.Step();
        Assert.Equal(west.Id, w.Hero.TargetId);
    }

    /// <summary>소프트 비용: 지금 대상 유지 가산(비슷한 두 적 사이에서 튀지 않음)·정예 우선.</summary>
    [Fact]
    public void Soft_StickyBetweenSimilar_ElitePreferred()
    {
        var t = World();
        var w = t.World;
        w.Hero.Facing = new Vector2(1f, 0f);
        var a = t.AddEnemy(w.Hero.Pos + new Vector2(200f, 0f));
        Step(t);
        Assert.Equal(a.Id, w.Hero.TargetId);
        var b = t.AddEnemy(w.Hero.Pos + new Vector2(180f, 0f));       // 조금 더 가까운 적 — 유지 가산 안
        Step(t);
        Assert.Equal(a.Id, w.Hero.TargetId);
        Assert.NotEqual(b.Id, w.Hero.TargetId);

        // 붙은 적은 방향을 안 봄(2026-11-29 "가까운 적 우선"): 동쪽을 보며 달아나도 뒤에 붙은 적(80px)을 앞쪽 먼 적(300px)보다 먼저
        var k = World();
        var kw = k.World;
        kw.Hero.Facing = new Vector2(1f, 0f);
        k.AddEnemy(kw.Hero.Pos + new Vector2(300f, 0f));
        var chaser = k.AddEnemy(kw.Hero.Pos + new Vector2(-80f, 0f));
        Step(k);
        Assert.Equal(chaser.Id, kw.Hero.TargetId);

        var u = World();
        var x = u.World;
        x.Hero.Facing = new Vector2(1f, 0f);
        u.AddEnemy(x.Hero.Pos + new Vector2(200f, 0f));
        var elite = u.AddEnemy(x.Hero.Pos + new Vector2(240f, 0f));
        elite.Rank = EnemyRank.Elite;
        Step(u);
        Assert.Equal(elite.Id, x.Hero.TargetId);                       // 정예 우선(조금 멀어도 — 유지 가산이 없는 첫 고르기)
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
        Assert.Equal(behind.Id, w.Hero.TargetId);                      // 소프트: 붙은 적(50px)은 방향과 상관없이 가장 낮은 비용
        // 2026-11-29: 첫 짧게는 지금 소프트 대상(뒤의 붙은 적)을 잠그고, 그 뒤 짧게가 바라보는 쪽(동) 가까운 순 다음 — 뒤는 건너뜀
        w.Hero.Facing = new Vector2(1f, 0f);
        Step(t, CommandButtons.TargetNext);
        Assert.Equal(behind.Id, w.Hero.TargetId);
        Assert.True(w.Hero.TargetLocked);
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

    /// <summary>시전 시간(2026-11-15 "캐스팅 모션", "시전 중 제자리"): 누른 틱에 마나·쿨을 내고 제자리, 시전이 끝나는 틱에 쏜다. 회피 대시는 시전을 끊는다.</summary>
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

        // 시전 중 회피 대시 → 끊김(HeroBlink 가 CancelCast — 쏘지 않고 쿨은 되돌리며 낸 마나는 돌려주지 않음)
        w.Hero.Weapons[0].Cooldown = 0f;
        Step(t, CommandButtons.Spell1);
        Assert.Equal(0, w.Hero.SpellCastSlot);
        var mana = w.Hero.Mana;
        var before = Shots(w);
        Assert.True(w.Hero.Weapons[0].Cooldown > 0f);
        WeaponsSystem.CancelCast(w.Hero);
        Assert.Equal(0f, w.Hero.Weapons[0].Cooldown);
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
