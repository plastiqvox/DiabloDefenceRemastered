using DiabloDefenceRemastered.Core.Audio;

namespace DiabloDefenceRemastered.Tests.Audio;

public class SpeechDuckTests
{
    private static SpeechDuck After(float speech, int ticks)
    {
        var duck = new SpeechDuck();
        for (int i = 0; i < ticks; i++) duck.Tick(speech, 1);
        return duck;
    }

    /// <summary>말이 나오면 0.1초 안에 비키고, 예고음은 공격음보다 덜 낮춘다. 대사와 관계없는 소리는 그대로다.</summary>
    [Fact]
    public void Speaking_DipsAttacksMoreThanWarnings()
    {
        var duck = After(.4f, 6);
        Assert.InRange(duck.Gain(SoundRouter.BossCategory, alert: false), .49f, .56f);
        Assert.InRange(duck.Gain(SoundRouter.BossCategory, alert: true), .69f, .75f);
        Assert.InRange(duck.Gain("weapon_hit", alert: false), .74f, .8f);
        foreach (var other in (string[])[SoundRouter.BossVoiceCategory, "hero", "ui", "monster", "ambient"]) Assert.Equal(1f, duck.Gain(other, false));
    }

    /// <summary>낱말 사이의 틈에서는 출렁이지 않고, 말이 끝나면 0.5초 안에 되돌아온다.</summary>
    [Fact]
    public void Pauses_HoldBrieflyThenRecover()
    {
        var duck = After(.4f, 20);
        for (int i = 0; i < 4; i++) duck.Tick(0f, 1);
        Assert.True(duck.Gain(SoundRouter.BossCategory, false) < .65f);
        for (int i = 0; i < 26; i++) duck.Tick(0f, 1);
        Assert.True(duck.Gain(SoundRouter.BossCategory, false) > .94f);
        for (int i = 0; i < 60; i++) duck.Tick(0f, 1);
        Assert.Equal(1f, duck.Gain(SoundRouter.BossCategory, false));
    }

    /// <summary>작은 목소리의 대사는 전투음을 3dB 더 비우되 예고음과 주인공의 소리는 건드리지 않고, 다음 대사에는 남지 않는다.</summary>
    [Fact]
    public void QuietLine_ClearsCombatFurther()
    {
        var (plain, quiet) = (After(.4f, 20), new SpeechDuck());
        for (int i = 0; i < 20; i++) quiet.Tick(.4f, 1, .7f);
        foreach (var fight in (string[])[SoundRouter.BossCategory, "weapon_hit", "weapon_fire", "monster", "monster_hit"])
            Assert.Equal(.7f, quiet.Gain(fight, false) / plain.Gain(fight, false), .01f);
        Assert.Equal(plain.Gain(SoundRouter.BossCategory, true), quiet.Gain(SoundRouter.BossCategory, true), .001f);
        Assert.Equal(1f, quiet.Gain("hero", false));
        for (int i = 0; i < 20; i++) quiet.Tick(.4f, 1);
        Assert.Equal(1f, quiet.Gain("monster", false));
    }

    /// <summary>작은 목소리는 말끝이 흐려져도 전투음을 끝까지 비우고, 낱말 사이의 틈에서도 되돌아오지 않는다.</summary>
    [Fact]
    public void QuietLine_KeepsTheLastWordClear()
    {
        var (plain, quiet) = (new SpeechDuck(), new SpeechDuck());
        for (int i = 0; i < 40; i++) (_, _) = (Step(plain, 1f), Step(quiet, .45f));
        Assert.True(quiet.Amount > .95f && plain.Amount < .7f);
        for (int i = 0; i < 8; i++) quiet.Tick(0f, 1, .45f);
        Assert.True(quiet.Amount > .65f);
        for (int i = 0; i < 150; i++) quiet.Tick(0f, 1);
        Assert.Equal(1f, quiet.Gain(SoundRouter.BossCategory, false));

        static float Step(SpeechDuck duck, float hush)
        {
            duck.Tick(.055f, 1, hush);
            return duck.Amount;
        }
    }

    [Fact]
    public void Breath_DoesNotDip() => Assert.Equal(1f, After(.015f, 60).Gain(SoundRouter.BossCategory, false));
}
