using DiabloDefenceRemastered.Rendering;

namespace DiabloDefenceRemastered.UI;

/// <summary>구슬·보스 게이지와 같은 금속 틀에 호박빛이 차오르는 로딩 화면. 진행률은 실제 읽기 작업의 값만 쓴다.</summary>
public static class LoadingArt
{
    private static readonly Rgb Ink = new(7, 8, 10), Iron = new(51, 51, 55);
    private static readonly Rgb Brass = new(182, 154, 99), Amber = new(230, 173, 82), Ivory = new(230, 220, 201);
    private static readonly RectF Bar = new(284, 310, 676, 322);

    public static void Draw(UiCanvas c, AppServices app, float progress, double seconds)
    {
        var p = float.IsFinite(progress) ? Math.Clamp(progress, 0f, 1f) : 0f;
        var pulse = 0.82f + 0.12f * MathF.Sin((float)(seconds % 60d) * 2.1f);
        c.Fill(Ui.Screen, Ink);
        // 넓고 약한 주광만 둔다. 로딩 화면을 위해 큰 배경 그림을 추가로 읽지 않는다.
        Glow(c, app, new Vector2(480, 276), new Vector2(260, 180), Brass, 0.055f);

        Glow(c, app, new Vector2(480, 218), new Vector2(36, 42), Amber, 0.075f * pulse);
        Seal(c, new Vector2(480, 218), pulse);
        Ui.Centered(c, "불러오는 중", 480, 272, 18f, Ivory);

        var frame = BossBarArt.Frame(app);
        if (frame is not null)
        {
            BossBarArt.Well(c, frame, Bar);
            if (p > 0f)
                BossBarArt.Liquid(c, frame, Bar, Bar.X0, Bar.X0 + Bar.Width * p, trail: true);
        }
        else
        {
            c.Fill(new RectF(Bar.X0 - 2, Bar.Y0 - 2, Bar.X1 + 2, Bar.Y1 + 2), Iron);
            c.Fill(Bar, new Rgb(11, 14, 23));
            BossBarArt.Liquid(c, null, Bar, Bar.X0, Bar.X0 + Bar.Width * p, trail: true);
        }

        if (p > 0f && p < 1f)
        {
            var tip = Bar.X0 + Bar.Width * p;
            // 움직이는 별도 주사선 대신 실제 채움 끝만 빛나게 한다.
            Glow(c, app, new Vector2(tip, Bar.Center.Y), new Vector2(11, 16), Amber, 0.18f * pulse);
            c.Fill(new RectF(MathF.Max(Bar.X0, tip - 0.65f), Bar.Y0 + 1f, tip, Bar.Y1 - 1f), Ivory, 0.55f * pulse);
        }

        if (frame is not null)
        {
            BossBarArt.Glass(c, frame, Bar);
            BossBarArt.Draw(c, frame, Bar);
        }
        else
        {
            c.Fill(new RectF(Bar.X0 - 2, Bar.Y0 - 2, Bar.X1 + 2, Bar.Y0 - 1), Brass, 0.8f);
            c.Fill(new RectF(Bar.X0 - 2, Bar.Y1 + 1, Bar.X1 + 2, Bar.Y1 + 2), Brass, 0.35f);
        }

        Ui.Centered(c, $"{(int)(p * 100f)}%", 480, 346, Theme.SmallText, Brass);
    }

    private static void Seal(UiCanvas c, Vector2 at, float pulse)
    {
        // 성당의 뾰족한 문틀과 안쪽 창살. 회전하는 표식 대신 고정된 인장의 불빛만 숨을 쉰다.
        Arch(15f, -28f, -9f, 19f, 1.4f, Iron, 1f);
        Arch(13f, -25f, -8f, 17f, 0.65f, Brass, 0.72f);
        Arch(9f, -17f, -4f, 13f, 0.6f, Brass, 0.32f);
        c.Fill(new RectF(at.X - 16, at.Y + 20, at.X + 16, at.Y + 21), Brass, 0.45f);
        c.Fill(new RectF(at.X - 21, at.Y + 23, at.X + 21, at.Y + 24), Iron);
        c.Fill(new RectF(at.X - 0.35f, at.Y - 10, at.X + 0.35f, at.Y + 13), Brass, 0.42f);
        c.Fill(new RectF(at.X - 8, at.Y + 5, at.X + 8, at.Y + 5.6f), Brass, 0.35f);
        c.Disc(at, 2.1f, Amber, pulse);
        c.Disc(at + new Vector2(-0.4f, -0.6f), 0.7f, Ivory, pulse);
        for (var side = -1; side <= 1; side += 2)
        {
            c.Fill(new RectF(at.X + side * 32 - 14, at.Y + 1, at.X + side * 32 + 14, at.Y + 1.5f), Brass, 0.22f);
            c.Disc(at + new Vector2(side * 52, 1.25f), 1f, Brass, 0.45f);
        }

        void Arch(float width, float top, float shoulder, float bottom, float stroke, Rgb color, float alpha)
        {
            for (var y = top; y < bottom; y += 0.5f)
            {
                var w = width * MathF.Pow(Math.Clamp((y - top + 0.25f) / (shoulder - top), 0f, 1f), 0.7f);
                c.Fill(new RectF(at.X - w - stroke / 2, at.Y + y, at.X - w + stroke / 2, at.Y + y + 0.5f), color, alpha);
                c.Fill(new RectF(at.X + w - stroke / 2, at.Y + y, at.X + w + stroke / 2, at.Y + y + 0.5f), color, alpha);
            }
        }
    }

    private static void Glow(UiCanvas c, AppServices app, Vector2 center, Vector2 radius, Rgb color, float alpha)
    {
        if (app.Render is not GameRenderContext render) return;
        var light = render.Primitives.Light;
        c.Texture(light, new RectI(0, 0, light.Width, light.Height),
            new RectF(center.X - radius.X, center.Y - radius.Y, center.X + radius.X, center.Y + radius.Y), color, alpha);
    }
}
