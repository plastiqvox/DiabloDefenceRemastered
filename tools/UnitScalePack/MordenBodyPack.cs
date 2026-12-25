using System.Text.Json.Nodes;
using DiabloAssetImporter.Imaging;
using DiabloDefenceRemastered.Core.Art;

// 모르덴의 온몸 동작. 작업 폴더의 <구간>/d<방향>_<장>.png 를 순서표(seg.json: [이름, 동작, 첫 장, 장 수, 장 간격]…)대로 한 시트에 묶는다.
internal static class MordenBodyPack
{
    public static int Build(string work, string order, string output, CryptSheet? sheet = null)
    {
        var cells = new List<(string Name, int Index)>();
        foreach (var segment in JsonNode.Parse(File.ReadAllText(order))!.AsArray())
            for (int i = 0; i < segment![3]!.GetValue<int>(); i++) cells.Add((segment[0]!.GetValue<string>(), i));
        var spec = sheet ?? CryptSheet.Morden;
        if (cells.Count != spec.Frames) throw new InvalidDataException($"{order}: {cells.Count}장 ≠ {spec.Frames}장");
        // 뿔이 한쪽 어깨에만 있어 반전하면 자리가 바뀌므로 여덟 방향을 모두 그렸다.
        CryptCombatPack.Write(output, spec, (dir, frame) =>
        {
            var cell = Png.Decode(File.ReadAllBytes(Path.Combine(work, cells[frame].Name, $"d{dir}_{cells[frame].Index:000}.png")));
            // 활을 높이 드는 동작만 위로 더 큰 칸에 그렸다. 나머지는 발 자리가 같도록 위를 비워 맞춘다.
            if (sheet is not null && cell.Height < spec.Height)
            {
                var tall = new RgbaImage(spec.Width, spec.Height);
                cell.Pixels.CopyTo(tall.Pixels, (spec.Height - cell.Height) * spec.Width * 4);
                cell = tall;
            }
            if (cell.Width != spec.Width || cell.Height != spec.Height) throw new InvalidDataException($"{cells[frame]} d{dir} 칸 크기");
            return cell;
        }, views: 8);
        return 0;
    }
}
