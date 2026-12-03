using DiabloDefenceRemastered.Core.Sim.Heroes;

namespace DiabloDefenceRemastered.Core.Sim.Progression;

/// <summary>
/// 영구 성장 적용(2026-11-15 — <see cref="MetaRulesDef"/>). 해금 단계는 <c>World.Options.MetaRanks</c>(저장 파일에서).
/// <list type="bullet">
/// <item><see cref="ApplyStart"/>: 새 판의 첫 방에 한 번 — 시작 카드·능력치(짐 <c>Mods</c>, 판 끝까지)·시작 물약·재추첨·죽음 거부(<c>RunStats.DeathDefiance</c>). 체력은 가득.</item>
/// <item><see cref="Unlocked"/>: <c>meta_locked</c> 무기·패시브가 보상 후보에 나올 수 있나(그 ID 를 <c>unlocks</c> 에 둔 해금이 1단계 이상).</item>
/// <item><see cref="UpgradeCards"/>: 강화 창에 더할 카드 수(그리스월드 — 2026-11-20).</item>
/// <item><see cref="Lamp"/>: 방 등불 켜는·타는 시간(오그던 — 2026-11-24).</item>
/// <item><see cref="Buy"/>: 살 수 있으면 단계 +1 한 새 표와 남은 재화(저장은 부르는 쪽). 계층이 열렸는지는 부르는 쪽이 <see cref="TierOpen"/> 으로 준다.</item>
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

    /// <summary>강화 창 카드에 더할 수(해금 <c>upgrade_cards</c> × 단계 합).</summary>
    public static int UpgradeCards(World world)
    {
        if (world.Defs.Rules.Meta is not { } meta) return 0;
        var n = 0;
        foreach (var u in meta.Upgrades)
            if (u.UpgradeCards > 0) n += u.UpgradeCards * Math.Min(Rank(world.Options.MetaRanks, u.Id), u.MaxRank);
        return n;
    }

    /// <summary>켜는 시간 바닥(초) — 해금을 몇 단계 쌓아도 이보다 빨리 켜지지 않는다.</summary>
    public const float MinLampKindle = 0.5f;

    /// <summary>
    /// 방 등불 규칙에 해금(<c>lamp_kindle</c>·<c>lamp_burn</c>·<c>lamp_curse</c>·<c>lamp_reveal</c> × 단계)을 더한 것
    /// (2026-11-24 사용자 "버프 시간 증가, 활성화 시간 감소, 좋은 등불 나올 확률, 버프가 뭔지 미리 알 수 있는 확률"). 더할 것이 없으면 <paramref name="rules"/> 그대로.
    /// </summary>
    public static LampRulesDef Lamp(World world, LampRulesDef rules)
    {
        if (world.Defs.Rules.Meta is not { } meta) return rules;
        float kindle = 0f, burn = 0f, curse = 0f, reveal = 0f;
        foreach (var u in meta.Upgrades)
        {
            if (u.LampKindle == 0f && u.LampBurn == 0f && u.LampCurse == 0f && u.LampReveal == 0f) continue;
            var r = Math.Min(Rank(world.Options.MetaRanks, u.Id), u.MaxRank);
            kindle += u.LampKindle * r;
            burn += u.LampBurn * r;
            curse += u.LampCurse * r;
            reveal += u.LampReveal * r;
        }
        if (kindle == 0f && burn == 0f && curse == 0f && reveal == 0f) return rules;
        return rules with
        {
            KindleTime = MathF.Max(MathF.Min(MinLampKindle, rules.KindleTime), rules.KindleTime + kindle),
            Burn = MathF.Max(1f, rules.Burn + burn),
            CurseChance = Math.Clamp(rules.CurseChance + curse, 0f, 1f),
            RevealChance = Math.Clamp(rules.RevealChance + reveal, 0f, 1f),
        };
    }

    /// <summary>떨어진 물약·룬 수명에 더할 초(해금 <c>pickup_life</c> × 단계 합 — 2026-11-24 "일정 시간 지나면 사라지게, 이것도 투자하는 요소로").</summary>
    public static float PickupLife(World world)
    {
        if (world.Defs.Rules.Meta is not { } meta) return 0f;
        var s = 0f;
        foreach (var u in meta.Upgrades)
            if (u.PickupLife != 0f) s += u.PickupLife * Math.Min(Rank(world.Options.MetaRanks, u.Id), u.MaxRank);
        return s;
    }

    public static void ApplyStart(World world)
    {
        if (world.Defs.Rules.Meta is not { } meta) return;
        var ranks = world.Options.MetaRanks;
        var stats = world.Defs.Rules.LevelUp?.StatCards ?? [];
        var any = false;
        // 물약 칸·빠른 물약 단계(2026-11-28) 먼저 — 시작 물약(potions)이 늘어난 칸에 들어가게
        if (world.Defs.Rules.Hero?.Potions is { } pr)
        {
            var hero = world.Hero;
            foreach (var u in meta.Upgrades)
            {
                var r = Math.Min(Rank(ranks, u.Id), u.MaxRank);
                if (r <= 0 || u.PotionSlots <= 0 && u.PotionSpeed <= 0) continue;
                any = true;
                for (var i = 0; i < u.PotionSlots * r && pr.Capacity(hero.PotionSlotsLevel) < pr.SlotsMax; i++) hero.PotionSlotsLevel++;
                hero.PotionSpeedLevel = Math.Min(hero.PotionSpeedLevel + u.PotionSpeed * r, Math.Max(0, pr.Durations.Count - 1));
            }
        }
        foreach (var u in meta.Upgrades)
        {
            var r = Math.Min(Rank(ranks, u.Id), u.MaxRank);
            if (r <= 0) continue;
            any = true;
            foreach (var (k, v) in u.Stats) world.Combat.Mods[(int)k] += v * r;
            foreach (var (id, count) in u.StartCards)
                if (stats.FirstOrDefault(c => c.Id == id) is { } card)
                    foreach (var (k, v) in card.Stats) world.Combat.Mods[(int)k] += v * count * r;
            if (u.Potions > 0) HeroPotions.Add(world, u.Potions * r);
            if (u.Rerolls > 0) (world.Progression as ProgressionService)?.AddRerolls(u.Rerolls * r);
            if (u.DeathDefiance > 0) world.RunStats.DeathDefiance += u.DeathDefiance * r;
        }
        if (!any) return;
        HeroStats.Recompute(world);
        world.Hero.Hp = world.Hero.MaxHp;
    }

    /// <summary>
    /// 밸런스 측정용 묶음(<c>--meta</c>): none = 없음, t1half = 1계층 해금마다 최대의 절반(올림), t1 = 1계층 모두 최대, t2(= max) = 모든 계층 최대,
    /// half = 모든 계층 절반(2단계 전 이름 — 그대로 둠).
    /// </summary>
    public static Dictionary<string, int> Preset(MetaRulesDef? meta, string preset)
    {
        var d = new Dictionary<string, int>(StringComparer.Ordinal);
        if (meta is null || preset == "none") return d;
        foreach (var u in meta.Upgrades)
        {
            var r = preset switch
            {
                "max" or "t2" => u.MaxRank,
                "t1" => u.Tier <= 1 ? u.MaxRank : 0,
                "t1half" => u.Tier <= 1 ? (u.MaxRank + 1) / 2 : 0,
                _ => (u.MaxRank + 1) / 2,
            };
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

    /// <summary>계층 <paramref name="tier"/> 가 열렸나: 조건(<see cref="MetaRulesDef.Tiers"/>)이 없으면 참, 있으면 그 액트를 이긴 판 수(<paramref name="clears"/>) ≥ 1.</summary>
    public static bool TierOpen(MetaRulesDef meta, int tier, Func<string, int> clears)
    {
        foreach (var t in meta.Tiers)
            if (t.Tier == tier && clears(t.Clear) <= 0) return false;
        return true;
    }

    /// <summary>계층 <paramref name="tier"/> 의 잠김 말(조건의 label). 없으면 null.</summary>
    public static string? TierLabel(MetaRulesDef meta, int tier) => meta.Tiers.FirstOrDefault(t => t.Tier == tier)?.Label;

    /// <summary>살 수 있으면 참과 새 단계 표·남은 재화. 아니면 거짓(표·재화 그대로). <paramref name="tierOpen"/> = 이 해금의 계층이 열렸나.</summary>
    public static bool Buy(MetaUpgradeDef u, IReadOnlyDictionary<string, int> ranks, int shards,
                           out Dictionary<string, int> newRanks, out int newShards, bool tierOpen = true)
    {
        newRanks = new Dictionary<string, int>(ranks, StringComparer.Ordinal);
        newShards = shards;
        if (!tierOpen || NextCost(u, ranks) is not { } cost || cost > shards || !RequiresMet(u, ranks)) return false;
        newRanks[u.Id] = Rank(ranks, u.Id) + 1;
        newShards = shards - cost;
        return true;
    }

    /// <summary>
    /// 투자 되돌리기(2026-12-03 사용자 "어둠 파편 투자 제거도"): 마지막 단계 하나를 내리고 그 단계 비용을 전부 돌려준다.
    /// 1단계 → 0 은 이 해금을 선행(<see cref="MetaUpgradeDef.Requires"/>)으로 둔 다른 해금이 1단계 이상이면 막는다(그것부터 되돌림). 0 단계면 거짓.
    /// 저장 단계가 최대를 넘으면(정의가 줄어든 옛 저장) 넘는 단계는 0 파편으로 내린다.
    /// </summary>
    public static bool Refund(MetaRulesDef meta, MetaUpgradeDef u, IReadOnlyDictionary<string, int> ranks, int shards,
                              out Dictionary<string, int> newRanks, out int newShards)
    {
        newRanks = new Dictionary<string, int>(ranks, StringComparer.Ordinal);
        newShards = shards;
        var r = Rank(ranks, u.Id);
        if (r <= 0) return false;
        if (RefundBlocked(meta, u, ranks)) return false;
        newShards = shards + (r <= u.Costs.Count ? u.Costs[r - 1] : 0);
        if (r == 1) newRanks.Remove(u.Id);
        else newRanks[u.Id] = r - 1;
        return true;
    }

    /// <summary>모든 투자 되돌리기: 단계를 다 비우고 쓴 비용 합을 돌려준다(최대를 넘는 단계는 0). 돌려준 양을 반환.</summary>
    public static int RefundAll(MetaRulesDef meta, IReadOnlyDictionary<string, int> ranks)
    {
        var sum = 0;
        foreach (var u in meta.Upgrades)
            for (var k = 0; k < Math.Min(Rank(ranks, u.Id), u.Costs.Count); k++) sum += u.Costs[k];
        return sum;
    }

    /// <summary>선행 때문에 되돌릴 수 없는가(1단계이고 이것을 선행으로 둔 해금이 1단계 이상).</summary>
    public static bool RefundBlocked(MetaRulesDef meta, MetaUpgradeDef u, IReadOnlyDictionary<string, int> ranks) =>
        Rank(ranks, u.Id) == 1 && meta.Upgrades.Any(o => o.Requires == u.Id && Rank(ranks, o.Id) >= 1);
}
