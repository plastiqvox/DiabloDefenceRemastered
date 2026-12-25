using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;

namespace DiabloDefenceRemastered.Rendering;

internal static class GraveArt
{
    public const string Impact = "grave_earth";
    public const string SkullImpact = "grave_skull";
    public const string SkullFile = "own/effects/grave_skull/skull.png";
    public static bool IsThrow(Telegraph t) => t.Blast.Effect?.Effect.Def.Procedural == SkullImpact;

    public static void DigGlow(SpriteBatch batch, Primitives prim, Enemy enemy, Vector2 origin, float alpha)
    {
        ref readonly var a = ref enemy.Action;
        float dig = (a.T - .18f) / .66f;
        if (dig <= 0f || dig >= 1f) return;
        var ground = origin + a.Dir * 34f;
        BatchX.Centered(batch, prim.Light, ground, new Vector2(54, 24), new Color(255, 102, 24) * (MathF.Sin(dig * MathF.PI) * .72f * alpha));
    }

    internal readonly record struct Skull(Vector2 Foot, float Lift, Vector2 Velocity, float Age, float Gravity, float Seed);

    // 지면 경로는 경고 원의 중심까지 직선이다. 화면 속도에는 높이 변화도 포함해 불꼬리를 기울인다.
    public static Skull Flight(Telegraph mark, float interpolation)
    {
        float t = Math.Clamp((mark.Age + interpolation * World.Dt) / mark.Duration, 0, 1);
        var dir = MathX.NormalizeOr(mark.Pos - mark.End, Vector2.UnitY);
        var start = mark.End + dir * 30f;
        var foot = Vector2.Lerp(start, mark.Pos, t);
        float height = (1f - t) * (46f + 272f * t);
        var velocity = (mark.Pos - start + Vector2.UnitY * (544f * t - 226f)) / mark.Duration;
        return new Skull(foot, height, velocity, t * mark.Duration, 544f / (mark.Duration * mark.Duration),
            StableHash.ToUnit(StableHash.Of(mark.Owner.Key, 37u)));
    }

    public static void DrawSkull(SpriteBatch batch, Texture2D skull, in Skull shot)
    {
        bool right = shot.Velocity.X > 0f;
        float pitch = MathF.Atan2(shot.Velocity.Y, MathF.Abs(shot.Velocity.X) + 50f) * .43f;
        var center = shot.Foot - Vector2.UnitY * shot.Lift;
        batch.Draw(skull, center.ToXna(), null, Color.White, right ? pitch : -pitch,
            new XnaVector2(skull.Width, skull.Height) * .5f, 32f / skull.Height,
            right ? SpriteEffects.FlipHorizontally : SpriteEffects.None, Math.Clamp(shot.Foot.Y / 4096f, 1e-5f, 1f));
    }

    public static void Burst(SpriteBatch batch, Primitives prim, MeteorArt? rocks, in FxEvent fx, float age)
    {
        if (age is < 0f or >= .48f) return;
        bool skull = fx.Def.Procedural == SkullImpact;
        for (uint i = 0; i < 18; i++)
        {
            uint key = StableHash.Of((uint)fx.Tick, i);
            float k = StableHash.ToUnit(key);
            float t = MathF.Min(1f, age / (.28f + k * .20f));
            float alpha = 1f - t * t;
            var dir = MathX.FromAngle(i * 2.4f + k);
            var foot = fx.Pos + dir * (fx.Radius * (.55f + k) * (1f - alpha * alpha));
            float lift = (skull ? 78f + k * 104f : 34f + k * 74f) * t * (1f - t);
            var center = foot - Vector2.UnitY * lift;
            if (skull)
            {
                if (i % 3 == 0) Bone(batch, prim, center, MathX.FromAngle(age * 23f + i), 3f + k * 2f, alpha);
                else
                {
                    var ember = Color.Lerp(new Color(255, 223, 132), new Color(226, 54, 8), t);
                    BatchX.Centered(batch, prim.Light, center, new Vector2(13f), ember * (.72f * alpha));
                    BatchX.Line(batch, prim.Pixel, center - dir * (5f * alpha), center, 1.25f, ember * alpha);
                }
                continue;
            }
            BatchX.Centered(batch, prim.Light, center, new Vector2(22f + t * 32f), new Color(163, 123, 78) * (.24f * fx.Def.Alpha * alpha));
            if (i % 4 == 0) Bone(batch, prim, center, MathX.FromAngle(age * 17f + i), 4f, alpha);
            else if (i % 2 == 0) Stone(batch, prim, rocks, foot, lift, 2f + 3f * k, age * 9f, alpha, key);
            else BatchX.Centered(batch, prim.Diamond, center, new Vector2(3f), new Color(119, 81, 50) * alpha);
        }
    }

    private static void Stone(SpriteBatch batch, Primitives prim, MeteorArt? rocks, Vector2 foot, float lift, float radius, float spin, float alpha, uint key)
    {
        if (rocks?.AddEarth(foot, lift, radius, spin, alpha, key) == true) return;
        var center = foot - Vector2.UnitY * lift;
        BatchX.Centered(batch, prim.Circle, center, new Vector2(radius * 2), new Color(81, 54, 35) * alpha);
        BatchX.Centered(batch, prim.Light, center - new Vector2(radius * .3f), new Vector2(radius * 1.5f), new Color(199, 157, 108) * (.75f * alpha));
    }

    private static void Bone(SpriteBatch batch, Primitives prim, Vector2 pos, Vector2 dir, float length, float alpha)
    {
        var ivory = new Color(219, 194, 149) * alpha;
        BatchX.Line(batch, prim.Pixel, pos - dir * length, pos + dir * length, 1.8f, ivory);
        BatchX.Centered(batch, prim.Circle, pos + dir * length, new Vector2(3.2f), ivory);
    }
}
