using System.Runtime.CompilerServices;
using DiabloDefenceRemastered.Rendering;
using Microsoft.Xna.Framework.Graphics;

namespace DiabloDefenceRemastered.UI;

/// <summary>HUD의 쇠 받침 불길과 캐릭터 곁에 떠 있는 불길. 잔량에 따라 전체 높이와 폭이 줄어든다.</summary>
public static class LanternFlameArt
{
    private static readonly ConditionalWeakTable<Texture2D, Material> Cache = new();
    private sealed record Material(Effect? Effect);

    public static void Draw(UiCanvas c, AppServices app, RectF box, float ratio, Rgb color, int tick, float alpha = 1f)
        => DrawMaterial(c, app, box, ratio, color, tick, alpha, floating: false, curse: false);

    /// <summary>캐릭터 어깨 곁의 상태 불길. 받침 없이 떠 있고 저주일 때 짙은 연기가 섞인다.</summary>
    public static void DrawWisp(UiCanvas c, AppServices app, RectF box, float ratio, Rgb color, int tick, bool curse, float alpha = 1f)
        => DrawMaterial(c, app, box, ratio, color, tick, alpha, floating: true, curse);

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
            // HUD와 월드가 재질을 공유하므로 매번 모드를 덮어쓴다.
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
