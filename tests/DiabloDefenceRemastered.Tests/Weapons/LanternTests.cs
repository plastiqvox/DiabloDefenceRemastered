using DiabloDefenceRemastered.Core.Sim.Heroes;
using DiabloDefenceRemastered.Core.Sim.Weapons;
using DiabloDefenceRemastered.Tests.Combat;
using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Weapons;

/// <summary>
/// 방 등불 — 무작위 버프 영역(2026-11-21 사용자 결정 "횃불이 랜덤한 버프 영역을 제공하는 건, 빛·어둠이 아니라" — <see cref="Lantern"/>):
/// 둘레에 머물러야 켜지고, 켜질 때 버프를 고르고, 영역 안이면 버프·나가면 잠깐 남고, 적이 끈다.
/// </summary>
public class LanternTests
{
    private static (TestWorld T, World W) LampWorld(LampRulesDef lamps)
    {
        var d = CombatKit.Defs();
        var defs = new GameDefs
        {
            Rules = d.Rules with { Lantern = new LanternRulesDef { Lamps = lamps } },
            Sprites = d.Sprites, SpriteSets = d.SpriteSets, Effects = d.Effects, Projectiles = d.Projectiles,
            Weapons = d.Weapons, Passives = d.Passives, HeroClasses = d.HeroClasses,
            Tilesets = d.Tilesets, Maps = d.Maps, Stages = d.Stages, Enemies = d.Enemies, Rewards = d.Rewards, Pickups = d.Pickups,
        };
        var t = CombatKit.World(defs);
        Lantern.Tick(t.World);                                                           // 첫 틱 — 등불 놓기(Count 0 이라 놓지 않음)
        return (t, t.World);
    }

    private static readonly LampRulesDef TestLamps = new()
    {
        Count = 0, Radius = 150f, Burn = 2f, Cooldown = 1f, KindleRadius = 60f, KindleTime = 1f, DouseRadius = 50f, DouseTime = 1f, Spacing = 200f, Linger = 1f,
        Buffs =
        [
            new LampBuffDef { Id = "wrath", Name = "분노", Weight = 100, Stats = new Dictionary<StatKey, float> { [StatKey.DamagePct] = 0.3f } },
            new LampBuffDef { Id = "wind", Name = "바람", Weight = 0, Stats = new Dictionary<StatKey, float> { [StatKey.MovePct] = 0.25f } },
        ],
    };

    /// <summary>둘레에 머물러야 켜지고(벗어나면 진행이 줄어듦), 켤 때 가중치로 버프를 고르고(가중치 0 은 안 나옴), 다 타면 꺼지고 기다렸다 다시.</summary>
    [Fact]
    public void Lamp_KindleByStaying_PicksBuff_BurnsOut_ThenCooldown()
    {
        var (_, w) = LampWorld(TestLamps);
        var lamp = new Lamp { Pos = w.Hero.Pos + new Vector2(100f, 0f) };
        w.Lamps.Add(lamp);
        Lantern.Tick(w);
        Assert.Equal(0f, lamp.Kindle);                                                   // 멀다(100 > 60)
        w.Hero.Pos = lamp.Pos + new Vector2(40f, 0f);
        for (var i = 0; i < Core.Sim.World.TicksPerSecond / 2; i++) Lantern.Tick(w);    // 0.5초 — 아직
        Assert.False(lamp.Lit);
        Assert.Equal(-1, lamp.Buff);
        w.Hero.Pos = lamp.Pos + new Vector2(200f, 0f);
        for (var i = 0; i < Core.Sim.World.TicksPerSecond / 4; i++) Lantern.Tick(w);    // 벗어나면 두 배로 줄어듦
        Assert.Equal(0f, lamp.Kindle, 2);
        w.Hero.Pos = lamp.Pos + new Vector2(40f, 0f);
        for (var i = 0; i < Core.Sim.World.TicksPerSecond + 2; i++) Lantern.Tick(w);    // 1초 머묾
        Assert.True(lamp.Lit);
        Assert.Equal(0, lamp.Buff);                                                      // 가중치 0 인 바람은 안 나옴
        w.Hero.Pos = lamp.Pos + new Vector2(-1000f, 0f);
        for (var i = 0; i < Core.Sim.World.TicksPerSecond * 2; i++) Lantern.Tick(w);    // 2초 다 탐
        Assert.False(lamp.Lit);
        Assert.False(lamp.Ready);                                                        // 기다림 1초
        for (var i = 0; i < Core.Sim.World.TicksPerSecond + 2; i++) Lantern.Tick(w);   // 1초(+ 부동소수 여유)
        Assert.True(lamp.Ready);
    }

    /// <summary>영역 안이면 버프(능력치에 더해짐), 나가도 linger 초 남고, 그 뒤 사라지면 능력치도 돌아온다(사용자 결정 "영역 안 + 나가도 3초").</summary>
    [Fact]
    public void Buff_InZone_LingersAfterLeaving_AddsStats()
    {
        var (_, w) = LampWorld(TestLamps with { Burn = 99f });
        HeroStats.Recompute(w);
        var baseDamage = w.Hero.Stats[StatKey.DamagePct];
        var lamp = new Lamp { Pos = w.Hero.Pos + new Vector2(100f, 0f), Burn = 99f, Buff = 0 };
        w.Lamps.Add(lamp);
        Lantern.Tick(w);
        Assert.Equal(0, w.Hero.LampBuff);                                                // 영역(150) 안
        Assert.True(w.Combat.StatsDirty);
        HeroStats.Recompute(w);
        Assert.Equal(baseDamage + 0.3f, w.Hero.Stats[StatKey.DamagePct], 4);
        Assert.Same(lamp, Lantern.HeroLamp(w));

        w.Hero.Pos = lamp.Pos + new Vector2(400f, 0f);
        for (var i = 0; i < Core.Sim.World.TicksPerSecond / 2; i++) Lantern.Tick(w);    // 0.5초 — 아직 남음(linger 1초)
        Assert.Equal(0, w.Hero.LampBuff);
        Assert.Null(Lantern.HeroLamp(w));
        for (var i = 0; i < Core.Sim.World.TicksPerSecond / 2 + 2; i++) Lantern.Tick(w);
        Assert.Equal(-1, w.Hero.LampBuff);
        Assert.True(w.Combat.StatsDirty);
        HeroStats.Recompute(w);
        Assert.Equal(baseDamage, w.Hero.Stats[StatKey.DamagePct], 4);
    }

    /// <summary>적이 켜진 등불을 끈다(2026-11-21 사용자 "몬스터에 의해 다시 꺼지는"): 둘레 적 수만큼 빨리, 없으면 진행이 줄어듦.</summary>
    [Fact]
    public void Lamp_EnemiesNearbyDouseIt()
    {
        var (t, w) = LampWorld(TestLamps with { Burn = 99f });
        var lamp = new Lamp { Pos = w.Hero.Pos + new Vector2(400f, 0f), Burn = 99f };
        w.Lamps.Add(lamp);
        var a = t.AddEnemy(lamp.Pos + new Vector2(20f, 0f));
        var b = t.AddEnemy(lamp.Pos + new Vector2(-20f, 0f));
        for (var i = 0; i < Core.Sim.World.TicksPerSecond / 2 - 2; i++) Lantern.Tick(w); // 둘이면 0.5초에 꺼짐 — 바로 앞
        Assert.True(lamp.Lit);
        a.Removed = b.Removed = true;
        for (var i = 0; i < 10; i++) Lantern.Tick(w);
        Assert.True(lamp.Lit);                                                           // 적이 없으면 진행이 줄어듦
        Assert.InRange(lamp.Douse, 0.7f, 0.8f);                                          // 0.93 → 10틱 동안 줄어 0.77
        var c = t.AddEnemy(lamp.Pos + new Vector2(0f, 20f));
        for (var i = 0; i < Core.Sim.World.TicksPerSecond + 2; i++) Lantern.Tick(w);
        Assert.False(lamp.Lit);
        Assert.True(lamp.Cooldown > 0f);
        GC.KeepAlive(c);
    }

    /// <summary>실제 데이터: 대성당 전용, 버프가 여럿이고 모든 능력치 키에 설명 라벨이 있다(HUD·툴팁 문구), 빛·어둠 키는 없다.</summary>
    [Fact]
    public void RealData_LampBuffs_HaveLabels()
    {
        var lantern = RealData.Read("rules/lantern.json")["rules"]!["lantern"]!;
        Assert.Null(lantern["dark_taken_mul"]);
        Assert.Contains("stage_cathedral", lantern["stages"]!.AsArray().Select(x => (string?)x));
        var buffs = lantern["lamps"]!["buffs"]!.AsArray();
        Assert.True(buffs.Count >= 3);
        var labels = RealData.Read("rules/hero.json")["rules"]!["level_up"]!["stat_labels"]!.AsObject();
        foreach (var b in buffs)
        {
            Assert.True((int)b!["weight"]! > 0);
            foreach (var (key, _) in b["stats"]!.AsObject())
                Assert.True(labels.ContainsKey(key), key);
        }
    }
}
