namespace DiabloDefenceRemastered.Core.Art;

/// <summary>불정령 원화의 발 기준과 공격 첫 프레임의 입을 화염탄·광원과 공유한다.</summary>
public static class HydraPose
{
    public const string EffectId = "fx_hydra", BoltId = "pj_hydra_bolt";
    public const float Scale = 1.15f;
    public const float Projection = 0.8660254f;

    public static Vector2 Mouth(Vector2 facing)
    {
        ReadOnlySpan<Vector2> mouths = [new(1, -34), new(-11, -32), new(-12, -33), new(-10, -40),
                                        new(0, -51), new(10, -40), new(12, -33), new(11, -32)];
        return mouths[facing.LengthSquared() > 0f ? FacingMath.ToColumn(facing, 8) : 0] * Scale;
    }

    private static float Smooth(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    public static float Visibility(float age, float left) => Smooth(age / 0.28f) * Smooth(left / 0.35f);
    public static float Flash(float sinceShot) => 1f - Smooth(sinceShot / 0.24f);

    // 입의 화면 좌표에서 시작해 적의 몸 높이로 내려간다. 판정은 원래 지면 궤도를 따른다.
    public static Vector2 BoltOffset(Vector2 velocity, float age) =>
        Vector2.Lerp(Mouth(velocity), new Vector2(0f, -23f * Projection), Smooth(age / 0.4f));
}
