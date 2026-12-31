using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Tests.Enemies;

namespace DiabloDefenceRemastered.Tests.Art;

/// <summary>모르덴이 사이 각도를 거쳐 돌고, 치는 순간에는 겨눈 쪽을 보고 있는지.</summary>
public sealed class BodyTurnTests
{
    private static Vector2 Toward(float column)
    {
        var (s, c) = MathF.SinCos(column * MathF.PI / 4f);
        return Vector2.Normalize(new Vector2(-s, c / FacingMath.IsoYScale));
    }

    /// <summary>보인 각도를 바뀔 때마다 적는다.</summary>
    private static List<float> Play(ref BodyTurn turn, Vector2 facing, out int ticks)
    {
        var seen = new List<float> { turn.At };
        int to = FacingMath.ToColumn(facing, 8);
        for (ticks = 0; ticks < 60 && turn.At != to; ticks++)
        {
            turn.Follow(facing, snap: false);
            if (turn.At != seen[^1]) seen.Add(turn.At);
        }
        return seen;
    }

    [Theory]
    [InlineData(0, 1, 1)]
    [InlineData(7, 1, 2)]
    [InlineData(2, 6.1f, 4)]
    [InlineData(2, 5.9f, 4)]
    public void It_passes_the_angles_in_between(float from, float to, int between)
    {
        var turn = new BodyTurn();
        turn.Follow(Toward(from), snap: false);
        Assert.Equal(new BodyStance(from), turn.Stance);
        var seen = Play(ref turn, Toward(to), out int ticks);
        Assert.Equal(between + 2, seen.Count);
        Assert.InRange(ticks, 1, 17);
        Assert.Equal(0f, turn.Stance.Trail);
        float way = MathF.Sign(MathF.IEEERemainder(to - from, 8f));
        for (int i = 1; i < seen.Count; i++) Assert.InRange(MathF.IEEERemainder(seen[i] - seen[i - 1], 8f) * way, .1f, 1.3f);   // 되돌지 않고 한 번에 60도 넘게 돌지 않는다
    }

    /// <summary>도는 중에 겨눈 쪽이 바뀌면 지금 각도에서 이어 돈다. 숨었다 나타난 몸은 바로 그쪽을 본다.</summary>
    [Fact]
    public void Changing_its_mind_goes_on_from_where_it_is()
    {
        var turn = new BodyTurn();
        turn.Follow(Toward(0), snap: false);
        for (int i = 0; i < 6; i++) turn.Follow(Toward(3), snap: false);
        float at = turn.At;
        Assert.InRange(at, .5f, 2.5f);
        turn.Follow(Toward(0), snap: false);
        Assert.InRange(turn.At, .1f, at);
        turn.Follow(Toward(5), snap: true);
        Assert.Equal(new BodyStance(5f), turn.Stance);
    }

    /// <summary>도는 동안 한 발은 바닥에 박혀 있고 다른 발만 들려 옮겨진다. 들지 않은 발이 미끄러지거나 두 발이 함께 뜨지 않는다.</summary>
    [Theory, InlineData(0, 1), InlineData(1, 0), InlineData(7, 1), InlineData(3, 0), InlineData(2, 6.1f), InlineData(2, 5.9f)]
    public void The_feet_step_around_one_at_a_time(float from, float to)
    {
        var turn = new BodyTurn();
        turn.Follow(Toward(from), snap: false);
        var last = turn.Stance;
        int lifts = 0, ticks = 0;
        float body = from;
        do
        {
            turn.Follow(Toward(to), snap: false);
            var now = turn.Stance;
            if (now != last)
            {
                float by = MathF.IEEERemainder(now.At - last.At, 8f);
                Assert.True(now.LeftUp * now.RightUp == 0f, $"{now}");
                Foot(last.Left, now.Left, last.LeftUp, now.LeftUp);
                Foot(last.Right, now.Right, last.RightUp, now.RightUp);
                void Foot(float was, float at, float wasUp, float up)
                {
                    if (wasUp == 0f && up == 0f) Assert.InRange(MathF.Abs(by + at - was), 0f, .001f);
                    if (up > 0f) lifts++;
                    Assert.InRange(MathF.Abs(at), 0f, .75f);   // 다리가 꼬이지 않는다
                }
                body += by;
            }
            last = now;
        } while (++ticks < 40 && !(last.Square && last.At == FacingMath.ToColumn(Toward(to), 8)));
        Assert.InRange(ticks, 8, 26);
        Assert.InRange(lifts, 2, 4);
        Assert.InRange(MathF.Abs(MathF.IEEERemainder(body - to, 8f)), 0f, .11f);
    }

    /// <summary>걷거나 달릴 때는 걸음이 발을 옮기므로 따로 떼지 않는다.</summary>
    [Fact]
    public void Striding_feet_are_left_to_the_gait()
    {
        var turn = new BodyTurn();
        turn.Follow(Toward(0), snap: false);
        for (int i = 0; i < 30; i++)
        {
            turn.Follow(Toward(3), snap: false, striding: true);
            Assert.Equal((0f, 0f), (turn.Stance.LeftUp, turn.Stance.RightUp));
            Assert.Equal(-turn.Stance.Trail, turn.Stance.Left, 4);
        }
        Assert.Equal(new BodyStance(3f), turn.Stance);
    }

    public static TheoryData<string, int, int[]> Attacks => new()
    {
        { "slam", 40, [MordenBody.Hammer.At(0f), MordenBody.Hammer.At(MordenBody.SecondFist)] }, { "sweep", 40, [MordenBody.Sweep.At(0f)] }, { "crush", 40, [MordenBody.Crush.At(0f)] },
        { "belly_spray", 100, [MordenBody.Spray.At(0f)] }, { "belly_rush", 230, [MordenBody.Dive.At(MordenBody.Fall)] }, { "pounce", 230, [MordenBody.Leap.At(0f)] },
        { "submerge", 150, [MordenBody.Leap.At(0f)] },
    };

    /// <summary>주인공이 둘레를 달려도 치는 장의 앞뒤로는 몸이 다 돌아 있다.</summary>
    [Theory, MemberData(nameof(Attacks))]
    public void He_faces_the_blow_when_it_lands(string id, int distance, int[] blows)
    {
        int turned = 0, landed = 0;
        for (int run = 0; run < 16; run++)
        {
            var t = Wp4Defs.World(RealArtDefs.Defs);
            t.Hero.Hp = t.Hero.MaxHp = 1000000;
            var rot = Wp4Defs.Spawn(t, "rotfeast", t.Hero.Pos + Vector2.UnitX * distance, source: SpawnSource.Miniboss);
            rot.Hp = rot.MaxHp * .45f;
            Assert.True(BossKit.StepUntil(t, () => rot.RuptureTick >= 0 && !rot.Action.Active, 400));
            t.PlaceHero(rot.Pos + new Vector2(distance, 0f));
            BossKit.Ready(t, rot, id);
            float around = run * .4f, by = (run % 2 == 0 ? 160f : -160f) / distance;
            for (int i = 0; i < 600 && rot.Action.Active; i++)
            {
                around += by * World.Dt;
                t.PlaceHero(rot.Pos + new Vector2(MathF.Cos(around), MathF.Sin(around) * .5f) * distance);
                t.Step();
                int frame = MordenBody.Frame(rot, BossWarningArt.Current(rot, includeRecovery: true), t.World.Tick - 1);
                bool facing = rot.Turn.At == FacingMath.ToColumn(rot.Facing, 8);
                if (!facing) turned++;
                if (!blows.Any(b => frame >= b - 1 && frame <= b + 1)) continue;
                landed++;
                Assert.True(facing, $"{frame}장에서 {rot.Turn.At:0.00} 을 보며 {rot.Facing} 를 친다");
            }
        }
        Assert.True(landed > 0 && turned > 0, $"{landed} {turned}");
    }
}
