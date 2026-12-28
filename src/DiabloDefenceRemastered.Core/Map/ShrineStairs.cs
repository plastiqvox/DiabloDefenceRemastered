namespace DiabloDefenceRemastered.Core.Map;

/// <summary>제사장 계단의 오르막 방향과 디딤돌 높이. 카메라와 충돌은 기존 비탈을 따라간다.</summary>
public readonly record struct ShrineStairs(Vector2 Uphill, float Height)
{
    // tools/Room3D/island.py 의 CLIMB 중 높이가 바뀌는 구간. 각도는 서남쪽 212도에서 시계 방향이다.
    private static readonly (float Start, float End, float Low, float High, int Count)[] Flights =
    [
        (0, 10, .92f, 1.60f, 4), (47, 60, 1.60f, 2.72f, 7), (95, 108, 2.72f, 3.80f, 7),
        (143, 156, 3.80f, 4.92f, 7), (191, 203, 4.92f, 5.60f, 4)
    ];

    /// <summary>제단을 원점으로 가로와 세로를 같은 단위로 환산한다. 세로 양의 방향은 화면 아래다.</summary>
    public static Vector2 Floor(IsoMath iso, Vector2 world) =>
        (world - new Vector2(32f * iso.N, iso.H + 16f * iso.N)) * new Vector2(1f, 2f) / (32f * MathF.Sqrt(2f));

    public static ShrineStairs At(Vector2 p)
    {
        var radius = p.Length();
        if (radius is >= 3.95f and <= 6.1f)
        {
            float step = (radius - 4.3f) / .7f;
            return new(p / radius * Weight(step, 3), Tread(step, 3) * (.92f / 3f));
        }
        if (radius is < 10.8f or > 15.3f || Vector2.DistanceSquared(p, new(13.9f, .7f)) < 3.1f * 3.1f)
            return default;
        float angle = (212f + MathF.Atan2(p.Y, p.X) * (180f / MathF.PI) + 40f) % 360f - 40f;
        foreach (var (start, end, low, high, count) in Flights)
        {
            float step = (angle - start) * count / (end - start);
            if (step < -1f || step > count) continue;
            return new(new Vector2(-p.Y, p.X) / radius * Weight(step, count), float.Lerp(low, high, Tread(step, count) / count));
        }
        return default;
    }

    // 한 단의 양쪽 모서리에서만 높이를 잇고, 첫 단과 마지막 단에 걸쳐 감속을 풀어 준다.
    private static float Tread(float step, int count)
    {
        float i = MathF.Floor(step + .5f);
        return Math.Clamp(i + Smooth((step - i) * 3f + .5f), 0f, count);
    }

    private static float Weight(float step, int count) => Smooth(step + 1f) * Smooth(count - step);
    private static float Smooth(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    public float Speed(Vector2 heading)
    {
        if (Uphill == default || heading == default) return 1f;
        var along = Vector2.Dot(Uphill, Vector2.Normalize(new Vector2(heading.X, 2f * heading.Y)));
        return 1f - MathF.Abs(along) * (along > 0f ? .10f : .05f);
    }
}
