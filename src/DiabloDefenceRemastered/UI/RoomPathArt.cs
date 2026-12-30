using DiabloDefenceRemastered.Core.Sim.Progression;
using DiabloDefenceRemastered.Rendering;
using Mark = DiabloDefenceRemastered.UI.Insignia;

namespace DiabloDefenceRemastered.UI;

/// <summary>전투·보상 메달과 방 사이의 연결 장식. 현재 방은 붉은 칠과 황동 테로 강조한다.</summary>
public static class RoomPathArt
{
    private const float Step = 31f;
    internal const float RowHeight = 33f;
    private static readonly Rgb Brass = new(185, 153, 99), Ink = new(17, 15, 17), Future = new(150, 143, 132);

    public static RectF Box(int index, int count, float y)
    {
        var x = Theme.Width / 2f + (index - (count - 1) / 2f) * Step;
        return new RectF(x - 14f, y, x + 14f, y + 28f);
    }

    public static float Draw(UiCanvas c, AppServices app, IReadOnlyList<RoomStripCell> cells, float y, Vector2? mouse, out int hovered)
    {
        hovered = -1;
        var sheet = HudInsignia.Sheet(app);
        for (var i = 0; i < cells.Count; i++)
        {
            var cell = cells[i];
            var box = Box(i, cells.Count, y);
            var center = box.Center;
            if (mouse is { } m && box.Contains(m)) hovered = i;
            var mark = cell.Kind switch { RoomKind.Boss => Mark.Crown, RoomKind.Elite => Mark.Skull, _ => Mark.Swords };
            var earned = cell.Past && cell.RewardId is { } id && app.Defs.Rewards.TryGet(id, out var reward) ? reward : null;
            if (earned is not null) mark = RewardMark(earned);
            var bright = cell.Current || hovered == i;
            if (sheet is not null)
            {
                if (i + 1 < cells.Count)
                    HudInsignia.Draw(c, sheet, Mark.Link, center + new Vector2(Step / 2, 0), 14, cell.Past ? Rgb.White : Future);
                var rim = cell.Current ? Mark.Current : cell.Past ? Mark.Past : Mark.Future;
                var tint = bright || cell.Past ? Rgb.White : new Rgb(168, 164, 160);
                HudInsignia.Draw(c, sheet, rim, center, cell.Current ? 30 : 25, tint);
                if (!RewardIcons.TryDrawOathTome(c, app, earned, center, bright ? 19 : 17))
                    HudInsignia.Draw(c, sheet, mark, center, bright ? 19 : 17, tint, app);
                if (cell.Past) HudInsignia.Draw(c, sheet, Mark.Check, center + new Vector2(8, 8), 10, Rgb.White);
                continue;
            }
            // 자원 없이 실행할 때도 방 종류와 보상을 구분한다.
            if (i + 1 < cells.Count)
                c.Fill(new RectF(center.X + 11f, center.Y, center.X + Step - 11f, center.Y + 0.5f), cell.Past ? Brass : Future, cell.Past ? 0.55f : 0.25f);
            c.Disc(center, cell.Current ? 11f : 9.5f, cell.Current ? Brass : Ink, cell.Current ? 1f : 0.65f);
            if (cell.Current)
            {
                c.Disc(center, 10f, Ink);
                c.Fill(new RectF(center.X - 3f, center.Y + 12f, center.X + 3f, center.Y + 13f), Theme.Focus);
            }
            var color = bright ? Theme.Focus : cell.Past ? Theme.Text : Future;
            Icon(c, center, mark, color, bright ? 1f : cell.Past ? 0.85f : 0.7f);
            if (cell.Past)
            {
                c.Disc(center + new Vector2(7f, 7f), 3f, Ink);
                Shape(c, center + new Vector2(5f, 6f), Brass, 1f, [new(0, 0), new(1.5f, 1.5f), new(4, -1), new(4.8f, -0.2f), new(1.5f, 3), new(-0.8f, 0.8f)]);
            }
        }
        return cells.Count > 0 ? y + RowHeight : y;
    }

    public static SkillTip Tip(AppServices app, RoomStripCell cell)
    {
        var kind = cell.Kind switch { RoomKind.Boss => "보스", RoomKind.Elite => "정예", _ => "일반 전투" };
        var state = cell.Current ? "현재 위치" : cell.Past ? "지나온 방" : "앞으로 갈 방";
        return cell.Past && cell.RewardId is { } id && app.Defs.Rewards.TryGet(id, out var reward)
            ? new SkillTip($"{cell.Number}번 방 · {kind}", state, reward.Desc is { Length: > 0 } desc ? [reward.Name, desc] : [reward.Name], [])
            : new SkillTip($"{cell.Number}번 방 · {kind}", state, [cell.Current ? "진행 중" : cell.Past ? "지나옴" : "아직 도착 전"], []);
    }

    internal static Mark RewardMark(RewardDef reward) => reward.Kind switch
    {
        RewardKind.WeaponBundle => Mark.Chest,
        RewardKind.HealNextRoom => Mark.Potion,
        RewardKind.Merchant => Mark.Merchant,
        RewardKind.Shrine when reward.Shrine is { PickWeapon: > 0 } => Mark.Book,
        RewardKind.Shrine => Mark.Shrine,
        RewardKind.MetaShards => Mark.Shards,
        _ => reward.Id == "reward_elixir" ? Mark.Elixir : Mark.Book,
    };

    private static void Icon(UiCanvas c, Vector2 at, Mark mark, Rgb color, float alpha)
    {
        switch (mark)
        {
            case Mark.Swords:
                Sword(false);
                Sword(true);
                break;
            case Mark.Skull:
            case Mark.Crown:
                c.Disc(at + new Vector2(0, -1), 5.2f, color, alpha);
                Fill(-3, 2, 3, 6);
                c.Disc(at + new Vector2(-2, -1), 1.3f, Ink);
                c.Disc(at + new Vector2(2, -1), 1.3f, Ink);
                c.Fill(new RectF(at.X - 0.5f, at.Y + 1, at.X + 0.5f, at.Y + 3), Ink);
                for (var x = -2f; x <= 2f; x += 2f) c.Fill(new RectF(at.X + x, at.Y + 4, at.X + x + 0.5f, at.Y + 6), Ink);
                if (mark == Mark.Crown)
                    Shape(c, at, color, alpha, [new(-7, -8), new(-3, -6), new(0, -9), new(3, -6), new(7, -8), new(5, -3), new(-5, -3)]);
                break;
            case Mark.Book:
                Shape(c, at, color, alpha, [new(-7, -5), new(-2, -6), new(0, -4), new(2, -6), new(7, -5), new(7, 6), new(2, 5), new(0, 7), new(-2, 5), new(-7, 6)]);
                c.Fill(new RectF(at.X - 0.5f, at.Y - 3, at.X + 0.5f, at.Y + 6), Ink);
                break;
            case Mark.Potion:
            case Mark.Elixir:
                c.Disc(at + new Vector2(0, 2), 5f, color, alpha);
                Fill(-2, -5, 2, 0);
                Fill(-3, -7, 3, -5);
                c.Fill(new RectF(at.X - 3, at.Y + 1, at.X + 3, at.Y + 2), Ink, 0.65f);
                if (mark == Mark.Elixir)
                {
                    Fill(5, -5, 8, -4);
                    Fill(6, -6, 7, -3);
                }
                break;
            case Mark.Chest:
                Fill(-7, -3, 7, 6);
                Shape(c, at, color, alpha, [new(-7, -4), new(-4, -7), new(4, -7), new(7, -4)]);
                c.Fill(new RectF(at.X - 7, at.Y - 1, at.X + 7, at.Y), Ink);
                c.Fill(new RectF(at.X - 1, at.Y - 2, at.X + 1, at.Y + 2), Brass, alpha);
                break;
            case Mark.Merchant:
                Shape(c, at, color, alpha, [new(-3, -3), new(-5, -7), new(5, -7), new(3, -3), new(7, 2), new(6, 7), new(-6, 7), new(-7, 2)]);
                c.Fill(new RectF(at.X - 4, at.Y - 3, at.X + 4, at.Y - 2), Ink);
                c.Disc(at + new Vector2(0, 3), 2f, Ink);
                break;
            case Mark.Shrine:
                Shape(c, at, color, alpha, [new(-7, -3), new(0, -8), new(7, -3)]);
                Fill(-5, -2, -3, 5);
                Fill(3, -2, 5, 5);
                Fill(-7, 6, 7, 8);
                c.Disc(at + new Vector2(0, 1), 1.5f, color, alpha);
                break;
            case Mark.Shards:
                Shape(c, at, color, alpha, [new(0, -8), new(5, -3), new(2, 7), new(-2, 7), new(-5, -3)]);
                c.Fill(new RectF(at.X, at.Y - 5, at.X + 0.7f, at.Y + 5), Ink, 0.6f);
                break;
        }

        void Fill(float x0, float y0, float x1, float y1) => c.Fill(new RectF(at.X + x0, at.Y + y0, at.X + x1, at.Y + y1), color, alpha);
        void Sword(bool flip)
        {
            Span<Vector2> blade = [new(-6, 5), new(-4, 3), new(-5, 2), new(-4, 1), new(-3, 2), new(4, -5), new(7, -7), new(5, -4), new(-2, 3), new(-1, 4), new(-2, 5), new(-3, 4), new(-5, 6)];
            if (flip) for (var i = 0; i < blade.Length; i++) blade[i].X = -blade[i].X;
            Shape(c, at, color, alpha, blade);
        }
    }

    // 작은 실루엣을 가상 0.5px 띠로 채워 FHD~4K에서도 같은 크기·형태로 그린다.
    private static void Shape(UiCanvas c, Vector2 at, Rgb color, float alpha, ReadOnlySpan<Vector2> points)
    {
        Span<float> cuts = stackalloc float[16];
        for (var y = -10f; y < 10f; y += 0.5f)
        {
            var count = 0;
            var scan = y + 0.25f;
            for (var i = 0; i < points.Length; i++)
            {
                var a = points[i];
                var b = points[(i + 1) % points.Length];
                if ((a.Y <= scan && b.Y > scan) || (b.Y <= scan && a.Y > scan))
                    cuts[count++] = a.X + (scan - a.Y) * (b.X - a.X) / (b.Y - a.Y);
            }
            cuts[..count].Sort();
            for (var i = 0; i + 1 < count; i += 2)
                c.Fill(new RectF(at.X + cuts[i], at.Y + y, at.X + cuts[i + 1], at.Y + y + 0.5f), color, alpha);
        }
    }
}
