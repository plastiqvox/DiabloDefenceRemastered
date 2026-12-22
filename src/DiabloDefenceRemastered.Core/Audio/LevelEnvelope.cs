using System.Runtime.InteropServices;

namespace DiabloDefenceRemastered.Core.Audio;

/// <summary>
/// 소리 파일의 틱(1/60초)별 최대 크기(0..1). 겹칠 때의 합을 미리 어림하는 데만 쓰고(<see cref="MixBalance"/>) 소리 고르기에는 쓰지 않는다.
/// </summary>
public sealed class LevelEnvelope(float[] peaks)
{
    public int Ticks => peaks.Length;

    /// <summary><paramref name="at"/> 틱부터 <paramref name="ahead"/> 틱 뒤까지에서 가장 큰 값. 끝난 뒤는 0.</summary>
    public float Max(double at, double ahead, bool looped)
    {
        if (peaks.Length == 0) return 0f;
        var max = 0f;
        for (var i = (long)Math.Max(0, at); i <= at + ahead; i++)
        {
            if (!looped && i >= peaks.Length) break;
            max = MathF.Max(max, peaks[i % peaks.Length]);
        }
        return max;
    }

    public static LevelEnvelope FromPcm(ReadOnlySpan<short> pcm, int rate, int channels)
    {
        var block = Math.Max(1, rate / SoundMixer.TicksPerSecond) * channels;
        var peaks = new float[(pcm.Length + block - 1) / block];
        for (var t = 0; t < peaks.Length; t++)
        {
            var max = 0;
            foreach (var s in pcm.Slice(t * block, Math.Min(block, pcm.Length - t * block))) max = Math.Max(max, Math.Abs((int)s));
            peaks[t] = max / 32768f;
        }
        return new LevelEnvelope(peaks);
    }

    /// <summary>16비트 PCM WAV 에서. 다른 형식이면 null.</summary>
    public static LevelEnvelope? FromWav(ReadOnlySpan<byte> bytes) =>
        WavLayout.Find(bytes) is { Format: WavLayout.Pcm, Bits: 16 } w
            ? FromPcm(MemoryMarshal.Cast<byte, short>(bytes.Slice(w.DataAt, w.DataLength & ~1)), w.Rate, w.Channels)
            : null;
}

/// <summary>재생 중인 소리 하나의 지금 크기. 재생 위치는 앱 틱으로 센다(장치 상태를 묻지 않는다).</summary>
public sealed class LevelCursor(string file, LevelEnvelope envelope, float pitch = 1f, float pan = 0f, bool looped = false, bool mono = true)
{
    // 음량 변화가 실제 출력에 닿기까지 한두 틱 걸린다. 그만큼 앞의 크기를 미리 본다
    private const float Ahead = 2f;

    private float _side = Side(pan, mono);
    private double _at;

    public string File => file;
    public float Level => envelope.Max(_at, Ahead * pitch, looped) * _side;
    /// <summary>좌우가 바뀌었다. 한쪽으로 쏠릴수록 그쪽 스피커에서는 더 크다.</summary>
    public void SetPan(float value) => _side = Side(value, mono);
    private static float Side(float pan, bool mono) =>
        (mono ? StereoPan.Mono(pan) : StereoPan.Stereo(pan)) is var (left, right) ? MathF.Max(left, right) : 1f;
    public void Advance(long ticks) => _at += ticks * (double)pitch;
}
