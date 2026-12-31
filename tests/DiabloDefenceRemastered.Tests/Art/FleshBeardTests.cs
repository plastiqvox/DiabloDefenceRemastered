using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Art;

/// <summary>모르덴의 수염이 다섯 덩어리로 모여 얼굴에 붙어 있고, 끝은 끊기지 않고 늦게 따라오는지.</summary>
public sealed class FleshBeardTests
{
    private static byte[] Own(string file) => File.ReadAllBytes(Path.Combine(RealData.RepoRoot(), "src", "DiabloDefenceRemastered", "OwnAssets", file["own/".Length..]));
    private static readonly FleshMesh Mesh = FleshMesh.Read(new MemoryStream(Own(FleshMesh.File)));
    private static readonly FatMap Map = FatMap.Read(Own(FatMap.File));
    private static readonly Vector3[] Fat = FleshJelly.Trace(Mesh, Map), Hairs = FleshBeard.Trace(Mesh);
    private static readonly int First = Enumerable.Range(0, Mesh.Shown).Where(i => Mesh.Parts[i] == FleshBeard.Part).Min(i => Mesh.Source[i]);
    private const int Many = FleshBeard.Locks * FleshBeard.Rings * FleshBeard.Round, Core = 1;   // 오른쪽 턱 덩어리의 심

    private sealed class Body
    {
        public readonly FleshJelly Jelly = new(Mesh, Map, Fat);
        public readonly FleshBeard Beard = new(Mesh, Hairs);
        public readonly FleshPose Pose = new(Mesh);
        private int _tick;
        public Vector2 At;

        public Vector3 Step(int frame, float turn = 1f, bool still = false, float height = 0f)
        {
            var stance = new BodyStance(turn);
            Jelly.Advance(_tick, frame, turn, At, height, still);
            Beard.Advance(_tick++, frame, stance, At, height, still);
            Pose.Solve(frame, stance);
            Pose.Shake(Jelly, 1f, Beard);
            return Ring(Core, FleshBeard.Rings - 1);
        }

        public Vector3 Ring(int hair, int ring)
        {
            var sum = Vector3.Zero;
            for (int j = 0; j < FleshBeard.Round; j++) sum += Pose.Place[First + (hair * FleshBeard.Rings + ring) * FleshBeard.Round + j] / FleshBeard.Round;
            return sum;
        }

        public float Stray => Enumerable.Range(0, FleshBeard.Count).Max(c => Beard.Stray(c, FleshBeard.Nodes - 1));
    }

    [Fact]
    public void Only_the_beard_is_laid_again()
    {
        var body = new Body();
        for (int i = 0; i < 60; i++) body.Step(MordenBody.Walk.Start + i / 4 % MordenBody.Walk.Count, 1.5f);
        var with = body.Pose.Place.ToArray();
        var lit = body.Pose.Glow.ToArray();
        body.Pose.Shake(body.Jelly, 1f);
        Assert.Equal(Many, Mesh.Source.Where((_, i) => Mesh.Parts[i] == FleshBeard.Part).Distinct().Count());
        for (int i = 0; i < with.Length; i++)
        {
            bool hair = i >= First && i < First + Many;
            Assert.True(hair || (with[i] == body.Pose.Place[i] && lit[i] == body.Pose.Glow[i]), $"수염이 아닌 점 {i}");
            Assert.True(float.IsFinite(with[i].X + with[i].Y + with[i].Z) && lit[i] is >= 0f and < 4f, $"점 {i}");
        }
        Assert.All(Enumerable.Range(First, Many), i => Assert.InRange(Vector3.Distance(with[i], body.Pose.Place[i]), 0f, 14f));
    }

    /// <summary>뿌리는 턱에서 떨어지지 않고, 어떤 동작에서도 가닥이 고무줄처럼 늘지 않는다.</summary>
    [Fact]
    public void Clumps_stay_on_the_jaw_and_do_not_stretch()
    {
        var body = new Body();
        float Length() => Enumerable.Range(1, FleshBeard.Rings - 1).Sum(k => Vector3.Distance(body.Ring(Core, k), body.Ring(Core, k - 1)));
        for (int i = 0; i < 200; i++) body.Step(0);
        float rest = Length();
        Assert.InRange(rest, 9f, 18f);
        for (int frame = 0; frame < Mesh.Poses; frame++)
        {
            for (int t = 0; t < 2; t++) body.Step(frame, frame / 9 % 8);
            var baked = new FleshPose(Mesh);
            if (frame % 12 != 0) continue;
            baked.Solve(frame, new BodyStance(frame / 9 % 8));
            baked.Shake(body.Jelly, 1f);
            var root = Vector3.Zero;
            for (int j = 0; j < FleshBeard.Round; j++) root += baked.Place[First + Core * FleshBeard.Rings * FleshBeard.Round + j] / FleshBeard.Round;
            Assert.InRange(Vector3.Distance(root, body.Ring(Core, 0)), 0f, 3f);
            Assert.InRange(Length(), rest * .5f, rest * 1.6f);
        }
    }

    [Fact]
    public void It_settles_where_it_was_laid()
    {
        var body = new Body();
        for (int i = 0; i < 40; i++) body.Step(MordenBody.Walk.Start + i / 4 % MordenBody.Walk.Count);
        Assert.True(body.Stray > .3f, $"걷는 동안 끝이 {body.Stray} 밀렸다");
        for (int i = 0; i < 180; i++) body.Step(0);
        Assert.InRange(body.Stray, 0f, .05f);
    }

    /// <summary>몸은 네 틱에 한 번 바뀌어도 끝은 틱마다 조금씩 움직인다.</summary>
    [Fact]
    public void The_tips_move_between_the_frames_of_the_body()
    {
        var (soft, baked) = (new List<float>(), new List<float>());
        var body = new Body();
        Vector3 tip = default, hard = default;
        for (int i = 0; i < 160; i++)
        {
            var now = body.Step(MordenBody.Walk.Start + i / 4 % MordenBody.Walk.Count);
            body.Pose.Shake(body.Jelly, 1f);
            var plain = body.Ring(Core, FleshBeard.Rings - 1);
            if (i > 40) (soft, baked) = ([.. soft, Vector3.Distance(now, tip)], [.. baked, Vector3.Distance(plain, hard)]);
            (tip, hard) = (now, plain);
        }
        Assert.True(soft.Max() < baked.Max(), $"한 틱에 가장 멀리 간 거리: 용수철 {soft.Max()}, 구운 가닥 {baked.Max()}");
        Assert.True(soft.Count(d => d > .02f) > soft.Count * .85f, $"움직인 틱 {soft.Count(d => d > .02f)}/{soft.Count}");
    }

    [Fact]
    public void Ice_holds_it_and_a_leap_across_the_room_does_not_whip_it()
    {
        var body = new Body();
        for (int i = 0; i < 41; i++) body.Step(MordenBody.Walk.Start + i / 4 % MordenBody.Walk.Count);
        int frame = MordenBody.Walk.Start + 40 / 4 % MordenBody.Walk.Count;
        body.Step(frame, still: true);
        float stray = body.Stray;
        for (int i = 0; i < 30; i++) body.Step(frame, still: true);
        Assert.Equal(stray, body.Stray, 4);

        for (int i = 0; i < 180; i++) body.Step(0);
        body.At += new Vector2(400f, -160f);
        body.Step(0);
        Assert.InRange(body.Stray, 0f, .1f);
        for (int i = 0; i < 12; i++)
        {
            body.At += new Vector2(6f, 0f);
            body.Step(0);
        }
        Assert.InRange(body.Stray, 1f, 14f);   // 빨리 걸으면 뒤로 날린다
    }
}
