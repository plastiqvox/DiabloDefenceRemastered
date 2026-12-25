using DiabloDefenceRemastered.Core.Audio;
using DiabloDefenceRemastered.Core.Sim.Combat;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Hazards;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using DiabloDefenceRemastered.Tests.Art;
using DiabloDefenceRemastered.Tests.Combat;

namespace DiabloDefenceRemastered.Tests.Enemies;

public sealed class GravediggerTests
{
    private static TestWorld Duel(float distance)
    {
        var t = new TestWorldBuilder().WithDefs(RealArtDefs.Defs)
            .Setup(w =>
            {
                w.Spawner = new CombatSpawner(w);
                w.Hero.MaxHp = w.Hero.Hp = 100f;
            })
            .WithSystem(SimPhase.EnemyThink, new EnemyThinkSystem())
            .WithSystem(SimPhase.Hazards, new HazardsSystem())
            .WithSystem(SimPhase.DamageResolve, new DamageResolveSystem()).Build();
        Wp4Defs.Spawn(t, "gravedigger", t.Hero.Pos - new Vector2(distance, 0));
        return t;
    }

    [Theory]
    [InlineData(55, 155, 3, "snd_grave_slam")]
    [InlineData(200, 100, 1, "snd_grave_skull")]
    public void ShovelAndImpactSoundsFollowTheAttack(int distance, int ticks, int swings, string impact)
    {
        var t = Duel(distance);
        var router = new SoundRouter(RealArtDefs.Defs);
        var buffer = t.World.Presentation;
        buffer.Enabled = true;
        t.Step(ticks);
        var sounds = new List<string>();
        foreach (var cue in buffer.Cues.AsSpan())
            if (router.TryCue(cue, t.World, out var sound)) sounds.Add(sound.Def.Id);
        Assert.Equal(swings, sounds.Count(id => id == "snd_grave_swing"));
        Assert.Equal(distance >= Gravedigger.ThrowMin ? 1 : 0, sounds.Count(id => id == "snd_grave_flight"));
        Assert.Equal(distance >= Gravedigger.ThrowMin, sounds.Contains("snd_grave_dig"));
        Assert.Single(buffer.Effects.AsSpan().ToArray(), fx => router.TryEffect(fx, out var s) && s.Def.Id == impact);
    }

    [Fact]
    public void DashAtFirstSwing_OnlyEvadesFirstImpact()
    {
        var t = Duel(55);
        t.Step(39);
        t.Hero.BlinkInvulnTime = .17f;
        t.Step(10);
        Assert.Equal(100f, t.Hero.Hp);
        t.Step(28);
        // 납골당의 최초 피해 배율은 2배다. 첫 타를 피하면 두 번째 휘두르기만 맞는다.
        Assert.Equal(80f, t.Hero.Hp);
    }

    [Theory]
    [InlineData(false, 76)]
    [InlineData(true, 100)]
    public void BurningSkull_DealsDamageOnlyAtLanding(bool sidestep, int remaining)
    {
        var t = Duel(200);
        t.Step(80);
        Assert.Equal(100f, t.Hero.Hp);
        Assert.Equal(1, t.World.Telegraphs.Count);
        if (sidestep) t.PlaceHero(t.Hero.Pos + new Vector2(0, 80));
        t.Step(25);
        Assert.Equal((float)remaining, t.Hero.Hp);
    }

    [Fact]
    public void OnlyInCathedralRoomsSixThroughEight()
    {
        var stage = RealArtDefs.Defs.Stages.Get("stage_cathedral");
        var intervals = stage.SpawnIntervals.Where(i => i.Weights.Any(w => w.Ref.Id == "gravedigger" && w.Weight > 0)).ToArray();
        Assert.All(intervals, i =>
        {
            Assert.True(i.From!.Value.Seconds >= stage.Rooms[5].From.Seconds);
            Assert.True(i.To!.Value.Seconds <= stage.Rooms[8].From.Seconds);
        });
        foreach (var room in stage.Rooms.Skip(5).Take(3))
            Assert.Contains(intervals, i => i.From == room.From);
    }

    [Fact]
    public void Sweep_UsesAllFramesInBothDirectionsAndHitsAtCenter()
    {
        var t = Wp4Defs.World(RealArtDefs.Defs);
        var e = Wp4Defs.Spawn(t, "gravedigger", t.Hero.Pos - new Vector2(56, 0));
        var ctx = new EnemyCtx(t.World, e);
        var (step, frames, _) = ctx.ClipInfo(ClipKind.Attack);
        Assert.Equal(8, frames);
        Assert.Equal(8, ctx.ClipInfo(ClipKind.Die).Frames);
        var sequence = new List<int>();
        for (int i = 0; i < 90; i++)
        {
            float hp = t.Hero.Hp;
            t.Step();
            if (!e.Action.Active || e.Action.Stage >= Gravedigger.Slam) continue;
            int frame = e.Anim.Frame(step, frames);
            if (sequence.Count == 0 || sequence[^1] != frame) sequence.Add(frame);
            if (t.Hero.Hp < hp)
            {
                Assert.Equal(4, frame);
                Assert.Equal(.5f, Gravedigger.SwingPhase(e.Action.Stage, e.Action.T), 3);
            }
        }
        Assert.Equal(new[] { 0, 1, 2, 3, 4, 5, 6, 7, 6, 5, 4, 3, 2, 1, 0 }, sequence);
    }

    [Fact]
    public void ThreeImpacts_DelayedSlamAndPunishWindow()
    {
        var t = Wp4Defs.World(RealArtDefs.Defs);
        var e = Wp4Defs.Spawn(t, "gravedigger", t.Hero.Pos - new Vector2(56, 0));
        var start = e.Pos;
        var hits = new List<(int Tick, float Damage)>();
        for (int i = 0; i < 202; i++)
        {
            float hp = t.Hero.Hp;
            t.Step();
            if (hp != t.Hero.Hp) hits.Add((i, hp - t.Hero.Hp));
        }
        Assert.Equal(3, hits.Count);
        Assert.InRange(hits[0].Tick, 42, 44);
        Assert.Equal(29, hits[1].Tick - hits[0].Tick);
        Assert.Equal(57, hits[2].Tick - hits[1].Tick);
        Assert.True(hits[2].Damage > hits[1].Damage);
        Assert.True(e.Action.Active && e.Action.Stage == Gravedigger.Slam && e.Action.Hit);
        Assert.Equal(start, e.Pos);
        t.Step(5);
        Assert.False(e.Action.Active && e.Action.Stage == Gravedigger.Slam);
    }

    [Fact]
    public void RollBehind_DoesNotTurnOrCancelRecovery()
    {
        var t = Wp4Defs.World(RealArtDefs.Defs);
        var e = Wp4Defs.Spawn(t, "gravedigger", t.Hero.Pos - new Vector2(55, 0));
        float hp = t.Hero.Hp;
        t.Step(34);
        t.PlaceHero(e.Pos - new Vector2(55, 0));
        t.Step(140);
        Assert.Equal(hp, t.Hero.Hp);
        Assert.True(e.Action.Active && e.Action.Stage == Gravedigger.Slam && e.Action.Hit);
        Assert.Equal(Vector2.UnitX, e.Action.Dir);
    }

    [Theory]
    [InlineData(50)]
    [InlineData(200)]
    public void WallDuringWindup_StopsImpact(float distance)
    {
        var t = Wp4Defs.World(RealArtDefs.Defs);
        var e = Wp4Defs.Spawn(t, "gravedigger", t.Hero.Pos - new Vector2(distance, 0));
        float hp = t.Hero.Hp;
        t.Step(20);
        Assert.True(e.Action.Active);
        t.World.Nav = new WallNav(t.World.Nav, e.Pos.X + 28f);
        t.Step(140);
        Assert.Empty(Wp4Defs.Spawner(t).Telegraphs);
        Assert.Equal(hp, t.Hero.Hp);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(37)]
    public void Dig_throws_at_last_reachable_point_after_target_leaves(int wait)
    {
        var t = Wp4Defs.World(RealArtDefs.Defs);
        var e = Wp4Defs.Spawn(t, "gravedigger", t.Hero.Pos - new Vector2(195, 0));
        t.Step(6);
        var target = e.Pos + new Vector2(165, 42);
        t.PlaceHero(target);
        t.Step(3 + wait);
        t.PlaceHero(e.Pos + new Vector2(0, 360));
        t.Step(55 - wait);
        Assert.Equal(target, Assert.Single(Wp4Defs.Spawner(t).Telegraphs).Pos);
    }

    [Fact]
    public void Dig_LocksBeforeReleaseAndHasSeparateCooldown()
    {
        var t = Wp4Defs.World(RealArtDefs.Defs);
        var origin = t.Hero.Pos;
        var e = Wp4Defs.Spawn(t, "gravedigger", origin - new Vector2(195, 0));
        t.Step(40);
        Assert.Empty(Wp4Defs.Spawner(t).Telegraphs);
        t.PlaceHero(origin + new Vector2(0, 78));
        t.Step(23);
        var shot = Assert.Single(Wp4Defs.Spawner(t).Telegraphs);
        Assert.Equal(origin, shot.Pos);
        Assert.Equal(e.Pos, shot.End);
        Assert.Equal(Gravedigger.Crater, shot.Blast.Radius);
        Assert.Equal("grave_skull", shot.Blast.Effect?.Effect.Def.Procedural);
        Assert.True(shot.Time > .65f && shot.Blast.Damage > 0);
        t.Step(50);
        Assert.Single(Wp4Defs.Spawner(t).Telegraphs);
        t.PlaceHero(e.Pos + new Vector2(52, 0));
        t.Step(5);
        Assert.True(e.Action.Active && e.Action.Stage == Gravedigger.Sweep);
    }
}
