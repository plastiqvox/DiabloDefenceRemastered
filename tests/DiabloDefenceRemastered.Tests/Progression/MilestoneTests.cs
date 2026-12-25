using System.Text.Json.Nodes;
using DiabloDefenceRemastered.Core.Data.Loading;
using DiabloDefenceRemastered.Core.Modules;
using DiabloDefenceRemastered.Core.Save;
using DiabloDefenceRemastered.Core.Sim.Heroes;
using DiabloDefenceRemastered.Core.Sim.Progression;
using DiabloDefenceRemastered.Core.Sim.Weapons;
using DiabloDefenceRemastered.Tests.Data;
using DiabloDefenceRemastered.Tests.Combat;

namespace DiabloDefenceRemastered.Tests.Progression;

/// <summary>
/// 해금 이정표(2026-12-04 — gdd 74.5·74.9 4단계, 사용자 "액트를 깨야 어둠파편 업글요소 해금되게할것, 스펠도 해금??"): 판이 중간 보스·보스 방을 넘으면 저장에 남고,
/// 넘은 이정표가 주문 서클·잠긴 주문·패시브·마을 계층을 연다. 케인 주문 해금은 없애고 산 저장에는 파편을 돌려준다. 실데이터.
/// </summary>
public class MilestoneTests
{
    private static readonly Lazy<GameDefs> Defs = new(() =>
    {
        var ctx = GameModules.CreateContext();
        var r = DataLoader.Load(RealData.Dir, ctx.Parts, ctx.Validators);
        Assert.False(r.HasErrors, string.Join("\n", r.Errors));
        return r.Defs;
    });

    private const string Act1 = "stage_cathedral";

    [Fact]
    public void Reached_ByDepth_RoomPassedOrVictory()
    {
        var d = Defs.Value;
        Assert.Empty(MetaProgress.Reached(d, Act1, new RunDepth(1, 5), victory: false));                      // 로트피스트 방에서 죽음
        Assert.Equal(["ms_rotfeast"], MetaProgress.Reached(d, Act1, new RunDepth(1, 6), false));             // 그 방을 넘어 6번 방
        Assert.Equal(["ms_rotfeast", "ms_blackash"], MetaProgress.Reached(d, Act1, new RunDepth(1, 9), false)); // 해골왕에게 죽음
        Assert.Equal(["ms_rotfeast", "ms_blackash", "ms_skeleton_king"], MetaProgress.Reached(d, Act1, new RunDepth(1, 9), true));
        Assert.Empty(MetaProgress.Reached(d, "no_such_act", new RunDepth(1, 9), true));
    }

    [Fact]
    public void CirclesAndLockedContent_OpenOnlyAfterMilestone()
    {
        var w = new World(Defs.Value, 1);
        HeroSetup.Create(w);
        var p = new ProgressionService(w);
        w.Progression = p;
        var tome = w.Defs.Rewards.Get("reward_tome");
        List<string> Fresh() => p.RewardPool(tome, int.MaxValue).Where(c => c.Kind == CardKind.NewWeapon).Select(c => c.Id).ToList();

        Assert.True(MetaProgress.CircleOpen(w, 3));
        Assert.False(MetaProgress.CircleOpen(w, 4));
        Assert.False(MetaProgress.CircleOpen(w, 5));
        var start = Fresh();
        Assert.Contains("fireball", start);
        Assert.DoesNotContain("lightning", start);   // 2026-12-24 후보에서 뺌
        Assert.Contains("lightning_sentry", start);
        Assert.Contains("chain_lightning", start);
        Assert.Contains("fire_wall", start);
        Assert.Contains("nova", start);
        Assert.Equal(3, w.Defs.Weapons.Get("nova").Circle);
        Assert.DoesNotContain(start, id => w.Defs.Weapons.Get(id).Circle >= 4);
        Assert.False(MetaProgress.Unlocked(w, "element_cross"));

        w.Options = w.Options with { Milestones = ["ms_rotfeast"] };
        var mid = Fresh();
        Assert.Contains(mid, id => w.Defs.Weapons.Get(id).Circle == 4);
        Assert.Contains("ball_lightning", mid);
        Assert.DoesNotContain(mid, id => w.Defs.Weapons.Get(id).Circle == 5);

        w.Options = w.Options with { Milestones = ["ms_rotfeast", "ms_blackash", "ms_skeleton_king"] };
        var all = Fresh();
        Assert.Contains("thunder_storm", all);
        // 2026-12-04 플레이어 후보에서 뺀 주문(offered false — 코프스·플레임 웨이브·독·비전)은 이정표를 다 열어도 나오지 않는다
        Assert.DoesNotContain(all, id => !w.Defs.Weapons.Get(id).Offered);
        Assert.DoesNotContain("arcane_orbit", all);
        Assert.DoesNotContain("corpse_explosion", all);
        Assert.True(MetaProgress.Unlocked(w, "element_cross"));
        Assert.True(MetaProgress.Unlocked(w, "guard"));
    }

    [Fact]
    public void LightningSpells_CanBeLearnedAndUpgradedIndependently()
    {
        var w = new World(Defs.Value, 1);
        HeroSetup.Create(w);
        List<Candidate> Pool(int cap)
        {
            var pool = new List<Candidate>();
            Build.WeaponCandidates(w, pool, 1f, 1f, cap);
            return pool;
        }

        void Pick(int cap, string id, CardKind kind, int levels = 1)
        {
            var choice = Assert.Single(Pool(cap), c => c.Id == id && c.Kind == kind);
            Build.Apply(w, Build.Card(w, choice, levels), levels);
        }

        Assert.DoesNotContain(Pool(2), c => c.Id == "chain_lightning");
        Pick(2, "charged_bolt", CardKind.NewWeapon);
        Pick(2, "charged_bolt", CardKind.WeaponUpgrade, 4);
        Pick(3, "chain_lightning", CardKind.NewWeapon);
        Pick(3, "chain_lightning", CardKind.WeaponUpgrade);
        Assert.Equal(5, w.Hero.Weapons[Build.WeaponSlotOf(w.Hero, "charged_bolt")].Level);
        Assert.Equal(2, w.Hero.Weapons[Build.WeaponSlotOf(w.Hero, "chain_lightning")].Level);
    }

    [Fact]
    public void Tier2_OpensOnRotfeast_OpensText()
    {
        var meta = Defs.Value.Rules.Meta!;
        Assert.False(MetaProgress.TierOpen(meta, 2, _ => 5, []));                     // 해골왕을 이겨도 이정표가 없으면 닫힘(조건이 이정표로 바뀜)
        Assert.True(MetaProgress.TierOpen(meta, 2, _ => 0, ["ms_rotfeast"]));
        Assert.True(MetaProgress.TierOpen(meta, 1, _ => 0, []));
        var rot = meta.Milestones.First(m => m.Id == "ms_rotfeast");
        Assert.Equal("서클 4 주문 · 마을 2계층", MetaProgress.Opens(Defs.Value, rot));   // 비전 구체 해금은 2026-12-04 뺌(offered false)
        Assert.Equal(["ms_rotfeast", "ms_blackash", "ms_skeleton_king"], MetaProgress.PresetMilestones(meta, "max"));
        Assert.Empty(MetaProgress.PresetMilestones(meta, "t1"));
    }

    [Fact]
    public void SaveBook_RecordsMilestones_FreshOnlyOnce_Persists()
    {
        using var dir = new TempDir();
        var a = SaveBook.Open(dir.Path, Defs.Value);
        Assert.Null(a.RecordRunEnd(5, null, []).NewMilestones);
        Assert.Equal(["ms_rotfeast"], a.RecordRunEnd(5, null, ["ms_rotfeast"]).NewMilestones!);
        Assert.Equal(["ms_blackash"], a.RecordRunEnd(5, null, ["ms_rotfeast", "ms_blackash"]).NewMilestones!);
        var b = SaveBook.Open(dir.Path, Defs.Value);
        Assert.Equal(["ms_blackash", "ms_rotfeast"], b.Milestones.Order());
        Assert.Equal(2, b.Data.Milestones["ms_rotfeast"]);
        Assert.Equal(SaveData.CurrentVersion, (int)JsonNode.Parse(File.ReadAllText(b.SavePath!))!["version"]!);
        Assert.Equal(5, SaveData.CurrentVersion);
    }

    [Theory]
    [InlineData(1, 60)]
    [InlineData(2, 160)]
    public void SaveBook_RetiredStartingArea_RefundsPaidRanksOnce(int rank, int refund)
    {
        using var dir = new TempDir();
        var path = Path.Combine(dir.Path, SaveBook.SaveFileName);
        File.WriteAllText(path, $$"""{ "version": 3, "meta_shards": 10, "meta_ranks": { "meta_fortitude": {{rank}}, "meta_vitality": 2 } }""");
        var book = SaveBook.Open(dir.Path, Defs.Value);
        Assert.Equal(10 + 60 + refund, book.MetaShards);
        Assert.Empty(book.MetaRanks);
        Assert.Equal(10 + 60 + refund, SaveBook.Open(dir.Path, Defs.Value).MetaShards);
    }

    [Fact]
    public void SaveBook_RetiredCainUnlocks_RefundedAndRemovedOnce()
    {
        using var dir = new TempDir();
        var path = Path.Combine(dir.Path, SaveBook.SaveFileName);
        File.WriteAllText(path, """{ "version": 2, "meta_shards": 10, "meta_ranks": { "meta_unlock_orbit": 1, "meta_unlock_nova": 1, "meta_vitality": 2 } }""");
        var log = new List<string>();
        var a = SaveBook.Open(dir.Path, Defs.Value, log.Add);
        Assert.Equal(10 + 40 + 60 + 60, a.MetaShards);
        Assert.Empty(a.MetaRanks);
        Assert.Equal(3, log.Count(l => l.StartsWith("SAVE retired", StringComparison.Ordinal)));
        var b = SaveBook.Open(dir.Path, Defs.Value);                                    // 파일에 써서 두 번 돌려주지 않음
        Assert.Equal(170, b.MetaShards);
        Assert.Empty(b.MetaRanks);
    }

    [Theory]
    [InlineData(3, 1, 0)]
    [InlineData(4, 2, 5)]
    [InlineData(5, 3, 15)]
    public void GrowthRepricing_RefundsDifferenceOnceAndKeepsRanks(int mana, int flow, int back)
    {
        using var dir = new TempDir();
        var path = Path.Combine(dir.Path, SaveBook.SaveFileName);
        File.WriteAllText(path, $$"""{ "version": 4, "meta_shards": 3, "meta_ranks": { "growth_mana": {{mana}}, "growth_flow": {{flow}}, "growth_defiance": 1 } }""");
        var save = SaveBook.Open(dir.Path, Defs.Value);
        Assert.Equal(3 + back, save.MetaShards);
        save.SetLastHero("sorcerer");
        var again = SaveBook.Open(dir.Path, Defs.Value);
        Assert.Equal(3 + back, again.MetaShards);
        Assert.Equal(mana, again.MetaRanks["growth_mana"]);
        Assert.Equal(flow, again.MetaRanks["growth_flow"]);
        Assert.Equal(1, again.MetaRanks["growth_defiance"]);
    }

    [Fact]
    public void ResetProgression_RelocksSpellsAndClearsUnspentChoicesButKeepsRecords()
    {
        using var dir = new TempDir();
        var d = Defs.Value;
        var save = SaveBook.Open(dir.Path, d);
        var depth = new RunDepth(1, 9);
        var milestones = MetaProgress.Reached(d, Act1, depth, true);
        save.RecordResult(new RunResultData(Act1, "sorcerer", true, depth, Act1, 540, 11, 500, 300));
        save.SetLastHero("sorcerer");
        save.SaveSettings(new SettingsData { ScreenShake = false });
        save.RecordRunEnd(10, Act1, milestones);
        Assert.True(save.ChooseSpell("meteor"));
        save.RecordRunEnd(10, Act1, milestones);
        Assert.NotEmpty(save.PendingSpells);
        save.SetMeta(new Dictionary<string, int> { ["growth_life"] = 2 }, 50);
        var best = save.BestRecord(Act1, "sorcerer");
        Assert.NotNull(best);
        Assert.True(save.ResetProgression());

        var again = SaveBook.Open(dir.Path, d);
        Assert.Empty(again.Milestones);
        Assert.Empty(again.PendingSpells);
        Assert.False(again.ChooseSpell("blizzard"));
        Assert.Empty(again.MetaRanks);
        Assert.Equal(0, again.MetaShards);
        Assert.Equal(0, again.ActClears(Act1));
        Assert.Equal(best, again.BestRecord(Act1, "sorcerer"));
        Assert.Equal(300, again.TotalGold);
        Assert.Equal("sorcerer", again.LastHero);
        Assert.False(again.Settings.ScreenShake);
        var w = new World(d, 1);
        w.Options = w.Options with { Milestones = again.Milestones, MetaRanks = again.MetaRanks };
        Assert.True(MetaProgress.SpellOpen(w, d.Weapons.Get("firebolt")));
        Assert.False(MetaProgress.CircleOpen(w, 4));
        Assert.False(MetaProgress.SpellOpen(w, d.Weapons.Get("meteor")));
        Assert.False(MetaProgress.Unlocked(w, "guard"));
        Assert.False(MetaProgress.TierOpen(d.Rules.Meta!, 3, again.ActClears, again.Milestones));
        Assert.Equal(1, again.RecordRunEnd(0, Act1, milestones).ClearNth);
        Assert.True(again.ChooseSpell("meteor"));
    }

    [Fact]
    public void ResetProgression_WriteFailureKeepsUnlockedSpellsAndShards()
    {
        using var dir = new TempDir();
        var save = SaveBook.Open(dir.Path, Defs.Value);
        save.RecordRunEnd(10, Act1, ["ms_skeleton_king"]);
        Assert.True(save.ChooseSpell("meteor"));
        var shards = save.MetaShards;
        Directory.CreateDirectory(save.SavePath! + ".tmp");
        Assert.False(save.ResetProgression());
        Assert.Contains("spell:meteor", save.Milestones);
        Assert.Equal(shards, save.MetaShards);
        Assert.Equal(1, save.ActClears(Act1));
    }

    [Fact]
    public void BossRewards_StackWithRoomShards_OncePerBossAndRun()
    {
        var save = SaveBook.InMemory(Defs.Value);
        var first = MetaProgress.Reached(Defs.Value, Act1, new RunDepth(1, 5), false, roomCleared: true);
        Assert.Equal(30, save.RecordRunEnd(7, null, first).BossShards);
        Assert.Equal(37, save.MetaShards);
        var second = save.RecordRunEnd(0, null, ["ms_rotfeast", "ms_blackash", "ms_blackash"]);
        Assert.Equal(55, second.BossShards);
        Assert.Equal(92, save.MetaShards);
        Assert.Empty(save.PendingSpells);
        Assert.False(save.ChooseSpell("meteor"));
        var victory = save.RecordRunEnd(0, Act1, ["ms_rotfeast", "ms_blackash", "ms_skeleton_king"]);
        Assert.Equal(15, victory.BossShards);
        Assert.Equal(200, victory.ClearShards);
        Assert.Equal(307, save.MetaShards);
    }

    [Fact]
    public void Arken_OneChoicePerClear_SurvivesRestartAndRefund_MatchesTomeAndTree()
    {
        using var dir = new TempDir();
        var d = Defs.Value;
        var save = SaveBook.Open(dir.Path, d);
        var milestones = MetaProgress.Reached(d, Act1, new RunDepth(1, 9), true);
        save.RecordRunEnd(0, Act1, milestones);
        save = SaveBook.Open(dir.Path, d);
        Assert.Equal(["blizzard", "frozen_orb", "meteor", "thunder_storm"], save.PendingSpells.Select(w => w.Id).Order());
        Assert.False(save.ChooseSpell("hurricane"));
        Assert.False(save.ChooseSpell("firebolt"));
        Assert.True(save.ChooseSpell("meteor"));
        Assert.False(save.ChooseSpell("blizzard"));
        save.SetMeta(new Dictionary<string, int>(), save.MetaShards);
        save = SaveBook.Open(dir.Path, d);
        var w = new World(d, 1);
        HeroSetup.Create(w);
        w.Options = w.Options with { Milestones = save.Milestones };
        var pool = new List<Candidate>();
        Build.WeaponCandidates(w, pool, 1, 1, circleCap: 4);
        Assert.DoesNotContain(pool, c => c.Id == "meteor");
        Build.WeaponCandidates(w, pool, 1, 1, circleCap: 5);
        Assert.Contains(pool, c => c.Id == "meteor");
        Assert.DoesNotContain(pool, c => c.Id == "blizzard");
        var tree = SpellTree.Read(w);
        Assert.True(tree.Single(n => n.Spell.Id == "meteor").Available);
        Assert.Contains("아르켄 처치 보상에서 선택", tree.Single(n => n.Spell.Id == "blizzard").Requirements);
        save.RecordRunEnd(0, Act1, milestones);
        save.RecordRunEnd(0, Act1, milestones);
        Assert.False(save.ChooseSpell("meteor"));
        Assert.True(save.ChooseSpell("blizzard"));
        Assert.True(save.ChooseSpell("thunder_storm"));
        Assert.Empty(save.PendingSpells);
        save.RecordRunEnd(0, Act1, milestones);
        Assert.True(save.ChooseSpell("frozen_orb"));
        save.RecordRunEnd(0, Act1, milestones);
        Assert.Empty(save.PendingSpells);
    }

    [Fact]
    public void LegacyCompletionAndAllInvestments_ArePreservedOnce()
    {
        using var dir = new TempDir();
        var d = Defs.Value;
        var ranks = d.Rules.Meta!.Retired.Where(x => x.Id != "meta_fortitude" && !x.Id.StartsWith("meta_unlock_", StringComparison.Ordinal)).ToDictionary(x => x.Id, x => x.Costs.Count);
        var old = new { version = 3, meta_shards = 12, meta_ranks = ranks, milestones = new { ms_skeleton_king = 1 } };
        File.WriteAllText(Path.Combine(dir.Path, SaveBook.SaveFileName), System.Text.Json.JsonSerializer.Serialize(old));
        var save = SaveBook.Open(dir.Path, d);
        Assert.Empty(save.MetaRanks);
        Assert.Equal(2857, save.MetaShards);
        save = SaveBook.Open(dir.Path, d);
        Assert.Equal(2857, save.MetaShards);
        save.RecordRunEnd(0, Act1, ["ms_skeleton_king"]);
        Assert.Empty(save.PendingSpells);
        var w = new World(d, 1);
        w.Options = w.Options with { Milestones = save.Milestones };
        Assert.All(d.Weapons.All.Where(x => x.Circle == 5 && x.Offered), x => Assert.True(MetaProgress.SpellOpen(w, x)));
    }

    [Fact]
    public void CoreGrowth_RealCostStatsAndFullResources()
    {
        var d = Defs.Value;
        var meta = d.Rules.Meta!;
        var core = meta.Upgrades.Where(u => u.Tier <= 3 && (u.Stats.Count > 0 && !u.Stats.ContainsKey(StatKey.PickupPct)
            || u.Potions > 0 || u.Rerolls > 0 || u.DeathDefiance > 0)).ToList();
        Assert.Equal(12, core.Count);
        Assert.Equal(38, core.Sum(u => u.MaxRank));
        Assert.Equal(909, core.Sum(u => u.Costs.Sum()));
        Assert.False(MetaProgress.TierOpen(meta, 3, _ => 0, ["ms_rotfeast"]));
        Assert.True(MetaProgress.TierOpen(meta, 3, _ => 0, ["ms_blackash"]));
        Assert.False(MetaProgress.TierOpen(meta, 4, _ => 0, ["ms_blackash"]));
        Assert.True(MetaProgress.TierOpen(meta, 4, _ => 0, ["ms_skeleton_king"]));
        var w = CombatKit.World(d).World;
        var hp = w.Hero.MaxHp;
        var mana = w.Hero.Mana;
        w.Options = w.Options with { MetaRanks = core.ToDictionary(u => u.Id, u => u.MaxRank) };
        MetaProgress.ApplyStart(w);
        Assert.Equal(hp + 50, w.Hero.Hp);
        Assert.Equal(mana + 60, w.Hero.Mana);
        Assert.Equal(4.5f, w.Combat.Mods[(int)StatKey.ManaRegen]);
        Assert.Equal(130f, w.Hero.Stamina);
        Assert.Equal(0.40f, w.Combat.Mods[(int)StatKey.DamagePct], 4);
        Assert.Equal(0.09f, w.Combat.Mods[(int)StatKey.DamageReduction], 4);
        Assert.Equal(0.09f, w.Combat.Mods[(int)StatKey.CooldownPct], 4);
        Assert.Equal(1, w.RunStats.DeathDefiance);
        Assert.Equal(2, w.Hero.Potions);
    }

    [Fact]
    public void PassiveCosts_ChannelCastAndDashReserve()
    {
        var w = CombatKit.World(Defs.Value).World;
        var h = w.Hero;
        var spells = new[] { "mana_saving", "concentration", "blink_mastery" };
        for (var i = 0; i < spells.Length; i++)
            h.Passives[i] = new PassiveSlot { Def = w.Defs.Passives.Get(spells[i]), Level = 3 };
        HeroStats.Recompute(w);
        var meteor = w.Defs.Weapons.Get("meteor");
        Assert.Equal(64.4f, WeaponStats.ManaCost(meteor, h.Stats), 3);
        Assert.Equal(0.465f, WeaponStats.CastTime(meteor, h.Stats), 3);
        var inferno = w.Defs.Weapons.Get("inferno");
        var stats = WeaponStats.Resolve(inferno, 1, h.Stats, FirePatterns.Of(inferno));
        Assert.Equal(14.72f, stats.ManaPerSec, 3);
        var slot = new WeaponSlot { Def = meteor, Level = 1 };
        h.Mana = 64;
        Assert.False(WeaponsSystem.CanCast(h, slot));
        h.Mana = 64.4f;
        Assert.True(WeaponsSystem.CanCast(h, slot));
        Assert.Equal(27f, HeroBlink.Cost(h, w.Defs.Rules.Hero!.Blink!));
        h.Stamina = 29;
        Assert.Equal(2f, HeroBlink.SpendForCast(w, 70f));
        Assert.Equal(27f, h.Stamina);
    }

    [Fact]
    public void Harvest_IgnoresSummons_AndWaitsHalfASecond()
    {
        var t = CombatKit.World(Defs.Value);
        var w = t.World;
        w.Hero.Passives[0] = new PassiveSlot { Def = w.Defs.Passives.Get("mana_siphon"), Level = 3 };
        HeroStats.Recompute(w);
        w.Hero.Mana = 0;
        var enemy = t.AddEnemy(w.Hero.Pos, "zombie");
        enemy.Source = SpawnSource.Summon;
        Procs.OnKill(w, enemy);
        Assert.Equal(0f, w.Hero.Mana);
        enemy.Source = SpawnSource.Interval;
        Procs.OnKill(w, enemy);
        w.Tick += World.TicksPerSecond / 2 - 1;
        Procs.OnKill(w, enemy);
        Assert.Equal(3f, w.Hero.Mana);
        w.Tick++;
        Procs.OnKill(w, enemy);
        Assert.Equal(6f, w.Hero.Mana);
    }

    [Theory]
    [InlineData(17)]
    [InlineData(18)]
    public void OldCarry_ConvertsRemovedPassivesAndClampsRanks(int format)
    {
        var carry = new HeroCarry
        {
            Level = 10, Xp = 9, RerollsLeft = 1, Hp = 50, WeaponSlotsOpen = 4, PassiveSlotsOpen = 3,
            Passives = [new("fire_mastery", 5, false), new("mana_shield", 2, false), new("shatter", 4, false)],
        };
        var snapshot = new RunSnapshot(format, 1, Act1, null, "next", 2, "", carry, new RunStats(),
            new FairnessCounters(), 120, new RunDepth(1, 9), [], []);
        var saved = RunSnapshot.FromJson(snapshot.ToJson()).UpgradePassives(Defs.Value);
        Assert.Equal(["fire_mastery", "mana_saving", "precision"], saved.Carry!.Passives.Select(p => p.Id));
        Assert.Equal([3, 2, 3], saved.Carry.Passives.Select(p => p.Level));
        Assert.Equal(50f, saved.Carry.Hp);
    }

    [Fact]
    public void GuardAndWill_ReduceDamageBeforeArmor_ColdExtendsFreeze()
    {
        var t = CombatKit.World(Defs.Value);
        var w = t.World;
        var h = w.Hero;
        h.Passives[0] = new PassiveSlot { Def = w.Defs.Passives.Get("guard"), Level = 3 };
        h.Passives[1] = new PassiveSlot { Def = w.Defs.Passives.Get("cold_mastery"), Level = 3 };
        w.Options = w.Options with { MetaRanks = new Dictionary<string, int> { ["growth_will"] = 3 } };
        MetaProgress.ApplyStart(w);
        var hp = h.Hp;
        w.Damage.ToHero(EntityId.None, 50f);
        t.Step();
        Assert.Equal(hp - 43f + h.Stats[StatKey.Armor], h.Hp);
        var zombie = t.AddEnemy(h.Pos, "zombie");
        Elements.Freeze(w, zombie, 1f, burst: false);
        Assert.Equal(1.12f, zombie.FrozenTime, 4);
        Assert.Equal(0.05f, h.Stats[StatKey.ColdPct], 4);
        Assert.Equal(0f, h.Stats[StatKey.FreezeStacksDown]);
    }
}
