using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Modules;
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
    public void Autopilot_WalksToTheGate(string? player)
    {
        var session = Start();
        var policy = new AutoplayPolicy(AutoplayVisit.None, player is null ? null : HumanSkill.Find(player));
        for (var i = 0; i < 60 * 60 * 6 && session.World.Outcome != RunOutcome.Victory; i++)
        {
            if (session.World.Outcome == RunOutcome.Defeat) session.Rewake();
            StageStepper.AppTick(session.World, policy.Next(session.World));
            session.World.Presentation.Clear();
        }
        var w = session.World;
        Assert.Equal(RunOutcome.Victory, w.Outcome);
        Assert.All(w.Road!.Legs, leg => Assert.All(leg.Folk, f => Assert.True(f.Fallen)));
        Assert.True(Ground(w.Hero.Pos - w.Road.End) < 80f);
        Assert.Equal(1, w.Progression?.Level ?? 1);
        Assert.Empty(session.Run.Rooms);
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
        Assert.Empty(w.Barriers);
        for (var i = 0; i < 240 && leg.Holds(w.Hero.Pos); i++) Step(w, new PlayerCommand(through));
        Assert.False(leg.Holds(w.Hero.Pos));
    }

    [Fact]
    public void LastFight_EndsOnlyWhenTheKnightFalls_EvenPastTheGateLine()
    {
        var w = Start(options: new RunOptions { God = true }).World;
        Step(w);
        var leg = w.Road!.Legs[^1];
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
        Put(w, w.Road.End);
        for (var i = 0; i < 3; i++) Step(w);
        Assert.True(leg.Cleared);
        Assert.NotEqual(RunOutcome.Running, w.Outcome);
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
        Assert.Empty(again.Barriers);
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
