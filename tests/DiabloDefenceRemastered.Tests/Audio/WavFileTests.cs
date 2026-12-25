using System.Buffers.Binary;
using System.Text;
using DiabloDefenceRemastered.Core.Audio;

namespace DiabloDefenceRemastered.Tests.Audio;

/// <summary>WAV 읽기(<c>WavFile</c>): 덩어리 순회와 비트 깊이.</summary>
public class WavFileTests
{
    private static readonly double[] Wanted = [0, .5, -.5, .25, -1, .75];

    private static byte[] Chunk(string id, byte[] body, int? length = null)
    {
        var bytes = new byte[8 + body.Length + (body.Length & 1)];
        Encoding.ASCII.GetBytes(id, bytes);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4), length ?? body.Length);
        body.CopyTo(bytes, 8);
        return bytes;
    }

    private static byte[] Format(int format, int bits, int channels, bool extensible = false)
    {
        var b = new byte[extensible ? 40 : 16];
        BinaryPrimitives.WriteUInt16LittleEndian(b, (ushort)(extensible ? 0xFFFE : format));
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(2), (ushort)channels);
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(4), 44100);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(14), (ushort)bits);
        if (extensible) BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(24), (ushort)format);
        return b;
    }

    private static byte[] Data(int bits) => [.. Wanted.SelectMany(v => bits switch
    {
        8 => new[] { (byte)(128 + v * 127) },
        16 => BitConverter.GetBytes((short)(v * 32767)),
        24 => BitConverter.GetBytes((int)(v * 8388607))[..3],
        _ => BitConverter.GetBytes((float)v),
    })];

    private static byte[] Wav(params byte[][] chunks) => [.. "RIFF"u8, .. BitConverter.GetBytes(4 + chunks.Sum(c => c.Length)), .. "WAVE"u8, .. chunks.SelectMany(c => c)];

    [Theory]
    [InlineData(1, 8, 1, false)]
    [InlineData(1, 16, 1, false)]
    [InlineData(1, 16, 2, false)]
    [InlineData(1, 24, 2, false)]
    [InlineData(3, 32, 1, false)]
    [InlineData(1, 24, 1, true)]
    [InlineData(3, 32, 2, true)]
    public void Reads_AnyDepth_AroundOddMetadataChunks(int format, int bits, int channels, bool extensible)
    {
        // 홀수 길이 LIST·bext 가 fmt 앞뒤와 data 뒤에 있어도 data 만 읽는다
        var wav = WavFile.Read(Wav(Chunk("bext", new byte[603]), Chunk("fmt ", Format(format, bits, channels, extensible)),
            Chunk("LIST", Encoding.ASCII.GetBytes("INFOISFT\u0005\0\0\0abcde")), Chunk("data", Data(bits)), Chunk("LIST", new byte[7])));
        Assert.Equal((44100, channels, Wanted.Length), (wav.Rate, wav.Channels, wav.Samples.Length));
        for (var i = 0; i < Wanted.Length; i++)
        {
            Assert.InRange(wav.Samples[i], Wanted[i] - .01, Wanted[i] + .01);
            Assert.InRange(wav.ToPcm16()[i], Wanted[i] * 32768 - 330, Wanted[i] * 32768 + 330);
        }
    }

    [Fact]
    public void Pcm16_IsLossless()
    {
        var all = Enumerable.Range(short.MinValue, 65536).Select(v => (short)v).ToArray();
        var wav = WavFile.Read(Wav(Chunk("fmt ", Format(1, 16, 1)), Chunk("data", [.. all.SelectMany(BitConverter.GetBytes)])));
        Assert.Equal(all, wav.ToPcm16());
    }

    [Fact]
    public void WrongLengths_ReadToEndOfFile_BadFilesThrow()
    {
        var streamed = Wav(Chunk("fmt ", Format(1, 16, 1)), Chunk("data", Data(16), length: -1));
        Assert.Equal(Wanted.Length, WavFile.Read(streamed).Samples.Length);
        Assert.Throws<InvalidDataException>(() => { WavFile.Read(Wav(Chunk("fmt ", Format(1, 16, 1)))); });   // data 없음
        Assert.Throws<InvalidDataException>(() => { WavFile.Read(Wav(Chunk("fmt ", Format(2, 4, 1)), Chunk("data", new byte[8]))); });   // ADPCM
        Assert.Throws<InvalidDataException>(() => { WavFile.Read("OggS0000WAVE"u8); });
        var loud = WavFile.Read(Wav(Chunk("fmt ", Format(3, 32, 1)), Chunk("data", [.. BitConverter.GetBytes(3f), .. BitConverter.GetBytes(float.NaN)])));
        Assert.Equal([short.MaxValue, 0], loud.ToPcm16());   // 넘친 float 는 자르고 숫자가 아닌 값은 0
    }
}
