using DiabloDefenceRemastered.Loading;
using DiabloDefenceRemastered.Rendering;
using FontStashSharp;
using Microsoft.Xna.Framework.Graphics;

namespace DiabloDefenceRemastered.UI;

/// <summary>성당 속 주인공과 왼쪽 제목·메뉴로 구성한 시작 화면. 그림과 별도로 글자를 그려 해상도별로 선명하게 유지한다.</summary>
public sealed class TitleArt : IDisposable
{
    public const string BackgroundFile = "own/ui/title/cathedral-wanderer.png";
    public const string CastingFile = "own/ui/title/cathedral-casting.png";
    public const string CapeFile = "own/ui/title/cape-layer.png";
    public const string CapePlateFile = "own/ui/title/cathedral-cape-cleanplate.png";
    private static readonly Rgb Ivory = new(230, 220, 201);
    private static readonly Rgb Parchment = new(199, 189, 170);
    private static readonly RectI LightSource = new(0, 0, Primitives.LightSize, Primitives.LightSize);
    private static readonly Rgb Ember = new(166, 65, 37);
    // 원화 픽셀 좌표. 배경을 채우는 배율·여백을 함께 적용해 해상도별로 불빛 위치를 맞춘다.
    private static readonly Vector2[] Candles =
    [
        new(1645, 435), new(1585, 589), new(1608, 588), new(1563, 612), new(1524, 631),
    ];
    private static readonly Rgb CandleLight = new(255, 158, 69);
    private static readonly Rgb FlameCore = new(255, 225, 165);
    private static readonly Rgb SpellLight = new(255, 83, 32);
    private FontSystem? _font;
    private bool _fontTried;
    private Effect? _cape;
    private Effect? _fire;
    private Texture3D? _fireNoise;
    private Effect? _metal;
    private bool _effectsTried;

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
            EnsureEffects(background.GraphicsDevice, app.Log);
            var casting = art.Store.Load(CastingFile);
            if (_cape is { } cape && casting is not null && art.Store.Load(CapeFile) is { } cloth && art.Store.Load(CapePlateFile) is { } plate)
            {
                var source = new RectI(0, 0, background.Width, background.Height);
                cape.Parameters["TextureSize"]?.SetValue(new XnaVector2(background.Width, background.Height));
                cape.Parameters["Time"]?.SetValue((float)seconds);
                cape.Parameters["CapeLayer"]?.SetValue(cloth);
                cape.Parameters["CleanPlate"]?.SetValue(plate);
                cape.Parameters["CastingPose"]?.SetValue(casting);
                c.EffectTexture(background, cape, source, dest, plate, cloth, casting);
            }
            else
            {
                // 분리 합성이 불가능해도 불꽃 아래에는 펼친 손이 와야 한다.
                var still = casting ?? background;
                c.Texture(still, new RectI(0, 0, still.Width, still.Height), dest, Rgb.White);
            }
            if (app.Render is GameRenderContext render)
                DrawLights(c, render, dest.Min, scale, (float)seconds, casting is not null);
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
        DrawTitle(c, menu.CenterX);
        DrawMenu(c, menu);
        DrawControls(c);
    }

    private static void DrawMenu(UiCanvas c, MenuList menu)
    {
        for (int i = 0; i < menu.Items.Count; i++)
        {
            var item = menu.Items[i];
            var row = menu.ItemRect(i);
            var selected = item.Enabled && i == menu.Focus;
            var size = (item.TextSize ?? menu.TextSize) + (selected ? 2f : 0f);
            var extent = c.MeasureText(item.Label, size);
            // 함렛 글꼴의 위쪽 여백을 빼서 한글의 중심을 장식과 맞춘다.
            var pos = row.Center - extent / 2f - Vector2.UnitY * (size * 0.125f);
            if (selected) Ui.MenuFocus(c, row, extent.X);
            var tint = !item.Enabled ? Theme.Grey : selected ? Theme.Focus : Parchment;
            c.Text(item.Label, pos + Vector2.UnitY, size, Rgb.Black, 0.8f);
            c.Text(item.Label, pos, size, tint);
        }
    }

    private static void DrawControls(UiCanvas c)
    {
        const string hint = "[↑] [↓] 이동     [Enter] 선택";
        const float size = 13;
        if (c.Primitives is { } prim)
            c.Texture(prim.Light, LightSource, new RectF(694, 449, 1088, 587), Rgb.Black, .94f);
        var width = Ui.Hint(c, hint, 0, 0, size, Ivory, draw: false);
        Ui.Hint(c, hint, Theme.Width - 30 - width, 510 - Ui.TextCenter(c, size), size, Ivory);
    }

    private void DrawTitle(UiCanvas c, float center)
    {
        const float top = 66, bottom = 135;
        if (_metal is { } metal)
        {
            // 대문자가 실제로 찍히는 두 띠의 시작과 높이. 화면 픽셀 기준으로 금속 결을 입힌다.
            metal.Parameters["Bands"]?.SetValue(new Microsoft.Xna.Framework.Vector4(top + 11, 42, bottom + 9, 34) * c.Scale);
            metal.Parameters["Scale"]?.SetValue(c.Scale);
            c.TextEffect(metal);
        }
        Word("DIABLO", top, 65, 1.6f);
        Word("DEFENCE", bottom, 53, 1.4f);
        if (_metal is not null) c.TextEffect(null);

        Word("REBORN", 196, 17, 8, small: true);
        Ui.FadingLines(c, center, 205, 69, 127);

        void Word(string text, float y, float size, float spacing, bool small = false)
        {
            var color = small ? Theme.PaleGold : _metal is null ? Ivory : Rgb.White;
            if (_font is not { } font)
            {
                Ui.Centered(c, text, center, y, size * 0.9f, color);
                return;
            }
            var width = font.GetFont(size * c.Scale).MeasureString(text, characterSpacing: spacing * c.Scale).X / c.Scale;
            var pos = new Vector2(center - width / 2f, y);
            c.Text(font, text, pos + new Vector2(0, small ? 1 : 3), size, Rgb.Black, 0.9f, spacing);
            if (!small)
            {
                c.Text(font, text, pos + new Vector2(0, 1.5f), size, Theme.Bronze, spacing: spacing);
                c.Text(font, text, pos - new Vector2(0, 0.6f), size, Theme.Focus, spacing: spacing);
            }
            c.Text(font, text, pos, size, color, spacing: spacing);
        }
    }

    private void DrawLights(UiCanvas c, GameRenderContext render, Vector2 offset, float scale, float time, bool casting)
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

        var crystal = new Vector2(1035f, 88f);
        var pulse = 0.7f + 0.3f * MathF.Sin(time * 2.1f);
        Glow(crystal, new Vector2(52f, 55f), new Rgb(154, 77, 239), 0.16f * pulse);
        Glow(crystal, new Vector2(8f, 13f), new Rgb(233, 180, 255), 0.42f * pulse);

        if (!casting) return;
        var hand = new Vector2(1295f, 298f);
        var breath = 0.76f + 0.18f * MathF.Sin(time * 4.2f) + 0.06f * MathF.Sin(time * 9.7f);
        Glow(hand, new Vector2(89f, 73f), SpellLight, 0.17f * breath);
        Glow(hand + new Vector2(0, -22), new Vector2(41f, 54f), CandleLight, 0.38f * breath);
        if (_fire is { } fire)
        {
            // 전투 화로와 같은 심지 높이(FOOT = 0.9), 꼭짓점 색의 R은 씨앗, B는 기울기다.
            var center = offset + hand * scale;
            var w = 86f * scale;
            var h = 108f * scale;
            var box = new RectF(center.X - w * 0.5f, center.Y - h * 0.9f, center.X + w * 0.5f, center.Y + h * 0.1f);
            fire.Parameters["Time"].SetValue(time * 0.76f);
            var tilt = 128 + (int)(28 * MathF.Sin(time * 2.1f));
            c.EffectTexture(render.Primitives.Pixel, fire, new RectI(0, 0, 1, 1), box,
                            vertexColor: new Microsoft.Xna.Framework.Color(141, 255, tilt, 255));
            Glow(hand, new Vector2(24f, 15f), CandleLight, 0.46f * breath);
            Glow(hand + new Vector2(0, -5), new Vector2(12f, 10f), FlameCore, 0.52f * breath);
        }
        else
        {
            Flame(hand + new Vector2(-6f, 0f), 47f * (0.75f + 0.25f * MathF.Sin(time * 3.7f)), 6.5f, 8f, 0.4f, 0.8f);
            Flame(hand + new Vector2(0f, -2f), 63f * (0.8f + 0.2f * MathF.Sin(time * 4.5f + 1.6f)), 8f, 10f, 2.2f, 1f);
            Flame(hand + new Vector2(7f, 0f), 48f * (0.75f + 0.25f * MathF.Sin(time * 4.1f + 3.2f)), 6f, 7f, 4.1f, 0.75f);
        }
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

    private void EnsureEffects(GraphicsDevice device, IAppLog log)
    {
        if (_effectsTried) return;
        _effectsTried = true;
        _cape = Load("TitleCape", "TITLECAPE", " layers=separate");
        _metal = Load("TitleMetal", "TITLEMETAL", "");
        _fire = Load("VolumeFire", "TITLEFIRE", " technique=Brazier");
        if (_fire is { } fire)
        {
            try
            {
                fire.CurrentTechnique = fire.Techniques["Brazier"];
                _fireNoise = VolumeFireArt.NoiseTexture(device);
                fire.Parameters["NoiseVolume"].SetValue(_fireNoise);
            }
            catch (Exception e)
            {
                log.Info($"TITLEFIRE shader=off reason=\"{e.Message}\"");
                fire.Dispose();
                _fire = null;
                _fireNoise?.Dispose();
                _fireNoise = null;
            }
        }

        Effect? Load(string name, string tag, string detail)
        {
            try
            {
                var effect = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", name + ".mgfxo")));
                log.Info($"{tag} shader=on{detail}");
                return effect;
            }
            catch (Exception e)
            {
                log.Info($"{tag} shader=off reason=\"{e.GetType().Name}: {e.Message}\"");
                return null;
            }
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
        _fire?.Dispose();
        _fire = null;
        _fireNoise?.Dispose();
        _fireNoise = null;
        _metal?.Dispose();
        _metal = null;
        _effectsTried = false;
        _font?.Dispose();
        _font = null;
        _fontTried = false;
    }
}
