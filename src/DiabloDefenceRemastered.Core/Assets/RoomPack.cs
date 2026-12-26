using System.Buffers;
using System.IO.Compression;

namespace DiabloDefenceRemastered.Core.Assets;

/// <summary>
/// 줄여서 담은 방 메시(<c>R3D3</c>, tools/Room3D/roompack.py)의 재질 하나. 길이(int) 뒤에 정점의 위치·법선·접선·UV 를 값끼리 모으고 인덱스를 이어 zlib 으로 묶었다.
/// 풀면 R3D2 와 한 바이트도 다르지 않다.
/// </summary>
public static class RoomPack
{
    public const int VertexBytes = 48;
    private static readonly (int At, int Size)[] Groups = [(0, 12), (12, 12), (24, 16), (40, 8)];

    public static void ReadPart(Stream file, Span<byte> vertices, Span<byte> indices)
    {
        if (vertices.Length % VertexBytes != 0) throw new ArgumentException("정점 크기 불일치");
        Span<byte> head = stackalloc byte[4];
        file.ReadExactly(head);
        int size = System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(head);
        if (size < 0 || size > file.Length - file.Position) throw new InvalidDataException("방 메시가 잘렸다");
        var packed = ArrayPool<byte>.Shared.Rent(size);
        var flat = ArrayPool<byte>.Shared.Rent(vertices.Length);
        try
        {
            file.ReadExactly(packed, 0, size);
            using var body = new ZLibStream(new MemoryStream(packed, 0, size), CompressionMode.Decompress);
            body.ReadExactly(flat, 0, vertices.Length);
            body.ReadExactly(indices);
            if (body.ReadByte() >= 0) throw new InvalidDataException("방 메시의 재질 크기가 맞지 않는다");
            int count = vertices.Length / VertexBytes;
            foreach (var (at, width) in Groups)
            {
                var from = flat.AsSpan(at * count, width * count);
                for (int i = 0; i < count; i++) from.Slice(i * width, width).CopyTo(vertices[(i * VertexBytes + at)..]);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(packed);
            ArrayPool<byte>.Shared.Return(flat);
        }
    }
}
