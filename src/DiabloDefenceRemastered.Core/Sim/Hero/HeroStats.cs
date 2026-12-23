using DiabloDefenceRemastered.Core.Sim.Combat;

namespace DiabloDefenceRemastered.Core.Sim.Heroes;

/// <summary>
/// 주인공 능력치 합 한 곳(기획 4.1 적용 규칙, 설계서 6.10·6.16·6.19): <c>rules.hero.stats</c> → 직업 <c>stats</c> 가 키별로 덮어씀 → 특성(1레벨)·패시브·축복 <c>per_level</c> × 레벨(또는 <c>levels</c> 앞 L 개의 합 — 6.20 ⑯) → 짐 <c>Mods</c>(<c>단련</c>·성소 대가)를 더함
/// → 장비(v0.9 — 출처 <see cref="StatSources.Equipment"/>, <c>EquipStats.Add</c>) → <b>모든 출처를 합친 뒤</b> <c>EquipStats.Clamp</c>(방어 ≤ <c>armor_cap</c>, <c>move_pct</c> ≥ <c>weight_move_floor</c> — <c>rules.equipment</c> 가 있을 때).
/// 쿨다운 상한은 여기서 자르지 않는다(<c>DamageMath</c> 가 마력 폭주와 함께 자름).
/// 최대 체력 = round(<c>max_hp</c> × (1 + <c>max_hp_pct</c>)). 비율이 바뀌면 지금 체력도 같은 비율로(v0.8 매혹의 성소), 더하기만 바뀌면 지금 체력은 그대로(회복은 <c>on_acquire</c>·채움 카드가 따로,
/// 장비를 끼운 순간의 오른 만큼은 <see cref="HeroEquipment.Equip"/> 가 <c>EquipStats.RebaseHp</c> 로).
/// </summary>
public static class HeroStats
{
    public static void Recompute(World world)
    {
        var hero = world.Hero;
        var s = hero.Stats;
        var oldStamina = HeroBlink.MaxStamina(world);
        s.Clear();
        if (world.Defs.Rules.Hero is { } rules)
            foreach (var (k, v) in rules.Stats) s[k] = v;
        if (world.HeroClass is { } cls)
        {
            foreach (var (k, v) in cls.Stats) s[k] = v;
            foreach (var t in cls.Traits) Add(s, t.Def, 1);
        }
        for (var i = 0; i < PassiveSlots.SlotCount; i++)
            if (hero.Passives[i].Def is { } p) Add(s, p, hero.Passives[i].Level);
        for (var i = 0; i < BlessingSlots.SlotCount; i++)
            if (hero.Blessings[i].Def is { } b) Add(s, b, hero.Blessings[i].Level);
        var mods = world.Combat.Mods;
        for (var i = 0; i < mods.Length; i++) s[(StatKey)i] += mods[i];
        // 레벨 자동 성장(2026-12-03 육성 재설계 74.2): (레벨 − 1) × rules.level_up.per_level
        if (world.Defs.Rules.LevelUp is { PerLevel.Count: > 0 } levelUp && world.Combat.Level > 1)
            foreach (var (k, v) in levelUp.PerLevel) s[k] += v * (world.Combat.Level - 1);
        // 등불 버프(2026-11-21 — 켠 방 등불 영역 안·나간 뒤 잠깐, Lantern): 장비 상한 자르기 전에 더한다
        if (Lantern.ActiveBuff(world) is { } lampBuff)
            foreach (var (k, v) in lampBuff.Stats) s[k] += v;
        if (world.Defs.Rules.Equipment is { } equipment)
        {
            EquipStats.Add(s, hero.Equipment, world.Defs, equipment);
            EquipStats.Clamp(s, equipment);
        }

        var factor = 1f + s[StatKey.MaxHpPct];
        var max = Math.Max(1, DamageMath.Round(s[StatKey.MaxHp] * factor));
        if (hero.MaxHp > 0f && hero.MaxHpFactor > 0f && factor != hero.MaxHpFactor) hero.Hp *= factor / hero.MaxHpFactor;
        hero.MaxHpFactor = factor;
        hero.MaxHp = max;
        hero.Hp = MathF.Min(hero.Hp, max);
        HeroBlink.OnMaxChanged(hero, oldStamina, HeroBlink.MaxStamina(world));
        // 마나(2026-11-15 기력 방식): 처음 계산(방 시작)에는 가득, 그 뒤엔 최대를 넘지 않게
        var maxMana = MathF.Max(0f, s[StatKey.MaxMana]);
        if (!hero.ManaReady) { hero.Mana = maxMana; hero.ManaReady = maxMana > 0f; }
        else hero.Mana = MathF.Min(hero.Mana, maxMana);
        world.Combat.StatsDirty = false;
    }

    private static void Add(StatBlock s, PassiveDef def, int level)
    {
        if (level <= 0) return;
        if (def.Levels is { } levels)
        {
            // 레벨별 효과(6.20 ⑯): 앞 L 개의 합
            for (var i = 0; i < Math.Min(level, levels.Count); i++)
                foreach (var (k, v) in levels[i]) s[k] += v;
            return;
        }
        foreach (var (k, v) in def.PerLevel) s[k] += v * level;
    }

    /// <summary>최종 이동 속도 = move_speed × (1 + move_pct)(기획 4.1).</summary>
    public static float MoveSpeed(Hero hero) => hero.Stats[StatKey.MoveSpeed] * (1f + hero.Stats[StatKey.MovePct]);

    /// <summary>최종 획득 반경 = pickup_radius × (1 + pickup_pct).</summary>
    public static float PickupRadius(Hero hero) => hero.Stats[StatKey.PickupRadius] * (1f + hero.Stats[StatKey.PickupPct]);
}

/// <summary>
/// 물약 칸(v0.9.1 V9, 6.19 — v0.8 의 허리띠를 바꿈): 넣기·가득 판정·마시기(<see cref="Drink"/>)·서서히 회복 한 틱(<see cref="StepHeal"/>).
/// 저절로 마시기는 없앴다(사용자 결정 V9 — <c>Q</c> 로 원할 때). 칸 = <c>rules.hero.potions.Capacity(Hero.PotionSlotsLevel)</c>, 규칙이 없으면 0.
/// </summary>
public static class HeroPotions
{
    /// <summary>지금 칸 수(규칙이 없으면 0).</summary>
    public static int Capacity(World world) => world.Defs.Rules.Hero?.Potions?.Capacity(world.Hero.PotionSlotsLevel) ?? 0;

    /// <summary>물약 칸에 <paramref name="count"/> 개 넣는다. 칸을 넘는 만큼은 빠진다(마시지 않는다 — 기획 v0.9.1 11.4 "집는 순간").</summary>
    public static void Add(World world, int count)
    {
        var hero = world.Hero;
        hero.Potions = Math.Min(Capacity(world), hero.Potions + Math.Max(0, count));
    }

    /// <summary>물약 칸이 찼나(체력 물약 줍기 — 가득이면 안 집힘).</summary>
    public static bool Full(World world) => world.Hero.Potions >= Capacity(world);

    // 2026-11-15 마나·회복 물약: 마나 칸 = 체력 칸 수, 회복 칸 = rules.hero.potions.rejuv_slots
    public static int RejuvCapacity(World world) => world.Defs.Rules.Hero?.Potions?.RejuvSlots ?? 0;
    public static void AddMana(World world, int count) => world.Hero.ManaPotions = Math.Min(Capacity(world), world.Hero.ManaPotions + Math.Max(0, count));
    public static void AddRejuv(World world, int count) => world.Hero.RejuvPotions = Math.Min(RejuvCapacity(world), world.Hero.RejuvPotions + Math.Max(0, count));
    public static bool FullMana(World world) => world.Hero.ManaPotions >= Capacity(world);
    public static bool FullRejuv(World world) => world.Hero.RejuvPotions >= RejuvCapacity(world);

    /// <summary>
    /// 보상 물약 <paramref name="count"/> 병의 종류(2026-11-15 — 보물 상자): 병마다 <paramref name="rejuvChance"/> 확률로 회복 물약(회복 칸이 가득이면 아님),
    /// 아니면 체력·마나 물약 중 적게 가진 쪽(같으면 체력, 그쪽이 가득이면 다른 쪽, 둘 다 가득이면 체력). 앞의 병을 받은 셈으로 다음 병을 고른다. 난수는 방 <c>Drop</c>.
    /// </summary>
    public static PickupKind[] PickLacking(World world, int count, float rejuvChance)
    {
        var hero = world.Hero;
        var (heal, mana, rejuv, cap) = (hero.Potions, hero.ManaPotions, hero.RejuvPotions, Capacity(world));
        var kinds = new PickupKind[Math.Max(0, count)];
        for (var i = 0; i < kinds.Length; i++)
        {
            if (rejuvChance > 0f && world.Rng.Drop.Chance(rejuvChance) && rejuv < RejuvCapacity(world))
            {
                kinds[i] = PickupKind.RejuvPotionStack;
                rejuv++;
            }
            else if (mana < heal || heal >= cap && mana < cap)
            {
                kinds[i] = PickupKind.ManaPotionStack;
                mana++;
            }
            else
            {
                kinds[i] = PickupKind.PotionStack;
                heal = Math.Min(cap, heal + 1);
            }
        }
        return kinds;
    }

    /// <summary>보상 물약 한 병을 받는다. 그 칸이 가득이면 체력·마나 중 빈 쪽, 둘 다 가득이면 빠진다.</summary>
    public static void Take(World world, PickupKind kind)
    {
        if (kind == PickupKind.RejuvPotionStack && !FullRejuv(world)) AddRejuv(world, 1);
        else if (kind == PickupKind.ManaPotionStack ? !FullMana(world) : Full(world)) AddMana(world, 1);
        else Add(world, 1);
    }

    /// <summary><paramref name="kind"/> 한 병을 받을 자리가 있나(<see cref="Take"/>).</summary>
    public static bool CanTake(World world, PickupKind kind) =>
        kind == PickupKind.RejuvPotionStack && !FullRejuv(world) || !Full(world) || !FullMana(world);

    /// <summary>보상 물약 <paramref name="count"/> 병을 골라(<see cref="PickLacking"/>) 바로 받는다.</summary>
    public static void AddLacking(World world, int count, float rejuvChance)
    {
        foreach (var kind in PickLacking(world, count, rejuvChance)) Take(world, kind);
    }

    /// <summary>마셔도 되는 때(선택 대기 없음 ∧ 상인 창 닫힘 ∧ 규칙 있음).</summary>
    private static bool CanDrinkNow(World world) =>
        world.Defs.Rules.Hero?.Potions is not null && world.AwaitingChoice == ChoiceKind.None
        && !(world.Progression is { } p && (p.PendingLevelUps > 0 || p.PendingChests > 0 || p.PendingRewards > 0))
        && world.Room?.Shop is not { Open: true };

    private static float MaxMana(Hero hero) => MathF.Max(0f, hero.Stats[StatKey.MaxMana]);

    /// <summary>
    /// 마나 물약(2026-11-15 키 <c>F</c> — <c>CommandButtons.DrinkMana</c>): 마나 &lt; 최대 ∧ 마나 회복 중 아님이면 마나 물약 −1(없으면 회복 물약 −1 — "회복은 대신"),
    /// 최대 마나 × <c>mana_pct</c>(회복 물약이면 체력도 × <c>heal_pct</c>)를 체력 물약과 같은 시간에 걸쳐. 아니면 못 함.
    /// </summary>
    public static bool DrinkMana(World world)
    {
        var hero = world.Hero;
        if (!CanDrinkNow(world) || hero.ManaHeal.Active || hero.Mana >= MaxMana(hero) || hero.ManaPotions + hero.RejuvPotions <= 0)
        {
            Denied(world);
            return false;
        }
        if (hero.ManaPotions > 0) hero.ManaPotions--;
        else return Rejuv(world);
        StartMana(world);
        world.RunStats.PotionsDrunk++;
        world.Presentation.Cue(new CueEvent(world.Tick, CueKind.PotionDrink, hero.Pos, null));
        return true;
    }

    /// <summary>
    /// 회복 물약 키(2026-11-15 사용자 결정 "ASD 로 포션 단축키" — 사람 D, <c>CommandButtons.DrinkRejuv</c>): 회복 물약이 있고 체력·마나 중 하나라도 모자라며
    /// 그쪽이 차는 중이 아니면 한 병. 아니면 못 함.
    /// </summary>
    public static bool DrinkRejuv(World world)
    {
        var hero = world.Hero;
        var hpNeed = hero.Hp < hero.MaxHp && !hero.Heal.Active;
        var manaNeed = hero.Mana < MaxMana(hero) && !hero.ManaHeal.Active;
        if (!CanDrinkNow(world) || hero.RejuvPotions <= 0 || !(hpNeed || manaNeed))
        {
            Denied(world);
            return false;
        }
        return Rejuv(world);
    }

    /// <summary>회복 물약 한 병(D 키, 또는 체력 물약·마나 물약이 없을 때 대신): 체력·마나 둘 다 — 이미 차는 중인 쪽은 그대로 둠.</summary>
    private static bool Rejuv(World world)
    {
        var hero = world.Hero;
        hero.RejuvPotions--;
        if (!hero.Heal.Active && hero.Hp < hero.MaxHp) StartHeal(world);
        if (!hero.ManaHeal.Active && hero.Mana < MaxMana(hero)) StartMana(world);
        world.RunStats.PotionsDrunk++;
        world.Presentation.Cue(new CueEvent(world.Tick, CueKind.PotionDrink, hero.Pos, null));
        return true;
    }

    private static int DurationTicks(World world) =>
        (int)MathF.Round(world.Defs.Rules.Hero!.Potions!.Duration(world.Hero.PotionSpeedLevel) * World.TicksPerSecond, MidpointRounding.AwayFromZero);

    private static void StartHeal(World world) => world.Hero.Heal = HealOverTime.Start(world.Hero.MaxHp * world.Defs.Rules.Hero!.Potions!.HealPct, DurationTicks(world));

    private static void StartMana(World world) => world.Hero.ManaHeal = HealOverTime.Start(MaxMana(world.Hero) * world.Defs.Rules.Hero!.Potions!.ManaPct, DurationTicks(world));

    /// <summary>
    /// <c>CommandButtons.Drink</c> 를 받은 틱(<c>HeroControl</c> 차례): 선택 대기 없음 ∧ 상인 창 닫힘 ∧ 회복 중 아님 ∧ 물약 &gt; 0 ∧ 체력 &lt; 최대면
    /// 물약 −1, <c>Hero.Heal</c> = 최대 체력 × <c>heal_pct</c> 를 <c>round(durations[빠른 물약 단계] × 60)</c> 틱에 걸쳐, <c>RunStats.PotionsDrunk</c> +1, <c>CueKind.PotionDrink</c>.
    /// 아니면 <c>CueKind.PotionDenied</c>(물약 그대로). 신호 대상은 둘 다 null(자리 = 주인공). 상인 창이 열린 동안의 <c>Drink</c> 는 판 틱이 돌지 않으므로 <c>ShopInput</c> 이 거절한다.
    /// </summary>
    public static bool Drink(World world)
    {
        var hero = world.Hero;
        var rules = world.Defs.Rules.Hero?.Potions;
        var waiting = world.AwaitingChoice != ChoiceKind.None
            || world.Progression is { } p && (p.PendingLevelUps > 0 || p.PendingChests > 0 || p.PendingRewards > 0);
        // 2026-11-15: 체력 물약이 없으면 회복 물약을 대신(체력·마나 둘 다)
        if (rules is null || waiting || world.Room?.Shop is { Open: true } || hero.Heal.Active || hero.Potions + hero.RejuvPotions <= 0 || hero.Hp >= hero.MaxHp)
        {
            Denied(world);
            return false;
        }
        if (hero.Potions <= 0) return Rejuv(world);
        hero.Potions--;
        var ticks = (int)MathF.Round(rules.Duration(hero.PotionSpeedLevel) * World.TicksPerSecond, MidpointRounding.AwayFromZero);
        hero.Heal = HealOverTime.Start(hero.MaxHp * rules.HealPct, ticks);
        world.RunStats.PotionsDrunk++;
        world.Presentation.Cue(new CueEvent(world.Tick, CueKind.PotionDrink, hero.Pos, null));
        return true;
    }

    /// <summary>못 마심 신호(<c>CueKind.PotionDenied</c>, 대상 null).</summary>
    public static void Denied(World world) => world.Presentation.Cue(new CueEvent(world.Tick, CueKind.PotionDenied, world.Hero.Pos, null));

    /// <summary>서서히 회복 한 틱(<c>HeroControl</c> 차례 — 판 틱이 돌 때만이라 창·넘김 동안은 같이 멈춘다). 최대 체력에서 자른다. 피해로 끊기지 않는다.</summary>
    public static void StepHeal(World world)
    {
        var hero = world.Hero;
        if (hero.ManaHeal.Active)
        {
            var (mana, nextMana) = hero.ManaHeal.Step();
            hero.ManaHeal = nextMana;
            hero.Mana = MathF.Min(MaxMana(hero), hero.Mana + mana);
        }
        if (!hero.Heal.Active) return;
        var (amount, next) = hero.Heal.Step();
        hero.Heal = next;
        world.ApplyHealing(MathF.Min(hero.MaxHp, hero.Hp + amount));
    }
}
