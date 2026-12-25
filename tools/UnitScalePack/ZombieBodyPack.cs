using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using DiabloAssetImporter.Imaging;
using DiabloDefenceRemastered.Core.Art;
using static PixelOps;

// 좀비의 공격과 쓰러진 뒤의 몸. 작업 폴더의 <동작>/d<방향>_<장>.png 다섯 방향을 담고 나머지 세 방향은 좌우를 뒤집는다.
// 표는 1/60초마다 나아간 거리와 손·팔꿈치·입·가슴의 자리(자기 오른쪽, 발에서 앞, 위)다.
internal static class ZombieBodyPack
{
    private static readonly (string Name, int Count)[] Moves =
        [("flail", 62), ("lunge", 84), ("miss", 62), ("feign", 70), ("crawl", 36), ("snatch", 54), ("snatch2", 10), ("perish", 30)];

    public static int Build(string frames, string table, string output, string code)
    {
        var spec = CryptSheet.Zombie;
        var order = Moves.SelectMany(m => Enumerable.Range(0, m.Count).Select(i => (m.Name, i))).ToArray();
        if (order.Length != spec.Frames) throw new InvalidDataException("장 수");
        CryptCombatPack.Write(output, spec, (dir, frame) =>
        {
            var (name, i) = order[frame];
            var cell = Png.Decode(File.ReadAllBytes(Path.Combine(frames, name, $"d{dir}_{i:000}.png")));
            if (cell.Width != cell.Height || cell.Width < spec.Width) throw new InvalidDataException($"{name}/{dir}/{i} 칸 크기");
            return cell.Width == spec.Width ? cell : Resize(cell, spec.Width, spec.Height, false);
        });

        var data = JsonNode.Parse(File.ReadAllText(table))!;
        var text = new StringBuilder("""
            namespace DiabloDefenceRemastered.Core.Art;

            // UnitScalePack --zombie-body 가 동작 모형에서 옮긴 표. 손으로 고치지 않는다.
            public static partial class ZombieBody
            {
                // 1/60초마다 나아간 거리, 오른손 끝, 오른 팔꿈치, 왼손 끝, 입, 가슴(자기 오른쪽, 발에서 앞, 위. 논리 px)
                private static readonly float[] Rows = [

            """);
        text.AppendJoin(",\n", Moves.Select(m =>
        {
            var rows = data[m.Name]!.AsArray();
            if (rows.Count != m.Count * 2) throw new InvalidDataException(m.Name + " 표 줄 수");
            return $"        // {m.Name}\n" + string.Join(",\n", rows.Select(r => "        " + string.Join(", ",
                r!.AsArray().Select(v => (v!.GetValue<double>() + 0.0).ToString("0.##", CultureInfo.InvariantCulture) + "f"))));
        }));
        text.Append("];\n}\n");
        File.WriteAllText(code, text.ToString().ReplaceLineEndings("\n"));
        return 0;
    }
}
