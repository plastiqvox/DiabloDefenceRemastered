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
/// HUD 칸의 스킬 설명 문구. 수치는 지금 실제로 쓰는 값(<see cref="WeaponStats.Resolve"/>·<see cref="HeroBlink"/> — 진화·쿨 감소·범위·숙련 반영)이고,
/// 라벨·단위는 카드 문구와 같은 <c>rules.level_up.stat_labels</c> 를 쓴다(<c>Build.Num</c>·<c>Signed</c>).
/// </summary>
public static class SkillInfo
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>무기 그릇 <paramref name="slot"/>(키 주문·자동 무기). 빈 칸이면 null.</summary>
    public static SkillTip? Weapon(World world, int slot)
    {
        var hero = world.Hero;
        if ((uint)slot >= WeaponSlots.SlotCount || hero.Weapons[slot] is not { Def: { } def } s) return null;
        var labels = world.Defs.Rules.LevelUp?.StatLabels;
        var state = world.Combat;
        var stats = WeaponStats.Resolve(def, s.Level, hero.Stats, FirePatterns.Of(def), state.SurgeTicks > 0 ? state.SurgePct : 0f, WeaponStats.AutoMul(world, def, s.Level));

        var lines = new List<string>(8)
        {
            def.Active
                ? $"키 주문 · 서클 {def.Circle} · {Build.ElementName(def.Element)} · 마나 {def.ManaCost.ToString("0.#", Inv)}"
                : $"자동 · 서클 {def.Circle} · {Build.ElementName(def.Element)}",
        };
        if (stats.Damage > 0f)
        {
            var tick = (def.BaseWeapon?.Def ?? def).Levels.ContainsKey("tick_damage");   // 장판 틱 피해(블리자드 등) — 다음 레벨 줄과 같은 라벨
            var dmg = tick ? Stat(labels, "tick_damage", "틱 피해", stats.Damage) : Stat(labels, "damage", "피해", stats.Damage);
            lines.Add(stats.DamagePct != 0f ? $"{dmg} ({(stats.DamagePct >= 0f ? "+" : "")}{(stats.DamagePct * 100f).ToString("0.#", Inv)}%)" : dmg);
        }
        if (stats.HasCooldown && stats.Cooldown > 0f) lines.Add(Stat(labels, "cooldown", "쿨", stats.Cooldown, "s"));
        if (def.Active && def.CastTime > 0f) lines.Add($"시전 {def.CastTime.ToString("0.##", Inv)}s");
        if (stats.Count > 1) lines.Add(Stat(labels, "count", "발 수", stats.Count));
        if (stats.Pierce > 1) lines.Add(Stat(labels, "pierce", "관통", stats.Pierce));
        if (stats.Bounces > 0) lines.Add($"튕김 {stats.Bounces}");
        if (stats.Radius > 0f) lines.Add(Stat(labels, "radius", "반경", stats.Radius));
        if (!stats.Permanent && stats.Duration > 0f) lines.Add(Stat(labels, "duration", "지속", stats.Duration, "s"));

        IReadOnlyList<string> next = !s.Evolved && def.BaseWeapon is null && s.Level < def.MaxLevel
            ? Build.WeaponLines(world, def, s.Level, s.Level + 1)
            : [];
        return new SkillTip(def.Name, LevelText(s.Level, def.MaxLevel, s.Evolved || def.BaseWeapon is not null), lines, next);
    }

    /// <summary>패시브 칸 <paramref name="slot"/>. 지금 효과 = 레벨까지 쌓인 합(<c>per_level</c> × 레벨, <c>levels</c> 는 앞 L 개의 합). 빈 칸이면 null.</summary>
    public static SkillTip? Passive(World world, int slot)
    {
        var hero = world.Hero;
        if ((uint)slot >= PassiveSlots.SlotCount || hero.Passives[slot] is not { Def: { } def } s) return null;
        var labels = world.Defs.Rules.LevelUp?.StatLabels;
        var lines = new List<string>(4);
        if (def.Desc is { Length: > 0 } desc) lines.Add(desc);

        var total = new Dictionary<StatKey, float>();
        if (def.Levels is { } levels)
        {
            for (var i = 0; i < s.Level && i < levels.Count; i++)
                foreach (var (key, v) in levels[i]) total[key] = total.GetValueOrDefault(key) + v;
        }
        else
            foreach (var (key, v) in def.PerLevel) total[key] = v * s.Level;
        AddSigned(lines, labels, total);

        var next = new List<string>(2);
        if (s.Level < def.MaxLevel)
        {
            var entries = def.Levels is { } lv ? s.Level < lv.Count ? lv[s.Level] : null : def.PerLevel;
            if (entries is not null) AddSigned(next, labels, entries);
        }
        return new SkillTip(def.Name, LevelText(s.Level, def.MaxLevel, false), lines, next);
    }

    /// <summary>
    /// 등불 버프(2026-11-21 사용자 "횃불이 랜덤한 버프 영역을 제공"): 지금 받는 버프 이름·효과·남은 것과 등불 규칙. 버프가 없으면 null.
    /// </summary>
    public static SkillTip? LampBuff(World world)
    {
        if (Heroes.Lantern.LampRules(world) is not { } r || Heroes.Lantern.ActiveBuff(world) is not { } buff) return null;
        var lines = new List<string>(6);
        AddSigned(lines, world.Defs.Rules.LevelUp?.StatLabels, buff.Stats);
        lines.Add(Heroes.Lantern.HeldLamp(world) is { } held
            ? $"켠 등불이 꺼지기까지 {held.Burn.ToString("0", Inv)}초 — 영역 밖에서도 유지"
            : Heroes.Lantern.HeroLamp(world) is { } lamp
            ? $"등불이 꺼지기까지 {lamp.Burn.ToString("0", Inv)}초 — 영역을 나가도 {r.Linger.ToString("0.#", Inv)}초 남음"
            : $"영역 밖 — {world.Hero.LampBuffTime.ToString("0.0", Inv)}초 뒤 사라짐");
        lines.Add($"방 등불: 둘레에 {r.KindleTime.ToString("0.#", Inv)}초 머물면 켜지고 무작위 버프(불꽃 색, 가끔 저주) — 직접 켠 등불의 버프는 다 탈 때까지 어디서든 유지. 다 타면 꺼지고 잠시 뒤 다시 켜면 같은 버프");
        return new SkillTip(buff.Name, buff.Curse ? "등불 저주" : "등불", lines, []);
    }

    /// <summary>등불 버프 효과 한 줄("피해 +30% · …") — HUD 버프 칸·켤 때 글자.</summary>
    public static string LampBuffEffect(World world, LampBuffDef buff)
    {
        var lines = new List<string>(2);
        AddSigned(lines, world.Defs.Rules.LevelUp?.StatLabels, buff.Stats);
        return string.Join(" · ", lines);
    }

    /// <summary>순간이동(Space 칸). 규칙이 없거나 칸이 0 이면 null.</summary>
    public static SkillTip? Blink(World world)
    {
        if (world.Defs.Rules.Hero?.Blink is not { } rules) return null;
        var hero = world.Hero;
        var max = HeroBlink.MaxCharges(hero, rules);
        if (max <= 0) return null;
        var lines = new List<string>(6)
        {
            "이동 방향으로 순간이동(벽 너머도)",
            $"칸 {max} · 충전 {HeroBlink.RechargeTime(hero, rules).ToString("0.##", Inv)}s",
            $"거리 {HeroBlink.Distance(hero, rules).ToString("0", Inv)}",
        };
        var invuln = HeroBlink.InvulnTime(hero, rules);
        if (invuln > 0f) lines.Add($"도착 무적 {invuln.ToString("0.##", Inv)}s");
        var cast = HeroBlink.CastTime(hero, rules);
        if (cast > 0f) lines.Add($"시전 {cast.ToString("0.##", Inv)}s");
        return new SkillTip("순간이동", "Space", lines, []);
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
            if (v != 0f && labels.TryGetValue(StatKeys.JsonName(key), out var label)) lines.Add($"{label.Label} {Build.Signed(v, label)}");
    }
}
