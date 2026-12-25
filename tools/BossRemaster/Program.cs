using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using DiabloAssetImporter.Imaging;

if (args.Length != 3) { Console.Error.WriteLine("sample|pack|verify|install|restore <Assets> <work>"); return 64; }
var mode = args[0]; var assets = Path.GetFullPath(args[1]); var work = Path.GetFullPath(args[2]);
Directory.CreateDirectory(work);
var specs = new[] { (Name: "zombie", Variant: "eth", Id: "rotfeast"), (Name: "skelbow", Variant: "bashtb", Id: "blackash"), (Name: "sking", Variant: "genrl", Id: "skeleton-king") };
var options = new JsonSerializerOptions { WriteIndented = true };
string Rel(string name, string variant, int page) => "d1/monsters/" + SpriteMeta.PageFile(name + ".png", page, variant);
string Source(string rel) => Path.Combine(assets, rel.Replace('/', Path.DirectorySeparatorChar));
string Current(string rel) => Path.Combine(assets, "remaster", rel.Replace('/', Path.DirectorySeparatorChar));
string Output(string rel) => Path.Combine(work, "pack", rel.Replace('/', Path.DirectorySeparatorChar));
string Sha(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));
RgbaImage Load(string path) => Png.Decode(File.ReadAllBytes(path));
void Save(string path, RgbaImage image) { Directory.CreateDirectory(Path.GetDirectoryName(path)!); File.WriteAllBytes(path, Png.Encode(image)); }
void Write(string path, object value) => File.WriteAllText(path, JsonSerializer.Serialize(value, options));
var reportPath = Path.Combine(work, "material-report.json");
try
{
    if (mode == "concepts")
    {
        foreach (var spec in specs)
        {
            var image = Load(Path.Combine(work, spec.Id + "-material-clean.png"));
            for (var p = 0; p < image.Pixels.Length; p += 4)
            {
                var alpha = Math.Clamp((image.Pixels[p + 3] - 235) * 255 / 10, 0, 255);
                if (alpha == 0) Array.Clear(image.Pixels, p, 4); else image.Pixels[p + 3] = (byte)alpha;
            }
            Save(Path.Combine(work, "concepts", spec.Id + "-8views.png"), image);
        }
        Console.WriteLine("8방향 재질 시안 3장 저장. 전체 애니메이션 완성본은 아니다."); return 0;
    }
    if (mode == "verify")
    {
        var report = JsonNode.Parse(File.ReadAllText(reportPath))!;
        foreach (var (path, hash) in report["SourceHashes"]!.AsObject())
            if (Sha(path) != hash!.GetValue<string>()) throw new InvalidDataException("입력 변경: " + path);
        long pixels = 0;
        foreach (var file in report["Files"]!.AsArray())
        {
            var rel = file!["Path"]!.GetValue<string>();
            if (Sha(Output(rel)) != file["Sha256"]!.GetValue<string>()) throw new InvalidDataException("출력 해시 불일치: " + rel);
            var baseline = Load(Path.Combine(work, "baseline", Path.GetFileName(rel))); var image = Load(Output(rel));
            if (image.Width != baseline.Width || image.Height != baseline.Height) throw new InvalidDataException("페이지 크기 불일치");
            for (var p = 3; p < image.Pixels.Length; p += 4)
                if (image.Pixels[p] != baseline.Pixels[p]) throw new InvalidDataException("실루엣 변경: " + rel);
            pixels += (long)image.Width * image.Height;
        }
        Write(Path.Combine(work, "verification.json"), new { Status = "verified", Frames = report["Frames"]!.GetValue<int>(), Pages = report["Files"]!.AsArray().Count, PixelsChecked = pixels, AlphaMatchesBaseline = true, MetadataUnchanged = true, InputsUnchanged = true });
        Console.WriteLine($"검증 완료: 원본·메타·출력 해시, {pixels}픽셀 알파 일치"); return 0;
    }
    if (mode is "install" or "restore")
    {
        var restore = mode == "restore";
        var report = JsonNode.Parse(File.ReadAllText(reportPath))!;
        var overlayPath = Path.Combine(assets, "remaster", "overlay.json");
        var overlay = JsonNode.Parse(File.ReadAllText(overlayPath))!;
        var allowed = specs.SelectMany(s => Enumerable.Range(0, SpriteMeta.Read(Current($"d1/monsters/{s.Name}.json")).Pages.Count).Select(p => Rel(s.Name, s.Variant, p))).ToHashSet(StringComparer.Ordinal);
        var paths = report["Files"]!.AsArray().Select(f => f!["Path"]!.GetValue<string>()).ToArray();
        if (paths.Length != allowed.Count || !allowed.SetEquals(paths)) throw new InvalidDataException("보스 변종 외 설치 요청");
        foreach (var (path, hash) in report["SourceHashes"]!.AsObject())
            if (Sha(path) != hash!.GetValue<string>()) throw new InvalidDataException("입력 변경: " + path);
        foreach (var file in report["Files"]!.AsArray())
        {
            var rel = file!["Path"]!.GetValue<string>();
            if (overlay["files"]!.AsArray().Count(n => n!["path"]!.GetValue<string>() == rel) != 1) throw new InvalidDataException("overlay 항목 불일치: " + rel);
            var from = restore ? Path.Combine(work, "backup", rel.Replace('/', Path.DirectorySeparatorChar)) : Output(rel);
            if (Sha(Current(rel)) != file[restore ? "Sha256" : "BeforeSha256"]!.GetValue<string>() || Sha(from) != file[restore ? "BeforeSha256" : "Sha256"]!.GetValue<string>()) throw new InvalidDataException("대상 파일 변경 감지: " + rel);
        }
        foreach (var file in report["Files"]!.AsArray())
        {
            var rel = file!["Path"]!.GetValue<string>(); var target = Current(rel);
            var from = restore ? Path.Combine(work, "backup", rel.Replace('/', Path.DirectorySeparatorChar)) : Output(rel);
            var temp = target + ".material-v2.tmp"; File.Copy(from, temp, true); File.Move(temp, target, true);
            var row = overlay["files"]!.AsArray().Single(n => n!["path"]!.GetValue<string>() == rel)!;
            row["size"] = new FileInfo(target).Length; row["sha256"] = Sha(target);
        }
        var overlayTemp = overlayPath + ".material-v2.tmp";
        File.WriteAllText(overlayTemp, overlay.ToJsonString(options) + "\n"); File.Move(overlayTemp, overlayPath, true);
        Console.WriteLine(restore ? "본 작업에서 설치한 보스 변종만 이전 해시로 복원 완료." : "보스 변종만 설치 완료. 재실행 후 새 텍스처를 읽는다."); return 0;
    }
    if (mode is not ("sample" or "pack")) throw new ArgumentException(mode);
    var rows = new List<object>(); var frameCount = 0; var sourceHashes = new Dictionary<string, string>(); var quality = new List<object>();
    foreach (var spec in specs)
    {
        var onePath = Source($"d1/monsters/{spec.Name}.json"); var fourPath = Current($"d1/monsters/{spec.Name}.json");
        sourceHashes[onePath] = Sha(onePath); sourceHashes[fourPath] = Sha(fourPath);
        var one = SpriteMeta.Read(onePath); var four = SpriteMeta.Read(fourPath);
        if (one.Scale != 1 || four.Scale != 4 || one.Validate().Count != 0 || four.Validate().Count != 0) throw new InvalidDataException(spec.Name);
        var sourcePages = Enumerable.Range(0, one.Pages.Count).Select(p => { var path = Source(Rel(spec.Name, spec.Variant, p)); sourceHashes[path] = Sha(path); return Load(path); }).ToArray();
        var guides = new MaterialGuide[8];
        var referencePath = Path.Combine(work, spec.Id + "-material-clean.png"); sourceHashes[referencePath] = Sha(referencePath);
        var reference = Load(referencePath);
        var idle = one.Actions["idle"];
        for (var dir = 0; dir < 8; dir++)
        {
            var r = idle.Rect(dir, 1);
            var tile = reference.Crop(dir % 4 * (reference.Width / 4), dir / 4 * (reference.Height / 2), reference.Width / 4, reference.Height / 2);
            guides[dir] = new MaterialGuide(sourcePages[r.Page].Crop(r.X, r.Y, r.W, r.H), tile, spec.Id);
        }
        var pages = new RgbaImage[four.Pages.Count];
        var baselines = Enumerable.Range(0, four.Pages.Count).Select(p => {
            var path = Path.Combine(work, "baseline", SpriteMeta.PageFile(spec.Name + ".png", p, spec.Variant)); sourceHashes[path] = Sha(path); return Load(path);
        }).ToArray();
        var beforeHashes = new string[pages.Length];
        for (var page = 0; page < pages.Length; page++)
        {
            var rel = Rel(spec.Name, spec.Variant, page); var before = Current(rel); beforeHashes[page] = Sha(before);
            var backup = Path.Combine(work, "backup", rel.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(backup)!);
            if (!File.Exists(backup)) File.Copy(before, backup);
            if (Sha(backup) != beforeHashes[page]) throw new InvalidDataException("기존 백업과 현행이 다름: " + rel);
            pages[page] = new RgbaImage(four.Pages[page].X, four.Pages[page].Y);
        }
        var samples = new RgbaImage(1536, 1024);
        foreach (var (name, action) in one.Actions)
        {
            var review = new RgbaImage(1536, 1024);
            var target = four.Actions[name];
            if (target.Directions != action.Directions || target.Frames != action.Frames || target.Rects.Count != action.Rects.Count) throw new InvalidDataException("프레임 계약 변경");
            for (var i = 0; i < action.Rects.Count; i++)
            {
                var r = action.Rects[i]; var dest = target.Rects[i];
                if (r.IsEmpty != dest.IsEmpty || r.W * 4 != dest.W || r.H * 4 != dest.H || r.Ox * 4 != dest.Ox || r.Oy * 4 != dest.Oy) throw new InvalidDataException("그림 사각형·기준점 변경");
                if (r.IsEmpty) continue;
                var dir = i / action.Frames;
                if (mode == "sample" && name != "idle") continue;
                var original = sourcePages[r.Page].Crop(r.X, r.Y, r.W, r.H);
                var baseline = baselines[dest.Page].Crop(dest.X, dest.Y, dest.W, dest.H);
                var frame = guides[dir].Render(original, baseline);
                for (var p = 3; p < frame.Pixels.Length; p += 4)
                    if (frame.Pixels[p] != baseline.Pixels[p]) throw new InvalidDataException("알파·실루엣 변경");
                if (frame.AlphaBounds() is null) throw new InvalidDataException("빈 결과: " + spec.Id);
                var sourceBody = Enumerable.Range(0, original.Width * original.Height).Count(p => original.Pixels[p * 4 + 3] == 255);
                var resultBody = Enumerable.Range(0, frame.Width * frame.Height).Count(p => frame.Pixels[p * 4 + 3] >= 200);
                var ratio = sourceBody == 0 ? 1 : (double)resultBody / (sourceBody * 16);
                quality.Add(new { Boss = spec.Id, Action = name, Direction = dir, Frame = i % action.Frames + 1, BodyRatio = ratio, GeometryPreserved = true });
                if (sourceBody > 10 && ratio < 0.2) throw new InvalidDataException($"몸 손실: {spec.Id} {name} dir={dir} frame={i % action.Frames + 1} ratio={ratio:F3}");
                pages[dest.Page].Blit(frame, 0, 0, frame.Width, frame.Height, dest.X, dest.Y); frameCount++;
                if (dir == 0)
                {
                    int slot = i % action.Frames;
                    if (slot < 16)
                    {
                        var factor = Math.Min(2.5, Math.Min(368.0 / r.W, 244.0 / r.H));
                        var w = Math.Max(1, (int)(r.W * factor)); var h = Math.Max(1, (int)(r.H * factor));
                        var scaled = MaterialGuide.Resize(frame, w, h);
                        review.Blit(scaled, 0, 0, w, h, slot % 4 * 384 + (384 - w) / 2, slot / 4 * 256 + 250 - h);
                    }
                }
                if (name == "idle" && i % action.Frames == 0)
                {
                    var factor = Math.Min(4, Math.Min(344.0 / r.W, 448.0 / r.H));
                    var w = (int)(r.W * factor); var h = (int)(r.H * factor);
                    var scaled = MaterialGuide.Resize(frame, w, h);
                    samples.Blit(scaled, 0, 0, w, h, dir % 4 * 384 + (384 - w) / 2, dir / 4 * 512 + 480 - h);
                }
            }
            Console.WriteLine($"{spec.Id} {name}: {action.Rects.Count}프레임");
            if (mode == "pack") Save(Path.Combine(work, $"review-{spec.Name}-{name}.png"), review);
        }
        Save(Path.Combine(work, spec.Name + "-after.png"), samples);
        if (mode == "pack")
        {
            for (var page = 0; page < pages.Length; page++)
            {
                var rel = Rel(spec.Name, spec.Variant, page); Save(Output(rel), pages[page]);
                var check = Load(Output(rel));
                if (check.Width != four.Pages[page].X || check.Height != four.Pages[page].Y) throw new InvalidDataException("페이지 크기 변경");
                rows.Add(new { Path = rel, BeforeSha256 = beforeHashes[page], Sha256 = Sha(Output(rel)), Size = new FileInfo(Output(rel)).Length });
            }
        }
    }
    foreach (var (path, hash) in sourceHashes) if (Sha(path) != hash) throw new InvalidDataException("입력 변경: " + path);
    if (mode == "pack")
    {
        Write(Path.Combine(work, "frame-quality.json"), quality);
        Write(reportPath, new { Status = "verified", Frames = frameCount, Files = rows, SourceHashes = sourceHashes, SourceAssetsUnchanged = true, MetadataUnchanged = true, Method = "matte-material-tones-and-generated-surface-detail-on-x4plus", AllFramesVisuallyReviewed = false });
    }
    Console.WriteLine($"{mode} 완료: {frameCount}프레임"); return 0;
}
catch (Exception e) { Console.Error.WriteLine(e); return 1; }
