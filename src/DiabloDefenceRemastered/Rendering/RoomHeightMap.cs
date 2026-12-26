using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 3D 방 높이 지도(2026-11-29 사용자 "기둥이나 석관 등도 그림자", "오브젝트 모양에 맞는 그림자", "벽 그림자도 실시간 그림자로"):
/// 방 메시의 바닥 위 삼각형을 위에서 내려다본 칸 지도에 가장 높은 Z 로 찍는다(하위 칸 하나 = <see cref="Res"/>² 텍셀). 빛 셰이더(<c>LightAdd.fx</c>)가
/// 바닥 자리 → 빛 사이를 따라가며 그 자리 높이가 빛줄기 높이보다 높으면 가린다 — 벽·무너진 벽·기둥·석관이 실제 모양·높이대로 그림자를 드리운다.
/// 칸 단위 시야 막힘 지도(2D 맵)는 칸 네모 모양이라 기둥 그림자가 쐐기처럼 나왔다.
/// 텍셀 (i, j) = 하위 칸 좌표 [i / Res − 0.5, (i + 1) / Res − 0.5) — 셰이더 <c>CellUv</c> 가 칸 수 <see cref="Cells"/> 로 같은 식을 쓴다.
/// </summary>
public static class RoomHeightMap
{
    /// <summary>하위 칸 한 변의 텍셀 수.</summary>
    public const int Res = 8;
    /// <summary>바닥 위로 보는 높이(하위 칸) — 바닥 판·깔린 조각은 빼고.</summary>
    public const float FloorZ = 0.03f;
    /// <summary>텍셀 값 1(255)의 높이(하위 칸 — 벽 높이 160px ≈ 4.08 보다 조금 위).</summary>
    public const float MaxZ = 5f;
    /// <summary><c>RoomMesh.fx</c> 의 높이 1(하위 칸) = 화면 px(= K × cos30, K = 64/√2).</summary>
    public const float ZPx = 39.1918f;

    /// <summary>
    /// 바닥 위 삼각형(정점 셋씩, Blender 좌표 — X = Tx, Y = −Ty, Z = 위)을 칸 수 <paramref name="cells"/> 지도에 찍은 텍스처.
    /// 삼각형마다 3D 변 길이에 맞춘 무게중심 격자(반 텍셀 간격)로 점을 찍어 그 텍셀의 높이를 최대로 — 세로 벽면도 바닥 자리 선으로 남는다.
    /// </summary>
    /// <param name="top">텍셀 값 1 의 높이(<see cref="MaxZ"/> 또는 바깥 방의 <see cref="RoomSky.Top"/>).</param>
    public static Texture2D Build(GraphicsDevice device, List<XnaVector3> tris, int cells, float top = MaxZ)
    {
        var n = cells * Res;
        var h = new float[n * n];
        for (var t = 0; t + 2 < tris.Count; t += 3)
        {
            var a = tris[t];
            var b = tris[t + 1];
            var c = tris[t + 2];
            var edge = MathF.Max((b - a).Length(), MathF.Max((c - a).Length(), (c - b).Length()));
            var k = Math.Clamp((int)MathF.Ceiling(edge * Res * 2f), 1, 512);
            var ab = b - a;
            var ac = c - a;
            for (var i = 0; i <= k; i++)
                for (var j = 0; j <= k - i; j++)
                {
                    var p = a + ab * (i / (float)k) + ac * (j / (float)k);
                    if (p.Z <= FloorZ) continue;
                    var x = (int)MathF.Floor((p.X + 0.5f) * Res);
                    var y = (int)MathF.Floor((-p.Y + 0.5f) * Res);
                    if ((uint)x >= (uint)n || (uint)y >= (uint)n) continue;
                    ref var cell = ref h[y * n + x];
                    if (p.Z > cell) cell = p.Z;
                }
        }
        var data = new Color[n * n];
        for (var i = 0; i < data.Length; i++)
        {
            var v = (byte)Math.Clamp((int)MathF.Round(h[i] / top * 255f), 0, 255);
            data[i] = new Color(v, v, v, (byte)255);
        }
        var tex = new Texture2D(device, n, n, false, SurfaceFormat.Color);
        tex.SetData(data);
        return tex;
    }
}
