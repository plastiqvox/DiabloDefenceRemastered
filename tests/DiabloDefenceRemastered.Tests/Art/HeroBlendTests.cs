using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Art;

/// <summary>실시간 3D 주인공이 자세를 이어 가는 규칙과, 실제 메시로 푼 사이 자세.</summary>
public class HeroBlendTests
{
    private static HeroMesh Mesh() => HeroMesh.Read(File.OpenRead(Path.Combine(RealData.RepoRoot(), "src", "DiabloDefenceRemastered", "OwnAssets", "heroes", "crow.mesh")));

    private static (HeroGait.Shot Shot, float At) Step(HeroMesh mesh, ref HeroGait gait, string name, float time, float dt, Vector2 extra = default, float speed = 95f)
    {
        var motion = mesh.Find(name)!;
        float at = time / motion.Step;
        var shot = gait.Show(mesh, motion, at, dt);
        var stride = HeroBlend.Plant(mesh, motion, at, shot.Cell, extra, speed / mesh.Size);
        mesh.Follow(shot.Cell, 1f, next: shot.Walks ? shot.Next : -1, part: shot.Walks ? shot.Part : 0f, stride: stride, planted: true);
        return (shot, at);
    }

    /// <summary>자세는 장마다 끊기고, 장 사이에는 땅을 디딘 발만 움직인다.</summary>
    [Theory]
    [InlineData("walk")]
    [InlineData("run")]
    public void Gait_HoldsEachPoseAndMovesOnlyThePlantedFoot(string name)
    {
        var mesh = Mesh();
        var motion = mesh.Find(name)!;
        var gait = new HeroGait();
        for (int i = 0; i < motion.Frames; i++)
        {
            Step(mesh, ref gait, name, (i + .1f) * motion.Step, 0f);
            var (feet, gem) = (mesh.LiveFeet, mesh.LiveGem);
            var (shot, _) = Step(mesh, ref gait, name, (i + .7f) * motion.Step, 0f);
            Assert.Equal(motion.First + i, shot.Cell);
            Assert.Equal(motion.First + (i + 1) % motion.Frames, shot.Next);
            Assert.Equal(gem, mesh.LiveGem);
            Assert.Equal(!mesh.Rests(shot.Cell, 0), feet.Right == mesh.LiveFeet.Right);
            Assert.Equal(!mesh.Rests(shot.Cell, 1), feet.Left == mesh.LiveFeet.Left);
        }
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(-1, 0)]
    [InlineData(0, 1)]
    [InlineData(0, -1)]
    [InlineData(1, 1)]
    [InlineData(-1, 1)]
    [InlineData(1, -1)]
    [InlineData(-1, -1)]
    public void Walk_KeepsBothSolesStillUnderLoadInScreenSpace(int x, int y)
    {
        var mesh = Mesh();
        var walk = mesh.Find("walk")!;
        var direction = Vector2.Normalize(new(x, y));
        float yaw = HeroMesh.Yaw(FacingMath.ToColumn(direction, 8));
        var extra = HeroBlend.WalkExtra("walk", direction);
        float pace = 95f / HeroBlend.Cadence("walk", direction);    // 걸음을 앞당긴 만큼 한 장에 몸이 덜 간다
        if (y == 0) Assert.Equal(Vector2.Zero, extra);
        foreach (int start in new[] { 0, walk.Frames / 2 })
        {
            var gait = new HeroGait();
            Vector2? heel = null, ball = null;
            for (int i = 0; i <= 24; i++)
            {
                float time = (start + 1.4f + i * .1f) * walk.Step;
                Step(mesh, ref gait, "walk", time, 0f, extra);
                var foot = start == 0 ? mesh.LiveFeet.Left : mesh.LiveFeet.Right;
                var toe = start == 0 ? mesh.LiveBalls.Left : mesh.LiveBalls.Right;
                Vector2 ground = direction * (pace * time);
                var h = ground + mesh.OnFloor(foot, yaw).Ground;
                var b = ground + mesh.OnFloor(toe, yaw).Ground;
                heel ??= h;
                ball ??= b;
                Assert.InRange(Vector2.Distance(h, heel.Value), 0f, .1f);
                Assert.InRange(Vector2.Distance(b, ball.Value), 0f, .1f);
                Assert.InRange(MathF.Min(foot.Z, toe.Z), -.01f, .2f);
            }
        }
    }

    /// <summary>발이 닿을 때 몸이 낮고, 그 발 위로 올라서며 높아진다. 거꾸로면 몸무게가 실리지 않아 떠다니는 것처럼 보인다.</summary>
    [Theory]
    [InlineData(1, 0)]
    [InlineData(0, 1)]
    [InlineData(0, -1)]
    [InlineData(1, 1)]
    public void Walk_SinksOnTheFootfallAndRisesOverThatFoot(int x, int y)
    {
        var mesh = Mesh();
        var walk = mesh.Find("walk")!;
        var extra = HeroBlend.WalkExtra("walk", Vector2.Normalize(new(x, y)));
        foreach (int fall in new[] { walk.Frames, walk.Frames * 3 / 2 })
        {
            float landed = Height(fall + .5f), over = Height(fall + 3.5f);
            Assert.True(over - landed > .8f, $"디딜 때 {landed:F2}, 올라섰을 때 {over:F2}");
        }

        float Height(float at)
        {
            var gait = new HeroGait();
            Step(mesh, ref gait, "walk", at * walk.Step, 0f, extra);
            return mesh.LiveGem.Z;
        }
    }

    [Fact]
    public void Walk_LiftsTheTrailingToeAndClearsTheStaffThroughTheLoop()
    {
        var mesh = Mesh();
        var walk = mesh.Find("walk")!;
        var extra = HeroBlend.WalkExtra("walk", Vector2.UnitY);
        var gait = new HeroGait();
        for (int i = 0; i <= walk.Frames * 8; i++)
        {
            Step(mesh, ref gait, "walk", i * walk.Step / 8f, 0f, extra);
            Assert.True(mesh.LiveHaft.Butt.Z > 0f);
            float left = MathF.Min(mesh.LiveFeet.Left.Z, mesh.LiveBalls.Left.Z);
            float right = MathF.Min(mesh.LiveFeet.Right.Z, mesh.LiveBalls.Right.Z);
            Assert.InRange(MathF.Min(left, right), -.1f, 1.8f);
            if (i == 9 * 8) Assert.True(mesh.LiveBalls.Left.Z > 1f);
            if (i == 8) Assert.True(mesh.LiveBalls.Right.Z > 1f);
        }
    }

    /// <summary>서 있다가 나서면 무게를 옮기는 장이 먼저 보이고, 끝나면 걸음의 시계와 같은 장으로 들어간다.</summary>
    [Theory]
    [InlineData("walk", HeroBlend.WalkFrom)]
    [InlineData("run", HeroBlend.RunFrom)]
    public void Gait_LeansBeforeTheFirstStrideAndJoinsTheClock(string name, float from)
    {
        var mesh = Mesh();
        var motion = mesh.Find(name)!;
        var on = mesh.Find(name + "_on")!;
        var gait = new HeroGait();
        gait.Show(mesh, mesh.Find("idle")!, 0f, World.Dt);
        var seen = new List<int>();
        for (float at = from; at < HeroGait.First + on.Frames + 2; at += .2f)
        {
            var shot = gait.Show(mesh, motion, at, World.Dt);
            Assert.True(shot.Walks);
            if (seen.Count == 0 || seen[^1] != shot.Cell) seen.Add(shot.Cell);
        }
        Assert.Equal(Enumerable.Range(on.First, on.Frames).Concat([motion.First + HeroGait.First + on.Frames, motion.First + HeroGait.First + on.Frames + 1]), seen);
    }

    /// <summary>멈추면 그때의 걸음에서 만든 장이 차례로 보이고 서 있는 자세로 끝난다. 다시 나서면 바로 걷는다.</summary>
    [Theory]
    [InlineData("walk")]
    [InlineData("run")]
    public void Gait_BrakesFromTheStrideItWasIn(string name)
    {
        var mesh = Mesh();
        var (motion, idle, off) = (mesh.Find(name)!, mesh.Find("idle")!, mesh.Find(name + "_off")!);
        int steps = off.Frames / HeroGait.Phases;
        for (int phase = 0; phase < HeroGait.Phases; phase++)
        {
            var gait = new HeroGait();
            gait.Show(mesh, motion, phase + .2f, World.Dt);
            var seen = new List<int>();
            for (float t = 0f; t < off.Step * steps + .1f; t += World.Dt)
            {
                var shot = gait.Show(mesh, idle, 0f, World.Dt);
                Assert.False(shot.Walks);
                if (seen.Count == 0 || seen[^1] != shot.Cell) seen.Add(shot.Cell);
            }
            Assert.Equal(Enumerable.Range(off.First + phase * steps, steps).Append(idle.First), seen);
        }
        var turn = new HeroGait();
        turn.Show(mesh, motion, 5f, World.Dt);
        turn.Show(mesh, idle, 0f, World.Dt);
        Assert.Equal(mesh.Find(name + "_on")!.First, turn.Show(mesh, motion, HeroGait.First + .4f, World.Dt).Cell);
    }

    /// <summary>걷기와 달리기를 바꿀 때 발의 차례를 지키는 사이 걸음이 보인다. 다른 동작에서 돌아올 때는 끼우지 않는다.</summary>
    [Fact]
    public void Gait_ShiftsThroughAJogOnTheSameFoot()
    {
        var mesh = Mesh();
        var (walk, run, jog) = (mesh.Find("walk")!, mesh.Find("run")!, mesh.Find("jog")!);
        var gait = new HeroGait();
        gait.Show(mesh, walk, 14.5f, World.Dt);
        for (int i = 0; i < 6; i++)
        {
            int at = 14 + i;
            Assert.Equal((i < HeroGait.ShiftToRun ? jog : run).First + at % 16, gait.Show(mesh, run, at + .5f, World.Dt).Cell);
        }
        gait.Clear();
        Assert.Equal(walk.First + 3, gait.Show(mesh, walk, 3.5f, World.Dt).Cell);
    }

    /// <summary>새로 끼운 장에서도 두 발 가운데 하나는 땅에 닿고, 땅 밑으로 꺼지지 않는다. 멈춘 뒤에는 디딘 발이 제자리에 있다.</summary>
    [Fact]
    public void Gait_AddedPosesStandOnTheGround()
    {
        var mesh = Mesh();
        foreach (var name in new[] { "walk_on", "run_on", "walk_off", "run_off", "jog" })
        {
            var set = mesh.Find(name)!;
            for (int i = 0; i < set.Frames; i++)
            {
                mesh.Follow(set.First + i, 1f);
                float left = MathF.Min(mesh.LiveFeet.Left.Z, mesh.LiveBalls.Left.Z), right = MathF.Min(mesh.LiveFeet.Right.Z, mesh.LiveBalls.Right.Z);
                Assert.True(MathF.Min(left, right) > -.2f, $"{name} {i}: {left} {right}");
                if (name is "walk_on" or "walk_off") Assert.True(MathF.Min(left, right) < 1.6f, $"{name} {i}: {left} {right}");
            }
        }
    }

    [Fact]
    public void Walk_PreservesTheHeldBladeAboveTheMovingLegs()
    {
        var mesh = Mesh();
        var walk = mesh.Find("walk")!;
        int held = mesh.Find(HeroBlade.Held)!.First;
        var stride = HeroBlend.Plant(walk, .5f, HeroBlend.WalkExtra("walk", Vector2.UnitY), 95f / mesh.Size);
        mesh.Follow(walk.First, 1f, next: walk.First + 1, part: .5f, stride: stride, planted: true);
        var feet = mesh.LiveFeet;
        var gem = mesh.LiveGem;
        mesh.Follow(walk.First, 1f, next: walk.First + 1, part: .5f, wield: held, armed: 1f, stride: stride, planted: true);
        // 앞으로 다 뻗은 발은 골반이 검을 든 몸으로 바뀌면서 조금 뜰 수 있다
        Assert.InRange(Vector3.Distance(feet.Right, mesh.LiveFeet.Right), 0f, .2f);
        Assert.InRange(Vector3.Distance(feet.Left, mesh.LiveFeet.Left), 0f, .2f);
        Assert.True(Vector3.Distance(gem, mesh.LiveGem) > 1f);
    }

    [Fact]
    public void StairPose_BendsEachLegWithoutChangingTheNextPose()
    {
        var mesh = Mesh();
        var cell = mesh.Find("walk")!.First + 3;
        mesh.Follow(cell, 1f);
        var feet = mesh.LiveFeet;
        var count = mesh.Pose(cell, 0, default, default, 0f, live: true).Points;
        var level = mesh.Points[..count].ToArray();
        mesh.Pose(cell, 0, default, default, 0f, live: true, right: new(0, 0, 5), left: new(0, 0, -2));
        Assert.False(mesh.Points[..count].SequenceEqual(level));
        foreach (var p in mesh.Points[..count]) Assert.True(float.IsFinite(p.LengthSquared()));
        Assert.Equal(feet, mesh.LiveFeet);
        mesh.Pose(cell, 0, default, default, 0f, live: true);
        Assert.True(mesh.Points[..count].SequenceEqual(level));
    }

    private static HeroBlend.Pick Choose(Hero h, float tick) => HeroBlend.Choose(h, h.Anim.Clip, h.Facing, tick, Vector2.UnitY);

    [Theory]
    [InlineData(ClipKind.Walk, true)]
    [InlineData(ClipKind.Run, true)]
    [InlineData(ClipKind.Idle, false)]
    public void Hit_LeavesTheLegsWalking(ClipKind clip, bool moving)
    {
        var h = new Hero { Facing = Vector2.UnitX, RecoilTick = 10, RecoilDir = -Vector2.UnitX, RecoilFacing = Vector2.UnitX };
        h.Anim.Play(clip, true);
        var pick = Choose(h, 11);
        Assert.Equal(moving, pick.Extra is null);
        Assert.Equal(moving, pick.Hit >= HeroResponse.Recoil);
        Assert.Equal(!moving, pick.Extra?.Frame >= HeroResponse.Recoil);
        Assert.Equal(0, Choose(h, 40).Hit);
    }

    /// <summary>구르기에서 일어서면 상체가 구르던 쪽으로 남았다가 돌아온다. 바로 주문을 쏘면 시전이 먼저다.</summary>
    [Fact]
    public void Landing_CarriesTheUpperBodyOnward()
    {
        var h = new Hero { Facing = Vector2.UnitX, LandingTick = 10, BlinkDir = Vector2.UnitX };
        h.Anim.Play(ClipKind.Idle, true);
        var pick = Choose(h, 11);
        Assert.Null(pick.Extra);
        Assert.True(pick.Hit >= HeroResponse.Recoil);
        Assert.InRange(pick.Share, .4f, HeroBlend.CarryShare);
        Assert.True(Choose(h, 18).Share < pick.Share);
        Assert.Equal(0, Choose(h, 10 + HeroBlend.Carry).Hit);
        h.SpellCast = .2f;
        Assert.Equal(0, Choose(h, 11).Hit);
    }

    /// <summary>크게 맞으면 두 배로 오래 젖히고, 주문을 모으거나 막 내보낸 때에도 상체는 젖힌다. 작은 피격은 시전에 가려진다.</summary>
    [Fact]
    public void HeavyHit_ShowsThroughACast()
    {
        var h = new Hero { Facing = Vector2.UnitX, RecoilTick = 10, RecoilDir = -Vector2.UnitX, RecoilFacing = Vector2.UnitX, RecoilHeavy = true };
        h.Anim.Play(ClipKind.Walk, true);
        float walking = Choose(h, 14).Share;
        Assert.Equal(HeroResponse.Recoil + HeroResponse.Steps + 1, Choose(h, 14).Hit);       // 서쪽으로 밀리는 둘째 장
        Assert.True(Choose(h, 25).Hit > 0);
        Assert.Equal(0, Choose(h, 26).Hit);

        var spell = RealArtDefs.Defs.Weapons.Get("firebolt");
        (h.CastAnimSpell, h.SpellCastTotal, h.SpellCast) = (spell, .3f, .2f);
        h.Anim.Play(spell.CastClip, false);
        var casting = Choose(h, 14);
        Assert.True(casting.Cast is not null && casting.Extra is null);
        Assert.True(casting.Hit > 0);
        Assert.InRange(casting.Share, .1f, walking - .1f);
        h.RecoilHeavy = false;
        Assert.Equal(0, Choose(h, 11).Hit);
        (h.RecoilHeavy, h.DashTime) = (true, .3f);
        h.Anim.Play(ClipKind.Dash, false);
        Assert.Equal(0, Choose(h, 14).Hit);
    }

    /// <summary>디딘 발은 몸이 나아간 만큼 물러나야 땅에서 미끄러지지 않는다. 그림의 보폭과 판의 재생 빠르기가 함께 맞아야 한다.</summary>
    [Theory]
    [InlineData("walk", ClipKind.Walk, 95f)]
    [InlineData("run", ClipKind.Run, 148f)]
    public void PlantedFoot_StaysOnTheGround(string name, ClipKind clip, float speed)
    {
        var mesh = Mesh();
        var motion = mesh.Find(name)!;
        var set = RealArtDefs.Defs.HeroClasses.Get("sorcerer").Sprites.Def;
        float step = (set.Clips.Get(clip)!.FrameTime ?? set.FrameTime) * set.BaseSpeed / speed;
        Assert.Equal(motion.Step, step, 3);
        int planted = 0;
        for (int i = 0; i < motion.Frames; i++)
        {
            var (right, left) = Feet(motion.First + i);
            var (rightNext, leftNext) = Feet(motion.First + (i + 1) % motion.Frames);
            foreach (var (a, b) in new[] { (right, rightNext), (left, leftNext) })
            {
                if (a.Z > .9f || b.Z > .9f) continue;
                planted++;
                Assert.InRange((a.Y - b.Y) * mesh.Size, speed * step * .93f, speed * step * 1.07f);
            }
        }
        Assert.True(planted >= 4);

        (Vector3 Right, Vector3 Left) Feet(int cell) { mesh.Follow(cell, 1f); return mesh.LiveFeet; }
    }

    [Theory]
    [InlineData("idle", 1, "run", 2)]
    [InlineData("run", 10, "idle", 1)]
    [InlineData("dash", 8, "run", 1)]
    [InlineData("fire", 5, "walk", 5)]
    public void Follow_RunsFromTheHeldPoseToTheNext_WithoutLeaps(string from, int a, string to, int b)
    {
        var mesh = Mesh();
        int start = mesh.Find(from)!.First + a - 1, end = mesh.Find(to)!.First + b - 1;
        mesh.Follow(end, 1f);
        var (goal, goalGem) = (mesh.LiveFeet, mesh.LiveGem);
        Assert.Equal(0f, Vector3.Distance(mesh.Gem(end), goalGem), 3);
        mesh.Follow(start, 1f);
        var held = mesh.LiveFeet;
        mesh.Hold();
        mesh.Follow(end, 0f);
        Assert.Equal(0f, Vector3.Distance(held.Right, mesh.LiveFeet.Right), 2);
        Assert.Equal(0f, Vector3.Distance(held.Left, mesh.LiveFeet.Left), 2);
        const int steps = 20;
        float farRight = Vector3.Distance(held.Right, goal.Right), farLeft = Vector3.Distance(held.Left, goal.Left);
        var last = mesh.LiveFeet;
        for (int i = 1; i <= steps; i++)
        {
            mesh.Follow(end, i / (float)steps);
            var now = mesh.LiveFeet;
            Assert.InRange(Vector3.Distance(last.Right, now.Right), 0f, farRight / steps + 1.2f);     // 옮기는 발을 드는 몫까지
            Assert.InRange(Vector3.Distance(last.Left, now.Left), 0f, farLeft / steps + 1.2f);
            last = now;
        }
        Assert.Equal(0f, Vector3.Distance(goal.Right, last.Right), 3);
        Assert.Equal(0f, Vector3.Distance(goal.Left, last.Left), 3);
    }

    [Fact]
    public void Follow_AllocatesNothing()
    {
        var mesh = Mesh();
        int hit = mesh.Find("response")!.First + HeroResponse.Recoil;
        void Play(int i) { if (i % 16 == 0) mesh.Hold(); mesh.Follow(i % 40, i % 16 / 15f, hit, .7f); mesh.Pose(i % 40, i % 8, default, default, i, live: true); }
        for (int i = 0; i < 32; i++) Play(i);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 32; i++) Play(i);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
