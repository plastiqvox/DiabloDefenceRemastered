namespace DiabloDefenceRemastered.Core.Audio;

/// <summary>
/// 녹화용 방 잔향. 되먹임 지연선 여덟 개를 서로 섞어 울림이 고르게 잦아들게 한다. 실시간 재생은 OpenAL 의 잔향을 쓴다(게임 <c>DeviceReverb</c>).
/// 크기와 길이는 장치 출력을 재어 맞췄다.
/// </summary>
public static class ReverbTail
{
    /// <summary>직접음 뒤에 울림이 시작되는 시간(초).</summary>
    public const float Delay = .02f;
    /// <summary>울림의 고역 배율. 돌벽 울림이 쇳소리로 들리지 않게 조금 낮춘다.</summary>
    public const float HighGain = .7f;

    // 서로 나누어떨어지지 않는 지연(48kHz 표본)
    private static readonly int[] Lines = [1423, 1801, 2137, 2503, 2917, 3307, 3691, 4099];

    /// <summary><paramref name="send"/>(모노)의 울림을 <paramref name="stereo"/>(엇갈림)에 더한다. <paramref name="decayAt"/> = 그 표본 시각의 울림 길이(초).</summary>
    public static void Add(float[] send, float[] stereo, int rate, ReverbDef rules, Func<int, float> decayAt)
    {
        if (rules.Level <= 0f) return;
        var lines = new float[Lines.Length][];
        for (var i = 0; i < lines.Length; i++) lines[i] = new float[Lines[i] * rate / 48000];
        var at = new int[lines.Length];
        var low = new float[lines.Length];
        var feed = new float[lines.Length];
        var damp = new float[lines.Length];
        var read = new float[lines.Length];
        var wait = (int)(Delay * rate);
        float decay = -1f, input = 0f;
        var inputLow = 1f - MathF.Exp(-MathF.Tau * 5000f / rate);
        for (var n = 0; n < send.Length; n++)
        {
            if (n % 800 == 0 && decayAt(n) is var d && d != decay)
            {
                decay = d;
                for (var i = 0; i < lines.Length; i++)
                {
                    // 한 바퀴에 줄어드는 양. 고역은 HighDecay 만큼 더 빨리 잦아들게 1차 저역 필터를 건다
                    var seconds = lines[i].Length / (float)rate;
                    feed[i] = MathF.Pow(10f, -3f * seconds / decay);
                    var high = MathF.Pow(10f, -3f * seconds / (decay * rules.HighDecay)) / feed[i];
                    damp[i] = Damping(high, 5000f / rate);
                }
            }
            var dry = n >= wait ? send[n - wait] : 0f;
            input += (dry - input) * inputLow;
            var x = input + (dry - input) * HighGain;
            var sum = 0f;
            float left = 0f, right = 0f;
            for (var i = 0; i < lines.Length; i++)
            {
                var v = lines[i][at[i]];
                low[i] = v + (low[i] - v) * damp[i];
                read[i] = low[i] * feed[i];
                sum += read[i];
                if ((i & 1) == 0) left += (i & 2) == 0 ? v : -v; else right += (i & 2) == 0 ? v : -v;
            }
            sum *= 2f / lines.Length;
            for (var i = 0; i < lines.Length; i++)
            {
                lines[i][at[i]] = x * ((i & 1) == 0 ? 1f : -1f) + read[i] - sum;
                if (++at[i] == lines[i].Length) at[i] = 0;
            }
            stereo[n * 2] += left * rules.Level * Scale;
            stereo[n * 2 + 1] += right * rules.Level * Scale;
        }
    }

    // 장치 잔향과 크기를 맞춘 값
    private const float Scale = .22f;

    // y = v + (y' − v)·a 가 주파수 f(표본율 대비)에서 크기 gain 이 되는 a
    private static float Damping(float gain, float f)
    {
        var g = gain * gain;
        if (g >= .9999f) return 0f;
        var c = MathF.Cos(MathF.Tau * f);
        var b = (1f - g * c) / (1f - g);
        return Math.Clamp(b - MathF.Sqrt(MathF.Max(0f, b * b - 1f)), 0f, .99f);
    }
}
