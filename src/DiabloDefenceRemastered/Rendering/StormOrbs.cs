using System.Runtime.InteropServices;
using Microsoft.Xna.Framework.Graphics;
using Matrix = Microsoft.Xna.Framework.Matrix;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;
using XnaVector4 = Microsoft.Xna.Framework.Vector4;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 라이트닝 센트리의 폭풍 구체·방전·돌조각·바닥 전류를 <c>StormOrb.fx</c> 로 그린다. 무엇을 어디에 그릴지는 <see cref="LightningSentryArt"/> 가 정하고, 여기서는 모아서 찍기만 한다.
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
    private readonly List<Vertex> _floors = new(64), _behind = new(1024), _orbs = new(64), _front = new(1024), _beams = new(256);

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
    }

    private static float Z(float ground) => Math.Clamp(ground / 4096f, 1e-5f, 1f);

    private static void Quad(List<Vertex> into, in Vertex a, in Vertex b, in Vertex c, in Vertex d) => into.AddRange([a, b, c, c, b, d]);

    /// <summary>폭풍 구체. <paramref name="gather"/> 0..1 = 모인 정도, <paramref name="heat"/> = 쏘기 직전·직후의 달아오름, <paramref name="loose"/> 0..1 = 풀려 흩어진 정도.</summary>
    public void Orb(Vector2 center, float ground, float radius, float seed, float gather, float heat, float power, float loose, float time)
    {
        Vertex At(float x, float y) => new(new XnaVector3(center.X + x * radius, center.Y - y * radius, Z(ground)),
            new XnaVector4(x, y, seed, gather), new XnaVector4(heat, power, loose, time), default);
        Quad(_orbs, At(-Reach, Reach), At(Reach, Reach), At(-Reach, -Reach), At(Reach, -Reach));
    }

    /// <summary>구체 밑 바닥을 기는 전류. <paramref name="radius"/> = 바닥 반지름(세로는 절반으로 눌린다).</summary>
    public void Floor(Vector2 foot, float radius, float seed, float heat, float power, float time)
    {
        Vertex At(float x, float y) => new(new XnaVector3(foot.X + x * radius, foot.Y + y * radius * 0.5f, Z(foot.Y + y * radius * 0.5f)),
            new XnaVector4(x, y, seed, power), new XnaVector4(heat, 0f, 0f, time), default);
        Quad(_floors, At(-1f, -1f), At(1f, -1f), At(-1f, 1f), At(1f, 1f));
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

    /// <summary>돌조각의 세모 하나. 색은 이미 빛을 셈한 값.</summary>
    public void Facet(bool front, Vector2 a, Vector2 b, Vector2 c, float ground, Vector3 color, float alpha)
    {
        var tint = new XnaVector4(color.X, color.Y, color.Z, alpha);
        var into = front ? _front : _behind;
        foreach (var p in (ReadOnlySpan<Vector2>)[a, b, c]) into.Add(new Vertex(new XnaVector3(p.X, p.Y, Z(ground)), tint, default, default));
    }

    /// <summary>모은 것을 그린다(빛 곱한 뒤). 바닥 → 뒤쪽 돌 → 구체 → 앞쪽 돌 → 방전.</summary>
    public void Draw(GraphicsDevice device, Matrix world, Int2 size, IsoMath? iso, DepthStencilState? depth, Texture2D? ground, Vector2 camera, Vector2 view)
    {
        if (_orbs.Count + _beams.Count + _front.Count + _behind.Count == 0) return;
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
        device.DepthStencilState = depth ?? DepthStencilState.None;
        device.RasterizerState = RasterizerState.CullNone;
        Pass(device, "Floor", _floors);
        Pass(device, "Shard", _behind);
        Pass(device, "Orb", _orbs);
        Pass(device, "Shard", _front);
        Pass(device, "Beam", _beams);
    }

    private Vertex[] _scratch = new Vertex[1024];

    private void Pass(GraphicsDevice device, string technique, List<Vertex> verts)
    {
        if (verts.Count == 0) return;
        if (_scratch.Length < verts.Count) _scratch = new Vertex[verts.Count * 2];
        verts.CopyTo(_scratch);
        _fx.CurrentTechnique = _fx.Techniques[technique];
        foreach (var pass in _fx.CurrentTechnique.Passes)
        {
            pass.Apply();
            device.DrawUserPrimitives(PrimitiveType.TriangleList, _scratch, 0, verts.Count / 3);
        }
    }

    public void Dispose() => _fx.Dispose();
}
