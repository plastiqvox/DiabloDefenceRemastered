using DiabloDefenceRemastered.Core.Art;

namespace DiabloDefenceRemastered.Tests.Art;

/// <summary>
/// 2026-11-29 사용자 "주인공 허리에 등불이 있다고 생각하고, 광원을 내서 시야를 밝히는 식으로 — 이 광원에 의해 그림자": 등불 자리(<see cref="HeroLantern"/>).
/// </summary>
public class HeroLanternTests
{
    /// <summary>옆 방향은 바라보는 방향과 바닥 공간(세로 ×2)에서 직각이고, 등불은 발에서 바닥 공간 <see cref="HeroLantern.Side"/> 만큼 떨어진다.</summary>
    [Fact]
    public void SideDir_PerpendicularOnGround_PosAtSideDistance()
    {
        var foot = new Vector2(500f, 300f);
        foreach (var facing in new[] { new Vector2(0f, 1f), new Vector2(1f, 0f), Vector2.Normalize(new Vector2(-1f, 0.5f)), Vector2.Normalize(new Vector2(0.7f, -0.3f)) })
        {
            var side = HeroLantern.SideDir(facing);
            var g = new Vector2(side.X, side.Y * 2f);
            Assert.Equal(1f, g.Length(), 3);
            Assert.Equal(0f, Vector2.Dot(Vector2.Normalize(new Vector2(facing.X, facing.Y * 2f)), g), 3);
            var off = HeroLantern.Pos(foot, side) - foot;
            Assert.Equal(HeroLantern.Side, new Vector2(off.X, off.Y * 2f).Length(), 3);
        }
        Assert.Equal(new Vector2(1f, 0f), HeroLantern.SideDir(Vector2.Zero));   // 방향 없음 = 화면 오른쪽
        Assert.True(HeroLantern.Height > 0f);                                  // 높이가 있어야 셰이더가 3D 거리·긴 그림자를 쓴다
    }

    /// <summary>일렁임은 은은하게(±4% 안)·결정적(같은 틱 = 같은 값).</summary>
    [Fact]
    public void Flicker_Subtle_Deterministic()
    {
        for (var t = 0; t < 600; t++)
        {
            var k = HeroLantern.Flicker(t);
            Assert.InRange(k, 0.96f, 1.04f);
            Assert.Equal(k, HeroLantern.Flicker(t));
        }
    }
}
