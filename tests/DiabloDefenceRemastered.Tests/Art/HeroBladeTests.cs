using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Weapons;
using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Art;

/// <summary>프리징 스트라이크: 실제 메시로 푼 얼음 검이 판의 베는 각도를 따라가고, 바닥에 박히지 않는지.</summary>
public class HeroBladeTests
{
    private static readonly HeroMesh Mesh = HeroMesh.Read(File.OpenRead(Path.Combine(RealData.RepoRoot(), "src", "DiabloDefenceRemastered", "OwnAssets", "heroes", "crow.mesh")));

    private static (Vector2 Ground, float Height) Tip(int step, float time, Vector2 dir)
    {
        var (butt, axis) = Mesh.Haft(Mesh.Find(HeroBlade.Cut(step, dir))!, time * HeroBlade.Fps);
        return Mesh.OnFloor(butt + axis * HeroBlade.Tip, HeroBlade.Yaw(step, time, dir));
    }

    /// <summary>보이는 칼끝과 맞는 부채꼴이 같은 때 같은 쪽을 지나야 한다. 어느 쪽을 보고 베어도 같다.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Tip_FollowsTheArcThatHits(int step)
    {
        ref readonly var swing = ref HeroStrike.Of(step);
        for (var d = 0; d < 16; d++)
        {
            var dir = Vector2.Normalize(new Vector2(MathF.Cos(d * MathF.Tau / 16f), MathF.Sin(d * MathF.Tau / 16f)));
            var front = MathF.Atan2(dir.Y * 2f, dir.X);
            for (var time = swing.HitFrom; time <= swing.HitTo; time += 1f / 120f)
            {
                var at = Tip(step, time, dir).Ground;
                var off = MathF.IEEERemainder(MathF.Atan2(at.Y * 2f, at.X) - front - float.DegreesToRadians(HeroStrike.Angle(step, time)), MathF.Tau);
                Assert.True(MathF.Abs(off) < float.DegreesToRadians(24f), $"{step}타 {time:0.000}초 방향 {d}: {float.RadiansToDegrees(off):0}도 어긋남");
            }
        }
    }

    /// <summary>비스듬히 베되 칼끝이 땅속에 박히거나 머리 위로 똑바로 서지 않고, 판정 거리의 꽤 바깥을 지난다. 기운 쪽이 다른 두 짝이 다 그렇다.</summary>
    [Theory]
    [InlineData(1, -1)]
    [InlineData(2, -1)]
    [InlineData(3, -1)]
    [InlineData(1, 1)]
    [InlineData(2, 1)]
    [InlineData(3, 1)]
    public void Tip_StaysAboveTheFloorAndOutWide(int step, int side)
    {
        var dir = new Vector2(side, 0f);
        ref readonly var swing = ref HeroStrike.Of(step);
        var reach = RealArtDefs.Defs.Weapons.Get("freezing_strike").Base["radius"] * swing.ReachMul;
        for (var time = 0f; time <= swing.Length; time += 1f / 120f) Assert.True(Tip(step, time, dir).Height > -1f, $"{step}타 {time:0.000}초 {Tip(step, time, dir).Height}");
        for (var time = swing.HitFrom; time <= swing.HitTo; time += 1f / 120f)
        {
            var (at, high) = Tip(step, time, dir);
            Assert.InRange(new Vector2(at.X, at.Y * 2f).Length(), reach * .4f, reach);
            Assert.InRange(high, 0f, 125f);
        }
    }

    /// <summary>
    /// 세 번 다 한쪽이 높은 사선이고(2026-12-27 사용자 "3타 다 가로베기인 게 좀 심심한데"), 어느 쪽을 보고 베어도 화면에서 칼끝이 지나는 자리가 넓게 열린다.
    /// 면이 시선과 나란해지면 궤적이 가는 막대로 보인다.
    /// </summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Cut_IsSlanted_AndOpensTowardTheEyeFromEverySide(int step)
    {
        ref readonly var swing = ref HeroStrike.Of(step);
        for (var d = 0; d < 32; d++)
        {
            var dir = new Vector2(MathF.Cos(d * MathF.Tau / 32f), MathF.Sin(d * MathF.Tau / 32f));
            List<Vector2> seen = [];
            var (low, high) = (float.MaxValue, float.MinValue);
            for (var time = swing.HitFrom; time <= swing.HitTo; time += 1f / 240f)
            {
                var (at, height) = Tip(step, time, dir);
                seen.Add(at with { Y = at.Y - height * .8660254f });
                (low, high) = (MathF.Min(low, height), MathF.Max(high, height));
            }
            Assert.True(high - low > 60f, $"{step}타 방향 {d}: 높이 차 {high - low:0}");
            // 칼끝이 지난 자리를 돌려 가며 잰 폭 가운데 가장 좁은 것
            var narrow = float.MaxValue;
            for (var a = 0; a < 90; a++)
            {
                var axis = new Vector2(MathF.Cos(a * MathF.PI / 90f), MathF.Sin(a * MathF.PI / 90f));
                narrow = MathF.Min(narrow, seen.Max(p => Vector2.Dot(p, axis)) - seen.Min(p => Vector2.Dot(p, axis)));
            }
            Assert.True(narrow > 34f, $"{step}타 방향 {d}: 폭 {narrow:0}");
        }
    }

    /// <summary>한 바퀴는 되돌아 돌지 않고 제자리로 온다. 1·2타의 몸은 돌지 않는다.</summary>
    [Fact]
    public void Turn_IsOneSmoothCircleOnTheThirdSwingOnly()
    {
        var last = 0f;
        for (var time = 0f; time <= HeroStrike.Of(3).Length; time += 1f / 240f)
        {
            var turn = HeroBlade.Turn(3, time);
            Assert.InRange(turn - last, -1e-4f, .28f);
            Assert.Equal(0f, HeroBlade.Turn(1, time));
            last = turn;
        }
        Assert.Equal(MathF.Tau, last, 4);
    }

    private static (Vector2 Ground, float Height) Tip(string motion, float time)
    {
        var (butt, axis) = Mesh.Haft(Mesh.Find(motion)!, time * HeroBlade.Fps);
        return Mesh.OnFloor(butt + axis * HeroBlade.Tip, HeroMesh.Yaw(Vector2.UnitX));
    }

    /// <summary>
    /// 앞의 두 번은 검을 오른쪽 뒤로 끄는 자세에서 나와 같은 자세로 돌아온다. 몇 번을 벴든 들고 있는 모습이 같다(2026-12-27 사용자 "칼을 한 번 휘둘렀을 때 칼 위치가 이상해").
    /// 이어 베는 타는 앞 타를 끊을 수 있는 때의 자세에서 곧장 시작한다.
    /// </summary>
    [Fact]
    public void Swings_StartAndEndInTheSameGuard_AndChainWithoutAJump()
    {
        var guard = Tip(HeroBlade.Held, 0f);
        HeroStrike.Swing first = HeroStrike.Of(1), second = HeroStrike.Of(2);
        foreach (var v in new[] { "", "b" })
        {
            Near(guard, Tip("strike1" + v, 0f));
            Near(guard, Tip("strike1" + v, first.Length));
            Near(guard, Tip("strike2" + v, second.Length));
            Near(Tip("strike1" + v, first.Chain), Tip("strike2" + v, 0f));
            Near(Tip("strike2" + v, second.Chain), Tip("strike3" + v, 0f));
        }

        static void Near((Vector2 Ground, float Height) a, (Vector2 Ground, float Height) b) =>
            Assert.True(Vector2.Distance(a.Ground, b.Ground) < 3f && MathF.Abs(a.Height - b.Height) < 3f, $"{a} / {b}");
    }

    /// <summary>늦게 이을 때 검을 넘기는 동작은 되돌린 자세에서 나와 두 번째 타의 도중으로 들어간다.</summary>
    [Fact]
    public void Carry_LeadsFromTheGuardIntoTheSecondSwing()
    {
        foreach (var v in new[] { "", "b" })
            foreach (var (a, b) in new[] { (Tip(HeroBlade.Held, 0f), Tip("carry" + v, 0f)), (Tip("carry" + v, HeroStrike.Carry + HeroBlade.Join), Tip("strike2" + v, HeroBlade.Join)) })
                Assert.True(Vector2.Distance(a.Ground, b.Ground) < 3f && MathF.Abs(a.Height - b.Height) < 3f, $"{a} / {b}");
    }

    /// <summary>
    /// 넘기는 검은 벨 때까지 한쪽으로만 돌고, 도중에 서지 않는다(2026-12-28 모션 검사: 왼쪽으로 넘어간 검이 2타의 젖히는 대목을 만나 되감겨, 올랐다 처졌다 다시 오르며 출렁였다).
    /// </summary>
    [Theory]
    [InlineData("")]
    [InlineData("b")]
    public void Carry_TurnsOneWay_UntilTheCut(string v)
    {
        (float Way, Vector3 Tip) At(float time)
        {
            var (butt, axis) = time < HeroBlade.Join ? Mesh.Haft(Mesh.Find("carry" + v)!, (HeroStrike.Carry + time) * HeroBlade.Fps) : Mesh.Haft(Mesh.Find("strike2" + v)!, time * HeroBlade.Fps);
            return (MathF.Atan2(axis.X, axis.Y), butt + axis * HeroBlade.Tip);
        }
        var (last, turned) = (At(-HeroStrike.Carry), 0f);
        for (var time = -HeroStrike.Carry + 1f / 60f; time <= HeroStrike.Of(2).HitTo; time += 1f / 60f)
        {
            var now = At(time);
            var step = float.RadiansToDegrees(MathF.IEEERemainder(now.Way - last.Way, MathF.Tau));
            Assert.InRange(step, -.5f, 45f);
            Assert.True(Vector3.Distance(now.Tip, last.Tip) > 1f, $"{time:0.000}초: {Vector3.Distance(now.Tip, last.Tip):0.0}");
            (last, turned) = (now, turned + step);
        }
        Assert.InRange(turned, 300f, 400f);
    }

    /// <summary>
    /// 몸이 나아가는 동안 디딘 발은 땅에 박혀 있다. 적이 가까워 조금만 내디디거나 제자리에서 베어도 그렇다
    /// (2026-12-27 사용자 "모션이 어색한데": 몸은 밀려가는데 다리는 선 채여서 미끄러져 보였다).
    /// </summary>
    [Theory]
    [InlineData(1, 1f)]
    [InlineData(1, .5f)]
    [InlineData(1, 0f)]
    [InlineData(2, 1f)]
    [InlineData(2, .5f)]
    [InlineData(2, 0f)]
    [InlineData(3, 1f)]
    [InlineData(3, .5f)]
    [InlineData(3, 0f)]
    public void Feet_StayWhereTheyAreSet_HoweverFarTheStepGoes(int step, float share)
    {
        var mesh = HeroMesh.Read(File.OpenRead(Path.Combine(RealData.RepoRoot(), "src", "DiabloDefenceRemastered", "OwnAssets", "heroes", "crow.mesh")));
        ref readonly var swing = ref HeroStrike.Of(step);
        var lunge = swing.Lunge * share;
        foreach (var dir in new[] { Vector2.UnitX, -Vector2.UnitX })
            foreach (var left in new[] { false, true })
            {
                var motion = mesh.Find(HeroBlade.Cut(step, dir))!;
                Vector2? set = null;
                for (var frame = 0f; frame < swing.Chain * HeroBlade.Fps; frame += .5f)
                {
                    var time = frame / HeroBlade.Fps;
                    if (!HeroBlade.Planted(step, time, left)) { set = null; continue; }
                    var (right, other) = HeroBlade.Tread(step, time, lunge);
                    mesh.Follow(motion.First + (int)frame, 1f, next: motion.First + (int)frame + 1, part: frame % 1f, right: right / mesh.Size, left: other / mesh.Size);
                    var ball = left ? mesh.LiveBalls.Left : mesh.LiveBalls.Right;
                    var at = mesh.OnFloor(ball, HeroBlade.Yaw(step, time, dir)).Ground + dir * lunge * HeroStrike.Gone(step, time);
                    set ??= at;
                    Assert.True(new Vector2(at.X - set.Value.X, (at.Y - set.Value.Y) * 2f).Length() < 3f, $"{step}타 {(left ? "왼발" : "오른발")} {time:0.000}초 {motion.Name}: {at - set}");
                }
            }
    }

    /// <summary>베는 앞뒤에도 칼이 멈춰 서지 않는다. 이어 벨 때까지 칼끝이 늘 조금은 움직인다.</summary>
    [Theory]
    [InlineData("strike1", 1)]
    [InlineData("strike2", 2)]
    [InlineData("strike1b", 1)]
    [InlineData("strike2b", 2)]
    public void Swings_NeverFreeze(string name, int cut)
    {
        for (var time = 0f; time <= HeroStrike.Of(cut).Chain - .1f; time += 1f / 60f)
        {
            var gone = 0f;
            for (var i = 0; i < 12; i++)
            {
                var (a, b) = (Tip(name, time + i / 120f), Tip(name, time + (i + 1) / 120f));
                gone += new Vector3(b.Ground.X - a.Ground.X, (b.Ground.Y - a.Ground.Y) * 2f, b.Height - a.Height).Length();
            }
            Assert.True(gone > 6f, $"{name} {time:0.000}초: {gone:0.0}px");
        }
    }

    /// <summary>검을 맺는 동작은 지팡이를 세워 들고 있다가 검을 들고 서는 자세로 내려온다.</summary>
    [Fact]
    public void Forge_HoldsTheStaffUp_AndEndsInTheGuard()
    {
        var motion = Mesh.Find(HeroBlade.Forge)!;
        Assert.True((motion.Frames - 1) / HeroBlade.Fps >= HeroBlade.ForgeEnd);
        (Vector2 Ground, float Height) At(float time)
        {
            var (butt, axis) = Mesh.Haft(motion, time * HeroBlade.Fps);
            return Mesh.OnFloor(butt + axis * HeroBlade.Tip, HeroBlade.Yaw(1, 0f, Vector2.UnitX));
        }
        for (var time = 0f; time <= .30f; time += 1f / 60f) Assert.True(At(time).Height > 80f, $"{time:0.000}초 {At(time).Height}");
        var (end, high) = At(HeroBlade.ForgeEnd);
        var (guard, low) = Tip(HeroBlade.Held, 0f);
        Assert.True(Vector2.Distance(end, guard) < 14f && MathF.Abs(high - low) < 20f, $"{end} {high} / {guard} {low}");
    }

    /// <summary>검을 들고 섰다가 휘둘러도 칼은 휘두르는 동작을 그대로 따른다. 들고 있던 상체가 남으면 칼은 멈춰 있는데 궤적만 지나간다(2026-12-27 사용자 "칼은 가만히 있는데 휘두르는 걸로 보이는 현상").</summary>
    [Fact]
    public void Swinging_AfterCarrying_MovesTheBlade()
    {
        var mesh = HeroMesh.Read(File.OpenRead(Path.Combine(RealData.RepoRoot(), "src", "DiabloDefenceRemastered", "OwnAssets", "heroes", "crow.mesh")));
        var held = mesh.Find(HeroBlade.Held)!.First;
        foreach (var name in (string[])["forge", "strike1", "strike2", "strike3", "strike1b", "strike2b", "strike3b", "carry", "carryb"])
        {
            var cut = mesh.Find(name)!;
            for (var i = 0; i < cut.Frames - 1; i++)
            {
                mesh.Follow(cut.First + i, 1f, next: cut.First + i + 1, wield: held, armed: 1f);
                var (butt, axis) = mesh.LiveHaft;
                var (from, way) = mesh.Haft(cut, i);
                Assert.True(Vector3.Distance(butt + axis * HeroBlade.Tip, from + way * HeroBlade.Tip) < .5f, $"{name} {i}");
            }
        }
    }

    /// <summary>검을 들고 서면 여덟 방향 어디서도 칼이 시선과 나란해지지 않는다. 나란하면 날이 토막처럼 짧아 보인다.</summary>
    [Fact]
    public void Carrying_ShowsTheBladeFromEverySide()
    {
        var mesh = HeroMesh.Read(File.OpenRead(Path.Combine(RealData.RepoRoot(), "src", "DiabloDefenceRemastered", "OwnAssets", "heroes", "crow.mesh")));
        mesh.Follow(mesh.Find("idle")!.First, 1f, wield: mesh.Find(HeroBlade.Held)!.First, armed: 1f);
        var (butt, axis) = mesh.LiveHaft;
        for (var dir = 0; dir < 8; dir++)
        {
            Vector3 hilt = mesh.ToScreen(butt + axis * HeroBlade.Hilt, dir), tip = mesh.ToScreen(butt + axis * HeroBlade.Tip, dir);
            var seen = new Vector2(tip.X - hilt.X, tip.Y - hilt.Y).Length() / Vector3.Distance(hilt, tip);
            Assert.True(seen > .5f, $"방향 {dir}: {seen:0.00}");
        }
    }

    /// <summary>얼음이 다 자라면 가드 위의 지팡이는 날에 먹혀 보이지 않고, 자루는 그대로다. 검이 없으면 지팡이가 온전하다.</summary>
    [Fact]
    public void Staff_GivesWayToTheBlade_AboveTheGuard()
    {
        var mesh = HeroMesh.Read(File.OpenRead(Path.Combine(RealData.RepoRoot(), "src", "DiabloDefenceRemastered", "OwnAssets", "heroes", "crow.mesh")));
        var (idle, held) = (mesh.Find("idle")!, mesh.Find(HeroBlade.Held)!);
        for (var dir = 0; dir < 8; dir++)
        {
            Vector3[] Posed(float form)
            {
                mesh.Follow(idle.First, 1f, wield: held.First, armed: 1f);
                mesh.Iced = form;
                return mesh.Points[..mesh.Pose(idle.First, dir, default, default, 0f, live: true).Points].ToArray();
            }
            Vector3[] staff = Posed(0f), half = Posed(.5f), sword = Posed(1f);
            var (butt, axis) = mesh.LiveHaft;
            Vector3 from = mesh.OnScreen(butt, HeroMesh.Yaw(dir)), way = Vector3.Normalize(mesh.OnScreen(butt + axis, HeroMesh.Yaw(dir)) - from);
            var guard = Vector3.Distance(from, mesh.OnScreen(butt + axis * HeroBlade.Hilt, HeroMesh.Yaw(dir)));
            var gone = 0;
            for (var i = 0; i < staff.Length; i++)
            {
                if (staff[i] == sword[i]) continue;
                gone++;
                var (along, off) = Split(sword[i]);
                Assert.True(along > guard - 1f, $"{dir}: 자루 {along}");
                Assert.True(off < .01f, $"{dir}: 날 밖으로 {off}");
                Assert.True(Split(half[i]).Off <= Split(staff[i]).Off + .01f);
            }
            Assert.True(gone > 50, $"{dir}: {gone}");

            (float Along, float Off) Split(Vector3 p)
            {
                var along = Vector3.Dot(p - from, way);
                return (along, Vector3.Distance(p, from + way * along));
            }
        }
    }

    /// <summary>방향 열과 남은 각을 더하면 원래 각이고, 남은 각은 반 칸을 넘지 않는다.</summary>
    [Fact]
    public void Column_SplitsTheYawIntoTheNearestDirection()
    {
        for (var yaw = -7f; yaw < 13f; yaw += .037f)
        {
            var (dir, turn) = HeroMesh.Column(yaw);
            Assert.InRange(dir, 0, 7);
            Assert.InRange(turn, -.3928f, .3928f);
            Assert.Equal(0f, MathF.IEEERemainder(HeroMesh.Yaw(dir) + turn - yaw, MathF.Tau), 3);
        }
    }

    /// <summary>검을 들고 서고 걷고 뛰는 내내 칼끝이 바닥 위에 있고, 두 손은 자루를 놓지 않는다.</summary>
    [Theory]
    [InlineData("idle")]
    [InlineData("walk")]
    [InlineData("run")]
    public void Carrying_KeepsTheBladeOffTheFloor(string name)
    {
        var mesh = HeroMesh.Read(File.OpenRead(Path.Combine(RealData.RepoRoot(), "src", "DiabloDefenceRemastered", "OwnAssets", "heroes", "crow.mesh")));
        var (motion, held) = (mesh.Find(name)!, mesh.Find(HeroBlade.Held)!);
        for (var i = 0; i < motion.Frames; i++)
        {
            mesh.Follow(motion.First + i, 1f, wield: held.First, armed: 1f);
            var (butt, axis) = mesh.LiveHaft;
            var (at, high) = mesh.OnFloor(butt + axis * HeroBlade.Tip, 0f);
            Assert.True(high > 0f, $"{name} {i}: {high}");
            Assert.True(new Vector2(at.X, at.Y * 2f).Length() > 30f, $"{name} {i}: {at}");
        }
        // 막 벤 검을 걸으면서 되돌리는 동안에도 바닥에 박히지 않는다
        foreach (var cut in (string[])["strike1", "strike2", "strike1b", "strike2b"])
        {
            var back = mesh.Find(cut)!;
            for (var i = (int)(HeroStrike.Of(1).Chain * HeroBlade.Fps); i < back.Frames; i++)
            {
                mesh.Follow(motion.First + i % motion.Frames, 1f, wield: back.First + i, armed: 1f);
                var (butt, axis) = mesh.LiveHaft;
                Assert.True(mesh.OnFloor(butt + axis * HeroBlade.Tip, 0f).Height > 0f, $"{name} {cut} {i}");
            }
        }
    }
}
