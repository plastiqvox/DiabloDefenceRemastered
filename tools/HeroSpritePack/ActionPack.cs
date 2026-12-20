using System.Numerics;
using DiabloAssetImporter.Imaging;
using DiabloDefenceRemastered.Core.Art;
using static PixelOps;

internal static class ActionPack
{
    // 원화의 발 중심과 행 경계. 각 방향의 중립 자세로 정한 체격과 색 보정을 네 줄에 공통 적용한다.
    private sealed record Rig(double Width, double Height, double Tone, int[] Rows, int[] FootX, int[] FootY);
    private static readonly Rig[] Rigs =
    [
        new(1.05, 1.16, .97, [0,274,535,813,1086],
            [216,546,889,1234, 219,551,892,1236, 216,553,893,1237, 218,552,896,1237],
            [260,260,260,260, 529,528,528,528, 799,799,799,799, 1069,1069,1069,1069]),
        new(1.08, 1.19, .81, [0,275,534,816,1086],
            [214,554,895,1252, 207,555,910,1265, 208,550,912,1267, 213,555,913,1268],
            [260,251,258,258, 529,528,525,525, 798,799,800,800, 1071,1071,1071,1071]),
        new(1.13, 1.23, .97, [0,267,529,816,1086],
            [211,554,898,1256, 210,564,926,1269, 211,561,919,1275, 213,560,923,1276],
            [250,249,247,247, 523,520,514,520, 800,800,800,800, 1070,1070,1070,1070]),
        new(1.02, 1.18, .95, [0,299,580,899,1199],
            [161,504,827,1135, 168,508,837,1160, 162,490,819,1144, 162,490,818,1144],
            [276,275,271,272, 566,566,564,566, 881,881,881,881, 1178,1177,1178,1178]),
        new(1.06, 1.11, .96, [0,304,589,900,1199],
            [180,510,836,1155, 178,507,826,1151, 180,505,830,1152, 178,506,827,1151],
            [285,284,276,285, 579,579,579,579, 879,879,879,879, 1177,1179,1178,1176])
    ];

    public static void Build(string work)
    {
        var sheets = Enumerable.Range(0, 5).Select(i => Png.Decode(File.ReadAllBytes(Path.Combine(work, $"d{i}.png")))).ToArray();
        for (int d = 0; d < sheets.Length; d++) Prepare(sheets[d], Rigs[d].Tone);
        var atlas = new Atlas();
        var rects = new List<SpriteRect>();
        var tips = new List<Vector2>();
        for (int dir = 0; dir < 8; dir++)
        for (int f = 0; f < HeroAction.Count; f++)
        {
            int view = Math.Min(dir, 8 - dir);
            var sheet = sheets[view];
            var rig = Rigs[view];
            int row = f / 4, col = f % 4;
            int[] cuts = [0, sheet.Width / 4, view == 2 ? 699 : sheet.Width / 2, sheet.Width * 3 / 4, sheet.Width];
            var cell = Cell(sheet, row, col, 4, rig.Rows, cuts);
            var b = cell.AlphaBounds() ?? throw new InvalidDataException($"Empty pose {view}/{f}");
            if (b.X == 0 || b.Y == 0 || b.X + b.W >= cell.Width || b.Y + b.H >= cell.Height)
                throw new InvalidDataException($"Check cuts {view}/{f} ({b})");
            int x = 320 + (int)Math.Round((cuts[col] + b.X - rig.FootX[f]) * rig.Width);
            int y = 544 + (int)Math.Round((rig.Rows[row] + b.Y - rig.FootY[f]) * rig.Height);
            int ox = x & ~3, oy = y & ~3;
            var pose = Resize(cell.Crop(b.X, b.Y, b.W, b.H), (int)Math.Round(b.W * rig.Width), (int)Math.Round(b.H * rig.Height), false);
            var tile = new RgbaImage(Up4(pose.Width + x - ox), Up4(pose.Height + y - oy));
            tile.DrawOver(pose, x - ox, y - oy);
            if (dir > 4) { tile = StaffPacking.Flip(tile); ox = 640 - ox - tile.Width; }
            var gem = StaffPacking.FindTips(tile).MaxBy(p => p.Weight);
            if (gem.Pixels < 4 || HasWhiteFringe(tile)) throw new InvalidDataException($"Check gem or matte {view}/{f}");
            tips.Add(new((float)(ox + gem.X - 320) / 4, (float)(oy + gem.Y - 544) / 4));
            var r = atlas.Add(tile, ox, oy);
            rects.Add(new(r[0],r[1],r[2],r[3],r[4],r[5],r[6]));
        }
        ResponsePack.Write(work, HeroAction.Sprite, "action", HeroAction.Count, atlas, rects, tips);
    }

    private static void Prepare(RgbaImage sheet, double tone)
    {
        var p = sheet.Pixels;
        for (int i = 0; i < p.Length; i += 4)
        {
            int alpha = Math.Clamp((p[i+3] - 96) * 255 / 150, 0, 255);
            if (alpha == 0) { Array.Clear(p, i, 4); continue; }
            p[i+3] = (byte)alpha;
            if (p[i+2] > p[i]) continue;
            for (int k = 0; k < 3; k++) p[i+k] = (byte)Math.Round(p[i+k] * tone);
        }
    }
}
