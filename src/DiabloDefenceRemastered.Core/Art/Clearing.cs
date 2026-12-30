namespace DiabloDefenceRemastered.Core.Art;

/// <summary>
/// 몸을 알아볼 수 있게 겹친 불과 연기를 걷는 타원(월드 px). 몸의 윤곽을 따라 자르면 검은 구멍이나 테두리로 보이므로 둘레까지 부드럽게 옅어진다.
/// 셰이더(<c>VolumeFire.fx</c>·<c>Meteor.fx</c>·<c>RimLight.fx</c>)의 <c>Clear</c> 와 같은 식이다.
/// </summary>
public readonly record struct Clearing(Vector2 Center, Vector2 Reach, float Amount)
{
    /// <summary>주인공의 머리와 어깨에서 걷는 몫. 불길 속에 서 있다는 것은 보여야 하므로 반쯤 남긴다.</summary>
    public const float HeroAmount = .58f;
    /// <summary>앞을 막아선 적 너머로 비치는 주인공의 짙기.</summary>
    public const float HeroThrough = .5f;
    /// <summary>보스가 쓰러진 자리를 걷기 시작해서 다 걷기까지, 다시 덮여도 되는 시각(초). 죽인 한 방의 섬광은 남긴다.</summary>
    public const float FallStart = .06f, FallClear = .30f, FallKeep = 2.6f, FallEnd = 3.4f;
    /// <summary>쓰러진 자리에 겹친 다른 피해 숫자가 사라지는 시간(틱), 전리품 이름표가 뜨기 시작하는 시각과 다 뜨기까지(초).</summary>
    public const float NumberTicks = 8f, LabelStart = 1.5f, LabelFade = .5f;

    public static Clearing Hero(Vector2 foot, bool alive) => new(foot - new Vector2(0f, 55f), new Vector2(46f, 40f), alive ? HeroAmount : 0f);

    /// <summary>적이 주인공의 앞(화면 아래)에 서서 몸을 가릴 만큼 가까운지.</summary>
    public static bool Veils(Vector2 hero, Vector2 enemy) => MathF.Abs(enemy.X - hero.X) < 90f && enemy.Y > hero.Y && enemy.Y - hero.Y < 150f;

    /// <param name="height">쓰러지기 전 몸 높이(월드 px, 크기 배율 포함).</param>
    /// <param name="age">쓰러진 뒤(초).</param>
    public static Clearing Fallen(Vector2 foot, float height, float age) =>
        new(foot - new Vector2(0f, height * .30f), new Vector2(height * .95f, height * .72f),
            age < 0f ? 0f : .92f * Smooth((age - FallStart) / (FallClear - FallStart)) * (1f - Smooth((age - FallKeep) / (FallEnd - FallKeep))));

    /// <summary>보스가 무거운 한 방에 밀리는 동안 몸을 덮은 불을 반쯤 걷는다. 터지는 첫 순간은 그대로 둔다.</summary>
    /// <param name="height">몸 높이(월드 px, 크기 배율 포함).</param>
    /// <param name="age">맞은 뒤(초).</param>
    public static Clearing Struck(Vector2 foot, float height, float age) =>
        new(foot - new Vector2(0f, height * .55f), new Vector2(height * .78f, height * .74f),
            age is < 0f or > StruckEnd ? 0f : .62f * Smooth((age - .04f) / .07f) * (1f - Smooth((age - .34f) / (StruckEnd - .34f))));
    public const float StruckEnd = .62f;

    /// <summary>그 자리의 불과 연기를 남길 몫(1 = 그대로).</summary>
    public float Keep(Vector2 at)
    {
        if (Amount <= 0f) return 1f;
        return 1f - Amount * (1f - Smooth((((at - Center) / Reach).Length() - .375f) / .625f));
    }

    public bool Holds(Vector2 at) => ((at - Center) / Reach).LengthSquared() < 1f;

    /// <summary>쓰러지는 자리에 겹친 다른 적의 피해 숫자. 보스를 끝낸 숫자는 그대로 둔다.</summary>
    public static float NumberAlpha(float ticks) => ticks < 0f ? 1f : Math.Clamp(1f - ticks / NumberTicks, 0f, 1f);

    /// <summary>쓰러진 자리에 떨어진 전리품의 이름표.</summary>
    public static float LabelAlpha(float age) => age < 0f ? 1f : Smooth((age - LabelStart) / LabelFade);

    private static float Smooth(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t * t * (3f - 2f * t);
    }
}
