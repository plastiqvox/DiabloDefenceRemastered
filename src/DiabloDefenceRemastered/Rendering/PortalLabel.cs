using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Loading;
using DiabloDefenceRemastered.UI;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>출구 포탈의 보상과 다음 방 정보. 방 진행 줄과 같은 메달을 쓴다.</summary>
internal static class PortalLabel
{
    private const float PortalHeight = 112f;
    private static readonly Rgb Ivory = new(249, 224, 170), Parchment = new(219, 208, 187), Danger = new(251, 140, 105);

    public static bool Visible(Vector2 foot) =>
        foot.X >= -26f && foot.X <= Theme.Width + 26f && foot.Y >= 0f && foot.Y - PortalHeight <= Theme.Height;

    public static void Draw(UiCanvas ui, AppServices app, ArtServices art, in RoomExit exit, Vector2 foot, float distance)
    {
        var title = GateSeals.Label(exit);
        if (title.Length == 0) return;
        var detail = GateSeals.Desc(exit);
        var floor = distance <= RewardOsd.LabelRange ? GateSeals.FloorLabel(exit) : null;
        if (floor is not null) title += "   " + floor;
        var risk = exit.Risk && app.Defs.Rules.Rooms?.Rewards?.Risk is { } rule
            ? FormattableString.Invariant($"위험 · 적 체력 +{(rule.HpMul - 1f) * 100f:0}% · 피해 +{(rule.DamageMul - 1f) * 100f:0}% · 보상 ×{rule.Times}")
            : null;
        var dangerous = exit.Risk || exit.NextKind is RoomKind.Elite or RoomKind.Boss;
        var accent = dangerous ? Danger : exit.Tag is { } element ? Particles.CastColor(element) : Theme.Brass;
        var alpha = 0.84f + 0.16f * Math.Clamp((360f - distance) / 120f, 0f, 1f);

        const float titleSize = 13f, small = 11f;
        var textWidth = Math.Max(66f, ui.MeasureText(title, titleSize).X);
        if (detail is not null) textWidth = Math.Max(textWidth, ui.MeasureText(detail, small).X);
        if (risk is not null) textWidth = Math.Max(textWidth, ui.MeasureText(risk, small).X);
        var textHeight = 17f + (detail is null ? 0 : 15) + (risk is null ? 0 : 15);
        var width = textWidth + 54f;
        var height = Math.Max(42f, textHeight + 10f);
        var box = Place(foot, width, height);
        var medal = new Vector2(box.X0 + 19f, box.Center.Y);
        var textX = box.X0 + 43f;
        var y = box.Center.Y - textHeight * 0.5f;

        // 양 끝은 배경에 스며들게 하고 메달과 글줄 사이에만 금속 장식을 남긴다.
        ui.Fill(new RectF(medal.X, box.Y0, box.X1 - 10f, box.Y1), Theme.Black, 0.68f * alpha);
        for (var i = 0; i < 10; i++)
        {
            var opacity = 0.68f * alpha * (1f - i / 10f);
            ui.Fill(new RectF(medal.X - (i + 1) * 2, box.Y0, medal.X - i * 2, box.Y1), Theme.Black, opacity);
            ui.Fill(new RectF(box.X1 - 10 + i * 2, box.Y0, box.X1 - 8 + i * 2, box.Y1), Theme.Black, opacity);
        }
        Ui.Rule(ui, medal.X, box.X1 - 2, box.Y0, Theme.Brass, alpha * 0.72f);
        Ui.Rule(ui, medal.X, box.X1 - 2, box.Y1 - 1, Theme.Bronze, alpha * 0.76f);
        ui.Disc(medal + Vector2.UnitY, 19, Rgb.Black, alpha * 0.8f);
        if (HudInsignia.Sheet(app) is { } sheet)
        {
            var mark = exit.NextKind == RoomKind.Boss ? Insignia.Crown
                : exit.Reward is { } reward ? RoomPathArt.RewardMark(reward)
                : exit.NextKind == RoomKind.Elite ? Insignia.Skull : Insignia.Swords;
            HudInsignia.Draw(ui, sheet, dangerous ? Insignia.Current : Insignia.Past, medal, 38, Rgb.White);
            if (mark != Insignia.Book || !RewardIcons.TryDrawOathTome(ui, app, exit.Reward, medal, 26))
                HudInsignia.Draw(ui, sheet, mark, medal, 23, Rgb.White, app);
        }
        else if (exit.Reward is { } fallback)
        {
            RewardIcons.Door(ui, art, app.Defs, fallback, new RectF(medal.X - 12, medal.Y - 12, medal.X + 12, medal.Y + 12));
        }
        Ui.Stud(ui, medal.X + 17, medal.Y, accent, alpha);
        Line(title, titleSize, dangerous ? Danger : Ivory, 17);
        if (detail is not null) Line(detail, small, exit.Tag is not null ? accent : Parchment, 15);
        if (risk is not null) Line(risk, small, Danger, 15);

        void Line(string text, float size, Rgb color, float step)
        {
            var at = new Vector2(textX, y);
            ui.Text(text, at + Vector2.One, size, Rgb.Black, alpha);
            ui.Text(text, at, size, color, alpha);
            y += step;
        }
    }

    // 위쪽 포탈은 발밑에, 아래쪽 포탈은 머리 위에 놓는다. 모서리의 고정 HUD를 피한다.
    private static RectF Place(Vector2 foot, float width, float height)
    {
        var left = Math.Clamp(foot.X - width * 0.5f, 12f, Theme.Width - width - 12f);
        var top = foot.Y - PortalHeight - 9f - height;
        if (top < 90f) top = Math.Max(92f, foot.Y + 13f);
        if (left + width > 816f) top = Math.Max(top, 131f); // 미니맵
        var limit = left < 176f ? 365f : left < 594f ? 436f : 525f;
        top = Math.Min(top, limit - height);
        return new RectF(left, top, left + width, top + height);
    }
}
