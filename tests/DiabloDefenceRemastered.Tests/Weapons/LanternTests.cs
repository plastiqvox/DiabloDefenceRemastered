using System.Text.Json;
using DiabloDefenceRemastered.Core.Sim.Progression;
using DiabloDefenceRemastered.Core.Sim.Heroes;
using DiabloDefenceRemastered.Core.Sim.Weapons;
using DiabloDefenceRemastered.Tests.Combat;
using DiabloDefenceRemastered.Tests.Data;
using DiabloDefenceRemastered.Tests.Heroes;
using DiabloDefenceRemastered.Tests.TestKit;

namespace DiabloDefenceRemastered.Tests.Weapons;

/// <summary>
/// 방 등불 — 무작위 버프 영역(2026-11-21 사용자 결정 "횃불이 랜덤한 버프 영역을 제공하는 건, 빛·어둠이 아니라" — <see cref="Lantern"/>):
/// 첫 촛불에 효과를 공개하고, 점화 완료 시 피격분을 돌려준다. 직접 켠 버프는 영역 밖에서도 유지된다.
/// </summary>
public class LanternTests
{
    private static (TestWorld T, World W) LampWorld(LampRulesDef lamps, MetaRulesDef? meta = null)
    {
        var d = BlinkKit.Defs();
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
        Count = 0, Radius = 150f, Burn = 2f, Cooldown = 1f, KindleRadius = 60f, KindleTime = 1f, KindleHealPct = 1f, Spacing = 200f, Linger = 1f,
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
        Assert.True(lamp.Known);
        Assert.Equal(-1, w.Hero.LampBuff);
        w.Hero.Pos = lamp.Pos + new Vector2(200f, 0f);
        for (var i = 0; i < Core.Sim.World.TicksPerSecond / 4; i++) Lantern.Tick(w);
        Assert.Equal(.4f, lamp.Kindle, 2);                                               // 켠 촛불 둘은 그대로
        w.Hero.Pos = lamp.Pos + new Vector2(40f, 0f);
        for (var i = 0; i < World.TicksPerSecond * 3 / 5; i++) Lantern.Tick(w);         // 남은 0.6초
        Assert.True(lamp.Lit);
        Assert.Equal(0, lamp.Buff);                                                      // 가중치 0 인 바람은 안 나옴
        w.Hero.Pos = lamp.Pos + new Vector2(-1000f, 0f);
        for (var i = 0; i < World.TicksPerSecond * 2 + 1; i++) Lantern.Tick(w);         // 2초 다 탐(남은 시간의 부동소수 오차 한 틱)
        Assert.False(lamp.Lit);
        Assert.False(lamp.Ready);                                                        // 기다림 1초
        for (var i = 0; i < Core.Sim.World.TicksPerSecond + 2; i++) Lantern.Tick(w);   // 1초(+ 부동소수 여유)
        Assert.True(lamp.Ready);
    }

    [Fact]
    public void LateRoom_ThirdCandleStaysVisibleWhileDodging()
    {
        var rules = TestLamps with { KindleTime = 3f };
        var (_, w) = LampWorld(rules);
        var lamp = new Lamp { Pos = w.Hero.Pos };
        w.Lamps.Add(lamp);
        for (var i = 0; i < 110; i++) Lantern.Tick(w);
        w.Hero.Pos += new Vector2(100, 0);
        for (var i = 0; i < 90; i++) Lantern.Tick(w);
        Assert.Equal(108, lamp.KindleTicks);
        var progress = lamp.KindleProgress(rules);
        Assert.Equal(3, Core.Art.RitualCandles.Lit(progress));
        Assert.Equal(0f, Core.Art.RitualCandles.Ember(progress));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void BurningLamp_BlocksOtherCirclesUntilBurnEnds(bool activeFirst)
    {
        var (t, w) = LampWorld(TestLamps);
        var first = new Lamp { Pos = w.Hero.Pos, Buff = 0 };
        var other = new Lamp { Pos = w.Hero.Pos + new Vector2(300, 0), Buff = 1 };
        w.Lamps.AddRange(activeFirst ? [first, other] : [other, first]);
        w.Hero.Pos = other.Pos;
        t.Step(30);
        Assert.Equal(30, other.KindleTicks);
        w.Hero.Pos = first.Pos;
        t.Step(60);
        Assert.True(first.Lit);
        Assert.False(other.CanKindle(w));
        Assert.Equal(24, other.KindleTicks); // 두 촛불을 완성한 단계
        w.Hero.Pos = other.Pos;
        w.Damage.ToHero(EntityId.None, 18);
        t.Step(90);
        Assert.Null(w.KindlingLamp);
        Assert.Equal(0, other.KindleDamage);
        Assert.Equal(24, other.KindleTicks);
        Assert.Equal(0, other.Kindles);
        Assert.Equal(first.Buff, w.Hero.LampBuff);
        Assert.Equal(0f, w.RunStats.Healing);
        Assert.Equal(82f, w.Hero.Hp);

        first.Burn = World.Dt;
        t.Step();
        Assert.True(other.CanKindle(w));
        Assert.Equal(24, other.KindleTicks);
        Assert.True(first.Cooldown > 0f);
        t.Step(35);
        Assert.Same(other, w.KindlingLamp);
        t.Step();
        Assert.True(other.Lit);
        Assert.Equal(other.Buff, w.Hero.LampBuff);
        Assert.Equal(0f, other.LastHeal);
        Assert.Equal(82f, w.Hero.Hp);
        t.Step(30);
        Assert.Equal(0f, first.Cooldown);
        Assert.False(first.CanKindle(w));
    }

    [Fact]
    public void OverlappingCircles_CannotBothIgniteInOneTick()
    {
        var (_, w) = LampWorld(TestLamps);
        w.Lamps.Add(new Lamp { Pos = w.Hero.Pos, KindleTicks = 59 });
        w.Lamps.Add(new Lamp { Pos = w.Hero.Pos, KindleTicks = 59 });
        Lantern.Tick(w);
        Assert.Single(w.Lamps, lamp => lamp.Lit);
        Assert.Null(w.KindlingLamp);
        Assert.Equal(1, w.Lamps.Sum(lamp => lamp.Kindles));
    }

    [Fact]
    public void Kindle_RestoresOnlyActualDamageInsideThisCircleOnce()
    {
        var (t, w) = LampWorld(TestLamps);
        var lamp = new Lamp { Pos = w.Hero.Pos };
        var other = new Lamp { Pos = lamp.Pos + new Vector2(300, 0) };
        w.Lamps.AddRange([lamp, other]);
        w.Hero.Hp = 80;
        w.Hero.Shield = 6;
        w.Hero.ShieldTime = 2;
        w.Damage.ToHero(EntityId.None, 16);
        w.Damage.ToHero(EntityId.None, 30); // 피격 무적
        t.Step(20);
        Assert.Equal(70f, w.Hero.Hp);
        Assert.Equal(10, lamp.KindleDamage);
        Assert.Equal(0, other.KindleDamage);
        w.Hero.Pos = lamp.Pos + new Vector2(120, 0);
        w.Damage.ToHero(EntityId.None, 12);
        t.Step(24);
        Assert.Equal(58f, w.Hero.Hp);
        Assert.Equal(10, lamp.KindleDamage);
        Assert.Equal(.2f, lamp.Kindle, 3);
        w.Hero.Pos = lamp.Pos;
        w.Damage.ToHero(EntityId.None, 8);
        t.Step(47);
        Assert.Equal(50f, w.Hero.Hp);
        Assert.False(lamp.Lit);
        t.Step();
        Assert.True(lamp.Lit);
        Assert.Equal(68f, w.Hero.Hp);
        Assert.Equal(18f, lamp.LastHeal);
        Assert.Equal(18f, w.RunStats.Healing);
        Assert.Equal(0, lamp.KindleDamage);
        w.Damage.ToHero(EntityId.None, 7);
        t.Step(250); // 타는 동안 받은 피해는 다음 점화에서 돌려주지 않는다.
        Assert.Equal(2, lamp.Kindles);
        Assert.Equal(61f, w.Hero.Hp);
        Assert.Equal(0f, lamp.LastHeal);
        Assert.Equal(18f, w.RunStats.Healing);
    }

    [Fact]
    public void Kindle_CapsHealingAndRestoresOneDodgeWithoutResettingDash()
    {
        var (_, w) = LampWorld(TestLamps);
        var lamp = new Lamp { Pos = w.Hero.Pos, KindleDamage = 20 };
        w.Lamps.Add(lamp);
        w.Hero.Hp = 96;
        w.Hero.Stamina = 10;
        w.Hero.DashTime = .1f;
        for (var i = 0; i < World.TicksPerSecond; i++) Lantern.Tick(w);
        Assert.Equal(100f, w.Hero.Hp);
        Assert.Equal(4f, w.RunStats.Healing);
        Assert.Equal(4f, lamp.LastHeal);
        Assert.Equal(40f, w.Hero.Stamina);
        Assert.Equal(.1f, w.Hero.DashTime);
        Lantern.Tick(w);
        Assert.Equal(40f, w.Hero.Stamina);
    }

    [Fact]
    public void Kindle_DeathBeforeCompletionEndsPreviewWithoutHealing()
    {
        var (t, w) = LampWorld(TestLamps);
        var lamp = new Lamp { Pos = w.Hero.Pos, KindleDamage = 15 };
        w.Lamps.Add(lamp);
        t.Step(58);
        Assert.Same(lamp, w.KindlingLamp);
        w.Damage.ToHero(EntityId.None, 130);
        t.Step();
        Assert.True(w.Hero.Dead);
        Assert.Null(w.KindlingLamp);
        Assert.False(lamp.Lit);
        Assert.Equal(0, lamp.KindleDamage);
        Assert.Equal(0f, w.RunStats.Healing);
    }

    [Fact]
    public void Kindle_LethalHitDoesNotHealOrCarryCreditThroughRevival()
    {
        var (t, w) = LampWorld(TestLamps);
        var lamp = new Lamp { Pos = w.Hero.Pos, KindleDamage = 15 };
        w.Lamps.Add(lamp);
        w.RunStats.DeathDefiance = 1;
        w.Damage.ToHero(EntityId.None, 130);
        t.Step(60);
        Assert.True(lamp.Lit);
        Assert.Equal(40f, w.Hero.Hp);
        Assert.Equal(0f, lamp.LastHeal);
    }

    /// <summary>영역 안이면 버프(능력치에 더해짐), 나가도 linger 초 남고, 그 뒤 사라지면 능력치도 돌아온다(사용자 결정 "영역 안 + 나가도 3초").</summary>
    [Fact]
    public void Buff_InZone_LingersAfterLeaving_AddsStats()
    {
        var (_, w) = LampWorld(TestLamps with { Burn = 99f });
        w.Presentation.Enabled = true;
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
        Assert.DoesNotContain(w.Presentation.Cues.AsSpan().ToArray(), c => c.Kind == CueKind.LampExpired);
        for (var i = 0; i < Core.Sim.World.TicksPerSecond / 2 + 2; i++) Lantern.Tick(w);
        Assert.Equal(-1, w.Hero.LampBuff);
        Assert.Single(w.Presentation.Cues.AsSpan().ToArray(), c => c.Kind == CueKind.LampExpired);
        Assert.True(w.Combat.StatsDirty);
        HeroStats.Recompute(w);
        Assert.Equal(baseDamage, w.Hero.Stats[StatKey.DamagePct], 4);
    }

    private static void WaitForBurnout(World w)
    {
        var limit = (int)MathF.Ceiling(Lantern.LampRules(w)!.Burn * World.TicksPerSecond) + 1;
        for (var i = 0; i < limit && w.HasLitLamp; i++) Lantern.Tick(w);
        Assert.False(w.HasLitLamp);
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
            WaitForBurnout(w);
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
        Buffs = [.. TestLamps.Buffs, new LampBuffDef { Id = "frail", Name = "속죄", Weight = 100, Curse = true, Stats = new Dictionary<StatKey, float> { [StatKey.DamageReduction] = .3f, [StatKey.DamagePct] = -.15f } }],
    };

    [Fact]
    public void FirstCandle_RevealsCurseBeforeCommitment_BothStatsStartOnCompletion()
    {
        var (t, w) = LampWorld(CurseLamps with { CurseChance = 1 });
        var lamp = new Lamp { Pos = w.Hero.Pos };
        w.Lamps.Add(lamp);
        t.Step(11);
        Assert.False(lamp.Known);
        t.Step();
        Assert.True(lamp.Known);
        Assert.True(Lantern.BuffDef(w, lamp.Buff)!.Curse);
        w.Hero.Pos += new Vector2(100, 0);
        t.Step(90);
        Assert.Null(Lantern.ActiveBuff(w));
        Assert.Equal(0f, w.Hero.Stats[StatKey.DamageReduction]);
        w.Hero.Pos = lamp.Pos;
        t.Step(48);
        Assert.True(lamp.Lit);
        Assert.Equal(.3f, w.Hero.Stats[StatKey.DamageReduction]);
        Assert.Equal(-.15f, w.Hero.Stats[StatKey.DamagePct]);
    }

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
            WaitForBurnout(w);
            w.Hero.Pos = lamp.Pos + new Vector2(20f, 0f);
            for (var i = 0; i < Core.Sim.World.TicksPerSecond + 2; i++) Lantern.Tick(w);
            Assert.True(lamp.Lit);
            Assert.Equal(curse, Lantern.BuffDef(w, lamp.Buff)!.Curse);
        }
        Assert.Equal(curse, Lantern.ActiveBuff(w)!.Curse);                               // 켠 등불의 저주가 주인공에게 붙는다
    }

    /// <summary>오그던 해금(growth_lamp_*): 켜는 시간 −·타는 시간 +·저주 −·미리 보기 + 가 단계만큼 붙고, 바닥(켜는 0.5초·확률 0..1)에서 멈춘다. 판 설정이 바뀌면 다시 셈.</summary>
    private static MetaRulesDef OgdenRules() =>
        RealData.Read("rules/meta.json")["rules"]!["meta"]!.Deserialize<MetaRulesDef>(TestJson.Options)!;

    [Fact]
    public void Ogden_PlacementUnlocksRecoveryAndExistingRanksWithoutLosingRefunds()
    {
        var meta = OgdenRules();
        var lamps = RealData.Read("rules/lantern.json")["rules"]!["lantern"]!["lamps"]!.Deserialize<LampRulesDef>(TestJson.Options)!;
        var (_, w) = LampWorld(lamps, meta);
        var placement = meta.Upgrades.Single(u => u.Id == "growth_lamp_count");
        var heal = meta.Upgrades.Single(u => u.Id == "growth_lamp_heal");
        Assert.False(Lantern.Active(w));
        Assert.Equal(0f, Lantern.LampRules(w)!.KindleHealPct);
        Assert.False(MetaProgress.Buy(heal, w.Options.MetaRanks, 100, out _, out _));
        var old = new Dictionary<string, int> { ["growth_lamp_flint"] = 1 };
        w.Options = w.Options with { MetaRanks = old };
        Assert.False(Lantern.Active(w));
        Assert.Equal(5f, Lantern.LampRules(w)!.KindleTime);
        Assert.Equal(25, MetaProgress.RefundAll(meta, old));
        Assert.True(MetaProgress.Buy(placement, old, 15, out var ranks, out var left));
        Assert.Equal(10, left);
        w.Options = w.Options with { MetaRanks = ranks };
        Assert.True(Lantern.Active(w));
        Assert.Equal(4f, Lantern.LampRules(w)!.KindleTime);
        Assert.True(MetaProgress.Buy(heal, ranks, left, out var bought, out var balance));
        Assert.Equal(0, balance);
        Assert.True(MetaProgress.RefundBlocked(meta, placement, bought));
        Assert.Equal(40, MetaProgress.RefundAll(meta, bought));
        var flint = meta.Upgrades.Single(u => u.Id == "growth_lamp_flint");
        Assert.True(MetaProgress.Refund(meta, flint, bought, balance, out var onlyHeal, out var first));
        Assert.False(MetaProgress.Refund(meta, placement, onlyHeal, first, out _, out _));
        Assert.True(MetaProgress.Refund(meta, heal, onlyHeal, first, out var onlyPlacement, out var second));
        Assert.True(MetaProgress.Refund(meta, placement, onlyPlacement, second, out var empty, out var total));
        Assert.Empty(empty);
        Assert.Equal(40, total);
    }

    [Theory]
    [InlineData(0, 0f)]
    [InlineData(1, 4.5f)]
    [InlineData(2, 9f)]
    [InlineData(3, 13.5f)]
    [InlineData(4, 18f)]
    public void Ogden_HealingRanksMatchPreviewAndNeverGateTheBuff(int rank, float expected)
    {
        var (t, w) = LampWorld(TestLamps with { KindleHealPct = 0f }, OgdenRules());
        w.Presentation.Enabled = true;
        w.Options = w.Options with { MetaRanks = new Dictionary<string, int>
        {
            ["growth_lamp_count"] = Math.Max(1, rank), ["growth_lamp_heal"] = rank,
        } };
        var rules = Lantern.LampRules(w)!;
        Assert.Equal(Math.Max(1, rank), rules.Count);
        var lamp = new Lamp { Pos = w.Hero.Pos };
        w.Lamps.Add(lamp);
        w.Damage.ToHero(EntityId.None, 18);
        t.Step(59);
        Assert.Equal(82f, w.Hero.Hp);
        Assert.Equal(expected, Lantern.PendingHeal(w, lamp, rules));
        w.Hero.Stamina = 10;
        Lantern.Tick(w);
        Assert.True(lamp.Lit);
        Assert.NotNull(Lantern.ActiveBuff(w));
        Assert.Equal(82f + expected, w.Hero.Hp);
        Assert.Equal(expected, lamp.LastHeal);
        Assert.Equal(expected, w.RunStats.Healing);
        Assert.Equal(expected > 0 ? 1 : 0, w.Presentation.Cues.AsSpan().ToArray().Count(c => c.Kind == CueKind.LampRestored));
        Assert.Equal(rank == 0 ? 10f : 40f, w.Hero.Stamina);
    }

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

    /// <summary>저주 불은 강한 효과와 약점이 한 쌍이다. 배치·회복은 오그던에게 투자한다.</summary>
    [Fact]
    public void RealData_CursesAndLampUpgrades()
    {
        var lamps = RealData.Read("rules/lantern.json")["rules"]!["lantern"]!["lamps"]!;
        Assert.Equal(5f, (float)lamps["kindle_time"]!);
        Assert.InRange((float)lamps["curse_chance"]!, 0.01f, 0.5f);
        var curses = lamps["buffs"]!.AsArray().Where(b => (bool?)b!["curse"] == true).ToList();
        Assert.NotEmpty(curses);
        foreach (var c in curses)
        {
            var stats = c!["stats"]!.AsObject();
            Assert.Contains(stats, pair => (float)pair.Value! < 0f);
            Assert.Contains(stats, pair => (float)pair.Value! > 0f);
        }
        var ups = RealData.Read("rules/meta.json")["rules"]!["meta"]!["upgrades"]!.AsArray()
            .Where(u => (string?)u!["npc"] == "ogden").Select(u => (string)u!["id"]!).ToList();
        Assert.Equal(["growth_lamp_count", "growth_lamp_heal", "growth_lamp_flint", "growth_lamp_oil", "growth_lamp_wick", "growth_lamp_omen"], ups);
    }
}
