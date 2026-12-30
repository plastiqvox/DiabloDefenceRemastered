using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Art;

/// <summary>모르덴의 3D 몸이 동작의 모든 장을 담고 있는지, 장이 바뀔 때만 자세를 풀고 배만 따로 흔들리는지.</summary>
public sealed class FleshMeshTests
{
    private static byte[] Own(string file) => File.ReadAllBytes(Path.Combine(RealData.RepoRoot(), "src", "DiabloDefenceRemastered", "OwnAssets", file["own/".Length..]));
    private static readonly FleshMesh Mesh = FleshMesh.Read(new MemoryStream(Own(FleshMesh.File)));
    private static readonly Vector2 Origin = new Vector2(84f, 112f) * CryptSheet.Morden.Density;

    // 원화의 대기 첫 장에서 잰 방향별 키(발 기준점 위로, 월드 px).
    private static readonly float[] Tall = [72.3f, 66.7f, 67.7f, 69.7f, 74.7f, 76.3f, 75f, 74.7f];

    private static readonly Vector2[] Calm = new Vector2[BellyJelly.Points * BellyJelly.Points];

    private static Vector3[] Show(FleshPose pose, int frame, int direction, Vector2[]? warp = null)
    {
        pose.Solve(frame, direction);
        pose.Shake(warp ?? Calm, new Vector2(252f, 230f), 100f, Origin, CryptSheet.Morden.Density);
        return pose.Place.ToArray();
    }

    [Fact]
    public void It_holds_one_pose_for_every_frame()
    {
        Assert.Equal(MordenBody.Frames, Mesh.Poses);
        Assert.Equal(Mesh.Facets.Length, Mesh.Corners.Sum());
        Assert.All(Mesh.Facets, i => Assert.InRange(i, 0, Mesh.Shown - 1));
        Assert.All(Mesh.Source, i => Assert.InRange(i, 0, Mesh.Points - 1));
    }

    /// <summary>어느 장에서나 몸이 판(184×172, 원점 92·138) 안에 있고 바닥 아래로 꺼지지 않는다. 서 있는 키는 방향마다 원화와 같다.</summary>
    [Fact]
    public void Every_pose_fits_the_plate()
    {
        var pose = new FleshPose(Mesh);
        for (int frame = 0; frame < Mesh.Poses; frame += 4)
        {
            var at = Show(pose, frame, frame / 4 % FleshMesh.Directions);
            var (low, high) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
            foreach (var p in at)
            {
                Assert.True(float.IsFinite(p.X + p.Y + p.Z), $"{frame}");
                (low, high) = (Vector3.Min(low, p), Vector3.Max(high, p));
            }
            Assert.True(low.X > -92f && high.X < 92f && high.Y < 138f && low.Y > -34f, $"{frame} {low} {high}");
            float longest = 0f;
            foreach (var n in pose.Normal) longest = MathF.Max(longest, n.Length());
            Assert.InRange(longest, .9f, 1.001f);
        }
        for (int direction = 0; direction < FleshMesh.Directions; direction++) Assert.InRange(Show(pose, MordenBody.Idle.Start, direction).Max(p => p.Y) - Tall[direction], -4f, 4f);
    }

    [Fact]
    public void Each_direction_and_frame_shows_a_different_body()
    {
        var pose = new FleshPose(Mesh);
        var front = Show(pose, 4, 0);
        for (int direction = 1; direction < FleshMesh.Directions; direction++) Assert.True(Far(front, Show(pose, 4, direction)) > 10f);
        var walk = Enumerable.Range(MordenBody.Walk.Start, MordenBody.Walk.Count).Select(i => Show(pose, i, 1)).ToArray();
        for (int i = 0; i < walk.Length; i++) Assert.InRange(Far(walk[i], walk[(i + 1) % walk.Length]), .5f, 30f);
        // 다른 장을 보고 돌아와도 같은 몸이다.
        Assert.Equal(front, Show(pose, 4, 0));

        static float Far(Vector3[] a, Vector3[] b) => a.Zip(b, Vector3.Distance).Max();
    }

    /// <summary>배의 밀림은 배에만 실리고, 몇 번을 얹어도 쌓이지 않는다.</summary>
    [Fact]
    public void Shaking_moves_only_the_belly_and_never_piles_up()
    {
        var pose = new FleshPose(Mesh);
        var still = Show(pose, 0, 0);
        var warp = Enumerable.Repeat(new Vector2(9f, 6f), BellyJelly.Points * BellyJelly.Points).ToArray();
        var once = Show(pose, 0, 0, warp);
        for (int i = 0; i < 5; i++) Show(pose, 0, 0, warp);
        Assert.Equal(once, pose.Place.ToArray());
        int moved = 0;
        for (int i = 0; i < still.Length; i++)
        {
            var by = once[i] - still[i];
            if (by == Vector3.Zero) continue;
            moved++;
            Assert.InRange(by.X, 0f, 3.001f);     // 원화의 9px 은 월드 3px 이다
            Assert.InRange(by.Y, -2.001f, 0f);
            Assert.InRange(Vector2.Distance(new Vector2(still[i].X, still[i].Y), new Vector2(0f, 35.3f)), 0f, 48f);     // 배 격자(가운데에서 100px)의 안쪽
        }
        Assert.InRange(moved, Mesh.Points / 50, Mesh.Points / 2);
        Assert.Equal(still, Show(pose, 0, 0));
    }

    [Fact]
    public void Skins_carry_every_smaller_picture()
    {
        var skins = FleshSkin.Read(Own(FleshSkin.File));
        Assert.Equal(FleshMesh.Directions + 2, skins.Length);
        Assert.All(skins[..FleshMesh.Directions], s => Assert.Equal((1024, 1152), (s.Width, s.Height)));
        foreach (var skin in skins)
        {
            Assert.Equal(FleshSkin.LevelCount(skin.Width, skin.Height), skin.Levels.Length);
            for (int level = 0; level < skin.Levels.Length; level++)
            {
                var (w, h) = FleshSkin.SizeOf(skin.Width, skin.Height, level);
                Assert.Equal(((w + 3) / 4) * ((h + 3) / 4) * 16, skin.Levels[level].Length);
            }
        }
    }

    [Fact]
    public void Skins_survive_packing()
    {
        var made = new[] { Fake(8, 12, 1), Fake(4, 4, 7) };
        var read = FleshSkin.Read(FleshSkin.Pack(made));
        for (int i = 0; i < made.Length; i++)
        {
            Assert.Equal((made[i].Width, made[i].Height), (read[i].Width, read[i].Height));
            Assert.Equal(made[i].Levels, read[i].Levels);
        }

        static FleshSkin Fake(int width, int height, int seed) => new(width, height, [.. Enumerable.Range(0, FleshSkin.LevelCount(width, height)).Select(level =>
        {
            var (w, h) = FleshSkin.SizeOf(width, height, level);
            return Enumerable.Range(0, ((w + 3) / 4) * ((h + 3) / 4) * 16).Select(i => (byte)(i * 31 + seed + level)).ToArray();
        })]);
    }
}
