using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>왕의 묘실 연출. 방 시계와 전환 신호의 틱을 기준으로 일시 정지와 방 전환을 따른다.</summary>
/// <param name="PhaseAge">마지막 전환에서 지난 시간.</param>
/// <param name="Time">첫 전환에서 지난 시간. 촉수와 뿌리의 시계다.</param>
/// <param name="Depth">마지막 페이즈의 침식(0~1).</param>
/// <param name="Jolt">전환이나 지진으로 땅이 마지막으로 흔들린 뒤 지난 시간. 뿌리가 움찔한다.</param>
internal readonly record struct RoyalHall(float Age, float SealRed, Vector2 Throne, float Backlight,
    float PhaseAge, float Time, float Growth, float Depth, Vector2 Origin, float Jolt)
{
    public static RoyalHall? Prepare(WorldFrame f, IsoMath iso, float alpha, FxSystem fx, float quake, float? torn)
    {
        if (f.World.Room is not { Plan.Kind: RoomKind.Boss, Plan.Def.Boss.Id: "skeleton_king", Plan.Map.Id: "cathedral_arena" } room)
            return null;

        var age = (room.ClockTicks + alpha) * World.Dt;
        var red = 0f;
        var last = fx.RoyalPhase is { } latest && latest.Tick != fx.RoyalSince;
        if (room.ClearTick >= 0)
            red = 1f - Smooth((f.StageTick - room.ClearTick + alpha) * World.Dt / 1.6f);
        else
            foreach (var e in f.World.Enemies.Items)
            {
                if (e.Def.Id != "skeleton_king" || e.MaxHp <= 0) continue;
                red = Math.Clamp(1f - e.Hp / e.MaxHp, 0f, 1f);
                last |= ArkenKing.Look(e).Form == 2;
                break;
            }

        // export_room.py의 royal_hall에서 왕좌는 북동쪽 아치 중앙에 있다.
        var mid = (iso.N - 1) * 0.5f;
        var throne = iso.ToWorld(new(mid, 0f));
        var elapsed = fx.RoyalPhase is { } cue ? (f.StageTick + alpha - cue.Tick) * World.Dt : -1f;
        var fade = room.ClearTick < 0 ? 1f : red;
        var time = elapsed < 0f ? -1f : (f.StageTick + alpha - fx.RoyalSince) * World.Dt;
        var growth = Smooth(time / 1.1f) * fade;
        var depth = last && elapsed >= 0f ? Smooth((torn ?? elapsed) / 1.4f) * fade : 0f;
        if (growth > 0f)
        {
            // 문장은 금빛으로 남긴다. 눈구멍 속에서만 살빛이 박동에 맞춰 비친다. 밝은 빨강은 공격의 색이다.
            float beat = RoyalRoots.Beat(time);
            f.ShortLights.Add(new PointLight(iso.ToWorld(new(mid, mid)), 118f, new Rgb(214, 122, 96), growth * (.10f + .16f * beat), 30f));
        }
        var light = Smooth((age - 2.15f) / 0.8f) * (0.94f + 0.06f * MathF.Sin(age * 2.4f));
        if (light > 0f && f.View.Inflate(230).Contains(throne))
        {
            f.ShortLights.Add(new PointLight(iso.ToWorld(new(mid, -0.12f)), 186f, new Rgb(115, 189, 255), light * 2.1f * (1f-growth), 119f));
            if (growth > 0f)
                f.ShortLights.Add(new PointLight(iso.ToWorld(new(mid, 1.25f)), 148f, new Rgb(238, 62, 45), growth * 1.17f, 97f));
            if (f.Fog) light *= FogMath.PosAlpha(f.World.Visibility, iso.ToWorld(new(mid, 1.5f)), f.StageTick, f.HeroDraw);
        }
        else light = 0f;
        return new RoyalHall(age, red, throne, light, elapsed, time, growth, depth, fx.PhaseCenter, quake >= 0f && (elapsed < 0f || quake < elapsed) ? quake : elapsed);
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

    // 전환 시점에 고정한 사슬. 위쪽은 튕겨 올라가고 아래쪽은 자유 낙하해 바닥에 감긴다.
    public void DrawCollapse(SpriteBatch batch, Texture2D link, WorldFrame f, IsoMath iso, MeteorArt? stones)
    {
        var center = new XnaVector2(link.Width, link.Height) * .5f;
        for (int i = 0; i < 4; i++)
        {
            float side = i % 2 == 0 ? -1 : 1;
            var foot = Origin + new Vector2(side * (126 + 48 * i), -31 + 34 * i);
            if (!f.View.Inflate(200).Contains(foot)) continue;
            float t = PhaseAge - i * .09f;
            if (t <= 0) continue;
            float fade = Smooth(t * 9) * (1 - Smooth((PhaseAge - 1.06f) / .48f));
            float fall = MathF.Max(0, t - .18f);
            // 끊어진 고정쇠 주변에서 돌이 두 조각씩 떨어진다. 큰 조각은 한 번 튀고 구르다 멈춘다.
            if (stones is not null)
            {
                for (int k = 0; k < 2; k++)
                {
                    float age = t - .08f - .12f * k;
                    if (age <= 0) continue;
                    float land = MathF.Max(0, age - .62f);
                    float radius = 10 - 4 * k + 2 * MathF.Sin(i * 5 + k);
                    float jump = MathF.Min(1, land / .21f);
                    float height = 210 * MathF.Max(0, 1 - age * age / (.62f * .62f)) + 15 * jump * (1 - jump) * 4;
                    float roll = MathF.Min(age, .62f) + .24f * (1 - MathF.Exp(-land * 6));
                    var ground = foot + new Vector2(side * (k == 0 ? -52 : 43), 23 * MathF.Cos(3 * i + k)) * roll;
                    if (iso.IsInsideMap(ground))
                        stones.AddEarth(ground, height + radius * .52f, radius, i + side * roll * (6 + k),
                            fade * Smooth(age * 11), (uint)(3223 + 2 * i + k));
                }
            }
            var previous = Vector2.Zero;
            for (int j = 0; j < 28; j++)
            {
                bool upper = j >= 10;
                float h = 119 + 9 * j + (upper ? 287 * fall : -568 * fall * fall);
                float sway = side * (fall * (upper ? -84 : 33 + j * 1.8f) + 8 * MathF.Sin(.19f * j + i + 5 * t));
                var p = foot + new Vector2(sway, -h);
                if (h < 0) p = foot + new Vector2(side * (22 + 5 * j + 5 * MathF.Sin(j)), -3 + 4 * MathF.Sin(2.4f * j));
                float angle = j is 0 or 10 ? 0 : MathF.Atan2(p.Y - previous.Y, p.X - previous.X) + MathF.PI * .5f;
                previous = p;
                if (p.Y < f.View.Y0 - 16) continue;
                batch.Draw(link, p.ToXna(), null, new Color(255, 222, 181) * fade, angle, center,
                    new XnaVector2(j % 2 == 0 ? 1.7f : .84f, 1.54f), SpriteEffects.None, foot.Y / 4096f);
            }
        }
    }

    public void DrawBacklight(SpriteBatch batch, Matrix toTarget, Texture2D glow, Effect depthFx, DepthStencilState depthRead)
    {
        if (Backlight <= 0f) return;
        // 등받이보다 뒤쪽에 빛을 세워 왕관과 아치가 빛을 가리게 한다.
        var depth = (Throne.Y - 5f) / 4096f;
        var center = new XnaVector2(Throne.X + 4f, Throne.Y - 98f);
        var origin = new XnaVector2(glow.Width, glow.Height) * 0.5f;
        batch.Begin(SpriteSortMode.Deferred, BlendState.Additive, SamplerState.LinearClamp, depthRead, RasterizerState.CullNone, depthFx, toTarget);
        var tint = Color.Lerp(new Color(.39f,.72f,.96f), new Color(1f,.13f,.06f), Growth);
        // 침식 후에는 왕좌 앞의 점광원이 촉수를 비춘다. 등받이의 역광이 살결 위로 새지 않게 걷는다.
        batch.Draw(glow, center, null, tint * (Backlight * (1f - Growth)),
            0f, origin, new XnaVector2(118f / glow.Width, 142f / glow.Height), SpriteEffects.None, depth);
        batch.End();
    }
}
