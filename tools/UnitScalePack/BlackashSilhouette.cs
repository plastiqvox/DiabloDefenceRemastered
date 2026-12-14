using System.Numerics;
using DiabloAssetImporter.Imaging;
using static PixelOps;

// 원화에서 가늘고 반투명한 활 양끝이 사라졌다. 잘린 사각형 밖까지 논리 칸에서 먼저 그린다.
internal static class BlackashSilhouette
{
    public static void Pack(SpriteMeta meta, IReadOnlyList<RgbaImage> pages, string destination)
    {
        var tiles = new List<(RgbaImage Image, int X, int Y, SpriteRect[] Rects, int Index)>();
        var actions = new Dictionary<string, SpriteMetaAction>();
        foreach (var (action, clip) in meta.Actions)
        {
            if (clip.Directions != 8 || !Keys.TryGetValue(action, out var tracks) ||
                tracks.Length != 5 || tracks.Any(t => t.Length != clip.Frames))
                throw new InvalidDataException($"장비 키와 동작 규격 불일치 {action}");
            var rects = new SpriteRect[clip.Rects.Count];
            actions.Add(action, clip with { Rects = rects });
            for (int dir = 0; dir <= 4; dir++)
            for (int f = 0; f < clip.Frames; f++)
            {
                var r = clip.Rect(dir, f + 1);
                var image = pages[r.Page].Crop(r.X, r.Y, r.W, r.H);
                int x = r.Ox, y = r.Oy;
                var key = tracks[dir][f];
                var cell = new RgbaImage(clip.Cell.X, clip.Cell.Y);
                Draw(cell, key);
                ClearRemnants(image, r, action, dir, f, key);
                Composite(cell, image, x, y);
                var b = cell.AlphaBounds() ?? throw new InvalidDataException("빈 포즈");
                x = (b.X & ~3) - 4;
                y = (b.Y & ~3) - 4;
                int w = Up4(b.X + b.W) + 4 - x, h = Up4(b.Y + b.H) + 4 - y;
                if (x < 0 || y < 0 || x+w > cell.Width || y+h > cell.Height)
                    throw new InvalidDataException($"논리 칸 경계 초과 {action}/{dir}/{f}");
                image = cell.Crop(x, y, w, h);
                tiles.Add((image, x, y, rects, dir * clip.Frames + f));
                if (dir is 0 or 4) continue;
                var mirror = new RgbaImage(w, h);
                for (int j = 0; j < h; j++)
                for (int i = 0; i < w; i++)
                    Buffer.BlockCopy(image.Pixels, (j*w+i)*4, mirror.Pixels, (j*w+w-1-i)*4, 4);
                tiles.Add((mirror, clip.Cell.X - x - w, y, rects, (8-dir) * clip.Frames + f));
            }
        }

        // 높이순으로 패킹해 위아래 여백을 늘려도 기존 두 페이지에 담는다.
        var atlas = new Atlas();
        foreach (var t in tiles.OrderByDescending(t => t.Image.Height))
        {
            var a = atlas.Add(t.Image, t.X, t.Y);
            t.Rects[t.Index] = new SpriteRect(a[0], a[1], a[2], a[3], a[4], a[5], a[6]);
        }
        var packed = meta with { Actions = actions, Pages = atlas.Sizes().Select(s => new Int2(s[0], s[1])).ToArray() };
        if (packed.Pages.Count != pages.Count || packed.Validate().Count > 0)
            throw new InvalidDataException($"블랙애시 아틀라스 확인 필요 ({packed.Pages.Count}페이지)");
        var high = Enumerable.Range(0, pages.Count).Select(atlas.Final).ToArray();
        VerifyPackedFrames(packed.Downscale(2), high.Select(p => BoxDown(p, 2)).ToArray());
        foreach (int factor in new[] { 1, 4 })
        {
            var output = factor == 1 ? high : high.Select(p => BoxDown(p, factor)).ToArray();
            var info = factor == 1 ? packed : packed.Downscale(factor);
            VerifyPackedFrames(info, output);
            var dir = Directory.CreateDirectory(Path.Combine(destination, factor == 1 ? "remaster/own/bosses" : "bosses"));
            File.WriteAllBytes(Path.Combine(dir.FullName, "blackash.json"), AssetJson.Serialize(info));
            for (int i = 0; i < output.Length; i++)
                File.WriteAllBytes(Path.Combine(dir.FullName, SpriteMeta.PageFile("blackash.png", i)), Png.Encode(output[i]));
        }
    }

    // 단순 덮어쓰기는 손의 반투명 가장자리에서 그 뒤의 윤곽까지 지운다.
    internal static void Composite(RgbaImage dst, RgbaImage src, int x, int y)
    {
        for (int j = 0; j < src.Height; j++)
        for (int i = 0; i < src.Width; i++)
        {
            int s = (j * src.Width + i) * 4, d = ((y + j) * dst.Width + x + i) * 4;
            int front = src.Pixels[s + 3];
            if (front == 0) continue;
            int back = (dst.Pixels[d + 3] * (255 - front) + 127) / 255;
            for (int c = 0; c < 3; c++)
                dst.Pixels[d+c] = (byte)((src.Pixels[s+c]*front + dst.Pixels[d+c]*back)/(front+back));
            dst.Pixels[d+3] = (byte)(front+back);
        }
    }

    // 팔 좌표와 같은 2배 검수 화면상의 중심, 기울기 벡터, 휨, 시위의 화면상 당김.
    private readonly record struct Pose(int X, int Y, int Dx, int Dy, int Bend, int Pull = 0);

    // 손과 몸 바깥에 따로 남은 이전 윤곽 조각만 걷어낸다. 좌표는 Pose와 동일하다.
    private static void ClearRemnants(RgbaImage image, SpriteRect rect, string action, int dir, int f, Pose p)
    {
        if (action == "die") return;
        for (int j = 0; j < image.Height; j++)
        for (int i = 0; i < image.Width; i++)
        {
            if (image.A(i,j) == 0) continue;
            float x = (rect.Ox + i - 160) * .5f, y = (rect.Oy + j - 216) * .5f;
            float dy = y - p.Y;
            bool remove = (action, dir) switch
            {
                ("attack", 0) when f <= 8 || f == 15 => dy < -7 && x < p.X+5,
                ("attack", 1) => dy < -7 && x < p.X + Math.Min(12, (-dy-6)*.45f)
                    || dy > 7 && y < 99 && x < Math.Min(71, p.X + dy),
                ("attack", 2) => dy < -7 && x < p.X+7 || dy > 7 && y < 91 && x < Math.Min(54,p.X+dy*.62f),
                ("attack", 3) => dy < -7 && x < Math.Min(52,p.X+5) || dy > 7 && y < 87 && x < 54,
                ("walk", 0 or 4) => dy < -7 && x < (y < 60 ? 62 : 54),
                ("walk", _) => y > 35 && dy < -7 && x < p.X-5,
                ("idle", 0) => dy < -7 && x < 56,
                ("idle", 2) => y > 38 && dy < -7 && x < 56,
                ("idle", 1 or 3) => dy < -7 && x < Math.Min(57,p.X+1),
                ("idle", 4) => dy < -7 && x > 101,
                ("special", 0) when f is >= 9 and <= 14 => y > 30 && y < 115 && x < 51 || y > 53 && y < 110 && x < 65,
                ("special", 0) => dy < -7 && x < 54 && (f != 15 || y > 42),
                ("special", 1) when f >= 6 => y > 56 && y < 106 && x < 67 || y > 42 && x < 42 && f is 7 or 8,
                ("special", 1 or 4) => dy < -7 && x < p.X,
                ("special", 2 or 3) => dy < -7 && y > 59 && x < 60,
                _ => false
            };
            if (remove) image.Set(i, j, 0, 0, 0, 0);
        }
    }

    private static void Draw(RgbaImage cell, Pose p)
    {
        Vector2 center = new(160 + 2*p.X, 216 + 2*p.Y);
        Vector2 axis = new(2*p.Dx, -2*p.Dy);
        var normal = Vector2.Normalize(new(-axis.Y, axis.X));
        float length = axis.Length();
        Vector2 tangent = axis / length;
        int radius = (int)MathF.Ceiling(length + 2*Math.Max(Math.Abs(p.Bend), Math.Abs(p.Pull))) + 6;
        for (int y = (int)center.Y - radius; y <= center.Y + radius; y++)
        for (int x = (int)center.X - radius; x <= center.X + radius; x++)
        {
            var delta = new Vector2(x+.5f, y+.5f) - center;
            float t = Vector2.Dot(delta, tangent) / length, u = Math.Abs(t);
            if (u > 1) continue;
            float across = Vector2.Dot(delta, normal);
            float side = across - 2*p.Bend*u*u;
            float width = 3.65f - 2.25f*u*u;
            bool band = u is > .14f and < .21f or > .84f and < .90f;
            if (band) width += .65f;
            float coverage = Math.Clamp(width + .5f - Math.Abs(side), 0, 1);
            if (coverage > 0)
            {
                float line = side / width;
                float shine = MathF.Exp(-6*(line+.4f)*(line+.4f));
                float grain = 12*MathF.Sin(64*t+side) + 6*MathF.Cos(131*t);
                float light = (band ? 130 : 91) + 73*shine - 47*line*line + grain + 12*t;
                cell.Set(x, y, (byte)light, (byte)(light*.69f), (byte)(light*.43f), (byte)(coverage*255));
            }
            else
            {
                float distance = Math.Abs(across - 2*(p.Bend+p.Pull*(1-u)));
                if (distance < 1.4f)
                    cell.Set(x, y, 187, 156, 120, (byte)(88*(1.4f-distance)));
            }
        }
    }

    private static readonly Dictionary<string, Pose[][]> Keys = new()
    {
        ["attack"] =
        [
            [
                new(53,84,1,43,9), new(53,85,0,43,9), new(53,84,0,43,9), new(51,84,-1,43,9),
                new(48,84,2,43,9), new(48,84,2,43,9), new(47,81,4,43,8), new(47,76,4,43,7),
                new(54,66,0,43,6), new(62,57,0,43,4), new(67,55,-4,43,2), new(89,54,-4,43,-3),
                new(99,63,-4,43,-6), new(100,70,-4,43,-7), new(102,75,-4,43,-8), new(54,83,-2,43,9),
            ],
            [
                new(53,83,-16,38,11), new(56,81,-16,38,11), new(54,80,-16,38,11), new(54,78,-14,39,11),
                new(52,77,-11,41,11), new(52,72,-8,42,12), new(47,65,-8,42,13,6), new(46,61,-4,41,14,10),
                new(46,59,-3,41,15,12), new(46,60,-3,41,15,12), new(46,60,-3,41,15,12), new(47,59,-3,41,13),
                new(46,62,-3,41,12), new(49,69,-4,41,12), new(52,74,-8,41,11), new(58,79,-15,39,11),
            ],
            [
                new(61,74,-28,34,11), new(54,65,-25,36,11), new(51,60,-22,38,11), new(43,53,-18,40,11),
                new(40,47,-15,41,11), new(42,47,-13,42,11,6), new(37,44,-7,42,12,13), new(37,42,-4,42,13,21),
                new(34,42,-3,41,14,30), new(33,43,-2,41,15,32), new(32,43,-1,41,15,33), new(28,43,-3,43,11),
                new(29,49,-7,44,11), new(41,54,-15,40,11), new(48,64,-20,39,11), new(59,75,-27,35,11),
            ],
            [
                new(61,82,-20,39,11), new(58,81,-19,39,11), new(57,80,-18,39,11), new(52,74,-17,40,11),
                new(44,65,-15,40,11), new(44,59,-13,41,11,4), new(42,54,-11,41,11,12), new(41,49,-9,41,11,19),
                new(40,45,-8,41,11,25), new(41,39,-6,41,11,29), new(37,39,-6,41,11,30), new(39,39,-8,42,9),
                new(36,37,-10,42,9), new(41,50,-13,42,9), new(47,64,-15,40,10), new(53,76,-19,39,11),
            ],
            [
                new(109,37,3,43,-8), new(106,35,3,43,-8), new(108,35,3,43,-8), new(109,31,3,43,-8),
                new(106,32,3,43,-8), new(106,31,3,43,-8), new(107,29,3,43,-8), new(107,29,3,43,-8),
                new(104,30,3,43,-8), new(105,25,3,43,-8), new(99,41,2,43,-6), new(89,39,1,43,-4),
                new(86,37,2,43,-5), new(92,40,3,43,-6), new(97,44,4,43,-7), new(98,50,4,43,-8),
            ],
        ],
        ["walk"] =
        [
            [
                new(54,94,0,47,12), new(54,94,0,47,12), new(54,93,0,47,12), new(54,92,0,47,12),
                new(54,92,0,47,12), new(54,93,0,47,12), new(54,94,0,47,12), new(54,95,0,47,12),
            ],
            [
                new(61,91,-19,39,10), new(61,91,-19,39,10), new(61,91,-19,39,10), new(61,90,-19,39,10),
                new(61,90,-19,39,10), new(61,91,-19,39,10), new(61,92,-19,39,10), new(61,92,-19,39,10),
            ],
            [
                new(74,92,-37,33,9), new(74,92,-37,33,9), new(74,88,-37,33,9), new(75,85,-37,33,9),
                new(75,86,-37,33,9), new(75,88,-37,33,9), new(75,91,-37,33,9), new(75,94,-37,33,9),
            ],
            [
                new(63,90,-25,38,10), new(63,90,-25,38,10), new(63,90,-25,38,10), new(63,90,-25,38,10),
                new(63,90,-25,38,10), new(63,90,-25,38,10), new(63,90,-25,38,10), new(63,90,-25,38,10),
            ],
            [
                new(53,94,-10,43,11), new(53,94,-10,43,11), new(53,94,-10,43,11), new(53,94,-10,43,11),
                new(53,94,-10,43,11), new(53,94,-10,43,11), new(53,94,-10,43,11), new(53,94,-10,43,11),
            ],
        ],
        ["idle"] =
        [
            [
                new(55,85,-7,43,10), new(55,86,-7,43,10), new(55,84,-7,43,10), new(55,84,-7,43,10),
                new(55,81,-7,43,10), new(55,81,-7,43,10), new(55,82,-7,43,10), new(55,83,-7,43,10),
                new(55,84,-7,43,10),
            ],
            [
                new(56,87,-24,37,11), new(56,88,-24,37,11), new(56,89,-24,37,11), new(56,90,-24,37,11),
                new(55,90,-24,37,11), new(55,88,-24,37,11), new(54,86,-24,37,11), new(53,85,-24,37,11),
                new(54,84,-24,37,11),
            ],
            [
                new(57,73,-26,36,11), new(58,75,-26,36,11), new(59,76,-26,36,11), new(61,78,-26,36,11),
                new(61,79,-26,36,11), new(59,75,-26,36,11), new(57,71,-26,36,11), new(56,70,-26,36,11),
                new(56,69,-26,36,11),
            ],
            [
                new(60,71,-13,43,11), new(60,71,-13,43,11), new(60,69,-13,43,11), new(60,72,-13,43,11),
                new(60,72,-13,43,11), new(60,74,-13,43,11), new(60,73,-13,43,11), new(60,73,-13,43,11),
                new(60,73,-13,43,11),
            ],
            [
                new(108,57,7,43,-6), new(107,61,7,43,-6), new(106,68,7,43,-6), new(106,66,7,43,-6),
                new(108,66,7,43,-6), new(108,63,7,43,-6), new(107,60,7,43,-6), new(109,59,7,43,-6),
                new(110,59,7,43,-6),
            ],
        ],
        ["special"] =
        [
            [
                new(54,88,-12,43,11), new(54,88,-12,43,11), new(54,88,-12,43,11), new(54,88,-12,43,11),
                new(53,87,-12,43,11), new(54,86,-12,43,11), new(55,85,-12,43,11), new(56,84,-12,43,11),
                new(56,84,-12,43,11), new(58,41,-19,43,11), new(59,29,-19,43,11), new(60,30,-19,43,11),
                new(61,30,-19,43,11), new(61,33,-19,43,11), new(59,42,-19,43,11), new(56,82,-12,43,11),
            ],
            [
                new(56,91,-19,39,10), new(55,89,-19,39,10), new(56,90,-19,39,10), new(54,84,-19,39,10),
                new(54,82,-19,39,10), new(53,79,-19,39,10), new(51,44,-23,39,10), new(49,37,-23,39,10),
                new(46,37,-23,39,10), new(44,27,-23,39,10), new(41,26,-23,39,10), new(44,33,-23,39,10),
                new(41,37,-23,39,10), new(42,36,-23,39,10), new(37,40,-23,39,10), new(38,42,-23,39,10),
            ],
            [
                new(69,98,-27,38,9), new(69,98,-27,38,9), new(69,99,-27,38,9), new(69,99,-27,38,9),
                new(69,98,-27,38,9), new(69,98,-27,38,9), new(69,98,-27,38,9), new(69,98,-27,38,9),
                new(69,97,-27,38,9), new(69,97,-27,38,9), new(69,97,-27,38,9), new(69,97,-27,38,9),
                new(69,97,-27,38,9), new(69,97,-27,38,9), new(69,97,-27,38,9), new(69,97,-27,38,9),
            ],
            [
                new(69,99,-25,38,10), new(68,99,-25,38,10), new(67,99,-25,38,10), new(67,99,-25,38,10),
                new(67,99,-25,38,10), new(66,99,-25,38,10), new(65,99,-25,38,10), new(65,99,-25,38,10),
                new(65,99,-25,38,10), new(65,99,-25,38,10), new(65,99,-25,38,10), new(65,99,-25,38,10),
                new(67,99,-25,38,10), new(67,99,-25,38,10), new(67,99,-25,38,10), new(69,99,-25,38,10),
            ],
            [
                new(51,83,-16,41,10), new(51,83,-16,41,10), new(51,83,-16,41,10), new(51,83,-16,41,10),
                new(51,83,-16,41,10), new(51,83,-16,41,10), new(51,83,-16,41,10), new(51,83,-16,41,10),
                new(51,83,-16,41,10), new(51,83,-16,41,10), new(51,83,-16,41,10), new(51,83,-16,41,10),
                new(51,83,-16,41,10), new(51,83,-16,41,10), new(51,83,-16,41,10), new(51,83,-16,41,10),
            ],
        ],
        ["die"] =
        [
            [
                new(56,94,-9,43,10), new(52,92,-10,43,10), new(45,101,-12,42,10), new(42,111,-14,41,10),
                new(39,122,-17,39,10), new(31,134,-22,35,10), new(25,145,-27,28,10), new(20,153,-34,13,10),
                new(15,157,-37,4,9), new(15,157,-37,4,9), new(15,157,-37,4,9), new(15,157,-37,4,9),
                new(15,157,-37,4,9), new(15,157,-37,4,9), new(15,157,-37,4,9), new(15,157,-37,4,9),
            ],
            [
                new(54,91,-19,39,10), new(53,102,-21,38,10), new(42,112,-21,38,10), new(34,116,-18,39,10),
                new(29,114,-14,41,10), new(25,115,-13,41,10), new(21,121,-12,42,10), new(15,128,-16,37,10),
                new(11,138,-21,30,10), new(9,145,-28,22,10), new(6,150,-32,14,10), new(5,151,-36,8,10),
                new(5,151,-36,8,10), new(5,151,-36,8,10), new(5,151,-36,8,10), new(5,151,-36,8,10),
            ],
            [
                new(61,78,-25,37,11), new(63,86,-28,35,10), new(62,91,-31,31,10), new(61,98,-32,29,10),
                new(60,93,-34,24,10), new(58,101,-36,21,10), new(56,110,-37,16,10), new(54,122,-38,9,10),
                new(52,127,-38,7,10), new(50,133,-38,4,10), new(47,140,-38,2,10), new(44,141,-38,1,10),
                new(44,141,-38,1,10), new(44,141,-38,1,10), new(44,141,-38,1,10), new(44,141,-38,1,10),
            ],
            [
                new(69,69,-24,38,10), new(72,67,-25,37,10), new(70,84,-27,34,10), new(60,91,-29,32,10),
                new(62,88,-31,28,10), new(63,107,-33,25,10), new(59,113,-34,21,10), new(57,116,-36,13,10),
                new(54,121,-38,9,10), new(51,123,-38,5,10), new(48,126,-38,3,10), new(48,126,-38,2,10),
                new(48,126,-38,2,10), new(48,126,-38,2,10), new(48,126,-38,2,10), new(48,126,-38,2,10),
            ],
            [
                new(103,65,1,43,-8), new(102,73,2,43,-8), new(112,89,2,43,-8), new(116,96,3,43,-8),
                new(121,111,5,43,-8), new(119,113,9,41,-8), new(122,122,14,38,-9), new(119,139,25,29,-9),
                new(118,140,31,21,-9), new(121,136,35,13,-9), new(124,131,37,8,-9), new(126,130,38,3,-9),
                new(126,130,38,3,-9), new(126,130,38,3,-9), new(126,130,38,3,-9), new(126,130,38,3,-9),
            ],
        ],
    };
}
