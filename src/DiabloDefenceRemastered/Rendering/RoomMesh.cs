using System.Runtime.InteropServices;
using System.Text;
using DiabloDefenceRemastered.Core.Map;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;
using XnaVector4 = Microsoft.Xna.Framework.Vector4;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>방 메시 정점(위치·법선·접선(w = 바이탱젠트 부호)·UV) — <c>RoomMesh.fx</c>.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public readonly struct RoomVertex(XnaVector3 pos, XnaVector3 normal, XnaVector4 tangent, XnaVector2 uv) : IVertexType
{
    public readonly XnaVector3 Pos = pos;
    public readonly XnaVector3 Normal = normal;
    public readonly XnaVector4 Tangent = tangent;
    public readonly XnaVector2 Uv = uv;

    public static readonly VertexDeclaration Declaration = new(
        new VertexElement(0, VertexElementFormat.Vector3, VertexElementUsage.Position, 0),
        new VertexElement(12, VertexElementFormat.Vector3, VertexElementUsage.Normal, 0),
        new VertexElement(24, VertexElementFormat.Vector4, VertexElementUsage.Tangent, 0),
        new VertexElement(40, VertexElementFormat.Vector2, VertexElementUsage.TextureCoordinate, 0));

    VertexDeclaration IVertexType.VertexDeclaration => Declaration;
}

/// <summary>
/// 실시간 3D 배경 시험판(2026-11-22 사용자 결정 "FHD·QHD·UHD 지원 — 3D 배경"): 맵 그림 폴더의 <c>room.r3d</c>(Blender 가 지은 방 — <c>export_room.py</c>)를 읽어
/// 재질별 정점·인덱스 버퍼와 질감(밉맵을 직접 만듦 — 1k 질감이 화면에서 크게 줄어 밉맵 없이는 반짝임)으로 둔다.
/// 형식: 'R3D1' · 재질 수 · 재질마다 { 이름 · 색 질감 경로 · 법선 질감 경로 · 색 float4 · 거칠기 · 정점 수 · 인덱스 수 · 정점(float 12) · 인덱스(int) }.
/// </summary>
public sealed class RoomMesh : IDisposable
{
    public sealed record Part(string Name, Texture2D? Diffuse, Texture2D? Normal, XnaVector4 Color, VertexBuffer Vertices, IndexBuffer Indices, int Triangles);

    private readonly List<Part> _parts;
    private readonly List<Texture2D> _owned;

    private RoomMesh(List<Part> parts, List<Texture2D> owned, IReadOnlyList<XnaVector3> torches)
    {
        _parts = parts;
        _owned = owned;
        Torches = torches;
    }

    public IReadOnlyList<Part> Parts => _parts;

    /// <summary>메가타일 열쇠 = my × 이 값 + mx(<see cref="ObjectTriangles"/>).</summary>
    public const int MegaKey = 1024;

    /// <summary>
    /// 바닥 위 삼각형(정점 셋씩, Blender 좌표)을 무게중심의 메가타일별로(2026-11-29 기둥·석관 그림자 — <see cref="RoomShadowCasters"/> 가 한 번 굽고
    /// <see cref="ReleaseObjectTriangles"/> 로 비운다). 게임 격자를 모르는 읽기 단계라 모든 메가타일을 모아 둔다.
    /// </summary>
    public IReadOnlyDictionary<int, List<XnaVector3>> ObjectTriangles => _objects;
    private Dictionary<int, List<XnaVector3>> _objects = [];

    /// <summary>그림자 실루엣을 구운 뒤 CPU 삼각형을 버린다.</summary>
    public void ReleaseObjectTriangles() => _objects = [];

    /// <summary>
    /// 벽 횃불 불꽃 자리(Tx, Ty, 높이 — 하위 칸, 2026-11-24 "불이 매쉬로 고정돼 이글거리지 않음"): 방 메시 옆 <c>torches.json</c>. 없으면 빈 목록.
    /// 불꽃은 메시가 아니라 <c>WorldRenderer</c> 가 불 그림(움직임)·일렁이는 빛으로 그린다.
    /// </summary>
    public IReadOnlyList<XnaVector3> Torches { get; }

    /// <summary>
    /// <paramref name="path"/> 의 방 메시. 질감 경로는 <paramref name="assetRoot"/> 기준. 읽지 못하면 예외.
    /// <paramref name="shared"/> 를 주면 질감을 그 사전에서 같이 쓴다(방마다 같은 질감 — 밉맵을 방마다 다시 만들지 않음, 내리기는 사전 주인이).
    /// </summary>
    public static RoomMesh Load(GraphicsDevice device, string path, string assetRoot, Dictionary<string, Texture2D?>? shared = null)
    {
        using var r = new BinaryReader(File.OpenRead(path), Encoding.UTF8);
        if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "R3D1") throw new InvalidDataException($"방 메시 형식이 아니다: {path}");
        var count = r.ReadInt32();
        var parts = new List<Part>(count);
        var owned = new List<Texture2D>();
        var cache = shared ?? new Dictionary<string, Texture2D?>(StringComparer.Ordinal);
        var objects = new Dictionary<int, List<XnaVector3>>();
        Texture2D? Tex(string rel)
        {
            if (rel.Length == 0) return null;
            if (cache.TryGetValue(rel, out var t)) return t;
            var full = Path.Combine(assetRoot, rel.Replace('/', Path.DirectorySeparatorChar));
            t = File.Exists(full) ? LoadMipmapped(device, full) : null;
            if (t is not null && shared is null) owned.Add(t);
            cache[rel] = t;
            return t;
        }
        for (var m = 0; m < count; m++)
        {
            var name = Str(r);
            var diffuse = Tex(Str(r));
            var normal = Tex(Str(r));
            var color = new XnaVector4(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            r.ReadSingle();   // 거칠기(시험판은 쓰지 않음)
            var nv = r.ReadInt32();
            var ni = r.ReadInt32();
            // 정점(float 12 = RoomVertex 48바이트, 작은 끝)·인덱스를 한 번에 읽는다 — float 하나씩 읽으면 큰 방(정점 수십만)에서 수 초 걸렸음
            var verts = MemoryMarshal.Cast<byte, RoomVertex>(r.ReadBytes(nv * Marshal.SizeOf<RoomVertex>())).ToArray();
            var idx = MemoryMarshal.Cast<byte, int>(r.ReadBytes(ni * sizeof(int))).ToArray();
            if (verts.Length != nv || idx.Length != ni) throw new InvalidDataException($"방 메시가 잘렸다: {path}");
            if (nv == 0 || ni < 3) continue;
            CollectObjects(verts, idx, objects);
            var vb = new VertexBuffer(device, RoomVertex.Declaration, nv, BufferUsage.WriteOnly);
            vb.SetData(verts);
            var ib = new IndexBuffer(device, IndexElementSize.ThirtyTwoBits, ni, BufferUsage.WriteOnly);
            ib.SetData(idx);
            parts.Add(new Part(name, diffuse, normal, color, vb, ib, ni / 3));
        }
        return new RoomMesh(parts, owned, ReadTorches(Path.Combine(Path.GetDirectoryName(path) ?? "", "torches.json"))) { _objects = objects };
    }

    /// <summary>바닥 위(<see cref="RoomShadowCasters.FloorZ"/> 넘게 솟은) 삼각형을 무게중심 하위 칸(반올림)의 메가타일별로 모은다.</summary>
    private static void CollectObjects(RoomVertex[] verts, int[] idx, Dictionary<int, List<XnaVector3>> into)
    {
        for (var t = 0; t + 2 < idx.Length; t += 3)
        {
            var a = verts[idx[t]].Pos;
            var b = verts[idx[t + 1]].Pos;
            var c = verts[idx[t + 2]].Pos;
            if (MathF.Max(a.Z, MathF.Max(b.Z, c.Z)) <= RoomShadowCasters.FloorZ) continue;
            var sx = (int)MathF.Round((a.X + b.X + c.X) / 3f);
            var sy = (int)MathF.Round(-(a.Y + b.Y + c.Y) / 3f);
            if (sx < 0 || sy < 0) continue;
            var key = (sy >> 1) * MegaKey + (sx >> 1);
            if (!into.TryGetValue(key, out var list)) into[key] = list = [];
            list.Add(a);
            list.Add(b);
            list.Add(c);
        }
    }

    private static List<XnaVector3> ReadTorches(string file)
    {
        var list = new List<XnaVector3>();
        if (!File.Exists(file)) return list;
        using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(file));
        if (!doc.RootElement.TryGetProperty("torches", out var arr)) return list;
        foreach (var t in arr.EnumerateArray())
            list.Add(new XnaVector3(t[0].GetSingle(), t[1].GetSingle(), t[2].GetSingle()));
        return list;
    }

    private static string Str(BinaryReader r) => Encoding.UTF8.GetString(r.ReadBytes(r.ReadInt32()));

    /// <summary>이미지 + 상자 필터 밉맵(불투명 질감).</summary>
    private static Texture2D LoadMipmapped(GraphicsDevice device, string full)
    {
        using var s = File.OpenRead(full);
        using var src = Texture2D.FromStream(device, s);
        var w = src.Width;
        var h = src.Height;
        var data = new Color[w * h];
        src.GetData(data);
        var tex = new Texture2D(device, w, h, true, SurfaceFormat.Color);
        tex.SetData(0, null, data, 0, data.Length);
        for (var level = 1; level < tex.LevelCount; level++)
        {
            var nw = Math.Max(1, w / 2);
            var nh = Math.Max(1, h / 2);
            var next = new Color[nw * nh];
            for (var y = 0; y < nh; y++)
                for (var x = 0; x < nw; x++)
                {
                    int x0 = Math.Min(w - 1, x * 2), x1 = Math.Min(w - 1, x * 2 + 1), y0 = Math.Min(h - 1, y * 2), y1 = Math.Min(h - 1, y * 2 + 1);
                    Color a = data[y0 * w + x0], b = data[y0 * w + x1], c = data[y1 * w + x0], d = data[y1 * w + x1];
                    next[y * nw + x] = new Color((a.R + b.R + c.R + d.R + 2) / 4, (a.G + b.G + c.G + d.G + 2) / 4, (a.B + b.B + c.B + d.B + 2) / 4, (a.A + b.A + c.A + d.A + 2) / 4);
                }
            tex.SetData(level, null, next, 0, next.Length);
            data = next;
            w = nw;
            h = nh;
        }
        return tex;
    }

    public void Dispose()
    {
        foreach (var p in _parts)
        {
            p.Vertices.Dispose();
            p.Indices.Dispose();
        }
        foreach (var t in _owned) t.Dispose();
    }
}

/// <summary>
/// 방 메시 그리기(<c>RoomMesh.fx</c>): 색(WorldRT)·바닥 y(빛 바닥 버퍼)·법선(빛 법선 버퍼) 세 패스. 깊이는 <see cref="DepthOf"/> 와 같은 D 로 — 스프라이트도 같은 식으로 맞물린다.
/// </summary>
public sealed class RoomMeshRenderer : IDisposable
{
    /// <summary>질감 법선 세기(시험판 첫 값).</summary>
    public const float NormalStrength = 1.2f;
    private readonly Effect _fx;

    private RoomMeshRenderer(Effect fx) => _fx = fx;

    public static RoomMeshRenderer? TryLoad(GraphicsDevice device, IAppLog log)
    {
        try
        {
            var fx = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "RoomMesh.mgfxo")));
            return new RoomMeshRenderer(fx);
        }
        catch (Exception e)
        {
            log.Info($"ROOM3D shader=off reason=\"{e.GetType().Name}: {e.Message}\"");
            return null;
        }
    }

    /// <summary>
    /// 시선 깊이 범위(이 방 — D 의 최소와 1/폭). 셰이더(RoomMesh.fx·SpriteNoShadow.fx)가 N 으로 같은 식을 셰이더 안에서 계산한다 —
    /// 상수로 넘긴 값이 OpenGL 변환에서 깊이에 제대로 반영되지 않았다(2026-11-22 시험판). 이 함수는 문서·시험용 기준식.
    /// </summary>
    public static (float Min, float Inv) DepthRange(IsoMath iso)
    {
        var min = -0.6123724f * (2f * iso.N + 2f) - 0.5f * 6f;
        var max = 0.6123724f * 2f + 0.5f * 2f;
        return (min, 1f / (max - min));
    }

    public enum Pass { Color, Ground, Normal }

    /// <summary>
    /// 가림 걷기(2026-11-24 "주인공을 가리는 벽 반투명"): 주인공 발(월드 px). 있으면 그보다 앞에 선 벽·기둥의 몸 둘레를 격자 무늬로 걸러 낸다(세 패스 같은 무늬).
    /// 프레임마다 그리기 전에 <see cref="SetCutaway"/> 로 넣는다.
    /// </summary>
    private Vector2? _cutFoot;
    private XnaVector3 _cutPx;

    /// <param name="foot">주인공 발(월드 px), 없으면 끔.</param>
    /// <param name="camera">대상 왼쪽 위의 월드 px(카메라).</param>
    /// <param name="scale">렌더 배율(월드 px → 대상 px) — 무늬가 대상 픽셀마다라 카메라가 움직여도 흔들리지 않는다.</param>
    public void SetCutaway(Vector2? foot, Vector2 camera, float scale)
    {
        _cutFoot = foot;
        _cutPx = new XnaVector3(camera.X, camera.Y, scale);
    }

    public void Draw(GraphicsDevice device, RoomMesh mesh, Pass pass, Matrix toClip, IsoMath iso, float cameraY)
    {
        var p = _fx.Parameters;
        p["ToClip"]?.SetValue(toClip);
        p["IsoN"]?.SetValue((float)iso.N);
        p["IsoH16"]?.SetValue(iso.H + 16f);
        p["CameraY"]?.SetValue(cameraY);
        p["NormalStrength"]?.SetValue(NormalStrength);
        p["CutPos"]?.SetValue(_cutFoot is { } cf ? new XnaVector3(cf.X, cf.Y, 1f) : XnaVector3.Zero);
        p["CutPx"]?.SetValue(_cutPx);
        _fx.CurrentTechnique = _fx.Techniques[pass.ToString()];
        device.BlendState = BlendState.Opaque;
        device.DepthStencilState = DepthStencilState.Default;
        device.RasterizerState = RasterizerState.CullNone;
        device.SamplerStates[0] = SamplerState.AnisotropicWrap;
        device.SamplerStates[1] = SamplerState.AnisotropicWrap;
        foreach (var part in mesh.Parts)
        {
            p["MatColor"]?.SetValue(part.Color);
            p["HasDiffuse"]?.SetValue(part.Diffuse is null ? 0f : 1f);
            p["HasNormal"]?.SetValue(part.Normal is null ? 0f : 1f);
            if (part.Diffuse is not null) p["DiffuseTexture"]?.SetValue(part.Diffuse);
            if (part.Normal is not null) p["NormalTexture"]?.SetValue(part.Normal);
            device.SetVertexBuffer(part.Vertices);
            device.Indices = part.Indices;
            foreach (var ep in _fx.CurrentTechnique.Passes)
            {
                ep.Apply();
                device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, part.Triangles);
            }
        }
    }

    public void Dispose() => _fx.Dispose();
}
