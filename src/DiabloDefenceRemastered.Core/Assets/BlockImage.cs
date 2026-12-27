using System.Buffers.Binary;
using System.IO.Compression;

namespace DiabloDefenceRemastered.Core.Assets;

/// <summary>
/// 그래픽 카드가 압축된 채로 읽는 그림(<c>.bc3</c>, 4×4 픽셀마다 16바이트라 RGBA 의 1/4). 색은 이미 알파를 곱해 두었다.
/// 파일은 머리(표식 4바이트, 폭, 높이) 뒤에 블록을 바이트 자리별로 모아 Brotli 로 묶은 것이다. 같은 자리끼리 모으면 더 작아진다.
/// </summary>
public static class BlockImage
{
    public const string Extension = ".bc3";
    public const int BlockBytes = 16;
    private const uint Magic = 0x5A334342;   // "BC3Z"
    private const int Header = 12;

    public static bool Matches(string path) => path.EndsWith(Extension, StringComparison.Ordinal);

    public static byte[] Pack(byte[] blocks, int width, int height, CompressionLevel level = CompressionLevel.SmallestSize)
    {
        if (width % 4 != 0 || height % 4 != 0 || blocks.Length != width * height) throw new ArgumentException($"블록 크기 불일치 {width}×{height} {blocks.Length}");
        using var file = new MemoryStream();
        Span<byte> head = stackalloc byte[Header];
        BinaryPrimitives.WriteUInt32LittleEndian(head, Magic);
        BinaryPrimitives.WriteInt32LittleEndian(head[4..], width);
        BinaryPrimitives.WriteInt32LittleEndian(head[8..], height);
        file.Write(head);
        using (var packed = new BrotliStream(file, level, leaveOpen: true)) packed.Write(Planes(blocks, gather: true));
        return file.ToArray();
    }

    public static (byte[] Blocks, int Width, int Height) Unpack(byte[] file)
    {
        if (file.Length < Header || BinaryPrimitives.ReadUInt32LittleEndian(file) != Magic) throw new InvalidDataException("압축 그림 표식이 없다");
        int width = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(4)), height = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(8));
        if (width is <= 0 or > 16384 || height is <= 0 or > 16384 || width % 4 != 0 || height % 4 != 0) throw new InvalidDataException($"압축 그림 크기 {width}×{height}");
        var planes = new byte[width * height];
        using var packed = new BrotliStream(new MemoryStream(file, Header, file.Length - Header), CompressionMode.Decompress);
        packed.ReadExactly(planes);
        return (Planes(planes, gather: false), width, height);
    }

    /// <summary>파일의 폭·높이(머리만 읽는다).</summary>
    public static Int2 ReadSize(string path)
    {
        using var file = File.OpenRead(path);
        Span<byte> head = stackalloc byte[Header];
        if (file.ReadAtLeast(head, Header, throwOnEndOfStream: false) < Header || BinaryPrimitives.ReadUInt32LittleEndian(head) != Magic) throw new InvalidDataException("압축 그림 표식이 없다");
        return new Int2(BinaryPrimitives.ReadInt32LittleEndian(head[4..]), BinaryPrimitives.ReadInt32LittleEndian(head[8..]));
    }

    internal static byte[] Planes(byte[] data, bool gather)
    {
        var result = new byte[data.Length];
        for (int plane = 0, at = 0; plane < BlockBytes; plane++)
            for (int i = plane; i < data.Length; i += BlockBytes, at++)
                if (gather) result[at] = data[i];
                else result[i] = data[at];
        return result;
    }
}
