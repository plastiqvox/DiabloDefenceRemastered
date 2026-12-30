using DiabloDefenceRemastered.Core.Audio;

namespace DiabloDefenceRemastered.Tests.Audio;

/// <summary>망토 소리는 자락이 휘날리는 순간에 한 번 크게, 고르게 걷고 뛰는 동안은 걸음 뒤에 작게 난다.</summary>
public sealed class CapeRustleTests
{
    private sealed class Wearer
    {
        private CapeRustle _cape;
        private int _tick;
        public int Falls;
        public readonly List<(int Tick, string Key)> Heard = [];

        /// <summary>끝단 빠르기를 <paramref name="ticks"/> 동안 그 값까지 고르게 바꾼다.</summary>
        public float Speed;
        public Wearer To(float speed, int ticks, bool walking = false, bool running = false, int stride = 0)
        {
            float from = Speed;
            for (int i = 1; i <= ticks; i++)
            {
                Speed = from + (speed - from) * i / ticks;
                if (stride > 0 && i % stride == 0) Falls++;
                if (_cape.Advance(Speed, Falls, walking, running) is { } key) Heard.Add((_tick, key));
                _tick++;
            }
            return this;
        }
    }

    [Fact]
    public void StandingInTheWind_IsSilent()
    {
        var wearer = new Wearer { Speed = 20f };
        for (int i = 0; i < 6; i++) wearer.To(62f, 20).To(16f, 25);
        Assert.Empty(wearer.Heard);
    }

    /// <summary>처음 보일 때 이미 휘날리고 있어도(포탈·이어하기) 소리로 시작하지 않는다.</summary>
    [Fact]
    public void FirstSight_IsSilent()
    {
        var wearer = new Wearer { Speed = 230f };
        wearer.To(228f, 2, walking: true).To(30f, 40, walking: true);
        Assert.Empty(wearer.Heard);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SettingOff_SoundsOnceAndThenFollowsTheSteps(bool running)
    {
        var wearer = new Wearer { Speed = 20f };
        wearer.To(20f, 30).To(176f, 4, true, running).To(150f, 3, true, running).To(167f, 4, true, running).To(35f, 40, true, running);
        // 뛰어나가면 크게 쓸고, 걸어 나서면 깃만 비빈다
        Assert.Equal([running ? UiKeys.CapeSweep : UiKeys.CapeBrush], wearer.Heard.Select(h => h.Key));
        Assert.InRange(wearer.Heard[0].Tick, 30, 34);
        int from = 30 + 4 + 3 + 4 + 40;
        wearer.To(45f, 100, true, running, stride: 20);
        var steps = wearer.Heard.Skip(1).ToList();
        Assert.Equal(4, steps.Count);
        Assert.All(steps, s => Assert.Equal(running ? UiKeys.CapeRun : UiKeys.CapeWalk, s.Key));
        // 발소리와 겹치지 않게 조금 뒤에 난다
        Assert.All(steps, s => Assert.Equal(6, (s.Tick - from + 1) % 20));
    }

    /// <summary>돌아서면 크게 쓸고, 바로 닿는 발의 작은 소리는 그 소리에 자리를 내준다.</summary>
    [Fact]
    public void Turning_SweepsOverTheStep()
    {
        var wearer = new Wearer { Speed = 45f };
        wearer.To(45f, 30, true, true).To(236f, 12, true, true, stride: 4).To(60f, 24, true, true, stride: 12);
        var sweep = Assert.Single(wearer.Heard, h => h.Key == UiKeys.CapeSweep);
        Assert.InRange(sweep.Tick, 30, 38);
        Assert.DoesNotContain(wearer.Heard, h => h.Tick > sweep.Tick && h.Tick <= sweep.Tick + 18);
    }

    [Fact]
    public void Stopping_BrushesAgainstTheLegs()
    {
        var wearer = new Wearer { Speed = 55f };
        wearer.To(48f, 40, true, true).To(117f, 15).To(20f, 60);
        Assert.Equal([UiKeys.CapeBrush], wearer.Heard.Select(h => h.Key));
    }

    /// <summary>제자리에서 잇따라 쏘는 동안 자락은 줄곧 흔들린다. 흔들릴 때마다 내지 않는다.</summary>
    [Fact]
    public void RepeatedCasts_DoNotFlutterEveryShot()
    {
        var wearer = new Wearer { Speed = 20f };
        wearer.To(20f, 30).To(175f, 6);
        for (int i = 0; i < 6; i++) wearer.To(110f, 6).To(156f, 3);
        wearer.To(20f, 40);
        Assert.Single(wearer.Heard);
    }

    [Fact]
    public void Advance_AllocatesNothing()
    {
        var cape = new CapeRustle();
        for (int i = 0; i < 50; i++) cape.Advance(i * 37 % 240, i / 7, true, true);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) cape.Advance(i * 37 % 240, i / 7, true, i % 200 < 100);
        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }
}
