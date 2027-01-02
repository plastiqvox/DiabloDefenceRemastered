using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Audio;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using DiabloDefenceRemastered.Tests.Data;
using DiabloDefenceRemastered.Tests.Enemies;

namespace DiabloDefenceRemastered.Tests.Art;

/// <summary>해골 대장의 3D 몸이 동작의 모든 장을 담고 있는지, 명부와 입의 신호가 규칙의 시각과 맞는지, 천과 사슬의 물리가 얌전한지.</summary>
public sealed class CaptainBodyTests
{
    private static byte[] Own(string file) => File.ReadAllBytes(Path.Combine(RealData.RepoRoot(), "src", "DiabloDefenceRemastered", "OwnAssets", file["own/".Length..]));
    private static readonly IsellaRig Rig = IsellaRig.Read(new MemoryStream(Own(CaptainBody.File)));
    private static readonly CaptainRags Settled = CaptainRags.Settled(Rig, CaptainBody.Idle.Start);
    private static readonly MordenBody.Clip[] Clips =
    [
        CaptainBody.Idle, CaptainBody.Walk, CaptainBody.CutA, CaptainBody.Held, CaptainBody.CutB, CaptainBody.CutC, CaptainBody.EndA, CaptainBody.EndB, CaptainBody.EndC,
        CaptainBody.Slam, CaptainBody.Nail, CaptainBody.Flail, CaptainBody.Call, CaptainBody.Reap, CaptainBody.YankR, CaptainBody.YankL, CaptainBody.Answer,
        CaptainBody.Idle2, CaptainBody.Walk2, CaptainBody.Drag, CaptainBody.Rush, CaptainBody.Gallop, CaptainBody.Trip, CaptainBody.Crash, CaptainBody.Vault, CaptainBody.SlipR, CaptainBody.SlipL, CaptainBody.Die2, CaptainBody.Die, CaptainBody.Die3, CaptainBody.Die4,
        CaptainBody.Tug, CaptainBody.Haul, CaptainBody.Snap,
    ];
    private static readonly byte[] Strikes = [Captain.Nail, Captain.Flail, Captain.Bell, Captain.Sweep, Captain.Lunge, Captain.Spring];

    private static Enemy Man(bool late = false)
    {
        var e = Wp4Defs.Spawn(Wp4Defs.World(RealArtDefs.Defs), Captain.Id, Vector2.Zero);
        Captain.Slot(e).Late = late;
        return e;
    }

    private static ActionState Act(byte stage, float t, int blow = 0, int blows = 0) => ActionState.None with { PartIndex = Part, Stage = stage, T = t, Count = (byte)blow, Sub = (byte)blows };
    private static readonly sbyte Part = FindPart();
    private static sbyte FindPart()
    {
        var e = Man();
        for (sbyte i = 0; i < e.Kit.Count; i++)
            if (e.Kit.Part(e.PhaseIdx, i) is Captain) return i;
        throw new InvalidOperationException();
    }

    private static CaptainRags Fresh(int column = 0)
    {
        var rags = new CaptainRags(Rig);
        rags.Take(Settled, column);
        return rags;
    }

    [Fact]
    public void It_holds_one_pose_for_every_frame()
    {
        Assert.Equal(CaptainBody.Frames, Rig.Poses);
        Assert.Equal(CaptainBody.Bones, Rig.Bones);
        Assert.Equal(CaptainBody.Frames, CryptSheet.Captain.Frames);
        Assert.All(Rig.Facets, i => Assert.InRange(i, 0, Rig.Points - 1));
        // 구간 표가 빈틈도 겹침도 없이 모든 장을 쓴다.
        int next = 0;
        foreach (var clip in Clips)
        {
            Assert.Equal(next, clip.Start);
            next += clip.Count;
        }
        Assert.Equal(CaptainBody.Frames, next);
        Assert.Equal(IsellaRig.Skins, FleshSkin.Read(Own(CaptainBody.SkinFile)).Length);
        Assert.Equal(IsellaRig.Directions, FleshSkin.Read(Own(CaptainBody.PaintFile)).Length);
    }

    /// <summary>치거나 내려앉는 틱에 그 장이 보인다. 그 전까지 어느 준비 동작에서도 한 장에 얼어붙지 않는다.</summary>
    [Theory]
    [InlineData(Captain.Slam, false)]
    [InlineData(Captain.Nail, false)]
    [InlineData(Captain.Flail, false)]
    [InlineData(Captain.Bell, false)]
    [InlineData(Captain.Sweep, true)]
    [InlineData(Captain.Lunge, true)]
    [InlineData(Captain.Spring, true)]
    public void The_blow_lands_on_its_own_frame(byte stage, bool late)
    {
        var clip = stage switch
        {
            Captain.Slam => CaptainBody.Slam, Captain.Nail => CaptainBody.Nail, Captain.Flail => CaptainBody.Flail, Captain.Bell => CaptainBody.Call,
            Captain.Sweep => CaptainBody.Drag, Captain.Lunge => CaptainBody.Gallop, _ => CaptainBody.Vault,
        };
        Lands(Man(late), t => Act(stage, t), clip.At(0f));
    }

    /// <summary>셈 베기는 턱이 몇 개든 타마다 제 장에서 친다. 턱이 늘면 감은 자세로 더 버틴다.</summary>
    [Fact]
    public void Every_cut_lands_on_its_own_frame()
    {
        var e = Man();
        for (int blows = 1; blows <= Captain.MostJaws + 1; blows++)
            for (int blow = 0; blow < blows; blow++)
            {
                var (n, all) = (blow, blows);
                Lands(e, t => Act(Captain.Cut, t, n, all), CaptainBody.Swing(n, all).At(0f));
            }
    }

    private static void Lands(Enemy e, Func<float, ActionState> act, int frame)
    {
        float at = Captain.Windup(act(0f));
        Assert.Equal(frame, At(at + .001f));
        int last = At(0f), held = 0, longest = 0;
        for (float t = 0f; t < at; t += World.Dt)
        {
            int now = At(t);
            Assert.InRange(now, 0, CaptainBody.Frames - 1);
            held = now == last ? held + 1 : 0;
            (last, longest) = (now, Math.Max(longest, held));
        }
        Assert.InRange(longest, 0, 8);

        int At(float t)
        {
            e.Action = act(t);
            return CaptainBody.Frame(e, 0);
        }
    }

    /// <summary>마지막 타가 맞으면 빈틈이 짧다. 그때도 끝까지 장이 거꾸로 가지 않고 마지막 장에서 끝난다.</summary>
    [Fact]
    public void A_shorter_opening_still_ends_standing()
    {
        foreach (var (stage, late, sub) in new[] { (Captain.Cut, false, 2), (Captain.Slam, false, 3), (Captain.Slam, false, 2), (Captain.Slam, false, 1), (Captain.Nail, false, 0), (Captain.Flail, false, 0), (Captain.Bell, false, 0), (Captain.Sweep, true, 0), (Captain.Spring, true, 0), (Captain.Halt, true, 0) })
            foreach (bool open in new[] { true, false })
            {
                var e = Man(late);
                var s = Captain.Slot(e);
                s.Open = open;
                int last = -1;
                e.Action = Act(stage, 0f, stage == Captain.Cut ? sub - 1 : 0, sub) with { Hit = true };
                float end = Captain.Length(e), from = Captain.Ends(e.Action);
                for (float t = from + .01f; t < end; t += World.Dt)
                {
                    e.Action.T = t;
                    int now = CaptainBody.Frame(e, 0);
                    Assert.True(now >= last, $"{stage}({sub}) {open} {t:F2}: {last} → {now}");
                    last = now;
                }
                var clip = Clips.Single(c => last >= c.Start && last < c.Start + c.Count);
                Assert.InRange(clip.Start + clip.Count - 1 - last, 0, 2);
            }
    }

    /// <summary>입과 명부는 첫 타 0.45초 전에, 이어지는 타는 0.30초 전에 켜진다. 그 전에는 어둡고, 켜진 줄은 남은 타의 수다.</summary>
    [Fact]
    public void The_roll_warns_the_same_way_before_every_blow()
    {
        foreach (byte stage in Strikes)
        {
            var a = Act(stage, 0f);
            float blow = Captain.Windup(a);
            Assert.Equal(0f, CaptainBody.Signal(a, blow - Captain.WarnFirst - .02f).Mouth);
            // 둘째 단계에는 명부가 없어 이 사이만 켜진다.
            int lines = stage >= Captain.Sweep ? 0 : 1;
            Assert.Equal(lines, CaptainBody.Signal(a, blow - Captain.WarnFirst + .02f).Lines);
            Assert.InRange(CaptainBody.Signal(a, blow - Captain.WarnFirst + .02f).Line, .9f * lines, lines);
            Assert.InRange(CaptainBody.Signal(a, blow - Captain.WarnFirst + .02f).Mouth, .9f, 1f);
            Assert.InRange(CaptainBody.Signal(a, blow - .02f).Mouth, .7f, 1f);
        }
        for (int blows = 1; blows <= Captain.MostJaws + 1; blows++)
            for (int blow = 0; blow < blows; blow++)
            {
                var a = Act(Captain.Cut, 0f, blow, blows);
                float at = Captain.Windup(a), warn = Captain.Warn(a);
                Assert.Equal(blows - blow, CaptainBody.Signal(a, at - warn + .02f).Lines);
                Assert.Equal(blows - blow - 1, CaptainBody.Signal(a, at + .01f).Lines);
                Assert.Equal(0f, CaptainBody.Signal(a, at - warn - .02f).Mouth);
                Assert.True(CaptainBody.Signal(a, at - warn + .02f).Line > .9f);
            }
        // 메치기는 던질 부하 수만큼 켜지고, 하나가 떨어질 때마다 한 줄씩 꺼진다.
        for (int men = 1; men <= Captain.Chains; men++)
        {
            var a = Act(Captain.Slam, 0f, 0, men);
            float lights = Captain.Windup(a) - Captain.WarnFirst, end = Captain.Ends(a);
            Assert.Equal(default, CaptainBody.Signal(a, lights - .02f));
            Assert.Equal(men, CaptainBody.Signal(a, lights + .02f).Lines);
            for (int left = men; left > 0; left--) Assert.Equal(left, CaptainBody.Signal(a, end - Captain.SlamBeat * (left - 1) - .02f).Lines);
            Assert.True(CaptainBody.Signal(a, end - .02f).Mouth > .7f);
            Assert.Equal(default, CaptainBody.Signal(a, end + .2f));
        }
        // 늦게 떨어지는 바닥돌도 이 사이의 빛으로 다시 알린다. 명부는 종 속에 있어 켜지지 않는다. 치지 않는 동작에는 빛이 없다.
        float rubble = Captain.Windup(Captain.Sweep) + Captain.RubbleAfter;
        Assert.True(CaptainBody.Signal(Act(Captain.Sweep, 0f), rubble - Captain.WarnNext + .02f) is { Mouth: > .9f, Lines: 0 });
        foreach (byte calm in new[] { Captain.Reap, Captain.Answer, Captain.Halt, Captain.Wall, Captain.Hop })
            for (float t = 0f; t < 1.5f; t += .05f) Assert.Equal(default, CaptainBody.Signal(Act(calm, t), t));
    }

    /// <summary>끌어 쓸기에서 박힌 종은 뽑을 때까지 꼼짝하지 않는다. 미끄러지거나 기울면 무거운 머리가 출렁여 보인다.</summary>
    [Fact]
    public void The_stuck_bell_stays_put_until_it_is_pulled()
    {
        Vector3[] Head(int beat) => [.. CaptainBody.Rim.Select(p => Rig.Frame(CaptainBody.Drag.At(beat * CaptainBody.F))[CaptainBody.Pole].At(p))];
        var bite = Head(3);
        for (int beat = 4; beat <= 15; beat++)
            foreach (var (was, now) in bite.Zip(Head(beat))) Assert.True(Vector3.Distance(was, now) < 2.5f, $"{beat}장 {was} → {now}");
        // 뽑힌 종은 반 바퀴를 고르게 돌아온다.
        for (int beat = 17; beat <= 21; beat++)
            foreach (var (was, now) in Head(beat - 1).Zip(Head(beat))) Assert.True(Vector3.Distance(was, now) < 62f, $"{beat}장 {was} → {now}");
    }

    /// <summary>깃대를 뽑아 종이 엉기는 동안 명부 가죽은 그 속으로 말려 들어가고, 둘째 단계 내내 밖으로 나오지 않는다.</summary>
    [Fact]
    public void The_hide_winds_into_the_bell()
    {
        var rags = Fresh();
        var pose = new KnightBone[Rig.Bones];
        var threads = new Vector3[Rig.Threads.Length];
        int hide = Rig.Sheets[1].First + Rig.Sheets[1].Rows * Rig.Sheets[1].Columns;
        for (int i = 0; i < CaptainBody.Answer.Count * 4; i++)
        {
            float wide = Step(CaptainBody.Answer.Start + i / 4, i >= 60);
            if (i < 21 * 4) Assert.True(wide > 20f, $"{i / 4f}장 {wide}");
            else if (i >= 26 * 4) Assert.Equal(0f, wide, .01f);          // 종이 바닥을 찧기 전에 다 들어간다
        }
        foreach (var clip in (MordenBody.Clip[])[CaptainBody.Idle2, CaptainBody.Drag, CaptainBody.Vault, CaptainBody.Die2])
            for (int i = 0; i < clip.Count * 4; i++) Assert.Equal(0f, Step(clip.Start + i / 4, true), .01f);

        // 종의 가운데에서 가장 먼 점까지의 거리
        float Step(int frame, bool late)
        {
            rags.Step(frame, 0, default, 0f, late ? 0 : 3, late ? 3 : 0, late);
            rags.Pose(1f, false, late, false, pose);
            rags.Hang(1f, pose, threads);
            return threads[..hide].Max(p => Vector3.Distance(p, pose[CaptainBody.Gong].T));
        }
    }

    /// <summary>내리찍은 창끝은 규칙이 판정을 내는 자리에 박힌다.</summary>
    [Fact]
    public void The_point_lands_where_the_rule_strikes()
    {
        var tip = Rig.Frame(CaptainBody.Nail.At(0f))[CaptainBody.Halberd].At(CaptainBody.Tip);
        Assert.InRange(tip.Y, Captain.LeapShort - 14f, Captain.LeapShort + 14f);
        Assert.InRange(tip.X, -14f, 14f);
        Assert.InRange(tip.Z, -14f, 8f);
    }

    /// <summary>뛰는 동안에만 떠 있고, 떠날 때와 내려앉을 때의 높이는 0 이다.</summary>
    [Fact]
    public void Leaps_start_and_end_on_the_floor()
    {
        foreach (var (stage, from, high) in new[] { (Captain.Nail, Captain.NailLock, CaptainBody.NailHigh), (Captain.Spring, Captain.SpringLock, CaptainBody.SpringHigh) })
        {
            float end = Captain.Windup(stage), most = 0f;
            for (float t = 0f; t < end + 1f; t += World.Dt)
            {
                float up = CaptainBody.Aloft(Act(stage, t), t);
                Assert.InRange(up, 0f, high + .01f);
                if (t <= from || t >= end) Assert.Equal(0f, up);
                most = MathF.Max(most, up);
            }
            Assert.InRange(most, high * .97f, high + .01f);
        }
    }

    /// <summary>어느 장, 어느 방향에서나 몸과 천이 판 안에 있다. 넘치면 그림이 잘린다.</summary>
    [Fact]
    public void Every_pose_fits_the_plate()
    {
        var over = new System.Collections.Concurrent.ConcurrentBag<string>();
        const float right = CaptainBody.Width - CaptainBody.RootX, up = CaptainBody.RootY, down = CaptainBody.Height - CaptainBody.RootY;
        int first2 = CaptainBody.Idle2.Start;
        Parallel.ForEach(Clips, clip =>
        {
            var rags = Fresh();
            var pose = new KnightBone[Rig.Bones];
            var threads = new Vector3[Rig.Threads.Length];
            bool late = clip.Start >= first2 && clip.Start != CaptainBody.Die.Start;
            for (int frame = clip.Start; frame < clip.Start + clip.Count; frame++)
            {
                for (int i = 0; i < 4; i++) rags.Step(frame, 0, default, 0f, late ? 0 : 3, late ? 3 : 0, late);
                rags.Pose(1f, false, late, false, pose);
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
                    foreach (var p in threads) if (p.LengthSquared() > .01f) Cover(p);
                    if (low.X < -CaptainBody.RootX + 1f || high.X > right - 1f || high.Y > up - 1f || low.Y < -down + 1f) over.Add($"{frame}장 {column}방향 {low} {high}");

                    void Cover(Vector3 p)
                    {
                        var at = IsellaWeave.Turn(turn.Turn(p));
                        (low, high) = (Vector2.Min(low, new(at.X, at.Y)), Vector2.Max(high, new(at.X, at.Y)));
                    }
                }
            }
        });
        Assert.True(over.IsEmpty, $"{over.Count}\n" + string.Join("\n", over.Order().Take(20)));
    }

    /// <summary>급히 걷고 돌고 사슬에 끌려도 천이 끊기거나 꼬이지 않는다.</summary>
    [Fact]
    public void The_rags_stay_on_the_body()
    {
        var rags = Fresh();
        var pose = new KnightBone[Rig.Bones];
        var threads = new Vector3[Rig.Threads.Length];
        var foot = Vector2.Zero;
        float swung = 0f, stretched = 0f;
        string where = "";
        for (int i = 0; i < 300; i++)
        {
            if (i % 60 < 25) foot += new Vector2(3f, i % 120 < 60 ? 1f : -2f);
            if (i is >= 200 and < 217) foot += new Vector2(5.6f, 0f);        // 사슬에 끌려 비킴
            if (i == 130) foot += new Vector2(300f, 0f);
            rags.Step(CaptainBody.Walk.Start + i / 4 % CaptainBody.Walk.Count, i / 20 % 8, foot, 0f, 3, 0, false);
            rags.Pose(1f, false, false, false, pose);
            rags.Hang(1f, pose, threads);
            swung = MathF.Max(swung, rags.Ring);
            foreach (var p in threads) Assert.True(p.Length() < 170f, $"{i}틱 {p}");
            if (i < 40 || i % 20 < 10 || i is >= 200 and < 240) continue;
            foreach (var tie in Rig.Ties)
                if (tie.Length > .5f && Vector3.Distance(threads[tie.A], threads[tie.B]) / tie.Length is var much && much > stretched) (stretched, where) = (much, $"{i}틱 무리 {Rig.Groups[tie.A]} {tie.Length} {threads[tie.A]} {threads[tie.B]}");
        }
        Assert.InRange(swung, .4f, 6.3f);
        // 쉬지 않고 돌 때 외투 자락의 짧은 코 하나가 다리 사이에 끼어 잠깐 늘어난다.
        Assert.True(stretched < 2.6f, $"{stretched:F2} {where}");
    }

    /// <summary>뽑은 깃대는 젖혀져 빈틈을 보일 때도 오른손에 쥐여 있다. 쓰러질 때만 놓친다.</summary>
    [Fact]
    public void The_drawn_pole_never_leaves_its_hand()
    {
        for (int frame = CaptainBody.Idle2.Start; frame < CaptainBody.Die2.Start; frame++)
        {
            var (hand, pole) = (Rig.Frame(frame)[CaptainBody.HandR], Rig.Frame(frame)[CaptainBody.Pole]);
            var palm = hand.T - hand.Z * 4.5f - pole.T;
            float off = (palm - pole.Z * Vector3.Dot(palm, pole.Z)).Length();
            Assert.True(off < 4f, $"{frame}장 {off}");
        }
    }

    /// <summary>등에 박힌 깃대에는 가로대뿐이다. 뽑을 때 쇠가 엉겨 종이 되고, 그만큼 가로대가 오므라든다.</summary>
    [Fact]
    public void The_bell_forms_only_when_the_pole_is_drawn()
    {
        var pose = new KnightBone[Rig.Bones];
        for (int frame = 0; frame < CaptainBody.Frames; frame++)
        {
            bool late = frame >= CaptainBody.Idle2.Start && !CaptainBody.Die.Holds(frame) && frame < CaptainBody.Tug.Start, drawing = CaptainBody.Answer.Holds(frame);
            int at = frame - CaptainBody.Answer.Start;
            float size = CaptainBody.Belled(frame);
            if (drawing) Assert.Equal(at >= 22, size > 0f);
            if (late || drawing && at >= 25) Assert.Equal(1f, size);
            else if (!drawing) Assert.Equal(0f, size);
            float wide = Rig.Frame(frame)[CaptainBody.Beam].X.Length();
            if (late || drawing && at >= 24) Assert.InRange(wide, .6f, .75f);
            else if (!drawing || at < 22) Assert.InRange(wide, .99f, 1.01f);
        }
        var rags = Fresh();
        rags.Step(CaptainBody.Idle.Start, 0, default, 0f, 3, 0, false);
        rags.Pose(1f, false, false, false, pose);
        Assert.InRange(pose[CaptainBody.Gong].X.Length(), 0f, .01f);
    }

    /// <summary>긁고 구르고 처박히는 소리와 먼지가 나는 장에는 그 종이나 발이 바닥에 닿아 있다.</summary>
    [Fact]
    public void Its_toil_touches_the_floor()
    {
        foreach (var clip in Clips.Where(c => c.Start >= CaptainBody.Answer.Start))
            for (int frame = clip.Start; frame < clip.Start + clip.Count; frame++)
            {
                var pole = Rig.Frame(frame)[CaptainBody.Pole];
                float bell = CaptainBody.Rim.Min(p => pole.At(p).Z), foot = MathF.Min(Sole(frame, CaptainBody.FootR), Sole(frame, CaptainBody.FootL));
                switch (CaptainBody.Work(-1, frame))
                {
                    case CaptainBody.Toil.Rake or CaptainBody.Toil.Set or CaptainBody.Toil.Pound:
                        Assert.True(bell is > -9f and < 3.5f, $"{frame - clip.Start}장({clip.Start}) 종 {bell:F1}");
                        break;
                    case CaptainBody.Toil.Stomp:
                        Assert.True(foot < 2.5f, $"{frame - clip.Start}장({clip.Start}) 발 {foot:F1}");
                        break;
                    case CaptainBody.Toil.Tug when clip.Start != CaptainBody.Answer.Start:
                        Assert.True(bell < 0f, $"{frame - clip.Start}장({clip.Start}) 박히지 않은 종을 당긴다 {bell:F1}");
                        break;
                }
            }

        static float Sole(int frame, int bone) => Rig.Frame(frame)[bone].T.Z - Rig.Rest[bone].T.Z;
    }

    /// <summary>종이 바닥과 벽을 찧는 장과 화면이 흔들리는 때가 같다.</summary>
    [Fact]
    public void The_bell_lands_when_the_screen_shakes()
    {
        var e = Man(late: true);
        Captain.Slot(e).Open = true;
        foreach (var (stage, at, what) in new[]
                 {
                     (Captain.Answer, Captain.Windup(Captain.Answer) + Captain.DrawBite, CaptainBody.Toil.Pound), (Captain.Halt, Captain.TripBite, CaptainBody.Toil.Pound), (Captain.Wall, Captain.RamBite, CaptainBody.Toil.Ram),
                 })
        {
            int first = -1;
            for (float t = 0f; t < at + .5f && first < 0; t += World.Dt)
            {
                e.Action = Act(stage, t) with { Hit = true };
                if (CaptainBody.Work(-1, CaptainBody.Frame(e, 0)) != what) continue;
                first = 0;
                Assert.InRange(t - at, -.02f, .05f);
            }
            Assert.Equal(0, first);
        }
    }

    /// <summary>종 망치를 쓰는 공격마다 들리는 순서: 긁으며 물러서고, 발을 구르고, 친 뒤에 낑낑대며 뽑아 내려놓는다.</summary>
    [Fact]
    public void The_bell_is_heard_as_it_is_handled()
    {
        Assert.Equal("rake stomp tug free set", Heard(CaptainBody.Drag));
        Assert.Equal("rake stomp slump tug tug free set", Heard(CaptainBody.Vault));
        Assert.Equal("gallop", Heard(CaptainBody.Rush));
        Assert.Equal("gallop gallop gallop gallop", Heard(CaptainBody.Gallop, 2));
        Assert.Equal("pound tug free set", Heard(CaptainBody.Trip));
        Assert.Equal("pound slump tug free rake", Heard(CaptainBody.Crash));
        Assert.Equal("pluck form pound", Heard(CaptainBody.Answer));
        Assert.Equal("rake", Heard(CaptainBody.Walk2));
        foreach (var clip in Clips.Where(c => c.Start < CaptainBody.Answer.Start)) Assert.Equal("", Heard(clip));

        static string Heard(MordenBody.Clip clip, int rounds = 1)
        {
            var heard = new List<string>();
            int was = clip.Start - 1;
            for (int i = 0; i < clip.Count * rounds; i++) Next(clip.Start + i % clip.Count);
            if (clip.Start is var s && (s == CaptainBody.Drag.Start || s == CaptainBody.Vault.Start || s == CaptainBody.Trip.Start)) Next(CaptainBody.Idle2.Start);
            return string.Join(' ', heard);

            void Next(int now)
            {
                if (CreatureSounds.Toiled(was, now) is var (key, level))
                {
                    Assert.InRange(level, .5f, 1.3f);
                    heard.Add(key["captain_".Length..]);
                }
                was = now;
            }
        }
    }

    /// <summary>뛰어올랐다 떨어지거나 급히 젖혀져도 머리칼이 뿔처럼 서지 않는다.</summary>
    [Fact]
    public void Its_hair_never_stands_on_end()
    {
        Parallel.ForEach((MordenBody.Clip[])[CaptainBody.Vault, CaptainBody.Drag, CaptainBody.Crash, CaptainBody.Nail], clip =>
        {
            var rags = Fresh();
            bool late = clip.Start != CaptainBody.Nail.Start;
            var pose = new KnightBone[Rig.Bones];
            var threads = new Vector3[Rig.Threads.Length];
            for (int i = 0; i < clip.Count * 4; i++)
            {
                float lift = clip.Start == CaptainBody.Vault.Start ? 70f * MathF.Max(0f, MathF.Sin(i / 66f * MathF.PI)) : 0f;
                rags.Step(clip.Start + i / 4, 0, default, i < 66 ? lift : 0f, late ? 0 : 3, late ? 3 : 0, late);
                rags.Pose(1f, false, late, false, pose);
                rags.Hang(1f, pose, threads);
                float root = 0f;
                for (int k = 0; k < threads.Length; k++)
                    if (Rig.Groups[k] != 2) continue;
                    else if (Rig.Pinned[k] != 0) root = threads[k].Z;
                    else Assert.True(threads[k].Z < root + 2.5f, $"{clip.Start}+{i / 4}장 {threads[k].Z - root}");
            }
        });
    }

    /// <summary>세게 휘둘려도 머리칼은 막대처럼 옆으로 뻗지 않고, 가죽도 늘어나지 않는다.</summary>
    [Fact]
    public void Its_hair_and_hide_never_stretch()
    {
        Parallel.ForEach((MordenBody.Clip[])[CaptainBody.Vault, CaptainBody.Drag, CaptainBody.Crash, CaptainBody.Nail, CaptainBody.Die, CaptainBody.Walk2], clip =>
        {
            var rags = Fresh();
            bool late = clip.Start != CaptainBody.Nail.Start;
            var pose = new KnightBone[Rig.Bones];
            var threads = new Vector3[Rig.Threads.Length];
            for (int i = 0; i < clip.Count * 4; i++)
            {
                rags.Step(clip.Start + i / 4, 0, default, 0f, late ? 0 : 3, late ? 3 : 0, late);
                rags.Pose(1f, false, late, false, pose);
                rags.Hang(1f, pose, threads);
                for (int k = 1; k < threads.Length; k++)
                    if (Rig.Groups[k] == 2 && Rig.Pinned[k] == 0)
                        Assert.True(Vector3.Distance(threads[k], threads[k - 1]) < Vector3.Distance(Rig.Threads[k], Rig.Threads[k - 1]) * 1.3f + .3f, $"머리칼 {clip.Start}+{i / 4f}장 {k} {Rig.Pinned[k - 1]} {Vector3.Distance(threads[k], threads[k - 1])}");
                for (int sheet = 0; sheet < 2 && !late; sheet++)
                {
                    var s = Rig.Sheets[sheet];
                    for (int k = s.First + s.Columns; k < s.First + s.Rows * s.Columns; k++)
                        if (Rig.Pinned[k] == 0)
                            Assert.True(Vector3.Distance(threads[k], threads[k - s.Columns]) < Vector3.Distance(Rig.Threads[k], Rig.Threads[k - s.Columns]) * 1.3f + .3f, $"가죽 {sheet} {clip.Start}+{i / 4f}장 {(k - s.First) / s.Columns}줄 {(k - s.First) % s.Columns} {Rig.Pinned[k - s.Columns]} {Vector3.Distance(threads[k], threads[k - s.Columns])}");
                }
            }
        });
    }

    /// <summary>잃은 턱은 갈비뼈에서 떨어져 바닥에 구르다 사라지고, 뽑은 못은 입에서 떨어진다.</summary>
    [Fact]
    public void Lost_jaws_fall_to_the_floor_and_vanish()
    {
        var rags = Fresh();
        var pose = new KnightBone[Rig.Bones];
        for (int i = 0; i < 30; i++) rags.Step(CaptainBody.Idle.Start, 0, default, 0f, 3, 0, false);
        rags.Pose(1f, false, false, false, pose);
        for (int i = 0; i < 3; i++) Assert.True(pose[CaptainBody.Hung0 + i].T.Z > 30f && pose[CaptainBody.Hung0 + i].X.Length() > .5f);
        for (int i = 0; i < 40; i++) rags.Step(CaptainBody.Idle.Start, 0, default, 0f, 2, 0, false);
        rags.Pose(1f, false, false, false, pose);
        Assert.True(rags.Shown > 0 && pose[CaptainBody.Hung0 + 2].T.Z < 12f, $"{rags.Shown} {pose[CaptainBody.Hung0 + 2].T}");
        for (int i = 0; i < 120; i++) rags.Step(CaptainBody.Idle.Start, 0, default, 0f, 2, 0, false);
        rags.Pose(1f, false, false, false, pose);
        Assert.Equal(0f, pose[CaptainBody.Hung0 + 2].X.Length());
        Assert.True(pose[CaptainBody.Hung0].T.Z > 30f);
    }
}
