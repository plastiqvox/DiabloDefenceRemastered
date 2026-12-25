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
        w.Hero.Passives[0] = new PassiveSlot { Def = w.Defs.Passives.Get("blink_mastery"), Level = 2 };
        var tip = SkillInfo.Passive(w, 0)!;
        Assert.Equal("Lv 2 / 3", tip.Sub);
        Assert.Equal(["회피 시 스태미나 소모 감소", "회피 소모 감소 +2"], tip.Lines);
        Assert.Equal(["회피 소모 감소 +1"], tip.Next);

        w.Hero.Passives[1] = new PassiveSlot { Def = w.Defs.Passives.Get("fire_mastery"), Level = 3 };
        var max = SkillInfo.Passive(w, 1)!;
        Assert.Equal("Lv MAX", max.Sub);
        Assert.Equal("화염 주문과 화상 피해 증가", max.Lines[0]);
        Assert.Equal("화염 피해 +7%", max.Lines[1]);
        Assert.Empty(max.Next);
        Assert.Null(SkillInfo.Passive(w, 2));
    }

    /// <summary>저주와 축복은 실제 쿨다운이 변하는 방향으로 표시한다.</summary>
    [Fact]
    public void LampBuffEffect_NegativeCooldown_ReadsAsIncrease()
    {
        var w = NewWorld();
        var lamps = w.Defs.Rules.Lantern!.Lamps!;
        var buffs = lamps.Buffs;
        Assert.Equal("주는 피해 +60% · 쿨다운 +20%", SkillInfo.LampBuffEffect(w, buffs.Single(b => b.Id == "dull")));
        Assert.Equal("쿨다운 -20%", SkillInfo.LampBuffEffect(w, buffs.Single(b => b.Id == "haste")));
        Assert.Equal("받는 피해 -30% · 주는 피해 -15%", SkillInfo.LampBuffEffect(w, buffs.Single(b => b.Id == "frail")));
        Assert.Equal("쿨다운 -35% · 이동 속도 -15%", SkillInfo.LampBuffEffect(w, buffs.Single(b => b.Id == "shackle")));
    }

    [Fact]
    public void Lantern_QuickerInLaterRooms()
    {
        var lamps = NewWorld().Defs.Rules.Lantern!.Lamps!;
        Assert.Equal(new float[] { 5, 5, 5, 4, 4, 4, 3, 3, 3 }, Enumerable.Range(1, 9).Select(lamps.KindleTimeInRoom));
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
    /// 시작 마법서는 화염·냉기·번개 서클 1 주문만 제시한다.
    /// </summary>
    [Fact]
    public void RealStartSpell_Circle1_FireboltIceBoltChargedBolt_WithoutMagicMissile()
    {
        var w = NewWorld();
        HeroSetup.Create(w);
        var p = new ProgressionService(w);
        w.Progression = p;
        var ids = p.RewardPool(w.Defs.Rewards.Get("reward_start_spell"), int.MaxValue).Select(c => c.Id).Order().ToList();
        Assert.Equal(["charged_bolt", "firebolt", "ice_bolt"], ids);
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

        var shield = new PassiveDef { Id = "test_shield", PerLevel = new Dictionary<StatKey, float> { [StatKey.GuardShieldPct] = 0.06f } };
        hero.GuardCooldown = 40f;
        var guard = Procs.View(hero, shield);
        Assert.Equal((40f, Procs.GuardCooldown, 0f), (guard.Cooldown, guard.CooldownMax, guard.Active));   // 보호막이 없으면 켜짐 0
        hero.Shield = 10f;
        hero.ShieldTime = 1f;
        Assert.True(Procs.View(hero, shield).Glow);

        Assert.Equal(default, Procs.View(hero, p.Get("guard")));   // 상태 없는 발동
        Assert.Equal(default, Procs.View(hero, p.Get("blink_mastery")));
    }
}
