namespace DiabloDefenceRemastered.Core.Art;

/// <summary>
/// 불타는 해골이 터지기 전 0.6초의 몸. 달려오는 자세와 점화 원화의 윤곽이 비슷하므로 몸 전체를 눌렀다 펴 구분한다.
/// 웅크리는 동안 불빛이 가슴으로 빨려 들어 뼈가 검게 드러나고, 몸을 펴며 속에서부터 하얗게 달아오른다. 발은 움직이지 않는다.
/// </summary>
public static class IgnitionPose
{
    /// <summary>가장 낮게 웅크리는 때와 다시 다 펴진 때(점화 진행 0~1).</summary>
    public const float Low = .3f, Tall = .74f;

    /// <summary>발을 기준으로 한 몸의 가로·세로 배율.</summary>
    public static (float Wide, float High) Shape(float t)
    {
        float down = Smooth(t / Low) * (1f - Smooth((t - Low) / (Tall - Low)));
        float up = Smooth((t - Low) / (Tall - Low)), swell = Smooth((t - Tall) / (1f - Tall));
        return (1f + .13f * down - .05f * up + .16f * swell, 1f - .23f * down + .09f * up + .05f * swell);
    }

    /// <summary>몸이 그을린 정도(0~1). 웅크릴 때 가장 어둡고 다 펴지면 사라진다.</summary>
    public static float Char(float t) => Smooth(t / (.7f * Low)) * (1f - Smooth((t - Low - .06f) / .42f));

    /// <summary>뼈 전체가 달아오른 정도(0~1). 터지기 직전에만 뼈를 덮는다.</summary>
    public static float Heat(float t) { float k = Smooth((t - .46f) / .54f); return k * k; }

    /// <summary>좌우 떨림(px). 몸을 펴기 시작한 뒤 점점 커진다. 두 틱마다 방향을 바꾼다.</summary>
    public static float Shake(float t, int tick) => 2.6f * Smooth((t - Low) / (1f - Low)) * ((tick & 2) == 0 ? 1f : -1f);

    private static float Smooth(float x) { x = Math.Clamp(x, 0f, 1f); return x * x * (3f - 2f * x); }
}
