using DiabloDefenceRemastered.Core.Geometry;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

namespace DiabloDefenceRemastered.Core.Sim.Enemies;

// 파이어 월은 지나갈 수 있는 위험 지대다. 방의 경로 격자나 실제 피해 판정을 바꾸지 않는다.
internal sealed class SpellWallTactics
{
    private readonly List<Hazard> _cells = [];
    /// <summary>눈보라와 바닥에 남은 불. 해골 대장만 걸어서 벗어난다.</summary>
    private readonly List<Hazard> _pools = [];

    private static readonly List<Hazard> None = [];

    public void Prepare(World world)
    {
        _cells.Clear();
        _pools.Clear();
        foreach (var h in world.Hazards.Items)
            if (!h.Removed && h.Faction == Faction.Hero && h.TickDamage > 0f && h.TimeLeft > .12f)
                (h.SpellWall ? _cells : _pools).Add(h);
    }

    private static bool Trained(Enemy e) => e.Def.Rank != DefRank.Normal || e.Rank != EnemyRank.Normal || Captain.Is(e);

    private static bool Noticed(Enemy e, Hazard h) =>
        h.Age >= (Trained(e) ? .16f : .30f + e.Id.Slot % 4 * .05f);

    // 피해 판정과 같은 원들의 합집합을 쓴다. 인접한 두 시전 사이 빈틈도 그대로 둔다.
    private Hazard? Blocking(Vector2 a, Vector2 b, float radius) => Blocking(_cells, a, b, radius);

    private static Hazard? Blocking(List<Hazard> cells, Vector2 a, Vector2 b, float radius)
    {
        foreach (var h in cells)
        {
            float r = h.Radius + radius;
            if (Vector2.DistanceSquared(h.Pos, Geo.ClosestOnSegment(h.Pos, a, b)) <= r * r) return h;
        }
        return null;
    }

    public bool TryEscape(in EnemyCtx ctx, out MoveIntent move)
    {
        move = default;
        var e = ctx.Self;
        var seq = e.Kit.SequencerSlot;
        var pools = Captain.Is(e) ? _pools : None;
        if (_cells.Count + pools.Count == 0 || e.Order.Kind is OrderKind.Rush or OrderKind.March ||
            seq >= 0 && e.Parts[seq] is { Fired: true, Cooldown: > 0f }) return false;

        Hazard? Burns(Vector2 at, float radius) => Blocking(at, at, radius) ?? Blocking(pools, at, at, radius);
        var wall = Burns(e.Pos, e.Radius);
        if (wall == null)
        {
            e.WallExitUntil = 0;
            return false;
        }
        var nav = ctx.World.Nav;
        if (ctx.Tick < e.WallExitUntil && nav.HasClearLine(e.Pos, e.WallExit, e.Radius) &&
            Burns(e.WallExit, e.Radius) == null)
        {
            move = MoveIntent.SeekPoint(e.WallExit);
            return true;
        }
        if (ctx.Tick < e.WallRetryTick || !Noticed(e, wall)) return false;

        // 벽 중앙에 떨어지면 표적 쪽으로, 가장자리에서는 가까운 바깥으로. 겹친 벽 위로는 피하지 않는다.
        e.WallRetryTick = ctx.Tick + 12;
        var best = float.PositiveInfinity;
        var goal = ctx.HeroPos;
        float step = wall.Radius + e.Radius + 9f;
        for (int i = 0; i < 24; i++)
        {
            // 두 벽이 교차해 바로 옆이 전부 위험할 때만 바깥쪽을 한 번 더 확인한다.
            if (i == 12 && float.IsFinite(best)) break;
            var (sin, cos) = MathF.SinCos((i % 12) * (MathF.Tau / 12f));
            var at = wall.Pos + new Vector2(cos, sin) * (i < 12 ? step : step * 1.7f);
            float score = Vector2.Distance(e.Pos, at) + .65f * Vector2.Distance(at, goal);
            if (score >= best || Burns(at, e.Radius + 3f) != null || !nav.HasClearLine(e.Pos, at, e.Radius)) continue;
            best = score;
            e.WallExit = at;
        }
        if (!float.IsFinite(best)) return false;
        // 목표를 잠깐 고정하고, 다시 들어갔을 때 이탈만 반복하지 않게 한다.
        e.WallExitUntil = ctx.Tick + 48;
        e.WallRetryTick = ctx.Tick + 96;
        move = MoveIntent.SeekPoint(e.WallExit);
        return true;
    }

    public MoveIntent Detour(in EnemyCtx ctx, MoveIntent move)
    {
        var e = ctx.Self;
        if (_cells.Count == 0 || move.Kind is not (MoveKind.SeekHero or MoveKind.SeekPoint or MoveKind.Away)) return move;
        var start = e.Pos;
        var goal = move.Kind switch
        {
            MoveKind.SeekPoint => move.Point,
            MoveKind.Away => start + MathX.NormalizeOr(start - move.Point, default) * 96f,
            _ => ctx.World.Hero.Pos,
        };
        var h = Blocking(start, goal, e.Radius + 4f);
        if (h == null || !Noticed(e, h) || Blocking(start, start, e.Radius) != null ||
            Blocking(goal, goal, e.Radius) != null) return move;
        if (Vector2.Dot(start - h.Pos, goal - start) >= 0f && Blocking(start, goal, e.Radius) == null)
            return move;

        // 시전 순서대로 놓인 양 끝을 찾는다. 너무 멀거나 도착 전에 사라지는 벽은 원래 길을 따른다.
        float speed = e.MoveSpeed * move.SpeedMul;
        float gap = Vector2.Distance(h.Pos, start) - h.Radius - e.Radius;
        if (gap > MathF.Min(140f, speed * h.TimeLeft)) return move;
        Hazard? first = null;
        var last = h;
        foreach (var cell in _cells)
        {
            if (cell.SpawnTick != h.SpawnTick || cell.WeaponSlot != h.WeaponSlot) continue;
            first ??= cell;
            last = cell;
        }
        if (first == null) return move;
        var axis = MathX.NormalizeOr(last.Pos - first.Pos, Vector2.UnitY);
        var normal = new Vector2(-axis.Y, axis.X);
        // 중심선을 넘는 순간 되돌아가지 않도록 출발점 대신 목적지 쪽을 기준으로 삼는다.
        if (Vector2.Dot(goal - h.Pos, normal) > 0f) normal = -normal;
        var nav = ctx.World.Nav;
        float pad = h.Radius + e.Radius + 10f;
        float best = Vector2.Distance(start, goal) + (Trained(e) ? 220f : 150f);
        var result = move;
        // 정중앙으로 몰려와도 같은 거리라면 무리가 양쪽으로 갈라진다.
        for (int i = 0; i < 2; i++)
        {
            var tip = (i + e.Id.Slot) % 2 == 0 ? first.Pos - axis * pad : last.Pos + axis * pad;
            var near = tip + normal * pad;
            var far = tip - normal * pad;
            if (Clear(start, far)) near = far;
            else if (!Clear(start, near) || !Clear(near, far)) continue;
            float cost = Vector2.Distance(start, near) + Vector2.Distance(near, far) + Vector2.Distance(far, goal);
            if (cost >= best || !Clear(far, goal)) continue;
            best = cost;
            result = MoveIntent.SeekPoint(near, move.SpeedMul);
        }
        return result;

        bool Clear(Vector2 a, Vector2 b) => Blocking(a, b, e.Radius) == null && nav.HasClearLine(a, b, e.Radius);
    }
}
