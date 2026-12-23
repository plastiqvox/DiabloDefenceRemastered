using DiabloAssetImporter.Imaging;
using static PixelOps;

// 보행만 기존 페이지 뒤에 반 걸음씩 끼워 넣는다. 원화·다른 동작의 픽셀과 등록 좌표는 이동하지 않는다.
internal static class CryptWalkPack
{
    public static int Build(string source, string output)
    {
        foreach (var id in new[] { "monsters/bone", "monsters/guard", "monsters/archer", "monsters/captain", "bosses/skeleton_king" })
            Extend(source, output, id);
        return 0;
    }

    // 측면에서 두 정강이가 교차할 때는 넓게 디딘 원화를 기준으로 삼는다.
    // 무릎 아래부터 좌우 발은 별도로 움직여, 뒤로 빠지는 발이 반대쪽 다리로 빨려들지 않게 한다.
    private static RgbaImage SideStep(RgbaImage a, RgbaImage b, int step, bool guard)
    {
        // 4배 원화에서 앞발·뒷발의 중간 착지점까지 이동할 거리와 들리는 발의 높이
        var (front, rear, lift) = (guard, step) switch
        {
            (true, 0) => (24, 18, 9),
            (true, 3) => (36, 34, 3),
            (true, 5) => (22, 38, 0),
            (true, 8) => (33, 9, 0),
            (false, 0) => (21, 15, 11),
            (false, 3) => (41, 10, 8),
            (false, 5) => (20, 18, 3),
            (false, 8) => (37, 13, 0),
            _ => throw new ArgumentOutOfRangeException(nameof(step))
        };
        if (step is 3 or 8) (a, b) = (b, a);
        return CryptCadencePack.Between(a, b, adjust: (x, y, dx, dy) =>
        {
            double hip = Ease((y - 380) / 58.0);
            double shin = Ease((y - 420) / 100.0);
            double back = Ease((x - (guard ? 314 : 300)) / 32.0);
            return (dx * (1 - hip) + shin * (front - back * (front + rear)),
                dy * (1 - hip) - shin * back * lift);
        });

        static double Ease(double t)
        {
            t = Math.Clamp(t, 0, 1);
            return t * t * (3 - 2 * t);
        }
    }

    private static void Extend(string source, string output, string id)
    {
        var stem = Path.Combine(source, "remaster/own", id);
        var meta = SpriteMeta.Read(stem + ".json");
        var walk = meta.Actions["walk"];
        int n = walk.Frames;
        if (meta.Scale != 4 || walk.Directions != 8 || n != (id is "monsters/guard" or "monsters/bone" ? 10 : 8))
            throw new InvalidDataException($"{id} 원본 보행 시트 필요");
        var pages = walk.Rects.Select(r => r.Page).Distinct().ToDictionary(i => i,
            i => Png.Decode(File.ReadAllBytes(SpriteMeta.PageFile(stem + ".png", i))));
        var keys = walk.Rects.Take(n * 5).Select(r =>
        {
            var cell = new RgbaImage(walk.Cell.X, walk.Cell.Y);
            cell.Blit(pages[r.Page], r.X, r.Y, r.W, r.H, r.Ox, r.Oy);
            return cell;
        }).ToArray();

        var mids = new RgbaImage[keys.Length];
        Parallel.For(0, mids.Length, new ParallelOptions { MaxDegreeOfParallelism = 6 }, i =>
        {
            int next = i % n == n - 1 ? i - n + 1 : i + 1;
            mids[i] = n == 10 && i / n == 2 && i % n is 0 or 3 or 5 or 8
                ? SideStep(keys[i], keys[next], i % n, id == "monsters/guard")
                : CryptCadencePack.Between(keys[i], keys[next]);
        });
        var atlas = new Atlas();
        var rects = new SpriteRect[walk.Rects.Count * 2];
        for (int i = 0; i < walk.Rects.Count; i++) rects[i * 2] = walk.Rects[i];
        foreach (int i in Enumerable.Range(0, mids.Length).OrderByDescending(i => mids[i].AlphaBounds()!.Value.H))
        {
            var frame = mids[i];
            var (l, t, w, h) = frame.AlphaBounds()!.Value;
            int x = (l & ~3) - 4, y = (t & ~3) - 4;
            int width = Up4(l + w) + 4 - x, height = Up4(t + h) + 4 - y;
            if (x < 0 || y < 0 || x + width > frame.Width || y + height > frame.Height)
                throw new InvalidDataException($"{id}/{i} 보행 범위 초과");
            int d = i / n;
            var tile = frame.Crop(x, y, width, height);
            Add(d, tile, x);
            if (d is > 0 and < 4) Add(8 - d, Resize(tile, width, height, true), frame.Width - x - width);

            void Add(int dir, RgbaImage image, int left)
            {
                var r = atlas.Add(image, left, y);
                rects[(dir * n + i % n) * 2 + 1] = new(meta.Pages.Count + r[0], r[1], r[2], r[3], r[4], r[5], r[6]);
            }
        }

        var actions = meta.Actions.ToDictionary();
        actions["walk"] = walk with { Frames = n * 2, Rects = rects };
        var expanded = meta with
        {
            Actions = actions,
            Pages = [..meta.Pages, ..atlas.Sizes().Select(s => new Int2(s[0], s[1]))]
        };
        foreach (int factor in new[] { 1, 2, 4 })
        {
            var scaled = expanded.Downscale(factor);
            if (scaled.Validate().Count > 0) throw new InvalidDataException(id);
            if (factor == 2) continue;
            var dest = Path.Combine(output, factor == 1 ? "remaster/own" : "", id);
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.WriteAllBytes(dest + ".json", AssetJson.Serialize(scaled));
            for (int i = 0; i < atlas.Pages.Count; i++)
            {
                var page = atlas.Final(i);
                var file = SpriteMeta.PageFile(dest + ".png", meta.Pages.Count + i);
                File.WriteAllBytes(file, Png.Encode(factor == 1 ? page : BoxDown(page, factor)));
            }
        }
        Console.WriteLine($"{id} {n} → {2*n}, {meta.Pages.Count} → {expanded.Pages.Count}페이지");
    }
}
