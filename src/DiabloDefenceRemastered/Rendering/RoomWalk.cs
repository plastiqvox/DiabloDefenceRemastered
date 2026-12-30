using DiabloDefenceRemastered.Core.Map;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 걷는 면의 높이(하위 칸): 방 메시 옆 <c>walk.bin</c>(<c>tools/Room3D/wild.py</c> 가 씀 — 칸 수, 칸마다 점 수, 높이들). 없으면 바닥이 모두 평평한 방이다.
/// 판은 지금처럼 평면에서 돌고(막힌 칸이 턱을 막는다), 그릴 때만 발을 이 높이만큼 올린다. 발의 깊이는 평면 자리 그대로 두면
/// 세로 판 깊이 식(<c>SpriteNoShadow.fx</c>)이 올린 만큼을 높이로 읽어 계단·난간과 맞물린다.
/// </summary>
public sealed class RoomWalk
{
    private readonly float[] _z;
    private readonly int _side, _res;

    private RoomWalk(float[] z, int side, int res) => (_z, _side, _res) = (z, side, res);

    internal static RoomWalk? Read(string file)
    {
        if (!File.Exists(file)) return null;
        using var r = new BinaryReader(File.OpenRead(file));
        int cells = r.ReadInt32(), res = r.ReadInt32(), side = cells * res;
        var z = new float[side * side];
        var bytes = r.ReadBytes(z.Length * sizeof(float));
        if (bytes.Length != z.Length * sizeof(float)) throw new InvalidDataException($"걷는 높이 파일이 잘렸다: {file}");
        Buffer.BlockCopy(bytes, 0, z, 0, bytes.Length);
        return new RoomWalk(z, side, res);
    }

    /// <summary>그 자리의 높이(하위 칸) — 둘레 네 점을 고르게 섞는다. 맵 밖은 가장자리 값.</summary>
    public float At(TileCoord t)
    {
        // 점 (i, j) = 칸 좌표 ((i + 0.5) / res − 0.5)
        var x = Math.Clamp((t.Tx + 0.5f) * _res - 0.5f, 0f, _side - 1.001f);
        var y = Math.Clamp((t.Ty + 0.5f) * _res - 0.5f, 0f, _side - 1.001f);
        int i = (int)x, j = (int)y;
        float u = x - i, v = y - j;
        float a = _z[j * _side + i], b = _z[j * _side + i + 1], c = _z[(j + 1) * _side + i], d = _z[(j + 1) * _side + i + 1];
        return (a + (b - a) * u) * (1f - v) + (c + (d - c) * u) * v;
    }
}
