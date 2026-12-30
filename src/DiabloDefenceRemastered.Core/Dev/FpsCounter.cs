using System.Diagnostics;

namespace DiabloDefenceRemastered.Core.Dev;

/// <summary>게임 속도와 무관하게 실제 그린 프레임을 센다. 첫 프레임은 측정 시작점이다.</summary>
public sealed class FpsCounter
{
    private long? _start;
    private int _frames;
    private string _label = "FPS --";

    public string Sample(long timestamp)
    {
        if (_start is not { } start)
        {
            _start = timestamp;
            return _label;
        }
        _frames++;
        var seconds = Stopwatch.GetElapsedTime(start, timestamp).TotalSeconds;
        if (seconds < 0.5) return _label;
        _label = $"FPS {_frames / seconds:0}";
        _start = timestamp;
        _frames = 0;
        return _label;
    }
}
