using System.Runtime.CompilerServices;
using DiabloDefenceRemastered.Loading;
using DiabloDefenceRemastered.Rendering;
using Microsoft.Xna.Framework.Graphics;

namespace DiabloDefenceRemastered.UI;

/// <summary>납골당의 봉인과 진행 막대. 불빛만 시간에 따라 흔들리고 채움과 점등은 실제 읽기 진행률을 따른다.</summary>
public static class LoadingArt
{
    private static readonly ConditionalWeakTable<Texture2D, Texture2D> Sigils = new();
    private const string Trim = "own/ui/hud-focus.png";
    private static readonly Rgb Ember = new(255, 93, 24), Amber = new(255, 174, 68);
    private static readonly RectF Bar = new(318, 343, 642, 352);
    private static readonly Vector2 Center = new(480, 205);

    internal static void Prefetch(TextureStore store)
    {
        store.Prefetch(OssuaryBackdrop.File);
        store.Prefetch(ReliquaryOrbArt.FrameFile);
        store.Prefetch(WorldRenderer.RitualSigilFile);
        store.Prefetch(Trim);
        store.Prefetch(BossBarArt.FrameFile);
    }

    public static void Draw(UiCanvas c, AppServices app, float progress, double seconds)
    {
        var p = float.IsFinite(progress) ? Math.Clamp(progress, 0f, 1f) : 0f;
        var time = (float)seconds;
        var pulse = 0.82f + 0.12f * MathF.Sin(time * 2.1f);
        OssuaryBackdrop.Draw(c, app, time);
        var art = app.Art as ArtServices;
        var store = art?.Store;
        Seal(c, app, store, p, pulse, time);

        var destination = art?.Stage?.Name;
        if (art is { Floor: > 0 }) destination = $"{destination} {art.Floor}층";
        var label = destination is { Length: > 0 } ? $"{KoreanText.To(destination)} 이동 중" : "불러오는 중";
        const float size = 22f;
        if (store?.Load(Trim) is { } ribbon)
        {
            var gap = c.MeasureText(label, size).X / 2 + 12;
            c.Texture(ribbon, new RectI(18, 141, 201, 171), new RectF(404 - gap, 303, 480 - gap, 315), Rgb.White);
            c.Texture(ribbon, new RectI(303, 141, 486, 171), new RectF(480 + gap, 303, 556 + gap, 315), Rgb.White);
        }
        Ui.Centered(c, label, 480, 297.5f, size, Theme.Bronze);
        Ui.Centered(c, label, 480, 296, size, Theme.Text);

        var frame = BossBarArt.Frame(app);
        if (frame is not null) BossBarArt.Well(c, frame, Bar);
        else
        {
            c.Fill(Bar, Theme.Panel);
            Ui.Outline(c, Bar.Inflate(1), Theme.Brass);
        }
        var tip = Bar.X0 + Bar.Width * p;
        BossBarArt.Liquid(c, frame, Bar, Bar.X0, tip, trail: true);
        if (frame is not null) BossBarArt.Draw(c, frame, Bar);
        if (p > 0f)
        {
            Glow(c, app, new Vector2(tip, Bar.Center.Y), new Vector2(15, 20), Amber, 0.32f * pulse);
            c.Fill(new RectF(MathF.Max(Bar.X0, tip - 1), Bar.Y0, tip, Bar.Y1), Theme.Focus, pulse);
        }
        Ui.Centered(c, $"{(int)(p * 100f)}%", 480, 367, 16, Theme.Focus);
    }

    private static void Seal(UiCanvas c, AppServices app, TextureStore? store, float progress, float pulse, float time)
    {
        Glow(c, app, Center, new Vector2(178, 165), Ember, 0.11f * pulse);
        c.Disc(Center, 53, new Rgb(24, 10, 9));
        Glow(c, app, Center, new Vector2(62), Ember, (0.14f + 0.22f * progress) * pulse);
        if (store?.Load(WorldRenderer.RitualSigilFile) is { } full)
        {
            // 작은 화면에서도 가는 선이 끊어지지 않게 바닥 주술진과 같은 방법으로 축소한다.
            var sigil = Sigils.GetValue(full, static image =>
            {
                var reduced = WorldRenderer.ReduceRitualSigil(image, 256, 256);
                image.Disposing += (_, _) => reduced.Dispose();
                return reduced;
            });
            var source = new RectI(0, 0, sigil.Width, sigil.Height);
            var box = new RectF(431, 156, 529, 254);
            c.Texture(sigil, source, new RectF(431, 157, 529, 255), Theme.Black, 0.85f);
            c.Texture(sigil, source, box, Theme.Brass);
            c.Texture(sigil, source, box, Theme.Focus, 0.55f * progress);

            // 원화의 다섯 홈을 위에서부터 시계 방향으로 밝힌다.
            ReadOnlySpan<Vector2> sockets = [new(511, 99), new(903, 383), new(754, 846), new(269, 846), new(118, 383)];
            for (var i = 0; i < sockets.Length; i++)
            {
                var at = box.Min + sockets[i] * (box.Width / 1024f);
                var heat = Math.Clamp(progress * sockets.Length - i, 0f, 1f);
                c.Disc(at, 2.6f, new Rgb(65, 24, 8));
                if (heat <= 0) continue;
                Glow(c, app, at, new Vector2(12), Ember, heat * pulse);
                c.Disc(at, 2.2f, Amber, heat);
                c.Disc(at, 1.2f, Theme.Focus, heat);
            }
        }
        if (store?.Load(ReliquaryOrbArt.FrameFile) is { } ring)
            c.Texture(ring, new RectI(0, 0, ring.Width, ring.Height), new RectF(399, 124, 563, 288), Rgb.White);

        Glow(c, app, Center, new Vector2(23, 19), Ember, 0.68f * pulse);
        Glow(c, app, Center, new Vector2(5, 10), Theme.Focus, pulse);
        c.Disc(Center, 1.1f, Theme.Focus);
    }

    private static void Glow(UiCanvas c, AppServices app, Vector2 center, Vector2 radius, Rgb color, float alpha)
    {
        if (app.Render is not GameRenderContext render) return;
        var light = render.Primitives.Light;
        c.Texture(light, new RectI(0, 0, light.Width, light.Height),
            new RectF(center.X - radius.X, center.Y - radius.Y, center.X + radius.X, center.Y + radius.Y), color, alpha);
    }
}
