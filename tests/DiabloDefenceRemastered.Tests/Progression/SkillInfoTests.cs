using DiabloDefenceRemastered.Core.Data.Loading;
using DiabloDefenceRemastered.Core.Modules;
using DiabloDefenceRemastered.Core.Sim.Heroes;
using DiabloDefenceRemastered.Core.Sim.Progression;
using DiabloDefenceRemastered.Core.Sim.Weapons;
using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Progression;

/// <summary>
/// HUD 스킬 설명(<see cref="SkillInfo"/>)·패시브 칸 발동 표시(<see cref="Procs.View"/>) — 2026-11-18 사용자 결정 "마우스 커서 대면 스킬 설명", "패시브가 활성화되면 롤처럼 표시". 실데이터.
/// </summary>
public class SkillInfoTests
{
    private static readonly Lazy<GameDefs> Defs = new(() =>
    {
        var ctx = GameModules.CreateContext();
        var r = DataLoader.Load(RealData.Dir, ctx.Parts, ctx.Validators);
        Assert.False(r.HasErrors, string.Join("\n", r.Errors));
        return r.Defs;
    });

    private static World NewWorld() => new(Defs.Value, 1);

    [Fact]
    public void Passive_ShowsLevelTotals_AndNextLevel()
    {
        var w = NewWorld();
        w.Hero.Passives[0] = new PassiveSlot { Def = w.Defs.Passives.Get("blink_mastery"), Level = 3 };
        var tip = SkillInfo.Passive(w, 0)!;
        Assert.Equal("Lv 3 / 5", tip.Sub);
        Assert.Equal(["대시 거리 +12", "최대 스태미나 +20", "회피 무적 +0.05초"], tip.Lines);   // levels 앞 셋의 합
        Assert.Equal(["대시 거리 +12"], tip.Next);                                            // Lv4 항목

        w.Hero.Passives[1] = new PassiveSlot { Def = w.Defs.Passives.Get("fire_mastery"), Level = 5 };
        var max = SkillInfo.Passive(w, 1)!;
        Assert.Equal("Lv MAX", max.Sub);
        Assert.Equal("화염 주문·화상 피해 증가", max.Lines[0]);   // desc 먼저(2026-12-03 패시브 재편 — 정복자 → 화염 숙련)
        Assert.Equal("화염 피해 +50%", max.Lines[1]);           // per_level 0.10 × 5
        Assert.Empty(max.Next);
        Assert.Null(SkillInfo.Passive(w, 2));
    }

    /// <summary>음수 쿨다운 감소(저주 등불 "둔함의 불" -20%)는 <c>쿨다운 증가 +20%</c>, 양수는 <c>쿨다운 감소 +20%</c>(2026-12-04 문구 정리 — stat_labels <c>negative</c>).</summary>
    [Fact]
    public void LampBuffEffect_NegativeCooldown_ReadsAsIncrease()
    {
        var w = NewWorld();
        var buffs = w.Defs.Rules.Lantern!.Lamps!.Buffs;   // 방이 없는 월드라 판 규칙(LampRules) 대신 데이터 그대로
        Assert.Equal("쿨다운 증가 +20%", SkillInfo.LampBuffEffect(w, buffs.Single(b => b.Id == "dull")));
        Assert.Equal("쿨다운 감소 +20%", SkillInfo.LampBuffEffect(w, buffs.Single(b => b.Id == "haste")));
    }

    [Fact]
    public void Weapon_ShowsResolvedStats_TickDamageLabel_AndBlink()
    {
        var w = NewWorld();
        w.Hero.Weapons[0] = new WeaponSlot { Def = w.Defs.Weapons.Get("blizzard"), Level = 2 };
        HeroStats.Recompute(w);
        var tip = SkillInfo.Weapon(w, 0)!;
        Assert.Equal("블리자드", tip.Title);
        Assert.StartsWith("주문 · 서클 ", tip.Lines[0]);
        Assert.Contains(tip.Lines, l => l.StartsWith("지속 피해 ", StringComparison.Ordinal));   // 다음 레벨 줄과 같은 라벨
        Assert.All(tip.Next, l => Assert.Contains("→", l));
        Assert.Null(SkillInfo.Weapon(w, 1));

        var spike = w.Defs.Weapons.Get("glacial_spike");   // 2026-11-18 바로 얼리는 냉기 주문
        Assert.Equal((Element.Cold, 1.5f), (spike.Element, spike.Base["freeze"]));

        var blink = SkillInfo.Blink(w)!;
        Assert.Equal("Space", blink.Sub);
        Assert.Equal("회피 대시", blink.Title);
        Assert.Contains("스태미나 30 소모 · 거리 128", blink.Lines);
        Assert.Contains("Shift 달리기 · 초당 18 소모", blink.Lines);
    }

    /// <summary>
    /// 매직 미사일 제거 뒤 시작 마법서는 파이어볼트·아이스 볼트·차지드 볼트, 2026-12-04 바람 원소의 서클 1 트위스터가 더해짐. 일반 마법서에서도 제거한 주문은 나오지 않는다.
    /// </summary>
    [Fact]
    public void RealStartSpell_Circle1_FireboltIceBoltChargedBoltTwister_WithoutMagicMissile()
    {
        var w = NewWorld();
        HeroSetup.Create(w);
        var p = new ProgressionService(w);
        w.Progression = p;
        var ids = p.RewardPool(w.Defs.Rewards.Get("reward_start_spell"), int.MaxValue).Select(c => c.Id).Order().ToList();
        Assert.Equal(["charged_bolt", "firebolt", "ice_bolt", "twister"], ids);
        Assert.False(w.Defs.Weapons.TryGet("magic_missile", out _));
        Assert.False(w.Defs.Projectiles.TryGet("pj_magic_missile", out _));
        Assert.DoesNotContain(p.RewardPool(w.Defs.Rewards.Get("reward_tome"), int.MaxValue), c => c.Id == "magic_missile");
        Assert.Equal((2, 2), (w.Defs.Weapons.Get("teeth").Circle, w.Defs.Weapons.Get("weaken").Circle));
    }

    /// <summary>2026-11-18 사용자 결정 "마법서에는 액티브 스펠, 패시브는 특정 색 물약" — 2026-11-29 자동 스킬을 없애 마법서 = 주문, 엘릭서 = 패시브만.</summary>
    [Fact]
    public void Tome_Spells_Elixir_PassivesOnly()
    {
        var w = NewWorld();
        HeroSetup.Create(w);                                            // 시작 무기·칸(모듈 없는 월드)
        var p = new ProgressionService(w);
        w.Progression = p;
        var tome = p.RewardPool(w.Defs.Rewards.Get("reward_tome"), int.MaxValue);
        Assert.NotEmpty(tome);
        Assert.All(tome, c => Assert.True(c.Kind is CardKind.NewWeapon or CardKind.WeaponUpgrade, c.Id));
        Assert.True(w.Defs.Rewards.Get("reward_tome").Cards!.SpellsOnly);

        var elixir = p.RewardPool(w.Defs.Rewards.Get("reward_elixir"), int.MaxValue);
        Assert.NotEmpty(elixir);
        Assert.All(elixir, c => Assert.True(c.Kind is CardKind.NewPassive or CardKind.PassiveUpgrade, c.Id));
        Assert.True(w.Defs.Rewards.Get("reward_elixir").Cards!.PassivesOnly);
        Assert.DoesNotContain(w.Defs.Passives.All, x => x.Id == "frost_touch");   // 서리 손길(자동 스킬 둔화)은 뺐다
    }

    [Fact]
    public void ProcView_CooldownStacksActive()
    {
        var w = NewWorld();
        var hero = w.Hero;
        var p = w.Defs.Passives;

        // 2026-12-03 패시브 재편: 쿨·켜짐이 있는 패시브는 수호자뿐(정복자 중첩·주문 칼날 창은 없앰)
        hero.GuardCooldown = 40f;
        var guard = Procs.View(hero, p.Get("guardian_rune"));
        Assert.Equal((40f, Procs.GuardCooldown, 0f), (guard.Cooldown, guard.CooldownMax, guard.Active));   // 보호막이 없으면 켜짐 0
        hero.Shield = 10f;
        hero.ShieldTime = 1f;
        Assert.True(Procs.View(hero, p.Get("guardian_rune")).Glow);

        Assert.Equal(default, Procs.View(hero, p.Get("ember_burst")));   // 상태 없는 발동
        Assert.Equal(default, Procs.View(hero, p.Get("blink_mastery")));
    }
}
