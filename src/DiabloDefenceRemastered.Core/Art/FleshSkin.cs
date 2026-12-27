using System.Buffers.Binary;
using System.IO.Compression;
using System.Numerics;
using DiabloDefenceRemastered.Core.Assets;

namespace DiabloDefenceRemastered.Core.Art;

/// <summary>
/// 3D 몸에 입히는 그림 한 장(BC3). 작게 볼 때 쓰는 줄인 그림까지 모두 담아 그래픽 메모리에 그대로 올린다. 색에 알파를 곱하지 않았다: 살결의 알파는 젖은 정도다.
/// 파일(<c>own/bosses/morden.skins</c>)은 표식·장 수·폭과 높이 뒤에 모든 블록을 <see cref="BlockImage"/> 처럼 바이트 자리별로 모아 Brotli 로 줄인 것이다.
/// </summary>
public sealed record FleshSkin(int Width, int Height, byte[][] Levels)
{
    public const string File = "own/bosses/morden.skins";
    private const uint Magic = 0x314E4B53;   // "SKN1"

    /// <summary>1×1 까지 줄여 가는 단계의 수.</summary>
    public static int LevelCount(int width, int height) => 1 + BitOperations.Log2((uint)Math.Max(width, height));
    public static (int Width, int Height) SizeOf(int width, int height, int level) => (Math.Max(1, width >> level), Math.Max(1, height >> level));
    private static int Bytes((int Width, int Height) size) => ((size.Width + 3) / 4) * ((size.Height + 3) / 4) * BlockImage.BlockBytes;

    public static byte[] Pack(IReadOnlyList<FleshSkin> skins)
    {
        using var file = new MemoryStream();
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(number, Magic);
        file.Write(number);
        foreach (int value in (int[])[skins.Count, .. skins.SelectMany(s => (int[])[s.Width, s.Height])])
        {
            BinaryPrimitives.WriteInt32LittleEndian(number, value);
            file.Write(number);
        }
        foreach (var skin in skins)
            for (int level = 0; level < LevelCount(skin.Width, skin.Height); level++)
                if (skin.Levels[level].Length != Bytes(SizeOf(skin.Width, skin.Height, level))) throw new ArgumentException($"{skin.Width}×{skin.Height} 그림의 {level}단계 크기 불일치");
        using (var packed = new BrotliStream(file, CompressionLevel.SmallestSize, leaveOpen: true))
            packed.Write(BlockImage.Planes([.. skins.SelectMany(s => s.Levels).SelectMany(l => l)], gather: true));
        return file.ToArray();
    }

    public static FleshSkin[] Read(byte[] file)
    {
        int Head(int i) => BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(4 + i * 4));
        if (file.Length < 8 || BinaryPrimitives.ReadUInt32LittleEndian(file) != Magic) throw new InvalidDataException("살결 파일이 아니다");
        int count = Head(0);
        if (count is <= 0 or > 64 || file.Length < 8 + count * 8) throw new InvalidDataException($"살결 {count}장");
        var sizes = Enumerable.Range(0, count).Select(i => (Width: Head(1 + i * 2), Height: Head(2 + i * 2))).ToArray();
        if (sizes.Any(s => s.Width is <= 0 or > 4096 || s.Height is <= 0 or > 4096 || (s.Width | s.Height) % 4 != 0)) throw new InvalidDataException("살결의 크기가 잘못됐다");
        var planes = new byte[sizes.Sum(s => Enumerable.Range(0, LevelCount(s.Width, s.Height)).Sum(l => Bytes(SizeOf(s.Width, s.Height, l))))];
        using (var packed = new BrotliStream(new MemoryStream(file, 8 + count * 8, file.Length - 8 - count * 8), CompressionMode.Decompress)) packed.ReadExactly(planes);
        var blocks = BlockImage.Planes(planes, gather: false);
        int at = 0;
        return [.. sizes.Select(s => new FleshSkin(s.Width, s.Height, [.. Enumerable.Range(0, LevelCount(s.Width, s.Height)).Select(l =>
        {
            int size = Bytes(SizeOf(s.Width, s.Height, l));
            at += size;
            return blocks[(at - size)..at];
        })]))];
    }
}
