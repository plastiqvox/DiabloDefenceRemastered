using DiabloDefenceRemastered.Core.Assets;
using DiabloDefenceRemastered.Core.Audio;
using DiabloDefenceRemastered.Core.Modules;
using DiabloDefenceRemastered.Core.Sim.Autoplay;
using DiabloDefenceRemastered.Tests.Art;
using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Audio;

public sealed class ShrineAmbienceTests
{
    private static GameDefs Defs => RealArtDefs.Defs;
    private static string Root => Path.Combine(RealData.RepoRoot(), "src", "DiabloDefenceRemastered", "OwnAssets", "sound", "shrine");
    private static SoundIndex Index() => SoundIndex.Read(Path.Combine(Root, "index.json"));
    private static World Start(string stage = ShrineAmbience.Stage) => new RunSession(Defs, GameModules.CreateContext(),
        new RunStart(7, Defs.Stages.Get(stage), Defs.HeroClasses.Get("sorcerer"), RunOptions.Default, 0)).World;
    private static Vector2 Anchor(World w, string name) => w.Arena!.Iso.ToWorld(w.Map!.AnchorsTile[name]);

    private sealed class Sink : ISoundSink
    {
        public List<SoundPlay> Plays { get; } = [];
        public List<string> Starts { get; } = [];
        public List<string> Stops { get; } = [];
        public Dictionary<string, float> Gain { get; } = [];
        public void Play(in SoundPlay play) => Plays.Add(play);
        public void StartLoop(SoundDef sound) => Starts.Add(sound.Id);
        public void StopLoop(SoundDef sound) => Stops.Add(sound.Id);
        public void SetLoopGain(SoundDef sound, float gain) => Gain[sound.Id] = gain;
    }

    private static SoundPipeline Audio(Sink sink) =>
        new(Defs, Defs.Rules.Audio!, new SoundIndexDurations(Index()), 7, false, sink);

    [Fact]
    public void Preload_OnlyWindCrossesTheGate()
    {
        static string[] Files(string stage) => AudioReach.Files(AudioReach.Sounds(Defs, Defs.Stages.Get(stage)))
            .Where(f => f.StartsWith("own/sound/shrine/", StringComparison.Ordinal)).ToArray();
        var index = Index();
        Assert.Empty(index.Validate());
        Assert.Equal(index.Files.Select(f => f.Path), Files(ShrineAmbience.Stage));
        Assert.Equal(["own/sound/shrine/wind.wav"], Files(ForestAmbience.Stage));
        Assert.Empty(Files("stage_cathedral"));
        foreach (var item in index.Files)
        {
            var wav = WavFile.Read(File.ReadAllBytes(Path.Combine(Root, Path.GetFileName(item.Path))));
            Assert.Equal(item.Rate, wav.Rate);
            Assert.Equal(item.Channels, wav.Channels);
            Assert.Equal(item.Samples, wav.Samples.Length / wav.Channels);
        }
    }

    [Theory]
    [InlineData(.25f)]
    [InlineData(1f)]
    public void Wind_ContinuesAcrossAttach_EvenOnSkip(float blend)
    {
        var sink = new Sink();
        var audio = Audio(sink);
        var forest = Start(ForestAmbience.Stage);
        audio.Attach(forest);
        audio.Consume(forest.Presentation, forest, 0);
        audio.CrossGate(forest, .25f);
        Assert.Equal(.5f, sink.Gain["snd_shrine_wind"]);
        Assert.Equal(MathF.Sqrt(.75f), sink.Gain["snd_forest_wind"]);
        audio.CrossGate(forest, blend);
        audio.Consume(forest.Presentation, forest, 1);
        var shrine = Start();
        audio.Attach(shrine);
        for (int t = 2; t <= 90; t++) audio.Consume(shrine.Presentation, shrine, t);
        Assert.Equal(["snd_forest_wind", "snd_shrine_wind"], sink.Starts);
        Assert.Equal(["snd_forest_wind"], sink.Stops);
        Assert.Equal(1f, sink.Gain["snd_shrine_wind"]);
        audio.Attach();
        Assert.Equal("snd_shrine_wind", sink.Stops.Last());
    }

    [Fact]
    public void Altar_SheltersFire_AndGateSoundsOnlyAtCemetery()
    {
        var w = Start();
        var sink = new Sink();
        var audio = Audio(sink);
        audio.Attach(w);
        Vector2 fire = Anchor(w, "altar");
        void WaitAt(Vector2 pos, int ticks)
        {
            w.Hero.Pos = w.Hero.PrevPos = pos;
            for (int i = 0; i < ticks; i++)
            {
                w.Tick++;
                audio.Consume(w.Presentation, w, w.Tick, [fire]);
                w.Presentation.Clear();
            }
        }
        WaitAt(Anchor(w, "bridge"), 150);
        Assert.DoesNotContain("snd_shrine_brazier", sink.Starts);
        WaitAt(fire, 180);
        Assert.Equal(.6f, sink.Gain["snd_shrine_wind"], 3);
        Assert.Equal(1f, sink.Gain["snd_shrine_brazier"]);
        WaitAt(fire + new Vector2(0, 61.5f), 1);
        Assert.Equal(.5f, sink.Gain["snd_shrine_brazier"], 3);
        Assert.Empty(sink.Plays);
        var gate = Anchor(w, "cemetery");
        WaitAt(gate, 150);
        Assert.Contains("snd_shrine_brazier", sink.Stops);
        var grate = Assert.Single(sink.Plays);
        Assert.Equal("snd_shrine_grate", grate.Def.Id);
        Assert.Equal(gate, grate.Pos);
        WaitAt(gate, 15 * World.TicksPerSecond);
        Assert.Single(sink.Plays);
        WaitAt(gate, 18 * World.TicksPerSecond);
        Assert.Equal(2, sink.Plays.Count);
        Assert.NotEqual(grate.File, sink.Plays.Last().File);
        Assert.Equal(0, audio.Counts.MissingLength);
    }

    [Theory]
    [InlineData(UiKeys.StepLight)]
    [InlineData(UiKeys.StepMedium)]
    [InlineData(UiKeys.StepHeavy)]
    public void StoneSteps_OnlyShortReflections(string key)
    {
        var sink = new Sink();
        var audio = Audio(sink);
        var w = Start();
        audio.PlayUiAt(key, w.Hero.Pos, 0, w.ViewRect, w);
        var step = Assert.Single(sink.Plays);
        Assert.Equal(RoomTone.Stone, step.Tone);
        Assert.Equal(0f, step.Send);
        var forest = Start(ForestAmbience.Stage);
        audio.PlayUiAt(key, forest.Hero.Pos, 120, forest.ViewRect, forest);
        Assert.Equal(RoomTone.Dry, sink.Plays.Last().Tone);
    }
}
