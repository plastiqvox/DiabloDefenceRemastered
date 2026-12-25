using DiabloAssetImporter.Imaging;

// 생성본의 색·미세 표면 질감을 표본으로 쓴다. 원래 동작과 윤곽은 일반 x4plus 결과가 보존한다.
internal sealed class MaterialGuide
{
    private sealed class Swatch
    {
        public double[] Mean = new double[3];
        public double[] Detail = new double[48];
        public int Count;
    }
    private readonly string _boss;
    private readonly Dictionary<int, Swatch> _colors = [];
    private readonly Dictionary<int, Swatch> _nearest = [];

    public MaterialGuide(RgbaImage original, RgbaImage generated, string boss)
    {
        _boss = boss;
        var body = new RgbaImage(original.Width, original.Height);
        for (var p = 0; p < original.Pixels.Length; p += 4) if (original.Pixels[p + 3] == 255) body.Pixels[p + 3] = 255;
        var old = body.AlphaBounds() ?? throw new InvalidDataException("원본 몸 없음");
        var clean = new RgbaImage(generated.Width, generated.Height);
        for (var p = 0; p < generated.Pixels.Length; p += 4) if (generated.Pixels[p + 3] >= 245) clean.Pixels[p + 3] = 255;
        var box = clean.AlphaBounds() ?? throw new InvalidDataException("생성본 몸 없음");
        for (var y = 0; y < original.Height; y++) for (var x = 0; x < original.Width; x++)
        {
            if (original.A(x, y) != 255) continue;
            var key = Color(original, x, y);
            if (!_colors.TryGetValue(key, out var swatch)) _colors[key] = swatch = new Swatch();
            for (var j = 0; j < 4; j++) for (var i = 0; i < 4; i++)
            {
                int sx = Math.Clamp((int)(box.X + (x - old.X + (i + 0.5) / 4) / old.W * box.W), 0, generated.Width - 1);
                int sy = Math.Clamp((int)(box.Y + (y - old.Y + (j + 0.5) / 4) / old.H * box.H), 0, generated.Height - 1);
                if (generated.A(sx, sy) < 245) continue;
                var p = (sy * generated.Width + sx) * 4;
                for (var c = 0; c < 3; c++) { swatch.Mean[c] += generated.Pixels[p + c]; swatch.Detail[(j * 4 + i) * 3 + c] += generated.Pixels[p + c]; }
                swatch.Count++;
            }
        }
        foreach (var key in _colors.Where(kv => kv.Value.Count == 0).Select(kv => kv.Key).ToArray()) _colors.Remove(key);
        foreach (var swatch in _colors.Values)
        {
            for (var c = 0; c < 3; c++) swatch.Mean[c] /= swatch.Count;
            var grey = swatch.Mean[0] * 0.299 + swatch.Mean[1] * 0.587 + swatch.Mean[2] * 0.114;
            for (var c = 0; c < 3; c++) swatch.Mean[c] -= grey;
            // 표본의 저주파 형상은 옮기지 않고 작은 색 편차만 사용한다.
            var detailMean = swatch.Detail.Average();
            for (var i = 0; i < swatch.Detail.Length; i++) swatch.Detail[i] = Math.Clamp((swatch.Detail[i] - detailMean) / Math.Max(1, swatch.Count / 16.0), -16, 16);
        }
        if (_colors.Count == 0) throw new InvalidDataException("유효한 재질 표본 없음");
    }

    public RgbaImage Render(RgbaImage original, RgbaImage baseline)
    {
        if (baseline.Width != original.Width * 4 || baseline.Height != original.Height * 4) throw new InvalidDataException("4배 밑그림 크기 불일치");
        var keys = new int[original.Width * original.Height]; Array.Fill(keys, -1);
        for (var y = 0; y < original.Height; y++) for (var x = 0; x < original.Width; x++)
        {
            if (original.A(x, y) == 255) { keys[y * original.Width + x] = Color(original, x, y); continue; }
            var best = int.MaxValue;
            for (var dy = -2; dy <= 2; dy++) for (var dx = -2; dx <= 2; dx++)
            {
                int xx = x + dx, yy = y + dy, d = dx * dx + dy * dy;
                if ((uint)xx >= original.Width || (uint)yy >= original.Height || d >= best || original.A(xx, yy) != 255) continue;
                best = d; keys[y * original.Width + x] = Color(original, xx, yy);
            }
        }
        var result = new RgbaImage(baseline.Width, baseline.Height);
        Array.Copy(baseline.Pixels, result.Pixels, baseline.Pixels.Length);
        for (var y = 0; y < result.Height; y++) for (var x = 0; x < result.Width; x++)
        {
            var p = (y * result.Width + x) * 4; var key = keys[(y / 4) * original.Width + x / 4];
            if (key < 0 || baseline.Pixels[p + 3] == 0 || baseline.Pixels[p] + baseline.Pixels[p + 1] + baseline.Pixels[p + 2] == 0) continue;
            if (!_nearest.TryGetValue(key, out var swatch)) _nearest[key] = swatch = _colors[_colors.Keys.MinBy(k => Distance(k, key))];
            double r = key >> 16, g = key >> 8 & 255, b = key & 255;
            var lum = (baseline.Pixels[p] * 0.299 + baseline.Pixels[p + 1] * 0.587 + baseline.Pixels[p + 2] * 0.114) / 255;
            var sourceLum = (r * 0.299 + g * 0.587 + b * 0.114) / 255;
            double sum = 0, count = 0; int ox = x / 4, oy = y / 4;
            for (var dy = -1; dy <= 1; dy++) for (var dx = -1; dx <= 1; dx++)
            {
                int xx = ox + dx, yy = oy + dy;
                if ((uint)xx >= original.Width || (uint)yy >= original.Height || original.A(xx, yy) != 255) continue;
                var c = Color(original, xx, yy); sum += ((c >> 16) * 0.299 + (c >> 8 & 255) * 0.587 + (c & 255) * 0.114) / 255; count++;
            }
            var fine = count == 0 ? 0 : sourceLum - sum / count;
            var t = Math.Clamp(Math.Pow(lum, 0.9) + fine * 0.7, 0, 1);
            var warm = r > g * 1.12 && r > b * 1.08;
            double[] dark, mid, light;
            if (_boss == "rotfeast")
            {
                dark = warm ? [31, 23, 27] : [23, 24, 22];
                mid = warm ? [103, 80, 76] : [99, 103, 87];
                light = warm ? [169, 145, 115] : [177, 180, 150];
            }
            else if (_boss == "blackash")
            {
                var bone = warm || r >= 110 && g >= 95 && b < r * 1.2;
                dark = bone ? [26, 23, 20] : [17, 14, 11];
                mid = bone ? [130, 119, 98] : [79, 60, 39];
                light = bone ? [220, 209, 178] : [157, 127, 85];
            }
            else if (warm)
            {
                dark = [36, 28, 22]; mid = [150, 132, 102]; light = [232, 220, 187];
            }
            else if (b > r * 1.12 && b > g * 1.05)
            {
                dark = [28, 32, 34]; mid = [111, 119, 120]; light = [184, 191, 184];
            }
            else { dark = [12, 14, 15]; mid = [65, 69, 67]; light = [131, 135, 124]; }
            for (var c = 0; c < 3; c++)
            {
                var value = t < 0.5 ? dark[c] + (mid[c] - dark[c]) * t * 2 : mid[c] + (light[c] - mid[c]) * (t - 0.5) * 2;
                value += swatch.Mean[c] * 0.14 + swatch.Detail[((y % 4) * 4 + x % 4) * 3 + c] * 0.22;
                result.Pixels[p + c] = (byte)Math.Clamp(Math.Round(value), 0, 255);
            }
        }
        return result;
    }
    private static int Color(RgbaImage image, int x, int y) { var p = (y * image.Width + x) * 4; return image.Pixels[p] << 16 | image.Pixels[p + 1] << 8 | image.Pixels[p + 2]; }
    private static int Distance(int a, int b) { var r = (a >> 16) - (b >> 16); var g = (a >> 8 & 255) - (b >> 8 & 255); var blue = (a & 255) - (b & 255); return r * r + g * g + blue * blue; }
    public static RgbaImage Resize(RgbaImage image, int width, int height)
    {
        var result = new RgbaImage(width, height);
        for (var y = 0; y < height; y++) for (var x = 0; x < width; x++)
        {
            var sx = Math.Min(image.Width - 1, x * image.Width / width); var sy = Math.Min(image.Height - 1, y * image.Height / height);
            Array.Copy(image.Pixels, (sy * image.Width + sx) * 4, result.Pixels, (y * width + x) * 4, 4);
        }
        return result;
    }
}
