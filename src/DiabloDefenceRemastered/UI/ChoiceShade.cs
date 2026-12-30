namespace DiabloDefenceRemastered.UI;

/// <summary>
/// 고르는 창 뒤의 어두운 바탕. 창이 닫혀도 바로 걷지 않고 짧게 걷어, 창이 잇따라 뜰 때 그 사이로 전투 화면이 번쩍이지 않게 한다.
/// 시간은 앱 틱이다.
/// </summary>
public sealed class ChoiceShade
{
    /// <summary>어두워지는 틱과 걷히는 틱.</summary>
    public const int Fall = 5, Lift = 16;

    private float _from, _to;
    private long _since;

    public void Cover(long now, float depth) => Turn(now, depth);
    public void Uncover(long now) => Turn(now, 0f);

    private void Turn(long now, float to) => (_from, _to, _since) = (Depth(now), to, now);

    /// <summary>지금 어두운 정도(0..1).</summary>
    public float Depth(long now)
    {
        float t = Math.Clamp((now - _since) / (float)(_to > _from ? Fall : Lift), 0f, 1f);
        // 걷힐 때는 처음에 천천히 걷는다. 바로 이어 뜨는 창과 사이가 벌어지지 않는다
        return _from + (_to - _from) * (_to > _from ? t : t * t);
    }
}
