using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Map;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;
using Rectangle = Microsoft.Xna.Framework.Rectangle;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 3D 방의 기둥·석관 그림자(2026-11-29 사용자 "던전의 기둥이나 석관 등도 그림자", "오브젝트 모양에 맞는 그림자"):
/// 타일셋 <c>shadow_casters</c> 메가타일 안의 방 메시 삼각형(바닥 위 — Z &gt; <see cref="FloorZ"/>)을 메가타일마다 등각 화면 모양 그대로 흰 실루엣으로
/// 아틀라스에 한 번 굽고, 유닛처럼 <see cref="ShapeDraw.Caster"/> 모양으로 넘겨 빛 반대쪽 바닥에 눕힌다(<c>ShaderLight.DrawShadows</c>).
/// 발 = 그 메가타일의 걷기 막힘 하위 칸 바닥 가운데의 평균. 실루엣은 서 있는 판 하나로 보고 눕히므로 긴 석관은 근사다.
/// 벽은 빛 막힘 지도(<c>LightAdd.fx</c>)가 이미 가리므로 넣지 않는다.
/// </summary>
public sealed class RoomShadowCasters : IDisposable
{
    /// <summary>바닥 위로 보는 높이(하위 칸) — 바닥 판·깔린 조각은 빼고 서 있는 것만.</summary>
    public const float FloorZ = 0.03f;
    /// <summary>아틀라스 배율(월드 px 당 텍셀) — 2·4배 렌더에서 그림자 가장자리가 너무 거칠지 않게.</summary>
    public const int Scale = 2;
    /// <summary>아틀라스 칸 사이 여백(텍셀) — 이웃 실루엣이 번지지 않게.</summary>
    private const int Pad = 2;
    /// <summary><c>RoomMesh.fx</c> 의 높이 1(하위 칸) = 화면 px(= K × cos30, K = 64/√2).</summary>
    private const float ZPx = 39.1918f;

    private readonly RenderTarget2D? _atlas;
    private readonly List<(Rectangle Src, RectF Dest, Vector2 Foot)> _items;

    private RoomShadowCasters(RenderTarget2D? atlas, List<(Rectangle, RectF, Vector2)> items)
    {
        _atlas = atlas;
        _items = items;
    }

    /// <summary>구운 실루엣 수(로그·시험).</summary>
    public int Count => _items.Count;

    /// <summary>
    /// 방 메시 읽을 때 걸러 둔 메가타일별 삼각형(<see cref="RoomMesh.ObjectTriangles"/>)에서 그림자 드리우는 것만 굽는다. 지금 걸린 렌더 대상을 바꾸므로
    /// 프레임 그리기 전에 부른다(부른 뒤 대상은 백 버퍼). 그림자 드리우는 게 없으면 아틀라스 없이 빈 목록.
    /// </summary>
    public static RoomShadowCasters Build(GraphicsDevice device, RoomMesh mesh, ArenaGrid grid)
    {
        var iso = grid.Iso;
        var casters = grid.Tileset.ShadowCasters;
        var groups = new List<(List<XnaVector3> Tris, RectF Box, Vector2 Foot)>();
        foreach (var (key, tris) in mesh.ObjectTriangles)
        {
            var mx = key % RoomMesh.MegaKey;
            var my = key / RoomMesh.MegaKey;
            if (mx >= grid.MegaSize || my >= grid.MegaSize || !casters.Contains(grid.MegaTile(mx, my))) continue;
            var foot = Vector2.Zero;
            var blocked = 0;
            for (var sy = my * 2; sy < my * 2 + 2; sy++)
                for (var sx = mx * 2; sx < mx * 2 + 2; sx++)
                    if (grid.BlocksWalk(sx, sy)) { foot += iso.CellCenter(sx, sy); blocked++; }
            if (blocked == 0) continue;
            var screen = new List<XnaVector3>(tris.Count);
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            foreach (var v in tris)
            {
                var p = ToScreen(iso, v);
                screen.Add(new XnaVector3(p.X, p.Y, 0f));
                x0 = MathF.Min(x0, p.X); y0 = MathF.Min(y0, p.Y); x1 = MathF.Max(x1, p.X); y1 = MathF.Max(y1, p.Y);
            }
            groups.Add((screen, new RectF(MathF.Floor(x0), MathF.Floor(y0), MathF.Ceiling(x1), MathF.Ceiling(y1)), foot / blocked));
        }
        var items = new List<(Rectangle, RectF, Vector2)>(groups.Count);
        if (groups.Count == 0) return new RoomShadowCasters(null, items);

        // 가로로 늘어놓는다(방 하나에 몇 개 — 한 줄이면 충분, 넘치면 다음 줄)
        const int MaxWidth = 2048;
        int x = 0, y = 0, rowH = 0, width = 0;
        var slots = new Rectangle[groups.Count];
        for (var i = 0; i < groups.Count; i++)
        {
            var b = groups[i].Box;
            var w = (int)((b.X1 - b.X0) * Scale) + Pad * 2;
            var h = (int)((b.Y1 - b.Y0) * Scale) + Pad * 2;
            if (x + w > MaxWidth && x > 0) { x = 0; y += rowH; rowH = 0; }
            slots[i] = new Rectangle(x + Pad, y + Pad, w - Pad * 2, h - Pad * 2);
            x += w;
            rowH = Math.Max(rowH, h);
            width = Math.Max(width, x);
        }
        var atlas = new RenderTarget2D(device, Math.Max(1, width), Math.Max(1, y + rowH), false, SurfaceFormat.Color, DepthFormat.None);
        using var fx = new BasicEffect(device) { VertexColorEnabled = true, TextureEnabled = false, LightingEnabled = false };
        device.SetRenderTarget(atlas);
        device.Clear(Color.Transparent);
        device.BlendState = BlendState.Opaque;
        device.DepthStencilState = DepthStencilState.None;
        device.RasterizerState = RasterizerState.CullNone;
        for (var i = 0; i < groups.Count; i++)
        {
            var (tris, box, foot) = groups[i];
            var slot = slots[i];
            // 월드 px → 아틀라스 텍셀(칸 왼쪽 위 = 상자 왼쪽 위, × Scale) → 클립
            fx.World = Matrix.CreateTranslation(-box.X0, -box.Y0, 0f) * Matrix.CreateScale(Scale, Scale, 1f) * Matrix.CreateTranslation(slot.X, slot.Y, 0f);
            fx.View = Matrix.Identity;
            fx.Projection = Matrix.CreateOrthographicOffCenter(0, atlas.Width, atlas.Height, 0, 0, 1);
            var verts = new VertexPositionColor[tris.Count];
            for (var k = 0; k < verts.Length; k++) verts[k] = new VertexPositionColor(tris[k], Color.White);
            foreach (var pass in fx.CurrentTechnique.Passes)
            {
                pass.Apply();
                for (var start = 0; start < verts.Length; start += 3 * 20000)
                    device.DrawUserPrimitives(PrimitiveType.TriangleList, verts, start, Math.Min(20000, (verts.Length - start) / 3));
            }
            items.Add((slot, box, foot));
        }
        device.SetRenderTarget(null);
        return new RoomShadowCasters(atlas, items);
    }

    /// <summary>화면 근처 실루엣을 그림자 드리우는 모양으로 넣는다(최소 밝기·안개 덧그림에는 안 씀).</summary>
    public void AddShapes(RectF view, List<ShapeDraw> shapes)
    {
        if (_atlas is null) return;
        var near = view.Inflate(256f);   // 화면 밖 기둥의 긴 그림자(높이 × 최대 1.5배)도 들게
        foreach (var (src, dest, foot) in _items)
            if (WallFade.Overlaps(dest, near))
                shapes.Add(new ShapeDraw(_atlas, src, dest, foot, 1f, Forced: false, MinLight: false, FogShape: false, Caster: true));
    }

    /// <summary>방 메시 정점(Blender 좌표 — X = Tx, Y = −Ty, Z = 위) → 월드 px(<c>RoomMesh.fx</c> 와 같은 식).</summary>
    private static Vector2 ToScreen(IsoMath iso, XnaVector3 v)
    {
        var tx = v.X;
        var ty = -v.Y;
        return new Vector2(32f * iso.N + 32f * (tx - ty), iso.H + 16f + 16f * (tx + ty) - ZPx * v.Z);
    }

    public void Dispose() => _atlas?.Dispose();
}
