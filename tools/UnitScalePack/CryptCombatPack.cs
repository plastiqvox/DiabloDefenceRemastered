using System.Numerics;
using DiabloAssetImporter.Imaging;
using DiabloDefenceRemastered.Core.Art;
using static PixelOps;

// 입력은 5방향 원화. 준비 자세에서 잰 배율을 해당 방향 전체에 유지해 웅크릴 때 키가 늘어나지 않게 한다.
internal static class CryptCombatPack
{
    // 독 분사는 한 자리에서 이어진다. 복부 수축으로 허리 중심이 흔들리므로 각 자세의 양발 중점을 뺀다.
    private static readonly int[][] Stance =
    [
        [2, -3, -1, 11, 0, 0, 3, 1, 3],
        [-6, -6, -3, 9, -7, 3, 7, 8, 8],
        [-13, -8, 2, 20, -8, 7, 5, 7, 7],
        [-16, -11, 1, 21, -18, -12, -1, 9, 5],
        [-2, 8, 8, -2, -6, 0, 0, 1, 3]
    ];

    // (왕홀 끝, 쥔 손). 424×312 원화의 투영 좌표다. 몸을 따라 오므라들기 쉬운 둥근 장식은
    // 손목을 중심으로 별도 회전시키고, 화면 안쪽으로 향할 때 자루의 투영 길이만 줄인다.
    private readonly record struct Grip(Vector2 Orb, Vector2 Wrist);
    private static readonly Grip[][] Sceptre =
    [
        [new(new(53,159),new(121,128)), new(new(62,157),new(136,130)), new(new(91,155),new(154,126)),
         new(new(112,163),new(177,137)), new(new(322,166),new(264,148))],
        [new(new(63,65),new(119,90)), new(new(63,54),new(114,82)), new(new(81,50),new(121,83)),
         new(new(95,50),new(130,85)), new(new(308,49),new(282,86))],
        [new(new(52,128),new(128,127)), new(new(32,122),new(116,126)), new(new(30,131),new(112,131)),
         new(new(35,131),new(121,130)), new(new(348,133),new(294,132))],
        [new(new(115,25),new(160,65)), new(new(99,25),new(140,64)), new(new(108,29),new(144,68)),
         new(new(115,25),new(148,61)), new(new(303,22),new(262,54))]
    ];

    private static RgbaImage Raise(RgbaImage from, RgbaImage to, PoseStep step, int dir, RgbaImage horizontal)
    {
        var a = Sceptre[step.From][dir];
        var b = Sceptre[step.To == 11 ? 3 : step.To][dir];
        var body = CryptCadencePack.Between(WithoutStaff(from, a), WithoutStaff(to, b), step.T);
        Vector2 start = a.Orb - a.Wrist, end = b.Orb - b.Wrist;
        var along = Vector2.Normalize(Vector2.Lerp(start, end, step.T));
        var across = new Vector2(-along.Y, along.X);
        var grip = Vector2.Lerp(a.Wrist, b.Wrist, step.T);
        // 서쪽은 망토에 손이 가려진다. 손이 나오기 전 두 자세는 소매 끝에 맞춘다.
        if (dir == 2 && step.From == 0 && step.T <= .5f)
            grip += new Vector2(24, 32) * step.T;
        float length = float.Lerp(start.Length(), end.Length(), step.T);
        var orb = grip + length * along;
        var layer = new RgbaImage(body.Width, body.Height);
        for (int y = 0; y < body.Height; ++y)
        for (int x = 0; x < body.Width; ++x)
        {
            var p = new Vector2(x, y) - orb;
            float u = -Vector2.Dot(p, along), v = -Vector2.Dot(p, across);
            if (u < -25 || u > length + 5 || Math.Abs(v) > 24) continue;
            float shaft = u < 25 ? u : 25 + (u - 25) * 38 / (length - 20);
            IdlePack.Sample(horizontal, 52 + shaft, 128 + v, layer.Pixels, (y * body.Width + x) * 4);
        }
        body.DrawOver(layer, 0, 0);
        return body;
    }

    private static RgbaImage WithoutStaff(RgbaImage source, Grip grip)
    {
        var copy = source.Crop(0, 0, source.Width, source.Height);
        var axis = Vector2.Normalize(grip.Orb - grip.Wrist);
        var side = new Vector2(-axis.Y, axis.X);
        for (int y = 0; y < copy.Height; ++y)
        for (int x = 0; x < copy.Width; ++x)
        {
            var p = new Vector2(x, y);
            if (Vector2.DistanceSquared(p, grip.Orb) < 25 * 25 ||
                (Vector2.Dot(p - grip.Wrist, axis) > 6 && Math.Abs(Vector2.Dot(p - grip.Wrist, side)) < 10))
                Array.Clear(copy.Pixels, (y * copy.Width + x) * 4, 4);
        }
        return copy;
    }

    public static int Build(string work, string output)
    {
        var diagonal = PaintedSheet.Split(Path.Combine(work, "left.png"), 3);
        var king = Page(CryptSheet.King);
        Place(king, CryptSheet.King, "cuts", 0, 5, [1.34, 1.32, 1.30, 1.30, 1.30], (1, .98, .95));
        Place(king, CryptSheet.King, "crown", 5, 6, [1.51, 1.50, 1.48, 1.46, 1.47], (.95, .91, .87));
        Place(king, CryptSheet.King, "finish", 11, 3, [1.03, 1.03, 1.03, 1.02, .98], (.92, .88, .85));
        Save(CryptSheet.King, king);
        var spray = Page(CryptSheet.Spray);
        Place(spray, CryptSheet.Spray, "heave", 0, 5, [1.06, 1.05, 1.04, 1.04, 1.04], (.94, .92, .88));
        Place(spray, CryptSheet.Spray, "pulse", 5, 4, [.93, .95, .94, .94, .93], (.91, .89, .83));
        Save(CryptSheet.Spray, spray);
        Make(CryptSheet.Bow, "isella", [.86, .86, .86, .83, .83], (.99, .93, .92));
        Make(CryptSheet.Guard, "block", [.93, .93, .91, .90, .92], (.89, .84, .82));
        Make(CryptSheet.Bone, "stir-bone", [.75, .75, .74, .73, .74], (.98, .95, .93));
        Make(CryptSheet.Flesh, "stir-flesh", [.72, .71, .70, .70, .70], (.87, .84, .79));
        return 0;

        static RgbaImage[] Page(CryptSheet spec) => new RgbaImage[spec.Poses * 5];

        // 원화와 중간 자세를 함께 잘라 담는다. 빈 칸을 늘리거나 필요한 순간에 이미지를 합성하지 않는다.
        void Save(CryptSheet spec, RgbaImage[] keys)
        {
            var path = Path.Combine(output, spec.File["own/".Length..]);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var cells = new RgbaImage[spec.Frames * 5];
            Parallel.For(0, cells.Length, new ParallelOptions { MaxDegreeOfParallelism = 6 }, i =>
            {
                var step = spec.Step(i / 5);
                var from = keys[step.From * 5 + i % 5];
                var to = keys[step.To * 5 + i % 5];
                cells[i] = step.T == 0 ? from
                    : spec == CryptSheet.King && step.From is 0 or 1 ? Raise(from, to, step, i % 5, keys[10])
                    : CryptCadencePack.Between(from, to, step.T);
            });

            var atlas = new Atlas();
            var rects = new SpriteRect[spec.Frames * 8];
            foreach (int i in Enumerable.Range(0, cells.Length).OrderByDescending(i => cells[i].AlphaBounds()!.Value.H))
            {
                int dir = i % 5;
                var cell = cells[i];
                var (x, y, w, h) = cell.AlphaBounds()!.Value;
                if (x < 2 || y < 2 || x + w > cell.Width - 2 || y + h > cell.Height - 2)
                    throw new InvalidDataException($"{spec.File}/{dir}/{i / 5} 잘림");
                var tile = cell.Crop(x - 2, y - 2, w + 4, h + 4);
                Add(dir, tile, x - 2);
                if (dir is > 0 and < 4)
                    Add(8 - dir, Resize(tile, tile.Width, tile.Height, true), cell.Width - x - w - 2);

                void Add(int d, RgbaImage image, int left)
                {
                    var r = atlas.Add(image, left, y - 2);
                    rects[d * spec.Frames + i / 5] = new(r[0], r[1], r[2], r[3], r[4], r[5], r[6]);
                }
            }
            var action = new SpriteMetaAction
            {
                Cell = new(spec.Width, spec.Height), Directions = 8, Frames = spec.Frames, Rects = rects
            };
            var meta = new SpriteMeta
            {
                Format = SpriteMeta.CurrentFormat, Actions = new Dictionary<string, SpriteMetaAction> { ["combat"] = action },
                Pages = atlas.Sizes().Select(size => new Int2(size[0], size[1])).ToArray()
            };
            if (meta.Validate().Count > 0) throw new InvalidDataException(path);
            File.WriteAllBytes(SpriteMeta.MetaFile(path), AssetJson.Serialize(meta));
            for (int i = 0; i < meta.Pages.Count; i++)
                File.WriteAllBytes(SpriteMeta.PageFile(path, i), Png.Encode(atlas.Final(i)));
            Console.WriteLine($"{spec.File} {spec.Poses} → {spec.Frames} × 8, {meta.Pages.Count}페이지");
        }

        void Make(CryptSheet spec, string name, double[] scales, (double R, double G, double B) color)
        {
            var page = Page(spec);
            Place(page, spec, name, 0, spec.Poses, scales, color);
            Save(spec, page);
        }

        void Place(RgbaImage[] page, CryptSheet spec, string name, int start, int count,
                   double[] scales, (double R, double G, double B) color)
        {
            var poses = PaintedSheet.Split(Path.Combine(work, name + ".png"), count, rows: 5);
            for (int dir = 0; dir < 5; dir++)
            for (int i = 0; i < count; i++)
            {
                int d = dir;
                var ink = poses[d * count + i];
                double scale = scales[d];
                var tone = color;
                // 남서·남동 대기 자세에서 도끼가 바깥손에 있다. 방패를 거둘 때는 정면으로 몸을 튼다.
                bool turn = d == 1 && name == "block" && i == 0;
                if (turn) ink = poses[0];
                else if (d == 1 && name == "block")
                {
                    ink = diagonal[i == 2 ? 4 : i];
                    scale = i == 2 ? .625 : .64;
                    tone = (.83, .80, .77);
                }
                else if (d == 1 && name == "stir-bone")
                {
                    ink = diagonal[i < 3 ? i + 6 : i + 1];
                    scale = i == 0 ? .37 : .422;
                    tone = (.92, .86, .81);
                }
                int w = (int)Math.Round(ink.Image.Width * scale), h = (int)Math.Round(ink.Image.Height * scale);
                int left = spec.Width / 2 - (int)Math.Round(ink.Hip * scale);
                if (spec == CryptSheet.Spray) left -= Stance[d][start + i];
                // 정후면 원화의 무기 손을 기존 대기 자세와 맞춘다.
                bool flip = turn || dir == 4 && name is "cuts" or "crown" or "isella" or "block" or "finish";
                if (flip) left = spec.Width - left - w;
                int top = spec.Ground + (name == "isella" ? 7 : 0) - h;
                if (left < 2 || left + w > spec.Width - 2 || top < 2 || top + h > spec.Height - 2)
                    throw new InvalidDataException($"{name}/{d}/{i} 범위 초과 ({left},{top}) {w}x{h}");
                var body = Resize(ink.Image, w, h, flip);
                for (int j = 0; j < body.Pixels.Length; j += 4)
                {
                    body.Pixels[j] = (byte)Math.Round(body.Pixels[j] * tone.R);
                    body.Pixels[j + 1] = (byte)Math.Round(body.Pixels[j + 1] * tone.G);
                    body.Pixels[j + 2] = (byte)Math.Round(body.Pixels[j + 2] * tone.B);
                }
                var cell = new RgbaImage(spec.Width, spec.Height);
                cell.Blit(body, 0, 0, w, h, left, top);
                page[(start + i) * 5 + dir] = cell;
            }
        }
    }
}
