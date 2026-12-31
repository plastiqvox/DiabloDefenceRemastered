using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Art;

/// <summary>모르덴의 3D 몸이 동작의 모든 장을 담고 있는지, 장이 바뀔 때만 자세를 풀고 살만 따로 흔들리는지.</summary>
public sealed class FleshMeshTests
{
    private static byte[] Own(string file) => File.ReadAllBytes(Path.Combine(RealData.RepoRoot(), "src", "DiabloDefenceRemastered", "OwnAssets", file["own/".Length..]));
    private static readonly FleshMesh Mesh = FleshMesh.Read(new MemoryStream(Own(FleshMesh.File)));
    private static readonly FatMap Fat = FatMap.Read(Own(FatMap.File));
    private static readonly Vector3[] Trace = FleshJelly.Trace(Mesh, Fat);

    // 원화의 대기 첫 장에서 잰 방향별 키(발 기준점 위로, 월드 px).
    private static readonly float[] Tall = [72.3f, 66.7f, 67.7f, 69.7f, 74.7f, 76.3f, 75f, 74.7f];

    private static Vector3[] Show(FleshPose pose, int frame, int direction, FleshJelly? jelly = null)
    {
        pose.Solve(frame, new BodyStance(direction));
        pose.Shake(jelly ?? new FleshJelly(Mesh, Fat, Trace), 1f);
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

    /// <summary>도는 동안의 몸은 이웃한 두 방향의 사이에 있고, 비틀리면 머리가 먼저 돌고 발이 뒤따른다.</summary>
    [Fact]
    public void Turning_passes_between_two_directions()
    {
        var pose = new FleshPose(Mesh);
        Vector3[] from = Show(pose, 4, 7), to = Show(pose, 4, 0), half = Turned(7.5f, 0f), near = Turned(7.999f, 0f), bent = Turned(7.5f, .3f);
        Assert.InRange(Far(near, to), 0f, .3f);
        Assert.InRange(Far(half, from), 5f, Far(from, to) * .7f);
        Assert.InRange(Far(half, to), 5f, Far(from, to) * .7f);
        Assert.Equal(to, Show(pose, 4, 0));
        for (int i = 0; i < half.Length; i += 53)
        {
            float high = Mesh.At(4, i).Z, fore = half[i].Z / FleshMesh.Size - high * .5f;   // 바닥에서 보는 이 쪽으로 나온 만큼
            if (fore > 10f && (high is < 6f or > 62f)) Assert.True((bent[i].X - half[i].X) * (high > 30f ? -1f : 1f) > 0f, $"{i} {high} {half[i]} {bent[i]}");
        }

        Vector3[] Turned(float turn, float trail)
        {
            pose.Solve(4, new BodyStance(turn, trail, -trail, -trail));
            pose.Shake(new FleshJelly(Mesh, Fat, Trace), 1f);
            return pose.Place.ToArray();
        }

        static float Far(Vector3[] a, Vector3[] b) => a.Zip(b, Vector3.Distance).Max();
    }

    /// <summary>돌아서는 동안 디딘 발은 바닥의 그 자리에 있고, 옮기는 발만 바닥에서 떨어진다.</summary>
    [Theory, InlineData(0, 1), InlineData(1, 7), InlineData(6, 3), InlineData(2, 6)]
    public void The_planted_foot_stays_put_while_he_turns(int from, int to)
    {
        var pose = new FleshPose(Mesh);
        int[][] soles = [Sole(-1f), Sole(1f)];
        var turn = new BodyTurn();
        turn.Follow(FacingMath.FromColumn(from, 8), snap: false);
        var last = turn.Stance;
        Vector2[] was = [Stands(0), Stands(1)];
        int lifted = 0;
        for (int i = 0; i < 40; i++)
        {
            turn.Follow(FacingMath.FromColumn(to, 8), snap: false);
            var now = turn.Stance;
            if (now == last) continue;
            for (int k = 0; k < 2; k++)
            {
                var at = Stands(k);
                bool up = (k == 0 ? now.LeftUp : now.RightUp) > 0f, before = (k == 0 ? last.LeftUp : last.RightUp) > 0f;
                if (up) lifted++;
                if (up) Assert.True(Low(k) > 2.5f, $"{k} {Low(k)}");
                else if (!before) Assert.InRange(Vector2.Distance(at, was[k]), 0f, 2.6f);   // 방향마다 원화에 맞춘 밀림만큼은 다르다
                was[k] = at;
            }
            last = now;
        }
        Assert.InRange(lifted, 2, 4);

        int[] Sole(float side) => [.. Enumerable.Range(0, Mesh.Points).Where(i => Mesh.Rest[i * 3 + 2] < 300 && Mesh.Rest[i * 3] * side > 600)];
        // 화면의 자리를 바닥으로 되돌린다: 바닥 세로는 절반으로 눌려 있다.
        Vector2 Stands(int k)
        {
            var place = Shown();
            Vector2 sum = default;
            foreach (int i in soles[k]) sum += new Vector2(place[i].X, (place[i].Y - Mesh.At(4, i).Z * FleshMesh.Size * .866f) * 2f);
            return sum / soles[k].Length;
        }
        float Low(int k) => soles[k].Min(i => Mesh.At(4, i).Z + turn.Stance.Rise(Mesh.At(4, i)));
        Vector3[] Shown()
        {
            pose.Solve(4, turn.Stance);
            pose.Shake(new FleshJelly(Mesh, Fat, Trace), 1f);
            return pose.Place.ToArray();
        }
    }

    /// <summary>살의 밀림은 무른 데에만 실리고, 몇 번을 얹어도 쌓이지 않는다. 휜 살은 보는 쪽과 받는 빛도 바뀐다.</summary>
    [Fact]
    public void Shaking_moves_only_the_flesh_and_never_piles_up()
    {
        var pose = new FleshPose(Mesh);
        var still = Show(pose, 0, 0);
        var (normal, glow) = (pose.Normal.ToArray(), pose.Glow.ToArray());
        var jelly = new FleshJelly(Mesh, Fat, Trace);
        jelly.Advance(0, 0, 0, Vector2.Zero, 0f, still: false);
        jelly.Jolt(new Vector2(6f, 0f));
        for (int i = 1; i < 6; i++) jelly.Advance(i, 0, 0, Vector2.Zero, 0f, still: false);
        var once = Show(pose, 0, 0, jelly);
        Assert.NotEqual(normal, pose.Normal.ToArray());
        Assert.NotEqual(glow, pose.Glow.ToArray());
        for (int i = 0; i < 5; i++) Show(pose, 0, 0, jelly);
        Assert.Equal(once, pose.Place.ToArray());
        int moved = 0;
        for (int i = 0; i < still.Length; i++)
        {
            float far = Vector3.Distance(once[i], still[i]), give = 0f;
            for (int k = i * Fat.Holds; k < (i + 1) * Fat.Holds; k++) give += Fat.Flesh[Fat.Hold[k]].Give * Fat.Weight[k] / 255f;
            if (far > .2f) moved++;
            Assert.InRange(far, 0f, give < .02f ? .4f : 7f);
        }
        Assert.InRange(moved, Mesh.Points / 10, Mesh.Points * 9 / 10);
        Assert.Equal(still, Show(pose, 0, 0));
    }

    /// <summary>점 하나만 따로 풀어도 온몸을 푼 것과 같은 자리다.</summary>
    [Fact]
    public void One_point_can_be_solved_alone()
    {
        var pose = new FleshPose(Mesh);
        foreach (int frame in (int[])[0, 130, 300, 460])
        {
            pose.Solve(frame, new BodyStance(0f));
            for (int p = 0; p < Mesh.Points; p += 997) Assert.InRange(Vector3.Distance(new Vector3(pose.Bare.Slice(p * 3, 3)), Mesh.At(frame, p)), 0f, .01f);
        }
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
