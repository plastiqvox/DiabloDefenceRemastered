namespace DiabloDefenceRemastered.Core.Map;

/// <summary>미니맵 지형 픽셀 종류(뒤가 앞을 덮는다 — 굵기를 늘린 벽이 바닥을 덮고, 둘레가 맨 위).</summary>
public enum MinimapKind : byte
{
    /// <summary>맵 바깥 마름모 밖(투명).</summary>
    Outside,
    /// <summary>걸을 수 있는 칸.</summary>
    Floor,
    /// <summary>걷기만 막는 칸(창살 철책·석관 — 시야·투사체는 지남).</summary>
    WalkOnly,
    /// <summary>걷기·투사체를 막고 시야는 지나는 칸(기둥).</summary>
    Pillar,
    /// <summary>걷기·시야를 막는 둘레가 아닌 칸(안쪽 벽·벽 끝 기둥·닫힌 문·창살 기둥).</summary>
    Wall,
    /// <summary>둘레(뒤 아치 벽·앞 흙 턱)의 막힌 칸.</summary>
    Border,
}

/// <summary>종류마다 칸 둘레로 넓히는 굵기(하위 칸 단위 — 칸 가장자리에서 이만큼 바깥까지 그 종류로 칠한다). 0 이면 칸 그대로.</summary>
public readonly record struct MinimapStroke(float Wall, float Border, float Pillar, float WalkOnly)
{
    public float Of(MinimapKind kind) => kind switch
    {
        MinimapKind.Wall => Wall,
        MinimapKind.Border => Border,
        MinimapKind.Pillar => Pillar,
        MinimapKind.WalkOnly => WalkOnly,
        _ => 0f,
    };
}

/// <summary>
/// 미니맵 지형 (방 구조 개편 1단계, 기획 40.7 — 2026-11-18 사용자 "텅 빈 방" 느낌을 미니맵에서 받음). 배치 격자(<see cref="ArenaGrid"/>)만으로 픽셀마다 종류를 정한다 — 원작 그림을 쓰지 않는다.
/// L1 벽 메가는 하위 한 줄만 막아 벽이 미니맵에서 1~2px 선이 되므로, 막힌 칸을 종류마다 <see cref="MinimapStroke"/> 만큼 넓혀 굵게 칠한다(바닥만 덮고 충돌은 그대로).
/// 색·굵기·해상도는 게임 쪽 <c>MinimapStyle</c> 한 곳.
/// </summary>
public static class MinimapTerrain
{
    /// <summary>하위 칸 하나의 종류(격자 밖은 <see cref="MinimapKind.Outside"/>).</summary>
    public static MinimapKind Classify(ArenaGrid grid, int tx, int ty)
    {
        ArgumentNullException.ThrowIfNull(grid);
        if (!grid.IsInside(tx, ty)) return MinimapKind.Outside;
        if (!grid.BlocksWalk(tx, ty)) return MinimapKind.Floor;
        if (grid.IsBoundary(tx, ty)) return MinimapKind.Border;
        if (grid.BlocksSight(tx, ty)) return MinimapKind.Wall;
        return grid.BlocksProjectiles(tx, ty) ? MinimapKind.Pillar : MinimapKind.WalkOnly;
    }

    /// <summary>
    /// 외곽 상자를 <paramref name="width"/>×<paramref name="height"/> 픽셀로 나눠 픽셀 가운데 월드 점의 종류(행 우선). 맵 마름모 안은 바닥이고,
    /// 둘레 3×3 칸 중 막힌 칸이 그 굵기 안에 있으면(칸 사각형까지 하위 칸 좌표 거리) 더 뒤 종류로 덮는다 — 둘레의 굵기는 마름모 밖까지 칠한다.
    /// </summary>
    public static MinimapKind[] Render(ArenaGrid grid, int width, int height, MinimapStroke stroke)
    {
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        var n = grid.Size;
        var kinds = new MinimapKind[n * n];
        for (var ty = 0; ty < n; ty++)
            for (var tx = 0; tx < n; tx++)
                kinds[ty * n + tx] = Classify(grid, tx, ty);

        var iso = grid.Iso;
        var box = iso.BoxSize;
        var sx = box.X / width;
        var sy = box.Y / height;
        var result = new MinimapKind[width * height];
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                var p = new Vector2((x + 0.5f) * sx, (y + 0.5f) * sy);
                var t = iso.ToTile(p);
                var best = iso.IsInsideMap(p) ? MinimapKind.Floor : MinimapKind.Outside;
                var c = t.Cell;
                for (var qy = c.Y - 1; qy <= c.Y + 1; qy++)
                    for (var qx = c.X - 1; qx <= c.X + 1; qx++)
                    {
                        if ((uint)qx >= (uint)n || (uint)qy >= (uint)n) continue;
                        var k = kinds[qy * n + qx];
                        if (k <= best || k == MinimapKind.Floor) continue;
                        var dx = MathF.Max(0f, MathF.Abs(t.Tx - qx) - 0.5f);
                        var dy = MathF.Max(0f, MathF.Abs(t.Ty - qy) - 0.5f);
                        var reach = stroke.Of(k);
                        if (dx * dx + dy * dy <= reach * reach) best = k;
                    }
                result[y * width + x] = best;
            }
        return result;
    }
}
