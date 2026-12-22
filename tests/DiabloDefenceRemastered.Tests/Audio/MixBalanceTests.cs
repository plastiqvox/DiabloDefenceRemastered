using DiabloDefenceRemastered.Core.Audio;
using DiabloDefenceRemastered.Core.Defs;

namespace DiabloDefenceRemastered.Tests.Audio;

/// <summary>겹친 소리의 합 조절(<see cref="MixBalance"/>)·크기 어림(<see cref="LevelEnvelope"/>)·녹화 리미터(<see cref="PeakLimiter"/>).</summary>
public class MixBalanceTests
{
    private static readonly MixBalanceDef Rules = new() { Ceiling = .7f, MaxCut = 9f, Release = .3f };

    [Fact]
    public void BelowCeiling_NothingIsReduced()
    {
        var mix = new MixBalance(Rules);
        mix.Add("a", .5f, 1f);
        mix.Add("b", .4f, .6f);
        mix.Solve(1);
        Assert.Equal(0f, mix.Cut);
        Assert.Equal(1f, mix.Gain(1f));
    }

    [Fact]
    public void AboveCeiling_ReducesOnlyAsMuchAsNeeded_LowPriorityFirst()
    {
        var mix = new MixBalance(Rules);
        (string File, float Level, float Yield)[] parts = [("voice", .5f, 0f), ("spell", .5f, .6f), ("hit", .5f, 1f)];
        foreach (var p in parts) mix.Add(p.File, p.Level, p.Yield);
        mix.Solve(1);
        Assert.Equal(1f, mix.Gain(0f));                    // 경보·대사는 그대로
        Assert.True(mix.Gain(1f) < mix.Gain(.6f) && mix.Gain(.6f) < 1f);
        var total = MathF.Sqrt(parts.Sum(p => MathF.Pow(p.Level * mix.Gain(p.Yield), 2f)));
        Assert.InRange(total, .69f, .7001f);               // 필요한 만큼만
    }

    [Fact]
    public void SameFileStacks_CountAsStraightSum()
    {
        var different = new MixBalance(Rules);
        var same = new MixBalance(Rules);
        for (var i = 0; i < 3; i++)
        {
            different.Add($"f{i}", .4f, 1f);
            same.Add("f", .4f, 1f);
        }
        different.Solve(1);
        same.Solve(1);
        Assert.Equal(0f, different.Cut);
        Assert.InRange(same.Cut, 4.6f, 4.8f);              // 1.2 → 0.7
    }

    [Fact]
    public void Cut_NeverExceedsLimit_AndReturnsSmoothly()
    {
        var mix = new MixBalance(Rules);
        mix.Add("a", 20f, 1f);
        mix.Solve(1);
        Assert.Equal(9f, mix.Cut);
        var before = mix.Cut;
        mix.Solve(0);                                      // 같은 틱에 다시 재도 되돌아가지 않는다
        Assert.Equal(before, mix.Cut);
        for (var t = 0; t < 180; t++)
        {
            mix.Solve(1);
            Assert.InRange(before - mix.Cut, 0f, .6f);     // 한 틱에 0.6dB 넘게 뛰지 않는다
            before = mix.Cut;
        }
        Assert.Equal(0f, mix.Cut);
    }

    [Fact]
    public void Envelope_FollowsPlaybackPosition()
    {
        var pcm = new short[800 * 6];                      // 48kHz 모노 6틱, 3번 틱만 크다
        pcm[800 * 3 + 10] = -16384;
        var levels = LevelEnvelope.FromPcm(pcm, 48000, 1);
        Assert.Equal(6, levels.Ticks);
        var stereo = new LevelCursor("f", levels, mono: false);
        Assert.Equal(0f, stereo.Level);
        stereo.Advance(1);
        Assert.Equal(.5f, stereo.Level);                   // 두 틱 앞을 미리 본다
        stereo.Advance(3);
        Assert.Equal(0f, stereo.Level);
        stereo.Advance(100);
        Assert.Equal(0f, stereo.Level);                    // 끝난 뒤

        var loop = new LevelCursor("f", levels, looped: true, mono: false);
        loop.Advance(6 * 4 + 3);
        Assert.Equal(.5f, loop.Level);
        Assert.Equal(.5f * MathF.Sqrt(.5f), Level(0f), 4); // 모노는 가운데에서 양쪽으로 나뉜다
        Assert.Equal(.5f * StereoPan.Mono(1f).Right, Level(-1f), 4);   // 한쪽으로 쏠리면 장치가 그쪽을 더 크게 낸다

        float Level(float pan)
        {
            var c = new LevelCursor("f", levels, pan: pan);
            c.Advance(3);
            return c.Level;
        }
    }

    [Fact]
    public void Limiter_LeavesQuietSignalUntouched()
    {
        var x = Enumerable.Range(0, 9600).Select(i => .9f * MathF.Sin(i * .05f)).ToArray();
        var copy = x.ToArray();
        Assert.Equal(.9f, PeakLimiter.Apply(x, 48000), 2);
        Assert.Equal(copy, x);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    [InlineData(24000)]
    public void Limiter_KeepsPeaksUnderCeiling_AndRecovers(int loudAt)
    {
        var x = new float[48000 * 2];
        for (var n = 0; n < 48000; n++) x[n * 2] = x[n * 2 + 1] = .5f * MathF.Sin(n * .05f) * (n >= loudAt && n < loudAt + 200 ? 5f : 1f);
        var copy = x.ToArray();
        Assert.InRange(PeakLimiter.Apply(x, 48000), 2.3f, 2.5f);
        Assert.True(x.Max(MathF.Abs) <= PeakLimiter.Ceiling + 1e-5f);
        for (var i = 47000 * 2; i < x.Length; i++) Assert.InRange(MathF.Abs(copy[i] - x[i]), 0f, .01f);   // 약 0.5초 뒤 원래 크기로
        if (loudAt > 1000)
            for (var i = 0; i < (loudAt - 300) * 2; i++) Assert.Equal(copy[i], x[i]);
    }
}
