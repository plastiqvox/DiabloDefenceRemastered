using System.Runtime.CompilerServices;
using DiabloDefenceRemastered.Loading;
using DiabloDefenceRemastered.Rendering;
using Microsoft.Xna.Framework.Graphics;

namespace DiabloDefenceRemastered.UI;

/// <summary>성물함 안의 등불. 잔량에 따라 불길 전체의 높이와 폭이 줄어든다.</summary>
public static class LanternFlameArt
{
    private static readonly ConditionalWeakTable<Texture2D, Material> Cache = new();
    private sealed record Material(Effect? Effect);

    public static void Draw(UiCanvas c, AppServices app, RectF box, float ratio, Rgb color, int tick, float alpha = 1f)
        => DrawMaterial(c, app, box, ratio, color, tick, alpha, floating: false, curse: false);

    public static void Emblem(UiCanvas c, AppServices app, Vector2 center, float size, float fuel, LampBuffDef buff, int tick, float fade)
    {
        if (app.Render is not GameRenderContext render) return;
        var frame = (app.Art as ArtServices)?.Store.Load(ReliquaryOrbArt.FrameFile);
        var light = render.Primitives.Light;
        var src = new RectI(0, 0, light.Width, light.Height);
        var pulse = .5f + .5f * MathF.Sin(tick * World.Dt * 3.4f);
        var ember = MathF.Pow(fuel, .72f);
        var glow = MathF.Sqrt(ember) * (.84f + .16f * pulse) * fade;
        RectF Square(float half) => new(center.X - half, center.Y - half, center.X + half, center.Y + half);
        c.Texture(light, src, Square(size * .72f), buff.Color, .23f * glow);
        c.Disc(center, size * .34f, new Rgb(12, 9, 7), .99f);
        c.Texture(light, src, Square(size * .36f), buff.Color, .48f * glow);
        DrawMaterial(c, app, Square(size * .305f), ember, buff.Color, tick, fade, floating: true, curse: buff.Curse);
        if (frame is not null)
            c.Texture(frame, new RectI(0, 0, frame.Width, frame.Height), Square(size * .5f), Rgb.White, fade);
    }

    private static void DrawMaterial(UiCanvas c, AppServices app, RectF box, float ratio, Rgb color, int tick, float alpha, bool floating, bool curse)
    {
        if (app.Render is not GameRenderContext render) return;
        var fuel = float.IsFinite(ratio) ? Math.Clamp(ratio, 0f, 1f) : 0f;
        var material = Cache.GetValue(render.Primitives.Pixel, anchor => Load(anchor, app.Log));
        if (material.Effect is { } effect)
        {
            effect.Parameters["Time"]?.SetValue(tick / 60f);
            effect.Parameters["Fuel"]?.SetValue(fuel);
            effect.Parameters["Opacity"]?.SetValue(alpha);
            // 검수용 촛대와 실전 HUD가 재질을 공유한다.
            effect.Parameters["Floating"]?.SetValue(floating ? 1f : 0f);
            effect.Parameters["Curse"]?.SetValue(curse ? 1f : 0f);
            effect.Parameters["Tint"]?.SetValue(new Microsoft.Xna.Framework.Vector3(color.R / 255f, color.G / 255f, color.B / 255f));
            c.EffectTexture(render.Primitives.Pixel, effect, new RectI(0, 0, 1, 1), box);
            return;
        }
        // 셰이더가 없는 실행도 같은 밑동에서 불길 크기를 줄인다.
        var foot = new Vector2(box.Center.X, box.Y1 - box.Height * 0.1f);
        if (!floating) c.Fill(new RectF(foot.X - 9, foot.Y, foot.X + 9, foot.Y + 2), new Rgb(49, 43, 36), alpha);
        if (fuel <= 0f) return;
        var height = box.Height * 0.72f * MathF.Pow(fuel, 0.6f);
        var width = box.Width * (0.12f + 0.88f * MathF.Pow(fuel, 0.45f));
        var light = render.Primitives.Light;
        var source = new RectI(0, 0, light.Width, light.Height);
        for (var i = 0; i < 5; i++)
        {
            var rise = (tick / 60f * 1.3f + i * 0.2f) % 1f;
            var x = foot.X + MathF.Sin(rise * 6f + i * 1.8f) * width * 0.12f * rise;
            var y = foot.Y - rise * height;
            var radius = width * 0.3f * (1f - rise);
            c.Texture(light, source, new RectF(x - radius, y - radius * 1.8f, x + radius, y + radius * 1.8f), color, 0.5f * alpha);
        }
    }

    private static Material Load(Texture2D anchor, IAppLog log)
    {
        try
        {
            var effect = new Effect(anchor.GraphicsDevice, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "LanternFlame.mgfxo")));
            anchor.Disposing += (_, _) => effect.Dispose();
            log.Info("LANTERNFLAME shader=on volume_layers=6");
            return new Material(effect);
        }
        catch (Exception e)
        {
            log.Info($"LANTERNFLAME shader=off reason=\"{e.GetType().Name}: {e.Message}\"");
            return new Material(null);
        }
    }
}
