using DiabloAssetImporter.Imaging;
using static PixelOps;

// 대기가 한두 장뿐인 납골당 적의 대기와 무덤지기 걷기를 설치된 4배 그림에서 만들어 새 시트 하나에 담는다.
// 대기: 원화 한 장을 발은 고정한 채 부드럽게 휘어 숨과 흔들림을 넣는다. 서로 다른 원화를 섞지 않아 체격과 색이 변하지 않는다.
// 걷기: 같은 시트의 이웃한 두 장 사이에서만 중간 자세를 계산한다.
internal static class IdlePack
{
    const string Id = "monsters/ossuary_idle";
    const int Foot = 544;

    // 값은 키에 대한 비율. Lift 가슴 들림, Swell 가슴 부풂, Sway 좌우 흔들림, Nod 머리 끄덕임, Arm 늘어진 팔.
    record struct Breath(string Unit, string Action, int Frames, double Lift, double Swell, double Sway, double Nod, double Arm);

    static readonly Breath[] Units =
    [
        new("bone", "bone", 10, .013, .012, .016, .012, .012),
        new("guard", "guard", 10, .013, .010, .012, .012, .008),
        new("flesh", "flesh", 10, .012, .020, .024, .016, .020),
        new("gravedigger", "gravedigger", 10, .020, .026, .008, .010, .010),
    ];

    public static int Build(string assets, string output, string review)
    {
        var meta = new SpriteMeta { Format = SpriteMeta.CurrentFormat, Scale = 4 };
        var actions = new Dictionary<string, SpriteMetaAction>();
        var tiles = new List<(RgbaImage Image, int X, int Y, SpriteRect[] Rects, int Index)>();
        foreach (var unit in Units)
        {
            var sheet = new Sheet(assets, unit.Unit);
            var idle = sheet.Meta.Actions["idle"];
            Add(unit.Action, idle.Cell, unit.Frames, d =>
            {
                var still = sheet.Cell("idle", d, 1);
                return [.. Enumerable.Range(0, unit.Frames).AsParallel().AsOrdered().Select(f => Breathe(still, unit, f, d))];
            });
        }
        var grave = new Sheet(assets, "gravedigger");
        var walk = grave.Meta.Actions["walk"];
        Add("gravedigger_walk", walk.Cell, walk.Frames * 2, d =>
        {
            var poses = Enumerable.Range(1, walk.Frames).Select(f => grave.Cell("walk", d, f)).ToArray();
            var between = Enumerable.Range(0, poses.Length).AsParallel().AsOrdered()
                .Select(f => Tween.Middle(poses[f], poses[(f + 1) % poses.Length], $"걷기 {d}/{f * 2 + 2}")).ToArray();
            return [.. poses.Zip(between).SelectMany(p => new[] { p.First, p.Second })];
        });
        ArcherPack.Save(meta, actions, tiles, output, Id, 2);
        return ArcherPack.Review(output, review, only: Id);

        void Add(string name, Int2 cell, int frames, Func<int, RgbaImage[]> make)
        {
            var rects = new SpriteRect[8 * frames];
            actions[name] = new SpriteMetaAction { Cell = cell, Frames = frames, Directions = 8, Rects = rects };
            for (int d = 0; d <= 4; d++)
            {
                var poses = make(d);
                for (int f = 0; f < frames; f++)
                {
                    var b = poses[f].AlphaBounds() ?? throw new InvalidDataException($"빈 자세 {name}/{d}/{f}");
                    int x = b.X / 4 * 4, y = b.Y / 4 * 4, w = Up4(b.X + b.W - x), h = Up4(b.Y + b.H - y);
                    if (b.X < 4 || b.Y < 4 || x + w > cell.X - 4) throw new InvalidDataException($"등록 범위 초과 {name}/{d}/{f}");
                    var tile = poses[f].Crop(x, y, w, h);
                    tiles.Add((tile, x, y, rects, d * frames + f));
                    // 나머지 세 방향은 기존 팩처럼 발 축을 기준으로 뒤집는다.
                    if (d is > 0 and < 4)
                        tiles.Add((Resize(tile, w, h, true), cell.X - x - w, y, rects, (8 - d) * frames + f));
                }
            }
        }
    }

    static RgbaImage Breathe(RgbaImage still, Breath b, int frame, int dir)
    {
        var bounds = still.AlphaBounds()!.Value;
        double height = Foot - bounds.Y, axis = still.Width / 2.0;
        double phase = Math.Tau * frame / b.Frames;
        // 가슴이 먼저 들리고 머리와 팔이 조금 늦게 따라온다. 앞뒤를 볼 때는 좌우 흔들림이 더 잘 보여 조금 줄인다.
        double chest = Math.Sin(phase), head = Math.Sin(phase - .9), arm = Math.Sin(phase - 1.5), sway = Math.Sin(phase + .6);
        double lean = b.Sway * (dir is 0 or 4 ? .8 : 1);
        return Warp(still, (x, y) =>
        {
            double u = Math.Clamp((Foot - y) / height, 0, 1), v = (x - axis) / height;
            // 발과 정강이는 움직이지 않는다.
            double body = Smooth(.16, .58, u), top = Smooth(.70, .95, u);
            double ribs = Math.Exp(-Math.Pow((u - .64) / .15, 2));
            double limb = Smooth(.14, .30, Math.Abs(v)) * Smooth(.10, .34, u) * (1 - Smooth(.56, .76, u));
            double dx = lean * sway * body * (.45 + .55 * u) + b.Swell * chest * ribs * v * 2.2 + b.Arm * arm * limb + b.Nod * .5 * head * top;
            double dy = -b.Lift * chest * body + b.Nod * .6 * head * top - b.Arm * .35 * arm * limb;
            return (dx * height, dy * height);
        });
    }

    static double Smooth(double a, double b, double x)
    {
        x = Math.Clamp((x - a) / (b - a), 0, 1);
        return x * x * (3 - 2 * x);
    }

    // 완만한 변위라 목적지에서 빼는 것으로 충분하다. 알파를 곱한 3차 보간으로 결을 유지한다.
    internal static RgbaImage Warp(RgbaImage src, Func<double, double, (double X, double Y)> shift)
    {
        var dst = new RgbaImage(src.Width, src.Height);
        for (int y = 0; y < dst.Height; y++)
            for (int x = 0; x < dst.Width; x++)
            {
                var (dx, dy) = shift(x, y);
                Sample(src, x - dx, y - dy, dst.Pixels, (y * dst.Width + x) * 4);
            }
        return dst;
    }

    internal static void Sample(RgbaImage src, double sx, double sy, byte[] target, int o)
    {
        int ix = (int)Math.Floor(sx), iy = (int)Math.Floor(sy);
        if (ix < -1 || iy < -1 || ix > src.Width || iy > src.Height) return;
        Span<double> wx = stackalloc double[4], wy = stackalloc double[4];
        Cubic(sx - ix, wx); Cubic(sy - iy, wy);
        double a = 0, r = 0, g = 0, b = 0;
        for (int j = 0; j < 4; j++)
        {
            int py = iy + j - 1;
            if ((uint)py >= src.Height) continue;
            for (int i = 0; i < 4; i++)
            {
                int px = ix + i - 1;
                if ((uint)px >= src.Width) continue;
                int p = (py * src.Width + px) * 4;
                double w = wx[i] * wy[j] * src.Pixels[p + 3];
                a += w; r += src.Pixels[p] * w; g += src.Pixels[p + 1] * w; b += src.Pixels[p + 2] * w;
            }
        }
        if (a < 2) return;
        target[o] = Byte(r / a); target[o + 1] = Byte(g / a); target[o + 2] = Byte(b / a); target[o + 3] = Byte(a);
    }

    static byte Byte(double v) => (byte)Math.Clamp((int)Math.Round(v), 0, 255);

    static void Cubic(double t, Span<double> w)
    {
        double t2 = t * t, t3 = t2 * t;
        w[0] = -.5 * t3 + t2 - .5 * t; w[1] = 1.5 * t3 - 2.5 * t2 + 1; w[2] = -1.5 * t3 + 2 * t2 + .5 * t; w[3] = .5 * t3 - .5 * t2;
    }

    sealed class Sheet
    {
        public SpriteMeta Meta { get; }
        readonly RgbaImage[] _pages;

        public Sheet(string assets, string unit)
        {
            var path = Path.Combine(assets, "remaster/own/monsters", unit);
            Meta = SpriteMeta.Read(path + ".json");
            if (Meta.Scale != 4) throw new InvalidDataException("4배 원본이 필요합니다: " + unit);
            _pages = [.. Enumerable.Range(0, Meta.Pages.Count).Select(i => Png.Decode(File.ReadAllBytes(SpriteMeta.PageFile(path + ".png", i))))];
        }

        public RgbaImage Cell(string action, int dir, int frame)
        {
            var clip = Meta.Actions[action];
            var r = clip.Rect(dir, frame);
            var cell = new RgbaImage(clip.Cell.X, clip.Cell.Y);
            cell.Blit(_pages[r.Page], r.X, r.Y, r.W, r.H, r.Ox, r.Oy);
            return cell;
        }
    }
}
