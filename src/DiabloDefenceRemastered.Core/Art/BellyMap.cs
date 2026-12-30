using System.Buffers.Binary;
using System.IO.Compression;

namespace DiabloDefenceRemastered.Core.Art;

/// <summary>
/// 모르덴의 배 지도(<c>own/bosses/morden_belly.map</c>). 온몸 동작의 장과 방향마다 살이 밀려도 되는 정도와 배의 자리를, 장마다 배가 달린 자리의 가속도를 담는다.
/// 동작 모형에서 뽑았다(tools/UnitScalePack README "모르덴의 배"). 길이는 모두 원화 px 이고 자리는 504×432 칸에서 잰다.
/// </summary>
public sealed class BellyMap
{
    public const string File = "own/bosses/morden_belly.map";
    /// <summary>지도 한 칸의 px.</summary>
    public const int Cell = 12;
    /// <summary>한 장의 가속도를 나눈 칸 수.</summary>
    public const int Beats = 4;
    private const uint Magic = 0x594C4C42;   // "BLLY"
    private const int Header = 24, Directions = 8;
    private const float Tilt = .5f, Rise = .8660254f;   // 위에서 30도로 내려다본다

    private readonly byte[] _loose;
    private readonly short[] _numbers;
    public int Frames { get; }
    public int Width { get; }
    public int Height { get; }

    private BellyMap(int frames, int width, int height, short[] numbers, byte[] loose) => (Frames, Width, Height, _numbers, _loose) = (frames, width, height, numbers, loose);

    public static BellyMap Read(byte[] file)
    {
        int Head(int i) => BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(4 + i * 4));
        if (file.Length < Header || BinaryPrimitives.ReadUInt32LittleEndian(file) != Magic) throw new InvalidDataException("배 지도 표식이 없다");
        int frames = Head(0), width = Head(2), height = Head(3);
        if (frames is <= 0 or > 4096 || Head(1) != Directions || width is < 2 or > 256 || height is < 2 or > 256 || Head(4) != Beats)
            throw new InvalidDataException($"배 지도 크기 {frames}×{Head(1)} {width}×{height}");
        using var packed = new BrotliStream(new MemoryStream(file, Header, file.Length - Header), CompressionMode.Decompress);
        var bytes = new byte[frames * (2 + Directions * 2 + Beats * 3) * 2];
        packed.ReadExactly(bytes);
        var numbers = new short[bytes.Length / 2];
        for (int i = 0; i < numbers.Length; i++) numbers[i] = BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(i * 2));
        var loose = new byte[Directions * frames * width * height];
        packed.ReadExactly(loose);
        return new BellyMap(frames, width, height, numbers, loose);
    }

    /// <summary>이 장을 그릴 때 정한 길이(초).</summary>
    public float Step(int frame) => _numbers[frame] * .001f;

    /// <summary>배의 반지름.</summary>
    public float Radius(int frame) => _numbers[Frames + frame] * .125f;

    /// <summary>배의 한가운데(칸의 왼쪽 위에서).</summary>
    public Vector2 Centre(int column, int frame)
    {
        int at = Frames * 2 + (frame * Directions + column) * 2;
        return new Vector2(_numbers[at], _numbers[at + 1]) * .125f;
    }

    /// <summary>배가 달린 자리의 가속도(px/s²). 화면의 오른쪽, 아래, 보는 이 쪽이다.</summary>
    public Vector3 Pull(int column, int frame, int beat)
    {
        int at = Frames * (2 + Directions * 2) + (frame * Beats + beat) * 3;
        float right = _numbers[at], ahead = _numbers[at + 1], up = _numbers[at + 2];
        var (sin, cos) = MathF.SinCos(-MathF.PI * (1f + column * .25f));
        float near = -(right * sin + ahead * cos);   // 바닥에서 보는 이에게 다가오는 쪽
        return new Vector3(right * cos - ahead * sin, near * Tilt - up * Rise, near * Rise + up * Tilt);
    }

    /// <summary>칸의 (<paramref name="x"/>, <paramref name="y"/>) 에 있는 살이 밀려도 되는 정도(0~1). 팔과 머리, 배에 붙은 가장자리는 0 이다.</summary>
    public float Loose(int column, int frame, float x, float y)
    {
        x = Math.Clamp(x / Cell - .5f, 0f, Width - 1.001f);
        y = Math.Clamp(y / Cell - .5f, 0f, Height - 1.001f);
        int i = (int)x, j = (int)y, at = ((column * Frames + frame) * Height + j) * Width + i;
        (x, y) = (x - i, y - j);
        return ((_loose[at] * (1f - x) + _loose[at + 1] * x) * (1f - y) + (_loose[at + Width] * (1f - x) + _loose[at + Width + 1] * x) * y) / 255f;
    }
}
