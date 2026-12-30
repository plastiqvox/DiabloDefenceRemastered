using System.Runtime.InteropServices;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 얼음 결정 3D 메시(2026-12-01 사용자 "블리자드 얼음을 3D 로 만들어 떨어뜨리면" — 3D 방이 기본이라 방 메시와 같은 투영·깊이). 질감·모델 파일 없이
/// 프레임마다 모양을 코드로 짓는다: 어깨 높이가 면마다 다른 결정(<see cref="AddCrystal"/>), 휘고 이 빠진 고드름 가시(<see cref="AddThorn"/>), 비스듬히 부러진 조각(<see cref="AddChip"/>), 거칠게 떼어 낸 덩이(<see cref="AddChunk"/>), 오브의 핵(<see cref="AddCore"/>).
/// 면마다 평평한 법선이라 면이 바뀔 때마다 번쩍이고, 모서리까지의 거리를 넣어 셰이더가 깎인 날을 하얗게 긋는다(2026-12-24). 좌표 = 등각 공간 (Tx, Ty, Z)(하위 칸 — 1 = 바닥 대각 32·16px, 위로 <see cref="PxPerZ"/>px).
/// 그리기는 <c>IceShard.fx</c>(뒷면 → 앞면 두 번, 미리 곱한 알파). 방 깊이는 읽기만 해 벽·기둥 뒤는 가려진다.
/// 질감(2026-12-02): 꼭짓점마다 결정 자체 좌표(꼬리 기준·축 틀·월드 크기 + 씨앗 어긋남)를 넣어 셰이더가 속의 금·기포를 그리고,
/// 화면 사본(<see cref="CopyScene"/>)을 굴절해 비친다. 바닥 서리(<see cref="DrawFrost"/>)도 같은 셰이더·사본.
/// </summary>
public sealed partial class IceShardMesh : IDisposable
{
    public const int MaxVertices = 49152;
    /// <summary>높이 1(하위 칸)의 화면 px — 방 메시와 같음(K × cos30, K = 64/√2).</summary>
    public const float PxPerZ = 39.1918f;

    private readonly Effect _fx;
    private readonly IceVertex[] _verts;
    private RenderTarget2D? _scene;
    // 지금 짓는 결정의 자체 좌표 틀(꼬리·축 틀·씨앗 어긋남)과 길이의 역수·날 굵기 배율
    private Vector3 _tail, _u, _w, _axis, _offset;
    private float _invLength, _edgeScale, _straight;   // _straight = 겉면 법선에서 축 방향을 빼는 정도(결정 0.8, 덩어리 0)
    /// <summary>금·기포 잡음 한 칸 = 약 15px. 결정 크기와 무관해야 작은 조각에 잔무늬가 끓지 않는다.</summary>
    private const float Grain = 2.7f;
    /// <summary>한 면을 나눈 안쪽 선의 모서리 거리 — 날로 그리지 않는다.</summary>
    private const float Hidden = 100f;

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct IceVertex(XnaVector3 position, XnaVector3 normal, XnaVector3 data, XnaVector3 local, XnaVector3 edge, XnaVector3 round) : IVertexType
    {
        public XnaVector3 Position = position;
        public XnaVector3 Normal = normal;
        public XnaVector3 Data = data;    // 알파, 면 밝기 흔들림, 꼬리 0 → 끝 1
        public XnaVector3 Local = local;
        public XnaVector3 Edge = edge;    // 세 모서리까지의 거리(1 = 날 하나의 폭)
        public XnaVector3 Round = round;  // 축에서 바깥으로(녹아 둥글어진 겉면의 법선)

        public static readonly VertexDeclaration Declaration = new(
            new VertexElement(0, VertexElementFormat.Vector3, VertexElementUsage.Position, 0),
            new VertexElement(12, VertexElementFormat.Vector3, VertexElementUsage.Normal, 0),
            new VertexElement(24, VertexElementFormat.Vector3, VertexElementUsage.TextureCoordinate, 0),
            new VertexElement(36, VertexElementFormat.Vector3, VertexElementUsage.TextureCoordinate, 1),
            new VertexElement(48, VertexElementFormat.Vector3, VertexElementUsage.TextureCoordinate, 2),
            new VertexElement(60, VertexElementFormat.Vector3, VertexElementUsage.TextureCoordinate, 3));

        readonly VertexDeclaration IVertexType.VertexDeclaration => Declaration;
    }
    private readonly Vector3[] _ringA = new Vector3[8], _ringB = new Vector3[8];
    private int _count;

    private IceShardMesh(Effect fx, int capacity) => (_fx, _verts) = (fx, new IceVertex[capacity]);

    public static IceShardMesh? TryLoad(GraphicsDevice device, IAppLog log, int capacity = MaxVertices)
    {
        try
        {
            var fx = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "IceShard.mgfxo")));
            log.Info("ICESHARD shader=on");
            return new IceShardMesh(fx, capacity);
        }
        catch (Exception e)
        {
            log.Info($"ICESHARD shader=off reason=\"{e.GetType().Name}: {e.Message}\"");
            return null;
        }
    }

    /// <summary>바닥 자리(월드 px)와 높이(px) → 등각 공간. 방 메시 셰이더 화면 식의 역.</summary>
    public static Vector3 ToIso(IsoMath iso, Vector2 ground, float heightPx)
    {
        var u = (ground.X - 32f * iso.N) / 32f;            // Tx − Ty
        var v = (ground.Y - (iso.H + 16f)) / 16f;          // Tx + Ty
        return new Vector3((u + v) * 0.5f, (v - u) * 0.5f, heightPx / PxPerZ);
    }

    public void Clear() => _count = _air = _backs = _fronts = _grains = 0;

    /// <summary>
    /// 결정 하나. <paramref name="tip"/> = 뾰족 끝, <paramref name="axis"/> = 꼬리 → 끝(단위), <paramref name="spin"/> = 축 둘레 돌림(라디안).
    /// <paramref name="prism"/> = 큰 조각(꼬리 짧은 뿔 → 기둥 → 긴 끝), 아니면 바늘(가운데 고리 하나에 양끝 뿔).
    /// 면마다 어깨 높이가 다르고 끝이 축에서 조금 비켜나 있어 깎아 만든 보석처럼 가지런하지 않다.
    /// </summary>
    public void AddCrystal(Vector3 tip, Vector3 axis, float length, float radius, int sides, uint seed, float spin, float alpha, bool prism)
    {
        if (alpha <= 0.004f || length <= 0f) return;
        sides = Math.Clamp(sides, 3, 8);
        var tris = prism ? 4 * sides : 2 * sides;
        if (_count + tris * 3 > _verts.Length) return;
        var tail = tip - axis * length;
        var center = tail + axis * (length * 0.4f);
        Frame(tail, axis, length, radius, seed, spin);
        tip += (_u * StableHash.ToSigned(StableHash.Of(seed, 60u)) + _w * StableHash.ToSigned(StableHash.Of(seed, 61u))) * (radius * 0.35f);
        for (var i = 0; i < sides; i++)
        {
            float R(uint salt) => StableHash.ToUnit(StableHash.Of(seed, (uint)i, salt));
            var a = (i + 0.4f * (R(1) * 2f - 1f)) / sides * MathF.Tau;
            var dir = (_u * MathF.Cos(a) + _w * (0.80f * MathF.Sin(a))) * (radius * (0.78f + 0.44f * R(2)));
            if (prism)
            {
                _ringA[i] = tail + axis * (length * (0.05f + 0.13f * R(4))) + dir;
                _ringB[i] = tail + axis * (length * (0.40f + 0.30f * R(5))) + dir * (0.74f + 0.18f * R(6));
            }
            else _ringA[i] = tail + axis * (length * (0.33f + 0.20f * R(4))) + dir;
        }
        for (var i = 0; i < sides; i++)
        {
            var j = (i + 1) % sides;
            var shade = StableHash.ToSigned(StableHash.Of(seed, (uint)i, 3u));
            if (prism)
            {
                Tri(tail, _ringA[j], _ringA[i], center, alpha, shade);
                Tri(_ringA[i], _ringA[j], _ringB[j], center, alpha, shade, hideCA: true);
                Tri(_ringA[i], _ringB[j], _ringB[i], center, alpha, shade * 0.6f, hideAB: true);
                Tri(_ringB[i], _ringB[j], tip, center, alpha, -shade);
            }
            else
            {
                Tri(tail, _ringA[j], _ringA[i], center, alpha, shade);
                Tri(_ringA[i], _ringA[j], tip, center, alpha, -shade);
            }
        }
    }

    /// <summary>
    /// 땅에서 솟은 날카로운 가시(2026-12-24 사용자 "좀 더 삐쭉삐쭉하게"). <see cref="AddCrystal"/> 의 큰 조각은 어깨까지 통통하지만 이쪽은 밑동부터 곧장 가늘어진다. 땅속 꼬리는 그리지 않는다.
    /// </summary>
    public void AddSpike(Vector3 tip, Vector3 axis, float length, float radius, int sides, uint seed, float spin, float alpha)
    {
        if (alpha <= 0.004f || length <= 0f) return;
        sides = Math.Clamp(sides, 3, 8);
        if (_count + sides * 9 > _verts.Length) return;
        var tail = tip - axis * length;
        var center = tail + axis * (length * 0.45f);
        Frame(tail, axis, length, radius, seed, spin);
        tip += (_u * StableHash.ToSigned(StableHash.Of(seed, 60u)) + _w * StableHash.ToSigned(StableHash.Of(seed, 61u))) * (radius * 0.55f);
        for (var i = 0; i < sides; i++)
        {
            float R(uint salt) => StableHash.ToUnit(StableHash.Of(seed, (uint)i, salt));
            var a = (i + 0.4f * (R(1) * 2f - 1f)) / sides * MathF.Tau;
            var dir = (_u * MathF.Cos(a) + _w * (0.80f * MathF.Sin(a))) * (radius * (0.78f + 0.44f * R(2)));
            // 어깨의 높이와 폭이 면마다 달라 어떤 면은 불룩하고 어떤 면은 패어 끝이 가늘게 빠진다
            var shoulder = 0.36f + 0.32f * R(5);
            _ringA[i] = tail + axis * (length * (0.06f + 0.14f * R(4))) + dir;
            _ringB[i] = tail + axis * (length * shoulder) + dir * ((1f - shoulder) * (0.92f + 0.40f * R(6)));
        }
        for (var i = 0; i < sides; i++)
        {
            var j = (i + 1) % sides;
            var shade = StableHash.ToSigned(StableHash.Of(seed, (uint)i, 3u));
            Tri(_ringA[i], _ringA[j], _ringB[j], center, alpha, shade, hideCA: true);
            Tri(_ringA[i], _ringB[j], _ringB[i], center, alpha, shade * 0.6f, hideAB: true);
            Tri(_ringB[i], _ringB[j], tip, center, alpha, -shade, hideAB: true);
        }
    }

    // 고드름 가시의 고리: 꼬리 0 → 끝 1 에서의 자리와 굵기. 꼬리 바로 앞이 가장 굵고 길게 빠진다.
    private static readonly (float At, float Width)[] ThornRings = [(0.03f, 0.56f), (0.19f, 1f), (0.45f, 0.74f), (0.73f, 0.37f)];

    /// <summary>
    /// 고드름 가시 하나. 꼬리는 비스듬히 부러져 있고 몸은 살짝 휜다. 면의 폭과 줄어드는 정도가 고르지 않으며 한두 군데는 이가 빠졌다.
    /// 고리를 따라 도는 선은 대부분 숨겨 세로로 뻗은 결만 날로 남긴다(마디가 보이면 대나무처럼 읽힌다).
    /// </summary>
    public void AddThorn(Vector3 tip, Vector3 axis, float length, float radius, uint seed, float spin, float alpha)
    {
        const int sides = 5;
        var rings = ThornRings.Length;
        if (alpha <= 0.004f || length <= 0f || _count + rings * 2 * sides * 3 > _verts.Length) return;
        var tail = tip - axis * length;
        Frame(tail, axis, length, radius, seed, spin);
        float H(int i, uint salt) => StableHash.ToUnit(StableHash.Of(seed, (uint)i, salt));
        var (bendS, bendC) = MathF.SinCos(H(0, 80u) * MathF.Tau);
        var bend = (_u * bendC + _w * bendS) * (radius * (0.25f + 0.55f * H(0, 81u)));
        var twist = (H(0, 82u) - 0.5f) * 0.5f;
        var chipped = (int)(H(0, 83u) * sides);
        var chipRing = 1 + (int)(H(0, 84u) * 2f);
        Span<Vector3> at = stackalloc Vector3[rings * sides];
        Span<Vector3> middle = stackalloc Vector3[rings];
        for (var r = 0; r < rings; r++)
        {
            var (t, width) = ThornRings[r];
            if (r > 0) t += 0.09f * (H(r, 85u) - 0.5f);
            // 가운데가 한쪽으로 부풀었다가 끝에서 돌아온다
            var sway = (_u * (H(r, 86u) - 0.5f) + _w * (H(r, 87u) - 0.5f)) * (radius * 0.30f * width);
            middle[r] = tail + axis * (length * t) + bend * MathF.Sin(MathF.PI * MathF.Min(1f, t + 0.12f)) + sway;
            width *= radius * (0.88f + 0.24f * H(r, 88u));
            for (var i = 0; i < sides; i++)
            {
                var a = (i + 0.55f * (H(i, 1u) - 0.5f)) / sides * MathF.Tau + twist * r;
                var reach = (0.76f + 0.46f * H(i, 2u)) * (0.90f + 0.20f * H(i + r * 8, 89u));
                var along = (r == 0 ? 0.11f : 0.07f) * (H(i + r * 8, 90u) - (r == 0 ? 0f : 0.5f));   // 꼬리의 부러진 면은 더 들쭉날쭉하다
                if (r == chipRing && i == chipped) reach *= 0.70f;
                at[r * sides + i] = middle[r] + axis * (length * along) + (_u * MathF.Cos(a) + _w * (0.84f * MathF.Sin(a))) * (width * reach);
            }
        }
        // 부러진 꼬리는 가운데가 비켜난 뭉툭한 혹. 납작하게 막으면 잘린 관처럼 보인다
        var stub = tail + (_u * (H(0, 91u) - 0.5f) + _w * (H(0, 92u) - 0.5f)) * (radius * 0.7f);
        for (var i = 0; i < sides; i++)
        {
            var j = (i + 1) % sides;
            var shade = StableHash.ToSigned(StableHash.Of(seed, (uint)i, 3u));
            for (var r = 0; r < rings - 1; r++)
            {
                Vector3 a0 = at[r * sides + i], a1 = at[r * sides + j], b0 = at[(r + 1) * sides + i], b1 = at[(r + 1) * sides + j];
                var center = (middle[r] + middle[r + 1]) * 0.5f;
                var tone = Math.Clamp(1.2f * shade + 1.1f * (H(i + r * 8, 4u) - 0.5f), -1.4f, 0.95f);   // 1 을 넘으면 서리 낀 면이 되어 맑은 맛이 없어진다
                Tri(a0, a1, b1, center, alpha, tone, hideAB: true, hideCA: true);
                Tri(b1, b0, a0, center, alpha, tone * 0.6f, hideAB: r + 1 != chipRing || i != chipped, hideCA: true);
            }
            Tri(at[i], at[j], stub, middle[1], alpha, 0.9f * shade, hideAB: true);
            var last = (rings - 1) * sides;
            Tri(at[last + i], at[last + j], tip, middle[rings - 1], alpha, -shade, hideAB: true);
        }
    }

    /// <summary>부러진 조각 하나(<paramref name="center"/> 중심). 양끝이 비스듬히 잘린 서너 면짜리 덩이라 뾰족한 결정과 달리 깨져 나온 것으로 읽힌다. <paramref name="white"/> = 서리 낀 부스러기처럼 더 희게(0..1.4).</summary>
    public void AddChip(Vector3 center, Vector3 axis, float length, float radius, uint seed, float spin, float alpha, float white = 0f)
    {
        if (alpha <= 0.004f || length <= 0f) return;
        var sides = 3 + (int)(StableHash.Of(seed, 70u) & 1u);
        if (_count + (4 * sides - 4) * 3 > _verts.Length) return;
        var tail = center - axis * (length * 0.5f);
        Frame(tail, axis, length, radius, seed, spin);
        for (var i = 0; i < sides; i++)
        {
            float R(uint salt) => StableHash.ToUnit(StableHash.Of(seed, (uint)i, salt));
            var a = (i + 0.5f * (R(1) * 2f - 1f)) / sides * MathF.Tau;
            var dir = (_u * MathF.Cos(a) + _w * (0.62f * MathF.Sin(a))) * radius;
            _ringA[i] = tail + axis * (length * 0.34f * R(4)) + dir * (0.65f + 0.65f * R(2));
            _ringB[i] = tail + axis * (length * (0.58f + 0.42f * R(5))) + dir * (0.20f + 0.90f * R(6));
        }
        for (var i = 0; i < sides; i++)
        {
            var j = (i + 1) % sides;
            var shade = MathF.Min(1.4f, StableHash.ToSigned(StableHash.Of(seed, (uint)i, 3u)) + white);
            Tri(_ringA[i], _ringA[j], _ringB[j], center, alpha, shade, hideCA: true);
            Tri(_ringA[i], _ringB[j], _ringB[i], center, alpha, shade * 0.6f, hideAB: true);
        }
        for (var i = 1; i < sides - 1; i++)
        {
            Tri(_ringA[0], _ringA[i], _ringA[i + 1], center, alpha, 0.7f, hideAB: i > 1, hideCA: i + 1 < sides - 1);
            Tri(_ringB[0], _ringB[i], _ringB[i + 1], center, alpha, -0.4f, hideAB: i > 1, hideCA: i + 1 < sides - 1);
        }
    }

    // 얼음판의 둘레(옆 −1..1, 위 −1..1). 세로로 길고 위아래가 뾰족하다. 판마다 꼭짓점을 흔든다.
    private static readonly Vector2[] PlateRim = [new(0.12f, 1f), new(0.74f, 0.60f), new(1f, 0.04f), new(0.70f, -0.58f), new(-0.08f, -1f), new(-0.72f, -0.64f), new(-1f, -0.02f), new(-0.66f, 0.68f)];

    /// <summary>
    /// 깨져 나온 두꺼운 얼음판 한 장(프로스트 실드). 바깥면(<paramref name="outward"/>)은 세로 능선을 사이에 둔 큰 면 몇 개로 완만하게 부풀고, 둘레는 비스듬히 깎였다.
    /// 옆 끝은 안쪽으로 휘어 몸을 감싼다. 면을 나눈 선은 셋에 하나만 날로 남긴다. 다 그으면 깎은 보석이 된다.
    /// </summary>
    public void AddPlate(Vector3 center, Vector3 up, Vector3 outward, float height, float width, float thick, uint seed, float alpha, float white = 0f)
    {
        const int n = 8;
        if (alpha <= 0.004f || height <= 0f || _count + n * 5 * 3 > _verts.Length) return;
        var side = Vector3.Normalize(Vector3.Cross(up, outward));
        Frame(center - up * (height * 0.5f), up, height, width * 0.5f, seed, 0f);
        (_u, _w, _straight) = (side, outward, 0.35f);
        float R(int i, uint salt) => StableHash.ToUnit(StableHash.Of(seed, (uint)i, salt));
        Vector3 At(Vector2 p, float depth) => center + side * (p.X * width * 0.5f) + up * (p.Y * height * 0.5f) + outward * (depth - 0.34f * width * p.X * p.X);
        Span<Vector3> rim = stackalloc Vector3[n];
        Span<Vector3> face = stackalloc Vector3[n];
        Span<Vector3> back = stackalloc Vector3[n];
        for (var i = 0; i < n; i++)
        {
            var p = PlateRim[i] * (0.86f + 0.26f * R(i, 1u)) + new Vector2(R(i, 2u) - 0.5f, R(i, 3u) - 0.5f) * 0.20f;
            rim[i] = At(p, 0f);
            face[i] = At(p * (0.62f + 0.16f * R(i, 4u)), thick * (0.42f + 0.22f * R(i, 5u)));
            back[i] = At(p * 0.74f, -thick * 0.5f);
        }
        var high = At(new Vector2(0.34f * (R(8, 1u) - 0.5f), 0.30f + 0.18f * R(8, 2u)), thick * 0.86f);
        var low = At(new Vector2(0.40f * (R(9, 1u) - 0.5f), -0.30f - 0.18f * R(9, 2u)), thick * 0.78f);
        var hub = At(Vector2.Zero, -thick * 0.5f);
        var inner = center - outward * (0.12f * width);
        for (var i = 0; i < n; i++)
        {
            var j = (i + 1) % n;
            var shade = MathF.Min(1.4f, 0.9f * StableHash.ToSigned(StableHash.Of(seed, (uint)i, 6u)) + white);
            Tri(rim[i], rim[j], face[j], inner, alpha, shade, hideCA: true);
            Tri(rim[i], face[j], face[i], inner, alpha, shade, hideAB: true);
            Tri(rim[j], rim[i], back[i], inner, alpha, -0.3f, hideCA: true);
            // 위쪽 면은 위 봉우리로, 아래쪽 면은 아래 봉우리로 모인다. 두 봉우리 사이가 세로 능선이다
            var top = i is 7 or 0 or 1;
            var next = j is 7 or 0 or 1;
            var tone = MathF.Min(1.4f, 0.8f * StableHash.ToSigned(StableHash.Of(seed, (uint)(i / 2), 7u)) + white);
            Tri(top ? high : low, face[i], face[j], inner, alpha, tone, hideAB: R(i, 8u) < 0.66f, hideCA: R(j, 8u) < 0.66f);
            if (top != next) Tri(face[j], high, low, inner, alpha, tone, hideAB: true, hideCA: true);
            if (i is > 0 and < n - 1) Tri(hub, back[i], back[j], inner, alpha, -0.3f, hideAB: true, hideCA: true);
        }
    }

    // 떼어 낸 얼음덩이의 본: 길쭉한 덩이를 제멋대로 놓인 평면 열다섯으로 쪼갠다. 면마다 크기가 크게 달라 주사위처럼 고르지 않다. 반지름 1, 긴 쪽 = Z.
    private static readonly Vector3[][][] Chunks = [.. Enumerable.Range(0, 10).Select(i => Cleave((uint)i + 1u))];

    private static Vector3[][] Cleave(uint seed)
    {
        const int cuts = 15;
        float R(int i, uint salt) => StableHash.ToUnit(StableHash.Of(seed, (uint)i, salt));
        var stretch = new Vector3(0.62f + 0.22f * R(0, 1u), 0.70f + 0.22f * R(0, 2u), 1f);
        var planes = new (Vector3 N, float D)[cuts];
        for (var i = 0; i < cuts; i++)
        {
            var z = 1f - 2f * (i + 0.5f) / cuts;
            var (sin, cos) = MathF.SinCos(i * 2.39996f + 0.9f * R(i, 3u));
            var ring = MathF.Sqrt(1f - z * z);
            var n = Vector3.Normalize(new Vector3(cos * ring, sin * ring, z) + new Vector3(R(i, 4u) - 0.5f, R(i, 5u) - 0.5f, R(i, 6u) - 0.5f) * 0.7f);
            planes[i] = (n, (n * stretch).Length() * (0.66f + 0.34f * R(i, 7u)));
        }
        var faces = new List<Vector3[]>();
        for (var i = 0; i < cuts; i++)
        {
            var (n, d) = planes[i];
            var u = Vector3.Normalize(Vector3.Cross(n, MathF.Abs(n.Z) < 0.9f ? Vector3.UnitZ : Vector3.UnitX));
            var w = Vector3.Cross(n, u);
            List<Vector3> face = [n * d + (u + w) * 4f, n * d + (w - u) * 4f, n * d - (u + w) * 4f, n * d + (u - w) * 4f];
            for (var j = 0; j < cuts && face.Count > 2; j++)
            {
                if (j == i) continue;
                var (cut, limit) = planes[j];
                List<Vector3> kept = [];
                for (var k = 0; k < face.Count; k++)
                {
                    Vector3 a = face[k], b = face[(k + 1) % face.Count];
                    float da = Vector3.Dot(cut, a) - limit, db = Vector3.Dot(cut, b) - limit;
                    if (da <= 0f) kept.Add(a);
                    if (da < 0f != db < 0f && da != db) kept.Add(a + (b - a) * (da / (da - db)));
                }
                face = kept;
            }
            if (face.Count > 2) faces.Add([.. face]);
        }
        return [.. faces];
    }

    /// <summary>
    /// 거칠게 떼어 낸 얼음덩이. <paramref name="axis"/> = 긴 쪽, <paramref name="side"/> = 구르는 축(두 방향을 그대로 받아 한 바퀴 구르는 동안 모양이 튀지 않는다).
    /// <paramref name="host"/> 에 엉겨 붙은 덩이면 거기서 <paramref name="buried"/> 안쪽에 묻힌 면은 그리지 않는다. 맑은 얼음이라 속 윤곽까지 비치면 거품이 겹친 것처럼 보인다.
    /// </summary>
    public void AddChunk(Vector3 center, Vector3 axis, Vector3 side, float radius, uint seed, float alpha, Vector3 host = default, float buried = 0f)
    {
        var faces = Chunks[seed % (uint)Chunks.Length];
        if (alpha <= 0.004f || radius <= 0f || _count + faces.Length * 36 > _verts.Length) return;
        Frame(center, axis, 2f * radius, radius, seed, 0f);
        _straight = 0f;
        _u = Vector3.Normalize(side - axis * Vector3.Dot(side, axis));
        _w = Vector3.Cross(axis, _u);
        Vector3 At(Vector3 p) => center + (_u * p.X + _w * p.Y + axis * p.Z) * radius;
        for (var f = 0; f < faces.Length; f++)
        {
            var face = faces[f];
            if (buried > 0f)
            {
                var middle = Vector3.Zero;
                foreach (var p in face) middle += p;
                if (Vector3.Distance(At(middle / face.Length), host) < buried) continue;
            }
            // 셋에 하나는 깨져 나온 거친 면이라 하얗게 서리가 앉는다(밝기 흔들림 1 이상 = 셰이더의 서리)
            var shade = StableHash.ToUnit(StableHash.Of(seed, (uint)f, 6u)) < 0.34f ? 1.4f : 0.9f * StableHash.ToSigned(StableHash.Of(seed, (uint)f, 3u));
            var first = At(face[0]);
            for (var i = 1; i < face.Length - 1; i++)
                Tri(first, At(face[i]), At(face[i + 1]), center, alpha, shade, hideAB: i > 1, hideCA: i < face.Length - 2);
        }
    }

    // 오브 핵의 뼈대: 한 번 나눈 정이십면체(면 80).
    private static readonly (Vector3[] Points, int[] Faces) Round = Icosphere();

    private static (Vector3[], int[]) Icosphere()
    {
        const float t = 1.618034f;
        Vector3[] seed = [new(-1, t, 0), new(1, t, 0), new(-1, -t, 0), new(1, -t, 0), new(0, -1, t), new(0, 1, t), new(0, -1, -t), new(0, 1, -t), new(t, 0, -1), new(t, 0, 1), new(-t, 0, -1), new(-t, 0, 1)];
        var points = seed.Select(Vector3.Normalize).ToList();
        int[] faces = [0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                       3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1];
        var middles = new Dictionary<(int, int), int>();
        int Middle(int a, int b)
        {
            var key = a < b ? (a, b) : (b, a);
            if (middles.TryGetValue(key, out var found)) return found;
            points.Add(Vector3.Normalize(points[a] + points[b]));
            return middles[key] = points.Count - 1;
        }
        var fine = new List<int>(240);
        for (var i = 0; i < faces.Length; i += 3)
        {
            int a = faces[i], b = faces[i + 1], c = faces[i + 2], ab = Middle(a, b), bc = Middle(b, c), ca = Middle(c, a);
            fine.AddRange([a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca]);
        }
        return ([.. points], [.. fine]);
    }

    /// <summary>
    /// 프로즌 오브의 핵: 잘게 깎은 덩어리 속에서 빛이 샌다. <paramref name="axis"/>·<paramref name="spin"/> 으로 돌고 <paramref name="rough"/> 만큼 꼭짓점이 들쭉날쭉하다.
    /// </summary>
    public void AddCore(Vector3 center, Vector3 axis, float radius, float rough, uint seed, float spin, float alpha)
    {
        var (points, faces) = Round;
        if (alpha <= 0.004f || _count + faces.Length > _verts.Length) return;
        Frame(center, axis, 2f * radius, radius, seed, spin);
        _straight = 0f;
        _offset = Vector3.Zero;   // 셰이더가 가운데에서 뻗는 빛살의 방향으로 쓴다
        Span<Vector3> at = stackalloc Vector3[points.Length];
        for (var i = 0; i < points.Length; i++)
        {
            var p = points[i] * (radius * (1f + rough * StableHash.ToSigned(StableHash.Of(seed, (uint)i, 5u))));
            at[i] = center + _u * p.X + _w * p.Y + axis * p.Z;
        }
        for (var i = 0; i < faces.Length; i += 3)
            Tri(at[faces[i]], at[faces[i + 1]], at[faces[i + 2]], center, alpha, 2f);
    }

    private void Frame(Vector3 tail, Vector3 axis, float length, float radius, uint seed, float spin)
    {
        var helper = MathF.Abs(axis.Z) < 0.9f ? Vector3.UnitZ : Vector3.UnitX;
        var u = Vector3.Normalize(Vector3.Cross(axis, helper));
        var w = Vector3.Cross(axis, u);
        var (sin, cos) = MathF.SinCos(spin);
        (_tail, _u, _w, _axis, _invLength) = (tail, u * cos + w * sin, w * cos - u * sin, axis, 1f / length);
        _offset = new Vector3(StableHash.ToUnit(StableHash.Of(seed, 91u)), StableHash.ToUnit(StableHash.Of(seed, 92u)), StableHash.ToUnit(StableHash.Of(seed, 93u))) * 50f;
        // 날 굵기(월드 px): 작은 바늘은 가늘게, 큰 덩어리도 1.1px 까지만
        _edgeScale = PxPerZ / Math.Clamp(radius * PxPerZ * 0.17f, 0.4f, 1.1f);
        _straight = 0.8f;
    }

    private void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 center, float alpha, float shade, bool hideAB = false, bool hideCA = false)
    {
        var n = Vector3.Cross(b - a, c - a);
        var area = n.Length();
        if (area < 1e-8f) return;
        n /= area;
        if (Vector3.Dot(n, (a + b + c) / 3f - center) < 0f) n = -n;   // 바깥쪽
        var xn = new XnaVector3(n.X, n.Y, n.Z);
        // x = BC 까지, y = CA 까지, z = AB 까지의 거리. 꼭짓점에서 마주 보는 변까지의 높이를 면 안에서 섞으면 그 변까지의 거리가 된다
        var height = area * _edgeScale;
        float ha = height / MathF.Max((c - b).Length(), 1e-6f), hb = height / MathF.Max((a - c).Length(), 1e-6f), hc = height / MathF.Max((b - a).Length(), 1e-6f);
        float ca = hideCA ? Hidden : 0f, ab = hideAB ? Hidden : 0f;
        Vertex(a, new XnaVector3(ha, ca, ab));
        Vertex(b, new XnaVector3(0f, hb + ca, ab));
        Vertex(c, new XnaVector3(0f, ca, hc + ab));

        void Vertex(Vector3 p, XnaVector3 edge)
        {
            var d = p - _tail;
            var along = Vector3.Dot(d, _axis);
            var local = new XnaVector3(Vector3.Dot(d, _u) * Grain + _offset.X, Vector3.Dot(d, _w) * Grain + _offset.Y, along * Grain + _offset.Z);
            // 축 위의 점(끝·꼬리)은 바깥이 없으니 면 법선을 쓴다
            var round = p - center - _axis * (_straight * Vector3.Dot(p - center, _axis));
            var far = round.Length();
            round = far > 1e-4f ? round / far : n;
            _verts[_count++] = new IceVertex(new XnaVector3(p.X, p.Y, p.Z), xn, new XnaVector3(alpha, shade, along * _invLength), local, edge, new XnaVector3(round.X, round.Y, round.Z));
        }
    }

    /// <summary>
    /// 화면 사본(<paramref name="world"/> = 지금 그리는 대상 — 결정 굴절·서리 밝기에 씀). 그린 뒤 대상을 <paramref name="world"/> 로 되돌린다.
    /// </summary>
    public void CopyScene(SpriteBatch batch, RenderTarget2D world)
    {
        var device = batch.GraphicsDevice;
        if (_scene is null || _scene.Width != world.Width || _scene.Height != world.Height || _scene.Format != world.Format)
        {
            _scene?.Dispose();
            _scene = new RenderTarget2D(device, world.Width, world.Height, false, world.Format, DepthFormat.None, 0, RenderTargetUsage.DiscardContents);
        }
        device.SetRenderTarget(_scene);
        batch.Begin(SpriteSortMode.Deferred, BlendState.Opaque, SamplerState.PointClamp);
        batch.Draw(world, new Microsoft.Xna.Framework.Rectangle(0, 0, world.Width, world.Height), Color.White);
        batch.End();
        device.SetRenderTarget(world);
    }

    /// <summary>
    /// 바닥 서리 하나(<paramref name="pos"/> = 바닥 자리, <paramref name="radius"/> = 월드 px, <paramref name="age01"/> = 나이 0..1). <see cref="BeginFrost"/>·<see cref="EndFrost"/> 사이에서.
    /// </summary>
    public void Frost(SpriteBatch batch, Texture2D pixel, Vector2 pos, float radius, float age01, float strength, float seed) =>
        batch.Draw(pixel, new XnaVector2(pos.X - radius, pos.Y - radius * 0.5f), null,
            new Color((byte)(seed * 255f), (byte)(Math.Clamp(age01, 0f, 1f) * 255f), (byte)0, (byte)(Math.Clamp(strength, 0f, 1f) * 255f)), 0f, XnaVector2.Zero,
            new XnaVector2(radius * 2f / pixel.Width, radius / pixel.Height), SpriteEffects.None, 0f);

    /// <summary>바닥 서리 그리기 시작(빛 곱한 뒤 — <see cref="CopyScene"/> 다음). <paramref name="ground"/> = 바닥 y 버퍼(없으면 안 가림).</summary>
    public void BeginFrost(SpriteBatch batch, Matrix world, Int2 size, Texture2D? ground, Vector2 camera, Vector2 viewSize, float time)
    {
        var p = _fx.Parameters;
        p["Time"]?.SetValue(time);
        p["MatrixTransform"]?.SetValue(world * Matrix.CreateOrthographicOffCenter(0, size.X, size.Y, 0, 0, -1));
        p["SceneTexture"]?.SetValue(_scene);
        p["Camera"]?.SetValue(camera.ToXna());
        p["ViewSize"]?.SetValue(viewSize.ToXna());
        p["Occlude"]?.SetValue(ground is null ? 0f : 1f);
        if (ground is not null) p["GroundTexture"]?.SetValue(ground);
        _fx.CurrentTechnique = _fx.Techniques["Frost"];
        batch.Begin(SpriteSortMode.Immediate, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, _fx);
    }

    public static void EndFrost(SpriteBatch batch) => batch.End();

    /// <summary>
    /// 모은 결정을 그린다(빛 곱한 뒤). <paramref name="toClip"/> = 월드 px → 클립, <paramref name="depth"/> = 방 깊이 읽기(없으면 안 가림),
    /// <paramref name="ground"/> = 바닥 y 버퍼(앞에 선 유닛 뒤로 가림), <paramref name="selfLight"/> = 스스로 내는 냉기 빛.
    /// <paramref name="scene"/> 이면 <see cref="CopyScene"/> 로 뜬 화면이 결정 속에 휘어 비친다. <paramref name="time"/> = 스테이지 초(물막이 흐름).
    /// <paramref name="fog"/> = 바닥에 깔린 냉기 안개(<see cref="ColdFog.Field"/> — 밑동이 잠긴다).
    /// </summary>
    public void Draw(GraphicsDevice device, Matrix toClip, IsoMath iso, DepthStencilState? depth, float selfLight, Texture2D? ground, Vector2 camera, Vector2 viewSize, bool scene, float time, Texture2D? fog = null)
    {
        if (_count == 0) return;
        var p = _fx.Parameters;
        Shield(p);
        p["Time"]?.SetValue(time);
        _fx.CurrentTechnique = _fx.Techniques["IceShard"];
        var useScene = scene && _scene is not null && viewSize.X > 0f;
        p["HasScene"]?.SetValue(useScene ? 1f : 0f);
        if (useScene)
        {
            p["SceneTexture"]?.SetValue(_scene);
            p["RefractUv"]?.SetValue(new XnaVector2(1f / viewSize.X, 1f / viewSize.Y));
        }
        var occlude = ground is not null && viewSize.X > 0f;
        p["Occlude"]?.SetValue(occlude ? 1f : 0f);
        if (occlude) p["GroundTexture"]?.SetValue(ground);
        p["HasFog"]?.SetValue(fog is null ? 0f : 1f);
        if (fog is not null) p["FogTexture"]?.SetValue(fog);
        if (occlude || fog is not null)
        {
            p["Camera"]?.SetValue(camera.ToXna());
            p["ViewSize"]?.SetValue(viewSize.ToXna());
        }
        p["ToClip"]?.SetValue(toClip);
        p["IsoN"]?.SetValue((float)iso.N);
        p["IsoH16"]?.SetValue(iso.H + 16f);
        p["SelfLight"]?.SetValue(selfLight);
        device.BlendState = BlendState.AlphaBlend;
        device.DepthStencilState = depth ?? DepthStencilState.None;
        device.RasterizerState = RasterizerState.CullNone;
        for (var back = 1; back >= 0; back--)
        {
            p["BackFaces"]?.SetValue((float)back);
            foreach (var pass in _fx.CurrentTechnique.Passes)
            {
                pass.Apply();
                device.DrawUserPrimitives(PrimitiveType.TriangleList, _verts, 0, _count / 3);
            }
        }
    }

    public void Dispose()
    {
        _fx.Dispose();
        _scene?.Dispose();
    }
}
