using System.Buffers.Binary;
using DiabloAssetImporter.Imaging;

// exe에서 추출한 8비트 색인 PNG를 RGBA로 푼다. 기존 가져오기 도구의 PNG 읽기는 바꾸지 않는다.
internal static class IndexedPng
{
    public static RgbaImage Decode(byte[] png)
    {
        if (png.Length < 33 || png[25] != 3) return Png.Decode(png);
        if (png[24] != 8 || png[28] != 0) throw new InvalidDataException("색인 PNG는 8비트·인터레이스 없음만 지원한다");
        byte[] palette = [], alpha = [];
        for (var at = 8; at + 12 <= png.Length;)
        {
            var length = checked((int)BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(at)));
            if (length > png.Length - at - 12) throw new InvalidDataException("PNG 청크가 짧다");
            var type = System.Text.Encoding.ASCII.GetString(png, at + 4, 4);
            if (type == "PLTE") palette = png.AsSpan(at + 8, length).ToArray();
            if (type == "tRNS") alpha = png.AsSpan(at + 8, length).ToArray();
            at += length + 12;
        }
        if (palette.Length == 0 || palette.Length % 3 != 0) throw new InvalidDataException("PNG 팔레트 오류");
        // 색인·8비트 회색은 동일한 1바이트 필터 구조다. 메모리 안에서만 회색으로 읽어 필터 해제를 재사용한다.
        // Png.Decode는 CRC를 읽지 않으며, 이 임시 바이트는 파일로 저장하지 않는다.
        var indices = (byte[])png.Clone(); indices[25] = 0;
        var image = Png.Decode(indices);
        for (var i = 0; i < image.Pixels.Length; i += 4)
        {
            var index = image.Pixels[i]; var p = index * 3;
            if (p + 2 >= palette.Length) throw new InvalidDataException("PNG 색인이 팔레트 밖이다");
            image.Pixels[i] = palette[p]; image.Pixels[i + 1] = palette[p + 1]; image.Pixels[i + 2] = palette[p + 2];
            image.Pixels[i + 3] = index < alpha.Length ? alpha[index] : (byte)255;
        }
        return image;
    }
}
