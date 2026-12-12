using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>왕의 묘실 연출. 방 시계와 현재 체력만 읽어 일시 정지나 방 전환 때 별도 타이머가 남지 않는다.</summary>
internal readonly record struct RoyalHall(float Age, float SealRed, Vector2 Throne, float Backlight)
{
    public static RoyalHall? Prepare(WorldFrame f, IsoMath iso, float alpha)
    {
        if (f.World.Room is not { Plan.Kind: RoomKind.Boss, Plan.Def.Boss.Id: "skeleton_king", Plan.Map.Id: "cathedral_arena" } room)
            return null;

        var age = (room.ClockTicks + alpha) * World.Dt;
        var red = 0f;
        if (room.ClearTick >= 0)
            red = 1f - Smooth((f.StageTick - room.ClearTick + alpha) * World.Dt / 1.6f);
        else
            foreach (var e in f.World.Enemies.Items)
            {
                if (e.Def.Id != "skeleton_king" || e.MaxHp <= 0) continue;
                red = Math.Clamp(1f - e.Hp / e.MaxHp, 0f, 1f);
                break;
            }

        // export_room.py의 royal_hall에서 왕좌는 북동쪽 아치 중앙에 있다.
        var mid = (iso.N - 1) * 0.5f;
        var throne = iso.ToWorld(new(mid, 0f));
        var light = Smooth((age - 2.15f) / 0.8f) * (0.94f + 0.06f * MathF.Sin(age * 2.4f));
        if (light > 0f && f.View.Inflate(230).Contains(throne))
        {
            f.ShortLights.Add(new PointLight(iso.ToWorld(new(mid, -0.12f)), 186f, new Rgb(115, 189, 255), light * 2.1f, 119f));
            if (f.Fog) light *= FogMath.PosAlpha(f.World.Visibility, iso.ToWorld(new(mid, 1.5f)), f.StageTick, f.HeroDraw);
        }
        else light = 0f;
        return new RoyalHall(age, red, throne, light);
    }

    // royal_hall의 화로 끝은 앞문 2.41칸, 중앙 2.19칸이다. 벽 횃불은 1.95칸 아래에 있다.
    public static bool IsBrazier(XnaVector3 tip) => tip.Z >= 2f;

    public float Flame(XnaVector3 tip)
    {
        if (!IsBrazier(tip)) return 1f;
        // 남서 입구 → 남동문 → 중앙 문장 양옆. 각 쌍은 화면 왼쪽부터 켠다.
        var order = tip switch
        {
            { Z: < 2.3f } => tip.X < tip.Y ? 4 : 5,
            { Y: > 37f } => tip.X < 19.5f ? 0 : 1,
            _ => tip.Y > 19.5f ? 2 : 3
        };
        var t = (Age - 0.55f - order * 0.34f) / 0.24f;
        return Smooth(t) * (1f + 0.46f * (1f - Smooth(t - 1f)));
    }

    private static float Smooth(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    public void DrawBacklight(SpriteBatch batch, Matrix toTarget, Texture2D glow, Effect depthFx, DepthStencilState depthRead)
    {
        if (Backlight <= 0f) return;
        // 등받이보다 뒤쪽에 빛을 세워 왕관과 아치가 빛을 가리게 한다.
        var depth = (Throne.Y - 5f) / 4096f;
        var center = new XnaVector2(Throne.X + 4f, Throne.Y - 98f);
        var origin = new XnaVector2(glow.Width, glow.Height) * 0.5f;
        batch.Begin(SpriteSortMode.Deferred, BlendState.Additive, SamplerState.LinearClamp, depthRead, RasterizerState.CullNone, depthFx, toTarget);
        batch.Draw(glow, center, null, new Color(0.39f * Backlight, 0.72f * Backlight, 0.96f * Backlight, 1f),
            0f, origin, new XnaVector2(118f / glow.Width, 142f / glow.Height), SpriteEffects.None, depth);
        batch.End();
    }
}
