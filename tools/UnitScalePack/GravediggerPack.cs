using DiabloAssetImporter.Imaging;
using static PixelOps;

internal static class GravediggerPack
{
    const string Id = "monsters/gravedigger";
    const int Foot = 556;

    public static int Build(string work, string output)
    {
        var meta = new SpriteMeta { Format = SpriteMeta.CurrentFormat, Scale = 4 };
        var tiles = new List<(RgbaImage Image, int X, int Y, SpriteRect[] Rects, int Index)>();
        var actions = new Dictionary<string, SpriteMetaAction>();
        string[] names = ["walk", "sweep", "slam", "dig", "die", "idle"];
        foreach (var name in names)
        {
            int frames = name switch { "idle" => 1, "sweep" or "die" => 8, _ => 5 };
            int width = name == "sweep" ? 896 : 640;
            actions[name] = new SpriteMetaAction { Cell = new Int2(width, 640), Frames = frames, Directions = 8, Rects = new SpriteRect[8 * frames] };
        }

        var profile = PaintedSheet.Split(Path.Combine(work, "source", "profile.png"), 4, maxWidth: 1.2);
        var front = PaintedSheet.Split(Path.Combine(work, "source", "arc0.png"), 4);
        for (int d = 0; d <= 4; d++)
        {
            // 북서 원화에 남은 반투명 회색 배경을 제거한다.
            var poses = PaintedSheet.Split(Path.Combine(work, "source", $"grave{d}.png"), 5, d == 3 ? 195 : 0);
            var arc = d == 0 ? front : PaintedSheet.Split(Path.Combine(work, "source", $"arc{d}.png"), 4);
            double walkScale = 332.0 / poses.Take(5).Select(s => s.Image.Height).Order().ElementAt(2);
            // 두 동작의 시작 자세를 공통 기준으로 사용한다. 회전·붕괴 도중 몸의 배율은 고정한다.
            double arcScale = 664.0 / (arc[0].Image.Height + arc[8].Image.Height);
            for (int row = 0; row < names.Length; row++)
            {
                var action = actions[names[row]];
                int axis = action.Cell.X / 2;
                bool revised = names[row] is "sweep" or "die";
                for (int f = 0; f < action.Frames; f++)
                {
                    double scale = revised ? arcScale : walkScale;
                    bool flip = d == 3 && !revised;
                    var ink = names[row] switch
                    {
                        "sweep" when d == 2 => profile[f],
                        "sweep" when d == 1 && f >= 6 => front[f],
                        "sweep" when d == 3 => arc[f switch { 4 => 6, 6 => 4, _ => f }],
                        "sweep" when d == 4 && f == 4 => profile[12],
                        "sweep" when d == 4 && f >= 6 => profile[8 + f],
                        "sweep" => arc[f],
                        "die" => arc[8 + f],
                        "idle" => poses[20],
                        _ => poses[row * 5 + f]
                    };
                    if (names[row] == "sweep")
                    {
                        if (d == 2) scale = 664.0 / (profile[0].Image.Height + profile[1].Image.Height);
                        if (d == 1 && f >= 6) scale = 664.0 / (front[0].Image.Height + front[8].Image.Height);
                        if (d == 4 && (f == 4 || f >= 6))
                        {
                            scale = 664.0 / (profile[8].Image.Height + profile[9].Image.Height);
                            flip = f >= 6;
                        }
                    }
                    int width = Up4((int)Math.Round(ink.Image.Width * scale));
                    int height = Up4((int)Math.Round(ink.Image.Height * scale));
                    int x = axis - Round4((int)Math.Round(ink.Hip * scale));
                    int y = Foot - height;
                    if (x < 0 || x + width > action.Cell.X || y < 0)
                        throw new InvalidDataException($"등록 범위 초과 {row}/{d}/{f}");
                    void Add(int dir, bool mirror)
                    {
                        var tile = Resize(ink.Image, width, height, mirror);
                        tiles.Add((tile, mirror ? action.Cell.X - width - x : x, y, (SpriteRect[])action.Rects, dir * action.Frames + f));
                    }
                    Add(d, flip);
                    if (d is > 0 and < 4) Add(8 - d, !flip);
                }
            }
        }
        ArcherPack.Save(meta, actions, tiles, output, Id, 2);
        return ArcherPack.Review(output, Path.Combine(work, "review"), only: Id);
    }
}
