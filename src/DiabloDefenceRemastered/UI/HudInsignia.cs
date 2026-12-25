using DiabloDefenceRemastered.Loading;
using DiabloDefenceRemastered.Rendering;
using Microsoft.Xna.Framework.Graphics;

namespace DiabloDefenceRemastered.UI;

/// <summary>tools/UI/hud-insignia.svg의 8열 배치. 장비·방 진행·보상 순서.</summary>
internal enum Insignia
{
    Empty, Normal, Magic, Helm, Armor, Shield, Staff, Ring,
    Future, Past, Current, Link, Check, Swords, Skull, Crown,
    Book, Elixir, Chest, Potion, Merchant, Shrine, Shards,
}

internal static class HudInsignia
{
    public static Texture2D? Sheet(AppServices app) =>
        app.Art is ArtServices art ? art.Store.Load("own/ui/hud-insignia.png") : null;

    /// <summary>책 메달의 펼친 책 원화.</summary>
    public const string BookFile = "own/ui/spell-tome.png";

    public static void Draw(UiCanvas c, Texture2D sheet, Insignia icon, Vector2 center, float size, Rgb tint, AppServices? app = null, float alpha = 1f)
    {
        // 작은 화면에서 메달 테나 체크가 뭉개지지 않게 실제 표시 크기와 가까운 원화를 쓴다.
        var pixels = size * c.Scale;
        var cell = pixels < 34f ? 24 : pixels < 68f ? 48 : 96;
        var x = (cell == 24 ? 384 : 0) + (int)icon % 8 * cell;
        var y = (cell == 96 ? 0 : 288) + (int)icon / 8 * cell;
        // 펼친 책은 따로 그린 원화를 쓴다. 메달 크기에 맞춘 96·48·24px 순서다.
        if (icon == Insignia.Book && app?.Art is ArtServices art && art.Store.Load(BookFile) is { } tome)
        {
            sheet = tome;
            x = cell switch { 96 => 0, 48 => 96, _ => 144 };
            y = 0;
        }
        var h = size * 0.5f;
        c.Texture(sheet, new RectI(x, y, x + cell, y + cell),
            new RectF(center.X - h, center.Y - h, center.X + h, center.Y + h), tint, alpha);
    }

    public static void Equipment(UiCanvas c, AppServices app, EquipSlot slot, EquipItem? item, RectF box)
    {
        var sheet = Sheet(app);
        var color = item?.Magic == true ? ShopWindow.MagicText : Theme.Text;
        if (sheet is null)
        {
            UiRelief.Slot(c, box, false, 1f);
            if (item is null) ItemArt.Silhouette(c, ItemArt.KindOf(slot), box.Inflate(-2), Theme.TextDim, 0.6f);
            if (item?.Magic == true) Ui.Outline(c, box, color);
        }
        else if (item is null)
        {
            var mark = slot switch
            {
                EquipSlot.Head => Insignia.Helm,
                EquipSlot.Body => Insignia.Armor,
                EquipSlot.Shield => Insignia.Shield,
                EquipSlot.Staff => Insignia.Staff,
                _ => Insignia.Ring,
            };
            Draw(c, sheet, Insignia.Empty, box.Center, box.Width, new Rgb(164, 157, 146));
            Draw(c, sheet, mark, box.Center, box.Width * 0.68f, new Rgb(137, 126, 102));
        }
        else Draw(c, sheet, item.Magic ? Insignia.Magic : Insignia.Normal, box.Center, box.Width, Rgb.White);

        if (item is not null) ItemArt.Item(c, app, item, box.Inflate(-box.Width * 0.13f), 1f, color);
    }
}
