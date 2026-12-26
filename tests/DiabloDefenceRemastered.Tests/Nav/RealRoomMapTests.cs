using DiabloDefenceRemastered.Core.Data.Loading;
using DiabloDefenceRemastered.Core.Modules;
using DiabloDefenceRemastered.Core.Nav;
using DiabloDefenceRemastered.Core.Nav.Validation;
using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Nav;

/// <summary>
/// 실제 <c>Data/maps/</c> 의 작은 방 맵(액트 1 대성당 일반·정예 방, 설계서 6.11·11.1 WP5)을 모두 원판·거울판으로 — 자원 없이 돈다.
/// 13.5-4 배치 쪽·13.5-19(<c>ValidateRooms</c>), 길 검사 13.5-4~6·13.5-23 ③(<see cref="NavPathValidator"/>), 10.1 <c>Nav</c> 전수 (a)~(c),
/// 문 넷 진입점(뒤 문 4, 앞 문 N − 6)·시작 = <c>center</c>. 맵을 더하면 목록이 저절로 늘어난다(보스 방 <c>cathedral_arena</c> 는 <see cref="RealMapNavTests"/>).
/// </summary>
public class RealRoomMapTests
{
    /// <summary>작은 방(N ≤ <see cref="RoomMapRules.SmallRoomMaxN"/>) 맵 ID 와 거울판(<c>@m</c>).</summary>
    public static TheoryData<string> MapIds
    {
        get
        {
            var ids = new TheoryData<string>();
            foreach (var m in SmallRooms())
            {
                ids.Add(m.Id);
                if (m.Mirrored is not null) ids.Add(m.Id + "@m");
            }
            return ids;
        }
    }

    private static IEnumerable<MapDef> SmallRooms() =>
        RealData.Maps.Maps.Where(m => m.Size * 2 <= RoomMapRules.SmallRoomMaxN).OrderBy(m => m.Id, StringComparer.Ordinal);

    private static MapDef Get(string id)
    {
        var mirror = id.EndsWith("@m", StringComparison.Ordinal);
        var map = RealData.Maps.Maps.Single(m => m.Id == (mirror ? id[..^2] : id));
        return mirror ? map.Mirrored ?? throw new InvalidOperationException("거울판 없음") : map;
    }

    private static (MapDef Map, NavWorld Nav, Vector2 Hero) Load(string id)
    {
        var map = Get(id);
        return (map, new NavWorld(ArenaLayout.Expand(map), default), ResolvedMap.Resolve(map).HeroStart);
    }

    [Fact]
    public void ActOne_PoolHasAtLeastFiveSmallRooms_AllMirrored_BossArenaKept()
    {
        Assert.True(RealData.Maps.Errors.Count == 0, string.Join("\n", RealData.Maps.Errors));
        var rooms = SmallRooms().Where(m => m.Id.StartsWith("cathedral_room_", StringComparison.Ordinal)).ToList();
        Assert.True(rooms.Count >= 5, $"대성당 작은 방 {rooms.Count}장");
        foreach (var m in rooms) Assert.True(m.Mirrored is not null, $"{m.Id} 거울판 없음");

        // 액트 1 일반 방 풀 = 작은 방 전부(기획 v0.9 V2). 중간 보스 방은 열린 묘정, 보스 방은 cathedral_arena(2026-12-26 "보스 맵은 개활지에서")
        var ctx = GameModules.CreateContext();
        var data = DataLoader.Load(RealData.Dir, ctx.Parts, ctx.Validators);
        Assert.False(data.HasErrors, string.Join("\n", data.Errors));
        var pool = data.Defs.Stages.Get("stage_cathedral").RoomMaps;
        Assert.Equal(rooms.Select(m => m.Id), pool.Normal.Select(m => m.Id).Order(StringComparer.Ordinal));
        Assert.Equal(["cathedral_court"], pool.Elite.Select(m => m.Id));
        Assert.Equal("cathedral_arena", pool.Boss?.Id);
    }

    [Theory, MemberData(nameof(MapIds))]
    public void Expand_LayoutAndRoomChecks_NoErrors(string id)
    {
        var map = Get(id);
        var errors = new List<LayoutError>();
        var grid = ArenaLayout.TryExpand(map, map.Tileset.Def, errors);
        Assert.NotNull(grid);
        Assert.True(errors.Count == 0, string.Join("\n", errors));
        ArenaLayout.ValidateRooms(map, grid, errors);
        Assert.True(errors.Count == 0, string.Join("\n", errors));
        Assert.Equal(32, grid.Size);
    }

    [Theory, MemberData(nameof(MapIds))]
    public void Entries_BackFour_FrontNMinusSix_HeroAtCenter(string id)
    {
        var map = Get(id);
        var n = ArenaLayout.Expand(map).Size;
        var mid = n / 2f - 0.5f;
        var e = map.Entries.ToDictionary(x => x.Id, x => x.InsideTile);
        Assert.Equal(["gate_ne", "gate_nw", "gate_se", "gate_sw"], e.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(new TileCoord(4, mid), e["gate_nw"]);
        Assert.Equal(new TileCoord(mid, 4), e["gate_ne"]);
        Assert.Equal(new TileCoord(n - 6, mid), e["gate_se"]);
        Assert.Equal(new TileCoord(mid, n - 6), e["gate_sw"]);
        Assert.Equal(new TileCoord(mid, mid), map.HeroStart.Tile);
        Assert.Equal(new TileCoord(mid, mid), map.AnchorsTile[RoomMapRules.CenterAnchor]);
    }

    [Theory, MemberData(nameof(MapIds))]
    public void D_PathChecks_NoErrors(string id)
    {
        var errors = NavPathValidator.Check(Get(id));
        Assert.True(errors.Count == 0, string.Join("\n", errors));
    }

    [Theory, MemberData(nameof(MapIds))]
    public void A_FollowDir_ReachesStartWithoutLoops(string id)
    {
        var (_, nav, hero) = Load(id);
        NavExhaustive.FollowDirReachesStart(nav, hero);
    }

    [Theory, MemberData(nameof(MapIds))]
    public void B_PointUnits_ReachHero(string id)
    {
        var (_, nav, hero) = Load(id);
        var failed = NavExhaustive.PointUnitsFailing(nav, hero);
        Assert.True(failed.Count == 0, $"{failed.Count}칸이 시간 한계 안에 못 옴(첫 칸 중심 {(failed.Count > 0 ? nav.Grid.Center(failed[0]) : default)})");
    }

    [Theory, MemberData(nameof(MapIds))]
    public void C_HeroAtCornersPillarsAndRooms_AllPassableReached(string id)
    {
        var (map, nav, hero) = Load(id);
        NavExhaustive.AllSpotsReachSameCells(nav, hero, NavExhaustive.HeroSpots(map));
    }

    /// <summary>둘레와 나란한 곧은 벽 줄로 보는 최소 길이(하위 칸 4 = 메가 2). ┌┘ 계단꼴 한 마디(하위 3칸)는 줄로 보지 않는다.</summary>
    public const int ParallelRunCells = 4;

    /// <summary>안쪽 벽 줄과 나란한 둘레 사이 최소 거리(하위 칸 10 = 메가 5). 벽 높이(<c>column_height</c> 160px)가 메가 5칸 물러난 화면 거리(5 × 32px)와 같다.</summary>
    public const int ParallelGapCells = 10;

    /// <summary>
    /// 둘레 나란한 벽 금지(방 구조 개편 1단계, 기획 40절 — 2026-11-18 사용자 "벽이 이중으로 있는 거 이상하다"): 둘레가 아닌 벽 칸(걷기 막힘 + 시야 막힘, 또는 창살 칸)이
    /// 가로·세로로 <see cref="ParallelRunCells"/> 칸 넘게 곧게 이어지면, 그 줄과 나란한 둘레(그 줄에서 수직으로 걸어 처음 닿는 둘레 칸)까지 <see cref="ParallelGapCells"/> 칸 이상 떨어져야 한다.
    /// 안쪽 벽끼리 나란한 것(회랑)은 막지 않는다(사용자 "중간에 길게 나란히 있는 벽은 괜찮다").
    /// 2026-11-18 사용자 결정(기획 42절): <b>뒷벽(아치 벽 — nw 변 x = 0·ne 변 y = 0)만</b> 본다. 앞 턱(흙 — se·sw 변)은 낮아 두 겹 벽으로 보이지 않아 풀었다(둘레에 닿지 않기 40.8 은 그대로).
    /// </summary>
    [Theory, MemberData(nameof(MapIds))]
    public void InnerWalls_NotParallelNearBorder(string id)
    {
        var grid = ArenaLayout.Expand(Get(id));
        var grates = grid.Tileset.Marks.TryGetValue(TileMark.Grate, out var g) ? g.ToHashSet() : new HashSet<int>();
        var n = grid.Size;
        bool Wall(int tx, int ty) =>
            grid.IsInside(tx, ty) && !grid.IsBoundary(tx, ty) && grid.BlocksWalk(tx, ty)
            && (grid.BlocksSight(tx, ty) || grates.Contains(grid.MegaTile(tx / 2, ty / 2)));
        int ToBorder(int tx, int ty, int dx, int dy)
        {
            for (var k = 1; k < n; k++)
                if (grid.IsBoundary(tx + dx * k, ty + dy * k) && grid.BlocksWalk(tx + dx * k, ty + dy * k)) return k;
            return int.MaxValue;
        }

        var problems = new List<string>();
        foreach (var horizontal in new[] { true, false })
            for (var line = 0; line < n; line++)
            {
                var start = -1;
                for (var k = 0; k <= n; k++)
                {
                    var (tx, ty) = horizontal ? (k, line) : (line, k);
                    if (k < n && Wall(tx, ty)) { if (start < 0) start = k; continue; }
                    if (start >= 0 && k - start >= ParallelRunCells)
                    {
                        var gap = int.MaxValue;
                        for (var j = start; j < k; j++)
                        {
                            var (cx, cy) = horizontal ? (j, line) : (line, j);
                            var (px, py) = horizontal ? (0, 1) : (1, 0);
                            gap = Math.Min(gap, ToBorder(cx, cy, -px, -py));   // 뒷벽 쪽(−x·−y)만
                        }
                        if (gap < ParallelGapCells)
                            problems.Add($"{(horizontal ? "가로" : "세로")} 벽 줄 {(horizontal ? $"ty={line} tx={start}..{k - 1}" : $"tx={line} ty={start}..{k - 1}")}: 나란한 뒷벽까지 하위 {gap}칸(< {ParallelGapCells})");
                    }
                    start = -1;
                }
            }
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    /// <summary>
    /// 안쪽 벽은 둘레에 닿지 않는다(2026-11-18 사용자 "벽이 잘려 보인다" — 앞 흙 턱까지 뻗은 짧은 벽): 앞 턱은 맵 끝에서 어둠으로 흐리게 구워져,
    /// 턱에 닿은 벽(턱 끝 조각 <c>dirt_h_end</c>·<c>dirt_v_end</c>)은 마감 없이 단면째 잘린 것처럼 보였다. 벽 끝은 마감 기둥(<c>wall_cap</c>)으로 닫고 둘레와 띄운다.
    /// 둘레가 아닌 벽 칸(<see cref="InnerWalls_NotParallelNearBorder"/> 와 같은 정의)의 네 이웃에 둘레 막힌 칸이 있으면 실패.
    /// </summary>
    [Theory, MemberData(nameof(MapIds))]
    public void InnerWalls_DoNotTouchBorder(string id)
    {
        var grid = ArenaLayout.Expand(Get(id));
        var grates = grid.Tileset.Marks.TryGetValue(TileMark.Grate, out var g) ? g.ToHashSet() : new HashSet<int>();
        var n = grid.Size;
        bool Wall(int tx, int ty) =>
            grid.IsInside(tx, ty) && !grid.IsBoundary(tx, ty) && grid.BlocksWalk(tx, ty)
            && (grid.BlocksSight(tx, ty) || grates.Contains(grid.MegaTile(tx / 2, ty / 2)));
        bool Border(int tx, int ty) => grid.IsInside(tx, ty) && grid.IsBoundary(tx, ty) && grid.BlocksWalk(tx, ty);

        var problems = new List<string>();
        for (var ty = 0; ty < n; ty++)
            for (var tx = 0; tx < n; tx++)
                if (Wall(tx, ty) && (Border(tx + 1, ty) || Border(tx - 1, ty) || Border(tx, ty + 1) || Border(tx, ty - 1)))
                    problems.Add($"벽 칸 ({tx},{ty}) 메가 [{tx / 2},{ty / 2}] 이 둘레에 닿음");
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }
}
