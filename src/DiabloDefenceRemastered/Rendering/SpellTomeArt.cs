using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;
using Point3 = Microsoft.Xna.Framework.Vector3;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>회전하는 마법서와 돌 받침. 작게 투영한 메시를 획득물과 같은 조명·가림 경로로 보낸다.</summary>
internal sealed class SpellTomeArt : IDisposable
{
    public const int Width = 56, Height = 96, Foot = 84;
    private const int Scale = 3;
    private readonly VertexPositionColor[] _vertices = new VertexPositionColor[6144];
    private int _count;
    private BasicEffect? _effect;
    private RenderTarget2D? _target;
    private float _sin, _cos, _lift;

    public static float Lift(float t) => 52f + 2.3f * MathF.Sin(t * 1.85f);

    // 월드 타깃을 묶기 전에 호출한다. 한 방의 마법서는 같은 회전 위상을 공유한다.
    public Texture2D Render(GraphicsDevice device, float time)
    {
        _target ??= new RenderTarget2D(device, Width * Scale, Height * Scale, false, SurfaceFormat.Color, DepthFormat.Depth24);
        _effect ??= new BasicEffect(device)
        {
            VertexColorEnabled = true,
            Projection = Matrix.CreateOrthographicOffCenter(0, Width, Height, 0, 0, -1)
        };
        _count = 0;
        Pedestal();
        (_sin, _cos) = MathF.SinCos(time * 0.72f - 0.9f);
        _lift = Lift(time) / 0.8660254f;
        Leaf(-1, time);
        Leaf(1, time);
        TurnPage(time);

        device.SetRenderTarget(_target);
        device.Clear(Color.Transparent);
        device.BlendState = BlendState.Opaque;
        device.DepthStencilState = DepthStencilState.Default;
        device.RasterizerState = RasterizerState.CullNone;
        foreach (var pass in _effect.CurrentTechnique.Passes)
        {
            pass.Apply();
            device.DrawUserPrimitives(PrimitiveType.TriangleList, _vertices, 0, _count / 3);
        }
        return _target;
    }

    private void Vertex(Vector3 p, Color color)
    {
        var screen = new Point3(Width * 0.5f + p.X, Foot + 0.5f * p.Y - 0.8660254f * p.Z,
                                0.65f - (0.8660254f * p.Y + 0.5f * p.Z) / 128f);
        _vertices[_count++] = new VertexPositionColor(screen, color);
    }

    private void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color left, Color right)
    {
        Vertex(a, left); Vertex(b, right); Vertex(c, right);
        Vertex(a, left); Vertex(c, right); Vertex(d, left);
    }

    // 받침의 단면을 돌려 깎고 금속 띠와 세로 홈에 서로 다른 반사광을 준다.
    private void Pedestal()
    {
        ReadOnlySpan<(float Radius, float Z, bool Brass)> profile =
        [
            (14, 0, false), (14, 2, false), (12, 3, false), (12, 5, false), (9, 6, false),
            (8, 8, true), (7, 9, false), (6, 19, false), (8, 21, true), (8, 22, false),
            (12, 24, false), (14, 25, true), (14, 27, false), (13, 28, true), (10, 28, false),
            (9, 28.2f, true), (3, 28.2f, false), (0, 28.2f, true)
        ];
        const int sides = 24;
        for (var j = 0; j < sides; j++)
        {
            var angle = j * MathF.Tau / sides;
            var (s, c) = MathF.SinCos(angle);
            var (sn, cn) = MathF.SinCos(angle + MathF.Tau / sides);
            var key = Math.Max(0f, s * 0.65f - c * 0.75f);
            for (var i = 1; i < profile.Length; i++)
            {
                var (r, z, _) = profile[i - 1];
                var (next, top, brass) = profile[i];
                var shade = 0.18f + 0.37f * key + 0.32f * Math.Clamp(r - next, -0.4f, 1f);
                if (i == 7 && j % 3 == 0) shade *= 0.24f;
                shade += StableHash.ToSigned(StableHash.Of((uint)i, (uint)j)) * 0.11f;
                var color = brass
                    ? Color.Lerp(new Color(41, 22, 9), new Color(214, 163, 91), shade + 0.18f * MathF.Pow(key, 12f))
                    : Color.Lerp(new Color(17, 14, 13), new Color(108, 102, 99), shade);
                Quad(new(c * r, s * r, z), new(cn * r, sn * r, z), new(cn * next, sn * next, top),
                     new(c * next, s * next, top), color, color);
            }
            if (j % 3 != 0) continue;
            Vector3 Inlay(float x, float y) => new(c * x - s * y, s * x + c * y, 28.35f);
            var gilt = new Color(232, 172, 79);
            var bronze = new Color(130, 76, 29);
            Quad(Inlay(2, 0), Inlay(4, -1.25f), Inlay(10, 0), Inlay(4, 1.25f), gilt, bronze);
        }
    }

    // 책등을 중심으로 회전하고 책장이 읽히도록 앞쪽으로 살짝 기울인다.
    private Vector3 Book(float x, float y, float z)
    {
        var depth = x * _sin + y * _cos;
        return new Vector3(x * _cos - y * _sin, depth * 0.985f + z * 0.174f, _lift + z * 0.985f - depth * 0.174f);
    }

    private void Leaf(int side, float time)
    {
        var leather = new Color(92, 29, 19);
        var edge = new Color(223, 151, 56);
        var shadow = new Color(91, 50, 23);
        var paper = new Color(255, 217, 135);
        var ink = new Color(108, 52, 25);
        Vector3 Cover(float x, float y, float h) => Book(side * x, y, 0.24f * x + h);
        Vector3 Page(float x, float y, float h = 0f) => Cover(x, y, 3.2f + h + 1.75f * MathF.Sin(x * MathF.PI / 16f));

        // 붉은 가죽 표지와 황동 귀퉁이, 겹친 양피지의 단면.
        Quad(Cover(0, -12, 0), Cover(18, -12, 0), Cover(18, 12, 0), Cover(0, 12, 0), leather, leather);
        for (var end = -1; end <= 1; end += 2)
        {
            var y = end * 12f;
            Quad(Cover(0, y, -1.5f), Cover(18, y, -1.5f), Cover(18, y, 0), Cover(0, y, 0), shadow, leather);
            Quad(Cover(14, y, 0.1f), Cover(18, y, 0.1f), Cover(18, y * 0.7f, 0.1f), Cover(14, y * 0.7f, 0.1f), edge, paper);
            Quad(Cover(0, y * 0.9f, 0), Cover(16, y * 0.9f, 0), Page(16, y * 0.9f), Page(0, y * 0.9f), shadow, edge);
        }
        Quad(Cover(18, -12, -1.5f), Cover(18, 12, -1.5f), Cover(18, 12, 0), Cover(18, -12, 0), leather, edge);
        for (var i = 0; i < 5; i++)
        {
            var color = i % 2 == 0 ? shadow : edge;
            Quad(Page(16, -10.8f, -i * 0.64f), Page(16, 10.8f, -i * 0.64f),
                 Page(16, 10.8f, -(i + 1) * 0.64f), Page(16, -10.8f, -(i + 1) * 0.64f), color, color);
        }

        Color Vellum(float x) => Color.Lerp(new Color(255, 249, 209), new Color(159, 99, 44),
            0.15f + 0.37f * x / 16f + side * _sin * 0.11f);
        for (var i = 0; i < 16; i++)
            Quad(Page(i, -10.8f), Page(i + 1, -10.8f), Page(i + 1, 10.8f), Page(i, 10.8f), Vellum(i), Vellum(i + 1));

        // 글줄이 종이의 굴곡을 따라가도록 짧게 끊어 그린다.
        for (var line = 0; line < 8; line++)
        {
            var y = line * 2.1f - 7.6f;
            for (var column = 0; column < (line % 3 == 2 ? 3 : 4); column++)
            {
                if (side < 0 && line < 3 && column is 1 or 2) continue;
                var x = 2.4f + column * 3f;
                var w = 1.8f + (line + column * 2) % 3 * 0.45f;
                var color = line == 0 ? leather : ink;
                Quad(Page(x, y, 0.12f), Page(x + w, y, 0.12f), Page(x + w, y + 0.7f, 0.12f), Page(x, y + 0.7f, 0.12f), color, color);
            }
        }
        if (side > 0) return;
        Quad(Page(8, -8, 0.3f), Page(11, -5, 0.3f), Page(8, -2, 0.3f), Page(5, -5, 0.3f), leather, ink);
        Quad(Page(8, -7, 0.5f), Page(9, -5, 0.5f), Page(8, -3, 0.5f), Page(7, -5, 0.5f), paper, edge);
        var sway = MathF.Sin(time * 2.5f);
        Quad(Page(3, 6, 0.24f), Page(5.3f, 6, 0.24f), Page(5.3f, 12.5f, 0.24f), Page(3, 12.5f, 0.24f), leather, new Color(182, 40, 22));
        Quad(Page(3, 12.5f, 0.24f), Page(5.3f, 12.5f, 0.24f), Book(-5 + sway, 14, -5), Book(-3 + sway, 14, -4), leather, new Color(201, 54, 23));
    }

    private void TurnPage(float time)
    {
        var t = time % 4.8f / 1.25f;
        if (t >= 1f) return;
        var angle = MathF.PI * t * t * (3f - 2f * t);
        var (sin, cos) = MathF.SinCos(angle);
        Vector3 Sheet(float x, float y) => Book(x * cos, y, 3.35f + x * (0.24f + sin * 0.88f)
            + (1.75f + 1.8f * sin) * MathF.Sin(x * MathF.PI / 16f));
        for (var i = 0; i < 16; i++)
        {
            var color = Color.Lerp(new Color(255, 237, 175), new Color(211, 142, 62), i / 16f);
            Quad(Sheet(i, -10.5f), Sheet(i + 1, -10.5f), Sheet(i + 1, 10.5f), Sheet(i, 10.5f), color, color);
        }
    }

    public void Dispose()
    {
        _effect?.Dispose();
        _target?.Dispose();
    }
}
