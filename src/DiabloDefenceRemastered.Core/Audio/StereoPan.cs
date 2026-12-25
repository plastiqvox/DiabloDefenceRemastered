namespace DiabloDefenceRemastered.Core.Audio;

/// <summary>
/// 좌우 위치(−1..1) → 두 스피커의 크기. 장치 출력(OpenAL Soft, 스테레오)을 재어 맞춘 값이며 녹화와 합 어림(<see cref="LevelCursor"/>)이 쓴다. 실제 재생은 OpenAL 이 나눈다.
/// </summary>
public static class StereoPan
{
    /// <summary>모노 소리. 가운데면 양쪽 0.707.</summary>
    public static (float Left, float Right) Mono(float pan)
    {
        var (sin, cos) = MathF.SinCos(pan * MathF.PI / 3f);
        var middle = .4641f + .243f * cos;
        return (MathF.Max(0f, middle - .84f * sin), MathF.Max(0f, middle + .84f * sin));
    }

    /// <summary>스테레오 소리의 채널별 배율. 가운데면 그대로.</summary>
    public static (float Left, float Right) Stereo(float pan)
    {
        var p = MathF.Abs(pan);
        var (far, near) = (MathF.Max(0f, 1f - 1.6f * p * p), 1f + .4f * p + 1.6f * p * p);
        return pan >= 0f ? (far, near) : (near, far);
    }
}
