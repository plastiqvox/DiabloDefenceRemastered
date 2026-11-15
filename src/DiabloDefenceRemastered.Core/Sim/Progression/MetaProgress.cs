using DiabloDefenceRemastered.Core.Sim.Heroes;

namespace DiabloDefenceRemastered.Core.Sim.Progression;

/// <summary>
/// 영구 성장 적용(2026-11-15 — <see cref="MetaRulesDef"/>). 해금 단계는 <c>World.Options.MetaRanks</c>(저장 파일에서).
/// <list type="bullet">
/// <item><see cref="ApplyStart"/>: 새 판의 첫 방에 한 번 — 능력치(짐 <c>Mods</c>, 판 끝까지)·시작 물약·재추첨·죽음 거부(<c>RunStats.DeathDefiance</c>). 체력은 가득.</item>
/// <item><see cref="Unlocked"/>: <c>meta_locked</c> 무기·패시브가 보상 후보에 나올 수 있나(그 ID 를 <c>unlocks</c> 에 둔 해금이 1단계 이상).</item>
/// <item><see cref="Buy"/>: 살 수 있으면 단계 +1 한 새 표와 남은 재화(저장은 부르는 쪽).</item>
/// </list>
/// </summary>
public static class MetaProgress
{
    public static int Rank(IReadOnlyDictionary<string, int> ranks, string id) => ranks.TryGetValue(id, out var r) ? Math.Max(0, r) : 0;

    public static bool Unlocked(World world, string contentId)
    {
        if (world.Defs.Rules.Meta is not { } meta) return true;
        foreach (var u in meta.Upgrades)
            if (u.Unlocks.Contains(contentId) && Rank(world.Options.MetaRanks, u.Id) >= 1) return true;
        return false;
    }

    public static void ApplyStart(World world)
    {
        if (world.Defs.Rules.Meta is not { } meta) return;
        var ranks = world.Options.MetaRanks;
        var any = false;
        foreach (var u in meta.Upgrades)
        {
            var r = Math.Min(Rank(ranks, u.Id), u.MaxRank);
            if (r <= 0) continue;
            any = true;
            foreach (var (k, v) in u.Stats) world.Combat.Mods[(int)k] += v * r;
            if (u.Potions > 0) HeroPotions.Add(world, u.Potions * r);
            if (u.Rerolls > 0) (world.Progression as ProgressionService)?.AddRerolls(u.Rerolls * r);
            if (u.DeathDefiance > 0) world.RunStats.DeathDefiance += u.DeathDefiance * r;
        }
        if (!any) return;
        HeroStats.Recompute(world);
        world.Hero.Hp = world.Hero.MaxHp;
    }

    /// <summary>밸런스 측정용 묶음(<c>--meta</c>): none = 없음, half = 해금마다 최대의 절반(올림), max = 모두 최대.</summary>
    public static Dictionary<string, int> Preset(MetaRulesDef? meta, string preset)
    {
        var d = new Dictionary<string, int>(StringComparer.Ordinal);
        if (meta is null || preset == "none") return d;
        foreach (var u in meta.Upgrades)
        {
            var r = preset == "max" ? u.MaxRank : (u.MaxRank + 1) / 2;
            if (r > 0) d[u.Id] = r;
        }
        return d;
    }

    /// <summary>비용(다음 단계). 만렙이면 null.</summary>
    public static int? NextCost(MetaUpgradeDef u, IReadOnlyDictionary<string, int> ranks)
    {
        var r = Rank(ranks, u.Id);
        return r < u.MaxRank ? u.Costs[r] : null;
    }

    /// <summary>선행 해금이 1단계 이상인가(없으면 참).</summary>
    public static bool RequiresMet(MetaUpgradeDef u, IReadOnlyDictionary<string, int> ranks) =>
        u.Requires is null || Rank(ranks, u.Requires) >= 1;

    /// <summary>살 수 있으면 참과 새 단계 표·남은 재화. 아니면 거짓(표·재화 그대로).</summary>
    public static bool Buy(MetaUpgradeDef u, IReadOnlyDictionary<string, int> ranks, int shards,
                           out Dictionary<string, int> newRanks, out int newShards)
    {
        newRanks = new Dictionary<string, int>(ranks, StringComparer.Ordinal);
        newShards = shards;
        if (NextCost(u, ranks) is not { } cost || cost > shards || !RequiresMet(u, ranks)) return false;
        newRanks[u.Id] = Rank(ranks, u.Id) + 1;
        newShards = shards - cost;
        return true;
    }
}
