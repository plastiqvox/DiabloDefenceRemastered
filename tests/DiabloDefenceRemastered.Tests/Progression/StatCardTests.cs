using DiabloDefenceRemastered.Core.Data.Loading;
using DiabloDefenceRemastered.Core.Modules;
using DiabloDefenceRemastered.Core.Sim.Combat;
using DiabloDefenceRemastered.Core.Sim.Heroes;
using DiabloDefenceRemastered.Core.Sim.Progression;
using DiabloDefenceRemastered.Tests.Combat;
using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Progression;

/// <summary>
/// 능력치 카드(2026-11-15 사용자 결정 "레벨은 스텟을 성장시키는걸로" — 능력치 카드 3장 중 하나, 무기·패시브는 방 보상에서만):
/// <c>rules.level_up.stat_cards</c> 가 있으면 레벨업 창은 그 카드만, 고르면 판 끝까지 쌓임(짐 <c>Mods</c>). 실제 데이터에 카드가 있다.
/// </summary>
public class StatCardTests
{
    private static readonly Lazy<GameDefs> RealDefs = new(() =>
    {
        var ctx = GameModules.CreateContext();
        var data = DataLoader.Load(RealData.Dir, ctx.Parts, ctx.Validators);
        Assert.False(data.HasErrors, string.Join("\n", data.Errors));
        return data.Defs;
    });

    [Fact]
    public void RealData_OffersThreeDistinctCardsAndStopsOfferingCappedFocus()
    {
        var w = CombatKit.World(RealDefs.Value).World;
        var pool = Build.StatCandidates(w);
        var seen = new HashSet<string>();
        for (var i = 0; i < 40; i++)
        {
            var draw = Build.Draw(w.Rng.LevelUp, pool, w.Defs.Rules.LevelUp!.Cards);
            Assert.Equal(3, draw.Count);
            Assert.Equal(3, draw.Select(c => c.Id).Distinct().Count());
            foreach (var c in draw) seen.Add(c.Id);
        }
        Assert.Equal(6, seen.Count);
        var focus = Build.Card(w, pool.Single(c => c.Id == "stat_focus"));
        Assert.Equal(["쿨다운 감소 +6%"], focus.Lines);
        for (var i = 0; i < 9; i++) Build.Apply(w, focus);
        Assert.Contains(Build.StatCandidates(w), c => c.Id == focus.Id);
        Build.Apply(w, focus);
        var cooldown = w.Hero.Stats[StatKey.CooldownPct];
        Assert.Equal(0.65f, cooldown, 4); // 마력 친화 5% + 집중 10장
        Assert.Equal(0.4f, DamageMath.FinalCooldown(1f, cooldown, 0f), 4);
        Assert.DoesNotContain(Build.StatCandidates(w), c => c.Id == focus.Id);
        Assert.Equal(80f, HeroStats.MoveSpeed(w.Hero));
    }

    [Fact]
    public void RealData_MovementAndEnduranceHaveSeparateEffects()
    {
        var w = CombatKit.World(RealDefs.Value).World;
        var blink = w.Defs.Rules.Hero!.Blink!;
        var pool = Build.StatCandidates(w);
        Build.Apply(w, Build.Card(w, pool.Single(c => c.Id == "stat_dexterity")));
        Assert.Equal(84f, HeroStats.MoveSpeed(w.Hero), 3);
        Assert.Equal(134f, HeroBlink.Distance(w.Hero, blink));
        Assert.Equal(0.05f, w.Hero.Stats[StatKey.CooldownPct], 4); // 마력 친화만 유지
        Assert.Equal(100f, HeroBlink.MaxStamina(w));
        var rare = Build.StatCard(w, pool.Single(c => c.Id == "stat_endurance"), 2, w.Defs.Rules.LevelUp!.Rare!.Mul);
        Assert.Equal(["최대 스태미나 +30", "스태미나 회복 속도 +20%"], rare.Lines);
        Build.Apply(w, rare);
        Assert.Equal(130f, HeroBlink.MaxStamina(w));
        Assert.Equal(30f, HeroBlink.Regen(w.Hero, blink), 3);
        Assert.Equal(134f, HeroBlink.Distance(w.Hero, blink));
    }

    [Fact]
    public void RealData_StartingDexterityKeepsBothOriginalBonuses()
    {
        var w = CombatKit.World(RealDefs.Value).World;
        w.Options = w.Options with { MetaRanks = new Dictionary<string, int> { ["meta_dexterity"] = 2 } };
        MetaProgress.ApplyStart(w);
        Assert.Equal(0.15f, w.Hero.Stats[StatKey.CooldownPct], 4); // 마력 친화 5% + 시작 민첩 2단계
        Assert.Equal(0.08f, w.Hero.Stats[StatKey.MovePct], 4);
        Assert.Equal(0f, w.Hero.Stats[StatKey.BlinkDistance]);
    }

    [Theory]
    [InlineData(2, 1f)]
    [InlineData(7, 0.9f)]
    [InlineData(12, 0.8f)]
    [InlineData(17, 0.7f)]
    [InlineData(27, 0.5f)]
    [InlineData(80, 0.5f)]
    public void RealData_NewCardsDecayWithLevelAndKeepRareMultiplier(int level, float scale)
    {
        var w = CombatKit.World(RealDefs.Value).World;
        var rules = w.Defs.Rules.LevelUp!;
        Assert.Equal(scale, rules.StatCardScale(level), 4);
        foreach (var c in Build.StatCandidates(w))
        {
            var normal = Build.StatCard(w, c, level, 1f);
            var rare = Build.StatCard(w, c, level, rules.Rare!.Mul);
            Assert.False(normal.Rare);
            Assert.True(rare.Rare);
            var before = w.Combat.Mods.ToArray();
            Build.Apply(w, normal);
            var after = w.Combat.Mods.ToArray();
            Build.Apply(w, rare);
            foreach (var (key, value) in Build.Filler(w, c.Id)!.Stats)
            {
                var i = (int)key;
                var delta = after[i] - before[i];
                var tolerance = key is StatKey.MaxHp or StatKey.MaxMana or StatKey.BlinkCharges or StatKey.BlinkDistance ? 0.501f : 0.00051f;
                Assert.InRange(delta, value * scale - tolerance, value * scale + tolerance);
                Assert.Equal(delta * 2, w.Combat.Mods[i] - after[i], 4);
            }
        }
    }

    [Fact]
    public void RealData_QueuedOffersUseTheirOwnLevelAndPreserveAutomaticGrowth()
    {
        var w = CombatKit.World(RealDefs.Value).World;
        var p = (ProgressionService)w.Progression!;
        var hp = w.Hero.MaxHp;
        p.AddXp(12 + 37);
        Assert.Equal(3, p.Level);
        Assert.Equal(hp + 8, w.Hero.MaxHp);
        Assert.Equal(0.10f, w.Hero.Stats[StatKey.DamagePct], 4);
        Assert.Equal(2, p.Offer().Level);
        foreach (var card in p.Offer().Cards)
            Assert.Equal(Build.Filler(w, card.Id)!.Stats, card.StatBonus!.Stats);
        p.Choose(0);
        var saved = w.Combat.Mods.ToArray();
        p.AddRerolls(1);
        for (var i = 0; i < 2; i++)
        {
            if (i == 1) p.Reroll();
            Assert.Equal(3, p.Offer().Level);
            Assert.Equal(3, p.Offer().Cards.Count);
            foreach (var card in p.Offer().Cards)
            {
                var candidate = Build.StatCandidates(w).Single(c => c.Id == card.Id);
                Assert.Equal(Build.StatCard(w, candidate, 3, 1f).Lines, card.Lines);
            }
        }
        Assert.Equal(saved, w.Combat.Mods);
    }

    [Fact]
    public void RealData_FloorKeepsVitalityHealingAndDisplayedValuesInSync()
    {
        var w = CombatKit.World(RealDefs.Value).World;
        var vit = Build.StatCandidates(w).Single(c => c.Id == "stat_vitality");
        var card = Build.StatCard(w, vit, 27, 1f);
        Assert.Equal(["즉시 회복 13", "최대 체력 +13", "방어 +0.5"], card.Lines);
        var hp = w.Hero.Hp;
        var max = w.Hero.MaxHp;
        Build.Apply(w, card);
        Assert.Equal(hp + 13, w.Hero.Hp);
        Assert.Equal(max + 13, w.Hero.MaxHp);
        Assert.Equal(0.5f, w.Hero.Stats[StatKey.Armor]);
    }

    private static GameDefs WithStatCards(bool xpOnKill = false, RareCardDef? rare = null, Dictionary<StatKey, float>? perLevel = null)
    {
        var d = CombatKit.Defs();
        var rules = d.Rules.LevelUp! with
        {
            StatCards =
            [
                new FillerCardDef { Id = "s_str", Name = "힘", Weight = 1, Stats = new Dictionary<StatKey, float> { [StatKey.DamagePct] = 0.1f } },
                new FillerCardDef { Id = "s_vit", Name = "활력", Weight = 1, Heal = 20, Stats = new Dictionary<StatKey, float> { [StatKey.MaxHp] = 20f } },
                new FillerCardDef { Id = "s_dex", Name = "민첩", Weight = 1, Stats = new Dictionary<StatKey, float> { [StatKey.CooldownPct] = 0.05f } },
                new FillerCardDef { Id = "s_none", Name = "없음", Weight = 0, Stats = new Dictionary<StatKey, float> { [StatKey.Armor] = 99f } },
            ],
        };
        return new GameDefs
        {
            Rules = d.Rules with { LevelUp = rules with { XpOnKill = xpOnKill, Rare = rare, PerLevel = perLevel ?? [] } },
            Sprites = d.Sprites, SpriteSets = d.SpriteSets, Effects = d.Effects, Projectiles = d.Projectiles,
            Weapons = d.Weapons, Passives = d.Passives, HeroClasses = d.HeroClasses,
            Tilesets = d.Tilesets, Maps = d.Maps, Stages = d.Stages, Enemies = d.Enemies, Rewards = d.Rewards, Pickups = d.Pickups,
        };
    }

    [Fact]
    public void LevelUp_OffersOnlyStatCards_WeightZeroNever()
    {
        for (ulong seed = 1; seed <= 20; seed++)
        {
            var t = CombatKit.World(WithStatCards(), seed);
            var w = t.World;
            ((ProgressionService)w.Progression!).AddXp(5);
            var offer = w.Progression.Offer();
            Assert.Equal(3, offer.Cards.Count);
            Assert.All(offer.Cards, c => Assert.Equal(CardKind.Filler, c.Kind));
            Assert.Equal(3, offer.Cards.Select(c => c.Id).Distinct().Count());
            Assert.DoesNotContain(offer.Cards, c => c.Id == "s_none");
        }
    }

    [Fact]
    public void Choose_StatCard_StacksIntoModsAndHeroStats()
    {
        var t = CombatKit.World(WithStatCards());
        var w = t.World;
        var max = w.Hero.MaxHp;
        for (var i = 0; i < 2; i++)
        {
            ((ProgressionService)w.Progression!).AddXp(1000);
            while (w.Progression.PendingLevelUps > 0)
            {
                var offer = w.Progression.Offer();
                var vit = offer.Cards.ToList().FindIndex(c => c.Id == "s_vit");
                if (vit >= 0) { w.Progression.Choose(vit); break; }
                w.Progression.Choose(0);
            }
        }
        Assert.True(w.Combat.Mods[(int)StatKey.MaxHp] >= 20f);
        Assert.Equal(max + w.Combat.Mods[(int)StatKey.MaxHp], w.Hero.MaxHp);
    }

    /// <summary>
    /// 2026-12-03 육성 재설계(gdd 74.2): 레벨 자동 성장 — (레벨 − 1) × per_level 이 능력치에 붙는다. 지금 체력은 채우지 않는다(같은 날 "자동 회복은 빼자").
    /// 희귀 카드 — 그 레벨 창부터 확률(여기선 1)로 값 × mul, 고르면 그 배율로 쌓인다. 그 레벨 전 창에는 없다.
    /// </summary>
    [Fact]
    public void PerLevel_Growth_And_RareCards()
    {
        var d = WithStatCards(rare: new RareCardDef { FromLevel = 3, Chance = 1f, Mul = 2f },
                              perLevel: new Dictionary<StatKey, float> { [StatKey.DamagePct] = 0.05f, [StatKey.MaxHp] = 4f });
        var t = CombatKit.World(d);
        var w = t.World;
        var p = (ProgressionService)w.Progression!;
        var max = w.Hero.MaxHp;
        var hp = w.Hero.Hp;
        p.AddXp(p.XpToNext);   // Lv2
        Assert.Equal(2, p.Level);
        Assert.Equal(0.05f, w.Hero.Stats[StatKey.DamagePct], 3);
        Assert.Equal(max + 4, w.Hero.MaxHp);
        Assert.Equal(hp, w.Hero.Hp, 3);   // 레벨업은 회복이 아님(2026-12-03 "자동 회복은 빼자")
        Assert.All(p.Offer().Cards, c => Assert.False(c.Rare));   // Lv2 창 — 희귀는 Lv3 부터
        p.Choose(p.Offer().Cards.ToList().FindIndex(c => c.Id != "s_vit"));

        p.AddXp(p.XpToNext);   // Lv3
        var offer = p.Offer();
        Assert.All(offer.Cards, c => Assert.True(c.Rare));
        var vit = offer.Cards.ToList().FindIndex(c => c.Id == "s_vit");
        if (vit < 0) return;   // 뽑기에 활력이 없으면 쌓임 확인은 건너뜀(씨앗 고정이라 늘 같은 결과)
        Assert.Contains(offer.Cards[vit].Lines, l => l.Contains("40"));
        p.Choose(vit);
        Assert.Equal(40f, w.Combat.Mods[(int)StatKey.MaxHp], 3);
    }

    /// <summary>치명 피해(2026-12-03 정밀 카드): 치명 배율 = 2 + crit_damage, 반올림 뒤 방어를 뺀다.</summary>
    [Fact]
    public void CritDamage_AddsToCritMultiplier()
    {
        Assert.Equal(20, Core.Sim.Combat.DamageMath.HeroToEnemy(10f, 0f, true, 0));
        Assert.Equal(25, Core.Sim.Combat.DamageMath.HeroToEnemy(10f, 0f, true, 0, 0.5f));
        Assert.Equal(22, Core.Sim.Combat.DamageMath.HeroToEnemy(10f, 0f, true, 3, 0.5f));
        Assert.Equal(10, Core.Sim.Combat.DamageMath.HeroToEnemy(10f, 0f, false, 0, 0.5f));   // 치명 아니면 그대로
    }

    /// <summary>경험치 보석 없애기(2026-11-15 — <c>xp_on_kill</c>): 처치 순간 경험치가 바로 들어오고 보석은 떨어지지 않는다. 끄면 예전처럼 보석.</summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public void XpOnKill_OnlyUnsummonedEnemiesGiveXpOrGems(bool direct, bool summoned)
    {
        var t = CombatKit.World(WithStatCards(direct));
        var w = t.World;
        var e = t.AddEnemy(w.Hero.Pos + new Vector2(200f, 0f));
        if (summoned) e.Source = SpawnSource.Summon;
        var kills = w.RunStats.Kills;
        var xp = w.RunStats.XpCollected;
        e.Dead = true;
        e.KillCause = KillCause.Damage;
        t.Step();
        var gems = 0;
        for (var i = 0; i < w.Pickups.Count; i++) if (!w.Pickups[i].Removed && w.Pickups[i].Def.Kind == PickupKind.Xp) gems++;
        Assert.Equal(kills + 1, w.RunStats.Kills);
        Assert.Equal(!summoned && !direct ? 1 : 0, gems);
        if (!summoned && direct) Assert.True(w.RunStats.XpCollected > xp);
        else Assert.Equal(xp, w.RunStats.XpCollected);
    }

    [Fact]
    public void RealData_HasStatCards_ElixirGivesPassives()
    {
        var hero = RealData.Read("rules/hero.json")["rules"]!["level_up"]!["stat_cards"]!.AsArray();
        Assert.Equal(6, hero.Count);
        var tome = RealData.Read("rewards.json")["rewards"]!.AsArray().First(r => (string?)r!["id"] == "reward_elixir")!;   // 2026-11-18 패시브는 엘릭서(마법서는 키 주문만)
        Assert.True((float)tome["cards"]!["new_passive"]! > 0f);
    }
}
