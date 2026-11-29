namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 그림자 흔들림(2026-11-29 사용자 "횃불이 일렁일 때 빛 위치를 1~2px 흔들어 그림자도 같이 떨리게", "방 등불·2D 맵 불빛에도"): 불빛의 자리를 일렁임 박자의 사인 둘로 조금 흔든다.
/// 셰이더 그림자가 빛 자리에서 다시 계산되므로 둘레 그림자 끝이 같이 떨린다. 빛마다 씨앗(0..1 넷)이 달라 같이 움직이지 않는다. 그리기 전용 — 시뮬레이션과 무관.
/// 쓰는 곳: 3D 방 벽 횃불(<c>WorldRenderer.DrawTorches</c>), 켜진 방 등불(<c>CollectEffectLights</c>), 맵 점 빛 가운데 일렁이는 것(<c>flicker</c> &gt; 0 — <see cref="LightRenderer"/>).
/// </summary>
public static class LightShake
{
    /// <summary>가로 최대(월드 px). 세로는 절반(등각 바닥), 높이는 절반.</summary>
    public const float Px = 1.6f;

    /// <summary>바닥 자리 흔들림과 높이 흔들림. <paramref name="time"/> = 초.</summary>
    public static (Vector2 Floor, float Lift) Offset(float time, float r0, float r1, float r2, float r3, float px = Px)
    {
        var floor = new Vector2(MathF.Sin(time * (7.5f + 3f * r3) + r0 * 6.28f + 1.3f) * 0.6f + MathF.Sin(time * (13f + 6f * r2) + r1 * 6.28f) * 0.4f,
                                (MathF.Sin(time * (9f + 4f * r1) + r3 * 6.28f) * 0.6f + MathF.Sin(time * (17f + 5f * r0) + r2 * 6.28f) * 0.4f) * 0.5f) * px;
        var lift = MathF.Sin(time * (11f + 4f * r2) + r0 * 6.28f) * px * 0.5f;
        return (floor, lift);
    }

    /// <summary>문자열(맵 빛 ID 등)·자리에서 0..1 씨앗 넷(같은 빛은 늘 같은 박자).</summary>
    public static (float, float, float, float) Seeds(string? id, Vector2 pos)
    {
        var h = (uint)MathF.Round(pos.X) * 73856093u ^ (uint)MathF.Round(pos.Y) * 19349663u;
        if (id is not null)
            foreach (var c in id) h = (h ^ c) * 16777619u;
        if (h == 0) h = 0x9E3779B9u;
        float Next() { h ^= h << 13; h ^= h >> 17; h ^= h << 5; return (h & 0xFFFFFF) / (float)0x1000000; }
        return (Next(), Next(), Next(), Next());
    }
}
