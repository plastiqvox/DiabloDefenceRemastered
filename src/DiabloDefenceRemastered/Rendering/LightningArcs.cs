using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;
using XnaVector4 = Microsoft.Xna.Framework.Vector4;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 하늘에서 내리꽂는 벼락 줄기(2026-12-24 — 썬더 스톰·감전). 길(점 몇 개)을 받아 크고 작은 꺾임을 얹고 가지를 친 뒤 <c>LightningArc.fx</c> 로 그린다.
/// 라이트닝·체인 라이트닝에도 써 봤지만, 앞으로 뻗어 나가는 줄기에 가지를 치면 나무가 자라는 것처럼 보였다(사용자). 그 둘과 차지드 볼트는 모양을 그림 띠(<see cref="LightningCastRibbon"/>)가
/// 정하고, 여기서는 그 길에 흰 심과 번짐만 얹는다(<see cref="Trace"/>).
/// <list type="bullet">
/// <item>큰 꺾임은 <c>shape</c>, 잔떨림은 <c>jitter</c> 씨앗 — 번쩍이는 동안 몸은 그대로 있고 겉만 떤다. 꺾임은 길이 좌표에 묶여 줄기가 자라도 지나온 데가 출렁이지 않는다.</item>
/// <item>굵기는 밑동에서 끝으로, 줄기에서 가지로 가늘어진다. 가지는 다시 가지를 친다(<see cref="Style.Depth"/>).</item>
/// </list>
/// 전투 난수를 읽지 않는다(<see cref="StableHash"/> 만).
/// </summary>
public sealed class LightningArcs : IDisposable
{
    /// <summary>
    /// 줄기 생김새(월드 px): 색, 심 반폭, 번짐 반폭, 가장 큰 꺾임 폭, 100px 마다 가지 수, 가지가 다시 치는 횟수.
    /// <paramref name="Flat"/> = 바닥을 기는 전류 — 가지도 바닥에 눕는다(아니면 뿌리와 같은 바닥에 선 것으로 본다).
    /// </summary>
    public readonly record struct Style(Color Tint, float Core, float Halo, float Sway, float Forks = 0f, int Depth = 0, bool Flat = false);

    private struct ArcVertex(XnaVector3 position, Color color, XnaVector4 shape) : IVertexType
    {
        public XnaVector3 Position = position;
        public Color Color = color;
        public XnaVector4 Shape = shape;

        public static readonly VertexDeclaration Declaration = new(
            new VertexElement(0, VertexElementFormat.Vector3, VertexElementUsage.Position, 0),
            new VertexElement(12, VertexElementFormat.Color, VertexElementUsage.Color, 0),
            new VertexElement(16, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 0));

        readonly VertexDeclaration IVertexType.VertexDeclaration => Declaration;
    }

    private const int MaxPoints = 128, MaxVertices = 120_000;
    /// <summary>마디 간격(px)·심 띠의 반폭(심 반폭 배 — 셰이더가 5 배에서 끊는다)·번짐 띠가 건너뛰는 마디.</summary>
    private const float Step = 4.5f, CoreReach = 5f;
    private const int HaloStride = 4;

    private readonly Effect _fx;
    private ArcVertex[] _verts = new ArcVertex[8192];
    private int _count;

    private LightningArcs(Effect fx) => _fx = fx;

    public static LightningArcs? TryLoad(GraphicsDevice device, IAppLog log)
    {
        try
        {
            var fx = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "LightningArc.mgfxo")));
            log.Info("LIGHTNINGARC shader=on");
            return new LightningArcs(fx);
        }
        catch (Exception e)
        {
            log.Info($"LIGHTNINGARC shader=off reason=\"{e.GetType().Name}: {e.Message}\"");
            return null;
        }
    }

    public void Clear() => _count = 0;

    /// <summary>
    /// 되치는 번쩍임 0..1: 확 켜졌다 0.05초 만에 꺼질 듯하다 한 번 더 치고, 남은 시간에 걸쳐 식는다. <paramref name="life"/> = 다 꺼지는 초.
    /// </summary>
    public static float Flash(float age, float life)
    {
        if (age < 0f || age >= life) return 0f;
        if (age < 0.045f) return 1f;
        if (age < 0.075f) return 0.38f;
        if (age < 0.12f) return 0.92f;
        var cool = 1f - (age - 0.12f) / MathF.Max(0.01f, life - 0.12f);
        return 0.8f * cool * cool;
    }

    /// <summary>되칠 때 바뀌는 잔떨림 씨앗. 식는 동안은 마지막 모양에 멈춘다.</summary>
    public static uint Stroke(uint seed, float age) => StableHash.Of(seed, age < 0.075f ? (uint)(MathF.Max(0f, age) * 60f) / 2u : 9u);

    /// <summary>
    /// 줄기 하나. <paramref name="spine"/> = 지나는 자리(x·y = 화면에 놓인 월드 px, z = 그 자리의 바닥 y), <paramref name="power"/> = 밝기 0..1,
    /// <paramref name="taper"/> = 끝으로 가며 가늘어지는 정도(0 = 끝까지 굵고 끝점에 꽂힘, 1 = 허공에서 사라짐).
    /// </summary>
    public void Add(ReadOnlySpan<Vector3> spine, uint shape, uint jitter, in Style style, float power, float taper = 0f)
    {
        if (spine.Length < 2 || power <= 0.01f || _count > MaxVertices) return;
        var length = 0f;
        for (var i = 1; i < spine.Length; i++) length += Flat(spine[i], spine[i - 1]);
        if (length < 3f) return;
        var n = Math.Clamp((int)MathF.Ceiling(length / Step), 3, MaxPoints);
        Span<Vector3> points = stackalloc Vector3[n + 1];
        Span<float> widths = stackalloc float[n + 1];
        var segment = 1;
        var passed = 0f;
        var span = Flat(spine[1], spine[0]);
        for (var i = 0; i <= n; i++)
        {
            var s = length * i / n;
            while (segment < spine.Length - 1 && passed + span < s)
            {
                passed += span;
                segment++;
                span = Flat(spine[segment], spine[segment - 1]);
            }
            var a = spine[segment - 1];
            var b = spine[segment];
            var at = Vector3.Lerp(a, b, Math.Clamp((s - passed) / MathF.Max(span, 1e-3f), 0f, 1f));
            var along = new Vector2(b.X - a.X, b.Y - a.Y) / MathF.Max(span, 1e-3f);
            // 뿌리는 나온 자리에, 끝은 꽂힐 자리에 묶는다. 허공에서 사라지는 끝은 놓아준다
            var hold = Math.Clamp(MathF.Min(s, taper > 0f ? length : length - s) / 16f, 0f, 1f);
            var off = style.Sway * hold * (Kink(shape, s / 52f) + 0.52f * Kink(shape ^ 0x51u, s / 21f) + 0.20f * Kink(jitter, s / 8.5f));
            points[i] = new Vector3(at.X - along.Y * off, at.Y + along.X * off, at.Z);
            var t = i / (float)n;
            widths[i] = (1f - 0.92f * taper * t) * (0.78f + 0.44f * StableHash.ToUnit(StableHash.Of(shape, 700u + (uint)(i / 3))));
        }
        Ribbon(points, widths, style.Tint, style.Core, 0f, power);
        if (style.Halo > 0f) Halo(points, widths, style, power);
        if (style.Depth <= 0 || style.Forks <= 0f) return;

        var forks = (int)(length * 0.01f * style.Forks + StableHash.ToUnit(StableHash.Of(shape, 40u)));
        var child = style with { Core = style.Core * 0.52f, Halo = style.Halo * 0.55f, Sway = style.Sway * 0.62f, Forks = style.Forks * 1.2f, Depth = style.Depth - 1 };
        Span<Vector3> branch = stackalloc Vector3[3];
        for (var k = 0; k < forks; k++)
        {
            float R(uint salt) => StableHash.ToUnit(StableHash.Of(shape, 60u + (uint)k, salt));
            var at = Math.Clamp((int)(n * (0.06f + 0.80f * R(1))), 1, n - 1);
            var from = points[at];
            var ahead = points[Math.Min(n, at + 7)] - points[Math.Max(0, at - 7)];
            var heading = MathF.Atan2(ahead.Y, ahead.X);
            var side = R(2) < 0.5f ? -1f : 1f;
            var reach = Math.Clamp((length * (1f - at / (float)n) + 18f) * (0.22f + 0.50f * R(3) * R(3)), 7f, 110f);
            // 갈라질 때는 크게 벌어졌다가 큰 줄기 쪽으로 다시 휜다
            var open = heading + side * (0.45f + 0.65f * R(4));
            var bend = heading + side * (0.15f + 0.45f * R(5));
            branch[0] = from;
            branch[1] = Toward(from, open, reach * 0.45f, style.Flat);
            branch[2] = Toward(branch[1], bend, reach * 0.55f, style.Flat);
            Add(branch, StableHash.Of(shape, 80u + (uint)k), StableHash.Of(jitter, (uint)k), child, power * (0.62f + 0.25f * R(6)), 1f);
        }
    }

    /// <summary>곧은 줄기(두 점 사이).</summary>
    public void Add(Vector2 from, float fromGround, Vector2 to, float toGround, uint shape, uint jitter, in Style style, float power, float taper = 0f)
    {
        ReadOnlySpan<Vector3> spine = [new(from.X, from.Y, fromGround), new(to.X, to.Y, toGround)];
        Add(spine, shape, jitter, style, power, taper);
    }

    /// <summary>
    /// 이미 그려진 길(<see cref="LightningCastRibbon"/> 의 점)에 빛만 얹는다 — 꺾임도 가지도 더하지 않는다. <paramref name="core"/> 가 0 이면 심 없이 번짐만.
    /// <paramref name="widths"/> 는 마디마다 하나(점보다 하나 적다), <paramref name="lifts"/> = 점마다 바닥에서 뜬 높이(비면 모두 <paramref name="lift"/>).
    /// </summary>
    public void Trace(ReadOnlySpan<Vector2> points, ReadOnlySpan<float> widths, float lift, ReadOnlySpan<float> lifts, Color tint, float core, float halo, float power)
    {
        if (points.Length < 2 || widths.Length != points.Length - 1 || power <= 0.01f || _count > MaxVertices) return;
        Span<Vector3> path = stackalloc Vector3[points.Length];
        Span<float> wide = stackalloc float[points.Length];
        for (var i = 0; i < points.Length; i++)
        {
            path[i] = new Vector3(points[i].X, points[i].Y, points[i].Y + (lifts.IsEmpty ? lift : lifts[i]));
            wide[i] = i == 0 ? widths[0] * 0.6f : i == points.Length - 1 ? widths[^1] * 0.45f : (widths[i - 1] + widths[i]) * 0.5f;
        }
        if (core > 0f) Ribbon(path, wide, tint, core, 0f, power);
        if (halo <= 0f) return;
        // 번짐의 양 끝을 둥글게 오므린다 — 짧은 전류에서 띠의 잘린 끝이 네모로 보인다
        var length = 0f;
        for (var i = 1; i < path.Length; i++) length += Flat(path[i], path[i - 1]);
        halo = MathF.Min(halo, length * 0.4f);   // 갓 나온 짧은 전류가 번짐 덩어리로 보이지 않게
        if (halo < 1f) return;
        var parts = path.Length > 12 ? 1 : 12 / path.Length + 1;
        var n = (path.Length - 1) * parts;
        Span<Vector3> glow = stackalloc Vector3[n + 1];
        Span<float> girth = stackalloc float[n + 1];
        var along = 0f;
        for (var i = 0; i <= n; i++)
        {
            var from = Math.Min(i / parts, path.Length - 2);
            var t = i / (float)parts - from;
            glow[i] = Vector3.Lerp(path[from], path[from + 1], t);
            if (i > 0) along += Flat(glow[i], glow[i - 1]);
            var end = 1f - Math.Clamp(MathF.Min(along, length - along) / MathF.Min(halo, length * 0.5f), 0f, 1f);
            girth[i] = MathF.Max(0.05f, MathF.Sqrt(MathF.Max(0f, 1f - end * end))) * (0.6f + 0.4f * MathF.Min(1f, float.Lerp(wide[from], wide[from + 1], t)));
        }
        Halo(glow, girth, new Style(tint, core, halo, 0f), power, 1);
    }

    /// <summary>
    /// 모양이 다 정해진 전류 한 가닥. 점마다 밝기(<paramref name="shade"/> 0..1)가 달라 구 뒤쪽으로 넘어간 데가 어둡게 가라앉는다(볼 라이트닝).
    /// </summary>
    public void Thread(ReadOnlySpan<Vector3> points, ReadOnlySpan<float> widths, ReadOnlySpan<float> shade, Color tint, float core, float power)
    {
        if (points.Length < 2 || power <= 0.01f || _count > MaxVertices) return;
        Ribbon(points, widths, tint, core, 0f, power, shade);
    }

    /// <summary>튀는 불티 하나 — 꺾임 없는 짧은 획.</summary>
    public void Spark(Vector2 tail, Vector2 head, float ground, Color tint, float core, float power)
    {
        if (power <= 0.01f || Vector2.DistanceSquared(tail, head) < 0.04f) return;
        ReadOnlySpan<Vector3> points = [new(tail.X, tail.Y, ground), new(head.X, head.Y, ground)];
        Ribbon(points, [0.25f, 1f], tint, core, 0f, power);
    }

    private static Vector3 Toward(Vector3 from, float angle, float length, bool flat)
    {
        var y = MathF.Sin(angle) * length;
        return new Vector3(from.X + MathF.Cos(angle) * length, from.Y + y, flat ? from.Z + y : from.Z);
    }

    private static float Flat(Vector3 a, Vector3 b) => MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    /// <summary>꺾은선 잡음 −1..1. 마디 간격이 들쭉날쭉해 톱니처럼 가지런하지 않다.</summary>
    private static float Kink(uint seed, float x)
    {
        float Knot(int k) => k + 0.8f * (StableHash.ToUnit(StableHash.Of(seed, (uint)(k + 7), 1u)) - 0.5f);
        float Value(int k) => StableHash.ToSigned(StableHash.Of(seed, (uint)(k + 7), 2u));
        var i = (int)MathF.Floor(x);
        if (x < Knot(i)) i--;
        else if (x >= Knot(i + 1)) i++;
        var from = Knot(i);
        return float.Lerp(Value(i), Value(i + 1), Math.Clamp((x - from) / MathF.Max(0.05f, Knot(i + 1) - from), 0f, 1f));
    }

    private void Halo(ReadOnlySpan<Vector3> points, ReadOnlySpan<float> widths, in Style style, float power, int stride = HaloStride)
    {
        var n = (points.Length - 1 + stride - 1) / stride;
        Span<Vector3> soft = stackalloc Vector3[n + 1];
        Span<float> wide = stackalloc float[n + 1];
        for (var i = 0; i <= n; i++)
        {
            var at = Math.Min(points.Length - 1, i * stride);
            var before = points[Math.Max(0, at - Math.Max(1, stride / 2))];
            var after = points[Math.Min(points.Length - 1, at + Math.Max(1, stride / 2))];
            soft[i] = i == 0 || i == n ? points[at] : (before + points[at] * 2f + after) * 0.25f;
            wide[i] = stride > 1 ? 0.35f + 0.65f * widths[at] : widths[at];
        }
        Ribbon(soft, wide, style.Tint, style.Core, style.Halo, power);
    }

    private void Ribbon(ReadOnlySpan<Vector3> points, ReadOnlySpan<float> widths, Color tint, float core, float halo, float power, ReadOnlySpan<float> shade = default)
    {
        var needed = _count + (points.Length - 1) * 6;
        if (needed > _verts.Length) Array.Resize(ref _verts, Math.Max(needed, _verts.Length * 2));
        var color = new Color(tint.R, tint.G, tint.B, (byte)(Math.Clamp(power, 0f, 1f) * 255f));
        ArcVertex left = default, right = default;
        var along = 0f;
        for (var i = 0; i < points.Length; i++)
        {
            var p = new Vector2(points[i].X, points[i].Y);
            var prev = i > 0 ? p - new Vector2(points[i - 1].X, points[i - 1].Y) : default;
            var next = i + 1 < points.Length ? new Vector2(points[i + 1].X, points[i + 1].Y) - p : prev;
            if (i == 0) prev = next;
            along += i > 0 ? prev.Length() : 0f;
            var d0 = prev / MathF.Max(prev.Length(), 1e-3f);
            var d1 = next / MathF.Max(next.Length(), 1e-3f);
            var sum = d0 + d1;
            var dir = sum.LengthSquared() < 0.05f ? d1 : Vector2.Normalize(sum);
            var miter = new Vector2(-dir.Y, dir.X);
            var c = core * widths[i];
            var reach = halo > 0f ? halo * widths[i] : c * CoreReach;
            var spread = reach / MathF.Max(0.55f, Vector2.Dot(miter, new Vector2(-d1.Y, d1.X)));
            var z = Math.Clamp(points[i].Z / 4096f, 1e-5f, 1f);
            if (!shade.IsEmpty) color.A = (byte)(Math.Clamp(power * shade[i], 0f, 1f) * 255f);
            var a = new ArcVertex(new XnaVector3(p.X - miter.X * spread, p.Y - miter.Y * spread, z), color, new XnaVector4(along, -reach, c, halo > 0f ? reach : 0f));
            var b = new ArcVertex(new XnaVector3(p.X + miter.X * spread, p.Y + miter.Y * spread, z), color, new XnaVector4(along, reach, c, halo > 0f ? reach : 0f));
            if (i > 0)
            {
                _verts[_count++] = left;
                _verts[_count++] = right;
                _verts[_count++] = a;
                _verts[_count++] = a;
                _verts[_count++] = right;
                _verts[_count++] = b;
            }
            (left, right) = (a, b);
        }
    }

    /// <summary>모은 줄기를 그린다(빛 곱한 뒤, 가산). <paramref name="iso"/>·<paramref name="depth"/> = 3D 방 깊이(없으면 안 가림).</summary>
    public void Draw(GraphicsDevice device, Matrix world, Int2 size, IsoMath? iso, DepthStencilState? depth)
    {
        if (_count == 0) return;
        var p = _fx.Parameters;
        p["MatrixTransform"]?.SetValue(world * Matrix.CreateOrthographicOffCenter(0, size.X, size.Y, 0, 0, -1));
        p["Depth3D"]?.SetValue(iso is null ? 0f : 1f);
        p["IsoN"]?.SetValue((float)(iso?.N ?? 1));
        p["IsoH16"]?.SetValue((iso?.H ?? 0) + 16f);
        device.BlendState = BlendState.Additive;
        device.DepthStencilState = depth ?? DepthStencilState.None;
        device.RasterizerState = RasterizerState.CullNone;
        foreach (var pass in _fx.CurrentTechnique.Passes)
        {
            pass.Apply();
            device.DrawUserPrimitives(PrimitiveType.TriangleList, _verts, 0, _count / 3);
        }
    }

    public void Dispose() => _fx.Dispose();
}
