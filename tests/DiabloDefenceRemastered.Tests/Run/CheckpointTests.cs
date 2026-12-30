using DiabloDefenceRemastered.Core.Dev;
using DiabloDefenceRemastered.Core.Modules;
using DiabloDefenceRemastered.Core.Sim.Autoplay;
using DiabloDefenceRemastered.Core.Sim.Progression;
using DiabloDefenceRemastered.Tests.Art;
using DiabloDefenceRemastered.Tests.TestKit;

namespace DiabloDefenceRemastered.Tests.Run;

/// <summary>방 입구 저장(2026-12-28, 설계서 3.6·8.3): 실제 데이터로 방에 들어설 때 떼어 둔 판을 이으면 끊지 않은 판과 똑같이 흘러간다.</summary>
public sealed class CheckpointTests
{
    private static GameDefs Defs => RealArtDefs.Defs;

    private static RunSession Start(RunOptions options, int room = 0) =>
        new(Defs, GameModules.CreateContext(), new RunStart(11, Defs.Stages.Get("stage_cathedral"), Defs.HeroClasses.Get("sorcerer"), options, room));

    private static RunSession Resume(RunSnapshot run, RunOptions options) => new(Defs, GameModules.CreateContext(), RunSnapshot.FromJson(run.ToJson()), options);

    private static void Step(World w, AutoplayPolicy policy)
    {
        while (w.AwaitingChoice != ChoiceKind.None)
        {
            var p = w.Progression!;
            if (w.AwaitingChoice == ChoiceKind.Chest) p.OpenChest();
            else if (w.AwaitingChoice == ChoiceKind.Reward) p.ChooseReward(policy.PickCard(p.RewardOffer()));
            else p.Choose(policy.PickCard(p.Offer()));
        }
        w.Command = policy.Next(w);
        w.Simulation!.Step();
        w.Presentation.Clear();
    }

    private static void AssertSame(RunSession a, RunSession b, int ticks)
    {
        var (first, second) = (new AutoplayPolicy(AutoplayVisit.None), new AutoplayPolicy(AutoplayVisit.None));
        for (var i = 0; i <= ticks; i++)
        {
            Assert.True(StateHasher.Room(a.World) == StateHasher.Room(b.World), $"{i}틱에서 방이 달라졌다");
            Assert.True(StateHasher.Run(a.Run, a.World) == StateHasher.Run(b.Run, b.World), $"{i}틱에서 판이 달라졌다");
            Step(a.World, first);
            Step(b.World, second);
        }
    }

    /// <summary>첫 방에서 멈춘 판은 영구 성장까지 새 판과 같은 모습으로 다시 시작한다.</summary>
    [Fact]
    public void FirstRoom_StartsAgain_WithPermanentUpgrades()
    {
        var options = RunOptions.Default with
        {
            God = true, MetaRanks = MetaProgress.Preset(Defs.Rules.Meta, "max"), Milestones = MetaProgress.PresetMilestones(Defs.Rules.Meta, "max"),
        };
        var uncut = Start(options);
        var saved = uncut.Checkpoint!;
        Assert.Equal(0, saved.Room!.Index);
        AssertSame(uncut, Resume(saved, options), 900);
    }

    /// <summary>방 하나를 마치고 문을 지나 들어선 다음 방. 짐·보상·기록이 그대로이고, 저장한 뒤 방에서 있었던 일은 남지 않는다.</summary>
    [Fact]
    public void NextRoom_ResumesFromItsEntrance()
    {
        var options = new RunOptions { God = true, Level = 14, Weapons = [new("fireball", 4), new("ice_bolt", 4)] };
        var uncut = Start(options);
        var policy = new AutoplayPolicy(AutoplayVisit.None);
        for (var i = 0; i < 60 * 400 && uncut.World.Room!.Phase != RoomPhase.Exit; i++) Step(uncut.World, policy);
        Assert.Equal(RoomPhase.Exit, uncut.World.Room!.Phase);
        uncut.Advance();
        var saved = uncut.Checkpoint!;
        var json = saved.ToJson();
        Assert.Equal(json, RunSnapshot.FromJson(json).ToJson());
        Assert.Equal(1, saved.Room!.Index);
        Assert.NotNull(saved.Room.RewardId);
        Assert.Single(saved.Rooms);

        // 문 위에 보였던 카드는 ID 만 적고, 이을 때 정의에서 다시 찾는다
        var card = Defs.Weapons.All.First(w => w.Icon is not null);
        var tome = Resume(saved with { Room = saved.Room with { Card = new RoomCard(CardKind.NewWeapon, card.Id) } }, new RunOptions { God = true });
        Assert.Equal((card.Id, card.Name), (tome.World.Room!.Preview!.Value.Id, tome.World.Room.Preview.Value.Name));
        Assert.Null(Resume(saved with { Room = saved.Room with { Card = new RoomCard(CardKind.NewWeapon, "없는 주문") } }, new RunOptions { God = true }).World.Room!.Preview);

        var resumed = Resume(saved, new RunOptions { God = true });
        Assert.Equal(json, resumed.Checkpoint!.ToJson());
        AssertSame(uncut, resumed, 1800);
        Assert.Equal(json, saved.ToJson());   // 방에서 판 기록이 바뀌어도 떼어 둔 것은 그대로다
    }

    /// <summary>액트의 모든 방: 상인·정예·보스 방에서도 입구 저장이 끊지 않은 판과 같다.</summary>
    [Theory, Trait("Category", TestCategories.Scenario)]
    [InlineData(11UL)]
    [InlineData(29UL)]
    public void EveryRoom_ResumesFromItsEntrance(ulong seed)
    {
        TestCategories.RequireEnabled(TestCategories.Scenario);
        var options = new RunOptions { God = true, Level = 14, Weapons = [new("fireball", 4), new("ice_bolt", 4)] };
        var uncut = new RunSession(Defs, GameModules.CreateContext(), new RunStart(seed, Defs.Stages.Get("stage_cathedral"), Defs.HeroClasses.Get("sorcerer"), options));
        var (cards, tags) = (0, 0);
        while (true)
        {
            var policy = new AutoplayPolicy(AutoplayVisit.None);
            for (var i = 0; i < 60 * 600 && uncut.World.Room!.Phase != RoomPhase.Exit && uncut.World.Outcome == RunOutcome.Running; i++) Step(uncut.World, policy);
            if (uncut.World.Outcome != RunOutcome.Running) break;
            Assert.Equal(RoomPhase.Exit, uncut.World.Room!.Phase);
            uncut.Advance();
            var saved = uncut.Checkpoint!;
            if (saved.Room!.Card is not null) cards++;
            if (saved.Room.Tag is not null) tags++;
            AssertSame(uncut, Resume(saved, new RunOptions { God = true }), 600);
        }
        Assert.Equal(RunOutcome.VictoryPending, uncut.World.Outcome);
        Assert.Equal(uncut.Run.Act.Rooms.Count - 1, uncut.Run.Rooms.Count);
        Assert.True(cards + tags > 0, "문 위 카드나 원소 표시가 있는 방을 하나도 지나지 않았다");
    }

    [Theory]
    [InlineData("fireball")]
    [InlineData("ball_lightning")]
    public void RetiredLightningWall_ResumesWithoutDuplicatingBallLightning(string other)
    {
        var saved = Start(RunOptions.Default).Checkpoint!;
        var carry = new HeroCarry
        {
            Level = 14, Xp = 0, RerollsLeft = 0, Hp = 100, WeaponSlotsOpen = 4, PassiveSlotsOpen = 4,
            Weapons = [new(other, 2, false), new("lightning_wall", 4, false), new("ice_bolt", 3, false)]
        };
        var resumed = Resume(saved with { Carry = carry }, RunOptions.Default);
        var slots = resumed.World.Hero.Weapons;
        Assert.Equal((other, 2), (slots[0].Def!.Id, slots[0].Level));
        if (other == "ball_lightning") Assert.True(slots[1].IsEmpty);
        else Assert.Equal(("ball_lightning", 4), (slots[1].Def!.Id, slots[1].Level));
        Assert.Equal(("ice_bolt", 3), (slots[2].Def!.Id, slots[2].Level));
        Assert.DoesNotContain(resumed.Checkpoint!.Carry!.Weapons, w => w.Id == "lightning_wall");
    }

    [Fact]
    public void Checkpoint_OfAChangedGame_IsRejected()
    {
        var saved = Start(RunOptions.Default).Checkpoint!;
        void Fails(RunSnapshot s) => Assert.Throws<RunSnapshotMismatchException>(() => Resume(s, RunOptions.Default));
        Fails(saved with { Room = saved.Room! with { Index = 99 } });
        Fails(saved with { Room = saved.Room! with { RewardId = "reward_nope" } });
        Fails(saved with { NextActRoomsHash = "00000000" });
        Fails(saved with { Format = RunSnapshot.CurrentFormat + 1 });
    }
}
