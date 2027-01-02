using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using DiabloAssetImporter.Imaging;
using static PixelOps;

if (args is ["--crypt-walk", var walkSource, var walkOutput])
    return CryptWalkPack.Build(walkSource, walkOutput);

if (args is ["--crypt-combat", var combatWork, var combatDir])
    return CryptCombatPack.Build(combatWork, combatDir);

if (args is ["--arken-combo", var comboWork, var comboDir, var comboTable])
    return ArkenComboPack.Build(comboWork, comboDir, comboTable);

if (args is ["--morden-skins", var skinDir, var skinFile])
    return MordenSkinPack.Build(skinDir, skinFile);

if (args is ["--isella-skins", var bowDir, var bowFile])
    return MordenSkinPack.Build(bowDir, bowFile, "isella", [("cape", 1.1f), ("skirt", 1.1f), ("hair", 1.2f), ("metal", 1f)]);

// 천과 머리카락의 덧칠 여덟 장(<폴더>/_0.png …)을 한 파일로 묶는다
if (args is ["--weave-paint", var paintDir, var paintFile])
    return MordenSkinPack.Build(paintDir, paintFile, "", [.. Enumerable.Range(0, DiabloDefenceRemastered.Core.Art.IsellaRig.Directions).Select(d => ($"{d}", 1f))]);

if (args is ["--grave-skins", var graveSkins, var graveFile])
    return MordenSkinPack.Build(graveSkins, graveFile, "grave", [("apron", 1.1f), ("skirt", 1.1f), ("hair", 1.2f), ("metal", 1f)]);

if (args is ["--captain-skins", var captainSkins, var captainFile])
    return MordenSkinPack.Build(captainSkins, captainFile, "captain", [("hide", 1.05f), ("coat", 1.1f), ("hair", 1.2f), ("metal", 1f)]);

if (args is ["--bone-combo", var boneFrames, var boneTables, var boneDir, var boneTable])
    return BoneComboPack.Build(boneFrames, boneTables, boneDir, boneTable);

if (args is ["--zombie-body", var zombieFrames, var zombieTable, var zombieDir, var zombieCode])
    return ZombieBodyPack.Build(zombieFrames, zombieTable, zombieDir, zombieCode);

if (args is ["--pilgrim", var pilgrimWork, var pilgrimDir, .. var pilgrimLooks] && pilgrimLooks.Length > 0)
    return PilgrimPack.Build(pilgrimWork, pilgrimDir, pilgrimLooks);

if (args is ["--crypt-cadence", var workDir, var targetDir])
    return CryptCadencePack.Build(workDir, targetDir);

if (args is ["--burning-dead", var burningWork, var burningDir])
    return BurningPack.Build(burningWork, burningDir);

if (args is ["--ossuary" or "--withered", var undeadWork, var undeadDir])
{
    try { return OssuaryPack.Build(undeadWork, undeadDir, withered: args[0] == "--withered"); }
    catch (InvalidDataException e) { Console.Error.WriteLine(e.Message); return 1; }
}

if (args is ["--arken", var arkenWork, var arkenDir])
    return ArkenPack.Build(arkenWork, arkenDir);

if (args is ["--gravedigger", var graveWork, var graveDir])
{
    try { return GravediggerPack.Build(graveWork, graveDir); }
    catch (InvalidDataException e) { Console.Error.WriteLine(e.Message); return 1; }
}

if (args is ["--idle", var ownAssets, var idleDir, var idleReview])
{
    try { return IdlePack.Build(ownAssets, idleDir, idleReview); }
    catch (InvalidDataException e) { Console.Error.WriteLine(e.Message); return 1; }
}

if (args is ["--blackash-2d", var work, var paintedDir])
{
    try { return PaintedBlackash.Build(work, paintedDir); }
    catch (InvalidDataException e) { Console.Error.WriteLine(e.Message); return 1; }
}

if (args is ["--archers", var baselineDir, var outputDir])
    return ArcherPack.Build(baselineDir, outputDir);

if (args is ["--archer-review", var sourceDir, var reviewDir])
    return ArcherPack.Review(sourceDir, reviewDir);

if (args is ["--blackash-arms", var source, var destination])
    return BlackashArms.Build(source, destination);

if (args.Length != 3) { Console.Error.WriteLine("UnitScalePack <baseline> <calibration.json> <output>"); return 64; }
try
{
    var baseline = Path.GetFullPath(args[0]); var output = Path.GetFullPath(args[2]);
    var calibration = JsonNode.Parse(File.ReadAllText(args[1]))!;
    if (calibration["reviewed"]?.GetValue<bool>() != true) throw new InvalidDataException("Scale calibration needs review");
    var report = new JsonArray(); var overlay = new JsonArray();
    foreach (var unit in calibration["units"]!.AsArray())
    {
        var id = unit!["id"]!.GetValue<string>(); var group = unit["group"]!.GetValue<string>();
        if (Path.GetFileName(id) != id || group is not ("heroes" or "monsters" or "bosses")) throw new InvalidDataException("Invalid unit path");
        var input = Path.Combine(baseline, "high", group);
        foreach (var (name, hash) in unit["source_hashes"]!.AsObject())
        {
            if (Path.GetFileName(name) != name) throw new InvalidDataException("Invalid source file");
            if (Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(input, name)))) != hash!.GetValue<string>())
                throw new InvalidDataException("Calibration source changed: " + id + "/" + name);
        }
        var original = SpriteMeta.Read(Path.Combine(input, id + ".json"));
        if (original.Scale != 4) throw new InvalidDataException("Expected 4x source");
        var origin = unit["origin"]!.AsArray(); int anchorX = origin[0]!.GetValue<int>() * 4, anchorY = origin[1]!.GetValue<int>() * 4;
        // 검수한 공격 접지 보정은 기본 6px보다 큰 등록 오차를 명시적으로 허용한다.
        int offsetLimit = unit["max_offset_4x"]?.GetValue<int>() ?? 24;
        if (offsetLimit is < 24 or > 64 || offsetLimit % 4 != 0) throw new InvalidDataException("Invalid offset limit: " + id);
        var pages = new Dictionary<int, RgbaImage>(); var atlas = new Atlas(); var actions = new JsonObject();
        int total = 0, changed = 0, preserved = 0, mirrored = 0, positioned = 0;
        foreach (var (action, clip) in original.Actions)
        {
            var rects = new JsonArray();
            for (var d = 0; d < clip.Directions; d++) for (var frame = 1; frame <= clip.Frames; frame++)
            {
                var mirror = d > 4 && unit["mirror_from_canonical"]?.GetValue<bool>() == true;
                var r = clip.Rect(mirror ? 8 - d : d, frame);
                if (!pages.TryGetValue(r.Page, out var page))
                {
                    page = Png.Decode(File.ReadAllBytes(Path.Combine(input, SpriteMeta.PageFile(id + ".png", r.Page)))); pages.Add(r.Page, page);
                }
                var image = page.Crop(r.X, r.Y, r.W, r.H);
                var key = $"{action}/{d}/{frame}";
                // 반전된 그림도 최초 등록 배율이 다를 수 있어 8방향 값을 먼저 찾는다.
                var entry = unit["frames"]![key] ?? unit["frames"]![$"{action}/{(d > 4 ? 8 - d : d)}/{frame}"];
                double ratio = entry?["correction"]?.GetValue<double>() ?? 1;
                if (ratio is < 0.7 or > 1.4 || !double.IsFinite(ratio)) throw new InvalidDataException("Unreviewed scale: " + id + "/" + key);
                int x = r.Ox, y = r.Oy;
                if (Math.Abs(ratio - 1) >= 0.01)
                {
                    image = Resize(image, Math.Max(4, (int)Math.Round(image.Width * ratio)), Math.Max(4, (int)Math.Round(image.Height * ratio)), false);
                    x = Round4((int)Math.Round(anchorX + (x - anchorX) * ratio));
                    y = Round4((int)Math.Round(anchorY + (y - anchorY) * ratio));
                    changed++;
                }
                else preserved++;
                if (entry?["offset_4x"] is JsonArray offset)
                {
                    if (offset.Count != 2) throw new InvalidDataException("Invalid pose offset: " + id + "/" + key);
                    int dx = offset[0]!.GetValue<int>(), dy = offset[1]!.GetValue<int>();
                    if (dx % 4 != 0 || dy % 4 != 0 || Math.Abs(dx) > offsetLimit || Math.Abs(dy) > offsetLimit)
                        throw new InvalidDataException("Unreviewed pose offset: " + id + "/" + key);
                    x += dx; y += dy;
                    if (dx != 0 || dy != 0) positioned++;
                }
                var tile = new RgbaImage(Up4(image.Width), Up4(image.Height)); tile.Blit(image, 0, 0, image.Width, image.Height, 0, 0);
                if (mirror)
                {
                    // 보정된 같은 포즈를 그대로 반전해 재샘플링·등록 배율 차이를 없앤다.
                    var flipped = new RgbaImage(tile.Width, tile.Height);
                    for (var py = 0; py < tile.Height; py++) for (var px = 0; px < tile.Width; px++)
                        Array.Copy(tile.Pixels, (py * tile.Width + px) * 4, flipped.Pixels, (py * tile.Width + tile.Width - px - 1) * 4, 4);
                    tile = flipped;
                    x = 2 * anchorX - x - tile.Width;
                    mirrored++;
                }
                if (x < 0 || y < 0 || x + tile.Width > clip.Cell.X || y + tile.Height > clip.Cell.Y)
                    throw new InvalidDataException($"Pose outside original cell: {id}/{action}/{d}/{frame}");
                rects.Add(JsonSerializer.SerializeToNode(atlas.Add(tile, x, y))); total++;
            }
            actions[action] = new JsonObject { ["cell"] = new JsonArray(clip.Cell.X, clip.Cell.Y), ["directions"] = clip.Directions, ["frames"] = clip.Frames, ["rects"] = rects };
        }
        var metadata = new JsonObject { ["format"] = 3, ["scale"] = 4, ["pages"] = JsonSerializer.SerializeToNode(atlas.Sizes()), ["actions"] = actions };
        var parsed = SpriteMeta.Parse(metadata.ToJsonString()); var errors = parsed.Validate();
        if (errors.Count > 0) throw new InvalidDataException(string.Join('\n', errors));
        VerifyPackedFrames(parsed, atlas.Pages);
        VerifyPackedFrames(parsed.Downscale(2), Enumerable.Range(0, atlas.Pages.Count).Select(p => BoxDown(atlas.Final(p), 2)).ToList());
        var high = Path.Combine(output, "OwnAssets/remaster/own", group); var low = Path.Combine(output, "OwnAssets", group);
        Directory.CreateDirectory(high); Directory.CreateDirectory(low);
        for (var p = 0; p < atlas.Pages.Count; p++)
        {
            var name = SpriteMeta.PageFile(id + ".png", p); var image = atlas.Final(p);
            File.WriteAllBytes(Path.Combine(high, name), Png.Encode(image)); File.WriteAllBytes(Path.Combine(low, name), Png.Encode(BoxDown(image, 4)));
            overlay.Add(new JsonObject { ["path"] = $"own/{group}/{name}", ["scale"] = 4 });
        }
        File.WriteAllText(Path.Combine(high, id + ".json"), metadata.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        File.WriteAllBytes(Path.Combine(low, id + ".json"), AssetJson.Serialize(parsed.Downscale(4)));
        overlay.Add(new JsonObject { ["path"] = $"own/{group}/{id}.json", ["scale"] = 4 });
        report.Add(new JsonObject { ["id"] = id, ["group"] = group, ["frames"] = total, ["scaled"] = changed, ["preserved"] = preserved, ["mirrored"] = mirrored, ["positioned"] = positioned, ["pages"] = atlas.Pages.Count });
        Console.WriteLine($"{id}: {changed}/{total} frames scaled, original clip contract preserved");
    }
    File.WriteAllText(Path.Combine(output, "OwnAssets/remaster/overlay-own.json"), new JsonObject { ["files"] = overlay }.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    File.WriteAllText(Path.Combine(output, "unit-scale-report.json"), report.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    var calibrationBytes = File.ReadAllBytes(args[1]);
    File.WriteAllBytes(Path.Combine(output, "unit-scale-calibration.json"), calibrationBytes);
    var files = new JsonArray();
    foreach (var entry in overlay)
    {
        var path = entry!["path"]!.GetValue<string>();
        foreach (var relative in new[] { "OwnAssets/" + path[4..], "OwnAssets/remaster/" + path }) AddFile(relative);
    }
    AddFile("OwnAssets/remaster/overlay-own.json");
    File.WriteAllText(Path.Combine(output, "unit-scale-manifest.json"), new JsonObject {
        ["calibration_sha256"] = Convert.ToHexString(SHA256.HashData(calibrationBytes)), ["files"] = files
    }.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    return 0;

    void AddFile(string relative) => files.Add(new JsonObject {
        ["path"] = relative, ["sha256"] = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(output, relative))))
    });
}
catch (Exception exception) when (exception is InvalidDataException or IOException)
{
    Console.Error.WriteLine(exception.Message); return 65;
}
