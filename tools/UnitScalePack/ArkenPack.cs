using DiabloAssetImporter.Imaging;
using static PixelOps;

internal static class ArkenPack
{
    private const string Id = "bosses/skeleton_king";
    private const int Axis = 128 * 4, Foot = 232 * 4;
    private const int Body = 134 * 4;

    public static int Build(string work, string output)
    {
        var meta = new SpriteMeta { Format = SpriteMeta.CurrentFormat, Scale = 4 };
        var tiles = new List<(RgbaImage Image, int X, int Y, SpriteRect[] Rects, int Index)>();
        var actions = new Dictionary<string, SpriteMetaAction>();
        var source = Path.Combine(work, "source");
        var idle = PaintedSheet.Split(Path.Combine(source, "idle.png"), 4, rows: 5);
        var stride = PaintedSheet.Split(Path.Combine(source, "stride.png"), 4, rows: 5);
        var poses = Enumerable.Range(0, 5)
            .Select(d => PaintedSheet.Split(Path.Combine(source, $"king{d}.png"), 4, rows: 6)).ToArray();
        foreach (var (name, start, count) in new[] { ("walk", 0, 8), ("attack", 8, 8), ("special", 16, 4), ("die", 20, 4), ("idle", 0, 4) })
        {
            var rects = new SpriteRect[count * 8];
            actions[name] = new SpriteMetaAction { Cell = new Int2(1024, 1024), Frames = count, Directions = 8, Rects = rects };
            for (int d = 0; d < 5; d++)
            {
                var sheet = poses[d];
                // 같은 방향의 보행·공격·시전·붕괴는 한 모델이다. 지팡이나 쓰러진 자세에 따라 다시 확대하지 않는다.
                var neutral = name == "idle" ? idle.Skip(d * 4).Take(4) : sheet.Take(8);
                var heights = neutral.Select(i => i.Image.Height).Order().ToArray();
                double scale = (double)Body / heights[heights.Length / 2];
                Console.WriteLine($"{name} {d}: {string.Join(",", heights)} × {scale:F3}");
                for (int f = 0; f < count; f++)
                {
                    // 정면과 남서쪽은 원화가 같은 발을 두 번 내딛어 지팡이 쪽 반 주기를 별도 원화로 교체한다.
                    var otherLeg = name == "walk" && d <= 1 && f >= 4;
                    var ink = otherLeg ? stride[d * 4 + f - 4] : name == "idle" ? idle[d * 4 + f] : sheet[start + f];
                    double ratio = otherLeg ? Body / 261.0 : scale;
                    int width = Up4((int)Math.Round(ink.Image.Width * ratio));
                    int height = Up4((int)Math.Round(ink.Image.Height * ratio));
                    int x = Axis - Round4((int)Math.Round(ink.Hip * ratio));
                    int y = Foot - height;
                    if (x < 0 || x + width > Axis * 2 || y < 0)
                        throw new InvalidDataException($"등록 범위 초과 {name}/{d}/{f}");
                    bool flip = d == 4 && name != "idle";
                    tiles.Add((Resize(ink.Image, width, height, flip), flip ? Axis * 2 - width - x : x, y, rects, d * count + f));
                    if (d is > 0 and < 4)
                        tiles.Add((Resize(ink.Image, width, height, true), Axis * 2 - width - x, y, rects, (8 - d) * count + f));
                }
            }
        }
        ArcherPack.Save(meta, actions, tiles, output, Id, 4);
        return ArcherPack.Review(output, Path.Combine(work, "review"), only: Id);
    }
}
