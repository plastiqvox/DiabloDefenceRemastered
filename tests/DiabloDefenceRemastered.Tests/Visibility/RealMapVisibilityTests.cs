using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Visibility;

/// <summary>
/// 실제 맵으로 만든 <see cref="VisibilityField"/> (설계서 11.1 WP0a 완료 기준 v0.5·v0.6, 기획 10.3 "시야"). 열린 바닥과 맵 밖은 보스 방 <c>cathedral_arena</c>,
/// 벽 뒤는 무덤실 <c>cathedral_room_g</c>, 창살은 긴 회랑 <c>cathedral_room_b</c> 로 본다. 빛 반경 420, <c>rules.sight</c> 는 실제 <c>rules/sight.json</c>. 하위 칸 좌표.
/// </summary>
public class RealMapVisibilityTests
{
    private static (TestWorld T, VisibilityField F, ArenaGrid A) At(int? tx = null, int? ty = null, string map = "cathedral_arena")
    {
        var t = RealData.World(RealData.Map(map));
        if (tx is { } x && ty is { } y) t.PlaceHero(t.CellCenter(x, y));
        t.Step();
        return (t, t.World.Visibility, t.World.Arena!);
    }

    /// <summary>칸 사이 화면 거리.</summary>
    private static float CellDist(int dx, int dy) => new Vector2(32 * (dx - dy), 16 * (dx + dy)).Length();

    [Fact]
    public void Start_SightCoversOpenFloor_NothingOutsideMap_PillarsDoNotShadow()
    {
        var (t, f, a) = At();
        Assert.True(f.Enabled);
        Assert.Equal(new Int2(20, 20), f.CellOf(t.Hero.Pos));

        // 안쪽 벽이 없으므로 시작 자리에서 빛 반경 안의 바닥은 모두 보인다
        for (var ty = 1; ty < 38; ty++)
            for (var tx = 1; tx < 38; tx++)
                if (CellDist(tx - 20, ty - 20) <= 420f) Assert.True(f.InSight(tx, ty), $"({tx},{ty})");

        // 맵 가운데에서는 둘레 너머(맵 밖)까지 반경이 닿지 않는다 — 보이는 칸은 모두 격자 안
        for (var ty = -VisibilityField.Pad; ty < 40 + VisibilityField.Pad; ty++)
            for (var tx = -VisibilityField.Pad; tx < 40 + VisibilityField.Pad; tx++)
                if (f.InSight(tx, ty)) Assert.True(a.IsInside(tx, ty), $"({tx},{ty})");

        // 화로 기둥 칸은 걷기만 막고 그 뒤도 보인다(기획 열린 질문 22 기본 — 원본대로)
        var (_, near, _) = At(23, 15);
        Assert.True(a.BlocksWalk(26, 12));
        Assert.False(a.BlocksSight(26, 12));
        Assert.True(near.InSight(26, 12));
        Assert.True(near.InSight(28, 10));
    }

    [Fact]
    public void InnerRoomWalls_HideOutsideExceptThroughDoors()
    {
        // 무덤실 한가운데(칸 (16,16)): 안쪽 방(메가 [5..10] = 벽 하위 10·20 줄)의 벽 너머는 가려지고 네 변의 문 틈으로만 내다보인다
        var (t, f, a) = At(map: "cathedral_room_g");
        Assert.Equal(new Int2(16, 16), f.CellOf(t.Hero.Pos));
        Assert.True(a.BlocksSight(11, 10));

        foreach (var (tx, ty) in new[] { (15, 8), (8, 15), (15, 22), (23, 15) }) Assert.True(f.InSight(tx, ty), $"문 너머 ({tx},{ty})");
        foreach (var (tx, ty) in new[] { (11, 8), (8, 11), (19, 8), (8, 19) }) Assert.False(f.InSight(tx, ty), $"벽 뒤 ({tx},{ty})");
        // 바깥 회랑의 네 귀퉁이는 하나도 안 보인다
        foreach (var (x0, y0) in new[] { (1, 1), (22, 1), (1, 22), (22, 22) })
            for (var ty = y0; ty < y0 + 7; ty++)
                for (var tx = x0; tx < x0 + 7; tx++)
                    Assert.False(f.InSight(tx, ty), $"귀퉁이 ({tx},{ty})");
    }

    [Fact]
    public void InFrontOfGrate_SeesThroughGrateCellsOnly()
    {
        // 긴 회랑의 위쪽 벽(ty 10) 바로 아래 (15,14). 창살 36 = "Xw.." → (14,10)·(16,10) 기둥 X, (15,10)·(17,10) 걷기만 w
        var (_, f, a) = At(15, 14, "cathedral_room_b");
        Assert.True(a.BlocksWalk(15, 10));
        Assert.False(a.BlocksSight(15, 10));
        Assert.False(a.BlocksProjectiles(15, 10));
        Assert.True(a.BlocksSight(16, 10));

        Assert.True(f.InSight(15, 10));
        Assert.True(f.InSight(17, 10));
        Assert.True(f.InSight(15, 9));      // 창살 칸 너머
        Assert.True(f.InSight(18, 8));      // 비스듬히 본 옆 창살 너머
        Assert.False(f.InSight(16, 9));     // 기둥 칸 뒤
        Assert.False(f.InSight(12, 8));     // 벽 뒤

        var seen = 0;
        for (var ty = 4; ty < 10; ty++)
            for (var tx = 10; tx < 20; tx++)
                if (f.InSight(tx, ty)) seen++;
        Assert.InRange(seen, 4, 20);        // 벽 너머 60칸 가운데 창으로 보이는 쐐기만
    }

    [Fact]
    public void AtGateNw_OutsideMapNotSeen_PortalGatesHaveNoGap()
    {
        // 뒤 문 gate_nw 진입점 (4, 19.5) → 칸 (4, 20). 2026-11-15 포탈 문: 둘레 벽(x 0 열)에 틈이 없어 맵 밖은 보이지 않는다(예전 문 틈 쐐기 없음)
        var (t, f, a) = At(4, 20);
        Assert.Equal(new Int2(4, 20), f.CellOf(t.Hero.Pos));
        for (var ty = -VisibilityField.Pad; ty < 40 + VisibilityField.Pad; ty++)
            for (var tx = -6; tx < 0; tx++)
                Assert.False(f.InSight(tx, ty), $"({tx},{ty})");
        foreach (var k in new[] { 17, 18, 19, 20, 21, 22 }) Assert.True(a.BlocksSight(0, k), $"(0,{k})");
    }
}
