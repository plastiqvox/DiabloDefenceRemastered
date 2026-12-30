using System.Text.RegularExpressions;
using DiabloDefenceRemastered.Core.Audio;
using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Audio;

/// <summary>틀기 전 다듬기(<c>SoundShaping</c>): 시작·끝·반복 이음매에 '딱' 소리가 없고, 문제없는 소리는 그대로다.</summary>
public class SoundShapingTests
{
    private const int Rate = 22050;

    private static short[] Wave(int frames, double hz, double volume, double phase = 0, int channels = 1)
    {
        var pcm = new short[frames * channels];
        for (var i = 0; i < pcm.Length; i++) pcm[i] = (short)(volume * 32767 * Math.Sin(i / channels * Math.Tau * hz / Rate + phase));
        return pcm;
    }

    [Fact]
    public void OneShots_ShortenBothChannelsTogetherAndLiftQuietDrawSafely()
    {
        var raw = Wave(Rate, 200, .1, channels: 2);
        var cut = SoundShaping.Prepare(raw, Rate, 2, envelope: new(.5f, 0));
        Assert.Equal(Rate, cut.Length);
        Assert.Equal(raw[..(Rate / 3)], cut[..(Rate / 3)]);
        Assert.Equal(0, cut[^1]);
        Assert.Equal(0, cut[^2]);
        var draw = SoundShaping.Prepare(raw, Rate, 2, envelope: new(0, .82f));
        Assert.InRange(draw.Max(), 26860, 26880);
        var silent = new short[Rate];
        Assert.Equal(silent, SoundShaping.Prepare(silent, Rate, 1, envelope: new(0, .82f)));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void CutWave_StartsAndEndsAtZero_KeepsMiddleAndLength(int channels)
    {
        var raw = Wave(Rate / 2, 200, .6, 1.2, channels);
        var pcm = SoundShaping.Prepare(raw, Rate, channels);
        Assert.Equal(raw.Length, pcm.Length);
        Assert.All(pcm[..channels].Concat(pcm[^channels..]), v => Assert.InRange((int)v, -60, 60));
        var middle = (Rate / 1000 * channels)..^(Rate * 6 / 100 * channels);
        Assert.Equal(raw[middle], pcm[middle]);
        Assert.NotEqual(0, (int)raw[0]);   // 받은 배열은 바꾸지 않는다
    }

    [Fact]
    public void QuietEdges_AreLeftAlone()
    {
        var raw = Wave(Rate / 2, 200, .6);
        for (var i = 0; i < raw.Length; i++) raw[i] = (short)(raw[i] * Math.Pow(Math.Sin(Math.PI * i / (raw.Length - 1)), 2));
        Assert.Equal(raw, SoundShaping.Prepare(raw, Rate, 1));
    }

    [Fact]
    public void Start_CutsFront()
    {
        var raw = new short[Rate];
        raw.AsSpan(Rate / 2).Fill(9000);
        var pcm = SoundShaping.Prepare(raw, Rate, 1, start: .25f);
        Assert.Equal(Rate - (int)(.25f * Rate), pcm.Length);
        Assert.Equal(raw[Rate / 2 + 100], pcm[Rate / 2 + 100 - (int)(.25f * Rate)]);
        Assert.Empty(SoundShaping.Prepare(raw, Rate, 1, start: 2f));
    }

    [Fact]
    public void Loop_FillsHoleAtSeam_LeavesGoodLoopAlone()
    {
        var noise = new Random(5);
        var raw = new short[Rate * 2];
        for (var i = 0; i < raw.Length; i++) raw[i] = (short)((noise.NextDouble() - .5) * 20000 * Math.Min(1, i / (Rate * .08)));   // 앞 80ms 만 조용히 시작
        var pcm = SoundShaping.Prepare(raw, Rate, 1, loop: true);
        Assert.Equal(raw.Length - Rate / 10, pcm.Length);
        double Rms(int from)
        {
            double sum = 0;
            for (var i = 0; i < Rate / 50; i++) sum += Math.Pow(pcm[(from + i) % pcm.Length], 2);
            return Math.Sqrt(sum / (Rate / 50));
        }
        var usual = Rms(Rate);
        for (var k = -4; k < 6; k++) Assert.InRange(Rms(pcm.Length + k * Rate / 50) / usual, .6, 1.5);

        var good = Wave(Rate, 200, .5);
        Assert.Equal(good, SoundShaping.Prepare(good, Rate, 1, loop: true));
    }

    /// <summary>실제 효과음 전부: 다듬은 뒤에는 어떤 반사음에서도 파형 중간에서 시작하거나 끝나지 않는다.</summary>
    [Fact]
    public void RealSounds_NeverStartOrEndMidWave()
    {
        var own = Path.Combine(RealData.Dir, "..", "OwnAssets");
        var assets = Environment.GetEnvironmentVariable("DDR_ASSETS") ?? Path.Combine(RealData.Dir, "..", "Assets");
        var checkedFiles = 0;
        foreach (var sound in RealData.Kind<SoundDef>("audio/sounds.json", "sounds").Where(s => !s.Loop))
            foreach (var file in sound.Files)
            {
                var path = file.StartsWith("own/", StringComparison.Ordinal) ? Path.Combine(own, file[4..]) : Path.Combine(assets, file);
                if (!File.Exists(path)) continue;   // 가져온 원작 소리가 없는 PC
                var wav = WavFile.Read(File.ReadAllBytes(path));
                var raw = wav.ToPcm16();
                foreach (var tone in new[] { RoomTone.Dry, RoomTone.Stone, RoomTone.BehindWall })
                {
                    var pcm = SoundShaping.Prepare(raw, wav.Rate, wav.Channels, sound.Start, tone, sound.SoftenClicks, envelope: sound.Envelope);
                    Assert.True(Math.Abs((int)pcm[0]) <= 110 && Math.Abs((int)pcm[^1]) <= 330, $"{file} {tone}: 시작 {pcm[0]}, 끝 {pcm[^1]}");
                }
                checkedFiles++;
            }
        Assert.True(checkedFiles > 100, $"{checkedFiles}");
    }

    /// <summary>MonoGame 은 <c>new SoundEffect(buffer, offset, …)</c> 의 offset 을 무시해 WAV 머리글을 소리로 낸다. 표본만 담은 배열을 넘기는 세 인자 생성자만 쓴다.</summary>
    [Fact]
    public void GameSources_NeverPassBufferOffset()
    {
        var game = Path.Combine(RealData.Dir, "..");
        var calls = new[] { "Audio", "Scenes" }.SelectMany(d => Directory.GetFiles(Path.Combine(game, d), "*.cs", SearchOption.AllDirectories))
            .SelectMany(f => File.ReadLines(f)).Where(l => l.Contains("new SoundEffect(", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(calls);
        Assert.All(calls, l => Assert.Matches(new Regex(@"new SoundEffect\([^,]+, rate, "), l));
    }
}
