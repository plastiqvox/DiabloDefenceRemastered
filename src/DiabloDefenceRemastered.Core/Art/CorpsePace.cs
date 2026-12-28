namespace DiabloDefenceRemastered.Core.Art;

/// <summary>
/// 한 번에 죽은 무리가 똑같은 박자로 무너지지 않게, 일반 적의 쓰러지는 뒷부분을 시체마다 조금 빠르거나 느리게 보인다.
/// 맞아 꺾이는 앞부분은 모두 같다. 그림에만 쓰고 판의 규칙에는 쓰지 않는다.
/// </summary>
public static class CorpsePace
{
    /// <summary>모두 같은 빠르기로 보이는 앞부분의 몫과, 그 뒤가 빨라지거나 느려지는 끝.</summary>
    public const float Struck = .3f, Spread = .18f;

    /// <summary>시체마다 정해진 뒷부분의 빠르기(1 = 그대로).</summary>
    public static float Of(uint key) => 1f + Spread * StableHash.ToSigned(StableHash.Of(key, 61u));

    /// <summary>쓰러지는 데 <paramref name="fall"/>초인 그림에서, 죽은 지 <paramref name="elapsed"/>초일 때 보일 시각.</summary>
    public static float At(float elapsed, float fall, float pace)
    {
        float same = fall * Struck;
        return elapsed <= same ? elapsed : same + (elapsed - same) * pace;
    }

    /// <summary>다 쓰러지는 때(초).</summary>
    public static float End(float fall, float pace) => fall * (Struck + (1f - Struck) / pace);
}
