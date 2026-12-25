using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using DiabloAssetImporter.Imaging;
using DiabloDefenceRemastered.Core.Art;

// 아르켄 지팡이 3연타. 몸은 지팡이 없이 그린 5방향 × 48장이고 지팡이는 게임이 3D로 세운다.
// 작업 폴더의 d<방향>/fix 는 등록을 마친 칸, grip.json 은 칸마다 그린 주먹의 자리, staff.json 은 동작 모형의 지팡이 궤적이다.
internal static class ArkenComboPack
{
    private const int FootX = 320, Segments = 28;
    private static readonly string[] Sides = ["아래", "왼쪽 아래", "왼쪽", "왼쪽 위", "위"];

    public static int Build(string work, string output, string table)
    {
        var spec = CryptSheet.Combo;
        CryptCombatPack.Write(output, spec, (dir, frame) =>
        {
            var cell = Png.Decode(File.ReadAllBytes(Path.Combine(work, $"d{dir}", "fix", $"{frame:000}.png")));
            return cell.Width == spec.Width && cell.Height == spec.Height ? cell : throw new InvalidDataException($"d{dir}/{frame} 칸 크기");
        });

        var staff = JsonNode.Parse(File.ReadAllText(Path.Combine(work, "staff.json")))!;
        var text = new StringBuilder("""
            namespace DiabloDefenceRemastered.Core.Art;

            // UnitScalePack --arken-combo 가 동작 모형과 원화에서 구운 표. 손으로 고치지 않는다.
            public static partial class RoyalStaff
            {
                // 1/60초마다 쥔 손·구슬·끝(몸 좌표: 오른쪽, 앞, 위. 모형 단위)
                private static readonly float[] Path = [

            """);
        text.AppendJoin(",\n", staff["path"]!.AsArray().Select(row => "        " + Row(row!.AsArray().Select(v => v!.GetValue<double>()))));
        text.Append("""
            ];
                // 방향·장마다 그린 주먹의 자리(발 기준 칸 px)와 자루의 어디를 쥐었는지. 주먹이 가려진 장은 셋째가 음수이고 앞의 둘은 모형에서 옮길 만큼이다. 넷째는 자루를 화면에서 더 기울일 각도.
                private static readonly float[] Hand = [

            """);
        var grips = Enumerable.Range(0, 5).Select(d => JsonNode.Parse(File.ReadAllText(Path.Combine(work, $"d{d}", "grip.json")))!.AsArray()).ToArray();
        if (grips.Any(g => g.Count != spec.Frames)) throw new InvalidDataException("grip.json 장 수");
        text.AppendJoin(",\n", grips.Select((grip, d) => $"        // {Sides[d]}\n" + string.Join(",\n", grip.Select(g =>
        {
            var hold = g!["hold"]?.GetValue<double>() ?? -1;
            var at = g[hold >= 0 ? "h" : "o"]!.AsArray().Select(v => v!.GetValue<double>()).ToArray();
            return "        " + Row(hold >= 0 ? [at[0] - FootX, at[1] - spec.Ground, hold, g["turn"]?.GetValue<double>() ?? 0] : [at[0], at[1], -1, 0]);
        }))));
        var frames = staff["frames"]!.AsArray();
        if (frames.Count != spec.Frames) throw new InvalidDataException("staff.json 장 수");
        text.Append("""
            ];
                // 장마다 머리의 자리(몸 좌표)
                private static readonly float[] Head = [

            """);
        text.AppendJoin(",\n", frames.Select(frame => "        " + Row(frame!["skull"]!.AsArray().Select(v => v!.GetValue<double>()))));
        text.Append("""
            ];
                // 방향·장마다 구슬에서 끝까지 스물여덟 토막이 몸 앞인지
                private static readonly string[] Front = [

            """);
        text.AppendJoin(",\n", grips.SelectMany(grip => grip.Select((g, i) => $"        \"{Front(g!["front"]!.GetValue<string>(), i)}\"")));
        text.Append("];\n}\n");
        File.WriteAllText(table, text.ToString().ReplaceLineEndings("\n"));
        Console.WriteLine($"{table} {staff["path"]!.AsArray().Count}틱");
        return 0;
    }

    // 숙인 장에서는 구슬 쪽부터 이어진 토막만 앞이다. 등 위로 튀어나오는 자루 끝은 몸 뒤로 보낸다.
    private static string Front(string bits, int frame)
    {
        if (bits.Length != Segments) throw new InvalidDataException("front");
        int near = bits.IndexOf('0');
        return frame is >= 29 and <= 42 && near > 0 ? new string('1', near).PadRight(Segments, '0') : bits;
    }

    private static string Row(IEnumerable<double> values) =>
        string.Join(", ", values.Select(v => (Math.Round(v, 3) + 0.0).ToString("0.###", CultureInfo.InvariantCulture) + "f"));
}
