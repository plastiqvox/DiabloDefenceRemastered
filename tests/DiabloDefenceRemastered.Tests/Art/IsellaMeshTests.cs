using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Tests.Data;
using DiabloDefenceRemastered.Tests.Enemies;

namespace DiabloDefenceRemastered.Tests.Art;

/// <summary>이셀라의 3D 몸이 동작의 모든 장을 담고 있는지, 오린 그림이 방향마다 갖춰졌는지.</summary>
public sealed class IsellaMeshTests
{
    private static byte[] Own(string file) => File.ReadAllBytes(Path.Combine(RealData.RepoRoot(), "src", "DiabloDefenceRemastered", "OwnAssets", file["own/".Length..]));
    private static readonly IsellaMesh Mesh = IsellaMesh.Read(new MemoryStream(Own(IsellaMesh.File)));

    [Fact]
    public void It_holds_one_pose_for_every_frame()
    {
        Assert.Equal(IsellaBody.Frames, Mesh.Poses);
        Assert.Equal(IsellaBody.Frames, CryptSheet.Isella.Frames);
        Assert.Equal(Mesh.Facets.Length, Mesh.Corners.Sum());
        Assert.All(Mesh.Facets, i => Assert.InRange(i, 0, Mesh.Shown - 1));
        Assert.All(Mesh.Source, i => Assert.InRange(i, 0, Mesh.Points - 1));
        Assert.Equal((Mesh.Shown + Mesh.CutPoints) * 2, Mesh.Pictures.Length);
        // 오린 그림의 면은 제 점만 가리킨다.
        Assert.All(Mesh.Cuts, cut => Assert.All(Mesh.CutFacets[cut.From..(cut.From + cut.Corners)], i => Assert.InRange(i, Mesh.Shown + cut.At, Mesh.Shown + cut.At + cut.Points - 1)));
    }

    /// <summary>어느 장, 어느 방향에서나 몸이 판(140×168, 발 자리 70·130) 안에 있다. 넘치면 그림이 잘린다.</summary>
    [Fact]
    public void Every_pose_fits_the_plate()
    {
        var pose = new IsellaPose(Mesh);
        for (int frame = 0; frame < Mesh.Poses; frame++)
            for (int direction = 0; direction < IsellaMesh.Directions; direction++)
            {
                Assert.True(pose.Solve(frame, direction));
                var (low, high) = pose.Bounds();
                Assert.True(low.X > -69f && high.X < 69f && low.Y > -37f && high.Y < 129f, $"{frame}장 {direction}방향 {low} {high}");
                Assert.True(high.Y - low.Y > 30f, $"{frame}장 {direction}방향 키 {high.Y - low.Y}");
            }
    }

    /// <summary>연사의 반동은 발을 딛은 채 허리 위만 뒤로 민다. 입체인 몸과 오린 그림이 같은 만큼 밀려 서로 벌어지지 않고, 판도 넘치지 않는다.</summary>
    [Fact]
    public void The_kick_of_a_rapid_shot_pushes_only_the_upper_body()
    {
        var pose = new IsellaPose(Mesh);
        for (int direction = 0; direction < IsellaMesh.Directions; direction++)
        {
            int frame = IsellaBody.Volley.At(0f);
            pose.Solve(frame, direction);
            var still = pose.Place.ToArray();
            Assert.True(pose.Solve(frame, direction, new(2f, 0f)));
            var kicked = pose.Place.ToArray();
            var (low, high) = pose.Bounds();
            Assert.True(low.X > -69f && high.X < 69f && low.Y > -37f && high.Y < 129f);
            var moved = still.Zip(kicked, Vector3.Distance).ToArray();
            float body = moved[..Mesh.Shown].Max(), cut = moved[Mesh.Shown..].Max(), full = IsellaBody.Recoil(new(0f, 0f, 200f), new(2f, 0f)).Length() * IsellaMesh.Size;
            Assert.InRange(body, full - .3f, full + .01f);
            Assert.InRange(cut, full - .3f, full + .01f);
            Assert.Equal(0f, moved[..Mesh.Shown].Min());
            // 되돌리면 처음과 같다.
            Assert.True(pose.Solve(frame, direction));
            Assert.Equal(still, pose.Place.ToArray());
        }
    }

    /// <summary>연사가 이어지면 당기는 쪽 어깨만 뒤로 빠진다. 활을 쥔 쪽과 허리 아래는 그대로라 겨눈 쪽이 틀어지지 않는다.</summary>
    [Fact]
    public void Drawing_pulls_back_only_the_shoulder_that_holds_the_string()
    {
        var pull = new IsellaBody.Sway(0f, 10f);
        Assert.InRange(IsellaBody.Recoil(new(-13f, 0f, 78f), pull).Y, -10f, -7f);
        Assert.Equal(Vector3.Zero, IsellaBody.Recoil(new(13f, 0f, 78f), pull));
        Assert.Equal(Vector3.Zero, IsellaBody.Recoil(new(-13f, 0f, 20f), pull));
        var pose = new IsellaPose(Mesh);
        for (int direction = 0; direction < IsellaMesh.Directions; direction++)
        {
            pose.Solve(IsellaBody.Volley.At(0f), direction, pull);
            var (low, high) = pose.Bounds();
            Assert.True(low.X > -69f && high.X < 69f && low.Y > -37f && high.Y < 129f, $"{direction}방향 {low} {high}");
        }
    }

    /// <summary>활은 늘 오른손에 있다. 자리표(<see cref="IsellaBody"/>)의 활 끝이 그려진 몸의 테두리 안에 있어야 화살과 불이 활에서 나온다.</summary>
    [Fact]
    public void The_drawn_bow_covers_the_marked_bow_tips()
    {
        var t = Wp4Defs.World(RealArtDefs.Defs);
        var archer = Wp4Defs.Spawn(t, "blackash", t.Hero.Pos + Vector2.UnitX * 200f, source: SpawnSource.Miniboss);
        var pose = new IsellaPose(Mesh);
        foreach (int frame in new[] { 0, IsellaBody.Fan.At(0f), IsellaBody.Volley.At(0f), IsellaBody.Snipe.At(0f), IsellaBody.Rain.At(0f), IsellaBody.Leap.At(0f) })
            for (int direction = 0; direction < IsellaMesh.Directions; direction++)
            {
                archer.Facing = FacingMath.FromColumn(direction, 8);
                pose.Solve(frame, direction);
                foreach (var spot in new[] { IsellaBody.Spot.High, IsellaBody.Spot.Low, IsellaBody.Spot.Grip })
                {
                    var mark = IsellaBody.Offset(archer, frame, spot) / archer.Def.Scale;
                    float nearest = float.MaxValue;
                    foreach (var p in pose.Place[..Mesh.Shown]) nearest = MathF.Min(nearest, Vector2.Distance(new Vector2(p.X, -p.Y), mark));
                    Assert.True(nearest < 6f, $"{frame}장 {direction}방향 {spot}: {nearest:F1}px");
                }
            }
    }

    [Fact]
    public void Each_direction_and_frame_shows_a_different_body()
    {
        var pose = new IsellaPose(Mesh);
        var front = Show(4, 0);
        for (int direction = 1; direction < IsellaMesh.Directions; direction++) Assert.True(Far(front, Show(4, direction)) > 10f);
        var walk = Enumerable.Range(IsellaBody.Walk.Start, IsellaBody.Walk.Count).Select(i => Show(i, 1)).ToArray();
        for (int i = 0; i < walk.Length; i++) Assert.InRange(Far(walk[i], walk[(i + 1) % walk.Length]), .5f, 30f);
        // 다른 장을 보고 돌아와도 같은 몸이고, 그대로면 다시 풀지 않는다.
        Assert.Equal(front, Show(4, 0));
        Assert.False(pose.Solve(4, 0));

        Vector3[] Show(int frame, int direction)
        {
            pose.Solve(frame, direction);
            return pose.Place[..Mesh.Shown].ToArray();
        }
        static float Far(Vector3[] a, Vector3[] b) => a.Zip(b, Vector3.Distance).Max();
    }

    /// <summary>망토와 허리 아래와 머리는 늘 보이고, 머리채는 둘 가운데 하나만 그린다. 가만히 서 있으면 제 방향의 그림을 쓴다.</summary>
    [Fact]
    public void Every_pose_wears_one_picture_of_each_layer()
    {
        var pose = new IsellaPose(Mesh);
        for (int frame = 0; frame < Mesh.Poses; frame++)
            for (int direction = 0; direction < IsellaMesh.Directions; direction++)
            {
                pose.Solve(frame, direction);
                for (int layer = 0; layer < IsellaMesh.Layers; layer++) Assert.InRange(pose.Picture(layer), -1, IsellaMesh.Directions - 1);
                foreach (int layer in new[] { 0, 1, 3 }) Assert.True(pose.Picture(layer) >= 0 && Mesh.Cuts[layer * IsellaMesh.Directions + pose.Picture(layer)].Corners > 0, $"{frame}장 {direction}방향 {layer}겹");
                Assert.True(pose.Picture(2) < 0 != pose.Picture(7) < 0, $"{frame}장 {direction}방향");
                if (frame == 0) Assert.Equal(direction, pose.Picture(3));
            }
    }

    [Fact]
    public void Skins_carry_every_smaller_picture()
    {
        var skins = FleshSkin.Read(Own(IsellaMesh.SkinFile));
        Assert.Equal(IsellaMesh.Directions * 2 + 1, skins.Length);
        Assert.All(skins, skin => Assert.Equal(FleshSkin.LevelCount(skin.Width, skin.Height), skin.Levels.Length));
    }
}
