using System.Text.Json;
using System.Text.Json.Nodes;
using DiabloAssetImporter.Imaging;
using static PixelOps;

internal static class MobilityPack
{
    // 4열 × 4행. 앞 두 줄은 달리기, 뒤 두 줄은 대시. 좌표는 원화 전체 기준이다.
    private record Rig(double Scale, int[] X, int[] Y, int[] Tips, int[] Rows, int[] Order);

    public static void Build(string work)
    {
        var rigs = JsonSerializer.Deserialize<Rig[]>(File.ReadAllText(Path.Combine(work, "registration.json")),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        var sheets = Enumerable.Range(0, 5).Select(i => StaffPacking.ReadStaffSheet(Path.Combine(work, $"d{i}.png"))).ToArray();
        var atlas = new Atlas();
        var actions = new JsonObject();
        foreach (var action in new[] { "run", "dash" })
        {
            var rects = new JsonArray();
            var tips = new JsonArray();
            for (var d = 0; d < 8; d++)
            for (var f = 0; f < 8; f++)
            {
                var view = Math.Min(d, 8 - d);
                var rig = rigs[view];
                var src = sheets[view];
                var index = action == "run" ? rig.Order[f] : f + 8;
                var col = index % 4;
                var row = index / 4;
                // 한껏 엎드리는 세 번째 줄에서 보석과 옆 칸의 망토 사이를 자른다.
                int[] cuts = [0, src.Width / 4, src.Width / 2, row == 2 && view is 1 or 2 ? 933 : src.Width * 3 / 4, src.Width];
                var cell = Cell(src, row, col, 4, rig.Rows, cuts);
                var b = cell.AlphaBounds() ?? throw new InvalidDataException("Empty pose");
                if (b.X == 0 || b.Y == 0 || b.X + b.W >= cell.Width || b.Y + b.H >= cell.Height)
                    throw new InvalidDataException($"Check cuts {view}/{index} ({b})");
                var s = rig.Scale;
                int Scaled(int p) => (int)Math.Round(p * s);
                var x = 320 + Scaled(cuts[col] + b.X - rig.X[index]);
                var y = 544 + Scaled(rig.Rows[row] + b.Y - rig.Y[index]);
                var ox = x & ~3;
                var oy = y & ~3;
                var pose = Resize(cell.Crop(b.X, b.Y, b.W, b.H), Scaled(b.W), Scaled(b.H), false);
                var tile = new RgbaImage(Up4(pose.Width + x - ox), Up4(pose.Height + y - oy));
                tile.DrawOver(pose, x - ox, y - oy);
                if (d > 4) { tile = StaffPacking.Flip(tile); ox = 640 - ox - tile.Width; }
                if (HasWhiteFringe(tile)) throw new InvalidDataException($"Matte {view}/{index}");
                rects.Add(JsonSerializer.SerializeToNode(atlas.Add(tile, ox, oy)));
                tips.Add(new JsonArray((d > 4 ? -1 : 1) * Scaled(rig.Tips[2 * index] - rig.X[index]) / 4.0,
                    Scaled(rig.Tips[2 * index + 1] - rig.Y[index]) / 4.0));
            }
            actions[action] = new JsonObject { ["cell"] = new JsonArray(640, 768), ["directions"] = 8,
                ["frames"] = 8, ["tips"] = tips, ["rects"] = rects };
        }
        var meta = new JsonObject { ["format"] = 3, ["scale"] = 4,
            ["pages"] = JsonSerializer.SerializeToNode(atlas.Sizes()), ["actions"] = actions };
        foreach (var factor in new[] { 1, 2, 4 })
        {
            var scaled = StaffPacking.Downscale(meta, factor);
            var parsed = SpriteMeta.Parse(scaled.ToJsonString());
            var errors = parsed.Validate();
            if (errors.Count > 0) throw new InvalidDataException(string.Join("\n", errors));
            var pages = Enumerable.Range(0, atlas.Pages.Count).Select(i =>
                factor == 1 ? atlas.Final(i) : BoxDown(atlas.Final(i), factor)).ToArray();
            VerifyPackedFrames(parsed, pages);
            if (factor == 2) continue;
            var dir = Path.Combine(work, "pack", factor == 1 ? "remaster/own/heroes" : "heroes");
            Directory.CreateDirectory(dir);
            for (var i = 0; i < pages.Length; i++)
                File.WriteAllBytes(Path.Combine(dir, SpriteMeta.PageFile("staff_mobility.png", i)), Png.Encode(pages[i]));
            File.WriteAllText(Path.Combine(dir, "staff_mobility.json"), scaled.ToJsonString(StaffSpec.Json));
        }
    }
}
