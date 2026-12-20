using DiabloDefenceRemastered.Core.Sim.Progression;
using DiabloDefenceRemastered.Core.Sim.Heroes;
using DiabloDefenceRemastered.Core.Sim.Weapons;
using DiabloDefenceRemastered.Tests.Combat;
using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Weapons;

/// <summary>
/// 방 등불 — 무작위 버프 영역(2026-11-21 사용자 결정 "횃불이 랜덤한 버프 영역을 제공하는 건, 빛·어둠이 아니라" — <see cref="Lantern"/>):
/// 둘레에 머물러야 켜지고, 켜질 때 버프를 고르고, 영역 안이면 버프·나가면 잠깐 남고, 적은 끄지 않는다.
/// </summary>
public class LanternTests
{
    private static (TestWorld T, World W) LampWorld(LampRulesDef lamps, MetaRulesDef? meta = null)
    {
        var d = CombatKit.Defs();
        var defs = new GameDefs
        {
            Rules = d.Rules with { Lantern = new LanternRulesDef { Lamps = lamps }, Meta = meta },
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
        Count = 0, Radius = 150f, Burn = 2f, Cooldown = 1f, KindleRadius = 60f, KindleTime = 1f, Spacing = 200f, Linger = 1f,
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

    /// <summary>
    /// 직접 켠 등불의 버프는 다 탈 때까지 영역 밖에서도 유지되고(2026-11-24 "횃불을 사수하면 영역을 벗어나도 유지"), 다 타면 linger 뒤 사라진다.
    /// 다시 켜면 같은 버프(2026-11-24 "동일한 위치에서 두 번 했을 경우 버프는 바뀌지 않도록") — 가중치가 같은 두 버프로 여러 등불을 켜 봐도 등불마다 늘 처음 것.
    /// </summary>
    [Fact]
    public void KindledLamp_BuffFollowsOutsideZone_RelightKeepsSameBuff()
    {
        var even = TestLamps with { Burn = 2f, Buffs = [TestLamps.Buffs[0], TestLamps.Buffs[1] with { Weight = 100 }] };
        var (_, w) = LampWorld(even);
        for (var k = 0; k < 6; k++) w.Lamps.Add(new Lamp { Pos = w.Hero.Pos + new Vector2(300f * (k + 1), 0f) });
        var tps = Core.Sim.World.TicksPerSecond;
        for (var k = 0; k < w.Lamps.Count; k++)
        {
            var lamp = w.Lamps[k];
            w.Hero.Pos = lamp.Pos + new Vector2(20f, 0f);
            for (var i = 0; i < tps + 2; i++) Lantern.Tick(w);                         // 1초 머물러 켬
            Assert.True(lamp.Lit);
            var first = lamp.Buff;
            Assert.Equal(k, w.HeldLamp);
            w.Hero.Pos = lamp.Pos + new Vector2(0f, 1000f);                               // 영역(150) 밖
            for (var i = 0; i < tps; i++) Lantern.Tick(w);
            Assert.True(lamp.Lit);
            Assert.Equal(first, w.Hero.LampBuff);                                         // 영역 밖에서도 그 버프
            Assert.Same(lamp, Lantern.HeroLamp(w));
            for (var i = 0; i < tps * 3; i++) Lantern.Tick(w);                            // 다 타고(2초) 기다림(1초)
            Assert.True(lamp.Ready);
            Assert.Equal(-1, w.Hero.LampBuff);                                            // 다 탄 뒤 linger(1초) 지나 사라짐
            w.Hero.Pos = lamp.Pos + new Vector2(20f, 0f);
            for (var i = 0; i < tps + 2; i++) Lantern.Tick(w);                            // 다시 켬
            Assert.True(lamp.Lit);
            Assert.Equal(first, lamp.Buff);
        }
    }

    /// <summary>적은 등불을 끄지 않는다(2026-11-21 사용자 "디펜스보단 서바이버로 — 지키는 건 스트레스"): 둘레에 적이 붙어 있어도 다 탈 때까지 켜져 있다.</summary>
    [Fact]
    public void Lamp_EnemiesNearby_DoNotDouseIt()
    {
        var (t, w) = LampWorld(TestLamps with { Burn = 3f });
        var lamp = new Lamp { Pos = w.Hero.Pos + new Vector2(400f, 0f), Burn = 3f };
        w.Lamps.Add(lamp);
        for (var i = 0; i < 4; i++) t.AddEnemy(lamp.Pos + new Vector2(10f * i, 10f));
        for (var i = 0; i < Core.Sim.World.TicksPerSecond * 2; i++) Lantern.Tick(w);
        Assert.True(lamp.Lit);
        for (var i = 0; i < Core.Sim.World.TicksPerSecond + 2; i++) Lantern.Tick(w);   // 3초 다 탐
        Assert.False(lamp.Lit);
        Assert.True(lamp.Cooldown > 0f);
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

    // ── 2026-11-24 사용자 "버프 시간 증가, 활성화 시간 감소, 좋은 등불 나올 확률, (디버프도 나올 수 있는 조건), 버프가 뭔지 미리 알 수 있는 확률" ──

    private static readonly LampRulesDef CurseLamps = TestLamps with
    {
        Buffs = [.. TestLamps.Buffs, new LampBuffDef { Id = "frail", Name = "쇠약", Weight = 100, Curse = true, Stats = new Dictionary<StatKey, float> { [StatKey.DamagePct] = -0.25f } }],
    };

    /// <summary>저주 확률 1 이면 저주 불만, 0 이면 버프 불만. 시작 방 번호 전이면 확률이 있어도 버프.</summary>
    [Theory]
    [InlineData(1f, 0, true)]
    [InlineData(0f, 0, false)]
    [InlineData(1f, 99, false)]
    public void Kindle_CurseChance_PicksCurseGroup(float chance, int fromRoom, bool curse)
    {
        var (_, w) = LampWorld(CurseLamps with { CurseChance = chance, CurseFromRoom = fromRoom });
        for (var k = 0; k < 4; k++) w.Lamps.Add(new Lamp { Pos = w.Hero.Pos + new Vector2(300f * (k + 1), 0f) });
        foreach (var lamp in w.Lamps)
        {
            w.Hero.Pos = lamp.Pos + new Vector2(20f, 0f);
            for (var i = 0; i < Core.Sim.World.TicksPerSecond + 2; i++) Lantern.Tick(w);
            Assert.True(lamp.Lit);
            Assert.Equal(curse, Lantern.BuffDef(w, lamp.Buff)!.Curse);
        }
        Assert.Equal(curse, Lantern.ActiveBuff(w)!.Curse);                               // 켠 등불의 저주가 주인공에게 붙는다
    }

    /// <summary>오그던 해금(growth_lamp_*): 켜는 시간 −·타는 시간 +·저주 −·미리 보기 + 가 단계만큼 붙고, 바닥(켜는 0.5초·확률 0..1)에서 멈춘다. 판 설정이 바뀌면 다시 셈.</summary>
    [Fact]
    public void MetaUpgrades_AdjustLampRules()
    {
        var meta = new MetaRulesDef
        {
            Upgrades =
            [
                new MetaUpgradeDef { Id = "flint", Costs = [1, 1, 1], LampKindle = -1f },
                new MetaUpgradeDef { Id = "oil", Costs = [1, 1], LampBurn = 10f },
                new MetaUpgradeDef { Id = "wick", Costs = [1, 1], LampCurse = -0.2f },
                new MetaUpgradeDef { Id = "omen", Costs = [1, 1, 1, 1, 1], LampReveal = 0.25f },
            ],
        };
        var (_, w) = LampWorld(TestLamps with { KindleTime = 3f, Burn = 30f, CurseChance = 0.3f, RevealChance = 0f }, meta);
        var plain = Lantern.LampRules(w)!;
        Assert.Equal((3f, 30f, 0.3f, 0f), (plain.KindleTime, plain.Burn, plain.CurseChance, plain.RevealChance));
        w.Options = w.Options with { MetaRanks = new Dictionary<string, int> { ["flint"] = 2, ["oil"] = 2, ["wick"] = 1, ["omen"] = 2 } };
        var r = Lantern.LampRules(w)!;
        Assert.Equal(1f, r.KindleTime, 3);
        Assert.Equal(50f, r.Burn, 3);
        Assert.Equal(0.1f, r.CurseChance, 3);
        Assert.Equal(0.5f, r.RevealChance, 3);
        w.Options = w.Options with { MetaRanks = new Dictionary<string, int> { ["flint"] = 3, ["wick"] = 2, ["omen"] = 5 } };
        r = Lantern.LampRules(w)!;
        Assert.Equal(MetaProgress.MinLampKindle, r.KindleTime, 3);                        // 3 − 3 = 0 → 바닥 0.5
        Assert.Equal((0f, 1f), (r.CurseChance, r.RevealChance));                          // 0.3 − 0.4 → 0, 1.25 → 1
    }

    /// <summary>켜는 시간 해금이 실제 켜기에 쓰인다: 기본 3초 → 해금 2단계면 1초 만에 켜짐.</summary>
    [Fact]
    public void MetaKindle_LightsSooner()
    {
        var meta = new MetaRulesDef { Upgrades = [new MetaUpgradeDef { Id = "flint", Costs = [1, 1], LampKindle = -1f }] };
        var (_, w) = LampWorld(TestLamps with { KindleTime = 3f }, meta);
        w.Options = w.Options with { MetaRanks = new Dictionary<string, int> { ["flint"] = 2 } };
        var lamp = new Lamp { Pos = w.Hero.Pos + new Vector2(20f, 0f) };
        w.Lamps.Add(lamp);
        for (var i = 0; i < Core.Sim.World.TicksPerSecond + 2; i++) Lantern.Tick(w);
        Assert.True(lamp.Lit);
    }

    /// <summary>버프를 아는 등불: 미리 보기에 걸렸거나 한 번 켠 적이 있으면(다시 켜도 같은 버프) 켜기 전에도 안다.</summary>
    [Fact]
    public void Known_RevealedOrKindledBefore()
    {
        Assert.False(new Lamp().Known);
        Assert.True(new Lamp { Revealed = true }.Known);
        Assert.True(new Lamp { Kindles = 1 }.Known);
    }

    /// <summary>실제 데이터: 저주 불이 있고 모두 능력치를 깎으며, 오그던 등불 해금 넷이 있다. 켜는 시간은 5초(2026-11-24 "좀 더 길게").</summary>
    [Fact]
    public void RealData_CursesAndLampUpgrades()
    {
        var lamps = RealData.Read("rules/lantern.json")["rules"]!["lantern"]!["lamps"]!;
        Assert.Equal(5f, (float)lamps["kindle_time"]!);
        Assert.InRange((float)lamps["curse_chance"]!, 0.01f, 0.5f);
        var curses = lamps["buffs"]!.AsArray().Where(b => (bool?)b!["curse"] == true).ToList();
        Assert.NotEmpty(curses);
        foreach (var c in curses)
            foreach (var (_, v) in c!["stats"]!.AsObject()) Assert.True((float)v! < 0f);
        var ups = RealData.Read("rules/meta.json")["rules"]!["meta"]!["upgrades"]!.AsArray()
            .Where(u => (string?)u!["npc"] == "ogden").Select(u => (string)u!["id"]!).ToList();
        Assert.Equal(["growth_lamp_flint", "growth_lamp_oil", "growth_lamp_wick", "growth_lamp_omen"], ups);
    }
}
