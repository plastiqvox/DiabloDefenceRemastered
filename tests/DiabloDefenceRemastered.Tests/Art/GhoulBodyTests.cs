using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using DiabloDefenceRemastered.Tests.Data;
using DiabloDefenceRemastered.Tests.Enemies;
using DiabloDefenceRemastered.Tests.TestKit;

namespace DiabloDefenceRemastered.Tests.Art;

/// <summary>구울의 3D 몸이 동작의 모든 장을 담고 있는지, 손이 땅에 닿는 장이 소리와 맞는지, 네 발로 뛸 때 짚은 손이 미끄러지지 않는지, 허리의 자락이 얌전한지.</summary>
public sealed class GhoulBodyTests
{
    private const int HandR = 8, HandL = 20, ToeR = 33, ToeL = 37;
    private const float Down = 3.6f;          // 손목이 이보다 낮으면 손바닥이 땅에 닿아 있다

    private static readonly IsellaRig Rig = IsellaRig.Read(new MemoryStream(File.ReadAllBytes(
        Path.Combine(RealData.RepoRoot(), "src", "DiabloDefenceRemastered", "OwnAssets", GhoulBody.File["own/".Length..]))));
    private static readonly MordenBody.Clip[] Clips =
        [GhoulBody.Idle, GhoulBody.Walk, GhoulBody.Crouch, GhoulBody.Gallop, GhoulBody.Leap, GhoulBody.Land, GhoulBody.Brake, GhoulBody.Crash, GhoulBody.Die, GhoulBody.Drop];

    private static Enemy Spawn(out TestWorld world, float away = 180f)
    {
        world = Wp4Defs.World(RealArtDefs.Defs);
        return Wp4Defs.Spawn(world, GhoulBody.Id, world.Hero.Pos + new Vector2(away, 0f));
    }

    private static float Hand(int frame) => MathF.Min(Rig.Frame(frame)[HandR].T.Z, Rig.Frame(frame)[HandL].T.Z);

    [Fact]
    public void It_holds_one_pose_for_every_frame()
    {
        Assert.Equal(GhoulBody.Frames, Rig.Poses);
        Assert.Equal(GhoulBody.Rag + GhoulBody.Rags * 2, Rig.Bones);
        Assert.Equal(GhoulBody.Rags * 2 + 2, Rig.Marks.Length);
        Assert.InRange(Rig.Points, 1, ushort.MaxValue);          // 번호를 16비트로 올린다
        Assert.All(Rig.Facets, i => Assert.InRange(i, 0, Rig.Points - 1));
        // 구간 표가 빈틈도 겹침도 없이 모든 장을 쓴다.
        int next = 0;
        foreach (var clip in Clips)
        {
            Assert.Equal(next, clip.Start);
            next += clip.Count;
        }
        Assert.Equal(GhoulBody.Frames, next);
    }

    /// <summary>발소리는 2D 시트의 장 번호로 난다. 그 틱에 보이는 3D 몸도 손으로 땅을 짚고 있다.</summary>
    [Fact]
    public void A_hand_is_on_the_ground_when_the_footfall_sounds()
    {
        var e = Spawn(out _);
        int last = 0, heard = 0;
        foreach (var (stage, length) in new[] { ((byte)0, .5f), ((byte)1, 1f) })
            for (float t = World.Dt; t < length; t += World.Dt)
            {
                e.Action = ActionState.None with { PartIndex = 0, Stage = stage, T = t, Dir = Vector2.UnitX };
                int now = GhoulChargeArt.Sample(e).Frame;
                if (now != last && GhoulChargeArt.Pounds(now))
                {
                    Assert.True(Hand(GhoulBody.Frame(e)) < Down, $"{stage} {t:F2} {GhoulBody.Frame(e)}장");
                    heard++;
                }
                last = now;
            }
        Assert.InRange(heard, 5, 12);
    }

    /// <summary>짚은 손과 발은 몸이 나가는 만큼 뒤로 물러난다. 손은 두 장을 손바닥으로 짚고 셋째 장에서 손끝으로 밀며, 발은 두 장을 디딘다.</summary>
    [Fact]
    public void Planted_hands_and_feet_do_not_slide()
    {
        var e = Spawn(out _);
        var charge = Assert.IsType<Charge>(e.Kit.Part(e.PhaseIdx, 0)).Params;
        float stride = charge.Speed / GhoulBody.Pace / GhoulBody.Size;
        foreach (var (bone, low, steps) in new[] { (HandR, 7f, 2), (HandL, 7f, 2), (ToeR, 1.2f, 1), (ToeL, 1.2f, 1) })
        {
            int held = 0;
            for (int i = 0; i < GhoulBody.Gallop.Count; i++)
            {
                var (a, b) = (At(i), At((i + 1) % GhoulBody.Gallop.Count));
                if (a.Z > low || b.Z > low) continue;
                Assert.InRange(a.Y - b.Y, stride - .2f, stride + .2f);
                held++;

                Vector3 At(int frame) => Rig.Frame(GhoulBody.Gallop.Start + frame)[bone].T;
            }
            Assert.Equal(steps, held);
        }
    }

    /// <summary>뛰어오르면 네 발이 다 뜨고, 규칙이 내려앉는 때에 두 손이 함께 땅을 짚는다.</summary>
    [Fact]
    public void Both_hands_land_when_the_pounce_lands()
    {
        var e = Spawn(out var world);
        for (int i = 0; i < 60 && !e.ChargeWarn; i++) world.Step();
        Assert.True(e.ChargeWarn);
        var charge = Assert.IsType<Charge>(e.Kit.Part(e.PhaseIdx, e.Action.PartIndex)).Params;
        e.Action.Stage = 1;
        float landing = GhoulChargeArt.Landing(e.Action, charge);
        var seen = new HashSet<int>();
        for (float t = World.Dt; t < landing; t += World.Dt)
        {
            e.Action.T = t;
            int frame = GhoulBody.Frame(e);
            if (frame < GhoulBody.Leap.Start || frame >= GhoulBody.Land.Start) continue;
            seen.Add(frame);
            Assert.True(Hand(frame) + GhoulChargeArt.Sample(e).Height / GhoulBody.Size > Down, $"{t:F2}");
        }
        Assert.InRange(seen.Count, GhoulBody.Leap.Count - 1, GhoulBody.Leap.Count);
        e.Action.T = landing;
        Assert.Equal(GhoulBody.Land.Start, GhoulBody.Frame(e));
        Assert.True(MathF.Max(Rig.Frame(GhoulBody.Land.Start)[HandR].T.Z, Rig.Frame(GhoulBody.Land.Start)[HandL].T.Z) < Down);
        Assert.Equal(0f, GhoulChargeArt.Sample(e).Height);
    }

    /// <summary>부딪히면 등으로 떨어지고, 못 맞히고 멈추면 두 손으로 버틴다. 다시 일어서면 서 있는 자세와 이어진다.</summary>
    [Fact]
    public void It_recovers_into_the_standing_pose()
    {
        var e = Spawn(out _);
        var stand = Rig.Frame(GhoulBody.Idle.Start)[GhoulBody.Head].T;
        foreach (byte sub in new byte[] { 0, 1 })
        {
            e.Action = ActionState.None with { PartIndex = 0, Stage = 2, Sub = sub, T = .02f };
            Assert.Equal(sub == 1 ? GhoulBody.Crash.Start : GhoulBody.Brake.Start, GhoulBody.Frame(e));
            e.Action.T = 9f;
            Assert.InRange(Vector3.Distance(stand, Rig.Frame(GhoulBody.Frame(e))[GhoulBody.Head].T), 0f, 5f);
        }
    }

    /// <summary>시체는 머리와 두 손까지 바닥에 붙는다. 어느 쪽으로 쓰러질지는 개체마다 다르다.</summary>
    [Fact]
    public void The_dead_lie_flat_in_two_ways()
    {
        foreach (var fall in new[] { GhoulBody.Die, GhoulBody.Drop })
        {
            var pose = Rig.Frame(fall.At(9f));
            foreach (var (bone, top) in new[] { (GhoulBody.Head, 9f), (GhoulBody.Chest, 9f), (HandR, Down), (HandL, Down) }) Assert.InRange(pose[bone].T.Z, 0f, top);
        }
        var ways = Enumerable.Range(0, 40).Select(i => GhoulBody.Fall((uint)i)).ToArray();
        Assert.InRange(ways.Count(w => w.Equals(GhoulBody.Die)), 12, 28);
        Assert.Equal(GhoulBody.Die.Count, GhoulBody.Drop.Count);
    }

    /// <summary>뛰고 돌고 순간이동해도 자락은 제 길이를 지키고, 허리띠 위로 솟거나 땅 밑으로 들어가지 않는다.</summary>
    [Fact]
    public void The_rags_hang_from_the_belt()
    {
        var rags = new GhoulRags(Rig);
        rags.Take(GhoulRags.Settled(Rig));
        var pose = new KnightBone[Rig.Bones];
        var foot = Vector2.Zero;
        float moved = 0f, longest = 0f, shortest = 9f;
        var before = new Vector3[GhoulBody.Rags];
        for (int i = 0; i < 390; i++)
        {
            // 웅크림 0.5초, 질주 0.8초, 제동 0.8초를 세 번
            int beat = i % 130;
            bool runs = beat is >= 30 and < 80;
            if (runs) foot += new Vector2(4.4f, 0f);
            if (i == 200) foot += new Vector2(0f, 300f);          // 사라졌다 다른 데서 나타남
            rags.Step(runs ? GhoulBody.Gallop.Loop((beat - 30) * .4f / GhoulBody.Gallop.Count) : beat < 30 ? GhoulBody.Crouch.At(beat * World.Dt) : GhoulBody.Brake.At((beat - 80) * World.Dt), i / 40 % 8, foot, 0f);
            rags.Pose(1f, pose);
            var hip = pose[GhoulBody.Hip];
            for (int k = 0; k < GhoulBody.Rags; k++)
            {
                float length = Rig.Marks[k * 2].Much;
                var (pin, mid) = (pose[GhoulBody.Rag + k * 2].T, pose[GhoulBody.Rag + k * 2 + 1].T);
                var end = mid - pose[GhoulBody.Rag + k * 2 + 1].Z * length;
                longest = MathF.Max(longest, Vector3.Distance(pin, mid) / length);
                shortest = MathF.Min(shortest, Vector3.Distance(pin, mid) / length);
                Assert.True(Vector3.Dot(end - pin, hip.Z) < length * .6f, $"{i}틱 {k}");
                Assert.True(mid.Z > -.1f && float.IsFinite(end.X), $"{i}틱 {k}");
                Assert.True(mid.Z < pin.Z + length * .2f && end.Z < mid.Z + length * .2f, $"{i}틱 {k}");          // 꼬리처럼 서지 않는다
                if (i > 0) moved = MathF.Max(moved, Vector3.Distance(end - pin, before[k]));
                before[k] = end - pin;
            }
        }
        Assert.InRange(moved, .2f, 9f);                  // 몸이 도는 틱에는 늦게 따라 도는 몫이 더해진다
        Assert.InRange(shortest, .8f, 1.1f);
        Assert.InRange(longest, .9f, 1.6f);              // 치켜든 허벅지가 밀어낼 때 조금 늘어난다
    }
}
