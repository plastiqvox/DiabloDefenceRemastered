using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using DiabloAssetImporter.Imaging;
using DiabloAssetImporter.Upscale;
using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Data.Loading;
using DiabloDefenceRemastered.Core.Data.Registry;
using DiabloDefenceRemastered.Core.Dev;
using DiabloDefenceRemastered.Core.Modules;

// 기존 PNG에서 동작·방향·발 위치를 유지하며 별도 4배 에셋 팩을 만든다. 원본 Assets에는 쓰지 않는다.
var options = new JsonSerializerOptions(AssetJson.ReadOptions) { WriteIndented = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Skip };
if (args.Length < 2)
{
    Console.Error.WriteLine("prepare <work> <sourceAssets> <inventory> | run/run-masks <work> <upscalerBin> <upscaleTable> | masks/pack/verify <work> | polish <work> <spec> | install <work> <targetAssets>");
    Environment.ExitCode = 64; return;
}
var work = Path.GetFullPath(args[1]);
Directory.CreateDirectory(work);
var planPath = Path.Combine(work, "plan.json");
var plan = File.Exists(planPath) ? Read<Plan>(planPath) : new Plan();
try
{
    switch (args[0])
    {
        case "prepare": Prepare(Path.GetFullPath(args[2]), args[3]); break;
        case "run": await Run(Path.GetFullPath(args[2]), args[3]); break;
        case "masks": PrepareMasks(); break;
        case "run-masks": await Run(Path.GetFullPath(args[2]), args[3], true); break;
        case "polish": Polish(args[2]); break;
        case "polish-arrow": PolishArrow(Path.GetFullPath(args[2])); break;
        case "pack": Pack(); break;
        case "pack-polished": Pack(true); break;
        case "verify": Verify(); break;
        case "install": Install(Path.GetFullPath(args[2])); break;
        case "validate-game": ValidateGame(Path.GetFullPath(args[2])); break;
        default: throw new ArgumentException("알 수 없는 명령");
    }
}
catch (Exception error) { Console.Error.WriteLine(error); Environment.ExitCode = 1; }

T Read<T>(string path) => JsonSerializer.Deserialize<T>(File.ReadAllBytes(path), options) ?? throw new InvalidDataException(path);
void Write<T>(string path, T value)
{
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    var temp = path + ".tmp";
    File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(value, options));
    File.Move(temp, path, true);
}
string Full(string root, string rel)
{
    var full = Path.GetFullPath(Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar)));
    if (!full.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("에셋 폴더 밖 경로: " + rel);
    return full;
}
RgbaImage Load(string path)
{
    var image = IndexedPng.Decode(File.ReadAllBytes(path));
    if (plan.ColorKeys.TryGetValue(path, out var key))
        for (var i = 0; i < image.Pixels.Length; i += 4)
            if (image.Pixels[i] == key[0] && image.Pixels[i + 1] == key[1] && image.Pixels[i + 2] == key[2])
                Array.Clear(image.Pixels, i, 4);
    return image;
}
void Track(string path) => plan.Sources[path] = AssetManifest.Sha256OfFile(path);
void CheckSources()
{
    foreach (var (path, hash) in plan.Sources)
        if (!File.Exists(path) || AssetManifest.Sha256OfFile(path) != hash) throw new InvalidDataException("준비 뒤 원본이 바뀌었다. 새 작업 폴더를 쓴다: " + path);
}

void Prepare(string source, string inventoryPath)
{
    if (File.Exists(planPath)) { CheckSources(); Console.WriteLine($"기존 계획 재사용: {plan.Assets.Count}묶음, {plan.Jobs.Count}고유 프레임"); return; }
    plan.SourceRoot = source;
    Track(Path.GetFullPath(inventoryPath));
    var inventory = Read<Inventory>(inventoryPath);
    foreach (var definition in inventory.Definitions) Track(definition);
    var inputDir = Path.Combine(work, "ai-input");
    Directory.CreateDirectory(inputDir);
    const int width = 1024;
    var batch = new RgbaImage(width, width);
    for (var i = 3; i < batch.Pixels.Length; i += 4) batch.Pixels[i] = 255;
    int batchIndex = 0, x = 0, y = 0, shelf = 0, height = 0;
    void SaveBatch()
    {
        if (height == 0) return;
        var name = $"batch-{batchIndex:D5}.png";
        File.WriteAllBytes(Path.Combine(inputDir, name), Png.Encode(batch.Crop(0, 0, width, height)));
        plan.Batches[name] = new Int2(width, height);
        batchIndex++; x = y = shelf = height = 0;
        batch = new RgbaImage(width, width);
        for (var i = 3; i < batch.Pixels.Length; i += 4) batch.Pixels[i] = 255;
    }
    foreach (var item in inventory.Assets)
    {
        var metaPath = Full(source, SpriteMeta.MetaFile(item.File));
        SpriteMeta meta;
        if (item.Grid is { } grid)
        {
            var path = Full(source, item.File); Track(path);
            if (grid.ColorKey is { } key)
            {
                if (key.Length != 3 || key.Any(c => c is < 0 or > 255)) throw new InvalidDataException("색 키 오류: " + item.File);
                plan.ColorKeys[path] = key;
            }
            var image = Load(path);
            if (grid.Frame.X <= 0 || grid.Frame.Y <= 0 || grid.Directions <= 0 || grid.Frames <= 0 ||
                grid.Frame.X * grid.Directions > image.Width || grid.Frame.Y * grid.Frames > image.Height)
                throw new InvalidDataException("grid 칸·방향·프레임 오류: " + item.File);
            var rects = new List<SpriteRect>();
            for (var dir = 0; dir < grid.Directions; dir++)
                for (var frame = 0; frame < grid.Frames; frame++)
                {
                    int gx = dir * grid.Frame.X, gy = frame * grid.Frame.Y;
                    var bounds = image.Crop(gx, gy, grid.Frame.X, grid.Frame.Y).AlphaBounds();
                    rects.Add(bounds is { } b ? new SpriteRect(0, gx + b.X, gy + b.Y, b.W, b.H, b.X, b.Y) : default);
                }
            meta = new SpriteMeta { Format = SpriteMeta.CurrentFormat, Pages = [new Int2(image.Width, image.Height)],
                Actions = new Dictionary<string, SpriteMetaAction> { ["default"] = new() { Cell = grid.Frame, Directions = grid.Directions, Frames = grid.Frames, Rects = rects } } };
            var reference = Full(Path.Combine(work, "reference", "Assets"), item.File);
            Directory.CreateDirectory(Path.GetDirectoryName(reference)!);
            File.WriteAllBytes(reference, Png.Encode(image));
        }
        else { Track(metaPath); meta = SpriteMeta.Read(metaPath); }
        if (meta.Scale != 1) throw new InvalidDataException("원본 1배 자원 폴더가 필요하다: " + item.File);
        if (meta.Validate().Count > 0) throw new InvalidDataException("잘못된 원본 메타: " + metaPath);
        var asset = new AssetPlan { File = item.File, Original = meta, Grid = item.Grid is not null };
        var folder = Path.GetDirectoryName(Full(source, item.File))!;
        var stem = Path.GetFileNameWithoutExtension(item.File);
        var variants = new[] { "" }.Concat(asset.Grid ? [] : Directory.GetFiles(folder, stem + "@*.png").Select(p => Path.GetFileNameWithoutExtension(p)[(stem.Length + 1)..])).Order(StringComparer.Ordinal);
        foreach (var variant in variants)
        {
            var vp = new VariantPlan { Name = variant };
            var pages = Enumerable.Range(0, meta.Pages.Count).Select(p =>
            {
                var path = Full(source, SpriteMeta.PageFile(item.File, p, variant));
                Track(path); return Load(path);
            }).ToArray();
            foreach (var (actionName, action) in meta.Actions.OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                var hashes = new List<string>();
                foreach (var rect in action.Rects)
                {
                    if (rect.IsEmpty) { hashes.Add(""); continue; }
                    var image = pages[rect.Page].Crop(rect.X, rect.Y, rect.W, rect.H);
                    using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                    hash.AppendData(BitConverter.GetBytes(image.Width)); hash.AppendData(BitConverter.GetBytes(image.Height)); hash.AppendData(image.Pixels);
                    var key = Convert.ToHexStringLower(hash.GetHashAndReset());
                    hashes.Add(key);
                    plan.FrameCount++;
                    if (plan.Jobs.ContainsKey(key)) continue;
                    // 반투명 검정은 몸 색 추론에서 제외한다. 최종 합성에서 원본 그림자로 되돌린다.
                    var body = new RgbaImage(image.Width, image.Height);
                    Array.Copy(image.Pixels, body.Pixels, image.Pixels.Length);
                    for (var i = 0; i < body.Pixels.Length; i += 4)
                        if (IsShadow(body.Pixels, i)) body.Pixels[i + 3] = 0;
                    var plane = UpscaleMath.ColorPlane(body);
                    if (plane.Width > width || plane.Height > width) throw new InvalidDataException("프레임이 배치보다 크다: " + item.File);
                    if (x + plane.Width > width) { y += shelf + 2; x = shelf = 0; }
                    if (y + plane.Height > width) SaveBatch();
                    batch.Blit(plane, 0, 0, plane.Width, plane.Height, x, y);
                    plan.Jobs[key] = new FrameJob($"batch-{batchIndex:D5}.png", x + UpscaleMath.Pad, y + UpscaleMath.Pad, image.Width, image.Height);
                    x += plane.Width + 2; shelf = Math.Max(shelf, plane.Height); height = Math.Max(height, y + shelf);
                }
                vp.Frames[actionName] = hashes;
            }
            asset.Variants.Add(vp);
        }
        plan.Assets.Add(asset);
        Console.WriteLine($"PREPARE {plan.Assets.Count}/{inventory.Assets.Count} {item.File} variants={asset.Variants.Count} unique={plan.Jobs.Count}");
    }
    SaveBatch();
    Write(planPath, plan);
    Console.WriteLine($"준비 완료: {plan.FrameCount}프레임(변종 포함), 고유 {plan.Jobs.Count}, AI 입력 {plan.Batches.Count}장");
}

void PrepareMasks()
{
    CheckSources();
    var origins = new Dictionary<string, FrameOrigin>();
    foreach (var asset in plan.Assets)
        foreach (var variant in asset.Variants)
            foreach (var (name, action) in asset.Original.Actions)
                for (var i = 0; i < action.Rects.Count; i++)
                {
                    var key = variant.Frames[name][i]; var rect = action.Rects[i];
                    if (key.Length > 0) origins.TryAdd(key, new FrameOrigin(Full(plan.SourceRoot, SpriteMeta.PageFile(asset.File, rect.Page, variant.Name)), rect));
                }
    var folder = Path.Combine(work, "ai-mask-input"); Directory.CreateDirectory(folder);
    var sources = new Dictionary<string, RgbaImage>();
    foreach (var group in plan.Jobs.GroupBy(j => j.Value.Batch))
    {
        var size = plan.Batches[group.Key]; var mask = new RgbaImage(size.X, size.Y);
        for (var i = 3; i < mask.Pixels.Length; i += 4) mask.Pixels[i] = 255;
        foreach (var (key, job) in group)
        {
            var origin = origins[key];
            if (!sources.TryGetValue(origin.Path, out var page))
            {
                if (sources.Count >= 2) sources.Clear();
                sources[origin.Path] = page = Load(origin.Path);
            }
            var rect = origin.Rect;
            for (var y = 0; y < job.Height; y++)
                for (var x = 0; x < job.Width; x++)
                {
                    var at = ((rect.Y + y) * page.Width + rect.X + x) * 4;
                    var alpha = IsShadow(page.Pixels, at) ? (byte)0 : page.Pixels[at + 3];
                    mask.Set(job.X + x, job.Y + y, alpha, alpha, alpha, 255);
                }
        }
        File.WriteAllBytes(Path.Combine(folder, group.Key), Png.Encode(mask));
    }
    plan.UseAiMasks = true; Write(planPath, plan);
    Console.WriteLine($"알파 추론 입력 준비: {plan.Batches.Count}장");
}

async Task Run(string bin, string tablePath, bool mask = false)
{
    var table = JsonDocument.Parse(File.ReadAllBytes(tablePath), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip });
    foreach (var file in table.RootElement.GetProperty("models").GetProperty("realesrgan-x4plus").GetProperty("files").EnumerateObject())
        if (!string.Equals(AssetManifest.Sha256OfFile(Full(bin, file.Name)), file.Value.GetString(), StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("확대 도구 해시 불일치: " + file.Name);
    plan.ToolFiles = table.RootElement.GetProperty("models").GetProperty("realesrgan-x4plus").GetProperty("files").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString()!);
    Write(planPath, plan);
    var output = Path.Combine(work, mask ? "ai-mask-output" : "ai-output"); Directory.CreateDirectory(output);
    bool Complete(string name)
    {
        var path = Path.Combine(output, name);
        if (!File.Exists(path)) return false;
        try { var size = Png.ReadSize(File.ReadAllBytes(path)); var expected = plan.Batches[name]; return size == (expected.X * 4, expected.Y * 4); }
        catch (InvalidDataException) { return false; }
    }
    var pending = plan.Batches.Keys.Where(n => !Complete(n)).ToArray();
    if (pending.Length == 0) { Console.WriteLine("AI 결과 캐시가 모두 있다"); return; }
    var queue = Path.Combine(work, "queue", DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N")[..6]); Directory.CreateDirectory(queue);
    foreach (var name in pending) File.Copy(Path.Combine(work, mask ? "ai-mask-input" : "ai-input", name), Path.Combine(queue, name));
    var start = new ProcessStartInfo(Path.Combine(bin, "realesrgan-ncnn-vulkan.exe"))
    { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = work, RedirectStandardError = true, RedirectStandardOutput = true };
    foreach (var arg in new[] { "-i", queue, "-o", output, "-n", "realesrgan-x4plus", "-m", Path.Combine(bin, "models"), "-s", "4", "-t", "128", "-f", "png" }) start.ArgumentList.Add(arg);
    using var process = Process.Start(start) ?? throw new InvalidOperationException("확대 도구를 띄우지 못함");
    var errors = process.StandardError.ReadToEndAsync(); var stdout = process.StandardOutput.ReadToEndAsync();
    var watch = Stopwatch.StartNew(); var progress = Stopwatch.StartNew(); var seen = 0;
    while (!process.HasExited)
    {
        await Task.Delay(5000);
        var count = pending.Count(n => File.Exists(Path.Combine(output, n)));
        Console.WriteLine($"{(mask ? "ALPHA" : "UPSCALE")} {count}/{pending.Length} elapsed={watch.Elapsed:hh\\:mm\\:ss}");
        if (count > seen) { seen = count; progress.Restart(); }
        if (progress.Elapsed > TimeSpan.FromMinutes(4)) { process.Kill(true); throw new TimeoutException("4분 동안 새 AI 결과가 없음"); }
    }
    await process.WaitForExitAsync();
    var stderr = await errors; await stdout;
    foreach (var line in stderr.Split('\n').Where(l => l.StartsWith('[')).Take(12)) Console.WriteLine(line.Trim());
    if (process.ExitCode != 0) throw new InvalidOperationException($"확대 실패 {process.ExitCode}: {stderr[^Math.Min(stderr.Length, 1500)..]}");
    if (pending.Any(n => !Complete(n))) throw new InvalidDataException("AI 결과가 없거나 크기가 다름");
}

void Pack(bool onlyPolished = false)
{
    CheckSources();
    var output = Path.Combine(work, "pack", "Assets"); Directory.CreateDirectory(output);
    var overlay = onlyPolished ? Read<Overlay>(Path.Combine(work, "pack", "overlay.json")) : new Overlay();
    var cache = new Dictionary<string, RgbaImage>(); var order = new Queue<string>();
    RgbaImage Ai(string name, bool mask = false)
    {
        var key = mask ? "mask/" + name : name;
        if (cache.TryGetValue(key, out var hit)) return hit;
        var image = Load(Path.Combine(work, mask ? "ai-mask-output" : "ai-output", name));
        var expected = plan.Batches[name];
        if (image.Width != expected.X * 4 || image.Height != expected.Y * 4) throw new InvalidDataException("AI 출력 크기 불일치: " + name);
        if (cache.Count >= 4) cache.Remove(order.Dequeue());
        cache[key] = image; order.Enqueue(key); return image;
    }
    foreach (var asset in plan.Assets)
    {
        if (onlyPolished)
        {
            if (!asset.Variants.SelectMany(v => v.Frames.Values).SelectMany(h => h).Any(h => File.Exists(Path.Combine(work, "corrections", h + ".png")))) continue;
            var previous = asset.Grid ? asset.Original : SpriteMeta.Read(Full(output, SpriteMeta.MetaFile(asset.File)));
            var owned = asset.Grid ? new HashSet<string>(StringComparer.Ordinal) { asset.File } :
                asset.Variants.SelectMany(v => Enumerable.Range(0, previous.Pages.Count).Select(i => SpriteMeta.PageFile(asset.File, i, v.Name))).Append(SpriteMeta.MetaFile(asset.File)).ToHashSet(StringComparer.Ordinal);
            overlay.Files.RemoveAll(f => owned.Contains(f.Path)); overlay.Assets.Remove(asset.File);
        }
        var old = asset.Original;
        var area = old.Actions.Values.SelectMany(a => a.Rects).Sum(r => (long)r.W * r.H * 16);
        var widest = old.Actions.Values.SelectMany(a => a.Rects).Max(r => r.W * 4);
        var width = 64; while (width < Math.Max(widest + 4, Math.Sqrt(area * 1.1)) && width < 4096) width *= 2;
        int p = 0, x = 0, y = 0, shelf = 0;
        var heights = new List<int> { 1 }; var actions = new Dictionary<string, SpriteMetaAction>();
        foreach (var (name, action) in old.Actions.OrderBy(a => a.Key, StringComparer.Ordinal))
        {
            var rects = new List<SpriteRect>();
            foreach (var r in action.Rects)
            {
                if (r.IsEmpty) { rects.Add(default); continue; }
                int w = r.W * 4, h = r.H * 4;
                if (x + w > width) { y += shelf + 4; x = shelf = 0; }
                if (y + h > 4096) { p++; heights.Add(1); x = y = shelf = 0; }
                rects.Add(new SpriteRect(p, x, y, w, h, r.Ox * 4, r.Oy * 4));
                x += w + 4; shelf = Math.Max(shelf, h); heights[p] = Math.Max(heights[p], y + shelf);
            }
            actions[name] = action with { Cell = new Int2(action.Cell.X * 4, action.Cell.Y * 4), Rects = rects };
        }
        var meta = old with { Scale = 4, Pages = heights.Select(h => new Int2(width, h)).ToArray(), Actions = actions };
        if (asset.Grid)
        {
            // grid 는 방향이 가로, 프레임이 세로다. 런타임 정의를 바꾸지 않고 같은 시트를 4배로 유지한다.
            meta = old with { Scale = 4, Pages = old.Pages.Select(s => new Int2(s.X * 4, s.Y * 4)).ToArray(),
                Actions = old.Actions.ToDictionary(a => a.Key, a => a.Value with {
                    Cell = new Int2(a.Value.Cell.X * 4, a.Value.Cell.Y * 4),
                    Rects = a.Value.Rects.Select(r => r.IsEmpty ? default : new SpriteRect(0, r.X * 4, r.Y * 4, r.W * 4, r.H * 4, r.Ox * 4, r.Oy * 4)).ToArray() }) };
            if (meta.Pages.Any(s => s.X > 16384 || s.Y > 16384)) throw new InvalidDataException("grid 텍스처 한도 초과: " + asset.File);
        }
        else if (meta.Validate().Count > 0) throw new InvalidDataException(string.Join("; ", meta.Validate()));
        var metaRel = SpriteMeta.MetaFile(asset.File); Directory.CreateDirectory(Path.GetDirectoryName(Full(output, metaRel))!);
        if (asset.Grid) Write(Full(Path.Combine(work, "grid-metadata"), metaRel), meta);
        else { File.WriteAllBytes(Full(output, metaRel), AssetJson.Serialize(meta)); Add(metaRel); }
        foreach (var variant in asset.Variants)
        {
            var sourcePages = Enumerable.Range(0, old.Pages.Count).Select(i => Load(Full(plan.SourceRoot, SpriteMeta.PageFile(asset.File, i, variant.Name)))).ToArray();
            for (var page = 0; page < meta.Pages.Count; page++)
            {
                var image = new RgbaImage(meta.Pages[page].X, meta.Pages[page].Y);
                foreach (var (name, action) in old.Actions)
                    for (var i = 0; i < action.Rects.Count; i++)
                    {
                        var dest = meta.Actions[name].Rects[i]; if (dest.IsEmpty || dest.Page != page) continue;
                        var r = action.Rects[i]; var hash = variant.Frames[name][i]; var job = plan.Jobs[hash];
                        var original = sourcePages[r.Page].Crop(r.X, r.Y, r.W, r.H);
                        var correctionPath = Path.Combine(work, "corrections", hash + ".png");
                        var correction = File.Exists(correctionPath) ? Load(correctionPath) : null;
                        var frame = Compose(original, Ai(job.Batch), job, plan.UseAiMasks ? Ai(job.Batch, true) : null, correction);
                        image.Blit(frame, 0, 0, frame.Width, frame.Height, dest.X, dest.Y);
                    }
                var rel = SpriteMeta.PageFile(asset.File, page, variant.Name);
                File.WriteAllBytes(Full(output, rel), Png.Encode(image)); Add(rel);
            }
        }
        overlay.Assets.Add(asset.File);
        Console.WriteLine($"PACK {overlay.Assets.Count}/{plan.Assets.Count} {asset.File} pages={meta.Pages.Count} variants={asset.Variants.Count}");
    }
    Write(Path.Combine(work, "pack", "overlay.json"), overlay);
    void Add(string rel)
    {
        var path = Full(output, rel);
        overlay.Files.Add(new ManifestFile { Path = rel, Size = new FileInfo(path).Length, Sha256 = AssetManifest.Sha256OfFile(path), Scale = 4 });
    }
}

static bool IsShadow(byte[] pixels, int i) => pixels[i] == 0 && pixels[i + 1] == 0 && pixels[i + 2] == 0 && pixels[i + 3] < 255;
void PolishArrow(string path)
{
    CheckSources();
    var asset = plan.Assets.Single(a => a.File == "Arrow.png" && a.Grid);
    var action = asset.Original.Actions.Single();
    var source = Load(Full(plan.SourceRoot, asset.File)); var template = Load(path);
    for (var p = 0; p < template.Pixels.Length; p += 4)
        if (template.Pixels[p + 3] < 24) Array.Clear(template.Pixels, p, 4);
    var folder = Path.Combine(work, "corrections"); Directory.CreateDirectory(folder);
    var report = new List<object>();
    for (var i = 0; i < action.Value.Rects.Count; i++)
    {
        var r = action.Value.Rects[i];
        var result = ArrowPolish.Frame(source.Crop(r.X, r.Y, r.W, r.H), template);
        var key = asset.Variants.Single().Frames[action.Key][i];
        File.WriteAllBytes(Path.Combine(folder, key + ".png"), Png.Encode(result));
        report.Add(new { frame = i, key, image = path, imageSha256 = AssetManifest.Sha256OfFile(path) });
    }
    Write(Path.Combine(work, "arrow-corrections.json"), report);
    Console.WriteLine($"화살 재질 보정: {report.Count}방향, 원본 칸·위치·방향 유지");
}
void Polish(string specPath)
{
    var specs = Read<List<PolishSpec>>(specPath); var folder = Path.Combine(work, "corrections"); Directory.CreateDirectory(folder);
    var report = new List<object>();
    foreach (var spec in specs)
    {
        var asset = plan.Assets.Single(a => a.File == spec.Asset);
        var variant = asset.Variants.Single(v => v.Name == "");
        var action = asset.Original.Actions.Single();
        if (action.Value.Rects.Count != spec.Crops.Length) throw new InvalidDataException("보정 프레임 수 불일치: " + spec.Asset);
        var image = Load(spec.Image);
        for (var i = 0; i < spec.Crops.Length; i++)
        {
            var crop = spec.Crops[i]; var r = action.Value.Rects[i];
            if (crop.Length != 4 || crop[0] < 0 || crop[1] < 0 || crop[0] + crop[2] > image.Width || crop[1] + crop[3] > image.Height) throw new InvalidDataException("보정 자르기 범위 오류");
            var frame = new RgbaImage(r.W * 4, r.H * 4);
            for (var y = 0; y < frame.Height; y++)
                for (var x = 0; x < frame.Width; x++)
                {
                    var sx = crop[0] + (x + 0.5f) * crop[2] / frame.Width - 0.5f;
                    var sy = crop[1] + (y + 0.5f) * crop[3] / frame.Height - 0.5f;
                    int x0 = (int)MathF.Floor(sx), y0 = (int)MathF.Floor(sy);
                    var fx = sx - x0; var fy = sy - y0;
                    var dest = (y * frame.Width + x) * 4;
                    for (var c = 0; c < 4; c++)
                    {
                        byte Pixel(int xx, int yy) => image.Pixels[(Math.Clamp(yy, crop[1], crop[1] + crop[3] - 1) * image.Width + Math.Clamp(xx, crop[0], crop[0] + crop[2] - 1)) * 4 + c];
                        var value = (Pixel(x0, y0) * (1 - fx) + Pixel(x0 + 1, y0) * fx) * (1 - fy) + (Pixel(x0, y0 + 1) * (1 - fx) + Pixel(x0 + 1, y0 + 1) * fx) * fy;
                        // 생성본의 낮은 알파 잔광을 제거하고 실제 물체의 윤곽만 가져온다.
                        if (c == 3) value = (value - 220f) * 255f / 35f;
                        frame.Pixels[dest + c] = (byte)Math.Clamp((int)MathF.Round(value), 0, 255);
                    }
                }
            var key = variant.Frames[action.Key][i];
            File.WriteAllBytes(Path.Combine(folder, key + ".png"), Png.Encode(frame));
            report.Add(new { asset = spec.Asset, frame = i + 1, source = spec.Image, sourceHash = AssetManifest.Sha256OfFile(spec.Image), crop, key });
        }
    }
    Write(Path.Combine(work, "corrections.json"), report);
    Console.WriteLine($"재질 보정 등록: {report.Count}프레임(원본 칸·발 위치 유지)");
}

static RgbaImage Compose(RgbaImage original, RgbaImage ai, FrameJob job, RgbaImage? mask, RgbaImage? correction)
{
    var image = new RgbaImage(original.Width * 4, original.Height * 4);
    if (correction is not null && (correction.Width != image.Width || correction.Height != image.Height)) throw new InvalidDataException("재질 보정 크기 불일치");
    float Mask(int x, int y, bool shadow)
    {
        x = Math.Clamp(x, 0, original.Width - 1); y = Math.Clamp(y, 0, original.Height - 1);
        var i = (y * original.Width + x) * 4;
        return IsShadow(original.Pixels, i) == shadow ? original.Pixels[i + 3] : 0;
    }
    for (var y = 0; y < image.Height; y++)
        for (var x = 0; x < image.Width; x++)
        {
            float sx = (x + 0.5f) / 4 - 0.5f, sy = (y + 0.5f) / 4 - 0.5f;
            int x0 = (int)MathF.Floor(sx), y0 = (int)MathF.Floor(sy);
            float fx = sx - x0, fy = sy - y0;
            float Sample(bool shadow) => (Mask(x0, y0, shadow) * (1 - fx) + Mask(x0 + 1, y0, shadow) * fx) * (1 - fy) + (Mask(x0, y0 + 1, shadow) * (1 - fx) + Mask(x0 + 1, y0 + 1, shadow) * fx) * fy;
            var input = ((job.Y * 4 + y) * ai.Width + job.X * 4 + x) * 4;
            var body = Sample(false);
            // AI 알파를 원본 윤곽의 지지 영역 안으로 제한해 희미한 면·테가 새로 생기지 않게 한다.
            if (correction is not null) body = correction.Pixels[(y * image.Width + x) * 4 + 3];
            else if (mask is not null) body = MathF.Min(mask.Pixels[input], body * 2);
            var shadow = Sample(true); var alpha = body + shadow * (1 - body / 255f);
            if (alpha < 0.5f) continue;
            var colors = correction?.Pixels ?? ai.Pixels;
            var colorAt = correction is not null ? (y * image.Width + x) * 4 : input;
            image.Set(x, y, (byte)Math.Clamp((int)MathF.Round(colors[colorAt] * body / alpha), 0, 255), (byte)Math.Clamp((int)MathF.Round(colors[colorAt + 1] * body / alpha), 0, 255), (byte)Math.Clamp((int)MathF.Round(colors[colorAt + 2] * body / alpha), 0, 255), (byte)Math.Clamp((int)MathF.Round(alpha), 0, 255));
        }
    if (mask is not null && image.AlphaBounds() is null && original.AlphaBounds() is not null)
        return Compose(original, ai, job, null, correction);
    return image;
}

void Verify()
{
    CheckSources();
    var root = Path.Combine(work, "pack", "Assets"); var overlay = Read<Overlay>(Path.Combine(work, "pack", "overlay.json"));
    foreach (var file in overlay.Files)
    {
        var full = Full(root, file.Path);
        if (new FileInfo(full).Length != file.Size || AssetManifest.Sha256OfFile(full) != file.Sha256) throw new InvalidDataException("출력 해시 불일치: " + file.Path);
    }
    var frames = 0;
    foreach (var asset in plan.Assets)
    {
        if (asset.Grid)
        {
            var image = Load(Full(root, asset.File));
            var size = asset.Original.Pages.Single();
            if (image.Width != size.X * 4 || image.Height != size.Y * 4) throw new InvalidDataException("grid 시트 크기 변경: " + asset.File);
            foreach (var action in asset.Original.Actions.Values)
                for (var dir = 0; dir < action.Directions; dir++)
                    for (var frame = 0; frame < action.Frames; frame++)
                    {
                        var r = action.Rect(dir, frame + 1);
                        var bounds = image.Crop(dir * action.Cell.X * 4, frame * action.Cell.Y * 4, action.Cell.X * 4, action.Cell.Y * 4).AlphaBounds();
                        if (r.IsEmpty != (bounds is null) || bounds is { } b && (b.X < r.Ox * 4 || b.Y < r.Oy * 4 || b.X + b.W > (r.Ox + r.W) * 4 || b.Y + b.H > (r.Oy + r.H) * 4))
                            throw new InvalidDataException($"grid 방향·프레임·윤곽 변경: {asset.File} dir={dir} frame={frame} original={r} output={bounds}");
                        frames++;
                    }
            continue;
        }
        var meta = SpriteMeta.Read(Full(root, SpriteMeta.MetaFile(asset.File)));
        if (meta.Scale != 4 || meta.Validate().Count != 0) throw new InvalidDataException(asset.File);
        foreach (var (name, original) in asset.Original.Actions)
        {
            var action = meta.Actions[name];
            if (original.Directions != action.Directions || original.Frames != action.Frames || original.Cell.X * 4 != action.Cell.X || original.Cell.Y * 4 != action.Cell.Y) throw new InvalidDataException("동작 계약 변경: " + asset.File);
            for (var i = 0; i < action.Rects.Count; i++)
            {
                var a = original.Rects[i]; var b = action.Rects[i];
                if (a.IsEmpty != b.IsEmpty || a.Ox * 4 != b.Ox || a.Oy * 4 != b.Oy || a.W * 4 != b.W || a.H * 4 != b.H) throw new InvalidDataException("발 위치·프레임 사각형 변경: " + asset.File);
            }
            frames += action.Rects.Count * asset.Variants.Count;
        }
        foreach (var variant in asset.Variants)
            for (var i = 0; i < meta.Pages.Count; i++)
            {
                var size = Png.ReadSize(File.ReadAllBytes(Full(root, SpriteMeta.PageFile(asset.File, i, variant.Name))));
                if (size != (meta.Pages[i].X, meta.Pages[i].Y)) throw new InvalidDataException("페이지 크기 변경: " + asset.File);
            }
    }
    var report = new { status = "verified", assets = plan.Assets.Count, frames, files = overlay.Files.Count, polishedFrames = Directory.Exists(Path.Combine(work, "corrections")) ? Directory.GetFiles(Path.Combine(work, "corrections"), "*.png").Length : 0, aiAlpha = plan.UseAiMasks, emptyFramesPreserved = true, sourceHashesUnchanged = true, scale = 4, tool = "realesrgan-x4plus", toolFiles = plan.ToolFiles };
    Write(Path.Combine(work, "verification.json"), report); Console.WriteLine(JsonSerializer.Serialize(report, options));
}

void Install(string target)
{
    if (string.Equals(target.TrimEnd(Path.DirectorySeparatorChar), plan.SourceRoot.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("원본 Assets에는 설치하지 않는다. 별도 출력 폴더를 쓴다.");
    Verify();
    var overlay = Read<Overlay>(Path.Combine(work, "pack", "overlay.json"));
    var manifestPath = Full(target, AssetFormat.ManifestPath); var manifest = AssetManifest.Read(manifestPath);
    var replace = overlay.Files.Select(f => f.Path).ToHashSet(StringComparer.Ordinal);
    foreach (var file in overlay.Files)
    {
        var full = Full(target, file.Path); Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.Copy(Full(Path.Combine(work, "pack", "Assets"), file.Path), full, true);
    }
    var sourceInfo = manifest.Files.ToDictionary(f => f.Path, StringComparer.Ordinal);
    var provenance = new Dictionary<string, ManifestFile>(StringComparer.Ordinal);
    foreach (var asset in plan.Assets)
    {
        if (asset.Grid) continue;
        var meta = SpriteMeta.Read(Full(target, SpriteMeta.MetaFile(asset.File)));
        foreach (var variant in asset.Variants)
        {
            if (!sourceInfo.TryGetValue(SpriteMeta.PageFile(asset.File, 0, variant.Name), out var owner)) continue;
            for (var page = 0; page < meta.Pages.Count; page++) provenance[SpriteMeta.PageFile(asset.File, page, variant.Name)] = owner;
        }
    }
    ManifestFile WithSource(ManifestFile file)
    {
        if (!sourceInfo.TryGetValue(file.Path, out var owner) || owner.Sources.Count == 0) provenance.TryGetValue(file.Path, out owner);
        return owner is null ? file : file with { Sources = owner.Sources, Bundle = owner.Bundle };
    }
    manifest = manifest with
    {
        Upscale = new ManifestUpscale { Status = UpscaleStatus.Done, Model = "realesrgan-x4plus", Tool = "realesrgan-ncnn-vulkan v0.2.5.0", OutputScale = 4, Files = plan.ToolFiles },
        Files = manifest.Files.Where(f => !replace.Contains(f.Path)).Concat(overlay.Files.Select(WithSource)).OrderBy(f => f.Path, StringComparer.Ordinal).ToArray(),
    };
    File.WriteAllBytes(manifestPath, AssetJson.Serialize(manifest));
    Console.WriteLine("설치 완료: " + target);
}

void ValidateGame(string game)
{
    var modules = GameModules.CreateContext();
    var data = DataLoader.Load(Path.Combine(game, "Data"), modules.Parts, [.. modules.Validators, new ArtAssetValidator(Path.Combine(game, "Assets"))]);
    var errors = data.Errors.Where(e => e.Severity == DataSeverity.Error).ToArray();
    if (errors.Length > 0) throw new InvalidDataException(string.Join(Environment.NewLine, errors.Select(e => e.ToString())));
    var grids = data.Defs.Maps.All.SelectMany(m => m.Mirrored is { } mirror ? new[] { ArenaLayout.Expand(m), ArenaLayout.Expand(mirror) } : new[] { ArenaLayout.Expand(m) }).ToArray();
    var result = AssetStartupCheck.Run(Path.Combine(game, "Assets"), Path.Combine(game, "ImportTable"), data.Defs, grids);
    if (!result.Ok) throw new InvalidDataException(string.Join(Environment.NewLine, result.Problems));
    Write(Path.Combine(work, "game-validation.json"), new { errors = errors.Length, warnings = data.Errors.Count(e => e.Severity != DataSeverity.Error), sprites = data.Defs.Sprites.All.Count, assetCheck = result.LogFields() });
    Console.WriteLine("게임 전체 정의·아틀라스·시작 검사 통과: " + result.LogFields());
}

sealed class Inventory { public List<InventoryAsset> Assets { get; set; } = []; public List<string> Definitions { get; set; } = []; }
sealed class InventoryAsset { public string File { get; set; } = ""; public GridSpec? Grid { get; set; } }
sealed class GridSpec
{
    public Int2 Frame { get; set; }
    public int Directions { get; set; } = 1;
    public int Frames { get; set; } = 1;
    public int[]? ColorKey { get; set; } = [0, 0, 0];
}
sealed class Plan
{
    public string SourceRoot { get; set; } = "";
    public int FrameCount { get; set; }
    public bool UseAiMasks { get; set; }
    public Dictionary<string, string> Sources { get; set; } = [];
    public Dictionary<string, int[]> ColorKeys { get; set; } = [];
    public Dictionary<string, string> ToolFiles { get; set; } = [];
    public Dictionary<string, Int2> Batches { get; set; } = [];
    public Dictionary<string, FrameJob> Jobs { get; set; } = [];
    public List<AssetPlan> Assets { get; set; } = [];
}
sealed class AssetPlan
{
    public string File { get; set; } = "";
    public bool Grid { get; set; }
    public SpriteMeta Original { get; set; } = new();
    public List<VariantPlan> Variants { get; set; } = [];
}
sealed class VariantPlan
{
    public string Name { get; set; } = "";
    public Dictionary<string, List<string>> Frames { get; set; } = [];
}
sealed record FrameJob(string Batch, int X, int Y, int Width, int Height);
sealed record FrameOrigin(string Path, SpriteRect Rect);
sealed class PolishSpec
{
    public string Asset { get; set; } = "";
    public string Image { get; set; } = "";
    public int[][] Crops { get; set; } = [];
}
sealed class Overlay
{
    public List<string> Assets { get; set; } = [];
    public List<ManifestFile> Files { get; set; } = [];
}
