using DiabloDefenceRemastered.Core.Sim.Projectiles;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 주문이 지팡이 끝에서 나가 보이게(2026-12-03 지팡이 주인공 — docs/hero-staff-sprite-spec.md 6장 "마법 출발점을 tips 로, 맞힘 판정 위치는 그대로"). 그리기만.
/// 주인공이 쏜 투사체는 판에서는 발 자리에서 나간다. 처음 본 순간(나이 <see cref="RegisterAge"/> 안) 그때의 지팡이 끝 — 투사체 발 자리 + 날아가는 높이 만큼을 기억해 두고,
/// <see cref="Blend"/> 초 동안 그 차이를 0 으로 줄이며 더한다 — 지팡이 끝에서 튀어나와 원래 궤도에 붙는다.
/// 지팡이 끝은 그리기가 프레임마다 <see cref="Begin"/> 으로 넣는다(원화 메타 tips 가 없는 그림이면 null — 아무것도 안 함).
/// 한 번에 그리기(WorldRenderer) 하나라 정적으로 둔다. 판이 바뀌면 <see cref="Clear"/>.
/// </summary>
public static class StaffLaunch
{
    /// <summary>지팡이 끝 → 원래 궤도로 붙는 시간(초)·처음 본 것으로 칠 나이(초)·날아가는 높이를 모를 때(px).</summary>
    public const float Blend = 0.14f, RegisterAge = 0.05f, DefaultLift = 20f;
    /// <summary>발 자리에서 나간 탄만(그 순간 주인공 발에서 이 거리 안 — 떨어지는 메테오·포탑·궤도 구체 등은 제외, px).</summary>
    public const float FromHeroRadius = 6f;

    private static readonly Dictionary<EntityId, (Vector2 Offset, int Tick)> _starts = [];
    private static readonly List<EntityId> _stale = [];
    private static Vector2? _tip;
    private static Vector2 _heroFoot;

    /// <summary>지금 지팡이 끝(월드 px)·주인공 발(그린 자리). 지팡이 끝 좌표가 없으면 null.</summary>
    public static Vector2? Tip => _tip;
    /// <summary>발 기준 지팡이 끝(없으면 null) — 인페르노 손 자리 대신.</summary>
    public static Vector2? TipOffset => _tip is { } t ? t - _heroFoot : null;

    /// <summary>번개 경로 첫 점이 주인공 발이면(<see cref="TraceRadius"/> 안) 그 점에서 지팡이 끝까지(번개·체인·차지드 볼트 — 경로 그림이라 투사체 보간 대신). 아니면 null.</summary>
    public static Vector2? TipFrom(Vector2 from) =>
        _tip is { } t && Vector2.DistanceSquared(from, _heroFoot) <= TraceRadius * TraceRadius ? t - from : null;

    /// <summary>번개 경로 첫 점을 주인공 발로 볼 거리(px — 판 자리와 그린 자리의 보간 차이 몫).</summary>
    public const float TraceRadius = 12f;

    public static void Clear()
    {
        _starts.Clear();
        _tip = null;
    }

    /// <summary>프레임 시작: 지팡이 끝을 넣고, 오래된 기록을 버린다.</summary>
    public static void Begin(Vector2? tip, Vector2 heroFoot, int tick)
    {
        _tip = tip;
        _heroFoot = heroFoot;
        if (_starts.Count == 0) return;
        _stale.Clear();
        var keep = (int)MathF.Ceiling((Blend + 0.5f) / World.Dt);
        foreach (var (id, s) in _starts)
            if (tick - s.Tick > keep || tick < s.Tick) _stale.Add(id);
        foreach (var id in _stale) _starts.Remove(id);
    }

    /// <summary>그릴 자리 = 보간 자리 + 지팡이 끝에서 붙는 차이.</summary>
    public static Vector2 Pos(Projectile p, float interpolation) => Vector2.Lerp(p.PrevPos, p.Pos, interpolation) + Offset(p, interpolation);

    /// <summary>지팡이 끝에서 붙는 차이(없으면 0).</summary>
    public static Vector2 Offset(Projectile p, float interpolation)
    {
        if (p.Faction != Faction.Hero) return Vector2.Zero;
        var age = p.Age + interpolation * World.Dt;
        if (age >= Blend) return Vector2.Zero;
        if (!_starts.TryGetValue(p.Id, out var start))
        {
            if (_tip is not { } tip || age > RegisterAge || p.Motion is not (MotionKind.Straight or MotionKind.Homing or MotionKind.Wander or MotionKind.Ricochet)) return Vector2.Zero;
            var origin = p.Pos - p.Vel * p.Age;   // 쏜 자리(직선 — 처음 몇 틱이라 휘는 탄도 거의 같음)
            if (Vector2.DistanceSquared(origin, _heroFoot) > FromHeroRadius * FromHeroRadius) return Vector2.Zero;
            var lift = p.Def.Light?.Height ?? DefaultLift;
            start = (tip - origin + new Vector2(0f, lift), p.SpawnTick);
            _starts[p.Id] = start;
        }
        var k = Math.Clamp(age / Blend, 0f, 1f);
        k = k * k * (3f - 2f * k);
        return start.Offset * (1f - k);
    }
}
