namespace DiabloDefenceRemastered.Core.Audio;

/// <summary>실제 달린 틱에만 숨이 차고, 긴 질주 뒤에는 한 번 숨을 고른다. 판정과 난수에는 관여하지 않는다.</summary>
public sealed class SprintBreathing
{
    private int _effort;
    private int _wait;
    private bool _recover;

    public void Reset()
    {
        _effort = _wait = 0;
        _recover = false;
    }

    public string? Advance(bool running, float staminaRatio)
    {
        if (_wait > 0) _wait--;
        if (!running)
        {
            _effort = Math.Max(0, _effort - 2);
            if (!_recover || _wait > 0) return null;
            _recover = false;
            _wait = 82;
            return UiKeys.BreathLight;
        }

        _effort = Math.Min(240, _effort + 1);
        if (_effort < 36 || _wait > 0) return null;
        // 가장 긴 음원은 60틱 미만이다. 키를 다시 눌러도 이전 날숨을 덮지 않는다.
        var hard = staminaRatio <= 0.45f || _effort >= 210;
        _recover = hard;
        _wait = hard ? 63 : 83;
        return hard ? UiKeys.BreathHard : UiKeys.BreathLight;
    }
}
