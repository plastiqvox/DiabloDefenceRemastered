using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using DiabloAssetImporter.Imaging;
using DiabloDefenceRemastered.Core.Art;
using static PixelOps;

// 도끼 해골의 원투쓰리. 다섯 방향 × 78장은 게임 그림에서 딴 조각을 동작 모형에 맞춰 움직여 구운 것이고, 나머지 세 방향은 지금 그림처럼 좌우를 뒤집는다.
// 작업 폴더의 d<방향>/<장>.png 는 4배 칸, b<방향>.json 은 1/60초마다 쥔 손·날의 바깥 귀·안쪽 귀의 화면 자리와 높이, 장마다 가슴이 옮겨 간 만큼, 나아간 거리다.
internal static class BoneComboPack
{
    private static readonly string[] Sides = ["아래", "왼쪽 아래", "왼쪽", "왼쪽 위", "위"];

    public static int Build(string frames, string tables, string output, string table)
    {
        var spec = CryptSheet.BoneCombo;
        CryptCombatPack.Write(output, spec, (dir, frame) =>
        {
            var cell = Png.Decode(File.ReadAllBytes(Path.Combine(frames, $"d{dir}", $"{frame:000}.png")));
            if (cell.Width * spec.Density != spec.Width * 4 || cell.Width != cell.Height) throw new InvalidDataException($"d{dir}/{frame} 칸 크기");
            return Resize(cell, spec.Width, spec.Height, false);
        });

        var data = Enumerable.Range(0, 5).Select(d => JsonNode.Parse(File.ReadAllText(Path.Combine(tables, $"b{d}.json")))!).ToArray();
        if (data.Any(d => d["rows"]!.AsArray().Count != spec.Frames * 2 - 1 || d["mark"]!.AsArray().Count != spec.Frames)) throw new InvalidDataException("표 장 수");
        var text = new StringBuilder("""
            namespace DiabloDefenceRemastered.Core.Art;

            // UnitScalePack --bone-combo 가 동작 모형과 구운 그림에서 옮긴 표. 손으로 고치지 않는다.
            public static partial class BoneAxe
            {
                // 1/60초마다 옆을 볼 때 나아간 거리(논리 px)
                private static readonly float[] Steps = [

            """);
        text.AppendJoin(",\n", data[0]["step"]!.AsArray().Select(v => v!.GetValue<double>()).Chunk(20).Select(c => "        " + Row(c)));
        text.Append("""
            ];
                // 방향·1/60초마다 쥔 손, 날의 바깥 귀, 안쪽 귀(발 기준 화면 오른쪽, 아래, 바닥에서 들린 만큼. 논리 px)
                private static readonly float[] Path = [

            """);
        text.AppendJoin(",\n", data.Select((d, i) => $"        // {Sides[i]}\n" + string.Join(",\n", d["rows"]!.AsArray().Select(row => "        " + Row(row!.AsArray().Select(v => v!.GetValue<double>()))))));
        text.Append("""
            ];
                // 방향·장마다 가슴이 선 자세에서 옮겨 간 만큼
                private static readonly float[] Chest = [

            """);
        text.AppendJoin(",\n", data.Select((d, i) => $"        // {Sides[i]}\n" + string.Join(",\n",
            d["mark"]!.AsArray().SelectMany(v => v!.AsArray()).Select(v => v!.GetValue<double>()).Chunk(20).Select(c => "        " + Row(c)))));
        text.Append("];\n}\n");
        File.WriteAllText(table, text.ToString().ReplaceLineEndings("\n"));
        return 0;
    }

    private static string Row(IEnumerable<double> values) =>
        string.Join(", ", values.Select(v => (Math.Round(v, 2) + 0.0).ToString("0.##", CultureInfo.InvariantCulture) + "f"));
}
