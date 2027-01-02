using System.Runtime.InteropServices;

namespace DiabloDefenceRemastered.Core.Assets;

/// <summary>
/// 그림에서 불투명한(알파 ≥ 77) 자리를 16px 칸마다 상자 하나로 적어 둔 표. 시체가 재로 부서질 때 몸이 그림 칸 어디에 있는지 알아야 하는데,
/// 그때 그래픽 메모리에서 되읽으면 한 장이 60ms 멈췄다(2027-01-02 측정). 그림을 풀 때 작업 스레드에서 미리 만든다.
/// </summary>
public sealed class OpaqueMap
{
    private const int Cell = 16;
    private const uint Solid = 77u << 24;
    private const ushort Empty = 0x000F;   // 왼쪽(15)이 오른쪽(0)보다 크다
    private readonly int _cols, _rows;
    private readonly ushort[] _cells;      // 왼쪽 | 위 | 오른쪽 | 아래, 4비트씩

    public OpaqueMap(byte[] rgba, int width, int height)
    {
        (_cols, _rows) = ((width + Cell - 1) / Cell, (height + Cell - 1) / Cell);
        _cells = new ushort[_cols * _rows];
        var pixels = MemoryMarshal.Cast<byte, uint>(rgba);
        for (var cy = 0; cy < _rows; cy++)
            for (var cx = 0; cx < _cols; cx++)
            {
                int l = Cell, t = Cell, r = -1, b = -1;
                for (var y = 0; y < Cell && cy * Cell + y < height; y++)
                {
                    var row = pixels.Slice((cy * Cell + y) * width + cx * Cell, Math.Min(Cell, width - cx * Cell));
                    var first = row.IndexOfAnyInRange(Solid, uint.MaxValue);
                    if (first < 0) continue;
                    (l, r) = (Math.Min(l, first), Math.Max(r, row.LastIndexOfAnyInRange(Solid, uint.MaxValue)));
                    (t, b) = (Math.Min(t, y), y);
                }
                _cells[cy * _cols + cx] = r < 0 ? Empty : (ushort)(l | t << 4 | r << 8 | b << 12);
            }
    }

    /// <summary><paramref name="src"/> 안의 불투명한 상자(그림 px, 오른쪽·아래는 바깥). 없으면 null.</summary>
    public RectI? Find(RectI src)
    {
        int l = int.MaxValue, t = int.MaxValue, r = -1, b = -1;
        for (var cy = Math.Max(0, src.Y0 / Cell); cy < _rows && cy * Cell < src.Y1; cy++)
            for (var cx = Math.Max(0, src.X0 / Cell); cx < _cols && cx * Cell < src.X1; cx++)
            {
                var c = _cells[cy * _cols + cx];
                if (c == Empty) continue;
                var (x0, y0) = (Math.Max(src.X0, cx * Cell + (c & 15)), Math.Max(src.Y0, cy * Cell + (c >> 4 & 15)));
                var (x1, y1) = (Math.Min(src.X1, cx * Cell + (c >> 8 & 15) + 1), Math.Min(src.Y1, cy * Cell + (c >> 12) + 1));
                if (x1 <= x0 || y1 <= y0) continue;
                (l, t, r, b) = (Math.Min(l, x0), Math.Min(t, y0), Math.Max(r, x1), Math.Max(b, y1));
            }
        return r < 0 ? null : new RectI(l, t, r, b);
    }
}
