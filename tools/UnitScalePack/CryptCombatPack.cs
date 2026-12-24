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

    // 칸을 투명 여백 없이 묶는다. 다섯 방향만 그린 시트는 나머지 세 방향을 반전해 넣는다.
    public static void Write(string output, CryptSheet spec, Func<int, int, RgbaImage> cell, int views = 5)
    {
        var path = Path.Combine(output, spec.File["own/".Length..]);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        bool blocks = BlockImage.Matches(spec.File);
        var cells = Enumerable.Range(0, spec.Frames * views).Select(i => cell(i % views, i / views)).ToArray();
        var atlas = new Atlas();
        var rects = new SpriteRect[spec.Frames * 8];
        foreach (int i in Enumerable.Range(0, cells.Length).OrderByDescending(i => cells[i].AlphaBounds()!.Value.H))
        {
            int dir = i % views, frame = i / views;
            var body = cells[i];
            var (x, y, w, h) = body.AlphaBounds()!.Value;
            if (x < 2 || y < 2 || x + w > body.Width - 2 || y + h > body.Height - 2)
                throw new InvalidDataException($"{spec.File}/{dir}/{frame} 잘림");
            int left = x - 2, top = y - 2, width = w + 4, height = h + 4;
            if (blocks)
            {
                // 한 블록에 두 칸이 섞이지 않게 4픽셀 단위로 자른다.
                (width, height) = ((width + 3) / 4 * 4, (height + 3) / 4 * 4);
                (left, top) = (Math.Min(left, body.Width - width), Math.Min(top, body.Height - height));
            }
            var tile = body.Crop(left, top, width, height);
            Add(dir, tile, left);
            if (views == 5 && dir is > 0 and < 4)
                Add(8 - dir, Resize(tile, tile.Width, tile.Height, true), body.Width - left - width);

            void Add(int d, RgbaImage image, int ox)
            {
                var r = atlas.Add(image, ox, top);
                rects[d * spec.Frames + frame] = new(r[0], r[1], r[2], r[3], r[4], r[5], r[6]);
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
        {
            var page = atlas.Final(i);
            if (!blocks)
            {
                File.WriteAllBytes(SpriteMeta.PageFile(path, i), Png.Encode(page));
                continue;
            }
            var (packed, error) = BlockEncoder.Encode(page);
            File.WriteAllBytes(SpriteMeta.PageFile(path, i), BlockImage.Pack(packed, page.Width, page.Height));
            Console.WriteLine($"{i + 1}쪽 {10 * Math.Log10(255 * 255 / error):F1}dB");
        }
        Console.WriteLine($"{spec.File} {spec.Poses} → {spec.Frames} × 8, {meta.Pages.Count}페이지");
    }
}
