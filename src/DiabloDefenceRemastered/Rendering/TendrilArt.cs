using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>어깨에서 감아 올려 반원을 휘두르는 촉수와 독 분사, 절단된 촉수를 그린다.</summary>
internal sealed partial class TendrilArt : IDisposable
{
    private const int Segments = Tendril.Segments, Sides = 14;
    private readonly VertexPositionColorTexture[] _vertices = new VertexPositionColorTexture[(Segments + 1) * (Sides + 1)];
    private readonly short[] _indices = MakeIndices();
    private BasicEffect? _effect;
    private Texture2D? _strand;

    private readonly record struct Arm(Vector2 Root, Vector2 Tip, float Time, float Curl,
                                       float Opacity, float Venom = 0f, int SpraySide = 0, Vector2[]? Swing = null);
    private readonly List<Arm> _arms = new(2);
    private readonly List<Vector2[]> _swings = new(1);
    private int _swingCount;

    public void Clear()
    {
        _arms.Clear();
        _swingCount = 0;
        _growthCount = 0;
    }

    public void AddSpray(WorldFrame frame, Enemy e, Vector2 foot, float alpha, float interpolation,
                         float windup, Barrage left, Barrage right)
    {
        ref readonly var a = ref e.Action;
        float since = (frame.World.Tick - a.BeginTick + interpolation) * World.Dt;
        float time = a.Stage == 0 ? since : windup + since;
        float open = Math.Clamp(a.Stage == 0 ? time / windup : 1f - since / .16f, 0f, 1f);
        var ctx = new EnemyCtx(frame.World, e);
        for (int i = -1; i <= 1; i += 2)
        {
            // 각 부채꼴의 가운데 탄이 실제로 출발하는 위치와 높이까지 뻗고 발사 직후 거둔다.
            var root = foot + new Vector2(13f * i, -96f);
            if (!(i > 0 ? left : right).Enabled(ctx)) continue;
            var mouth = foot + BossWarningArt.FanCenter(ctx, i > 0 ? left : right) * e.Radius;
            var endPoint = Vector2.Lerp(root, mouth - Vector2.UnitY * (50f * RotAcidMotion.Projection), open);
            _arms.Add(new Arm(root, endPoint, time, open, alpha * open, a.Stage == 0 ? open : 0f, i));
            frame.ShortLights.Add(new PointLight(mouth, 82f, new Rgb(180, 203, 55), alpha * open * .82f, 50f));
        }
    }

    public void AddSwing(WorldFrame frame, Enemy e, Vector2 foot, float alpha, float time, Tendril lash)
    {
        float fold = Math.Clamp(time < 0 ? -time / .74f : (time - Tendril.Sweep) / Tendril.Retract, 0f, 1f);
        if (fold >= 1f) return;
        fold = fold * fold * (3 - 2 * fold);
        var forward = e.Action.Dir;
        var socket = RoyalEye.Socket(e.Facing) * e.Def.Scale;
        if (e.TendrilBroken) socket.X = -socket.X;
        var shoulder = foot + socket + new Vector2(6 * MathF.Sign(socket.X), 5);
        Span<Vector2> ground = stackalloc Vector2[Segments + 1];
        int last = lash.Path(frame.World.Nav, foot, forward, time, ground) - 1;
        if (last < 1) return;
        if (_swingCount == _swings.Count) _swings.Add(new Vector2[Segments + 1]);
        var path = _swings[_swingCount++];
        float height = TipHeight(time);
        float follow = Math.Clamp((time - Tendril.Sweep) / .22f, 0f, 1f);
        var recoil = -forward * (72f * MathF.Sin(MathF.PI * follow) * last / Segments);
        for (int i = 0; i <= Segments; i++)
        {
            float u = (float)i / Segments;
            float at = u * last;
            int j = Math.Min((int)at, last - 1);
            var floor = Vector2.Lerp(ground[j], ground[j + 1], at - j);
            float root = (1 - u) * (1 - u) * (1 - u);
            var lifted = floor + (shoulder - foot) * root - Vector2.UnitY * (height * (1 - root));
            // 판정이 끝난 뒤 바깥 마디에 남은 관성이 먼저 빠지고 어깨 쪽으로 접힌다.
            lifted += recoil * u * u * MathF.Sin(5.4f * u - 3f * follow);
            // 준비와 회수 때는 어깨 바깥쪽으로 끝을 말아 올린다.
            float theta = u * 4.8f;
            var coil = shoulder + new Vector2(MathF.Sign(socket.X) * (1 - MathF.Cos(theta)) * 43f,
                -MathF.Sin(theta) * 58f - 24f * u);
            path[i] = Vector2.Lerp(lifted, coil, fold);
        }
        float opacity = alpha * MathF.Min(1, (1 - fold) * 5);
        _arms.Add(new Arm(shoulder, path[^1], time, fold, opacity, Swing: path));
        if (time >= 0 && time <= Tendril.Sweep)
        {
            frame.ShortLights.Add(new PointLight(ground[last], 98f, new Rgb(255, 58, 33), opacity * 1.35f, height));
            frame.ShortLights.Add(new PointLight(ground[last / 2], 82f, new Rgb(252, 77, 48), opacity * .82f, height + 8));
        }
    }

    internal static float TipHeight(float time) => 46f - 30f * Math.Clamp(time / Tendril.Sweep, 0f, 1f);

    public void Sever(Enemy e, int tick, float interpolation, float alpha)
    {
        float age = (tick - e.SeverTick + interpolation) * World.Dt;
        if (age >= 1.65f) return;
        float flight = Math.Min(1, age / .46f);
        float twitch = MathF.Exp(-age * 2.3f);
        // 절단 순간의 위치에 남는다. 이동하는 왕을 따라가지 않는다.
        var socket = RoyalEye.Socket(e.SeverFacing) * e.Def.Scale;
        float side = MathF.Sign(socket.X);
        var root = e.SeverPos + socket + new Vector2(side * flight * 31, 99 * flight * flight);
        var tip = root + new Vector2(side * (42 + 12 * flight), -52 * (1 - flight) + 24 * twitch * MathF.Sin(age * 38));
        _arms.Add(new Arm(root, tip, age * 2, twitch * MathF.Sin(age * 25),
            alpha * Math.Clamp((1.65f - age) * 2, 0, 1)));
    }

    public bool Visible => _arms.Count > 0;

    public BasicEffect Prepare(GraphicsDevice device)
    {
        _strand ??= MakeStrand(device);
        return _effect ??= new BasicEffect(device) { TextureEnabled = true, VertexColorEnabled = true, Texture = _strand };
    }

    public void Draw(GraphicsDevice device, Matrix world, Int2 targetSize)
    {
        var effect = Prepare(device);
        effect.World = world;
        effect.Projection = Matrix.CreateOrthographicOffCenter(0, targetSize.X, targetSize.Y, 0, -32, 32);
        device.BlendState = BlendState.AlphaBlend;
        device.DepthStencilState = DepthStencilState.None;
        device.RasterizerState = RasterizerState.CullNone;
        device.SamplerStates[0] = SamplerState.AnisotropicClamp;
        foreach (var pass in effect.CurrentTechnique.Passes)
        {
            pass.Apply();
            foreach (var arm in _arms)
            {
                if (arm.Opacity <= 0f) continue;
                Strand(arm);
                device.DrawUserIndexedPrimitives(PrimitiveType.TriangleList, _vertices, 0, _vertices.Length,
                                                 _indices, 0, _indices.Length / 3);
            }
        }
    }

    public void DrawVenom(SpriteBatch batch, Primitives prim)
    {
        foreach (var arm in _arms)
        {
            if (arm.Venom <= 0f) continue;
            float size = 12f * arm.Venom;
            BatchX.Centered(batch, prim.Light, arm.Tip, new Vector2(size * 3f), new Color(175, 205, 44) * (.45f * arm.Opacity));
            BatchX.Centered(batch, prim.Light, arm.Tip - new Vector2(size * .12f), new Vector2(size * .52f), new Color(235, 244, 120) * arm.Opacity);
        }
    }

    private static short[] MakeIndices()
    {
        var indices = new short[Segments * Sides * 6];
        int k = 0;
        for (int i = 0; i < Segments; i++)
        for (int j = 0; j < Sides; j++)
        {
            int a = i * (Sides + 1) + j, b = a + Sides + 1;
            indices[k++] = (short)a;
            indices[k++] = (short)b;
            indices[k++] = (short)(a + 1);
            indices[k++] = (short)(a + 1);
            indices[k++] = (short)b;
            indices[k++] = (short)(b + 1);
        }
        return indices;
    }

    private void Strand(in Arm arm)
    {
        var (shoulder, tip, time, curl, opacity, venom, spraySide, swing) = arm;
        if (swing is not null)
        {
            Skin(swing, time, opacity, 0, 0, curl, size: 1.46f, lash: true);
            return;
        }
        Span<Vector2> path = stackalloc Vector2[Segments + 1];
        for (int i = 0; i <= Segments; i++)
        {
            float u = (float)i / Segments;
            float bend = MathF.Sin(u * MathF.PI);
            // 독을 모을 때는 어깨와 발사점이 가깝다. 바깥으로 크게 감아 접히는 지점에 단면이 겹치지 않게 한다.
            var offset = spraySide != 0
                ? new Vector2(spraySide * (53f + 5f * MathF.Sin(time * 7f + spraySide)), -24f - 35f * MathF.Cos(u * MathF.PI)) * curl
                : new Vector2(-10 * curl, 22 * curl + 10 * MathF.Sin(9 * u - time * 9) * MathF.Exp(-time));
            path[i] = Vector2.Lerp(shoulder, tip, u) + offset * bend;
        }

        Skin(path, time, opacity, venom, spraySide, curl);
    }

    // 왕묘 침식 셰이더를 불러올 수 없는 경우에도 기본 살결로 그린다.
    private void Skin(ReadOnlySpan<Vector2> path, float time, float opacity, float venom, int spraySide, float curl,
        float size = 1f, float depth = -1f, bool bulb = false, bool lash = false)
    {
        // 직교 카메라를 향한 반원만 만든다. 한 번 펼친 살결은 몸통을 따라 늘어나고 단면이 비틀리며 돌아간다.
        var normal = Vector2.UnitY;
        int last = path.Length - 1;
        for (int i = 0; i <= last; i++)
        {
            float u = (float)i / last;
            var tangent = path[Math.Min(last, i + 1)] - path[Math.Max(0, i - 1)];
            normal = MathX.NormalizeOr(new Vector2(-tangent.Y, tangent.X), normal);
            float twist = .19f * MathF.Sin(u * 13f - time * 9f + spraySide);
            float radius = .65f + 8.8f * (1f - u) * (1f + .065f * MathF.Sin(31f * u + .7f));
            if (lash) radius += 2.4f * MathF.Sin(MathF.PI * u) + 3.3f * Lump((u - .87f) * 9f, 0f);
            float alpha = opacity * MathF.Min(1f, u * 14f);
            if (spraySide != 0) radius *= MathF.Min(1f, .35f + curl * 1.5f);
            float sac = venom * Lump((u - .956f) / .044f, 0f);
            radius += sac * 4.6f;
            radius = bulb ? size * MathF.Sqrt(4f * u * (1f - u)) : radius * size;
            for (int j = 0; j <= Sides; j++)
            {
                float v = 2f * j / Sides - 1f;
                float angle = v * MathF.PI * .5f;
                float lateral = MathF.Sin(angle), z = MathF.Cos(angle);
                float skin = v + twist;
                float r = radius * (1f + Swelling(u, skin) + .04f * MathF.Sin(8f * skin + 40f * u));
                var p = path[i] + normal * (r * lateral);
                // 찬빛 반사와 따뜻한 간접광은 화면 기준으로 고정한다.
                float light = z * .79f - lateral * (.51f * normal.Y + .22f * normal.X);
                float gloss = MathF.Pow(MathF.Max(0f, light), 24f);
                float shade = .21f + .59f * MathF.Max(0f, light) + .1f * z;
                var tint = new Color(shade + .17f * gloss, shade + .42f * gloss, shade + .64f * gloss);
                tint = Color.Lerp(tint, new Color(.38f + .35f * z, .55f + .45f * z, .16f), sac);
                _vertices[i * (Sides + 1) + j] = new VertexPositionColorTexture(
                    new XnaVector3(p.X, p.Y, depth >= 0f ? depth : z * r), tint * alpha, new XnaVector2(u, .5f + skin * .41f));
            }
        }
    }

    // 어깨 쪽의 종양과 작은 결절이 피부와 함께 돌아가도록 같은 좌표를 쓴다.
    private static float Swelling(float u, float v) =>
        .36f * Lump((u - .10f) * 25f, (v + .66f) * 2.6f) +
        .24f * Lump((u - .16f) * 31f, (v + .24f) * 3.3f) +
        .30f * Lump((u - .24f) * 24f, (v - .74f) * 2.3f) +
        .19f * Lump((u - .42f) * 39f, (v + .81f) * 2.8f) +
        .16f * Lump((u - .61f) * 41f, (v - .55f) * 3.1f);

    private static float Lump(float x, float y) => MathF.Sqrt(MathF.Max(0f, 1f - x * x - y * y));

    private static float Noise(float x, float y)
    {
        int a = (int)MathF.Floor(x), b = (int)MathF.Floor(y);
        float tx = Smooth(x - a), ty = Smooth(y - b);
        return float.Lerp(float.Lerp(H(a, b), H(a + 1, b), tx), float.Lerp(H(a, b + 1), H(a + 1, b + 1), tx), ty) - .5f;
        static float Smooth(float t) => t * t * (3f - 2f * t);
        static float H(int x, int y) => StableHash.ToUnit(StableHash.Of((uint)x, (uint)y));
    }

    private static Texture2D MakeStrand(GraphicsDevice device)
    {
        const int width = 512, height = 64;
        var data = new Color[width * height];
        for (int x = 0; x < width; x++)
        {
            float u = (x + .5f) / width;
            float cord = .72f * MathF.Sin(22f * u + 2f * MathF.Sin(u * 7f)) + .2f * MathF.Sin(u * 31f);
            float vein = .46f * MathF.Sin(22f * u + 2f) + .19f * MathF.Cos(u * 58f);
            for (int y = 0; y < height; y++)
            {
                float v = ((y + .5f) / height - .5f) / .41f;
                float marbling = Noise(u * 32, v * 4);
                float grain = Noise(u * 134, v * 12);
                float t = v + marbling * .19f + grain * .06f;
                float fiber = MathF.Sin(26f * t - 6f * cord + MathF.Sin(u * 58f));
                float bulge = Swelling(u, v);
                float d = t - cord;
                float flesh = .50f + .38f * marbling + .19f * grain + .12f * fiber + bulge;
                var color = Color.Lerp(new Color(87, 19, 32), new Color(232, 123, 99), flesh);
                // 근막 아래로 갈라지는 핏줄, 그 위를 비스듬히 감싼 힘줄과 젖은 반사점.
                float vessel = MathF.Max(Line(t - vein, 12), Line(t - vein - .6f * MathF.Sin(u * 11f), 18) * .65f);
                color = Color.Lerp(color, new Color(56, 12, 36), .84f * vessel);
                color = Color.Lerp(color, new Color(68, 15, 28), Line(d - .14f, 7) * .85f);
                color = Color.Lerp(color, new Color(237, 150, 114), Line(d, 5) * (.76f + grain * .46f));
                float wet = Line(d + .055f, 17) + .68f * Line(v - .65f * MathF.Cos(u * 21f) + .14f * grain, 14);
                wet += 1.2f * Line(bulge - .16f, 12f) + .67f * Line(fiber - 1f, 3f);
                color = Color.Lerp(color, new Color(255, 231, 218), Math.Clamp(wet * (.53f + grain + .54f * marbling), 0f, 1f));
                data[y * width + x] = color;
            }
        }
        return RoomMesh.WithMips(device, data, width, height);

        static float Line(float t, float scale) => MathF.Max(0f, 1f - MathF.Abs(t) * scale);
    }

    public void Dispose()
    {
        _growthSkin?.Dispose();
        _growthFx?.Dispose();
        _strand?.Dispose();
        _effect?.Dispose();
    }
}
