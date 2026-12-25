using DiabloDefenceRemastered.Core.Data.Loading;
using DiabloDefenceRemastered.Core.Modules;
using DiabloDefenceRemastered.Tests.Combat;
using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Weapons;

/// <summary>
/// 썬더 스톰(2026-12-04 사용자 "썬더 스톰 추가" — 패턴 <c>storm</c>): 켜진 동안 둘레 <c>base.range</c> 안 적에게만 번개가 떨어지고,
/// 끝나면 꺼져 쿨이 흐른다. 빼 둔 주문(<c>offered: false</c>)은 보상 후보에 나오지 않는다.
/// </summary>
public class ThunderStormTests
{
    private static GameDefs RealDefs()
    {
        var context = GameModules.CreateContext();
        var data = DataLoader.Load(RealData.Dir, context.Parts, context.Validators);
        Assert.False(data.HasErrors, string.Join("\n", data.Errors));
        return data.Defs;
    }

    [Fact]
    public void RealData_ThunderStorm_Circle5Lightning_Offered()
    {
        var defs = RealDefs();
        var storm = defs.Weapons.Get("thunder_storm");
        Assert.Equal((5, Element.Lightning, "storm", true), (storm.Circle, storm.Element, storm.Pattern, storm.Offered));
        Assert.False(defs.Weapons.Get("corpse_explosion").Offered);
        Assert.False(defs.Weapons.Get("flame_wave").Offered);
        Assert.False(defs.Weapons.Get("poison_nova").Offered);
        Assert.False(defs.Weapons.Get("arcane_orbit").Offered);
        Assert.DoesNotContain(defs.Weapons.All, w => w.Element is Element.Poison or Element.Magic && w.Offered);
    }

    [Fact]
    public void Strikes_OnlyEnemiesInRange_ThenEnds_AndCoolsDown()
    {
        var defs = RealDefs();
        var t = CombatKit.World(defs, 3);
        var w = t.World;
        CombatKit.ClearWeapons(w);
        CombatKit.SetWeapon(w, 0, "thunder_storm", 1);
        var still = defs.Enemies.Get("skeleton") with { Resist = null, Speed = 0f };
        var near = t.AddEnemy(still, w.Hero.Pos + new Vector2(150f, 0f));
        var far = t.AddEnemy(still, w.Hero.Pos + new Vector2(-700f, 0f));
        near.Hp = far.Hp = 1e6f;
        t.HoldSpells();
        var duration = defs.Weapons.Get("thunder_storm").Levels["duration"][0]!.Value;
        var sawActive = false;
        for (var i = 0; i < (int)((duration + 1.5f) * World.TicksPerSecond); i++)
        {
            w.Hero.Hp = 100f;
            t.Step();
            sawActive |= w.Hero.Weapons[0].Pattern.Active;
            if (i == 30) t.World.Command = default;   // 한 번만 켜고 손을 뗀다
        }
        Assert.True(sawActive);
        Assert.False(w.Hero.Weapons[0].Pattern.Active);                 // 지속이 끝나 꺼짐
        Assert.True(w.Hero.Weapons[0].Cooldown > 0f);                   // 끝난 뒤 쿨이 흐름
        var interval = defs.Weapons.Get("thunder_storm").Levels["burst_interval"][0]!.Value;
        var minStrikes = (int)(duration / interval) - 1;
        Assert.True(1e6f - near.Hp >= minStrikes * 60f * 0.5f, $"near {1e6f - near.Hp}");   // 번개 흔들림 하한 0.5 배로도
        Assert.Equal(1e6f, far.Hp);                                     // 둘레 밖은 안 맞음
    }

    [Fact]
    public void NoEnemies_NoStrikes()
    {
        var defs = RealDefs();
        var t = CombatKit.World(defs, 3);
        var w = t.World;
        CombatKit.ClearWeapons(w);
        CombatKit.SetWeapon(w, 0, "thunder_storm", 1);
        t.HoldSpells();
        var spawned = 0;
        for (var i = 0; i < 3 * World.TicksPerSecond; i++)
        {
            t.Step();
            spawned += w.Projectiles.Count;
        }
        Assert.True(w.Hero.Weapons[0].Pattern.Active);
        Assert.Equal(0, spawned);
    }
}
