using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Map;

/// <summary>미니맵 지형(방 구조 개편 1단계, 기획 40.7): 칸 종류와 굵게 칠하기. 실제 맵 B "긴 회랑"(벽·창살·기둥·석관이 다 있음)으로, 자원 없이 돈다.</summary>
public class MinimapTerrainTests
{
    private static ArenaGrid B() => ArenaLayout.Expand(RealData.Maps.Maps.Single(m => m.Id == "cathedral_room_b"));

    [Fact]
    public void Classify_WallGrateBarPillarTombBorderFloor()
    {
        var g = B();
        Assert.Equal(MinimapKind.Wall, MinimapTerrain.Classify(g, 12, 10));      // 가로 벽 [6,5] 위 줄
        Assert.Equal(MinimapKind.Wall, MinimapTerrain.Classify(g, 14, 10));      // 창살 [7,5] 기둥 칸(시야 막힘)
        Assert.Equal(MinimapKind.WalkOnly, MinimapTerrain.Classify(g, 15, 10));  // 창살 철책 칸(걷기만)
        Assert.Equal(MinimapKind.Pillar, MinimapTerrain.Classify(g, 6, 6));      // 기둥 [3,3]
        Assert.Equal(MinimapKind.WalkOnly, MinimapTerrain.Classify(g, 24, 6));   // 석관 [12,3]
        Assert.Equal(MinimapKind.Border, MinimapTerrain.Classify(g, 0, 10));     // 뒤 아치 벽(nw 변)
        Assert.Equal(MinimapKind.Border, MinimapTerrain.Classify(g, 31, 10));    // 앞 흙 턱(se 변)
        Assert.Equal(MinimapKind.Floor, MinimapTerrain.Classify(g, 16, 16));
        Assert.Equal(MinimapKind.Outside, MinimapTerrain.Classify(g, -1, 3));
    }

    [Fact]
    public void Render_StrokeThickensWallsOverFloor_CornersOutside_Deterministic()
    {
        var g = B();
        var (w, h) = ((int)g.Iso.BoxSize.X / 8, (int)g.Iso.BoxSize.Y / 8);
        var thin = MinimapTerrain.Render(g, w, h, default);
        var thick = MinimapTerrain.Render(g, w, h, new MinimapStroke(0.35f, 0.55f, 0.3f, 0.25f));
        int Count(MinimapKind[] a, MinimapKind k) => a.Count(x => x == k);

        Assert.True(Count(thick, MinimapKind.Wall) >= 1.6 * Count(thin, MinimapKind.Wall), $"벽 {Count(thin, MinimapKind.Wall)} → {Count(thick, MinimapKind.Wall)}");
        Assert.True(Count(thick, MinimapKind.Border) > Count(thin, MinimapKind.Border));
        Assert.True(Count(thick, MinimapKind.Floor) < Count(thin, MinimapKind.Floor));
        Assert.Equal(MinimapKind.Outside, thick[0]);                             // 외곽 상자 왼쪽 위 = 마름모 밖
        Assert.Equal(MinimapKind.Outside, thick[w * h - 1]);
        Assert.Equal(thick, MinimapTerrain.Render(g, w, h, new MinimapStroke(0.35f, 0.55f, 0.3f, 0.25f)));

        // 막힌 칸 가운데 픽셀은 늘 그 칸 종류(굵기와 상관없이 — 더 뒤 종류가 덮을 때만 다름)
        for (var ty = 0; ty < g.Size; ty++)
            for (var tx = 0; tx < g.Size; tx++)
            {
                var k = MinimapTerrain.Classify(g, tx, ty);
                if (k <= MinimapKind.Floor) continue;
                var c = g.Iso.CellCenter(tx, ty);
                var px = thick[(int)(c.Y / 8) * w + (int)(c.X / 8)];
                Assert.True(px >= k, $"칸 ({tx},{ty}) {k} 의 가운데 픽셀이 {px}");
            }
    }
}
