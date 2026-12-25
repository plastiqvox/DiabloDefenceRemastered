using DiabloDefenceRemastered.Core.Data.Loading;
using DiabloDefenceRemastered.Core.Modules;
using DiabloDefenceRemastered.Core.Sim.Autoplay;
using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Sim;

/// <summary>사람처럼 움직이는 자동 조작(<c>--autoplay-player</c>): 같은 씨앗이면 같은 판이고, 싸우는 동안 방향키 여덟 방향만 쓰며, 실제로 걷고 쏘고 처치한다.</summary>
public sealed class HumanPilotTests
{
    private static (List<PlayerCommand> Commands, int Kills, Vector2 Pos) Play(string player, ulong seed, float seconds)
    {
        var ctx = GameModules.CreateContext();
        var data = DataLoader.Load(RealData.Dir, ctx.Parts, ctx.Validators);
        Assert.False(data.HasErrors, string.Join("\n", data.Errors));
        var session = new RunSession(data.Defs, GameModules.CreateContext(),
            new RunStart(seed, data.Defs.Stages.Get("stage_cathedral"), null, new RunOptions { God = true, Weapons = [new("firebolt", 2)] }, 0));
        var policy = new AutoplayPolicy(AutoplayVisit.None, HumanSkill.Find(player));
        var commands = new List<PlayerCommand>();
        var w = session.World;
        for (var i = 0; i < seconds * World.TicksPerSecond; i++)
        {
            while (w.AwaitingChoice != ChoiceKind.None)
            {
                if (w.AwaitingChoice == ChoiceKind.Chest) w.Progression!.OpenChest();
                else w.Progression!.Choose(policy.PickCard(w.Progression.Offer()));
            }
            w.Command = policy.Next(w);
            commands.Add(w.Command);
            w.Simulation!.Step();
        }
        return (commands, session.Run.Stats.Kills, w.Hero.Pos);
    }

    [Theory]
    [InlineData("novice")]
    [InlineData("average")]
    [InlineData("expert")]
    public void SameSeed_PlaysTheSameRun_WithEightKeys(string player)
    {
        var a = Play(player, 7, 25f);
        var b = Play(player, 7, 25f);
        Assert.Equal(a.Commands, b.Commands);
        Assert.Equal(a.Pos, b.Pos);
        Assert.True(a.Kills > 0);
        Assert.Contains(a.Commands, c => c.Move != Vector2.Zero);
        foreach (var c in a.Commands)
        {
            if (c.Move == Vector2.Zero) continue;
            var eighth = MathF.Atan2(c.Move.Y, c.Move.X) / (MathF.PI / 4f);
            Assert.Equal(MathF.Round(eighth), eighth, 3);
        }
    }

    [Fact]
    public void Skills_AreFoundById()
    {
        foreach (var s in HumanSkill.All) Assert.Same(s, HumanSkill.Find(s.Id));
        Assert.Null(HumanSkill.Find("bot"));
    }
}
