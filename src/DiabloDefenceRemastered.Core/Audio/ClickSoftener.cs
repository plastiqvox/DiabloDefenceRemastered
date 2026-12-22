namespace DiabloDefenceRemastered.Core.Audio;

/// <summary>
/// 녹음에 박힌 '딱' 소리 누르기(2026-12-22 사용자 "해골궁수가 활 쏠 때도 딱딱소리"). 소리 정의의 <c>soften_clicks</c> 를 켠 소리만 읽을 때 처리하고 원본 파일은 바꾸지 않는다.
/// 고역(약 2kHz 위)이 앞뒤 25ms 의 보통 크기보다 갑자기 튀는 1ms 칸만 주변만큼 줄인다. 이어지는 불소리와 저역은 그대로 남는다.
/// </summary>
public static class ClickSoftener
{
    private const int Around = 25;
    private const float Allowed = 1.6f, Floor = .02f;

    public static void Apply(Span<short> pcm, int rate, int channels)
    {
        var frames = pcm.Length / channels;
        var block = Math.Max(1, rate / 1000);
        var count = (frames + block - 1) / block;
        if (count < 3) return;
        var taps = LowPass(rate);
        var high = new float[frames];
        var peak = new float[count];
        var gain = new float[count + 1];
        Span<float> near = stackalloc float[2 * Around + 1];
        for (var c = 0; c < channels; c++)
        {
            Array.Clear(peak);
            for (var i = 0; i < frames; i++)
            {
                var low = 0f;
                for (var k = 0; k < taps.Length; k++)
                    if (i + k - taps.Length / 2 is var at && at >= 0 && at < frames) low += taps[k] * pcm[at * channels + c];
                high[i] = pcm[i * channels + c] - low;
                peak[i / block] = MathF.Max(peak[i / block], MathF.Abs(high[i]));
            }
            var loudest = peak.Max();
            for (var b = 0; b < count; b++)
            {
                var n = 0;
                for (var j = Math.Max(0, b - Around); j <= Math.Min(count - 1, b + Around); j++) near[n++] = peak[j];
                near[..n].Sort();
                var limit = MathF.Max(near[n / 2] * Allowed, loudest * Floor);
                gain[b] = peak[b] > limit ? limit / peak[b] : 1f;
            }
            gain[count] = gain[count - 1];
            // 칸 사이는 이어 준다. 이웃 칸이 더 눌리면 그 경계까지 함께 눌러 '딱' 의 앞뒤 끝이 새지 않게 한다
            for (var i = 0; i < frames; i++)
            {
                var b = i / block;
                var part = (i % block + .5f) / block;
                var before = MathF.Min(gain[Math.Max(0, b - 1)], gain[b]);
                var after = MathF.Min(gain[b], gain[b + 1]);
                var g = MathF.Min(gain[b], float.Lerp(before, after, part));
                if (g < 1f) pcm[i * channels + c] = (short)Math.Clamp(MathF.Round(pcm[i * channels + c] - high[i] * (1f - g)), short.MinValue, short.MaxValue);
            }
        }
    }

    // 2kHz 저역 통과(위상이 밀리지 않는 창 씌운 Sinc)
    private static float[] LowPass(int rate)
    {
        var half = Math.Max(4, rate / 900);
        var taps = new float[2 * half + 1];
        var sum = 0f;
        for (var k = -half; k <= half; k++)
        {
            var x = MathF.Tau * 2000f / rate * k;
            taps[k + half] = (k == 0 ? 1f : MathF.Sin(x) / x) * (.5f + .5f * MathF.Cos(MathF.PI * k / (half + 1)));
            sum += taps[k + half];
        }
        for (var i = 0; i < taps.Length; i++) taps[i] /= sum;
        return taps;
    }
}
