using DiabloDefenceRemastered.Core.Save;
using DiabloDefenceRemastered.Core.Sim.Progression;
using DiabloDefenceRemastered.Tests.Combat;
using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Progression;

/// <summary>
/// 영구 성장 M1(2026-11-15 사용자 결정 "로그라이트 — 영구 재화로 하데스처럼", 재화는 "방 보상 선택지로", 강화는 "여러 가지 선택지를 해금"):
/// 사기 규칙·판 시작 효과·잠긴 스킬 거르기·죽음 거부·파편 양·저장 왕복·실제 데이터.
/// </summary>
public class MetaProgressTests
{
    private static readonly MetaUpgradeDef Vit = new() { Id = "m_vit", Costs = [10, 20], Stats = new Dictionary<StatKey, float> { [StatKey.MaxHp] = 10f } };
    private static readonly MetaUpgradeDef Pot = new() { Id = "m_pot", Costs = [5], Potions = 1 };
    private static readonly MetaUpgradeDef Rer = new() { Id = "m_rer", Costs = [5], Rerolls = 2 };
    private static readonly MetaUpgradeDef Def = new() { Id = "m_def", Costs = [5], DeathDefiance = 1, Requires = "m_vit" };
    private static readonly MetaUpgradeDef Orb = new() { Id = "m_orb", Costs = [5], Unlocks = [CombatKit.Orbit] };

    private static GameDefs WithMeta(bool lockOrbit)
    {
        var d = CombatKit.Defs();
        var weapons = d.Weapons.All.Select(w => w.Id == CombatKit.Orbit ? w with { MetaLocked = lockOrbit } : w).ToList();
        return new GameDefs
        {
            Rules = d.Rules with { Meta = new MetaRulesDef { Upgrades = [Vit, Pot, Rer, Def, Orb] } },
            Sprites = d.Sprites, SpriteSets = d.SpriteSets, Effects = d.Effects, Projectiles = d.Projectiles,
            Weapons = new DefTable<WeaponDef>(weapons), Passives = d.Passives, HeroClasses = d.HeroClasses,
            Tilesets = d.Tilesets, Maps = d.Maps, Stages = d.Stages, Enemies = d.Enemies, Rewards = d.Rewards, Pickups = d.Pickups,
        };
    }

    private static Dictionary<string, int> R(params (string Id, int Rank)[] r) => r.ToDictionary(x => x.Id, x => x.Rank, StringComparer.Ordinal);

    [Fact]
    public void Buy_CostPerRank_MaxRank_Shortfall_Requires()
    {
        Assert.False(MetaProgress.Buy(Vit, R(), 9, out _, out var left));               // 모자람
        Assert.Equal(9, left);
        Assert.True(MetaProgress.Buy(Vit, R(), 15, out var ranks, out left));
        Assert.Equal((1, 5), (ranks["m_vit"], left));
        Assert.True(MetaProgress.Buy(Vit, ranks, 25, out ranks, out left));             // 2단계 비용 20
        Assert.Equal((2, 5), (ranks["m_vit"], left));
        Assert.Null(MetaProgress.NextCost(Vit, ranks));
        Assert.False(MetaProgress.Buy(Vit, ranks, 999, out _, out _));                   // 최대

        Assert.False(MetaProgress.Buy(Def, R(), 99, out _, out _));                     // 선행(m_vit) 없음
        Assert.True(MetaProgress.Buy(Def, R(("m_vit", 1)), 99, out _, out _));
    }

    /// <summary>투자 되돌리기(2026-12-03 "어둠 파편 투자 제거도"): 마지막 단계 비용을 전부 돌려줌, 선행으로 쓰이는 1단계는 막힘, 모두 되돌리기 = 쓴 합.</summary>
    [Fact]
    public void Refund_LastRankFullCost_BlockedByDependent_RefundAllSum()
    {
        var meta = new MetaRulesDef { Upgrades = [Vit, Pot, Rer, Def, Orb] };
        Assert.True(MetaProgress.Refund(meta, Vit, R(("m_vit", 2)), 0, out var ranks, out var left));
        Assert.Equal((1, 20), (ranks["m_vit"], left));                                   // 2단계 비용 20
        Assert.True(MetaProgress.Refund(meta, Vit, ranks, left, out ranks, out left));
        Assert.False(ranks.ContainsKey("m_vit"));
        Assert.Equal(30, left);
        Assert.False(MetaProgress.Refund(meta, Vit, ranks, left, out _, out _));            // 0 단계

        var withDef = R(("m_vit", 1), ("m_def", 1));
        Assert.False(MetaProgress.Refund(meta, Vit, withDef, 0, out _, out var same));     // m_def 가 m_vit 을 요구
        Assert.Equal(0, same);
        Assert.True(MetaProgress.Refund(meta, Def, withDef, 0, out var noDef, out _));
        Assert.True(MetaProgress.Refund(meta, Vit, noDef, 0, out _, out _));

        Assert.Equal(10 + 20 + 5 + 5, MetaProgress.RefundAll(meta, R(("m_vit", 2), ("m_pot", 1), ("m_def", 1), ("m_gone", 3))));   // 모르는 해금은 0
    }

    [Fact]
    public void ApplyStart_StatsPotionsRerollsDefiance_HpFull()
    {
        var t = CombatKit.World(WithMeta(lockOrbit: false));
        var w = t.World;
        w.Options = w.Options with { MetaRanks = R(("m_vit", 2), ("m_pot", 1), ("m_rer", 1), ("m_def", 1)) };
        var max = w.Hero.MaxHp;
        var potions = w.Hero.Potions;
        MetaProgress.ApplyStart(w);
        Assert.Equal(max + 20f, w.Hero.MaxHp);
        Assert.Equal(w.Hero.MaxHp, w.Hero.Hp);
        Assert.True(w.Hero.Potions >= potions);                                          // 물약 칸이 차 있으면 빠짐
        Assert.Equal(1, w.RunStats.DeathDefiance);
        Assert.Equal(20f, w.Combat.Mods[(int)StatKey.MaxHp]);                             // 짐 Mods — 판 끝까지
    }

    // ── 육성 2단계(2026-11-20): NPC·계층·시작 카드·강화 창 카드 ──

    private static readonly MetaUpgradeDef T2 = new() { Id = "m_t2", Costs = [5], Tier = 2, Npc = "pepin" };
    private static readonly MetaRulesDef Tiered = new()
    {
        Npcs = [new MetaNpcDef { Id = "pepin" }],
        Tiers = [new MetaTierDef { Tier = 2, Clear = "act_a", Label = "보스를 잡으면" }],
        Upgrades = [Vit, T2],
    };

    [Fact]
    public void Tier2_ClosedUntilActCleared_BuyRefused()
    {
        Assert.True(MetaProgress.TierOpen(Tiered, 1, _ => 0));                            // 조건 없는 계층은 늘 열림
        Assert.False(MetaProgress.TierOpen(Tiered, 2, _ => 0));
        Assert.True(MetaProgress.TierOpen(Tiered, 2, id => id == "act_a" ? 1 : 0));
        Assert.Equal("보스를 잡으면", MetaProgress.TierLabel(Tiered, 2));
        Assert.False(MetaProgress.Buy(T2, R(), 99, out _, out var left, tierOpen: false));
        Assert.Equal(99, left);
        Assert.True(MetaProgress.Buy(T2, R(), 99, out var ranks, out _, tierOpen: true));
        Assert.Equal(1, ranks["m_t2"]);
    }

    [Fact]
    public void StartCards_AddLevelUpStatCardStats_PerRank_AndUpgradeCards()
    {
        var d = WithMeta(lockOrbit: false);
        var card = new FillerCardDef { Id = "stat_vit", Stats = new Dictionary<StatKey, float> { [StatKey.MaxHp] = 15f } };
        var start = new MetaUpgradeDef { Id = "m_card", Costs = [5, 5], StartCards = new Dictionary<string, int> { ["stat_vit"] = 1 } };
        var tools = new MetaUpgradeDef { Id = "m_tools", Costs = [5], UpgradeCards = 1 };
        var defs = new GameDefs
        {
            Rules = d.Rules with { Meta = new MetaRulesDef { Upgrades = [start, tools] }, LevelUp = d.Rules.LevelUp! with { StatCards = [card] } },
            Sprites = d.Sprites, SpriteSets = d.SpriteSets, Effects = d.Effects, Projectiles = d.Projectiles,
            Weapons = d.Weapons, Passives = d.Passives, HeroClasses = d.HeroClasses,
            Tilesets = d.Tilesets, Maps = d.Maps, Stages = d.Stages, Enemies = d.Enemies, Rewards = d.Rewards, Pickups = d.Pickups,
        };
        var w = CombatKit.World(defs).World;
        Assert.Equal(0, MetaProgress.UpgradeCards(w));
        w.Options = w.Options with { MetaRanks = R(("m_card", 2), ("m_tools", 1)) };
        var max = w.Hero.MaxHp;
        MetaProgress.ApplyStart(w);
        Assert.Equal(max + 30f, w.Hero.MaxHp);                                           // 활력 카드 1장 × 2단계
        Assert.Equal(1, MetaProgress.UpgradeCards(w));
    }

    [Fact]
    public void Preset_T1_LeavesTier2Out_T2IsAll()
    {
        Assert.False(MetaProgress.Preset(Tiered, "t1").ContainsKey("m_t2"));
        Assert.Equal(2, MetaProgress.Preset(Tiered, "t1")["m_vit"]);
        Assert.Equal(1, MetaProgress.Preset(Tiered, "t1half")["m_vit"]);
        Assert.Equal(1, MetaProgress.Preset(Tiered, "t2")["m_t2"]);
        Assert.Equal(MetaProgress.Preset(Tiered, "t2"), MetaProgress.Preset(Tiered, "max"));
    }

    [Fact]
    public void RealData_EveryUpgradeHasTownNpc_Tier2OpensOnRotfeastMilestone()
    {
        var meta = RealData.Read("rules/meta.json")["rules"]!["meta"]!;
        var npcs = meta["npcs"]!.AsArray().Select(n => (string)n!["id"]!).ToList();
        Assert.Equal(["pepin", "adria", "cain", "griswold", "ogden"], npcs);
        foreach (var u in meta["upgrades"]!.AsArray())
            Assert.Contains((string)u!["npc"]!, npcs);
        var tiers = meta["tiers"]!.AsArray();
        Assert.Equal(["ms_rotfeast", "ms_blackash", "ms_skeleton_king"], tiers.Select(x => (string)x!["milestone"]!));
        var tier = tiers[0];
        Assert.Equal(2, (int)tier!["tier"]!);
        Assert.Equal("ms_rotfeast", (string)tier["milestone"]!);   // 2026-12-04 해골왕 클리어 → 로트피스트 첫 처치 이정표(gdd 74.5)
        Assert.Null(tier["clear"]);
    }

    [Fact]
    public void LockedWeapon_NotInRewardCandidates_UntilUnlocked()
    {
        var t = CombatKit.World(WithMeta(lockOrbit: true));
        var w = t.World;
        CombatKit.ClearWeapons(w);
        var pool = new List<Candidate>();
        Build.WeaponCandidates(w, pool, 100, 100);
        Assert.DoesNotContain(pool, c => c.Id == CombatKit.Orbit);
        w.Options = w.Options with { MetaRanks = R(("m_orb", 1)) };
        pool.Clear();
        Build.WeaponCandidates(w, pool, 100, 100);
        Assert.Contains(pool, c => c.Id == CombatKit.Orbit);
    }

    [Fact]
    public void DeathDefiance_RevivesOnceAtFortyPercentHp_ThenDies()
    {
        var t = CombatKit.World(configure: b => b.WithPresentation(true));
        CombatKit.ClearWeapons(t.World);
        var w = t.World;
        w.RunStats.DeathDefiance = 1;
        w.Damage.ToHero(EntityId.None, 9999f);
        t.Step();
        Assert.False(w.Hero.Dead);
        Assert.Equal(w.Hero.MaxHp * 0.4f, w.Hero.Hp, 3);
        Assert.Single(w.Presentation.Cues.AsSpan().ToArray(), c => c.Kind == CueKind.DeathDefiance);
        Assert.Equal(0, w.RunStats.DeathDefiance);
        t.Step(200);                                                                      // 무적이 풀린 뒤
        w.Damage.ToHero(EntityId.None, 9999f);
        t.Step();
        Assert.True(w.Hero.Dead);
    }

    [Fact]
    public void ShardsAmount_DepthAndRoomKind()
    {
        var s = new RewardShardsDef { Base = 10, PerRoom = 3, EliteMul = 1.5f, BossMul = 2f };
        Assert.Equal(10, s.Amount(0, RoomKind.Normal));
        Assert.Equal(22, s.Amount(4, RoomKind.Normal));
        Assert.Equal(33, s.Amount(4, RoomKind.Elite));
        Assert.Equal(68, s.Amount(8, RoomKind.Boss));
    }

    [Fact]
    public void CollectShardsReward_AddsToRunStatsByRoomDepth()
    {
        var reward = new RewardDef { Id = "r_shards", Kind = RewardKind.MetaShards, Shards = new RewardShardsDef { Base = 10, PerRoom = 3 } };
        var t = CombatKit.RoomWorld(RoomPhase.Reward, reward: reward);
        var w = t.World;
        Assert.Equal(0, w.RunStats.Shards);
        ((ProgressionService)w.Progression!).CollectReward(reward);
        Assert.Equal(reward.Shards!.Amount(w.Room!.Plan.Index, w.Room.Plan.Kind), w.RunStats.Shards);
        Assert.True(w.RunStats.Shards >= 10);
    }

    /// <summary>실제 데이터: 액트 1 계획에서 파편 보상이 방 보상 순서 앞 두 칸(문 두 개)에 꽤 자주 들어온다 — 문 후보로 실제로 나옴.</summary>
    [Fact]
    public void RealData_ShardsAppearInRewardOrder()
    {
        var defs = Art.RealArtDefs.Defs;
        var act = RunPlanner.Root(defs)!;
        var hits = 0;
        var rooms = 0;
        for (ulong seed = 1; seed <= 30; seed++)
            foreach (var room in RunPlanner.PlanAct(act, 1, seed, defs.Rules.Rooms!).Rooms)
            {
                rooms++;
                if (room.RewardOrder.Take(2).Any(r => r.Id == "reward_shards")) hits++;
            }
        Assert.InRange(hits / (float)rooms, 0.2f, 0.8f);
    }

    [Fact]
    public void SaveBook_MetaRoundTrip_IgnoresNonPositive()
    {
        using var dir = new TempDir();
        var a = SaveBook.Open(dir.Path, RoomActs.Defs());
        a.AddMetaShards(30);
        a.AddMetaShards(-5);
        Assert.Equal(30, a.MetaShards);
        a.SetMeta(R(("m_vit", 2), ("m_zero", 0)), 12);
        var b = SaveBook.Open(dir.Path, RoomActs.Defs());
        Assert.Equal(12, b.MetaShards);
        Assert.Equal(2, b.MetaRanks["m_vit"]);
        Assert.False(b.MetaRanks.ContainsKey("m_zero"));
    }

    [Fact]
    public void RealData_MetaRules_ShardsReward_LockedContentHasUnlock()
    {
        var meta = RealData.Read("rules/meta.json")["rules"]!["meta"]!;
        var upgrades = meta["upgrades"]!.AsArray();
        Assert.True(upgrades.Count >= 6);
        // 2026-12-04 주문·패시브 해금은 파편 해금에서 처치 이정표로(gdd 74.5) — 해금에는 unlocks 가 없고, 옛 케인 해금은 retired(환불)
        Assert.DoesNotContain(upgrades, u => u!["unlocks"] is not null);
        var unlocks = meta["milestones"]!.AsArray().SelectMany(m => m!["unlocks"]?.AsArray().Select(x => (string)x!) ?? []).ToHashSet();
        Assert.Contains("guard", unlocks);
        Assert.Contains("element_cross", unlocks);
        var retired = meta["retired"]!.AsArray().Select(r => (string)r!["id"]!).ToList();
        Assert.Contains("meta_unlock_orbit", retired);
        Assert.Contains("meta_unlock_nova", retired);
        var shards = RealData.Read("rewards.json")["rewards"]!.AsArray().First(r => (string?)r!["id"] == "reward_shards")!;
        Assert.Equal("meta_shards", (string?)shards["kind"]);
    }
}
