using System.IO.Compression;
using System.Text;
using DiabloDefenceRemastered.Core.Art;

namespace DiabloDefenceRemastered.Tests.Art;

/// <summary>실시간 3D 주인공의 메시 읽기와 자세 풀이. 파일의 꼴이 도구와 게임 사이의 약속이라 작은 메시를 손으로 적어 본다.</summary>
public class HeroMeshTests
{
    private const int Bones = 7;

    /// <summary>
    /// 장 두 개짜리 서기와 한 장짜리 맞기. 부품은 둘이다: 가슴에 매단 세모(늘 보임)와, 가슴과 손목이 반씩 나눠 끄는 세모(등 쪽에서만 보이는 깃).
    /// 둘째 장에서 손목 뼈만 오른쪽으로 8 옮긴다.
    /// </summary>
    private static MemoryStream File(string magic = "CRW4")
    {
        var raw = new MemoryStream();
        using (var w = new BinaryWriter(raw, Encoding.UTF8, leaveOpen: true))
        {
            void Point(float x, float y, float z) { w.Write(x); w.Write(y); w.Write(z); }
            void Axes(float x, float y, float z) { Point(x, y, z); Point(1, 0, 0); Point(0, 1, 0); Point(0, 0, 1); }
            w.Write(Encoding.ASCII.GetBytes(magic));
            w.Write(1.5f); w.Write(2f); w.Write(80f);                       // 세로 늘임, 크기, 수정까지의 길이
            w.Write(2);
            foreach (var (name, frames, step, loop) in new[] { ("idle", 2, .1f, 1f), ("response", 1, 0f, 0f) })
            {
                w.Write((byte)name.Length); w.Write(Encoding.UTF8.GetBytes(name));
                w.Write(frames); w.Write(step); w.Write(loop); w.Write(1f); w.Write(0f); w.Write(0f);
            }
            w.Write(Bones);
            for (int cell = 0; cell < 3; cell++)
            {
                for (int b = 0; b < Bones; b++) Axes(b == 3 && cell == 1 ? 8 : 0, 0, b == 4 ? 5 : 0);
                w.Write(CapeBody.Capsules);
                for (int k = 0; k < CapeBody.Capsules; k++) { Point(0, 0, 0); Point(0, 0, 1); w.Write(1f); w.Write(1f); Point(0, 0, 0); }
                w.Write(0f); w.Write(0f); w.Write((byte)0); w.Write((byte)0);
                for (int side = 0; side < 16; side++) w.Write((byte)(side % 8));
            }
            w.Write(2); w.Write(2); w.Write(1);                             // 망토: 두 줄 두 칸, 한 줄이 몸에 붙음
            Axes(0, 0, 0);
            Point(-1, -1, 60); Point(1, -1, 60); Point(-1, -2, 40); Point(1, -2, 40);
            w.Write(2);
            Part(1, feather: false, show: 0xFF, bones: [0]);
            Part(2, feather: true, show: 1 << 4, bones: [0, 3]);

            void Part(int ident, bool feather, byte show, byte[] bones)
            {
                w.Write((ushort)ident); w.Write((byte)0); w.Write((byte)(feather ? 1 : 0));
                w.Write(3); w.Write(3);
                for (int cell = 0; cell < 3; cell++) w.Write(show);
                w.Write([160, 80, 40]);
                foreach (var corner in new ushort[] { 0, 1, 2 }) w.Write(corner);
                w.Write((byte)0);
                foreach (var uv in new ushort[] { 0, 0, 65535, 0, 0, 65535 }) w.Write(uv);
                w.Write((byte)bones.Length); w.Write(bones);
                for (int b = 0; b < bones.Length; b++)
                {
                    foreach (var _ in new int[3]) w.Write((byte)(bones.Length == 1 ? 255 : b == 0 ? 127 : 128));
                    foreach (var (x, y, z) in new[] { (0, 0, 0), (4, 0, 0), (0, 4, 10) }) { w.Write((short)(x * 400)); w.Write((short)(y * 400)); w.Write((short)(z * 400)); }
                }
                w.Write((byte)0);
            }
        }
        var zipped = new MemoryStream();
        using (var zip = new GZipStream(zipped, CompressionLevel.Fastest, leaveOpen: true)) zip.Write(raw.ToArray());
        zipped.Position = 0;
        return zipped;
    }

    [Fact]
    public void Read_MotionsFollowOneAnother()
    {
        var mesh = HeroMesh.Read(File());
        Assert.Equal(["idle", "response"], mesh.Motions.Select(m => m.Name));
        Assert.Equal((0, 2, .1f, true), (mesh.Find("idle")!.First, mesh.Find("idle")!.Frames, mesh.Find("idle")!.Step, mesh.Find("idle")!.Loop));
        Assert.Equal((2, 1, 0f, false), (mesh.Find("response")!.First, mesh.Find("response")!.Frames, mesh.Find("response")!.Step, mesh.Find("response")!.Loop));
        Assert.Null(mesh.Find("dash"));
        Assert.Null(mesh.Find(null));
        Assert.Equal((2, 2, 1, 4), (mesh.CapeRows, mesh.CapeColumns, mesh.CapePinned, mesh.Cape.Length));
        Assert.Throws<InvalidDataException>(() => HeroMesh.Read(File("CRW3")));
    }

    /// <summary>방향 열은 스프라이트와 같다: 0 = 남쪽에서 시계 방향으로 여덟. 몸의 앞이 그쪽을 봐야 한다.</summary>
    [Fact]
    public void ToScreen_FrontPointsWhereTheColumnFaces()
    {
        var mesh = HeroMesh.Read(File());
        for (int dir = 0; dir < 8; dir++)
        {
            var facing = FacingMath.FromColumn(dir, 8);                       // 화면에서 본 쪽. 바닥은 위아래로 반만 보인다
            var front = mesh.ToScreen(Vector3.UnitY, dir);
            Assert.Equal(mesh.Size, new Vector2(front.X, 2f * front.Y).Length(), 3);
            Assert.Equal(0f, Vector2.Distance(facing, Vector2.Normalize(new Vector2(front.X, -front.Y))), 3);
        }
        Assert.Equal(.8660254f * 1.5f * 2f, mesh.ToScreen(Vector3.UnitZ, 3).Y, 3);
    }

    [Fact]
    public void Pose_ShowsOnlyThePartsOfThatSide_AndBlendsBones()
    {
        var mesh = HeroMesh.Read(File());
        Assert.Equal((3, 3), mesh.Pose(0, 0, default, default, 0f));
        Assert.Equal([1u << 8 | 160, 1u << 8 | 80, 1u << 8 | 40], mesh.Kinds[..3].ToArray());

        Assert.Equal((6, 6), mesh.Pose(1, 4, default, default, 0f));         // 등을 보이면 깃까지
        Assert.Equal([0, 1, 2, 3, 4, 5], mesh.Corners[..6]);
        Assert.Equal(0xFF000000u | 2u << 8 | 160, mesh.Kinds[3]);
        // 등 쪽 카메라에서는 몸의 오른쪽이 화면의 오른쪽이다. 손목을 8 옮기면 반을 나눠 끄는 깃만 4 따라간다
        Assert.Equal(0f, mesh.Points[0].X, 2);
        Assert.Equal(8f * 128 / 255 * mesh.Size, mesh.Points[3].X, 2);
        Assert.Equal((4f + 8f * 128 / 255) * mesh.Size, mesh.Points[4].X, 2);
        Assert.Equal(new Vector2(0f, 1f), mesh.Pictures[2]);
        Assert.Equal(new Vector3(0f, 0f, 85f), mesh.Gem(0));
    }

    [Fact]
    public void Pose_AllocatesNothing()
    {
        var mesh = HeroMesh.Read(File());
        mesh.Pose(1, 4, default, default, 0f);
        _ = mesh.Find("response");
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 64; i++) { mesh.Pose(i % 3, i % 8, default, default, i); _ = mesh.Find("response"); }
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
