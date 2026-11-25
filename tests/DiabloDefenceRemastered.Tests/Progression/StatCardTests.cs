using DiabloDefenceRemastered.Core.Sim.Progression;
using DiabloDefenceRemastered.Tests.Combat;
using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Progression;

/// <summary>
/// 능력치 카드(2026-11-15 사용자 결정 "레벨은 스텟을 성장시키는걸로" — 능력치 카드 3장 중 하나, 무기·패시브는 방 보상에서만):
/// <c>rules.level_up.stat_cards</c> 가 있으면 레벨업 창은 그 카드만, 고르면 판 끝까지 쌓임(짐 <c>Mods</c>). 실제 데이터에 카드가 있다.
/// </summary>
public class StatCardTests
{
    private static GameDefs WithStatCards(bool xpOnKill = false)
    {
        var d = CombatKit.Defs();
        var rules = d.Rules.LevelUp! with
        {
            StatCards =
            [
                new FillerCardDef { Id = "s_str", Name = "힘", Weight = 1, Stats = new Dictionary<StatKey, float> { [StatKey.DamagePct] = 0.1f } },
                new FillerCardDef { Id = "s_vit", Name = "활력", Weight = 1, Heal = 20, Stats = new Dictionary<StatKey, float> { [StatKey.MaxHp] = 20f } },
                new FillerCardDef { Id = "s_dex", Name = "민첩", Weight = 1, Stats = new Dictionary<StatKey, float> { [StatKey.CooldownPct] = 0.05f } },
                new FillerCardDef { Id = "s_none", Name = "없음", Weight = 0, Stats = new Dictionary<StatKey, float> { [StatKey.Armor] = 99f } },
            ],
        };
        return new GameDefs
        {
            Rules = d.Rules with { LevelUp = rules with { XpOnKill = xpOnKill } },
            Sprites = d.Sprites, SpriteSets = d.SpriteSets, Effects = d.Effects, Projectiles = d.Projectiles,
            Weapons = d.Weapons, Passives = d.Passives, HeroClasses = d.HeroClasses,
            Tilesets = d.Tilesets, Maps = d.Maps, Stages = d.Stages, Enemies = d.Enemies, Rewards = d.Rewards, Pickups = d.Pickups,
        };
    }

    [Fact]
    public void LevelUp_OffersOnlyStatCards_WeightZeroNever()
    {
        for (ulong seed = 1; seed <= 20; seed++)
        {
            var t = CombatKit.World(WithStatCards(), seed);
            var w = t.World;
            ((ProgressionService)w.Progression!).AddXp(5);
            var offer = w.Progression.Offer();
            Assert.Equal(3, offer.Cards.Count);
            Assert.All(offer.Cards, c => Assert.Equal(CardKind.Filler, c.Kind));
            Assert.Equal(3, offer.Cards.Select(c => c.Id).Distinct().Count());
            Assert.DoesNotContain(offer.Cards, c => c.Id == "s_none");
        }
    }

    [Fact]
    public void Choose_StatCard_StacksIntoModsAndHeroStats()
    {
        var t = CombatKit.World(WithStatCards());
        var w = t.World;
        var max = w.Hero.MaxHp;
        for (var i = 0; i < 2; i++)
        {
            ((ProgressionService)w.Progression!).AddXp(1000);
            while (w.Progression.PendingLevelUps > 0)
            {
                var offer = w.Progression.Offer();
                var vit = offer.Cards.ToList().FindIndex(c => c.Id == "s_vit");
                if (vit >= 0) { w.Progression.Choose(vit); break; }
                w.Progression.Choose(0);
            }
        }
        Assert.True(w.Combat.Mods[(int)StatKey.MaxHp] >= 20f);
        Assert.Equal(max + w.Combat.Mods[(int)StatKey.MaxHp], w.Hero.MaxHp);
    }

    /// <summary>경험치 보석 없애기(2026-11-15 — <c>xp_on_kill</c>): 처치 순간 경험치가 바로 들어오고 보석은 떨어지지 않는다. 끄면 예전처럼 보석.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void XpOnKill_GivesXpDirectly_NoGem(bool direct)
    {
        var t = CombatKit.World(WithStatCards(direct));
        var w = t.World;
        var e = t.AddEnemy(w.Hero.Pos + new Vector2(200f, 0f));
        var xp = w.RunStats.XpCollected;
        e.Dead = true;
        e.KillCause = KillCause.Damage;
        t.Step();
        var gems = 0;
        for (var i = 0; i < w.Pickups.Count; i++) if (!w.Pickups[i].Removed && w.Pickups[i].Def.Kind == PickupKind.Xp) gems++;
        if (direct)
        {
            Assert.Equal(0, gems);
            Assert.True(w.RunStats.XpCollected > xp);
        }
        else Assert.True(gems > 0);
    }

    [Fact]
    public void RealData_HasStatCards_ElixirGivesPassives()
    {
        var hero = RealData.Read("rules/hero.json")["rules"]!["level_up"]!["stat_cards"]!.AsArray();
        Assert.True(hero.Count >= 6);
        var tome = RealData.Read("rewards.json")["rewards"]!.AsArray().First(r => (string?)r!["id"] == "reward_elixir")!;   // 2026-11-18 패시브는 엘릭서(마법서는 키 주문만)
        Assert.True((float)tome["cards"]!["new_passive"]! > 0f);
    }
}
