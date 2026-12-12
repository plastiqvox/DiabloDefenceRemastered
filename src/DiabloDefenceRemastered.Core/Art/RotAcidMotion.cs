namespace DiabloDefenceRemastered.Core.Art;

/// <summary>로트피스트의 비행과 착탄 연출. 피해 판정은 기존 지면 좌표를 그대로 사용한다.</summary>
public static class RotAcidMotion
{
    public const string GlobId = "pj_rot_glob", PoolId = "fx_poison_pool";
    public const float Projection = 0.8660254f;

    // 직선으로 날아가는 탄의 실제 남은 거리로 높이를 정한다. 부채꼴 다섯 발은 각각 사거리가 다르다.
    public static float Height(float distance, float remaining)
    {
        var range = distance + remaining;
        var t = range > 0f ? Math.Clamp(distance / range, 0f, 1f) : 1f;
        return (1f - t) * (50f + Math.Min(100f, range * 0.56f) * t);
    }

    // 각 웅덩이의 생성 시점에 정한 속도를 유지한다. 가장 느린 경우도 다음 피해 틱 전에 다 퍼진다.
    public static float Spread(float age, float seed)
    {
        var t = Math.Clamp(age / (0.19f + 0.23f * seed), 0f, 1f);
        return 1f - (1f - t) * (1f - t) * (1f - t);
    }
}
