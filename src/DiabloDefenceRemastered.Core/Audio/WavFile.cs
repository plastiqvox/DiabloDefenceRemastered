using System.Buffers.Binary;

namespace DiabloDefenceRemastered.Core.Audio;

/// <summary>
/// WAV 읽기(2026-12-22). 실시간 재생과 녹화가 함께 쓴다. 8·16·24비트 PCM 과 32비트 IEEE float 를 −1..1 표본으로 바꾼다.
/// 머리글 길이를 44바이트로 가정하지 않고 덩어리를 차례로 찾는다(<see cref="WavLayout"/>).
/// </summary>
public sealed class WavFile
{
    public required int Rate { get; init; }
    public required int Channels { get; init; }
    /// <summary>채널이 엇갈린 표본(−1..1).</summary>
    public required float[] Samples { get; init; }

    /// <exception cref="InvalidDataException">WAV 가 아니거나 못 읽는 형식.</exception>
    public static WavFile Read(ReadOnlySpan<byte> bytes)
    {
        if (WavLayout.Find(bytes) is not { } wav) throw new InvalidDataException("RIFF/WAVE 의 fmt·data 를 찾지 못했다");
        var size = wav.Bits / 8;
        if (!(wav.Format == WavLayout.Pcm && wav.Bits is 8 or 16 or 24 || wav.Format == WavLayout.Float && wav.Bits == 32))
            throw new InvalidDataException($"못 읽는 형식 format={wav.Format} bits={wav.Bits}");
        var data = bytes.Slice(wav.DataAt, wav.DataLength);
        var samples = new float[data.Length / (size * wav.Channels) * wav.Channels];
        for (var i = 0; i < samples.Length; i++)
        {
            var at = data[(i * size)..];
            samples[i] = size switch
            {
                1 => (at[0] - 128) / 128f,
                2 => BinaryPrimitives.ReadInt16LittleEndian(at) / 32768f,
                3 => (at[0] | at[1] << 8 | (sbyte)at[2] << 16) / 8388608f,
                _ => BinaryPrimitives.ReadSingleLittleEndian(at) is var v && float.IsFinite(v) ? v : 0f,
            };
        }
        return new WavFile { Rate = wav.Rate, Channels = wav.Channels, Samples = samples };
    }

    /// <summary>MonoGame 에 넘길 16비트 표본. 16비트 파일이면 원본과 똑같다.</summary>
    public short[] ToPcm16()
    {
        var pcm = new short[Samples.Length];
        for (var i = 0; i < pcm.Length; i++) pcm[i] = (short)Math.Clamp(MathF.Round(Samples[i] * 32768f), short.MinValue, short.MaxValue);
        return pcm;
    }
}

/// <summary>WAV 덩어리를 차례로 읽어 찾은 형식과 data 자리. <c>LIST</c>·<c>bext</c> 같은 다른 덩어리는 건너뛰고 홀수 길이 덩어리 뒤의 채움 1바이트도 센다.</summary>
public readonly record struct WavLayout(int Format, int Rate, int Channels, int Bits, int DataAt, int DataLength)
{
    public const int Pcm = 1, Float = 3;
    private const int Extensible = 0xFFFE;

    public static WavLayout? Find(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 12 || !bytes[..4].SequenceEqual("RIFF"u8) || !bytes.Slice(8, 4).SequenceEqual("WAVE"u8)) return null;
        var found = new WavLayout(0, 0, 0, 0, -1, 0);
        for (long at = 12; at + 8 <= bytes.Length;)
        {
            var chunk = bytes[(int)at..];
            long length = BinaryPrimitives.ReadUInt32LittleEndian(chunk[4..]);
            var body = chunk[8..(int)Math.Min(chunk.Length, 8 + length)];   // 길이가 틀린 덩어리는 파일 끝까지
            if (chunk[..4].SequenceEqual("fmt "u8) && body.Length >= 16)
            {
                int format = BinaryPrimitives.ReadUInt16LittleEndian(body);
                if (format == Extensible && body.Length >= 26) format = BinaryPrimitives.ReadUInt16LittleEndian(body[24..]);   // 하위 형식의 앞 2바이트가 실제 형식
                found = found with
                {
                    Format = format, Channels = BinaryPrimitives.ReadUInt16LittleEndian(body[2..]),
                    Rate = BinaryPrimitives.ReadInt32LittleEndian(body[4..]), Bits = BinaryPrimitives.ReadUInt16LittleEndian(body[14..]),
                };
            }
            else if (chunk[..4].SequenceEqual("data"u8) && found.DataAt < 0) found = found with { DataAt = (int)at + 8, DataLength = body.Length };
            at += 8 + length + (length & 1);
        }
        return found.DataAt < 0 || found.Rate <= 0 || found.Channels is < 1 or > 2 ? null : found;
    }
}
