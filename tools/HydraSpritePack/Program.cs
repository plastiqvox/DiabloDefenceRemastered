using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using DiabloAssetImporter.Imaging;

if (args.Length != 2 || args[1] is not ("inspect" or "pack" or "extras" or "bolt"))
{
    Console.Error.WriteLine("HydraSpritePack <work> inspect|pack|extras|bolt");
    return 64;
}
var work = Path.GetFullPath(args[0]);
var options = new JsonSerializerOptions { WriteIndented = true };
var config = JsonNode.Parse(File.ReadAllText(Path.Combine(work, "production.json")))!;
var output = Path.Combine(work, "pack");
try
{
    if (args[1] == "bolt")
    {
        PackDirectionalBolt();
        return 0;
    }
    if (args[1] == "extras")
    {
        PackExtras();
        return 0;
    }
    var jobs = config["jobs"]!.AsArray();
    var report = new JsonArray();
    var poses = new Dictionary<string, List<(RgbaImage Image, int Ox, int Oy)>>();
    var issues = new List<string>();
    Directory.CreateDirectory(Path.Combine(work, "inspection"));
    foreach (var job in jobs)
    {
        var action = job!["action"]!.GetValue<string>();
        var direction = job["direction"]!.GetValue<int>();
        var name = action + "_d" + direction;
        var path = Path.Combine(work, job["file"]!.GetValue<string>());
        if (!File.Exists(path)) { issues.Add("missing " + name); continue; }
        var image = Load(path);
        var frames = new List<(RgbaImage Image, int Ox, int Oy)>();
        var hashes = new HashSet<string>();
        var contact = new RgbaImage(1024, 960);
        var anchors = job["anchor"] ?? config["anchor"]!;
        double ax = anchors[0]!.GetValue<double>(), ay = anchors[1]!.GetValue<double>();
        // 원화 전체에 한 배율을 적용한다. 방향·공격 자세·각 프레임의 실루엣 높이에 맞춰 확대하지 않는다.
        var fraction = config["body_fraction"]!.GetValue<double>();
        var bodyHeight = config["body_height"]!.GetValue<double>();
        var scale = bodyHeight * 4 / (image.Height / 3.0 * fraction);
        for (var frame = 0; frame < 12; frame++)
        {
            var cell = Cell(image, frame, 4, 3);
            var bounds = cell.AlphaBounds() ?? throw new InvalidDataException($"빈 프레임: {name}/{frame}");
            if (bounds.X < 2 || bounds.Y < 2 || bounds.X + bounds.W > cell.Width - 2 || bounds.Y + bounds.H > cell.Height - 2)
                issues.Add($"edge {name}/{frame}");
            var white = 0;
            for (var i = 0; i < cell.Pixels.Length; i += 4)
                if (cell.Pixels[i] > 245 && cell.Pixels[i + 1] > 245 && cell.Pixels[i + 2] > 245 && cell.Pixels[i + 3] > 240) white++;
            if (white > cell.Width * cell.Height / 12) issues.Add($"white matte {name}/{frame}");
            hashes.Add(Convert.ToHexString(SHA256.HashData(cell.Pixels)));
            // 공통 칸에 먼저 샘플링하고 자른다. 매 프레임 자른 상자의 반올림으로 그림 전체가 1px씩 밀리는 일을 막는다.
            var registered = Register(cell, scale, ax, ay);
            var placed = registered.AlphaBounds() ?? throw new InvalidDataException($"빈 등록 {name}/{frame}");
            int ox = placed.X / 4 * 4, oy = placed.Y / 4 * 4;
            var tile = registered.Crop(ox, oy, Up4(placed.X + placed.W - ox), Up4(placed.Y + placed.H - oy));
            if (placed.X < 4 || placed.Y < 4 || placed.X + placed.W > 636 || placed.Y + placed.H > 764)
                issues.Add($"outside cell {name}/{frame}");
            frames.Add((tile, ox, oy));
            // 검사 시트도 확대·축소를 반복하지 않고 같은 논리 배율과 발 축을 표시한다.
            var preview = Resize(cell, (int)Math.Round(cell.Width * scale / 2), (int)Math.Round(cell.Height * scale / 2));
            int px = frame % 4 * 256 + 128 - (int)Math.Round(cell.Width * ax * scale / 2);
            int py = frame / 4 * 320 + 288 - (int)Math.Round(cell.Height * ay * scale / 2);
            contact.DrawOver(preview, px, py);
            for (var x = frame % 4 * 256 + 56; x < frame % 4 * 256 + 200; x++) contact.Set(x, frame / 4 * 320 + 288, 70, 150, 95, 255);
        }
        if (hashes.Count != 12) issues.Add($"duplicate {name}: {hashes.Count}/12");
        poses.Add(name, frames);
        File.WriteAllBytes(Path.Combine(work, "inspection", name + ".png"), Png.Encode(contact));
        report.Add(new JsonObject { ["action"] = action, ["direction"] = direction, ["frames"] = 12, ["unique"] = hashes.Count, ["scale"] = scale, ["anchor"] = anchors.DeepClone() });
    }
    File.WriteAllText(Path.Combine(work, "inspection/report.json"), new JsonObject { ["sheets"] = report, ["issues"] = JsonSerializer.SerializeToNode(issues) }.ToJsonString(options));
    if (args[1] == "inspect") { Console.WriteLine($"검사 {report.Count}/10, 문제 {issues.Count}"); return issues.Count == 0 ? 0 : 65; }
    if (issues.Count != 0 || poses.Count != 10) throw new InvalidDataException(string.Join("; ", issues));
    var atlas = new Atlas();
    var actions = new JsonObject();
    foreach (var action in new[] { "idle", "attack" })
    {
        var rects = new JsonArray();
        for (var direction = 0; direction < 8; direction++)
        {
            int source = direction <= 4 ? direction : 8 - direction;
            foreach (var frame in poses[action + "_d" + source])
            {
                var image = direction <= 4 ? frame.Image : Mirror(frame.Image);
                int ox = direction <= 4 ? frame.Ox : 640 - frame.Ox - image.Width;
                rects.Add(JsonSerializer.SerializeToNode(atlas.Add(image, ox, frame.Oy)));
            }
        }
        actions[action] = new JsonObject { ["cell"] = new JsonArray(640, 768), ["directions"] = 8, ["frames"] = 12, ["rects"] = rects };
    }
    SaveAtlas("summons", "hydra", atlas, actions);
    Console.WriteLine("대기·공격 각 12프레임 × 8방향, 4x·1x 패킹 완료");
    return 0;
}
catch (InvalidDataException e) { Console.Error.WriteLine(e.Message); return 65; }

void PackDirectionalBolt()
{
    var cfg = config["bolt"]!;
    var sheet = Load(Path.Combine(work, "source/bolt.png"));
    var frames = cfg["frames"]!.GetValue<int>();
    var columns = cfg["columns"]!.GetValue<int>();
    var rows = cfg["rows"]!.GetValue<int>();
    var directions = cfg["directions"]!.GetValue<int>();
    var size = cfg["cell"]!.GetValue<int>() * 4;
    var span = cfg["span"]!.GetValue<double>() * 4;
    var anchorX = cfg["source_origin"]![0]!.GetValue<double>();
    var anchorY = cfg["source_origin"]![1]!.GetValue<double>();
    var atlas = new Atlas();
    var rects = new JsonArray();
    var hashes = new HashSet<string>();
    for (var direction = 0; direction < directions; direction++)
    {
        var facing = FacingMath.FromColumn(direction, directions);
        var angle = Math.Atan2(facing.Y, facing.X);
        var cos = Math.Cos(angle); var sin = Math.Sin(angle);
        for (var frame = 0; frame < frames; frame++)
        {
            var source = Cell(sheet, frame, columns, rows);
            var bounds = source.AlphaBounds() ?? throw new InvalidDataException($"빈 불 탄 {frame}");
            if (bounds.X < 2 || bounds.Y < 2 || bounds.X + bounds.W > source.Width - 2 || bounds.Y + bounds.H > source.Height - 2)
                throw new InvalidDataException($"불 탄 칸 경계 접촉 {frame}");
            if (direction == 0) hashes.Add(Convert.ToHexString(SHA256.HashData(source.Pixels)));
            var result = new RgbaImage(size, size);
            var scale = span / (sheet.Width / (double)columns);
            for (var y = 0; y < size; y++) for (var x = 0; x < size; x++)
            {
                double dx = x + .5 - size / 2d, dy = y + .5 - size / 2d;
                var sx = (cos * dx + sin * dy) / scale + source.Width * anchorX - .5;
                var sy = (-sin * dx + cos * dy) / scale + source.Height * anchorY - .5;
                Sample(source, result, x, y, sx, sy);
            }
            var placed = result.AlphaBounds() ?? throw new InvalidDataException($"빈 회전 불 탄 {direction}/{frame}");
            if (placed.X < 4 || placed.Y < 4 || placed.X + placed.W > size - 4 || placed.Y + placed.H > size - 4)
                throw new InvalidDataException($"불 탄 회전 잘림 {direction}/{frame}");
            int ox = placed.X / 4 * 4, oy = placed.Y / 4 * 4;
            var tile = result.Crop(ox, oy, Up4(placed.X + placed.W - ox), Up4(placed.Y + placed.H - oy));
            rects.Add(JsonSerializer.SerializeToNode(atlas.Add(tile, ox, oy)));
        }
    }
    if (hashes.Count != frames) throw new InvalidDataException($"불 탄 고유 프레임 {hashes.Count}/{frames}");
    SaveAtlas("effects", "hydra_bolt", atlas, new JsonObject
    {
        ["fire"] = new JsonObject { ["cell"] = new JsonArray(size, size), ["directions"] = directions, ["frames"] = frames, ["rects"] = rects }
    });
    Console.WriteLine($"방향성 화염탄 {frames}프레임 × {directions}방향, 4x·1x 패킹 완료");
}

static void Sample(RgbaImage src, RgbaImage result, int x, int y, double sx, double sy)
{
    if (sx < 0 || sy < 0 || sx > src.Width - 1 || sy > src.Height - 1) return;
    int ix = (int)sx, iy = (int)sy; double fx = sx - ix, fy = sy - iy, a = 0, r = 0, g = 0, b = 0;
    for (var dy = 0; dy < 2; dy++) for (var dx = 0; dx < 2; dx++)
    {
        var i = (Math.Min(src.Height - 1, iy + dy) * src.Width + Math.Min(src.Width - 1, ix + dx)) * 4;
        var weight = (dx == 0 ? 1 - fx : fx) * (dy == 0 ? 1 - fy : fy) * src.Pixels[i + 3];
        a += weight; r += src.Pixels[i] * weight; g += src.Pixels[i + 1] * weight; b += src.Pixels[i + 2] * weight;
    }
    if (a > 0) result.Set(x, y, (byte)Math.Clamp((int)Math.Round(r / a), 0, 255),
        (byte)Math.Clamp((int)Math.Round(g / a), 0, 255), (byte)Math.Clamp((int)Math.Round(b / a), 0, 255), (byte)Math.Clamp((int)Math.Round(a), 0, 255));
}

void PackExtras()
{
    var bolt = Load(Path.Combine(work, "source/bolt.png"));
    var atlas = new Atlas();
    var rects = new JsonArray();
    for (var frame = 0; frame < 16; frame++)
    {
        var cell = Cell(bolt, frame, 4, 4);
        var art = Resize(cell, 384, 384);
        var bounds = art.AlphaBounds() ?? throw new InvalidDataException("빈 불 탄 프레임");
        int ox = bounds.X / 4 * 4, oy = bounds.Y / 4 * 4;
        int w = Up4(bounds.X + bounds.W - ox), h = Up4(bounds.Y + bounds.H - oy);
        var tile = art.Crop(ox, oy, w, h);
        rects.Add(JsonSerializer.SerializeToNode(atlas.Add(tile, ox, oy)));
    }
    SaveAtlas("effects", "hydra_bolt", atlas, new JsonObject
    {
        ["fire"] = new JsonObject { ["cell"] = new JsonArray(384, 384), ["directions"] = 1, ["frames"] = 16, ["rects"] = rects }
    });
    var icon = Load(Path.Combine(work, "source/icon.png"));
    foreach (var scale in new[] { 1, 4 })
    {
        var dir = Path.Combine(output, scale == 4 ? "OwnAssets/remaster/own/icons" : "OwnAssets/icons");
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir, "hydra.png"), Png.Encode(Resize(icon, 48 * scale, 48 * scale)));
    }
    WriteSummonSound(Path.Combine(output, "OwnAssets/sound/hydra_summon.wav"));
    Console.WriteLine("자체 불 탄 16프레임·아이콘·소환음 패킹 완료");
}

void SaveAtlas(string folder, string stem, Atlas atlas, JsonObject actions)
{
    var high = Path.Combine(output, "OwnAssets/remaster/own", folder);
    var low = Path.Combine(output, "OwnAssets", folder);
    Directory.CreateDirectory(high); Directory.CreateDirectory(low);
    var text = new JsonObject { ["format"] = 3, ["scale"] = 4, ["pages"] = JsonSerializer.SerializeToNode(atlas.Sizes()), ["actions"] = actions }.ToJsonString(options);
    var meta = SpriteMeta.Parse(text);
    if (meta.Validate().Count != 0) throw new InvalidDataException(string.Join("; ", meta.Validate()));
    _ = meta.Downscale(2);
    var small = meta.Downscale(4);
    File.WriteAllText(Path.Combine(high, stem + ".json"), text);
    File.WriteAllBytes(Path.Combine(low, stem + ".json"), AssetJson.Serialize(small));
    for (var page = 0; page < atlas.Pages.Count; page++)
    {
        var image = atlas.Final(page);
        File.WriteAllBytes(Path.Combine(high, SpriteMeta.PageFile(stem + ".png", page)), Png.Encode(image));
        File.WriteAllBytes(Path.Combine(low, SpriteMeta.PageFile(stem + ".png", page)), Png.Encode(BoxDown(image, 4)));
    }
}

static RgbaImage Load(string path)
{
    var image = Png.Decode(File.ReadAllBytes(path));
    // 미세한 생성 배경만 제거한다. 불꽃의 반투명 알파를 불투명 몸체처럼 문턱 처리하지 않는다.
    for (var i = 0; i < image.Pixels.Length; i += 4)
        if (image.Pixels[i + 3] <= 8) Array.Clear(image.Pixels, i, 4);
    return image;
}
static int Up4(int value) => (value + 3) / 4 * 4;
static RgbaImage Register(RgbaImage src, double scale, double anchorX, double anchorY)
{
    var result = new RgbaImage(640, 768);
    for (var y = 0; y < 768; y++) for (var x = 0; x < 640; x++)
    {
        double sx = (x + .5 - 320) / scale + src.Width * anchorX - .5;
        double sy = (y + .5 - 544) / scale + src.Height * anchorY - .5;
        if (sx < 0 || sy < 0 || sx > src.Width - 1 || sy > src.Height - 1) continue;
        int ix = (int)sx, iy = (int)sy; double fx = sx - ix, fy = sy - iy, a = 0, r = 0, g = 0, b = 0;
        for (var dy = 0; dy < 2; dy++) for (var dx = 0; dx < 2; dx++)
        {
            var i = (Math.Min(src.Height - 1, iy + dy) * src.Width + Math.Min(src.Width - 1, ix + dx)) * 4;
            var weight = (dx == 0 ? 1 - fx : fx) * (dy == 0 ? 1 - fy : fy) * src.Pixels[i + 3];
            a += weight; r += src.Pixels[i] * weight; g += src.Pixels[i + 1] * weight; b += src.Pixels[i + 2] * weight;
        }
        if (a > 0) result.Set(x, y, (byte)Math.Clamp((int)Math.Round(r / a), 0, 255),
            (byte)Math.Clamp((int)Math.Round(g / a), 0, 255), (byte)Math.Clamp((int)Math.Round(b / a), 0, 255), (byte)Math.Clamp((int)Math.Round(a), 0, 255));
    }
    return result;
}
static RgbaImage Cell(RgbaImage image, int frame, int columns, int rows)
{
    int x = (int)Math.Round(frame % columns * image.Width / (double)columns), y = (int)Math.Round(frame / columns * image.Height / (double)rows);
    int right = (int)Math.Round((frame % columns + 1) * image.Width / (double)columns), bottom = (int)Math.Round((frame / columns + 1) * image.Height / (double)rows);
    return image.Crop(x, y, right - x, bottom - y);
}
static RgbaImage Mirror(RgbaImage src)
{
    var result = new RgbaImage(src.Width, src.Height);
    for (var y = 0; y < src.Height; y++) for (var x = 0; x < src.Width; x++)
        Array.Copy(src.Pixels, (y * src.Width + x) * 4, result.Pixels, (y * src.Width + src.Width - 1 - x) * 4, 4);
    return result;
}
static RgbaImage Resize(RgbaImage src, int width, int height)
{
    var result = new RgbaImage(width, height);
    for (var y = 0; y < height; y++) for (var x = 0; x < width; x++)
    {
        double sx = Math.Clamp((x + 0.5) * src.Width / width - 0.5, 0, src.Width - 1), sy = Math.Clamp((y + 0.5) * src.Height / height - 0.5, 0, src.Height - 1);
        int ix = (int)sx, iy = (int)sy; double fx = sx - ix, fy = sy - iy, alpha = 0, red = 0, green = 0, blue = 0;
        for (var dy = 0; dy < 2; dy++) for (var dx = 0; dx < 2; dx++)
        {
            var i = (Math.Min(src.Height - 1, iy + dy) * src.Width + Math.Min(src.Width - 1, ix + dx)) * 4;
            var weight = (dx == 0 ? 1 - fx : fx) * (dy == 0 ? 1 - fy : fy);
            var a = src.Pixels[i + 3] * weight;
            alpha += a; red += src.Pixels[i] * a; green += src.Pixels[i + 1] * a; blue += src.Pixels[i + 2] * a;
        }
        result.Set(x, y, alpha > 0 ? (byte)Math.Clamp((int)Math.Round(red / alpha), 0, 255) : (byte)0,
            alpha > 0 ? (byte)Math.Clamp((int)Math.Round(green / alpha), 0, 255) : (byte)0,
            alpha > 0 ? (byte)Math.Clamp((int)Math.Round(blue / alpha), 0, 255) : (byte)0,
            (byte)Math.Clamp((int)Math.Round(alpha), 0, 255));
    }
    return result;
}
static RgbaImage BoxDown(RgbaImage src, int factor)
{
    var result = new RgbaImage(src.Width / factor, src.Height / factor);
    for (var y = 0; y < result.Height; y++) for (var x = 0; x < result.Width; x++)
    {
        long a = 0, r = 0, g = 0, b = 0;
        for (var dy = 0; dy < factor; dy++) for (var dx = 0; dx < factor; dx++)
        {
            int i = ((y * factor + dy) * src.Width + x * factor + dx) * 4, alpha = src.Pixels[i + 3];
            a += alpha; r += src.Pixels[i] * alpha; g += src.Pixels[i + 1] * alpha; b += src.Pixels[i + 2] * alpha;
        }
        result.Set(x, y, a > 0 ? (byte)(r / a) : (byte)0, a > 0 ? (byte)(g / a) : (byte)0, a > 0 ? (byte)(b / a) : (byte)0, (byte)((a + factor * factor / 2) / (factor * factor)));
    }
    return result;
}
static void WriteSummonSound(string path)
{
    const int rate = 22050, count = rate;
    var samples = new double[count];
    uint seed = 16781; double low = 0, last = 0, peak = 0;
    for (var i = 0; i < count; i++)
    {
        seed = unchecked(seed * 1664525 + 1013904223);
        double t = i / (double)rate, noise = seed / (double)uint.MaxValue * 2 - 1;
        low += .06 * (noise - low);
        var envelope = Math.Min(1, t / .03) * Math.Pow(1 - t, 2);
        var body = Math.Sin(Math.Tau * (85 * t - 20 * t * t)) * .3 + low * 1.7;
        var hiss = (noise - last) * .18 * Math.Exp(-t * 5); last = noise;
        samples[i] = (body + hiss) * envelope;
        peak = Math.Max(peak, Math.Abs(samples[i]));
    }
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    using var writer = new BinaryWriter(File.Create(path));
    writer.Write("RIFF"u8); writer.Write(36 + count * 2); writer.Write("WAVEfmt "u8);
    writer.Write(16); writer.Write((short)1); writer.Write((short)1); writer.Write(rate); writer.Write(rate * 2); writer.Write((short)2); writer.Write((short)16);
    writer.Write("data"u8); writer.Write(count * 2);
    foreach (var sample in samples) writer.Write((short)Math.Round(sample / peak * .8 * short.MaxValue));
}
sealed class Atlas
{
    public List<RgbaImage> Pages { get; } = [new(4096, 4096)];
    private readonly List<int> _bottom = [4];
    private int _x = 4, _y = 4, _row;
    public int[] Add(RgbaImage image, int ox, int oy)
    {
        if (_x + image.Width + 4 > 4096) { _x = 4; _y += _row + 4; _row = 0; }
        if (_y + image.Height + 4 > 4096) { Pages.Add(new(4096, 4096)); _bottom.Add(4); _x = _y = 4; _row = 0; }
        int page = Pages.Count - 1;
        Pages[page].Blit(image, 0, 0, image.Width, image.Height, _x, _y);
        var rect = new[] { page, _x, _y, image.Width, image.Height, ox, oy };
        _row = Math.Max(_row, image.Height); _bottom[page] = Math.Max(_bottom[page], _y + image.Height + 4); _x += image.Width + 4;
        return rect;
    }
    public int[][] Sizes() => _bottom.Select(h => new[] { 4096, (h + 3) / 4 * 4 }).ToArray();
    public RgbaImage Final(int page) => Pages[page].Crop(0, 0, 4096, Sizes()[page][1]);
}
