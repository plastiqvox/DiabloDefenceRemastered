using DiabloAssetImporter.Imaging;
using static PixelOps;

// 작업 폴더의 before는 변경 전 등록 좌표와 기준 자세, art는 5방향으로 그린 투명 시트다.
// 새 칸은 반드시 해당 칸의 단일 원화에서 가져온다. 한 행 내내 같은 등방 배율과 색 보정을 쓴다.
internal sealed class CryptPaint
{
    private readonly string _work, _stem;
    private readonly Dictionary<int, RgbaImage> _pages = [];
    private readonly Dictionary<int, RgbaImage[]> _drawings = [];
    public SpriteMeta Meta { get; }
    public SpriteMetaAction Clip { get; }

    public CryptPaint(string work, string id, string action)
    {
        _work = work;
        _stem = Path.Combine(work, "before", id);
        Meta = SpriteMeta.Read(_stem + ".json");
        Clip = Meta.Actions[action];
        if (Clip.Directions != 8) throw new InvalidDataException(id);
    }

    private RgbaImage Page(SpriteRect r)
    {
        if (!_pages.TryGetValue(r.Page, out var page))
            _pages[r.Page] = page = Png.Decode(File.ReadAllBytes(SpriteMeta.PageFile(_stem + ".png", r.Page)));
        return page;
    }

    public RgbaImage Crop(SpriteRect r) => Page(r).Crop(r.X, r.Y, r.W, r.H);

    private RgbaImage Original(int dir, int index)
    {
        var r = Clip.Rect(dir, index + 1);
        var cell = new RgbaImage(Clip.Cell.X, Clip.Cell.Y);
        cell.Blit(Page(r), r.X, r.Y, r.W, r.H, r.Ox, r.Oy);
        return cell;
    }

    public RgbaImage Cell(int dir, int index, bool key = false) =>
        _drawings.TryGetValue(index, out var art) ? art[dir] :
        key ? Original(dir, index) : throw new InvalidDataException($"{_stem} 누락된 원화 {index}");

    // 무기 끝과 옷자락 사이의 빈 공간이 중심을 바꾸지 않도록 불투명 영역의 무게중심을 쓴다.
    private readonly record struct Bounds(double Center, int Height, int Base);
    private static Bounds Measure(RgbaImage image, Tone tone)
    {
        int top = image.Height, bottom = -1, count = 0;
        double sx = 0;
        var pixels = image.Pixels;
        for (int i = 0; i < pixels.Length; i += 4)
        {
            if (pixels[i + 3] <= 105) continue;
            int y = (i / 4) / image.Width;
            top = Math.Min(top, y);
            bottom = Math.Max(bottom, y);
            sx += i / 4 % image.Width + .5;
            count++;
            if (pixels[i + 3] >= 200) tone.Add(pixels, i);
        }
        if (count == 0) throw new InvalidDataException("빈 자세");
        return new(sx / count, bottom + 1 - top, bottom + 1);
    }

    private sealed class Tone
    {
        private readonly double[] _sum = new double[3], _squares = new double[3];
        private int _count;

        public void Add(byte[] px, int at)
        {
            _count++;
            for (int c = 0; c < 3; c++)
            {
                _sum[c] += px[at + c];
                _squares[c] += px[at + c] * px[at + c];
            }
        }

        private double Mean(int c) => _sum[c] / _count;
        private double Sd(int c) => Math.Sqrt(Math.Max(1, _squares[c] / _count - Mean(c) * Mean(c)));

        public byte[] Palette(Tone target)
        {
            if (_count == 0 || target._count == 0) throw new InvalidDataException("불투명 픽셀 없음");
            var colors = new byte[3 * 256];
            for (int c = 0; c < 3; c++)
            {
                double contrast = Math.Clamp(target.Sd(c) / Sd(c), .55, 1.5);
                for (int i = 0; i < 256; i++)
                    colors[256 * c + i] = (byte)Math.Clamp(Math.Round((i - Mean(c)) * contrast + target.Mean(c)), 0, 255);
            }
            return colors;
        }
    }

    public void Paint(string sheet, params int[] indices)
    {
        var path = Path.Combine(_work, "art", sheet + ".png");
        int n = indices.Length;
        var poses = PaintedSheet.Split(path, n, rows: 5);
        foreach (int frame in indices) _drawings.Add(frame, new RgbaImage[5]);
        for (int d = 0; d < 5; d++)
        {
            var source = new Tone();
            var target = new Tone();
            var row = poses.Skip(d * n).Take(n).Select(ink => ink.Image).ToArray();
            var bounds = row.Select(image => Measure(image, source)).ToArray();
            var marks = indices.Select(frame => Measure(Original(d, frame), target)).ToArray();
            var colors = source.Palette(target);
            var scales = marks.Select((mark, i) => (double)mark.Height / bounds[i].Height).Order().ToArray();
            double scale = (scales[n / 2] + scales[(n - 1) / 2]) / 2;
            for (int i = 0; i < n; i++)
            {
                int w = (int)Math.Round(row[i].Width * scale), h = (int)Math.Round(row[i].Height * scale);
                var body = Resize(row[i], w, h, false);
                var px = body.Pixels;
                for (int j = 0; j < px.Length; j += 4)
                for (int c = 0; c < 3; c++) px[j + c] = colors[c * 256 + px[j + c]];
                var cell = new RgbaImage(Clip.Cell.X, Clip.Cell.Y);
                int left = (int)Math.Round(marks[i].Center - bounds[i].Center * w / row[i].Width);
                int top = marks[i].Base - (int)Math.Round((double)bounds[i].Base * h / row[i].Height);
                if (left < 2 || top < 2 || left + w > cell.Width - 2 || top + h > cell.Height - 2)
                    throw new InvalidDataException($"{sheet} 범위 초과 {d}/{i}: {left},{top} {w}x{h}");
                cell.Blit(body, 0, 0, w, h, left, top);
                _drawings[indices[i]][d] = cell;
            }
        }
    }
}
