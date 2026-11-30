using DiabloDefenceRemastered.Core.Art;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>순간이동 원화의 데이터 수명·빛과, 원화 누락 때 표시하는 짧은 전신 방전.</summary>
public static class TeleportArt
{
    public static float Duration(EffectDef def) => Math.Max(0f, def.Light?.Duration ?? 0f);
    public static bool IsTarget(EffectDef def) => def.Procedural == "teleport";
    public static float Age(WorldFrame frame, in FxEvent e, float interpolation) =>
        (frame.StageTick - e.Tick + Math.Clamp(interpolation, 0f, 1f)) * World.Dt;

    private static float Energy(EffectDef def, float age)
    {
        var duration = Duration(def);
        return age < 0f || age >= duration ? 0f
            : Math.Clamp(0.4f + age / (duration * 0.06f), 0f, 1f) * MathF.Pow(1f - age / duration, 1.15f);
    }

    public static void AddLight(WorldFrame frame, in FxEvent e, float age)
    {
        if (e.Def.Light is not { } light) return;
        var energy = Energy(e.Def, age);
        if (energy <= 0f) return;
        var radius = (e.Radius > 0f ? e.Radius : 48f * EffectPlayback.Scale(e.Def, e.Radius, e.Scale)) * light.RadiusMul;
        frame.ShortLights.Add(new PointLight(e.Pos, radius, light.Color, energy * light.Intensity, 34f));
    }

    public static void Build(LightningCastRibbon ribbon, Texture2D? texture, in FxEvent e, float age,
                             Action<Vector2, Vector2, float>? fallback = null)
    {
        var energy = Energy(e.Def, age) * e.Def.Alpha;
        if (energy <= 0.01f) return;
        var scale = EffectPlayback.Scale(e.Def, e.Radius, e.Scale);
        var phase = (uint)MathF.Floor(age * 30f);
        var anchor = StableHash.Of((uint)e.Tick, BitConverter.SingleToUInt32Bits(e.Pos.X), BitConverter.SingleToUInt32Bits(e.Pos.Y));
        Span<Vector2> points = stackalloc Vector2[5];
        Span<float> widths = stackalloc float[4];
        Span<Vector2> fork = stackalloc Vector2[3];
        ReadOnlySpan<float> forkWidths = [0.4f, 0.2f];

        // 발·허리·어깨 높이에서 동시에 갈라지는 짧은 전류. 높이와 중심은 수명 내내 고정한다.
        for (var strand = 0; strand < 6; strand++)
        {
            var key = StableHash.Of(anchor, (uint)strand);
            var seed = StableHash.Of(key, phase);
            var side = strand % 2 == 0 ? -1f : 1f;
            var height = 10f + strand / 2 * 25f + StableHash.ToSigned(StableHash.Of(key, 1u)) * 4f;
            var from = e.Pos + new Vector2(side * (2f + 3f * StableHash.ToUnit(StableHash.Of(key, 6u))), -height) * scale;
            var to = e.Pos + new Vector2(side * (16f + 7f * StableHash.ToUnit(StableHash.Of(key, 2u))),
                -height + StableHash.ToSigned(StableHash.Of(key, 3u)) * 16f) * scale;
            var normal = Vector2.Normalize(new Vector2(-(to - from).Y, (to - from).X));
            var pulse = 0.7f + 0.3f * StableHash.ToUnit(StableHash.Of(seed, 4u));
            for (var i = 0; i < points.Length; i++)
            {
                var t = i / (float)(points.Length - 1);
                var jitter = i == 0 || i == points.Length - 1 ? 0f
                    : StableHash.ToSigned(StableHash.Of(seed, (uint)i + 10u)) * 1.8f * scale;
                points[i] = Vector2.Lerp(from, to, t) + normal * jitter;
                if (i < widths.Length) widths[i] = 0.7f - t * 0.35f;
            }
            Emit(ribbon, texture, points, widths, energy * pulse, seed, e.Pos.Y, fallback);

            fork[0] = points[2];
            fork[2] = fork[0] + new Vector2(side * 8f, StableHash.ToSigned(StableHash.Of(key, 5u)) < 0f ? 8f : -8f) * scale;
            fork[1] = Vector2.Lerp(fork[0], fork[2], 0.5f) + new Vector2(0f, StableHash.ToSigned(StableHash.Of(seed, 25u)) * 1.5f * scale);
            Emit(ribbon, texture, fork, forkWidths, energy * pulse * 0.6f, seed, e.Pos.Y, fallback);
        }
    }

    private static void Emit(LightningCastRibbon ribbon, Texture2D? texture, ReadOnlySpan<Vector2> points,
                             ReadOnlySpan<float> widths, float alpha, uint seed, float footY,
                             Action<Vector2, Vector2, float>? fallback)
    {
        if (texture is null)
        {
            for (var i = 1; i < points.Length; i++) fallback?.Invoke(points[i - 1], points[i], alpha);
            return;
        }
        ribbon.Add(points, widths, texture, alpha * 0.4f, seed, footY,
            tint: new Color(65, 135, 255), widthScale: 1.5f);
        ribbon.Add(points, widths, texture, alpha, seed, footY,
            tint: new Color(175, 220, 255), widthScale: 0.85f);
        ribbon.Add(points, widths, texture, alpha * 0.6f, seed, footY,
            tint: Color.White, widthScale: 0.5f);
    }
}
