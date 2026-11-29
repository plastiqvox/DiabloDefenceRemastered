using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using DiabloAssetImporter.Imaging;
using DiabloDefenceRemastered.Core.Data.Json;

if (args.Length != 2) { Console.Error.WriteLine("LootSpritePack <game project> <work folder>"); return 64; }
var project = Path.GetFullPath(args[0]);
var work = Path.GetFullPath(args[1]);
var output = Path.Combine(work, "pack");
var report = new JsonArray();
var files = new JsonArray();
var json = new JsonSerializerOptions { WriteIndented = true };
foreach (var job in JsonNode.Parse(File.ReadAllText(Path.Combine(work, "frames.json")))!.AsArray())
{
    var id = job!["id"]!.GetValue<string>();
    var stem = job["file"]!.GetValue<string>();
    int count = job["frames"]!.GetValue<int>(), cols = job["cols"]!.GetValue<int>(), rows = job["rows"]!.GetValue<int>();
    var source = SpriteMeta.Read(Path.Combine(project, "Assets/d1/items", stem + ".json"));
    var action = source.Actions.Single();
    if (count != action.Value.Frames || count != cols * rows || action.Value.Directions != 1) throw new InvalidDataException(id + ": 원본 프레임 수 불일치");
    var sheet = Png.Decode(File.ReadAllBytes(Path.Combine(work, id + "-sheet.png")));
    // 알파 매트의 흐린 배경만 제거한다. 그림은 생성 결과를 자르고 같은 비율로 줄여 넣는다.
    for (var i = 0; i < sheet.Pixels.Length; i += 4)
    {
        var a = Math.Clamp((sheet.Pixels[i + 3] - 235) * 255 / 10, 0, 255);
        if (a == 0) Array.Clear(sheet.Pixels, i, 4); else sheet.Pixels[i + 3] = (byte)a;
    }
    var cells = Enumerable.Range(0, count).Select(i =>
    {
        int col = i % cols, row = i / cols;
        int x = col * sheet.Width / cols, y = row * sheet.Height / rows;
        return sheet.Crop(x, y, (col + 1) * sheet.Width / cols - x, (row + 1) * sheet.Height / rows - y);
    }).ToArray();
    var bounds = cells.Select(Bounds).ToArray();
    for (var i = 0; i < count; i++)
    {
        var b = bounds[i];
        if (b.W == 0 || b.H == 0) throw new InvalidDataException($"{id}: 빈 프레임 {i + 1}");
        if (b.X == 0 || b.Y == 0 || b.X + b.W == cells[i].Width || b.Y + b.H == cells[i].Height)
            throw new InvalidDataException($"{id}: 칸 경계에 걸린 프레임 {i + 1}");
    }
    bool gold = id == "gold";
    int cw = action.Value.Cell.X * 4, ch = action.Value.Cell.Y * 4;
    int footX = gold ? 44 * 4 : 47 * 4, footY = gold ? 155 * 4 : 143 * 4;
    var last = bounds[^1];
    var scale = Math.Min((gold ? 224.0 : 88.0) / last.W, (gold ? 128.0 : 100.0) / last.H);
    var cx = last.X + last.W * 0.5;
    var bottom = last.Y + last.H;
    var atlas = new RgbaImage(cw * cols, ch * rows);
    var rects = new List<SpriteRect>();
    var packed = new List<RgbaImage>();
    foreach (var (cell, index) in cells.Select((cell, i) => (cell, i)))
    {
        // 마지막 프레임을 발 기준점에 맞춘 한 변환을 전 프레임에 공유해 낙하·튕김을 보존한다.
        var b = bounds[index];
        int dx = (int)Math.Round(footX + (b.X - cx) * scale), dy = (int)Math.Round(footY + (b.Y - bottom) * scale);
        int w = Math.Max(1, (int)Math.Round(b.W * scale)), h = Math.Max(1, (int)Math.Round(b.H * scale));
        if (dx < 0 || dy < 0 || dx + w > cw || dy + h > ch) throw new InvalidDataException($"{id}: 프레임 {index + 1}이 논리 칸 밖이다");
        var frame = new RgbaImage(cw, ch);
        frame.Blit(Resize(cell.Crop(b.X, b.Y, b.W, b.H), w, h), 0, 0, w, h, dx, dy);
        packed.Add(frame);
        var pb = Bounds(frame);
        int left = pb.X / 4 * 4, top = pb.Y / 4 * 4;
        int right = Up4(pb.X + pb.W), end = Up4(pb.Y + pb.H);
        int px = index % cols * cw + left, py = index / cols * ch + top;
        atlas.Blit(frame, left, top, right - left, end - top, px, py);
        rects.Add(new SpriteRect(0, px, py, right - left, end - top, left, top));
    }
    var meta = new SpriteMeta { Format = 3, Scale = 4, Pages = [new Int2(atlas.Width, atlas.Height)],
        Actions = new Dictionary<string, SpriteMetaAction> { [action.Key] = new() { Cell = new(cw, ch), Directions = 1, Frames = count, Rects = rects } } };
    Validate(meta);
    var unique = new JsonObject();
    foreach (var factor in new[] { 1, 2, 4 })
    {
        var hashes = packed.Select(p => Convert.ToHexString(SHA256.HashData(BoxDown(p, factor).Pixels))).ToHashSet();
        unique[(4 / factor) + "x"] = hashes.Count;
        if (hashes.Count != count) throw new InvalidDataException($"{id}: {4 / factor}배에서 중복 프레임");
    }
    Save("d1/items/" + stem, atlas, meta);
    var lb = Bounds(packed[^1]);
    var final = packed[^1].Crop(lb.X, lb.Y, lb.W, lb.H);
    File.WriteAllBytes(Path.Combine(work, id + "-final.png"), Png.Encode(final));
    // HUD 병도 같은 최종 포즈를 사용한다. 원래 28×28 칸과 정의 ID는 유지한다.
    var inv = id switch { "healing" => "potion_healing", "mana" => "potion_mana", "rejuvenation" => "potion_rejuv", _ => null };
    if (inv is not null)
    {
        var icon = Icon(final);
        var invSource = SpriteMeta.Read(Path.Combine(project, "Assets/d1/inv", inv + ".json"));
        var iconMeta = new SpriteMeta { Format = 3, Scale = 4, Pages = [new(112, 112)], Actions = new Dictionary<string, SpriteMetaAction>
            { [invSource.Actions.Single().Key] = new() { Cell = new(112, 112), Directions = 1, Frames = 1, Rects = [new(0, 0, 0, 112, 112, 0, 0)] } } };
        Validate(iconMeta);
        Save("d1/inv/" + inv, icon, iconMeta);
    }
    if (gold) Save("GoldIcon", Icon(final), null);
    report.Add(new JsonObject { ["id"] = id, ["frames"] = count, ["unique_frames"] = unique, ["final_width"] = final.Width, ["final_height"] = final.Height });
    Console.WriteLine($"{id}: {count} frames, 4x/2x/1x unique, final={final.Width}x{final.Height}");
}
File.WriteAllText(Path.Combine(output, "overlay-loot.json"), new JsonObject { ["files"] = files }.ToJsonString(json));
File.WriteAllText(Path.Combine(work, "verification.json"), report.ToJsonString(json));
return 0;

void Save(string stem, RgbaImage image, SpriteMeta? meta)
{
    var path = Path.Combine(output, stem.Replace('/', Path.DirectorySeparatorChar));
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    File.WriteAllBytes(path + ".png", Png.Encode(image));
    files.Add(new JsonObject { ["path"] = stem + ".png", ["scale"] = 4 });
    if (meta is null) return;
    var options = new JsonSerializerOptions(json) { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
    options.Converters.Add(new Int2JsonConverter());
    var text = JsonSerializer.Serialize(meta, options);
    Validate(SpriteMeta.Parse(text));
    File.WriteAllText(path + ".json", text);
    files.Add(new JsonObject { ["path"] = stem + ".json", ["scale"] = 4 });
}
static void Validate(SpriteMeta meta)
{
    foreach (var m in new[] { meta, meta.Downscale(2), meta.Downscale(4) })
        if (m.Validate() is { Count: > 0 } issues) throw new InvalidDataException(string.Join("; ", issues));
}
static int Up4(int v) => (v + 3) / 4 * 4;
static (int X, int Y, int W, int H) Bounds(RgbaImage img)
{
    int left = img.Width, top = img.Height, right = -1, bottom = -1;
    for (var y = 0; y < img.Height; y++) for (var x = 0; x < img.Width; x++)
        if (img.A(x, y) > 0) { left = Math.Min(left, x); right = Math.Max(right, x); top = Math.Min(top, y); bottom = Math.Max(bottom, y); }
    return right < 0 ? (0, 0, 0, 0) : (left, top, right - left + 1, bottom - top + 1);
}
static RgbaImage Icon(RgbaImage src)
{
    var scale = Math.Min(96.0 / src.Width, 96.0 / src.Height);
    int w = Math.Max(1, (int)Math.Round(src.Width * scale)), h = Math.Max(1, (int)Math.Round(src.Height * scale));
    var icon = new RgbaImage(112, 112);
    icon.Blit(Resize(src, w, h), 0, 0, w, h, (112 - w) / 2, (112 - h) / 2);
    return icon;
}
static RgbaImage Resize(RgbaImage src, int w, int h)
{
    var dst = new RgbaImage(w, h);
    var rgb = new double[3];
    for (var y = 0; y < h; y++) for (var x = 0; x < w; x++)
    {
        double sx = Math.Clamp((x + 0.5) * src.Width / w - 0.5, 0, src.Width - 1), sy = Math.Clamp((y + 0.5) * src.Height / h - 0.5, 0, src.Height - 1);
        int ix = (int)sx, iy = (int)sy; double fx = sx - ix, fy = sy - iy, a = 0;
        Array.Clear(rgb);
        for (var dy = 0; dy < 2; dy++) for (var dx = 0; dx < 2; dx++)
        {
            int i = (Math.Min(src.Height - 1, iy + dy) * src.Width + Math.Min(src.Width - 1, ix + dx)) * 4;
            double weight = (dx == 0 ? 1 - fx : fx) * (dy == 0 ? 1 - fy : fy), alpha = src.Pixels[i + 3] * weight;
            a += alpha; for (var c = 0; c < 3; c++) rgb[c] += src.Pixels[i + c] * alpha;
        }
        int o = (y * w + x) * 4; dst.Pixels[o + 3] = (byte)Math.Clamp((int)Math.Round(a), 0, 255);
        if (a > 0) for (var c = 0; c < 3; c++) dst.Pixels[o + c] = (byte)Math.Clamp((int)Math.Round(rgb[c] / a), 0, 255);
    }
    return dst;
}
static RgbaImage BoxDown(RgbaImage src, int factor)
{
    var dst = new RgbaImage(src.Width / factor, src.Height / factor);
    var rgb = new int[3];
    for (var y = 0; y < dst.Height; y++) for (var x = 0; x < dst.Width; x++)
    {
        int a = 0;
        Array.Clear(rgb);
        for (var dy = 0; dy < factor; dy++) for (var dx = 0; dx < factor; dx++)
        {
            int i = ((y * factor + dy) * src.Width + x * factor + dx) * 4, alpha = src.Pixels[i + 3];
            a += alpha; for (var c = 0; c < 3; c++) rgb[c] += src.Pixels[i + c] * alpha;
        }
        int o = (y * dst.Width + x) * 4; dst.Pixels[o + 3] = (byte)((a + factor * factor / 2) / (factor * factor));
        if (a > 0) for (var c = 0; c < 3; c++) dst.Pixels[o + c] = (byte)((rgb[c] + a / 2) / a);
    }
    return dst;
}
