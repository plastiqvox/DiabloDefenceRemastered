using DiabloDefenceRemastered.Core.Data.Loading;
using DiabloDefenceRemastered.Core.Modules;
using DiabloDefenceRemastered.Core.Sim.Weapons;
using DiabloDefenceRemastered.Tests.Combat;
using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Weapons;

/// <summary>HUD 지속 테(2026-12-24, <see cref="WeaponsSystem.ActiveRatio"/>): 쓰면 이어지는 주문만 1에서 0으로 줄고, 나머지는 늘 0.</summary>
public class ActiveRatioTests
{
    private static readonly Lazy<GameDefs> Defs = new(() =>
    {
        var context = GameModules.CreateContext();
        var data = DataLoader.Load(RealData.Dir, context.Parts, context.Validators);
        Assert.False(data.HasErrors, string.Join("\n", data.Errors));
        return data.Defs;
    });

    private static TestWorld Setup(int slot, string id)
    {
        var t = CombatKit.World(Defs.Value);
        CombatKit.ClearWeapons(t.World);
        CombatKit.SetWeapon(t.World, slot, id, 1);
        var foe = t.AddEnemy(Defs.Value.Enemies.Get("skeleton") with { Armor = 0, Resist = null, Speed = 0f, Damage = 0f }, t.Hero.Pos + new Vector2(120f, 0f));
        foe.Hp = foe.MaxHp = 1e6f;
        t.Step();
        return t;
    }

    [Theory]
    [InlineData("fire_wall")]
    [InlineData("blizzard")]
    [InlineData("hydra")]
    [InlineData("thunder_storm")]
    [InlineData("frost_shield", true)]
    [InlineData("lightning_shield", true)]
    public void LastingSpell_StartsFull_ShrinksToZero(string id, bool guard = false)
    {
        var slot = guard ? WeaponSlots.GuardSlot : 0;
        var t = Setup(slot, id);
        Assert.Equal(0f, WeaponsSystem.ActiveRatio(t.World, slot));
        ref var weapon = ref t.Hero.Weapons[slot];
        var stats = WeaponStats.Resolve(weapon.Def!, 1, t.Hero.Stats, FirePatterns.Of(weapon.Def!));
        Assert.True(FirePatterns.Of(weapon.Def!).Fire(t.World, slot, ref weapon, stats));
        weapon.Cooldown = 60f;   // 끝난 뒤 다시 나가지 않게
        var last = WeaponsSystem.ActiveRatio(t.World, slot);
        Assert.InRange(last, 0.99f, 1f);
        var seconds = guard && id == "lightning_shield" ? HeroGuard.Value(weapon.Def!, "window", 1) : stats.Duration;
        var half = 0f;
        for (var i = 0; i < seconds * World.TicksPerSecond + 5; i++)
        {
            t.Step();
            var now = WeaponsSystem.ActiveRatio(t.World, slot);
            Assert.True(now <= last, $"{id}: {i}틱에 {last} → {now}");
            last = now;
            if (i == (int)(seconds * World.TicksPerSecond / 2f)) half = now;
        }
        Assert.InRange(half, 0.4f, 0.6f);
        Assert.Equal(0f, last);
    }

    /// <summary>한 번에 끝나는 주문, 스스로 날아다니는 주문, 자국만 남는 주문은 테를 두르지 않는다.</summary>
    [Theory]
    [InlineData("firebolt")]
    [InlineData("frost_nova")]
    [InlineData("meteor")]
    [InlineData("ball_lightning")]
    [InlineData("lightning_sentry")]
    public void OtherSpell_StaysZero(string id)
    {
        var t = Setup(0, id);
        ref var weapon = ref t.Hero.Weapons[0];
        var stats = WeaponStats.Resolve(weapon.Def!, 1, t.Hero.Stats, FirePatterns.Of(weapon.Def!));
        FirePatterns.Of(weapon.Def!).Fire(t.World, 0, ref weapon, stats);
        weapon.Cooldown = 60f;
        for (var i = 0; i < 120; i++)
        {
            Assert.Equal(0f, WeaponsSystem.ActiveRatio(t.World, 0));
            t.Step();
        }
    }

    /// <summary>앞서 깐 불길이 남은 채 다시 깔면 새것 기준으로 다시 가득 찬다. 죽으면 사라진다.</summary>
    [Fact]
    public void Recast_FollowsTheNewest_AndDeathClears()
    {
        var t = Setup(0, "fire_wall");
        ref var weapon = ref t.Hero.Weapons[0];
        var pattern = FirePatterns.Of(weapon.Def!);
        var stats = WeaponStats.Resolve(weapon.Def!, 1, t.Hero.Stats, pattern);
        pattern.Fire(t.World, 0, ref weapon, stats);
        weapon.Cooldown = 60f;
        t.Step(120);
        Assert.True(WeaponsSystem.ActiveRatio(t.World, 0) < 0.8f);
        pattern.Fire(t.World, 0, ref weapon, stats);
        Assert.InRange(WeaponsSystem.ActiveRatio(t.World, 0), 0.99f, 1f);
        t.Hero.Dead = true;
        Assert.Equal(0f, WeaponsSystem.ActiveRatio(t.World, 0));
    }
}
