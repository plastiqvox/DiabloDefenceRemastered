using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Audio;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Tests.Data;
using DiabloDefenceRemastered.Tests.Enemies;

namespace DiabloDefenceRemastered.Tests.Art;

/// <summary>이셀라의 3D 몸이 동작의 모든 장을 담고 있는지, 1페이즈의 힘없는 동작이 원래와 같은 박자인지, 고개와 천의 물리가 얌전한지.</summary>
public sealed class IsellaRigTests
{
    private static byte[] Own(string file) => File.ReadAllBytes(Path.Combine(RealData.RepoRoot(), "src", "DiabloDefenceRemastered", "OwnAssets", file["own/".Length..]));
    private static readonly IsellaRig Rig = IsellaRig.Read(new MemoryStream(Own(IsellaRig.File)));
    private static readonly IsellaRags Settled = IsellaRags.Settled(Rig);

    private static IsellaRags Fresh(int column = 0)
    {
        var rags = new IsellaRags(Rig);
        rags.Take(Settled, column);
        return rags;
    }

    private static MordenBody.Clip[] Clips(IsellaBody.Moves m) => [m.Idle, m.Walk, m.Back, m.Fan, m.Volley, m.Snipe, m.Leap, m.Rain, m.Ember, m.Raise, m.Gone, m.Drop];

    [Fact]
    public void It_holds_one_pose_for_every_frame()
    {
        Assert.Equal(IsellaBody.Frames, Rig.Poses);
        Assert.Equal(IsellaBody.Frames, CryptSheet.Isella.Frames);
        Assert.Equal(Rig.Poses, Rig.Moments.Length);
        Assert.All(Rig.Facets, i => Assert.InRange(i, 0, Rig.Points - 1));
        // 두 벌의 동작과 광란, 죽음이 빈틈도 겹침도 없이 모든 장을 쓴다.
        int next = 0;
        foreach (var clip in Clips(IsellaBody.Firm).Concat([IsellaBody.Frenzy, IsellaBody.Die]).Concat(Clips(IsellaBody.Limp)).OrderBy(c => c.Start))
        {
            Assert.Equal(next, clip.Start);
            next += clip.Count;
        }
        Assert.Equal(IsellaBody.Frames, next);
        var skins = FleshSkin.Read(Own(IsellaRig.SkinFile));
        Assert.Equal(IsellaRig.Skins, skins.Length);
        Assert.All(skins, skin => Assert.Equal(FleshSkin.LevelCount(skin.Width, skin.Height), skin.Levels.Length));
    }

    /// <summary>1페이즈의 동작은 준비도 추스르기도 광란 뒤보다 길고, 데이터의 예고 시간은 그 준비와 맞는다. 쏘는 순간에는 두 벌 모두 활을 끝까지 당기고 있다.</summary>
    [Fact]
    public void The_limp_moves_keep_the_beat()
    {
        var limp = IsellaBody.Limp;
        var boss = RealArtDefs.Defs.Enemies.Get("blackash");
        foreach (var (slow, firm) in Clips(limp).Zip(Clips(IsellaBody.Firm)).Where(c => c.Second.From < 0f && c.Second != IsellaBody.Drop))
            Assert.InRange(slow.From / firm.From, 1.25f, 1.55f);
        foreach (var (id, clip) in new[] { ("raise_75", limp.Raise), ("ambush", limp.Gone), ("fire_rain", limp.Rain), ("volley", limp.Volley), ("fire_fan", limp.Fan), ("piercing_shot", limp.Snipe), ("fire_trap", limp.Ember) })
            Assert.Equal(-clip.From, boss.Patterns.Single(p => p.Id == id).Telegraph!.Time, .002f);
        Assert.Equal(-limp.Leap.From - IsellaBody.LeapShot, boss.Patterns.Single(p => p.Id == "backstep").Telegraph!.Time, .002f);
        foreach (var moves in new[] { IsellaBody.Limp, IsellaBody.Firm })
            foreach (var clip in new[] { moves.Fan, moves.Volley, moves.Snipe, moves.Leap, moves.Rain, moves.Ember })
                Assert.Equal((1f, 0f), (Rig.Moments[clip.At(-.01f)].Held, Rig.Moments[clip.At(.01f)].Held));
    }

    /// <summary>어느 장, 어느 방향에서나 몸과 천이 판(164×176, 발 자리 82·132) 안에 있다. 넘치면 그림이 잘린다.</summary>
    [Fact]
    public void Every_pose_fits_the_plate()
    {
        var over = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.ForEach(Clips(IsellaBody.Firm).Concat([IsellaBody.Frenzy, IsellaBody.Die]).Concat(Clips(IsellaBody.Limp)), clip =>
        {
            var rags = Fresh();
            var pose = new KnightBone[Rig.Bones];
            var threads = new Vector3[Rig.Threads.Length];
            for (int frame = clip.Start; frame < clip.Start + clip.Count; frame++)
            {
                bool rapid = frame >= IsellaBody.Limp.Volley.Start && frame < IsellaBody.Limp.Volley.Start + IsellaBody.Limp.Volley.Count || frame >= IsellaBody.Volley.Start && frame < IsellaBody.Volley.Start + 35;
                var kick = rapid ? new IsellaBody.Sway(1.5f, 6f) : default;
                for (int i = 0; i < 4; i++) rags.Step(frame, 0, kick, default, 0f);
                rags.Pose(1f, pose);
                rags.Hang(1f, pose, threads);
                for (int column = 0; column < IsellaRig.Directions; column++)
                {
                    var turn = KnightBone.Yaw(column * -MathF.PI / 4f);
                    var (low, high) = (new Vector2(float.MaxValue), new Vector2(float.MinValue));
                    for (int i = 0; i < Rig.Points; i += 23)
                    {
                        float much = Rig.Much[i] / 255f;
                        var at = Vector3.Lerp(Rig.Skin(Rig.BoneA[i], pose[Rig.BoneA[i]]).At(Rig.At[i]), Rig.Skin(Rig.BoneB[i], pose[Rig.BoneB[i]]).At(Rig.At[i]), much);
                        Cover(at + IsellaBody.Recoil(at, kick));
                    }
                    foreach (var p in threads) Cover(p);
                    if (low.X < -81f || high.X > 81f || low.Y < -43f || high.Y > 131f) over.Add($"{frame}장 {column}방향 {low} {high}");

                    void Cover(Vector3 p)
                    {
                        var at = IsellaWeave.Turn(turn.Turn(p)) * IsellaRig.Size;
                        (low, high) = (Vector2.Min(low, new(at.X, at.Y)), Vector2.Max(high, new(at.X, at.Y)));
                    }
                }
            }
        });
        Assert.True(over.IsEmpty, string.Join("\n", over.Order().Take(20)));
    }

    /// <summary>활은 늘 오른손에 있다. 자리표(<see cref="IsellaBody"/>)의 활 끝이 그려진 활 끝과 맞아야 화살과 불이 활에서 나온다.</summary>
    [Fact]
    public void The_drawn_bow_meets_the_marked_bow_tips()
    {
        var t = Wp4Defs.World(RealArtDefs.Defs);
        var archer = Wp4Defs.Spawn(t, "blackash", t.Hero.Pos + Vector2.UnitX * 200f, source: SpawnSource.Miniboss);
        var pose = new KnightBone[Rig.Bones];
        foreach (var moves in new[] { IsellaBody.Limp, IsellaBody.Firm })
            foreach (int frame in new[] { moves.Idle.Start, moves.Fan.At(0f), moves.Volley.At(0f), moves.Snipe.At(0f), moves.Rain.At(0f), moves.Leap.At(0f) })
                for (int direction = 0; direction < IsellaRig.Directions; direction++)
                {
                    archer.Facing = FacingMath.FromColumn(direction, 8);
                    var rags = Fresh(direction);
                    for (int i = 0; i < 6; i++) rags.Step(frame, direction, default, default, 0f);
                    rags.Pose(1f, pose);
                    var (top, _, low) = rags.String(1f, pose);
                    var turn = KnightBone.Yaw(direction * -MathF.PI / 4f);
                    foreach (var (spot, at) in new[] { (IsellaBody.Spot.High, top), (IsellaBody.Spot.Low, low), (IsellaBody.Spot.Grip, turn.Turn(pose[IsellaRig.Bow].T)) })
                    {
                        var seen = IsellaWeave.Turn(at) * IsellaRig.Size;
                        float far = Vector2.Distance(new Vector2(seen.X, -seen.Y), IsellaBody.Offset(archer, frame, spot) / archer.Def.Scale);
                        Assert.True(far < 7f, $"{frame}장 {direction}방향 {spot}: {far:F1}px");
                    }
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
        Assert.Equal(Vector3.Zero, IsellaBody.Recoil(new(5f, 0f, 12f), new(2f, 0f)));
    }

    /// <summary>늘어진 고개는 들라면 들고, 놓으면 다시 떨어진다. 급히 뛰고 돌아도 천이 끊기거나 튀지 않는다.</summary>
    [Fact]
    public void The_head_hangs_until_it_is_lifted()
    {
        var rags = Fresh();
        for (int i = 0; i < 90; i++) rags.Step(IsellaBody.Limp.Idle.Start, 0, default, default, 0f);
        Assert.InRange(rags.Bent, .6f, 1.3f);
        for (int i = 0; i < 90; i++) rags.Step(IsellaBody.Idle.Start, 0, default, default, 0f, 1f);
        Assert.InRange(rags.Bent, 0f, .55f);      // 든 고개는 턱이 조금 들려 가슴보다 뒤로 눕는다
        for (int i = 0; i < 90; i++) rags.Step(IsellaBody.Idle.Start, 0, default, default, 0f);
        Assert.InRange(rags.Bent, .6f, 1.3f);

        var pose = new KnightBone[Rig.Bones];
        var threads = new Vector3[Rig.Threads.Length];
        // 턱을 떨어뜨리면 머리카락이 얼굴을 덮고, 고개를 들면 양옆으로 갈라진다.
        float hanging = Over(0f), sagging = Over(-1f), lifted = Over(1f);
        Assert.True(lifted < hanging && hanging < sagging, $"얼굴 앞의 머리카락: 든 {lifted:0.0} 늘어진 {hanging:0.0} 떨어뜨린 {sagging:0.0}");
        // 얼굴 가운데(반폭 2.8)를 덩어리가 덮은 폭의 합
        float Over(float lift)
        {
            for (int i = 0; i < 120; i++) rags.Step(IsellaBody.Idle.Start, 0, default, default, 0f, lift);
            rags.Pose(1f, pose);
            rags.Hang(1f, pose, threads);
            var into = Rig.Skin(IsellaRig.Head, pose[IsellaRig.Head]);
            float covered = 0f;
            foreach (var one in Rig.Locks)
                for (int i = (int)one.First; i < (int)(one.First + one.Count); i++)
                {
                    if (Rig.Pinned[i] != 0) continue;
                    var at = into.Transposed.Turn(threads[i] - into.T);
                    if (at.Y > 3f && at.Z is > 81f and < 91f) covered += MathF.Max(0f, 2.8f + one.Width * .5f - MathF.Abs(at.X));
                }
            return covered;
        }
        var foot = Vector2.Zero;
        for (int i = 0; i < 240; i++)
        {
            if (i % 60 < 20) foot += new Vector2(5f, i % 120 < 60 ? 2f : -4f);
            if (i == 130) foot += new Vector2(300f, 0f);      // 사라졌다 다른 데서 나타남
            rags.Step(IsellaBody.Idle.Start + i / 4 % 24, i / 25 * 3 % 8, default, foot, i % 80 < 30 ? 30f : 0f);
            rags.Pose(1f, pose);
            rags.Hang(1f, pose, threads);
            foreach (var p in threads) Assert.True(p.Length() < 170f, $"{i}틱 {p}");
        }
    }

    /// <summary>무너졌다 끌려 일어난 다음에야 고개를 들고, 말을 마친 뒤에도 든 채로 있다. 턱은 말하는 동안에만 소리를 따라 움직인다.</summary>
    [Fact]
    public void She_lifts_her_head_to_speak_and_keeps_it_up()
    {
        var speech = new IsellaSpeech(LevelEnvelope.FromWav(Own(IsellaSpeech.Phase))!);
        int end = MathX.SecondsToTicks(speech.End, World.Dt);
        Assert.Equal(0f, speech.Lift(-5));
        // 불줄기에 끌려 일어나는 동안은 턱을 떨어뜨리고 있다가 줄이 놓인 다음에 든다.
        Assert.InRange(IsellaBody.LetGo, IsellaBody.Tugs[1], IsellaBody.Lifting);
        Assert.Equal(-1f, speech.Lift((int)(IsellaBody.Tugs[1] / World.Dt)), 2);
        Assert.Equal(-1f, speech.Lift((int)(IsellaBody.Lifting / World.Dt)), 2);
        Assert.InRange(speech.Lift((int)(IsellaBody.Kindle / World.Dt)), .9f, 1f);       // 눈은 고개를 든 다음에 켜진다
        Assert.InRange(IsellaBody.Tugs[2], IsellaBody.Kindle + .3f, IsellaBody.Rouse);   // 얼굴이 드러난 동안에는 다른 불이 끼어들지 않는다
        Assert.Equal(1f, speech.Lift((int)((IsellaBody.Lifting + .8f) / World.Dt)), 3);
        // 첫마디는 고개를 들면서 시작하고, 말하는 동안 불이 터진다.
        int spoke = Enumerable.Range(0, end).First(i => speech.Say(i) > .3f);
        Assert.InRange(spoke * World.Dt, IsellaBody.Lifting, IsellaBody.Lifting + .3f);
        Assert.InRange(IsellaBody.Rouse, spoke * World.Dt, speech.End);
        Assert.InRange(speech.Lift(end + 600), .7f, .95f);
        Assert.True(speech.Say(-1) < 0f && speech.Say(end + 5) < 0f);
        Assert.True(Enumerable.Range(0, end).Max(speech.Say) > .8f);
    }

    /// <summary>쏘려는 순간에 길이 가려 그만두면 겨눈 채 멎지 않고, 당긴 시위를 되돌린 다음 활을 늘어뜨린다.</summary>
    [Fact]
    public void She_lets_the_string_down_when_the_shot_is_lost()
    {
        var t = Wp4Defs.World(RealArtDefs.Defs);
        var archer = Wp4Defs.Spawn(t, "blackash", t.Hero.Pos + Vector2.UnitX * 260f, source: SpawnSource.Miniboss);
        DiabloDefenceRemastered.Core.Sim.Enemies.Parts.PatternAbility? shot = null;
        for (int i = 0; i < 3000 && shot is null; i++)
        {
            t.Step();
            if (archer.Action is { Active: true, Stage: 0 } a && BossWarningArt.Current(archer) is { Def: { Id: "fire_fan", Telegraph.Time: var warning } } fan && a.T > warning - .1f) shot = fan;
        }
        Assert.NotNull(shot);
        archer.Pos = archer.PrevPos = archer.Pos + new Vector2(4000f, 0f);
        var seen = new List<int>();
        for (int i = 0; i < 120 && ReferenceEquals(BossWarningArt.Current(archer, includeRecovery: true), shot); i++)
        {
            t.Step();
            if (archer.Action is { Active: true, Stage: 2 }) seen.Add(IsellaBody.Frame(archer, shot, t.World.Tick - 1));
        }
        Assert.True(archer.Action.ActionIndex < 0);
        var fanned = IsellaBody.Limp.Fan;
        int release = fanned.At(0f), turned = seen.FindIndex(frame => frame > release);
        Assert.InRange(turned, 9, 14);
        Assert.Equal(seen[..turned].OrderDescending(), seen[..turned]);         // 준비를 되짚는다
        Assert.InRange(seen[turned - 1], release - 5, release - 3);
        Assert.Equal(seen[turned..].Order(), seen[turned..]);                    // 활을 내린다
        Assert.True(seen[^1] >= release + 9, $"{seen[^1] - release}장");
        Assert.All(seen.GroupBy(frame => frame), held => Assert.InRange(held.Count(), 1, 5));
    }

    /// <summary>체력이 절반 밑으로 내려가면 힘없는 동작에서 광란으로 바로 이어지고, 그 뒤로는 절도 있는 동작만 쓴다.</summary>
    [Fact]
    public void She_goes_limp_until_the_frenzy()
    {
        var t = Wp4Defs.World(RealArtDefs.Defs);
        var archer = Wp4Defs.Spawn(t, "blackash", t.Hero.Pos + Vector2.UnitX * 200f, source: SpawnSource.Miniboss);
        for (int i = 0; i < 400; i++)
        {
            t.Step();
            Assert.InRange(Shown(), IsellaBody.Limp.Idle.Start, IsellaBody.Frames - 1);
        }
        archer.Hp = archer.MaxHp * .49f;
        var seen = new List<int>();
        for (int i = 0; i < 600; i++)
        {
            t.Step();
            if (archer.PhaseIdx > 0) seen.Add(Shown());
        }
        Assert.InRange(seen[0], IsellaBody.Frenzy.Start, IsellaBody.Frenzy.Start + 1);
        Assert.All(seen, frame => Assert.True(frame < IsellaBody.Limp.Idle.Start));

        int Shown() => IsellaBody.Frame(archer, archer.Action.Active ? BossWarningArt.Current(archer, includeRecovery: true) : null, t.World.Tick - 1);
    }
}
