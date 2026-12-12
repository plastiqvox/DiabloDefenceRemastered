using DiabloDefenceRemastered.Core.Sim.Projectiles;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>실제 노바 반경을 따라 확장하는 푸른 방전 고리. 지면 가림·위치·반경은 피해 판정과 공유한다.</summary>
public static class NovaArt
{
    private const int Segments = 64;
    private const float Lift = 5f;
    /// <summary>번개 노바 고리 — 같은 고리 판정을 쓰는 프로스트 노바(<see cref="FrostNovaArt"/>, 2026-12-03)는 뺀다.</summary>
    public static bool IsTarget(Projectile p) => NovaWave.IsTarget(p) && !FrostNovaArt.IsTarget(p);

    internal static float Energy(Projectile p, float radius)
    {
        var total = Math.Max(1f, p.NovaRadius + p.RangeLeft);
        return Math.Clamp(radius / 15f, 0f, 1f) * Math.Clamp((1f - radius / total) / 0.16f, 0f, 1f);
    }

    private static bool Visible(World world, Projectile p, Vector2 point) =>
        !p.Def.BlockedByObstacles || world.Nav is not { } nav || nav.ProjectileLineClear(p.Pos, point);

    public static void AddLights(WorldFrame frame, Projectile p, float interpolation)
    {
        var radius = NovaWave.Radius(p, interpolation);
        var energy = Energy(p, radius) * Math.Clamp(radius / 60f, 0f, 1f);
        for (var i = 0; i < 8; i++)
        {
            var point = p.Pos + NovaWave.Offset(radius, i * MathF.Tau / 8f);
            if (energy <= 0.01f || !Visible(frame.World, p, point)) continue;
            frame.ShortLights.Add(new PointLight(point, 52f, new Rgb(65, 140, 255), energy * 0.18f, Lift * 2f));
        }
    }

    public static void Build(LightningCastRibbon ribbon, Texture2D? material, WorldFrame frame, float interpolation,
                             Action<Vector2, Vector2, float>? fallback = null)
    {
        Span<Vector2> ring = stackalloc Vector2[Segments + 1];
        Span<Vector2> run = stackalloc Vector2[Segments + 1];
        Span<float> widths = stackalloc float[Segments];
        Span<bool> visible = stackalloc bool[Segments + 1];
        foreach (var p in frame.World.Projectiles.Items)
        {
            if (p.Removed || !IsTarget(p)) continue;
            var radius = NovaWave.Radius(p, interpolation);
            var energy = Energy(p, radius);
            if (radius < 2f || energy < 0.01f) continue;
            var phase = (uint)Math.Max(0f, MathF.Floor((p.Age - World.Dt + interpolation * World.Dt) * 28f));
            for (var layer = 0; layer < 2; layer++)
            {
                var r = radius - layer * 8f;
                if (r < 2f) continue;
                var seed = StableHash.Of((uint)p.Id.Slot, (uint)p.Id.Gen, phase, (uint)layer);
                for (var i = 0; i <= Segments; i++)
                {
                    var index = (uint)(i % Segments);
                    var angle = i * MathF.Tau / Segments;
                    var jitter = StableHash.ToSigned(StableHash.Of(seed, index)) * Math.Min(3.5f, r * 0.06f);
                    ring[i] = p.Pos + NovaWave.Offset(r + jitter, angle);
                    visible[i] = Visible(frame.World, p, ring[i]);
                }
                ring[Segments] = ring[0]; visible[Segments] = visible[0];
                var count = 0;
                for (var i = 0; i < Segments; i++)
                {
                    var midpoint = Vector2.Lerp(ring[i], ring[i + 1], 0.5f);
                    if (visible[i] && visible[i + 1] && Visible(frame.World, p, midpoint))
                    {
                        if (count == 0) run[count++] = ring[i] - new Vector2(0f, Lift);
                        widths[count - 1] = 0.8f + 0.6f * StableHash.ToUnit(StableHash.Of(seed, 100u + (uint)i));
                        run[count++] = ring[i + 1] - new Vector2(0f, Lift);
                    }
                    else
                    {
                        Emit(ribbon, material, run[..count], widths, energy * (layer == 0 ? 1f : 0.45f), seed, fallback);
                        count = 0;
                    }
                }
                Emit(ribbon, material, run[..count], widths, energy * (layer == 0 ? 1f : 0.45f), seed, fallback);
            }
        }
    }

    private static void Emit(LightningCastRibbon ribbon, Texture2D? material, ReadOnlySpan<Vector2> points,
                             ReadOnlySpan<float> widths, float alpha, uint seed, Action<Vector2, Vector2, float>? fallback)
    {
        if (points.Length < 2) return;
        if (material is null)
        {
            for (var i = 1; i < points.Length; i++) fallback?.Invoke(points[i - 1], points[i], alpha);
            return;
        }
        var span = widths[..(points.Length - 1)];
        ribbon.Add(points, span, material, alpha * 0.48f, seed, 1f, groundPlane: true, depthLift: Lift,
            tint: new Color(45, 105, 255), widthScale: 2.6f, fadeEnds: false);
        ribbon.Add(points, span, material, alpha, seed, 1f, groundPlane: true, depthLift: Lift,
            tint: new Color(135, 200, 255), widthScale: 1.35f, fadeEnds: false);
        ribbon.Add(points, span, material, alpha * 0.48f, seed, 1f, groundPlane: true, depthLift: Lift,
            tint: new Color(225, 240, 255), widthScale: 0.7f, fadeEnds: false);
    }
}
