using System.IO.Compression;
using System.Runtime.InteropServices;

namespace DiabloDefenceRemastered.Core.Art;

/// <summary>
/// 모르덴의 살 지도(<c>own/bosses/morden_fat.map</c>, 2026-12-31). 온몸의 거죽에 고르게 심은 마디와 그 무른 정도, 이웃한 마디, 몸의 점마다 어느 마디를 따라가는지를 담는다.
/// 무른 정도는 뼈 무게에서 뽑았다: 배·가슴·등·팔뚝·허벅지는 무르고 머리·손·발과 뿔이 박힌 어깨는 굳었다. 굽는 법은 tools/UnitScalePack README "모르덴의 살".
/// </summary>
public sealed class FatMap
{
    public const string File = "own/bosses/morden_fat.map";
    private const uint Magic = 0x5441464D;   // MFAT

    /// <summary>마디 하나의 살. <paramref name="Give"/> 흔들리는 정도(0 = 뼈), <paramref name="Beat"/> 초당 흔들림, <paramref name="Reach"/> 가장 멀리 밀리는 거리(몸의 단위), <paramref name="Gut"/> 배에 든 몫.</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public readonly record struct Lard(float Give, float Beat, float Reach, float Gut);

    public int Points { get; private init; }
    public int Nodes { get; private init; }
    /// <summary>점 하나가 따라가는 마디의 수와, 마디 하나에 이어진 마디의 수.</summary>
    public int Holds { get; private init; }
    public int Ties { get; private init; }
    /// <summary>마디가 앉은 몸의 점(<see cref="FleshMesh.Points"/>).</summary>
    public ushort[] Seats { get; private init; } = [];
    public Lard[] Flesh { get; private init; } = [];
    public ushort[] Near { get; private init; } = [];
    public ushort[] Hold { get; private init; } = [];
    /// <summary>점마다 합이 255.</summary>
    public byte[] Weight { get; private init; } = [];

    public static FatMap Read(byte[] file)
    {
        if (file.Length < 8 || MemoryMarshal.Read<uint>(file) != Magic) throw new InvalidDataException("살 지도 표식이 없다");
        using var packed = new BrotliStream(new MemoryStream(file, 4, file.Length - 4), CompressionMode.Decompress);
        var head = Take<int>(4);
        int points = head[0], nodes = head[1], holds = head[2], ties = head[3];
        if (points is <= 0 or > 65536 || nodes is <= 0 or > 4096 || holds is <= 0 or > 16 || ties is <= 0 or > 16) throw new InvalidDataException($"살 지도 크기 {points} {nodes} {holds} {ties}");
        return new FatMap
        {
            Points = points, Nodes = nodes, Holds = holds, Ties = ties,
            Seats = Take<ushort>(nodes), Flesh = Take<Lard>(nodes), Near = Take<ushort>(nodes * ties), Hold = Take<ushort>(points * holds), Weight = Take<byte>(points * holds),
        };

        T[] Take<T>(int count) where T : unmanaged
        {
            var taken = new T[count];
            packed.ReadExactly(MemoryMarshal.AsBytes(taken.AsSpan()));
            return taken;
        }
    }
}
