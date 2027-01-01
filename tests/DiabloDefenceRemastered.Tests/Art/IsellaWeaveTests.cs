using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Art;

/// <summary>이셀라와 무덤지기의 천과 머리카락이 덧칠 그림을 바르게 나눠 쓰는지. 자리가 겹치면 한 가닥의 색이 다른 가닥에 묻어난다.</summary>
public sealed class IsellaWeaveTests
{
    private static byte[] Own(string file) => File.ReadAllBytes(Path.Combine(RealData.RepoRoot(), "src", "DiabloDefenceRemastered", "OwnAssets", file["own/".Length..]));

    [Theory]
    [InlineData(IsellaRig.File, IsellaRig.PaintFile)]
    [InlineData(GraveBody.File, GraveBody.PaintFile)]
    public void Every_piece_of_cloth_and_hair_owns_its_place_on_the_painting(string body, string painting)
    {
        var paint = FleshSkin.Read(Own(painting));
        Assert.Equal(IsellaRig.Directions, paint.Length);
        Assert.All(paint, p => Assert.Equal((paint[0].Width, paint[0].Height, FleshSkin.LevelCount(p.Width, p.Height)), (p.Width, p.Height, p.Levels.Length)));

        var rig = IsellaRig.Read(new MemoryStream(Own(body)));
        var weave = new IsellaWeave(rig);
        var corners = new IsellaWeave.Corner[weave.Points];
        weave.Dress(corners);

        // 면으로 이어진 꼭짓점끼리 한 조각이다.
        var piece = Enumerable.Range(0, corners.Length).ToArray();
        int Root(int i) => piece[i] == i ? i : piece[i] = Root(piece[i]);
        for (int i = 0; i < weave.Facets.Length; i += 3)
            (piece[Root(weave.Facets[i])], piece[Root(weave.Facets[i + 1])]) = (Root(weave.Facets[i + 2]), Root(weave.Facets[i + 2]));
        var boxes = Enumerable.Range(0, corners.Length).Where(i => corners[i].Part < 18.5f).GroupBy(Root)
            .Select(g => (Low: g.Aggregate(Vector2.One, (m, i) => Vector2.Min(m, corners[i].Own)), High: g.Aggregate(Vector2.Zero, (m, i) => Vector2.Max(m, corners[i].Own)))).ToArray();

        Assert.Equal(rig.Sheets.Length + rig.Locks.Length * IsellaWeave.Strings.Length, boxes.Length);
        foreach (var (low, high) in boxes)
        {
            Assert.True(low is { X: > 0f, Y: > 0f } && high is { X: < 1f, Y: < 1f }, $"{low} {high}");
            Assert.True(high.X - low.X > .005f && high.Y - low.Y > .2f, $"{low} {high}");
        }
        for (int i = 0; i < boxes.Length; i++)
            for (int j = 0; j < i; j++)
                Assert.False(boxes[i].Low.X < boxes[j].High.X && boxes[j].Low.X < boxes[i].High.X && boxes[i].Low.Y < boxes[j].High.Y && boxes[j].Low.Y < boxes[i].High.Y, $"{i}와 {j}가 겹친다");
    }
}
