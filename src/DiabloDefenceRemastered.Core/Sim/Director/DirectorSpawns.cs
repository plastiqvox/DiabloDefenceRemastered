using DiabloDefenceRemastered.Core.Nav;
using DiabloDefenceRemastered.Core.Sim.Combat;
using DiabloDefenceRemastered.Core.Sim.Enemies;

namespace DiabloDefenceRemastered.Core.Sim.Director;

/// <summary>포위 고리 결과(감독 시험·로그 — 가장 가까운 마리 거리·생략 수).</summary>
public readonly record struct RingResult(int Wanted, int Placed, float MinDistance);

/// <summary>
/// 감독의 생성 자리 (설계서 6.12 "일반 생성 자리"·4.10, 기획 2.4·10.3). 생성 띠(시야 사각형 밖 band)·입구 대체·포위 고리.
/// 일반 생성 띠는 길 거리 조건을 쓰지 않는다(4.10 — 띠는 화면 밖이고 방 안 생성은 허용).
/// </summary>
public static class DirectorSpawns
{
    /// <summary>
    /// 생성 띠 위 자리: 시야 사각형을 band 안 거리만큼 넓힌 둘레 위 무작위 점, 맵 안·clearance ≥ 반경 + edge_margin. <c>tries</c> 번 실패면 false.
    /// </summary>
    public static bool TryBandPoint(World world, float radius, out Vector2 pos)
    {
        var rules = world.Defs.Rules.Spawn ?? new SpawnRulesDef();
        var rng = world.Rng.Spawn;
        var view = world.ViewRect;
        var band = rules.Band is { Length: >= 2 } b ? b : [40f, 200f];
        for (var i = 0; i < Math.Max(1, rules.Tries); i++)
        {
            var d = rng.Range(band[0], band[1]);
            var r = view.Inflate(d);
            var per = 2f * (r.Width + r.Height);
            var t = rng.NextFloat() * per;
            Vector2 p;
            if (t < r.Width) p = new Vector2(r.X0 + t, r.Y0);
            else if ((t -= r.Width) < r.Height) p = new Vector2(r.X1, r.Y0 + t);
            else if ((t -= r.Height) < r.Width) p = new Vector2(r.X1 - t, r.Y1);
            else { t -= r.Width; p = new Vector2(r.X0, r.Y1 - t); }
            if (!world.Nav.IsInsideMap(p) || world.Nav.Clearance(p) < radius + rules.EdgeMargin) continue;
            pos = p;
            return true;
        }
        pos = default;
        return false;
    }

    /// <summary>입구 대체(생성 띠 실패): 들어온 문을 뺀 입구 중 주인공에서 가장 먼 것(방 없는 월드는 모든 입구). 없으면 null.</summary>
    public static ResolvedEntry? FarEntry(World world)
    {
        if (world.Resolved is not { } map) return null;
        var gateIn = world.Room?.Plan.GateIn;
        ResolvedEntry? best = null;
        var bestD = -1f;
        foreach (var e in map.Entries)
        {
            if (gateIn is not null && string.Equals(e.Id, gateIn, StringComparison.Ordinal)) continue;
            var d = Vector2.DistanceSquared(e.Inside, world.Hero.Pos);
            if (d > bestD) { bestD = d; best = e; }
        }
        return best;
    }

    /// <summary>그 입구가 포탈 문인가(2026-11-15 — 벽 틈 없는 문, <see cref="GateZones.IsPortal"/>).</summary>
    public static bool IsPortalEntry(World world, string entryId) =>
        world.Map is { } map && world.Arena is { } grid && world.Gates.TryGetValue(entryId, out var zone) && GateZones.IsPortal(map, grid.Tileset, zone.Side);

    /// <summary>적 입구 붉은 포탈(표시만 — 규칙 영향 없음). 같은 입구는 <c>enemy_cooldown</c> 초 안에 다시 열지 않는다.</summary>
    private static void OpenEnemyPortal(World world, ResolvedEntry entry)
    {
        if (world.Defs.Rules.Rooms?.Portals is not { } portals) return;
        var cooldown = (int)(portals.EnemyCooldown * World.TicksPerSecond);
        if (world.EnemyPortalTicks.TryGetValue(entry.Id, out var last) && world.Tick - last < cooldown) return;
        world.EnemyPortalTicks[entry.Id] = world.Tick;
        CombatFx.Effect(world, portals.Enemy, entry.Inside, 0f, Vector2.Zero);
    }

    /// <summary>입구로 들어오는 적들(맵 밖 시작점에서 진입점까지 입장 — 포탈 문이면 진입점의 포탈에서 나와 방 안쪽으로). 여럿이면 입구 둘레로 조금씩 흩는다.</summary>
    public static List<Enemy> AtEntry(World world, EnemyDef def, EnemyRank rank, ReadOnlySpan<int> affixes, ResolvedEntry entry, int count,
                                      SpawnSource source, int escortCount = -1)
    {
        var list = new List<Enemy>(count);
        count = SpawnGate.Reserve(world, source, count);
        var dir = MathX.NormalizeOr(entry.Inside - entry.Outside, new Vector2(0, 1));
        var side = new Vector2(-dir.Y, dir.X);
        // 포탈 문(2026-11-15 사용자 결정 "적은 붉은 포탈이 열리며 나오게"): 벽 틈이 없어 진입점(포탈 자리)에서 생겨 방 안쪽으로 걸어 나온다
        var portal = IsPortalEntry(world, entry.Id);
        if (portal && count > 0) OpenEnemyPortal(world, entry);
        for (var i = 0; i < count; i++)
        {
            var lane = (i % 5 - 2) * 14f;
            var back = (i / 5) * 24f;
            var start = portal ? entry.Inside + side * (lane * 0.25f) : entry.Outside + side * lane - dir * back;
            var e = EnemyFactory.Create(world, def, rank, affixes, start, new SpawnContext(source, EntityId.None, escortCount), LifeState.Entering);
            e.EntryTarget = portal ? entry.Inside + side * lane + dir * (28f + back) : entry.Inside + side * lane;
            list.Add(e);
        }
        return list;
    }

    /// <summary>
    /// 포위 고리(기획 10.3 v0.8.1): 72 방향을 보고 방향마다 반경 R 에서 20px 씩 줄여(하한 min) 놓을 수 있는 반경을 찾는다(맵 안·clearance·길 거리 ≤ 직선 × path_detour).
    /// 놓을 수 있는 방향들 중에서 count 마리를 같은 간격으로 고른다(못 놓는 호를 건너뛰고 남은 호에 다시 나눔). 놓을 방향이 없으면 생략.
    /// </summary>
    public static RingResult Ring(World world, EnemyDef def, int count, float radius, float minRadius)
    {
        const int Directions = 72;
        var hero = world.Hero.Pos;
        var r = EnemyFactory.BodyRadius(world, def, EnemyRank.Normal);
        var detour = world.Defs.Rules.Spawn?.PathDetour ?? 1.5f;
        var start = world.Rng.Spawn.Angle();
        var valid = new List<(Vector2 Pos, float Dist)>(Directions);
        for (var k = 0; k < Directions; k++)
        {
            var dir = MathX.FromAngle(start + MathF.Tau * k / Directions);
            for (var rr = radius; rr >= minRadius - 1e-3f; rr -= EnemyPlacement.Step)
            {
                var p = hero + dir * rr;
                if (!world.Nav.IsInsideMap(p) || world.Nav.Clearance(p) < r + 4f) continue;
                var len = world.Nav.PathLengthToHero(p, r, rr * detour + 1f);
                if (!float.IsFinite(len)) continue;
                valid.Add((p, rr));
                break;
            }
        }
        var want = SpawnGate.Reserve(world, SpawnSource.Ring, count);
        if (valid.Count == 0 || want == 0) return new RingResult(count, 0, float.PositiveInfinity);
        var placed = 0;
        var minD = float.PositiveInfinity;
        var n = Math.Min(want, valid.Count);
        for (var i = 0; i < n; i++)
        {
            var (pos, _) = valid[(int)((long)i * valid.Count / n)];
            EnemyFactory.Create(world, def, EnemyRank.Normal, [], pos, new SpawnContext(SpawnSource.Ring, EntityId.None));
            minD = MathF.Min(minD, Vector2.Distance(pos, hero));
            placed++;
        }
        return new RingResult(count, placed, minD);
    }
}
