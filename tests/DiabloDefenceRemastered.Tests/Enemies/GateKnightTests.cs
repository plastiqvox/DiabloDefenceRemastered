using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Modules;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using DiabloDefenceRemastered.Core.Sim.Road;
using DiabloDefenceRemastered.Tests.Art;

namespace DiabloDefenceRemastered.Tests.Enemies;

/// <summary>문지기 기사: 그림과 판정이 같은 칼을 보는가, 표의 숫자가 유한한가, 석상에서 깨어나 싸우고 투구가 떨어지는 차례.</summary>
public sealed class GateKnightTests
{
    private const float Radius = 10f;

    public static TheoryData<KnightMove> Strikes() => [.. Enum.GetValues<KnightMove>().Where(m => GateKnightBody.Blows(m).Length > 0)];

    public static TheoryData<KnightMove> Everything() => [.. Enum.GetValues<KnightMove>().Where(m => m is not (KnightMove.None or KnightMove.Statue))];

    private static Vector2 Ahead(Vector2 dir, float ground) => dir * (ground / new Vector2(dir.X, dir.Y * FacingMath.IsoYScale).Length());

    // 선 자리에서 그대로 휘두를 때 n 번째 칼이 그 자리를 지나가는가
    private static bool Touched(KnightMove move, int n, Vector2 dir, Vector2 at)
    {
        var blow = GateKnightBody.Blows(move)[n];
        for (var t = blow.On - World.Dt; t < blow.Off; t += World.Dt)
            if (GateKnightBody.BladeTouches(move, t, t + World.Dt, Vector2.Zero, dir, blow, at, Radius)) return true;
        return false;
    }

    // 공중제비로 내려찍은 칼은 몸이 꺼지고 비틀리는 동안에도 박힌 자리에 남는다
    [Theory]
    [InlineData(KnightMove.Leap, 0)]
    [InlineData(KnightMove.Triple, 0)]
    [InlineData(KnightMove.Flips, 0)]
    [InlineData(KnightMove.Flips, 1)]
    [InlineData(KnightMove.Flips, 2)]
    public void StuckBlade_StaysWhereItLanded(KnightMove move, int n)
    {
        var slam = GateKnightBody.Slams(move)[n];
        var from = GateKnightBody.Blade(move, slam.T + .08f);
        float sunk = 0f;
        for (float t = slam.T + .08f; t < slam.T + .34f; t += World.Dt)
        {
            var (hilt, tip) = GateKnightBody.Blade(move, t);
            // 발밑 기준이라 몸이 나아간 길을 뺀다
            Assert.InRange(Vector2.Distance(new(tip.X, tip.Y - GateKnightBody.Way(move, t)), new(slam.X, slam.Y)), 0f, .2f);
            Assert.InRange(tip.Z, -.9f, -.5f);
            sunk = MathF.Max(sunk, Vector3.Distance(hilt - tip, from.Hilt - from.Tip));
        }
        Assert.True(sunk > .2f, $"자루가 움직인 거리 {sunk}");   // 칼이 통째로 얼어붙지는 않는다
    }

    [Theory]
    [MemberData(nameof(Strikes))]
    public void Blade_CutsOnlyWhatItPassesThrough_InEveryDirection(KnightMove move)
    {
        for (var n = 0; n < GateKnightBody.Blows(move).Length; n++)
        {
            var reach = GateKnightBody.Reach(move, n) * GateKnightRig.Unit;
            Assert.InRange(reach, 120f, 260f);
            for (var column = 0; column < 8; column++)
            {
                var ahead = FacingMath.FromColumn(column, 8);
                // 칼이 지나는 거리 안의 어딘가에서는 맞고, 끝 바깥에서는 어느 쪽에 서도 맞지 않는다.
                Assert.True(Enumerable.Range(4, 6).Any(k => Touched(move, n, ahead, Ahead(ahead, reach * k * .1f))), $"{move} {n + 1}번째 칼이 {column} 쪽 앞을 지나지 않는다");
                for (var side = 0; side < 8; side++)
                    Assert.False(Touched(move, n, ahead, Ahead(FacingMath.FromColumn(side, 8), reach + Radius + 8f)), $"{move} {n + 1}번째 칼이 닿지 않을 자리를 베었다");
            }
        }
    }

    [Theory]
    [MemberData(nameof(Strikes))]
    public void Trail_FollowsTheBlade(KnightMove move)
    {
        for (var n = 0; n < GateKnightBody.Blows(move).Length; n++)
        {
            var blow = GateKnightBody.Blows(move)[n];
            for (var t = blow.On; t <= blow.Off; t += .011f)
            {
                var (real, drawn) = (GateKnightBody.Blade(move, t), GateKnightBody.Swing(move, n, t));
                Assert.InRange(Vector3.Distance(real.Tip, drawn.Tip), 0f, .12f);
                Assert.InRange(Vector3.Distance(real.Hilt, drawn.Hilt), 0f, .12f);
            }
        }
    }

    [Theory]
    [MemberData(nameof(Everything))]
    public void Body_StaysWhole_AndEndsUnwound(KnightMove move)
    {
        Span<KnightBone> bones = stackalloc KnightBone[KnightBones.Count];
        var length = GateKnightBody.Length(move);
        for (var t = 0f; t <= length; t += World.Dt)
        {
            GateKnightRig.Solve(GateKnightBody.Pose(move, t), bones, GateKnightBody.Drawing(move, t));
            bones[KnightBones.Helm] = KnightLimbs.Helm(bones, GateKnightBody.Neck(move, t), t, 1f);
            foreach (ref readonly var b in bones) Assert.True(float.IsFinite(b.T.LengthSquared() + b.X.LengthSquared() + b.Y.LengthSquared()), $"{move} {t:0.00}초의 뼈가 깨졌다");
        }
        // 구르고 돈 몸은 바퀴를 채우고 끝나야 다음 자세로 되감기지 않는다.
        if (move == KnightMove.Die) return;
        var end = GateKnightBody.Pose(move, length);
        foreach (var c in (int[])[KnightStance.Fl, KnightStance.Sp]) Assert.InRange(MathF.Abs(MathF.IEEERemainder(end[c], 360f)), 0f, .5f);
    }

    [Fact]
    public void Rake_TouchesOnlyWhereTheHandPasses()
    {
        static bool Touched(Vector2 dir, Vector2 at)
        {
            for (var t = -World.Dt; t < GateKnightBody.RakeSpan; t += World.Dt)
                if (GateKnightBody.RakeTouches(t, t + World.Dt, Vector2.Zero, dir, 0f, at, Radius)) return true;
            return false;
        }

        const float reach = GateKnightBody.RakeReach * GateKnightRig.Unit;
        for (var column = 0; column < 8; column++)
        {
            var ahead = FacingMath.FromColumn(column, 8);
            foreach (var k in (float[])[.3f, .6f, .9f]) Assert.True(Touched(ahead, Ahead(ahead, reach * k)), $"{column} 쪽 앞의 {k} 거리를 지나지 않는다");
            Assert.False(Touched(ahead, Ahead(-ahead, reach * .6f)), $"{column} 쪽에서 등 뒤를 긁었다");
            for (var side = 0; side < 8; side++) Assert.False(Touched(ahead, Ahead(FacingMath.FromColumn(side, 8), reach + Radius + 14f)), "닿지 않을 자리를 긁었다");
        }
    }

    // 덧치기를 시작했으면 가만히 선 상대는 맞는다. 헛손질이 뻔한 자리에서는 시작하지 않는다.
    [Fact]
    public void Rake_StartsOnlyWhereItWouldHit()
    {
        var ahead = FacingMath.FromColumn(0, 8);
        Vector2 At(float az, float far) => GateKnightBody.Floor(new Vector2(GateKnightRig.Toward(az, 0f).X, GateKnightRig.Toward(az, 0f).Y) * far, ahead);
        foreach (var far in (float[])[6f, 11f, 17f])
            for (var az = -GateKnightBody.RakeWide; az <= GateKnightBody.RakeWide; az += 15f)
                Assert.True(GateKnightBody.RakeCovers(Vector2.Zero, ahead, At(az, far), Radius), $"{az} 도 {far} 에서 긁지 않는다");
        Assert.False(GateKnightBody.RakeCovers(Vector2.Zero, ahead, At(180f, 11f), Radius), "등 뒤를 헛긁는다");
        for (var az = -180f; az < 180f; az += 30f) Assert.False(GateKnightBody.RakeCovers(Vector2.Zero, ahead, At(az, 24f), Radius), "닿지 않을 상대를 헛긁는다");
    }

    // 빚은 손과 크기가 비슷한 손. 손가락이 나란히 뻗어 있다.
    private static KnightHand PlainHand()
    {
        var joints = new Vector3[5 * 4];
        var axes = new Vector3[5 * 9];
        for (var n = 0; n < 5; n++)
        {
            for (var k = 0; k < 4; k++) joints[n * 4 + k] = new(1.6f + k * .95f, (2 - n) * .4f, 0f);
            for (var k = 0; k < 3; k++) (axes[n * 9 + k * 3], axes[n * 9 + k * 3 + 1], axes[n * 9 + k * 3 + 2]) = (Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ);
        }
        return new(joints, axes);
    }

    // 목의 손은 용수철을 따라 늦게 온다. 판정이 서는 순간에 손이 그 자리에 와 있어야 한다.
    [Theory]
    [InlineData(KnightMove.Flail)]
    [InlineData(KnightMove.Sweep)]
    [InlineData(KnightMove.Cuts)]
    [InlineData(KnightMove.Rush)]
    [InlineData(KnightMove.Thrust)]
    [InlineData(KnightMove.Late)]
    public void Hand_IsWhereTheRuleSaysItIs(KnightMove move)
    {
        Span<KnightBone> bones = stackalloc KnightBone[KnightBones.Count];
        Span<KnightBone> hand = stackalloc KnightBone[KnightArm.Bones];
        var arm = new KnightArm(PlainHand());
        float clock = 0f;
        for (var warm = 0; warm < 60; warm++, clock += World.Dt)
        {
            GateKnightRig.Solve(GateKnightBody.Pose(move, 0f), bones);
            arm.Step(bones, Vector2.Zero, 0f, -Vector2.UnitY, move, 0f, 1f, 9f + clock, clock, World.Dt);
        }
        var checks = 0;
        var (encore, again) = GateKnightBody.Encore(move);
        var spot = new Vector2(3f, -11f);
        for (var t = 0f; t < GateKnightBody.Length(move); t += World.Dt, clock += World.Dt)
        {
            GateKnightRig.Solve(GateKnightBody.Pose(move, t), bones);
            arm.Step(bones, Vector2.Zero, 0f, -Vector2.UnitY, move, t, 1f, 9f + clock, clock, World.Dt, new(encore, t - again, spot));
            arm.Show(1f, Vector3.Zero, hand);
            var tip = hand[KnightArm.Finger + 8].At(new(KnightArm.Wrist + 4.45f, 0f, 0f));
            if (move == KnightMove.Flail && MathF.Abs(t - GateKnightBody.FlailAt) < World.Dt * .6f || encore == KnightEncore.Slap && MathF.Abs(t - again) < World.Dt * .6f)
            {
                var palm = hand[KnightArm.Palm].At(new(KnightArm.Wrist + 1.6f, 0f, 0f));
                Assert.InRange(Vector2.Distance(new(palm.X, palm.Y), encore == KnightEncore.Slap ? spot : GateKnightBody.PalmAt(1f)), 0f, 2.6f);
                Assert.InRange(palm.Z, 0f, 3f);
                checks++;
            }
            if (move == KnightMove.Sweep && t is > GateKnightBody.LashAt and < GateKnightBody.LashAt + .16f)
            {
                var (az, far) = GateKnightBody.Lash(t);
                var at = GateKnightRig.Toward(az, 0f) * far;
                Assert.InRange(Vector2.Distance(new(tip.X, tip.Y), new(at.X, at.Y)), 0f, 3f);
                checks++;
            }
            if (encore == KnightEncore.Rake && t > again && t < again + GateKnightBody.RakeSpan)
            {
                Assert.InRange(Vector3.Distance(tip, GateKnightBody.Rake(t - again, MathF.Atan2(spot.X, -spot.Y) * 180f / MathF.PI)), 0f, 5f);
                checks++;
            }
        }
        Assert.True(checks > 0);
    }

    [Theory]
    [MemberData(nameof(Everything))]
    public void Hand_NeverBreaks(KnightMove move)
    {
        Span<KnightBone> bones = stackalloc KnightBone[KnightBones.Count];
        Span<KnightBone> hand = stackalloc KnightBone[KnightArm.Bones];
        var arm = new KnightArm(PlainHand());
        for (float t = 0f, length = GateKnightBody.Length(move); t <= length; t += World.Dt)
        {
            GateKnightRig.Solve(GateKnightBody.Pose(move, t), bones);
            float turn = t * 2f;      // 상대가 둘레를 돈다
            arm.Step(bones, Vector2.Zero, 0f, new(MathF.Sin(turn), -MathF.Cos(turn)), move, t, 1f, move == KnightMove.Unhelm ? MathF.Max(0f, t - GateKnightBody.BurstAt) : 9f + t, t, World.Dt);
            arm.Show(.5f, Vector3.Zero, hand);
            foreach (ref readonly var b in hand[..KnightArm.Link])
                Assert.True(b.At(new(KnightArm.Wrist, 0f, 0f)).Length() < 60f, $"{move} {t:0.00}초의 손이 튀었다");
        }
    }

    [Fact]
    public void FallenHelmet_ComesToRestOnTheGround()
    {
        foreach (var yaw in (float[])[0f, 1.2f, 3f, -2f])
        {
            var before = GateKnightBody.BurstAt;
            var last = KnightHelm.At(before, yaw).T;
            for (var t = before; t < KnightHelm.Still; t += World.Dt)
            {
                var at = KnightHelm.At(t, yaw).T;
                Assert.InRange(Vector3.Distance(at, last), 0f, 1.2f);
                Assert.True(at.Z > .5f, $"{t:0.00}초에 투구가 땅에 묻혔다");
                last = at;
            }
            var (still, later) = (KnightHelm.At(KnightHelm.Still, yaw), KnightHelm.At(KnightHelm.Still + 1f, yaw));
            Assert.InRange(Vector3.Distance(still.T, later.T), 0f, .05f);
        }
    }

    [Fact]
    public void GreatPalm_LandsWhereTheRuleSaysItDoes()
    {
        Span<KnightBone> bones = stackalloc KnightBone[KnightBones.Count];
        for (var stretch = .4f; stretch <= 1.08f; stretch += .08f)
        {
            GateKnightRig.Solve(GateKnightBody.Pose(KnightMove.Flail, GateKnightBody.FlailAt, stretch), bones);
            var helm = KnightLimbs.Helm(bones, GateKnightBody.Neck(KnightMove.Flail, GateKnightBody.FlailAt, stretch), 0f, 0f).At(KnightLimbs.HelmHeart);
            Assert.InRange(Vector2.Distance(new(helm.X, helm.Y), GateKnightBody.PalmAt(stretch)), 0f, .6f);
        }
    }

    // ── 길 끝의 싸움 ─────────────────────────────────────

    private static RunSession Start(bool god = true, ulong seed = 7) =>
        new(RealArtDefs.Defs, GameModules.CreateContext(), new RunStart(seed, RealArtDefs.Defs.Stages.Get("stage_forest"), RealArtDefs.Defs.HeroClasses.Get("sorcerer"), RunOptions.Default with { God = god }, 0));

    private static void Step(World w)
    {
        w.Command = default;
        w.Simulation!.Step();
        w.Presentation.Clear();
    }

    private static (RoadLeg Leg, Enemy Knight) Meet(World w)
    {
        Step(w);
        w.Hero.Pos = w.Hero.PrevPos = w.Road!.End;
        Step(w);
        var leg = w.Road.Legs[^1];
        Assert.True(leg.Fighting);
        return (leg, w.Enemies.Get(leg.Folk[0].Id)!);
    }

    [Fact]
    public void Statue_IsStoneUntilTheGateShuts_ThenWakesUnhurt()
    {
        var w = Start().World;
        Step(w);
        Assert.DoesNotContain(w.Enemies.Items.ToArray(), e => e.Def.Id == GateKnight.Id);
        Assert.Contains(w.Road!.Legs[^1].Folk[0].At, w.Road.Stones);
        var (leg, knight) = Meet(w);
        var stood = knight.Pos;
        var woke = GateKnightBody.Length(KnightMove.Wake);
        for (var i = 0; i < woke * World.TicksPerSecond - 6; i++)
        {
            Step(w);
            Assert.InRange(Vector2.Distance(stood, knight.Pos), 0f, 60f);
            if (knight.Action.Active && knight.Action.Stage == (byte)KnightMove.Wake) Assert.True(knight.InvulnUntilTick > w.Tick);
        }
        for (var i = 0; i < 60 * 12 && (KnightMove)knight.Action.Stage is KnightMove.None or KnightMove.Wake; i++) Step(w);
        Assert.True((KnightMove)knight.Action.Stage > KnightMove.Wake);
        Assert.Contains(w.BossBars, b => b.Id == knight.Id);
        Assert.True(leg.Fighting);
    }

    [Fact]
    public void Helmet_FallsOnce_AtHalfHealth()
    {
        var w = Start().World;
        var (_, knight) = Meet(w);
        for (var i = 0; i < 60 * 6; i++) Step(w);
        knight.Hp = knight.MaxHp * .4f;
        var (falls, was, later) = (0, KnightMove.None, false);
        for (var i = 0; i < 60 * 45; i++)
        {
            Step(w);
            var move = knight.Action.Active ? (KnightMove)knight.Action.Stage : KnightMove.None;
            if (move == KnightMove.Unhelm && was != move) falls++;
            if (move is KnightMove.Sweep or KnightMove.Burrow or KnightMove.Flail or KnightMove.Flips)
            {
                Assert.Equal(1, falls);
                later = true;
            }
            was = move;
        }
        Assert.Equal(1, falls);
        Assert.True(later);
        Assert.True(GateKnight.Unhelmed(knight));
    }

    // 콤보 끝에 남아 있는 상대에게 손이 한 번 더 친다. 투구가 떨어지기 전에는 치지 않고, 덧친 뒤에는 다음 동작을 잇지 않고 틈을 준다.
    [Fact]
    public void Encore_FollowsWholeCombos_OnlyAfterTheHelmetFalls_AndLeavesAnOpening()
    {
        var seen = new HashSet<KnightEncore>();
        for (var seed = 1ul; seed <= 4; seed++)
        {
            var w = Start(seed: seed).World;
            var (_, knight) = Meet(w);
            for (var i = 0; i < 60 * 25; i++)
            {
                Step(w);
                Assert.False(knight.Action is { Active: true, Sub: 1 }, "투구를 쓴 채 손으로 쳤다");
            }
            knight.Hp = knight.MaxHp * .4f;
            var (was, last, open) = ((KnightMove?)null, 0f, 0);
            for (var i = 0; i < 60 * 60; i++)
            {
                Step(w);
                if (knight.Action is { Active: true, Sub: 1 })
                {
                    var move = (KnightMove)knight.Action.Stage;
                    var (kind, at) = GateKnightBody.Encore(move);
                    Assert.True(GateKnight.Unhelmed(knight));
                    Assert.NotEqual(KnightEncore.None, kind);
                    if (kind == KnightEncore.Slap && knight.Action.T > at - .1f)
                        Assert.InRange(((knight.Action.Point - knight.Pos) * new Vector2(1f, FacingMath.IsoYScale)).Length(), 0f, GateKnightBody.SlapReach * GateKnightRig.Unit + 12f);
                    seen.Add(kind);
                    (was, last, open) = (move, knight.Action.T, 0);
                    continue;
                }
                if (was is not { } done) continue;
                Assert.False(knight.Action.Active, $"{done} 뒤에 손으로 치고 곧바로 다음 동작을 이었다");
                Assert.True(last > GateKnightBody.Encore(done).At + GateKnightBody.EncoreRest - World.Dt * 2f, $"{done} 의 덧치기가 {last:0.00}초에 끊겼다");
                if (++open >= 12) was = null;
            }
        }
        Assert.Equal(2, seen.Count);
    }

    // 공중제비로 내려찍은 뒤는 늘 때릴 차례다. 손도 나서지 않는다.
    [Theory]
    [InlineData(KnightMove.Leap)]
    [InlineData(KnightMove.Triple)]
    [InlineData(KnightMove.Flips)]
    public void Encore_NeverFollowsASomersaultSlam(KnightMove move) => Assert.Equal(KnightEncore.None, GateKnightBody.Encore(move).Kind);

    // 기사에게서 그만큼 떨어진, 기사가 곧장 걸어올 수 있는 자리. 보는 쪽부터 찾는다.
    private static Vector2 Spot(World w, Enemy knight, float ground)
    {
        for (var turn = 0; turn < 16; turn++)
        {
            var (sin, cos) = MathF.SinCos(turn * MathF.PI / 8f);
            var at = knight.Pos + Ahead(new(knight.Facing.X * cos - knight.Facing.Y * sin, knight.Facing.X * sin + knight.Facing.Y * cos), ground);
            if (w.Nav.Clearance(at) >= knight.Radius && w.Nav.HasClearLine(knight.Pos, at, knight.Radius)) return at;
        }
        throw new InvalidOperationException($"기사 둘레 {ground}px 에 설 자리가 없다");
    }

    // 투구를 떨어뜨리고 그다음 첫 공격을 본다. 달아나면(away) 그 뒤에도 같은 거리를 지킨다.
    private static KnightMove StrikeAfterTheFall(ulong seed, float ground, bool away)
    {
        var w = Start(seed: seed).World;
        var (_, knight) = Meet(w);
        for (var i = 0; i < 60 * 6; i++) Step(w);
        knight.Hp = knight.MaxHp * .4f;
        for (var (i, fell) = (0, false); i < 60 * 20; i++)
        {
            var move = knight.Action.Active ? (KnightMove)knight.Action.Stage : KnightMove.None;
            if (move == KnightMove.Unhelm && !fell || fell && away) w.Hero.Pos = w.Hero.PrevPos = Spot(w, knight, ground);
            fell |= move == KnightMove.Unhelm;
            Step(w);
            move = knight.Action.Active ? (KnightMove)knight.Action.Stage : KnightMove.None;
            if (fell && move is not (KnightMove.None or KnightMove.Unhelm)) return move;
        }
        return KnightMove.None;
    }

    [Theory]
    [InlineData(60f, KnightMove.Sweep)]
    [InlineData(150f, KnightMove.Flail)]
    [InlineData(300f, KnightMove.Flail)]
    public void FirstStrike_AfterTheHelmetFalls_IsAlwaysTheNewWeapon(float ground, KnightMove expected)
    {
        for (var seed = 1ul; seed <= 6; seed++) Assert.Equal(expected, StrikeAfterTheFall(seed, ground, away: false));
    }

    [Fact]
    public void FirstStrike_IsNotAwaitedForever_WhenTheHeroKeepsAway()
    {
        for (var seed = 1ul; seed <= 3; seed++) Assert.NotEqual(KnightMove.None, StrikeAfterTheFall(seed, 260f, away: true));
    }

    // 공중제비로 내려찍은 뒤는 늘 때릴 차례다. 투구가 떨어진 뒤가 더 자주 이으므로 그쪽까지 본다.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SomersaultSlam_IsNeverFollowedByAnotherMove(bool bare)
    {
        var seen = new HashSet<KnightMove>();
        for (var seed = 1ul; seed <= 4; seed++)
        {
            var w = Start(seed: seed).World;
            var (_, knight) = Meet(w);
            for (var i = 0; i < 60 * 6; i++) Step(w);
            if (bare) knight.Hp = knight.MaxHp * .4f;
            var home = knight.Pos;
            var (move, began) = (KnightMove.None, 0);
            var (slammed, ended) = (KnightMove.None, 0);
            for (var i = 0; i < 60 * 60; i++)
            {
                if (move == KnightMove.None)
                {
                    // 길 끝까지 밀려가 설 자리가 없어지지 않게 쉴 때마다 제자리에서 다시 시작한다
                    knight.Pos = knight.PrevPos = home;
                    w.Hero.Pos = w.Hero.PrevPos = Spot(w, knight, 200f);
                }
                Step(w);
                var now = knight.Action.Active ? (KnightMove)knight.Action.Stage : KnightMove.None;
                if (now == move) continue;
                if (move is KnightMove.Leap or KnightMove.Triple or KnightMove.Flips)
                {
                    // 칼을 뽑고 자세를 되찾을 때까지 끊기지 않는다
                    Assert.InRange((i - began) / 60f, GateKnightBody.Length(move) - .05f, GateKnightBody.Length(move) + .05f);
                    (slammed, ended) = (move, i);
                    seen.Add(move);
                }
                if (now != KnightMove.None)
                {
                    if (slammed != KnightMove.None) Assert.True((i - ended) / 60f > .5f, $"{slammed} 뒤 {(i - ended) / 60f:0.00}초 만에 {now}");
                    (slammed, began) = (KnightMove.None, i);
                }
                move = now;
            }
        }
        Assert.Contains(KnightMove.Leap, seen);
    }

    [Fact]
    public void FallenHero_ComesBackToTheDrawnSword()
    {
        var session = Start(god: false);
        var w = session.World;
        Meet(w);
        for (var i = 0; i < 60 * 5; i++) Step(w);
        (w.Hero.Hp, w.Hero.Dead, w.Outcome) = (0f, true, RunOutcome.Defeat);
        session.Rewake();
        var again = session.World;
        Step(again);
        var leg = again.Road!.Legs[^1];
        var knight = again.Enemies.Get(leg.Folk[0].Id)!;
        Assert.True(leg.Folk[0].Woken);
        Assert.InRange(Vector2.Distance(knight.Pos, again.Arena!.Iso.ToWorld(again.Map!.AnchorsTile["boss"])), 0f, 6f);
        Assert.Equal(knight.MaxHp, knight.Hp);
        for (var i = 0; i < 120; i++)
        {
            Step(again);
            Assert.False(knight.Action.Active && knight.Action.Stage == (byte)KnightMove.Wake);
        }
    }
}
