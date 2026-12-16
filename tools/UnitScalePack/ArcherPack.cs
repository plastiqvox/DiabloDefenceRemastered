using System.Security.Cryptography;
using DiabloAssetImporter.Imaging;
using static PixelOps;

internal static class ArcherPack
{
    public static int Build(string source, string destination)
    {
        foreach (var id in new[] { "monsters/archer", "bosses/blackash" })
        {
            bool boss = id == "bosses/blackash";
            var path = Path.Combine(source, "remaster/own", id);
            // 기존 보정표는 78fd2c4의 잘라내기 좌표와 프레임 순서를 기준으로 한다.
            string expected = boss ? "9020784E5B79B3D62FB0ABDA3269D0604BE455713E2BDCDE9A063A647C27EA4C"
                                   : "EECD3B9251E7775333FC120A16DDC9B3451B7646B27471B8EAE7F50281CD2F92";
            if (Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path + ".json"))) != expected)
                throw new InvalidDataException($"{id} 입력 확인 필요. 78fd2c4의 원본을 사용하세요.");
            var meta = SpriteMeta.Read(path + ".json");
            var pages = boss ? [] : Enumerable.Range(0, meta.Pages.Count)
                .Select(i => Png.Decode(File.ReadAllBytes(SpriteMeta.PageFile(path + ".png", i)))).ToArray();
            var tiles = new List<(RgbaImage Image, int X, int Y, SpriteRect[] Rects, int Index)>();
            var actions = new Dictionary<string, SpriteMetaAction>();
            foreach (var (action, clip) in meta.Actions)
            {
                var rects = new SpriteRect[clip.Rects.Count];
                actions.Add(action, clip with { Rects = rects });
                var images = new (RgbaImage Image, int X, int Y)[rects.Length];
                Parallel.For(0, rects.Length, new ParallelOptions { MaxDegreeOfParallelism = 4 }, index =>
                {
                    int dir = index / clip.Frames, f = index % clip.Frames;
                    if (boss)
                    {
                        var cell = new BlackashRig(dir).Pose(action, f, clip.Frames);
                        var b = cell.AlphaBounds() ?? throw new InvalidDataException("빈 포즈");
                        int x = (b.X & ~3) - 4, y = (b.Y & ~3) - 4;
                        images[index] = (cell.Crop(x, y, Up4(b.X + b.W) + 4 - x, Up4(b.Y + b.H) + 4 - y), x, y);
                        return;
                    }
                    var r = clip.Rect(dir, f + 1);
                    var img = pages[r.Page].Crop(r.X, r.Y, r.W, r.H);
                    images[index] = (img, r.Ox, r.Oy);
                    if (action is not ("idle" or "attack")) return;

                    // 활과 화살을 제외한 정수리~발 길이를 걷기에 맞춘다. 프레임별 자동 배율은 금지.
                    int d = Math.Min(dir, 8 - dir);
                    double ratio = d switch { 0 or 4 => .93, 3 => .89, _ => .92 };
                    int foot = 4 * (d switch { 0 or 1 => 148, 4 => 146, _ => 144 });
                    int dy = d == 2 && action == "idle" ? f switch { 4 or 6 or 7 => 7, 5 => 6, 8 => 10, _ => 0 } : 0;
                    int h = Round4((int)Math.Round(r.H * ratio));
                    int top = foot + Round4((int)Math.Round((r.Oy + dy * 4 - foot) * (double)h / r.H));
                    images[index] = (Resize(img, r.W, h, false), r.Ox, top);
                });
                for (int i = 0; i < images.Length; i++)
                    tiles.Add((images[i].Image, images[i].X, images[i].Y, rects, i));
            }
            Save(meta, actions, tiles, destination, id);
        }
        return 0;
    }

    internal static void Save(SpriteMeta meta, Dictionary<string, SpriteMetaAction> actions,
        List<(RgbaImage Image, int X, int Y, SpriteRect[] Rects, int Index)> tiles,
        string destination, string id, int? expectedPages = null)
    {
        var atlas = new Atlas();
        foreach (var t in tiles.OrderByDescending(t => t.Image.Height))
        {
            var a = atlas.Add(t.Image, t.X, t.Y);
            t.Rects[t.Index] = new SpriteRect(a[0], a[1], a[2], a[3], a[4], a[5], a[6]);
        }
        var packed = meta with { Actions = actions, Pages = atlas.Sizes().Select(s => new Int2(s[0], s[1])).ToArray() };
        Console.WriteLine($"{id} {tiles.Count}장 {packed.Pages.Count}페이지");
        if (packed.Pages.Count != (expectedPages ?? meta.Pages.Count))
            throw new InvalidDataException($"{id} 페이지 수가 overlay-own.json과 다릅니다.");
        var errors = packed.Validate();
        if (errors.Count > 0) throw new InvalidDataException(string.Join(", ", errors));
        var high = Enumerable.Range(0, packed.Pages.Count).Select(atlas.Final).ToArray();
        foreach (int factor in new[] { 1, 2, 4 })
        {
            var output = factor == 1 ? high : high.Select(p => BoxDown(p, factor)).ToArray();
            var info = factor == 1 ? packed : packed.Downscale(factor);
            VerifyPackedFrames(info, output);
            if (factor == 2) continue;
            var dest = Path.Combine(destination, factor == 1 ? "remaster/own" : "", id);
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.WriteAllBytes(dest + ".json", AssetJson.Serialize(info));
            for (int i = 0; i < output.Length; i++)
                File.WriteAllBytes(SpriteMeta.PageFile(dest + ".png", i), Png.Encode(output[i]));
        }
    }

    // 발을 (80,136)에 놓은 논리 칸 기준으로 동작을 비교한다.
    public static int Review(string source, string output, bool bossOnly = false, string? only = null)
    {
        Directory.CreateDirectory(output);
        foreach (var id in only is null ? new[] { "monsters/archer", "bosses/blackash" } : [only])
        {
            if (bossOnly && id != "bosses/blackash") continue;
            var path = Path.Combine(source, "remaster/own", id);
            var meta = SpriteMeta.Read(path + ".json");
            var pages = Enumerable.Range(0, meta.Pages.Count)
                .Select(i => Png.Decode(File.ReadAllBytes(SpriteMeta.PageFile(path + ".png", i)))).ToArray();
            foreach (var (action, clip) in meta.Actions)
            {
                int span = clip.Cell.X / meta.Scale;
                int height = id == "bosses/skeleton_king" ? 256 : 124;
                var sheet = new RgbaImage(span * clip.Frames, 8 * height);
                for (int d = 0; d < 8; d++)
                    for (int f = 0; f < clip.Frames; f++)
                    {
                        var r = clip.Rect(d, f + 1);
                        var image = BoxDown(pages[r.Page].Crop(r.X, r.Y, r.W, r.H), 4);
                        sheet.Blit(image, 0, 0, image.Width, image.Height, span * f + r.Ox / 4, height * d + r.Oy / 4 - (height == 124 ? 36 : 0));
                    }
                File.WriteAllBytes(Path.Combine(output, Path.GetFileName(id) + "-" + action + ".png"), Png.Encode(sheet));
            }
        }
        return 0;
    }
}
