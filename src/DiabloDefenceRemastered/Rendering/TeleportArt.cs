using DiabloDefenceRemastered.Core.Art;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>순간이동 출발지에서 수축하고 도착지에서 퍼지는 입체 전류와 순간광.</summary>
public sealed class TeleportArt : IDisposable
{
    private readonly LightningCastRibbon _ribbon = new();
    private Texture2D? _profile;

    private static bool Arriving(EffectDef def) => def.Id == "fx_hero_teleport_arrive";
    private static float Duration(EffectDef def) => Math.Max(0f, def.Light?.Duration ?? 0f);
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
        var t = age / Duration(e.Def);
        var focus = Arriving(e.Def) ? t : 1f - t;
        frame.ShortLights.Add(new PointLight(e.Pos, radius * (0.8f + 0.4f * focus), light.Color,
            energy * light.Intensity, 12f + 32f * focus));
    }

    public void Draw(GraphicsDevice device, ReadOnlySpan<ActiveFx> effects, WorldFrame frame, float interpolation,
                     Microsoft.Xna.Framework.Matrix world, Int2 size, Effect? depth)
    {
        _ribbon.Clear();
        foreach (ref readonly var fx in effects)
        {
            if (!IsTarget(fx.Event.Def)) continue;
            var age = Age(frame, fx.Event, interpolation);
            var energy = Energy(fx.Event.Def, age);
            if (energy <= 0f) continue;
            _profile ??= CreateProfile(device);
            Build(fx.Event, fx.Scale, age / Duration(fx.Event.Def), energy * fx.Event.Def.Alpha);
        }
        _ribbon.Draw(device, world, size, depth);
    }

    // 리본 폭 방향의 한 줄만 만든다. 가는 청백색 심에서 바깥쪽 보랏빛으로 번진다.
    private static Texture2D CreateProfile(GraphicsDevice device)
    {
        var pixels = new Color[128];
        for (var i = 0; i < pixels.Length; i++)
        {
            var x = (i + 0.5f) * 2f / pixels.Length - 1f;
            var core = MathF.Exp(-x * x * 780f);
            var blue = MathF.Exp(-x * x * 56f);
            var halo = MathF.Exp(-x * x * 7f);
            pixels[i] = new Color(core + 0.09f * halo, core + 0.39f * blue + 0.08f * halo, core + 0.75f * blue + 0.38f * halo, 1f);
        }
        var profile = new Texture2D(device, 1, pixels.Length);
        profile.SetData(pixels);
        return profile;
    }

    private void Build(in FxEvent e, float scale, float t, float energy)
    {
        var arrive = Arriving(e.Def);
        var seed = StableHash.Of((uint)e.Tick, BitConverter.SingleToUInt32Bits(e.Pos.X), BitConverter.SingleToUInt32Bits(e.Pos.Y));
        var spread = arrive ? 1f - (1f - t) * (1f - t) : (1f - t) * (1f - t);
        var spin = MathF.Atan2(e.Dir.Y * 2f, e.Dir.X) + (arrive ? t : -t) * 1.8f;
        var tint = e.Tint.ToXna();
        Span<Vector2> path = stackalloc Vector2[17];
        Span<float> heights = stackalloc float[17];
        Span<float> widths = stackalloc float[16];

        // 출발점에서 실제 착지점까지 한 줄기 전류와 가는 곁가지를 남긴다.
        if (!arrive && e.Dir.LengthSquared() > 1f && t < 0.7f)
        {
            var side = Vector2.Normalize(new Vector2(-e.Dir.Y, e.Dir.X));
            for (uint strand = 0; strand < 3; strand++)
            {
                var key = StableHash.Of(seed, strand, 41u);
                for (var i = 0; i <= 16; i++)
                {
                    var u = i / 16f;
                    var arch = MathF.Sin(u * MathF.PI);
                    var fork = strand == 0 ? 0f : MathF.Sin(u * 8f + strand * 2.5f) * 11f;
                    var bend = fork + Noise(key, (uint)i, t) * (strand == 0 ? 6f : 9f);
                    var z = 18f + arch * (6f + 7f * Noise(key, (uint)i + 17, t)) - 11f * t;
                    heights[i] = z;
                    path[i] = e.Pos + e.Dir * u + side * (arch * bend) - Vector2.UnitY * z;
                    if (i < 16) widths[i] = strand == 0 ? 0.55f + 0.45f * arch : arch * 0.7f;
                }
                Emit(17, strand == 0 ? 1.25f : 0.62f, energy * (1f - t / 0.7f), key, path, heights, widths, tint);
            }
        }

        // 발밑에서 갈라지는 세 조각. 타원 전체가 몸을 따라 떠오르지 않게 지면에 붙인다.
        var reach = arrive && e.Radius > 0f ? e.Radius : 31f * scale;
        var vertical = arrive ? 1f : 0.5f;
        for (uint arc = 0; arc < 3; arc++)
        {
            var key = StableHash.Of(seed, arc);
            for (var i = 0; i <= 16; i++)
            {
                var u = i / 16f;
                var a = spin + arc * MathF.Tau / 3f + u * 1.92f;
                var radius = float.Lerp(10f * scale, reach, spread) + Noise(key, (uint)i, t) * 1.7f;
                heights[i] = scale;
                path[i] = e.Pos + new Vector2(MathF.Cos(a) * radius, MathF.Sin(a) * radius * vertical - scale);
                if (i < 16) widths[i] = 1f - u;
            }
            Emit(17, 0.95f, energy, key, path, heights, widths, tint);
        }

        // 출발은 가운데로 오므라들고 도착은 몸 양옆을 열어 얼굴과 손이 보인다.
        var strands = arrive ? 4 : 6;
        for (uint strand = 0; strand < strands; strand++)
        {
            var key = StableHash.Of(seed, strand, 13u);
            var side = (strand & 1) == 0 ? 1f : -1f;
            var length = (55f + 24f * StableHash.ToUnit(key)) * (arrive ? 1f : 1f - 0.42f * t * t);
            for (var i = 0; i <= 16; i++)
            {
                var u = i / 16f;
                var arch = MathF.Sin(u * MathF.PI);
                var r = (4f + 14f * spread) * (0.72f + 0.58f * arch);
                var a = spin + strand * MathF.Tau / strands + u * 2.2f;
                var x = r * MathF.Cos(a);
                if (arrive) x = side * (10f + arch * (4f + 9f * spread)) + x * 0.4f;
                x += Noise(key, (uint)i, t) * (1.2f + 2.8f * arch);
                var z = u * length;
                heights[i] = z * scale;
                path[i] = e.Pos + new Vector2(x, r * MathF.Sin(a) * 0.5f - z) * scale;
                if (i < 16) widths[i] = 0.2f + 0.8f * arch;
            }
            var gain = strand < 2 ? 1.25f : 0.69f;
            Emit(17, strand < 2 ? 0.97f : 0.59f, energy * gain * (arrive ? 0.8f : 1f), key, path, heights, widths, tint);
        }

        // 3차원 공간에 남는 짧은 빛 조각. 전투 난수나 화면 갱신 횟수에 의존하지 않는다.
        for (uint i = 0; i < 18; i++)
        {
            var key = StableHash.Of(seed, i, 29u);
            var a = i * 2.3999632f + StableHash.ToUnit(key);
            var dir = new Vector2(MathF.Cos(a), MathF.Sin(a) * 0.5f);
            var z = 6f + StableHash.ToUnit(StableHash.Of(key, 1u)) * 53f;
            var radius = 11f + StableHash.ToUnit(StableHash.Of(key, 2u)) * 26f;
            for (var j = 0; j < 3; j++)
            {
                var u = t - j * 0.055f;
                heights[j] = (z + 24f * u - 18f * u * u) * scale;
                path[j] = e.Pos + dir * ((arrive ? 10f + radius * u : radius * (1f - u)) * scale) - Vector2.UnitY * heights[j];
            }
            widths[0] = 0.45f;
            widths[1] = 0.1f;
            Emit(3, 0.64f, energy * 1.25f, key, path, heights, widths, tint);
        }
    }

    private void Emit(int count, float width, float energy, uint seed, ReadOnlySpan<Vector2> path,
                      ReadOnlySpan<float> heights, ReadOnlySpan<float> widths, Color tint) =>
        _ribbon.Add(path[..count], widths[..(count - 1)], _profile!, MathF.Sqrt(energy), seed, 1f,
            groundPlane: true, pointLifts: heights[..count], widthScale: width, tint: tint);

    private static float Noise(uint seed, uint index, float t)
    {
        var phase = t * 5f;
        var tick = (uint)phase;
        return float.Lerp(StableHash.ToSigned(StableHash.Of(seed, index, tick)),
                          StableHash.ToSigned(StableHash.Of(seed, index, tick + 1)), phase - tick);
    }

    public void Dispose()
    {
        _ribbon.Dispose();
        _profile?.Dispose();
    }
}
