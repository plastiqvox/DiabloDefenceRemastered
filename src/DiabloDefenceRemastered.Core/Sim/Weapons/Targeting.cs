namespace DiabloDefenceRemastered.Core.Sim.Weapons;

/// <summary>조준 결과. <see cref="Target"/> = 적을 골랐다, <see cref="Fallback"/> = 대상이 없어 대체 자리(바라보는 방향·주인공 둘레), <see cref="None"/> = 조준 없음.</summary>
public enum AimResult : byte { Target, Fallback, None }

/// <summary>
/// 조준 (설계서 5.3, 기획 5.1 표 — WP3 소유 형). <c>nearest</c>·<c>random_in_radius</c>·<c>facing</c>·<c>densest</c>·<c>none</c>.
/// 후보는 <c>ISpatialQuery</c>(조준 가능한 적 — 입장·등장 중 제외) 중 <b>시야 안</b>(<see cref="Targetings.Visible"/> — 시야 반경 안이고 벽에 가리지 않은 칸)인 적뿐이다.
/// 2026-12-07 사용자 "타게팅이 시야 안에 있는 것만 되게": 그전엔 시야를 보지 않아(기획 5.1) 어둠·벽 너머 적도 골라 보이지 않는 곳에 주문이 날아갔다.
/// </summary>
public interface ITargeting
{
    string Id { get; }
    float Radius { get; }

    /// <summary>
    /// <paramref name="shotIndex"/> 번째 발의 겨눌 자리. 대상이 없으면 <see cref="AimResult.Fallback"/>(규칙 표의 "대상이 없을 때") 또는 <see cref="AimResult.None"/>.
    /// 유도형(<c>homing</c>)은 Fallback 이면 쏘지 않는다 — 판단은 패턴이 한다.
    /// </summary>
    AimResult Aim(World world, Vector2 origin, int shotIndex, out Vector2 point, out EntityId target);
}

/// <summary>조준 부품 매개변수(<c>{ "type": "nearest", "radius": 450 }</c>). 반경이 없으면 450(기획 5.1 기본).</summary>
public sealed record TargetingParams
{
    public float Radius { get; init; } = 450f;

    /// <summary>
    /// 대상이 없을 때 바라보는 방향 이 거리(px)에 쏜다(<c>locked</c> 만, 2026-12-02 사용자 "메테오·블리자드를 허공에 쓰면 엉뚱한 곳 — 주인공 둘레에").
    /// 없으면 반경 끝(기본 — 멀리 쏘는 주문).
    /// </summary>
    public float? FallbackDistance { get; init; }
}

/// <summary>조준 다섯 종 등록·공용 도우미.</summary>
public static class Targetings
{
    public static readonly string[] Ids = ["nearest", "random_in_radius", "facing", "densest", "none", "locked"];

    public static ITargeting Create(string id, float radius, float? fallbackDistance = null) => id switch
    {
        "nearest" => new NearestTargeting(radius),
        "random_in_radius" => new RandomTargeting(radius),
        "facing" => new FacingTargeting(radius),
        "densest" => new DensestTargeting(radius),
        "none" => new NoTargeting(),
        "locked" => new LockedTargeting(radius, fallbackDistance),
        _ => throw new ArgumentException($"모르는 조준 '{id}'", nameof(id)),
    };

    /// <summary>조준 부품 원소(시험·코드로 정의를 만들 때).</summary>
    public static PartDef Part(string id, float radius = 450f) =>
        new(PartKind.Targeting, id, null, null, new TargetingParams { Radius = radius }, Create(id, radius));

    /// <summary>바라보는 방향 반경 끝(대상이 없을 때 쏘는 자리).</summary>
    internal static Vector2 FacingPoint(World world, Vector2 origin, float radius)
    {
        var f = world.Hero.Facing;
        if (f.LengthSquared() < 1e-6f) f = new Vector2(0, 1);
        return origin + Vector2.Normalize(f) * MathF.Max(radius, 1f);
    }

    /// <summary>
    /// 고정 대상(2026-11-15 사용자 결정 "대상 전환도 자동 공격 스킬도 따라가게"): 주인공이 잡은 적(<c>Hero.TargetId</c>)이 조준 가능하고
    /// <paramref name="origin"/> 에서 <paramref name="radius"/> 안이면 그 적, 아니면 null.
    /// </summary>
    internal static Enemy? Locked(World world, Vector2 origin, float radius) =>
        world.Enemies.Get(world.Hero.TargetId) is { IsTargetable: true } e && Visible(world, e) && Vector2.DistanceSquared(e.Pos, origin) <= radius * radius ? e : null;

    /// <summary>
    /// 조준할 수 있게 보이는 적인가(2026-12-07 사용자 "타게팅이 시야 안에 있는 것만"): 발 자리가 주인공 시야(<c>VisibilityField.IsVisible</c> — 시야 반경 안·벽에 가리지 않은 칸).
    /// 시야가 꺼진 월드(맵 없는 시험)는 늘 참. 공격하느라 어둠 속에서도 드러난 해골 대장은 벽에 가리지 않는 한 계속 겨눈다.
    /// </summary>
    public static bool Visible(World world, Enemy e) => world.Visibility.IsVisible(e.Pos) ||
        Enemies.Parts.Captain.Is(e) && Enemies.Parts.Captain.Shown(e) > .5f && world.Nav.ProjectileLineClear(world.Hero.Pos, e.Pos);

    /// <summary>반경 안 조준 가능하고 시야 안인 적 밀집 인덱스(결정적 순서). 버퍼보다 많으면 버퍼만큼. 해골 대장이 메친 부하는 직접 겨누고 있을 때만 든다.</summary>
    internal static int Candidates(World world, Vector2 origin, float radius, out int[] buffer)
    {
        buffer = world.Combat.Query;
        var n = Math.Min(world.Spatial.Query(origin, radius, buffer), buffer.Length);
        var m = 0;
        for (var i = 0; i < n; i++)
            if (world.Enemies[buffer[i]] is var e && Visible(world, e) && (e.Id == world.Hero.TargetId || !Enemies.Parts.Captain.PassedOver(world, e))) buffer[m++] = buffer[i];
        return m;
    }
}

internal sealed class NearestTargeting(float radius) : ITargeting
{
    public string Id => "nearest";
    public float Radius => radius;

    /// <summary>
    /// 가까운 순으로 서로 다른 적(적이 발 수보다 적으면 다시 처음부터, 기획 5.1). 같은 거리는 밀집 인덱스 순.
    /// 2026-11-15: 고정 대상(<see cref="Targetings.Locked"/>)이 반경 안이면 첫 발은 그 적, 나머지 발은 그 적을 뺀 가까운 순.
    /// </summary>
    public AimResult Aim(World world, Vector2 origin, int shotIndex, out Vector2 point, out EntityId target)
    {
        var n = Targetings.Candidates(world, origin, radius, out var buf);
        var locked = Targetings.Locked(world, origin, radius);
        if (locked is not null && shotIndex == 0)
        {
            point = locked.Pos;
            target = locked.Id;
            return AimResult.Target;
        }
        if (n == 0)
        {
            point = Targetings.FacingPoint(world, origin, radius);
            target = EntityId.None;
            return AimResult.Fallback;
        }
        var enemies = world.Enemies;
        // 고정 대상이 있으면 후보에서 빼고 (발 − 1) 번째로
        Span<int> order = n <= 256 ? stackalloc int[n] : new int[n];
        var m = 0;
        for (var i = 0; i < n; i++)
            if (locked is null || enemies[buf[i]].Id != locked.Id) order[m++] = buf[i];
        if (m == 0)
        {
            point = locked!.Pos;
            target = locked.Id;
            return AimResult.Target;
        }
        n = m;
        var want = (locked is null ? shotIndex : shotIndex - 1) % n;
        // want+1 번째로 가까운 적: 부분 선택 정렬(n 은 작다)
        for (var i = 0; i <= want; i++)
        {
            var best = i;
            var bestD = Vector2.DistanceSquared(enemies[order[i]].Pos, origin);
            for (var j = i + 1; j < n; j++)
            {
                var d = Vector2.DistanceSquared(enemies[order[j]].Pos, origin);
                if (d < bestD || (d == bestD && order[j] < order[best])) { best = j; bestD = d; }
            }
            (order[i], order[best]) = (order[best], order[i]);
        }
        var e = enemies[order[want]];
        point = e.Pos;
        target = e.Id;
        return AimResult.Target;
    }
}

internal sealed class RandomTargeting(float radius) : ITargeting
{
    public string Id => "random_in_radius";
    public float Radius => radius;

    public AimResult Aim(World world, Vector2 origin, int shotIndex, out Vector2 point, out EntityId target)
    {
        // 2026-11-15: 첫 발은 고정 대상(반경 안이면) — 가까운 적 조준 주문도 대상 전환을 따라감
        if (shotIndex == 0 && Targetings.Locked(world, origin, radius) is { } locked)
        {
            point = locked.Pos;
            target = locked.Id;
            return AimResult.Target;
        }
        var n = Targetings.Candidates(world, origin, radius, out var buf);
        if (n == 0)
        {
            point = Targetings.FacingPoint(world, origin, radius);
            target = EntityId.None;
            return AimResult.Fallback;
        }
        var e = world.Enemies[buf[world.Rng.Weapon.Index(n)]];
        point = e.Pos;
        target = e.Id;
        return AimResult.Target;
    }
}

internal sealed class FacingTargeting(float radius) : ITargeting
{
    public string Id => "facing";
    public float Radius => radius;

    public AimResult Aim(World world, Vector2 origin, int shotIndex, out Vector2 point, out EntityId target)
    {
        point = Targetings.FacingPoint(world, origin, radius);
        target = EntityId.None;
        return AimResult.Fallback;
    }
}

/// <summary>
/// 반경 안 64px 칸 중 적이 가장 많은 칸 가운데(설계서 5.3: 32px 칸 개수를 2×2 로 합친다 — 해시를 다시 훑지 않음). 같은 수면 훑는 순서(위 → 아래, 왼 → 오른)의 첫 칸.
/// 적이 없으면 주인공 둘레 무작위(무기 난수).
/// </summary>
internal sealed class DensestTargeting(float radius) : ITargeting
{
    private const float Cell = 32f;

    public string Id => "densest";
    public float Radius => radius;

    public AimResult Aim(World world, Vector2 origin, int shotIndex, out Vector2 point, out EntityId target)
    {
        target = EntityId.None;
        var spatial = world.Spatial;
        var x0 = (int)MathF.Floor((origin.X - radius) / (2 * Cell));
        var x1 = (int)MathF.Floor((origin.X + radius) / (2 * Cell));
        var y0 = (int)MathF.Floor((origin.Y - radius) / (2 * Cell));
        var y1 = (int)MathF.Floor((origin.Y + radius) / (2 * Cell));
        var best = 0;
        var bestPoint = origin;
        var r2 = radius * radius;
        for (var cy = y0; cy <= y1; cy++)
        for (var cx = x0; cx <= x1; cx++)
        {
            var center = new Vector2((cx * 2 + 1) * Cell, (cy * 2 + 1) * Cell);
            if (Vector2.DistanceSquared(center, origin) > r2) continue;
            if (!world.Visibility.IsVisible(center)) continue;   // 시야 밖 칸은 고르지 않는다(2026-12-07 — 칸 가운데로 잼)
            var c = spatial.CellCount(cx * 2, cy * 2) + spatial.CellCount(cx * 2 + 1, cy * 2)
                  + spatial.CellCount(cx * 2, cy * 2 + 1) + spatial.CellCount(cx * 2 + 1, cy * 2 + 1);
            if (c > best) { best = c; bestPoint = center; }
        }
        if (best > 0)
        {
            point = bestPoint;
            return AimResult.Target;
        }
        var rng = world.Rng.Weapon;
        var a = rng.Angle();
        var d = rng.Range(0f, radius);
        point = origin + new Vector2(MathF.Cos(a), MathF.Sin(a)) * d;
        return AimResult.Fallback;
    }
}

internal sealed class NoTargeting : ITargeting
{
    public string Id => "none";
    public float Radius => 0f;

    public AimResult Aim(World world, Vector2 origin, int shotIndex, out Vector2 point, out EntityId target)
    {
        point = origin;
        target = EntityId.None;
        return AimResult.None;
    }
}

/// <summary>
/// 잡은 대상(2026-11-15 — 키로 쓰는 주문, 키보드·게임패드로 조준 "타게팅으로 하는건?"): <c>Hero.TargetId</c> 가 조준할 수 있는 적이면 그 자리,
/// 아니면 <c>nearest</c> 와 같음(대상 잡기는 <c>TargetLockSystem</c> 이 매 틱 고친다).
/// 반경 안에 적이 없으면 <paramref name="fallbackDistance"/> 가 있을 때 바라보는 방향 그 거리(주인공 둘레), 없으면 반경 끝.
/// 2026-12-02: 소프트 대상(잠그지 않은 <c>Hero.TargetId</c>)은 반경 안일 때만 쓴다 — 잠근 대상(<c>Hero.TargetLocked</c>)은 거리와 무관.
/// </summary>
internal sealed class LockedTargeting(float radius, float? fallbackDistance = null) : ITargeting
{
    private readonly NearestTargeting _nearest = new(radius);

    public string Id => "locked";
    public float Radius => radius;

    public AimResult Aim(World world, Vector2 origin, int shotIndex, out Vector2 point, out EntityId target)
    {
        // 소프트 대상(자동)은 이 주문 반경 안일 때만 — 반경을 줄인 주문(파이어 월 300)이 화면 밖 먼 적 자리에 깔리던 것(2026-12-02). F 로 잠근 대상은 거리 무관
        if (world.Enemies.Get(world.Hero.TargetId) is { IsTargetable: true } e && Targetings.Visible(world, e)
            && (world.Hero.TargetLocked || Vector2.DistanceSquared(e.Pos, origin) <= radius * radius))
        {
            point = e.Pos;
            target = e.Id;
            return AimResult.Target;
        }
        var result = _nearest.Aim(world, origin, shotIndex, out point, out target);
        if (result == AimResult.Fallback && fallbackDistance is { } near)
            point = Targetings.FacingPoint(world, origin, near);
        return result;
    }
}
