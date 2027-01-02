using System.Diagnostics;
using DiabloDefenceRemastered.Core.Dev;

namespace DiabloDefenceRemastered.Tests.Dev;

public class PerfMeterTests
{
    private static readonly MachineLoad Idle = new();
    private long _now;
    private double _cpu;

    private bool Draw(PerfMeter meter, double ms, int frames = 1, float? gpu = null, double cores = 0, bool counts = true, float[]? stages = null)
    {
        var dip = false;
        for (var i = 0; i < frames; i++)
        {
            _now += (long)(ms * Stopwatch.Frequency / 1000);
            _cpu += ms / 1000 * cores;
            dip |= meter.Frame(_now, gpu, () => gpu is null ? Idle : new(_cpu, 6144, 12288), counts, stages);
        }
        return dip;
    }

    [Fact]
    public void Lines_ShowRealFrameRateAndLoad_EveryHalfSecond()
    {
        var meter = new PerfMeter(cores: 16);
        Draw(meter, 10, 50, gpu: 7.5f, cores: 1.6);
        Assert.Equal(["FPS --"], meter.Lines);
        Draw(meter, 10, 1, gpu: 7.5f, cores: 1.6);
        Assert.Equal(["FPS 100 · CPU 10%", "GPU 75% · 7.5ms", "VRAM 50% · 6.0/12.0GB"], meter.Lines);
    }

    [Fact]
    public void Lines_ShowDash_WhenTheDriverTellsNothing()
    {
        var meter = new PerfMeter(16);
        Draw(meter, 20, 27);
        Assert.Equal(["FPS 50 · CPU -", "GPU - · -", "VRAM -"], meter.Lines);
    }

    [Fact]
    public void Room_LeavesOutEntry_PausesAndLoading()
    {
        var meter = new PerfMeter(16);
        Draw(meter, 50, 11);                       // 들어선 직후 반 초
        Assert.Equal(0, meter.Room.Frames);
        Draw(meter, 10, 99);
        Draw(meter, 40);
        Draw(meter, 25, 20, counts: false);        // 창이 떠 있는 동안
        Draw(meter, 3000);                         // 로딩
        Draw(meter, 10, 100);
        var room = meter.NextRoom();
        Assert.Equal((200, 1), (room.Frames, room.Hitches));
        Assert.Equal(40, room.WorstMs, 3);
        Assert.Equal(200 / 2.03, room.Fps, 1);
        Assert.Equal("s=2 fps=99 low=99 worst_ms=40 hitches=1 cpu=- gpu_ms=- gpu=- vram_mb=-", room.ToString());
        Assert.Equal(0, meter.Room.Frames);
    }

    [Fact]
    public void Capture_DoesNotChargeImageEncodingToNextFrame()
    {
        var meter = new PerfMeter(16);
        Draw(meter, 10, 151);
        Draw(meter, 15, counts: false);
        Assert.False(Draw(meter, 350));
        Assert.Null(meter.HitchToLogMs);
        Assert.Equal(0, meter.Room.Hitches);
        Draw(meter, 44);
        Assert.Equal(44, meter.HitchToLogMs!.Value, 3);
    }

    [Fact]
    public void Hitch_ReportsOneSlowFrameWithoutDip_AndCountsAllDuringCooldown()
    {
        var meter = new PerfMeter(16);
        Draw(meter, 50, 11);
        Assert.Null(meter.HitchToLogMs);
        Draw(meter, 10, 600);
        Draw(meter, 33);
        Assert.Null(meter.HitchToLogMs);
        Assert.False(Draw(meter, 69));
        Assert.Equal(69, meter.HitchToLogMs!.Value, 3);
        Draw(meter, 48);
        Assert.Null(meter.HitchToLogMs);
        Assert.Equal(2, meter.Room.Hitches);
        Draw(meter, 10, 100);
        Draw(meter, 80, counts: false);
        Assert.Null(meter.HitchToLogMs);
        Draw(meter, 2000);
        Assert.Null(meter.HitchToLogMs);
        Draw(meter, 59);
        Assert.Equal(59, meter.HitchToLogMs!.Value, 3);
        Assert.Equal(3, meter.NextRoom().Hitches);
        Assert.Null(meter.HitchToLogMs);
        Draw(meter, 50, 12);
        Assert.Equal(50, meter.HitchToLogMs!.Value, 3);
    }

    [Fact]
    public void Room_GpuTime_LeavesOutEntry()
    {
        var meter = new PerfMeter(16);
        Draw(meter, 10, 51, gpu: 90);              // 방을 올리는 동안
        Draw(meter, 10, 200, gpu: 6);
        Assert.Contains("gpu_ms=6.0 gpu=60 ", meter.Room.ToString());
    }

    private static float[] Stages(params (DrawStage Stage, float Ms)[] parts)
    {
        var ms = new float[DrawStages.Count];
        foreach (var (stage, value) in parts) ms[(int)stage] = value;
        return ms;
    }

    [Fact]
    public void Stages_AverageTheFramesThatWereRead_AndLeaveOutEntryAndPauses()
    {
        var meter = new PerfMeter(16);
        Assert.Empty(meter.Stages);
        Draw(meter, 10, 51, gpu: 90, stages: Stages((DrawStage.Room, 90)));       // 방을 올리는 동안
        Assert.Null(meter.Room.Stages);
        Draw(meter, 10, 50, gpu: 6, stages: Stages((DrawStage.Room, 2), (DrawStage.Lights, 4)));
        Draw(meter, 10, 50);                                                      // 아직 돌아오지 않은 장
        Draw(meter, 10, 50, gpu: 9, counts: false, stages: Stages((DrawStage.Hud, 9)));
        Assert.Equal("빛=4.00 방=2.00", meter.Room.Stages);
        Draw(meter, 10, 101, gpu: 3, stages: Stages((DrawStage.Ao, 3)));
        Assert.Equal(3, meter.Stages[(int)DrawStage.Ao], 3);
        Assert.Equal(0, meter.Stages[(int)DrawStage.Hud], 3);
    }

    [Fact]
    public void StageNames_CoverEveryStage_AndReadAsOneWord()
    {
        Assert.Equal(Enum.GetValues<DrawStage>().Length, DrawStages.Count);
        var names = Enum.GetValues<DrawStage>().Select(DrawStages.Name).ToList();
        Assert.Equal(names.Count, names.Distinct().Count());
        Assert.All(names, name => Assert.DoesNotContain(name, c => char.IsWhiteSpace(c) || c is '=' or ':' or ','));
    }

    [Fact]
    public void StageFormat_ListsTheSlowestFirst()
    {
        var ms = Stages((DrawStage.Hud, .2f), (DrawStage.Fog, 1.25f), (DrawStage.Ao, .05f), (DrawStage.Lights, 3));
        Assert.Equal("빛=3.00 안개=1.25 HUD=0.20 주변광가림=0.05", DrawStages.Format(ms));
        Assert.Equal("빛:3.00,안개:1.25", DrawStages.Format(ms, 2, .1f, ":", ","));
        Assert.Equal("-", DrawStages.Format(Stages()));
    }

    [Fact]
    public void Low_IsTheSlowestHundredth()
    {
        var meter = new PerfMeter(16);
        Draw(meter, 100, 6);
        Draw(meter, 10, 980);
        Draw(meter, 25, 20);
        Assert.Equal(40, meter.Room.Low, 0);
    }

    [Fact]
    public void Dip_IsReportedOnce_WhenFarBelowTheRoomAverage()
    {
        var meter = new PerfMeter(16);
        Assert.False(Draw(meter, 10, 700));
        Assert.True(Draw(meter, 30, 34));
        Assert.Equal(33, meter.Room.LastFps, 0);
        Assert.False(Draw(meter, 30, 34));         // 이어지는 동안 거듭 적지 않는다
        var fast = new PerfMeter(16);
        Draw(fast, 7, 1000);
        Assert.False(Draw(fast, 14, 70));          // 60 을 넘으면 느려진 것이 아니다
    }
}
