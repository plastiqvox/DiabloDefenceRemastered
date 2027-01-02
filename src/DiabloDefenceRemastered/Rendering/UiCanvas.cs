using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Loading;
using FontStashSharp;
using Microsoft.Xna.Framework.Graphics;
using Rectangle = Microsoft.Xna.Framework.Rectangle;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// UI 그리기 (설계서 7.3 9~10층, 소유 WP5). 좌표는 가상 960×540 이고 <c>PresentRT</c> 의 레터박스 사각형 배율로 바꿔 그린다(<see cref="PresentMath"/>).
/// 글꼴은 크기 × 배율로 요청해 늘 선명하다(FontStashSharp 가 크기별로 굽는다). HUD·메뉴·오버레이(WP6)가 쓴다. Begin/End 사이에서만 그린다.
/// 색은 premultiplied(<c>Rgb.ToXna(alpha * Opacity)</c>).
/// </summary>
public sealed class UiCanvas(AppServices app)
{
    private RenderContext? _rc;
    private Texture2D? _pixel;
    private Texture2D? _circle;
    internal Primitives? Primitives => (_rc as GameRenderContext)?.Primitives;
    internal Texture2D? Relief => Primitives?.Relief;

    /// <summary>가상 좌표 1 = 창 픽셀 몇 개.</summary>
    public float Scale => PresentMath.UiScale(Present);

    /// <summary>묶음을 함께 흐리게 그릴 때 곱하는 불투명도. 프레임마다 1에서 시작한다.</summary>
    internal float Opacity { get; set; } = 1f;

    private Int2 Present
    {
        get
        {
            var size = (_rc ?? app.Render)?.PresentSize ?? RenderContext.VirtualSize;
            return new Int2(size.X, size.Y);
        }
    }

    public void Begin(RenderContext rc)
    {
        _rc = rc;
        Opacity = 1f;
        _pixel ??= rc is GameRenderContext g ? g.Primitives.Pixel : MakePixel(rc.Device);
        _circle ??= (rc as GameRenderContext)?.Primitives.Circle;
        rc.Batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp);
    }

    public void End() => Batch.End();

    /// <summary>별도 효과로 글자를 그린 뒤 null로 일반 UI 배치를 복구한다.</summary>
    internal void TextEffect(Effect? effect)
    {
        var size = Present;
        effect?.Parameters["MatrixTransform"]?.SetValue(
            Microsoft.Xna.Framework.Matrix.CreateOrthographicOffCenter(0, size.X, size.Y, 0, 0, -1));
        Batch.End();
        Batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, null, null, effect);
    }

    private SpriteBatch Batch => (_rc ?? throw new InvalidOperationException("UiCanvas.Begin 밖에서 그렸다")).Batch;

    /// <summary>가상 좌표 → 창 좌표.</summary>
    public Vector2 ToScreen(Vector2 virtualPos) => PresentMath.VirtualToScreen(virtualPos, Present);
    /// <summary>창 좌표 → 가상 좌표(버튼 누르기 판정).</summary>
    public Vector2 ToVirtual(Vector2 screenPos) => PresentMath.ScreenToVirtual(screenPos, Present);

    /// <summary><paramref name="size"/> = 가상 좌표 기준 글자 크기(px).</summary>
    public void Text(string text, Vector2 pos, float size, Rgb color, float alpha = 1f)
    {
        if (Font(size) is not { } font || string.IsNullOrEmpty(text) || alpha <= 0f) return;
        var p = ToScreen(pos);
        font.DrawText(Batch, text, new XnaVector2(MathF.Round(p.X), MathF.Round(p.Y)), color.ToXna(alpha * Opacity));
    }

    public Vector2 MeasureText(string text, float size)
    {
        if (Font(size) is not { } font || string.IsNullOrEmpty(text)) return Vector2.Zero;
        var m = font.MeasureString(text);
        var s = Scale;
        return new Vector2(m.X / s, m.Y / s);
    }

    /// <summary>타이틀처럼 별도 서체를 쓰는 글자. 크기와 좌표는 다른 UI 글자와 같은 가상 단위다.</summary>
    public void Text(FontSystem fonts, string text, Vector2 pos, float size, Rgb color, float alpha = 1f, float spacing = 0)
    {
        if (string.IsNullOrEmpty(text) || alpha <= 0f) return;
        var font = fonts.GetFont(Math.Max(1f, size * Scale));
        var p = ToScreen(pos);
        font.DrawText(Batch, text, new XnaVector2(MathF.Round(p.X), MathF.Round(p.Y)), color.ToXna(alpha * Opacity),
                      characterSpacing: spacing * Scale);
    }

    public void Fill(RectF rect, Rgb color, float alpha = 1f)
    {
        if (alpha <= 0f || _pixel is null) return;
        Batch.Draw(_pixel, ScreenRect(rect), color.ToXna(alpha * Opacity));
    }

    /// <summary>
    /// 원 채우기(가상 좌표 중심·반지름). <paramref name="fill"/> = 아래에서부터 찬 높이 비율(1 = 원 전체) — 체력 구슬의 액체(기획 12.1).
    /// 원 텍스처(<see cref="Primitives.Circle"/>)의 아래쪽만 잘라 같은 자리에 그린다. 원 텍스처가 없으면(그래픽 없는 문맥) 사각형으로.
    /// </summary>
    public void Disc(Vector2 center, float radius, Rgb color, float alpha = 1f, float fill = 1f)
    {
        fill = Math.Clamp(fill, 0f, 1f);
        if (alpha <= 0f || fill <= 0f || radius <= 0f) return;
        var bottom = center.Y + radius;
        if (_circle is null)
        {
            Fill(new RectF(center.X - radius, bottom - 2f * radius * fill, center.X + radius, bottom), color, alpha);
            return;
        }
        const int size = Primitives.CircleSize;
        var top = Math.Clamp((int)MathF.Round(size * (1f - fill)), 0, size - 1);
        var dest = new RectF(center.X - radius, bottom - 2f * radius * (size - top) / size, center.X + radius, bottom);
        Batch.Draw(_circle, ScreenRect(dest), new Rectangle(0, top, size, size - top), color.ToXna(alpha * Opacity));
    }

    /// <summary>
    /// 쿨타임 덮개(HUD 주문 칸, 6.20 ⑳): 사각형 <paramref name="box"/> 가운데에서 12시를 0 으로 시계 방향 각이 2π·<paramref name="from"/> 이상인 부분을 칠한다
    /// — <paramref name="from"/> 이 0 → 1 로 자라면 덮개가 시계 방향으로 걷힌다. 창 픽셀 줄마다 덮인 가로 구간을 한 번씩 채워 겹치지 않으므로 반투명으로 써도 고르다.
    /// </summary>
    public void Sweep(RectF box, float from, Rgb color, float alpha = 1f)
    {
        from = Math.Clamp(from, 0f, 1f);
        if (alpha <= 0f || _pixel is null || from >= 1f) return;
        var r = ScreenRect(box);
        if (r.Width <= 0 || r.Height <= 0) return;
        var tint = color.ToXna(alpha * Opacity);
        if (from <= 0f)
        {
            Batch.Draw(_pixel, r, tint);
            return;
        }
        var phi = MathF.Tau * from;
        var cx = r.X + r.Width / 2f;
        var cy = r.Y + r.Height / 2f;
        for (var y = r.Y; y < r.Bottom; y++)
        {
            var dy = y + 0.5f - cy;
            var run = -1;
            for (var x = r.X; x <= r.Right; x++)
            {
                var covered = false;
                if (x < r.Right)
                {
                    var a = MathF.Atan2(x + 0.5f - cx, -dy);
                    if (a < 0f) a += MathF.Tau;
                    covered = a >= phi;
                }
                if (covered && run < 0) run = x;
                else if (!covered && run >= 0)
                {
                    Batch.Draw(_pixel, new Rectangle(run, y, x - run, 1), tint);
                    run = -1;
                }
            }
        }
    }

    /// <summary>그림 정의 <paramref name="spriteId"/> 의 <paramref name="source"/> 영역(그림 픽셀, 원색 첫 페이지)을 그린다.</summary>
    public void Sprite(string spriteId, RectI source, RectF dest, Rgb tint, float alpha = 1f)
    {
        if (alpha <= 0f || app.Art is not ArtServices art) return;
        if (!app.Defs.Sprites.TryGet(spriteId, out var def)) return;
        if (!art.TryGetSprite(def, "", out var h)) return;
        Batch.Draw(h.Texture, ScreenRect(dest), new Rectangle(source.X0, source.Y0, source.Width, source.Height), tint.ToXna(alpha * Opacity));
    }

    /// <summary>
    /// grid 그림을 <b>정의 칸 좌표</b>(원본 1배 시트 — <c>frame</c>·<c>sheet</c>)로 그린다(2026-11-23 — 4배 리마스터 grid 를 1배 좌표로 잘라 아이콘이 일부만 크게 나오던 것).
    /// 파일 배율(<c>TextureStore.FileScale</c> — 줄여 읽었으면 줄인 값)을 곱해 텍스처 좌표로 바꾼다. 아틀라스면 그대로(텍스처 좌표로 본다).
    /// </summary>
    public void SpriteCell(string spriteId, RectI cell, RectF dest, Rgb tint, float alpha = 1f)
    {
        if (app.Art is not ArtServices art || !app.Defs.Sprites.TryGet(spriteId, out var def)) return;
        var k = def.Source == SpriteSource.Grid ? art.Store.FileScale(def.File) : 1;
        Sprite(spriteId, new RectI(cell.X0 * k, cell.Y0 * k, cell.X1 * k, cell.Y1 * k), dest, tint, alpha);
    }

    /// <summary>텍스처 <paramref name="tex"/> 의 <paramref name="source"/> 영역(premultiplied)을 그린다 — 화면 쪽이 구워 둔 텍스처(둥근 체력 구슬 — <c>UI/OrbArt</c>).</summary>
    public void Texture(Texture2D tex, RectI source, RectF dest, Rgb tint, float alpha = 1f)
    {
        if (alpha <= 0f || source.Width <= 0 || source.Height <= 0) return;
        Batch.Draw(tex, ScreenRect(dest), new Rectangle(source.X0, source.Y0, source.Width, source.Height), tint.ToXna(alpha * Opacity));
    }

    /// <summary>배경·추가 레이어를 합성하고 이전 텍스처·샘플러와 일반 UI 배치를 복구한다. 제목·메뉴에는 효과가 번지지 않는다.</summary>
    public void EffectTexture(Texture2D tex, Effect effect, RectI source, RectF dest, Texture2D? layer1 = null, Texture2D? layer2 = null, Texture2D? layer3 = null,
                              Microsoft.Xna.Framework.Color? vertexColor = null)
    {
        var size = Present;
        effect.Parameters["MatrixTransform"]?.SetValue(
            Microsoft.Xna.Framework.Matrix.CreateOrthographicOffCenter(0, size.X, size.Y, 0, 0, -1));
        Batch.End();
        var device = tex.GraphicsDevice;
        var previous1 = device.Textures[1];
        var previous2 = device.Textures[2];
        var previous3 = device.Textures[3];
        var sampler1 = device.SamplerStates[1];
        var sampler2 = device.SamplerStates[2];
        var sampler3 = device.SamplerStates[3];
        device.Textures[1] = layer1;
        device.Textures[2] = layer2;
        device.Textures[3] = layer3;
        device.SamplerStates[1] = SamplerState.LinearClamp;
        device.SamplerStates[2] = SamplerState.LinearClamp;
        device.SamplerStates[3] = SamplerState.LinearClamp;
        Batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, null, null, effect);
        Batch.Draw(tex, ScreenRect(dest), new Rectangle(source.X0, source.Y0, source.Width, source.Height), vertexColor ?? Microsoft.Xna.Framework.Color.White);
        Batch.End();
        device.Textures[1] = previous1;
        device.Textures[2] = previous2;
        device.Textures[3] = previous3;
        device.SamplerStates[1] = sampler1;
        device.SamplerStates[2] = sampler2;
        device.SamplerStates[3] = sampler3;
        Batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp);
    }

    private Rectangle ScreenRect(RectF rect)
    {
        var a = ToScreen(rect.Min);
        var b = ToScreen(rect.Max);
        var x0 = (int)MathF.Round(a.X);
        var y0 = (int)MathF.Round(a.Y);
        return new Rectangle(x0, y0, (int)MathF.Round(b.X) - x0, (int)MathF.Round(b.Y) - y0);
    }

    private SpriteFontBase? Font(float size)
    {
        if (app.Art is ArtServices { HasFont: false }) return null;
        var k = app.Art is ArtServices art ? art.FontScale : 1f;
        return app.Art?.Fonts.GetFont(Math.Max(1f, size * k * Scale));
    }

    private static Texture2D MakePixel(GraphicsDevice device)
    {
        var t = new Texture2D(device, 1, 1);
        t.SetData([Microsoft.Xna.Framework.Color.White]);
        return t;
    }
}
