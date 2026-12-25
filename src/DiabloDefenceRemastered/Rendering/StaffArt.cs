using System.Runtime.InteropServices;
using DiabloDefenceRemastered.Core.Art;
using Microsoft.Xna.Framework.Graphics;
using Matrix = Microsoft.Xna.Framework.Matrix;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;
using XnaVector4 = Microsoft.Xna.Framework.Vector4;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 연타 중 아르켄이 쥔 놋쇠 지팡이(3D). 몸은 1/15초마다 바뀌는 2D 그림(<see cref="CryptSheet.Combo"/>)이고 지팡이만 매 프레임 움직인다.
/// 몸 앞뒤는 바닥 y 도장으로 픽셀마다 가린다. 자리는 판정과 같은 <see cref="RoyalStaff"/> 에서 읽는다.
/// </summary>
internal sealed class StaffArt : IDisposable
{
    private const float Length = 140f;   // 구슬 가운데 → 끝(모형 단위)
    private const float Unit = 1.82f;    // 모형 단위 → 칸 px
    private const int Sides = 12;

    [StructLayout(LayoutKind.Sequential)]
    private struct Vertex : IVertexType
    {
        public XnaVector3 Position, Normal;
        public XnaVector4 Data;   // 바닥 y, 자루를 따라 잰 자리, 둘레, 종류(0 놋쇠, 1 그림자, 2 궤적) 또는 진하기

        private static readonly VertexDeclaration Declaration = new(
            new VertexElement(0, VertexElementFormat.Vector3, VertexElementUsage.Position, 0),
            new VertexElement(12, VertexElementFormat.Vector3, VertexElementUsage.Normal, 0),
            new VertexElement(24, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 0));
        readonly VertexDeclaration IVertexType.VertexDeclaration => Declaration;
    }

    // 구슬 가운데에서 잰 자리와 반지름. 꼭지 → 고리 위 마개 → (가는 심) → 아래 마개 → 자루와 마디 → 송곳 끝
    private static readonly (float S, float R)[] Profile =
    [
        (-25, 0), (-21, .9f), (-18.6f, .8f), (-18, 2.3f), (-16.4f, 2.6f), (-15.4f, 1.1f), (-14.2f, 1.2f), (-13.4f, 3.4f), (-12, 3.7f), (-11, 1.6f), (-10.4f, .9f),
        (-5, .9f), (5, .9f), (10.4f, .9f), (11, 1.8f), (12, 4f), (13.6f, 3.6f), (14.8f, 2.2f), (16.4f, 2.4f), (17.4f, 4.4f), (19, 4.5f), (20.2f, 2.6f), (23, 2.3f), (24.4f, 3.3f), (26, 3.2f), (27, 2.1f),
        (46, 2f), (47, 3f), (49.6f, 3.2f), (50.8f, 2f), (72, 1.95f), (73, 2.8f), (75, 2.8f), (76, 1.95f), (96, 1.9f), (97, 2.9f), (99.6f, 3f), (100.8f, 1.9f),
        (118, 1.9f), (119, 3.1f), (121.4f, 3.4f), (123, 2.3f), (126, 2.9f), (128, 2.6f), (140, 0),
    ];

    private readonly List<Vertex> _solid = [], _shade = [], _trail = [];
    private readonly List<int> _solidIndex = [], _shadeIndex = [], _trailIndex = [];
    private Effect? _fx;
    private RenderTarget2D? _standing;
    private float _alpha = 1f, _heat, _blood;

    internal void Load(GraphicsDevice device) =>
        _fx ??= new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "RoyalStaff.mgfxo")));

    internal void Clear()
    {
        _solid.Clear(); _solidIndex.Clear();
        _shade.Clear(); _shadeIndex.Clear();
        _trail.Clear(); _trailIndex.Clear();
    }

    /// <summary>방금 고른 몸 그림의 주먹에 지팡이를 쥐인다.</summary>
    /// <param name="t">화면에 보이는 순간의 연타 시각.</param>
    /// <param name="frame">그린 몸의 장. 지팡이의 시각이 장 경계를 막 넘었어도 손은 그림을 따른다.</param>
    /// <param name="heat">구슬이 달아오른 정도(파장으로 끝나는 3타).</param>
    /// <param name="arc">1·2타의 궤적이 붉은 날로 뻗는지(<see cref="RoyalArcArt"/>).</param>
    internal void Add(float t, int frame, Vector2 dir, Vector2 anchor, float scale, float alpha, float heat, bool arc)
    {
        float px = scale * .5f;
        (_alpha, _heat, _blood) = (alpha, heat, arc && t < RoyalStaff.Second + RoyalStaff.Turnover ? 1f : 0f);
        var pose = RoyalStaff.At(t, dir, frame);
        Build(pose, RoyalStaff.Row(dir, out _), frame, anchor, px);
        Shade(pose, anchor, px);
        Trail(t, dir, pose.Orb, anchor, px);
    }

    private static Vector3 Center(in RoyalStaff.Pose pose, float u, Vector2 anchor, float px, out float floorY)
    {
        var floor = Vector3.Lerp(pose.OrbFloor, pose.ButtFloor, u);
        floorY = anchor.Y + floor.Y * px;
        // 바닥 자리와 높이에서 나온 깊이. 방 메시와 같은 공간이다.
        float depth = .8660254f * 2f * floorY + .5f * (floor.Z * px / .8660254f);
        return new(anchor.X + (pose.Orb.X + pose.Along.X * u) * px, anchor.Y + (pose.Orb.Y + pose.Along.Y * u) * px, depth);
    }

    private void Build(in RoyalStaff.Pose pose, int row, int frame, Vector2 anchor, float px)
    {
        var axis = Vector3.Normalize(pose.Along);
        var side = Vector3.Normalize(Vector3.Cross(axis, MathF.Abs(axis.Z) < .9f ? Vector3.UnitZ : Vector3.UnitX));
        var up = Vector3.Cross(axis, side);
        float unit = Unit * px, grip = RoyalStaff.Grip(row, frame) * Length;
        var origin = Center(pose, 0, anchor, px, out _);
        var held = pose;

        // 몸 앞이면 몸보다 앞에, 뒤면 뒤에 선 것으로 친다. 손가락 자리는 뒤로 넣어 주먹이 자루를 감싼다.
        float Floor(float s)
        {
            float u = Math.Clamp(s / Length, 0f, 1f);
            Center(held, u, anchor, px, out float y);
            bool front = RoyalStaff.InFront(row, frame, u) && !(grip >= 0f && MathF.Abs(s - grip) < 6.2f);
            return front ? MathF.Max(y, anchor.Y + 3f) : MathF.Min(y, anchor.Y - 4f);
        }

        // 자루
        int first = _solid.Count, rings = 0;
        for (int i = 0; i + 1 < Profile.Length; i++)
        {
            var (a, b) = (Profile[i], Profile[i + 1]);
            int cuts = Math.Max(1, (int)((b.S - a.S) / 2.2f));
            for (int c = 0; c < cuts + (i + 2 == Profile.Length ? 1 : 0); c++, rings++)
            {
                float v = (float)c / cuts, s = a.S + (b.S - a.S) * v, r = a.R + (b.R - a.R) * v;
                float slope = Math.Clamp((b.R - a.R) / MathF.Max(.4f, b.S - a.S), -2f, 2f), floor = Floor(s);
                for (int k = 0; k <= Sides; k++)
                {
                    var (sin, cos) = MathF.SinCos(k * MathF.Tau / Sides);
                    var radial = side * cos + up * sin;
                    Put(origin + (axis * s + radial * r) * unit, Vector3.Normalize(radial - axis * slope), new(floor, s, (float)k / Sides, 0));
                }
            }
        }
        Stitch(_solidIndex, first, rings - 1, Sides);

        // 구슬: 속의 공과 그것을 두른 고리들
        Ball(4.6f);
        for (int m = 0; m < 4; m++)
        {
            var (sin, cos) = MathF.SinCos(m * MathF.PI / 4f + .2f);
            var across = side * cos + up * sin;
            Ring(axis, across, 11.6f, .85f, 0f);
        }
        Ring(side, up, 13.2f, 1.15f, 0f);
        Ring(side, up, 9.6f, .7f, 6.3f);
        Ring(side, up, 9.6f, .7f, -6.3f);

        void Ball(float radius)
        {
            int start = _solid.Count;
            const int rows = 8;
            for (int i = 0; i <= rows; i++)
            {
                var (sn, cs) = MathF.SinCos(i * MathF.PI / rows);
                for (int k = 0; k <= Sides; k++)
                {
                    var (sin, cos) = MathF.SinCos(k * MathF.Tau / Sides);
                    var n = axis * -cs + (side * cos + up * sin) * sn;
                    Put(origin + n * (radius * unit), n, new(Floor(0), 200, (float)k / Sides, 0));
                }
            }
            Stitch(_solidIndex, start, rows, Sides);
        }

        void Ring(Vector3 x, Vector3 y, float radius, float thick, float shift)
        {
            int start = _solid.Count;
            const int around = 28, tube = 6;
            var z = Vector3.Cross(x, y);
            for (int i = 0; i <= around; i++)
            {
                var (sn, cs) = MathF.SinCos(i * MathF.Tau / around);
                var outward = x * cs + y * sn;
                for (int k = 0; k <= tube; k++)
                {
                    var (sin, cos) = MathF.SinCos(k * MathF.Tau / tube);
                    var n = outward * cos + z * sin;
                    Put(origin + (axis * shift + outward * radius + n * thick) * unit, n, new(Floor(0), 210 + i, (float)k / tube, 0));
                }
            }
            Stitch(_solidIndex, start, around, tube);
        }

        void Put(Vector3 p, Vector3 n, XnaVector4 data) => _solid.Add(new Vertex { Position = new(p.X, p.Y, p.Z), Normal = new(n.X, n.Y, n.Z), Data = data });
    }

    private static void Stitch(List<int> to, int first, int rings, int sides)
    {
        for (int i = 0; i < rings; i++)
        for (int k = 0; k < sides; k++)
        {
            int a = first + i * (sides + 1) + k, b = a + sides + 1;
            to.AddRange([a, b, a + 1, a + 1, b, b + 1]);
        }
    }

    // 지팡이 바로 아래 바닥에 지는 그림자. 어디를 쓸고 지나는지 바닥에서 읽힌다.
    private void Shade(in RoyalStaff.Pose pose, Vector2 anchor, float px)
    {
        const int steps = 24;
        int first = _shade.Count;
        var a = new Vector2(pose.OrbFloor.X, pose.OrbFloor.Y * 2f);
        var b = new Vector2(pose.ButtFloor.X, pose.ButtFloor.Y * 2f);
        var d = b - a;
        var along = d.LengthSquared() > 1f ? Vector2.Normalize(d) : Vector2.UnitX;
        var across = new Vector2(-along.Y, along.X);
        float full = d.Length() + 26f * Unit;
        for (int i = 0; i <= steps; i++)
        {
            float s = -26f * Unit + full * i / steps, u = Math.Clamp(s / MathF.Max(1f, d.Length()), 0f, 1f);
            float height = float.Lerp(pose.OrbFloor.Z, pose.ButtFloor.Z, u) * px;
            float round = 1f - s * s / (15f * 15f * Unit * Unit), blur = 1.5f + height * .035f;
            float half = (MathF.Max(2.6f, round > 0f ? 14f * MathF.Sqrt(round) : 0f) + blur) * Unit;
            float dark = .56f * MathF.Exp(-height / 95f) * MathF.Min(1f, 4f / (blur + 1f) + (round > 0f ? .5f : 0f));
            for (int k = -1; k <= 1; k++)
            {
                var at = a + along * s + across * (half * k);
                float x = anchor.X + at.X * px, y = anchor.Y + at.Y * .5f * px;
                _shade.Add(new Vertex { Position = new(x, y, .8660254f * 2f * y), Normal = new(0, 0, 1), Data = new(y, dark, k, 1) });
            }
        }
        Stitch(_shadeIndex, first, steps, 2);
    }

    // 방금 지나간 자리. 구슬과 자루가 실제로 쓸고 간 면만 짧게 남긴다.
    private void Trail(float t, Vector2 dir, Vector2 orbAt, Vector2 anchor, float px)
    {
        const float span = .11f;
        const int steps = 40, lanes = 6;
        var shift = orbAt - RoyalStaff.Trace(t, 0f, dir, out _);
        int first = _trail.Count;
        for (int i = 0; i <= steps; i++)
        {
            float back = (float)i / steps, at = t - span * back;
            // 빠르게 지난 토막만 남는다. 자루와 나란히 움직인 몫은 빼서, 옆에서 본 면이 실처럼 서지 않게 한다.
            var orb = RoyalStaff.Trace(at, 0f, dir, out _);
            var moved = orb - RoyalStaff.Trace(at - 1f / 60f, 0f, dir, out _);
            var shaft = RoyalStaff.Trace(at, .5f, dir, out _) - orb;
            float speed = MathF.Abs(moved.X * shaft.Y - moved.Y * shaft.X) / MathF.Max(1f, shaft.Length()) * px;
            float fade = Math.Clamp((speed - 9f) / 26f, 0f, 1f) * MathF.Pow(1f - back, 1.4f);
            for (int k = 0; k <= lanes; k++)
            {
                float v = (float)k / lanes, u = -.10f + .62f * v;
                var c = anchor + (RoyalStaff.Trace(at, u, dir, out float floor) + shift * (1f - back)) * px;
                float y = MathF.Max(anchor.Y + floor * px, back < .5f ? anchor.Y + 3f : anchor.Y - 30f);
                _trail.Add(new Vertex { Position = new(c.X, c.Y, .8660254f * 2f * y), Normal = new(0, 0, 1), Data = new(y, fade, v, back) });
            }
        }
        Stitch(_trailIndex, first, steps, lanes);
    }

    internal void Begin(Matrix world, Int2 target, WorldFrame f, IsoMath iso)
    {
        if (_fx is null) return;
        _fx.Parameters["MatrixTransform"].SetValue(TentacleMesh.RoomDepth(iso) * world * Matrix.CreateOrthographicOffCenter(0, target.X, target.Y, 0, 0, -1));
        _fx.Parameters["Camera"].SetValue(f.Camera.ToXna());
        _fx.Parameters["ViewSize"].SetValue(f.World.ViewSize.ToXna());
    }

    private void Pass(GraphicsDevice device, string technique, List<Vertex> vertices, List<int> indices, BlendState blend, DepthStencilState depth)
    {
        if (_fx is null || indices.Count == 0) return;
        device.BlendState = blend;
        device.DepthStencilState = depth;
        device.RasterizerState = RasterizerState.CullNone;
        _fx.CurrentTechnique = _fx.Techniques[technique];
        _fx.CurrentTechnique.Passes[0].Apply();
        device.DrawUserIndexedPrimitives(PrimitiveType.TriangleList, vertices.ToArray(), 0, vertices.Count, indices.ToArray(), 0, indices.Count / 3);
    }

    internal void DrawGround(SpriteBatch batch, RenderTarget2D ground)
    {
        if (_fx is null || _solidIndex.Count == 0) return;
        var device = batch.GraphicsDevice;
        if (_standing is null || _standing.Width != ground.Width || _standing.Height != ground.Height)
        {
            _standing?.Dispose();
            _standing = new RenderTarget2D(device, ground.Width, ground.Height, false, SurfaceFormat.Color, DepthFormat.None);
        }
        device.SetRenderTarget(_standing);
        batch.Begin(SpriteSortMode.Deferred, BlendState.Opaque, SamplerState.PointClamp, DepthStencilState.None);
        batch.Draw(ground, XnaVector2.Zero, Microsoft.Xna.Framework.Color.White);
        batch.End();
        device.SetRenderTarget(ground);
        // 색을 그릴 때도 지팡이가 찍히기 전의 바닥과 견준다.
        _fx.Parameters["GroundTexture"].SetValue(_standing);
        Pass(device, "Ground", _solid, _solidIndex, BlendState.Opaque, DepthStencilState.Default);
    }

    internal void DrawNormal(GraphicsDevice device) => Pass(device, "Normal", _solid, _solidIndex, BlendState.Opaque, DepthStencilState.Default);

    internal void DrawColor(GraphicsDevice device)
    {
        if (_fx is null || _standing is null) return;
        _fx.Parameters["Alpha"].SetValue(_alpha);
        _fx.Parameters["Heat"].SetValue(_heat);
        Pass(device, "Shade", _shade, _shadeIndex, BlendState.AlphaBlend, DepthStencilState.None);
        Pass(device, "Brass", _solid, _solidIndex, BlendState.AlphaBlend, DepthStencilState.Default);
    }

    internal void DrawTrail(GraphicsDevice device)
    {
        _fx?.Parameters["Blood"].SetValue(_blood);
        if (_standing is not null) Pass(device, "Trail", _trail, _trailIndex, BlendState.Additive, DepthStencilState.None);
    }

    internal void DrawMask(GraphicsDevice device, BlendState blend, DepthStencilState stencil)
    {
        if (_standing is not null) Pass(device, "Mask", _solid, _solidIndex, blend, stencil);
    }

    public void Dispose()
    {
        _fx?.Dispose();
        _standing?.Dispose();
    }
}
