using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;
using Rectangle = Microsoft.Xna.Framework.Rectangle;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;
using XnaVector4 = Microsoft.Xna.Framework.Vector4;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>컷신 한 순간의 화면(좌표 = 방 메시: X = Tx, Y = −Ty, Z = 위, 단위 = 하위 칸).</summary>
public sealed record CinemaFrame
{
    public required XnaVector3 Eye { get; init; }
    public required XnaVector3 Target { get; init; }
    public XnaVector3 UpHint { get; init; } = XnaVector3.UnitZ;
    /// <summary>세로 화각(라디안).</summary>
    public required float Fov { get; init; }
    /// <summary>초점까지의 거리와 초점 밖이 흐려지는 정도.</summary>
    public float Focus { get; init; } = 4f;
    public float Blur { get; init; }
    /// <summary>공기: 시작 거리, 짙기, 낮게 깔린 짙기, 깔린 높이.</summary>
    public XnaVector4 Air { get; init; } = new(0f, 0.018f, 0.05f, 0.7f);
    public float Shafts { get; init; } = 0.012f;
    public float ShaftReach { get; init; } = 16f;
    /// <summary>화면에 보일 달의 방향. 빛이 오는 쪽은 방의 달(<see cref="RoomSky.Moon"/>) 그대로다.</summary>
    public required XnaVector3 Disc { get; init; }
    /// <summary>달의 반지름(라디안). 멀리서 당겨 찍은 장면일수록 크다.</summary>
    public float DiscSize { get; init; } = 0.028f;
    /// <summary>또렷한 그림자를 셈할 자리와 반폭.</summary>
    public required XnaVector3 ShadowAt { get; init; }
    public float ShadowHalf { get; init; } = 4.5f;
    /// <summary>뚜껑의 자리(모형 → 방). null 이면 평소에 누운 자리.</summary>
    public Matrix? Lid { get; init; }
    /// <summary>등불과 하늘빛의 세기. 관 속에서는 둘 다 거의 들지 않는다.</summary>
    public float Lamplight { get; init; } = 1f;
    /// <summary>장면에만 있는 작은 빛: 자리, 닿는 거리, 색. null 이면 없다.</summary>
    public (XnaVector3 At, float Radius, XnaVector3 Color)? Ember { get; init; }
    public float Skylight { get; init; } = 1f;
    public CinemaFigure? Figure { get; init; }
    /// <summary>위아래 띠의 두께(0 = 없음)와 화면 밝기.</summary>
    public float Bars { get; init; }
    public float Bright { get; init; } = 1f;
    /// <summary>게임 화면이 비치는 정도(0 = 컷신만).</summary>
    public float Game { get; init; }
}

/// <summary>컷신에 세우는 주인공 그림 한 장.</summary>
public sealed record CinemaFigure(Texture2D Texture, XnaVector3 Foot, float Height)
{
    public float Turn { get; init; }
    public XnaVector3 Base { get; init; }
    /// <summary>등진 쪽에서 걸리는 테두리 빛 둘(그림 좌표의 방향, 색).</summary>
    public (Vector2 From, XnaVector3 Color) Cool { get; init; }
    public (Vector2 From, XnaVector3 Color) Warm { get; init; }
    /// <summary>얼굴 쪽 빛: 자리(그림 좌표), 크기, 색.</summary>
    public (Vector2 At, float Size, XnaVector3 Color) Key { get; init; }
}

/// <summary>
/// 컷신 카메라(2026-12-26): 게임이 쓰는 바깥 방 메시를 원근으로 그린다. 재질·달빛 무늬·등불이 게임과 같은 자료라 마지막에 카메라가 게임의 각도로 돌아오면 화면이 그대로 이어진다.
/// 결과는 선형 HDR 월드 그림이고 톤매핑은 <see cref="HdrScene"/> 이 한다.
/// </summary>
public sealed class Cinema : IDisposable
{
    private const int ShadowSize = 2048, MaxFlames = 160;

    private bool _close;
    private readonly GraphicsDevice _device;
    private readonly Effect _fx;
    private readonly RoomMesh _room;
    private readonly float _middle;
    private readonly RenderTarget2D _shadow;
    private RenderTarget2D? _scene, _work, _beams, _beamsSoft;
    private readonly FlameVertex[] _flames = new FlameVertex[MaxFlames * 6];

    private static readonly BlendState AlphaOnly = new() { Name = "CinemaDepth", ColorWriteChannels = ColorWriteChannels.Alpha, ColorSourceBlend = Blend.One, ColorDestinationBlend = Blend.Zero, AlphaSourceBlend = Blend.One, AlphaDestinationBlend = Blend.Zero };
    private static readonly BlendState Over = new() { Name = "CinemaOver", ColorWriteChannels = ColorWriteChannels.Red | ColorWriteChannels.Green | ColorWriteChannels.Blue, ColorSourceBlend = Blend.One, ColorDestinationBlend = Blend.InverseSourceAlpha, AlphaSourceBlend = Blend.One, AlphaDestinationBlend = Blend.InverseSourceAlpha };
    private static readonly BlendState Add = new() { Name = "CinemaAdd", ColorWriteChannels = ColorWriteChannels.Red | ColorWriteChannels.Green | ColorWriteChannels.Blue, ColorSourceBlend = Blend.One, ColorDestinationBlend = Blend.One, AlphaSourceBlend = Blend.One, AlphaDestinationBlend = Blend.One };

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, Pack = 1)]
    private readonly struct FlameVertex(XnaVector3 pos, Color color, XnaVector2 uv) : IVertexType
    {
        public readonly XnaVector3 Pos = pos;
        public readonly Color Tint = color;
        public readonly XnaVector2 Uv = uv;
        private static readonly VertexDeclaration Layout = new(
            new VertexElement(0, VertexElementFormat.Vector3, VertexElementUsage.Position, 0),
            new VertexElement(12, VertexElementFormat.Color, VertexElementUsage.Color, 0),
            new VertexElement(16, VertexElementFormat.Vector2, VertexElementUsage.TextureCoordinate, 0));
        VertexDeclaration IVertexType.VertexDeclaration => Layout;
    }

    private Cinema(GraphicsDevice device, Effect fx, RoomMesh room, int cells)
    {
        (_device, _fx, _room, _middle) = (device, fx, room, (cells - 1) * 0.5f);
        _shadow = new RenderTarget2D(device, ShadowSize, ShadowSize, false, SurfaceFormat.Single, DepthFormat.Depth24, 0, RenderTargetUsage.DiscardContents);
    }

    /// <summary>셰이더를 못 읽으면 null(컷신 없이 바로 시작한다). <paramref name="cells"/> = 방 한 변의 하위 칸 수.</summary>
    internal static Cinema? TryLoad(GraphicsDevice device, RoomMesh room, int cells, IAppLog log)
    {
        if (room.Sky is null) return null;
        try
        {
            return new Cinema(device, new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "Cinema.mgfxo"))), room, cells);
        }
        catch (Exception e)
        {
            log.Info($"CINEMA off reason=\"{e.GetType().Name}: {e.Message}\"");
            return null;
        }
    }

    private void Set(string name, float v) => _fx.Parameters[name]?.SetValue(v);
    private void Set(string name, XnaVector2 v) => _fx.Parameters[name]?.SetValue(v);
    private void Set(string name, XnaVector3 v) => _fx.Parameters[name]?.SetValue(v);
    private void Set(string name, XnaVector4 v) => _fx.Parameters[name]?.SetValue(v);
    private void Set(string name, Matrix v) => _fx.Parameters[name]?.SetValue(v);
    private void Set(string name, Texture2D? v) { if (v is not null) _fx.Parameters[name]?.SetValue(v); }

    private RenderTarget2D Ensure(ref RenderTarget2D? target, int w, int h, DepthFormat depth = DepthFormat.None)
    {
        if (target is not null && target.Width == w && target.Height == h) return target;
        target?.Dispose();
        return target = new RenderTarget2D(_device, w, h, false, SurfaceFormat.HalfVector4, depth, 0, RenderTargetUsage.PreserveContents);
    }

    /// <summary>장면을 선형 HDR 로 그려 <paramref name="world"/> 에 담는다.</summary>
    public void Draw(SpriteBatch batch, Texture2D pixel, RenderTarget2D world, CinemaFrame f, float time)
    {
        int w = world.Width, h = world.Height;
        var sky = _room.Sky!;
        var scene = Ensure(ref _scene, w, h, DepthFormat.Depth24);
        var work = Ensure(ref _work, w, h);
        var beams = Ensure(ref _beams, w / 2, h / 2);
        var soft = Ensure(ref _beamsSoft, w / 2, h / 2);

        var ahead = XnaVector3.Normalize(f.Target - f.Eye);
        var right = XnaVector3.Normalize(XnaVector3.Cross(ahead, f.UpHint));
        var up = XnaVector3.Cross(right, ahead);
        var aspect = w / (float)h;
        var reach = XnaVector3.Distance(f.Eye, f.Target);
        var near = MathF.Max(0.04f, reach - 40f);
        var viewProj = Matrix.CreateLookAt(f.Eye, f.Target, f.UpHint) * Matrix.CreatePerspectiveFieldOfView(f.Fov, aspect, near, near + 130f);
        var tall = MathF.Tan(f.Fov * 0.5f);
        var moon = XnaVector3.Normalize(new XnaVector3(sky.Moon.X, -sky.Moon.Y, sky.Moon.Z));
        var moonProj = Matrix.CreateLookAt(f.ShadowAt + moon * 18f, f.ShadowAt, XnaVector3.UnitZ) * Matrix.CreateOrthographic(f.ShadowHalf * 2f, f.ShadowHalf * 2f, 2f, 26f);

        Set("ViewProj", viewProj);
        Set("MoonProj", moonProj);
        Set("Eye", f.Eye);
        Set("Right", right);
        Set("Up", up);
        Set("Ahead", ahead);
        Set("Lens2", new XnaVector2(tall * aspect, tall));
        Set("Time", time);
        Set("Moon", moon);
        Set("MoonColor", sky.MoonColor);
        Set("Fill", sky.Fill * f.Skylight);
        Set("DiscSize", f.DiscSize);
        Set("DiscAt", XnaVector3.Normalize(f.Disc));
        Set("SkyLow", new XnaVector3(0.030f, 0.036f, 0.048f));
        Set("SkyHigh", new XnaVector3(0.006f, 0.008f, 0.014f));
        Set("Span", new XnaVector2(_middle, sky.Span));
        Set("Mask", sky.Mask);
        _close = f.Ember is not null;
        Lamps(f, time);
        if (_room.Lid is { } lid) lid.Pose = f.Lid ?? lid.Rest;

        // 그림자 지도
        _device.SetRenderTarget(_shadow);
        _device.Clear(Color.White);
        _device.BlendState = BlendState.Opaque;
        _device.DepthStencilState = DepthStencilState.Default;
        _device.RasterizerState = RasterizerState.CullNone;
        var cast = Reach(f.ShadowAt, f.ShadowHalf + 1f, moon * 9f);
        foreach (var part in _room.Parts)
            if (part.Wild && part.Name != "wild_ground") DrawPart(part, "Cast", cast);
        if (f.Figure is { } shade) DrawFigure(shade, moon, "CardCast");
        Set("Shadow", _shadow);

        // 색과 거리
        _device.SetRenderTarget(scene);
        _device.Clear(ClearOptions.DepthBuffer, Color.Black, 1f, 0);
        Full(batch, pixel, "Sky", BlendState.Opaque, w, h);
        _device.BlendState = BlendState.Opaque;
        _device.DepthStencilState = DepthStencilState.Default;
        _device.RasterizerState = RasterizerState.CullNone;
        var seen = Seen(f, ahead, right, up, tall, aspect);
        foreach (var part in _room.Parts)
            // 관 속에서 올려다볼 때는 관과 뚜껑만 그린다. 곁의 풀이나 가지는 끝만 걸려 떠 있는 듯 보인다
            if (part.Wild && (!_close || part.Name is "wild_wood" or "wild_iron" or "wild_scratch")) DrawPart(part, part.Name == "wild_ground" ? "Ground" : "Wild", seen);
        if (f.Figure is { } figure)
        {
            _device.BlendState = AlphaOnly;
            DrawFigure(figure, right, "CardDepth");
            _device.BlendState = Over;
            _device.DepthStencilState = DepthStencilState.DepthRead;
            DrawFigure(figure, right, "Card");
        }
        DrawFlames(right, up, f.Eye);

        // 빛줄기 → 공기 → 초점
        Set("AirAt", f.Air);
        Set("AirColor", new XnaVector3(0.030f, 0.037f, 0.049f));
        Set("ShaftPower", f.Shafts);
        Set("ShaftReach", f.ShaftReach);
        Step(batch, scene, beams, "Shafts");
        Set("Texel", new XnaVector2(1f / beams.Width, 1f / beams.Height));
        Step(batch, beams, soft, "Soft");
        Set("Beams", soft);
        Step(batch, scene, work, "Air");
        Set("Focus", f.Focus);
        Set("Blur", f.Blur);
        Set("Aspect", aspect);
        if (f.Blur <= 0f)
        {
            Step(batch, work, world, "Plain");
            return;
        }
        Step(batch, work, scene, "Lens");
        Set("Texel", new XnaVector2(1f / w, 1f / h));
        Step(batch, scene, world, "Calm");
    }

    /// <summary>톤매핑이 끝난 그림에 띠와 가장자리 어둠, 필름 결을 입힌다.</summary>
    public void Print(SpriteBatch batch, RenderTarget2D world, CinemaFrame f, float time)
    {
        var work = Ensure(ref _work, world.Width, world.Height);
        Set("Bars", new XnaVector2(f.Bars, f.Bright));
        Set("Time", time);
        Step(batch, world, work, "Print");
        Step(batch, work, world, "Plain");
    }

    private void Lamps(CinemaFrame f, float time)
    {
        var at = new XnaVector4[6];
        var color = new XnaVector3[6];
        var k = 0;
        foreach (var lamp in _room.Sky!.Lamps.OrderBy(l => XnaVector3.DistanceSquared(new XnaVector3(l.At.X, -l.At.Y, l.At.Z), f.ShadowAt)).Take(6))
        {
            var beat = 1f + lamp.Flicker * (0.6f * MathF.Sin(time * 9.1f + k * 2.3f) * MathF.Sin(time * 5.3f + k) + 0.4f * MathF.Sin(time * 13.7f + k * 4.1f)) * 0.6f;
            at[k] = new XnaVector4(lamp.At.X, -lamp.At.Y, lamp.At.Z + 0.06f, lamp.Radius / 45.25f * 1.25f);
            color[k++] = new XnaVector3(MathF.Pow(lamp.Color.R / 255f, 2.2f), MathF.Pow(lamp.Color.G / 255f, 2.2f), MathF.Pow(lamp.Color.B / 255f, 2.2f)) * (lamp.Power * beat * f.Lamplight * 2.1f);
        }
        if (f.Ember is { } ember)
        {
            at[5] = new XnaVector4(ember.At, ember.Radius);
            color[5] = ember.Color;
        }
        _fx.Parameters["LampAt"]?.SetValue(at);
        _fx.Parameters["LampColor"]?.SetValue(color);
    }

    // ── 보이는 조각만 ────────────────────────────────────────

    private static void Include(ref RectF box, XnaVector3 p)
    {
        // RoomMesh.Chunk 와 같은 좌표(맵 가운데 세로줄이 원점인 화면 px)
        float x = 32f * (p.X + p.Y), y = 16f * (p.X - p.Y) - RoomHeightMap.ZPx * p.Z;
        box = new RectF(MathF.Min(box.X0, x), MathF.Min(box.Y0, y), MathF.Max(box.X1, x), MathF.Max(box.Y1, y));
    }

    private static readonly RectF Nothing = new(float.MaxValue, float.MaxValue, float.MinValue, float.MinValue);

    private static RectF Reach(XnaVector3 at, float half, XnaVector3 toward)
    {
        var box = Nothing;
        for (var k = 0; k < 8; k++)
        {
            var c = at + new XnaVector3((k & 1) * 2 - 1, (k >> 1 & 1) * 2 - 1, 0f) * half + ((k & 4) != 0 ? toward : XnaVector3.Zero);
            Include(ref box, new XnaVector3(c.X, c.Y, MathF.Max(-1f, c.Z)));
        }
        return box.Inflate(24f);
    }

    /// <summary>시야 뿔에서 메시가 있을 높이(−1.5..16칸)와 거리(45칸) 안만 화면 범위로 옮긴다.</summary>
    private static RectF Seen(CinemaFrame f, XnaVector3 ahead, XnaVector3 right, XnaVector3 up, float tall, float aspect)
    {
        var box = Nothing;
        var gap = XnaVector3.Distance(f.Eye, f.Target);
        for (var i = 0; i <= 4; i++)
            for (var j = 0; j <= 4; j++)
            {
                var ray = ahead + right * ((i * 0.5f - 1f) * tall * aspect * 1.05f) + up * ((j * 0.5f - 1f) * tall * 1.05f);
                float from = MathF.Max(0f, gap - 40f), to = gap + 45f;
                if (MathF.Abs(ray.Z) > 1e-4f)
                {
                    float a = (-1.5f - f.Eye.Z) / ray.Z, b = (16f - f.Eye.Z) / ray.Z;
                    (a, b) = (MathF.Min(a, b), MathF.Max(a, b));
                    (from, to) = (MathF.Max(from, a), MathF.Min(to, b));
                }
                if (from >= to) continue;
                Include(ref box, f.Eye + ray * from);
                Include(ref box, f.Eye + ray * to);
            }
        return box.X0 > box.X1 ? box : box.Inflate(60f);
    }

    private void Material(RoomMesh.Part part, string technique)
    {
        _fx.CurrentTechnique = _fx.Techniques[technique];
        Set("Bend", part.Name is "wild_bough" or "wild_trunk" ? 0.0045f : 0f);
        // 뚜껑에 바싹 댄 장면에서는 손톱자국이 파인 어둠으로 보인다
        Set("MatColor", _close && part.Name == "wild_scratch" ? part.Color * 0.12f : part.Color);
        Set("Rough", part.Rough);
        Set("HasDiffuse", part.Diffuse is null ? 0f : 1f);
        Set("HasNormal", part.Normal is null ? 0f : 1f);
        Set("Diffuse", part.Diffuse);
        Set("Normal", part.Normal);
        Set("Diffuse2", part.Diffuse2);
        Set("Normal2", part.Normal2);
    }

    private void DrawPart(RoomMesh.Part part, string technique, RectF seen)
    {
        Material(part, technique);
        _device.SetVertexBuffer(part.Vertices);
        _device.Indices = part.Indices;
        foreach (var pass in _fx.CurrentTechnique.Passes)
        {
            pass.Apply();
            if (part.Chunks.Length == 0)
            {
                _device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, part.Triangles);
                continue;
            }
            int start = 0, triangles = 0;
            foreach (var c in part.Chunks)
            {
                if (c.Bounds.X1 < seen.X0 || c.Bounds.X0 > seen.X1 || c.Bounds.Y1 < seen.Y0 || c.Bounds.Y0 > seen.Y1) continue;
                if (triangles > 0 && start + triangles * 3 == c.Start) triangles += c.Triangles;
                else
                {
                    if (triangles > 0) _device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, start, triangles);
                    (start, triangles) = (c.Start, c.Triangles);
                }
            }
            if (triangles > 0) _device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, start, triangles);
        }
    }

    private void DrawFigure(CinemaFigure f, XnaVector3 right, string technique)
    {
        if (technique == "CardCast") right = XnaVector3.Cross(XnaVector3.UnitZ, right);
        right = XnaVector3.Normalize(new XnaVector3(right.X, right.Y, 0f));
        var up = XnaVector3.UnitZ * MathF.Cos(f.Turn) + right * MathF.Sin(f.Turn);
        var side = (right * MathF.Cos(f.Turn) - XnaVector3.UnitZ * MathF.Sin(f.Turn)) * (f.Height * f.Texture.Width / f.Texture.Height * 0.5f);
        up *= f.Height;
        VertexPositionTexture V(XnaVector3 p, float u, float v) => new(p, new XnaVector2(u, v));
        VertexPositionTexture a = V(f.Foot - side + up, 0, 0), b = V(f.Foot + side + up, 1, 0), c = V(f.Foot + side, 1, 1), d = V(f.Foot - side, 0, 1);
        Set("Figure", f.Texture);
        Set("CardTexel", new XnaVector2(1f / f.Texture.Width, 1f / f.Texture.Height));
        Set("CardBase", f.Base);
        Set("CardDirA", f.Cool.From.ToXna());
        Set("CardGlowA", f.Cool.Color);
        Set("CardDirB", f.Warm.From.ToXna());
        Set("CardGlowB", f.Warm.Color);
        Set("CardKey", new XnaVector4(f.Key.At.X, f.Key.At.Y, MathF.Max(0.01f, f.Key.Size), 1f));
        Set("CardFront", f.Key.Color);
        _fx.CurrentTechnique = _fx.Techniques[technique];
        foreach (var pass in _fx.CurrentTechnique.Passes)
        {
            pass.Apply();
            _device.DrawUserPrimitives(PrimitiveType.TriangleList, new[] { a, b, c, a, c, d }, 0, 2);
        }
    }

    private void DrawFlames(XnaVector3 right, XnaVector3 up, XnaVector3 eye)
    {
        var n = 0;
        void Flame(XnaVector3 at, float size, float power, float seed)
        {
            if (n + 6 > _flames.Length || XnaVector3.DistanceSquared(at, eye) > 900f) return;
            // 심지에서 위로 2.6, 아래로 1.8 만큼 번짐까지 담는다
            XnaVector3 P(float x, float y) => at + right * (x * size) + up * (y * size);
            var c = new Color(power, power, power, seed);
            FlameVertex a = new(P(-2.4f, 2.8f), c, new(-2.4f, 2.8f)), b = new(P(2.4f, 2.8f), c, new(2.4f, 2.8f)), d = new(P(2.4f, -2f), c, new(2.4f, -2f)), e = new(P(-2.4f, -2f), c, new(-2.4f, -2f));
            _flames[n++] = a; _flames[n++] = b; _flames[n++] = d;
            _flames[n++] = a; _flames[n++] = d; _flames[n++] = e;
        }
        var k = 0;
        foreach (var c in _room.Candles.OrderBy(c => XnaVector3.DistanceSquared(new XnaVector3(c.X, -c.Y, c.Z), eye)).Take(MaxFlames - 12))
            Flame(new XnaVector3(c.X, -c.Y, c.Z), 0.075f, 0.62f, k++ * 0.137f % 1f);
        foreach (var l in _room.Sky!.Lamps.Take(12))
            Flame(new XnaVector3(l.At.X, -l.At.Y, l.At.Z - 0.06f), 0.10f, 0.9f, k++ * 0.137f % 1f);
        if (n == 0) return;
        _device.BlendState = Add;
        _device.DepthStencilState = DepthStencilState.DepthRead;
        _fx.CurrentTechnique = _fx.Techniques["Flame"];
        foreach (var pass in _fx.CurrentTechnique.Passes)
        {
            pass.Apply();
            _device.DrawUserPrimitives(PrimitiveType.TriangleList, _flames, 0, n / 3);
        }
    }

    // ── 화면 단계 ─────────────────────────────────────────────

    private void Full(SpriteBatch batch, Texture2D source, string technique, BlendState blend, int w, int h)
    {
        _fx.CurrentTechnique = _fx.Techniques[technique];
        Set("MatrixTransform", Matrix.CreateOrthographicOffCenter(0, w, h, 0, 0, -1));
        batch.Begin(SpriteSortMode.Immediate, blend, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, _fx);
        batch.Draw(source, new Rectangle(0, 0, w, h), Color.White);
        batch.End();
    }

    private void Step(SpriteBatch batch, Texture2D source, RenderTarget2D target, string technique)
    {
        _device.SetRenderTarget(target);
        Set("Source", source);
        Full(batch, source, technique, BlendState.Opaque, target.Width, target.Height);
    }

    public void Dispose()
    {
        _shadow.Dispose();
        _scene?.Dispose();
        _work?.Dispose();
        _beams?.Dispose();
        _beamsSoft?.Dispose();
        _fx.Dispose();
    }
}
