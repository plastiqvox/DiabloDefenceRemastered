using DiabloAssetImporter.Imaging;
using DiabloDefenceRemastered.Core.Art;

// 모르덴의 3D 몸에 입히는 그림 열 장(여덟 방향의 살결, 수염, 허리천)을 줄인 그림까지 만들어 BC3 한 파일로 묶는다.
internal static class MordenSkinPack
{
    public static int Build(string dir, string file) => Build(dir, file, "morden", [.. Enumerable.Range(0, FleshMesh.Directions).Select(d => ($"{d}", 1f)), ("beard", 1.32f), ("cloth", 1.08f)]);

    /// <param name="pictures">그림 이름과, 가는 털과 천 끝이 줄일수록 투명해지지 않게 덮는 몫을 되살리는 배수.</param>
    public static int Build(string dir, string file, string who, (string Name, float Keep)[] pictures)
    {
        var skins = new List<FleshSkin>();
        foreach (var (name, keep) in pictures)
        {
            var image = Png.Decode(File.ReadAllBytes(Path.Combine(dir, $"{who}_{name}.png")));
            var levels = new byte[FleshSkin.LevelCount(image.Width, image.Height)][];
            var (width, height) = (image.Width, image.Height);
            double error = 0;
            for (int level = 0; level < levels.Length; level++)
            {
                if (level > 0) image = Half(image, keep);
                (levels[level], var e) = BlockEncoder.Encode(Whole(image), straight: true);
                if (level == 0) error = e;
            }
            skins.Add(new FleshSkin(width, height, levels));
            Console.WriteLine($"{name}: {width}×{height}, 채널당 오차 {Math.Sqrt(error):F2}");
        }
        var packed = FleshSkin.Pack(skins);
        File.WriteAllBytes(file, packed);
        Console.WriteLine($"{Path.GetFileName(file)}: {packed.Length / 1048576.0:F1}MB, 그래픽 메모리 {skins.Sum(s => s.Levels.Sum(l => (long)l.Length)) / 1048576.0:F1}MB");
        return 0;
    }

    private static RgbaImage Half(RgbaImage from, float keep)
    {
        var to = new RgbaImage(Math.Max(1, from.Width / 2), Math.Max(1, from.Height / 2));
        for (int y = 0; y < to.Height; y++)
            for (int x = 0; x < to.Width; x++)
            {
                int x1 = Math.Min(from.Width - 1, x * 2 + 1), y1 = Math.Min(from.Height - 1, y * 2 + 1), at = (y * to.Width + x) * 4;
                for (int c = 0; c < 4; c++)
                {
                    int sum = At(x * 2, y * 2) + At(x1, y * 2) + At(x * 2, y1) + At(x1, y1);
                    to.Pixels[at + c] = (byte)(c < 3 ? (sum + 2) / 4 : Math.Min(255, (int)(sum * .25f * keep + .5f)));
                    int At(int px, int py) => from.Pixels[(py * from.Width + px) * 4 + c];
                }
            }
        return to;
    }

    // 블록은 4×4 다. 모자라는 자리는 가장자리를 늘려 채운다.
    private static RgbaImage Whole(RgbaImage from)
    {
        if ((from.Width | from.Height) % 4 == 0) return from;
        var to = new RgbaImage((from.Width + 3) / 4 * 4, (from.Height + 3) / 4 * 4);
        for (int y = 0; y < to.Height; y++)
            for (int x = 0; x < to.Width; x++)
                Array.Copy(from.Pixels, (Math.Min(y, from.Height - 1) * from.Width + Math.Min(x, from.Width - 1)) * 4, to.Pixels, (y * to.Width + x) * 4, 4);
        return to;
    }
}
