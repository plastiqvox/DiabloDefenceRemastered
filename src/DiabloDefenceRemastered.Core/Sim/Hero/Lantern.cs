using DiabloDefenceRemastered.Core.Common;
using DiabloDefenceRemastered.Core.Map;

namespace DiabloDefenceRemastered.Core.Sim.Heroes;

/// <summary>
/// 등불 — 빛을 자원으로(2026-11-20 사용자 결정 "이 게임만의 특징 — 빛과 어둠", 1단계 — <see cref="LanternRulesDef"/>). 2026-11-21: 대성당 전용 기믹(<c>stages</c>).
/// <list type="bullet">
/// <item><see cref="Tick"/>(무기 단계 맨 앞): 방에서 처음이면 시작 값·방 등불 놓기, 생존·정리 단계면 줄어듦·등불(켜기·끄기·탐), 켜진 등불 빛 안이면 참,
/// 빛 반경(= 시야 반경, 다음 틱부터) = 기준 반경 × 게이지 배율.</item>
/// <item><see cref="IsLit"/>: 적에게 빛이 닿았나 — 주인공 빛 <b>중심부</b>(시야 반경 × <c>lit_core_frac</c>, 시야 안), 켜진 방 등불, 주인공 불 장판 둘레, 타는 적, 언 적.
/// 닿지 않으면 받는 피해 × <c>dark_taken_mul</c>(<c>Elements.DamageMul</c>). 중심부 밖 테두리의 적은 보이지만 어둑해 몸이 가라앉고 피해 숫자가 회색이다(그리기).</item>
/// </list>
/// 원거리 적의 거리 유지 띠는 따로 줄이지 않는다 — <c>Kite</c> 가 시야로 닿는 거리(<c>ClearReach</c>)로 띠 최대를 이미 줄이므로 빛이 줄면 저절로 다가온다(어둠 밖에서 쏘는 적 없음).
/// </summary>
public static class Lantern
{
    /// <summary>이 월드(액트)에서 등불 규칙 — 규칙이 없거나 <c>stages</c> 밖 액트면 null.</summary>
    public static LanternRulesDef? Rules(World w)
    {
        if (w.Defs.Rules.Lantern is not { } r) return null;
        if (r.Stages.Count == 0) return r;
        var stage = (w.Run?.Act.Act ?? w.Stage)?.Id;
        return stage is not null && r.Stages.Contains(stage) ? r : null;
    }

    public static bool Active(World w) => Rules(w) is not null;

    public static void Tick(World w)
    {
        if (Rules(w) is not { } r) return;
        var hero = w.Hero;
        if (hero.Light < 0f)
        {
            hero.Light = Math.Clamp(r.Start, 0f, r.Max);
            if (r.Lamps is { } lamps0) PlaceLamps(w, lamps0);
        }
        else if (w.TimedEffectsRun && !hero.Dead)
        {
            hero.Light = MathF.Max(0f, hero.Light - r.Decay * World.Dt);
            if (r.Lamps is { } lamps) TickLamps(w, r, lamps);
        }
        var lighting = w.Lighting;
        if (lighting.HeroLightBase > 0f) lighting.HeroLightRadius = lighting.HeroLightBase * RadiusFrac(r, hero.Light);
    }

    private static void TickLamps(World w, LanternRulesDef r, LampRulesDef rules)
    {
        var hero = w.Hero;
        var inLight = false;
        foreach (var lamp in w.Lamps)
        {
            var d2 = Vector2.DistanceSquared(hero.Pos, lamp.Pos);
            if (lamp.Burn > 0f)
            {
                lamp.Burn -= World.Dt;
                // 적이 끈다(사용자 "몬스터에 의해 다시 꺼지는"): 둘레 적 수만큼 진행, 없으면 줄어듦
                var near = EnemiesNear(w, lamp.Pos, rules.DouseRadius);
                lamp.Douse = near > 0 ? lamp.Douse + near * World.Dt : MathF.Max(0f, lamp.Douse - World.Dt);
                if (lamp.Douse >= rules.DouseTime) lamp.Burn = 0f;
                if (lamp.Burn <= 0f) { lamp.Burn = 0f; lamp.Douse = 0f; lamp.Cooldown = rules.Cooldown; }
            }
            else if (lamp.Cooldown > 0f) lamp.Cooldown = MathF.Max(0f, lamp.Cooldown - World.Dt);
            else
            {
                // 켠다(사용자 "반경 안에 오래 있어야"): 둘레에 머문 만큼, 벗어나면 두 배로 줄어듦
                lamp.Kindle = d2 <= rules.KindleRadius * rules.KindleRadius ? lamp.Kindle + World.Dt : MathF.Max(0f, lamp.Kindle - 2f * World.Dt);
                if (lamp.Kindle >= rules.KindleTime)
                {
                    lamp.Kindle = 0f;
                    lamp.Burn = rules.Burn;
                    hero.Light = MathF.Min(r.Max, hero.Light + rules.Light);
                }
            }
            if (lamp.Lit && d2 <= rules.Radius * rules.Radius) inLight = true;
        }
        if (inLight) hero.Light = MathF.Min(r.Max, hero.Light + rules.Recharge * World.Dt);
    }

    private static int EnemiesNear(World w, Vector2 pos, float radius)
    {
        var n = 0;
        var r2 = radius * radius;
        foreach (var e in w.Enemies.Items)
            if (e.IsAlive && Vector2.DistanceSquared(e.Pos, pos) <= r2) n++;
        return n;
    }

    /// <summary>
    /// 방 등불 놓기(방 첫 틱): 맵 칸 격자(하위 칸 4칸 간격)에서 걸을 수 있고(여유 ≥ 30) 주인공이 걸어서 닿는 자리를 후보로,
    /// 씨앗·방 번호로 정한 해시 순서로 보며 주인공 시작 자리·이미 놓은 등불과 <c>spacing</c> 이상 떨어진 것을 <c>count</c> 개까지. 난수 줄기는 쓰지 않는다(다른 결과를 흔들지 않게).
    /// </summary>
    public static void PlaceLamps(World w, LampRulesDef rules)
    {
        w.Lamps.Clear();
        if (rules.Count <= 0 || w.Arena is not { } arena) return;
        var n = arena.Size;
        var room = (uint)(w.Room?.Plan.Number ?? 0);
        var salt = StableHash.Of((ulong)w.Seed);
        var candidates = new List<(uint Key, Vector2 Pos)>();
        for (var ty = 3; ty < n - 2; ty += 4)
            for (var tx = 3; tx < n - 2; tx += 4)
            {
                var p = arena.Iso.ToWorld(new TileCoord(tx + 0.5f, ty + 0.5f));
                if (!w.Nav.IsInsideMap(p) || w.Nav.Clearance(p) < 30f) continue;
                candidates.Add((StableHash.Of(salt, room, (uint)tx, (uint)ty), p));
            }
        candidates.Sort((a, b) => a.Key.CompareTo(b.Key));
        var spacing2 = rules.Spacing * rules.Spacing;
        foreach (var (_, p) in candidates)
        {
            if (w.Lamps.Count >= rules.Count) break;
            if (Vector2.DistanceSquared(p, w.Hero.Pos) < spacing2) continue;
            var far = true;
            foreach (var l in w.Lamps)
                if (Vector2.DistanceSquared(p, l.Pos) < spacing2) { far = false; break; }
            if (!far || float.IsPositiveInfinity(w.Nav.PathLength(w.Hero.Pos, p, 16f, 6000f))) continue;
            w.Lamps.Add(new Lamp { Pos = p });
        }
    }

    /// <summary>게이지 → 반경 배율(0 이면 <c>min_radius_frac</c>, 가득이면 1).</summary>
    public static float RadiusFrac(LanternRulesDef r, float light) =>
        r.MinRadiusFrac + (1f - r.MinRadiusFrac) * Math.Clamp(r.Max > 0f ? light / r.Max : 1f, 0f, 1f);

    /// <summary>등불을 채운다(최대에서 멈춤). 아직 방 첫 틱 전이면 시작 값에서 더한다.</summary>
    public static void Add(World w, float amount)
    {
        if (amount <= 0f || Rules(w) is not { } r) return;
        var hero = w.Hero;
        if (hero.Light < 0f) hero.Light = Math.Clamp(r.Start, 0f, r.Max);
        hero.Light = MathF.Min(r.Max, hero.Light + amount);
    }

    /// <summary>게이지 비율(0..1, 등불이 없는 액트면 1).</summary>
    public static float Fraction(World w) =>
        Rules(w) is { Max: > 0f } r ? Math.Clamp((w.Hero.Light < 0f ? r.Start : w.Hero.Light) / r.Max, 0f, 1f) : 1f;

    /// <summary>주인공 빛 중심부 반경(이 안 = 밝음, 그 밖 시야 테두리 = 어둑함).</summary>
    public static float CoreRadius(World w) => Rules(w) is { } r ? w.Lighting.HeroLightRadius * r.LitCoreFrac : w.Lighting.HeroLightRadius;

    /// <summary>적 <paramref name="e"/> 에게 빛이 닿았나(등불이 없는 액트면 늘 참).</summary>
    public static bool IsLit(World w, Enemy e)
    {
        if (Rules(w) is not { } r) return true;
        if (e.BurnTime > 0f || e.FrozenTime > 0f) return true;   // 타는 적·언 적은 스스로 빛난다
        var core = w.Lighting.HeroLightRadius * r.LitCoreFrac;
        if (Vector2.DistanceSquared(e.Pos, w.Hero.Pos) <= core * core && (!w.Visibility.Enabled || w.Visibility.IsVisible(e.Pos))) return true;
        if (r.Lamps is { } lamps)
            foreach (var lamp in w.Lamps)
                if (lamp.Lit && Vector2.DistanceSquared(e.Pos, lamp.Pos) <= lamps.Radius * lamps.Radius) return true;
        var hazards = w.Hazards;
        for (var i = 0; i < hazards.Count; i++)
        {
            var h = hazards[i];
            if (h.Removed || h.Faction != Faction.Hero || h.WeaponSlot < 0 || h.WeaponSlot >= WeaponSlots.SlotCount) continue;
            if (w.Hero.Weapons[h.WeaponSlot].Def is not { Element: Element.Fire }) continue;
            var reach = h.Radius + r.FireLightPad;
            if (Vector2.DistanceSquared(e.Pos, h.Pos) <= reach * reach) return true;
        }
        return false;
    }
}
