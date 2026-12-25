using System.Text.Json.Nodes;
using System.Security.Cryptography;
using DiabloAssetImporter.Imaging;

internal static class PixelOps
{
internal static int Round4(int n) => (int)Math.Round(n / 4.0) * 4;
internal static int Up4(int n) => (n + 3) / 4 * 4;
internal static bool HasWhiteFringe(RgbaImage image)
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
internal static void VerifyPackedFrames(SpriteMeta meta, IReadOnlyList<RgbaImage> pages)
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
internal static RgbaImage LoadSheet(string path)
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
internal static int[]? ReadCuts(JsonNode job, RgbaImage image, int rows)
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
internal static RgbaImage Cell(RgbaImage image, int row, int col, int rows = 5, int[]? rowCuts = null, int[]? columns = null)
{
    int x = columns?[col] ?? col * image.Width / 4, y = rowCuts is null ? row * image.Height / rows : rowCuts[row];
    var end = rowCuts is null ? (row + 1) * image.Height / rows : rowCuts[row + 1];
    var cell = image.Crop(x, y, (columns?[col + 1] ?? (col + 1) * image.Width / 4) - x, end - y);
    // 생성 시트에서 옆 칸으로 넘어온 작은 조각만 제거한다. 몸 안쪽의 얼굴·옷·장비는 보존한다.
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
internal static RgbaImage Resize(RgbaImage src, int w, int h, bool mirror,
    Func<int, int, (double X, double Y)>? sampleAt = null)
{
    var dst = new RgbaImage(w, h);
    for (var y = 0; y < h; y++) for (var x = 0; x < w; x++)
    {
        var (px, py) = sampleAt?.Invoke(x, y) ?? ((double)x, (double)y);
        double sx = Math.Clamp((px + 0.5) * src.Width / w - 0.5, 0, src.Width - 1), sy = Math.Clamp((py + 0.5) * src.Height / h - 0.5, 0, src.Height - 1);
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
// 생성 배경이 남긴 흰 안개 걷기 — 앞선 스프라이트 팩에서 검증한 경계 정리를 주인공에도 적용한다.
// 반투명 픽셀 색을 안쪽 불투명 몸 색으로 한 칸씩 번지게 바꾸고(DefringeSteps 칸), 알파 DefringeFloor 아래 옅은 안개는 지운 뒤 나머지를 0..255 로 다시 늘린다.
internal static RgbaImage Defringe(RgbaImage src)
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
internal static RgbaImage BoxDown(RgbaImage src, int factor)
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
