using DiabloDefenceRemastered.Loading;
using DiabloDefenceRemastered.Rendering;
using FontStashSharp;
using Microsoft.Xna.Framework.Graphics;

namespace DiabloDefenceRemastered.UI;

/// <summary>성당 속 주인공과 왼쪽 제목·메뉴로 구성한 시작 화면. 그림과 별도로 글자를 그려 해상도별로 선명하게 유지한다.</summary>
public sealed class TitleArt : IDisposable
{
    public const string BackgroundFile = "own/ui/title/cathedral-wanderer.png";
    public const string CapeFile = "own/ui/title/cape-layer.png";
    public const string CapePlateFile = "own/ui/title/cathedral-cape-cleanplate.png";
    private static readonly Rgb Ivory = new(230, 220, 201);
    private static readonly Rgb Brass = new(182, 154, 99);
    private static readonly Rgb Iron = new(37, 43, 48);
    private static readonly Rgb Ember = new(166, 65, 37);
    // 원화 픽셀 좌표. 배경을 채우는 배율·여백을 함께 적용해 해상도별로 불빛 위치를 맞춘다.
    private static readonly Vector2[] Candles =
    [
        new(1643, 435), new(1585, 585), new(1598, 581), new(1606, 587),
        new(1617, 582), new(1588, 598), new(1559, 613), new(1521, 635),
    ];
    private static readonly Rgb CandleLight = new(255, 158, 69);
    private static readonly Rgb FlameCore = new(255, 225, 165);
    private static readonly Rgb SpellLight = new(255, 83, 32);
    private FontSystem? _font;
    private bool _fontTried;
    private Effect? _cape;
    private bool _capeTried;

    public void Draw(UiCanvas c, AppServices app, MenuList menu, double seconds)
    {
        c.Fill(Ui.Screen, new Rgb(9, 11, 14));
        if (app.Art is ArtServices art && art.Store.Load(BackgroundFile) is { } background)
        {
            // 16:9에 가깝지만 정확히 같지 않은 원화도 늘이지 않고 가운데를 기준으로 채운다.
            var scale = MathF.Max(Theme.Width / background.Width, Theme.Height / background.Height);
            var width = background.Width * scale;
            var height = background.Height * scale;
            var dest = new RectF((Theme.Width - width) / 2f, (Theme.Height - height) / 2f,
                                 (Theme.Width + width) / 2f, (Theme.Height + height) / 2f);
            EnsureCape(background.GraphicsDevice, app.Log);
            var source = new RectI(0, 0, background.Width, background.Height);
            if (_cape is { } cape && art.Store.Load(CapeFile) is { } cloth && art.Store.Load(CapePlateFile) is { } plate)
            {
                cape.Parameters["TextureSize"]?.SetValue(new XnaVector2(background.Width, background.Height));
                cape.Parameters["Time"]?.SetValue((float)seconds);
                cape.Parameters["CapeLayer"]?.SetValue(cloth);
                cape.Parameters["CleanPlate"]?.SetValue(plate);
                c.EffectTexture(background, cape, source, dest, plate, cloth);
            }
            else c.Texture(background, source, dest, Rgb.White);
            if (app.Render is GameRenderContext render)
                DrawLights(c, render, dest.Min, scale, (float)seconds);
        }
        // 그림 왼쪽의 그늘을 이어 메뉴 대비를 확보한다. 캐릭터와 창의 빛은 그대로 남긴다.
        for (var i = 0; i < 32; i++)
        {
            var x = i * 15f;
            c.Fill(new RectF(x, 0, x + 15f, Theme.Height), Rgb.Black, 0.22f * MathF.Pow(1f - i / 32f, 2f));
        }
        for (var i = 0; i < 7; i++)
        {
            var phase = (float)(seconds * 6f + i * 43f) % 210f;
            var fade = MathF.Sin(phase / 210f * MathF.PI) * 0.3f;
            c.Disc(new Vector2(590f + i * 39f + 4f * MathF.Sin(phase * 0.04f + i), 472f - phase), 0.65f, Ember, fade);
        }

        EnsureFont();
        Word("DIABLO", new Vector2(62, 87), 49f);
        Word("DEFENCE", new Vector2(63, 140), 40f);
        var x0 = 66f;
        foreach (var ch in "REMASTERED")
        {
            c.Text(ch.ToString(), new Vector2(x0, 200), 11f, Brass);
            x0 += 17.5f;
        }
        c.Fill(new RectF(64, 231, 297, 231.6f), Brass, 0.5f);
        c.Disc(new Vector2(305, 231.3f), 1.8f, Brass, 0.75f);
        c.Fill(new RectF(313, 231, 342, 231.6f), Brass, 0.25f);

        for (var i = 0; i < menu.Items.Count; i++)
        {
            var item = menu.Items[i];
            var r = menu.ItemRect(i);
            var active = i == menu.Focus && item.Enabled;
            if (active)
            {
                for (var j = 0; j < 20; j++)
                    c.Fill(new RectF(r.X0 + j * r.Width / 20f, r.Y0, r.X0 + (j + 1) * r.Width / 20f, r.Y1),
                        Brass, 0.12f * (1f - j / 20f));
                c.Fill(new RectF(r.X0, r.Y0 + 6f, r.X0 + 1.5f, r.Y1 - 6f), Brass);
                c.Disc(new Vector2(r.X0 + 11f, r.Center.Y), 1.5f, Brass);
            }
            c.Text(item.Label, new Vector2(r.X0 + 25f, r.Y0 + 3f), 18f,
                !item.Enabled ? Theme.Grey : active ? Theme.Focus : Ivory, active ? 1f : 0.75f);
        }
        c.Fill(new RectF(720, 500, 920, 500.5f), Iron, 0.7f);
        Ui.Hint(c, "[↑/↓] 고르기   [Enter] 확인", 720, 510, 10f, Theme.TextDim, 0.75f);   // 키캡(2026-12-04 문구 정리 — 다른 창의 키 안내와 같은 꼴)

        void Word(string text, Vector2 pos, float size)
        {
            if (_font is { } font)
            {
                c.Text(font, text, pos + new Vector2(0f, 2f), size, Rgb.Black, 0.8f);
                c.Text(font, text, pos, size, Ivory);
            }
            else c.Text(text, pos, size * 0.9f, Ivory);
        }
    }

    private static void DrawLights(UiCanvas c, GameRenderContext render, Vector2 offset, float scale, float time)
    {
        var light = render.Primitives.Light;
        var source = new RectI(0, 0, light.Width, light.Height);
        for (var i = 0; i < Candles.Length; i++)
        {
            var phase = i * 2.37f;
            // 후광뿐 아니라 불꽃 끝의 길이와 굽힘도 변해 실제 표시 크기에서 움직임이 읽히게 한다.
            var flicker = 0.76f + 0.17f * MathF.Sin(time * 5.1f + phase)
                               + 0.07f * MathF.Sin(time * 12.7f + phase * 1.7f);
            var anchor = Candles[i];
            Glow(anchor, new Vector2(42f, 34f), CandleLight, 0.12f * flicker);
            Glow(anchor, new Vector2(12f, 15f), CandleLight, 0.3f * flicker);
            Flame(anchor + new Vector2(0f, 3f), (i == 0 ? 14f : 18f) * flicker,
                  2.5f, 3.2f, phase, 0.8f + 0.2f * flicker);
        }

        var hand = new Vector2(1195f, 394f);
        var breath = 0.76f + 0.18f * MathF.Sin(time * 4.2f) + 0.06f * MathF.Sin(time * 9.7f);
        Glow(hand, new Vector2(82f, 65f), SpellLight, 0.1f * breath);
        Glow(hand + new Vector2(0, -14), new Vector2(34f, 43f), SpellLight, 0.3f * breath);
        Glow(hand, new Vector2(10f, 11f), FlameCore, 0.5f * breath);
        Flame(hand + new Vector2(-6f, 0f), 47f * (0.75f + 0.25f * MathF.Sin(time * 3.7f)), 6.5f, 8f, 0.4f, 0.8f);
        Flame(hand + new Vector2(0f, -2f), 63f * (0.8f + 0.2f * MathF.Sin(time * 4.5f + 1.6f)), 8f, 10f, 2.2f, 1f);
        Flame(hand + new Vector2(7f, 0f), 48f * (0.75f + 0.25f * MathF.Sin(time * 4.1f + 3.2f)), 6f, 7f, 4.1f, 0.75f);
        for (var i = 0; i < 10; i++)
        {
            var life = (time / (1.25f + i * 0.09f) + i * 0.137f) % 1f;
            var point = hand + new Vector2(MathF.Sin(life * 5f + i * 2.4f) * (5f + life * 20f), -6f - life * 76f);
            var fade = MathF.Sin(life * MathF.PI) * 0.75f;
            Glow(point, new Vector2(1.1f + (1f - life) * 0.8f, 2.5f), FlameCore, fade);
            Glow(point, new Vector2(3.5f, 4.5f), SpellLight, fade * 0.18f);
        }

        void Flame(Vector2 wick, float height, float width, float sway, float phase, float strength)
        {
            const int steps = 14;
            for (var j = 0; j <= steps; j++)
            {
                var u = j / (float)steps;
                var bend = sway * u * u * (0.72f * MathF.Sin(time * 4.7f + phase - u * 2.5f)
                                         + 0.28f * MathF.Sin(time * 9.2f + phase + u * 8f));
                var point = wick + new Vector2(bend, -height * u);
                var radius = width * 0.8f * MathF.Pow(1f - u, 0.8f) + 0.15f;
                var step = MathF.Max(0.8f, height / steps);
                Glow(point, new Vector2(radius * 1.6f, step * 1.7f), SpellLight, 0.12f * strength);
                Glow(point, new Vector2(radius, step * 1.15f), CandleLight, (0.48f - 0.18f * u) * strength);
                Glow(point + new Vector2(-radius * 0.15f, 0f), new Vector2(radius * 0.4f, step * 0.8f),
                     FlameCore, 0.28f * (1f - u) * strength);
            }
        }

        void Glow(Vector2 point, Vector2 radius, Rgb color, float alpha)
        {
            var center = offset + point * scale;
            var extent = radius * scale;
            c.Texture(light, source, new RectF(center.X - extent.X, center.Y - extent.Y,
                                              center.X + extent.X, center.Y + extent.Y), color, alpha);
        }
    }

    private void EnsureCape(GraphicsDevice device, IAppLog log)
    {
        if (_capeTried) return;
        _capeTried = true;
        try
        {
            _cape = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "TitleCape.mgfxo")));
            log.Info("TITLECAPE shader=on layers=separate");
        }
        catch (Exception e)
        {
            log.Info($"TITLECAPE shader=off reason=\"{e.GetType().Name}: {e.Message}\"");
        }
    }

    private void EnsureFont()
    {
        if (_fontTried) return;
        _fontTried = true;
        var directory = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
        foreach (var name in new[] { "georgiab.ttf", "constanb.ttf", "timesbd.ttf" })
        {
            var path = Path.Combine(directory, name);
            if (!File.Exists(path)) continue;
            _font = new FontSystem();
            _font.AddFont(File.ReadAllBytes(path));
            break;
        }
    }

    public void Dispose()
    {
        _cape?.Dispose();
        _cape = null;
        _capeTried = false;
        _font?.Dispose();
        _font = null;
        _fontTried = false;
    }
}
