using System.Globalization;
using DiabloDefenceRemastered.Core.Sim.Combat;
using DiabloDefenceRemastered.Core.Sim.Heroes;
using DiabloDefenceRemastered.Core.Sim.Weapons;

namespace DiabloDefenceRemastered.Core.Sim.Progression;

/// <summary>후보 카드 하나(뽑기 전). <paramref name="Weight"/> = 가중.</summary>
internal readonly record struct Candidate(CardKind Kind, string Id, float Weight);

/// <summary>
/// 빌드 한 곳(기획 4.4·7·11.4): 칸 찾기·후보 거르기(<c>classes</c>·<c>requires</c>·특성·축복·진화 결과 무기)·카드 만들기·카드 적용·<c>단련</c>·진화.
/// 모든 판단은 열린 칸(<c>Hero.WeaponSlotsOpen</c>·<c>PassiveSlotsOpen</c>) 안에서 한다.
/// </summary>
internal static class Build
{
    // ── 칸 ───────────────────────────────────────────────────────

    // 2026-11-15 사용자 결정 "액티브 4개, 패시브 4개만", "자동 무기 = 패시브 칸", "꽉 차면 교체":
    // 2026-11-29 사용자 "자동스킬 없애고": 스킬 줄 = 키 주문(칸 수 WeaponSlotsOpen, 상한 4 — Q W E R). 패시브 줄 = 패시브(칸 수 PassiveSlotsOpen). 그릇 자리는 섞여 있고 줄은 센다.

    /// <summary>스킬 줄 칸 수(키 Q W E R 상한).</summary>
    public static int ActiveCap(Hero hero) => Math.Clamp(hero.WeaponSlotsOpen, 0, WeaponSlots.ActiveSlots);

    /// <summary>스킬 줄에 든 키 주문 수(방어 칸의 방패는 세지 않음).</summary>
    public static int SkillCount(Hero hero)
    {
        var n = 0;
        for (var i = 0; i < WeaponSlots.GuardSlot; i++) if (!hero.Weapons[i].IsEmpty) n++;
        return n;
    }

    /// <summary>패시브 줄에 든 수.</summary>
    public static int PassiveRowCount(Hero hero)
    {
        var n = 0;
        for (var i = 0; i < PassiveSlots.SlotCount; i++) if (!hero.Passives[i].IsEmpty) n++;
        return n;
    }

    /// <summary>새 무기를 넣으려면 교체해야 하나(스킬 줄이 꽉 참).</summary>
    public static bool RowFull(Hero hero) => SkillCount(hero) >= ActiveCap(hero);

    /// <summary>새 패시브가 들어갈 패시브 줄이 꽉 찼나.</summary>
    public static bool PassiveRowFull(Hero hero) => PassiveRowCount(hero) >= hero.PassiveSlotsOpen;

    /// <summary>
    /// 새 무기를 둘 그릇 자리: 마지막 스킬 뒤의 첫 빈자리(키 순서 Q·W·E·R 이 그릇 순서라 앞 빈자리에 넣으면 키가 밀림), 없으면 첫 빈자리.
    /// 줄이 꽉 찼으면 −1(교체 — <see cref="Apply"/> 의 <c>replace</c>).
    /// </summary>
    public static int FirstEmptyWeapon(Hero hero, WeaponDef w)
    {
        if (w.Guard) return WeaponSlots.GuardSlot;
        if (RowFull(hero)) return -1;
        var from = 0;
        for (var i = 0; i < WeaponSlots.GuardSlot; i++) if (!hero.Weapons[i].IsEmpty) from = i + 1;
        for (var i = from; i < WeaponSlots.GuardSlot; i++) if (hero.Weapons[i].IsEmpty) return i;
        for (var i = 0; i < from; i++) if (hero.Weapons[i].IsEmpty) return i;
        return -1;
    }

    public static int FirstEmptyPassive(Hero hero)
    {
        if (PassiveRowFull(hero)) return -1;
        for (var i = 0; i < PassiveSlots.SlotCount; i++)
            if (hero.Passives[i].IsEmpty) return i;
        return -1;
    }

    /// <summary>방패를 새로 끼울 때의 레벨 — 지금 방패의 레벨을 잇는다. 1레벨로 돌아가면 다른 방패를 써 볼 수가 없다.</summary>
    private static int GuardLevel(Hero hero, WeaponDef w) => Math.Clamp(hero.Weapons[WeaponSlots.GuardSlot].Level, 1, Math.Max(1, w.MaxLevel));

    public static int WeaponSlotOf(Hero hero, string id)
    {
        for (var i = 0; i < WeaponSlots.SlotCount; i++)
            if (hero.Weapons[i].Def?.Id == id) return i;
        return -1;
    }

    public static int PassiveSlotOf(Hero hero, string id)
    {
        for (var i = 0; i < PassiveSlots.SlotCount; i++)
            if (hero.Passives[i].Def?.Id == id) return i;
        return -1;
    }

    // 바람은 육성에서만 잠시 제외한다. 기존 보유 주문·패시브와 개발 명령은 그대로 둔다.
    public static bool InProgression(Element? element) => element != Element.Wind;

    public static bool CanAdjustLevel(in WeaponSlot s) => NonEvolved(s) && InProgression(s.Def!.Element);

    public static bool Upgradable(in WeaponSlot s) => CanAdjustLevel(s) && s.Level < s.Def!.MaxLevel;

    public static bool NonEvolved(in WeaponSlot s) => s.Def is { BaseWeapon: null } && !s.Evolved;

    // ── 거르기 ───────────────────────────────────────────────────

    /// <summary>고를 수 있는 새 무기(진화 결과·패턴 없는 무기 제외, <c>classes</c>·<c>requires ⊆ 스테이지 ∪ 직업</c> — 6.8·6.17).</summary>
    public static bool Selectable(World world, WeaponDef w) =>
        w.Offered && InProgression(w.Element) && w.BaseWeapon is null && w.MaxLevel >= 1 && FirePatterns.TryGet(w.Pattern, out _) && ClassOk(world, w.Classes) && RequiresOk(world, w.Requires);

    /// <summary>레벨업·상자·<c>--passives</c> 후보 패시브(특성·축복 제외, <c>classes</c>).</summary>
    public static bool Selectable(World world, PassiveDef p) => InProgression(p.Element) && !p.Trait && !p.Blessing && p.MaxLevel >= 1 && ClassOk(world, p.Classes);

    public static bool ClassOk<T>(World world, IReadOnlyList<DefRef<T>> classes) where T : class, IDef
    {
        if (classes.Count == 0) return true;
        var id = world.HeroClass?.Id;
        foreach (var c in classes)
            if (c.Id == id) return true;
        return false;
    }

    private static bool RequiresOk(World world, IReadOnlyList<ContentBundle> requires)
    {
        foreach (var r in requires)
        {
            var ok = false;
            if (world.Stage is { } st) foreach (var x in st.Requires) ok |= x == r;
            if (world.HeroClass is { } hc) foreach (var x in hc.Requires) ok |= x == r;
            if (!ok) return false;
        }
        return true;
    }

    // ── 후보 ─────────────────────────────────────────────────────

    /// <summary>레벨업 후보(가중: 가진 무기·패시브 강화, 칸이 남으면 새 무기·패시브).</summary>
    public static List<Candidate> LevelUpCandidates(World world, LevelUpWeightsDef w)
    {
        var list = new List<Candidate>();
        WeaponCandidates(world, list, w.OwnedWeapon, w.NewWeapon);
        PassiveCandidates(world, list, w.OwnedPassive, w.NewPassive);
        return list;
    }

    /// <summary>패시브 카드 후보(레벨업 예전 방식·마법서 공통 — 2026-11-15 마법서도 패시브를 줌).</summary>
    public static void PassiveCandidates(World world, List<Candidate> list, float owned, float fresh)
    {
        var hero = world.Hero;
        for (var i = 0; i < PassiveSlots.SlotCount; i++)
            if (owned > 0f && Upgradable(hero.Passives[i])) list.Add(new Candidate(CardKind.PassiveUpgrade, hero.Passives[i].Def!.Id, owned));
        // 줄이 꽉 차도 낸다 — 고르면 교체(2026-11-15 "꽉 차면 교체"). 줄 칸이 0 이면 넣을 데가 없어 안 냄.
        // 2026-11-18 육성 개편 1단계: offer: false(능력치형 패시브 — 레벨업 능력치 카드와 같은 키)는 새 후보에서 뺌
        if (fresh > 0f && hero.PassiveSlotsOpen > 0)
            foreach (var p in world.Defs.Passives.All)
                if (p.Offer && Selectable(world, p) && PassiveSlotOf(hero, p.Id) < 0 && (!p.MetaLocked || MetaProgress.Unlocked(world, p.Id))) list.Add(new Candidate(CardKind.NewPassive, p.Id, fresh));
    }

    /// <summary>능력치 카드 후보(<c>rules.level_up.stat_cards</c> — 가중 <c>weight</c>).</summary>
    public static List<Candidate> StatCandidates(World world)
    {
        var list = new List<Candidate>();
        if (world.Defs.Rules.LevelUp is { } rules)
            foreach (var s in rules.StatCards)
            {
                // 쿨다운만 줄이는 카드는 평상시 상한에 닿으면 제외한다. 일시적인 마력 폭주는 무시한다.
                if (s.Heal == 0 && s.Stats.Count == 1 && s.Stats.ContainsKey(StatKey.CooldownPct)
                    && world.Hero.Stats[StatKey.CooldownPct] >= DamageMath.CooldownCap - 1e-6f) continue;
                list.Add(new Candidate(CardKind.Filler, s.Id, s.Weight));
            }
        return list;
    }

    /// <summary>
    /// 지금 새로 얻을 수 있는 가장 높은 서클(2026-11-17 — <c>rules.rooms.circle_from</c>): 액트 1 은 지금 방 번호로 연 서클까지, 액트 2 부터·방 밖(시험·개발 실행)·규칙 없음은 제한 없음.
    /// 이미 가진 무기의 강화는 거르지 않는다.
    /// </summary>
    public static int CircleCap(World world) =>
        world.Room is { } room && world.Defs.Rules.Rooms?.CircleFrom is { } from ? CircleCap(from, room.Plan.Act, room.Plan.Number) : int.MaxValue;

    /// <summary><see cref="CircleCap(World)"/> 의 계산(<paramref name="from"/> = <c>circle_from</c>, 액트·방 번호 1부터).</summary>
    public static int CircleCap(IReadOnlyList<int> from, int act, int number)
    {
        if (from.Count == 0 || act > 1) return int.MaxValue;
        var cap = 0;
        for (var i = 0; i < from.Count; i++)
            if (number >= from[i]) cap = i + 1;
        return cap;
    }

    /// <summary>방패 카드의 가중 배율 — 방어 칸은 하나뿐이라 주문 카드보다 드물게 나온다(2026-12-24).</summary>
    public const float GuardWeight = 0.6f;

    /// <summary>
    /// 무기 카드 후보(마법서·레벨업 공통). <paramref name="circleCap"/> = 새 주문 서클 상한(null 이면 지금 방 — <see cref="CircleCap(World)"/>).
    /// 가진 방패의 강화와 다른 방패(고르면 방어 칸을 바꿈 — 레벨 유지)도 <see cref="GuardWeight"/> 로 섞는다.
    /// </summary>
    public static void WeaponCandidates(World world, List<Candidate> list, float owned, float fresh, int? circleCap = null)
    {
        var hero = world.Hero;
        for (var i = 0; i < WeaponSlots.SlotCount; i++)
            if (Upgradable(hero.Weapons[i])) list.Add(new Candidate(CardKind.WeaponUpgrade, hero.Weapons[i].Def!.Id, i == WeaponSlots.GuardSlot ? owned * GuardWeight : owned));
        // 줄이 꽉 차도 낸다 — 고르면 교체(2026-11-15). 그 줄 칸이 0 이면 안 냄
        var cap = circleCap ?? CircleCap(world);
        foreach (var w in world.Defs.Weapons.All)
            if (Selectable(world, w) && w.Circle <= cap && MetaProgress.SpellOpen(world, w) && WeaponSlotOf(hero, w.Id) < 0 && (!w.MetaLocked || MetaProgress.Unlocked(world, w.Id))
                && (w.Guard || ActiveCap(hero) > 0))
                list.Add(new Candidate(CardKind.NewWeapon, w.Id, w.Guard ? fresh * GuardWeight : fresh));
    }

    // ── 교체(2026-11-15 "꽉 차면 교체") ─────────────────────────────

    /// <summary>카드 <paramref name="card"/> 를 받으려면 버릴 칸을 골라야 하나(새 무기·패시브이고 그 줄이 꽉 참).</summary>
    public static bool NeedsReplace(World world, LevelUpCard card) => card.Kind switch
    {
        CardKind.NewWeapon => world.Defs.Weapons.TryGet(card.Id, out var w) && !w.Guard && RowFull(world.Hero),   // 방패는 묻지 않고 바꾼다(레벨이 그대로라 잃는 것이 없음)
        CardKind.NewPassive => PassiveRowFull(world.Hero),
        _ => false,
    };

    /// <summary>
    /// 카드가 들어갈 줄에서 버릴 수 있는 칸. 새 무기 = 스킬 줄 아무 칸.
    /// 새 패시브 = 패시브 줄. 그릇 순서.
    /// </summary>
    public static List<ReplaceTarget> ReplaceTargets(World world, LevelUpCard card)
    {
        var hero = world.Hero;
        var list = new List<ReplaceTarget>();
        if (card.Kind == CardKind.NewWeapon && world.Defs.Weapons.TryGet(card.Id, out _))
        {
            for (var i = 0; i < WeaponSlots.GuardSlot; i++)
                if (!hero.Weapons[i].IsEmpty) list.Add(new ReplaceTarget(false, i));
            return list;
        }
        for (var i = 0; i < PassiveSlots.SlotCount; i++)
            if (!hero.Passives[i].IsEmpty) list.Add(new ReplaceTarget(true, i));
        return list;
    }

    /// <summary>교체 기본값(자동 조작·교체 칸을 안 준 호출): 그 줄에서 레벨이 가장 낮은 칸, 같으면 앞의 것.</summary>
    public static ReplaceTarget? DefaultReplace(World world, LevelUpCard card)
    {
        ReplaceTarget? best = null;
        var bestLevel = int.MaxValue;
        foreach (var t in ReplaceTargets(world, card))
        {
            var lv = t.Passive ? world.Hero.Passives[t.Slot].Level : world.Hero.Weapons[t.Slot].Level;
            if (lv < bestLevel) (best, bestLevel) = (t, lv);
        }
        return best;
    }

    /// <summary>칸 하나를 비운다(교체). 그 무기가 시전 중이면 끊고, 그 칸의 투사체(회전 구체 등)·장판은 지운다.</summary>
    private static void Discard(World world, ReplaceTarget t)
    {
        var hero = world.Hero;
        if (t.Passive)
        {
            hero.Passives[t.Slot] = default;
            return;
        }
        if (hero.SpellCastSlot == t.Slot) WeaponsSystem.CancelCast(hero);
        hero.Weapons[t.Slot] = new WeaponSlot { MaxedAtTick = -1 };
        var shots = world.Projectiles.Items;
        for (var i = 0; i < shots.Length; i++)
            if (!shots[i].Removed && shots[i].Faction == Faction.Hero && shots[i].WeaponSlot == t.Slot) world.Projectiles.RemoveAt(i);
        var pools = world.Hazards.Items;
        for (var i = 0; i < pools.Length; i++)
            if (!pools[i].Removed && pools[i].Faction == Faction.Hero && pools[i].WeaponSlot == t.Slot) world.Hazards.RemoveAt(i);
    }

    /// <summary>가중 비복원 뽑기 <paramref name="count"/> 장(가중 0 이하는 빠짐). 순서 = 뽑힌 순서.</summary>
    public static List<Candidate> Draw(RandomStream rng, List<Candidate> pool, int count)
    {
        var picked = new List<Candidate>(count);
        var left = new List<Candidate>(pool.Count);
        foreach (var c in pool) if (c.Weight > 0f) left.Add(c);
        while (picked.Count < count && left.Count > 0)
        {
            var total = 0f;
            foreach (var c in left) total += c.Weight;
            var r = rng.NextFloat() * total;
            var k = 0;
            for (; k < left.Count - 1; k++)
            {
                r -= left[k].Weight;
                if (r < 0f) break;
            }
            picked.Add(left[k]);
            left.RemoveAt(k);
        }
        return picked;
    }

    // ── 카드 ─────────────────────────────────────────────────────

    public static LevelUpCard Card(World world, in Candidate c, int levels = 1)
    {
        var defs = world.Defs;
        var hero = world.Hero;
        switch (c.Kind)
        {
            case CardKind.NewWeapon:
            case CardKind.WeaponUpgrade:
            {
                var w = defs.Weapons.Get(c.Id);
                var slot = WeaponSlotOf(hero, c.Id);
                var from = slot >= 0 ? hero.Weapons[slot].Level : 0;
                var to = w.Guard && slot < 0 ? GuardLevel(hero, w) : Math.Min(w.MaxLevel, from + levels);
                return new LevelUpCard(c.Kind, w.Id, w.Name, w.Icon, from, to, WeaponLines(world, w, from, to));
            }
            case CardKind.NewPassive:
            case CardKind.PassiveUpgrade:
            {
                var p = defs.Passives.Get(c.Id);
                var slot = PassiveSlotOf(hero, c.Id);
                var from = slot >= 0 ? hero.Passives[slot].Level : 0;
                return new LevelUpCard(c.Kind, p.Id, p.Name, p.Icon, from, from + 1, PassiveLines(world, p, from));
            }
            default:
            {
                var f = Filler(world, c.Id)!;
                return new LevelUpCard(CardKind.Filler, f.Id, f.Name, f.Icon, 0, 0, FillerLines(world, f));
            }
        }
    }

    /// <summary>여러 레벨이 쌓여도 이번 선택 창의 레벨로 계산한다. 일반 카드 수치를 먼저 확정해 희귀 효과가 정확히 그 배수가 되게 한다.</summary>
    public static LevelUpCard StatCard(World world, in Candidate c, int forLevel, float mul)
    {
        var f = Filler(world, c.Id)!;
        var scale = world.Defs.Rules.LevelUp!.StatCardScale(forLevel);
        if (scale < 1f)
        {
            // 최대치·거리·즉시 회복은 정수, 비율은 0.1%p, 방어와 초당 마나 회복은 소수 둘째 자리까지 누적한다.
            float Scaled(StatKey key, float value) => MathF.Round(value * scale, key switch
            {
                StatKey.MaxHp or StatKey.MaxMana or StatKey.BlinkCharges or StatKey.BlinkDistance => 0,
                StatKey.Armor or StatKey.ManaRegen => 2,
                _ => 3,
            }, MidpointRounding.AwayFromZero);

            f = f with
            {
                Heal = Scaled(StatKey.MaxHp, f.Heal),
                Stats = f.Stats.ToDictionary(kv => kv.Key, kv => Scaled(kv.Key, kv.Value)),
            };
        }
        return new LevelUpCard(CardKind.Filler, f.Id, f.Name, f.Icon, 0, 0, FillerLines(world, f, mul), mul) { StatBonus = f };
    }

    /// <summary>원소 이름(카드 — 2026-11-18).</summary>
    public static string ElementName(Element e) => e switch { Element.Fire => "화염", Element.Lightning => "번개", Element.Cold => "냉기", Element.Poison => "독", Element.Wind => "바람", _ => "비전" };

    /// <summary>카드 문구 "피해 14 → 18"(레벨 표 두 행을 <c>stat_labels</c> 로, 바뀐 키만, 최대 두 줄 — 6.10).</summary>
    internal static IReadOnlyList<string> WeaponLines(World world, WeaponDef w, int from, int to)
    {
        var labels = world.Defs.Rules.LevelUp?.StatLabels;
        // 새 무기 카드: 서클·대가 한 줄(2026-11-17 서클 — 고를 때 높은 서클의 마나를 보고 견주게) + 1레벨 피해·쿨(2026-11-28 UI 리뷰 — 새 주문 카드에 무엇을 하는지 수치가 없었다).
        // 수치는 HUD 스킬 설명과 같은 실제 값(WeaponStats.Resolve — 지금 능력치 반영)
        if (from <= 0 && w.Guard)
        {
            var held = world.Hero.Weapons[WeaponSlots.GuardSlot].Def;
            var guard = new List<string>(4) { held is null ? $"방어 [C] · {ElementName(w.Element)}" : $"방어 [C] · {held.Name} 대신 · Lv {to} 유지" };
            foreach (var (key, column) in w.Levels)
                if (guard.Count < 4 && labels is not null && labels.TryGetValue(key, out var gl) && to - 1 < column.Length) guard.Add($"{gl.Label} {Num(column[to - 1], gl)}");
            return guard;
        }
        if (from <= 0)
        {
            var meta = $"서클 {w.Circle} · {ElementName(w.Element)} · 마나 {WeaponStats.ManaCost(w, world.Hero.Stats).ToString("0.#", CultureInfo.InvariantCulture)}";
            var stats = WeaponStats.Resolve(w, 1, world.Hero.Stats, FirePatterns.Of(w));
            var first = new List<string>(3) { meta };
            if (stats.Damage > 0f)
            {
                var key = w.Levels.ContainsKey("tick_damage") ? "tick_damage" : "damage";
                var dmg = labels is not null && labels.TryGetValue(key, out var dl) ? $"{dl.Label} {Num(stats.Damage, dl)}" : $"피해 {Num(stats.Damage, null)}";
                first.Add(stats.Channel ? $"{dmg} · 초당 마나 {stats.ManaPerSec:0.#}"
                    : stats.Count > 1 ? string.Create(CultureInfo.InvariantCulture, $"{dmg} × {stats.Count}발") : dmg);
            }
            if (stats.HasCooldown && stats.Cooldown > 0f)
                first.Add(labels is not null && labels.TryGetValue("cooldown", out var cl) ? $"{cl.Label} {Num(stats.Cooldown, cl)}" : $"쿨다운 {Num(stats.Cooldown, null)}초");
            return first;
        }
        if (labels is null) return [];
        var lines = new List<string>(2);
        foreach (var (key, column) in w.Levels)
        {
            if (lines.Count == 2) break;
            if (!labels.TryGetValue(key, out var label) || to - 1 >= column.Length) continue;
            var a = column[from - 1];
            var b = column[to - 1];
            if (a == b) continue;
            lines.Add($"{label.Label} {Num(a, label)} → {Num(b, label)}");
        }
        return lines;
    }

    /// <summary>패시브 카드 줄: <c>per_level</c> 의 키마다 "라벨 +값", <c>levels</c> 가 있으면(6.20 ⑯) <b>다음 레벨</b>(<paramref name="from"/> + 1)의 항목. 최대 두 줄.</summary>
    private static IReadOnlyList<string> PassiveLines(World world, PassiveDef p, int from)
    {
        var labels = world.Defs.Rules.LevelUp?.StatLabels;
        var lines = new List<string>(3);
        if (p.Desc is { Length: > 0 } desc) lines.Add(desc);   // 발동 조건(2026-11-15)
        var max = lines.Count + 2;
        var entries = p.Levels is { } levels ? from >= 0 && from < levels.Count ? levels[from] : null : p.PerLevel;
        if (entries is null) return lines;
        foreach (var (key, v) in entries)
        {
            if (lines.Count == max) break;
            var name = StatKeys.JsonName(key);
            if (labels is null || !labels.TryGetValue(name, out var label)) continue;
            lines.Add(Line(label, v));
        }
        return lines;
    }

    private static IReadOnlyList<string> FillerLines(World world, FillerCardDef f, float mul = 1f)
    {
        var lines = new List<string>(2);
        if (f.Heal > 0f) lines.Add($"즉시 회복 {Num(f.Heal * mul, null)}");   // 2026-12-04 문구 정리: "체력 +25" 가 최대 체력 줄과 헷갈려
        var labels = world.Defs.Rules.LevelUp?.StatLabels;
        foreach (var (key, v) in f.Stats)
            if (labels is not null && labels.TryGetValue(StatKeys.JsonName(key), out var label)) lines.Add(Line(label, v * mul));
        return lines;
    }

    internal static string Num(float? v, StatLabelDef? label)
    {
        if (v is null) return "∞";
        var x = v.Value;
        if (label?.Format == StatFormat.Pct) return (x * 100f).ToString("0.#", CultureInfo.InvariantCulture) + "%";
        return x.ToString("0.##", CultureInfo.InvariantCulture) + (label?.Unit ?? "");
    }

    internal static string Signed(float v, StatLabelDef label) => (v >= 0 ? "+" : "") + Num(v, label);

    /// <summary>
    /// 능력치 한 줄 "라벨 +값". 음수이고 <see cref="StatLabelDef.Negative"/> 가 있으면 그 라벨로 부호를 뒤집는다
    /// (2026-12-04 문구 정리 — 저주 등불 <c>쿨다운 감소 -20%</c> 대신 <c>쿨다운 증가 +20%</c>).
    /// </summary>
    public static string Line(StatLabelDef label, float v) =>
        v < 0f && label.Negative is { Length: > 0 } neg ? $"{neg} {Signed(-v, label)}" : $"{label.Label} {Signed(v, label)}";

    public static FillerCardDef? Filler(World world, string? id)
    {
        if (id is null || world.Defs.Rules.LevelUp is not { } rules) return null;
        foreach (var f in rules.Fillers)
            if (f.Id == id) return f;
        foreach (var f in rules.StatCards)
            if (f.Id == id) return f;
        return null;
    }

    // ── 적용 ─────────────────────────────────────────────────────

    /// <summary>
    /// 카드 하나 적용(레벨업·마법서·성소 창 공통). <paramref name="levels"/> = 올릴 레벨(매혹의 성소 +2).
    /// 새 무기·패시브의 줄이 꽉 찼으면 <paramref name="replace"/> 칸을 버리고 받는다(그 줄 칸이 아니거나 없으면 <see cref="DefaultReplace"/>).
    /// 키 주문끼리 바꾸면 버린 자리에 넣어 키(Q·W·E·R)가 그대로다.
    /// </summary>
    public static void Apply(World world, LevelUpCard card, int levels = 1, ReplaceTarget? replace = null)
    {
        var hero = world.Hero;
        if (NeedsReplace(world, card))
        {
            var targets = ReplaceTargets(world, card);
            var t = replace is { } r && targets.Contains(r) ? r : DefaultReplace(world, card);
            if (t is not { } drop) return;
            Discard(world, drop);
            if (card.Kind == CardKind.NewWeapon && !drop.Passive)
            {
                var def = world.Defs.Weapons.Get(card.Id);
                hero.Weapons[drop.Slot] = new WeaponSlot { Def = def, Level = 1, AcquiredTick = world.Tick, MaxedAtTick = def.MaxLevel <= 1 ? MaxedStamp(world) : -1 };
                world.Combat.StatsDirty = true;
                HeroStats.Recompute(world);
                return;
            }
        }
        switch (card.Kind)
        {
            case CardKind.NewWeapon:
            {
                var def = world.Defs.Weapons.Get(card.Id);
                var i = FirstEmptyWeapon(hero, def);
                if (i < 0) return;
                var level = def.Guard ? GuardLevel(hero, def) : 1;
                if (def.Guard && !hero.Weapons[i].IsEmpty) Discard(world, new ReplaceTarget(false, i));
                hero.Weapons[i] = new WeaponSlot { Def = def, Level = level, AcquiredTick = world.Tick, MaxedAtTick = def.MaxLevel <= level ? MaxedStamp(world) : -1 };
                break;
            }
            case CardKind.WeaponUpgrade:
            {
                var i = WeaponSlotOf(hero, card.Id);
                if (i >= 0) AddWeaponLevels(world, i, levels);
                break;
            }
            case CardKind.NewPassive:
            {
                var i = FirstEmptyPassive(hero);
                if (i < 0) return;
                var def = world.Defs.Passives.Get(card.Id);
                hero.Passives[i] = new PassiveSlot { Def = def, Level = 1, AcquiredTick = world.Tick };
                HeroStats.Recompute(world);
                if (def.OnAcquire is { } on)
                {
                    world.ApplyHealing(MathF.Min(hero.MaxHp, hero.Hp + on.Heal));
                    Wallet.Earn(world, on.Gold);
                }
                break;
            }
            case CardKind.PassiveUpgrade:
            {
                var i = PassiveSlotOf(hero, card.Id);
                if (i >= 0 && hero.Passives[i].Def is { } p) hero.Passives[i].Level = Math.Min(p.MaxLevel, hero.Passives[i].Level + 1);
                break;
            }
            case CardKind.Filler:
                ApplyFiller(world, card.StatBonus ?? Filler(world, card.Id), card.Mul);
                return;
        }
        world.Combat.StatsDirty = true;
        HeroStats.Recompute(world);
    }

    /// <summary>
    /// 만렙이 된 순간의 <c>MaxedAtTick</c> = <c>Tick + CombatState.MaxedBase</c>(v0.9 — 짐에서 푼 만렙 순번 0..MaxedBase−1 보다 늘 뒤라, 새 방 첫 틱에 만렙이 된 무기가
    /// 앞 방에서 먼저 만렙이 된 무기보다 앞서지 않는다. 첫 방은 밑 0 = 틱 그대로).
    /// </summary>
    public static int MaxedStamp(World world) => world.Tick + world.Combat.MaxedBase;

    /// <summary>무기 칸 레벨 ± (1..max). 만렙이 되면 <c>MaxedAtTick</c>(<see cref="MaxedStamp"/>), 만렙 아래로 내려가면 −1.</summary>
    public static void AddWeaponLevels(World world, int slot, int delta)
    {
        ref var s = ref world.Hero.Weapons[slot];
        if (s.Def is not { } def || !NonEvolved(s)) return;
        var was = s.Level;
        s.Level = Math.Clamp(s.Level + delta, 1, def.MaxLevel);
        if (s.Level == def.MaxLevel && was < def.MaxLevel) s.MaxedAtTick = MaxedStamp(world);
        else if (s.Level < def.MaxLevel) s.MaxedAtTick = -1;
    }

    /// <summary>패시브 칸이 아직 오를 수 있음(있고 만렙 아님).</summary>
    public static bool Upgradable(in PassiveSlot s) => s.Def is { } p && InProgression(p.Element) && s.Level < p.MaxLevel;

    /// <summary>패시브 칸 레벨 ± (1..max).</summary>
    public static void AddPassiveLevels(World world, int slot, int delta)
    {
        ref var s = ref world.Hero.Passives[slot];
        if (s.Def is not { } def) return;
        s.Level = Math.Clamp(s.Level + delta, 1, def.MaxLevel);
    }

    /// <summary>
    /// 보물 상자 꾸러미가 올릴 칸 부호(<c>Pickup.RewardChosen</c>): 0..<see cref="WeaponSlots.SlotCount"/>−1 = 무기 칸, 그 뒤 = 패시브 칸(<see cref="BundlePassiveBase"/> + i,
    /// 2026-11-17 사용자 결정 "상자 +1레벨에 패시브도"), −1 = 올릴 것 없음(<c>단련</c>). 정수 하나라 저장 형식은 그대로다.
    /// </summary>
    public const int BundlePassiveBase = WeaponSlots.SlotCount;

    /// <summary>채움 카드(체력·판 끝까지 능력치 — 짐 <c>Mods</c>). <paramref name="mul"/> = 희귀 카드 배율(2026-12-03).</summary>
    public static void ApplyFiller(World world, FillerCardDef? f, float mul = 1f)
    {
        if (f is null) return;
        foreach (var (k, v) in f.Stats) world.Combat.Mods[(int)k] += v * mul;
        HeroStats.Recompute(world);
        world.ApplyHealing(MathF.Min(world.Hero.MaxHp, world.Hero.Hp + f.Heal * mul));
    }

    /// <summary><c>단련</c>(<c>rules.level_up.temper</c>) — 강화할 것이 없을 때의 공통 대체(기획 4.4).</summary>
    public static FillerCardDef? Temper(World world)
    {
        var f = Filler(world, world.Defs.Rules.LevelUp?.Temper);
        ApplyFiller(world, f);
        return f;
    }

    // ── 진화 ─────────────────────────────────────────────────────

    /// <summary>진화할 수 있는 것: 만렙 무기 + 짝 패시브(있으면), "먼저 만렙이 된 무기"(<c>MaxedAtTick</c> 작은 것, 같으면 칸 번호) 먼저.</summary>
    public static (int Slot, EvolutionDef Evo)? FindEvolution(World world)
    {
        var hero = world.Hero;
        (int Slot, EvolutionDef Evo)? best = null;
        var bestTick = int.MaxValue;
        foreach (var evo in world.Defs.Evolutions.All)
        {
            if (!ClassOk(world, evo.Classes)) continue;
            var ws = WeaponSlotOf(hero, evo.Weapon.Id);
            if (ws < 0) continue;
            ref var s = ref hero.Weapons[ws];
            if (!NonEvolved(s) || s.Level < s.Def!.MaxLevel || PassiveSlotOf(hero, evo.Passive.Id) < 0) continue;
            var t = s.MaxedAtTick < 0 ? int.MaxValue - 1 : s.MaxedAtTick;
            if (t < bestTick || (t == bestTick && best is { } b && ws < b.Slot)) { bestTick = t; best = (ws, evo); }
        }
        return best;
    }

    public static void Evolve(World world, int slot, EvolutionDef evo)
    {
        ref var s = ref world.Hero.Weapons[slot];
        s = new WeaponSlot { Def = evo.Result.Def, Level = s.Level, Evolved = true, AcquiredTick = s.AcquiredTick, MaxedAtTick = s.MaxedAtTick };
        world.Combat.StatsDirty = true;
    }

    // ── 남은 칸 레벨 ─────────────────────────────────────────────

    /// <summary>빌드에 남은 칸 레벨(v0.8 <c>picks_left</c>): 열린 칸마다 (최대 − 지금), 빈 칸은 그 종류 최대 레벨(고를 수 있는 정의 중 가장 큰 값).</summary>
    public static int PicksLeft(World world)
    {
        var hero = world.Hero;
        var maxW = 0;
        foreach (var w in world.Defs.Weapons.All) if (Selectable(world, w)) maxW = Math.Max(maxW, w.MaxLevel);
        var maxP = 0;
        foreach (var p in world.Defs.Passives.All) if (Selectable(world, p)) maxP = Math.Max(maxP, p.MaxLevel);
        // 2026-11-15 줄 단위: 가진 것은 (최대 − 지금), 빈 칸은 스킬 줄 = 무기 최대, 패시브 줄 = 패시브 최대
        var left = 0;
        for (var i = 0; i < WeaponSlots.SlotCount; i++)
        {
            ref var s = ref hero.Weapons[i];
            if (Upgradable(s)) left += s.Def!.MaxLevel - s.Level;
        }
        for (var i = 0; i < PassiveSlots.SlotCount; i++)
        {
            ref var s = ref hero.Passives[i];
            if (Upgradable(s)) left += s.Def!.MaxLevel - s.Level;
        }
        left += Math.Max(0, ActiveCap(hero) - SkillCount(hero)) * maxW;
        left += Math.Max(0, hero.PassiveSlotsOpen - PassiveRowCount(hero)) * maxP;
        return left;
    }
}
