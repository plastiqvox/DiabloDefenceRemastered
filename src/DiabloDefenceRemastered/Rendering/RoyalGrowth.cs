using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;

namespace DiabloDefenceRemastered.Rendering;

internal sealed partial class TendrilArt
{
    private Effect? _growthFx;
    private Texture2D? _growthSkin;
    private VertexPositionColorTexture[] _growthMesh = [];
    private int _growthCount;

    internal void LoadGrowth(GraphicsDevice device, IAppLog log)
    {
        try
        {
            _growthFx = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "RoyalGrowth.mgfxo")));
            log.Info("ROYALGROWTH shader=on");
        }
        catch (Exception e)
        {
            log.Info($"ROYALGROWTH shader=off reason=\"{e.Message}\"");
        }
    }

    // 색·높이·법선 모두 같은 프레임의 표면을 쓴다. 벽돌 틈의 그림자가 촉수를 가르지 않도록 한다.
    internal void DrawGrowthSurface(GraphicsDevice device, string technique)
    {
        if (_growthCount == 0 || _growthFx is null) return;
        device.DepthStencilState = DepthStencilState.DepthRead;
        device.BlendState = technique == "Skin" ? BlendState.AlphaBlend : BlendState.Opaque;
        device.RasterizerState = RasterizerState.CullNone;
        _growthFx.CurrentTechnique = _growthFx.Techniques[technique];
        _growthFx.CurrentTechnique.Passes[0].Apply();
        device.DrawUserPrimitives(PrimitiveType.TriangleList, _growthMesh, 0, _growthCount / 3);
    }

    // 3D 방을 그린 직후, 유닛과 공격 예고보다 먼저 그린다. 공격용 _arms에는 넣지 않는다.
    internal void DrawGrowth(GraphicsDevice device, Matrix world, Int2 target, DepthStencilState read,
        WorldFrame f, IsoMath iso, RoomMesh room, RoyalHall hall, float interpolation)
    {
        var projection = Matrix.CreateOrthographicOffCenter(0, target.X, target.Y, 0, 0, -1);
        float t = hall.PhaseAge, growth = hall.Growth;
        var (min, inv) = RoomMeshRenderer.DepthRange(iso);
        if (_growthFx is { } fx)
        {
            fx.Parameters["MatrixTransform"].SetValue(world * projection);
            fx.Parameters["PhaseAge"].SetValue(t);
            fx.Parameters["SkinTexture"].SetValue(_growthSkin ??= MakeGrowthSkin(device));
            fx.Parameters["RoomDepth"].SetValue(new Microsoft.Xna.Framework.Vector4(min, inv, iso.H + 16, f.Camera.Y));
        }
        else
        {
            var effect = Prepare(device);
            effect.World = world;
            effect.Projection = projection;
            device.DepthStencilState = read;
            device.BlendState = BlendState.AlphaBlend;
            device.RasterizerState = RasterizerState.CullNone;
            device.SamplerStates[0] = SamplerState.AnisotropicClamp;
            effect.CurrentTechnique.Passes[0].Apply();
        }
        float Depth(Vector2 ground, float height) =>
            Math.Clamp((-.6123724f * (ground.Y - iso.H - 16f) / 16f - .5f * height / 39.19f - min) * inv, 0, 1);

        // 왕좌의 양옆으로 뻗은 가지는 끝이 말렸다가 휘장 쪽으로 다시 풀린다.
        if (f.View.Inflate(252).Contains(hall.Throne))
        {
            var root = hall.Throne - new Vector2(7, 44);
            var plane = new GrowthPlane(root, 95, .5f);
            for (int side = -1; side <= 1; side += 2)
            {
                var arch = Coil(root, new(side * 34, -102), new(side * 142, -62 + side * 48),
                    new(side * 116, -10 + side * 49), 1.32f, plane, 2 + side);
                var low = Coil(root, new(side * 49, 65), new(side * 124, -42 + side * 40), new(side * 146, 30 + side * 53), .93f, plane, 5 + side);
                var high = Coil(root, new(-side * 35, -64), new(side * 65, -36), new(side * 33, -79 + side * 20), .74f, plane, 9 + side);
                Thread(arch.Far, low.Far, plane, side);
                Thread(high.Far, arch.Near, plane, 4 + side);
                var lightFoot = root + new Vector2(side * 85, plane.Height + side * 42);
                f.ShortLights.Add(new PointLight(lightFoot, 106f, new Rgb(194, 149, 159), growth * .56f, 148f));
            }
            Cluster(root, 11, plane, 3);
        }

        // 양쪽 뒷벽은 횃불 사이, 중앙과 입구에서는 화로 바로 아래에 붙인다.
        foreach (var tip in room.Torches)
        {
            bool pillar = RoyalHall.IsBrazier(tip);
            if (!pillar && tip.X > 1 && tip.Y > 1) continue;
            bool left = tip.X < tip.Y;
            float along = MathF.Max(tip.X, tip.Y);
            if (!pillar && MathF.Abs(along - 19.5f) < 4) continue;
            float seed = tip.X * 7 + tip.Y * 11;
            var foot = iso.ToWorld(new(tip.X, tip.Y));
            if (!pillar)
                foot += new Vector2(left ? -62 : 62, 31);
            float height = pillar ? 37 : 49 + 18 * MathF.Sin(seed);
            var root = foot - Vector2.UnitY * height;
            if (!f.View.Inflate(136).Contains(root)) continue;
            var plane = new GrowthPlane(root, height + (pillar ? 28 : 20), pillar ? 0 : left ? -.5f : .5f);
            float side = left ? -1 : 1;
            float radius = pillar ? 9 : 10 + 3 * MathF.Cos(seed);
            float bend = 13 * MathF.Sin(seed);
            Coil(root, new(side * 32, -30), new(-side * 12, -49), new(side * (25 + bend), -height), .68f, plane, seed);
            var inner = Coil(root, new(-side * 53, 20), new(side * 19, height + bend), new(-side * 46, height + 6), .74f, plane, seed + 2);
            var outer = Coil(root, new(side * 30, 12), new(side * 13, height), new(side * (64 - bend), height - 18), .55f, plane, seed + 4);
            Thread(inner.Far, outer.Near, plane, seed);
            Cluster(root, radius, plane, seed);
            f.ShortLights.Add(new PointLight(foot, 84f, new Rgb(216, 52, 47), growth * .48f, height));
        }

        // 변이한 등 뒤의 촉수는 위로 휘게 해 실제 공격의 수평 궤적과 분리한다.
        foreach (var e in f.World.Enemies.Items)
        {
            if (e.Def.Id != "skeleton_king" || !e.IsAlive) continue;
            var foot = Vector2.Lerp(e.PrevPos, e.Pos, interpolation);
            if (!f.View.Inflate(196).Contains(foot)) break;
            float alpha = e.Visual.AlphaMul * (f.Fog ? FogMath.EnemyAlpha(f.World, e, f.StageTick, f.HeroDraw, foot) : 1f);
            if (alpha <= 0) break;
            var plane = new GrowthPlane(foot, 0, 0);
            f.ShortLights.Add(new PointLight(foot, 114f, new Rgb(255, 75, 60), alpha * growth * .62f, 100f));
            for (int side = -1; side <= 1; side += 2)
            {
                var root = foot + new Vector2(side * 13, -91);
                Coil(root, new(side * 6, -70), new(side * 87, -95), new(side * 52, -29), 1.1f, plane, side, alpha);
                Coil(root, new(side * 57, 13), new(side * 76, -18), new(side * 82, -51), .77f, plane, side + 3, alpha);
                Cluster(root + new Vector2(side * 11, -6), side > 0 ? 9 : 6, plane, side, alpha);
            }
            break;
        }

        DrawGrowthSurface(device, "Skin");

        (Vector2 Near, Vector2 Far) Coil(Vector2 root, Vector2 a, Vector2 b, Vector2 tip, float size, GrowthPlane plane, float seed, float alpha = 1)
        {
            const int body = 40, tail = 14;
            Span<Vector2> path = stackalloc Vector2[body + tail + 1];
            path[0] = root;
            var prev = Vector2.Zero;
            float length = 0;
            float clock = t * (1.7f + .33f * MathF.Cos(seed * 2.4f)) + seed;
            // 원래 곡선의 각 마디를 회전시켜 길이를 유지한다. 굽힘이 끝으로 갈수록 늦게, 크게 전달된다.
            for (int i = 1; i <= body; i++)
            {
                float u = (float)i / body, v = 1 - u;
                var rest = (3 * v * v * a + 3 * v * u * b + u * u * tip) * u;
                var segment = (rest - prev) * growth;
                length += segment.Length();
                float bend = u * (.46f * MathF.Sin(clock - u * 6.3f) + .19f * MathF.Sin(clock * 1.53f - u * 10));
                path[i] = path[i - 1] + Turn(segment, bend);
                prev = rest;
            }
            var step = MathX.NormalizeOr(path[body] - path[body - 1], Vector2.UnitY) * (.24f * length / tail);
            float curl = MathF.CopySign(2.68f + 1.57f * MathF.Sin(.82f * clock - 5), tip.X * (a.Y < 0 ? 1 : -1));
            for (int j = 1; j <= tail; j++)
            {
                float u = (float)j / tail;
                path[body + j] = path[body + j - 1] + Turn(step, curl * u * (.55f + .45f * u));
            }
            Surface(path, size * growth, plane, seed, alpha * growth, Layer.Flesh);
            return (path[15], path[29]);

            static Vector2 Turn(Vector2 d, float angle)
            {
                var (sin, cos) = MathF.SinCos(angle);
                return new(d.X * cos - d.Y * sin, d.Y * cos + d.X * sin);
            }
        }

        void Thread(Vector2 from, Vector2 to, GrowthPlane plane, float seed)
        {
            if (_growthFx is null || growth <= .5f) return;
            float length = Vector2.Distance(from, to);
            float opacity = Math.Clamp((length - 8) / 18, 0, 1) * (growth * 2 - 1);
            if (opacity <= 0) return;
            const int steps = 24;
            Span<Vector2> path = stackalloc Vector2[steps + 1];
            float sag = length * (.36f + .045f * MathF.Sin(t * 1.6f + seed));
            // 액적은 실이 가장 낮게 처지는 곳으로 모인다. 한쪽이 높아지면 반대쪽으로 밀린다.
            float drop = Math.Clamp(.5f + (to.Y - from.Y) / (8 * sag) + .045f * MathF.Sin(t * 1.1f + seed), .17f, .83f);
            for (int i = 0; i <= steps; i++)
            {
                float u = (float)i / steps;
                float weight = 2.3f * Lump((u - drop) * 8, 0);
                path[i] = Vector2.Lerp(from, to, u) + Vector2.UnitY * (4 * sag * u * (1 - u) + weight);
            }
            Surface(path, 1, plane, seed, opacity, Layer.Mucus, drop);
        }

        void Cluster(Vector2 root, float size, GrowthPlane plane, float seed, float alpha = 1)
        {
            const int steps = 12;
            Span<Vector2> path = stackalloc Vector2[steps + 1];
            for (int n = 6; n >= 0; n--)
            {
                float angle = seed + n * 2.4f;
                float r = size * growth * (1f - n * .103f) * (1 + .056f * MathF.Sin(2.1f * t + angle));
                var axis = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
                var center = root + axis * (size * growth * .59f * MathF.Sqrt(n));
                for (int i = 0; i <= steps; i++)
                    path[i] = center + axis * (r * (1.45f + .4f * MathF.Sin(angle)) * (2f * i / steps - 1));
                Surface(path, r, plane, angle, alpha * growth, Layer.Bulb);
            }
        }

        void Surface(ReadOnlySpan<Vector2> path, float size, GrowthPlane plane, float seed, float opacity, Layer layer, float drop = 0)
        {
            int last = path.Length - 1;
            if (_growthFx is null)
            {
                Skin(path, t * .22f, opacity, 0, 0, 0, size, Depth(plane.Root + Vector2.UnitY * plane.Height, plane.Height), layer == Layer.Bulb);
                device.DrawUserIndexedPrimitives(PrimitiveType.TriangleList, _vertices, 0,
                    path.Length * (Sides + 1), _indices, 0, last * Sides * 2);
                return;
            }

            int needed = _growthCount + last * 6;
            if (needed > _growthMesh.Length) Array.Resize(ref _growthMesh, Math.Max(needed, _growthMesh.Length * 2));
            float phase = layer == Layer.Mucus ? drop : seed / MathF.Tau - MathF.Floor(seed / MathF.Tau);
            // 촉수가 휠 때 빨판과 혈관이 늘어나지 않도록 중심선을 따라 잰 거리를 쓴다.
            float length = 0, distance = 0;
            if (layer == Layer.Flesh)
                for (int i = 1; i <= last; i++) length += Vector2.Distance(path[i - 1], path[i]);
            VertexPositionColorTexture left = default, right = default;
            for (int i = 0; i <= last; i++)
            {
                if (i > 0 && layer == Layer.Flesh) distance += Vector2.Distance(path[i - 1], path[i]);
                float u = length > 0 ? distance / length : (float)i / last;
                float end = 4 * u * (1 - u);
                var d = path[Math.Min(last, i + 1)] - path[Math.Max(0, i - 1)];
                var n = MathX.NormalizeOr(new Vector2(-d.Y, d.X), Vector2.UnitY);
                float wave = MathF.Sin(11 * u - t * 2 + seed);
                float radius = size * (layer switch
                {
                    Layer.Mucus => 1.12f + 3.1f * MathF.Pow(1 - end, 3) + 1.62f * Lump((u - drop) * 15, 0),
                    Layer.Bulb => MathF.Sqrt(end) * (.83f + .10f * wave + .16f * MathF.Cos(9 * u + seed)),
                    _ => (.6f + 9.2f * (1 - u)) * (1 + .11f * wave + .055f * MathF.Sin(32 * u + seed))
                });
                // RG 단면 방향, B 고유 위상 또는 액적 위치. UV.x의 구간으로 살·종양·점액을 구별한다.
                var data = new Color(.5f + .5f * n.X, .5f + .5f * n.Y, phase, opacity);
                var a = path[i] - radius * n;
                var b = path[i] + radius * n;
                float x = u + (int)layer;
                float ground = plane.Root.Y + plane.Height + plane.Slope * (path[i].X - plane.Root.X);
                var nextLeft = new VertexPositionColorTexture(new(a.X, a.Y, ground), data, new(x, -1));
                var nextRight = new VertexPositionColorTexture(new(b.X, b.Y, ground), data, new(x, 1));
                if (i > 0)
                {
                    _growthMesh[_growthCount++] = left;
                    _growthMesh[_growthCount++] = right;
                    _growthMesh[_growthCount++] = nextLeft;
                    _growthMesh[_growthCount++] = nextLeft;
                    _growthMesh[_growthCount++] = right;
                    _growthMesh[_growthCount++] = nextRight;
                }
                left = nextLeft;
                right = nextRight;
            }
        }
    }

    // RG는 표면 기울기, B는 살결의 밝기, A는 빨판 안쪽의 차폐율을 담는다.
    private static Texture2D MakeGrowthSkin(GraphicsDevice device)
    {
        const int w = 512, h = 128;
        var relief = new float[w * h];
        var tissue = new float[w * h];
        var cavity = new float[w * h];
        for (int x = 0; x < w; x++)
        {
            float u = (float)x / w;
            float vein = .5f + .18f * MathF.Sin(14 * u) + .05f * MathF.Cos(44 * u);
            for (int y = 0; y < h; y++)
            {
                float v = (float)y / h;
                float grain = Noise(108 * u, 30 * v);
                float warp = v + .14f * Noise(9 * u, 4 * v) + .028f * grain;
                float fiber = Noise(18 * u, 26 * warp) + .5f * Noise(54 * u, 63 * warp);
                float vessel = MathF.Max(Ridge((warp - vein) * 48),
                    .76f * Ridge((warp - vein - .15f * MathF.Sin(19 * u)) * 74));
                int k = y * w + x;
                relief[k] = .53f * fiber + .18f * grain + .38f * vessel;
                tissue[k] = .41f + .44f * fiber + .23f * grain - .3f * vessel;
            }
        }

        // 두 줄을 엇갈리게 심고 끝으로 갈수록 간격을 좁힌다. 안쪽은 움푹 파고 가장자리를 돋운다.
        for (int row = 0; row < 2; row++)
        {
            float u = .072f + .056f * row;
            for (int n = 0; u < .89f; n++)
            {
                float scale = 1 + .51f * Noise(n * 2.7f, row);
                float cx = u * w, cy = h * (.38f + .18f * row + .085f * Noise(n, row + 4));
                float rx = w * (.023f * (1 - u) + .003f) * scale;
                float ry = h * .089f * scale * (1 - .25f * row);
                int x0 = Math.Max(0, (int)(cx - 1.4f * rx)), x1 = Math.Min(w - 1, (int)(cx + 1.4f * rx));
                int y0 = Math.Max(0, (int)(cy - 1.4f * ry)), y1 = Math.Min(h - 1, (int)(cy + 1.4f * ry));
                for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    float dx = (x - cx) / rx, dy = (y - cy) / ry;
                    float r = MathF.Sqrt(dx * dx + dy * dy) + .13f * Noise(x * .18f, y * .18f);
                    float lip = Ridge((r - .72f) * 2.45f);
                    float pit = Math.Clamp((.66f - r) * 4, 0, 1);
                    int k = y * w + x;
                    relief[k] += .82f * lip - .53f * pit;
                    tissue[k] += .32f * lip - .2f * Ridge((r - 1.13f) * 6);
                    cavity[k] = MathF.Max(cavity[k], pit);
                }
                u += (.083f * (1 - u) + .011f) * scale;
            }
        }

        var data = new Color[w * h];
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            int k = y * w + x;
            float du = relief[x > 0 ? k - 1 : k] - relief[x < w - 1 ? k + 1 : k];
            float dv = relief[y > 0 ? k - w : k] - relief[y < h - 1 ? k + w : k];
            data[k] = new Color(.5f + .56f * du, .5f + .56f * dv, tissue[k], cavity[k]);
        }
        return RoomMesh.WithMips(device, data, w, h);

        static float Ridge(float x) => MathF.Max(0, 1 - x * x);
    }

    private readonly record struct GrowthPlane(Vector2 Root, float Height, float Slope);
    private enum Layer { Flesh = 0, Bulb = 2, Mucus = 4 }
}
