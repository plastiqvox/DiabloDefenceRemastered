using System.Text.Json;
using System.Text.Json.Nodes;
using System.Security.Cryptography;
using DiabloAssetImporter.Imaging;

if (args.Length is < 2 or > 4 || args.Length >= 3 && args[2] is not ("full" or "inspect" or "guides" or "bindings" or "larva")) { Console.Error.WriteLine("MonsterSpritePack <game project> <animation sheets> [full|inspect|guides|bindings|larva] [monster id]"); return 64; }
try
{
var project = Path.GetFullPath(args[0]);
var work = Path.GetFullPath(args[1]);
var output = Path.Combine(work, "pack");
if (args.Length >= 3 && args[2] == "guides") { Guides.Generate(project, work); return 0; }
if (args.Length >= 3 && args[2] == "bindings") { Bindings.Prepare(project, output); return 0; }
if (args.Length >= 3 && args[2] == "larva") { PackLarva(work, output); return 0; }
var jobs = JsonNode.Parse(File.ReadAllText(Path.Combine(work, "frames.json")))!.AsArray();
var json = new JsonSerializerOptions { WriteIndented = true };
var read = new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
if (args.Length >= 3 && args[2] == "inspect")
{
    var inspected = new JsonArray(); var pending = new JsonArray();
    var overviews = new Dictionary<string, RgbaImage>();
    var directory = Path.Combine(work, "inspection"); Directory.CreateDirectory(directory);
    foreach (var job in jobs)
    {
        var file = job!["file"]!.GetValue<string>(); var path = Path.Combine(work, file);
        if (!File.Exists(path)) { pending.Add(file); continue; }
        var frames = job["frames"]!.GetValue<int>(); var rows = job["rows"]!.GetValue<int>();
        var image = LoadSheet(path); var cuts = ReadCuts(job, image, rows); var poses = new List<RgbaImage>(); var hashes = new HashSet<string>(); var issues = new JsonArray();
        for (var frame = 0; frame < frames; frame++)
        {
            var cell = Cell(image, frame / 4, frame % 4, rows, cuts); var bounds = cell.AlphaBounds();
            if (bounds is not { } b) { issues.Add($"empty frame {frame + 1}"); poses.Add(new(1, 1)); continue; }
            if (b.X < 2 || b.Y < 2 || b.X + b.W > cell.Width - 2 || b.Y + b.H > cell.Height - 2) issues.Add($"edge frame {frame + 1}");
            var pose = cell.Crop(b.X, b.Y, b.W, b.H); poses.Add(pose);
            if (HasWhiteFringe(pose)) issues.Add($"white fringe frame {frame + 1}");
            hashes.Add(Convert.ToHexString(SHA256.HashData(pose.Pixels)));
        }
        if (hashes.Count != frames) issues.Add($"unique {hashes.Count}/{frames}");
        double scale = Math.Min(224.0 / poses.Max(p => p.Width), 280.0 / poses.Max(p => p.Height));
        var contact = new RgbaImage(1024, rows * 320);
        for (var frame = 0; frame < frames; frame++)
        {
            var pose = Resize(poses[frame], Math.Max(1, (int)Math.Round(poses[frame].Width * scale)), Math.Max(1, (int)Math.Round(poses[frame].Height * scale)), false);
            contact.Blit(pose, 0, 0, pose.Width, pose.Height, frame % 4 * 256 + (256 - pose.Width) / 2, frame / 4 * 320 + 304 - pose.Height);
        }
        File.WriteAllBytes(Path.Combine(directory, file), Png.Encode(contact));
        var id = job["id"]!.GetValue<string>(); var action = job["action"]!.GetValue<string>();
        if (!overviews.TryGetValue(id, out var overview)) overviews.Add(id, overview = new RgbaImage(1280, 1500));
        var actionRow = Array.IndexOf(new[] { "idle", "walk", "attack", "special", "die" }, action);
        var selected = action is "die" or "special" ? frames - 1 : action == "attack" ? (id == "archer" ? 11 : 7) : frames / 2;
        var sample = poses[selected];
        var sampleScale = Math.Min(224.0 / sample.Width, 260.0 / sample.Height);
        sample = Resize(sample, Math.Max(1, (int)Math.Round(sample.Width * sampleScale)), Math.Max(1, (int)Math.Round(sample.Height * sampleScale)), false);
        var direction = job["direction"]!.GetValue<int>();
        overview.Blit(sample, 0, 0, sample.Width, sample.Height, direction * 256 + (256 - sample.Width) / 2, actionRow * 300 + 280 - sample.Height);
        inspected.Add(new JsonObject { ["file"] = file, ["frames"] = frames, ["unique"] = hashes.Count, ["row_cuts"] = cuts is null ? null : JsonSerializer.SerializeToNode(cuts), ["issues"] = issues });
    }
    foreach (var (id, overview) in overviews) File.WriteAllBytes(Path.Combine(directory, id + "-overview.png"), Png.Encode(overview));
    File.WriteAllText(Path.Combine(directory, "report.json"), new JsonObject { ["inspected"] = inspected, ["pending"] = pending }.ToJsonString(json));
    Console.WriteLine($"Inspected {inspected.Count}/95; issues {inspected.Sum(j => j!["issues"]!.AsArray().Count)}"); return 0;
}
var originalDefs = JsonNode.Parse(File.ReadAllText(Path.Combine(project, "Data/sprites/monsters.json")), documentOptions: read)!;
var sprites = new JsonArray(); var sets = new JsonArray(); var overlay = new JsonArray(); var report = new JsonArray();
foreach (var spec in new[] {
    new Spec("axe", "skelaxe", 160, 136),
    new Spec("archer", "skelbow", 160, 136),
    new Spec("zombie", "zombie", 160, 136),
    new Spec("captain", "skelsd", 160, 136) })
{
    if (args.Length == 4 && args[3] != spec.Id) continue;
    var stem = spec.Id.Replace('-', '_');
    var original = SpriteMeta.Read(Path.Combine(project, "Assets/d1/monsters", spec.Source + ".json"));
    var registrationPath = Path.Combine(work, "registration", stem + ".json");
    var registered = SpriteMeta.Read(File.Exists(registrationPath) ? registrationPath : Path.Combine(project, "OwnAssets/remaster/own/monsters", stem + ".json"));
    var sheets = new Dictionary<string, RgbaImage>();
    var layouts = new Dictionary<string, int[]?>();
    foreach (var action in original.Actions.Keys)
    for (var dir = 0; dir < 5; dir++)
    {
        var job = jobs.Single(j => j!["id"]!.GetValue<string>() == spec.Id && j["action"]!.GetValue<string>() == action && j["direction"]!.GetValue<int>() == dir)!;
        if (job["frames"]!.GetValue<int>() != original.Actions[action].Frames || job["columns"]!.GetValue<int>() != 4) throw new InvalidDataException($"Frame manifest mismatch: {spec.Id}/{action}/{dir}");
        var file = job["file"]!.GetValue<string>();
        var image = LoadSheet(Path.Combine(work, file));
        sheets.Add(action + dir, image);
        layouts.Add(action + dir, ReadCuts(job, image, (original.Actions[action].Frames + 3) / 4));
    }
    var pack = new Atlas(); var actions = new JsonObject(); var counts = new JsonObject();
    foreach (var (action, old) in original.Actions)
    {
        var keys = new List<int[]>[8];
        for (var dir = 0; dir < 8; dir++)
        {
            keys[dir] = [];
            var row = dir > 4 ? 8 - dir : dir;
            var rows = (old.Frames + 3) / 4;
            var sheet = sheets[action + row];
            var cuts = layouts[action + row];
            // 일어나는 특수 동작은 마지막 선 포즈로 크기를 맞춘다. 첫 뼛더미를 기준 삼으면 몸 전체가 작아진다.
            var registrationKey = action == "special" && spec.Id != "zombie" ? old.Frames - 1 : 0;
            var firstCell = Cell(sheet, registrationKey / 4, registrationKey % 4, rows, cuts);
            var first = firstCell.AlphaBounds() ?? throw new InvalidDataException($"Empty first cell: {spec.Id}/{action}/{row}");
            var reference = action == "special" ? registered.Actions["idle"].Rect(dir, 1) : registered.Actions[action].Rect(dir, registrationKey + 1);
            var scale = reference.H * (4.0 / registered.Scale) / first.H;
            var firstX = dir > 4 ? firstCell.Width - first.X - first.W : first.X;
            var offsetX = (reference.Ox + reference.W / 2.0) * 4 / registered.Scale - (firstX + first.W / 2.0) * scale;
            var registrationRowOffset = cuts is null ? 0 : cuts[registrationKey / 4] - registrationKey / 4 * sheet.Height / rows;
            var offsetY = (reference.Oy + reference.H) * 4.0 / registered.Scale - (first.Y + first.H + registrationRowOffset) * scale;
            var hashes = new HashSet<string>(StringComparer.Ordinal);
            for (var key = 0; key < old.Frames; key++)
            {
                var cell = Cell(sheet, key / 4, key % 4, rows, cuts);
                var bounds = cell.AlphaBounds() ?? throw new InvalidDataException($"Empty key: {spec.Id}/{action}/{dir}/{key}");
                if (bounds.X < 2 || bounds.Y < 2 || bounds.X + bounds.W > cell.Width - 2 || bounds.Y + bounds.H > cell.Height - 2)
                    throw new InvalidDataException($"Source frame touches crop edge: {spec.Id}/{action}/{dir}/{key}");
                var body = cell.Crop(bounds.X, bounds.Y, bounds.W, bounds.H);
                if (HasWhiteFringe(body)) throw new InvalidDataException($"Opaque white background or fringe: {spec.Id}/{action}/{dir}/{key}");
                int w = Math.Max(4, (int)Math.Round(body.Width * scale)), h = Math.Max(4, (int)Math.Round(body.Height * scale));
                if (w >= spec.Cell * 4 - 16 || h >= spec.Foot * 4 - 8)
                    throw new InvalidDataException($"Pose outside cell: {spec.Id}/{action}/{dir}/{key}: {w}x{h}");
                body = Defringe(Resize(body, w, h, dir > 4));
                // 칸에 그려진 발 기준점을 유지한다. 활·검 때문에 폭이 늘어도 몸을 다시 가운데로 옮기지 않는다.
                var imageX = dir > 4 ? cell.Width - bounds.X - bounds.W : bounds.X;
                int ox = Round4((int)Math.Round(offsetX + imageX * scale));
                var rowOffset = cuts is null ? 0 : cuts[key / 4] - (key / 4) * sheet.Height / rows;
                int oy = Round4((int)Math.Round(offsetY + (bounds.Y + rowOffset) * scale));
                // 좌표를 4의 배수로 맞춰 FHD의 2배 읽기도 지원한다.
                var tile = new RgbaImage(Up4(w), Up4(h)); tile.Blit(body, 0, 0, w, h, 0, 0);
                if (ox < 0 || oy < 0 || ox + tile.Width > spec.Cell * 4 || oy + tile.Height > spec.Height * 4) throw new InvalidDataException($"Registered pose outside cell: {spec.Id}/{action}/{dir}/{key}: ({ox},{oy}) {tile.Width}x{tile.Height} in {spec.Cell * 4}x{spec.Height * 4}");
                hashes.Add(Convert.ToHexString(SHA256.HashData(tile.Pixels)));
                var rect = pack.Add(tile, ox, oy); keys[dir].Add(rect);
            }
            if (hashes.Count != old.Frames) throw new InvalidDataException($"Repeated frame: {spec.Id}/{action}/{dir}: {hashes.Count}/{old.Frames}");
            counts[action + "_d" + dir] = hashes.Count;
        }
        var rects = new JsonArray();
        for (var dir = 0; dir < 8; dir++) for (var frame = 1; frame <= old.Frames; frame++)
        {
            int key = frame - 1;
            rects.Add(JsonSerializer.SerializeToNode(keys[dir][key]));
        }
        actions[action] = new JsonObject { ["cell"] = JsonSerializer.SerializeToNode(new[] { spec.Cell * 4, spec.Height * 4 }), ["directions"] = 8, ["frames"] = old.Frames, ["rects"] = rects };
        sprites.Add(new JsonObject {
            ["id"] = stem + "_remaster_" + action, ["source"] = "atlas", ["file"] = "own/monsters/" + stem + ".png", ["action"] = action,
            ["frame"] = JsonSerializer.SerializeToNode(new[] { spec.Cell, spec.Height }), ["directions"] = 8, ["frames"] = old.Frames,
            ["origin"] = JsonSerializer.SerializeToNode(new[] { spec.Cell / 2, spec.Foot }) });
    }
    var meta = new JsonObject { ["format"] = 3, ["scale"] = 4, ["pages"] = JsonSerializer.SerializeToNode(pack.Sizes()), ["actions"] = actions };
    var high = Path.Combine(output, "OwnAssets/remaster/own/monsters"); var low = Path.Combine(output, "OwnAssets/monsters");
    Directory.CreateDirectory(high); Directory.CreateDirectory(low);
    for (var page = 0; page < pack.Pages.Count; page++)
    {
        var name = SpriteMeta.PageFile(stem + ".png", page);
        var image = pack.Final(page);
        File.WriteAllBytes(Path.Combine(high, name), Png.Encode(image));
        File.WriteAllBytes(Path.Combine(low, name), Png.Encode(BoxDown(image, 4)));
        overlay.Add(new JsonObject { ["path"] = "own/monsters/" + name, ["scale"] = 4 });
    }
    var text = meta.ToJsonString(json); var parsed = SpriteMeta.Parse(text);
    if (parsed.Validate().Count > 0) throw new InvalidDataException(string.Join('\n', parsed.Validate()));
    VerifyPackedFrames(parsed, pack.Pages);
    var half = parsed.Downscale(2);
    VerifyPackedFrames(half, Enumerable.Range(0, pack.Pages.Count).Select(p => BoxDown(pack.Final(p), 2)).ToList());
    var sourceMeta = parsed.Downscale(4);
    File.WriteAllText(Path.Combine(high, stem + ".json"), text);
    File.WriteAllBytes(Path.Combine(low, stem + ".json"), AssetJson.Serialize(sourceMeta));
    overlay.Add(new JsonObject { ["path"] = "own/monsters/" + stem + ".json", ["scale"] = 4 });
    var set = originalDefs["sprite_sets"]!.AsArray().Single(s => s!["id"]!.GetValue<string>() == "set_" + spec.Source)!.DeepClone();
    set["id"] = "set_" + stem + "_remaster"; set["variants"] = new JsonArray("");
    foreach (var (name, clip) in set["clips"]!.AsObject()) clip!["sprite"] = stem + "_remaster_" + name;
    sets.Add(set);
    report.Add(new JsonObject { ["id"] = spec.Id, ["drawn_views"] = 5, ["mirrored_views"] = 3, ["full_frames"] = true, ["idle"] = "drawn original frame count", ["logical_frames"] = original.Actions.Sum(a => a.Value.Frames * 8), ["unique_frames"] = counts, ["pages"] = pack.Pages.Count });
}
Directory.CreateDirectory(Path.Combine(output, "Data/sprites"));
File.WriteAllText(Path.Combine(output, "Data/sprites/monster_remaster.json"), new JsonObject { ["sprites"] = sprites, ["sprite_sets"] = sets }.ToJsonString(json));
File.WriteAllText(Path.Combine(output, "OwnAssets/remaster/overlay-own.json"), new JsonObject { ["files"] = overlay }.ToJsonString(json));
File.WriteAllText(Path.Combine(work, "pack-report.json"), report.ToJsonString(json));
if (args.Length != 4) Bindings.Prepare(project, output);
Console.WriteLine(report.ToJsonString(json)); return 0;
}
catch (InvalidDataException exception)
{
    Console.Error.WriteLine(exception.Message);
    return 65;
}

static int Round4(int n) => (int)Math.Round(n / 4.0) * 4;
// 부패 기생체는 4열 6행 원화의 칸을 그대로 등록한다. 몸을 기준으로 일괄 배치하고 발을 들 때 배율은 고정한다.
static void PackLarva(string work, string output)
{
    var sheets = Enumerable.Range(0, 5).Select(i => LoadSheet(Path.Combine(work, $"d{i}.png"))).ToArray();
    if (sheets.Any(s => s.Width != 1024 || s.Height != 1536)) throw new InvalidDataException("Expected 4 × 6 cells of 256px");
    var atlas = new Atlas();
    var actions = new JsonObject();
    // 12프레임 중 8번째에 입이 최대한 벌어지도록 준비와 복귀에 중립 자세를 연결한다.
    (string Name, int[] Keys)[] clips = [
        ("idle", [8, 9, 11, 10]),
        ("walk", [0, 1, 2, 3, 4, 5, 6, 7]),
        ("attack", [8, 9, 12, 13, 14, 15, 16, 17, 18, 19, 10, 0]),
        ("die", [20, 21, 22, 23])
    ];
    int[] ground = [192, 192, 200, 188, 184];
    foreach (var (name, keys) in clips)
    {
        var rects = new JsonArray();
        for (int dir = 0; dir < 8; dir++)
        foreach (var key in keys)
        {
            int d = Math.Min(dir, 8 - dir);
            var cell = sheets[d].Crop(key % 4 * 256, key / 4 * 256, 256, 256);
            var b = cell.AlphaBounds() ?? throw new InvalidDataException($"Empty d{d}/{key}");
            if (b.X == 0 || b.Y == 0 || b.X+b.W >= 256 || b.Y+b.H >= 256)
                throw new InvalidDataException($"Clipped d{d}/{key}: {b}");
            var x = b.X / 4 * 4;
            var y = b.Y / 4 * 4;
            var tile = cell.Crop(x, y, Up4(b.X+b.W)-x, Up4(b.Y+b.H)-y);
            // 화면 왼쪽으로 그린 원화를 발 중심축으로 반전한다.
            if (dir > 4)
            {
                tile = Resize(tile, tile.Width, tile.Height, true);
                x = 256 - x - tile.Width;
            }
            var rect = atlas.Add(tile, 320-128+x, 544-ground[d]+y);
            rects.Add(JsonSerializer.SerializeToNode(rect));
        }
        actions[name] = new JsonObject { ["cell"] = new JsonArray(640, 768), ["directions"] = 8,
            ["frames"] = keys.Length, ["rects"] = rects };
    }
    if (atlas.Pages.Count != 1) throw new InvalidDataException("Update rot_larva overlay pages");
    var meta = SpriteMeta.Parse(new JsonObject { ["format"] = SpriteMeta.CurrentFormat, ["scale"] = 4,
        ["pages"] = JsonSerializer.SerializeToNode(atlas.Sizes()), ["actions"] = actions }.ToJsonString());
    var image = atlas.Final(0);
    foreach (int factor in new[] { 1, 2, 4 })
    {
        var level = meta.Downscale(factor);
        if (level.Validate().Count != 0) throw new InvalidDataException(string.Join('\n', level.Validate()));
        var page = factor == 1 ? image : BoxDown(image, factor);
        VerifyPackedFrames(level, [page]);
        if (factor == 2) continue;
        var path = Path.Combine(output, "OwnAssets", factor == 1 ? "remaster/own/monsters" : "monsters");
        Directory.CreateDirectory(path);
        File.WriteAllBytes(Path.Combine(path, "rot_larva.json"), AssetJson.Serialize(level));
        File.WriteAllBytes(Path.Combine(path, "rot_larva.png"), Png.Encode(page));
    }
}

static int Up4(int n) => (n + 3) / 4 * 4;
static bool HasWhiteFringe(RgbaImage image)
{
    int edge = 0, white = 0;
    for (var y = 0; y < image.Height; y++) for (var x = 0; x < image.Width; x++)
    {
        int i = (y * image.Width + x) * 4;
        if (image.Pixels[i + 3] < 200) continue;
        var border = x == 0 || y == 0 || x == image.Width - 1 || y == image.Height - 1 ||
            image.A(x - 1, y) == 0 || image.A(x + 1, y) == 0 || image.A(x, y - 1) == 0 || image.A(x, y + 1) == 0;
        if (!border) continue;
        edge++;
        if (image.Pixels[i] > 225 && image.Pixels[i + 1] > 225 && image.Pixels[i + 2] > 225) white++;
    }
    return white > 20 && white > edge / 3;
}
static void VerifyPackedFrames(SpriteMeta meta, IReadOnlyList<RgbaImage> pages)
{
    foreach (var (action, clip) in meta.Actions)
    for (var dir = 0; dir < clip.Directions; dir++)
    {
        var hashes = new HashSet<string>(StringComparer.Ordinal);
        for (var frame = 1; frame <= clip.Frames; frame++)
        {
            var r = clip.Rect(dir, frame);
            var pose = pages[r.Page].Crop(r.X, r.Y, r.W, r.H);
            hashes.Add(Convert.ToHexString(SHA256.HashData(pose.Pixels)));
        }
        if (hashes.Count != clip.Frames) throw new InvalidDataException($"Packed frame repeat at scale {meta.Scale}: {action}/{dir}: {hashes.Count}/{clip.Frames}");
    }
}
static RgbaImage LoadSheet(string path)
{
    var image = Png.Decode(File.ReadAllBytes(path));
    // 생성된 그림의 흐린 배경을 지우고 경계의 반투명 픽셀은 남긴다.
    for (var i = 0; i < image.Pixels.Length; i += 4)
    {
        int a = Math.Clamp((image.Pixels[i + 3] - 235) * 255 / 10, 0, 255);
        if (a == 0) Array.Clear(image.Pixels, i, 4); else image.Pixels[i + 3] = (byte)a;
    }
    return image;
}
static int[]? ReadCuts(JsonNode job, RgbaImage image, int rows)
{
    int[] cuts;
    if (job["row_cuts"] is JsonArray values) cuts = values.Select(v => v!.GetValue<int>()).ToArray();
    else
    {
        // 생성 시트의 행 간격이 조금 다르면 실제 투명 띠에서만 경계를 고른다. 그림이 겹치면 그대로 반려한다.
        var occupied = new bool[image.Height];
        for (var y = 0; y < image.Height; y++) for (var x = 0; x < image.Width; x++)
            if (image.A(x, y) != 0) { occupied[y] = true; break; }
        var needsCuts = Enumerable.Range(1, rows - 1).Any(row => Enumerable.Range(Math.Max(0, row * image.Height / rows - 2), 4).Any(y => y < occupied.Length && occupied[y]));
        if (!needsCuts) return null;
        var gaps = new List<(int Start, int End)>();
        for (var y = 0; y < occupied.Length;)
        {
            if (occupied[y]) { y++; continue; }
            var start = y;
            while (y < occupied.Length && !occupied[y]) y++;
            if (y - start >= 6) gaps.Add((start, y));
        }
        cuts = new int[rows + 1]; cuts[^1] = image.Height;
        for (var row = 1; row < rows; row++)
        {
            var expected = row * image.Height / rows;
            var candidates = gaps.Select(g => Math.Clamp(expected, g.Start + 2, g.End - 2))
                .Where(y => y > cuts[row - 1] && Math.Abs(y - expected) < image.Height / (double)rows * 0.4)
                .OrderBy(y => Math.Abs(y - expected)).ToArray();
            if (candidates.Length == 0) return null;
            cuts[row] = candidates[0];
        }
    }
    if (cuts.Length != rows + 1 || cuts[0] != 0 || cuts[^1] != image.Height) throw new InvalidDataException("Invalid row cuts");
    for (var i = 1; i < cuts.Length; i++)
    {
        if (cuts[i] <= cuts[i - 1]) throw new InvalidDataException("Unordered row cuts");
        if (i == cuts.Length - 1) continue;
        // 지정한 경계가 실제 투명 여백인지 확인한다. 그림을 가로질러 잘라 통과시키지 않는다.
        for (var x = 0; x < image.Width; x++)
            if (image.A(x, cuts[i]) != 0 || image.A(x, cuts[i] - 1) != 0) throw new InvalidDataException($"Row cut crosses foreground: {cuts[i]}");
    }
    return cuts;
}
static RgbaImage Cell(RgbaImage image, int row, int col, int rows = 5, int[]? rowCuts = null)
{
    int x = col * image.Width / 4, y = rowCuts is null ? row * image.Height / rows : rowCuts[row];
    var end = rowCuts is null ? (row + 1) * image.Height / rows : rowCuts[row + 1];
    var cell = image.Crop(x, y, (col + 1) * image.Width / 4 - x, end - y);
    // 생성 시트에서 옆 칸으로 넘어온 작은 조각만 제거한다. 몸 안쪽의 뼈·치아는 보존한다.
    var seen = new bool[cell.Width * cell.Height];
    var parts = new List<(List<int> Pixels, int Left, int Top, int Right, int Bottom)>();
    for (var p = 0; p < seen.Length; p++)
    {
        if (seen[p] || cell.Pixels[p * 4 + 3] == 0) continue;
        var pixels = new List<int> { p }; seen[p] = true;
        int left = p % cell.Width, right = left, top = p / cell.Width, bottom = top;
        for (var i = 0; i < pixels.Count; i++)
        {
            int px = pixels[i] % cell.Width, py = pixels[i] / cell.Width;
            left = Math.Min(left, px); right = Math.Max(right, px); top = Math.Min(top, py); bottom = Math.Max(bottom, py);
            for (var dy = -1; dy <= 1; dy++) for (var dx = -1; dx <= 1; dx++)
            {
                int nx = px + dx, ny = py + dy;
                if ((uint)nx >= cell.Width || (uint)ny >= cell.Height) continue;
                int n = ny * cell.Width + nx;
                if (!seen[n] && cell.Pixels[n * 4 + 3] != 0) { seen[n] = true; pixels.Add(n); }
            }
        }
        parts.Add((pixels, left, top, right, bottom));
    }
    if (parts.Count == 0) return cell;
    var main = parts.MaxBy(p => p.Pixels.Count);
    foreach (var part in parts)
        if (part.Pixels.Count < Math.Max(32, main.Pixels.Count / 50) &&
            (part.Right < main.Left - 4 || part.Left > main.Right + 4 || part.Bottom < main.Top - 4 || part.Top > main.Bottom + 4))
            foreach (var p in part.Pixels) Array.Clear(cell.Pixels, p * 4, 4);
    return cell;
}
static RgbaImage Resize(RgbaImage src, int w, int h, bool mirror)
{
    var dst = new RgbaImage(w, h);
    for (var y = 0; y < h; y++) for (var x = 0; x < w; x++)
    {
        double sx = Math.Clamp((x + 0.5) * src.Width / w - 0.5, 0, src.Width - 1), sy = Math.Clamp((y + 0.5) * src.Height / h - 0.5, 0, src.Height - 1);
        if (mirror) sx = src.Width - 1 - sx;
        int ix = (int)sx, iy = (int)sy; double fx = sx - ix, fy = sy - iy, a = 0;
        var rgb = new double[3];
        for (var dy = 0; dy < 2; dy++) for (var dx = 0; dx < 2; dx++)
        {
            var i = (Math.Min(src.Height - 1, iy + dy) * src.Width + Math.Min(src.Width - 1, ix + dx)) * 4;
            var weight = (dx == 0 ? 1 - fx : fx) * (dy == 0 ? 1 - fy : fy); var alpha = src.Pixels[i + 3] * weight;
            a += alpha; for (var c = 0; c < 3; c++) rgb[c] += src.Pixels[i + c] * alpha;
        }
        int o = (y * w + x) * 4;
        dst.Pixels[o + 3] = (byte)Math.Clamp((int)Math.Round(a), 0, 255);
        if (a > 0) for (var c = 0; c < 3; c++) dst.Pixels[o + c] = (byte)Math.Clamp((int)Math.Round(rgb[c] / a), 0, 255);
    }
    return dst;
}
// 생성 배경이 남긴 흰 안개 걷기 — 보스 팩에서 검증한 경계 정리를 일반 적에도 적용한다.
// 반투명 픽셀 색을 안쪽 불투명 몸 색으로 한 칸씩 번지게 바꾸고(DefringeSteps 칸), 알파 DefringeFloor 아래 옅은 안개는 지운 뒤 나머지를 0..255 로 다시 늘린다.
static RgbaImage Defringe(RgbaImage src)
{
    const int DefringeSteps = 6, DefringeFloor = 96;
    int w = src.Width, h = src.Height;
    var px = src.Pixels;
    var known = new bool[w * h];
    for (var i = 0; i < known.Length; i++) known[i] = px[i * 4 + 3] >= 250;
    var grow = new List<(int I, byte R, byte G, byte B)>();
    for (var step = 0; step < DefringeSteps; step++)
    {
        grow.Clear();
        for (var y = 0; y < h; y++) for (var x = 0; x < w; x++)
        {
            var i = y * w + x;
            if (known[i] || px[i * 4 + 3] == 0) continue;
            int n = 0, r = 0, g = 0, b = 0;
            for (var dy = -1; dy <= 1; dy++) for (var dx = -1; dx <= 1; dx++)
            {
                int nx = x + dx, ny = y + dy;
                if ((dx | dy) == 0 || (uint)nx >= w || (uint)ny >= h || !known[ny * w + nx]) continue;
                var j = (ny * w + nx) * 4; n++; r += px[j]; g += px[j + 1]; b += px[j + 2];
            }
            if (n > 0) grow.Add((i, (byte)((r + n / 2) / n), (byte)((g + n / 2) / n), (byte)((b + n / 2) / n)));
        }
        if (grow.Count == 0) break;
        foreach (var (i, r, g, b) in grow) { px[i * 4] = r; px[i * 4 + 1] = g; px[i * 4 + 2] = b; known[i] = true; }
    }
    for (var i = 0; i < px.Length; i += 4)
    {
        var a = Math.Clamp((px[i + 3] - DefringeFloor) * 255 / (255 - DefringeFloor), 0, 255);
        if (a == 0) Array.Clear(px, i, 4); else px[i + 3] = (byte)a;
    }
    return src;
}
static RgbaImage BoxDown(RgbaImage src, int factor)
{
    var dst = new RgbaImage(src.Width / factor, src.Height / factor);
    for (var y = 0; y < dst.Height; y++) for (var x = 0; x < dst.Width; x++)
    {
        int a = 0; var rgb = new int[3];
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
record Spec(string Id, string Source, int Cell, int Foot)
{
    // 일어나는 도중 손·활이 발보다 아래로 내려갈 수 있다. 발 기준점을 옮기지 않고 아래 여백만 둔다.
    public int Height => Cell + 32;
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
        int page = Pages.Count - 1; Pages[page].Blit(image, 0, 0, image.Width, image.Height, _x, _y);
        var r = new[] { page, _x, _y, image.Width, image.Height, ox, oy };
        _row = Math.Max(_row, image.Height); _bottom[page] = Math.Max(_bottom[page], _y + image.Height + 4); _x += image.Width + 4;
        return r;
    }
    public int[][] Sizes() => _bottom.Select(h => new[] { 4096, (h + 3) / 4 * 4 }).ToArray();
    public RgbaImage Final(int page) => Pages[page].Crop(0, 0, 4096, Sizes()[page][1]);
}
