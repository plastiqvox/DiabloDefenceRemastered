using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;

namespace DiabloDefenceRemastered.Rendering;

// 근접 공격 궤적. 바닥 좌표와 높이를 함께 보간해 광원과 잔광에 같은 경로를 쓴다.
internal sealed class GraveSweep : IDisposable
{
    private readonly LightningCastRibbon _ribbon = new();
    private Texture2D? _edge;

    public void Clear() => _ribbon.Clear();

    // 끝이 실제로 지난 길만 짧게 남긴다. 벽에 막혔다가 다시 나온 구간을 잔상으로 잇지 않는다.
    public void AddLash(GraphicsDevice device, WorldFrame frame, Enemy e, Vector2 origin, float alpha, float time, Tendril lash)
    {
        const float lifetime = .13f;
        if (time <= 0 || time >= Tendril.Sweep + lifetime) return;
        const int segments = 22;
        Span<Vector2> line = stackalloc Vector2[Tendril.Segments + 1];
        Span<Vector2> outer = stackalloc Vector2[segments + 1], inner = stackalloc Vector2[segments + 1];
        Span<float> heights = stackalloc float[segments + 1];
        float start = MathF.Max(0, time - lifetime), end = MathF.Min(time, Tendril.Sweep);
        int outerCount = 0, innerCount = 0;
        const int middle = Tendril.Segments * 3 / 5;
        for (int i = 0; i <= segments; i++)
        {
            float t = float.Lerp(start, end, (float)i / segments);
            int count = lash.Path(frame.World.Nav, origin, e.Action.Dir, t, line);
            heights[i] = TendrilArt.Lift(1f, t);
            if (count == line.Length) outer[outerCount++] = line[^1] - Vector2.UnitY * heights[i];
            else outerCount = 0;
            if (count > middle) inner[innerCount++] = line[middle] - Vector2.UnitY * TendrilArt.Lift(.6f, t);
            else innerCount = 0;
        }
        _edge ??= Edge(device);
        float power = alpha * (end - start) / lifetime;
        Stroke(outer[..outerCount], heights[^outerCount..], 1f);
        Stroke(inner[..innerCount], heights[^innerCount..], .66f);

        void Stroke(ReadOnlySpan<Vector2> trail, ReadOnlySpan<float> lifts, float weight)
        {
            if (trail.Length < 2) return;
            Span<float> widths = stackalloc float[trail.Length - 1];
            for (int i = 0; i < widths.Length; i++) widths[i] = 1 + 2.4f * i / widths.Length;
            _ribbon.Add(trail, widths, _edge, power * weight, e.Id.Key, origin.Y, widthScale: weight,
                groundPlane: true, tint: new Color(255, 110, 87), pointLifts: lifts, stretchTexture: true);
        }
    }

    public void Add(GraphicsDevice device, WorldFrame frame, Enemy e, Vector2 origin, float alpha, float interpolation,
                    RoyalCombo? combo = null, float firstWindup = 0f, ChaseMelee? melee = null)
    {
        ref readonly var a = ref e.Action;
        bool grave = combo is null && melee is null;
        if ((grave && a.Stage == Gravedigger.Dig) || e.Stunned || alpha <= 0f) return;
        float time = a.T + interpolation * World.Dt;
        bool heavy = melee is { Params.GrabEvery: > 0 };
        float since = melee is not null
            ? e.Anim.Time + interpolation * World.Dt * e.Anim.Rate - new EnemyCtx(frame.World, e).EventTime(ClipKind.Attack, melee.Params.EventFrame ?? 0)
            : grave ? time - Gravedigger.Windup(a) : RoyalCombo.SinceImpact(a, firstWindup) + interpolation * World.Dt;
        bool slam = grave && a.Stage == Gravedigger.Slam;
        bool returning = grave && a.Stage == Gravedigger.Return || combo is not null && a.Stage == 1 && a.Count == 2;
        if (combo is not null && since < 0)
            frame.ShortLights.Add(new PointLight(origin + a.Dir * 32f, 86f, new Rgb(255, 54, 23),
                alpha * Math.Clamp(1f + since / .42f, 0, 1), 55f));
        float duration = melee?.SweepDuration ?? .32f;
        float phase = !grave ? Math.Clamp(.5f + since / duration, 0, 1)
            : slam ? Math.Clamp((since + .17f) / .17f, 0, 1) : Gravedigger.SwingPhase(a.Stage, time - Gravedigger.Delay(a));
        float fade = melee is not null ? Math.Clamp((duration * .5f + .08f - since) / .13f, 0f, 1f)
                   : slam ? 1f - Math.Clamp(since / .105f, 0f, 1f)
                          : 1f - Math.Clamp((since - .065f) / .113f, 0f, 1f);
        if (phase <= 0 || fade <= 0) return;
        float energy = alpha * fade * MathF.Min(phase * 3f, 1f);
        float speed = slam ? phase : MathF.Sin(phase * MathF.PI);
        var forward = !grave ? a.Dir : Vector2.Normalize(new Vector2(a.Dir.X, a.Dir.Y * 2f));
        var side = new Vector2(-forward.Y, forward.X);
        int dir = FacingMath.ToColumn(a.Dir, 8);
        // 두 해골의 남서 원화는 남동을 반전해 썼으므로 도끼도 반대쪽 손에서 출발한다.
        bool mirror = melee is not null && !heavy ? dir is 1 or 5 or 6 : dir > 4;
        if (mirror != (returning || heavy)) side = -side;
        float halfArc = melee?.HalfArc ?? (grave ? 1.49f : RoyalCombo.HalfArc);
        float contact = e.Radius + frame.World.Hero.Radius;
        const int segments = 26;
        Span<Vector2> path = stackalloc Vector2[segments + 1];
        Span<float> heights = stackalloc float[segments + 1];
        Span<float> widths = stackalloc float[segments];
        int count = 0;
        for (int i = 0; i <= segments; i++)
        {
            float u = (float)i / segments;
            float t = phase - MathF.Min(phase, slam ? .75f : .65f) * (1 - u);
            float swing = (1 - 2 * t) * halfArc;
            float reach = melee is not null ? contact + melee.Params.Reach + melee.Params.HitSlack * MathF.Sin(t * MathF.PI)
                : combo is not null ? combo.Reach
                : slam ? 29f + 23f * t : 64f + 10f * MathF.Sin(t * MathF.PI);
            var ray = slam ? forward : forward * MathF.Cos(swing) + side * MathF.Sin(swing);
            var foot = origin + (grave ? new Vector2(ray.X, ray.Y * .5f) : ray) * reach;
            if (!frame.World.Nav.ProjectileLineClear(e.Pos, foot))
            {
                count = 0;
                continue;
            }
            float height = slam ? 89f * (1 - t * t) + 2 : 51f - 28f * t + 5f * MathF.Sin(MathF.PI * t);
            if (returning) height = 23f + 28f * t + 5f * MathF.Sin(MathF.PI * t);
            if (combo is not null)
                height = a.Stage == 1 && a.Count == 3 ? 99f - 87f * t : height + 16f;
            if (melee is not null) height = (heavy ? 48f - 35f * t : 52f - 28f * t) * e.Def.Scale;
            heights[count] = height;
            path[count] = foot - Vector2.UnitY * height;
            if (count > 0) widths[count - 1] = (.55f + .45f * u) * (1f + 1.7f * speed);
            count++;
            if (melee is not null && i == segments)
                frame.ShortLights.Add(new PointLight(foot, 52f, heavy ? new Rgb(205, 84, 49) : new Rgb(255, 184, 115),
                    energy * .63f, height));
            else if (melee is null && (i == segments || i == segments - 7))
                frame.ShortLights.Add(new PointLight(foot, slam ? 90f : 74f, new Rgb(255, 107, 42),
                    energy * (i == segments ? 1.26f : .48f), height));
        }
        if (count < 2) return;
        _edge ??= Edge(device);
        // 벽에 가려져 짧아진 궤적이나 막 움직이기 시작한 날은 폭도 줄인다.
        float scale = MathF.Min(1f, Vector2.Distance(path[0], path[count - 1]) / 45f);
        var tint = combo is null ? Color.White : new Color(255, 130, 120);
        if (melee is not null)
        {
            scale *= heavy ? .78f : .56f;
            tint = heavy ? new Color(222, 126, 100) : new Color(255, 225, 198);
        }
        _ribbon.Add(path[..count], widths[..(count - 1)], _edge, energy, e.Id.Key,
            origin.Y, groundPlane: true, tint: tint, widthScale: scale, fadeEnds: false,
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
