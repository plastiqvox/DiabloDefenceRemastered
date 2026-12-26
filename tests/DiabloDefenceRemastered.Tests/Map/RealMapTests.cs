using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Map;

/// <summary>
/// 실제 <c>Data/tilesets/l1.json</c>·<c>Data/maps/cathedral_arena.json</c>(WP0a 첫 판, 설계서 11.1 WP0a 완료 기준). 자원 없이 돈다.
/// 13.5-4 배치 쪽(<c>Expand</c>)·13.5-12(타일셋)·13.5-19(<c>ValidateRooms</c> — 하위 칸 ①②·방 영역 포함). WP2 의 80px·반경 14 격자 검사는 그 위에 더한다.
/// </summary>
public class RealMapTests
{
    [Fact]
    public void Reader_RealData_NoErrorsNoWarnings()
    {
        var r = RealData.Maps;
        Assert.True(r.Errors.Count == 0, string.Join("\n", r.Errors));
        Assert.Equal(["l1", "wild"], r.Tilesets.Select(t => t.Id));
        Assert.Contains("cathedral_arena", r.Maps.Select(m => m.Id));   // 작은 방 맵은 Nav/RealRoomMapTests
        Assert.Same(RealData.L1, RealData.Cathedral.Tileset.Def);
    }

    [Fact]
    public void Expand_PassesLayoutAndRoomChecks()
    {
        var map = RealData.Cathedral;
        var errors = new List<LayoutError>();
        var grid = ArenaLayout.TryExpand(map, RealData.L1, errors);
        Assert.NotNull(grid);
        Assert.Empty(errors);
        ArenaLayout.ValidateRooms(map, grid, errors);
        Assert.True(errors.Count == 0, string.Join("\n", errors));

        Assert.Equal(40, grid.Size);
        Assert.Equal(new Vector2(2560, 1408), grid.Iso.BoxSize);
        // 같은 입력 → 같은 해시(가져오기 도구와 게임이 같은 배치)
        Assert.Equal(grid.LayoutHash, ArenaLayout.Expand(map).LayoutHash);
    }

    [Fact]
    public void Tileset_PropsKeysAreNamedTiles_AndOriginValues()
    {
        var ts = RealData.L1;
        var errors = new List<LayoutError>();
        ArenaLayout.ValidateTileset(ts, errors);
        Assert.Empty(errors);
        Assert.Equal(ArenaLayout.NamedTiles(ts), ts.Props.Keys.Order());   // 13.5-12 — 덤프가 아님

        // 원본 SOL 을 읽어 적은 값(설계서 6.11 표 — 벽 메가는 반만 막고, 앞 턱은 넷 다)
        Assert.Equal("X.X.", ts.Props[ts.Pieces["wall_v"]]);
        Assert.Equal("XX..", ts.Props[ts.Pieces["wall_h"]]);
        Assert.Equal("XXX.", ts.Props[ts.Pieces["wall_corner"]]);
        Assert.Equal("x...", ts.Props[ts.Pieces["pillar"]]);      // 기둥: 시야 통과(기획 열린 질문 22 기본)
        Assert.Equal("Xw..", ts.Props[ts.Pieces["grate_h"]]);     // 창살: 기둥 칸 보정 + 걷기만
        Assert.Equal("XXX.", ts.Props[ts.Pieces["blood_wall_corner"]]);
        Assert.Equal("XX..", ts.Props[ts.Pieces["door_closed"]]);   // 닫힌 문 26 = 가로 벽(SOL 로 벽 — 문으로 안 씀)
        Assert.Equal("X...", ts.Props[ts.Pieces["wall_post"]]);     // 작은 모서리 기둥 3(┘ 자리)
        Assert.Equal("X.w.", ts.Props[ts.Pieces["grate_v"]]);     // 세로 창살 35 = 36 의 전치(기둥 칸은 아래 design_diffs)
        Assert.Equal("X.X.", ts.Props[ts.Pieces["door_closed_v"]]); // 닫힌 문 세로 25 = 26 의 전치
        foreach (var t in ts.Floor) Assert.Equal("....", ts.Props[t]);
        var b = ts.Borders["arch_hall"];
        foreach (var t in new[] { b.CornerE, b.EdgeSe, b.CornerS, b.EdgeSw, b.CornerW }) Assert.Equal("XXXX", ts.Props[t]);

        // SOL 오류 보정은 창살 기둥 칸 하나(쓰는 글자가 성질 표와 같음 — ValidateTileset)
        var diff = Assert.Single(ts.SolKnownDiffs);
        Assert.Equal((36, 0, "w", "X"), (diff.Tile, diff.Sub, diff.Sol, diff.Use));
        // 기획 이유로 다르게 둔 칸: 세로 창살 기둥 칸(36 의 기둥 칸과 같게 — 거울판 짝, WP0), 석관 오른쪽 위 칸(2026-11-13 — 거울판 자기 짝 www.)
        Assert.Equal([(35, 0, "w", "X"), (131, 1, ".", "w")], ts.DesignDiffs.Select(d => (d.Tile, d.Sub, d.Sol, d.Use)));
        Assert.Equal([15], ts.Marks[TileMark.Pillar]);
        Assert.Equal([36, 35], ts.Marks[TileMark.Grate]);
        Assert.Equal([26, 25], ts.Marks[TileMark.ClosedDoor]);   // 98 은 피 튄 아치 벽(문 아님, 설계서 13.16)
    }

    [Fact]
    public void Layout_GatesEntriesAndCenter()
    {
        var map = RealData.Cathedral;
        var grid = ArenaLayout.Expand(map);
        // 포탈 문(2026-11-15 사용자 결정 "둘레 문을 없애고 출구·적 입구는 포탈"): 변 가운데 하위 18..21 도 둘레라 막히고, 나가는 자리는 진입점 둘레 바닥
        foreach (var k in new[] { 18, 19, 20, 21 })
        {
            Assert.False(grid.IsWalkable(0, k)); Assert.False(grid.IsWalkable(k, 0));
            Assert.False(grid.IsWalkable(39, k)); Assert.False(grid.IsWalkable(k, 39));
        }
        var zones = GateZones.Compute(map, grid);
        foreach (var e in map.Entries)
            Assert.Contains(zones[e.Id].Cells, c => c == e.InsideTile.Cell);

        // 입구·시작·기준점은 걸을 수 있는 칸, 바깥 시작점은 격자 밖
        foreach (var e in map.Entries)
        {
            Assert.True(grid.IsWalkable(e.InsideTile.Cell.X, e.InsideTile.Cell.Y), e.Id);
            Assert.False(grid.IsInside(e.OutsideTile.Cell.X, e.OutsideTile.Cell.Y), e.Id);
        }
        Assert.Equal(["gate_ne", "gate_nw", "gate_se", "gate_sw"], map.Entries.Select(e => e.Id).Order(StringComparer.Ordinal));
        Assert.True(grid.IsWalkable(map.HeroStart.Tile.Cell.X, map.HeroStart.Tile.Cell.Y));
        foreach (var (id, at) in map.AnchorsTile) Assert.True(grid.IsWalkable(at.Cell.X, at.Cell.Y), id);

        // open_center [7..12] 안은 바닥뿐이고, 화로를 얹는 기둥 둘은 그 바깥 좌우에 선다
        var oc = map.OpenCenter!.Value;
        Assert.Equal(new RectI(7, 7, 13, 13), oc);
        var pillars = new List<Int2>();
        for (var my = 0; my < grid.Size / 2; my++)
            for (var mx = 0; mx < grid.Size / 2; mx++)
                if (grid.MegaTile(mx, my) == RealData.L1.Pieces["pillar"]) pillars.Add(new Int2(mx, my));
                else if (mx >= oc.X0 && mx < oc.X1 && my >= oc.Y0 && my < oc.Y1)
                    Assert.Contains(grid.MegaTile(mx, my), ArenaLayout.FloorTiles(RealData.L1));   // 바닥 변형 장식판 포함
        Assert.Equal([new Int2(13, 6), new Int2(6, 13)], pillars);
    }

    /// <summary>
    /// 보스 방은 개활지다(2026-12-26 사용자 "보스가 있는 맵은 개활지에서 시작하면 좋겠다"): 안쪽 벽과 방이 없고, 가운데에 반지름 12칸이 넘는 빈 원이 있으며,
    /// 가운데에서 네 문까지 가장 큰 보스(반지름 40)가 곧게 달릴 수 있다. 기둥과 석관은 걷기만 막아 보스의 눈과 투사체를 가리지 않는다.
    /// </summary>
    [Theory]
    [InlineData("cathedral_court")]    // 5번 모르덴·7번 이셀라
    [InlineData("cathedral_arena")]    // 9번 아르켄
    public void BossRooms_AreOpenGround(string id)
    {
        var map = RealData.Map(id);
        foreach (var m in map.Mirrored is { } mirror ? new[] { map, mirror } : [map])
        {
            var grid = ArenaLayout.Expand(m);
            Assert.Empty(RoomFloors.Compute(m, grid).Rooms);
            for (var ty = 0; ty < grid.Size; ty++)
                for (var tx = 0; tx < grid.Size; tx++)
                    if (!grid.IsBoundary(tx, ty)) Assert.False(grid.BlocksSight(tx, ty), $"{m.Id} ({tx},{ty}) 안쪽 벽");

            var (radius, at) = WidestCircle(grid);
            Assert.True(radius >= 12f, $"{m.Id} 가장 넓은 빈 원 {radius:0.0}칸");
            Assert.True(Math.Max(Math.Abs(at.X - grid.Size / 2), Math.Abs(at.Y - grid.Size / 2)) <= 5, $"{m.Id} 빈 원이 가운데가 아님 {at}");

            var nav = new Core.Nav.NavWorld(grid, default);
            var r = ResolvedMap.Resolve(m);
            foreach (var e in r.Entries) Assert.True(nav.HasClearLine(r.HeroStart, e.Inside, 40f), $"{m.Id} {e.Id} 로 가는 길이 막힘");
        }
    }

    /// <summary>막힌 칸에 닿지 않는 가장 큰 원의 반지름(하위 칸)과 그 가운데 칸.</summary>
    private static (float Radius, Int2 At) WidestCircle(ArenaGrid grid)
    {
        var blocked = new List<Int2>();
        for (var ty = 0; ty < grid.Size; ty++)
            for (var tx = 0; tx < grid.Size; tx++)
                if (!grid.IsWalkable(tx, ty)) blocked.Add(new Int2(tx, ty));
        var best = (Radius: 0f, At: default(Int2));
        for (var ty = 0; ty < grid.Size; ty++)
            for (var tx = 0; tx < grid.Size; tx++)
            {
                var near = float.MaxValue;
                foreach (var b in blocked) near = Math.Min(near, new Vector2(Math.Max(Math.Abs(b.X - tx) - .5f, 0f), Math.Max(Math.Abs(b.Y - ty) - .5f, 0f)).Length());
                if (near > best.Radius) best = (near, new Int2(tx, ty));
            }
        return best;
    }
}
