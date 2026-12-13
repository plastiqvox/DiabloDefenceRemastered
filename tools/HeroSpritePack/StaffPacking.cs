using System.Text.Json;
using System.Text.Json.Nodes;
using System.Security.Cryptography;
using DiabloAssetImporter.Imaging;
using static PixelOps;

internal static class StaffPacking
{
    public static void Build(string work, bool sample)
    {
        var successReport = Path.Combine(work, sample ? "sample" : "pack", "staff-report.json");
        if (File.Exists(successReport)) File.Delete(successReport);
        var all = JsonNode.Parse(File.ReadAllText(Path.Combine(work, "frames.json")))!.AsArray();
        var jobs = all.Where(j => !sample || j!["action"]!.GetValue<string>() == "cast" && j["direction"]!.GetValue<int>() == 0).ToArray();
        var expected = sample ? 1 : 25;
        if (jobs.Length != expected) throw new InvalidDataException($"Expected {expected} staff jobs, found {jobs.Length}");
        var missing = jobs.Select(j => j!["file"]!.GetValue<string>()).Where(f => !File.Exists(Path.Combine(work, f))).ToArray();
        if (missing.Length != 0) throw new InvalidDataException("Missing staff sheets; no pack written: " + string.Join(", ", missing));
        var overridesPath = Path.Combine(work, "tips-overrides.json");
        var overrides = File.Exists(overridesPath) ? JsonNode.Parse(File.ReadAllText(overridesPath))!.AsObject() : new JsonObject();
        var previousReport = Path.Combine(work, "tips-report.json");
        if (File.Exists(previousReport))
            foreach (var item in JsonNode.Parse(File.ReadAllText(previousReport))!.AsArray())
                if (item!["manual"]?.GetValue<bool>() == true && item["reflected_manual"]?.GetValue<bool>() != true &&
                    item["tip"] is JsonArray tip && !overrides.ContainsKey(item["key"]!.GetValue<string>()))
                    overrides[item["key"]!.GetValue<string>()] = tip.DeepClone();
        var atlas = new Atlas(); var actions = new JsonObject(); var rig = new JsonArray(); var tipsReport = new JsonArray();
        var inspection = new JsonArray(); var problems = new List<string>();
        var dirs = sample ? 1 : 8;
        foreach (var (action, frames) in StaffSpec.Actions.Where(a => !sample || a.Name == "cast"))
        {
            var rects = new JsonArray(); var tips = new JsonArray();
            for (var direction = 0; direction < dirs; direction++)
            {
                var view = direction > 4 ? 8 - direction : direction;
                var job = jobs.Single(j => j!["action"]!.GetValue<string>() == action && j["direction"]!.GetValue<int>() == view)!;
                if (job["frames"]!.GetValue<int>() != frames) throw new InvalidDataException("Staff frame contract changed: " + action);
                var file = job["file"]!.GetValue<string>(); var sheet = ReadStaffSheet(Path.Combine(work, file));
                var rows = (frames + 3) / 4 + 1;
                if (sheet.Width % 4 != 0 || sheet.Height % rows != 0 || sheet.Width / 4 != sheet.Height / rows)
                    throw new InvalidDataException("Expected equal square cells; preserve the guide aspect ratio: " + file);
                var side = sheet.Width / 4;
                if (side != StaffSpec.Cell) throw new InvalidDataException("Staff source cells must be 448x448: " + file);
                var foots = new List<double>(); var tops = new List<double>();
                if (job["neutral_body_top_y"] is JsonArray bodyTops && bodyTops.Count != 4)
                    throw new InvalidDataException("Expected four neutral_body_top_y values: " + file);
                for (var c = 0; c < 4; c++)
                {
                    var neutral = StaffCell(sheet, 0, c, rows);
                    var bounds = neutral.AlphaBounds() ?? throw new InvalidDataException("Empty neutral: " + file);
                    if (bounds.X < 2 || bounds.Y < 2 || bounds.X + bounds.W > side - 2 || bounds.Y + bounds.H > side - 2)
                        throw new InvalidDataException("Cropped neutral: " + file);
                    foots.Add(bounds.Y + bounds.H);
                    // 지팡이가 머리 위에 있으므로 전체 알파 높이를 체격으로 쓰지 않는다.
                    var manual = job["neutral_body_top_y"] as JsonArray;
                    tops.Add(manual is not null ? manual[c]!.GetValue<double>() * side / StaffSpec.Cell : BodyTop(neutral));
                }
                var heights = foots.Zip(tops, (f, t) => f - t).Order().ToArray();
                if (heights[0] <= 0 || heights[^1] / heights[0] > 1.08) throw new InvalidDataException("Inconsistent neutral body: " + file);
                var height = (heights[1] + heights[2]) / 2;
                foots.Sort(); var foot = (foots[1] + foots[2]) / 2;
                var scale = StaffSpec.Body / height;
                rig.Add(new JsonObject { ["action"] = action, ["direction"] = direction, ["source_body_heights"] = JsonSerializer.SerializeToNode(heights),
                    ["source_foot_y"] = foot, ["fixed_scale"] = scale, ["logical_body_height"] = 64,
                    ["source_mirrored"] = job["source_mirrored"]?.GetValue<bool>() == true,
                    ["body_top_manual"] = job["neutral_body_top_y"] is not null });
                var hashes = new HashSet<string>(); var feet = new List<double>();
                var mirroredSource = job["source_mirrored"]?.GetValue<bool>() == true;
                for (var frame = 0; frame < frames; frame++)
                {
                    var cell = StaffCell(sheet, frame / 4 + 1, frame % 4, rows);
                    if (mirroredSource) cell = Flip(cell);
                    var b = cell.AlphaBounds() ?? throw new InvalidDataException($"Empty {file}/{frame + 1}");
                    if (b.X < 2 || b.Y < 2 || b.X + b.W > side - 2 || b.Y + b.H > side - 2)
                        problems.Add($"crop {file}/{frame + 1}");
                    var crop = cell.Crop(b.X, b.Y, b.W, b.H);
                    if (HasWhiteFringe(crop)) problems.Add($"white fringe {file}/{frame + 1}");
                    var resized = Resize(crop, Math.Max(4, (int)Math.Round(b.W * scale)), Math.Max(4, (int)Math.Round(b.H * scale)), false);
                    var poseX = (int)Math.Round(320 + (b.X - side / 2.0) * scale);
                    var poseY = (int)Math.Round(544 + (b.Y - foot) * scale);
                    var ox = (int)Math.Floor(poseX / 4.0) * 4; var oy = (int)Math.Floor(poseY / 4.0) * 4;
                    var padX = poseX - ox; var padY = poseY - oy;
                    // 메타 사각형만 4배수로 내리고 차이는 투명 여백으로 보존한다. 그림 자체를 반올림해 옮기지 않는다.
                    var tile = new RgbaImage(Up4(resized.Width + padX), Up4(resized.Height + padY)); tile.DrawOver(resized, padX, padY);
                    if (direction > 4) { tile = Flip(tile); ox = 640 - ox - tile.Width; }
                    if (ox < 0 || oy < 0 || ox + tile.Width > 640 || oy + tile.Height > 768)
                        problems.Add($"registered crop {action}/{direction}/{frame + 1}");
                    hashes.Add(Convert.ToHexString(SHA256.HashData(tile.Pixels)));
                    feet.Add((oy + padY + resized.Height - 544) / 4.0);
                    var candidates = FindTips(tile);
                    var key = $"{action}:{direction}:{frame + 1}";
                    JsonArray? result = null;
                    var manualTip = overrides[key] as JsonArray;
                    var reflectedManual = false;
                    if (manualTip is null && direction > 4 && overrides[$"{action}:{view}:{frame + 1}"] is JsonArray sourceTip)
                    {
                        ValidateTip(sourceTip, $"{action}:{view}:{frame + 1}");
                        manualTip = new JsonArray(-sourceTip[0]!.GetValue<double>(), sourceTip[1]!.GetValue<double>());
                        reflectedManual = true;
                    }
                    if (manualTip is not null)
                    {
                        ValidateTip(manualTip, key);
                        result = manualTip.DeepClone().AsArray();
                    }
                    else if (candidates.Count == 1)
                        result = new JsonArray(Math.Round((ox + candidates[0].X) / 4 - 80, 2), Math.Round((oy + candidates[0].Y) / 4 - 136, 2));
                    if (result is null) problems.Add($"tip candidates={candidates.Count}: {key}; add reviewed logical coordinates to tips-overrides.json");
                    tipsReport.Add(new JsonObject { ["key"] = key, ["candidates"] = candidates.Count, ["manual"] = manualTip is not null,
                        ["candidate_tips"] = JsonSerializer.SerializeToNode(candidates.Select(c => new[] {
                            Math.Round((ox + c.X) / 4 - 80, 2), Math.Round((oy + c.Y) / 4 - 136, 2) }).ToArray()),
                        ["candidate_details"] = JsonSerializer.SerializeToNode(candidates.Select(c => new {
                            tip = new[] {Math.Round((ox + c.X) / 4 - 80, 2), Math.Round((oy + c.Y) / 4 - 136, 2)},
                            pixels = c.Pixels, weight = c.Weight }).ToArray()),
                        ["reflected_manual"] = reflectedManual,
                        ["tip"] = result?.DeepClone() });
                    tips.Add(result); rects.Add(JsonSerializer.SerializeToNode(atlas.Add(tile, ox, oy)));
                }
                if (hashes.Count != frames) problems.Add($"unique {action}/{direction}: {hashes.Count}/{frames}");
                inspection.Add(new JsonObject { ["action"] = action, ["direction"] = direction, ["frames"] = frames,
                    ["unique"] = hashes.Count, ["foot_bounds_span_logical"] = feet.Max() - feet.Min() });
            }
            actions[action] = new JsonObject { ["cell"] = new JsonArray(640, 768), ["directions"] = dirs, ["frames"] = frames,
                ["phases"] = StaffSpec.Phases(action), ["tips"] = tips, ["rects"] = rects };
        }
        var neutralHeights = rig.SelectMany(r => r!["source_body_heights"]!.AsArray()).Select(h => h!.GetValue<double>()).ToArray();
        if (neutralHeights.Max() / neutralHeights.Min() > 1.08) problems.Add("Neutral body differs by more than 8% across staff sheets");
        Directory.CreateDirectory(Path.Combine(work, "inspection"));
        File.WriteAllText(Path.Combine(work, "rig-report.json"), rig.ToJsonString(StaffSpec.Json));
        File.WriteAllText(Path.Combine(work, "tips-report.json"), tipsReport.ToJsonString(StaffSpec.Json));
        File.WriteAllText(Path.Combine(work, "inspection/staff-report.json"), new JsonObject {
            ["sample_only"] = sample, ["frames"] = inspection, ["issues"] = JsonSerializer.SerializeToNode(problems) }.ToJsonString(StaffSpec.Json));
        if (problems.Count != 0) throw new InvalidDataException(string.Join('\n', problems));
        var metadata = new JsonObject { ["format"] = 3, ["scale"] = 4,
            ["pages"] = JsonSerializer.SerializeToNode(atlas.Sizes()), ["actions"] = actions };
        // 기존 런타임은 phases/tips를 아직 읽지 못한다. 아틀라스 구조만 호환 스키마로 검사한다.
        var geometry = metadata.DeepClone().AsObject();
        foreach (var entry in geometry["actions"]!.AsObject())
        {
            entry.Value!.AsObject().Remove("phases"); entry.Value.AsObject().Remove("tips");
        }
        var parsed = SpriteMeta.Parse(geometry.ToJsonString());
        var errors = parsed.Validate(); if (errors.Count != 0) throw new InvalidDataException(string.Join('\n', errors));
        VerifyPackedFrames(parsed, atlas.Pages);
        VerifyPackedFrames(parsed.Downscale(2), Enumerable.Range(0, atlas.Pages.Count).Select(p => BoxDown(atlas.Final(p), 2)).ToArray());
        VerifyPackedFrames(parsed.Downscale(4), Enumerable.Range(0, atlas.Pages.Count).Select(p => BoxDown(atlas.Final(p), 4)).ToArray());
        var root = Path.Combine(work, sample ? "sample" : "pack");
        var high = Path.Combine(root, "OwnAssets/remaster/own/heroes"); var low = Path.Combine(root, "OwnAssets/heroes");
        Directory.CreateDirectory(high); Directory.CreateDirectory(low);
        var stem = sample ? "staff_cast_south" : StaffSpec.Stem;
        var overlay = new JsonArray();
        for (var p = 0; p < atlas.Pages.Count; p++)
        {
            var file = SpriteMeta.PageFile(stem + ".png", p); var image = atlas.Final(p);
            File.WriteAllBytes(Path.Combine(high, file), Png.Encode(image));
            File.WriteAllBytes(Path.Combine(low, file), Png.Encode(BoxDown(image, 4)));
            overlay.Add(new JsonObject { ["path"] = "own/heroes/" + file, ["scale"] = 4 });
        }
        File.WriteAllText(Path.Combine(high, stem + ".json"), metadata.ToJsonString(StaffSpec.Json));
        File.WriteAllText(Path.Combine(low, stem + ".json"), Downscale(metadata, 4).ToJsonString(StaffSpec.Json));
        overlay.Add(new JsonObject { ["path"] = "own/heroes/" + stem + ".json", ["scale"] = 4 });
        File.WriteAllText(Path.Combine(root, "OwnAssets/remaster/overlay-own.json"), new JsonObject { ["files"] = overlay }.ToJsonString(StaffSpec.Json));
        File.WriteAllText(Path.Combine(root, "staff-report.json"), new JsonObject { ["complete"] = false, ["packing_complete"] = true, ["sample_only"] = sample,
            ["sheets"] = jobs.Length, ["directions"] = dirs, ["release"] = 10, ["tips_missing"] = 0,
            ["tips_manual"] = tipsReport.Count(t => t!["manual"]!.GetValue<bool>()),
            ["tip_coordinates"] = "logical_1x_relative_to_foot", ["art_review_pending"] = true,
            ["runtime_integration"] = "Claude", ["game_installed"] = false }.ToJsonString(StaffSpec.Json));
        Console.WriteLine($"Staff {(sample ? "SOUTH SAMPLE (not installable)" : "PACK")}: {jobs.Length} sheets, {tipsReport.Count} tips, issues=0");
    }

    private static double BodyTop(RgbaImage image)
    {
        var minimum = Math.Max(16, image.Width / 16);
        for (var y = 0; y < image.Height / 2; y++)
        {
            var count = 0;
            for (var x = image.Width / 4; x < image.Width * 3 / 4; x++) if (image.A(x, y) >= 200) count++;
            if (count >= minimum) return y;
        }
        throw new InvalidDataException("Cannot measure hood/body top; set four neutral_body_top_y values in guide-cell coordinates");
    }

    private static void ValidateTip(JsonArray tip, string key)
    {
        if (tip.Count != 2 || tip.Any(v => v is not JsonValue value || !value.TryGetValue<double>(out var n) || !double.IsFinite(n)))
            throw new InvalidDataException("Invalid manual tip: " + key);
    }

    private static RgbaImage StaffCell(RgbaImage sheet, int row, int column, int rows)
    {
        // 작은 독립 성분도 보존한다. 보석이 지팡이 자루와 떨어져 있어도 지우지 않는다.
        var side = sheet.Width / 4;
        return sheet.Crop(column * side, row * (sheet.Height / rows), side, sheet.Height / rows);
    }

    internal static RgbaImage ReadStaffSheet(string path)
    {
        var image = Png.Decode(File.ReadAllBytes(path));
        // 투명 원화에 기존 매트 제거를 겹치면 가는 지팡이와 보석이 깎인다. 옅은 잡음만 지운다.
        for (var i = 0; i < image.Pixels.Length; i += 4)
            if (image.Pixels[i + 3] <= 32) Array.Clear(image.Pixels, i, 4);
        return image;
    }

    internal static RgbaImage Flip(RgbaImage image)
    {
        var result = new RgbaImage(image.Width, image.Height);
        for (var y = 0; y < image.Height; y++) for (var x = 0; x < image.Width; x++)
            Array.Copy(image.Pixels, (y * image.Width + x) * 4, result.Pixels, (y * image.Width + image.Width - 1 - x) * 4, 4);
        return result;
    }

    internal static List<(double X, double Y, double Weight, int Pixels)> FindTips(RgbaImage image)
    {
        var mask = new bool[image.Width * image.Height];
        for (var n = 0; n < mask.Length; n++)
        {
            var p = n * 4; int r = image.Pixels[p], g = image.Pixels[p + 1], b = image.Pixels[p + 2];
            var maximum = Math.Max(r, Math.Max(g, b)); var minimum = Math.Min(r, Math.Min(g, b));
            var chroma = maximum - minimum;
            var hue = chroma == 0 ? 0 : maximum == r ? 60.0 * ((g - b) / (double)chroma % 6)
                : maximum == g ? 60.0 * ((b - r) / (double)chroma + 2) : 60.0 * ((r - g) / (double)chroma + 4);
            if (hue < 0) hue += 360;
            // 개정 규격 3.1: 결정 가장자리의 보라만 검출한다. 옅은 라벤더 코어는 문턱 아래여도 된다.
            mask[n] = image.Pixels[p + 3] >= 160 && maximum > 0 && chroma / (double)maximum >= .35 && hue is >= 260 and <= 290;
        }
        var results = new List<(double X, double Y, double Weight, int Pixels)>();
        for (var n = 0; n < mask.Length; n++)
        {
            if (!mask[n]) continue;
            var queue = new List<int> { n }; mask[n] = false; double sx = 0, sy = 0, weight = 0;
            for (var i = 0; i < queue.Count; i++)
            {
                var p = queue[i]; int x = p % image.Width, y = p / image.Width;
                var offset = p * 4;
                var w = (Math.Max(image.Pixels[offset], Math.Max(image.Pixels[offset + 1], image.Pixels[offset + 2]))
                    - Math.Min(image.Pixels[offset], Math.Min(image.Pixels[offset + 1], image.Pixels[offset + 2]))) * image.Pixels[offset + 3] / 255.0;
                sx += (x + 0.5) * w; sy += (y + 0.5) * w; weight += w;
                for (var dy = -1; dy <= 1; dy++) for (var dx = -1; dx <= 1; dx++)
                {
                    int xx = x + dx, yy = y + dy;
                    if ((uint)xx >= image.Width || (uint)yy >= image.Height) continue;
                    var next = yy * image.Width + xx;
                    if (mask[next]) { mask[next] = false; queue.Add(next); }
                }
            }
            if (queue.Count >= 4 && weight > 0) results.Add((sx / weight, sy / weight, weight, queue.Count));
        }
        return results;
    }

    internal static JsonObject Downscale(JsonObject source, int factor)
    {
        var result = source.DeepClone().AsObject(); result["scale"] = source["scale"]!.GetValue<int>() / factor;
        int D(JsonNode n) => n.GetValue<int>() % factor == 0 ? n.GetValue<int>() / factor : throw new InvalidDataException("Non-divisible staff registration");
        foreach (var size in result["pages"]!.AsArray()) for (var i = 0; i < 2; i++) size![i] = D(size[i]!);
        foreach (var entry in result["actions"]!.AsObject())
        {
            var clip = entry.Value!;
            for (var i = 0; i < 2; i++) clip["cell"]![i] = D(clip["cell"]![i]!);
            foreach (var rect in clip["rects"]!.AsArray()) for (var i = 1; i < 7; i++) rect![i] = D(rect[i]!);
            // tips는 항상 발 기준 논리 1x 좌표다. 단계 프레임 번호와 함께 그대로 보존한다.
        }
        return result;
    }
}
