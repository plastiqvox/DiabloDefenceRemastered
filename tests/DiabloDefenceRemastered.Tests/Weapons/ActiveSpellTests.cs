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
}
