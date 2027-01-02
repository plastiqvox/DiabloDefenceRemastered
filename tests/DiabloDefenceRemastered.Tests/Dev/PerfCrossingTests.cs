using System.Diagnostics;
using DiabloDefenceRemastered.Core.Dev;

namespace DiabloDefenceRemastered.Tests.Dev;

public class PerfCrossingTests
{
    private readonly PerfCrossing _crossing = new();
    private long _now = Stopwatch.Frequency;

    private List<string> Draw(double ms, int frames = 1, bool counts = true)
    {
        var lines = new List<string>();
        for (var i = 0; i < frames; i++)
        {
            _now += (long)(ms * Stopwatch.Frequency / 1000);
            if (_crossing.Frame(_now, counts) is { } line) lines.Add(line);
        }
        return lines;
    }

    [Fact]
    public void LongStall_IsKept_WhereTheRoomRecordDropsIt()
    {
        var room = new PerfMeter(16);
        long now = 0;
        foreach (var ms in Enumerable.Repeat(10, 100).Append(1900).Concat(Enumerable.Repeat(10, 100)))
            room.Frame(now += ms * Stopwatch.Frequency / 1000, null, () => new());
        Assert.Equal(0, room.Room.Hitches);

        Draw(10, 100);
        _crossing.Start("stage_shrine", _now);
        _crossing.Arrive("cathedral_room_a", "instant", _now);
        Draw(1900);
        var line = Assert.Single(Draw(10, 100));
        Assert.Equal("PERF_CROSS from=stage_shrine to=cathedral_room_a load=instant load_ms=0 frames=11 worst_ms=1900.0 worst_at=1.90 hitches=1 after_s=2.0", line);
    }

    [Fact]
    public void LoadingScreenAndFirstTwoSeconds_AreMeasuredOnce()
    {
        Draw(50, 20);                              // 넘어가기 전의 장은 세지 않는다
        _crossing.Start("a", _now);
        Draw(30, 10);
        Draw(40, 2);
        _crossing.Arrive("b", "screen", _now);
        Assert.Empty(Draw(20, 99));
        Assert.Equal("PERF_CROSS from=a to=b load=screen load_ms=380 frames=112 worst_ms=40.0 worst_at=0.34 hitches=2 after_s=2.0", Assert.Single(Draw(20, 1)));
        Assert.Empty(Draw(50, 100));
        Assert.Null(_crossing.Finish());
    }

    [Fact]
    public void Capture_DoesNotChargeImageEncoding()
    {
        Draw(10);
        _crossing.Start("a", _now);
        _crossing.Arrive("b", "none", _now);
        Draw(10, counts: false);
        Draw(700);
        Draw(10, 10);
        Assert.Contains(" frames=11 worst_ms=10.0 ", _crossing.Finish());
    }

    [Fact]
    public void LeavingEarly_KeepsWhatWasMeasured()
    {
        Draw(10);
        _crossing.Start("a", _now);
        Draw(10, 5);
        Assert.Null(_crossing.Finish());           // 들어서지 못했다
        _crossing.Start("a", _now);
        _crossing.Arrive("b", "none", _now);
        Assert.Null(_crossing.Finish());           // 그린 장이 없다
        _crossing.Start("a", _now);
        _crossing.Arrive("b", "none", _now);
        Draw(10, 50);
        Assert.EndsWith(" frames=50 worst_ms=10.0 worst_at=0.01 hitches=0 after_s=0.5", _crossing.Finish());
        _crossing.Arrive("c", "none", _now);       // 시작하지 않은 도착은 재지 않는다
        Assert.Empty(Draw(10, 300));
    }
}
