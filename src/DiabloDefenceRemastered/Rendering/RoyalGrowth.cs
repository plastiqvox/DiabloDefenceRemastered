using Microsoft.Xna.Framework.Graphics;
using Matrix = Microsoft.Xna.Framework.Matrix;

namespace DiabloDefenceRemastered.Rendering;

internal sealed partial class TendrilArt
{
    // 3D 방을 그린 직후, 유닛과 공격 예고보다 먼저 그린다. 공격용 _arms에는 넣지 않는다.
    internal void DrawGrowth(GraphicsDevice device, Matrix world, Int2 target, DepthStencilState read,
        WorldFrame f, IsoMath iso, RoomMesh room, RoyalHall hall, float interpolation)
    {
        var effect = Prepare(device);
        effect.World = world;
        effect.Projection = Matrix.CreateOrthographicOffCenter(0, target.X, target.Y, 0, 0, -1);
        device.DepthStencilState = read;
        device.BlendState = BlendState.AlphaBlend;
        device.RasterizerState = RasterizerState.CullNone;
        device.SamplerStates[0] = SamplerState.AnisotropicClamp;
        effect.CurrentTechnique.Passes[0].Apply();

        float t = hall.PhaseAge, growth = hall.Growth;
        var (min, inv) = RoomMeshRenderer.DepthRange(iso);
        float Depth(Vector2 ground, float height) =>
            Math.Clamp((-.6123724f * (ground.Y - iso.H - 16f) / 16f - .5f * height / 39.19f - min) * inv, 0, 1);

        // 왕좌의 갈라진 등받이에서 양옆의 휘장 위로 솟고 끝만 천천히 감긴다.
        if (f.View.Inflate(205).Contains(hall.Throne))
        {
            var root = hall.Throne - new Vector2(7, 44);
            float z = Depth(hall.Throne + new Vector2(0, 39), 80);
            for (int side = -1; side <= 1; side += 2)
            {
                float sway = MathF.Sin(t * 1.7f + side) * 12;
                Coil(root, new(side * 34, -102), new(side * 152, -62 + side * 48 + sway),
                    new(side * (111 + sway), 1 + side * 49), 1.65f, z);
                Coil(root, new(side * 46, 54), new(side * 128, -36 + side * 41), new(side * 153, 21 + side * 55 + sway), 1.12f, z);
                Coil(root, new(-side * 35, -64), new(side * 65, -36), new(side * 33 + sway, -79 + side * 20), .74f, z);
            }
            Cluster(root, 14, z, 3);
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
            if (!f.View.Inflate(102).Contains(root)) continue;
            float z = Depth(foot + Vector2.UnitY * (pillar ? 28 : 17), height);
            float side = left ? -1 : 1;
            float radius = pillar ? 12 : 14 + 4 * MathF.Cos(seed);
            Coil(root, new(side * 32, -30), new(-side * 12, -49), new(side * 25, -height), .68f, z);
            Coil(root, new(-side * 53, 20), new(side * 19, height), new(-side * 46, height + 6), .74f, z);
            Coil(root, new(side * 30, 12), new(side * 13, height), new(side * 64, height - 18), .55f, z);
            Cluster(root, radius, z, seed);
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
            float z = Depth(foot, 108);
            f.ShortLights.Add(new PointLight(foot, 114f, new Rgb(255, 75, 60), alpha * growth * .62f, 100f));
            for (int side = -1; side <= 1; side += 2)
            {
                var root = foot + new Vector2(side * 13, -91);
                float sway = MathF.Sin(t * 2.7f + side) * 8;
                Coil(root, new(side * 6, -70), new(side * 87, -95 + sway), new(side * 52, -24 + sway), 1.1f, z, alpha);
                Coil(root, new(side * 57, 13), new(side * 76, -18), new(side * 82 + sway, -51), .77f, z, alpha);
                Cluster(root + new Vector2(side * 11, -6), side > 0 ? 12 : 8, z, side, alpha);
            }
            break;
        }

        void Coil(Vector2 root, Vector2 a, Vector2 b, Vector2 tip, float size, float z, float alpha = 1)
        {
            const int steps = 32;
            Span<Vector2> path = stackalloc Vector2[steps + 1];
            for (int i = 0; i <= steps; i++)
            {
                float u = growth * i / steps, v = 1 - u;
                path[i] = root + (3 * v * v * a + 3 * v * u * b + u * u * tip) * u;
            }
            Skin(path, t * .22f, alpha * growth, 0, 0, 0, size * growth, z);
            Submit(steps);
        }

        void Cluster(Vector2 root, float size, float z, float seed, float alpha = 1)
        {
            const int steps = 12;
            Span<Vector2> path = stackalloc Vector2[steps + 1];
            for (int n = 6; n >= 0; n--)
            {
                float angle = seed + n * 2.4f;
                float r = size * growth * (1f - n * .103f) * (1 + .085f * MathF.Sin(4.5f * t + angle));
                var axis = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
                var center = root + axis * (size * growth * .76f * MathF.Sqrt(n));
                for (int i = 0; i <= steps; i++)
                    path[i] = center + axis * (r * 1.23f * (2f * i / steps - 1));
                Skin(path, t * .13f + angle, alpha * growth, 0, 0, 0, r, z, bulb: true);
                Submit(steps);
            }
        }

        void Submit(int steps) => device.DrawUserIndexedPrimitives(PrimitiveType.TriangleList, _vertices, 0,
            (steps + 1) * (Sides + 1), _indices, 0, steps * Sides * 2);
    }
}
