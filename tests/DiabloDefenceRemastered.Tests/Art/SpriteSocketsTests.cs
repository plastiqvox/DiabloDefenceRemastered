using System.Security.Cryptography;
using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Assets;
using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Art;

/// <summary>3D를 붙이는 자리표(<c>OwnAssets/rigs</c>)가 지금 그림에서 뽑은 것인지 본다.</summary>
public sealed class SpriteSocketsTests
{
    private static readonly string Own = Path.Combine(RealData.RepoRoot(), "src", "DiabloDefenceRemastered", "OwnAssets");

    public static TheoryData<string> Units => [.. Directory.GetFiles(Path.Combine(Own, "rigs"), "*.json").Select(p => Path.GetFileNameWithoutExtension(p)!)];

    [Theory]
    [MemberData(nameof(Units))]
    public void Every_cell_of_the_current_art_has_a_socket(string unit)
    {
        string redo = $"자리표가 지금 그림과 다르다. 다시 뽑는다: dotnet run --project tools/SpriteSockets -c Release -- tools/SpriteSockets/{unit}.json src/DiabloDefenceRemastered/OwnAssets <검수 폴더>";
        var map = SocketMap.Read(Path.Combine(Own, "rigs", unit + ".json"));
        Assert.Equal(unit, map.Unit);
        Assert.Equal(4, map.Flesh.Count);
        Assert.NotEmpty(map.Sheets);

        // 묶음 그림은 자세 시트이거나 remaster 폴더의 유닛 그림이다.
        foreach (var art in map.Sheets.Where(s => s.Action.Length > 0).GroupBy(s => s.File))
        {
            string name = art.Key["own/".Length..], source = Path.Combine(Own, "remaster", "own", name);
            if (!File.Exists(source + ".json")) source = Path.Combine(Own, name);
            var meta = SpriteMeta.Read(source + ".json");
            Assert.True(meta.Actions.Keys.Order().SequenceEqual(art.Select(s => s.Action).Order()), $"{name} 동작 목록. {redo}");
            string hash = Hash(Enumerable.Range(0, meta.Pages.Count).Select(i => SpriteMeta.PageFile(source + ".png", i)));
            foreach (var sheet in art)
            {
                Assert.True(meta.Actions[sheet.Action].Frames == sheet.Poses, $"{name}/{sheet.Action} {meta.Actions[sheet.Action].Frames}장, 자리표 {sheet.Poses}장. {redo}");
                Assert.True(hash == sheet.Sha256, $"{name} 그림이 바뀜. {redo}");
            }
        }
        foreach (var sheet in map.Sheets.Where(s => s.Action.Length == 0))
            Assert.True(Hash([Path.Combine(Own, sheet.File["own/".Length..])]) == sheet.Sha256, $"{sheet.File} 그림이 바뀜. {redo}");

        foreach (var sheet in map.Sheets)
        {
            Assert.Equal(sheet.Poses * 16, sheet.Points.Length);
            // 발보다 위, 칸 안의 자리다.
            for (int i = 0; i < sheet.Points.Length; i += 2)
                Assert.True(Math.Abs(sheet.Points[i]) < 100 && sheet.Points[i + 1] is < 0 and > -200, $"{sheet.File}/{sheet.Action} {i / 16}/{i / 2 % 8} ({sheet.Points[i]}, {sheet.Points[i + 1]})");
        }
    }

    private static string Hash(IEnumerable<string> files)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var file in files) sha.AppendData(File.ReadAllBytes(file));
        return Convert.ToHexString(sha.GetHashAndReset());
    }
}
