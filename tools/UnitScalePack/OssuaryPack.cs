using DiabloAssetImporter.Imaging;
using static PixelOps;

// 원화의 남·남서·서·북서·북 다섯 방향을 발 축 기준으로 등록하고 반대편을 반전한다.
internal static class OssuaryPack
{
    public static int Build(string work, string output, bool withered)
    {
        var source = Path.Combine(work, "source");
        var review = Path.Combine(work, "review");
        var stride = withered ? PaintedSheet.Split(Path.Combine(source, "stride.png"), 5) : null;
        string[] units = withered ? ["flesh"] : ["bone", "guard", "flesh"];
        foreach (var id in units)
        {
            var actions = new Dictionary<string, SpriteMetaAction>();
            var tiles = new List<(RgbaImage Image, int X, int Y, SpriteRect[] Rects, int Index)>();
            var meta = new SpriteMeta { Format = SpriteMeta.CurrentFormat, Scale = 4 };
            var grab = id == "flesh" ? PaintedSheet.Split(Path.Combine(source, "clasp.png"), 5) : null;
            var height = withered ? 264 : id == "flesh" ? 288 : 280;
            for (int d = 0; d < 5; d++)
            {
                string sheet = (id, d) switch
                {
                    ("bone", 2) => "profile",
                    ("guard", 2) => "guardSide",
                    ("flesh", 3) when !withered => "back",
                    _ => id + d
                };
                // 옆으로 완전히 누운 좀비의 마지막 사망 포즈만 옆 칸의 여백까지 길게 뻗는다.
                var poses = PaintedSheet.Split(Path.Combine(source, sheet + ".png"), 5,
                    maxWidth: withered && d == 2 ? 1.22 : 1.15);
                if (stride is not null)
                {
                    // 앞·뒤 대각선은 발 교대와 굽은 목 방향이 일치하는 보완 시트를 쓴다.
                    if (d == 1)
                    {
                        int[] order = [0, 1, 2, 4, 5, 3, 6, 9, 8, 7];
                        for (int i = 0; i < order.Length; i++) poses[i] = stride[order[i]];
                    }
                    if (d == 3) Array.Copy(stride, 10, poses, 0, 15);
                    if (d is 0 or 4) Array.Reverse(poses, 5, 5);
                }
                // 첫 두 행은 보행 한 바퀴, 다음 두 칸은 대기. 공격·사망은 대기 자세에 맞춘다.
                var walkScale = (double)height / poses[..10].Select(p => p.Image.Height).Order().ElementAt(5);
                var scale = height * 2.0 / (poses[10].Image.Height + poses[11].Image.Height);
                Add("idle", poses[10..12], scale);
                Add("walk", poses[..10], walkScale);
                Add("attack", poses[12..20], scale);
                Add("die", poses[20..25], scale);
                if (grab is not null)
                    Add("grab", grab[(5 * d)..(5 * d + 5)], (double)height / grab[5 * d].Image.Height);

                void Add(string name, PaintedSheet.Ink[] frames, double factor)
                {
                    if (d == 0)
                        actions[name] = new SpriteMetaAction { Cell = new Int2(640, 768), Frames = frames.Length,
                            Directions = 8, Rects = new SpriteRect[8 * frames.Length] };
                    var rects = (SpriteRect[])actions[name].Rects;
                    for (int f = 0; f < frames.Length; f++)
                    {
                        var ink = frames[f];
                        int w = Up4((int)Math.Round(ink.Image.Width * factor));
                        int h = Up4((int)Math.Round(ink.Image.Height * factor));
                        int x = 320 - Round4((int)Math.Round(ink.Hip * factor));
                        int y = 544 - h;
                        if (x < 0 || x + w > 640 || y < 0)
                            throw new InvalidDataException($"등록 범위 초과 {sheet}/{name}/{f}");
                        bool flip = d == 1 && id != "flesh";
                        Tile(d, flip);
                        if (d is > 0 and < 4) Tile(8 - d, !flip);

                        void Tile(int dir, bool mirror) => tiles.Add((Resize(ink.Image, w, h, mirror),
                            mirror ? 640 - x - w : x, y, rects, dir * frames.Length + f));
                    }
                }
            }
            string path = "monsters/" + id;
            ArcherPack.Save(meta, actions, tiles, output, path, grab is null || withered ? 1 : 2);
            ArcherPack.Review(output, review, only: path);
        }
        return 0;
    }
}
