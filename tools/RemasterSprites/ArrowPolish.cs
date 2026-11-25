using DiabloAssetImporter.Imaging;

// 왼쪽을 향한 단일 생성본을 원본 화살의 방향·잘린 칸에 맞춘다. 방향마다 다시 생성해 생기는 모양 차이를 피한다.
internal static class ArrowPolish
{
    public static RgbaImage Frame(RgbaImage original, RgbaImage template)
    {
        var bounds = template.AlphaBounds() ?? throw new InvalidDataException("화살 생성본이 비었다");
        if (bounds.W < bounds.H * 15) throw new InvalidDataException("화살 생성본은 왼쪽을 향한 가느다란 가로 화살이어야 한다");
        double mx = 0, my = 0, count = 0, hx = 0, hy = 0, heads = 0;
        for (var y = 0; y < original.Height; y++)
            for (var x = 0; x < original.Width; x++)
            {
                var p = (y * original.Width + x) * 4;
                if (original.Pixels[p + 3] == 0) continue;
                mx += x; my += y; count++;
                // 원본의 밝은 무채색 화살촉으로 앞뒤를 구분한다.
                if (original.Pixels[p] >= 140 && Math.Abs(original.Pixels[p] - original.Pixels[p + 2]) < 16)
                { hx += x; hy += y; heads++; }
            }
        if (count == 0 || heads == 0) throw new InvalidDataException("원본 화살촉을 찾지 못했다");
        mx /= count; my /= count; hx /= heads; hy /= heads;
        double xx = 0, xy = 0, yy = 0;
        for (var y = 0; y < original.Height; y++)
            for (var x = 0; x < original.Width; x++)
                if (original.A(x, y) != 0) { xx += (x - mx) * (x - mx); xy += (x - mx) * (y - my); yy += (y - my) * (y - my); }
        var angle = Math.Atan2(2 * xy, xx - yy) / 2;
        double ux = Math.Cos(angle), uy = Math.Sin(angle);
        if ((hx - mx) * ux + (hy - my) * uy > 0) { ux = -ux; uy = -uy; }
        double vx = -uy, vy = ux;
        var image = new RgbaImage(original.Width * 4, original.Height * 4);
        var thickness = Math.Min(12, Math.Min(image.Width, image.Height) * 0.65);
        var length = Math.Min(Math.Abs(ux) < 0.0001 ? double.MaxValue : (image.Width - 1 - Math.Abs(vx) * thickness) / Math.Abs(ux),
            Math.Abs(uy) < 0.0001 ? double.MaxValue : (image.Height - 1 - Math.Abs(vy) * thickness) / Math.Abs(uy));
        if (length <= 0) throw new InvalidDataException("화살 보정 칸이 너무 작다");
        for (var y = 0; y < image.Height; y++)
            for (var x = 0; x < image.Width; x++)
            {
                double dx = x + 0.5 - image.Width / 2.0, dy = y + 0.5 - image.Height / 2.0;
                double s = (dx * ux + dy * uy) / length + 0.5, t = (dx * vx + dy * vy) / thickness + 0.5;
                if (s < 0 || s > 1 || t < 0 || t > 1) continue;
                // 작은 게임 크기에서도 축이 사라지지 않게 가운데 폭을 확보하고, 깃·촉은 기존 칸 안에 둔다.
                t = 0.5 + Math.CopySign(Math.Pow(Math.Abs(t * 2 - 1), 2.6) * 0.5, t - 0.5);
                double sx = bounds.X + s * (bounds.W - 1), sy = bounds.Y + t * (bounds.H - 1);
                int x0 = (int)Math.Floor(sx), y0 = (int)Math.Floor(sy);
                double fx = sx - x0, fy = sy - y0;
                double alpha = 0; var colors = new double[3];
                for (var j = 0; j < 2; j++)
                    for (var i = 0; i < 2; i++)
                    {
                        var p = (Math.Min(y0 + j, template.Height - 1) * template.Width + Math.Min(x0 + i, template.Width - 1)) * 4;
                        var weight = (i == 0 ? 1 - fx : fx) * (j == 0 ? 1 - fy : fy);
                        var a = Math.Clamp((template.Pixels[p + 3] - 24) / 231.0, 0, 1);
                        alpha += a * weight;
                        for (var c = 0; c < 3; c++) colors[c] += template.Pixels[p + c] * a * weight;
                    }
                if (alpha < 0.005) continue;
                image.Set(x, y, (byte)Math.Clamp(Math.Round(colors[0] / alpha), 0, 255), (byte)Math.Clamp(Math.Round(colors[1] / alpha), 0, 255),
                    (byte)Math.Clamp(Math.Round(colors[2] / alpha), 0, 255), (byte)Math.Clamp(Math.Round(alpha * 255), 0, 255));
            }
        return image;
    }
}
