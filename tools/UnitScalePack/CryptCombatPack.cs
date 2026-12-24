using DiabloAssetImporter.Imaging;
using DiabloDefenceRemastered.Core.Art;
using static PixelOps;

// 번호는 CryptSheet의 0부터 세는 자세 인덱스다. 각 목록은 원화의 왼쪽부터 실제 재생 순서로 배정한다.
internal static class CryptCombatPack
{
    public static int Build(string work, string output)
    {
        var king = Load(CryptSheet.King);
        king.Paint("cut", 16, 17, 18, 19, 20, 21);
        king.Paint("reverse", 22, 23, 24, 25, 26, 27);
        king.Paint("finish", 28, 29, 30, 31, 32);
        king.Paint("lunge", 33, 34, 35, 36, 37);
        king.Paint("stride", 45, 38, 39);
        king.Paint("crown", 40, 41, 42, 43, 44);
        king.Paint("stop", 15, 46, 47, 48, 49, 50);
        Save(CryptSheet.King, king);

        var spray = Load(CryptSheet.Spray);
        spray.Paint("spray", 9, 10, 11, 12, 13, 14);
        spray.Paint("cough", 15, 16, 17, 18, 19, 20, 21);
        Save(CryptSheet.Spray, spray);

        var bow = Load(CryptSheet.Bow);
        bow.Paint("draw", 5, 6, 7, 8, 9, 10, 11);
        bow.Paint("aim", 12, 13, 14, 15, 16, 17);
        bow.Paint("bow", 18, 19, 20, 21, 22);
        Save(CryptSheet.Bow, bow);

        var guard = Load(CryptSheet.Guard);
        guard.Paint("brace", 1, 5, 6, 7, 8);
        guard.Paint("break", 2, 9, 10, 11, 3, 12, 13, 14, 15, 16);
        Save(CryptSheet.Guard, guard);
        Rise(CryptSheet.Bone, "bone");
        Rise(CryptSheet.Flesh, "flesh");
        return 0;

        void Rise(CryptSheet spec, string id)
        {
            var body = Load(spec);
            body.Paint("rise-" + id, 0, 5, 6, 1, 7, 8, 9, 10);
            body.Paint("hit-" + id, 4, 15, 16, 3, 11, 12, 13, 14);
            Save(spec, body);
        }

        CryptPaint Load(CryptSheet spec)
        {
            var paint = new CryptPaint(work, Path.ChangeExtension(spec.File["own/".Length..], null), "combat");
            var clip = paint.Clip;
            if (clip.Frames != spec.Frames || clip.Cell.X != spec.Width || clip.Cell.Y != spec.Height)
                throw new InvalidDataException($"{spec.File} 기준 시트 규격 불일치");
            return paint;
        }

        void Save(CryptSheet spec, CryptPaint paint) =>
            Write(output, spec, (dir, frame) => paint.Cell(dir, frame, key: frame < spec.Poses));
    }

    // 다섯 방향의 칸을 투명 여백 없이 묶고 나머지 세 방향은 반전해 넣는다.
    public static void Write(string output, CryptSheet spec, Func<int, int, RgbaImage> cell)
    {
        var path = Path.Combine(output, spec.File["own/".Length..]);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var cells = Enumerable.Range(0, spec.Frames * 5).Select(i => cell(i % 5, i / 5)).ToArray();
        var atlas = new Atlas();
        var rects = new SpriteRect[spec.Frames * 8];
        foreach (int i in Enumerable.Range(0, cells.Length).OrderByDescending(i => cells[i].AlphaBounds()!.Value.H))
        {
            int dir = i % 5;
            var body = cells[i];
            var (x, y, w, h) = body.AlphaBounds()!.Value;
            if (x < 2 || y < 2 || x + w > body.Width - 2 || y + h > body.Height - 2)
                throw new InvalidDataException($"{spec.File}/{dir}/{i / 5} 잘림");
            var tile = body.Crop(x - 2, y - 2, w + 4, h + 4);
            Add(dir, tile, x - 2);
            if (dir is > 0 and < 4)
                Add(8 - dir, Resize(tile, tile.Width, tile.Height, true), body.Width - x - w - 2);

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
}
