using System.Runtime.InteropServices;
using Microsoft.Xna.Framework.Graphics;
using Matrix = Microsoft.Xna.Framework.Matrix;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;
using XnaVector4 = Microsoft.Xna.Framework.Vector4;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 라이트닝 센트리·볼 라이트닝·노바·라이트닝 실드의 폭풍 구체·연기 둑·방전·돌조각·바닥 전류·전기 막을 <c>StormOrb.fx</c> 로 그린다. 무엇을 어디에 그릴지는 <see cref="LightningSentryArt"/>·<see cref="BallLightningArt"/>·<see cref="NovaArt"/>·<see cref="GuardArt"/> 가 정하고, 여기서는 모아서 찍기만 한다.
/// 자리는 모두 화면에 놓인 월드 px 이고 <c>ground</c> = 그 점이 서 있는 바닥 y(방 깊이·유닛 가림에 쓴다).
/// </summary>
public sealed class StormOrbs : IDisposable
{
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct Vertex(XnaVector3 position, XnaVector4 a, XnaVector4 b, XnaVector4 c) : IVertexType
    {
        public XnaVector3 Position = position;
        public XnaVector4 A = a, B = b, C = c;

        public static readonly VertexDeclaration Declaration = new(
            new VertexElement(0, VertexElementFormat.Vector3, VertexElementUsage.Position, 0),
            new VertexElement(12, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 0),
            new VertexElement(28, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 1),
            new VertexElement(44, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 2));

        readonly VertexDeclaration IVertexType.VertexDeclaration => Declaration;
    }

    /// <summary>한 방전의 생김새. <paramref name="Core"/> = 심 반폭, <paramref name="Sway"/> = 꺾임 폭, <paramref name="Half"/> = 띠 반폭(px), <paramref name="Open"/> 0..1 = 끝이 허공에서 풀림.</summary>
    public readonly record struct Beam(float Core, float Sway, float Half, float Open = 0f);

    /// <summary>구체 판의 반폭(반지름 배). 셰이더의 가장자리 흐림과 같은 값.</summary>
    private const float Reach = 2.3f;

    private readonly Effect _fx;
    private readonly Texture3D _noise;
    private readonly List<Vertex> _floors = new(64), _behind = new(1024), _orbs = new(64), _front = new(1024), _beams = new(256), _shells = new(24);

    /// <summary>노바 고리. 방향마다 닿는 거리가 달라 하나씩 제 그림(<c>_reaches</c>)을 물려 찍는다.</summary>
    private readonly List<Vertex> _waves = new(6 * MaxWaves);
    private readonly Texture2D?[] _reaches = new Texture2D?[MaxWaves];
    private readonly Microsoft.Xna.Framework.Color[] _reachData = new Microsoft.Xna.Framework.Color[FrostNovaArt.MaskSize];
    private const int MaxWaves = 4;
    /// <summary>연기 둑의 높이(월드 px, 셰이더의 CREST).</summary>
    private const float Crest = 46f;

    private StormOrbs(Effect fx, Texture3D noise) => (_fx, _noise) = (fx, noise);

    public static StormOrbs? TryLoad(GraphicsDevice device, Texture3D? noise, IAppLog log)
    {
        if (noise is null) return null;
        try
        {
            var fx = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "StormOrb.mgfxo")));
            log.Info("STORMORB shader=on");
            return new StormOrbs(fx, noise);
        }
        catch (Exception e)
        {
            log.Info($"STORMORB shader=off reason=\"{e.GetType().Name}: {e.Message}\"");
            return null;
        }
    }

    public void Clear()
    {
        _floors.Clear();
        _behind.Clear();
        _orbs.Clear();
        _front.Clear();
        _beams.Clear();
        _waves.Clear();
        _shells.Clear();
    }

    private static float Z(float ground) => Math.Clamp(ground / 4096f, 1e-5f, 1f);

    private static void Quad(List<Vertex> into, in Vertex a, in Vertex b, in Vertex c, in Vertex d) => into.AddRange([a, b, c, c, b, d]);

    /// <summary>폭풍 구체. <paramref name="gather"/> 0..1 = 모인 정도, <paramref name="heat"/> = 쏘기 직전·직후의 달아오름, <paramref name="loose"/> 0..1 = 풀려 흩어진 정도, <paramref name="drag"/> = 연기가 끌리는 쪽(화면) × 끌림 0..1.</summary>
    public void Orb(Vector2 center, float ground, float radius, float seed, float gather, float heat, float power, float loose, float time, Vector2 drag = default)
    {
        var shift = new Vector2(drag.X, -drag.Y) * 0.8f;   // 끌린 연기가 잘리지 않게 판도 뒤로 민다(셰이더의 가장자리 흐림과 같은 값)
        Vertex At(float x, float y) => new(new XnaVector3(center.X + (x + shift.X) * radius, center.Y - (y + shift.Y) * radius, Z(ground)),
            new XnaVector4(x + shift.X, y + shift.Y, seed, gather), new XnaVector4(heat, power, loose, time), new XnaVector4(drag.X, -drag.Y, 0f, 0f));
        Quad(_orbs, At(-Reach, Reach), At(Reach, Reach), At(-Reach, -Reach), At(Reach, -Reach));
    }

    /// <summary>
    /// 몸을 감싼 전기 막의 반쪽(라이트닝 실드 — <see cref="GuardArt"/>). 뒤쪽 반(<paramref name="front"/> = 거짓)은 <paramref name="ground"/> 를 몸보다 뒤로 주어 몸에 가려지게 한다.
    /// <paramref name="hit"/> = 받아친 쪽(보는 쪽 좌표 — x 오른쪽, y 위, z 앞, 길이 1), <paramref name="since"/> = 받아친 뒤 초(음수면 없음).
    /// </summary>
    public void Shell(Vector2 center, float ground, Vector2 radius, float seed, bool front, float heat, float power, Vector3 hit, float since, float time)
    {
        if (power <= 0.004f) return;
        const float reach = 1.5f;
        Vertex At(float x, float y) => new(new XnaVector3(center.X + x * radius.X, center.Y - y * radius.Y, Z(ground)),
            new XnaVector4(x, y, seed, front ? 1f : -1f), new XnaVector4(heat, power, since, time), new XnaVector4(hit.X, hit.Y, hit.Z, 0f));
        Quad(_shells, At(-reach, reach), At(reach, reach), At(-reach, -reach), At(reach, -reach));
    }

    /// <summary>구체 밑 바닥을 기는 전류. <paramref name="radius"/> = 바닥 반지름(세로는 절반으로 눌린다), <paramref name="ring"/> = 0 보다 크면 그 자리(반지름 배)까지 퍼진 고리.</summary>
    public void Floor(Vector2 foot, float radius, float seed, float heat, float power, float time, float ring = 0f)
    {
        Vertex At(float x, float y) => new(new XnaVector3(foot.X + x * radius, foot.Y + y * radius * 0.5f, Z(foot.Y + y * radius * 0.5f)),
            new XnaVector4(x, y, seed, power), new XnaVector4(heat, ring, 0f, time), default);
        Quad(_floors, At(-1f, -1f), At(1f, -1f), At(-1f, 1f), At(1f, 1f));
    }

    /// <summary>
    /// 고리로 밀려 나가는 연기 둑과 지나간 바닥의 전류. <paramref name="front"/> = 앞선 반경, <paramref name="since"/> = 멎은 뒤 초, <paramref name="energy"/> = 전기 세기,
    /// <paramref name="smoke"/> = 연기 세기, <paramref name="reach"/> = 방향(−π..π)마다 닿는 거리.
    /// </summary>
    public void Wave(Vector2 center, float front, float since, float range, float speed, float seed, float energy, float smoke, ReadOnlySpan<float> reach, float time)
    {
        var index = _waves.Count / 6;
        if (index >= MaxWaves) return;
        for (var i = 0; i < _reachData.Length; i++)
        {
            var v = reach[i] / range;
            _reachData[i] = new Microsoft.Xna.Framework.Color(v, v, v, 1f);
        }
        (_reaches[index] ??= new Texture2D(_fx.GraphicsDevice, _reachData.Length, 1, false, SurfaceFormat.Color)).SetData(_reachData);
        var wide = front + 26f;
        Vertex At(float x, float y) => new(new XnaVector3(center.X + x, center.Y + y, Z(center.Y + y)), new XnaVector4(x, y, front, seed), new XnaVector4(energy, since, range, time), new XnaVector4(speed, smoke, 0f, 0f));
        Quad(_waves, At(-wide, -wide * 0.5f - Crest), At(wide, -wide * 0.5f - Crest), At(-wide, wide * 0.5f), At(wide, wide * 0.5f));
    }

    /// <summary>
    /// 방전 한 줄. <paramref name="seed"/> = 큰 꺾임(타는 동안 그대로), <paramref name="beat"/> = 잔떨림(되칠 때 바뀜), <paramref name="age"/> = 다 뻗은 뒤 초, <paramref name="haze"/> = 남는 연기.
    /// </summary>
    public void Bolt(Vector2 from, float fromGround, Vector2 to, float toGround, in Beam beam, float seed, float beat, float power, float age, float haze)
    {
        var along = to - from;
        var length = along.Length();
        if (length < 2f || power <= 0.004f && haze <= 0.004f) return;
        along /= length;
        var side = new Vector2(-along.Y, along.X);
        var (core, sway, half, open) = beam;
        Vertex At(float u, float v)
        {
            var p = from + along * u + side * v;
            return new Vertex(new XnaVector3(p.X, p.Y, Z(float.Lerp(fromGround, toGround, Math.Clamp(u / length, 0f, 1f)))),
                new XnaVector4(u, v, length, half), new XnaVector4(seed, core, power, open), new XnaVector4(age, sway, haze, beat));
        }
        Quad(_beams, At(-8f, -half), At(length + 4f, -half), At(-8f, half), At(length + 4f, half));
    }

    /// <summary>
    /// 떠오른 돌조각 하나(여덟 면). 구체 쪽 면만 푸르게 빛난다. <paramref name="away"/> = 구체 가운데에서 돌까지(보는 쪽 좌표 — x 오른쪽, y 아래, z 앞),
    /// <paramref name="glow"/> = 구체의 밝기, <paramref name="reach"/> = 그 빛이 닿는 거리, <paramref name="turn"/> = 구른 시간.
    /// </summary>
    public void Stone(Vector2 at, float ground, float size, uint seed, float turn, Vector3 away, float glow, float reach, float alpha)
    {
        if (alpha <= 0.01f) return;
        float U(uint salt) => StableHash.ToUnit(StableHash.Of(seed, salt));
        float Signed(uint salt) => StableHash.ToSigned(StableHash.Of(seed, salt));
        var distance = MathF.Max(away.Length(), 1f);
        var toLight = -away / distance;
        var light = glow * 3.2f / (0.5f + distance * distance / (reach * reach));
        var spin = Quaternion.CreateFromAxisAngle(Vector3.Normalize(new Vector3(Signed(10u), Signed(11u), 0.3f)), 6f * U(12u) + turn * (1.5f + 3f * U(13u)));
        Span<Vector3> tips = stackalloc Vector3[6];
        for (var i = 0; i < 6; i++)
        {
            var tip = new Vector3(i == 0 ? 1f : i == 1 ? -1f : 0f, i == 2 ? 1f : i == 3 ? -1f : 0f, i == 4 ? 1f : i == 5 ? -1f : 0f) * (0.62f + 0.75f * U(20u + (uint)i));
            tip += new Vector3(Signed(30u + (uint)i), Signed(40u + (uint)i), Signed(50u + (uint)i)) * 0.22f;
            tips[i] = Vector3.Transform(tip * size, spin);
        }
        for (var face = 0; face < 8; face++)
        {
            var (a, b, c) = (tips[face & 1], tips[2 + (face >> 1 & 1)], tips[4 + (face >> 2 & 1)]);
            var normal = Vector3.Cross(b - a, c - a);
            if (Vector3.Dot(normal, a + b + c) < 0f) normal = -normal;
            normal = Vector3.Normalize(normal);
            if (normal.Z <= 0f) continue;
            var key = 0.5f + 0.5f * Vector3.Dot(normal, new Vector3(-0.42f, -0.80f, 0.43f));
            var color = new Vector3(0.215f, 0.205f, 0.190f) * (0.25f + 0.9f * key * key) + new Vector3(0.40f, 0.58f, 0.98f) * (MathF.Max(0f, Vector3.Dot(normal, toLight)) * light);
            Facet(away.Z > 0f, at + new Vector2(a.X, a.Y), at + new Vector2(b.X, b.Y), at + new Vector2(c.X, c.Y), ground, color, alpha);
        }
    }

    /// <summary>돌조각의 세모 하나. 색은 이미 빛을 셈한 값.</summary>
    private void Facet(bool front, Vector2 a, Vector2 b, Vector2 c, float ground, Vector3 color, float alpha)
    {
        var tint = new XnaVector4(color.X, color.Y, color.Z, alpha);
        var into = front ? _front : _behind;
        foreach (var p in (ReadOnlySpan<Vector2>)[a, b, c]) into.Add(new Vertex(new XnaVector3(p.X, p.Y, Z(ground)), tint, default, default));
    }

    /// <summary>모은 것을 그린다(빛 곱한 뒤). 노바 → 바닥 → 뒤쪽 돌 → 구체 → 앞쪽 돌 → 전기 막 → 방전.</summary>
    public void Draw(GraphicsDevice device, Matrix world, Int2 size, IsoMath? iso, DepthStencilState? depth, Texture2D? ground, Vector2 camera, Vector2 view)
    {
        if (_orbs.Count + _beams.Count + _front.Count + _behind.Count + _waves.Count + _shells.Count + _floors.Count == 0) return;
        var p = _fx.Parameters;
        p["MatrixTransform"]?.SetValue(world * Matrix.CreateOrthographicOffCenter(0, size.X, size.Y, 0, 0, -1));
        p["Depth3D"]?.SetValue(iso is null ? 0f : 1f);
        p["IsoN"]?.SetValue((float)(iso?.N ?? 1));
        p["IsoH16"]?.SetValue((iso?.H ?? 0) + 16f);
        p["Occlude"]?.SetValue(ground is null ? 0f : 1f);
        if (ground is not null) p["GroundTexture"]?.SetValue(ground);
        p["Camera"]?.SetValue(camera.ToXna());
        p["ViewSize"]?.SetValue(view.ToXna());
        p["NoiseVolume"]?.SetValue(_noise);
        device.BlendState = BlendState.AlphaBlend;
        device.RasterizerState = RasterizerState.CullNone;
        device.DepthStencilState = DepthStencilState.None;   // 노바는 한 판이 넓은 바닥을 덮는다 — 벽과 유닛은 셰이더가 화소마다 발 자리로 가린다
        for (var i = 0; i < _waves.Count / 6; i++)
        {
            p["ReachTexture"]?.SetValue(_reaches[i]);
            Pass(device, "Wave", _waves, i * 6, 6);
        }
        device.DepthStencilState = depth ?? DepthStencilState.None;
        Pass(device, "Floor", _floors);
        Pass(device, "Shard", _behind);
        Pass(device, "Orb", _orbs);
        Pass(device, "Shard", _front);
        Pass(device, "Shell", _shells);
        Pass(device, "Beam", _beams);
    }

    private Vertex[] _scratch = new Vertex[1024];

    private void Pass(GraphicsDevice device, string technique, List<Vertex> verts) => Pass(device, technique, verts, 0, verts.Count);

    private void Pass(GraphicsDevice device, string technique, List<Vertex> verts, int start, int count)
    {
        if (count == 0) return;
        if (_scratch.Length < count) _scratch = new Vertex[count * 2];
        verts.CopyTo(start, _scratch, 0, count);
        _fx.CurrentTechnique = _fx.Techniques[technique];
        foreach (var pass in _fx.CurrentTechnique.Passes)
        {
            pass.Apply();
            device.DrawUserPrimitives(PrimitiveType.TriangleList, _scratch, 0, count / 3);
        }
    }

    public void Dispose()
    {
        _fx.Dispose();
        foreach (var reach in _reaches) reach?.Dispose();
    }
}
