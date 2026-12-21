using DiabloDefenceRemastered.Core.Defs;
using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Art;

public sealed class MonsterLoreTests
{
    [Fact]
    public void OssuaryCoversEnemiesAndSummonsOnce()
    {
        var entries = MonsterLore.Chapters[0].Entries;
        var ids = entries.Select(e => e.EnemyId).ToArray();
        Assert.Equal(ids.Length, ids.Distinct().Count());
        Assert.Equal(RealArtDefs.Defs.Enemies.All.Select(e => e.Id).Order(), ids.Order());
    }

    [Fact]
    public void EveryRecordHasArtAndText()
    {
        foreach (var entry in MonsterLore.Chapters.SelectMany(chapter => chapter.Entries))
        {
            var path = Path.Combine(RealData.Dir, "..", "OwnAssets", "ui", "lore", entry.EnemyId + ".png");
            Assert.True(File.Exists(path), path);
            Assert.InRange(entry.Lines.Length, 1, 4);
            Assert.All(entry.Lines, line => Assert.False(string.IsNullOrWhiteSpace(line)));
            Assert.False(string.IsNullOrWhiteSpace(entry.Source));
            Assert.False(string.IsNullOrWhiteSpace(entry.Tactic));
        }
    }
}
