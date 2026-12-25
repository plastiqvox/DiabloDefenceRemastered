using DiabloDefenceRemastered.Core.Sim.Progression;
using DiabloDefenceRemastered.Tests.Data;
using DiabloDefenceRemastered.Tests.Heroes;
using static DiabloDefenceRemastered.Tests.Heroes.BlinkKit;

namespace DiabloDefenceRemastered.Tests.Progression;

/// <summary>
/// 패시브는 레벨별 효과를 누적하고, 카드에는 다음 레벨에 얻는 효과만 표시한다.
/// </summary>
public sealed class PassiveLevelsTests
{
    [Fact]
    public void SumsUpToLevel()
    {
        var t = World();
        var s = t.Hero.Stats;
        foreach (var (level, cast, charges, recharge) in new[] { (1, -0.05f, 0f, 0f), (2, -0.05f, 20f, 0f), (3, -0.10f, 20f, 0f), (4, -0.10f, 20f, 0.12f), (5, -0.15f, 20f, 0.12f) })
        {
            SetMastery(t.World, level);
            Assert.Equal(cast, s[StatKey.BlinkCast], 5);
            Assert.Equal(charges, s[StatKey.BlinkCharges], 5);
            Assert.Equal(recharge, s[StatKey.BlinkRechargePct], 5);
        }
        Assert.Equal(120f, Core.Sim.Heroes.HeroBlink.MaxStamina(t.World));
    }

    [Fact]
    public void PerLevelAndLevels_Error()
    {
        var f = new LoaderFixture();
        f.Files["passives.json"] = LoaderFixture.Obj("""
            { "passives": [ { "id": "bm", "max_level": 2, "per_level": { "armor": 1 }, "levels": [ { "blink_cast": -0.05 }, { "blink_charges": 1 } ] } ] }
            """);
        var r = f.Load();
        var hit = Assert.Single(LoaderFixture.ErrorsOf(r), e => e.Message.Contains("levels 와 per_level 을 함께", StringComparison.Ordinal));
        Assert.Equal("passives.json", hit.File);
        Assert.EndsWith(".levels", hit.JsonPath);

        var ok = new LoaderFixture();
        ok.Files["passives.json"] = LoaderFixture.Obj("""
            { "passives": [ { "id": "bm", "max_level": 2, "levels": [ { "blink_cast": -0.05 }, { "blink_charges": 1 } ] } ] }
            """);
        var good = ok.Load();
        Assert.False(good.HasErrors, string.Join("\n", good.Errors));
    }

    [Fact]
    public void LengthMismatch_Error()
    {
        var f = new LoaderFixture();
        f.Files["passives.json"] = LoaderFixture.Obj("""
            { "passives": [ { "id": "bm", "max_level": 5, "levels": [ { "blink_cast": -0.05 }, { "blink_charges": 1 } ] } ] }
            """);
        var r = f.Load();
        Assert.Single(LoaderFixture.ErrorsOf(r), e => e.Message.Contains("levels 길이 2 ≠ max_level 5", StringComparison.Ordinal));

        // 모르는 키는 지금처럼 로딩 오류(StatKey 밖)
        var g = new LoaderFixture();
        g.Files["passives.json"] = LoaderFixture.Obj("""{ "passives": [ { "id": "bm", "max_level": 1, "levels": [ { "blink_range": 20 } ] } ] }""");
        Assert.True(g.Load().HasErrors);
    }

    [Fact]
    public void CardLine_IsNextLevel()
    {
        var t = World();
        var w = t.World;
        Assert.Equal(["회복 대기 -0.05s"], Build.Card(w, new Candidate(CardKind.NewPassive, Mastery, 1f)).Lines);
        foreach (var (level, line) in new[] { (1, "최대 스태미나 +20"), (2, "회복 대기 -0.05s"), (3, "회복 속도 +12%"), (4, "회복 대기 -0.05s") })
        {
            SetMastery(w, level);
            var card = Build.Card(w, new Candidate(CardKind.PassiveUpgrade, Mastery, 1f));
            Assert.Equal((level, level + 1), (card.FromLevel, card.ToLevel));
            Assert.Equal([line], card.Lines);
        }
        SetMastery(w, 5);
        Assert.Empty(Build.Card(w, new Candidate(CardKind.PassiveUpgrade, Mastery, 1f)).Lines);   // 최대 — 다음 레벨 없음
    }

    [Fact]
    public void Lv2_GrantsStaminaImmediately()
    {
        var t = World();
        SetMastery(t.World, 1);
        t.AppTick(Blink(Vector2.UnitX));
        var before = t.Hero.Stamina;
        Build.Apply(t.World, Build.Card(t.World, new Candidate(CardKind.PassiveUpgrade, Mastery, 1f)));
        t.AppTick();
        Assert.Equal(2, t.Hero.Passives[0].Level);
        Assert.Equal(before + 20f, t.Hero.Stamina);
        Assert.Equal(120f, Core.Sim.Heroes.HeroBlink.MaxStamina(t.World));
    }

    [Fact]
    public void Lv4_IncreasesRecovery()
    {
        var t = World();
        SetMastery(t.World, 4);
        t.Hero.Stamina = 10f;
        for (var i = 0; i < 60; i++) t.AppTick();
        Assert.Equal(38f, t.Hero.Stamina, 3);
    }

    [Fact]
    public void Lv5_ReducesDelay()
    {
        var t = World();
        SetMastery(t.World, 5);
        t.AppTick(Blink(Vector2.UnitY));
        Assert.Equal(0.5f, t.Hero.StaminaDelay, 4);
        for (var i = 0; i < 30; i++) t.AppTick();
        Assert.Equal(90f, t.Hero.Stamina);
        t.AppTick();
        Assert.True(t.Hero.Stamina > 90f);
    }
}
