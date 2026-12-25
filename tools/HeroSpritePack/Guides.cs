using System.Text.Json;
using System.Text.Json.Nodes;
using DiabloAssetImporter.Imaging;

internal static class Guides
{
    public static void Generate(string project, string work, string[] looks)
    {
Directory.CreateDirectory(Path.Combine(work, "references"));
Directory.CreateDirectory(Path.Combine(work, "registration"));
var jobs = new JsonArray();
var evidence = new JsonArray();
var options = new JsonSerializerOptions { WriteIndented = true };
var productionPath = Path.Combine(work, "production.json");
var production = File.Exists(productionPath) ? JsonNode.Parse(File.ReadAllText(productionPath)) : null;
var referenceRows = production?["reference_row"]?.GetValue<bool>() == true ? 1 : 0;
var bodyHeight = production?["body_height"]?.GetValue<double>() ?? 64;
var overview = new RgbaImage(1152, 1152);
foreach (var look in looks)
{
    if (look.Length != 2 || !"lmh".Contains(look[0]) || !"nut".Contains(look[1])) throw new InvalidDataException("Unknown look: " + look);
    var source = "s" + look;
    var sourceRoot = Path.Combine(project, "Assets/remaster/d1/hero");
    if (!File.Exists(Path.Combine(sourceRoot, source + ".json"))) sourceRoot = Path.Combine(project, "Assets/d1/hero");
    var meta = SpriteMeta.Read(Path.Combine(sourceRoot, source + ".json"));
    var pages = new Dictionary<int, RgbaImage>();
    var registered = new JsonObject();
    var sameCast = new[] { "cast_fire", "cast_lightning", "cast_magic" }.All(name =>
        meta.Actions[name].Rects.SequenceEqual(meta.Actions["cast_magic"].Rects));
    evidence.Add(new JsonObject { ["look"] = look, ["source_scale"] = meta.Scale, ["cast_elements_share_body"] = sameCast });
    if (!sameCast) throw new InvalidDataException("Expected cleaned common cast body: " + look);
    var turn = new RgbaImage(1120, 320);
    for (var d = 0; d < 5; d++)
    {
        var body = Body("idle", d, 1, out _, out _);
        var pose = Resize(body, 3.0 / meta.Scale);
        turn.Blit(pose, 0, 0, pose.Width, pose.Height, d * 224 + (224 - pose.Width) / 2, 300 - pose.Height);
        if (d == 0)
        {
            int col = "nut".IndexOf(look[1]), row = "lmh".IndexOf(look[0]);
            overview.Blit(pose, 0, 0, pose.Width, pose.Height, col * 384 + (384 - pose.Width) / 2, row * 384 + 350 - pose.Height);
        }
    }
    File.WriteAllBytes(Path.Combine(work, "references", look + "-original.png"), Png.Encode(turn));
    foreach (var (action, original) in new[] { ("idle", "idle"), ("walk", "walk"), ("cast", "cast_magic"), ("die", "die") })
    {
        // 원래도 죽기는 갑옷별 맨손 벌의 그림을 공유한다. 시전 세 속성은 현재 정리한 공통 몸 동작을 쓴다.
        if (action == "die" && look[1] != 'n') continue;
        var clip = meta.Actions[original];
        var expected = action switch { "idle" or "walk" => 8, "cast" => 12, _ => 20 };
        if (clip.Frames != expected || clip.Directions != 8) throw new InvalidDataException("Unexpected hero frames: " + look + "/" + action);
        var rects = new JsonArray();
        for (var d = 0; d < 8; d++) for (var frame = 1; frame <= clip.Frames; frame++)
        {
            var body = Body(original, d, frame, out var r, out var bounds);
            var (originX, originY) = Origin(original);
            rects.Add(new JsonArray(0, 0, 0, body.Width, body.Height,
                r.Ox + bounds.X + (80 - originX) * meta.Scale, r.Oy + bounds.Y + (136 - originY) * meta.Scale));
        }
        registered[action] = new JsonObject { ["cell"] = new JsonArray(160 * meta.Scale, 192 * meta.Scale), ["directions"] = 8, ["frames"] = clip.Frames, ["rects"] = rects };
        for (var d = 0; d < 5; d++)
        {
            const int cell = 448, foot = 368;
            var rows = (clip.Frames + 3) / 4 + referenceRows;
            var sheet = new RgbaImage(cell * 4, cell * rows);
            if (referenceRows > 0)
            {
                var neutral = Body("idle", d, 1, out var nr, out var nb);
                var pose = Resize(neutral, 3.0 / meta.Scale);
                for (var column = 0; column < 4; column++)
                    sheet.Blit(pose, 0, 0, pose.Width, pose.Height,
                        column * cell + cell / 2 + (int)Math.Round((nr.Ox + nb.X - 48 * meta.Scale) * 3.0 / meta.Scale),
                        foot + (int)Math.Round((nr.Oy + nb.Y - 80 * meta.Scale) * 3.0 / meta.Scale));
            }
            for (var frame = 1; frame <= clip.Frames; frame++)
            {
                var body = Body(original, d, frame, out var r, out var bounds);
                var pose = Resize(body, 3.0 / meta.Scale);
                var (originX, originY) = Origin(original);
                int x = (frame - 1) % 4 * cell + cell / 2 + (int)Math.Round((r.Ox + bounds.X - originX * meta.Scale) * 3.0 / meta.Scale);
                int y = ((frame - 1) / 4 + referenceRows) * cell + foot + (int)Math.Round((r.Oy + bounds.Y - originY * meta.Scale) * 3.0 / meta.Scale);
                if (x < 0 || y < 0 || x + pose.Width > sheet.Width || y + pose.Height > sheet.Height) throw new InvalidDataException("Guide crop: " + look + "/" + action);
                sheet.Blit(pose, 0, 0, pose.Width, pose.Height, x, y);
            }
            var stem = $"{look}-{action}-d{d}";
            File.WriteAllBytes(Path.Combine(work, stem + "-guide.png"), Png.Encode(sheet));
            var job = new JsonObject { ["id"] = look, ["source"] = source, ["action"] = action, ["source_action"] = original, ["direction"] = d,
                ["frames"] = clip.Frames, ["columns"] = 4, ["rows"] = rows, ["stem"] = stem, ["file"] = stem + ".png" };
            if (referenceRows > 0) { job["reference_rows"] = referenceRows; job["body_height"] = bodyHeight; }
            jobs.Add(job);
        }
    }
    File.WriteAllText(Path.Combine(work, "registration", look + ".json"), new JsonObject {
        ["format"] = 3, ["scale"] = meta.Scale, ["pages"] = new JsonArray(new JsonArray(160 * meta.Scale, 192 * meta.Scale)), ["actions"] = registered }.ToJsonString(options));

    RgbaImage Body(string action, int d, int frame, out SpriteRect r, out (int X, int Y, int W, int H) bounds)
    {
        r = meta.Actions[action].Rect(d, frame);
        if (!pages.TryGetValue(r.Page, out var page))
        {
            page = Png.Decode(File.ReadAllBytes(Path.Combine(sourceRoot, SpriteMeta.PageFile(source + ".png", r.Page))));
            pages.Add(r.Page, page);
        }
        var image = page.Crop(r.X, r.Y, r.W, r.H);
        for (var i = 0; i < image.Pixels.Length; i += 4) if (image.Pixels[i + 3] < 235) Array.Clear(image.Pixels, i, 4);
        bounds = image.AlphaBounds() ?? throw new InvalidDataException("Empty source body: " + look + "/" + action);
        return image.Crop(bounds.X, bounds.Y, bounds.W, bounds.H);
    }
}
File.WriteAllBytes(Path.Combine(work, "references", "original-nine-looks.png"), Png.Encode(overview));
File.WriteAllText(Path.Combine(work, "frames.json"), jobs.ToJsonString(options));
File.WriteAllText(Path.Combine(work, "source-verification.json"), evidence.ToJsonString(options));
Console.WriteLine($"Prepared {looks.Length} looks, {jobs.Count} sheets, {jobs.Sum(j => j!["frames"]!.GetValue<int>())} drawn frames");


    }
static (int X, int Y) Origin(string action) => action is "idle" or "walk" ? (48, 80) : action == "die" ? (64, 80) : (64, 112);

static RgbaImage Resize(RgbaImage src, double factor)
{
    int w = Math.Max(1, (int)Math.Round(src.Width * factor)), h = Math.Max(1, (int)Math.Round(src.Height * factor));
    var dst = new RgbaImage(w, h);
    for (var y = 0; y < h; y++) for (var x = 0; x < w; x++)
    {
        int sx = Math.Min(src.Width - 1, (int)(x / factor)), sy = Math.Min(src.Height - 1, (int)(y / factor));
        Buffer.BlockCopy(src.Pixels, (sy * src.Width + sx) * 4, dst.Pixels, (y * w + x) * 4, 4);
    }
    return dst;
}

}
