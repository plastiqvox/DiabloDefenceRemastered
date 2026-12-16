using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;

namespace DiabloDefenceRemastered.Rendering;

// 무덤지기와 아르켄의 무기 궤적. 바닥 좌표와 높이를 함께 보간해 광원과 잔광에 같은 경로를 쓴다.
internal sealed class GraveSweep : IDisposable
{
    private readonly LightningCastRibbon _ribbon = new();
    private Texture2D? _edge;

    public void Clear() => _ribbon.Clear();

    public void Add(GraphicsDevice device, WorldFrame frame, Enemy e, Vector2 origin, float alpha, float interpolation,
                    RoyalCombo? combo = null, float firstWindup = 0f)
    {
        ref readonly var a = ref e.Action;
        if ((combo is null && a.Stage == Gravedigger.Dig) || e.Stunned || alpha <= 0f) return;
        float time = a.T + interpolation * World.Dt;
        float since = combo is null ? time - Gravedigger.Windup(a.Stage) : RoyalCombo.SinceImpact(a, firstWindup) + interpolation * World.Dt;
        bool slam = combo is null && a.Stage == Gravedigger.Slam;
        bool returning = combo is null && a.Stage == Gravedigger.Return;
        if (combo is not null && since < 0)
            frame.ShortLights.Add(new PointLight(origin + a.Dir * 32f, 86f, new Rgb(255, 54, 23),
                alpha * Math.Clamp(1f + since / .42f, 0, 1), 55f));
        float phase = combo is not null ? Math.Clamp(.5f + since / .32f, 0, 1)
            : slam ? Math.Clamp((since + .17f) / .17f, 0, 1) : Gravedigger.SwingPhase(a.Stage, time);
        float fade = slam ? 1f - Math.Clamp(since / .105f, 0f, 1f)
                          : 1f - Math.Clamp((since - .065f) / .113f, 0f, 1f);
        if (phase <= 0 || fade <= 0) return;
        float energy = alpha * fade * MathF.Min(phase * 3f, 1f);
        float speed = slam ? phase : MathF.Sin(phase * MathF.PI);
        var forward = combo is not null ? a.Dir : Vector2.Normalize(new Vector2(a.Dir.X, a.Dir.Y * 2f));
        var side = new Vector2(-forward.Y, forward.X);
        bool mirror = FacingMath.ToColumn(a.Dir, 8) > 4;
        if (mirror != returning) side = -side;
        const int segments = 26;
        Span<Vector2> path = stackalloc Vector2[segments + 1];
        Span<float> heights = stackalloc float[segments + 1];
        Span<float> widths = stackalloc float[segments];
        int count = 0;
        for (int i = 0; i <= segments; i++)
        {
            float u = (float)i / segments;
            float t = phase - MathF.Min(phase, slam ? .75f : .65f) * (1 - u);
            float swing = (1 - 2 * t) * (combo is null ? 1.49f : RoyalCombo.HalfArc);
            float reach = combo is not null ? combo.Reach
                : slam ? 29f + 23f * t : 64f + 10f * MathF.Sin(t * MathF.PI);
            var ray = slam ? forward : forward * MathF.Cos(swing) + side * MathF.Sin(swing);
            var foot = origin + (combo is null ? new Vector2(ray.X, ray.Y * .5f) : ray) * reach;
            if (!frame.World.Nav.ProjectileLineClear(e.Pos, foot))
            {
                count = 0;
                continue;
            }
            float height = slam ? 89f * (1 - t * t) + 2 : 51f - 28f * t + 5f * MathF.Sin(MathF.PI * t);
            if (returning) height = 23f + 28f * t + 5f * MathF.Sin(MathF.PI * t);
            if (combo is not null) height += 16f;
            heights[count] = height;
            path[count] = foot - Vector2.UnitY * height;
            if (count > 0) widths[count - 1] = (.55f + .45f * u) * (1f + 1.7f * speed);
            count++;
            if (i == segments || i == segments - 7)
                frame.ShortLights.Add(new PointLight(foot, slam ? 90f : 74f, new Rgb(255, 107, 42),
                    energy * (i == segments ? 1.26f : .48f), height));
        }
        if (count < 2) return;
        _edge ??= Edge(device);
        // 벽에 가려져 짧아진 궤적이나 막 움직이기 시작한 날은 폭도 줄인다.
        float scale = MathF.Min(1f, Vector2.Distance(path[0], path[count - 1]) / 45f);
        _ribbon.Add(path[..count], widths[..(count - 1)], _edge, energy, e.Id.Key,
            origin.Y, groundPlane: true, tint: combo is null ? Color.White : new Color(255, 130, 120), widthScale: scale, fadeEnds: false,
            pointLifts: heights[..count], stretchTexture: true);
    }

    // 선두는 상아색 칼날, 뒤는 갈라진 붓자국처럼 점점 가늘어지는 주홍빛 잔상.
    private static Texture2D Edge(GraphicsDevice device)
    {
        var tex = new Texture2D(device, 384, 160);
        var pixels = new Color[tex.Width * tex.Height];
        for (int x = 0; x < tex.Width; x++)
        {
            float u = (float)x / (tex.Width - 1);
            float tip = Math.Clamp((1f - u) * 8f, 0f, 1f);
            float taper = MathF.Sqrt(u * tip);
            float flare = MathF.Sin(MathF.PI * u);
            float outer = .52f * flare + .09f;
            float split = MathF.Max(0f, 1f - MathF.Abs(u - .38f) * 3.4f);
            float fleck = MathF.Max(0f, 1f - MathF.Abs(u - .74f) * 8.5f);
            for (int y = 0; y < tex.Height; y++)
            {
                float v = 2f * y / (tex.Height - 1) - 1f;
                float edge = Band(v, .095f * taper);
                float body = Band(v - .12f * flare, .22f * u * taper);
                float glow = Band(v, .67f * taper);
                float streaks = Band(v + .16f + .27f * (1 - u), .04f * flare)
                    + Band(v - outer, .049f * flare) * MathF.Min(1f, tip * 1.5f)
                    + Band(v - outer - .21f, .042f * split) * split
                    + Band(v + .61f - .25f * u, .064f * fleck) * fleck;
                float hot = edge * (.35f + u) + streaks * .62f;
                float red = body + .66f * glow + streaks;
                pixels[y * tex.Width + x] = new Color(red + hot, .22f * red + hot,
                    .026f * red + .76f * hot, (red + edge) * MathF.Min(1f, 4f * u) * tip);
            }
        }
        tex.SetData(pixels);
        return tex;

        static float Band(float d, float width) => width > 0f ? MathF.Max(0f, 1f - MathF.Abs(d) / width) : 0f;
    }

    public void Draw(GraphicsDevice device, Matrix transform, Int2 size, Effect? depth) =>
        _ribbon.Draw(device, transform, size, depth);

    public void Dispose()
    {
        _edge?.Dispose();
        _ribbon.Dispose();
    }
}
