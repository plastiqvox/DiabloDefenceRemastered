using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Audio;
using DiabloDefenceRemastered.Core.Modules;
using DiabloDefenceRemastered.Tests.Art;

namespace DiabloDefenceRemastered.Tests.Audio;

public sealed class GateKnightAudioTests
{
    private static World AtGate()
    {
        var defs = RealArtDefs.Defs;
        var run = new RunSession(defs, GameModules.CreateContext(), new RunStart(7, defs.Stages.Get("stage_forest"),
            defs.HeroClasses.Get("sorcerer"), RunOptions.Default with { God = true }, 0));
        var world = run.World;
        world.Simulation!.Step();
        world.Presentation.Clear();
        world.Hero.Pos = world.Hero.PrevPos = world.Road!.End;
        return world;
    }

    private static List<SoundRequest> Listen(World world, float seconds)
    {
        var router = new SoundRouter(world.Defs);
        var sounds = new List<SoundRequest>();
        for (int i = 0; i < World.TicksPerSecond * seconds; i++)
        {
            world.Simulation!.Step();
            foreach (var cue in world.Presentation.Cues.AsSpan())
            {
                if (cue.Subject is not EnemyDef { Id: "gate_knight" } || !router.TryCue(cue, world, out var request)) continue;
                if (!request.Def.Id.StartsWith("snd_knight_", StringComparison.Ordinal)) continue;
                Assert.Equal(cue.Pos, request.Pos);
                bool fixedPosition = cue.Kind is CueKind.KnightSlam or CueKind.KnightSwell or CueKind.KnightSpike or CueKind.KnightHelmet;
                Assert.Equal(fixedPosition ? default : cue.Source, request.Source);
                sounds.Add(request);
            }
            world.Presentation.Clear();
        }
        return sounds;
    }

    [Fact]
    public void Wake_PlaysStoneSheathAndDrawOnceOnTheirFrames()
    {
        var sounds = Listen(AtGate(), GateKnightBody.Length(KnightMove.Wake));
        Assert.Equal(["snd_knight_stir", "snd_knight_plant", "snd_knight_draw"], sounds.Select(s => s.Def.Id));
        Assert.InRange(Math.Abs(sounds[1].Tick - sounds[0].Tick - GateKnightBody.PlantAt * World.TicksPerSecond), 0f, 2f);
        Assert.InRange(Math.Abs(sounds[2].Tick - sounds[0].Tick - GateKnightBody.DrawAt * World.TicksPerSecond), 0f, 2f);
    }

    /// <summary>기사가 깨어나는 틱에 닫히는 길목은 다른 길목보다 작게 울린다. 기사의 소리는 그대로다.</summary>
    [Fact]
    public void LastGate_ShutsSofterThanTheOthers()
    {
        var world = AtGate();
        var router = new SoundRouter(world.Defs);
        var legs = world.Road!.Legs;
        float Level(int leg)
        {
            foreach (var l in legs) l.ShutTick = -1;
            legs[leg].ShutTick = world.Tick;
            Assert.True(router.TryCue(new CueEvent(world.Tick, CueKind.RoadShut, world.Hero.Pos, null), world, out var request));
            Assert.Equal("snd_road_shut", request.Def.Id);
            return request.Level;
        }
        Assert.Null(legs[^1].Out);
        Assert.Equal(SoundRouter.KnightShut, Level(legs.Count - 1));
        Assert.Equal(1f, Level(0));
    }

    [Theory]
    [InlineData(KnightMove.Rush, 1f, "drag swing")]
    [InlineData(KnightMove.Thrust, 1f, "thrust")]
    [InlineData(KnightMove.Leap, 1.1f, "cleave slam")]
    [InlineData(KnightMove.Triple, 2.7f, "swing swing swing cleave slam")]
    [InlineData(KnightMove.Flips, 3.2f, "cleave slam cleave slam cleave slam")]
    [InlineData(KnightMove.Stomp, 1f, "stomp swing")]
    [InlineData(KnightMove.Sweep, 1.5f, "swing ready lash_light rake")]
    [InlineData(KnightMove.Flail, 1.3f, "ready lash palm")]
    [InlineData(KnightMove.Unhelm, 3.2f, "burst helm emerge")]
    [InlineData(KnightMove.Burrow, 3.2f, "dig swell spike swell_next spike swell_next spike swell_next spike")]
    public void Move_PlaysItsOwnSoundsInOrder(KnightMove move, float seconds, string expected)
    {
        var world = AtGate();
        // 석상이 깨어나는 순간의 활성 행동에 원하는 동작만 지정한다. 무작위 선택과 거리에 의존하지 않는다.
        Listen(world, .1f);
        var knight = world.Enemies.Get(world.Road!.Legs[^1].Folk[0].Id)!;
        Assert.True(knight.Action.Active);
        knight.Action.Stage = (byte)move;
        knight.Action.T = 0f;
        knight.Action.Point = world.Hero.Pos;
        var sounds = Listen(world, seconds);
        Assert.Equal(expected.Split(' ').Select(key => "snd_knight_" + key), sounds.Select(s => s.Def.Id));
    }

    /// <summary>손바닥 덧치기에 맞은 틱의 신음만 물러선다. 다른 타격에 맞은 신음은 그대로다.</summary>
    [Fact]
    public void SlapHurt_StepsBackOnlyOnThatTick()
    {
        var world = AtGate();
        var router = new SoundRouter(world.Defs);
        float Hurt(int tick, string pattern)
        {
            Assert.True(router.TryCue(new CueEvent(tick, CueKind.KnightSlam, world.Hero.Pos, null, Pattern: pattern), world, out _));
            Assert.True(router.TryCue(new CueEvent(tick, CueKind.HeroHurt, world.Hero.Pos, null), world, out var request));
            return request.Level;
        }
        Assert.Equal(SoundRouter.SlapHurt, Hurt(100, nameof(KnightEncore.Slap)));
        Assert.Equal(1f, Hurt(130, nameof(KnightMove.Flail)));
    }

    [Fact]
    public void KnightSamples_LoadOnlyOnForestRoad()
    {
        var defs = RealArtDefs.Defs;
        static bool Knight(string path) => path.StartsWith("own/sound/effects/knight_", StringComparison.Ordinal);
        var all = AudioReach.Files(AudioReach.Sounds(defs, null)).Where(Knight).ToArray();
        Assert.NotEmpty(all);
        Assert.Equal(all, AudioReach.Files(AudioReach.Sounds(defs, defs.Stages.Get("stage_forest"))).Where(Knight));
        Assert.DoesNotContain(AudioReach.Files(AudioReach.Sounds(defs, defs.Stages.Get("stage_cathedral"))), Knight);
    }
}
