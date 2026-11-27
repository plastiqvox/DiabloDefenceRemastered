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
        Assert.Equal(["순간이동 거리 +24", "순간이동 칸 +1", "순간이동 무적 +0.1s"], tip.Lines);   // levels 앞 셋의 합
        Assert.Equal(["순간이동 거리 +24"], tip.Next);                                            // Lv4 항목

        w.Hero.Passives[1] = new PassiveSlot { Def = w.Defs.Passives.Get("conqueror"), Level = 5 };
        var max = SkillInfo.Passive(w, 1)!;
        Assert.Equal("Lv MAX", max.Sub);
        Assert.Equal("키 주문이 맞히면 중첩(시전당 1, 최대 10, 6초)", max.Lines[0]);   // desc 먼저
        Assert.Equal("중첩당 피해 +3%", max.Lines[1]);                  // per_level 0.006 × 5
        Assert.Empty(max.Next);
        Assert.Null(SkillInfo.Passive(w, 2));
    }

    [Fact]
    public void Weapon_ShowsResolvedStats_TickDamageLabel_AndBlink()
    {
        var w = NewWorld();
        w.Hero.Weapons[0] = new WeaponSlot { Def = w.Defs.Weapons.Get("blizzard"), Level = 2 };
        HeroStats.Recompute(w);
        var tip = SkillInfo.Weapon(w, 0)!;
        Assert.Equal("블리자드", tip.Title);
        Assert.StartsWith("키 주문 · 서클 ", tip.Lines[0]);
        Assert.Contains(tip.Lines, l => l.StartsWith("틱 피해 ", StringComparison.Ordinal));   // 다음 레벨 줄과 같은 라벨
        Assert.All(tip.Next, l => Assert.Contains("→", l));
        Assert.Null(SkillInfo.Weapon(w, 1));

        var spike = w.Defs.Weapons.Get("glacial_spike");   // 2026-11-18 바로 얼리는 냉기 주문
        Assert.Equal((Element.Cold, true, 1.5f), (spike.Element, spike.Active, spike.Base["freeze"]));

        var blink = SkillInfo.Blink(w)!;
        Assert.Equal("Space", blink.Sub);
        Assert.Contains("칸 1 · 충전 1.6s", blink.Lines);
    }

    /// <summary>
    /// 2026-11-18 사용자 결정 "마법서에는 액티브 스펠, 패시브는 특정 색 물약", "수동·패시브·자동 스펠 슬롯 따로, 자동은 1개":
    /// 마법서 후보 = 키 주문만, 엘릭서 후보 = 자동 스킬·패시브만. 자동 칸이 차 있어도 새 자동 스킬은 나오고(교체), 교체 대상은 자동 무기뿐.
    /// </summary>
    [Fact]
    public void RealStartSpell_Circle1KeyAndAuto()
    {
        // 2026-11-28 사용자 "기존 자동 스킬을 1티어로": 서클 1 키 주문(아이스 볼트·티스)과 자동 스킬(매직 미사일·파이어볼트) 넷 — 위큰(저주)·차지드 볼트(서클 2)는 없음
        var w = NewWorld();
        HeroSetup.Create(w);
        var p = new ProgressionService(w);
        w.Progression = p;
        var ids = p.RewardPool(w.Defs.Rewards.Get("reward_start_spell"), int.MaxValue).Select(c => c.Id).Order().ToList();
        Assert.Equal(["firebolt", "ice_bolt", "magic_missile", "teeth"], ids);
    }

    [Fact]
    public void TomeActiveOnly_ElixirAutoAndPassives_AutoSlotOne()
    {
        var w = NewWorld();
        HeroSetup.Create(w);                                            // 시작 무기·칸(모듈 없는 월드)
        var p = new ProgressionService(w);
        w.Progression = p;
        var tome = p.RewardPool(w.Defs.Rewards.Get("reward_tome"), int.MaxValue);
        Assert.NotEmpty(tome);
        Assert.All(tome, c => Assert.True(c.Kind is CardKind.NewWeapon or CardKind.WeaponUpgrade && w.Defs.Weapons.Get(c.Id).Active, c.Id));

        var elixir = p.RewardPool(w.Defs.Rewards.Get("reward_elixir"), int.MaxValue);
        Assert.Contains(elixir, c => c.Kind == CardKind.NewPassive);
        Assert.Contains(elixir, c => c.Kind == CardKind.NewWeapon);
        Assert.All(elixir.Where(c => c.Kind is CardKind.NewWeapon or CardKind.WeaponUpgrade), c => Assert.False(w.Defs.Weapons.Get(c.Id).Active, c.Id));

        Assert.Equal(1, WeaponSlots.AutoSlots);
        Assert.Equal(0, Build.AutoCount(w.Hero));                       // 2026-11-28 자동 스킬 없이 시작
        Assert.False(Build.NeedsReplace(w, new LevelUpCard(CardKind.NewWeapon, elixir.First(c => c.Kind == CardKind.NewWeapon).Id, "", null, 0, 1, [])));
        w.Hero.Weapons[0] = new WeaponSlot { Def = w.Defs.Weapons.Get("magic_missile"), Level = 1 };   // 엘릭서로 자동 스킬 하나를 얻은 뒤
        Assert.Equal(1, Build.AutoCount(w.Hero));
        var autoCard = elixir.First(c => c.Kind == CardKind.NewWeapon);
        var card = new LevelUpCard(CardKind.NewWeapon, autoCard.Id, "", null, 0, 1, []);
        Assert.True(Build.NeedsReplace(w, card));
        Assert.All(Build.ReplaceTargets(w, card), t => Assert.False(t.Passive || w.Hero.Weapons[t.Slot].Def!.Active));
        Assert.Equal(3, w.Hero.PassiveSlotsOpen);                       // 패시브 4 → 3(자동이 따로)
    }

    [Fact]
    public void ProcView_CooldownStacksActive()
    {
        var w = NewWorld();
        var hero = w.Hero;
        var p = w.Defs.Passives;

        Assert.Equal(default, Procs.View(hero, p.Get("conqueror")));   // 중첩 없으면 아무것도
        hero.ConquerorStacks = 4;
        hero.ConquerorTime = 2f;
        var conq = Procs.View(hero, p.Get("conqueror"));
        Assert.Equal((4, Procs.ConquerorMax), (conq.Stacks, conq.StacksMax));
        Assert.False(conq.Glow);                                       // 가득 차야 빛남
        hero.ConquerorStacks = Procs.ConquerorMax;
        Assert.True(Procs.View(hero, p.Get("conqueror")).Glow);

        hero.SpellbladeTime = 1f;
        Assert.True(Procs.View(hero, p.Get("spellblade")).Glow);

        hero.GuardCooldown = 40f;
        var guard = Procs.View(hero, p.Get("guardian_rune"));
        Assert.Equal((40f, Procs.GuardCooldown, 0f), (guard.Cooldown, guard.CooldownMax, guard.Active));   // 보호막이 없으면 켜짐 0
        hero.Shield = 10f;
        hero.ShieldTime = 1f;
        Assert.True(Procs.View(hero, p.Get("guardian_rune")).Glow);

        Assert.Equal(default, Procs.View(hero, p.Get("frost_touch")));   // 상태 없는 발동
        Assert.Equal(default, Procs.View(hero, p.Get("blink_mastery")));
    }
}
