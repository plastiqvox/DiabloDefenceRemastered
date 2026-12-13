using System.Text.Json;
using System.Text.Json.Nodes;
using DiabloAssetImporter.Imaging;
using static PixelOps;

internal static class MobilityPack
{
    // 4열 × 4행. 앞 두 줄은 달리기, 뒤 두 줄은 대시. 좌표는 원화 전체 기준이다.
    private record Rig(double Scale, int[] X, int[] Y, int[] Tips, int[] Rows, int[] Order);

    // staff_unified 대기·보행과 같은 방향의 후드·어깨·장화를 맞춘 고정 배율.
    // 옷의 RGB 평균과 명암 차이도 같은 방향의 두 동작을 기준으로 삼는다. 프레임별 자동 보정은 하지 않는다.
    private readonly record struct Match(double Width, double Height, double Contrast, int R, int G, int B);
    private static readonly Match[] Matches =
    [
        new(0.86, 0.95, 0.82, 9, 11, 11),   // 남
        new(0.86, 0.95, 0.88, 3,  7,  9),   // 남서
        new(0.87, 0.95, 0.86, 9, 10, 11),   // 서
        new(0.87, 0.95, 0.78, 12, 13, 13),  // 북서
        new(0.91, 0.96, 0.85, 1,  3,  4),   // 북
    ];

    // 4배율 발 원점 기준 후드 중심. 방향마다 달리기 8장, 대시 8장의 재생 순서다.
    // 깊이 숙인 자세에서는 망토·지팡이가 머리보다 위로 올라가므로 실루엣 높이로 중심을 추정하지 않는다.
    private static readonly (int X, int Y)[][] HoodCenters =
    [
        [(-2,-216), (-1,-215), (0,-221), (1,-226), (1,-223), (-1,-214), (0,-218), (-1,-215),
         (-5,-169), (-10,-192), (-19,-174), (-20,-162), (-23,-168), (-9,-192), (-12,-212), (-5,-228)],
        [(-14,-226), (-15,-220), (-15,-218), (-19,-222), (-20,-222), (-18,-216), (-15,-214), (-13,-216),
         (-27,-173), (-43,-180), (-55,-163), (-54,-142), (-49,-170), (-17,-191), (-15,-208), (-11,-227)],
        [(-25,-224), (-27,-214), (-28,-213), (-26,-226), (-24,-224), (-25,-212), (-26,-214), (-25,-226),
         (-32,-154), (-52,-177), (-61,-150), (-67,-135), (-59,-158), (-37,-184), (-29,-206), (-22,-222)],
        [(-10,-221), (-11,-212), (-15,-210), (-16,-222), (-13,-221), (-15,-212), (-17,-210), (-20,-222),
         (-20,-153), (-40,-181), (-61,-166), (-76,-142), (-78,-156), (-31,-189), (-20,-210), (-12,-224)],
        [(1,-234), (2,-228), (6,-230), (4,-234), (4,-231), (5,-225), (4,-226), (6,-232),
         (5,-160), (16,-195), (38,-189), (66,-164), (50,-166), (14,-177), (6,-203), (1,-219)],
    ];

    // 원화를 한 번만 샘플링한다. 얼굴 중심은 고정 배율, 옷깃까지는 부드럽게 원래 배율로 복귀한다.
    private static (double X, double Y) HoodSample(int x, int y, int cx, int cy, int view)
    {
        var dx = x - cx;
        var dy = y - cy;
        var distance = Math.Sqrt(dx * dx + dy * dy);
        // 서쪽은 지팡이가 눈앞을 스친다. 지팡이 쪽으로는 보정 범위를 좁힌다.
        var left = view switch { 2 => 26, 0 or 1 => 29, _ => 38 };
        var t = Math.Clamp(Math.Min((38 - distance) / 15, (left + dx) / (left - 20.0)), 0, 1);
        var scale = view switch { 0 or 1 => 0.92, 2 or 3 => 0.90, _ => 0.85 };
        var amount = t * t * (3 - 2 * t) * (1 / scale - 1);
        // 숙인 자세의 정수리가 어깨로 내려앉지 않도록 세로 보정은 절반만 적용한다.
        return (x + dx * amount, y + dy * amount * 0.5);
    }

    private static void MatchCloth(RgbaImage sheet, Match match)
    {
        var p = sheet.Pixels;
        for (var i = 0; i < p.Length; i += 4)
        {
            if (p[i + 3] == 0 || p[i + 2] > p[i]) continue;   // 보라색 보석 보존
            p[i] = (byte)Math.Round(p[i] * match.Contrast + match.R);
            p[i + 1] = (byte)Math.Round(p[i + 1] * match.Contrast + match.G);
            p[i + 2] = (byte)Math.Round(p[i + 2] * match.Contrast + match.B);
        }
    }

    public static void Build(string work)
    {
        var rigs = JsonSerializer.Deserialize<Rig[]>(File.ReadAllText(Path.Combine(work, "registration.json")),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        var sheets = Enumerable.Range(0, 5).Select(i => StaffPacking.ReadStaffSheet(Path.Combine(work, $"d{i}.png"))).ToArray();
        for (var i = 0; i < sheets.Length; i++) MatchCloth(sheets[i], Matches[i]);
        var atlas = new Atlas();
        var actions = new JsonObject();
        foreach (var action in new[] { "run", "dash" })
        {
            var rects = new JsonArray();
            var tips = new JsonArray();
            for (var d = 0; d < 8; d++)
            for (var f = 0; f < 8; f++)
            {
                var view = Math.Min(d, 8 - d);
                var rig = rigs[view];
                var src = sheets[view];
                var index = action == "run" ? rig.Order[f] : f + 8;
                var col = index % 4;
                var row = index / 4;
                // 한껏 엎드리는 세 번째 줄에서 보석과 옆 칸의 망토 사이를 자른다.
                int[] cuts = [0, src.Width / 4, src.Width / 2, row == 2 && view is 1 or 2 ? 933 : src.Width * 3 / 4, src.Width];
                var cell = Cell(src, row, col, 4, rig.Rows, cuts);
                var b = cell.AlphaBounds() ?? throw new InvalidDataException("Empty pose");
                if (b.X == 0 || b.Y == 0 || b.X + b.W >= cell.Width || b.Y + b.H >= cell.Height)
                    throw new InvalidDataException($"Check cuts {view}/{index} ({b})");
                var match = Matches[view];
                int ScaleX(int p) => (int)Math.Round(p * rig.Scale * match.Width);
                int ScaleY(int p) => (int)Math.Round(p * rig.Scale * match.Height);
                var x = 320 + ScaleX(cuts[col] + b.X - rig.X[index]);
                var y = 544 + ScaleY(rig.Rows[row] + b.Y - rig.Y[index]);
                var ox = x & ~3;
                var oy = y & ~3;
                var hood = HoodCenters[view][action == "run" ? f : f + 8];
                var pose = Resize(cell.Crop(b.X, b.Y, b.W, b.H), ScaleX(b.W), ScaleY(b.H), false,
                    (px, py) => HoodSample(px, py, 320 + hood.X - x, 544 + hood.Y - y, view));
                var tile = new RgbaImage(Up4(pose.Width + x - ox), Up4(pose.Height + y - oy));
                tile.DrawOver(pose, x - ox, y - oy);
                if (d > 4) { tile = StaffPacking.Flip(tile); ox = 640 - ox - tile.Width; }
                if (HasWhiteFringe(tile)) throw new InvalidDataException($"Matte {view}/{index}");
                rects.Add(JsonSerializer.SerializeToNode(atlas.Add(tile, ox, oy)));
                tips.Add(new JsonArray((d > 4 ? -1 : 1) * ScaleX(rig.Tips[2 * index] - rig.X[index]) / 4.0,
                    ScaleY(rig.Tips[2 * index + 1] - rig.Y[index]) / 4.0));
            }
            actions[action] = new JsonObject { ["cell"] = new JsonArray(640, 768), ["directions"] = 8,
                ["frames"] = 8, ["tips"] = tips, ["rects"] = rects };
        }
        var meta = new JsonObject { ["format"] = 3, ["scale"] = 4,
            ["pages"] = JsonSerializer.SerializeToNode(atlas.Sizes()), ["actions"] = actions };
        foreach (var factor in new[] { 1, 2, 4 })
        {
            var scaled = StaffPacking.Downscale(meta, factor);
            var parsed = SpriteMeta.Parse(scaled.ToJsonString());
            var errors = parsed.Validate();
            if (errors.Count > 0) throw new InvalidDataException(string.Join("\n", errors));
            var pages = Enumerable.Range(0, atlas.Pages.Count).Select(i =>
                factor == 1 ? atlas.Final(i) : BoxDown(atlas.Final(i), factor)).ToArray();
            VerifyPackedFrames(parsed, pages);
            if (factor == 2) continue;
            var dir = Path.Combine(work, "pack", factor == 1 ? "remaster/own/heroes" : "heroes");
            Directory.CreateDirectory(dir);
            for (var i = 0; i < pages.Length; i++)
                File.WriteAllBytes(Path.Combine(dir, SpriteMeta.PageFile("staff_mobility.png", i)), Png.Encode(pages[i]));
            File.WriteAllText(Path.Combine(dir, "staff_mobility.json"), scaled.ToJsonString(StaffSpec.Json));
        }
    }
}
