using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Enemies;

namespace DiabloDefenceRemastered.Tests.Art;

/// <summary>아르켄 연타의 지팡이: 그림과 판정이 함께 읽는 표와, 표에서 잰 사거리 상수가 서로 맞는지.</summary>
public sealed class RoyalStaffTests
{
    private const float HeroRadius = 14f, Dt = 1f / 60f;

    private static IEnumerable<Vector2> Directions()
    {
        for (int i = 0; i < 32; i++)
        {
            var (sin, cos) = MathF.SinCos(i * MathF.PI / 16f);
            yield return new Vector2(cos, sin);
        }
    }

    /// <summary>왕이 내딛지 않고 휘둘렀을 때 그 타격이 닿는 가장 먼 정면 거리.</summary>
    private static float Farthest(Vector2 dir, int strike)
    {
        for (int d = 260; d > 0; d--)
            for (int tick = -36; tick <= 160; tick++)
            {
                float now = tick * Dt;
                if (RoyalStaff.Strike(now) == strike && RoyalStaff.Touches(Vector2.Zero, 1f, dir, now - Dt, now, dir * d, HeroRadius)) return d;
            }
        return 0f;
    }

    [Fact]
    public void Ranges_match_what_the_staff_actually_touches()
    {
        foreach (var dir in Directions())
        {
            Assert.All(new[] { 1, 2, 3 }, strike => Assert.True(Farthest(dir, strike) >= RoyalStaff.Stand(dir), $"{dir} {strike}타"));
            Assert.InRange(RoyalStaff.Reach(dir) - Farthest(dir, 3), -8f, 12f);
        }
    }

    [Fact]
    public void Nothing_behind_the_king_or_between_strikes_is_touched()
    {
        foreach (var dir in Directions())
            for (int tick = -36; tick <= 160; tick++)
            {
                float now = tick * Dt;
                Assert.False(RoyalStaff.Touches(Vector2.Zero, 1f, dir, now - Dt, now, -dir * 60f, HeroRadius), $"{dir} {now:0.00}초");
                if (RoyalStaff.Strike(now) == 0 && RoyalStaff.Strike(now - Dt) == 0)
                    Assert.False(RoyalStaff.Touches(Vector2.Zero, 1f, dir, now - Dt, now, dir * RoyalStaff.Stand(dir), HeroRadius));
            }
    }

    [Fact]
    public void Mirrored_directions_mirror_the_staff()
    {
        foreach (var dir in Directions().Where(d => RoyalStaff.Row(d, out bool flip) is > 0 and < 4 && !flip))
            for (int f = 0; f < CryptSheet.Combo.Frames; f++)
            {
                float t = (f - 7) * RoyalStaff.FrameTime;
                var (a, b) = (RoyalStaff.At(t, dir, f), RoyalStaff.At(t, dir with { X = -dir.X }, f));
                Assert.InRange(MathF.Abs(a.Orb.X + b.Orb.X) + MathF.Abs(a.Orb.Y - b.Orb.Y), 0f, .05f);
                Assert.InRange(MathF.Abs(a.Along.X + b.Along.X) + MathF.Abs(a.Along.Y - b.Along.Y), 0f, .05f);
            }
    }
}
