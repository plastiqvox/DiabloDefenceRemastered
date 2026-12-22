namespace DiabloDefenceRemastered.Core.Audio;

/// <summary>
/// 녹화용 최종 리미터. 큰 표본이 오기 5ms 전부터 두 채널을 함께 줄였다가 천천히 되돌린다. 한계를 넘지 않는 구간은 표본을 바꾸지 않는다.
/// 실시간 재생은 OpenAL 의 리미터를 쓴다(게임 <c>OutputLimiter</c>).
/// </summary>
public static class PeakLimiter
{
    public const float Ceiling = .97f;
    private const float Lookahead = .005f, Release = .12f;

    /// <summary>스테레오(엇갈림) 표본을 제자리에서 고친다. 반환 = 줄이기 전 최대 크기.</summary>
    public static float Apply(float[] stereo, int rate)
    {
        int frames = stereo.Length / 2, window = Math.Max(1, (int)(rate * Lookahead));
        var gain = new float[frames];
        var peak = 0f;
        for (var n = 0; n < frames; n++)
        {
            var p = MathF.Max(MathF.Abs(stereo[n * 2]), MathF.Abs(stereo[n * 2 + 1]));
            peak = MathF.Max(peak, p);
            gain[n] = p > Ceiling ? Ceiling / p : 1f;
        }
        if (peak <= Ceiling) return peak;

        // 앞으로 window 표본 안의 최솟값(뒤에서부터 최솟값 자리만 남기는 덱) → 천천히 되돌리기 → window 평균.
        // 최솟값을 window 만큼 끌어온 뒤 같은 길이로 평균하므로 피크 자리의 배율은 필요한 값보다 커지지 않는다
        var held = new float[frames];
        var deque = new int[frames];
        int head = 0, tail = 0;
        for (var n = frames - 1; n >= 0; n--)
        {
            while (tail > head && gain[deque[tail - 1]] >= gain[n]) tail--;
            deque[tail++] = n;
            if (deque[head] >= n + window) head++;
            held[n] = gain[deque[head]];
        }
        var back = 1f - MathF.Exp(-1f / (rate * Release));
        // 첫 표본부터 클 수 있으므로 시작 전도 첫 값으로 채워진 것으로 본다
        float before = held[0], current = before;
        double sum = (double)before * window;
        for (var n = 0; n < frames; n++)
        {
            current = MathF.Min(held[n], current + (1f - current) * back);
            if (current > .99999f) current = 1f;
            gain[n] = current;   // 평균에서 뺄 값으로 다시 쓴다
            sum += current - (n >= window ? gain[n - window] : before);
            var g = (float)Math.Min(1.0, sum / window);
            if (g >= .999999f) continue;
            stereo[n * 2] *= g;
            stereo[n * 2 + 1] *= g;
        }
        return peak;
    }
}
