using DiabloDefenceRemastered.Core.Sim.Heroes;

namespace DiabloDefenceRemastered.Core.Sim.Progression;

/// <summary>
/// 성장 (WP1 계약 <see cref="IProgression"/>, WP3 구현 — 기획 4.3·4.4·7·11.1·11.4, 설계서 6.10·6.18). 상태는 <see cref="World.Combat"/>(방 수명)에 있고 이 객체는 월드마다 만든다.
/// 선택 창은 시뮬레이션이 멈춘 사이에 오버레이가 부른다. 고른 뒤 대기 순서(레벨업 → 상자 → 보상)대로 <c>World.AwaitingChoice</c> 를 바꾸고, 다 비면 None.
/// 카드 뽑기 난수 = <c>LevelUp</c> 흐름(문 위 카드 미리 보기 포함), 보물 상자·성소의 무작위 무기 = 방 난수 <c>Drop</c>.
/// 2026-11-18 육성 개편 1단계: <c>rules.rooms.upgrade_reward</c> 가 있으면 보물 상자 책·정예 상자의 강화는 무작위가 아니라 강화 창(<see cref="QueueUpgrades"/>)이다.
/// </summary>
public sealed class ProgressionService(World world) : IProgression
{
    private CombatState S => world.Combat;

    public int Level => S.Level;
    public int Xp => S.Xp;
    public int XpToNext => XpCurve.Need(world.Defs.Rules.XpCurve, S.Level);
    public int PendingLevelUps => S.PendingLevelUps;
    public int PendingChests => S.Chests.Count;
    public int PendingRewards => S.Rewards.Count;
    public int PicksLeft => Build.PicksLeft(world);
    public int WindowsClosed => S.WindowsClosed;

    /// <summary>경험치를 더한다(보석). 레벨이 오르면 레벨마다 대기 +1·<c>LevelUpReady</c>.</summary>
    public void AddXp(int amount)
    {
        if (amount <= 0) return;
        S.Xp += amount;
        world.RunStats.XpCollected += amount;
        world.Events.Current.XpGained.Add(new XpGained(amount, world.RunStats.XpCollected));
        var was = S.Level;
        for (var need = XpToNext; S.Xp >= need; need = XpToNext)
        {
            S.Xp -= need;
            S.Level++;
            S.PendingLevelUps++;
            world.Events.Current.LevelUpReady.Add(new LevelUpReady(S.Level));
        }
        if (S.Level > was) GrowWithLevel();
    }

    /// <summary>
    /// 레벨 자동 성장(2026-12-03 육성 재설계 74.2 — <c>rules.level_up.per_level</c>): 능력치를 다시 셈한다.
    /// 늘어난 최대 체력만큼 지금 체력을 채우지는 않는다(같은 날 사용자 "자동 회복은 빼자 — 쫄깃한 느낌" — 레벨업이 회복 수단이 되지 않게).
    /// </summary>
    private void GrowWithLevel()
    {
        if (world.Defs.Rules.LevelUp is not { PerLevel.Count: > 0 }) return;
        HeroStats.Recompute(world);
    }

    // ── 레벨업 ───────────────────────────────────────────────────

    public LevelUpOffer Offer()
    {
        if (S.PendingLevelUps <= 0) throw new InvalidOperationException("대기 중인 레벨업이 없다");
        return S.LevelOffer ??= MakeLevelOffer();
    }

    private LevelUpOffer MakeLevelOffer()
    {
        var rules = world.Defs.Rules.LevelUp ?? new LevelUpRulesDef();
        var forLevel = S.Level - S.PendingLevelUps + 1;
        var rng = world.Rng.LevelUp;
        // 2026-11-15 사용자 결정 "레벨은 스텟을 성장시키는걸로": 능력치 카드가 있으면 그것만 뽑는다(무기·패시브는 방 보상에서만)
        if (rules.StatCards.Count > 0)
        {
            var stats = new List<LevelUpCard>(rules.Cards);
            foreach (var c in Build.Draw(rng, Build.StatCandidates(world), rules.Cards))
            {
                var mul = rules.Rare is { Chance: > 0f } rare && forLevel >= rare.FromLevel && rng.Chance(rare.Chance) ? rare.Mul : 1f;
                stats.Add(Build.StatCard(world, c, forLevel, mul));
            }
            return new LevelUpOffer(forLevel, stats, S.RerollsLeft);
        }
        var pool = Build.LevelUpCandidates(world, rules.Weights);
        var picked = Build.Draw(rng, pool, rules.Cards);
        // 초반 보장(기획 4.4): 그 레벨의 창에 새 무기 카드 하나 이상(무기 칸이 남아 있으면)
        if (rules.GuaranteeNewWeaponAt.Contains(forLevel) && !picked.Exists(c => c.Kind == CardKind.NewWeapon))
        {
            var fresh = pool.FindAll(c => c.Kind == CardKind.NewWeapon);
            if (fresh.Count > 0)
            {
                var one = Build.Draw(rng, fresh, 1)[0];
                if (picked.Count >= rules.Cards && picked.Count > 0) picked[^1] = one;
                else picked.Add(one);
            }
        }
        var cards = new List<LevelUpCard>(rules.Cards);
        foreach (var c in picked) cards.Add(Build.Card(world, c));
        foreach (var f in rules.Fillers)
        {
            if (cards.Count >= rules.Cards) break;
            cards.Add(Build.Card(world, new Candidate(CardKind.Filler, f.Id, 0f)));
        }
        return new LevelUpOffer(forLevel, cards, S.RerollsLeft);
    }

    public void Choose(int index)
    {
        var offer = Offer();
        if ((uint)index >= (uint)offer.Cards.Count) throw new ArgumentOutOfRangeException(nameof(index));
        Build.Apply(world, offer.Cards[index]);
        EndLevelUp();
    }

    /// <summary>재추첨 수 더하기(영구 해금 시작 이점 — <c>MetaProgress.ApplyStart</c>).</summary>
    public void AddRerolls(int n)
    {
        if (n > 0) S.RerollsLeft += n;
    }

    public void Reroll()
    {
        Offer();
        if (S.RerollsLeft <= 0) return;
        S.RerollsLeft--;
        S.LevelOffer = MakeLevelOffer();
    }

    public void Skip()
    {
        Offer();
        Heal(world.Defs.Rules.LevelUp?.SkipHeal ?? 0f);
        EndLevelUp();
    }

    private void EndLevelUp()
    {
        S.PendingLevelUps--;
        S.LevelOffer = null;
        S.WindowsClosed++;
        Closed();
    }

    // ── 상자 ─────────────────────────────────────────────────────

    /// <summary>
    /// 대기 상자 하나를 연다(기획 7·11.1): 진화 조건이 맞으면 첫 번은 진화, 나머지는 가진 무기·패시브 중 무작위 강화(만렙 제외), 강화할 것이 없으면 <c>단련</c>.
    /// </summary>
    public ChestReward OpenChest()
    {
        if (S.Chests.Count == 0) throw new InvalidOperationException("대기 중인 상자가 없다");
        var uses = Math.Max(1, S.Chests[0]);
        S.Chests.RemoveAt(0);
        var items = new List<ChestItem>(uses);
        var hero = world.Hero;
        for (var u = 0; u < uses; u++)
        {
            if (u == 0 && Build.FindEvolution(world) is { } evo)
            {
                Build.Evolve(world, evo.Slot, evo.Evo);
                var r = evo.Evo.Result.Def;
                items.Add(new ChestItem(ChestItemKind.Evolution, r.Id, r.Name, r.Icon, hero.Weapons[evo.Slot].Level));
                continue;
            }
            var pool = new List<Candidate>();
            for (var i = 0; i < WeaponSlots.SlotCount; i++)
                if (Build.Upgradable(hero.Weapons[i])) pool.Add(new Candidate(CardKind.WeaponUpgrade, hero.Weapons[i].Def!.Id, 1f));
            for (var i = 0; i < PassiveSlots.SlotCount; i++)
                if (Build.Upgradable(hero.Passives[i])) pool.Add(new Candidate(CardKind.PassiveUpgrade, hero.Passives[i].Def!.Id, 1f));
            if (pool.Count == 0)
            {
                var t = Build.Temper(world);
                items.Add(new ChestItem(ChestItemKind.Temper, t?.Id ?? "", t?.Name ?? "", t?.Icon, 0));
                continue;
            }
            var pick = Build.Draw(world.Rng.LevelUp, pool, 1)[0];
            var card = Build.Card(world, pick);
            Build.Apply(world, card);
            items.Add(new ChestItem(pick.Kind == CardKind.WeaponUpgrade ? ChestItemKind.WeaponUpgrade : ChestItemKind.PassiveUpgrade,
                                    card.Id, card.Name, card.Icon, card.ToLevel));
        }
        HeroStats.Recompute(world);
        Closed();
        return new ChestReward(items);
    }

    /// <summary>
    /// 정예 상자·우두머리 상자를 주운 순간(획득물 <c>chest</c>, <paramref name="uses"/> = 강화 횟수). 2026-11-18 육성 개편 1단계: <c>rules.rooms.upgrade_reward</c> 가 있고
    /// 강화 창 <paramref name="uses"/> 개(<see cref="QueueUpgrades"/> — 무작위 +1 ×n 을 고르는 +1 ×n 으로, 같은 양). 진화할 것이 있으면 진화 1회만 예전 상자 대기
    /// (<see cref="OpenChest"/> 의 첫 번 — 1.2s 연출)이고 나머지 n−1 은 강화 창이다(무작위 +1 이 섞이지 않게). 강화 창 규칙이 없으면 예전 상자 대기 그대로.
    /// </summary>
    public void QueueChest(int uses)
    {
        uses = Math.Max(1, uses);
        if (!UpgradeMode)
        {
            S.Chests.Add(uses);
            return;
        }
        var evolve = Build.FindEvolution(world) is not null;
        if (evolve) S.Chests.Add(1);
        QueueUpgrades(evolve ? uses - 1 : uses);
    }

    /// <summary>
    /// 강화 창 <paramref name="count"/> 개를 보상 대기 끝에 더한다(2026-11-18 — <c>rules.rooms.upgrade_reward</c>, <c>OfferSource.Upgrade</c>). 창 하나 = 가진 주문·패시브 하나 +1.
    /// 차례가 왔을 때 올릴 것이 없으면 그 한 번은 창 없이 <c>단련</c>(<see cref="DrainEmptyUpgrades"/>).
    /// </summary>
    public void QueueUpgrades(int count)
    {
        if (world.Defs.Rules.Rooms?.UpgradeReward is not { } up) return;
        var def = up.IsBound ? up.Def : world.Defs.Rewards.Get(up.Id);
        for (var i = 0; i < count; i++) S.Rewards.Add(new PendingReward(def, OfferSource.Upgrade));
        DrainEmptyUpgrades();
    }

    /// <summary>
    /// 대기 맨 앞이 올릴 것이 없는 강화 창이면 <c>단련</c> 으로 바로 처리하고 뺀다(그다음 것도 같으면 계속). 창이 이미 열린(카드를 만든) 것은 건드리지 않는다.
    /// 창이 없으니 알림(<see cref="TemperBanner"/> — 패시브 칸 +1 과 같은 알림 길)으로 받은 것을 알린다.
    /// </summary>
    private void DrainEmptyUpgrades()
    {
        var n = 0;
        while (S.RewardOffer is null && S.Rewards.Count > 0 && S.Rewards[0].Source == OfferSource.Upgrade && RewardPool(S.Rewards[0].Reward).Count == 0)
        {
            S.Rewards.RemoveAt(0);
            Build.Temper(world);
            n++;
        }
        if (n > 0) world.Banner.Show(n > 1 ? $"{TemperBanner} ×{n}" : TemperBanner, world.Tick, 2f);
    }

    /// <summary>올릴 것이 없는 강화 창이 <c>단련</c> 으로 바뀌었을 때 알림 문구(2026-11-18).</summary>
    public const string TemperBanner = "올릴 것이 없어 단련으로 대신함";

    // ── 보상 창(마법서·피의 서약) ─────────────────────────────────

    public LevelUpOffer RewardOffer()
    {
        if (S.Rewards.Count == 0) throw new InvalidOperationException("대기 중인 보상 창이 없다");
        return S.RewardOffer ??= MakeRewardOffer(S.Rewards[0], first: true);
    }

    private LevelUpOffer MakeRewardOffer(PendingReward pending, bool first)
    {
        var count = world.Defs.Rules.LevelUp?.Cards ?? 3;
        if (pending.Source == OfferSource.Upgrade) count += MetaProgress.UpgradeCards(world);   // 그리스월드 4계층(2026-11-20 — 강화 창 카드 +1장)
        var pool = RewardPool(pending.Reward);
        var picked = DrawTagged(pool, count, pending.Tag);
        // 2026-11-18 문 위 카드 미리 보기: 첫 카드 묶음에 반드시(맨 앞 카드 자리). 그 사이 후보에서 빠졌으면(만렙 등) 넣지 않는다. 재추첨 묶음은 보통 뽑기
        if (first && pending.Preview is { } pv && !picked.Exists(c => c.Kind == pv.Kind && c.Id == pv.Id)
            && pool.FindIndex(c => c.Kind == pv.Kind && c.Id == pv.Id) is >= 0 and var at)
        {
            if (picked.Count >= count && picked.Count > 0) picked[0] = pool[at];
            else picked.Insert(0, pool[at]);
        }
        // 2026-11-15: 레벨업이 능력치 카드라 무기는 마법서에서만 — 키 주문(액티브 줄)이 비었으면 새 키 주문 카드 하나를 보장(예전 레벨업 2·3 보장의 몫)
        if (pending.Reward.Kind == RewardKind.WeaponCards && Build.SkillCount(world.Hero) == 0 && !picked.Exists(IsNewActive))
        {
            var fresh = pool.FindAll(IsNewActive);
            if (fresh.Count > 0)
            {
                var one = Build.Draw(world.Rng.LevelUp, fresh, 1)[0];
                if (picked.Count >= count && picked.Count > 0) picked[^1] = one;
                else picked.Add(one);
            }
        }
        var levels = pending.Reward.Shrine?.PickWeapon is > 0 and var n ? n : 1;
        var cards = new List<LevelUpCard>(picked.Count);
        foreach (var c in picked) cards.Add(Build.Card(world, c, levels));
        // v0.9: 창이 건너뛰기 문구·피의 서약 대가 안내에 씀. 2026-11-18: 강화 창은 후보가 카드 수 이하면 재추첨해도 같은 카드 — 막음(Rerollable, 판 초반에 늘 걸림)
        return new LevelUpOffer(S.Level, cards, S.RerollsLeft, pending.Source, pending.Reward, pending.Source != OfferSource.Upgrade || pool.Count > count, pending.Tag);
    }

    private bool IsNewActive(Candidate c) => c.Kind == CardKind.NewWeapon && world.Defs.Weapons.TryGet(c.Id, out var w) && !w.Guard;

    /// <summary>
    /// 원소 표시 창(2026-12-04 — gdd 74.4)의 뽑기: 그 원소 카드 → 원소 없는 패시브 → 나머지 차례로 <paramref name="count"/> 장을 채운다(차례마다 가중 뽑기).
    /// <paramref name="tag"/> 가 없으면 보통 뽑기(<see cref="Build.Draw"/>).
    /// </summary>
    private List<Candidate> DrawTagged(List<Candidate> pool, int count, Element? tag)
    {
        if (tag is not { } el) return Build.Draw(world.Rng.LevelUp, pool, count);
        var picked = new List<Candidate>(count);
        for (var tier = 0; tier < 3 && picked.Count < count; tier++)
        {
            var part = pool.FindAll(c => Tier(c, el) == tier);
            if (part.Count > 0) picked.AddRange(Build.Draw(world.Rng.LevelUp, part, count - picked.Count));
        }
        return picked;
    }

    /// <summary>원소 표시 창의 카드 차례: 0 = 그 원소(주문 원소·<c>PassiveDef.Element</c>), 1 = 원소 없는 패시브, 2 = 나머지.</summary>
    private int Tier(Candidate c, Element tag) => CardElement(c) is { } e ? (e == tag ? 0 : 2) : c.Kind is CardKind.NewPassive or CardKind.PassiveUpgrade ? 1 : 2;

    /// <summary>카드의 원소: 주문 = 주문 원소, 패시브 = <c>PassiveDef.Element</c>(없으면 null).</summary>
    private Element? CardElement(Candidate c) => c.Kind switch
    {
        CardKind.NewWeapon or CardKind.WeaponUpgrade => world.Defs.Weapons.Get(c.Id).Element,
        CardKind.NewPassive or CardKind.PassiveUpgrade => world.Defs.Passives.Get(c.Id).Element,
        _ => null,
    };

    /// <summary>
    /// 보상 창 후보: 마법서 = 무기·패시브 카드(<c>cards</c> 가중 — 2026-11-15 패시브 더함), 피의 서약 = <c>pick_max_level</c> 이하 육성 가능한 보유 무기.
    /// 강화 창(2026-11-18)은 새 가중 0 인 마법서 꼴이라 가중 0 후보는 뺀다(뽑기에서도 빠지므로 개수만 맞춤). <paramref name="cap"/> = 새 주문 서클 상한(null 이면 지금 방 — 문 위 미리 보기는 다음 방).
    /// </summary>
    internal List<Candidate> RewardPool(RewardDef reward, int? cap = null)
    {
        var pool = new List<Candidate>();
        if (reward.Kind == RewardKind.Shrine && reward.Shrine is { PickWeapon: > 0 } shrine)
        {
            var hero = world.Hero;
            for (var i = 0; i < WeaponSlots.SlotCount; i++)
                if (Build.CanAdjustLevel(hero.Weapons[i]) && hero.Weapons[i].Level <= shrine.PickMaxLevel)
                    pool.Add(new Candidate(CardKind.WeaponUpgrade, hero.Weapons[i].Def!.Id, 1f));
            return pool;
        }
        var cards = reward.Cards ?? new RewardCardsDef { OwnedWeapon = 100, NewWeapon = 100 };
        if (cards.MaxCircle is { } maxCircle) cap = Math.Min(cap ?? Build.CircleCap(world), maxCircle);   // 보상 자체 서클 상한(시작 마법서 = 1)
        if (cards.ActiveOnly)
        {
            Build.WeaponCandidates(world, pool, 0f, MathF.Max(1f, cards.NewWeapon), cap);
            // 판 시작 주문은 공격 주문만 — 저주(패턴 curse, 피해 없음)를 첫 주문으로 고르면 싸울 수단이 없다(2026-11-28 부터 시작 무기 없음).
            // 2026-11-18 육성 개편 1단계: 시체가 있어야 터지는 주문(패턴 corpse_explosion — 포이즌 익스플로전)도 뺀다(방 시작에 시체가 없어 못 쏨)
            // 방패도 뺀다(공격 수단이 아니다)
            pool.RemoveAll(c => c.Kind != CardKind.NewWeapon || world.Defs.Weapons.Get(c.Id) is { Guard: true } or { Pattern: "curse" or "corpse_explosion" });
            return pool;
        }
        Build.WeaponCandidates(world, pool, cards.OwnedWeapon, cards.NewWeapon, cap);
        Build.PassiveCandidates(world, pool, cards.OwnedPassive, cards.NewPassive);   // 2026-11-15: 패시브도 방 보상에서
        pool.RemoveAll(c => c.Weight <= 0f);
        return pool;
    }

    /// <summary>
    /// 문 위 카드 미리 보기(2026-11-18 — <see cref="IProgression.PreviewCard"/>): 다음 방 <paramref name="next"/> 의 서클 상한으로 후보를 세워 하나를 카드 난수로 뽑는다.
    /// 시작 주문 창 꼴(<c>active_only</c>)·마법서 꼴이 아닌 보상은 null. 2026-12-04: 원소 표시 <paramref name="tag"/> 가 있으면 그 원소 카드에서(없으면 보통 후보).
    /// </summary>
    public CardPreview? PreviewCard(RewardDef reward, RoomPlan next, Element? tag = null)
    {
        ArgumentNullException.ThrowIfNull(reward);
        ArgumentNullException.ThrowIfNull(next);
        if (reward.Kind != RewardKind.WeaponCards || reward.Cards is { ActiveOnly: true }) return null;
        var pool = RewardPool(reward, NextCircleCap(next));
        if (tag is { } el && pool.FindAll(c => Tier(c, el) == 0) is { Count: > 0 } hit) pool = hit;
        if (pool.Count == 0) return null;
        var c = Build.Draw(world.Rng.LevelUp, pool, 1)[0];
        return Preview(world.Defs, c.Kind, c.Id);
    }

    /// <summary>카드 하나의 문 위 모습. 데이터에 없는 카드면 null(방 입구 저장을 이을 때).</summary>
    internal static CardPreview? Preview(GameDefs defs, CardKind kind, string id)
    {
        if (kind is CardKind.NewWeapon or CardKind.WeaponUpgrade)
            return defs.Weapons.TryGet(id, out var w) ? new CardPreview(kind, w.Id, w.Name, w.Icon, $"{Build.ElementName(w.Element)} {(w.Guard ? "방패" : "주문")}") : null;
        return defs.Passives.TryGet(id, out var p) ? new CardPreview(kind, p.Id, p.Name, p.Icon, "패시브") : null;
    }

    /// <summary>다음 방 <paramref name="next"/> 의 새 주문 서클 상한(<c>circle_from</c> 이 없으면 끝없음).</summary>
    private int NextCircleCap(RoomPlan next) =>
        world.Defs.Rules.Rooms?.CircleFrom is { } from ? Build.CircleCap(from, next.Act, next.Number) : int.MaxValue;

    /// <summary>
    /// 문 위 원소 표시(2026-12-04 — <see cref="IProgression.DoorTag"/>, gdd 74.4).
    /// 원소의 성소 = 육성 가능한 보유 주문 중 하나의 원소(<paramref name="pick"/> — 칸마다 같은 몫이라 많이 가진 원소가 잘 나옴).
    /// <c>cards.element_tag</c> 보상 = 다음 방 후보에 카드가 있는 원소 중, <paramref name="roll"/> &lt; <c>element_owned_chance</c> 면 가진 주문의 원소(칸마다 같은 몫), 아니면 균등.
    /// </summary>
    public Element? DoorTag(RewardDef reward, RoomPlan next, float roll, float pick)
    {
        ArgumentNullException.ThrowIfNull(reward);
        ArgumentNullException.ThrowIfNull(next);
        var hero = world.Hero;
        var owned = new List<Element>(WeaponSlots.SlotCount);
        if (reward.Kind == RewardKind.Shrine && reward.Shrine is { ElementWeapons: not 0 })
        {
            for (var i = 0; i < WeaponSlots.SlotCount; i++)
                if (Build.CanAdjustLevel(hero.Weapons[i])) owned.Add(hero.Weapons[i].Def!.Element);
            return owned.Count > 0 ? owned[Math.Min(owned.Count - 1, (int)(pick * owned.Count))] : null;
        }
        if (reward.Kind != RewardKind.WeaponCards || reward.Cards is not { ElementTag: true, ActiveOnly: false }) return null;
        var choices = new List<Element>();
        foreach (var c in RewardPool(reward, NextCircleCap(next)))
            if (CardElement(c) is { } e && !choices.Contains(e)) choices.Add(e);
        if (choices.Count == 0) return null;
        choices.Sort();
        for (var i = 0; i < WeaponSlots.SlotCount; i++)
            if (hero.Weapons[i].Def is { } w && choices.Contains(w.Element)) owned.Add(w.Element);
        var chance = world.Defs.Rules.Rooms?.Rewards?.ElementOwnedChance ?? 0f;
        var from = roll < chance && owned.Count > 0 ? owned : choices;
        return from[Math.Min(from.Count - 1, (int)(pick * from.Count))];
    }

    public void ChooseReward(int index) => ChooseReward(index, null);

    public IReadOnlyList<ReplaceOption> ReplaceOptions(LevelUpCard card)
    {
        if (!Build.NeedsReplace(world, card)) return [];
        var hero = world.Hero;
        var list = new List<ReplaceOption>();
        foreach (var t in Build.ReplaceTargets(world, card))
        {
            if (t.Passive && hero.Passives[t.Slot].Def is { } p) list.Add(new ReplaceOption(t, p.Name, p.Icon, hero.Passives[t.Slot].Level));
            else if (!t.Passive && hero.Weapons[t.Slot].Def is { } w) list.Add(new ReplaceOption(t, w.Name, w.Icon, hero.Weapons[t.Slot].Level));
        }
        return list;
    }

    public void ChooseReward(int index, ReplaceTarget? replace)
    {
        var offer = RewardOffer();
        if ((uint)index >= (uint)offer.Cards.Count) throw new ArgumentOutOfRangeException(nameof(index));
        var pending = S.Rewards[0];
        var levels = pending.Reward.Shrine?.PickWeapon is > 0 and var n ? n : 1;
        Build.Apply(world, offer.Cards[index], levels, replace);
        EndReward();
    }

    public void RerollReward()
    {
        if (!RewardOffer().Rerollable || S.RerollsLeft <= 0) return;   // 같은 카드뿐인 창은 횟수를 쓰지 않음(2026-11-18)
        S.RerollsLeft--;
        S.RewardOffer = MakeRewardOffer(S.Rewards[0], first: false);
    }

    public void SkipReward()
    {
        if (!CanSkip(RewardOffer())) return;
        Heal(S.Rewards[0].Reward.Skip?.Heal ?? 0f);
        EndReward();
    }

    /// <summary>보상 창을 건너뛸 수 있나: 보상 정의 <c>skip.allowed</c>(기본 참). 막혀 있어도 고를 카드가 없으면 참(창이 멈추지 않게).</summary>
    public static bool CanSkip(LevelUpOffer offer) => offer.Reward?.Skip is not { Allowed: false } || offer.Cards.Count == 0;

    private void EndReward()
    {
        S.Rewards.RemoveAt(0);
        S.RewardOffer = null;
        S.WindowsClosed++;
        DrainEmptyUpgrades();
        Closed();
    }

    /// <summary>문 열기 거르기(6.18 "거르기", 문을 여는 순간 한 번). v0.9: 회복 문·상인은 늘 참 — 체력·상인 조건은 <c>RewardDraw</c>(6.19).</summary>
    public bool RewardAvailable(RewardDef reward)
    {
        switch (reward.Kind)
        {
            case RewardKind.WeaponCards:
                return RewardPool(reward).Count > 0;
            case RewardKind.Shrine:
            {
                if (S.Shrines.Contains(reward.Id) || reward.Shrine is not { } shrine) return false;
                var hero = world.Hero;
                var adjustable = 0;
                var pickable = 0;
                for (var i = 0; i < WeaponSlots.SlotCount; i++)
                {
                    if (!Build.CanAdjustLevel(hero.Weapons[i])) continue;
                    adjustable++;
                    if (hero.Weapons[i].Level <= shrine.PickMaxLevel) pickable++;
                }
                if (shrine.RandomWeapon != 0 && adjustable < 2) return false;
                if (shrine.PickWeapon != 0 && pickable < 1) return false;
                if (shrine.ElementWeapons != 0 && OwnedElements() < 2) return false;   // 2026-12-04 원소의 성소: 원소가 하나뿐이면 대가 없는 +1
                return true;
            }
            default:
                return true;
        }
    }

    /// <summary>육성 가능한 보유 주문의 원소 가짓수(원소의 성소 조건 — 2026-12-04).</summary>
    private int OwnedElements()
    {
        var hero = world.Hero;
        var seen = 0;
        for (var i = 0; i < WeaponSlots.SlotCount; i++)
            if (Build.CanAdjustLevel(hero.Weapons[i])) seen |= 1 << (int)hero.Weapons[i].Def!.Element;
        return System.Numerics.BitOperations.PopCount((uint)seen);
    }

    // ── 보상 물체 줍기(6.18 "받는 길") ─────────────────────────────

    /// <summary>
    /// 문 보상 물체를 주운 순간. 마법서 = 보상 대기(줄 카드가 0장이면 <c>단련</c>), 보물 상자 = 무작위 무기·패시브 +n(없으면 <c>단련</c>)·물약 칸(v0.9.1)·금화 × <c>gold_scale</c>,
    /// 성소 = 무기 레벨·<c>Mods</c>·<c>Shrines</c>(피의 서약은 선택 창 — 후보 0 이면 <c>단련</c>).
    /// <paramref name="source"/>(v0.9.1 V8): 두 단계 보상(<c>RewardDef.Drop</c>)의 떨어진 물체(책)면 올릴 무기·금화는 상자를 연 틱에 정한 값(<see cref="Pickup.RewardChosen"/>·<see cref="Pickup.Value"/>) —
    /// 다시 뽑지 않는다. 그 사이 그 칸이 만렙·진화가 되었으면 <c>단련</c>.
    /// </summary>
    public void CollectReward(RewardDef reward, Pickup? source = null)
    {
        // 위험 문으로 들어온 방(2026-12-03 — rules.rooms.rewards.risk)의 보상은 times 번 받는다(마법서 = 창 둘, 상자 = 강화·물약·금화 둘, 파편 = 두 배). 문 위 카드 미리 보기는 첫 창에만
        if (source?.Potions is { } potions)
        {
            // 보급 상자: 놓일 때 정해 그림으로 보인 것을 그대로(위험 문의 두 배도 이미 담겨 있다)
            foreach (var potion in potions) HeroPotions.Take(world, potion);
            Wallet.Earn(world, source.Value);
        }
        else
        {
            var times = RiskTimes(reward);
            for (var k = 0; k < times; k++) CollectOnce(reward, source, k == 0);
        }
        S.StatsDirty = true;
        HeroStats.Recompute(world);
        UpdateAwaiting();
    }

    /// <summary>이 보상을 받는 횟수: 위험 문 방의 그 방 보상이고 종류가 <c>risk.kinds</c> 에 들면 <c>risk.times</c>, 아니면 1.</summary>
    private int RiskTimes(RewardDef reward) =>
        world.Room is { Risk: true } room && ReferenceEquals(reward, room.Reward) && world.Defs.Rules.Rooms?.Rewards?.Risk is { } risk && risk.Kinds.Contains(reward.Kind)
            ? Math.Max(1, risk.Times) : 1;

    private void CollectOnce(RewardDef reward, Pickup? source, bool first)
    {
        switch (reward.Kind)
        {
            case RewardKind.WeaponCards:
                // 문 위에 보인 카드(2026-11-18)는 이 방 보상(그 문의 마법서)의 첫 창에만 붙는다. 원소 표시(2026-12-04)는 그 방 보상의 창 모두에
                if (RewardPool(reward).Count > 0)
                {
                    var own = ReferenceEquals(reward, world.Room?.Reward);
                    S.Rewards.Add(new PendingReward(reward, OfferSource.Tome, first && own ? world.Room?.Preview : null, own ? world.Room?.Tag : null));
                }
                else Build.Temper(world);
                break;
            case RewardKind.WeaponBundle:
            {
                var bundle = reward.Bundle ?? new RewardBundleDef();
                var (slot, gold) = source is { RewardStage: RewardPickupStage.Dropped } dropped ? (dropped.RewardChosen, dropped.Value) : RollBundle(reward);
                // 2026-11-18 육성 개편 1단계(사용자 결정 S2 A): 강화 창이 있으면 무작위 +1 대신 고르는 창 weapon_levels 개(책은 그대로 떨어짐).
                // 2026-12-04 보상 문 재편(gdd 74.4): 문 보물 상자는 보급(물약·금화)만 — weapon_levels 0 이면 강화 없음(단련도 아님)
                if (bundle.WeaponLevels > 0)
                {
                    if (UpgradeMode) QueueUpgrades(bundle.WeaponLevels);
                    else if (slot >= Build.BundlePassiveBase && Build.Upgradable(world.Hero.Passives[slot - Build.BundlePassiveBase]))
                        Build.AddPassiveLevels(world, slot - Build.BundlePassiveBase, bundle.WeaponLevels);
                    else if (slot >= 0 && slot < Build.BundlePassiveBase && Build.Upgradable(world.Hero.Weapons[slot])) Build.AddWeaponLevels(world, slot, bundle.WeaponLevels);
                    else Build.Temper(world);
                }
                if (bundle.Potions > 0) HeroPotions.AddLacking(world, bundle.Potions, bundle.RejuvChance);   // 2026-11-15: 체력·마나 중 적은 쪽(가끔 회복 물약), 가득이면 빠짐
                Wallet.Earn(world, gold);                                         // v0.9: 지갑과 얻은 금화 둘 다
                break;
            }
            case RewardKind.Shrine:
                CollectShrine(reward);
                break;
            case RewardKind.MetaShards:
                // 영구 재화(2026-11-15): 이 방 자리·종류로 양을 정해 판 기록에 쌓음(판이 끝나면 저장 파일로)
                if (reward.Shards is { } shards && world.Room is { } room)
                    world.RunStats.Shards += shards.Amount(room.Plan.Index, room.Plan.Kind);
                break;
        }
    }

    /// <summary>강화 창을 쓰는가(2026-11-18 — <c>rules.rooms.upgrade_reward</c> 가 있음). 아니면 보물 상자·정예 상자는 예전 무작위 +1(강화 창 규칙이 없는 시험 정의).</summary>
    internal bool UpgradeMode => world.Defs.Rules.Rooms?.UpgradeReward is not null;

    /// <summary>
    /// 보급 상자(강화 없는 두 단계 꾸러미)가 놓이는 틱에 든 것을 정한다(2026-12-23 사용자 "보상상자도 내용물에 따라 보이면 좋겠는데" — 열린 뚜껑 안에 실제로 받을 것이 보이게):
    /// 물약 종류 <see cref="Pickup.Potions"/>, 금화 <see cref="Pickup.Value"/>. 위험 문의 방이면 두 배를 담는다. 고르는 규칙과 확률은 집을 때 정하던 것과 같다.
    /// 강화가 든 꾸러미는 올릴 칸이 빌드에 달려 있어 예전처럼 여는 틱에 정한다(<see cref="DropReward"/>).
    /// </summary>
    public void FillChest(Pickup chest)
    {
        ArgumentNullException.ThrowIfNull(chest);
        if (chest.Reward is not { Kind: RewardKind.WeaponBundle, Drop: { } drop, Bundle: { WeaponLevels: <= 0 } bundle } reward || chest.Def.Id == drop.Id) return;
        var times = RiskTimes(reward);
        chest.Value = RollBundle(reward).Gold * times;
        chest.Potions = HeroPotions.PickLacking(world, bundle.Potions * times, bundle.RejuvChance);
    }

    /// <summary>책이 떨어지는 자리: 상자에서 이 거리(px — 기획 11.4 "상자 바로 앞 30px").</summary>
    public const float DropDistance = 30f;

    /// <summary>
    /// 두 단계 보상 물체(v0.9.1 V8 — <c>RewardDef.Drop</c>, 보물 상자 → 책)에 처음 닿은 틱: 상자 <see cref="Pickup.RewardStage"/> = Dropped(열린 상자로 남고 문을 막지 않음),
    /// 올릴 무기 칸·금화를 <b>이 틱에</b> 방 난수 <c>Drop</c> 으로 정해(한 번에 받던 때와 같은 차례·같은 수 — <see cref="RollBundle"/>) 상자와 책의 <see cref="Pickup.RewardChosen"/>·
    /// <see cref="Pickup.Value"/>(금화)에 두고(보급 상자는 놓일 때 정한 것을 옮긴다 — <see cref="FillChest"/>), 책을 상자 너머 <see cref="DropDistance"/> 에 <c>SpawnPickup</c>(보상 줄 → <c>GatesExit</c>) + <c>CueKind.ChestDrop</c>(대상 = 그 <c>RewardDef</c>, 자리 = 책).
    /// 책 자리는 주인공 → 상자 방향(없으면 바라보는 방향)으로 30px, 맵 밖·<c>clearance</c> 미달이면 <c>RewardSpot.Row</c> 의 당김 규칙으로 상자 쪽으로 당긴다.
    /// </summary>
    public void DropReward(Pickup chest)
    {
        ArgumentNullException.ThrowIfNull(chest);
        if (chest.Reward is not { Drop: { } drop } reward) throw new ArgumentException("두 단계 보상 물체가 아니다(RewardDef.Drop 없음)", nameof(chest));
        var (slot, gold) = chest.Potions is not null ? (-1, chest.Value) : reward.Kind == RewardKind.WeaponBundle ? RollBundle(reward) : (-1, 0);
        chest.RewardStage = RewardPickupStage.Dropped;
        chest.RewardChosen = slot;
        chest.Value = gold;
        chest.GatesExit = false;

        var hero = world.Hero;
        var away = chest.Pos - hero.Pos;
        var dir = away.LengthSquared() > 1e-6f ? Vector2.Normalize(away)
            : hero.Facing.LengthSquared() > 1e-6f ? Vector2.Normalize(hero.Facing) : new Vector2(0f, 1f);
        var pos = DropSpot(world, chest.Pos, dir);
        var def = drop.IsBound ? drop.Def : world.Defs.Pickups.Get(drop.Id);
        var id = world.Spawner.SpawnPickup(new PickupSpawn(def, pos, Reward: reward));
        if (world.Pickups.Get(id) is { } book)
        {
            book.RewardStage = RewardPickupStage.Dropped;
            book.RewardChosen = slot;
            book.Value = gold;
            book.Potions = chest.Potions;
        }
        world.Presentation.Cue(new CueEvent(world.Tick, CueKind.ChestDrop, pos, reward));
    }

    /// <summary>
    /// <paramref name="from"/> 에서 <paramref name="dir"/> 로 <see cref="DropDistance"/> 인 자리. <c>RewardSpot.Row</c> 에 두 자리 줄(간격 2 × 30, 옆 방향 = <paramref name="dir"/>)을 세우면
    /// 둘째 자리가 그 자리이고, 맵 밖·<c>clearance</c> 미달이면 같은 규칙으로 <paramref name="from"/> 쪽으로 당겨진다(보상 자리와 한 규칙 — 6.19). <c>rules.rooms</c> 가 없으면 당기지 않는다.
    /// </summary>
    private static Vector2 DropSpot(World world, Vector2 from, Vector2 dir)
    {
        if (world.Defs.Rules.Rooms?.RewardSpot is not { } spot) return from + dir * DropDistance;
        var facing = new Vector2(dir.Y, -dir.X);   // Row 의 옆 방향 = (−facing.Y, facing.X) = dir
        return RewardSpot.Row(world.Nav, from, facing, 2, spot with { Spacing = 2f * DropDistance })[1];
    }

    /// <summary>
    /// 보물 상자 꾸러미의 뽑기(방 난수 <c>Drop</c> — 차례 고정): 올릴 칸 = 만렙·진화 아닌 가진 무기와 만렙 아닌 패시브 중 균등(부호는 <see cref="Build.BundlePassiveBase"/>,
    /// 없으면 −1 = <c>단련</c>, 난수 안 씀), 금화 = <c>gold</c> [최소, 최대] × 액트 <c>gold_scale</c>(없으면 0, 난수 안 씀). 한 번에 받는 상자는 줍는 틱에, 두 단계 상자는 여는 틱에 부른다.
    /// </summary>
    private (int Slot, int Gold) RollBundle(RewardDef reward)
    {
        var bundle = reward.Bundle ?? new RewardBundleDef();
        var hero = world.Hero;
        Span<int> slots = stackalloc int[WeaponSlots.SlotCount + PassiveSlots.SlotCount];
        var n = 0;
        if (!UpgradeMode && bundle.WeaponLevels > 0)   // 강화 창(2026-11-18)·보급만(2026-12-04 weapon_levels 0)이면 올릴 칸을 뽑지 않는다 — 칸 −1
        {
            for (var i = 0; i < WeaponSlots.SlotCount; i++)
                if (Build.Upgradable(hero.Weapons[i])) slots[n++] = i;
            for (var i = 0; i < PassiveSlots.SlotCount; i++)
                if (Build.Upgradable(hero.Passives[i])) slots[n++] = Build.BundlePassiveBase + i;
        }
        var slot = n > 0 ? slots[world.Rng.Drop.Index(n)] : -1;
        var gold = 0;
        if (bundle.Gold is [var lo, var hi])
        {
            var scale = world.Run?.Act.Act.Rewards.GoldScale ?? world.Stage?.Rewards.GoldScale ?? 1f;
            gold = (int)MathF.Round(world.Rng.Drop.RangeInclusive(lo, hi) * scale, MidpointRounding.AwayFromZero);
        }
        return (slot, gold);
    }

    private void CollectShrine(RewardDef reward)
    {
        var shrine = reward.Shrine ?? new ShrineDef();
        var hero = world.Hero;
        if (!S.Shrines.Contains(reward.Id)) S.Shrines.Add(reward.Id);
        if (shrine.AllWeapons != 0 || shrine.RandomWeapon != 0)
        {
            Span<int> slots = stackalloc int[WeaponSlots.SlotCount];
            var n = 0;
            for (var i = 0; i < WeaponSlots.SlotCount; i++)
                if (Build.CanAdjustLevel(hero.Weapons[i]) && (shrine.RandomWeapon >= 0 || hero.Weapons[i].Level > 1)) slots[n++] = i;
            var odd = shrine.RandomWeapon != 0 && n > 0 ? slots[world.Rng.Drop.Index(n)] : -1;
            for (var i = 0; i < WeaponSlots.SlotCount; i++)
            {
                if (!Build.CanAdjustLevel(hero.Weapons[i])) continue;
                Build.AddWeaponLevels(world, i, i == odd ? shrine.RandomWeapon : shrine.AllWeapons);
            }
        }
        // 원소의 성소(2026-12-04 — 음산한 성소 대체): 문의 원소(그 방 보상이면 RoomState.Tag, 아니면 첫 진화 아닌 주문의 원소) 주문 +n, 다른 원소 주문 +m(음수 — Lv1 은 그대로)
        if (shrine.ElementWeapons != 0 || shrine.OtherWeapons != 0)
        {
            var tag = ReferenceEquals(reward, world.Room?.Reward) ? world.Room?.Tag : null;
            for (var i = 0; i < WeaponSlots.SlotCount && tag is null; i++)
                if (Build.CanAdjustLevel(hero.Weapons[i])) tag = hero.Weapons[i].Def!.Element;
            for (var i = 0; i < WeaponSlots.SlotCount; i++)
                if (Build.CanAdjustLevel(hero.Weapons[i]))
                    Build.AddWeaponLevels(world, i, hero.Weapons[i].Def!.Element == tag ? shrine.ElementWeapons : shrine.OtherWeapons);
        }
        foreach (var (k, v) in shrine.Stats) S.Mods[(int)k] += v;
        if (shrine.PickWeapon > 0)
        {
            if (RewardPool(reward).Count > 0) S.Rewards.Add(new PendingReward(reward, OfferSource.Shrine));
            else Build.Temper(world);
        }
    }

    // ── 공통 ─────────────────────────────────────────────────────

    private void Heal(float amount)
    {
        var hero = world.Hero;
        world.ApplyHealing(MathF.Min(hero.MaxHp, hero.Hp + amount));
    }

    /// <summary>창이 닫힘: 다음 틱 밀어내기, 대기 순서대로 <c>AwaitingChoice</c>.</summary>
    private void Closed()
    {
        S.PushPending = true;
        HeroStats.Recompute(world);
        UpdateAwaiting();
    }

    /// <summary>대기 순서(레벨업 → 상자 → 보상)대로 <c>World.AwaitingChoice</c>. 판이 끝나 가면 바꾸지 않는다(EndTick 과 같은 조건).</summary>
    internal void UpdateAwaiting()
    {
        if (world.AwaitingChoice == ChoiceKind.None) return;   // 창이 열려 있지 않으면 EndTick 이 켠다
        world.AwaitingChoice = S.PendingLevelUps > 0 ? ChoiceKind.LevelUp
            : S.Chests.Count > 0 ? ChoiceKind.Chest
            : S.Rewards.Count > 0 ? ChoiceKind.Reward
            : ChoiceKind.None;
    }
}
