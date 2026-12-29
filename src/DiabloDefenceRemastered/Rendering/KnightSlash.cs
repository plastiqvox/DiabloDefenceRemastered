using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;
using Rectangle = Microsoft.Xna.Framework.Rectangle;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;
using XnaVector4 = Microsoft.Xna.Framework.Vector4;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 문지기 기사의 칼 궤적과 튀는 쇳가루(KnightSlash.fx). <see cref="KnightTrail"/> 이 지나온 자리를 넣고, <see cref="GraveSweep"/> 이 갖고 있다.
/// 궤적은 지금까지 그린 화면을 베껴 두고 꺾어 읽는다. 화면 전체를 비트는 <see cref="Distortion"/> 은 지도가 성겨 두꺼운 유리의 또렷한 테를 내지 못한다.
/// </summary>
internal sealed class KnightSlash : IDisposable
{
    private readonly struct Pane(XnaVector3 at, Color color, XnaVector4 way, XnaVector4 turn) : IVertexType
    {
        public readonly XnaVector3 At = at;
        public readonly Color Color = color;
        public readonly XnaVector4 Way = way, Turn = turn;
        public static readonly VertexDeclaration Declaration = new(
            new VertexElement(0, VertexElementFormat.Vector3, VertexElementUsage.Position, 0),
            new VertexElement(12, VertexElementFormat.Color, VertexElementUsage.Color, 0),
            new VertexElement(16, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 0),
            new VertexElement(32, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 1));
        VertexDeclaration IVertexType.VertexDeclaration => Declaration;
    }

    private readonly struct Point(XnaVector3 at, Color color, XnaVector2 way) : IVertexType
    {
        public readonly XnaVector3 At = at;
        public readonly Color Color = color;
        public readonly XnaVector2 Way = way;
        public static readonly VertexDeclaration Declaration = new(
            new VertexElement(0, VertexElementFormat.Vector3, VertexElementUsage.Position, 0),
            new VertexElement(12, VertexElementFormat.Color, VertexElementUsage.Color, 0),
            new VertexElement(16, VertexElementFormat.Vector2, VertexElementUsage.TextureCoordinate, 0));
        VertexDeclaration IVertexType.VertexDeclaration => Declaration;
    }

    private Effect? _fx;
    private RenderTarget2D? _scene;
    private Pane[] _panes = new Pane[2048];
    private Point[] _points = new Point[2048];
    private int _paned, _count;
    private Vector2 _low, _high;
    private (Texture2D Mask, XnaVector4 At, float Foot)? _body;
    private Vector2 _hero;

    public void Load(GraphicsDevice device, IAppLog log)
    {
        try
        {
            _fx = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "KnightSlash.mgfxo")));
        }
        catch (Exception e)
        {
            log.Info($"KNIGHT slash=off reason=\"{e.Message}\"");
        }
    }

    public void Clear()
    {
        _paned = _count = 0;
        (_low, _high) = (new(float.MaxValue), new(float.MinValue));
    }

    /// <summary>안쪽과 바깥쪽 선 사이를 채운다. <paramref name="along"/> 은 0 이 오래된 쪽, 1 이 지금 날이 있는 곳이고 <paramref name="powers"/> 는 자리마다의 세기, <paramref name="faces"/> 는 칼이 도는 면이 얼마나 이쪽을 보는가(0 이면 옆모습)다. 날 끝의 밝은 줄은 폭의 <paramref name="core"/> 자리에 놓인다.</summary>
    public void Band(ReadOnlySpan<Vector2> inner, ReadOnlySpan<Vector2> outer, ReadOnlySpan<float> along, ReadOnlySpan<float> lifts, ReadOnlySpan<float> powers, ReadOnlySpan<float> faces, float power, float core, float blood, float seed)
    {
        if (inner.Length < 2 || power <= .01f) return;
        int needed = _paned + (inner.Length - 1) * 6;
        if (needed > _panes.Length) Array.Resize(ref _panes, Math.Max(needed, _panes.Length * 2));
        // 지나온 길이는 지금 날에서 거꾸로 재지 않고 오래된 쪽부터 재야 결이 제자리에 머문다.
        float way = 0f;
        var (a, b) = Row(0, inner, outer, along, lifts, powers, faces);
        for (var i = 1; i < inner.Length; i++)
        {
            way += Vector2.Distance(Vector2.Lerp(inner[i], outer[i], core), Vector2.Lerp(inner[i - 1], outer[i - 1], core)) / 46f;
            var (c, d) = Row(i, inner, outer, along, lifts, powers, faces);
            _panes[_paned++] = a;
            _panes[_paned++] = b;
            _panes[_paned++] = c;
            _panes[_paned++] = c;
            _panes[_paned++] = b;
            _panes[_paned++] = d;
            (a, b) = (c, d);
        }

        (Pane In, Pane Out) Row(int i, ReadOnlySpan<Vector2> inner, ReadOnlySpan<Vector2> outer, ReadOnlySpan<float> along, ReadOnlySpan<float> lifts, ReadOnlySpan<float> powers, ReadOnlySpan<float> faces)
        {
            int before = Math.Max(0, i - 1), after = Math.Min(inner.Length - 1, i + 1);
            Vector2 ray = Unit(outer[i] - inner[i]), go = Unit(Vector2.Lerp(inner[after], outer[after], core) - Vector2.Lerp(inner[before], outer[before], core));
            var color = new Color(Math.Clamp(power * powers[i] * .5f, 0f, 1f), core, blood, faces[i]);
            var turn = new XnaVector4(ray.X, ray.Y, go.X, go.Y);
            _low = Vector2.Min(_low, Vector2.Min(inner[i], outer[i]));
            _high = Vector2.Max(_high, Vector2.Max(inner[i], outer[i]));
            return (new(Place(inner[i], lifts[i]), color, new(along[i], 0f, way, seed), turn), new(Place(outer[i], lifts[i]), color, new(along[i], 1f, way, seed), turn));
        }

        static Vector2 Unit(Vector2 v) => v / MathF.Max(v.Length(), 1e-3f);
    }

    /// <summary>날아가는 쇳가루나 날을 타고 흐르는 빛 하나. <paramref name="streak"/> 쪽이 앞이다.</summary>
    public void Fleck(Vector2 at, Vector2 streak, float width, float power, float lift, float blood = 0f)
    {
        if (power <= .02f) return;
        if (_count + 6 > _points.Length) Array.Resize(ref _points, _points.Length * 2);
        var side = new Vector2(-streak.Y, streak.X) * (width / MathF.Max(1e-3f, streak.Length()));
        var color = new Color(Math.Clamp(power * .5f, 0f, 1f), 0f, blood, 1f);
        Vector2 back = at - streak, front = at + streak * .16f;
        Point a = new(Place(back - side, lift), color, new(0f, 0f)), b = new(Place(back + side, lift), color, new(0f, 1f)),
            c = new(Place(front - side, lift), color, new(1f, 0f)), d = new(Place(front + side, lift), color, new(1f, 1f));
        _points[_count++] = a;
        _points[_count++] = b;
        _points[_count++] = c;
        _points[_count++] = c;
        _points[_count++] = b;
        _points[_count++] = d;
    }

    // 그림 깊이는 바닥 자리로 정한다.
    private static XnaVector3 Place(Vector2 p, float lift) => new(p.X, p.Y, Math.Clamp((p.Y + lift) / 4096f, 1e-5f, 1f));

    /// <summary>아르켄: 몸 뒤로 지나간 띠를 가릴 그림과, 띠를 덜 꺾을 주인공의 자리.</summary>
    public void Cover((Texture2D, XnaVector4, float)? body, Vector2 hero) => (_body, _hero) = (body, hero);

    /// <param name="scene">지금 그리고 있는 화면. 궤적 뒤로 비칠 부분만 베낀다.</param>
    /// <param name="iso">3D 방의 좌표. 있으면 방이 적은 깊이로 띠를 가린다.</param>
    public void Draw(SpriteBatch batch, Matrix world, RenderTarget2D scene, IsoMath? iso)
    {
        if (_fx is null || _paned + _count == 0) return;
        var device = batch.GraphicsDevice;
        if (_paned > 0) Copy(batch, world, scene);
        _fx.Parameters["ToClip"].SetValue(world * Matrix.CreateOrthographicOffCenter(0, scene.Width, scene.Height, 0, 0, -1));
        device.DepthStencilState = iso is not null ? DepthStencilState.DepthRead : DepthStencilState.None;
        device.RasterizerState = RasterizerState.CullNone;
        _fx.Parameters["Iso"].SetValue(iso is { } room ? new XnaVector3(room.H + 16f, room.N, 1f) : default);
        _fx.Parameters["Mask"].SetValue(_body?.Mask);
        _fx.Parameters["Body"].SetValue(_body?.At ?? default);
        _fx.Parameters["Hide"].SetValue(new XnaVector4(_body?.Foot ?? 0f, _body is null ? 0f : 1f, _hero.X, _hero.Y - 30f));
        if (_paned > 0)
        {
            _fx.Parameters["ToUv"].SetValue(new XnaVector2(world.M11 / scene.Width, world.M22 / scene.Height));
            _fx.Parameters["SceneTexture"].SetValue(_scene);
            device.BlendState = BlendState.AlphaBlend;
            _fx.CurrentTechnique = _fx.Techniques["Glass"];
            _fx.CurrentTechnique.Passes[0].Apply();
            device.DrawUserPrimitives(PrimitiveType.TriangleList, _panes, 0, _paned / 3, Pane.Declaration);
        }
        if (_count == 0) return;
        device.BlendState = BlendState.Additive;
        _fx.CurrentTechnique = _fx.Techniques["Fleck"];
        _fx.CurrentTechnique.Passes[0].Apply();
        device.DrawUserPrimitives(PrimitiveType.TriangleList, _points, 0, _count / 3, Point.Declaration);
    }

    private void Copy(SpriteBatch batch, Matrix world, RenderTarget2D scene)
    {
        var device = batch.GraphicsDevice;
        if (_scene is null || _scene.Width != scene.Width || _scene.Height != scene.Height || _scene.Format != scene.Format)
        {
            _scene?.Dispose();
            _scene = new RenderTarget2D(device, scene.Width, scene.Height, false, scene.Format, DepthFormat.None, 0, RenderTargetUsage.DiscardContents);
        }
        // 가장 많이 꺾이는 만큼 둘레를 넉넉히 베낀다.
        const float around = 44f;
        XnaVector2 low = XnaVector2.Transform((_low - new Vector2(around)).ToXna(), world), high = XnaVector2.Transform((_high + new Vector2(around)).ToXna(), world);
        var area = Rectangle.Intersect(scene.Bounds, new((int)low.X, (int)low.Y, (int)(high.X - low.X) + 2, (int)(high.Y - low.Y) + 2));
        device.SetRenderTarget(_scene);
        batch.Begin(SpriteSortMode.Deferred, BlendState.Opaque, SamplerState.PointClamp);
        if (!area.IsEmpty) batch.Draw(scene, area, area, Color.White);
        batch.End();
        device.SetRenderTarget(scene);
    }

    public void Dispose()
    {
        _fx?.Dispose();
        _scene?.Dispose();
    }
}
