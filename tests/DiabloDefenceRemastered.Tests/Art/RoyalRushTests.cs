using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using DiabloDefenceRemastered.Tests.Enemies;

namespace DiabloDefenceRemastered.Tests.Art;

/// <summary>아르켄의 몸이 돌진하는 길보다 먼저 돌아서고, 직진만 남으면 멈추는지.</summary>
public sealed class RoyalRushTests
{
    private static float Between(Vector2 a, Vector2 b) => MathF.Abs(MathF.Atan2(a.X * b.Y - a.Y * b.X, Vector2.Dot(a, b)));

    /// <summary>왕은 정해 둔 차례로 공격한다. <paramref name="turn"/>번째 차례로 옮겨 그 공격을 준비하는 순간까지 돌린다.</summary>
    private static void Start(TestWorld t, Enemy king, int turn, string id)
    {
        t.Step(2);
        king.Parts[king.Kit.SequencerSlot] = new PartSlot { Counter = turn };
        Assert.True(BossKit.StepUntil(t, () => BossWarningArt.Current(king)?.Def.Id == id && king.Action.Stage == 0));
    }

    [Fact]
    public void Body_leads_the_turn_and_holds_once_the_path_is_set()
    {
        var t = Wp4Defs.World(RealArtDefs.Defs);
        t.Hero.Hp = t.Hero.MaxHp = 100000;
        var king = Wp4Defs.Spawn(t, "skeleton_king", t.Hero.Pos + Vector2.UnitX * 300, source: SpawnSource.Boss);
        Start(t, king, 0, "charge");
        var marks = new List<BossMark>();
        int led = 0, set = 0;
        Vector2 held = default;
        for (int i = 0; i < 200 && king.Action.Active && king.Action is not { Stage: 1, Sub: 2 }; i++, t.Step())
        {
            // 달리기 시작하면 옆으로 비켜 꺾게 만든다
            if (king.Action.Stage == 1) t.PlaceHero(t.Hero.Pos + Vector2.UnitY * 3f);
            var pattern = BossWarningArt.Current(king);
            if (!RoyalRush.TryHeading(t.World, king, pattern, out var heading, out bool turning)) continue;
            var a = king.Action;
            marks.Clear();
            BossWarningArt.Collect(t.World, king, marks);
            // 남은 길이 몸 하나보다 짧아지면 바닥 표시는 걷힌다
            if (marks.Count == 0 && a.Stage == 1 && !turning) continue;
            var path = Assert.Single(marks, m => m.Kind == BossMarkKind.Dash);
            if (a.Stage == 0)
            {
                Assert.True(path.Progress <= RoyalRush.Undecided + 1e-4f);
                continue;
            }
            if (turning)
            {
                Assert.Equal(0, set);   // 한 번 굳으면 다시 꺾지 않는다
                Assert.Equal(RoyalRush.Undecided, path.Progress);
                Assert.True(Between(a.Dir, heading) * MathX.RadToDeg <= a.DashTurnLeft + .01f);
                Assert.True(Between(heading, t.Hero.Pos - king.Pos) <= Between(a.Dir, t.Hero.Pos - king.Pos) + 1e-4f);
                if (Between(a.Dir, heading) > .02f) led++;
                continue;
            }
            if (set++ == 0) held = a.Dir;
            Assert.Equal(held, heading);
            Assert.Equal(1f, path.Progress);
        }
        Assert.True(led >= 5, $"몸이 앞선 틱 {led}");
        Assert.True(set >= 5, $"굳은 틱 {set}");
    }

    [Fact]
    public void Only_the_kings_dash_is_read()
    {
        var t = Wp4Defs.World(RealArtDefs.Defs);
        var rot = Wp4Defs.Spawn(t, "rotfeast", t.Hero.Pos + Vector2.UnitX * 230, source: SpawnSource.Miniboss);
        BossKit.Ready(t, rot, "belly_rush");
        Assert.False(RoyalRush.TryHeading(t.World, rot, BossWarningArt.Current(rot), out _, out _));
        var king = Wp4Defs.Spawn(t, "skeleton_king", t.Hero.Pos - Vector2.UnitX * 60, source: SpawnSource.Boss);
        Start(t, king, 1, "royal_cuts");
        Assert.False(RoyalRush.TryHeading(t.World, king, BossWarningArt.Current(king), out _, out _));
    }
}
