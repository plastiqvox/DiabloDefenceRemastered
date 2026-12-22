using DiabloDefenceRemastered.Core.Audio;
using DiabloDefenceRemastered.Core.Defs;

namespace DiabloDefenceRemastered.Tests.Audio;

/// <summary>재생 중인 소리의 자리(<c>SoundFollow</c>·<c>HazardLoops.Pan</c>)와 방 울림, 박힌 '딱' 소리 누르기.</summary>
public class SoundPlaceTests
{
    private static readonly GameDefs D = AudioTestDefs.Defs();

    private sealed class PlaceSink : ISoundSink
    {
        public List<SoundPlay> Plays { get; } = [];
        public Dictionary<int, (float Volume, float Pan, float Send)> Places { get; } = [];
        public Dictionary<string, float> LoopPans { get; } = [];
        public void Play(in SoundPlay play) => Plays.Add(play);
        public void Place(int id, float volume, float pan, float send) => Places[id] = (volume, pan, send);
        public void StartLoop(SoundDef sound) { }
        public void StopLoop(SoundDef sound) { }
        public void SetLoopPan(SoundDef sound, float pan) => LoopPans[sound.Id] = pan;
    }

    private static (SoundPipeline Pipeline, PlaceSink Sink, TestWorld World) New()
    {
        var rules = AudioTestDefs.Rules();
        rules = rules with { Categories = [.. rules.Categories.Select(c => c.Id is "monster" or "hero" ? c with { Send = .5f } : c)] };
        var sink = new PlaceSink();
        var tw = new TestWorldBuilder().WithDefs(D).WithPresentation().Build();
        tw.World.ViewRect = new RectF(tw.Hero.Pos.X - 480f, tw.Hero.Pos.Y - 270f, tw.Hero.Pos.X + 480f, tw.Hero.Pos.Y + 270f);
        return (new SoundPipeline(D, rules, new AudioTestDefs.FakeDurations(2.0), 1, false, sink), sink, tw);
    }

    private static SoundPlay Growl(SoundPipeline pipeline, PlaceSink sink, World world, Vector2 pos, EntityId source, long now = 0)
    {
        pipeline.Mixer.Request(new SoundRequest(D.Sounds.Get("snd_t_attack"), (int)now, pos, Source: source));
        pipeline.Consume(world.Presentation, world, now);
        return sink.Plays[^1];
    }

    [Fact]
    public void Follow_MovingEnemy_ShiftsPanVolumeAndSend_Smoothly()
    {
        var (pipeline, sink, tw) = New();
        var enemy = tw.AddEnemy(tw.Hero.Pos + new Vector2(-60f, 0f));
        var play = Growl(pipeline, sink, tw.World, enemy.Pos, enemy.Id);
        Assert.True(play.Id > 0 && play.Pan < 0f && play.Send > 0f);

        var last = play.Pan;
        for (var t = 1; t <= 80; t++)
        {
            enemy.Pos += new Vector2(4f, 0f);
            pipeline.Consume(tw.World.Presentation, tw.World, t);
            var pan = sink.Places[play.Id].Pan;
            Assert.InRange(pan - last, 0f, .02f);   // 한 틱에 튀지 않는다
            last = pan;
        }
        var (volume, right, send) = sink.Places[play.Id];
        Assert.True(right > .1f, $"{right}");   // 왼쪽에서 오른쪽으로 건너갔다
        Assert.True(volume < play.Volume);      // 60px → 260px 로 멀어졌다
        Assert.True(send > play.Send);          // 멀수록 울림이 더 남는다
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Follow_DeathOrTeleport_LeavesSoundWhereItWas(bool dies)
    {
        var (pipeline, sink, tw) = New();
        var enemy = tw.AddEnemy(tw.Hero.Pos + new Vector2(-200f, 0f));
        var play = Growl(pipeline, sink, tw.World, enemy.Pos, enemy.Id);
        if (dies) enemy.Dead = true;
        for (var t = 1; t <= 40; t++)
        {
            enemy.Pos += dies ? new Vector2(4f, 0f) : t == 1 ? new Vector2(400f, 0f) : Vector2.Zero;
            pipeline.Consume(tw.World.Presentation, tw.World, t);
        }
        Assert.False(sink.Places.ContainsKey(play.Id));
    }

    [Fact]
    public void Follow_HeroSoundStaysWithHero_FarOffspringStaysPut()
    {
        var (pipeline, sink, tw) = New();
        var enemy = tw.AddEnemy(tw.Hero.Pos + new Vector2(-150f, 0f));
        pipeline.Mixer.Request(new SoundRequest(D.Sounds.Get("snd_hurt"), 0, tw.Hero.Pos, Source: EntityId.Hero));
        // 적 몸에서 떨어진 자리에서 난 소리(던진 것·촉수 끝)는 적을 따라가지 않는다
        var thrown = Growl(pipeline, sink, tw.World, enemy.Pos + new Vector2(120f, 0f), enemy.Id);
        var hurt = sink.Plays.Single(p => p.Def.Id == "snd_hurt");
        for (var t = 1; t <= 60; t++)
        {
            enemy.Pos += new Vector2(3f, 0f);
            pipeline.Consume(tw.World.Presentation, tw.World, t);
        }
        Assert.False(sink.Places.ContainsKey(thrown.Id));
        Assert.False(sink.Places.ContainsKey(hurt.Id));

        // 화면이 그대로인데 주인공만 오른쪽으로 가면 주인공 소리도 오른쪽으로 간다
        for (var t = 61; t <= 100; t++)
        {
            tw.PlaceHero(tw.Hero.Pos + new Vector2(4f, 0f));
            pipeline.Consume(tw.World.Presentation, tw.World, t);
        }
        Assert.True(sink.Places[hurt.Id].Pan > .1f);
        Assert.Equal(hurt.Volume, sink.Places[hurt.Id].Volume, 4);
    }

    [Fact]
    public void Follow_StopsAtEndAndOnNewWorld()
    {
        var (pipeline, sink, tw) = New();
        var enemy = tw.AddEnemy(tw.Hero.Pos + new Vector2(-100f, 0f));
        var first = Growl(pipeline, sink, tw.World, enemy.Pos, enemy.Id);
        for (var t = first.EndTick; t < first.EndTick + 20; t++)
        {
            enemy.Pos += new Vector2(5f, 0f);
            pipeline.Consume(tw.World.Presentation, tw.World, t);
        }
        Assert.Empty(sink.Places);

        var second = Growl(pipeline, sink, tw.World, enemy.Pos, enemy.Id, 500);
        pipeline.Attach();
        for (var t = 501; t < 520; t++)
        {
            enemy.Pos += new Vector2(5f, 0f);
            pipeline.Consume(tw.World.Presentation, tw.World, t);
        }
        Assert.False(sink.Places.ContainsKey(second.Id));
    }

    [Fact]
    public void Loop_PansTowardLoudestPool()
    {
        var (_, _, tw) = New();
        var loops = new HazardLoops(new SoundRouter(D));
        void Pool(float x, float radius = 10f)
        {
            var h = tw.World.Hazards.Add();
            h.Effect = D.Effects.Get(AudioTestDefs.PoolId);
            h.Duration = h.TimeLeft = 5f;
            h.Pos = tw.Hero.Pos + new Vector2(x, 0f);
            h.Radius = radius;
        }
        Pool(240f);
        loops.Update(tw.World, [], []);
        Assert.Equal(.25f, loops.Pan("snd_loop"), 3);   // 화면 반의 절반 × 0.5
        Pool(-240f);
        loops.Update(tw.World, [], []);
        Assert.InRange(loops.Pan("snd_loop"), .15f, .249f);   // 새 장판이 생겨도 이어서 옮긴다
        for (var t = 0; t < 60; t++) loops.Update(tw.World, [], []);
        Assert.Equal(0f, loops.Pan("snd_loop"), 2);
    }

    [Fact]
    public void Reverb_AlertsStayDry_FarSoundsKeepMoreRoom()
    {
        var (pipeline, sink, tw) = New();
        pipeline.Mixer.Request(new SoundRequest(D.Sounds.Get("snd_t_special") with { Alert = true }, 0, tw.Hero.Pos + new Vector2(50f, 0f)));
        pipeline.Consume(tw.World.Presentation, tw.World, 0);
        Assert.Equal(0f, sink.Plays[^1].Send);
        Assert.Equal(.5f, RoomAcoustics.Send(.5f, 1f));
        // 직접음은 0.32 로 줄지만 울림은 0.57 만큼 남는다
        Assert.Equal(.5f * MathF.Sqrt(.32f), .32f * RoomAcoustics.Send(.5f, .32f), 3);
        Assert.Equal(1f, RoomAcoustics.Send(.9f, .1f));
        var rules = new ReverbDef();
        Assert.Equal(rules.Decay, RoomAcoustics.Decay(rules, 2048f));
        Assert.Equal(rules.Decay * 1.25f, RoomAcoustics.Decay(rules, 2560f), 4);
    }

    [Fact]
    public void ReverbTail_StartsLate_DiesAway_StaysQuiet()
    {
        const int Rate = 48000;
        var send = new float[2 * Rate];
        var noise = new Random(1);
        for (var i = 0; i < Rate / 5; i++) send[i] = (float)(noise.NextDouble() - .5);
        var stereo = new float[2 * send.Length];
        ReverbTail.Add(send, stereo, Rate, new ReverbDef { Level = .3f, Decay = 1.4f, HighDecay = .6f }, _ => 1.4f);
        float Rms(float from, float to)
        {
            double sum = 0;
            int a = (int)(from * Rate) * 2, b = (int)(to * Rate) * 2;
            for (var i = a; i < b; i++) sum += stereo[i] * stereo[i];
            return MathF.Sqrt((float)(sum / (b - a)));
        }
        Assert.Equal(0f, Rms(0f, ReverbTail.Delay));
        var early = Rms(.22f, .32f);
        Assert.InRange(early, .01f, .1f);   // 원음(약 0.29)보다 훨씬 작다
        // 1초에 약 43dB(1.4초에 60dB)
        var fall = 20f * MathF.Log10(early / Rms(1.22f, 1.32f));
        Assert.InRange(fall, 36f, 58f);

        var quiet = new float[stereo.Length];
        ReverbTail.Add(send, quiet, Rate, new ReverbDef { Level = 0f }, _ => 1.4f);
        Assert.All(quiet, v => Assert.Equal(0f, v));
    }

    [Fact]
    public void StereoPan_CenterAndSides()
    {
        var (l, r) = StereoPan.Mono(0f);
        Assert.Equal(MathF.Sqrt(.5f), l, 4);
        Assert.Equal(l, r);
        Assert.Equal((1f, 1f), StereoPan.Stereo(0f));
        var (left, right) = StereoPan.Mono(.5f);
        Assert.True(right > r && left < l && left > 0f);
        Assert.Equal((right, left), StereoPan.Mono(-.5f));
        Assert.Equal(StereoPan.Stereo(.5f).Left, StereoPan.Stereo(-.5f).Right);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void ClickSoftener_RemovesTicks_KeepsBody(int channels)
    {
        const int Rate = 22050;
        var clean = new short[Rate / 2 * channels];
        var noise = new Random(3);
        for (var i = 0; i < clean.Length / channels; i++)
            for (var c = 0; c < channels; c++)
                clean[i * channels + c] = (short)(4000 * Math.Sin(i * Math.Tau * 180 / Rate) + 200 * (noise.NextDouble() - .5));
        var ticked = (short[])clean.Clone();
        for (var k = 1; k <= 4; k++)
            for (var i = 0; i < 6; i++) ticked[(k * 2000 + i) * channels] += (short)(i % 2 == 0 ? 6000 : -6000);

        ClickSoftener.Apply(ticked, Rate, channels);
        var worst = 0;
        double before = 0, after = 0;
        for (var i = 0; i < clean.Length; i++)
        {
            worst = Math.Max(worst, Math.Abs(ticked[i] - clean[i]));
            before += (double)clean[i] * clean[i];
            after += (double)ticked[i] * ticked[i];
        }
        Assert.InRange(worst, 0, 1500);   // 6000 짜리 '딱' 이 넷 모두 눌렸다
        Assert.InRange(10 * Math.Log10(after / before), -.2, .2);

        var kept = (short[])clean.Clone();
        ClickSoftener.Apply(kept, Rate, channels);
        Assert.InRange(kept.Zip(clean, (a, b) => Math.Abs(a - b)).Max(), 0, 100);   // 튀는 데가 없으면 거의 그대로
    }
}
