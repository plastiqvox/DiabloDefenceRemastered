using DiabloDefenceRemastered.Core.Art;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;

namespace DiabloDefenceRemastered.Rendering;

// 아르켄의 촉수 약점. 살에 붙은 눈확은 고정하고 그 안에서만 시선과 동공이 움직인다.
internal sealed class RoyalEye(GraphicsDevice device) : IDisposable
{
    private readonly Texture2D _eye = Bake(device, SocketSkin);
    private readonly Texture2D _iris = Bake(device, Iris);
    private readonly Texture2D _scar = Bake(device, Scar);

    // special 4번째 원화의 발 (128,232) 기준. 등 쪽으로 돌면 종양이 반대편에 보인다.
    internal static Vector2 Socket(Vector2 facing)
    {
        ReadOnlySpan<Vector2> offsets =
            [new(21,-104), new(21,-103), new(11,-100), new(12,-104),
             new(-12,-104), new(-12,-104), new(-11,-100), new(-21,-103)];
        return offsets[FacingMath.ToColumn(facing, 8)];
    }

    public void Draw(SpriteBatch batch, WorldFrame frame, Enemy king, Vector2 foot, float alpha, float depth, Texture2D light)
    {
        float scale = king.Def.Scale;
        var offset = Socket(king.Facing);
        float side = MathF.Sign(offset.X);
        if (king.Anim.Clip == ClipKind.Special && king.CurrentSprites.Clips.Get(ClipKind.Special) is { } clip)
        {
            int pose = king.Anim.Frame(clip.FrameTime ?? king.CurrentSprites.FrameTime, clip.Sprite.Def.Frames);
            // 팔을 올릴 때 옷자락과 왕홀은 크게 움직여도 어깨는 두 픽셀 안에서 움직인다.
            offset.Y += pose switch { 0 => 1, 1 => 2, 2 => 1, _ => 0 };
        }
        var socket = foot + offset * scale;
        float angle = -.28f * side;
        void DrawPart(Texture2D tex, Vector2 center, float w, float h, float turn, Color color)
        {
            batch.Draw(tex, center.ToXna(), null, color * alpha, turn, new XnaVector2(tex.Width, tex.Height) * .5f,
                new XnaVector2(w * scale / tex.Width, h * scale / tex.Height), SpriteEffects.None, depth);
        }

        if (king.TendrilBroken)
        {
            float age = (frame.World.Tick - king.SeverTick) * World.Dt;
            float close = Math.Clamp(age / .24f, 0, 1);
            DrawPart(_scar, socket, 33 - close * 9, 30 - close * 11, angle, Color.White);
            return;
        }

        float time = (frame.World.Tick - king.Action.BeginTick) * World.Dt;
        float pulse = .5f + .5f * MathF.Cos(time * 9);
        float opened = Math.Clamp(time / .10f, 0, 1);
        var look = frame.HeroDraw - foot;
        look /= MathF.Max(48, look.Length());
        var gaze = socket + look * new Vector2(1.7f, 1.05f) * scale;
        DrawPart(light, socket, 40, 34, angle, new Color(185, 36, 31) * (.19f + .09f * pulse));
        DrawPart(_eye, socket, 32, 30, angle, Color.White);
        DrawPart(_iris, gaze, 10.3f + pulse * .55f, 11.4f, angle * .35f, Color.White);
        DrawPart(light, socket + new Vector2(-1.6f, -2.2f) * scale, 4.3f, 3.1f, -.5f, Color.White);
        if (opened < 1) DrawPart(_scar, socket, 32, 30, angle, Color.White * (1 - opened));
        frame.ShortLights.Add(new PointLight(foot + Vector2.UnitX * offset.X * scale, 48 * scale,
            new Rgb(237, 62, 49), alpha * (.18f + .10f * pulse), -offset.Y * scale));
    }

    private static Texture2D Bake(GraphicsDevice device, Func<float, float, Color> sample)
    {
        const int size = 128;
        var data = new Color[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
            data[y * size + x] = sample((2 * x + 1f) / size - 1, (2 * y + 1f) / size - 1);
        return RoomMesh.WithMips(device, data, size, size);
    }

    private static float Sat(float x) => Math.Clamp(x, 0, 1);
    private static float Ridge(float x) => Sat(1 - x * x);

    private static Color SocketSkin(float x, float y) => Flesh(x, y, false);
    private static Color Scar(float x, float y) => Flesh(x, y, true);

    private static Color Flesh(float x, float y, bool torn)
    {
        float a = MathF.Atan2(y, x);
        float strand = MathF.Sin(13 * a + 3 * MathF.Sin(x * 9 + y * 7));
        float grain = .5f * strand + .5f * MathF.Sin(29 * a - 16 * x + 2 * MathF.Cos(22 * y));
        float r = MathF.Sqrt(x * x * .83f + y * y * 1.21f) + .13f * x * x + .025f * MathF.Sin(5 * a);
        float edge = r + .035f * grain + .042f * MathF.Cos(7 * a);
        float opacity = Sat((.9f - edge) * 6);
        float lip = Ridge((edge - .60f) * 10);
        float wet = Ridge((edge - .61f) * 27) * Sat(-2 * y - x + grain);
        float shade = .21f + .39f * lip + .17f * grain - .22f * y;
        var flesh = Color.Lerp(new Color(22, 3, 14), new Color(151, 54, 61), Sat(shade));
        flesh = Color.Lerp(flesh, new Color(223, 166, 147), wet * .68f);
        if (torn)
            return Color.Lerp(flesh, new Color(18, 2, 10), Sat((.51f - edge - .067f * strand) * 15)) * opacity;

        // 옅은 공막 위의 혈관은 가장자리에서 갈라지고 윗눈꺼풀 안쪽에는 그늘이 진다.
        float vein = Ridge(3 * MathF.Sin(7 * a + 1.3f * MathF.Sin(17 * r + 4 * a))) * Sat((r - .24f) * 6);
        float white = Sat(1.21f - 4.6f * r * r + y * .56f - .64f * vein);
        var cornea = Color.Lerp(new Color(65, 11, 26), new Color(210, 172, 151), white);
        return Color.Lerp(flesh, cornea, Sat((.49f - r) * 37)) * opacity;
    }

    private static Color Iris(float x, float y)
    {
        float a = MathF.Atan2(y, x), r = MathF.Sqrt(x * x + y * y);
        float radial = .21f * MathF.Sin(21 * a + 3 * r) + .14f * MathF.Sin(49 * a - r);
        var amber = Color.Lerp(new Color(82, 9, 14), new Color(245, 145, 37), Sat(1.32f - r * 1.43f + radial));
        float pupil = MathF.Abs(x) * 3.8f + y * y * 1.57f;
        float ring = Sat((.93f - r) * 7) * Sat((pupil - 1) * 6);
        return Color.Lerp(new Color(12, 3, 10), amber, ring) * Sat((1 - r) * 16);
    }

    public void Dispose()
    {
        _eye.Dispose();
        _iris.Dispose();
        _scar.Dispose();
    }
}
