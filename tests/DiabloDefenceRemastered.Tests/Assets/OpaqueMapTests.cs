using DiabloDefenceRemastered.Core.Assets;
using DiabloDefenceRemastered.Core.Common;

namespace DiabloDefenceRemastered.Tests.Assets;

public class OpaqueMapTests
{
    private const int Width = 133, Height = 90;

    /// <summary>알파 77 부터 불투명. 한 점씩 훑은 것과 같아야 하고, 칸(16px) 중간을 자른 자리에서는 그 칸만큼만 넉넉할 수 있다.</summary>
    [Fact]
    public void Find_MatchesAFullScan()
    {
        var random = new Random(7);
        var rgba = new byte[Width * Height * 4];
        for (var blob = 0; blob < 12; blob++)
        {
            var (cx, cy, size) = (random.Next(Width), random.Next(Height), random.Next(1, 9));
            for (var y = Math.Max(0, cy - size); y < Math.Min(Height, cy + size); y++)
                for (var x = Math.Max(0, cx - size); x < Math.Min(Width, cx + size); x++)
                    rgba[(y * Width + x) * 4 + 3] = (byte)random.Next(60, 95);
        }
        var map = new OpaqueMap(rgba, Width, Height);

        Assert.Equal(Scan(new RectI(0, 0, Width, Height)), map.Find(new RectI(0, 0, Width, Height)));
        for (var y = 0; y < Height; y += 16)
            for (var x = 0; x < Width; x += 16)
            {
                var cell = new RectI(x, y, Math.Min(Width, x + 32), Math.Min(Height, y + 16));
                Assert.Equal(Scan(cell), map.Find(cell));
            }
        for (var i = 0; i < 200; i++)
        {
            var (x, y) = (random.Next(Width - 20), random.Next(Height - 20));
            var cut = new RectI(x, y, random.Next(x + 1, Width + 1), random.Next(y + 1, Height + 1));
            if (Scan(cut) is not { } exact) continue;
            var found = Assert.NotNull(map.Find(cut));
            Assert.InRange(exact.X0 - found.X0, 0, 15);
            Assert.InRange(exact.Y0 - found.Y0, 0, 15);
            Assert.InRange(found.X1 - exact.X1, 0, 15);
            Assert.InRange(found.Y1 - exact.Y1, 0, 15);
        }

        RectI? Scan(RectI at)
        {
            int l = int.MaxValue, t = int.MaxValue, r = -1, b = -1;
            for (var y = at.Y0; y < at.Y1; y++)
                for (var x = at.X0; x < at.X1; x++)
                    if (rgba[(y * Width + x) * 4 + 3] >= 77) (l, t, r, b) = (Math.Min(l, x), Math.Min(t, y), Math.Max(r, x + 1), Math.Max(b, y + 1));
            return r < 0 ? null : new RectI(l, t, r, b);
        }
    }

    [Fact]
    public void Find_IsNull_WhereNothingIsDrawn() => Assert.Null(new OpaqueMap(new byte[32 * 32 * 4], 32, 32).Find(new RectI(0, 0, 32, 32)));
}
