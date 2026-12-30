namespace DiabloDefenceRemastered.Core.Audio;

/// <summary>
/// 읽은 PCM 을 틀기 전에 다듬는 순서(2026-12-22 사용자 "인페르노 한틱 쏠 때도 딱딱소리 … 이런 게 많을 것 같은데"). 실시간 재생과 녹화가 같은 결과를 쓴다. 원본 파일은 바꾸지 않는다.
/// <para>앞 자르기 → 박힌 '딱' 누르기 → 단발음 길이·진폭 조절 → 시작·끝 다듬기(반복음은 이음매 잇기) → 짧은 석벽 반사.</para>
/// </summary>
public static class SoundShaping
{
    // 이보다 작은 끝(−50dBFS)은 튀는 소리로 들리지 않는다
    private const float Quiet = .003f;

    /// <summary>다듬은 새 PCM. <paramref name="start"/> 초보다 짧은 소리면 빈 배열.</summary>
    public static short[] Prepare(ReadOnlySpan<short> raw, int rate, int channels, float start = 0f, RoomTone tone = RoomTone.Dry, bool soften = false, bool loop = false, SoundEnvelope envelope = default)
    {
        var frames = raw.Length / channels;
        var skip = Math.Min(frames, (int)(start * rate));
        var count = frames - skip;
        if (envelope.FadeEnd > 0f && envelope.FadeEnd < count / (float)rate)
            count = Math.Max(1, (int)MathF.Round(envelope.FadeEnd * rate));
        var pcm = raw.Slice(skip * channels, count * channels).ToArray();
        if (pcm.Length == 0) return pcm;
        if (soften) ClickSoftener.Apply(pcm, rate, channels);
        // 연사음은 첫 타격을 보존하고 뒤 절반만 줄여 다음 발을 덮지 않게 한다.
        if (count < frames - skip) Fade(pcm, channels, count / 2, fromStart: false);
        if (envelope.TargetPeak > 0f)
        {
            int peak = 0;
            foreach (var sample in pcm) peak = Math.Max(peak, Math.Abs((int)sample));
            if (peak > 0)
            {
                var gain = short.MaxValue * envelope.TargetPeak / peak;
                for (int i = 0; i < pcm.Length; i++) pcm[i] = (short)MathF.Round(pcm[i] * gain);
            }
        }
        if (loop) pcm = Seamless(pcm, rate, channels);
        else SmoothEdges(pcm, rate, channels);
        RoomAcoustics.AddReflections(pcm, rate, channels, tone);
        return pcm;
    }

    /// <summary>
    /// 파형 중간에서 시작하거나 끝나는 녹음의 양 끝을 0 으로 잇는다. 시작은 타격감이 무뎌지지 않게 1ms, 끝은 크게 울리는 중에 잘렸을수록 길게(5~60ms) 줄인다. 양 끝이 조용하면 그대로 둔다.
    /// </summary>
    public static void SmoothEdges(Span<short> pcm, int rate, int channels)
    {
        var frames = pcm.Length / channels;
        float first = 0f, tail = 0f;
        for (var c = 0; c < channels; c++) first = MathF.Max(first, MathF.Abs(pcm[c] / 32768f));
        foreach (var v in pcm[^(Math.Min(frames, Math.Max(1, rate / 500)) * channels)..]) tail = MathF.Max(tail, MathF.Abs(v / 32768f));
        if (first > Quiet) Fade(pcm, channels, Math.Min(frames / 4, rate / 1000), fromStart: true);
        if (tail > Quiet) Fade(pcm, channels, Math.Min(frames / 4, (int)(MathF.Min(.005f + .55f * tail, .06f) * rate)), fromStart: false);
    }

    /// <summary>
    /// 끝과 시작의 크기가 크게(12dB 넘게) 다른 반복음은 돌 때마다 푹 꺼지거나 튄다. 끝 0.1초를 시작에 겹쳐 잇고 그만큼 짧게 한다. 이미 이어지는 반복음은 그대로 돌려준다.
    /// </summary>
    public static short[] Seamless(short[] pcm, int rate, int channels)
    {
        var frames = pcm.Length / channels;
        int window = rate / 50, overlap = rate / 10;
        if (frames < overlap * 4) return pcm;
        float head = Rms(pcm.AsSpan(0, window * channels)), tail = Rms(pcm.AsSpan((frames - window) * channels));
        if (MathF.Max(head, tail) <= 4f * MathF.Min(head, tail)) return pcm;
        var result = pcm[..((frames - overlap) * channels)];
        for (var i = 0; i < overlap; i++)
        {
            // 서로 다른 소리를 겹치므로 제곱합이 일정하게 섞는다
            var (rise, fall) = MathF.SinCos((i + .5f) / overlap * MathF.PI / 2f);
            for (var c = 0; c < channels; c++)
                result[i * channels + c] = (short)Math.Clamp(MathF.Round(pcm[i * channels + c] * rise + pcm[(frames - overlap + i) * channels + c] * fall), short.MinValue, short.MaxValue);
        }
        return result;
    }

    private static void Fade(Span<short> pcm, int channels, int length, bool fromStart)
    {
        var frames = pcm.Length / channels;
        for (var i = 0; i < length; i++)
        {
            var gain = .5f - .5f * MathF.Cos(MathF.PI * i / length);
            var at = fromStart ? i : frames - 1 - i;
            for (var c = 0; c < channels; c++) pcm[at * channels + c] = (short)MathF.Round(pcm[at * channels + c] * gain);
        }
    }

    private static float Rms(ReadOnlySpan<short> pcm)
    {
        var sum = 0.0;
        foreach (var v in pcm) sum += (double)v * v;
        return MathF.Sqrt((float)(sum / pcm.Length));
    }
}
