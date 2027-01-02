using System.Xml.Linq;
using DiabloDefenceRemastered.Core.Assets;
using DiabloDefenceRemastered.Core.Data.Loading;
using DiabloDefenceRemastered.Core.Modules;
using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Assets;

/// <summary>
/// 빌드에서 빼는 옛 그림(csproj 의 <c>UnusedArt</c>)을 실제 정의가 쓰지 않는지 본다.
/// 빠진 리마스터 그림은 오류 없이 원작 1배 그림으로 읽히므로, 실행해서는 알아채기 어렵다.
/// </summary>
public sealed class UnusedArtTests
{
    private const string Prefix = @"$(DdrAssetDir)\remaster\";

    private static List<string> Patterns()
    {
        var project = XDocument.Load(Path.Combine(RealData.RepoRoot(), "src", "DiabloDefenceRemastered", "DiabloDefenceRemastered.csproj"));
        var list = Assert.Single(project.Descendants("UnusedArt")).Value.Split(';');
        // 끝에만 별이 있는 꼴이라 앞부분 비교로 충분하다
        return [.. list.Select(p =>
        {
            Assert.StartsWith(Prefix, p, StringComparison.Ordinal);
            var start = p[Prefix.Length..].TrimEnd('*').Replace('\\', '/');
            Assert.DoesNotContain('*', start);
            return start;
        })];
    }

    [Fact]
    public void ExcludedArt_IsNotReachedByAnyEnemyHeroStageOrWeapon()
    {
        var ctx = GameModules.CreateContext();
        var data = DataLoader.Load(RealData.Dir, ctx.Parts, ctx.Validators);
        Assert.False(data.HasErrors, string.Join("\n", data.Errors));
        var patterns = Patterns();
        Assert.NotEmpty(patterns);

        var names = DefAssetNames.For(data.Defs, data.Defs.Maps.All.Select(m => ArenaLayout.Expand(m)).ToList());
        var used = names.Where(n => n.Owner is not null && patterns.Any(p => n.File.StartsWith(p, StringComparison.Ordinal)))
            .Select(n => $"{n.File} ← {n.Owner!.Id}");
        Assert.Empty(used);
    }
}
