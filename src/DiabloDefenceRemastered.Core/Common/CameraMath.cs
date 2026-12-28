namespace DiabloDefenceRemastered.Core.Common;

/// <summary>
/// 카메라 시야. 시뮬레이션의 <c>World.ViewRect</c>(생성 띠)와 렌더 카메라가 이 함수 하나를 쓴다 (설계서 7.2).
/// 따라가기 지연 없이 주인공 중심, 맵 경계에서 자른다. 맵이 시야보다 작으면 가운데 둔다.
/// </summary>
public static class CameraMath
{
    public static readonly Vector2 DefaultViewSize = new(960, 540);

    // 표시 전용. 주인공을 화면 중앙 절반 안에 두고 보스 상체 쪽으로 시선을 옮겼다가 돌려준다.
    public static Vector2 BossFocus(Vector2 hero, Vector2 boss, Vector2 viewSize, float age, bool phase,
        Vector2 previousOffset = default)
    {
        var t = age / (phase ? 1.25f : 2.1f);
        if (t < 0f || t >= 1f) return hero;
        var ramp = MathF.Min(1f, MathF.Min(t / 0.35f, (1f - t) / 0.5f));
        var limit = viewSize * (phase ? 0.16f : 0.24f);
        var offset = Vector2.Clamp((boss - new Vector2(0, 44) - hero) * 0.5f, -limit, limit);
        return hero + Vector2.Lerp(t < 0.35f ? previousOffset : Vector2.Zero, offset, ramp * ramp * (3f - 2f * ramp));
    }

    /// <summary>보스전에서 시선을 옮길 수 있는 가장 먼 거리와, 몸이 들어와야 하는 안쪽 여백(월드 px). 위는 보스 막대, 아래는 주문 칸이 가리는 만큼이다.</summary>
    public static readonly Vector2 BossSightLimit = new(120, 125);
    /// <summary>보스가 등장한 직후와 공격하는 동안의 한도. 준비하는 몸을 못 보고 바닥만 보며 피하지 않게 더 멀리 본다. 주인공은 옆 끝에서 화면의 1/4보다 안쪽에 남는다.</summary>
    public static readonly Vector2 BossAttackLimit = new(230, 130);
    private const float BossSide = 28f, BossTop = 62f, BossBottom = 92f;

    /// <summary>표시 전용. 보스의 몸이 화면 끝이나 HUD 뒤로 넘어간 만큼만 시선을 그쪽으로 옮긴다. 이미 다 보이면 0이다.</summary>
    /// <param name="view">옮기기 전의 화면.</param>
    /// <param name="attacking">공격하는 중이면 <see cref="BossAttackLimit"/> 까지 옮긴다.</param>
    public static Vector2 BossSight(RectF view, RectF body, bool attacking = false)
    {
        var most = attacking ? BossAttackLimit : BossSightLimit;
        return new(Need(body.X0 - view.X0 - BossSide, view.X1 - BossSide - body.X1, most.X),
                   Need(body.Y0 - view.Y0 - BossTop, view.Y1 - BossBottom - body.Y1, most.Y));

        // 앞뒤 여유가 모자란 쪽으로 옮긴다. 둘 다 모자라면 머리가 있는 앞쪽을 먼저 보인다.
        static float Need(float before, float after, float limit) =>
            before < 0f ? MathF.Max(before, -limit) : after < 0f ? MathF.Min(MathF.Min(-after, before), limit) : 0f;
    }

    /// <summary>표시 전용. 보스가 모습을 바꾸는 동안 주인공과 보스 사이로 옮기는 시선. 주인공은 화면 가운데 절반 안에 남는다.</summary>
    public static Vector2 BossTurn(RectF view, RectF body)
    {
        var limit = new Vector2(view.Width, view.Height) * .24f;
        return Vector2.Clamp((body.Center - view.Center) * .6f, -limit, limit);
    }

    public static RectF ViewRect(Vector2 heroPos, Vector2 mapSize, Vector2 viewSize)
    {
        var x0 = Axis(heroPos.X, mapSize.X, viewSize.X);
        var y0 = Axis(heroPos.Y, mapSize.Y, viewSize.Y);
        return new RectF(x0, y0, x0 + viewSize.X, y0 + viewSize.Y);
    }

    private static float Axis(float hero, float map, float view)
    {
        if (map <= view) return (map - view) * 0.5f;
        return Math.Clamp(hero - view * 0.5f, 0f, map - view);
    }
}

/// <summary>보스전에서 시선이 목표를 부드럽게 따라가는 상태(그리기 전용). 보스가 구르거나 뛰어도 화면이 같이 튀지 않게 빠르기를 이어 간다.</summary>
public struct BossGaze
{
    /// <summary>목표에 다가가는 시간(초)과 가장 빠른 속도(월드 px/초).</summary>
    private const float Reach = .32f, Fastest = 280f;
    private Vector2 _speed;
    private float _time;
    private bool _set;

    public Vector2 Offset { get; private set; }

    /// <param name="time">판의 시각(초). 멈춘 동안에는 시선도 멈춘다. 크게 건너뛰면 처음부터 다시 센다.</param>
    public Vector2 Step(Vector2 goal, float time)
    {
        float dt = time - _time;
        // 틱 사이를 잇는 값이 한두 틱 되돌아간 것은 멈춘 것으로 친다. 처음으로 돌리면 화면이 튄다.
        if (_set && dt is <= 0f and > -.1f) return Offset;
        _time = time;
        if (!_set || dt is < 0f or > .5f)
        {
            // 새 판이거나 시계가 되돌아갔다
            (_set, _speed, Offset) = (true, Vector2.Zero, Vector2.Zero);
            return Offset;
        }
        // 멈춰 있던 자리에서 천천히 떠나 천천히 닿는 용수철(임계 감쇠)
        float w = 2f / Reach, fall = MathF.Exp(-w * dt), most = Fastest * Reach;
        var gap = Offset - goal;
        if (gap.Length() > most) gap *= most / gap.Length();
        var to = Offset - gap;
        var pull = (_speed + w * gap) * dt;
        _speed = (_speed - w * pull) * fall;
        Offset = to + (gap + pull) * fall;
        if (goal == Vector2.Zero && Offset.LengthSquared() < .01f && _speed.LengthSquared() < 1f) (Offset, _speed) = (Vector2.Zero, Vector2.Zero);
        return Offset;
    }
}
