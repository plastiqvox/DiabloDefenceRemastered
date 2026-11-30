using Microsoft.Xna.Framework.Graphics;
using Matrix = Microsoft.Xna.Framework.Matrix;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 얼음 결정 3D 메시(2026-12-01 사용자 "블리자드 얼음을 3D 로 만들어 떨어뜨리면" — 3D 방이 기본이라 방 메시와 같은 투영·깊이). 질감·모델 파일 없이
/// 프레임마다 결정 모양을 코드로 짓는다: 각(5~6면)마다 반지름·각도를 해시로 흔든 기둥 + 뾰족 끝(큰 조각), 또는 양끝 뾰족(부서진 파편).
/// 면마다 평평한 법선이라 면이 바뀔 때마다 번쩍인다. 좌표 = 등각 공간 (Tx, Ty, Z)(하위 칸 — 1 = 바닥 대각 32·16px, 위로 <see cref="PxPerZ"/>px).
/// 그리기는 <c>IceShard.fx</c>(뒷면 → 앞면 두 번, 미리 곱한 알파). 방 깊이는 읽기만 해 벽·기둥 뒤는 가려진다.
/// </summary>
public sealed class IceShardMesh : IDisposable
{
    public const int MaxVertices = 24576;
    /// <summary>높이 1(하위 칸)의 화면 px — 방 메시와 같음(K × cos30, K = 64/√2).</summary>
    public const float PxPerZ = 39.1918f;

    private readonly Effect _fx;
    private readonly VertexPositionNormalTexture[] _verts = new VertexPositionNormalTexture[MaxVertices];
    private readonly Vector3[] _ringA = new Vector3[8], _ringB = new Vector3[8];
    private int _count;

    private IceShardMesh(Effect fx) => _fx = fx;

    public static IceShardMesh? TryLoad(GraphicsDevice device, IAppLog log)
    {
        try
        {
            var fx = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "IceShard.mgfxo")));
            log.Info("ICESHARD shader=on");
            return new IceShardMesh(fx);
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

    public void Clear() => _count = 0;

    /// <summary>
    /// 결정 하나. <paramref name="tip"/> = 뾰족 끝, <paramref name="axis"/> = 꼬리 → 끝(단위), <paramref name="spin"/> = 축 둘레 돌림(라디안).
    /// <paramref name="prism"/> = 큰 조각(꼬리 짧은 뿔 → 기둥 → 긴 끝), 아니면 파편(가운데 고리 하나에 양끝 뿔).
    /// </summary>
    public void AddCrystal(Vector3 tip, Vector3 axis, float length, float radius, int sides, uint seed, float spin, float alpha, bool prism)
    {
        if (alpha <= 0.004f || length <= 0f) return;
        sides = Math.Clamp(sides, 3, 8);
        var tris = prism ? 4 * sides : 2 * sides;
        if (_count + tris * 3 > MaxVertices) return;
        var helper = MathF.Abs(axis.Z) < 0.9f ? Vector3.UnitZ : Vector3.UnitX;
        var u0 = Vector3.Normalize(Vector3.Cross(axis, helper));
        var w0 = Vector3.Cross(axis, u0);
        var (sin, cos) = MathF.SinCos(spin);
        var u = u0 * cos + w0 * sin;
        var w = w0 * cos - u0 * sin;
        var tail = tip - axis * length;
        var center = tail + axis * (length * 0.4f);
        for (var i = 0; i < sides; i++)
        {
            var a = (i + 0.5f * StableHash.ToSigned(StableHash.Of(seed, (uint)i, 1u))) / sides * MathF.Tau;
            var r = radius * (0.75f + 0.4f * StableHash.ToUnit(StableHash.Of(seed, (uint)i, 2u)));
            var dir = u * MathF.Cos(a) + w * MathF.Sin(a);
            if (prism)
            {
                _ringA[i] = tail + axis * (length * 0.12f) + dir * r;
                _ringB[i] = tail + axis * (length * 0.45f) + dir * (r * 0.85f);
            }
            else _ringA[i] = tail + axis * (length * 0.4f) + dir * r;
        }
        for (var i = 0; i < sides; i++)
        {
            var j = (i + 1) % sides;
            var shade = StableHash.ToSigned(StableHash.Of(seed, (uint)i, 3u));
            if (prism)
            {
                Tri(tail, _ringA[j], _ringA[i], center, alpha, shade);
                Tri(_ringA[i], _ringA[j], _ringB[j], center, alpha, shade);
                Tri(_ringA[i], _ringB[j], _ringB[i], center, alpha, -shade);
                Tri(_ringB[i], _ringB[j], tip, center, alpha, shade * 0.5f);
            }
            else
            {
                Tri(tail, _ringA[j], _ringA[i], center, alpha, shade);
                Tri(_ringA[i], _ringA[j], tip, center, alpha, -shade);
            }
        }
    }

    private void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 center, float alpha, float shade)
    {
        var n = Vector3.Cross(b - a, c - a);
        var len = n.Length();
        if (len < 1e-8f) return;
        n /= len;
        if (Vector3.Dot(n, (a + b + c) / 3f - center) < 0f) n = -n;   // 바깥쪽
        var xn = new XnaVector3(n.X, n.Y, n.Z);
        var data = new XnaVector2(alpha, shade);
        _verts[_count++] = new VertexPositionNormalTexture(new XnaVector3(a.X, a.Y, a.Z), xn, data);
        _verts[_count++] = new VertexPositionNormalTexture(new XnaVector3(b.X, b.Y, b.Z), xn, data);
        _verts[_count++] = new VertexPositionNormalTexture(new XnaVector3(c.X, c.Y, c.Z), xn, data);
    }

    /// <summary>모은 결정을 그린다(빛 곱한 뒤). <paramref name="toClip"/> = 월드 px → 클립, <paramref name="depth"/> = 방 깊이 읽기(없으면 안 가림).</summary>
    public void Draw(GraphicsDevice device, Matrix toClip, IsoMath iso, DepthStencilState? depth, Rgb body, Rgb rim, Rgb inner, float glow)
    {
        if (_count == 0) return;
        var p = _fx.Parameters;
        p["ToClip"]?.SetValue(toClip);
        p["IsoN"]?.SetValue((float)iso.N);
        p["IsoH16"]?.SetValue(iso.H + 16f);
        p["BodyColor"]?.SetValue(new XnaVector3(body.R / 255f, body.G / 255f, body.B / 255f));
        p["RimColor"]?.SetValue(new XnaVector3(rim.R / 255f, rim.G / 255f, rim.B / 255f));
        p["Glow"]?.SetValue(glow);
        p["GlowColor"]?.SetValue(new XnaVector3(inner.R / 255f, inner.G / 255f, inner.B / 255f));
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

    public void Dispose() => _fx.Dispose();
}
