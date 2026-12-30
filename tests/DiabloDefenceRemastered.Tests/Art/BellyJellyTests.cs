using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Art;

/// <summary>모르덴의 배 지도가 온몸 시트와 맞는지, 배가 움직임만큼 흔들렸다가 제 모양으로 돌아오는지.</summary>
public sealed class BellyJellyTests
{
    private static readonly BellyMap Map = BellyMap.Read(File.ReadAllBytes(
        Path.Combine(RealData.RepoRoot(), "src", "DiabloDefenceRemastered", "OwnAssets", BellyMap.File["own/".Length..])));

    private static float Widest(BellyJelly jelly, int column, int frame, float alpha = 1f)
    {
        Span<Vector2> warp = stackalloc Vector2[BellyJelly.Points * BellyJelly.Points];
        jelly.Warp(column, frame, alpha, warp);
        float most = 0f;
        foreach (var w in warp) most = MathF.Max(most, w.Length());
        return most;
    }

    /// <summary>동작 하나를 제 빠르기로 되풀이하며 틱마다 가장 멀리 밀린 거리를 잰다.</summary>
    private static List<float> Play(BellyJelly jelly, MordenBody.Clip clip, int column, int ticks, ref int tick, float speed = 0f, float rate = 1f)
    {
        var widths = new List<float>();
        float length = Map.Step(clip.Start) / World.Dt / rate;
        for (int i = 0; i < ticks; i++)
        {
            int frame = clip.Start + (int)(i / length) % clip.Count;
            jelly.Advance(++tick, frame, column, new Vector2(tick * speed * World.Dt, 0f), 0f, still: false);
            widths.Add(Widest(jelly, column, frame));
        }
        return widths;
    }

    [Fact]
    public void The_map_covers_every_frame_of_the_body_sheet()
    {
        Assert.Equal(MordenBody.Frames, Map.Frames);
        Assert.Equal((CryptSheet.Morden.Width, CryptSheet.Morden.Height), (Map.Width * BellyMap.Cell, Map.Height * BellyMap.Cell));
        for (int frame = 0; frame < Map.Frames; frame++)
        {
            Assert.InRange(Map.Radius(frame), 30f, 70f);
            Assert.InRange(Map.Step(frame), .05f, .11f);
            for (int column = 0; column < 8; column++)
            {
                var c = Map.Centre(column, frame);
                Assert.True(c.X is > 100f and < 404f && c.Y is > 100f and < 400f, $"{frame} {column} {c}");
            }
        }
    }

    /// <summary>앞에서는 배가, 뒤에서는 허리 뒤 살이 움직인다. 머리와 발은 어느 쪽에서도 움직이지 않는다.</summary>
    [Fact]
    public void Only_the_belly_and_the_back_rolls_are_loose()
    {
        for (int column = 0; column < 8; column++)
        {
            float most = 0f;
            for (int y = 0; y < CryptSheet.Morden.Height; y += 6)
                for (int x = 0; x < CryptSheet.Morden.Width; x += 6)
                {
                    float loose = Map.Loose(column, MordenBody.Idle.Start, x, y);
                    most = MathF.Max(most, loose);
                    if (y is < 170 or > 324) Assert.InRange(loose, 0f, .01f);   // 배의 아랫자락은 320 안팎에서 끝난다
                }
            Assert.InRange(most, column is 3 or 4 or 5 ? .3f : .5f, 1f);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(6)]
    public void Walking_shakes_it_and_standing_lets_it_settle(int column)
    {
        var jelly = new BellyJelly(Map);
        int tick = 100;
        Play(jelly, MordenBody.Idle, column, 60, ref tick);
        float idle = Play(jelly, MordenBody.Idle, column, 132, ref tick).Max();
        float walk = Play(jelly, MordenBody.Walk, column, 216, ref tick, speed: 38f).Max();
        // 멈춘 순간의 출렁임이 지나가면 숨 쉴 때의 크기로 돌아온다.
        Play(jelly, MordenBody.Idle, column, 90, ref tick);
        float rest = Play(jelly, MordenBody.Idle, column, 132, ref tick).Max();
        Assert.InRange(walk, idle * 1.8f, 9f);
        Assert.InRange(rest, 0f, idle * 1.5f + .2f);
    }

    /// <summary>아무리 세게 흔들어도 살은 배 반지름의 1/4 보다 멀리 밀리지 않고, 한 틱에 튀지 않는다.</summary>
    [Fact]
    public void Every_move_keeps_the_flesh_within_reach()
    {
        foreach (var clip in new[] { MordenBody.Hammer, MordenBody.Sweep, MordenBody.Crush, MordenBody.Spit, MordenBody.Spray, MordenBody.Dive, MordenBody.Leap, MordenBody.Rupture, MordenBody.Die })
        {
            var jelly = new BellyJelly(Map);
            int tick = 0;
            foreach (var column in (int[])[0, 1, 4, 7])
                foreach (var (width, i) in Play(jelly, clip, column, clip.Count * 4 + 20, ref tick, speed: 300f).Select((w, i) => (w, i)))
                    Assert.True(float.IsFinite(width) && width <= Map.Radius(clip.Start + i / 4 % clip.Count) * .25f + .01f, $"{clip.Start} {column} {i} {width}");
        }
    }

    [Fact]
    public void Frozen_flesh_holds_its_shape()
    {
        var jelly = new BellyJelly(Map);
        int tick = 0;
        Play(jelly, MordenBody.Crush, 1, 70, ref tick);
        int frame = MordenBody.Crush.Start + 17;
        jelly.Advance(++tick, frame, 1, Vector2.Zero, 0f, still: true);
        float held = Widest(jelly, 1, frame, 0f);
        for (int i = 0; i < 60; i++) jelly.Advance(++tick, frame, 1, Vector2.Zero, 0f, still: true);
        Assert.Equal(held, Widest(jelly, 1, frame, .5f), 3);
    }

    /// <summary>늪에 잠겼다 먼 데서 나오거나 방을 다시 시작해도 그 거리만큼 흔들리지 않는다.</summary>
    [Fact]
    public void Appearing_somewhere_else_does_not_shake_it()
    {
        var jelly = new BellyJelly(Map);
        int tick = 0;
        Play(jelly, MordenBody.Idle, 1, 120, ref tick);
        float calm = Widest(jelly, 1, MordenBody.Idle.Start);
        jelly.Advance(++tick, MordenBody.Idle.Start, 1, new Vector2(900f, 400f), 0f, still: false);
        for (int i = 0; i < 8; i++) jelly.Advance(++tick, MordenBody.Idle.Start, 1, new Vector2(900f, 400f), 0f, still: false);
        Assert.InRange(Widest(jelly, 1, MordenBody.Idle.Start), 0f, calm + 1.5f);
        jelly.Advance(3, MordenBody.Idle.Start, 1, Vector2.Zero, 0f, still: false);
        Assert.Equal(0f, Widest(jelly, 1, MordenBody.Idle.Start));
    }

    [Fact]
    public void Shaking_allocates_nothing()
    {
        var jelly = new BellyJelly(Map);
        var warp = new Vector2[BellyJelly.Points * BellyJelly.Points];
        for (int i = 0; i < 20; i++) Run(i);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 20; i < 220; i++) Run(i);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);

        void Run(int i)
        {
            jelly.Advance(i, MordenBody.Walk.Start + i / 4 % MordenBody.Walk.Count, 1, new Vector2(i, 0f), 0f, still: false);
            jelly.Warp(1, MordenBody.Walk.Start, .5f, warp);
        }
    }
}
