using DiabloAssetImporter.Imaging;
using static PixelOps;

// 납골당 일반 몬스터와 같은 5×5 원화. 왼쪽 세 방향은 발 기준점을 중심으로 반전한다.
internal static class BurningPack
{
    // 원화에서 디딘 발과 골반을 비교해 잰 논리 픽셀 보정. 공중에 뜬 발을 매번 바닥으로 끌어내리지 않는다.
    private static readonly (int X, int Lift)[][] StepOffsets =
    [
        [(-1,0), (0,0), (0,0), (0,2), (0,1), (0,0), (-1,0), (-1,0), (-1,1), (0,1)],
        [(0,1), (0,0), (2,3), (0,4), (1,1), (0,0), (-2,0), (-2,1), (0,5), (1,1)],
        [(2,1), (1,0), (-1,0), (-2,1), (-1,3), (2,0), (2,0), (-1,0), (-2,1), (0,2)],
        [(0,1), (2,0), (0,0), (0,1), (1,0), (-1,0), (1,0), (1,0), (-1,1), (1,1)],
        [(-3,0), (-2,0), (-2,1), (-1,5), (-2,1), (-2,0), (-2,0), (-2,0), (-3,5), (-2,2)]
    ];

    public static int Build(string work, string output)
    {
        const string id = "monsters/burning_dead";
        var actions = new Dictionary<string, SpriteMetaAction>();
        var tiles = new List<(RgbaImage Image, int X, int Y, SpriteRect[] Rects, int Index)>();
        var diagonals = PaintedSheet.Split(Path.Combine(work, "source", "stride.png"), 5, matte: 35, rows: 4);
        for (int d = 0; d < 5; d++)
        {
            var sheet = Path.Combine(work, "source", d == 2 ? "profile.png" : $"bone{d}.png");
            var poses = PaintedSheet.Split(sheet, 5, matte: 35);
            // 한 걸음이나 손을 높이 든 그림에 맞춰 몸이 커졌다 작아지지 않게 한다.
            var walk = d switch
            {
                0 => new[] { 0, 5, 6, 7, 8, 4, 1, 2, 3, 9 }.Select(i => poses[i]).ToArray(),
                1 => new[] { 0, 1, 2, 3, 4, 7, 5, 6, 8, 9 }.Select(i => diagonals[i]).ToArray(),
                3 => diagonals[10..],
                _ => poses[..10]
            };
            var idle = poses[10..12];
            var stride = 264d / walk.Select(p => p.Image.Height).Order().ElementAt(5);
            var standing = 272d / idle.Average(p => p.Image.Height);
            Add("idle", idle, standing);
            Add("walk", walk, stride);
            Add("ignite", poses[12..20], standing);
            Add("die", poses[20..25], standing);

            void Add(string name, PaintedSheet.Ink[] frames, double scale)
            {
                if (d == 0)
                    actions[name] = new SpriteMetaAction { Cell = new Int2(640, 768), Frames = frames.Length,
                        Directions = 8, Rects = new SpriteRect[8 * frames.Length] };
                var rects = (SpriteRect[])actions[name].Rects;
                for (var f = 0; f < frames.Length; f++)
                {
                    var (image, hip) = frames[f];
                    int w = Up4((int)Math.Round(image.Width * scale));
                    int h = Up4((int)Math.Round(image.Height * scale));
                    int x = 320 - Round4((int)Math.Round(hip * scale));
                    int y = 544 - h;
                    if (name == "walk")
                    {
                        var (dx, lift) = StepOffsets[d][f];
                        x += dx * 4;
                        y -= lift * 4;
                    }
                    else if (name == "ignite" && d is 2 or 3)
                    {
                        // 점화 중 손을 뻗으면 무게중심이 옮겨 가도 양발은 제자리다.
                        ReadOnlySpan<int> dx = d == 2 ? [2, 1, -1, -1, -2, 4, 5, 5] : [-2, 0, 2, 0, 2, 4, 4, 2];
                        x += dx[f] * 4;
                    }
                    if (x < 0 || x + w > 640 || y < 0 || y + h > 768 || HasWhiteFringe(image))
                        throw new InvalidDataException($"불타는 해골 원화 확인 {name}/{d}/{f}");
                    var pose = Resize(image, w, h, false);
                    // 뒷모습 둘째 보폭의 디딤발은 첫 보폭과 반대다.
                    if (d == 4 && name == "walk" && f is 6 or 7)
                    {
                        pose = Mirror(pose);
                        x = 640 - x - w;
                    }
                    tiles.Add((pose, x, y, rects, d * frames.Length + f));
                    if (d is 0 or 4) continue;
                    tiles.Add((Mirror(pose), 640 - x - w, y, rects, (8 - d) * frames.Length + f));
                }
            }
        }
        var meta = new SpriteMeta { Format = SpriteMeta.CurrentFormat, Scale = 4 };
        ArcherPack.Save(meta, actions, tiles, output, id, 1);
        return ArcherPack.Review(output, Path.Combine(work, "review"), only: id);
    }

    private static RgbaImage Mirror(RgbaImage pose)
    {
        var mirror = new RgbaImage(pose.Width, pose.Height);
        for (int col = 0; col < pose.Width; col++)
            mirror.Blit(pose, col, 0, 1, pose.Height, pose.Width - 1 - col, 0);
        return mirror;
    }
}
