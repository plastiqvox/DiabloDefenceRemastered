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

    [Fact]
    public void Breath_DoesNotDip() => Assert.Equal(1f, After(.015f, 60).Gain(SoundRouter.BossCategory, false));
}
