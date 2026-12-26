using DiabloDefenceRemastered.Core.Data.Loading;
using DiabloDefenceRemastered.Core.Modules;
using DiabloDefenceRemastered.Core.Sim.Autoplay;
using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Sim;

/// <summary>
/// 자동 조작의 발이 왔다 갔다 하지 않는다(2026-12-26, 기획 15절). 방향을 20도 넘게 바꿨는데 1초 안에 떠났던 쪽이면 되돌아간 것으로 센다.
/// 고치기 전 1초당: 숲길 걷기(사람 흉내) 4.5번, 중간 보스 방 3.8번, 보스 방 2.3번.
/// </summary>
public sealed class AutoplayStepsTests
{
    [Theory]
    [InlineData("novice", "stage_forest", 1, 30f, 0.2f)]
    [InlineData("bot", "stage_cathedral", 7, 30f, 1.2f)]
    [InlineData("bot", "stage_cathedral", 9, 30f, 0.6f)]
    [InlineData("average", "stage_cathedral", 7, 30f, 0.9f)]
    public void Steps_DoNotGoBackAndForth(string player, string stage, int room, float seconds, float limit)
    {
        var ctx = GameModules.CreateContext();
        var data = DataLoader.Load(RealData.Dir, ctx.Parts, ctx.Validators);
        Assert.False(data.HasErrors, string.Join("\n", data.Errors));
        var act = data.Defs.Stages.Get(stage);
        var index = act.Rooms.ToList().FindIndex(r => r.Number == room);
        var session = new RunSession(data.Defs, GameModules.CreateContext(), new RunStart(7, act, null,
            new RunOptions { God = true, Level = 14, Weapons = [new("fireball", 4), new("ice_bolt", 4)] }, Math.Max(0, index)));
        var policy = new AutoplayPolicy(AutoplayVisit.None, HumanSkill.Find(player));
        var w = session.World;
        var left = new List<(Vector2 Dir, int Tick)>();
        var held = Vector2.Zero;
        int backs = 0, moved = 0;
        for (var i = 0; i < seconds * World.TicksPerSecond; i++)
        {
            while (w.AwaitingChoice != ChoiceKind.None)
            {
                if (w.AwaitingChoice == ChoiceKind.Chest) w.Progression!.OpenChest();
                else w.Progression!.Choose(policy.PickCard(w.Progression.Offer()));
            }
            w.Command = policy.Next(w);
            w.Simulation!.Step();
            var dir = MathX.NormalizeOr(w.Command.Move, Vector2.Zero);
            if (dir == Vector2.Zero) continue;
            moved++;
            if (held != Vector2.Zero && Vector2.Dot(dir, held) < 0.94f)
            {
                left.RemoveAll(l => l.Tick < w.Tick - World.TicksPerSecond);
                if (left.Any(l => Vector2.Dot(l.Dir, dir) > 0.9f)) backs++;
                left.Add((held, w.Tick));
            }
            held = dir;
        }
        Assert.True(moved > World.TicksPerSecond * 5, $"거의 걷지 않았다 ({moved}틱)");
        Assert.True(backs < seconds * limit, $"{seconds}초 동안 {backs}번 되돌아갔다");
    }
}
