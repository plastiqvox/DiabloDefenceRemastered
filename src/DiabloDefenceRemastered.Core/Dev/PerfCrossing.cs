using System.Diagnostics;
using System.Globalization;

namespace DiabloDefenceRemastered.Core.Dev;

/// <summary>
/// 구역을 넘는 동안 그린 장을 따로 잰다. <see cref="PerfRoom"/> 은 1초 넘는 공백과 들어선 직후 반 초를 빼므로 그때의 멈칫이 남지 않는다.
/// 여기서는 로딩 화면까지 모든 장을 보고 긴 공백도 그대로 센다. 로딩 화면 없이 이어진 구역은 미리 읽기를 시작할 때 <see cref="Start"/>, 넘어간 순간 <see cref="Arrive"/> 를 부른다.
/// </summary>
public sealed class PerfCrossing
{
    /// <summary>들어선 뒤에도 이만큼 더 본다(초). 처음 그리는 것들이 늦게 걸린다.</summary>
    public const double Settle = 2;

    private long? _last, _arrived;
    private bool _counted;
    private long _start;
    private string? _from, _to, _load;
    private int _frames, _hitches;
    private double _worst, _worstAt;

    /// <summary>넘어가기 시작했다. 아직 재던 것이 있으면 버리므로 먼저 <see cref="Finish"/> 로 받아 간다.</summary>
    public void Start(string from, long now)
    {
        (_from, _to, _load, _start, _arrived) = (from, null, null, now, null);
        (_frames, _hitches, _worst, _worstAt) = (0, 0, 0, 0);
    }

    /// <summary>새 구역에 들어섰다. <paramref name="load"/> = <c>screen</c>(로딩 화면)·<c>instant</c>(한 장에 모두 읽음)·<c>none</c>(읽을 것이 없음).</summary>
    public void Arrive(string to, string load, long now)
    {
        if (_from is not null) (_to, _load, _arrived) = (to, load, now);
    }

    /// <summary>화면 한 장을 그리기 시작할 때마다. <paramref name="counts"/> 가 거짓이면(캡처) 그 장이 끝날 때까지의 시간을 빼고 잰다.</summary>
    /// <returns>다 쟀으면 남길 줄.</returns>
    public string? Frame(long now, bool counts = true)
    {
        // 넘어가는 일은 두 장 사이의 갱신에서 시작하므로, 시작하기 전 장부터 잰 간격이 그 멈칫이다.
        var ms = _counted && _last is { } last ? Stopwatch.GetElapsedTime(last, now).TotalMilliseconds : 0;
        (_last, _counted) = (now, counts);
        if (_from is null) return null;
        if (ms > 0)
        {
            _frames++;
            if (ms > PerfMeter.HitchMs) _hitches++;
            if (ms > _worst) (_worst, _worstAt) = (ms, Stopwatch.GetElapsedTime(_start, now).TotalSeconds);
        }
        return _arrived is { } arrived && Stopwatch.GetElapsedTime(arrived, now).TotalSeconds >= Settle ? Finish() : null;
    }

    /// <summary>
    /// 재기를 끝낸다. 들어서기 전이거나 잰 장이 없으면 null.
    /// <c>PERF_CROSS from=&lt;id|-&gt; to=&lt;id&gt; load=&lt;screen|instant|none&gt; load_ms=&lt;시작부터 들어설 때까지&gt; frames=&lt;n&gt; worst_ms=&lt;가장 긴 장&gt; worst_at=&lt;그 장이 끝난 때, 시작부터 초&gt; hitches=&lt;33ms 를 넘은 장&gt; after_s=&lt;들어선 뒤 잰 초&gt;</c>
    /// </summary>
    public string? Finish()
    {
        var line = _arrived is { } arrived && _last is { } last && _frames > 0
            ? string.Create(CultureInfo.InvariantCulture,
                $"PERF_CROSS from={_from} to={_to} load={_load} load_ms={Stopwatch.GetElapsedTime(_start, arrived).TotalMilliseconds:0} frames={_frames} " +
                $"worst_ms={_worst:0.0} worst_at={_worstAt:0.00} hitches={_hitches} after_s={Math.Max(0, Stopwatch.GetElapsedTime(arrived, last).TotalSeconds):0.0}")
            : null;
        (_from, _arrived) = (null, null);
        return line;
    }
}
