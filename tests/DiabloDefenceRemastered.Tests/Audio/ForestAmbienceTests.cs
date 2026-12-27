using DiabloDefenceRemastered.Core.Assets;
using DiabloDefenceRemastered.Core.Audio;
using DiabloDefenceRemastered.Core.Modules;
using DiabloDefenceRemastered.Core.Sim.Autoplay;
using DiabloDefenceRemastered.Tests.Art;
using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Audio;

public sealed class ForestAmbienceTests
{
    private static GameDefs Defs => RealArtDefs.Defs;
    private static string Root => Path.Combine(RealData.RepoRoot(), "src", "DiabloDefenceRemastered", "OwnAssets", "sound", "forest");
    private static SoundIndex Index() => SoundIndex.Read(Path.Combine(Root, "index.json"));
    private static World Start() => new RunSession(Defs, GameModules.CreateContext(), new RunStart(7,
        Defs.Stages.Get(ForestAmbience.Stage), Defs.HeroClasses.Get("sorcerer"), RunOptions.Default, 0)).World;

    private sealed class Sink : ISoundSink
    {
        public List<SoundPlay> Plays { get; } = [];
        public List<int> Stopped { get; } = [];
        public int Starts, Stops;
        public float Wind;
        public void Play(in SoundPlay play) => Plays.Add(play);
        public void StopOneShot(int id) => Stopped.Add(id);
        public void StartLoop(SoundDef sound) => Starts++;
        public void StopLoop(SoundDef sound) => Stops++;
        public void SetLoopGain(SoundDef sound, float gain) => Wind = gain;
    }

    private static SoundPipeline Audio(Sink sink) =>
        new(Defs, Defs.Rules.Audio!, new SoundIndexDurations(Index()), 7, false, sink);

    [Fact]
    public void ForestFiles_AreIndexedAndPreloadedOnlyOnTheRoad()
    {
        var index = Index();
        Assert.Empty(index.Validate());
        var forest = AudioReach.Sounds(Defs, Defs.Stages.Get(ForestAmbience.Stage))
            .Where(s => s.Files.Any(f => f.StartsWith("own/sound/forest/", StringComparison.Ordinal))).ToArray();
        Assert.Equal(37, forest.Length);
        Assert.Equal("snd_forest_wind", Assert.Single(forest, s => s.Loop).Id);
        Assert.Equal(6, Assert.Single(forest, s => s.Id == "snd_forest_step").Files.Count);
        Assert.Equal(index.Files.Select(f => f.Path), AudioReach.Files(forest));
        Assert.DoesNotContain(AudioReach.Sounds(Defs, Defs.Stages.Get("stage_cathedral")), forest.Contains);
        foreach (var item in index.Files)
        {
            var wav = WavFile.Read(File.ReadAllBytes(Path.Combine(Root, Path.GetFileName(item.Path))));
            Assert.Equal(item.Rate, wav.Rate);
            Assert.Equal(item.Channels, wav.Channels);
            Assert.Equal(item.Samples, wav.Samples.Length / wav.Channels);
        }
    }

    [Theory]
    [InlineData("pilgrim_staff")]
    [InlineData("pilgrim_bearer")]
    [InlineData("pilgrim_lantern")]
    public void PilgrimHits_UseShortForestImpactsAndLeaveSpaceBetweenBlows(string enemy)
    {
        var world = Start();
        var sink = new Sink();
        var audio = Audio(sink);
        audio.Attach();
        foreach (int tick in new[] { 1, 7, 13, 16 })
        {
            world.Tick = tick;
            world.Presentation.Cue(new CueEvent(tick, CueKind.EnemyHit, world.Hero.Pos, Defs.Enemies.Get(enemy)));
            audio.Consume(world.Presentation, world, tick);
            world.Presentation.Clear();
        }
        Assert.Equal([1L, 16L], sink.Plays.Select(p => p.StartTick));
        var hit = sink.Plays[0].Def;
        Assert.Equal("monster_hit", hit.Category);
        Assert.Equal(3, hit.Files.Distinct().Count());
        Assert.All(hit.Files, file => Assert.StartsWith("own/sound/forest/pilgrim_hit", file));
        Assert.True(sink.Plays[0].EndTick <= sink.Plays[1].StartTick);
        Assert.Equal(0, audio.Counts.MissingLength);
    }

    [Theory]
    [InlineData("pilgrim_staff")]
    [InlineData("pilgrim_bearer")]
    [InlineData("pilgrim_lantern")]
    public void PilgrimVoice_HasSeparateEffortAndDeathClips(string enemy)
    {
        var w = WithReaders();
        var sink = new Sink();
        var audio = Audio(sink);
        var reader = w.Road!.Legs[0].Folk.Single(f => f.Def.Enemy.Id == enemy);
        var def = Defs.Enemies.Get(enemy);
        var pos = w.Hero.Pos;
        w.Presentation.Cue(new CueEvent(w.Tick, CueKind.PilgrimEffort, pos, def, reader.Id));
        audio.Consume(w.Presentation, w, w.Tick);
        var effort = Assert.Single(sink.Plays);
        Assert.Equal(reader.Id, effort.Source);
        Assert.Equal(pos, effort.Pos);
        Assert.Equal(3, effort.Def.Files.Distinct().Count());
        Assert.All(effort.Def.Files, f => Assert.StartsWith("own/sound/forest/pilgrim_effort", f));

        var corpse = SoundRouterTests.Corpse(def, w.Tick) with { Pos = pos };
        Assert.True(audio.Router.TryCorpse(corpse, out var death));
        Assert.Equal(SoundLimit.MonsterDeath, death.Limit);
        Assert.Equal(3, death.Def.Files.Distinct().Count());
        Assert.All(death.Def.Files, f => Assert.StartsWith("own/sound/forest/pilgrim_death", f));
        Assert.True(audio.Router.TryCorpse(corpse with { Mark = DeathMark.Shatter }, out var ice));
        Assert.Equal(audio.Router.Ui(UiKeys.EnemyShatter), ice.Def);
    }

    [Fact]
    public void PilgrimVoice_InterleavedEffortsAndDeathsDoNotRepeat()
    {
        var w = WithReaders();
        var sink = new Sink();
        var audio = Audio(sink);
        var reader = w.Road!.Legs[0].Folk[0];
        var def = reader.Def.Enemy.Def;
        string? lastEffort = null, lastDeath = null;
        for (int i = 0; i < 12; i++)
        {
            w.Tick += 3 * World.TicksPerSecond;
            w.Presentation.Cue(new CueEvent(w.Tick, CueKind.PilgrimEffort, w.Hero.Pos, def, reader.Id));
            w.Presentation.Corpse(SoundRouterTests.Corpse(def, w.Tick) with { Pos = w.Hero.Pos });
            audio.Consume(w.Presentation, w, w.Tick);
            var effort = Assert.Single(sink.Plays, p => p.Def.Id == "snd_pilgrim_effort");
            var death = Assert.Single(sink.Plays, p => p.Def.Id == "snd_pilgrim_death");
            Assert.NotEqual(lastEffort, effort.File);
            Assert.NotEqual(lastDeath, death.File);
            (lastEffort, lastDeath) = (effort.File, death.File);
            w.Presentation.Clear();
            sink.Plays.Clear();
        }
    }

    private static World WithReaders()
    {
        var w = Start();
        for (int i = 0; i < 4; i++) w.Simulation!.Step();
        w.Presentation.Clear();
        return w;
    }

    [Fact]
    public void Murmur_WalkingPastTheStonesHearsAFullLineBeforeCombat()
    {
        var w = Start();
        var policy = new AutoplayPolicy(AutoplayVisit.None);
        var sink = new Sink();
        var audio = Audio(sink);
        audio.Attach();
        for (int i = 0; i < 1500 && w.Road!.Fighting == null; i++)
        {
            StageStepper.AppTick(w, policy.Next(w));
            audio.Consume(w.Presentation, w, i);
            w.Presentation.Clear();
        }
        Assert.NotNull(w.Road!.Fighting);
        Assert.Contains(sink.Plays, p => p.Def.Id == "snd_pilgrim_murmur" && p.EndTick < w.Tick);
    }

    [Fact]
    public void Murmur_WaitsForAFieldSlotWithoutLosingTheLine()
    {
        var w = WithReaders();
        var sink = new Sink();
        var audio = Audio(sink);
        audio.Attach();
        w.Hero.Pos = w.Road!.Legs[0].Folk[1].At;
        audio.PlayUiAt(UiKeys.ForestDrop, w.Hero.Pos, w.Tick, w.ViewRect, w);
        audio.PlayUiAt(UiKeys.ForestDig, w.Hero.Pos, w.Tick, w.ViewRect, w);
        audio.Consume(w.Presentation, w, w.Tick);
        Assert.Equal(2, sink.Plays.Count);
        var free = sink.Plays.Min(p => p.EndTick);
        while (w.Tick < free + 15) audio.Consume(w.Presentation, w, ++w.Tick);
        var voice = Assert.Single(sink.Plays, p => p.Def.Id == "snd_pilgrim_murmur");
        Assert.InRange(voice.StartTick, free, free + 15);
    }

    [Fact]
    public void Murmur_NearestReaderSpeaksAloneAndVariesTheLine()
    {
        var w = WithReaders();
        var sink = new Sink();
        var audio = Audio(sink);
        audio.Attach();
        var reader = w.Road!.Legs[0].Folk[1];
        var at = w.Enemies.Get(reader.Id)!.Pos;
        audio.Consume(w.Presentation, w, w.Tick);
        Assert.Empty(sink.Plays);
        w.Hero.Pos = at;
        audio.ForestOpening = true;
        audio.Consume(w.Presentation, w, ++w.Tick);
        Assert.Empty(sink.Plays);
        audio.ForestOpening = false;
        for (int i = 0; i < 12 * World.TicksPerSecond; i++)
            audio.Consume(w.Presentation, w, ++w.Tick);

        var lines = sink.Plays.Where(p => p.Def.Id == "snd_pilgrim_murmur").ToArray();
        Assert.Equal(2, lines.Length);
        Assert.All(lines, p =>
        {
            Assert.Equal(reader.Id, p.Source);
            Assert.Equal(at, p.Pos);
            Assert.Equal(4, p.Def.Files.Count);
            Assert.Equal(1f, p.Gain);
            Assert.NotEqual(p.StartTick + 1, p.EndTick);
        });
        Assert.NotEqual(lines[0].File, lines[1].File);
        Assert.InRange(lines[1].StartTick - lines[0].StartTick, 7 * World.TicksPerSecond, 11 * World.TicksPerSecond);
    }

    [Fact]
    public void Murmur_PrayingAndFallenPilgrimsStaySilent()
    {
        var w = WithReaders();
        var sink = new Sink();
        var audio = Audio(sink);
        var leg = w.Road!.Legs[1];
        w.Hero.Pos = leg.Folk.First(f => f.Prays).At;
        foreach (var folk in leg.Folk.Where(f => !f.Prays)) folk.Fallen = true;
        audio.Consume(w.Presentation, w, w.Tick);
        Assert.Empty(sink.Plays);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Murmur_StopsOnlyTheVoiceOnAlarmOrHit(bool alarm)
    {
        var w = WithReaders();
        var sink = new Sink();
        var audio = Audio(sink);
        audio.Attach();
        var leg = w.Road!.Legs[0];
        var reader = leg.Folk[0];
        w.Hero.Pos = reader.At;
        audio.Consume(w.Presentation, w, w.Tick);
        var voice = Assert.Single(sink.Plays);
        Assert.Equal("snd_pilgrim_murmur", voice.Def.Id);
        audio.PlayUiAt(UiKeys.ForestDrop, reader.At, w.Tick, w.ViewRect, w);
        Assert.Equal(2, sink.Plays.Count);
        if (alarm) leg.ShutTick = w.Tick;
        else reader.WakeTick = w.Tick;
        audio.Consume(w.Presentation, w, ++w.Tick);
        Assert.Equal([voice.Id], sink.Stopped);
        Assert.Equal(1, audio.Mixer.ActiveVoices(w.Tick));
    }

    [Fact]
    public void Gate_KeyTurnsBothPalmsAndBothPushesPlayInOrder()
    {
        var world = Start();
        var sink = new Sink();
        var audio = Audio(sink);
        audio.Attach();
        audio.PlayUi(UiKeys.GateChest, 297, world.ViewRect);
        audio.PlayUi(UiKeys.GateChuckle, 613, world.ViewRect);
        audio.PlayUi(UiKeys.GateTake, 765, world.ViewRect);
        audio.PlayUi(UiKeys.GateInsert, 1219, world.ViewRect);
        audio.PlayUi(UiKeys.GateTurn, 1287, world.ViewRect);
        audio.PlayUi(UiKeys.GateTurn, 1332, world.ViewRect);
        audio.PlayUi(UiKeys.GateBolt, 1377, world.ViewRect);
        audio.PlayUi(UiKeys.GatePull, 1410, world.ViewRect);
        audio.PlayUi(UiKeys.ForestGlove, 1539, world.ViewRect);
        audio.PlayUi(UiKeys.ForestGlove, 1561, world.ViewRect);
        audio.PlayUi(UiKeys.GatePush, 1641, world.ViewRect);
        audio.PlayUi(UiKeys.GateOpen, 1785, world.ViewRect);
        Assert.Equal(["snd_forest_gate_chest", "snd_forest_gate_chuckle", "snd_forest_gate_take",
            "snd_forest_gate_insert", "snd_forest_gate_turn", "snd_forest_gate_turn", "snd_forest_gate_bolt",
            "snd_forest_gate_pull", "snd_forest_glove", "snd_forest_glove",
            "snd_forest_gate_push", "snd_forest_gate_open"], sink.Plays.Select(p => p.Def.Id));
        Assert.NotEqual(sink.Plays[4].File, sink.Plays[5].File);
        Assert.Equal(0, audio.Counts.MissingLength);
    }

    [Fact]
    public void Opening_KeepsWindAndLeavesDiggingToTheFilm()
    {
        var world = Start();
        var sink = new Sink();
        var audio = Audio(sink);
        audio.Attach();
        audio.ForestOpening = true;
        for (int tick = 1; tick <= 20 * World.TicksPerSecond; tick++)
        {
            world.Tick = tick;
            audio.Consume(world.Presentation, world, tick);
            if (tick == 882) audio.PlayUi(UiKeys.ForestSummon, tick, world.ViewRect);
            if (tick == 1152) audio.PlayUiAt(UiKeys.ForestDigThree, world.Road!.End, tick, world.ViewRect, world);
        }
        Assert.Equal(1, sink.Starts);
        Assert.Collection(sink.Plays,
            p => Assert.Equal(("snd_forest_summon", 882L), (p.Def.Id, p.StartTick)),
            p =>
            {
                Assert.Equal(("snd_forest_dig_three", 1152L), (p.Def.Id, p.StartTick));
                Assert.Equal(world.Road!.End, p.Pos);
                Assert.InRange(p.Gain, .35f, .95f);
            });
        audio.ForestOpening = false;
        for (int tick = world.Tick + 1; tick <= 30 * World.TicksPerSecond; tick++)
        {
            world.Tick = tick;
            audio.Consume(world.Presentation, world, tick);
        }
        Assert.True(sink.Plays.Count > 2);
        audio.ForestOpening = true;
        audio.Attach();
        Assert.False(audio.ForestOpening);
    }

    [Fact]
    public void Opening_LeavesOneSettleAtSpawnAndOneSlowMotionCue()
    {
        var w = Start();
        var sink = new Sink();
        var audio = Audio(sink);
        audio.Attach();
        audio.ForestOpening = true;
        for (int t = 1; t <= 360; t++)
        {
            w.Tick = t;
            if (t == 115) audio.ForestOpening = false;
            if (t == 217) w.Road!.SlowedTick = t;
            audio.Consume(w.Presentation, w, t);
        }
        var pile = Assert.Single(sink.Plays, p => p.Def.Id == "snd_forest_pile");
        Assert.Equal(w.Road!.Start, pile.Pos);
        Assert.Equal(115L + World.TicksPerSecond, pile.StartTick);
        Assert.Equal(217L, Assert.Single(sink.Plays, p => p.Def.Id == "snd_forest_slow").StartTick);
        Assert.Equal(0, audio.Counts.MissingLength);
    }

    [Fact]
    public void ForestClock_PlacesDiggingAtGateAndSpacesCrowCalls()
    {
        var w = Start();
        var sink = new Sink();
        var audio = Audio(sink);
        audio.Attach();
        for (int tick = 1; tick <= 180 * World.TicksPerSecond; tick++)
        {
            w.Tick = tick;
            audio.Consume(w.Presentation, w, tick);
            Assert.InRange(audio.Mixer.ActiveVoices(tick), 0, 2);
        }
        Assert.Equal(1, sink.Starts);
        Assert.Equal(1f, sink.Wind);
        Assert.Equal(0, audio.Counts.MissingLength);
        var dig = sink.Plays.First(p => p.Def.Id == "snd_forest_dig");
        Assert.Equal(w.Road!.End, dig.Pos);
        Assert.InRange(dig.Gain, .05f, .45f);
        foreach (var key in new[] { UiKeys.ForestWood, UiKeys.ForestBrush, UiKeys.ForestLeaves })
            Assert.Contains(sink.Plays, p => p.Def == audio.Router.Ui(key) && p.Pos != w.Hero.Pos);
        var crows = sink.Plays.Where(p => p.Def.Id == "snd_forest_crow").Select(p => p.StartTick).ToArray();
        Assert.True(crows.Length >= 3);
        for (int i = 1; i < crows.Length; i++)
            Assert.InRange(crows[i] - crows[i - 1], 30 * World.TicksPerSecond, 60 * World.TicksPerSecond);
        audio.Attach();
        Assert.Equal(1, sink.Stops);
        Assert.Equal(0, audio.Mixer.ActiveVoices(w.Tick));
    }

    [Fact]
    public void PositionedSounds_KeepRoomForFootstepsAndFadeWhenLeaving()
    {
        var w = Start();
        var sink = new Sink();
        var audio = Audio(sink);
        var gate = w.Road!.End;
        void Play(string key, Vector2 at) => audio.PlayUiAt(key, at, 0, w.ViewRect, w);
        Play(UiKeys.ForestDrop, gate);
        Assert.Empty(sink.Plays);
        w.Hero.Pos = gate + new Vector2(80f, 0f);
        Play(UiKeys.ForestDrop, gate);
        Play(UiKeys.ForestDig, gate);
        Assert.True(sink.Plays.Last().Gain > .95f);
        Play(UiKeys.ForestWood, gate);
        Assert.Equal(2, sink.Plays.Count);
        Play(UiKeys.ForestStep, w.Hero.Pos);
        Assert.Equal(3, sink.Plays.Count);
        audio.Attach();
        Assert.Equal(2, sink.Stopped.Count);
        Assert.Equal(1, audio.Mixer.ActiveVoices(0));
    }

    [Fact]
    public void Fighting_LowersWindWithoutRestartingTheLoop()
    {
        var w = Start();
        var sink = new Sink();
        var audio = Audio(sink);
        audio.Consume(w.Presentation, w, 0);
        var leg = w.Road!.Legs[0];
        var middle = (leg.Out!.Value.From + leg.Out.Value.To) * .5f;
        w.Hero.Pos = w.Hero.PrevPos = middle + Vector2.Normalize((leg.In.From + leg.In.To) * .5f - middle) * 40f;
        w.Simulation!.Step();
        Assert.True(leg.Fighting);
        w.Presentation.Clear();
        for (int i = 1; i <= 40; i++) audio.Consume(w.Presentation, w, i);
        Assert.Equal(1, sink.Starts);
        Assert.Equal(.56f, sink.Wind, 2);
    }
}
