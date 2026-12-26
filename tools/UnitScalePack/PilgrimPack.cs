using System.Text.Json.Nodes;
using DiabloAssetImporter.Imaging;
using static PixelOps;

// 순례자 셋의 시트. 작업 폴더의 <차림>/s/<동작><장>_<방향>.png(3배, 알파를 곱하지 않음)와 칸 안 자리 .json 을 여덟 방향 모두 따로 담는다.
// 그림을 만드는 순서는 tools/PilgrimSprites/README.md 에 있다.
internal static class PilgrimPack
{
    // 후려치기, 휘두르기, 쓰러짐은 팔다리가 멀리 나가 칸이 넓다. 발은 칸 가로 가운데, 위에서 136px
    private static readonly (string Name, int Count, bool Wide)[] Moves =
    [
        ("idle", 12, false), ("walk", 24, false), ("attack", 24, true), ("cast", 24, false), ("swing", 32, true), ("hit", 6, false),
        ("gaze", 12, false), ("notice", 12, false), ("pray", 12, false), ("rise", 14, false), ("die", 16, true),
    ];
    private const int Scale = AssetScale.Block, WideWidth = 240, WideHeight = 208, Width = 160, Height = 192;

    public static int Build(string work, string output, string[] looks)
    {
        foreach (var look in looks) Pack(Path.Combine(work, look, "s"), Path.Combine(output, "monsters", $"pilgrim_{look}{BlockImage.Extension}"));
        return 0;
    }

    private static void Pack(string source, string path)
    {
        var cells = (from move in Moves
                     from dir in Enumerable.Range(0, 8)
                     from frame in Enumerable.Range(0, move.Count)
                     select (move, dir, frame)).AsParallel().AsOrdered().Select(c => Cell(source, c.move, c.dir, c.frame)).ToArray();
        var atlas = new Atlas();
        var rects = new SpriteRect[cells.Length];
        foreach (int i in Enumerable.Range(0, cells.Length).OrderByDescending(i => cells[i].Tile.Height).ThenBy(i => i))
        {
            var r = atlas.Add(cells[i].Tile, cells[i].X, cells[i].Y);
            rects[i] = new(r[0], r[1], r[2], r[3], r[4], r[5], r[6]);
        }
        var actions = new Dictionary<string, SpriteMetaAction>();
        int at = 0;
        foreach (var move in Moves)
        {
            actions[move.Name] = new()
            {
                Cell = move.Wide ? new(WideWidth * Scale, WideHeight * Scale) : new(Width * Scale, Height * Scale),
                Directions = 8, Frames = move.Count, Rects = rects[at..(at += 8 * move.Count)],
            };
        }
        var meta = new SpriteMeta
        {
            Format = SpriteMeta.CurrentFormat, Scale = Scale, Actions = actions,
            Pages = atlas.Sizes().Select(size => new Int2(size[0], size[1])).ToArray(),
        };
        if (meta.Validate() is { Count: > 0 } errors) throw new InvalidDataException($"{path}: {errors[0]}");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(SpriteMeta.MetaFile(path), AssetJson.Serialize(meta));
        long bytes = 0;
        for (int i = 0; i < meta.Pages.Count; i++)
        {
            var page = atlas.Final(i);
            var (blocks, error) = BlockEncoder.Encode(page);
            var packed = BlockImage.Pack(blocks, page.Width, page.Height);
            File.WriteAllBytes(SpriteMeta.PageFile(path, i), packed);
            bytes += packed.Length;
            Console.WriteLine($"{Path.GetFileName(path)} {i + 1}쪽 {10 * Math.Log10(255 * 255 / error):F1}dB");
        }
        Console.WriteLine($"{Path.GetFileName(path)} {cells.Length}칸, {meta.Pages.Count}쪽, {bytes / 1e6:F1}MB, 그래픽 메모리 {meta.Pages.Sum(p => (long)p.X * p.Y) / 1e6:F0}MB");
    }

    // 한 블록에 두 칸이 섞이지 않게 4픽셀 단위로 자른다.
    private static (RgbaImage Tile, int X, int Y) Cell(string source, (string Name, int Count, bool Wide) move, int dir, int frame)
    {
        var name = Path.Combine(source, $"{move.Name}{frame:00}_{dir}");
        var image = Png.Decode(File.ReadAllBytes(name + ".png"));
        var place = JsonNode.Parse(File.ReadAllText(name + ".json"))!["at"]!.AsArray();
        var (x, y, w, h) = image.AlphaBounds() ?? throw new InvalidDataException(name + " 빈 칸");
        int cellWidth = (move.Wide ? WideWidth : Width) * Scale, cellHeight = (move.Wide ? WideHeight : Height) * Scale;
        int left = place[1]!.GetValue<int>() + x - (move.Wide ? 0 : (WideWidth - Width) / 2 * Scale), top = place[0]!.GetValue<int>() + y;
        if (left < 2 || top < 2 || left + w > cellWidth - 2 || top + h > cellHeight - 2)
            throw new InvalidDataException($"{name} 칸 밖으로 나감: {left},{top} {w}×{h} / {cellWidth}×{cellHeight}");
        int width = (w + 4 + 3) / 4 * 4, height = (h + 4 + 3) / 4 * 4;
        int ox = Math.Min(left - 2, cellWidth - width), oy = Math.Min(top - 2, cellHeight - height);
        var tile = new RgbaImage(width, height);
        tile.Blit(image, x, y, w, h, left - ox, top - oy);
        return (tile, ox, oy);
    }
}
