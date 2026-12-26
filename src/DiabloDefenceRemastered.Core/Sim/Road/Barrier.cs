using DiabloDefenceRemastered.Core.Geometry;

namespace DiabloDefenceRemastered.Core.Sim.Road;

/// <summary>
/// 싸우는 동안 길목을 가로막는 선분(월드 px). 걷기·투사체·시야가 모두 막힌다.
/// 맵의 충돌 격자는 방을 만들 때 한 번 굳으므로, 생겼다 없어지는 길목은 여기에 따로 둔다(<c>World.Barriers</c>).
/// </summary>
public readonly record struct Barrier(Vector2 From, Vector2 To)
{
    /// <summary>선분까지의 거리.</summary>
    public float Distance(Vector2 p) => Vector2.Distance(p, Geo.ClosestOnSegment(p, From, To));

    /// <summary>선 어느 쪽인가(부호 있는 거리).</summary>
    public float Side(Vector2 p) => Vector2.Dot(p - From, Normal);

    /// <summary><paramref name="a"/> 에서 <paramref name="b"/> 로 가는 길이 이 선분을 지나는가.</summary>
    public bool Crosses(Vector2 a, Vector2 b)
    {
        float sa = Side(a), sb = Side(b);
        if (sa * sb > 0f || sa == sb) return false;
        return Within(a + (b - a) * (sa / (sa - sb)), 0f);
    }

    /// <summary>
    /// 몸(반경 <paramref name="r"/>)이 <paramref name="from"/> 에서 <paramref name="to"/> 로 옮긴 뒤 있을 자리. 떠난 쪽에 남도록 선에서 반경만큼 밀어낸다.
    /// </summary>
    public Vector2 Hold(Vector2 from, Vector2 to, float r)
    {
        var side = Side(from) >= 0f ? 1f : -1f;
        var depth = r - Side(to) * side;
        return depth > 0f && (Within(to, r) || Crosses(from, to)) ? to + Normal * (side * depth) : to;
    }

    private Vector2 Normal
    {
        get
        {
            var d = Vector2.Normalize(To - From);
            return new Vector2(-d.Y, d.X);
        }
    }

    private bool Within(Vector2 p, float margin)
    {
        var d = To - From;
        var length = d.Length();
        var along = Vector2.Dot(p - From, d / length);
        return along >= -margin && along <= length + margin;
    }
}
