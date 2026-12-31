using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Art;

/// <summary>모르덴의 살 지도가 몸과 맞는지, 온몸의 살이 움직임만큼 흔들렸다가 제 모양으로 돌아오는지.</summary>
public sealed class FleshJellyTests
{
    private static byte[] Own(string file) => File.ReadAllBytes(Path.Combine(RealData.RepoRoot(), "src", "DiabloDefenceRemastered", "OwnAssets", file["own/".Length..]));
    private static readonly FleshMesh Mesh = FleshMesh.Read(new MemoryStream(Own(FleshMesh.File)));
    private static readonly FatMap Map = FatMap.Read(Own(FatMap.File));
    private static readonly Vector3[] Path_ = FleshJelly.Trace(Mesh, Map);
    private static readonly int[] Gut = [.. Enumerable.Range(0, Map.Nodes).Where(i => Map.Flesh[i].Gut > .7f)];
    private static readonly int[] Bone = [.. Enumerable.Range(0, Map.Nodes).Where(i => Map.Flesh[i].Give == 0f)];

    /// <summary>몸 하나. 틱을 하나씩 밀고 마디마다 밀린 거리를 잰다.</summary>
    private sealed class Body
    {
        public readonly FleshJelly Jelly = new(Mesh, Map, Path_);
        public readonly FleshPose Pose = new(Mesh);
        private int _tick;
        private Vector2 _at;

        public float[] Step(int frame, int direction = 1, float speed = 0f, bool still = false, float alpha = 1f)
        {
            _at.X += speed * World.Dt;
            Jelly.Advance(_tick++, frame, direction, _at, 0f, still);
            return Read(frame, direction, alpha);
        }

        public float[] Read(int frame, int direction, float alpha)
        {
            Pose.Solve(frame, new BodyStance(direction));
            Pose.Shake(Jelly, alpha);
            var far = new float[Map.Nodes];
            for (int i = 0; i < far.Length; i++) far[i] = Jelly.Field[i * 4].Length();
            return far;
        }

        /// <summary>동작을 제 빠르기로 되풀이하며 배가 평균 얼마나 밀렸는지 틱마다 적는다.</summary>
        public List<float> Play(MordenBody.Clip clip, int ticks, int direction = 1, float speed = 0f)
        {
            var log = new List<float>();
            for (int i = 0; i < ticks; i++)
            {
                var far = Step(clip.Start + i / 4 % clip.Count, direction, speed);
                log.Add(Gut.Average(g => far[g]));
            }
            return log;
        }
    }

    [Fact]
    public void The_map_fits_the_body()
    {
        Assert.Equal(Mesh.Points, Map.Points);
        Assert.All(Map.Seats, s => Assert.InRange(s, 0, Mesh.Points - 1));
        Assert.All(Map.Near, j => Assert.InRange(j, 0, Map.Nodes - 1));
        Assert.All(Map.Hold, j => Assert.InRange(j, 0, Map.Nodes - 1));
        for (int p = 0; p < Map.Points; p++) Assert.Equal(255, Map.Weight.AsSpan(p * Map.Holds, Map.Holds).ToArray().Sum(w => w));
        Assert.NotEmpty(Gut);
        Assert.NotEmpty(Bone);
        Assert.All(Map.Flesh, f => Assert.True(f is { Give: >= 0f and <= 1f, Beat: > 1.5f and < 6f, Reach: > 0f and < 8f, Gut: >= -.01f and <= 1.01f }, $"{f}"));
    }

    /// <summary>배·가슴·등·팔뚝은 무르고 머리와 손발은 굳었다.</summary>
    [Fact]
    public void Fat_is_loose_and_bone_is_not()
    {
        float Give(Func<Vector3, bool> where) => Enumerable.Range(0, Map.Nodes).Where(i => where(Path_[i])).Average(i => Map.Flesh[i].Give);
        Assert.InRange(Give(p => MathF.Abs(p.X) < 10f && p.Y > 12f && p.Z is > 30f and < 44f), .8f, 1f);     // 배
        Assert.InRange(Give(p => MathF.Abs(p.X) < 12f && p.Y < -4f && p.Z is > 36f and < 48f), .6f, 1f);    // 등
        Assert.InRange(Give(p => p.Z < 5f), 0f, .2f);                                                       // 발
        Assert.InRange(Give(p => MathF.Abs(p.X) < 5f && p.Y > 12f && p.Z > 66f), 0f, .15f);                 // 머리
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(6)]
    public void Walking_shakes_it_and_standing_lets_it_settle(int direction)
    {
        var body = new Body();
        body.Play(MordenBody.Idle, 96, direction);
        float idle = body.Play(MordenBody.Idle, 96, direction).Average();
        float walk = body.Play(MordenBody.Walk, 144, direction, speed: 38f).Average();
        // 멈춘 순간의 출렁임이 지나가면 숨 쉴 때의 크기로 돌아온다.
        body.Play(MordenBody.Idle, 96, direction);
        float rest = body.Play(MordenBody.Idle, 96, direction).Average();
        Assert.InRange(walk, idle * 2f, 5f);
        Assert.InRange(rest, 0f, idle * 1.2f + .1f);
    }

    /// <summary>아무리 세게 흔들어도 마디는 제 거리보다 멀리 밀리지 않고, 뼈는 꼼짝하지 않으며, 거죽이 보는 쪽은 길이가 1 이다.</summary>
    [Fact]
    public void Every_move_keeps_the_flesh_within_reach()
    {
        foreach (var clip in new[] { MordenBody.Hammer, MordenBody.Sweep, MordenBody.Crush, MordenBody.Spit, MordenBody.Spray, MordenBody.Dive, MordenBody.Leap, MordenBody.Rupture, MordenBody.Die })
        {
            var body = new Body();
            for (int i = 0; i < clip.Count * 4 + 20; i++)
            {
                if (i % 40 == 20) body.Jelly.Jolt(new Vector2(6f, -4f));
                var far = body.Step(clip.Start + Math.Min(i / 4, clip.Count - 1), i / 30 % FleshMesh.Directions, speed: 300f);
                for (int n = 0; n < far.Length; n++) Assert.True(float.IsFinite(far[n]) && far[n] <= Map.Flesh[n].Reach * 1.6f + .01f, $"{clip.Start} {i} {n} {far[n]}");
                Assert.All(Bone, n => Assert.InRange(far[n], 0f, .35f));
                if (i % 16 == 0) foreach (var normal in body.Pose.Normal) Assert.InRange(normal.Length(), .98f, 1.02f);
            }
        }
    }

    /// <summary>맞은 쪽 살이 먼저 크게 들어가고, 물결은 뒤늦게 반대쪽에 닿는다.</summary>
    [Fact]
    public void A_blow_spreads_from_the_side_it_hits()
    {
        var body = new Body();
        for (int i = 0; i < 60; i++) body.Step(MordenBody.Idle.Start, 0);
        body.Jelly.Jolt(new Vector2(4f, 0f));     // 화면 왼쪽에서 맞아 오른쪽으로 밀렸다
        var right = Mesh.Views[0];
        var far = body.Step(MordenBody.Idle.Start, 0);
        for (int i = 0; i < 3; i++) far = body.Step(MordenBody.Idle.Start, 0);
        var soft = Enumerable.Range(0, Map.Nodes).Where(i => Map.Flesh[i].Give > .5f).ToArray();
        float near = soft.Where(i => Vector3.Dot(Path_[i], right) < -14f).Average(i => far[i]), away = soft.Where(i => Vector3.Dot(Path_[i], right) > 14f).Average(i => far[i]);
        Assert.True(near > away * 1.5f && near > .3f, $"{near} {away}");
        for (int i = 0; i < 180; i++) far = body.Step(MordenBody.Idle.Start, 0);
        Assert.InRange(far.Max(), 0f, .1f);
    }

    [Fact]
    public void Frozen_flesh_holds_its_shape()
    {
        var body = new Body();
        for (int i = 0; i < 70; i++) body.Step(MordenBody.Crush.Start + i / 4);
        int frame = MordenBody.Crush.Start + 17;
        var held = body.Step(frame, still: true);
        for (int i = 0; i < 60; i++) body.Step(frame, still: true);
        Assert.Equal(held, body.Read(frame, 1, .5f));
    }

    /// <summary>늪에 잠겼다 먼 데서 나오거나 방을 다시 시작해도 그 거리만큼 흔들리지 않는다.</summary>
    [Fact]
    public void Appearing_somewhere_else_does_not_shake_it()
    {
        var jelly = new FleshJelly(Mesh, Map, Path_);
        var pose = new FleshPose(Mesh);
        int tick = 0, frame = MordenBody.Idle.Start;
        for (int i = 0; i < 60; i++) jelly.Advance(++tick, frame, 1, Vector2.Zero, 0f, still: false);
        for (int i = 0; i < 8; i++) jelly.Advance(++tick, frame, 1, new Vector2(900f, 400f), 0f, still: false);
        Assert.InRange(Widest(), 0f, .05f);
        jelly.Jolt(new Vector2(5f, 0f));
        jelly.Advance(3, frame, 1, Vector2.Zero, 0f, still: false);
        Assert.Equal(0f, Widest());

        float Widest()
        {
            pose.Solve(frame, new BodyStance(1f));
            pose.Shake(jelly, 1f);
            float most = 0f;
            for (int i = 0; i < Map.Nodes; i++) most = MathF.Max(most, jelly.Field[i * 4].Length());
            return most;
        }
    }

    [Fact]
    public void Shaking_allocates_nothing()
    {
        var jelly = new FleshJelly(Mesh, Map, Path_);
        for (int i = 0; i < 20; i++) Run(i);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 20; i < 220; i++) Run(i);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);

        void Run(int i) => jelly.Advance(i, MordenBody.Walk.Start + i / 4 % MordenBody.Walk.Count, 1, new Vector2(i, 0f), 0f, still: false);
    }
}
