using DiabloDefenceRemastered.Core.Sim.Projectiles;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 주인공 주문의 그림 출발점. 그리기만 — 맞힘 판정 위치는 판 그대로.
/// 처음(2026-12-03 지팡이 주인공)엔 모든 주문을 지팡이 끝(원화 메타 tips)에서 내보냈다: 쏜 순간의 지팡이 끝에서 0.14초 동안 원래 궤도로 미끄러져 붙게.
/// 그 미끄러짐이 빠른 탄에선 휜 탄도로 보여(사용자 "파이어볼트·아이스볼트 — 휘어져 발사하는 느낌"), 발 자리는 "이상", 결정은 "손 높이에서 나가자 — 인페르노 빼고 손으로".
/// 그래서 지금은:
/// <list type="bullet">
/// <item>투사체: 주인공 발에서 나간 탄은 그림만 손 높이(<see cref="HandHeight"/>)까지 띄워(<see cref="Rise"/>) 판 궤도 위를 곧게 난다. 그림마다 원래 띄우던 높이가 달라 모자란 몫만 더한다.</item>
/// <item>번개·체인 라이트닝은 첫 점을 방향별 손 자리(<see cref="Hand"/>)로 옮긴다. 차지드 볼트는 <see cref="ChargedBoltArt.Hand"/>에서 지면으로 내려간다.</item>
/// <item>인페르노만 지팡이 끝(<see cref="TipOffset"/> — 그리기가 프레임마다 <see cref="Begin"/> 으로 넣음, 원화 tips 가 없으면 null).</item>
/// </list>
/// 한 번에 그리기(WorldRenderer) 하나라 정적으로 둔다. 판이 바뀌면 <see cref="Clear"/>.
/// </summary>
public static class StaffLaunch
{
    /// <summary>처음 본 것으로 칠 나이(초) — 이 안에 본 탄만 쏜 자리를 따진다.</summary>
    public const float RegisterAge = 0.05f;
    /// <summary>발 자리에서 나간 탄만(그 순간 주인공 발에서 이 거리 안 — 떨어지는 메테오·포탑·궤도 구체 등은 제외, px).</summary>
    public const float FromHeroRadius = 6f;
    /// <summary>주문이 나가는 손 높이(월드 px, 발 기준 — 방향별 손 자리 표 <see cref="Hands"/> 의 높이와 같은 몫).</summary>
    public const float HandHeight = 31f;

    /// <summary>방향(8방향 열 — <see cref="FacingMath.ToColumn"/>)별 발 기준 손 자리(px). 지팡이 주인공 전 맨손 주인공에서 쓰던 번개 손 자리 표.</summary>
    private static readonly Vector2[] Hands = [new(-9, -29), new(-12, -30), new(-8, -31), new(-11, -32), new(9, -30), new(11, -32), new(8, -31), new(12, -30)];

    private static readonly Dictionary<EntityId, int> _fromHero = [];
    private static readonly List<EntityId> _stale = [];
    private static Vector2? _tip;
    private static Vector2 _heroFoot;

    /// <summary>발 기준 지팡이 끝(없으면 null) — 인페르노만.</summary>
    public static Vector2? TipOffset => _tip is { } t ? t - _heroFoot : null;

    /// <summary><paramref name="dir"/> 쪽으로 쏠 때 발 기준 손 자리(px).</summary>
    public static Vector2 Hand(Vector2 dir) => Hands[FacingMath.ToColumn(dir, 8)];

    public static void Clear()
    {
        _fromHero.Clear();
        _tip = null;
    }

    /// <summary>프레임 시작: 지팡이 끝·주인공 발(그린 자리)을 넣고, 오래된 기록을 버린다.</summary>
    public static void Begin(Vector2? tip, Vector2 heroFoot, int tick)
    {
        _tip = tip;
        _heroFoot = heroFoot;
        if (_fromHero.Count <= 256) return;
        _stale.Clear();
        foreach (var (id, t) in _fromHero) if (tick - t > KeepTicks || tick < t) _stale.Add(id);
        foreach (var id in _stale) _fromHero.Remove(id);
    }

    /// <summary>주인공 발에서 나간 탄 기록을 두는 시간(틱 — 사거리를 다 날고도 남을 시간).</summary>
    private const int KeepTicks = 5 * 60;

    /// <summary>그릴 바닥 자리 = 보간 자리(판 궤도 그대로). 높이는 <see cref="Rise"/>.</summary>
    public static Vector2 Pos(Projectile p, float interpolation) => Vector2.Lerp(p.PrevPos, p.Pos, interpolation);

    /// <summary>
    /// 주인공 발에서 나간 탄이면 그림이 원래 띄우던 높이 <paramref name="baseHeight"/> 에서 <see cref="HandHeight"/> 까지 더 띄울 몫(px), 아니면 0.
    /// 처음 본 순간(나이 <see cref="RegisterAge"/> 안) 쏜 자리가 주인공 발이면 기억해 끝까지 같은 높이 — 포탑·궤도 구체처럼 다른 데서 나간 탄은 그대로.
    /// </summary>
    public static float Rise(Projectile p, float baseHeight)
    {
        if (p.Faction != Faction.Hero) return 0f;
        if (!_fromHero.ContainsKey(p.Id))
        {
            if (p.Age > RegisterAge) return 0f;
            var origin = p.Pos - p.Vel * p.Age;   // 쏜 자리(처음 몇 틱이라 휘는 탄도 거의 같음)
            if (Vector2.DistanceSquared(origin, _heroFoot) > FromHeroRadius * FromHeroRadius) return 0f;
            _fromHero[p.Id] = p.SpawnTick;
        }
        return MathF.Max(0f, HandHeight - baseHeight);
    }

    /// <summary>번개 경로 첫 점이 주인공 발이면(<see cref="TraceRadius"/> 안) 그 점에서 손까지(<paramref name="dir"/> = 쏜 쪽), 아니면 null.</summary>
    public static Vector2? HandFrom(Vector2 from, Vector2 dir) =>
        Vector2.DistanceSquared(from, _heroFoot) <= TraceRadius * TraceRadius ? _heroFoot + Hand(dir) - from : null;

    /// <summary>번개 경로 첫 점을 주인공 발로 볼 거리(px — 판 자리와 그린 자리의 보간 차이 몫).</summary>
    public const float TraceRadius = 12f;
}
