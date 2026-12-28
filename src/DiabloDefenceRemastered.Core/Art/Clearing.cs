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

    public static Clearing Hero(Vector2 foot, bool alive) => new(foot - new Vector2(0f, 55f), new Vector2(46f, 40f), alive ? HeroAmount : 0f);

    /// <summary>적이 주인공의 앞(화면 아래)에 서서 몸을 가릴 만큼 가까운지.</summary>
    public static bool Veils(Vector2 hero, Vector2 enemy) => MathF.Abs(enemy.X - hero.X) < 90f && enemy.Y > hero.Y && enemy.Y - hero.Y < 150f;

    /// <summary>그 자리의 불과 연기를 남길 몫(1 = 그대로).</summary>
    public float Keep(Vector2 at)
    {
        if (Amount <= 0f) return 1f;
        return 1f - Amount * (1f - Smooth((((at - Center) / Reach).Length() - .375f) / .625f));
    }

    private static float Smooth(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t * t * (3f - 2f * t);
    }
}
