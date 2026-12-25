using DiabloAssetImporter.Imaging;

internal static class PaintedSheet
{
    internal record struct Ink(RgbaImage Image, double Hip);

    internal static Ink[] Split(string path, int side, int matte = 0, double maxWidth = 1.15, int? rows = null)
    {
        var sheet = Png.Decode(File.ReadAllBytes(path));
        if (matte > 0)
            for (int a = 3; a < sheet.Pixels.Length; a += 4)
                sheet.Pixels[a] = (byte)Math.Clamp((sheet.Pixels[a] - matte) * 255 / (255 - matte), 0, 255);
        int w = sheet.Width, h = sheet.Height;
        var seen = new bool[w * h];
        var parts = new List<(List<int> Pixels, int Left, int Right, int Top, int Bottom)>();
        for (int p = 0; p < seen.Length; p++)
        {
            if (seen[p] || sheet.Pixels[p * 4 + 3] < 36) continue;
            int left = p % w, top = p / w, right = left, bottom = top;
            var pixels = new List<int> { p };
            seen[p] = true;
            for (int i = 0; i < pixels.Count; i++)
            {
                int x = pixels[i] % w, y = pixels[i] / w;
                left = Math.Min(left, x); top = Math.Min(top, y);
                right = Math.Max(right, x); bottom = Math.Max(bottom, y);
                for (int j = Math.Max(0, y - 1); j <= Math.Min(h - 1, y + 1); j++)
                    for (int k = Math.Max(0, x - 1); k <= Math.Min(w - 1, x + 1); k++)
                    {
                        int n = j * w + k;
                        if (seen[n] || sheet.Pixels[n * 4 + 3] < 36) continue;
                        seen[n] = true;
                        pixels.Add(n);
                    }
            }
            if (pixels.Count > 7) parts.Add((pixels, left, right, top, bottom));
        }

        int rowCount = rows ?? side;
        var groups = Enumerable.Range(0, side * rowCount).Select(_ => new List<int>()).ToArray();
        foreach (var piece in parts)
        {
            int col = (piece.Left + piece.Right) * side / (2 * w), row = (piece.Top + piece.Bottom) * rowCount / (2 * h);
            groups[row * side + col].AddRange(piece.Pixels);
        }
        var poses = new Ink[groups.Length];
        for (int i = 0; i < groups.Length; i++)
        {
            var g = groups[i];
            if (g.Count < 600) throw new InvalidDataException($"빈 칸 {path}/{i} ({g.Count})");
            int x = g.Min(p => p % w), y = g.Min() / w;
            int width = g.Max(p => p % w) - x + 1, height = g.Max() / w - y + 1;
            if (width > w * maxWidth / side || height > h * 1.15 / rowCount)
                throw new InvalidDataException($"인접한 칸 확인 {path}/{i} {width}x{height}");
            if (x == 0 || y == 0 || x + width == w || y + height == h)
                throw new InvalidDataException($"외곽 확인 {Path.GetFileName(path)}/{i}");
            var body = new RgbaImage(width, height);
            foreach (int p in g)
                Buffer.BlockCopy(sheet.Pixels, p * 4, body.Pixels, ((p / w - y) * width + p % w - x) * 4, 4);
            // 허리 부분의 밀도 중심을 기준으로 활과 긴 천으로 인한 좌우 쏠림을 배제한다.
            var core = g.Where(p => p / w - y > height * .4 && p / w - y < height * .63)
                        .Select(p => p % w - x).Order().ToArray();
            if (core.Length == 0) throw new InvalidDataException($"기준점 없음 {path}/{i}");
            poses[i] = new Ink(body, core[core.Length / 2]);
        }
        return poses;
    }
}
