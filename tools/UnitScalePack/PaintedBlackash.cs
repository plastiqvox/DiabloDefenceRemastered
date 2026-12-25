using DiabloAssetImporter.Imaging;
using static PixelOps;
using static PaintedSheet;

// 외부에 보존한 블랙애시 2D 원화 시트를 기존 보스 클립 규격으로 묶는다.
internal static class PaintedBlackash
{
    const string Id = "bosses/blackash";
    const int Axis = 320, Foot = 544;
    record struct Pose(RgbaImage Image, int X, int Y);

    public static int Build(string work, string output)
    {
        var meta = SpriteMeta.Read(Path.Combine(work, "backup/remaster/own", Id + ".json"));
        var actions = meta.Actions.ToDictionary(k => k.Key,
            k => k.Value with { Rects = new SpriteRect[k.Value.Rects.Count] });
        var tiles = new List<(RgbaImage Image, int X, int Y, SpriteRect[] Rects, int Index)>();
        foreach (var (action, clip) in actions)
        {
            if (clip.Directions != 8 || clip.Cell != new Int2(640, 640))
                throw new InvalidDataException($"블랙애시 클립 규격 변경 {action}");
            var rects = (SpriteRect[])clip.Rects;
            for (int d = 0; d <= 4; d++)
            {
                var poses = ReadPoses(work, action, d);
                if (poses.Length != clip.Frames) throw new InvalidDataException($"프레임 수 오류 {action}/{d}");
                for (int f = 0; f < poses.Length; f++)
                {
                    var (body, x, y) = poses[f];
                    if (x < 0 || y < 0 || x + body.Width > clip.Cell.X || y + body.Height > clip.Cell.Y)
                        throw new InvalidDataException($"등록 범위 초과 {action}/{d}/{f}");
                    // 뒤로 쓰러지는 시트만 활을 반대로 그려 같은 발 축으로 한 번 뒤집는다.
                    bool reverse = d == 4 && action == "die";
                    if (!reverse) tiles.Add((body, x, y, rects, d * clip.Frames + f));
                    if (!reverse && d is 0 or 4) continue;
                    // 기존 보스 원화 팩과 동일하게 공통 발 축을 기준으로 좌우를 반전한다.
                    var mirror = new RgbaImage(body.Width, body.Height);
                    for (int j = 0; j < body.Height; j++)
                        for (int i = 0; i < body.Width; i++)
                            Buffer.BlockCopy(body.Pixels, (j * body.Width + i) * 4, mirror.Pixels, ((j + 1) * body.Width - 1 - i) * 4, 4);
                    tiles.Add((mirror, 2 * Axis - x - body.Width, y, rects, (8 - d) * clip.Frames + f));
                }
            }
        }
        ArcherPack.Save(meta, actions, tiles, output, Id, 3);
        ArcherPack.Review(output, Path.Combine(work, "review"), bossOnly: true);
        return 0;
    }

    // 알파가 충분한 덩어리를 찾고, 활끝·옷자락처럼 본체에서 떨어진 부분도 같은 칸으로 귀속한다.
    // 매 프레임의 외곽 높이로 배율을 바꾸면 활을 들거나 쓰러질 때 몸이 늘어난다.
    // 한 시트의 기준 자세에서만 배율을 구하고 각 프레임은 허리와 지면에 등록한다.
    static Pose[] ReadPoses(string work, string action, int dir)
    {
        string name = action == "walk" ? "move" : action;
        var raw = Split(Path.Combine(work, "source", $"{name}{dir}.png"), action == "idle" ? 3 : 4);
        int[] standing = action switch
        {
            "walk" => [8, 9, 10, 11, 12, 13, 14, 15],
            "idle" => [0, 1, 2, 3, 4, 5, 6, 7, 8],
            "die" => [0],
            _ => [0, 1, 14, 15]
        };
        double scale = 284 / standing.Average(j => (double)raw[j].Image.Height);
        var poses = new Pose[action == "walk" ? 8 : raw.Length];
        for (int f = 0; f < poses.Length; f++) poses[f] = Register(raw[f], scale);

        // 앞 대각선과 측면은 원화 둘째 행에서 같은 발이 앞선다. 반대발 원화의 무릎 들기부터 접지까지 대체한다.
        if (action == "walk" && dir is 1 or 2)
        {
            var steps = Split(Path.Combine(work, "source", "step.png"), 4);
            int first = (dir - 1) * 4;
            double stepScale = 284 / steps.Skip(first).Take(4).Average(s => (double)s.Image.Height);
            for (int j = 0; j < 4; j++) poses[j + 3] = Register(steps[first + j], stepScale);
        }
        // 전투 중 동작이 바뀔 때의 색 튐 방지. 보행 원화의 명암에 맞춰 시트 단위로 보정한다.
        // 정면 사격의 원화 평균 RGB 144/80/66, 정면 보행 109/65/55. 불화살의 섬광은 그대로 둔다.
        var tint = (action, dir) switch
        {
            ("attack", 0) => (0.76, 0.81, 0.83),
            ("attack", 4) => (0.88, 0.84, 0.86),
            ("idle", _) => (0.91, 0.89, 0.87),
            _ => (1.0, 1.0, 1.0)
        };
        if (tint.Item1 < 1)
        {
            foreach (var pose in poses)
            {
                var rgba = pose.Image.Pixels;
                for (int i = 0; i < rgba.Length; i += 4)
                {
                    if (rgba[i + 3] == 0 || rgba[i] >= 249) continue;
                    rgba[i] = (byte)Math.Round(rgba[i] * tint.Item1);
                    rgba[i + 1] = (byte)Math.Round(rgba[i + 1] * tint.Item2);
                    rgba[i + 2] = (byte)Math.Round(rgba[i + 2] * tint.Item3);
                }
            }
        }
        return poses;
    }

    static Pose Register(Ink ink, double scale)
    {
        int w = (int)Math.Round(ink.Image.Width * scale), h = (int)Math.Round(ink.Image.Height * scale);
        var tile = new RgbaImage(Up4(w), Up4(h));
        tile.Blit(Resize(ink.Image, w, h, false), 0, 0, w, h, 0, 0);
        int left = Axis - Round4((int)Math.Round(ink.Hip * scale));
        return new Pose(tile, left, Foot + 12 - Round4(h));
    }
}
