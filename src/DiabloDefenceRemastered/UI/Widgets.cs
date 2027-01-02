using DiabloDefenceRemastered.Rendering;

namespace DiabloDefenceRemastered.UI;

/// <summary>메뉴 한 줄. <see cref="Enabled"/> 가 거짓이면 어둡게 그리고 고를 수 없다.</summary>
public sealed record MenuItem(string Label, bool Enabled = true)
{
    public RectF? Bounds { get; init; }
    public float? TextSize { get; init; }
}

/// <summary>
/// 마우스 올림이 포커스를 바꿔도 되나(2026-11-16 사용자 요청 "마우스 커서 때문에 키보드로 선택이 안 되는 것처럼 나옴 — 키보드 우선"):
/// 마우스가 움직인 앱 틱에만 참. 가만히 카드 위에 있는 커서가 매 틱 포커스를 되돌려 방향키가 안 먹던 것을 막는다.
/// 첫 틱은 자리만 기억한다(창이 열린 순간 커서 아래 카드로 뛰지 않게). 클릭은 이와 상관없이 커서 아래 것을 고른다.
/// </summary>
public struct MouseMotion
{
    private Vector2? _last;
    private bool _seen;

    public bool Moved(Vector2? mouse)
    {
        var moved = _seen && mouse != _last;
        _last = mouse;
        _seen = true;
        return moved;
    }
}

/// <summary>
/// 세로 메뉴 (설계서 8.2 "위젯" — 마우스 올림·방향키 선택·Enter 를 같은 "포커스" 로). 즉시 모드에 가깝다:
/// 씬이 앱 틱마다 <see cref="Update"/> 를 불러 고른 줄을 받고, 그릴 때 <see cref="Draw"/> 를 부른다.
/// 판정(포커스·고르기)은 그림과 무관해 그래픽 장치 없이 돈다.
/// </summary>
public sealed class MenuList
{
    private readonly List<MenuItem> _items = [];
    private MouseMotion _mouse;

    /// <summary>가운데 x, 첫 줄 위 y, 줄 간격(가상 좌표).</summary>
    public MenuList(float centerX, float top, float spacing = 34f, float width = 300f)
    {
        CenterX = centerX;
        Top = top;
        Spacing = spacing;
        ItemWidth = width;
    }

    public float CenterX { get; set; }
    public float Top { get; set; }
    public float Spacing { get; }
    public float ItemWidth { get; }
    public float TextSize { get; set; } = Theme.MenuText;
    public IReadOnlyList<MenuItem> Items => _items;
    public int Focus { get; private set; }

    /// <summary>줄을 바꾼다(포커스는 범위 안 + 고를 수 있는 줄로).</summary>
    public void SetItems(IEnumerable<MenuItem> items)
    {
        _items.Clear();
        _items.AddRange(items);
        Focus = Math.Clamp(Focus, 0, Math.Max(0, _items.Count - 1));
        if (_items.Count > 0 && !_items[Focus].Enabled) Move(1);
    }

    public void SetFocus(int index)
    {
        if ((uint)index < (uint)_items.Count && _items[index].Enabled) Focus = index;
    }

    /// <summary>확인 창에서 움직인 마우스가 아래 메뉴의 선택을 바꾸지 않게 한다.</summary>
    public void ResetMouse() => _mouse = default;

    /// <summary>이 줄의 자리(마우스 판정·그리기).</summary>
    public RectF ItemRect(int index)
    {
        if (_items[index].Bounds is { } box) return box;
        var y = Top + index * Spacing;
        return new RectF(CenterX - ItemWidth / 2, y, CenterX + ItemWidth / 2, y + Spacing - 4f);
    }

    /// <summary>
    /// 앱 틱 하나의 입력. 위·아래로 포커스, 마우스가 줄 위면 포커스, Enter/Space·줄 위 클릭이면 그 줄을 돌려준다(아니면 −1).
    /// <paramref name="mouse"/> = 가상 좌표의 마우스(창 밖·그림 없음이면 null). <paramref name="moved"/> = 포커스가 바뀜(메뉴 소리).
    /// </summary>
    public int Update(InputFrame input, Vector2? mouse, out bool moved)
    {
        moved = false;
        if (_items.Count == 0) return -1;
        var before = Focus;
        if (input.IsPressed(UiButtons.Up)) Move(-1);
        if (input.IsPressed(UiButtons.Down)) Move(1);

        var hovered = -1;
        var mouseMoved = _mouse.Moved(mouse);   // 키보드 우선 — 마우스가 움직였을 때만 올림으로 포커스
        if (mouse is { } m)
            for (var i = 0; i < _items.Count; i++)
            {
                var r = ItemRect(i);
                if (m.X >= r.X0 && m.X < r.X1 && m.Y >= r.Y0 && m.Y < r.Y1 && _items[i].Enabled)
                {
                    hovered = i;
                    if (mouseMoved) Focus = i;
                    break;
                }
            }

        moved = Focus != before;
        if (input.IsPressed(UiButtons.Confirm) && _items[Focus].Enabled) return Focus;
        if (input.IsPressed(UiButtons.Click) && hovered >= 0) return hovered;
        return -1;
    }

    private void Move(int step)
    {
        for (var k = 0; k < _items.Count; k++)
        {
            Focus = (Focus + step + _items.Count) % _items.Count;
            if (_items[Focus].Enabled) return;
        }
    }

    public void Draw(UiCanvas c, float alpha = 1f)
    {
        for (var i = 0; i < _items.Count; i++)
        {
            var item = _items[i];
            var r = ItemRect(i);
            var font = item.TextSize ?? TextSize;
            var color = !item.Enabled ? Theme.Grey : i == Focus ? Theme.Focus : Theme.Text;
            var y = r.Center.Y - Ui.TextCenter(c, font);
            var width = Ui.Hint(c, item.Label, 0, y, font, color, draw: false);
            if (i == Focus && item.Enabled)
                Ui.MenuFocus(c, r, width, alpha);
            Ui.Hint(c, item.Label, r.Center.X - width / 2, y, font, color, alpha);
        }
    }
}

/// <summary>여러 씬이 같이 쓰는 그리기 도우미(가상 좌표).</summary>
public static class Ui
{
    public static readonly RectF Screen = new(0, 0, Theme.Width, Theme.Height);

    /// <summary>화면 전체를 어둡게(오버레이 배경).</summary>
    public static void Dim(UiCanvas c, float alpha = Theme.DimAlpha) => c.Fill(Screen, Theme.Black, alpha);

    /// <summary>
    /// 메뉴 오버레이 바탕: 화면을 어둡게 + 내용 자리에 거의 불투명한 판(<see cref="OverlayPanelAlpha"/>). 어둡게만 하면 아래 씬의 글자(타이틀 메뉴·최고 기록,
    /// 일시정지 메뉴·빌드 목록)가 25~40% 밝기로 남아 같은 크기의 메뉴 글자와 겹쳐 읽혔다(플레이 관찰). 카드·줄마다 판이 있는 레벨업·상자 창은 쓰지 않는다.
    /// </summary>
    public static void Backdrop(UiCanvas c, RectF content, float dim = Theme.DimAlpha)
    {
        Dim(c, dim);
        Panel(c, content, OverlayPanelAlpha);
    }

    public const float OverlayPanelAlpha = 0.96f;

    /// <summary>테두리 있는 판.</summary>
    public static void Panel(UiCanvas c, RectF r, float alpha = 0.92f)
    {
        c.Fill(new RectF(r.X0 - 3, r.Y0 - 1, r.X1 + 3, r.Y1 + 5), Theme.Black, alpha * 0.62f);
        UiRelief.Panel(c, r.Inflate(2), alpha);
    }

    // 끝이 어두워지는 금속 선과 마름모 못. 좁은 시간 표시와 큰 선택창이 같은 장식을 쓴다.
    internal static void Rule(UiCanvas c, float left, float right, float y, Rgb tint, float alpha = 1f)
    {
        var w = (right - left) * 0.18f;
        c.Fill(new RectF(left, y, right, y + 1), tint, alpha * 0.35f);
        c.Fill(new RectF(left + w, y, right - w, y + 1), tint, alpha * 0.62f);
    }

    internal static void Stud(UiCanvas c, float x, float y, Rgb tint, float alpha = 1f)
    {
        for (var i = -3; i <= 3; i++)
        {
            var half = 3.5f - Math.Abs(i);
            c.Fill(new RectF(x - half, y + i, x + half, y + i + 1), tint, alpha * (i <= 0 ? 1f : 0.56f));
        }
    }

    internal static void MenuFocus(UiCanvas c, RectF row, float textWidth, float alpha = 1f)
    {
        if (c.Primitives is not { } prim) return;
        float x = row.Center.X, y = row.Center.Y;
        var offset = textWidth * .5f + 15;
        var radius = MathF.Min(offset + 43, row.Width * .5f);
        var light = prim.Light;
        c.Texture(light, new RectI(0, 0, light.Width, light.Height), new RectF(x - radius, row.Y0, x + radius, row.Y1),
            new Rgb(146, 42, 18), .53f * alpha);
        if (offset + 6 > radius) return;
        FadingLines(c, x, y, offset, radius, alpha);
        Jewel(c, x - offset, y, alpha);
        Jewel(c, x + offset, y, alpha);
    }

    internal static void Jewel(UiCanvas c, float x, float y, float alpha = 1f)
    {
        if (c.Primitives?.Diamond is not { } diamond) return;
        var source = new RectI(0, 0, diamond.Width, diamond.Height);
        c.Texture(diamond, source, new RectF(x - 5, y - 3, x + 5, y + 3), Theme.PaleGold, alpha);
        c.Texture(diamond, source, new RectF(x - 3.5f, y - 2, x + 3.5f, y + 2), new Rgb(59, 27, 15), alpha);
        c.Texture(diamond, source, new RectF(x - 1.5f, y - 1, x + 1.5f, y + 1), Theme.Focus, alpha);
    }

    // 빛의 가운데 한 줄을 반씩 써서 바깥으로 갈수록 옅어지는 황동 선을 만든다.
    internal static void FadingLines(UiCanvas c, float x, float y, float inner, float outer, float alpha = 1f)
    {
        if (c.Primitives?.Light is not { } light) return;
        const int mid = Primitives.LightSize / 2;
        y = MathF.Round(y * c.Scale) / c.Scale;
        var bottom = y + 1f / c.Scale;
        c.Texture(light, new RectI(0, mid, mid, mid + 1), new RectF(x - outer, y, x - inner, bottom), Theme.Brass, .84f * alpha);
        c.Texture(light, new RectI(mid, mid, 2 * mid, mid + 1), new RectF(x + inner, y, x + outer, bottom), Theme.Brass, .84f * alpha);
    }

    public static void CardFrame(UiCanvas c, RectF r, Rgb band, bool focused, float alpha = 1f)
    {
        Panel(c, r, .92f * alpha);
        var x = r.Center.X;
        c.Fill(new RectF(r.X0 + 10, r.Y0 + 2, r.X1 - 10, r.Y0 + 5), band, 0.70f * alpha);
        Rule(c, r.X0 + 10, r.X1 - 10, r.Y0 + 2, band, alpha);
        if (!focused) return;
        Outline(c, r.Inflate(2), Theme.Brass, alpha);
        c.Fill(new RectF(r.X0 + 4, r.Y0 + 5, r.X1 - 4, r.Y0 + 33), Theme.Brass, 0.065f * alpha);
        Rule(c, r.X0 + 2, r.X1 - 2, r.Y0 - 2, Theme.Focus, alpha);
        Stud(c, x, r.Y0 - 2, Theme.Focus, alpha);
        Stud(c, x, r.Y1 + 1, Theme.Focus, alpha);
    }

    /// <summary>한 줄 안에 맞춘다. 작은 글자 크기에서도 넘치면 끝만 줄인다.</summary>
    internal static (string Text, float Size) FitLine(UiCanvas c, string text, float width, float size)
    {
        while (size > Theme.SmallText && c.MeasureText(text, size).X > width)
            size = MathF.Max(Theme.SmallText, size - 1);
        while (text.Length > 1 && c.MeasureText(text, size).X > width) text = text[..^2] + "…";
        return (text, size);
    }

    /// <summary>가운데 맞춘 글자(<paramref name="y"/> = 글자 위).</summary>
    public static void Centered(UiCanvas c, string text, float centerX, float y, float size, Rgb color, float alpha = 1f)
    {
        var s = c.MeasureText(text, size);
        c.Text(text, new Vector2(centerX - s.X / 2, y), size, color, alpha);
    }

    // 함렛 글꼴의 위쪽 여백까지 포함해 글자의 시각적 중심을 맞춘다.
    internal static float TextCenter(UiCanvas c, float size) => c.MeasureText("가", size).Y * .5f + size * .125f;

    internal static void KeyLabel(UiCanvas c, string key, Vector2 center, float size, float alpha = 1f, Rgb? tint = null)
    {
        var pos = center - c.MeasureText(key, size) * .5f - Vector2.UnitY * (size * .125f);
        c.Text(key, pos + Vector2.UnitY, size, Theme.Black, .95f * alpha);
        c.Text(key, pos, size, tint ?? Theme.PaleGold, alpha);
    }

    /// <summary>
    /// <c>[키]</c>는 금색으로, 동작 뒤 공백 세 칸 이상은 가는 구분선으로 그린다.
    /// <paramref name="x"/> = 왼쪽 끝, <paramref name="y"/> = 글자 위. 그린 너비를 돌려준다.
    /// </summary>
    public static float Hint(UiCanvas c, string text, float x, float y, float size, Rgb color, float alpha = 1f, bool draw = true)
    {
        if (!text.Contains('['))
        {
            if (draw) c.Text(text, new Vector2(x, y), size, color, alpha);
            return c.MeasureText(text, size).X;
        }
        var centerY = y + TextCenter(c, size);
        var start = x;
        var i = 0;
        while (i < text.Length)
        {
            var open = text.IndexOf('[', i);
            var close = open >= 0 ? text.IndexOf(']', open + 1) : -1;
            var plainEnd = close > open + 1 ? open : text.Length;
            if (plainEnd > i)
            {
                var raw = text.AsSpan(i, plainEnd - i);
                var plain = raw.Trim();
                if (plain.IsEmpty) x += size * .24f; // [↑] [↓]
                else
                {
                    if (i > 0) x += size * .46f;
                    var label = plain.ToString();
                    if (draw)
                    {
                        c.Text(label, new Vector2(x, y + 1), size, Theme.Black, .8f * alpha);
                        c.Text(label, new Vector2(x, y), size, color, alpha);
                    }
                    x += c.MeasureText(label, size).X;
                    if (plainEnd < text.Length && raw.EndsWith("   ", StringComparison.Ordinal))
                    {
                        x += size;
                        if (draw)
                        {
                            var left = MathF.Round(x * c.Scale) / c.Scale;
                            c.Fill(new RectF(left, centerY - size * .38f, left + 1f / c.Scale, centerY + size * .38f), Theme.Brass, .55f * alpha);
                        }
                        x += size;
                    }
                    else if (plainEnd < text.Length) x += size * .46f;
                }
            }
            if (plainEnd == text.Length) break;
            var key = text[(open + 1)..close];
            var font = key[0] is '↑' or '↓' or '←' or '→' ? size * 1.23f : size;
            var w = c.MeasureText(key, font).X;
            if (draw) KeyLabel(c, key, new Vector2(x + w * .5f, centerY), font, alpha, color == Theme.Grey ? color : Theme.PaleGold);
            x += w;
            i = close + 1;
        }
        return x - start;
    }

    /// <summary>가운데 맞춘 키 안내 글(<see cref="Hint"/>).</summary>
    public static void HintCentered(UiCanvas c, string text, float centerX, float y, float size, Rgb color, float alpha = 1f)
    {
        var w = Hint(c, text, 0f, y, size, color, alpha, draw: false);
        Hint(c, text, centerX - w / 2, y, size, color, alpha);
    }

    /// <summary>
    /// 글을 <paramref name="width"/> 안에 들게 줄을 나눈다(띄어쓰기 단위, 한 낱말이 넘치면 글자 단위). 카드 설명 줄처럼 길이가 정해지지 않은 글에.
    /// </summary>
    public static List<string> Wrap(UiCanvas c, string text, float size, float width)
    {
        var lines = new List<string>(2);
        var line = "";
        foreach (var word in text.Split(' '))
        {
            var next = line.Length == 0 ? word : line + " " + word;
            if (c.MeasureText(next, size).X <= width) { line = next; continue; }
            if (line.Length > 0) lines.Add(line);
            line = word;
            while (line.Length > 1 && c.MeasureText(line, size).X > width)
            {
                var cut = line.Length - 1;
                while (cut > 1 && c.MeasureText(line[..cut], size).X > width) cut--;
                lines.Add(line[..cut]);
                line = line[cut..];
            }
        }
        if (line.Length > 0) lines.Add(line);
        return lines;
    }

    /// <summary>오른쪽 맞춘 글자.</summary>
    public static void Right(UiCanvas c, string text, float rightX, float y, float size, Rgb color, float alpha = 1f)
    {
        var s = c.MeasureText(text, size);
        c.Text(text, new Vector2(rightX - s.X, y), size, color, alpha);
    }

    /// <summary>막대(배경 + 비율만큼 채움).</summary>
    public static void Bar(UiCanvas c, RectF r, float ratio, Rgb fill, Rgb back, float alpha = 1f)
    {
        c.Fill(r, back, alpha);
        var t = Math.Clamp(ratio, 0f, 1f);
        if (t > 0f) c.Fill(new RectF(r.X0, r.Y0, r.X0 + r.Width * t, r.Y1), fill, alpha);
    }

    /// <summary>
    /// 아이콘(<see cref="IconDef"/>, 6.8) 한 칸. 그림 정의가 없거나 그림 서비스가 없으면 칸만 그린다.
    /// 그림 정의의 프레임 하나를 <paramref name="box"/> 에 맞춰 그린다 — 겹침(<c>layers</c>)·회전은 WP5 아이콘 그리기가 생기면 그쪽으로 옮긴다.
    /// </summary>
    public static void Icon(UiCanvas c, GameDefs defs, IconDef? icon, RectF box, float alpha = 1f)
    {
        if (icon is null) return;
        var sprite = icon.Sprite.IsBound ? icon.Sprite.Def : defs.Sprites.TryGet(icon.Sprite.Id, out var s) ? s : null;
        if (sprite is null) return;
        var frame = Math.Max(1, icon.Frame ?? 1) - 1;
        var dir = Math.Max(0, icon.Dir ?? 0);
        var fw = sprite.Frame.X > 0 ? sprite.Frame.X : sprite.Sheet.X;
        var fh = sprite.Frame.Y > 0 ? sprite.Frame.Y : sprite.Sheet.Y;
        var src = new RectI(frame * fw, dir * fh, frame * fw + fw, dir * fh + fh);
        c.SpriteCell(sprite.Id, src, box, icon.Tint ?? Rgb.White, alpha);
        if (icon.FrameBorder == "gold") Outline(c, box, Theme.Gold, alpha);
    }

    /// <summary>사각형 테(1px).</summary>
    public static void Outline(UiCanvas c, RectF r, Rgb color, float alpha = 1f, float w = 1f)
    {
        c.Fill(new RectF(r.X0, r.Y0, r.X1, r.Y0 + w), color, alpha);
        c.Fill(new RectF(r.X0, r.Y1 - w, r.X1, r.Y1), color, alpha);
        c.Fill(new RectF(r.X0, r.Y0, r.X0 + w, r.Y1), color, alpha);
        c.Fill(new RectF(r.X1 - w, r.Y0, r.X1, r.Y1), color, alpha);
    }

    /// <summary>
    /// 남은 만큼만 둘린 테: 12시부터 시계 방향으로 지워진다(칸의 쿨 덮개가 걷히는 방향과 같음). 어두운 가장자리(<paramref name="edge"/>) 안에 밝은 심, 지워지는 끝은 <paramref name="tip"/> 색으로 달아오른다.
    /// </summary>
    public static void OutlineLeft(UiCanvas c, RectF r, float left, Rgb color, Rgb edge, Rgb tip, float w)
    {
        if (left <= 0f) return;
        var h = w * 0.5f;
        var total = 2f * (r.Width + r.Height - 2f * w);
        var start = (1f - MathF.Min(left, 1f)) * total;
        Trace(c, r, h, start, total, w * 2f, color, 0.14f);   // 은은한 번짐
        Trace(c, r, h, start, total, w, edge, 1f);
        Trace(c, r, h, start, total, w * 0.5f, color, 1f);
        if (left >= 1f) return;
        const int steps = 6;
        for (var i = steps - 1; i >= 0; i--)
        {
            var k = i / (float)steps;
            Trace(c, r, h, start + i * 1.5f, MathF.Min(total, start + (i + 1) * 1.5f), w * (0.9f - 0.4f * k), tip, 1f - k);
        }
    }

    /// <summary>테 가운데를 따라 12시에서 시계 방향으로 잰 거리 <paramref name="from"/>~<paramref name="to"/> 구간을 두께 <paramref name="w"/> 로 칠한다.</summary>
    private static void Trace(UiCanvas c, RectF r, float inset, float from, float to, float w, Rgb color, float alpha)
    {
        var (x0, y0, x1, y1, mid) = (r.X0 + inset, r.Y0 + inset, r.X1 - inset, r.Y1 - inset, r.Center.X);
        ReadOnlySpan<Vector2> path = [new(mid, y0), new(x1, y0), new(x1, y1), new(x0, y1), new(x0, y0), new(mid, y0)];
        var h = w * 0.5f;
        var walked = 0f;
        for (var i = 0; i < path.Length - 1; i++)
        {
            var length = Vector2.Distance(path[i], path[i + 1]);
            var (s, e) = (MathF.Max(from - walked, 0f), MathF.Min(to - walked, length));
            walked += length;
            if (length <= 0f || s >= e) continue;
            var (a, b) = (Vector2.Lerp(path[i], path[i + 1], s / length), Vector2.Lerp(path[i], path[i + 1], e / length));
            var (min, max) = (Vector2.Min(a, b), Vector2.Max(a, b));
            c.Fill(new RectF(min.X - h, min.Y - h, max.X + h, max.Y + h), color, alpha);
        }
    }
}
