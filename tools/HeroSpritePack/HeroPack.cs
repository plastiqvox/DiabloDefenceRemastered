using System.Text.Json;
using System.Text.Json.Nodes;
using System.Security.Cryptography;
using DiabloAssetImporter.Imaging;
using static PixelOps;

internal static class HeroPack
{
    public static void Build(string project, string work, string[] looks)
    {
        // 장비 외형만 교체할 때는 이미 설치된 같은 갑옷의 사망 그림을 유지한다.
        foreach (var look in looks.Where(l => !looks.Contains(l[0] + "n", StringComparer.Ordinal)))
        {
            var file = Path.Combine(project, "OwnAssets/heroes", "s" + look[0] + "n.json");
            var death = SpriteMeta.Read(file);
            if (!death.TryGetAction("die", out var clip) || clip.Frames != 20 || clip.Directions != 8 || clip.Cell.X != 160 || clip.Cell.Y != 192)
                throw new InvalidDataException("Existing shared death clip is incompatible: " + look);
        }
        var jobs = JsonNode.Parse(File.ReadAllText(Path.Combine(work, "frames.json")))!.AsArray();
        var output = Path.Combine(work, "pack"); var reports = new JsonArray(); var overlay = new JsonArray(); var rigReport = new JsonArray();
        var json = new JsonSerializerOptions { WriteIndented = true };
        foreach (var look in looks)
        {
            var source = "s" + look;
            var registration = SpriteMeta.Read(Path.Combine(work, "registration", look + ".json"));
            var atlas = new Atlas(); var actions = new JsonObject(); var counts = new JsonObject();
            foreach (var (action, original) in registration.Actions)
            {
                var sheets = new RgbaImage[5]; var cuts = new int[]?[5]; var layouts = new JsonNode[5];
                for (var d = 0; d < 5; d++)
                {
                    var job = jobs.Single(j => j!["id"]!.GetValue<string>() == look && j["action"]!.GetValue<string>() == action && j["direction"]!.GetValue<int>() == d)!;
                    if (job["frames"]!.GetValue<int>() != original.Frames) throw new InvalidDataException("Frame count changed: " + look + "/" + action);
                    sheets[d] = LoadSheet(Path.Combine(work, job["file"]!.GetValue<string>()));
                    layouts[d] = job;
                    cuts[d] = ReadCuts(job, sheets[d], job["rows"]!.GetValue<int>());
                }
                var allRects = new JsonArray();
                for (var d = 0; d < 8; d++)
                {
                    int view = d > 4 ? 8 - d : d;
                    var job = layouts[view];
                    int rows = job["rows"]!.GetValue<int>(), referenceRows = job["reference_rows"]?.GetValue<int>() ?? 0;
                    var sheet = sheets[view]; var layout = cuts[view];
                    var sourceMirrored = job["source_mirrored"]?.GetValue<bool>() == true;
                    // 오른쪽을 향해 제작한 원화는 칸 안에서 먼저 반전해 게임의 서쪽 원화 방향 순서로 등록한다.
                    // 시트 전체를 뒤집으면 프레임 순서까지 바뀌므로 각 포즈에만 적용한다.
                    RgbaImage PoseCell(int row, int column)
                    {
                        var pose = Cell(sheet, row, column, rows, layout);
                        if (!sourceMirrored) return pose;
                        var flipped = new RgbaImage(pose.Width, pose.Height);
                        for (var py = 0; py < pose.Height; py++) for (var px = 0; px < pose.Width; px++)
                            Array.Copy(pose.Pixels, (py * pose.Width + px) * 4, flipped.Pixels, (py * pose.Width + pose.Width - px - 1) * 4, 4);
                        return flipped;
                    }
                    var firstCell = PoseCell(referenceRows, 0);
                    var first = firstCell.AlphaBounds() ?? throw new InvalidDataException("Empty registration: " + look + "/" + action);
                    var reference = original.Rect(d, 1);
                    double scale = reference.H * (4.0 / registration.Scale) / first.H;
                    int firstX = d > 4 ? firstCell.Width - first.X - first.W : first.X;
                    double offsetX = (reference.Ox + reference.W / 2.0) * 4 / registration.Scale - (firstX + first.W / 2.0) * scale;
                    double sourceFootY = 0;
                    if (referenceRows > 0)
                    {
                        if (referenceRows != 1) throw new InvalidDataException("Expected one calibration row");
                        var neutralHeights = new List<int>(); var neutralFeet = new List<double>();
                        for (var column = 0; column < 4; column++)
                        {
                            var neutral = PoseCell(0, column);
                            var b = neutral.AlphaBounds() ?? throw new InvalidDataException("Empty neutral calibration: " + look + "/" + action);
                            if (b.X < 2 || b.Y < 2 || b.X + b.W > neutral.Width - 2 || b.Y + b.H > neutral.Height - 2)
                                throw new InvalidDataException("Cropped neutral calibration: " + look + "/" + action);
                            neutralHeights.Add(b.H); neutralFeet.Add(b.Y + b.H);
                        }
                        neutralHeights.Sort(); neutralFeet.Sort();
                        double neutralHeight = (neutralHeights[1] + neutralHeights[2]) / 2.0;
                        if (neutralHeights[^1] / (double)neutralHeights[0] > 1.08)
                            throw new InvalidDataException("Inconsistent neutral body scale: " + look + "/" + action + "/" + view);
                        var target = job["body_height"]!.GetValue<double>();
                        if (!double.IsFinite(target) || target is < 40 or > 100) throw new InvalidDataException("Invalid neutral body height");
                        scale = target * 4 / neutralHeight;
                        sourceFootY = (neutralFeet[1] + neutralFeet[2]) / 2;
                        if (d <= 4) rigReport.Add(new JsonObject { ["look"] = look, ["action"] = action, ["direction"] = d,
                            ["target_body_height"] = target, ["source_neutral_height"] = neutralHeight, ["fixed_scale"] = scale,
                            ["source_foot_y"] = sourceFootY, ["source_mirrored"] = sourceMirrored, ["neutral_heights"] = JsonSerializer.SerializeToNode(neutralHeights) });
                    }
                    var hashes = new HashSet<string>();
                    for (var frame = 0; frame < original.Frames; frame++)
                    {
                        var cell = PoseCell(frame / 4 + referenceRows, frame % 4);
                        var b = cell.AlphaBounds() ?? throw new InvalidDataException($"Empty frame: {look}/{action}/{d}/{frame}");
                        if (b.X < 2 || b.Y < 2 || b.X + b.W > cell.Width - 2 || b.Y + b.H > cell.Height - 2) throw new InvalidDataException($"Source crop: {look}/{action}/{d}/{frame}");
                        var body = cell.Crop(b.X, b.Y, b.W, b.H);
                        if (HasWhiteFringe(body)) throw new InvalidDataException($"White background: {look}/{action}/{d}/{frame}");
                        var ground = original.Rect(d, frame + 1);
                        int w = Math.Max(4, (int)Math.Round(body.Width * scale)), h = Math.Max(4, (int)Math.Round(body.Height * scale));
                        body = Defringe(Resize(body, w, h, referenceRows == 0 && d > 4));
                        int imageX = d > 4 ? cell.Width - b.X - b.W : b.X;
                        int ox = Round4((int)Math.Round(offsetX + imageX * scale));
                        // 이전 제작 모드는 원래 프레임의 바닥 위치를 유지한다.
                        int oy = Round4((int)Math.Round((ground.Oy + ground.H) * 4.0 / registration.Scale - h));
                        if (referenceRows > 0)
                        {
                            // 공통 중립 체격·발 축을 쓰고 생성 포즈를 프레임마다 확대하거나 재중앙 정렬하지 않는다.
                            ox = Round4((int)Math.Round(80 * 4 + (b.X - cell.Width / 2.0) * scale));
                            int row = frame / 4 + referenceRows;
                            // 투명 여백에서 자른 경계는 포즈의 원래 격자 좌표를 바꾸지 않는다.
                            double sourceY = b.Y + (layout is null ? 0 : layout[row] - row * sheet.Height / rows);
                            oy = Round4((int)Math.Round(136 * 4 + (sourceY - sourceFootY) * scale));
                        }
                        var tile = new RgbaImage(Up4(w), Up4(h)); tile.Blit(body, 0, 0, w, h, 0, 0);
                        if (referenceRows > 0 && d > 4)
                        {
                            var mirrored = new RgbaImage(tile.Width, tile.Height);
                            for (var py = 0; py < tile.Height; py++) for (var px = 0; px < tile.Width; px++)
                                Array.Copy(tile.Pixels, (py * tile.Width + px) * 4, mirrored.Pixels, (py * tile.Width + tile.Width - px - 1) * 4, 4);
                            tile = mirrored;
                            ox = 80 * 8 - ox - tile.Width;
                        }
                        if (ox < 0 || oy < 0 || ox + tile.Width > 640 || oy + tile.Height > 768) throw new InvalidDataException($"Registered crop: {look}/{action}/{d}/{frame}: ({ox},{oy}) {tile.Width}x{tile.Height}");
                        hashes.Add(Convert.ToHexString(SHA256.HashData(tile.Pixels)));
                        allRects.Add(JsonSerializer.SerializeToNode(atlas.Add(tile, ox, oy)));
                    }
                    if (hashes.Count != original.Frames) throw new InvalidDataException($"Repeated poses: {look}/{action}/{d}: {hashes.Count}/{original.Frames}");
                    counts[action + "_d" + d] = hashes.Count;
                }
                actions[action] = new JsonObject { ["cell"] = new JsonArray(640, 768), ["directions"] = 8, ["frames"] = original.Frames, ["rects"] = allRects };
            }
            var metadata = new JsonObject { ["format"] = 3, ["scale"] = 4, ["pages"] = JsonSerializer.SerializeToNode(atlas.Sizes()), ["actions"] = actions };
            var parsed = SpriteMeta.Parse(metadata.ToJsonString());
            var errors = parsed.Validate(); if (errors.Count > 0) throw new InvalidDataException(string.Join('\n', errors));
            VerifyPackedFrames(parsed, atlas.Pages);
            VerifyPackedFrames(parsed.Downscale(2), Enumerable.Range(0, atlas.Pages.Count).Select(p => BoxDown(atlas.Final(p), 2)).ToList());
            var low = Path.Combine(output, "OwnAssets/heroes"); var high = Path.Combine(output, "OwnAssets/remaster/own/heroes");
            Directory.CreateDirectory(low); Directory.CreateDirectory(high);
            for (var p = 0; p < atlas.Pages.Count; p++)
            {
                var file = SpriteMeta.PageFile(source + ".png", p); var image = atlas.Final(p);
                File.WriteAllBytes(Path.Combine(high, file), Png.Encode(image));
                File.WriteAllBytes(Path.Combine(low, file), Png.Encode(BoxDown(image, 4)));
                overlay.Add(new JsonObject { ["path"] = "own/heroes/" + file, ["scale"] = 4 });
            }
            File.WriteAllText(Path.Combine(high, source + ".json"), metadata.ToJsonString(json));
            File.WriteAllBytes(Path.Combine(low, source + ".json"), AssetJson.Serialize(parsed.Downscale(4)));
            overlay.Add(new JsonObject { ["path"] = "own/heroes/" + source + ".json", ["scale"] = 4 });
            reports.Add(new JsonObject { ["look"] = look, ["full_frames"] = true, ["logical_frames"] = registration.Actions.Sum(a => a.Value.Frames * 8),
                ["drawn_views"] = 5, ["mirrored_views"] = 3, ["pages"] = atlas.Pages.Count, ["unique_frames"] = counts });
        }
        File.WriteAllText(Path.Combine(output, "OwnAssets/remaster/overlay-own.json"), new JsonObject { ["files"] = overlay }.ToJsonString(json));
        File.WriteAllText(Path.Combine(work, "pack-report.json"), reports.ToJsonString(json));
        File.WriteAllText(Path.Combine(work, "rig-report.json"), rigReport.ToJsonString(json));
        Bindings.Prepare(project, output, looks);
        Console.WriteLine($"Packed {looks.Length} looks, {reports.Sum(r => r!["logical_frames"]!.GetValue<int>())} unique runtime body frames");
    }
}
