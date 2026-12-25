using DiabloAssetImporter.Imaging;
using static PixelOps;

// 보행과 한 페이지에 있던 다른 동작은 원래 픽셀과 등록 좌표를 그대로 옮긴다.
internal static class CryptWalkPack
{
    public static int Build(string source, string output)
    {
        foreach (var id in new[] { "monsters/bone", "monsters/guard", "monsters/archer", "monsters/captain", "bosses/skeleton_king" })
            Repack(source, output, id);
        return 0;
    }

    private static void Repack(string source, string output, string id)
    {
        var paint = new CryptPaint(source, "remaster/own/" + id, "walk");
        var meta = paint.Meta;
        var walk = paint.Clip;
        int n = walk.Frames / 2;
        if (meta.Scale != 4 || walk.Frames != (id is "monsters/guard" or "monsters/bone" ? 20 : 16))
            throw new InvalidDataException($"{id} 보행 기준 확인 필요");

        string name = Path.GetFileName(id);
        paint.Paint("step-" + name, [.. Enumerable.Range(0, n).Select(i => 2 * i)]);
        paint.Paint("walk-" + name, [.. Enumerable.Range(0, n).Select(i => 2 * i + 1)]);
        var pages = walk.Rects.Select(r => r.Page).Distinct().Order().ToArray();
        var tiles = new List<(string Action, int Index, RgbaImage Image, int Left, int Top)>();
        for (int d = 0; d < 5; d++)
        for (int i = 0; i < walk.Frames; i++)
        {
            var frame = paint.Cell(d, i);
            var (l, t, w, h) = frame.AlphaBounds()!.Value;
            int x = (l & ~3) - 4, y = (t & ~3) - 4;
            int width = Up4(l + w) + 4 - x, height = Up4(t + h) + 4 - y;
            if (x < 0 || y < 0 || x + width > frame.Width || y + height > frame.Height)
                throw new InvalidDataException($"{id}/{d}/{i} 보행 범위 초과");
            var tile = frame.Crop(x, y, width, height);
            tiles.Add(("walk", d * walk.Frames + i, tile, x, y));
            if (d is > 0 and < 4)
                tiles.Add(("walk", (8 - d) * walk.Frames + i, Resize(tile, width, height, true), frame.Width - x - width, y));
        }

        var rects = meta.Actions.ToDictionary(k => k.Key, k => k.Value.Rects.ToArray());
        foreach (var (action, list) in rects)
        {
            if (action == "walk") continue;
            for (int i = 0; i < list.Length; i++)
            {
                var r = list[i];
                if (!r.IsEmpty && pages.Contains(r.Page))
                    tiles.Add((action, i, paint.Crop(r), r.Ox, r.Oy));
            }
        }

        // 높이순으로 나눈 뒤 기존 페이지에 분산해 로딩 목록과 나머지 페이지를 유지한다.
        var sizes = meta.Pages.ToArray();
        var outputPages = new Dictionary<int, RgbaImage>();
        var ordered = tiles.OrderByDescending(t => t.Image.Height).ToArray();
        for (int i = 0; i < pages.Length; i++)
        {
            int page = pages[i];
            var atlas = new Atlas();
            for (int j = i; j < ordered.Length; j += pages.Length)
            {
                var t = ordered[j];
                var r = atlas.Add(t.Image, t.Left, t.Top);
                if (r[0] != 0) throw new InvalidDataException($"{id} 보행 페이지 {page} 용량 초과");
                rects[t.Action][t.Index] = new(page, r[1], r[2], r[3], r[4], r[5], r[6]);
            }
            var pixels = atlas.Final(0);
            outputPages.Add(page, pixels);
            sizes[page] = new(pixels.Width, pixels.Height);
        }
        var expanded = meta with
        {
            Actions = meta.Actions.ToDictionary(k => k.Key, k => k.Value with { Rects = rects[k.Key] }),
            Pages = sizes
        };
        foreach (int factor in new[] { 1, 2, 4 })
        {
            var scaled = expanded.Downscale(factor);
            if (scaled.Validate().Count > 0) throw new InvalidDataException(id);
            if (factor == 2) continue;
            var dest = Path.Combine(output, factor == 1 ? "remaster/own" : "", id);
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.WriteAllBytes(dest + ".json", AssetJson.Serialize(scaled));
            foreach (var (page, pixels) in outputPages)
            {
                var file = SpriteMeta.PageFile(dest + ".png", page);
                File.WriteAllBytes(file, Png.Encode(factor == 1 ? pixels : BoxDown(pixels, factor)));
            }
        }
        Console.WriteLine($"{id} 보행 8방향 × {walk.Frames}장 교체");
    }
}
