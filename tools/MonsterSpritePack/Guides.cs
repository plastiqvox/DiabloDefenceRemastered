using System.Text.Json;
using System.Text.Json.Nodes;
using DiabloAssetImporter.Imaging;

internal static class Guides
{
    public static void Generate(string project, string work)
    {
        Directory.CreateDirectory(Path.Combine(work, "registration"));
        var jobs = new JsonArray();
        var options = new JsonSerializerOptions { WriteIndented = true };
        foreach (var (id, source, variant) in new[] { ("axe", "skelaxe", "white"), ("archer", "skelbow", "white"), ("zombie", "zombie", ""), ("captain", "skelsd", "white") })
        {
            var sourceRoot = Path.Combine(project, "Assets/d1/monsters");
            var original = SpriteMeta.Read(Path.Combine(sourceRoot, source + ".json"));
            var pages = new Dictionary<int, RgbaImage>();
            var actions = new JsonObject();
            foreach (var (action, clip) in original.Actions)
            {
                var registration = new JsonArray();
                for (var dir = 0; dir < 8; dir++)
                    for (var frame = 1; frame <= clip.Frames; frame++)
                    {
                        var r = clip.Rect(dir, frame);
                        var image = Body(r);
                        var b = image.AlphaBounds() ?? throw new InvalidDataException($"Empty source {id}/{action}/{dir}/{frame}");
                        // 원본 발 자리를 새 160px 칸으로 옮긴다. 바닥 그림자는 기준에서 뺀다.
                        registration.Add(JsonSerializer.SerializeToNode(new[] { 0, 0, 0, b.W, b.H, r.Ox + b.X + 16, r.Oy + b.Y + 56 }));
                    }
                actions[action] = new JsonObject { ["cell"] = new JsonArray(160, 160), ["directions"] = 8, ["frames"] = clip.Frames, ["rects"] = registration };
                for (var dir = 0; dir < 5; dir++)
                {
                    const int cell = 448, foot = 352, scale = 3;
                    var rows = (clip.Frames + 3) / 4;
                    var sheet = new RgbaImage(cell * 4, cell * rows);
                    for (var frame = 1; frame <= clip.Frames; frame++)
                    {
                        var r = clip.Rect(dir, frame);
                        var image = Body(r);
                        int x = (frame - 1) % 4 * cell + cell / 2 - 64 * scale + r.Ox * scale;
                        int y = (frame - 1) / 4 * cell + foot - 80 * scale + r.Oy * scale;
                        for (var py = 0; py < image.Height; py++) for (var px = 0; px < image.Width; px++)
                            for (var sy = 0; sy < scale; sy++) for (var sx = 0; sx < scale; sx++)
                            {
                                var tx = x + px * scale + sx; var ty = y + py * scale + sy;
                                if ((uint)tx >= sheet.Width || (uint)ty >= sheet.Height) continue;
                                var i = (py * image.Width + px) * 4;
                                sheet.Set(tx, ty, image.Pixels[i], image.Pixels[i + 1], image.Pixels[i + 2], image.Pixels[i + 3]);
                            }
                    }
                    var stem = $"{id}-{action}-d{dir}";
                    File.WriteAllBytes(Path.Combine(work, stem + "-guide.png"), Png.Encode(sheet));
                    jobs.Add(new JsonObject { ["id"] = id, ["source"] = source, ["action"] = action, ["direction"] = dir,
                        ["frames"] = clip.Frames, ["columns"] = 4, ["rows"] = rows, ["stem"] = stem, ["file"] = stem + ".png" });
                }
            }
            var meta = new JsonObject { ["format"] = 3, ["scale"] = 1, ["pages"] = new JsonArray(new JsonArray(160, 160)), ["actions"] = actions };
            File.WriteAllText(Path.Combine(work, "registration", id + ".json"), meta.ToJsonString(options));

            RgbaImage Body(SpriteRect r)
            {
                if (!pages.TryGetValue(r.Page, out var page))
                {
                    page = Png.Decode(File.ReadAllBytes(Path.Combine(sourceRoot, SpriteMeta.PageFile(source + ".png", r.Page, variant))));
                    pages.Add(r.Page, page);
                }
                var body = page.Crop(r.X, r.Y, r.W, r.H);
                for (var i = 0; i < body.Pixels.Length; i += 4) if (body.Pixels[i + 3] < 235) Array.Clear(body.Pixels, i, 4);
                return body;
            }
        }
        File.WriteAllText(Path.Combine(work, "frames.json"), jobs.ToJsonString(options));
        Console.WriteLine($"Created {jobs.Count} motion guides and source placement registrations");
    }
}
