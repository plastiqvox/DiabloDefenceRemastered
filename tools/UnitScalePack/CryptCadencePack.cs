using DiabloAssetImporter.Imaging;
using static PixelOps;

// dd337c0의 원본 팩과 별도 원화를 입력으로만 사용한다. 실행 중에는 완성된 아틀라스만 읽는다.
internal static class CryptCadencePack
{
    public static int Build(string work, string output)
    {
        var source = Path.Combine(work, "before");
        Directory.CreateDirectory(Path.Combine(output, "bosses"));
        Register(source, output, "archer");
        Register(source, output, "captain");
        PackRush(source, work, output);
        PackSlam(source, work, output);
        foreach (var unit in new[] { "bone", "guard", "flesh", "mourning_bride", "blackash", "skeleton_king" })
            PackUnit(source, work, output, unit);
        return 0;
    }

    // 공통 발 축 기준으로 양쪽 방향의 오차만 상쇄한다. 대장의 실제 내딛기와 칼의 중심 이동은 남긴다.
    static void Register(string source, string output, string id)
    {
        var path = Path.Combine("monsters", id + ".json");
        var meta = SpriteMeta.Read(Path.Combine(source, "remaster/own", path));
        var actions = meta.Actions.ToDictionary();
        if (id == "archer")
        {
            Shift("idle", 2, [-4, 0, 3, 5, -5, 0, 3, 4, -5]);
            Shift("idle", 3, [-3, 1, 5, 11, -5, -1, 5, 11, -4], [0, 0, 0, 0, 1, 2, 2, 2, 4]);
        }
        else
        {
            Shift("walk", 2, [-1, -2, 1, 4, 0, 2, 3, 5]);
            Shift("attack", 3, [-8, -4, -1, 2, -8, -4, -1, 2, -8, -4, -1, 1]);
        }
        foreach (int scale in new[] { 4, 1 })
        {
            var dest = Path.Combine(output, scale == 4 ? "remaster/own" : "", path);
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            var result = (meta with { Actions = actions }).Downscale(4 / scale);
            if (result.Validate().Count != 0) throw new InvalidDataException(path);
            File.WriteAllBytes(dest, AssetJson.Serialize(result));
        }

        void Shift(string key, int dir, int[] dx, int[]? dy = null)
        {
            var clip = actions[key];
            var rects = clip.Rects.ToArray();
            if (clip.Frames != dx.Length) throw new InvalidDataException(key);
            foreach (int sign in new[] { 1, -1 })
            for (int i = 0; i < clip.Frames; ++i)
            {
                ref var r = ref rects[(sign == 1 ? dir : 8 - dir) * clip.Frames + i];
                r = r with { Ox = r.Ox + sign * 4 * dx[i], Oy = r.Oy + 4 * (dy?[i] ?? 0) };
            }
            actions[key] = clip with { Rects = rects };
        }
    }

    static RgbaImage Load(string root, string file) => Png.Decode(File.ReadAllBytes(Path.Combine(root, file + ".png")));

    static void PackRush(string source, string work, string output)
    {
        const string name = "bosses/rotfeast_actions";
        var old = Load(source, name);
        var poses = PaintedSheet.Split(Path.Combine(work, "rush.png"), 8, rows: 5);
        // 빈 머리 위 48픽셀만 덜어 21자세 × 8방향을 기존 4032² 페이지에 넣는다.
        var sheet = new RgbaImage(4032, 4032);
        for (int dir = 0; dir < 8; ++dir)
        for (int pose = 0; pose < 21; ++pose)
        {
            int slot = pose * 8 + dir, x = slot % 12 * 336, y = slot / 12 * 288;
            if (pose < 13)
            {
                int from = pose < 12 ? dir * 12 + pose : 96 + dir;
                sheet.Blit(old, from % 12 * 336, from / 12 * 336 + 48, 336, 288, x, y);
                continue;
            }
            int d = Math.Min(dir, 8 - dir), i = pose - 13;
            var ink = poses[d * 8 + i];
            // 접지 → 하중 → 다리 교차 → 도약. 두 번째 보폭은 반대발이다.
            ReadOnlySpan<int> ground = [259, 258, 253, 249, 259, 258, 253, 249];
            double scale = d switch { 0 or 4 => 1.12, 1 => 1.15, _ => 1.14 };
            int w = (int)Math.Round(ink.Image.Width * scale), h = (int)Math.Round(ink.Image.Height * scale);
            int left = 168 - (int)Math.Round(ink.Hip * scale);
            if (dir > 4) left = 336 - left - w;
            if (left <= 0 || left + w >= 336 || ground[i] <= h) throw new InvalidDataException(name);
            var body = Resize(ink.Image, w, h, dir > 4);
            Tone(body, d >= 3 ? .91 : .95);
            sheet.Blit(body, 0, 0, w, h, x + left, y + ground[i] - h);
        }
        File.WriteAllBytes(Path.Combine(output, name + ".png"), Png.Encode(sheet));
    }

    static void Tone(RgbaImage image, double gain)
    {
        for (int i = 0; i < image.Pixels.Length; ++i)
            if (i % 4 != 3) image.Pixels[i] = (byte)Math.Round(image.Pixels[i] * gain);
    }

    static void PackSlam(string source, string work, string output)
    {
        const string name = "bosses/arken_slam";
        var old = Load(source, name);
        var extra = PaintedSheet.Split(Path.Combine(work, "slam.png"), 3, rows: 5);
        var atlas = new RgbaImage(288 * 8, 416 * 8);
        Parallel.For(0, 5, dir =>
        {
            var frames = Enumerable.Range(0, 5).Select(i => old.Crop(i * 288, dir * 416, 288, 416)).ToArray();
            RgbaImage Insert(int j)
            {
                var ink = extra[dir * 3 + j];
                int width = (int)Math.Round(ink.Image.Width * 1.09);
                int height = (int)Math.Round(ink.Image.Height * 1.16);
                int x = 144 - width / 2;
                var tile = Resize(ink.Image, width, height, false);
                Tone(tile, .93);
                var frame = new RgbaImage(288, 416);
                frame.Blit(tile, 0, 0, width, height, x, 388 - height);
                return frame;
            }
            RgbaImage[] poses = [frames[0], frames[1], frames[2], Insert(0),
                Insert(1), frames[3], Insert(2), frames[4]];
            for (int i = 0; i < poses.Length; i++)
            {
                var cell = poses[i];
                atlas.Blit(cell, 0, 0, 288, 416, i * 288, dir * 416);
                if (dir is > 0 and < 4)
                    atlas.Blit(Resize(cell, 288, 416, true), 0, 0, 288, 416, i * 288, (8 - dir) * 416);
            }
        });
        File.WriteAllBytes(Path.Combine(output, name + ".png"), Png.Encode(atlas));
    }
    static void PackUnit(string source, string work, string output, string unit)
    {
        string id = (unit is "blackash" or "skeleton_king" ? "bosses/" : "monsters/") + unit;
        var origin = Path.Combine(source, "remaster/own", id);
        var meta = SpriteMeta.Read(origin + ".json");
        var pages = Enumerable.Range(0, meta.Pages.Count)
            .Select(i => Png.Decode(File.ReadAllBytes(SpriteMeta.PageFile(origin + ".png", i)))).ToArray();
        var actions = new Dictionary<string, SpriteMetaAction>();
        var tiles = new List<(RgbaImage, int, int, SpriteRect[], int)>();
        var fall = unit == "skeleton_king" ? PaintedSheet.Split(Path.Combine(work, "fall-king.png"), 6, rows: 5) : null;

        foreach (var (key, clip) in meta.Actions)
        {
            // 정수는 기존 원화 번호. 팔을 휘두르는 정점은 팔과 무기를 별도로 회전한다.
            double[]? timeline = (unit, key) switch
            {
                ("bone" or "guard", "attack") => [0, 1, 1.5, 2, 3, 3.5, 4, 4.5, 5, 6, 6.5, 7],
                ("flesh", "attack") => [0, .5, 1, 1.5, 2, 3, 3.5, 4, 4.5, 5, 5.5, 6, 6.5, 7],
                ("bone" or "guard" or "flesh", "die") => [0, .5, 1, 1.5, 2, 2.33, 2.67, 3, 3.5, 4],
                ("flesh", "walk") => [0, .5, 1, 2, 2.5, 3, 4, 4.5, 5, 5.5, 6, 7, 7.5, 8, 9, 9.5],
                ("mourning_bride", "hover") => [0, .5, 1, 1.5, 2, 2.5, 3, 3.5, 4, 4.5, 5, 5.5],
                ("mourning_bride", "die") => [0, .5, 1, 1.33, 1.67, 2, 2.5, 3],
                ("blackash", "walk") => [0, .5, 1, 2, 2.5, 3, 4, 4.5, 5, 6, 6.5, 7],
                ("skeleton_king", "die") => [-1, 0, 1, -2, -3, 2, -4, -5, 3, -6],
                _ => null
            };
            var cell = clip.Cell;
            int count = timeline?.Length ?? clip.Frames;
            var rects = new SpriteRect[count * 8];
            actions[key] = clip with { Frames = count, Rects = rects };
            if (timeline == null)
            {
                // 다른 클립은 원본의 잘라낸 부분과 위치를 그대로 옮긴다.
                for (int j = 0; j < rects.Length; j++)
                {
                    var r = clip.Rects[j];
                    tiles.Add((pages[r.Page].Crop(r.X, r.Y, r.W, r.H), r.Ox, r.Oy, rects, j));
                }
                continue;
            }
            if ((int)timeline.Max() + 1 != clip.Frames)
                throw new InvalidDataException($"{id}/{key} 입력 프레임 수");
            var sourceCells = Enumerable.Range(0, 5 * clip.Frames).Select(j =>
            {
                var r = clip.Rects[j];
                var image = new RgbaImage(cell.X, cell.Y);
                image.Blit(pages[r.Page], r.X, r.Y, r.W, r.H, r.Ox, r.Oy);
                return image;
            }).ToArray();
            var result = new RgbaImage[count * 5];
            Parallel.For(0, result.Length, new ParallelOptions { MaxDegreeOfParallelism = 8 }, j =>
            {
                int d = j / count;
                double t = timeline[j % count];
                // 정면에서는 기존 세 번째 자세에 이미 왕홀이 바닥에 닿아 있다.
                if (fall != null && d == 0 && j % count is 5 or 6) t = j % count == 5 ? -4 : 2;
                int index = (int)t;
                RgbaImage At(int i) => sourceCells[d * clip.Frames + i % clip.Frames];
                result[j] = t switch
                {
                    < 0 => King(fall!, d, -index - 1),
                    3.5 when key == "attack" => Swing(At(3), unit, d),
                    _ when index == t => At(index),
                    _ => Between(At(index), At(index + 1), t - index, key == "die")
                };
            });
            for (int j = 0; j < result.Length; ++j)
            {
                var image = result[j];
                var (l, top, w, h) = image.AlphaBounds() ?? throw new InvalidDataException("빈 자세");
                int x = (l & ~3) - 4, y = (top & ~3) - 4;
                int width = Up4(l + w) + 4 - x, height = Up4(top + h) + 4 - y;
                if (x < 0 || y < 0 || x + width > cell.X || y + height > cell.Y)
                    throw new InvalidDataException($"칸 경계 {id}/{key}/{j}");
                var tile = image.Crop(x, y, width, height);
                tiles.Add((tile, x, y, rects, j));
                int d = j / count;
                if (d is > 0 and < 4)
                    tiles.Add((Resize(tile, width, height, true), cell.X - x - width, y, rects, (8 - d) * count + j % count));
            }
        }
        int expected = unit switch { "bone" or "guard" or "flesh" => 2, _ => meta.Pages.Count };
        ArcherPack.Save(meta, actions, tiles, output, id, expected);
    }

    static RgbaImage King(PaintedSheet.Ink[] poses, int d, int i)
    {
        var ink = poses[d * 6 + i];
        // 각 방향의 서 있는 왕 한 명을 기준으로 고정한다. 쓰러질수록 왕홀과 망토의 무게가 앞에 실린다.
        ReadOnlySpan<double> scales = [2.46, 2.55, 2.55, 2.58, 2.40];
        double scale = scales[d];
        int w = Up4((int)Math.Round(ink.Image.Width * scale));
        int h = Up4((int)Math.Round(ink.Image.Height * scale));
        int x = 512 - Round4((int)Math.Round(ink.Hip * scale));
        var tile = Resize(ink.Image, w, h, false);
        Tone(tile, d == 4 ? .75 : .80);
        var cell = new RgbaImage(1024, 1024);
        cell.Blit(tile, 0, 0, w, h, x, 928 - h);
        return cell;
    }

    // 손과 도끼는 한 덩어리로 회전한다. 두 키 사이에서 무기가 얼굴을 통과해 사라지지 않게 한다.
    // 416×384 참조 칸의 어깨와 팔 분리선. 도끼가 뒤통수에 닿는 자세는 손목에서 선을 꺾는다.
    static RgbaImage Swing(RgbaImage pose, string id, int d)
    {
        (int x, int y, int angle, int[] edge) = (id, d) switch
        {
            ("bone", 0) => (171, 127, 47, new int[] {0,0, 201,0, 201,80, 166,90, 172,147, 0,147 }),
            ("bone", 1) => (237, 118, -60, [228,0, 416,0, 416,149, 239,149]),
            ("bone", 2) => (234, 123, -97, [211,0, 416,0, 416,141, 237,141, 232,106, 212,94]),
            ("bone", 3) => (204, 104, -58, [199,0, 416,0, 416,114, 203,111]),
            ("bone", 4) => (231, 130, -56, [201,0, 416,0, 416,154, 231,154, 229,111, 202,103]),
            ("guard", 0) => (137, 132, 54, [0,0, 143,0, 143,94, 138,117, 140,151, 0,151]),
            ("guard", 1) => (265, 111, -52, [259,0, 416,0, 416,147, 265,147]),
            ("guard", 2) => (269, 125, -88, [263,0, 416,0, 416,142, 268,142]),
            ("guard", 3) => (281, 130, -57, [248,0, 416,0, 416,144, 284,144, 280,114, 250,106]),
            ("guard", 4) => (158, 123, 49, [0,0, 174,0, 174,99, 158,116, 163,145, 0,145]),
            (_, 0) => (166, 130, -46, [0,0, 183,0, 172,109, 168,156, 0,165]),
            (_, 1) => (213, 108, -53, [194,0, 416,0, 416,148, 232,148, 207,103]),
            (_, 2) => (192, 112, -75, [177,0, 416,0, 416,163, 226,163, 183,113]),
            (_, 3) => (212, 142, -51, [185,0, 416,0, 416,189, 244,189, 215,150, 188,137]),
            _ => (219, 110, 34, [195,0, 416,0, 416,150, 228,150, 207,102])
        };
        int px = 112 + x, py = 196 + y;
        var arm = new RgbaImage(pose.Width, pose.Height);
        var rest = new RgbaImage(pose.Width, pose.Height);
        rest.Blit(pose, 0, 0, pose.Width, pose.Height, 0, 0);
        for (int j = 0; j < 384; j++)
        for (int i = 0; i < 416; i++)
        {
            int k = ((196 + j) * pose.Width + 112 + i) * 4;
            if (pose.Pixels[k + 3] == 0) continue;
            bool inside = false;
            for (int n = 0, m = edge.Length - 2; n < edge.Length; m = n, n += 2)
            {
                int top = edge[n + 1], bottom = edge[m + 1];
                if ((top > j) != (bottom > j) && i < edge[n] + (edge[m] - edge[n]) * (j - top) / (bottom - top))
                    inside = !inside;
            }
            if (!inside) continue;
            Buffer.BlockCopy(pose.Pixels, k, arm.Pixels, k, 4);
            if ((x - i) * (x - i) + (y - j) * (y - j) > 12 * 12)
                Array.Clear(rest.Pixels, k, 4);
        }
        var (sin, cos) = Math.SinCos(angle * Math.PI / 180);
        var turn = IdlePack.Warp(arm, (i, j) =>
            ((i - px) * (1 - cos) - (j - py) * sin, (j - py) * (1 - cos) + (i - px) * sin));
        rest.DrawOver(turn, 0, 0);
        return rest;
    }

    // 4배 원화에서 관절 주변의 공통 움직임을 구한다. 두 발이 교차하거나 천이 겹치면 가까운 자세의
    // 표면만 사용한다. 반투명한 두 번째 팔다리가 생기지 않도록 색과 윤곽을 섞지 않는다.
    internal static RgbaImage Between(RgbaImage first, RgbaImage last, double t = .5, bool fall = false,
        Func<int, int, double, double, (double X, double Y)>? adjust = null)
    {
        if (t > .5) return Between(last, first, 1 - t, fall, adjust);
        var a = first.AlphaBounds()!.Value;
        var b = last.AlphaBounds()!.Value;
        int x = Math.Max(0, Math.Min(a.X, b.X) - 24) & ~7, y = Math.Max(0, Math.Min(a.Y, b.Y) - 24) & ~7;
        int w = Math.Min(first.Width, (Math.Max(a.X + a.W, b.X + b.W) + 31) & ~7) - x;
        int h = Math.Min(first.Height, (Math.Max(a.Y + a.H, b.Y + b.H) + 31) & ~7) - y;
        var origin = first.Crop(x, y, w, h);
        var goal = last.Crop(x, y, w, h);
        var (u, v) = Tween.Track(BoxDown(origin, 2), BoxDown(goal, 2));
        int nx = w / 4, ny = h / 4;
        // 하나의 관절이 차지하는 영역에서 얻은 이동량으로 국소 회전을 구한다.
        int r = fall ? 5 : 3;
        var joints = new (double X, double Y, double Turn)[nx * ny];
        for (int j = 0; j < ny; j++)
        for (int i = 0; i < nx; i++)
        {
            double dx = 0, dy = 0, weight = 0, spin = 0, inertia = 0;
            for (int q = Math.Max(0, j - r); q <= Math.Min(ny - 1, j + r); ++q)
            for (int p = Math.Max(0, i - r); p <= Math.Min(nx - 1, i + r); ++p)
            {
                int at = q * nx + p;
                double cx = p - i, cy = q - j, rr = cx * cx + cy * cy;
                double wt = 1 / (1 + rr / (r * r * .5));
                dx += wt * u[at]; dy += wt * v[at]; weight += wt;
                spin += wt * (cx * v[at] - cy * u[at]); inertia += wt * rr;
            }
            double k = 8 * t / weight;
            joints[j * nx + i] = (dx * k, dy * k, Math.Clamp(spin / inertia * 2 * t, -.5, .5));
        }
        var result = new RgbaImage(first.Width, first.Height);
        for (int j = 0; j < h; j++)
        for (int i = 0; i < w; i++)
        {
            double gx = (i - 1.5) / 4, gy = (j - 1.5) / 4;
            int ix = Math.Clamp((int)gx, 0, nx - 2), iy = Math.Clamp((int)gy, 0, ny - 2);
            double dx = 0, dy = 0;
            for (int q = iy; q <= iy + 1; q++)
            for (int p = ix; p <= ix + 1; p++)
            {
                var bone = joints[q * nx + p];
                double wx = gx - p, wy = gy - q;
                double wt = (1 - Math.Abs(wx)) * (1 - Math.Abs(wy));
                dx += wt * (bone.X - 4 * bone.Turn * wy);
                dy += wt * (bone.Y + 4 * bone.Turn * wx);
            }
            // 발이 땅에 닿은 자세 사이에서 발끝이 바닥으로 밀려들지 않도록 한다.
            int floor = a.Y + a.H;
            if (Math.Abs(floor - b.Y - b.H) <= 5)
                dy *= Math.Clamp((floor - j - y) / 24.0, 0, 1);
            if (adjust != null) (dx, dy) = adjust(x + i, y + j, dx, dy);
            IdlePack.Sample(origin, i - dx, j - dy, result.Pixels, ((y + j) * first.Width + x + i) * 4);
        }
        return result;
    }
}
