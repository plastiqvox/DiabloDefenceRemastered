using DiabloDefenceRemastered.Core.Common;
using DiabloDefenceRemastered.Core.Map;
using DiabloDefenceRemastered.Core.Sim.Progression;

namespace DiabloDefenceRemastered.Core.Sim.Heroes;

/// <summary>
/// 방 등불 — 무작위 버프 영역(<see cref="LampRulesDef"/>, 대성당 전용 <c>stages</c>).
/// 2026-11-21 사용자 결정 "횃불이 랜덤한 버프 영역을 제공하는 건, 빛·어둠이 아니라": 1단계(빛 게이지·시야 줄어듦·어둠 속 적 피해 × 0.5)를 걷어냈다.
/// 처벌(어둠)은 피해가 왜 줄었는지 읽기 어려웠고, 밝은 중심(시야 × 0.6)이 무기 사거리보다 짧아 원거리 적이 늘 반 피해였다.
/// <list type="bullet">
/// <item><see cref="Tick"/>(무기 단계 맨 앞 — 같은 틱 능력치 다시 계산 전): 방 첫 틱에 등불 놓기, 생존·정리 단계면 켜기·탐, 그리고 주인공 버프.</item>
/// <item>버프: 주인공이 마지막으로 켠 등불이 타는 동안은 어디서든 그 버프(2026-11-24 "횃불을 사수하면 영역을 벗어나도 유지" — 둘레에 머물러 켠 것이 지킨 것),
/// 아니면 켜진 등불 반경 안이면 그 등불 버프. 둘 다 아니면 <c>linger</c> 초 남음. 바뀌면 <c>StatsDirty</c> — <see cref="ActiveBuff"/> 를 <c>HeroStats</c> 가 더한다.</item>
/// <item>방에서 한 번에 한 곳만 불을 밝힌다. 다른 진은 다 탈 때까지 꺼져 있고, 완성한 촛불 단계는 보존한다.</item>
/// <item>버프는 등불마다 방에 놓을 때 한 번 고르고, 다 타고 다시 켜도 같다(2026-11-24 "동일한 위치에서 두 번 했을 경우 버프는 바뀌지 않도록").
/// 3번 방부터 저주 불은 강한 이득과 약점을 함께 준다. 첫 촛불을 켜면 효과를 알 수 있다.</item>
/// <item>배치 수·점화 회복률·점화와 지속 시간·저주와 미리 보기 확률은 영구 해금이 바꾼다. 규칙은 <see cref="LampRules"/> 로 읽는다.</item>
/// </list>
/// </summary>
public static class Lantern
{
    /// <summary>이 월드(액트)의 등불 규칙 — 규칙이 없거나 <c>stages</c> 밖 액트면 null.</summary>
    public static LanternRulesDef? Rules(World w)
    {
        if (w.Defs.Rules.Lantern is not { } r) return null;
        if (r.Stages.Count == 0) return r;
        var stage = (w.Run?.Act.Act ?? w.Stage)?.Id;
        return stage is not null && r.Stages.Contains(stage) ? r : null;
    }

    public static bool Active(World w) => LampRules(w) is { Count: > 0 };

    /// <summary>
    /// 이 판의 방 등불 규칙에 영구 해금(<see cref="MetaProgress.Lamp"/>)을 적용한다. 규칙이 없으면 null.
    /// 같은 방·규칙·판 설정이면 한 번만 만든다(그리기·HUD 가 매 프레임 부른다).
    /// </summary>
    public static LampRulesDef? LampRules(World w)
    {
        if (Rules(w)?.Lamps is not { } raw) return null;
        var room = w.Room?.Plan.Number ?? 1;
        if (!ReferenceEquals(w.LampRulesFrom, raw) || !ReferenceEquals(w.LampRulesOptions, w.Options) || w.LampRulesRoom != room)
        {
            w.LampRulesFrom = raw;
            w.LampRulesOptions = w.Options;
            w.LampRulesRoom = room;
            var time = raw.KindleTimeInRoom(room);
            w.LampRulesResolved = MetaProgress.Lamp(w, time == raw.KindleTime ? raw : raw with { KindleTime = time });
        }
        return w.LampRulesResolved;
    }

    public static void Tick(World w)
    {
        w.KindlingLamp = null;
        if (LampRules(w) is not { } rules) return;
        if (!w.LampsPlaced)
        {
            w.LampsPlaced = true;
            // 첫 판(2026-11-22 — gdd 49.2)은 앞쪽 방에 등불을 두지 않는다(개념이 하나씩)
            if (w.Options.FirstRun && (w.Room?.Plan.Number ?? int.MaxValue) < rules.FirstRunFromRoom) w.Lamps.Clear();
            else PlaceLamps(w, rules);
        }
        else if (w.TimedEffectsRun && !w.Hero.Dead)
        {
            TickLamps(w, rules);
            TickBuff(w, rules);
        }
    }

    private static void TickLamps(World w, LampRulesDef rules)
    {
        var hero = w.Hero;
        var total = Lamp.RequiredTicks(rules);
        // 순회 도중 불이 꺼져도 등불 순서에 따라 점화 시작이 한 틱씩 달라지지 않게 한다.
        var occupied = w.HasLitLamp;
        for (var i = 0; i < w.Lamps.Count; i++)
        {
            var lamp = w.Lamps[i];
            if (lamp.Burn > 0f)
            {
                // 탄다 — 적은 끄지 않는다(2026-11-21 사용자 "디펜스보단 서바이버로 — 지키는 건 스트레스": 적이 둘레에 모이면 꺼지던 규칙을 뺌)
                lamp.Burn -= World.Dt;
                if (lamp.Burn <= 0f) { lamp.Burn = 0f; lamp.Cooldown = rules.Cooldown; }
            }
            else if (lamp.Cooldown > 0f) lamp.Cooldown = MathF.Max(0f, lamp.Cooldown - World.Dt);
            else if (occupied || Vector2.DistanceSquared(hero.Pos, lamp.Pos) > rules.KindleRadius * rules.KindleRadius)
            {
                // 완성한 촛불은 지키고 현재 심지만 식힌다. 올림해야 경계에서 한 틱씩 밀리지 않는다.
                var lit = lamp.KindleTicks * Lamp.CandleCount / total;
                var saved = (lit * total + Lamp.CandleCount - 1) / Lamp.CandleCount;
                lamp.KindleTicks = Math.Max(saved, lamp.KindleTicks - 1);
            }
            else
            {
                lamp.KindleTicks++;
                if (lamp.KindleTicks * Lamp.CandleCount >= total)
                {
                    if (lamp.Buff < 0) lamp.Buff = PickBuff(w, rules, i);
                    lamp.Revealed = true;
                }
                if (lamp.KindleTicks < total) { w.KindlingLamp = lamp; continue; }
                lamp.KindleTicks = 0;
                lamp.Burn = rules.Burn;
                lamp.Kindles++;
                occupied = true;
                w.KindlingLamp = null;
                w.HeldLamp = i;
                RewardKindle(w, lamp, rules);
            }
        }
    }

    /// <summary>누적한 실피해에 한 번만 투자 비율을 곱한다. 점화 예고와 실제 회복이 같은 값을 쓴다.</summary>
    public static float PendingHeal(World w, Lamp lamp, LampRulesDef rules) =>
        MathF.Max(0f, MathF.Min(lamp.KindleDamage * rules.KindleHealPct, w.Hero.MaxHp - w.Hero.Hp));

    // 버프 갱신·잔불·영역 재진입에는 지급하지 않는다. 회피 동작과 무적 시간도 건드리지 않는다.
    private static void RewardKindle(World w, Lamp lamp, LampRulesDef rules)
    {
        var hero = w.Hero;
        var before = hero.Hp;
        var heal = PendingHeal(w, lamp, rules);
        if (heal > 0f) w.ApplyHealing(MathF.Min(hero.MaxHp, before + heal));
        lamp.LastHeal = hero.Hp - before;
        if (lamp.LastHeal > 0) w.Presentation.Cue(new CueEvent(w.Tick, CueKind.LampRestored, hero.Pos, null));
        lamp.KindleDamage = 0;
        if (rules.KindleHealPct <= 0f || w.Defs.Rules.Hero?.Blink is not { } blink) return;
        var max = HeroBlink.MaxStamina(w);
        hero.Stamina = MathF.Min(max, hero.Stamina + HeroBlink.Cost(hero, blink));
        if (hero.Stamina >= max * .2f) hero.Exhausted = false;
    }

    /// <summary>주인공 버프: 켜진 등불 영역 안이면 그 버프로 채우고, 밖이면 남은 시간이 준다. 바뀌면 능력치 다시 계산.</summary>
    private static void TickBuff(World w, LampRulesDef rules)
    {
        var hero = w.Hero;
        var before = hero.LampBuff;
        if (HeroLamp(w) is { Buff: >= 0 } lamp)
        {
            hero.LampBuff = lamp.Buff;
            hero.LampBuffTime = rules.Linger;
        }
        else if (hero.LampBuff >= 0)
        {
            hero.LampBuffTime -= World.Dt;
            if (hero.LampBuffTime <= 0f)
            {
                hero.LampBuffTime = 0f;
                hero.LampBuff = -1;
                w.Presentation.Cue(new CueEvent(w.Tick, CueKind.LampExpired, hero.Pos, null));
            }
        }
        if (hero.LampBuff != before) w.Combat.StatsDirty = true;
    }

    /// <summary>
    /// 버프 고르기 — 씨앗·방·등불 번호 해시(난수 줄기는 쓰지 않는다 — 다른 결과를 흔들지 않게). 등불마다 한 번(방에 놓을 때, 아니면 처음 켤 때).
    /// 먼저 저주인지(<see cref="LampRulesDef.CurseFromRoom"/> 번 방부터 <see cref="LampRulesDef.CurseChance"/>), 그다음 그 묶음 안에서 가중치로.
    /// </summary>
    private static int PickBuff(World w, LampRulesDef rules, int lampIndex)
    {
        var room = w.Room?.Plan.Number ?? 0;
        var curse = room >= rules.CurseFromRoom && Roll(w, lampIndex, 1u) < rules.CurseChance;
        var u = Roll(w, lampIndex, 0u);
        var i = PickFrom(rules.Buffs, curse, u);
        return i < 0 && curse ? PickFrom(rules.Buffs, false, u) : i;   // 저주 불이 없으면 버프
    }

    /// <summary>저주 여부가 <paramref name="curse"/> 인 불 가운데 가중치로(<paramref name="u"/> ∈ [0,1)). 그 묶음이 비면 −1.</summary>
    private static int PickFrom(IReadOnlyList<LampBuffDef> buffs, bool curse, float u)
    {
        var total = 0;
        foreach (var b in buffs) if (b.Curse == curse) total += Math.Max(0, b.Weight);
        if (total <= 0) return -1;
        var roll = (int)(u * total);
        for (var i = 0; i < buffs.Count; i++)
        {
            if (buffs[i].Curse != curse) continue;
            roll -= Math.Max(0, buffs[i].Weight);
            if (roll < 0) return i;
        }
        return -1;
    }

    /// <summary>등불 하나의 정해진 주사위(∈ [0,1)) — 씨앗·방·등불 번호·쓰임(0 = 고르기, 1 = 저주, 2 = 미리 보기).</summary>
    private static float Roll(World w, int lampIndex, uint use) =>
        StableHash.Of(StableHash.Of((ulong)w.Seed), (uint)(w.Room?.Plan.Number ?? 0), (uint)lampIndex, use) / 4294967296f;

    /// <summary>
    /// 등불 자리 고르기 단계(2026-11-22 사용자 "너무 구석에 있는 등불은 위치를 바꾸자"): 맵 가장자리에서 떨어진 하위 칸 수(맵 크기 비율)·벽 여유(px).
    /// 앞 단계에서 <c>count</c> 를 못 채우면 다음 단계로 풀어 나머지를 채운다(작거나 막힌 방에서도 놓이게) — 마지막 단계가 예전 규칙(여유 30).
    /// </summary>
    private static readonly (float EdgeFrac, float Clearance)[] PlacePasses = [(0.22f, 64f), (0.14f, 48f), (0f, 30f)];

    /// <summary>
    /// 방 등불 놓기(방 첫 틱): 맵 칸 격자(하위 칸 2칸 간격)에서 걸을 수 있고 주인공이 걸어서 닿는 자리를 후보로,
    /// 씨앗·방 번호로 정한 해시 순서로 보며 주인공 시작 자리·이미 놓은 등불과 <c>spacing</c> 이상 떨어진 것을 <c>count</c> 개까지.
    /// 구석을 피한다 — 가장자리 띠·벽 가까운 자리는 <see cref="PlacePasses"/> 앞 단계에서 빠진다. 난수 줄기는 쓰지 않는다(다른 결과를 흔들지 않게).
    /// </summary>
    public static void PlaceLamps(World w, LampRulesDef rules)
    {
        w.Lamps.Clear();
        if (rules.Count <= 0 || w.Arena is not { } arena) return;
        var n = arena.Size;
        var room = (uint)(w.Room?.Plan.Number ?? 0);
        var salt = StableHash.Of((ulong)w.Seed);
        var candidates = new List<(uint Key, Vector2 Pos, int Edge, float Clear)>();
        for (var ty = 3; ty < n - 2; ty += 2)
            for (var tx = 3; tx < n - 2; tx += 2)
            {
                var p = arena.Iso.ToWorld(new TileCoord(tx + 0.5f, ty + 0.5f));
                if (!w.Nav.IsInsideMap(p)) continue;
                var clear = w.Nav.Clearance(p);
                if (clear < PlacePasses[^1].Clearance) continue;
                var edge = Math.Min(Math.Min(tx, ty), Math.Min(n - 1 - tx, n - 1 - ty));
                candidates.Add((StableHash.Of(salt, room, (uint)tx, (uint)ty), p, edge, clear));
            }
        candidates.Sort((a, b) => a.Key.CompareTo(b.Key));
        var spacing2 = rules.Spacing * rules.Spacing;
        foreach (var (edgeFrac, minClear) in PlacePasses)
        {
            var minEdge = edgeFrac * n;
            foreach (var (_, p, edge, clear) in candidates)
            {
                if (w.Lamps.Count >= rules.Count) return;
                if (edge < minEdge || clear < minClear) continue;
                if (Vector2.DistanceSquared(p, w.Hero.Pos) < spacing2) continue;
                var far = true;
                foreach (var l in w.Lamps)
                    if (Vector2.DistanceSquared(p, l.Pos) < spacing2) { far = false; break; }
                if (!far || float.IsPositiveInfinity(w.Nav.PathLength(w.Hero.Pos, p, 16f, 6000f))) continue;
                // 놓을 때 버프를 정한다(다시 켜도 같음) — 미리 보기에 걸린 등불은 켜기 전에 불꽃 색·이름이 보인다
                var index = w.Lamps.Count;
                w.Lamps.Add(new Lamp { Pos = p, Buff = PickBuff(w, rules, index), Revealed = Roll(w, index, 2u) < rules.RevealChance });
            }
        }
    }

    /// <summary>주인공이 켜서 버프를 지니고 다니는 등불(마지막으로 켠 것이 아직 타면). 없으면 null.</summary>
    public static Lamp? HeldLamp(World w) =>
        w.HeldLamp >= 0 && w.HeldLamp < w.Lamps.Count && w.Lamps[w.HeldLamp] is { Lit: true } lamp ? lamp : null;

    /// <summary>주인공 버프를 주는 등불: 켜서 지닌 등불이 타면 그것, 아니면 주인공이 서 있는 켜진 등불 영역(가장 오래 남은 것). 없으면 null.</summary>
    public static Lamp? HeroLamp(World w)
    {
        if (LampRules(w) is not { } rules) return null;
        if (HeldLamp(w) is { } held) return held;
        Lamp? best = null;
        foreach (var lamp in w.Lamps)
            if (lamp.Lit && Vector2.DistanceSquared(w.Hero.Pos, lamp.Pos) <= rules.Radius * rules.Radius && (best is null || lamp.Burn > best.Burn)) best = lamp;
        return best;
    }

    /// <summary>등불 버프 정의(번호가 범위 밖이면 null).</summary>
    public static LampBuffDef? BuffDef(World w, int index) =>
        Rules(w)?.Lamps is { } rules && index >= 0 && index < rules.Buffs.Count ? rules.Buffs[index] : null;

    /// <summary>주인공이 지금 받는 등불 버프(없으면 null) — <c>HeroStats.Recompute</c> 가 능력치에 더한다.</summary>
    public static LampBuffDef? ActiveBuff(World w) => BuffDef(w, w.Hero.LampBuff);
}
