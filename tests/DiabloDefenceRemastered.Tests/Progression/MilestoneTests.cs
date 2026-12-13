using System.Text.Json.Nodes;
using DiabloDefenceRemastered.Core.Data.Loading;
using DiabloDefenceRemastered.Core.Modules;
using DiabloDefenceRemastered.Core.Save;
using DiabloDefenceRemastered.Core.Sim.Heroes;
using DiabloDefenceRemastered.Core.Sim.Progression;
using DiabloDefenceRemastered.Core.Sim.Weapons;
using DiabloDefenceRemastered.Tests.Data;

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
        Assert.Contains("lightning", start);
        Assert.Contains("chain_lightning", start);
        Assert.Contains("fire_wall", start);
        Assert.Contains("nova", start);
        Assert.Equal(3, w.Defs.Weapons.Get("nova").Circle);
        Assert.DoesNotContain(start, id => w.Defs.Weapons.Get(id).Circle >= 4);
        Assert.False(MetaProgress.Unlocked(w, "ember_burst"));

        w.Options = w.Options with { Milestones = ["ms_rotfeast"] };
        var mid = Fresh();
        Assert.Contains(mid, id => w.Defs.Weapons.Get(id).Circle == 4);
        Assert.DoesNotContain(mid, id => w.Defs.Weapons.Get(id).Circle == 5);

        w.Options = w.Options with { Milestones = ["ms_rotfeast", "ms_blackash", "ms_skeleton_king"] };
        var all = Fresh();
        Assert.Contains("thunder_storm", all);
        // 2026-12-04 플레이어 후보에서 뺀 주문(offered false — 코프스·플레임 웨이브·독·비전)은 이정표를 다 열어도 나오지 않는다
        Assert.DoesNotContain(all, id => !w.Defs.Weapons.Get(id).Offered);
        Assert.DoesNotContain("arcane_orbit", all);
        Assert.DoesNotContain("corpse_explosion", all);
        Assert.True(MetaProgress.Unlocked(w, "ember_burst"));
        Assert.True(MetaProgress.Unlocked(w, "mana_shield"));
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
        Pick(2, "lightning", CardKind.NewWeapon);
        Pick(2, "lightning", CardKind.WeaponUpgrade, 4);
        Pick(3, "chain_lightning", CardKind.NewWeapon);
        Pick(3, "chain_lightning", CardKind.WeaponUpgrade);
        Assert.Equal(5, w.Hero.Weapons[Build.WeaponSlotOf(w.Hero, "lightning")].Level);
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
        Assert.Equal(3, SaveData.CurrentVersion);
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
        Assert.Equal(10 + refund, book.MetaShards);
        Assert.Equal(["meta_vitality"], book.MetaRanks.Keys);
        Assert.Equal(2, book.MetaRanks["meta_vitality"]);
        Assert.Equal(10 + refund, SaveBook.Open(dir.Path, Defs.Value).MetaShards);
    }

    [Fact]
    public void SaveBook_RetiredCainUnlocks_RefundedAndRemovedOnce()
    {
        using var dir = new TempDir();
        var path = Path.Combine(dir.Path, SaveBook.SaveFileName);
        File.WriteAllText(path, """{ "version": 2, "meta_shards": 10, "meta_ranks": { "meta_unlock_orbit": 1, "meta_unlock_nova": 1, "meta_vitality": 2 } }""");
        var log = new List<string>();
        var a = SaveBook.Open(dir.Path, Defs.Value, log.Add);
        Assert.Equal(10 + 40 + 60, a.MetaShards);
        Assert.Equal(["meta_vitality"], a.MetaRanks.Keys);
        Assert.Equal(2, log.Count(l => l.StartsWith("SAVE retired", StringComparison.Ordinal)));
        var b = SaveBook.Open(dir.Path, Defs.Value);                                    // 파일에 써서 두 번 돌려주지 않음
        Assert.Equal(110, b.MetaShards);
        Assert.Equal(["meta_vitality"], b.MetaRanks.Keys);
    }
}
