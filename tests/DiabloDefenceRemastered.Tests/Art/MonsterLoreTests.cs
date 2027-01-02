using DiabloDefenceRemastered.Core.Defs;
using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Art;

public sealed class MonsterLoreTests
{
    [Fact]
    public void ChaptersCoverEnemiesAndSummonsOnce()
    {
        var ids = MonsterLore.Chapters.SelectMany(c => c.Entries).Select(e => e.EnemyId).ToArray();
        Assert.Equal(ids.Length, ids.Distinct().Count());
        // 대장의 사슬에 묶인 셋은 대장의 쪽에서 함께 다룬다.
        Assert.Equal(RealArtDefs.Defs.Enemies.All.Select(e => e.Id).Where(id => id != "captain_thrall").Order(), ids.Order());
    }

    [Fact]
    public void EveryRecordHasArtAndText()
    {
        foreach (var entry in MonsterLore.Chapters.SelectMany(chapter => chapter.Entries))
        {
            // 페이즈마다 그림이 하나씩 있다. 두 번째부터는 이름_2.png 다.
            for (var i = 0; i < entry.Tactics.Length; i++)
            {
                var path = Path.Combine(RealData.Dir, "..", "OwnAssets", "ui", "lore", entry.EnemyId + (i > 0 ? $"_{i + 1}" : "") + ".png");
                Assert.True(File.Exists(path), path);
            }
            // 두 문단, 다섯 줄까지가 전투 요령 위 칸에 들어간다. 빈 줄은 문단 사이 하나뿐이다.
            Assert.InRange(entry.Lines.Count(line => line.Length > 0), 1, 5);
            Assert.Single(entry.Lines, string.IsNullOrWhiteSpace);
            Assert.NotEqual("", entry.Lines[0]);
            Assert.NotEqual("", entry.Lines[^1]);
            Assert.NotEmpty(entry.Tactics);
            // 요령은 한 줄에 열일곱 자쯤, 석 줄까지다. 그 아래에는 저항이 놓인다.
            Assert.All(entry.Tactics, tactic => Assert.InRange(tactic.Trim().Length, 1, 60));
        }
    }
}
