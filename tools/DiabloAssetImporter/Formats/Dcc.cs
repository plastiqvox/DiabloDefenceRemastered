using System.Buffers.Binary;

namespace DiabloAssetImporter.Formats;

/// <summary>DCC 한 방향을 푼 결과: 방향 상자(모든 프레임을 덮는 사각형, 원점 기준) 크기의 색인 그림 프레임들. 색인 0 = 투명.</summary>
internal sealed record DccDirection(int BoxX, int BoxY, int Width, int Height, IReadOnlyList<IndexedImage> Frames);

/// <summary>
/// 디아블로 2 DCC 그림 해석기(2026-11-17 — 디아2 주문 그림 가져오기). 형식은 공개 문서(Paul Siramy "DCC file format")를 따른다:
/// 파일 머리 → 방향마다 비트 흐름(낮은 비트부터) — 방향 머리·프레임 머리 → 셀(4×4) 단위 두 단계 복원
/// ① 셀마다 쓰는 색 넷을 쌓는 "픽셀 버퍼"(같은 셀·바뀐 칸 마스크·색 변위) ② 프레임마다 셀을 그 색 넷의 1~2비트 색인으로 채움(앞 프레임과 같으면 복사).
/// 방향 상자 크기로 내보내 프레임끼리 원점이 같다(애니메이션이 흔들리지 않게).
/// </summary>
internal static class Dcc
{
    private static readonly int[] BitTable = [0, 1, 2, 4, 6, 8, 10, 12, 14, 16, 20, 24, 26, 28, 30, 32];

    public static (int Directions, int FramesPerDir) Header(ReadOnlySpan<byte> file)
    {
        if (file.Length < 15 || file[0] != 0x74) throw new InvalidDataException("DCC 서명(0x74)이 아니다");
        return (file[2], (int)BinaryPrimitives.ReadUInt32LittleEndian(file[3..]));
    }

    public static IReadOnlyList<DccDirection> Decode(byte[] file)
    {
        var (dirs, frames) = Header(file);
        var list = new List<DccDirection>(dirs);
        for (var d = 0; d < dirs; d++)
        {
            var offset = (int)BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(15 + d * 4));
            list.Add(DecodeDirection(file, offset, frames));
        }
        return list;
    }

    private sealed class Bits(byte[] data, long startBit)
    {
        private long _pos = startBit;
        public long Position => _pos;

        public int Read(int count)
        {
            var v = 0;
            for (var i = 0; i < count; i++)
            {
                var byteIndex = (int)(_pos >> 3);
                if (byteIndex >= data.Length) throw new InvalidDataException("DCC 비트 흐름이 파일 끝을 넘었다");
                if ((data[byteIndex] >> (int)(_pos & 7) & 1) != 0) v |= 1 << i;
                _pos++;
            }
            return v;
        }

        public int ReadSigned(int count)
        {
            if (count == 0) return 0;
            var v = Read(count);
            return (v & (1 << (count - 1))) != 0 ? v - (1 << count) : v;
        }

        public void Skip(long bits) => _pos += bits;
        public void AlignByte() => _pos = (_pos + 7) & ~7L;
    }

    private sealed record FrameHead(int Width, int Height, int XMin, int YMin, int OptionalBytes);

    private sealed class Cell
    {
        public int X0, Y0, W, H;
    }

    private sealed class PbEntry
    {
        public readonly int[] Val = new int[4];
        public int Frame, CellIndex;
    }

    private static DccDirection DecodeDirection(byte[] file, int offset, int frameCount)
    {
        var bs = new Bits(file, (long)offset * 8);
        bs.Read(32);                                  // outSizeCoded
        var compression = bs.Read(2);
        var variable0Bits = BitTable[bs.Read(4)];
        var widthBits = BitTable[bs.Read(4)];
        var heightBits = BitTable[bs.Read(4)];
        var xOffsetBits = BitTable[bs.Read(4)];
        var yOffsetBits = BitTable[bs.Read(4)];
        var optionalBits = BitTable[bs.Read(4)];
        var codedBits = BitTable[bs.Read(4)];

        var heads = new FrameHead[frameCount];
        for (var f = 0; f < frameCount; f++)
        {
            bs.Read(variable0Bits);
            var w = bs.Read(widthBits);
            var h = bs.Read(heightBits);
            var x = bs.ReadSigned(xOffsetBits);
            var y = bs.ReadSigned(yOffsetBits);
            var opt = bs.Read(optionalBits);
            bs.Read(codedBits);
            var bottomUp = bs.Read(1) != 0;
            if (bottomUp) throw new InvalidDataException("아래에서 위로 쌓인 DCC 프레임은 지원하지 않는다");
            heads[f] = new FrameHead(w, h, x, y - h + 1, opt);
        }
        if (heads.Any(h => h.OptionalBytes > 0))
        {
            bs.AlignByte();
            bs.Skip(heads.Sum(h => (long)h.OptionalBytes) * 8);
        }

        var equalCellsSize = (compression & 2) != 0 ? bs.Read(20) : 0;
        var pixelMaskSize = bs.Read(20);
        int encodingTypeSize = 0, rawPixelSize = 0;
        if ((compression & 1) != 0)
        {
            encodingTypeSize = bs.Read(20);
            rawPixelSize = bs.Read(20);
        }
        var palette = new List<int>(256);
        for (var i = 0; i < 256; i++)
            if (bs.Read(1) != 0) palette.Add(i);

        var start = bs.Position;
        var equalCells = new Bits(file, start);
        var pixelMask = new Bits(file, start + equalCellsSize);
        var encodingType = new Bits(file, start + equalCellsSize + pixelMaskSize);
        var rawPixel = new Bits(file, start + equalCellsSize + pixelMaskSize + encodingTypeSize);
        var pixelCode = new Bits(file, start + equalCellsSize + pixelMaskSize + encodingTypeSize + rawPixelSize);

        // 방향 상자
        var boxX = heads.Min(h => h.XMin);
        var boxY = heads.Min(h => h.YMin);
        var boxW = heads.Max(h => h.XMin + h.Width) - boxX;
        var boxH = heads.Max(h => h.YMin + h.Height) - boxY;
        var dirCellsW = 1 + (boxW - 1) / 4;
        var dirCellsH = 1 + (boxH - 1) / 4;

        // 프레임 셀 배치(방향 좌표)
        var frameCells = new List<Cell[]>(frameCount);
        var frameCellsW = new int[frameCount];
        var frameCellsH = new int[frameCount];
        for (var f = 0; f < frameCount; f++)
        {
            var h = heads[f];
            var ws = Split(h.Width, 4 - (h.XMin - boxX) % 4);
            var hs = Split(h.Height, 4 - (h.YMin - boxY) % 4);
            frameCellsW[f] = ws.Count;
            frameCellsH[f] = hs.Count;
            var cells = new Cell[ws.Count * hs.Count];
            var cy = h.YMin - boxY;
            for (var j = 0; j < hs.Count; j++)
            {
                var cx = h.XMin - boxX;
                for (var i = 0; i < ws.Count; i++)
                {
                    cells[j * ws.Count + i] = new Cell { X0 = cx, Y0 = cy, W = ws[i], H = hs[j] };
                    cx += ws[i];
                }
                cy += hs[j];
            }
            frameCells.Add(cells);
        }

        // ① 픽셀 버퍼
        var cellBuffer = new PbEntry?[dirCellsW * dirCellsH];
        var entries = new List<PbEntry>();
        Span<int> read = stackalloc int[4];
        for (var f = 0; f < frameCount; f++)
        {
            var h = heads[f];
            var cellX0 = (h.XMin - boxX) / 4;
            var cellY0 = (h.YMin - boxY) / 4;
            for (var y = 0; y < frameCellsH[f]; y++)
                for (var x = 0; x < frameCellsW[f]; x++)
                {
                    var cur = cellX0 + x + (cellY0 + y) * dirCellsW;
                    var mask = 0x0F;
                    var old = cellBuffer[cur];
                    if (old is not null)
                    {
                        var same = equalCellsSize > 0 && equalCells.Read(1) != 0;
                        if (same) continue;
                        mask = pixelMask.Read(4);
                    }
                    var count = System.Numerics.BitOperations.PopCount((uint)mask);
                    var rawEncoded = mask != 0 && encodingTypeSize > 0 && encodingType.Read(1) != 0;
                    read.Clear();
                    var last = 0;
                    var decoded = 0;
                    for (var i = 0; i < count; i++)
                    {
                        if (rawEncoded) read[i] = rawPixel.Read(8);
                        else
                        {
                            read[i] = last;
                            int d;
                            do { d = pixelCode.Read(4); read[i] += d; } while (d == 15);
                        }
                        if (read[i] == last) { read[i] = 0; break; }
                        last = read[i];
                        decoded++;
                    }
                    var e = new PbEntry { Frame = f, CellIndex = x + y * frameCellsW[f] };
                    var idx = decoded - 1;
                    for (var i = 0; i < 4; i++)
                    {
                        if ((mask & (1 << i)) != 0) e.Val[i] = idx >= 0 ? read[idx--] : 0;
                        else e.Val[i] = old!.Val[i];
                    }
                    cellBuffer[cur] = e;
                    entries.Add(e);
                }
        }
        foreach (var e in entries)
            for (var i = 0; i < 4; i++)
                e.Val[i] = e.Val[i] < palette.Count ? palette[e.Val[i]] : 0;

        // ② 프레임 만들기(방향 비트맵은 프레임 사이에 이어진다 — 같은 셀은 앞 프레임 자리에서 복사)
        var bitmap = new byte[boxW * boxH];
        var lastCell = new Cell?[dirCellsW * dirCellsH];
        var images = new List<IndexedImage>(frameCount);
        var pb = 0;
        for (var f = 0; f < frameCount; f++)
        {
            var h = heads[f];
            var cellX0 = (h.XMin - boxX) / 4;
            var cellY0 = (h.YMin - boxY) / 4;
            var cells = frameCells[f];
            for (var c = 0; c < cells.Length; c++)
            {
                var cell = cells[c];
                var cx = c % frameCellsW[f];
                var cy = c / frameCellsW[f];
                var dirCell = cellX0 + cx + (cellY0 + cy) * dirCellsW;
                var prev = lastCell[dirCell];
                if (pb >= entries.Count || entries[pb].Frame != f || entries[pb].CellIndex != c)
                {
                    // 바뀌지 않은 셀: 크기가 같으면 앞 자리에서 복사, 다르면 투명
                    if (prev is null || prev.W != cell.W || prev.H != cell.H) Fill(bitmap, boxW, cell, 0);
                    else Copy(bitmap, boxW, prev, cell);
                }
                else
                {
                    var e = entries[pb++];
                    if (e.Val[0] == e.Val[1]) Fill(bitmap, boxW, cell, (byte)e.Val[0]);
                    else
                    {
                        var nbits = e.Val[1] == e.Val[2] ? 1 : 2;
                        for (var y = 0; y < cell.H; y++)
                            for (var x = 0; x < cell.W; x++)
                                bitmap[(cell.Y0 + y) * boxW + cell.X0 + x] = (byte)e.Val[pixelCode.Read(nbits)];
                    }
                }
                lastCell[dirCell] = cell;
            }
            var img = new IndexedImage(boxW, boxH);
            // 이 프레임 상자 안만(밖은 투명)
            for (var y = 0; y < h.Height; y++)
                for (var x = 0; x < h.Width; x++)
                {
                    var bx = h.XMin - boxX + x;
                    var by = h.YMin - boxY + y;
                    var v = bitmap[by * boxW + bx];
                    img.Index[by * boxW + bx] = v;
                    img.Opaque[by * boxW + bx] = v != 0;
                }
            images.Add(img);
        }
        return new DccDirection(boxX, boxY, boxW, boxH, images);
    }

    /// <summary>
    /// 길이 <paramref name="len"/> 을 첫 칸 <paramref name="first"/>(1..4)·가운데 4·마지막으로 나눈 셀 폭들(문서 규칙 그대로 — 남는 1픽셀은 따로 셀을 만들지 않고
    /// 앞 셀이 흡수해 마지막 셀이 5 까지 될 수 있다).
    /// </summary>
    private static List<int> Split(int len, int first)
    {
        if (len - first <= 1) return [len];
        var tmp = len - first - 1;
        var n = 2 + tmp / 4;
        if (tmp % 4 == 0) n--;
        var list = new List<int>(n) { first };
        for (var i = 1; i < n - 1; i++) list.Add(4);
        list.Add(len - first - 4 * (n - 2));
        return list;
    }

    private static void Fill(byte[] bitmap, int stride, Cell c, byte v)
    {
        for (var y = 0; y < c.H; y++)
            Array.Fill(bitmap, v, (c.Y0 + y) * stride + c.X0, c.W);
    }

    private static void Copy(byte[] bitmap, int stride, Cell from, Cell to)
    {
        for (var y = 0; y < to.H; y++)
            Array.Copy(bitmap, (from.Y0 + y) * stride + from.X0, bitmap, (to.Y0 + y) * stride + to.X0, to.W);
    }
}
