using System.Text.Json;
using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Art;

/// <summary>숲길에 고인 물(<c>sky.json</c> 의 <c>water</c>)이 물 그림과 길에 맞는지. <c>tools/Room3D/forest.py --water</c> 가 둘을 함께 쓴다.</summary>
public sealed class StillWaterSheetTests
{
    private static readonly string Own = Path.Combine(RealData.RepoRoot(), "src", "DiabloDefenceRemastered", "OwnAssets");

    private readonly record struct Pool(Vector2 At, int U, int V, int Wide, int High)
    {
        public bool Overlaps(Pool o) => U < o.U + o.Wide && o.U < U + Wide && V < o.V + o.High && o.V < V + High;
    }

    private static (JsonElement Note, List<Pool> Pools, Int2 Sheet) Read()
    {
        using var sky = JsonDocument.Parse(File.ReadAllText(Path.Combine(Own, "r3d", "forest_road", "sky.json")));
        var note = sky.RootElement.GetProperty("water").Clone();
        List<Pool> pools = [];
        foreach (var p in note.GetProperty("pools").EnumerateArray())
        {
            var (at, cut) = (p.GetProperty("at"), p.GetProperty("cut"));
            pools.Add(new(new(at[0].GetSingle(), at[1].GetSingle()), cut[0].GetInt32(), cut[1].GetInt32(), cut[2].GetInt32(), cut[3].GetInt32()));
        }
        return (note, pools, PngHeader.Read(Path.Combine(Own, note.GetProperty("map").GetString()!["own/".Length..])));
    }

    /// <summary>웅덩이 네모가 그림 밖으로 나가거나 겹치면 옆 웅덩이의 물이 묻어난다.</summary>
    [Fact]
    public void Puddles_are_cut_from_the_sheet_without_overlapping()
    {
        var (note, pools, sheet) = Read();
        Assert.True(note.GetProperty("texel").GetSingle() > 0f && note.GetProperty("depth").GetSingle() > 0f && note.GetProperty("afar").GetSingle() > 0f);
        Assert.NotEmpty(pools);
        for (var i = 0; i < pools.Count; i++)
        {
            var p = pools[i];
            Assert.True(p is { U: >= 0, V: >= 0, Wide: > 8, High: > 8 } && p.U + p.Wide <= sheet.X && p.V + p.High <= sheet.Y, $"{i}: {p} / {sheet}");
            for (var k = 0; k < i; k++) Assert.False(p.Overlaps(pools[k]), $"{i} 와 {k}");
        }
    }

    /// <summary>발을 디디면 물결이 번지는 물이다. 길을 다시 구워 자리가 어긋나면 걸어 들어갈 수 없는 데에 놓인다.</summary>
    [Fact]
    public void Every_puddle_lies_where_the_hero_can_walk()
    {
        var (note, pools, _) = Read();
        var half = note.GetProperty("texel").GetSingle() * 0.5f / MathF.Sqrt(2f);   // 그림의 가로와 세로는 화면 축이라 칸 축과 45° 어긋나 있다
        var arena = RealData.World(RealData.Map("forest_road")).World.Arena!;
        Assert.All(pools, p =>
        {
            var middle = p.At + new Vector2(p.Wide + p.High, p.High - p.Wide) * half;
            Assert.True(arena.IsWalkable((int)MathF.Round(middle.X), (int)MathF.Round(middle.Y)), $"{middle}");
        });
    }
}
