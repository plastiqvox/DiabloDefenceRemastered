namespace DiabloDefenceRemastered.Core.Sim.Run;

/// <summary>
/// 행상 문 자리 찾기(2026-11-28 사용자 "상인 있는 방은 몬스터를 모두 물리친 뒤 가장자리 문을 열고 나오고, 문 앞에 진열대", "윗벽, 출구 문 사이 빈 자리").
/// 아래쪽 두 벽(남서·남동)은 카메라 쪽이라 그리지 않으므로 보이는 윗벽 — 북서(하위 x 가 작은 쪽)·북동(하위 y 가 작은 쪽) — 에서 고른다.
/// <list type="bullet">
/// <item>벽 면 = 그 줄에서 처음 걸을 수 있는 하위 칸의 바깥 경계(맵마다 바깥벽 두께가 달라 격자에서 잰다). 문은 하위 칸 두 줄 폭.</item>
/// <item>문 앞이 트여 있어야 한다: 문 두 줄과 양옆 한 줄씩(넷) × 벽 면에서 깊이 <see cref="ClearDepth"/> 칸이 모두 걸을 수 있음 —
/// 안쪽 기둥벽에 둘러싸인 구석(카메라 쪽 벽에 가려 진열대가 안 보임)을 고르지 않게.</item>
/// <item>맵 문(출구·입구 — 포탈 자리 포함, <c>World.Gates</c>)의 칸과 <see cref="GateGap"/> 칸 이상 떨어짐.</item>
/// <item>점수 = 가장 가까운 문 칸까지 거리와 그 벽 끝(모퉁이)까지 거리 중 작은 값 — 큰 것, 같으면 북서 먼저·줄 번호 작은 것(결정적).</item>
/// </list>
/// 자리: 문 = 벽 면 가운데, 상인 = 안쪽 <see cref="StandDepth"/>, 진열대 = <see cref="StallDepth"/>, 손님 = <see cref="FrontDepth"/>(하위 칸 단위).
/// </summary>
public static class ShopDoor
{
    /// <summary>벽 면에서 서는 자리·진열대·손님 자리까지 깊이(하위 칸).</summary>
    public const float StandDepth = 0.9f, StallDepth = 2.7f, FrontDepth = 4.0f;
    /// <summary>문 앞이 트여 있어야 하는 깊이(하위 칸).</summary>
    public const int ClearDepth = 6;
    /// <summary>맵 문 칸과 떨어져야 하는 거리(하위 칸).</summary>
    public const float GateGap = 3f;

    public static ShopPlace? Find(World world)
    {
        if (world.Arena is not { } grid) return null;
        var n = grid.Size;
        ShopPlace? best = null;
        var bestScore = -1f;
        foreach (var side in (ReadOnlySpan<GateSide>)[GateSide.Nw, GateSide.Ne])
        {
            for (var a = 2; a + 2 < n - 1; a++)
            {
                // 문 줄 a·a+1 — 두 줄의 벽 면이 같아야 함
                var face = FirstFloor(grid, side, a);
                if (face < 0 || FirstFloor(grid, side, a + 1) != face) continue;
                if (!Clear(grid, side, a, face) || !InView(grid, side, a, face)) continue;
                var door = side == GateSide.Nw ? new Vector2(face - 0.5f, a + 0.5f) : new Vector2(a + 0.5f, face - 0.5f);
                var near = float.PositiveInfinity;
                foreach (var zone in world.Gates.Values)
                    foreach (var c in zone.Cells)
                        near = MathF.Min(near, Vector2.Distance(door, new Vector2(c.X, c.Y)));
                if (near < GateGap) continue;
                var score = MathF.Min(near, MathF.Min(a - 1, n - 3 - a));
                if (score <= bestScore) continue;
                bestScore = score;
                best = Place(grid.Iso, side, a, face);
            }
        }
        return best;
    }

    /// <summary>줄 <paramref name="a"/> 에서 벽 쪽부터 처음 걸을 수 있는 칸(깊이 방향 번호). 없으면 −1.</summary>
    private static int FirstFloor(ArenaGrid grid, GateSide side, int a)
    {
        for (var d = 0; d < grid.Size / 2; d++)
            if (Walkable(grid, side, a, d)) return d;
        return -1;
    }

    /// <summary>문 앞(줄 a−1..a+2 × 깊이 face..face+ClearDepth−1)이 모두 걸을 수 있음.</summary>
    private static bool Clear(ArenaGrid grid, GateSide side, int a, int face)
    {
        for (var row = a - 1; row <= a + 2; row++)
            for (var d = face; d < face + ClearDepth; d++)
                if (!Walkable(grid, side, row, d)) return false;
        return true;
    }

    /// <summary>
    /// 진열대가 카메라에서 보임: 진열대 칸에서 화면 아래쪽(하위 x·y 가 둘 다 커지는 쪽) <see cref="ViewDepth"/> × <see cref="ViewDepth"/> 칸에 벽·기둥이 없음
    /// — 키 큰 벽이 앞에 서면 진열대·상인이 가린다(2026-11-28 성당 방 d 의 기둥벽 구석에서 본 것).
    /// </summary>
    private static bool InView(ArenaGrid grid, GateSide side, int a, int face)
    {
        var depth = face + (int)MathF.Round(StallDepth);
        var (x0, y0) = side == GateSide.Nw ? (depth, a) : (a, depth);
        for (var y = y0; y < y0 + ViewDepth; y++)
            for (var x = x0; x < x0 + ViewDepth; x++)
                if (!grid.IsWalkable(x, y)) return false;
        return true;
    }

    /// <summary>진열대 앞(화면 아래쪽)에 트여 있어야 하는 칸 수.</summary>
    public const int ViewDepth = 6;

    private static bool Walkable(ArenaGrid grid, GateSide side, int along, int depth) =>
        side == GateSide.Nw ? grid.IsWalkable(depth, along) : grid.IsWalkable(along, depth);

    private static ShopPlace Place(IsoMath iso, GateSide side, int a, int face)
    {
        var along = a + 0.5f;
        var wall = face - 0.5f;
        TileCoord T(float depth, float alongOffset = 0f) =>
            side == GateSide.Nw ? new TileCoord(wall + depth, along + alongOffset) : new TileCoord(along + alongOffset, wall + depth);
        Vector2 At(float depth) => iso.ToWorld(T(depth));
        var door = At(0f);
        var alongDir = Vector2.Normalize(iso.ToWorld(T(0f, 1f)) - door);
        var inward = Vector2.Normalize(At(1f) - door);
        return new ShopPlace(side, a, door, At(StandDepth), At(StallDepth), At(FrontDepth), alongDir, inward);
    }
}
