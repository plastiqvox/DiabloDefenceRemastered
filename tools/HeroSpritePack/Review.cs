using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using DiabloAssetImporter.Imaging;
using static PixelOps;

internal static class Review
{
    public static void Inspect(string work, string[] looks)
    {
        var jobs = JsonNode.Parse(File.ReadAllText(Path.Combine(work, "frames.json")))!.AsArray();
        var inspected = new JsonArray(); var pending = new JsonArray();
        var overviews = new Dictionary<string, RgbaImage>();
        var directory = Path.Combine(work, "inspection"); Directory.CreateDirectory(directory);
        foreach (var job in jobs.Where(j => looks.Contains(j!["id"]!.GetValue<string>(), StringComparer.Ordinal)))
        {
            var file = job!["file"]!.GetValue<string>(); var path = Path.Combine(work, file);
            if (!File.Exists(path)) { pending.Add(file); continue; }
            int frames = job["frames"]!.GetValue<int>(), rows = job["rows"]!.GetValue<int>();
            int referenceRows = job["reference_rows"]?.GetValue<int>() ?? 0;
            var image = LoadSheet(path); var cuts = ReadCuts(job, image, rows);
            var poses = new List<RgbaImage>(); var hashes = new HashSet<string>(); var issues = new JsonArray();
            for (var frame = 0; frame < frames; frame++)
            {
                var cell = Cell(image, frame / 4 + referenceRows, frame % 4, rows, cuts); var bounds = cell.AlphaBounds();
                if (bounds is not { } b) { issues.Add($"empty frame {frame + 1}"); poses.Add(new(1, 1)); continue; }
                if (b.X < 2 || b.Y < 2 || b.X + b.W > cell.Width - 2 || b.Y + b.H > cell.Height - 2) issues.Add($"edge frame {frame + 1}");
                var pose = cell.Crop(b.X, b.Y, b.W, b.H); poses.Add(pose);
                if (HasWhiteFringe(pose)) issues.Add($"white fringe frame {frame + 1}");
                hashes.Add(Convert.ToHexString(SHA256.HashData(pose.Pixels)));
            }
            if (hashes.Count != frames) issues.Add($"unique {hashes.Count}/{frames}");
            double scale = Math.Min(224.0 / poses.Max(p => p.Width), 280.0 / poses.Max(p => p.Height));
            var contact = new RgbaImage(1024, (rows - referenceRows) * 320);
            for (var frame = 0; frame < frames; frame++)
            {
                var pose = Resize(poses[frame], Math.Max(1, (int)Math.Round(poses[frame].Width * scale)), Math.Max(1, (int)Math.Round(poses[frame].Height * scale)), false);
                contact.Blit(pose, 0, 0, pose.Width, pose.Height, frame % 4 * 256 + (256 - pose.Width) / 2, frame / 4 * 320 + 304 - pose.Height);
            }
            File.WriteAllBytes(Path.Combine(directory, file), Png.Encode(contact));
            string look = job["id"]!.GetValue<string>(), action = job["action"]!.GetValue<string>();
            if (!overviews.TryGetValue(look, out var overview)) overviews.Add(look, overview = new RgbaImage(1280, 1200));
            int actionRow = Array.IndexOf(new[] { "idle", "walk", "cast", "die" }, action);
            int selected = action == "die" ? frames - 1 : action == "cast" ? 7 : frames / 2;
            var sample = poses[selected]; var sampleScale = Math.Min(224.0 / sample.Width, 260.0 / sample.Height);
            sample = Resize(sample, Math.Max(1, (int)Math.Round(sample.Width * sampleScale)), Math.Max(1, (int)Math.Round(sample.Height * sampleScale)), false);
            int direction = job["direction"]!.GetValue<int>();
            overview.Blit(sample, 0, 0, sample.Width, sample.Height, direction * 256 + (256 - sample.Width) / 2, actionRow * 300 + 280 - sample.Height);
            inspected.Add(new JsonObject { ["file"] = file, ["frames"] = frames, ["unique"] = hashes.Count,
                ["row_cuts"] = cuts is null ? null : JsonSerializer.SerializeToNode(cuts), ["issues"] = issues });
        }
        foreach (var (look, overview) in overviews) File.WriteAllBytes(Path.Combine(directory, look + "-overview.png"), Png.Encode(overview));
        File.WriteAllText(Path.Combine(directory, "report.json"), new JsonObject {
            ["looks"] = JsonSerializer.SerializeToNode(looks), ["inspected"] = inspected, ["pending"] = pending }.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine($"Inspected {inspected.Count}/{inspected.Count + pending.Count}; issues {inspected.Sum(j => j!["issues"]!.AsArray().Count)}");
    }
}
