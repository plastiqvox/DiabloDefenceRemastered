using System.IO.Compression;
using System.Text;
using DiabloDefenceRemastered.Core.Assets;
using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Assets;

/// <summary>줄여서 담은 방 메시(<c>R3D3</c>)와 저장소에 든 두 바깥 방.</summary>
public sealed class RoomPackTests
{
    private static MemoryStream Pack(byte[] vertices, byte[] indices)
    {
        using var body = new MemoryStream();
        using (var zip = new ZLibStream(body, CompressionLevel.Fastest, leaveOpen: true))
        {
            foreach (var (at, size) in new[] { (0, 12), (12, 12), (24, 16), (40, 8) })
                for (int i = 0; i < vertices.Length; i += RoomPack.VertexBytes) zip.Write(vertices, i + at, size);
            zip.Write(indices);
        }
        var file = new MemoryStream();
        file.Write(BitConverter.GetBytes((int)body.Length));
        file.Write(body.ToArray());
        file.WriteByte(0x7F);   // 다음 재질의 첫 바이트
        file.Position = 0;
        return file;
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(3, 3)]
    [InlineData(700, 1200)]
    public void Packed_parts_come_back_unchanged(int vertices, int indices)
    {
        var random = new Random(5);
        byte[] verts = new byte[vertices * RoomPack.VertexBytes], idx = new byte[indices * 4];
        random.NextBytes(verts);
        random.NextBytes(idx);
        using var file = Pack(verts, idx);
        byte[] v = new byte[verts.Length], i = new byte[idx.Length];
        RoomPack.ReadPart(file, v, i);
        Assert.Equal(verts, v);
        Assert.Equal(idx, i);
        Assert.Equal(0x7F, file.ReadByte());
    }

    [Fact]
    public void Parts_of_another_size_are_rejected()
    {
        using var file = Pack(new byte[96], new byte[12]);
        Assert.Throws<InvalidDataException>(() => RoomPack.ReadPart(file, new byte[48], new byte[12]));
        file.Position = 0;
        Assert.Throws<EndOfStreamException>(() => RoomPack.ReadPart(file, new byte[144], new byte[12]));
        file.Position = 0;
        file.SetLength(file.Length - 4);
        Assert.Throws<InvalidDataException>(() => RoomPack.ReadPart(file, new byte[96], new byte[12]));
    }

    /// <summary>GitHub 은 100MB 가 넘는 파일을 받지 않고 50MB 부터 경고한다.</summary>
    [Theory]
    [InlineData("forest_road")]
    [InlineData("isle")]
    public void Shipped_rooms_are_packed_and_whole(string name)
    {
        using var file = File.OpenRead(Path.Combine(RealData.RepoRoot(), "src", "DiabloDefenceRemastered", "OwnAssets", "r3d", name, "room.r3d"));
        Assert.InRange(file.Length, 1, 50_000_000);
        using var r = new BinaryReader(file, Encoding.UTF8);
        Assert.Equal("R3D3", Encoding.ASCII.GetString(r.ReadBytes(4)));
        Assert.Equal(0, r.ReadInt32());
        int parts = r.ReadInt32();
        Assert.True(parts > 10);
        for (int p = 0; p < parts; p++)
        {
            for (int s = 0; s < 3; s++) r.ReadBytes(r.ReadInt32());
            r.ReadBytes(20);
            int nv = r.ReadInt32(), ni = r.ReadInt32();
            byte[] verts = new byte[nv * RoomPack.VertexBytes], idx = new byte[ni * 4];
            RoomPack.ReadPart(file, verts, idx);
            for (int i = 0; i < idx.Length; i += 4) Assert.InRange(BitConverter.ToInt32(idx, i), 0, nv - 1);
        }
        Assert.Equal(file.Length, file.Position);
    }
}
