using System.Globalization;
using DiabloDefenceRemastered.Core.Sim.Heroes;
using DiabloDefenceRemastered.Core.Sim.Weapons;

namespace DiabloDefenceRemastered.Core.Sim.Progression;

/// <summary>
/// 스킬 설명 한 장(HUD 칸에 마우스를 올리면 뜨는 설명 — 2026-11-18 사용자 결정 "마우스 커서 대면 스킬 설명").
/// <paramref name="Title"/> = 이름, <paramref name="Sub"/> = 오른쪽 작은 글(레벨·키), <paramref name="Lines"/> = 지금 효과, <paramref name="Next"/> = 다음 레벨에 바뀌는 것(없으면 빈 목록).
/// </summary>
public sealed record SkillTip(string Title, string Sub, IReadOnlyList<string> Lines, IReadOnlyList<string> Next);

/// <summary>
/// HUD 칸의 스킬 설명 문구. 수치는 지금 실제로 쓰는 값(<see cref="WeaponStats.Resolve"/>·<see cref="HeroBlink"/> — 진화·쿨 감소·숙련 반영)이고,
/// 라벨·단위는 카드 문구와 같은 <c>rules.level_up.stat_labels</c> 를 쓴다(<c>Build.Num</c>·<c>Signed</c>).
/// </summary>
public static class SkillInfo
{
    public static string ElementName(Element element) => Build.ElementName(element);

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>무기 그릇 <paramref name="slot"/>(키 주문). 빈 칸이면 null.</summary>
    public static SkillTip? Weapon(World world, int slot)
    {
        var hero = world.Hero;
        if ((uint)slot >= WeaponSlots.SlotCount || hero.Weapons[slot] is not { Def: { } def } s) return null;
        return WeaponAtLevel(world, def, s.Level, s.Evolved);
    }

    /// <summary>스킬 트리에서도 HUD와 같은 능력치로 계산한다. 장착한 주문의 레벨은 건드리지 않는다.</summary>
    public static SkillTip WeaponAtLevel(World world, WeaponDef def, int level, bool evolved = false)
    {
        var hero = world.Hero;
        var labels = world.Defs.Rules.LevelUp?.StatLabels;
        var state = world.Combat;
        var stats = WeaponStats.Resolve(def, level, hero.Stats, FirePatterns.Of(def), state.SurgeTicks > 0 ? state.SurgePct : 0f);

        if (def.Guard) return Guard(world, def, level, stats, labels);
        var lines = new List<string>(8)
        {
            $"주문 · 서클 {def.Circle} · {Build.ElementName(def.Element)} · 마나 {WeaponStats.ManaCost(def, hero.Stats).ToString("0.#", Inv)}",
        };
        if (world.Defs.Rules.Hero?.Blink is { } mobility)
            lines.Add($"시전 시 스태미나 최대 {HeroBlink.CastCost(def.ManaCost)} 소모 · {HeroBlink.Cost(hero, mobility):0} 보존");
        // 채널 주문(2026-12-07 사용자 "인페르노 같은 채널링 스킬도 직관적으로"): 처음 마나 + 누르는 동안 초당 마나
        if (stats.Channel && stats.ManaPerSec > 0f)
            lines.Add($"채널링 — 누르는 동안 쏨, 초당 마나 {stats.ManaPerSec.ToString("0.#", Inv)}");
        if (def.Base.TryGetValue("depleted_cooldown", out var delay))
            lines.Add($"마나 소진 시 재사용 대기 {delay.ToString("0.#", Inv)}초");
        if (def.Base.TryGetValue("repeat_damage_mul", out var repeat) && stats.Count > 1)
            lines.Add($"같은 적에게 겹친 폭발은 피해 {(repeat * 100f).ToString("0.#", Inv)}%");
        if (def.Pattern == "teleport")
            lines.Add($"전방 {stats.Range:0}px 순간이동 · 적마다 1회 타격");
        if (def.Strike)
        {
            lines.Add($"처음 누르면 지팡이에 얼음 검이 맺히고, 박자에 맞춰 다시 누를 때마다 내디디며 {HeroStrike.Swings}번까지 벰");
            lines.Add("검을 든 동안 다른 주문은 잠김 · 다 베거나 검이 부서지면 풀림");
            lines.Add($"언 적을 베면 폭발 · 폭발 피해 {stats.BurstDamage:0} · 반경 {stats.BurstRadius:0}");
            lines.Add($"세 번째는 한 바퀴 돌며 피해와 폭발 {HeroStrike.Of(HeroStrike.Swings).DamageMul * 100f:0}%");
            lines.Add($"둔화만 걸린 적(보스 포함)도 세 번째에는 폭발 · 언 적의 {HeroStrike.ChilledDamage * 100f:0}% 피해");
            lines.Add($"칼에 닿지 않은 앞쪽 적에게 얼음가루 검기가 {HeroStrike.WaveOf(1).Run:0}px 더 나아가 피해 {HeroStrike.WaveOf(1).DamageMul * 100f:0}%, 세 번째는 {HeroStrike.WaveOf(HeroStrike.Swings).Run:0}px · {HeroStrike.WaveOf(HeroStrike.Swings).DamageMul * 100f:0}%");
            lines.Add($"칼이 앞을 지나기 전에 서둘러 누르거나 벤 뒤 {HeroStrike.Grace:0.#}초를 넘기면 검이 부서지고, 쓴 횟수만큼만 쿨다운");
        }
        if (def.Pattern == "ice_volley")
            lines.Add($"얼음 화살 {stats.Count}발 소환 · {def.Base["launch_delay"]:0.#}초 뒤 순차 발사");
        if (def.Base.ContainsKey("burst_min_range"))
        {
            lines.Add("발사할 때 조준한 거리에서 폭발");
            if (def.Projectile?.Def.Emit is { } emit)
                lines.Add($"파편 하나당 최대 {emit.Projectile.Def.Pierce}마리 관통");
        }
        if (def.Pattern == "sentry")
        {
            lines.Add($"구체 {SentryPattern.Orbs}개를 그 자리에 세우고 {def.Base["launch_interval"].ToString("0.##", Inv)}초마다 하나씩 방전");
            lines.Add("가까운 적에게 일직선 관통 · 구체마다 1발");
        }
        if (def.Projectile?.Def is { Zap: { } zap } ball)
        {
            lines.Add($"지나가며 {zap.Interval.ToString("0.##", Inv)}초마다 가까운 적 {zap.Targets}마리에게 방전");
            if (ball.Explosion is { } burst) lines.Add($"끝에서 폭발 · 피해 {burst.DamageMul * 100f:0}%");
        }
        if (def.Base.TryGetValue("freeze", out var freeze))
        {
            if (def.Base.TryGetValue("splash_damage_mul", out var splash))
                lines.Add($"직격 빙결 {freeze:0.#}초 · 파편 피해 {splash * 100f:0}%");
            else
                lines.Add(def.Pattern == "nova" ? $"서리 고리 빙결 {freeze:0.#}초" : $"가시 범위 빙결 {freeze:0.#}초");
        }
        else if (def.Base.ContainsKey("freeze_stacks"))
            lines.Add($"둔화 · {Elements.FreezeStacksOf(world, def)}회 적중 시 빙결");
        if (def.Element == Element.Cold)
            lines.Add($"보스 빙결 조건 달성 시 해당 타격 피해 +{Elements.BossFreezeBonus * 100f:0}%");
        if (stats.Damage > 0f)
        {
            var tick = (def.BaseWeapon?.Def ?? def).Levels.ContainsKey("tick_damage");   // 장판 틱 피해(블리자드 등) — 다음 레벨 줄과 같은 라벨
            var dmg = tick ? Stat(labels, "tick_damage", "지속 피해", stats.Damage) : Stat(labels, "damage", "피해", stats.Damage);
            lines.Add(stats.DamagePct != 0f ? $"{dmg} ({(stats.DamagePct >= 0f ? "+" : "")}{(stats.DamagePct * 100f).ToString("0.#", Inv)}%)" : dmg);
        }
        if (stats.HasCooldown && stats.Cooldown > 0f) lines.Add(Stat(labels, "cooldown", "쿨다운", stats.Cooldown, "초"));
        if (def.CastTime > 0f && !stats.Channel) lines.Add($"시전 {WeaponStats.CastTime(def, hero.Stats).ToString("0.##", Inv)}초");
        if (stats.Count > 1 && !stats.Channel && def.Pattern != "ice_volley") lines.Add(Stat(labels, "count", "발 수", stats.Count));
        if (stats.Pierce > 1) lines.Add(Stat(labels, "pierce", "관통", stats.Pierce));
        if (stats.Bounces > 0) lines.Add($"튕김 {stats.Bounces}");
        if (stats.Radius > 0f) lines.Add(Stat(labels, "radius", "반경", stats.Radius));
        if (!stats.Permanent && stats.Duration > 0f) lines.Add(Stat(labels, "duration", "지속", stats.Duration, "초"));

        IReadOnlyList<string> next = !evolved && def.BaseWeapon is null && level < def.MaxLevel
            ? Build.WeaponLines(world, def, level, level + 1)
            : [];
        return new SkillTip(def.Name, LevelText(level, def.MaxLevel, evolved || def.BaseWeapon is not null), lines, next);
    }

    /// <summary>방패 설명(2026-12-24). 첫 줄은 주문과 같은 자리(주문 나무는 첫 줄을 건너뛴다).</summary>
    private static SkillTip Guard(World world, WeaponDef def, int level, in WeaponStats stats, IReadOnlyDictionary<string, StatLabelDef>? labels)
    {
        float V(string key) => HeroGuard.Value(def, key, level);
        var lines = new List<string>(8) { $"방패 · 서클 {def.Circle} · {Build.ElementName(def.Element)} · 마나 없음" };
        if (def.Pattern == FrostShieldPattern.Name)
        {
            lines.Add($"{V("guard_hits"):0}번까지 맞는 피해 {(V("guard_reduction") * 100f).ToString("0.#", Inv)}% 감소");
            lines.Add(Stat(labels, "duration", "지속", stats.Duration, "초"));
            lines.Add("몸으로 친 적은 얼어붙음 · 붙잡기와 저주를 막음");
            lines.Add($"다 깨지면 둘레 빙결 {V("freeze").ToString("0.#", Inv)}초 · 장판은 못 막음");
        }
        else
        {
            lines.Add($"{V("window").ToString("0.##", Inv)}초 안에 날아든 투사체를 받아침");
            lines.Add(Stat(labels, "damage", "되돌린 번개 피해", stats.Damage));
            lines.Add($"받아칠 때마다 사방으로 차지드 볼트 {V("bolt_count"):0}발 · 피해 {HeroGuard.BoltDamage(def, level, stats).ToString("0.#", Inv)}");
            lines.Add($"받아치면 쿨다운이 {V("parry_cooldown").ToString("0.#", Inv)}초로 줄어듦");
            lines.Add("근접 공격과 장판은 못 막음");
        }
        if (stats.HasCooldown) lines.Add(Stat(labels, "cooldown", "쿨다운", stats.Cooldown, "초"));
        lines.Add("시전 중에도 바로 켜짐");
        return new SkillTip(def.Name, LevelText(level, def.MaxLevel, false), lines, level < def.MaxLevel ? Build.WeaponLines(world, def, level, level + 1) : []);
    }

    /// <summary>패시브 칸 <paramref name="slot"/>. 지금 효과 = 레벨까지 쌓인 합(<c>per_level</c> × 레벨, <c>levels</c> 는 앞 L 개의 합). 빈 칸이면 null.</summary>
    public static SkillTip? Passive(World world, int slot)
    {
        var hero = world.Hero;
        if ((uint)slot >= PassiveSlots.SlotCount || hero.Passives[slot] is not { Def: { } def } s) return null;
        return PassiveAtLevel(world, def, s.Level);
    }

    public static SkillTip PassiveAtLevel(World world, PassiveDef def, int level)
    {
        level = Math.Clamp(level, 1, def.MaxLevel);
        var labels = world.Defs.Rules.LevelUp?.StatLabels;
        var lines = new List<string>(4);
        if (def.Desc is { Length: > 0 } desc) lines.Add(desc);

        var total = new Dictionary<StatKey, float>();
        if (def.Levels is { } levels)
        {
            for (var i = 0; i < level && i < levels.Count; i++)
                foreach (var (key, v) in levels[i]) total[key] = total.GetValueOrDefault(key) + v;
        }
        else
            foreach (var (key, v) in def.PerLevel) total[key] = v * level;
        AddSigned(lines, labels, total);

        var next = new List<string>(2);
        if (level < def.MaxLevel)
        {
            var entries = def.Levels is { } lv ? level < lv.Count ? lv[level] : null : def.PerLevel;
            if (entries is not null) AddSigned(next, labels, entries);
        }
        return new SkillTip(def.Name, LevelText(level, def.MaxLevel, false), lines, next);
    }

    /// <summary>
    /// 등불 버프(2026-11-21 사용자 "횃불이 랜덤한 버프 영역을 제공"): 지금 받는 버프 이름·효과·남은 것과 등불 규칙. 버프가 없으면 null.
    /// </summary>
    public static SkillTip? LampBuff(World world)
    {
        if (Heroes.Lantern.LampRules(world) is not { } r || Heroes.Lantern.ActiveBuff(world) is not { } buff) return null;
        var lines = new List<string>(6) { LampBuffEffect(world, buff) };
        lines.Add(Heroes.Lantern.HeldLamp(world) is { } held
            ? $"켠 등불이 꺼지기까지 {held.Burn.ToString("0", Inv)}초 — 영역 밖에서도 유지"
            : Heroes.Lantern.HeroLamp(world) is { } lamp
            ? $"등불이 꺼지기까지 {lamp.Burn.ToString("0", Inv)}초 — 영역을 나가도 {r.Linger.ToString("0.#", Inv)}초 남음"
            : $"영역 밖 — {world.Hero.LampBuffTime.ToString("0.0", Inv)}초 뒤 사라짐");
        lines.Add($"점화에 {r.KindleTime.ToString("0.#", Inv)}초 소요 · 완성한 촛불 단계는 유지");
        if (world.Lamps.Count > 1 && world.HasLitLamp) lines.Add("이 불이 꺼져야 다른 횃불을 켤 수 있음");
        lines.Add("첫 촛불이 켜지면 축복과 저주가 드러남");
        if (r.KindleHealPct > 0f)
        {
            lines.Add($"점화 완료 시 진 안에서 받은 피해의 {r.KindleHealPct.ToString("0%", Inv)} 회복");
            if (world.Defs.Rules.Hero?.Blink is not null) lines.Add("회피 1회분의 스태미나도 회복");
        }
        else lines.Add("오그던에게 회복의 불씨를 배우면 점화 시 체력 회복");
        return new SkillTip(buff.Name, buff.Curse ? "등불 저주" : "등불", lines, []);
    }

    /// <summary>등불 버프 효과 한 줄("피해 +30% · …") — HUD 버프 칸·켤 때 글자.</summary>
    public static string LampBuffEffect(World world, LampBuffDef buff)
    {
        var lines = new List<string>(2);
        foreach (var (key, value) in buff.Stats)
        {
            if (value == 0f) continue;
            if (key == StatKey.CooldownPct) lines.Add($"쿨다운 {(-value).ToString("+0%;-0%", Inv)}");
            else if (key == StatKey.DamageReduction) lines.Add($"받는 피해 {(-value).ToString("+0%;-0%", Inv)}");
            else if (key == StatKey.DamagePct && buff.Curse) lines.Add($"주는 피해 {value.ToString("+0%;-0%", Inv)}");
            else if (world.Defs.Rules.LevelUp?.StatLabels.TryGetValue(StatKeys.JsonName(key), out var label) == true)
                lines.Add(Build.Line(label, value));
        }
        return string.Join(" · ", lines);
    }

    /// <summary>회피와 달리기에 실제 적용하는 비용과 숙련 수치.</summary>
    public static SkillTip? Blink(World world)
    {
        if (world.Defs.Rules.Hero?.Blink is not { } rules) return null;
        var hero = world.Hero;
        return new SkillTip("회피 대시", "Space",
        [
            "이동 방향으로 회피 · 멈춰 있으면 전방으로",
            $"스태미나 {HeroBlink.Cost(hero, rules):0} 소모 · 거리 {HeroBlink.Distance(hero, rules):0}",
            $"회피 시작 후 {HeroBlink.InvulnTime(hero, rules):0.##}초 무적",
            $"Shift 달리기 · 초당 {rules.SprintDrain:0} 소모",
            $"{HeroBlink.Delay(hero, rules):0.##}초 뒤 초당 {HeroBlink.Regen(hero, rules):0.##} 회복",
        ], []);
    }

    private static string LevelText(int level, int max, bool evolved) =>
        evolved ? "진화" : max > 0 && level >= max ? "Lv MAX" : max > 0 ? $"Lv {level} / {max}" : $"Lv {level}";

    private static string Stat(IReadOnlyDictionary<string, StatLabelDef>? labels, string key, string fallback, float v, string? unit = null)
    {
        if (labels is not null && labels.TryGetValue(key, out var label)) return $"{label.Label} {Build.Num(v, label)}";
        return $"{fallback} {v.ToString("0.##", Inv)}{unit}";
    }

    private static void AddSigned(List<string> lines, IReadOnlyDictionary<string, StatLabelDef>? labels, IReadOnlyDictionary<StatKey, float> entries)
    {
        if (labels is null) return;
        foreach (var (key, v) in entries)
            if (v != 0f && labels.TryGetValue(StatKeys.JsonName(key), out var label)) lines.Add(Build.Line(label, v));
    }
}
