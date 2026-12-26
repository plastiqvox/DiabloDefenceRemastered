using DiabloDefenceRemastered.Core.Assets;
using DiabloDefenceRemastered.Core.Audio;
using DiabloDefenceRemastered.Core.Modules;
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
        Assert.Equal(14, forest.Length);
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
        var middle = (leg.Out.From + leg.Out.To) * .5f;
        w.Hero.Pos = w.Hero.PrevPos = middle + Vector2.Normalize((leg.In.From + leg.In.To) * .5f - middle) * 40f;
        w.Simulation!.Step();
        Assert.True(leg.Fighting);
        w.Presentation.Clear();
        for (int i = 1; i <= 40; i++) audio.Consume(w.Presentation, w, i);
        Assert.Equal(1, sink.Starts);
        Assert.Equal(.56f, sink.Wind, 2);
    }
}
