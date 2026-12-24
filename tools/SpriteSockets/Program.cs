using System.Security.Cryptography;
using System.Text.Json;
using DiabloAssetImporter.Imaging;
using DiabloDefenceRemastered.Core.Art;

// 2D 캐릭터의 모든 칸에서 3D를 붙일 자리를 찾는다. 사람은 방향마다 기준점 하나만 적고, 나머지는 몸통 중심과 살색으로 찾는다.
//   SpriteSockets <설정.json> <OwnAssets> [검수 그림 폴더]
if (args.Length < 2) { Console.Error.WriteLine("SpriteSockets <설정.json> <OwnAssets> [검수 폴더]"); return 64; }
var job = JsonSerializer.Deserialize<Job>(File.ReadAllText(args[0]), new JsonSerializerOptions { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip })!;
var own = args[1];
var sheets = new List<SocketSheet>();
var review = new List<(string Key, int Dir, Pose Pose, Mark Mark)>();
var flesh = new List<(byte R, byte G, byte B)>();
var doubtful = new List<string>();
var flip = job.Flip.SelectMany(Range).ToHashSet();
int bridged = 0;

Atlas(job.Sprite, Path.Combine(own, "remaster/own", job.Sprite), job.Origin, 0);
foreach (var s in job.Sheets)
{
    if (s.Cell is null) { Atlas(s.File, Path.Combine(own, s.File), s.Foot, s.Density, s.Key, s.Guide); continue; }
    var path = Path.Combine(own, s.File);
    var image = Png.Decode(File.ReadAllBytes(path));
    var layout = new SocketSheet { File = "own/" + s.File, Cell = s.Cell, Columns = s.Columns, ByDirection = s.ByDirection, Poses = s.Poses, Sha256 = Hash([path]) };
    Track(Path.GetFileNameWithoutExtension(s.File), s.Poses, (pose, dir) =>
    {
        var (x, y) = layout.CellAt(pose, dir);
        return Pose.From(image, x, y, s.Cell[0], s.Cell[1], s.Density, -s.Foot[0], -s.Foot[1]);
    }, points => layout with { Points = points });
}

flesh.Sort((a, b) => (a.R * 3 + a.G * 6 + a.B).CompareTo(b.R * 3 + b.G * 6 + b.B));
var rig = new SocketMap { Unit = job.Unit, Flesh = [Tone(.05), Tone(.35), Tone(.72), Tone(.97)], Sheets = sheets };
Directory.CreateDirectory(Path.Combine(own, "rigs"));
File.WriteAllBytes(Path.Combine(own, "rigs", job.Unit + ".json"), AssetJson.Serialize(rig));
Console.WriteLine($"{job.Unit}: {review.Count}칸, 살색 {string.Join(" ", rig.Flesh.Select(c => $"({string.Join(",", c)})"))}");
if (bridged > 0) Console.WriteLine($"  양 끝 자세를 이어 정한 중간 칸 {bridged}개");
if (doubtful.Count > 0) Console.WriteLine("  반대쪽 살이 더 뚜렷한 정후면(검수 그림에서 좌우 확인) " + string.Join(" ", doubtful));
foreach (var weak in review.Where(r => r.Mark.Score < job.Doubt)) Console.WriteLine($"  확인 {weak.Key}/{weak.Dir} 점수 {weak.Mark.Score:F2}");
if (args.Length > 2) Review(args[2]);
return 0;

// 잘라 묶은 그림(메타 json). density 가 0 이면 메타의 배율을 쓰고, 아니면 칸과 발이 이미 원화 픽셀이다.
void Atlas(string name, string source, int[] foot, int density, string? label = null, double[][]? guides = null)
{
    var meta = SpriteMeta.Read(source + ".json");
    var pages = Enumerable.Range(0, meta.Pages.Count).Select(i => Png.Decode(File.ReadAllBytes(SpriteMeta.PageFile(source + ".png", i)))).ToArray();
    var stamp = Hash(Enumerable.Range(0, pages.Length).Select(i => SpriteMeta.PageFile(source + ".png", i)));
    int unit = density == 0 ? meta.Scale : 1, scale = density == 0 ? meta.Scale : density;
    var steps = Array.Find([CryptSheet.King, CryptSheet.Combo, CryptSheet.Spray, CryptSheet.Bow, CryptSheet.Guard, CryptSheet.Bone, CryptSheet.Flesh], c => c.File == "own/" + name + ".png");
    foreach (var (action, clip) in meta.Actions)
    {
        if (steps is not null && steps.Frames != clip.Frames)
            throw new InvalidDataException($"{name}: 그림은 {clip.Frames}장인데 CryptSheet 는 {steps.Frames}장이다. 그림을 먼저 다시 묶어야 한다.");
        Track(label ?? action, clip.Frames, (pose, dir) =>
        {
            var r = clip.Rect(dir, pose + 1);
            return Pose.From(pages[r.Page], r.X, r.Y, r.W, r.H, scale, r.Ox - foot[0] * unit, r.Oy - foot[1] * unit);
        }, points => new SocketSheet { File = "own/" + name, Action = action, Poses = clip.Frames, Sha256 = stamp, Points = points }, steps, guides);
    }
}

// 중간 자세(steps)는 원화 뒤에 이어지므로 양 끝 자세의 자리가 먼저 정해져 있다.
void Track(string name, int poses, Func<int, int, Pose> load, Func<int[], SocketSheet> make, CryptSheet? steps = null, double[][]? guides = null)
{
    var points = new int[poses * 16];
    for (int pose = 0; pose < poses; pose++)
    for (int dir = 0; dir < 8; dir++)
    {
        if (dir > 4 && job.Mirror)
        {
            points[(pose * 8 + dir) * 2] = -points[(pose * 8 + 8 - dir) * 2];
            points[(pose * 8 + dir) * 2 + 1] = points[(pose * 8 + 8 - dir) * 2 + 1];
            continue;
        }
        var body = load(pose, dir);
        var step = steps?.Step(pose) ?? new PoseStep(pose, pose, 0);
        int d = Math.Min(dir, 8 - dir), side = dir > 4 ? -1 : 1;
        string key = $"{name}/{pose}/{d}";
        var guide = (guides ?? job.Guide)[d];
        double gx = guide[0] * (d == 4 && flip.Contains($"{name}/{(step.T < .5f ? step.From : step.To)}") ? -1 : side);
        var mark = job.Fix.TryGetValue(key, out var set) ? new Mark(set[0] * side, set[1], 1) : body.Find(gx, guide[1], job.Reach);
        // 두 원화 사이의 장이 그 사이를 벗어나면 늘어진 다른 가닥을 짚은 것이다.
        if (step.T > 0 && !job.Fix.ContainsKey(key) && Bridge(points, step, dir, mark) is { } between) { mark = between; bridged++; }
        // 점수만으로는 좌우를 못 가린다(늘어진 가닥도 살색이다). 틀렸을 만한 칸만 알린다.
        if (d == 4 && step.T == 0 && !job.Fix.ContainsKey(key) && body.Find(-gx, guide[1], job.Reach).Score > mark.Score * 1.15) doubtful.Add($"{name}/{pose}");
        points[(pose * 8 + dir) * 2] = (int)Math.Round(mark.X);
        points[(pose * 8 + dir) * 2 + 1] = (int)Math.Round(mark.Y);
        body.Gather(mark, flesh);
        if (dir < 5) review.Add(($"{name}/{pose}", dir, body, mark));
    }
    sheets.Add(make(points));
}

static Mark? Bridge(int[] points, PoseStep step, int dir, Mark found)
{
    int a = (step.From * 8 + dir) * 2, b = (step.To * 8 + dir) * 2;
    double ax = points[a], ay = points[a + 1], vx = points[b] - ax, vy = points[b + 1] - ay, length = vx * vx + vy * vy;
    double at = length > 0 ? Math.Clamp(((found.X - ax) * vx + (found.Y - ay) * vy) / length, 0, 1) : 0;
    return double.Hypot(found.X - ax - vx * at, found.Y - ay - vy * at) > 4 ? new Mark(ax + vx * step.T, ay + vy * step.T, 1) : null;
}

// "combat/11-13" 처럼 이어진 장을 한 줄로 적는다.
static IEnumerable<string> Range(string text)
{
    int slash = text.LastIndexOf('/');
    var ends = text[(slash + 1)..].Split('-').Select(int.Parse).ToArray();
    return Enumerable.Range(ends[0], ends[^1] - ends[0] + 1).Select(i => text[..(slash + 1)] + i);
}

int[] Tone(double at)
{
    int middle = (int)(at * (flesh.Count - 1)), half = Math.Max(1, flesh.Count / 50);
    var near = flesh.GetRange(Math.Max(0, middle - half), Math.Min(half * 2, flesh.Count - Math.Max(0, middle - half)));
    return [(int)near.Average(c => c.R), (int)near.Average(c => c.G), (int)near.Average(c => c.B)];
}

static string Hash(IEnumerable<string> files)
{
    using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
    foreach (var file in files) sha.AppendData(File.ReadAllBytes(file));
    return Convert.ToHexString(sha.GetHashAndReset());
}

void Review(string folder)
{
    Directory.CreateDirectory(folder);
    const int cols = 14, tw = 200, th = 190;
    foreach (var group in review.GroupBy(r => r.Dir))
    {
        var list = group.ToList();
        var page = new RgbaImage(cols * tw, (list.Count + cols - 1) / cols * th);
        for (int i = 0; i < page.Pixels.Length; i += 4) (page.Pixels[i], page.Pixels[i + 1], page.Pixels[i + 2], page.Pixels[i + 3]) = (34, 34, 34, 255);
        for (int i = 0; i < list.Count; i++)
        {
            int ox = i % cols * tw, oy = i / cols * th;
            list[i].Pose.Draw(page, ox, oy, tw, th, 172);
            var m = list[i].Mark;
            for (int j = -3; j <= 3; j++) for (int k = -3; k <= 3; k++)
            {
                int x = ox + tw / 2 + (int)m.X + k, y = oy + 172 + (int)m.Y + j;
                if (Math.Abs(j) + Math.Abs(k) < 5 && (uint)x < page.Width && (uint)y < page.Height) page.Set(x, y, 60, 255, (byte)(m.Score < job.Doubt ? 255 : 90), 255);
            }
        }
        File.WriteAllBytes(Path.Combine(folder, $"{job.Unit}-{group.Key}.png"), Png.Encode(page));
    }
}

internal sealed record Job(string Unit, string Sprite, int[] Origin, Sheet[] Sheets, double[][] Guide, double[] Reach, bool Mirror, string[] Flip, Dictionary<string, double[]> Fix, double Doubt);
internal sealed record Sheet(string File, int[]? Cell, int[] Foot, int Density, int Columns, int Poses, bool ByDirection, string? Key, double[][]? Guide);
internal readonly record struct Mark(double X, double Y, double Score);

/// <summary>발을 원점에 놓은 한 칸. 모든 원화를 2배 크기로 맞춰 잰다.</summary>
internal sealed class Pose
{
    private const int W = 480, H = 480, Fx = 240, Fy = 440, Density = 2;
    private readonly RgbaImage _image = new(W, H);

    public static Pose From(RgbaImage page, int sx, int sy, int w, int h, int density, int ox, int oy)
    {
        var pose = new Pose();
        double step = density / (double)Density;
        int down = Math.Max(1, (int)step);
        for (int y = 0; y < h / step; y++) for (int x = 0; x < w / step; x++)
        {
            int tx = Fx + (int)Math.Floor(ox / step) + x, ty = Fy + (int)Math.Floor(oy / step) + y;
            if ((uint)tx >= W || (uint)ty >= H) continue;
            int r = 0, g = 0, b = 0, a = 0;
            for (int j = 0; j < down; j++) for (int i = 0; i < down; i++)
            {
                int k = ((sy + Math.Min(h - 1, (int)(y * step) + j)) * page.Width + sx + Math.Min(w - 1, (int)(x * step) + i)) * 4, q = page.Pixels[k + 3];
                r += page.Pixels[k] * q; g += page.Pixels[k + 1] * q; b += page.Pixels[k + 2] * q; a += q;
            }
            if (a > 0) pose._image.Set(tx, ty, (byte)(r / a), (byte)(g / a), (byte)(b / a), (byte)(a / (down * down)));
        }
        return pose;
    }

    // 옷보다 밝고 뼈보다 붉은 살. 0~1.
    private double Flesh(int x, int y)
    {
        int k = (y * W + x) * 4;
        if (_image.Pixels[k + 3] <= 128) return 0;
        int r = _image.Pixels[k], g = _image.Pixels[k + 1], b = _image.Pixels[k + 2];
        double red = (r - g) / (double)Math.Max(1, r), cool = (b - g) / (double)Math.Max(1, r);
        return Math.Clamp((r - 95) / 60.0, 0, 1) * Math.Clamp((red - .25) / .12, 0, 1) * Math.Clamp((cool + .06) / .07, 0, 1);
    }

    public void Gather(Mark at, List<(byte, byte, byte)> into)
    {
        int cx = Fx + (int)(at.X * Density), cy = Fy + (int)(at.Y * Density);
        for (int y = Math.Max(0, cy - 20); y <= Math.Min(H - 1, cy + 20); y++) for (int x = Math.Max(0, cx - 20); x <= Math.Min(W - 1, cx + 20); x++)
        {
            int k = (y * W + x) * 4, r = _image.Pixels[k], g = _image.Pixels[k + 1], b = _image.Pixels[k + 2];
            // 어두운 골까지 같은 색조로 모은다.
            if (_image.Pixels[k + 3] > 200 && r > 36 && (r - g) > .24 * r && b >= g - .05 * r) into.Add(((byte)r, (byte)g, (byte)b));
        }
    }

    public Mark Find(double gx, double gy, double[] reach)
    {
        var sum = Sum((x, y) => Flesh(x, y));
        var (cx, cy) = Shoulders();
        double tx = cx + gx * Density, ty = cy + gy * Density, best = 0;
        var at = (X: tx, Y: ty);
        for (int y = 20; y < Fy; y++) for (int x = 20; x < W - 20; x++)
        {
            double px = (x - tx) / (reach[0] * Density), py = (y - ty) / (reach[1] * Density);
            // 살이 안 보이는 칸은 기준점에 남는다.
            double score = (Mean(sum, x, y, 15) + .4 * Mean(sum, x, y, 8) + .03) * Math.Exp(-.5 * (px * px + py * py));
            if (score > best) (best, at) = (score, (x, y));
        }
        return new((at.X - Fx) / Density, (at.Y - Fy) / Density, best);
    }

    // 무기와 팔처럼 가는 것을 깎아 낸 몸통의 위쪽 40%. 자세가 바뀌어도 그 중심은 어깨 사이에 온다.
    private (double X, double Y) Shoulders()
    {
        const int r = 10;
        var solid = Sum((x, y) => _image.A(x, y) > 128 ? 1 : 0);
        var core = new bool[W * H];
        for (int y = r + 1; y < H - r - 1; y++) for (int x = r + 1; x < W - r - 1; x++) core[y * W + x] = Mean(solid, x, y, r) >= .93;
        var seen = new bool[W * H];
        List<int> trunk = [];
        for (int p = 0; p < core.Length; p++)
        {
            if (!core[p] || seen[p]) continue;
            var part = new List<int> { p };
            seen[p] = true;
            for (int i = 0; i < part.Count; i++)
                foreach (int q in new[] { part[i] - 1, part[i] + 1, part[i] - W, part[i] + W })
                    if (core[q] && !seen[q]) { seen[q] = true; part.Add(q); }
            if (part.Count > trunk.Count) trunk = part;
        }
        if (trunk.Count == 0) return (Fx, Fy - 200);
        trunk.Sort();
        var upper = trunk.Take(Math.Max(1, trunk.Count * 2 / 5)).ToArray();
        return (upper.Average(p => p % W), upper.Average(p => p / W));
    }

    private static double[] Sum(Func<int, int, double> value)
    {
        var s = new double[(W + 1) * (H + 1)];
        for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
            s[(y + 1) * (W + 1) + x + 1] = value(x, y) + s[y * (W + 1) + x + 1] + s[(y + 1) * (W + 1) + x] - s[y * (W + 1) + x];
        return s;
    }

    private static double Mean(double[] s, int x, int y, int r)
    {
        int a = Math.Max(0, x - r), b = Math.Min(W, x + r + 1), c = Math.Max(0, y - r), d = Math.Min(H, y + r + 1);
        return (s[d * (W + 1) + b] - s[c * (W + 1) + b] - s[d * (W + 1) + a] + s[c * (W + 1) + a]) / ((2 * r + 1) * (2 * r + 1));
    }

    public void Draw(RgbaImage page, int ox, int oy, int w, int h, int foot)
    {
        for (int v = 0; v < h; v++) for (int u = 0; u < w; u++)
        {
            int x = Fx + (u - w / 2) * Density, y = Fy + (v - foot) * Density;
            if ((uint)x >= W || (uint)y >= H) continue;
            int k = (y * W + x) * 4, o = ((oy + v) * page.Width + ox + u) * 4, a = _image.Pixels[k + 3];
            for (int c = 0; c < 3; c++) page.Pixels[o + c] = (byte)((_image.Pixels[k + c] * a + page.Pixels[o + c] * (255 - a)) / 255);
        }
    }
}
