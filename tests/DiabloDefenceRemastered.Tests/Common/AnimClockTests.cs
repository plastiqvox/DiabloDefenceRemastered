namespace DiabloDefenceRemastered.Tests.Common;

public class AnimClockTests
{
    private const float Dt = 1f / 60f;

    /// <summary>이벤트 프레임이 몇 번, 몇 번째 진행에서 났는지.</summary>
    private static (int Events, int FirstEventStep, int FinishedStep) Run(ref AnimClock clock, float frameTime, int frames, int eventFrame1, int maxSteps)
    {
        int events = 0, first = -1, finished = -1;
        for (var step = 0; step < maxSteps; step++)
        {
            var r = clock.Advance(Dt, frameTime, frames, eventFrame1);
            if ((r & AnimStep.EventFrame) != 0) { events++; if (first < 0) first = step; }
            if ((r & AnimStep.Finished) != 0 && finished < 0) finished = step;
        }
        return (events, first, finished);
    }

    [Fact]
    public void EventFrame_FiresOnce_WhenEnteringThatFrame()
    {
        var clock = new AnimClock();
        clock.Play(ClipKind.Attack, loop: false);
        // 프레임 0.06s × 12, 7번째 프레임(데이터 값 7 그대로) 시작 = 0.36s → 22번째 진행(시간 0.3667)에서 넘음
        var (events, first, finished) = Run(ref clock, 0.06f, 12, 7, 120);
        Assert.Equal(1, events);
        Assert.Equal(21, first);
        Assert.True(finished > first);
        Assert.True(clock.Done);
        Assert.Equal(11, clock.Frame(0.06f, 12));
    }

    [Fact]
    public void PlayRate_MakesEventEarlier()
    {
        var slow = new AnimClock();
        slow.Play(ClipKind.Attack, loop: false, rate: 1f);
        var fast = new AnimClock();
        fast.Play(ClipKind.Attack, loop: false, rate: 2f);
        var a = Run(ref slow, 0.06f, 12, 7, 120);
        var b = Run(ref fast, 0.06f, 12, 7, 120);
        Assert.Equal(1, b.Events);
        Assert.True(b.FirstEventStep < a.FirstEventStep);
    }

    [Fact]
    public void Loop_FiresEveryCycle()
    {
        var clock = new AnimClock();
        clock.Play(ClipKind.Walk, loop: true);
        // 길이 0.06 × 8 = 0.48s, 120틱 = 2s → 4바퀴 남짓
        var (events, _, finished) = Run(ref clock, 0.06f, 8, 4, 120);
        Assert.Equal(4, events);
        Assert.Equal(-1, finished);
        Assert.False(clock.Done);
    }

    [Fact]
    public void EventFrameOne_FiresOnFirstAdvance()
    {
        var clock = new AnimClock();
        clock.Play(ClipKind.Special, loop: false);
        var (events, first, _) = Run(ref clock, 0.06f, 8, 1, 60);
        Assert.Equal(1, events);
        Assert.Equal(0, first);
    }

    [Theory]
    [InlineData(0)]   // 없음
    [InlineData(9)]   // 프레임 수(8) 밖
    public void EventFrameOutOfRange_NeverFires(int eventFrame1)
    {
        var clock = new AnimClock();
        clock.Play(ClipKind.Special, loop: false);
        var (events, _, finished) = Run(ref clock, 0.06f, 8, eventFrame1, 60);
        Assert.Equal(0, events);
        Assert.True(finished >= 0);
    }

    [Fact]
    public void Continue_KeepsTime_ForSameClip()
    {
        var clock = new AnimClock();
        clock.Play(ClipKind.Walk, loop: true);
        clock.Advance(0.1f, 0.06f, 8);
        var t = clock.Time;
        clock.Continue(ClipKind.Walk, loop: true, rate: 1.5f);
        Assert.Equal(t, clock.Time);
        Assert.Equal(1.5f, clock.Rate);
        clock.Continue(ClipKind.Attack, loop: false);
        Assert.Equal(0f, clock.Time);
        Assert.Equal(ClipKind.Attack, clock.Clip);
    }
}

public class CameraMathTests
{
    private static readonly Vector2 Map = new(1536, 1024);
    private static readonly Vector2 View = new(960, 540);

    [Theory]
    [InlineData(false, 2.1f)]
    [InlineData(true, 1.25f)]
    public void BossFocus_ReturnsToHeroAndLimitsPan(bool phase, float duration)
    {
        var hero = new Vector2(700, 500);
        var boss = new Vector2(1800, 0);
        Vector2 Focus(float age) => CameraMath.BossFocus(hero, boss, View, age, phase);
        Assert.Equal(hero, Focus(0));
        Assert.Equal(hero, Focus(duration));
        Assert.Equal(hero, Focus(duration + 1));
        var peak = Focus(duration * 0.4f);
        Assert.InRange(peak.X, hero.X + 1, hero.X + View.X / 4);
        Assert.InRange(peak.Y, hero.Y - View.Y / 4, hero.Y - 1);
        Assert.True(Focus(duration * 0.1f).X < peak.X);
        Assert.True(Focus(duration * 0.8f).X < peak.X);
    }

    [Fact]
    public void BossFocus_PhaseStartsAtInterruptedPan()
    {
        var hero = new Vector2(700, 500);
        var boss = new Vector2(450, 250);
        var arrival = CameraMath.BossFocus(hero, boss, View, 1, false);
        Assert.Equal(arrival, CameraMath.BossFocus(hero, boss, View, 0, true, arrival - hero));
        Assert.Equal(hero, CameraMath.BossFocus(hero, boss, View, 1.25f, true, arrival - hero));
    }

    [Fact]
    public void BossSight_MovesOnlyAsFarAsTheBodyIsHidden()
    {
        var view = CameraMath.ViewRect(new Vector2(700, 500), Map, View);
        RectF Body(float x, float y) => new(x - 40, y - 120, x + 40, y + 8);
        Assert.Equal(Vector2.Zero, CameraMath.BossSight(view, Body(700, 480)));
        // 머리가 보스 막대 뒤로 넘어가면 위로, 발이 주문 칸 뒤로 넘어가면 아래로
        var up = CameraMath.BossSight(view, Body(700, view.Y0 + 150));
        Assert.Equal(0f, up.X);
        Assert.InRange(up.Y, -40f, -20f);
        Assert.InRange(CameraMath.BossSight(view, Body(700, view.Y1 - 60)).Y, 20f, 60f);
        Assert.InRange(CameraMath.BossSight(view, Body(view.X1 - 20, 480)).X, 30f, 60f);
        // 아주 멀면 한도까지만
        Assert.Equal(new Vector2(-CameraMath.BossSightLimit.X, -CameraMath.BossSightLimit.Y), CameraMath.BossSight(view, Body(-500, -500)));
        // 공격하는 동안에는 더 멀리 보되, 주인공은 화면의 1/4 안쪽에 남는다. 이미 보이는 보스는 어느 쪽이든 그대로다
        Assert.Equal(-CameraMath.BossAttackLimit, CameraMath.BossSight(view, Body(-500, -500), attacking: true));
        Assert.Equal(Vector2.Zero, CameraMath.BossSight(view, Body(700, 480), attacking: true));
        Assert.True(View.X / 2 - CameraMath.BossAttackLimit.X >= View.X / 4 && View.Y / 2 - CameraMath.BossAttackLimit.Y >= View.Y / 4);
    }

    [Fact]
    public void BossTurn_LooksBetweenBothAndKeepsTheHeroNearTheMiddle()
    {
        var view = new RectF(0, 0, 960, 540);
        var near = CameraMath.BossTurn(view, new RectF(560, 170, 600, 270));
        Assert.Equal(60f, near.X, 2);
        Assert.Equal(-30f, near.Y, 2);
        var far = CameraMath.BossTurn(view, new RectF(-900, 900, -800, 1000));
        Assert.Equal(-230.4f, far.X, 2);
        Assert.Equal(129.6f, far.Y, 2);
    }

    [Fact]
    public void BossGaze_GlidesToTheGoalAndBack()
    {
        var gaze = new BossGaze();
        var goal = new Vector2(0, -80);
        gaze.Step(goal, 5f);
        Assert.Equal(Vector2.Zero, gaze.Offset);                          // 첫 화면에서는 움직이지 않는다
        float t = 5f, last = 0f, fastest = 0f;
        for (int i = 0; i < 120; i++)
        {
            float y = gaze.Step(goal, t += 1 / 60f).Y;
            Assert.InRange(y, -80.01f, last + 1e-3f);                     // 지나치거나 되돌아오지 않는다
            fastest = MathF.Max(fastest, last - y);
            last = y;
        }
        Assert.InRange(last, -80.01f, -79f);
        Assert.InRange(fastest, .5f, 4.7f);
        Assert.Equal(gaze.Offset, gaze.Step(goal, t));                    // 판이 멈추면 시선도 멈춘다
        Assert.InRange(gaze.Step(goal, t - .9f / 60f).Y, -80.01f, last);  // 보간 값이 한 틱 안에서 되돌아가도 튀지 않는다
        for (int i = 0; i < 240; i++) gaze.Step(Vector2.Zero, t += 1 / 60f);
        Assert.Equal(Vector2.Zero, gaze.Offset);
        gaze.Step(goal, 0f);
        Assert.Equal(Vector2.Zero, gaze.Offset);
    }

    [Fact]
    public void Centered_WhenFarFromEdges()
    {
        var r = CameraMath.ViewRect(new Vector2(775, 495), Map, View);
        Assert.Equal(new Vector2(775, 495), r.Center);
        Assert.Equal(960f, r.Width);
    }

    [Fact]
    public void Clamped_AtMapEdges()
    {
        var tl = CameraMath.ViewRect(new Vector2(10, 10), Map, View);
        Assert.Equal(0f, tl.X0);
        Assert.Equal(0f, tl.Y0);
        var br = CameraMath.ViewRect(new Vector2(1530, 1020), Map, View);
        Assert.Equal(1536f, br.X1);
        Assert.Equal(1024f, br.Y1);
    }

    [Fact]
    public void SmallMap_IsCentered()
    {
        var r = CameraMath.ViewRect(new Vector2(0, 0), new Vector2(480, 270), View);
        Assert.Equal(new Vector2(240, 135), r.Center);
    }
}
