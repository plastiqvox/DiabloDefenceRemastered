using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using DiabloDefenceRemastered.Tests.Data;
using DiabloDefenceRemastered.Tests.Enemies;

namespace DiabloDefenceRemastered.Tests.Art;

/// <summary>무덤지기의 3D 몸이 동작의 모든 장을 담고 있는지, 등불의 신호와 담긴 흙·해골이 규칙의 시각과 맞는지, 천과 등불의 물리가 얌전한지.</summary>
public sealed class GraveBodyTests
{
    private static byte[] Own(string file) => File.ReadAllBytes(Path.Combine(RealData.RepoRoot(), "src", "DiabloDefenceRemastered", "OwnAssets", file["own/".Length..]));
    private static readonly IsellaRig Rig = IsellaRig.Read(new MemoryStream(Own(GraveBody.File)));
    private static readonly GraveRags Settled = GraveRags.Settled(Rig);
    private static readonly MordenBody.Clip[] Clips =
    [
        GraveBody.Idle, GraveBody.Walk, GraveBody.Sweep, GraveBody.Coiled, GraveBody.Return, GraveBody.Slam, GraveBody.Raised, GraveBody.Dirt, GraveBody.Skull,
        GraveBody.Hook, GraveBody.Yank, GraveBody.Drop, GraveBody.Miss, GraveBody.Dig, GraveBody.Stagger, GraveBody.Burst, GraveBody.Die,
        GraveBody.SweepTread, GraveBody.ReturnTread, GraveBody.SlamTread,
    ];
    private static readonly byte[] Strikes = [Gravedigger.Sweep, Gravedigger.Return, Gravedigger.Slam, Gravedigger.Dirt, Gravedigger.Skull, Gravedigger.Hook, Gravedigger.Drop];

    private static GraveRags Fresh(int column = 0)
    {
        var rags = new GraveRags(Rig);
        rags.Take(Settled, column);
        return rags;
    }

    private static Enemy Digger() => Wp4Defs.Spawn(Wp4Defs.World(RealArtDefs.Defs), Gravedigger.Id, Vector2.Zero);

    private static ActionState Act(byte stage, float t, byte sub = 0) => ActionState.None with { PartIndex = Part, Stage = stage, T = t, Sub = sub };
    private static readonly sbyte Part = FindPart();
    private static sbyte FindPart()
    {
        var e = Digger();
        for (sbyte i = 0; i < e.Kit.Count; i++)
            if (e.Kit.Part(e.PhaseIdx, i) is Gravedigger) return i;
        throw new InvalidOperationException();
    }

    [Fact]
    public void It_holds_one_pose_for_every_frame()
    {
        Assert.Equal(GraveBody.Frames, Rig.Poses);
        Assert.Equal(GraveBody.Frames, CryptSheet.Grave.Frames);
        Assert.All(Rig.Facets, i => Assert.InRange(i, 0, Rig.Points - 1));
        // 구간 표가 빈틈도 겹침도 없이 모든 장을 쓴다.
        int next = 0;
        foreach (var clip in Clips)
        {
            Assert.Equal(next, clip.Start);
            next += clip.Count;
        }
        Assert.Equal(GraveBody.Frames, next);
        Assert.Equal(IsellaRig.Skins, FleshSkin.Read(Own(GraveBody.SkinFile)).Length);
    }

    /// <summary>치는 틱에 치는 장이 보인다. 늦춘 되베기와 내려찍기도 마찬가지이고, 늦추는 동안에는 버티는 자세가 이어진다.</summary>
    [Theory]
    [InlineData(Gravedigger.Sweep, 0)]
    [InlineData(Gravedigger.Return, 0)]
    [InlineData(Gravedigger.Return, 1)]
    [InlineData(Gravedigger.Slam, 0)]
    [InlineData(Gravedigger.Slam, 2)]
    [InlineData(Gravedigger.Dirt, 0)]
    [InlineData(Gravedigger.Skull, 0)]
    [InlineData(Gravedigger.Hook, 0)]
    [InlineData(Gravedigger.Drop, 0)]
    public void The_blow_lands_on_its_own_frame(byte stage, byte sub)
    {
        var e = Digger();
        e.Action = Act(stage, 0f, sub);
        float at = Gravedigger.Windup(e.Action);
        var clip = stage switch
        {
            Gravedigger.Sweep => GraveBody.Sweep, Gravedigger.Return => GraveBody.Return, Gravedigger.Dirt => GraveBody.Dirt, Gravedigger.Skull => GraveBody.Skull, Gravedigger.Hook => GraveBody.Hook,
            _ => GraveBody.Slam,
        };
        Assert.Equal(clip.At(0f), At(at + .001f));
        int last = At(0f), held = 0, longest = 0;
        for (float t = 0f; t < at; t += World.Dt)
        {
            int now = At(t);
            Assert.InRange(now, 0, GraveBody.Frames - 1);
            held = now == last ? held + 1 : 0;
            (last, longest) = (now, Math.Max(longest, held));
        }
        Assert.InRange(longest, 0, 8);          // 어느 준비 동작에서도 한 장에 얼어붙지 않는다

        int At(float t)
        {
            e.Action = Act(stage, t, sub);
            return GraveBody.Frame(e);
        }
    }

    /// <summary>내디디며 치는 장은 상체와 삽이 제자리의 것과 같고, 디딘 발은 몸이 나간 만큼 뒤로 물러나 땅에 서 있다.</summary>
    [Theory]
    [InlineData(Gravedigger.Sweep, 0)]
    [InlineData(Gravedigger.Return, 1)]
    [InlineData(Gravedigger.Slam, 0)]
    [InlineData(Gravedigger.Slam, 2)]
    public void The_planted_foot_stays_while_the_body_treads(byte stage, byte sub)
    {
        const int footL = 31;
        var e = Digger();
        var (still, tread) = stage switch
        {
            Gravedigger.Sweep => (GraveBody.Sweep, GraveBody.SweepTread), Gravedigger.Return => (GraveBody.Return, GraveBody.ReturnTread), _ => (GraveBody.Slam, GraveBody.SlamTread),
        };
        float blow = Gravedigger.Windup(Act(stage, 0f, sub)), planted = 0f;
        for (int k = -4; k < 5; k++)
        {
            float t = blow + (k + .5f) * GraveBody.F;
            e.Action = Act(stage, t, sub) with { DashLength = 0f };
            int here = GraveBody.Frame(e);
            e.Action.DashLength = Gravedigger.Stride(stage);
            int there = GraveBody.Frame(e);
            Assert.Equal(still.At((k + .5f) * GraveBody.F), here);
            Assert.Equal(k < 4 ? tread.At((k + .5f) * GraveBody.F) : here, there);
            foreach (int bone in new[] { GraveBody.Hip, GraveBody.Chest, GraveBody.Head, GraveBody.Blade, GraveBody.HandL })
                Assert.InRange(Vector3.Distance(Rig.Frame(here)[bone].T, Rig.Frame(there)[bone].T), 0f, .02f);
            Assert.Equal(Rig.Moments[here], Rig.Moments[there]);
            // 왼발은 치기 한 장 전부터 땅에 서 있다. 발의 자리는 몸이 나간 거리를 더해 잰다.
            if (k < -1) continue;
            float foot = Rig.Frame(there)[footL].T.Y + Gravedigger.Strode(e.Action, t);
            if (k == -1) planted = foot;
            Assert.InRange(foot, planted - 1f, planted + 1f);
        }
    }

    /// <summary>등불은 모든 공격에서 똑같이 치기 .40초 전에 죽고 .30초 전에 확 살아난다. 늦춘 타격에서는 함께 늦는다.</summary>
    [Fact]
    public void The_lantern_warns_the_same_way_before_every_blow()
    {
        foreach (byte stage in Strikes)
            foreach (byte sub in stage switch { Gravedigger.Return => new byte[] { 0, 1 }, Gravedigger.Slam => [0, 2], _ => [0] })
            {
                float blow = Gravedigger.Windup(Act(stage, 0f, sub));
                if (blow > GraveBody.Dark) Assert.InRange(Glow(GraveBody.Dark - .02f), 0f, .1f);
                if (blow > GraveBody.Dark + .2f) Assert.InRange(Glow(GraveBody.Dark + .12f), .5f, 1f);
                Assert.True(Glow(GraveBody.Lit - .01f) > 2f, $"{stage}/{sub}");
                Assert.InRange(Glow(-.02f), 0f, .7f);

                float Glow(float left) => GraveBody.Signal(Act(stage, blow - left, sub));
            }
        // 되베기는 베기의 빈틈에서부터, 어둠이 시작되기 전에 예고가 끊기지 않는다.
        float swept = Gravedigger.Windup(Gravedigger.Sweep) + Gravedigger.Recovery(Gravedigger.Sweep);
        Assert.InRange(GraveBody.Signal(Act(Gravedigger.Sweep, swept - .09f)), 0f, .1f);
    }

    /// <summary>등불이 깨진 뒤에는 삽날의 불이 같은 때에 알린다. 밝은 빨강은 치기 직전에만 나온다.</summary>
    [Fact]
    public void The_shovel_takes_over_the_warning_once_the_lantern_breaks()
    {
        var e = Digger();
        foreach (bool broken in new[] { false, true })
        {
            Gravedigger.Slot(e).Limp = broken;
            foreach (byte stage in Strikes)
                for (float left = Gravedigger.Windup(stage) - .01f; left > 0f; left -= World.Dt)
                {
                    e.Action = Act(stage, Gravedigger.Windup(stage) - left);
                    var fire = GraveBody.Burning(e, Rig.Moments[GraveBody.Frame(e)]);
                    float tell = broken ? fire.Blade : fire.Lamp;
                    Assert.Equal(broken, fire.Lamp < .2f && tell > fire.Lamp || broken && left is < GraveBody.Dark and > GraveBody.Lit);
                    if (left < GraveBody.Lit - .01f) Assert.True(fire.Alarm > 0f || left < .05f, $"{stage} {left:F2}");
                    else if (left > GraveBody.Lit + .01f) Assert.Equal(0f, fire.Alarm);
                }
        }
        foreach (byte calm in new[] { Gravedigger.Dig, Gravedigger.Stagger, Gravedigger.Burst })
            for (float t = 0f; t < 1.5f; t += .05f)
            {
                e.Action = Act(calm, t);
                Assert.Equal(0f, GraveBody.Burning(e, Rig.Moments[GraveBody.Frame(e)]).Alarm);
            }
    }

    /// <summary>삽에는 흙을 뿌리기 전까지 흙이, 던지기 전까지 해골이 담겨 있고 그 순간부터 비어 있다. 갈고리는 뽑은 때부터 어깨에 없다.</summary>
    [Fact]
    public void The_shovel_empties_on_the_throw()
    {
        Assert.Equal((1f, 0f), (Rig.Moments[GraveBody.Dirt.At(-.01f)].Held, Rig.Moments[GraveBody.Dirt.At(.01f)].Held));
        Assert.Equal((2f, 0f), (Rig.Moments[GraveBody.Skull.At(-.01f)].Held, Rig.Moments[GraveBody.Skull.At(.01f)].Held));
        foreach (var clip in new[] { GraveBody.Idle, GraveBody.Walk, GraveBody.Sweep, GraveBody.Return, GraveBody.Slam, GraveBody.Hook, GraveBody.Stagger, GraveBody.Die })
            for (int i = clip.Start; i < clip.Start + clip.Count; i++) Assert.Equal(0f, Rig.Moments[i].Held);
        Assert.False(GraveBody.Unhooked(GraveBody.Hook.At(GraveBody.Unhook - .1f)));
        Assert.True(GraveBody.Unhooked(GraveBody.Hook.At(GraveBody.Unhook + .1f)));
        Assert.True(GraveBody.Unhooked(GraveBody.Yank.At(.2f)) && GraveBody.Unhooked(GraveBody.Miss.At(0f)));
        Assert.False(GraveBody.Unhooked(GraveBody.Miss.At(GraveBody.Rehook + .1f)) || GraveBody.Unhooked(GraveBody.Slam.At(0f)));
    }

    /// <summary>내려찍은 삽날은 규칙이 판정을 내는 자리에 박힌다.</summary>
    [Fact]
    public void The_shovel_lands_where_the_rule_strikes()
    {
        var tip = Rig.Frame(GraveBody.Slam.At(0f))[GraveBody.Blade].At(GraveBody.Tip);
        Assert.InRange(tip.Y, Gravedigger.SlamAt - 14f, Gravedigger.SlamAt + 14f);
        Assert.InRange(tip.X, -12f, 12f);
        Assert.InRange(tip.Z, -10f, 8f);
    }

    /// <summary>어느 장, 어느 방향에서나 몸과 천이 판(240×224, 발 자리 120·172) 안에 있다. 넘치면 그림이 잘린다.</summary>
    [Fact]
    public void Every_pose_fits_the_plate()
    {
        var over = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.ForEach(Clips, clip =>
        {
            var rags = Fresh();
            var pose = new KnightBone[Rig.Bones];
            var threads = new Vector3[Rig.Threads.Length];
            for (int frame = clip.Start; frame < clip.Start + clip.Count; frame++)
            {
                for (int i = 0; i < 4; i++) rags.Step(frame, 0, default);
                rags.Pose(1f, false, pose);
                rags.Hang(1f, pose, threads);
                for (int column = 0; column < IsellaRig.Directions; column++)
                {
                    var turn = KnightBone.Yaw(column * -MathF.PI / 4f);
                    var (low, high) = (new Vector2(float.MaxValue), new Vector2(float.MinValue));
                    for (int i = 0; i < Rig.Points; i += 23)
                    {
                        var (a, b) = (pose[Rig.BoneA[i]], pose[Rig.BoneB[i]]);
                        if (a.X.LengthSquared() < .01f) continue;
                        Cover(Vector3.Lerp(Rig.Skin(Rig.BoneA[i], a).At(Rig.At[i]), Rig.Skin(Rig.BoneB[i], b).At(Rig.At[i]), Rig.Much[i] / 255f));
                    }
                    foreach (var p in threads) Cover(p);
                    if (low.X < -119f || high.X > 119f || low.Y < -51f || high.Y > 171f) over.Add($"{frame}장 {column}방향 {low} {high}");

                    void Cover(Vector3 p)
                    {
                        var at = IsellaWeave.Turn(turn.Turn(p));
                        (low, high) = (Vector2.Min(low, new(at.X, at.Y)), Vector2.Max(high, new(at.X, at.Y)));
                    }
                }
            }
        });
        Assert.True(over.IsEmpty, string.Join("\n", over.Order().Take(20)));
    }

    /// <summary>급히 걷고 돌고 순간이동해도 천이 끊기거나 꼬이지 않고, 등불은 고리에서 벗어나지 않는다.</summary>
    [Fact]
    public void The_rags_and_the_lantern_stay_on_the_body()
    {
        var rags = Fresh();
        var pose = new KnightBone[Rig.Bones];
        var threads = new Vector3[Rig.Threads.Length];
        var foot = Vector2.Zero;
        float swung = 0f, stretched = 0f;
        for (int i = 0; i < 300; i++)
        {
            if (i % 60 < 25) foot += new Vector2(3f, i % 120 < 60 ? 1f : -2f);
            if (i == 130) foot += new Vector2(300f, 0f);      // 사라졌다 다른 데서 나타남
            rags.Step(GraveBody.Walk.Start + i / 4 % GraveBody.Walk.Count, i / 20 % 8, foot);
            rags.Pose(1f, false, pose);
            rags.Hang(1f, pose, threads);
            swung = MathF.Max(swung, rags.Sway);
            foreach (var p in threads) Assert.True(p.Length() < 170f, $"{i}틱 {p}");
            if (i < 40 || i % 20 < 10) continue;         // 첫걸음을 떼거나 새 방향으로 끊어 도는 동안에는 자락이 잠깐 다리에 걸리거나 뒤에 남는다
            foreach (var tie in Rig.Ties)
                if (tie.Length > .5f) stretched = MathF.Max(stretched, Vector3.Distance(threads[tie.A], threads[tie.B]) / tie.Length);
        }
        Assert.InRange(swung, .4f, 4.3f);
        Assert.InRange(stretched, 0f, 2f);
    }

    /// <summary>파낼 때 풀린 쇠고리는 처진 채 남고, 두 번째 파내기에서는 떨어져 바닥에 구른 뒤 사라진다. 등불이 깨지면 유리도 없다.</summary>
    [Fact]
    public void Loosened_hoops_sag_first_and_fall_the_second_time()
    {
        var rags = Fresh();
        var pose = new KnightBone[Rig.Bones];
        for (int i = 0; i < 60; i++) rags.Step(GraveBody.Dig.At(i * World.Dt), 0, default, loose: 2);
        rags.Pose(1f, false, pose);
        float drop0 = Down(0), drop1 = Down(1), drop2 = Down(2);
        Assert.True(drop0 > 1f && drop1 > 1f && MathF.Abs(drop2) < .3f, $"{drop0} {drop1} {drop2}");
        Assert.True(pose[GraveBody.Glass].X.Length() > .5f);

        for (int i = 0; i < 30; i++) rags.Step(GraveBody.Dig.At(i * World.Dt), 0, default, loose: 3, drops: true);
        rags.Pose(1f, false, pose);
        Assert.True(pose[GraveBody.Band].X.Length() > .5f);
        for (int i = 0; i < 90; i++) rags.Step(GraveBody.Idle.Start, 0, default, loose: 3, drops: true);
        rags.Pose(1f, true, pose);
        for (int i = 0; i < GraveBody.Bands; i++) Assert.Equal(0f, pose[GraveBody.Band + i].X.Length());
        Assert.Equal(0f, pose[GraveBody.Glass].X.Length());

        float Down(int band) => pose[GraveBody.Lantern].T.Z - pose[GraveBody.Band + band].T.Z;
    }
}
