using System.Buffers.Binary;

namespace DiabloAssetImporter.Formats;

/// <summary>
/// 디아블로 2 DC6 그림 해석기(2026-11-18 — 디아2 주문 아이콘 <c>data\global\ui\SPELLS\*Skillicon.DC6</c>). 공개 형식:
/// 머리 24바이트(판·플래그·인코딩·끝 표시·방향 수·방향당 프레임 수) → 프레임 위치표(uint32) → 프레임마다 머리 32바이트(뒤집힘·폭·높이·…·길이) + RLE.
/// RLE: 0x80 = 줄 끝(아래에서 위로), 0x80 비트가 켜진 바이트 = 그만큼 투명, 나머지 = 그만큼 색인 복사. 색인 0 도 칠한 칸이면 불투명.
/// </summary>
internal static class Dc6
{
    public static IReadOnlyList<IndexedImage> Decode(byte[] file)
    {
        if (file.Length < 24 || BinaryPrimitives.ReadInt32LittleEndian(file) != 6) throw new InvalidDataException("DC6 판 6 이 아니다");
        var dirs = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(16));
        var frames = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(20));
        var list = new List<IndexedImage>(dirs * frames);
        for (var i = 0; i < dirs * frames; i++)
        {
            var at = (int)BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(24 + i * 4));
            var flip = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(at));
            var w = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(at + 4));
            var h = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(at + 8));
            var len = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(at + 28));
            var img = new IndexedImage(Math.Max(1, w), Math.Max(1, h));
            var data = file.AsSpan(at + 32, len);
            int x = 0, y = flip == 0 ? h - 1 : 0, k = 0;
            while (k < data.Length)
            {
                var b = data[k++];
                if (b == 0x80) { x = 0; y += flip == 0 ? -1 : 1; continue; }
                if ((b & 0x80) != 0) { x += b & 0x7F; continue; }
                for (var n = 0; n < b && k < data.Length; n++)
                {
                    var c = data[k++];
                    if (x < w && y >= 0 && y < h)
                    {
                        img.Index[y * w + x] = c;
                        img.Opaque[y * w + x] = true;
                    }
                    x++;
                }
            }
            list.Add(img);
        }
        return list;
    }
}
