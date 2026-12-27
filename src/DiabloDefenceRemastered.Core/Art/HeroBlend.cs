namespace DiabloDefenceRemastered.Core.Art;

/// <summary>
/// 실시간 3D 주인공이 자세를 갈아탈 때의 규칙. 스프라이트는 사이 그림(<see cref="HeroResponse"/>의 거두기·일어서기)을 따로 두었지만,
/// 3D 몸은 지금 자세에서 다음 자세로 뼈를 이어 가므로(<see cref="HeroMesh.Follow"/>) 그 대신 걷기·달리기의 시계를 그대로 보인다. 그래야 이어진 뒤에 발이 바뀌지 않는다.
/// 여기서는 보일 자세와 이어 가는 시간만 고른다. 판의 시계와 판정은 바꾸지 않는다.
/// </summary>
public static class HeroBlend
{
    /// <summary>쏘는 자세로 먼저 넘어가는 시간(초). 주문이 나가는 순간에는 지팡이가 이미 다 나가 있다.</summary>
    public const float Lead = .08f;
    /// <summary>서 있다가 걷거나 달리기 시작하는 장(0부터). 앞에 둔 왼발이 이미 그 자리를 디디고 있고 뒤의 오른발이 막 떠 있는 때다.</summary>
    public const float WalkFrom = 1.4f, RunFrom = 1.06f;

    /// <param name="Extra">동작 대신 보일 자세. 없으면 동작의 시계대로 보인다.</param>
    /// <param name="Action"><paramref name="Extra"/>가 <see cref="HeroAction"/>의 자세인가. 아니면 <see cref="HeroResponse"/>의 자세다.</param>
    /// <param name="Hit">움직이다 맞았을 때 상체에만 겹칠 <see cref="HeroResponse"/>의 장. 없으면 0.</param>
    public readonly record struct Pick(HeroResponse? Extra, bool Action, Vector2 Facing, int Hit);

    public static Pick Choose(Hero hero, ClipKind clip, int frame, Vector2 facing, float tick, Vector2 castFacing)
    {
        if (HeroResponse.Sample(hero, tick, castFacing) is { } response)
            return response.Frame switch
            {
                HeroResponse.Touchdown => new(response, false, response.Facing, 0),
                >= HeroResponse.Recoil when clip is ClipKind.Walk or ClipKind.Run => new(null, false, facing, response.Frame),
                >= HeroResponse.Recoil => new(response, false, response.Facing, 0),
                _ => new(null, false, response.Facing, 0),
            };
        if (HeroAction.Sample(hero, clip, frame, facing, tick, null, Lead) is not { } action) return new(null, false, facing, 0);
        return action.Frame == HeroAction.Launch ? new(null, false, action.Facing, 0) : new(action, true, action.Facing, 0);
    }

    /// <summary>맞은 자세를 상체에 겹치는 몫. 다리는 가던 걸음을 그대로 걷는다.</summary>
    public static float HitShare(int frame) => ((frame - HeroResponse.Recoil) % HeroResponse.Steps) switch { 0 => .7f, 1 => .95f, 2 => .6f, _ => .25f };

    /// <summary>다음 자세로 이어 가는 시간(초). 치고 맞는 순간은 짧게, 발을 옮겨 딛는 자세는 길게.</summary>
    /// <param name="motion">옮겨 갈 동작의 이름과 장(1부터).</param>
    public static float Time(string motion, int frame) => motion switch
    {
        "dash" => .05f,
        "strike1" or "strike2" or "strike3" or "strike1b" or "strike2b" or "strike3b" or "carry" or "carryb" => .08f,
        "forge" => .09f,
        "response" => .04f,
        "action" => frame switch
        {
            HeroAction.Fire + 2 or HeroAction.Cold + 2 or HeroAction.Lightning + 2 => Lead,
            HeroAction.Pivot => .06f,
            HeroAction.Settle => .14f,
            _ => .09f,
        },
        "cast" or "channel" => .09f,
        "die" => .10f,
        _ => .15f,
    };
}
