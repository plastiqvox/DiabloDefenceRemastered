using System.Text.Json;
using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Modules;
using DiabloDefenceRemastered.Core.Save;
using DiabloDefenceRemastered.Core.Sim.Autoplay;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using DiabloDefenceRemastered.Core.Sim.Road;
using DiabloDefenceRemastered.Tests.Art;

namespace DiabloDefenceRemastered.Tests.Run;

/// <summary>숲길(<c>stage_forest</c>)을 진짜 데이터로 걷는다: 길목이 막히고 열리는 때, 순례자가 돌아보는 때, 쓰러졌다 다시 깨어나기, 무기가 실제로 닿아야 맞는 것.</summary>
public sealed class RoadTests
{
    private static RunSession Start(ulong seed = 7, RunOptions? options = null) =>
        new(RealArtDefs.Defs, GameModules.CreateContext(), new RunStart(seed, RealArtDefs.Defs.Stages.Get("stage_forest"), RealArtDefs.Defs.HeroClasses.Get("sorcerer"), options ?? RunOptions.Default, 0));

    private static void Step(World w, PlayerCommand command = default)
    {
        w.Command = command;
        w.Simulation!.Step();
        w.Presentation.Clear();
    }

    private static void Put(World w, Vector2 at) => w.Hero.Pos = w.Hero.PrevPos = at;

    private static Vector2 Anchor(World w, string name) => w.Arena!.Iso.ToWorld(w.Map!.AnchorsTile[name]);

    private static float Ground(Vector2 v) => new Vector2(v.X, v.Y * FacingMath.IsoYScale).Length();

    private static Enemy[] Folk(World w, RoadLeg leg) => [.. leg.Folk.Where(f => !f.Fallen).Select(f => w.Enemies.Get(f.Id)!)];

    /// <summary>나가는 길목 앞에 서서 막히게 한다.</summary>
    private static RoadLeg Shut(World w, int index = 0)
    {
        Step(w);
        var leg = w.Road!.Legs[index];
        var middle = (leg.Out!.Value.From + leg.Out.Value.To) * .5f;
        Put(w, middle + Vector2.Normalize((leg.In.From + leg.In.To) * .5f - middle) * 40f);
        Step(w);
        Assert.True(leg.Fighting);
        return leg;
    }

    [Theory]
    [InlineData(null)]
    [InlineData("novice")]
    [InlineData("average")]
    public void Autopilot_GoesThroughTheGate_ToTheShrine(string? player)
    {
        var session = Start();
        var policy = new AutoplayPolicy(AutoplayVisit.None, player is null ? null : HumanSkill.Find(player));
        var step = StageStep.Stepped;
        for (var i = 0; i < 60 * 60 * 20 && step != StageStep.RoomExit; i++)
        {
            if (session.World.Outcome == RunOutcome.Defeat) session.Rewake();
            step = StageStepper.AppTick(session.World, policy.Next(session.World));
            session.World.Presentation.Clear();
        }
        var forest = session.World;
        Assert.Equal(StageStep.RoomExit, step);
        Assert.Equal(RunOutcome.Running, forest.Outcome);
        Assert.All(forest.Road!.Legs, leg => Assert.All(leg.Folk, f => Assert.True(f.Fallen)));
        Assert.Equal(1, forest.Progression?.Level ?? 1);

        session.Advance();
        var w = session.World;
        Assert.NotSame(forest, w);
        Assert.Equal("stage_shrine", w.Stage!.Id);
        Assert.Equal("isle", w.Map!.Id);
        Assert.True(Vector2.Distance(w.Hero.Pos, Anchor(w, "bridge")) < 4f);
        Assert.Empty(session.Run.Rooms);
        // 제사장에는 싸움이 없다. 나선 계단을 끝까지 올라도 판은 그대로이고, 묘지 철문 안의 계단을 내려가야 떠난다.
        var climbed = false;
        for (var i = 0; i < 60 * 60 * 5 && w.Room!.Phase != RoomPhase.Exit; i++)
        {
            Step(w, policy.Next(w));
            climbed |= Vector2.Distance(w.Hero.Pos, Anchor(w, "door")) < 90f;
            if (!climbed) Assert.Equal(RoomPhase.Survive, w.Room.Phase);
        }
        Assert.True(climbed);
        Assert.Equal(RunOutcome.Running, w.Outcome);
        Assert.Equal(RoomPhase.Exit, w.Room!.Phase);
        Assert.Empty(w.Barriers);
        Assert.Empty(w.Enemies.Items.ToArray());
    }

    /// <summary>제사장에서 가만히 있으면 아무 일도 없고, 다리에서 묘지 철문을 지나 걸어가면 납골당 앞에서 나감 단계가 된다. 납골당은 길이 아니므로 새 판으로 연다.</summary>
    [Fact]
    public void Shrine_CemeteryGate_LeadsDownToTheOssuary()
    {
        var defs = RealArtDefs.Defs;
        var session = new RunSession(defs, GameModules.CreateContext(), new RunStart(7, defs.Stages.Get("stage_shrine"), defs.HeroClasses.Get("sorcerer"), RunOptions.Default, 0));
        var w = session.World;
        for (var i = 0; i < 600; i++) Step(w);
        Assert.Equal(RoomPhase.Survive, w.Room!.Phase);
        Assert.Null(w.Road!.Door);
        var act = w.Road.Next!;
        Assert.Same(RunPlanner.Root(defs), act);

        var (gate, sill) = (Anchor(w, "cemetery"), w.Road.Sill!.Value);
        var (middle, passed) = ((sill.From + sill.To) * .5f, false);
        for (var i = 0; i < 60 * 30 && w.Room.Phase != RoomPhase.Exit; i++)
        {
            passed |= Vector2.Distance(w.Hero.Pos, gate) < 14f;
            var goal = passed ? middle + Vector2.Normalize(middle - gate) * 20f : gate;
            Step(w, new PlayerCommand(w.Nav!.TryPathStep(w.Hero.Pos, goal, w.Hero.Radius, out var next) ? MathX.NormalizeOr(next - w.Hero.Pos, Vector2.Zero) : Vector2.Zero));
        }
        Assert.True(passed);
        Assert.Equal(RoomPhase.Exit, w.Room.Phase);
        Assert.Throws<InvalidOperationException>(session.Advance);

        var below = new RunSession(defs, GameModules.CreateContext(), new RunStart(7, act, w.HeroClass, RunOptions.Default, 0)).World;
        Assert.Null(below.Road);
        Assert.Equal(1, below.Room!.Plan.Number);
    }

    /// <summary>납골당에서 돌아오면 다리가 아니라 관 곁에서 깨어나고, 거기서 제단까지 걸어가 손이 닿는다.</summary>
    [Fact]
    public void Shrine_AfterTheOssuary_WakesByTheCoffin_AndCanReachTheAltar()
    {
        var defs = RealArtDefs.Defs;
        var w = new RunSession(defs, GameModules.CreateContext(), new RunStart(7, defs.Stages.Get("stage_shrine"), defs.HeroClasses.Get("sorcerer"), RunOptions.Default,
            Road: new RoadMemory { Returned = true })).World;
        Assert.True(Vector2.Distance(w.Hero.Pos, w.Arena!.Iso.ToWorld(w.Map!.HeroStart.Tile)) < 4f);
        Assert.True(Vector2.Distance(w.Hero.Pos, Anchor(w, "bridge")) > 150f);
        var road = w.Road!;
        Assert.False(road.AtAltar(w.Hero.Pos));
        for (var i = 0; i < 60 * 20 && !road.AtAltar(w.Hero.Pos); i++)
            Step(w, new PlayerCommand(w.Nav!.TryPathStep(w.Hero.Pos, road.Altar!.Value, w.Hero.Radius, out var next) ? MathX.NormalizeOr(next - w.Hero.Pos, Vector2.Zero) : Vector2.Zero));
        Assert.True(road.AtAltar(w.Hero.Pos));
        Assert.Equal(RoomPhase.Survive, w.Room!.Phase);
    }

    /// <summary>저장했다가 이어 걸으면 쓰러뜨린 적은 누워 있고, 그 구간에 가까운 관에서 물약 하나를 쥐고 깨어난다.</summary>
    [Fact]
    public void Forest_ResumesFromTheSavedPlace()
    {
        var session = Start(options: new RunOptions { God = true });
        var w = session.World;
        var leg = Shut(w, 1);
        var first = Folk(w, leg)[0];
        (first.Hp, first.Dead, first.KillCause) = (0f, true, KillCause.Damage);
        Step(w);
        var before = session.Run.Road;
        Assert.Equal(1, before.Leg);
        Assert.NotEmpty(before.Fallen);

        var place = PlaceData.Of("stage_forest", before, awake: true);
        var json = JsonSerializer.Serialize(place, SaveData.WriteOptions);
        var after = JsonSerializer.Deserialize<PlaceData>(json, SaveData.ReadOptions)!.ToMemory();
        Assert.Equal(before.Fallen.Order(), after.Fallen.Order());
        Assert.Equal(before.Woken.Order(), after.Woken.Order());
        Assert.Equal((before.Leg, before.Falls, before.Slowed), (after.Leg, after.Falls, after.Slowed));

        var defs = RealArtDefs.Defs;
        var again = new RunSession(defs, GameModules.CreateContext(), new RunStart(8, defs.Stages.Get("stage_forest"), defs.HeroClasses.Get("sorcerer"), RunOptions.Default, Road: after));
        Assert.True(Vector2.Distance(again.World.Hero.Pos, again.World.Road!.Start) < 4f);
        Assert.NotEqual(w.Road!.Start, again.World.Road.Start);
        Assert.Equal(1, again.World.Hero.Potions);
        Assert.Equal(leg.Folk.Count(f => f.Fallen), again.World.Road.Legs[1].Folk.Count(f => f.Fallen));
        Assert.Null(again.Checkpoint);
    }

    [Fact]
    public void Hero_HasOnlyTheFirebolt_AndNoChoiceOpens()
    {
        var w = Start().World;
        for (var i = 0; i < 120; i++) Step(w);
        Assert.Equal("firebolt", w.Hero.Weapons[0].Def!.Id);
        for (var i = 1; i < WeaponSlots.SlotCount; i++) Assert.True(w.Hero.Weapons[i].IsEmpty);
        Assert.Equal(ChoiceKind.None, w.AwaitingChoice);
        Assert.Equal(7, w.Enemies.Items.Length);
    }

    [Fact]
    public void RoadGifts_AreAlreadyOnTheGroundAtTheOpening()
    {
        var w = Start().World;
        for (var i = 0; i < World.TicksPerSecond; i++)
        {
            w.Simulation!.Step();
            Assert.DoesNotContain(w.Presentation.Cues.AsSpan().ToArray(), c => c.Kind is CueKind.PickupDropped or CueKind.PotionFalling or CueKind.PickupLanded);
            w.Presentation.Clear();
        }
        Assert.Equal(2, w.Pickups.Items.Length);
    }

    [Fact]
    public void Folk_DoNotTurn_WhileTheHeroPassesBehindThem()
    {
        var w = Start().World;
        Step(w);
        var leg = w.Road!.Legs[0];
        Put(w, Anchor(w, "fight_1"));
        for (var i = 0; i < 300; i++) Step(w);
        Assert.False(leg.Fighting);
        Assert.All(Folk(w, leg), e => Assert.False(Pilgrim.Awake(e)));
        // 비석에 바짝 선 하나는 벽에서 몸만큼 밀려날 수 있다. 다가오거나 돌아다니지는 않는다.
        Assert.All(leg.Folk, f => Assert.InRange(Vector2.Distance(w.Enemies.Get(f.Id)!.Pos, f.At), 0f, 6f));
    }

    [Fact]
    public void NearingTheWayOut_ShutsBothGates_AndTheNearestTurnsFirst()
    {
        var w = Start().World;
        var leg = Shut(w);
        Assert.Contains(leg.In, w.Barriers);
        Assert.Contains(leg.Out!.Value, w.Barriers);
        var order = leg.Folk.OrderBy(f => f.WakeTick).ToArray();
        Assert.All(order, f => Assert.True(f.WakeTick > w.Tick));
        Assert.Equal(order, leg.Folk.OrderBy(f => Ground(w.Hero.Pos - f.At)));
        for (var i = 0; i < 180; i++) Step(w);
        Assert.All(Folk(w, leg), e => Assert.True(Pilgrim.Awake(e)));
        // 다음 구간의 무리는 아직 모른다.
        Assert.All(Folk(w, w.Road!.Legs[1]), e => Assert.False(Pilgrim.Awake(e)));
    }

    [Fact]
    public void ShootingFirst_ShutsTheGatesAtOnce()
    {
        var w = Start().World;
        Step(w);
        Put(w, Anchor(w, "fight_1"));
        Step(w);
        Assert.False(w.Road!.Legs[0].Fighting);
        for (var i = 0; i < 20 && !w.Road.Legs[0].Fighting; i++) Step(w, new PlayerCommand(Vector2.Zero, CommandButtons.Spell1));
        Assert.True(w.Road.Legs[0].Fighting);
    }

    [Fact]
    public void ShutGate_StopsWalking_AndRolling_UntilAllFall()
    {
        var w = Start(options: new RunOptions { God = true }).World;
        var leg = Shut(w);
        var through = MathX.NormalizeOr((leg.Out!.Value.From + leg.Out.Value.To) * .5f - w.Hero.Pos, Vector2.UnitX);
        for (var i = 0; i < 600; i++)
        {
            Step(w, new PlayerCommand(through, i % 90 == 0 ? CommandButtons.Blink : CommandButtons.None));
            Assert.True(leg.Holds(w.Hero.Pos), $"{i}틱에 막힌 길목을 지나갔다");
        }
        foreach (var e in Folk(w, leg)) (e.Hp, e.Dead, e.KillCause) = (0f, true, KillCause.Damage);
        for (var i = 0; i < RoadFlow.Rest + RoadFlow.Withdraw + 5; i++) Step(w);
        Assert.Equal([w.Road!.Door!.Value], w.Barriers);
        for (var i = 0; i < 240 && leg.Holds(w.Hero.Pos); i++) Step(w, new PlayerCommand(through));
        Assert.False(leg.Holds(w.Hero.Pos));
    }

    [Fact]
    public void GateDoor_OpensOnlyAfterTheKnightHasFallen_AndLeadsToTheShrine()
    {
        var session = Start(options: new RunOptions { God = true });
        var w = session.World;
        Step(w);
        var leg = w.Road!.Legs[^1];
        var door = w.Road.Door!.Value;
        Put(w, w.Road.End);
        Step(w);
        Assert.True(leg.Fighting);
        var knight = w.Enemies.Get(leg.Folk[0].Id)!;
        // 공터는 들어온 길목의 연장선 너머까지 이어진다.
        var past = w.Arena!.Iso.CellCenter(16, 23);
        Assert.False(leg.Holds(past));
        for (var i = 0; i < RoadFlow.Rest; i++)
        {
            knight.Pos = knight.PrevPos = past;
            Step(w);
            Assert.True(leg.Fighting);
            Assert.Equal(RunOutcome.Running, w.Outcome);
        }
        (knight.Hp, knight.Dead, knight.KillCause) = (0f, true, KillCause.Damage);
        Put(w, past);
        Step(w);
        Assert.True(leg.Cleared);
        // 무릎 꿇고 굳는 동안에는 문도 컷신도 기다린다. 판은 끝나지 않는다.
        Assert.True(RoadFlow.Settle > GateKnightBody.Length(KnightMove.Die) * World.TicksPerSecond);
        while (w.Tick <= leg.ClearTick + RoadFlow.Settle)
        {
            Assert.Equal(-1, w.Road.DoorTick);
            Step(w);
        }
        Assert.Equal(leg.ClearTick + RoadFlow.Settle, w.Road.DoorTick);
        Assert.Equal(RunOutcome.Running, w.Outcome);

        RoadFlow.StandAtDoor(w);
        var into = w.Hero.Facing;
        Assert.True(into.Y < -.9f);
        for (var i = 0; w.Tick < w.Road.DoorTick + RoadFlow.Swing; i++)
        {
            Assert.Contains(door, w.Barriers);
            Step(w, new PlayerCommand(into));
            Assert.Equal(RoomPhase.Survive, w.Room!.Phase);
        }
        for (var i = 0; i < 120 && w.Room!.Phase != RoomPhase.Exit; i++) Step(w, new PlayerCommand(into));
        Assert.Equal(RoomPhase.Exit, w.Room!.Phase);
        Assert.DoesNotContain(door, w.Barriers);
        session.Advance();
        Assert.Equal("stage_shrine", session.World.Stage!.Id);
    }

    [Fact]
    public void GateDoor_WaitsForTheHero_WhenTheKnightFellInAnEarlierLife()
    {
        var session = Start(options: new RunOptions { God = true });
        var w = session.World;
        Step(w);
        Put(w, w.Road!.End);
        Step(w);
        var knight = w.Enemies.Get(w.Road.Legs[^1].Folk[0].Id)!;
        (knight.Hp, knight.Dead, knight.KillCause) = (0f, true, KillCause.Damage);
        Step(w);
        // 굳기 전에 함께 쓰러졌다.
        (w.Hero.Hp, w.Hero.Dead, w.Outcome) = (0f, true, RunOutcome.Defeat);
        session.Rewake();
        w = session.World;
        for (var i = 0; i < RoadFlow.Settle + 60; i++) Step(w);
        Assert.Equal(-1, w.Road!.DoorTick);
        Assert.Contains(w.Road.Door!.Value, w.Barriers);
        Put(w, w.Road.End);
        Step(w);
        Assert.True(w.Road.DoorTick >= 0);
    }

    [Fact]
    public void Rewake_KeepsTheFallenDown_AndWakesNearTheLeg()
    {
        var session = Start();
        var w = session.World;
        var leg = Shut(w, 1);
        var first = w.Enemies.Get(leg.Folk[0].Id)!;
        (first.Hp, first.Dead, first.KillCause) = (0f, true, KillCause.Damage);
        Step(w);
        w.Hero.Hp = 0f;
        w.Hero.Dead = true;
        w.Outcome = RunOutcome.Defeat;
        session.Rewake();
        var again = session.World;
        Step(again);
        Assert.Equal(RunOutcome.Running, again.Outcome);
        Assert.True(again.Road!.Legs[1].Folk[0].Fallen);
        Assert.Equal(6, again.Enemies.Items.Length);
        Assert.Equal([again.Road.Door!.Value], again.Barriers);
        Assert.True(Vector2.Distance(again.Hero.Pos, Anchor(again, leg.Def.Wake!)) < 4f);
        Assert.Equal(again.Hero.MaxHp, again.Hero.Hp);
        Assert.Equal(1, again.Hero.Potions);

        // 거듭 쓰러져도 쌓이지 않는다.
        (again.Hero.Hp, again.Hero.Dead, again.Outcome) = (0f, true, RunOutcome.Defeat);
        session.Rewake();
        Assert.Equal(1, session.World.Hero.Potions);
    }

    [Fact]
    public void FirstStrike_SlowsTimeOnce()
    {
        var w = Start(options: new RunOptions { God = true }).World;
        var leg = Shut(w);
        Put(w, leg.Folk[0].At + new Vector2(70f, 0f));
        var slowed = 0;
        for (var i = 0; i < 60 * 25; i++)
        {
            Step(w);
            if (w.SlowMoAppTicks == 0) continue;
            slowed++;
            w.SlowMoAppTicks = 0;
        }
        Assert.Equal(1, slowed);
        Assert.True(w.Road!.SlowedTick >= 0);
    }

    [Theory]
    [InlineData(PilgrimMove.Swing, CueKind.EnemyAttack, PilgrimBody.SwingOn, .23f)]
    [InlineData(PilgrimMove.Lash, CueKind.EnemySpecial, PilgrimBody.LashOn, .12f)]
    public void Pilgrim_WhooshPeaksAtContactEvenOnMiss(PilgrimMove move, CueKind kind, float contact, float peak)
    {
        var w = Start().World;
        Step(w);
        var e = Folk(w, w.Road!.Legs[0])[0];
        var attack = Assert.Single(e.Def.Behaviors.Select(b => b.Instance).OfType<Pilgrim>());
        var ctx = new EnemyCtx(w, e);
        var slot = new PartSlot();
        e.Action = ActionState.None with { Stage = (byte)move, Dir = ctx.DirToHero, DashLength = 1f };
        var start = w.Tick;
        for (int i = 0; i < PilgrimBody.Length(move) * World.TicksPerSecond; i++)
        {
            w.Tick++;
            if (attack.Tick(ctx, ref slot, ref e.Action) == ActionStatus.Done) break;
        }
        var cues = w.Presentation.Cues.AsSpan().ToArray().Where(c => c.Source == e.Id).ToArray();
        var sound = Assert.Single(cues, c => c.Kind == kind);
        Assert.InRange((sound.Tick - start) * World.Dt + peak, contact, contact + World.Dt);
        if (move == PilgrimMove.Swing)
        {
            var effort = Assert.Single(cues, c => c.Kind == CueKind.PilgrimEffort);
            Assert.Equal(9, sound.Tick - effort.Tick);
            Assert.Equal(2, cues.Length);
        }
        else Assert.Single(cues);
    }

    [Fact]
    public void OnlyOneStrikesAtATime()
    {
        var w = Start(options: new RunOptions { God = true }).World;
        var leg = Shut(w, 1);
        Put(w, Anchor(w, "fight_2"));
        var strikes = 0;
        for (var i = 0; i < 60 * 40; i++)
        {
            Step(w);
            var now = Folk(w, leg).Count(Pilgrim.Strikes);
            Assert.True(now <= 1, $"{w.Tick}틱에 {now}명이 함께 덤볐다");
            strikes += now;
        }
        Assert.True(strikes > 0);
    }

    /// <summary>발이 선 자리와 방향마다, 지팡이가 지나간 자리 안에 서면 맞고 등 뒤와 끝 바깥은 맞지 않는다.</summary>
    [Fact]
    public void Staff_TouchesOnlyWhatItPassesThrough()
    {
        for (var column = 0; column < 8; column++)
        {
            var ahead = FacingMath.FromColumn(column, 8);
            bool Touched(Vector2 at)
            {
                for (var t = PilgrimBody.SwingOn; t < PilgrimBody.SwingOff; t += World.Dt)
                    if (PilgrimBody.StaffTouches(Vector2.Zero, column, t, t + World.Dt, at, 10f)) return true;
                return false;
            }
            Vector2 On(float ground) => ahead * (ground / Ground(ahead));
            Assert.True(Touched(On(70f)), $"{column}: 앞 70px 에 섰는데 맞지 않았다");
            Assert.False(Touched(On(-60f)), $"{column}: 등 뒤에서 맞았다");
            Assert.False(Touched(On(190f)), $"{column}: 지팡이 끝 바깥에서 맞았다");
        }
    }
}
