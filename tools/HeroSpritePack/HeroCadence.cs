using System.Numerics;
using DiabloAssetImporter.Imaging;
using static PixelOps;

internal static class HeroCadence
{
    public static void Build(string project, string work)
    {
        foreach (var stem in new[] { "staff_mobility", StaffSpec.Stem })
        {
            var src = Path.Combine(project, "OwnAssets/remaster/own/heroes");
            var meta = SpriteMeta.Read(Path.Combine(src, stem + ".json"));
            var pages = Enumerable.Range(0, meta.Pages.Count).Select(i =>
                Png.Decode(File.ReadAllBytes(Path.Combine(src, SpriteMeta.PageFile(stem + ".png", i))))).ToArray();
            var atlas = new Atlas();
            var actions = new Dictionary<string, SpriteMetaAction>();
            foreach (var (name, clip) in meta.Actions)
            {
                int count = name switch
                {
                    "idle" or "walk" or "run" or "dash" => 8, "cast" => 16, "die" => 20, "channel" => 6,
                    _ => throw new InvalidDataException(name)
                };
                if (meta.Scale != 4 || clip.Directions != 8 || clip.Frames != count || clip.Tips == null)
                    throw new InvalidDataException($"Expected the original 4x pack: {name}");

                Pose Key(int d, int f)
                {
                    var r = clip.Rect(d, f + 1);
                    return new(pages[r.Page].Crop(r.X, r.Y, r.W, r.H), r.Ox, r.Oy, clip.Tips[d * count + f]);
                }

                bool expand = name is not ("dash" or "cast");
                var frames = new Pose[8, expand ? 2 * count : count];
                Parallel.For(0, expand ? 5 : 8, d =>
                {
                    var keys = Enumerable.Range(0, count).Select(f => Key(d, f)).ToArray();
                    for (int f = 0; f < count; f++)
                    {
                        if (!expand) { frames[d, f] = keys[f]; continue; }
                        // 사망은 마지막 자세에서 멈춘다. 끝 두 자세 사이를 세분하고 첫 자세로 되감지 않는다.
                        if (name == "die" && f == count - 1) { frames[d, 2 * f + 1] = keys[f]; continue; }
                        frames[d, 2 * f] = keys[f];
                        bool settle = name == "die" && f == count - 2;
                        frames[d, 2 * f + 1] = Between(keys, name, d, f, settle ? 1f / 3 : .5f);
                        if (settle) frames[d, 2 * f + 2] = Between(keys, name, d, f, 2f / 3);
                    }
                    if (expand && d is > 0 and < 4)
                        for (int f = 0; f < count * 2; f++)
                            frames[8 - d, f] = frames[d, f].Mirror();
                });

                var rects = new List<SpriteRect>();
                var tips = new List<Vector2>();
                foreach (var pose in frames)
                {
                    var r = atlas.Add(pose.Image, pose.X, pose.Y);
                    rects.Add(new(r[0], r[1], r[2], r[3], r[4], r[5], r[6]));
                    tips.Add(pose.Tip);
                }
                actions[name] = clip with { Frames = frames.GetLength(1), Rects = rects, Tips = tips,
                    Phases = name == "channel" ? new ClipPhases { Loop = new(1, 12) } : clip.Phases };
                Console.WriteLine($"{name}: {frames.GetLength(1)} x 8");
            }
            var result = meta with { Actions = actions, Pages = atlas.Sizes().Select(p => new Int2(p[0], p[1])).ToArray() };
            foreach (int factor in new[] { 1, 2, 4 })
            {
                var scaled = result.Downscale(factor);
                var errors = scaled.Validate();
                if (errors.Count > 0) throw new InvalidDataException(string.Join("\n", errors));
                var images = Enumerable.Range(0, result.Pages.Count).Select(i =>
                    factor == 1 ? atlas.Final(i) : BoxDown(atlas.Final(i), factor)).ToArray();
                VerifyPackedFrames(scaled, images);
                if (factor == 2) continue;
                var dir = Path.Combine(work, "pack", factor == 1 ? "remaster/own/heroes" : "heroes");
                Directory.CreateDirectory(dir);
                for (int i = 0; i < images.Length; i++)
                    File.WriteAllBytes(Path.Combine(dir, SpriteMeta.PageFile(stem + ".png", i)), Png.Encode(images[i]));
                File.WriteAllBytes(Path.Combine(dir, stem + ".json"), AssetJson.Serialize(scaled));
            }
        }
    }

    private sealed record Pose(RgbaImage Image, int X, int Y, Vector2 Tip)
    {
        public Pose Mirror() => new(StaffPacking.Flip(Image), 640 - X - Image.Width, Y, new(-Tip.X, Tip.Y));
    }

    private static readonly Vector2 Foot = new(320, 544);

    // 두 발이 교차할 때 앞발을 뒷발로 잘못 추적하지 않도록 장화의 중심을 표시한다.
    // 발 원점 기준 1.8배 검수판 좌표, 한 보폭 뒤에는 두 다리의 역할이 바뀐다.
    private static readonly (int X, int Y)[][] Boots =
    [
        [(-17,-10),(-4,-7),(6,-8),(26,-7),(29,-10),(18,-19),(1,-12),(-22,-13)],
        [(-22,-12),(-1,-7),(6,-7),(28,-7),(30,-12),(21,-20),(-1,-13),(-23,-12)],
        [(-20,-18),(0,-9),(3,-10),(18,-7),(18,-8),(9,-21),(-1,-12),(-17,-20)],
        [(-11,-10),(-8,-8),(4,-15),(25,-40),(27,-44),(13,-34),(-5,-33),(-14,-11)],
        [(-24,-12),(-18,-6),(11,-6),(34,-14),(40,-17),(32,-24),(0,-18),(-6,-24)],
        [(-23,-17),(-3,-6),(13,-7),(34,-12),(42,-15),(22,-25),(-1,-22),(-17,-22)]
    ];

    private static Pose Between(Pose[] keys, string name, int dir, int f, float t)
    {
        int n = keys.Length;
        var a = keys[f];
        var b = keys[(f + 1) % n];
        var tip = Vector2.Lerp(a.Tip, b.Tip, t);
        bool moving = name is "walk" or "run";
        // 지팡이 끝은 앞뒤 속도를 이용한 접선으로 연결한다. 한 프레임에 0.5 논리 픽셀 이상 벗어나지 않는다.
        if (name != "die")
        {
            var bend = (a.Tip + b.Tip - keys[(f + n - 1) % n].Tip - keys[(f + 2) % n].Tip) / 16;
            tip += bend / MathF.Max(1, bend.Length() * 2);
        }
        // 사망 중 손에서 빠져나간 지팡이는 몸 뒤로 가려졌다가 반대편 바닥에 떨어진다.
        // 몸을 가로질러 끌지 않고, 놓기 직전까지만 손을 따라간다.
        bool dropped = name == "die" && Vector2.Distance(a.Tip, b.Tip) > 18;
        if (dropped) tip = a.Tip + new Vector2(0, 1.5f);
        const int margin = 32;
        int left = Math.Min(a.X, b.X) - margin, top = Math.Min(a.Y, b.Y) - margin;
        var size = new RgbaImage(Up4(Math.Max(a.X + a.Image.Width, b.X + b.Image.Width) - left + margin),
                                 Up4(Math.Max(a.Y + a.Image.Height, b.Y + b.Image.Height) - top + margin));
        Vector2 origin = Foot - new Vector2(left, top);
        var joints = new List<Joint> { new(origin + tip * 4, dropped ? new(0, 12) : (b.Tip - a.Tip) * 4, 19) };
        if (moving && dir is >= 1 and <= 3)
        {
            var row = Boots[dir - 1 + (name == "run" ? 3 : 0)];
            Vector2 Boot(int i) => new Vector2(row[i % 8].X, row[i % 8].Y) * (4 / 1.8f);
            foreach (int i in new[] { f, f + 4 })
            {
                var start = Boot(i);
                var end = Boot(i + 1);
                var ankle = (start + end) * .5f;
                joints.Add(new(origin + ankle, end - start, 16));
                joints.Add(new(origin + ankle * .55f + new Vector2(-12, -45), (end - start) * .5f, 13));
            }
        }
        // 교차하는 두 발 중 바깥쪽 실루엣이 보이는 자세를 기준으로 관절을 옮긴다.
        bool reverse = t > .5f || (moving && dir is 1 or 2 or 3 && f % 4 is 2 or 3);
        var source = reverse ? b : a;
        var axis = Shaft(source, moving || name == "idle");
        var other = Shaft(reverse ? a : b, moving || name == "idle");
        var turn = dropped || Vector2.Dot(axis, other) < (name == "die" ? .94f : .998f) ? axis : Vector2.Normalize(axis + other);
        Render(a, b, size, left, top, t, joints, origin, name, axis, turn, reverse);
        // 휘날리는 옷자락까지 그린 뒤 축소 배율에 맞춰 투명 여백만 제거한다.
        int x0 = size.Width, y0 = size.Height, x1 = 0, y1 = 0;
        for (int y = 0; y < size.Height; y++)
        for (int x = 0; x < size.Width; x++)
        {
            if (size.A(x,y) == 0) continue;
            x0 = Math.Min(x0, x);
            y0 = Math.Min(y0, y);
            x1 = Math.Max(x1, x + 1);
            y1 = Math.Max(y1, y + 1);
        }
        x0 = (x0 - 1) & ~3;
        y0 = (y0 - 1) & ~3;
        return new(size.Crop(x0, y0, Up4(x1 + 1) - x0, Up4(y1 + 1) - y0), left + x0, top + y0, tip);
    }

    // 보석에서 아래로 뻗는 가느다란 나무 자루를 찾는다. 망토와 겹치는 구간은 점수를 낮춘다.
    private static Vector2 Shaft(Pose pose, bool upright)
    {
        var tip = Foot + pose.Tip * 4 - new Vector2(pose.X, pose.Y);
        var image = pose.Image;
        bool Solid(Vector2 point)
        {
            int x = (int)point.X, y = (int)point.Y;
            return (uint)x < image.Width && (uint)y < image.Height && image.A(x, y) >= 100;
        }
        int limit = upright ? 27 : 200;
        int best = 0;
        var shaft = Vector2.UnitY;
        for (int i = -limit; i <= limit; i++)
        {
            float angle = i * .01f;
            var dir = new Vector2(MathF.Sin(angle), MathF.Cos(angle));
            var side = new Vector2(dir.Y, -dir.X) * 8;
            int score = -Math.Abs(i) / 8;
            for (int j = 28; j < 260; j += 3)
            {
                var point = tip + dir * j;
                if (!Solid(point)) continue;
                score += 1 + (Solid(point + side) ? 0 : 3) + (Solid(point - side) ? 0 : 3);
            }
            if (score > best) { shaft = dir; best = score; }
        }
        return shaft;
    }

    private readonly record struct Joint(Vector2 Center, Vector2 Travel, float Radius);

    // 발 기준 공간의 격자에서 같은 옷 주름과 윤곽을 양쪽으로 추적한다. 큰 움직임부터
    // 풀고 작은 격자는 이웃의 이동을 따라간다. 장화와 지팡이는 별도 관절 궤적에 묶는다.
    private static void Render(Pose a, Pose b, RgbaImage dst, int left, int top, float t,
                               List<Joint> joints, Vector2 origin, string name, Vector2 axis, Vector2 turn, bool reverse)
    {
        bool moving = name is "walk" or "run";
        int w = dst.Width, h = dst.Height;
        Vector4[] Surface(Pose pose)
        {
            var result = new Vector4[w * h];
            var p = pose.Image.Pixels;
            for (int y = 0; y < pose.Image.Height; y++)
            for (int x = 0; x < pose.Image.Width; x++)
            {
                int i = (pose.Image.Width * y + x) * 4;
                result[(y + pose.Y - top) * w + x + pose.X - left] =
                    new Vector4(p[i], p[i + 1], p[i + 2], 255) * (p[i + 3] / 255f);
            }
            return result;
        }
        var l = Surface(a);
        var r = Surface(b);
        int[] Signal(Vector4[] colors) => Array.ConvertAll(colors, c => (int)(.4f * c.X + .5f * c.Y + .1f * c.Z + .31f * c.W));
        var p = Signal(l);
        var q = Signal(r);
        float Score(int x, int y, int step, Vector2 travel, float cost, float best)
        {
            var start = Vector2.Round(travel * t);
            var end = Vector2.Round(travel * (1 - t));
            int ax = (int)start.X, ay = (int)start.Y, bx = (int)end.X, by = (int)end.Y;
            for (int j = y - step * 2; j <= y + step * 2; j += step)
            {
                for (int i = x - step * 2; i <= x + step * 2; i += step)
                {
                    int s = (uint)(i-ax) < w && (uint)(j-ay) < h ? p[(j-ay)*w + i-ax] : 0;
                    int u = (uint)(i+bx) < w && (uint)(j+by) < h ? q[(j+by)*w + i+bx] : 0;
                    cost += Math.Min(85, Math.Abs(s - u));
                }
                if (cost >= best) break;
            }
            return cost;
        }
        var field = new Vector2[w*h];
        Vector2 At(Vector2 pos, int stride)
        {
            int x = (int)pos.X / stride * stride, y = (int)pos.Y / stride * stride;
            int xx = x + stride < w ? x + stride : x, yy = y + stride < h ? y + stride : y;
            float fx = (pos.X - x) / stride, fy = (pos.Y - y) / stride;
            return Vector2.Lerp(Vector2.Lerp(field[y*w+x], field[y*w+xx], fx),
                Vector2.Lerp(field[yy*w+x], field[yy*w+xx], fx), fy);
        }

        for (int pitch = 32; pitch >= 4; pitch /= 2)
        {
            var next = new Vector2[w*h];
            for (int y = 0; y < h; y += pitch)
            for (int x = 0; x < w; x += pitch)
            {
                var pos = new Vector2(x,y);
                var prior = At(pos, pitch * 2);
                float weight = 0;
                Vector2 bone = default;
                foreach (var j in joints)
                {
                    float k = Vector2.DistanceSquared(j.Center, pos) / (j.Radius * j.Radius);
                    float influence = 1 / (1 + k * k);
                    if (influence > weight) { weight = influence; bone = j.Travel; }
                }
                prior = Vector2.Lerp(prior, bone, weight);
                var best = prior;
                int step = pitch / 4;
                float cost = Score(x, y, step, best, 0, float.MaxValue);
                for (int dy = -3; dy <= 3 && cost > 0; dy++)
                for (int dx = -3; dx <= 3; dx++)
                {
                    if (dx == 0 && dy == 0) continue;
                    float penalty = (dx * dx + dy * dy) * (12 + 75 * weight);
                    if (penalty >= cost) continue;
                    var test = prior + new Vector2(dx, dy) * (step * 2);
                    float mismatch = Score(x, y, step, test, penalty, cost);
                    if (mismatch < cost) { cost = mismatch; best = test; }
                }
                next[y*w+x] = Vector2.Lerp(best, bone, weight);
            }
            // 서로 가리는 손·다리의 경계에서 독립적인 작은 조각이 생기지 않도록 완화한다.
            for (int y = 0; y < h; y += pitch)
            for (int x = 0; x < w; x += pitch)
            {
                int i = y*w+x;
                var sum = next[i] * 4;
                sum += next[x >= pitch ? i-pitch : i] + next[x+pitch < w ? i+pitch : i];
                sum += next[y >= pitch ? i-w*pitch : i] + next[y+pitch < h ? i+w*pitch : i];
                field[i] = sum / 8;
            }
        }


        // 손발 경계에서 추적값이 급격히 꺾이면 팔이나 지팡이가 끊어져 보인다.
        // 색·알파는 건드리지 않고 관절 주변 속도만 공간적으로 연속되게 한다.
        for (int pass = 0; pass < 5; pass++)
        {
            var smooth = new Vector2[w*h];
            for (int y = 0; y < h; y += 4)
            for (int x = 0; x < w; x += 4)
            {
                int i = y*w+x;
                smooth[i] = (field[i] * 2 + field[x >= 4 ? i-4 : i] + field[x+4 < w ? i+4 : i]
                           + field[y >= 4 ? i-w*4 : i] + field[y+4 < h ? i+w*4 : i]) / 6;
            }
            field = smooth;
        }
        Vector4 Read(Vector4[] pixels, Vector2 pos)
        {
            if (pos.X < 0 || pos.Y < 0 || pos.X >= w-1 || pos.Y >= h-1) return default;
            int x = (int)pos.X, y = (int)pos.Y, i = y*w+x;
            float fx = pos.X-x;
            return Vector4.Lerp(Vector4.Lerp(pixels[i], pixels[i+1], fx),
                                Vector4.Lerp(pixels[i+w], pixels[i+w+1], fx), pos.Y-y);
        }
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            var pos = new Vector2(x, y);
            var travel = At(pos, 4);
            var local = pos - origin;
            // 얇은 손가락이나 윤곽에서 잘못 잡힌 대응점이 몸통까지 잡아당기지 않게 한다.
            float maxTravel = moving ? 16 + 38 * Math.Clamp((local.Y + 106) / 66, 0, 1) : 32;
            travel /= Math.Max(1, travel.Length() / maxTravel);
            // 허리 아래 망토 자락은 상체를 약간 늦게 따라온다. 장화와 몸 중심에는 적용하지 않는다.
            float cloth = moving ? Math.Clamp((Math.Abs(local.X) - 28) / 28, 0, 1)
                * Math.Clamp(1 - Math.Abs(local.Y + 102) / 39, 0, 1) : 0;
            float phase = t - .065f * cloth;
            // 가려진 부위를 양쪽에서 중복 노출하지 않는다. 하나의 불투명 표면만 그린다.
            var sample = pos + travel * (reverse ? 1 - phase : -phase);
            // 발이 교차할 때 두 장화 사이를 단조롭게 매핑해 같은 발끝이 두 번 나타나지 않게 한다.
            if (name == "walk" && joints.Count > 1 && local.Y > -104)
            {
                var first = joints[1];
                var second = joints[3];
                float shift = reverse ? .5f : -.5f;
                var foot1 = first.Center + first.Travel * shift;
                var foot2 = second.Center + second.Travel * shift;
                var pivot = (foot1 + foot2) * .5f;
                var offset1 = first.Travel * shift;
                var offset2 = second.Travel * shift;
                var center = (offset1 + offset2) * .5f;
                float side = Math.Sign(foot2.X - foot1.X);
                float span = Math.Max(14, Math.Abs(foot2.X - foot1.X) * .2f);
                float mix = Math.Clamp((pos.X - pivot.X + center.X) * side / span, -1, 1);
                var offset = center + (offset2 - offset1) * (.5f * mix);
                float lower = Math.Clamp((local.Y + 92) / 58, 0, 1);
                sample = Vector2.Lerp(sample, pos + offset * lower, Math.Min(1, lower * 1.6f));
            }
            // 지팡이는 하나의 강체다. 보석과 자루가 같은 각도로 회전해야 흔들릴 때 자루가 휘지 않는다.
            var delta = pos - joints[0].Center;
            float along = Vector2.Dot(delta, turn);
            float across = delta.X * turn.Y - delta.Y * turn.X;
            float width = along < 28 ? 17 : 7;
            float grip = Math.Clamp((width + 14 - Math.Abs(across)) / 14, 0, 1)
                       * Math.Clamp((along + 36) / 16, 0, 1) * Math.Clamp((290 - along) / 24, 0, 1);
            var shaft = origin + (reverse ? b : a).Tip * 4 + axis * along + new Vector2(axis.Y, -axis.X) * across;
            if (name == "walk") grip *= Math.Clamp((-local.Y - 28) / 20, 0, 1);
            var uv = Vector2.Lerp(sample, shaft, grip);
            // 낙하 중 자루가 빠르게 회전할 때 바깥 화소가 다시 자루 안쪽으로 접히지 않게 한다.
            if (name == "die" && along > 24 && along < 260 && Math.Abs(across) > width)
            {
                var normal = new Vector2(axis.Y, -axis.X) * Math.Sign(across);
                float distance = Vector2.Dot(uv - shaft, normal) + Math.Abs(across);
                uv += normal * Math.Max(0, width - distance);
            }
            // 제자리 자세의 장화는 움직임을 추정하지 않고 원래 접지를 유지한다.
            if (name is "idle" or "channel")
                uv = Vector2.Lerp(pos, uv, Math.Clamp((-local.Y - 50) / 52, 0, 1));
            var color = Read(reverse ? r : l, uv);
            if (color.W < 1) continue;
            float alpha = color.W;
            color *= 255f / alpha;
            dst.Set(x,y, (byte)Math.Clamp(color.X,0,255), (byte)Math.Clamp(color.Y,0,255),
                (byte)Math.Clamp(color.Z,0,255), (byte)MathF.Round(alpha));
        }
    }
}
