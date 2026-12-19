using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Rectangle = Microsoft.Xna.Framework.Rectangle;

namespace DiabloDefenceRemastered.Rendering;

// 상태를 따로 재생하지 않고 판정과 같은 행동 시계 및 발 깊이를 사용한다.
internal sealed class OssuarySkillArt
{
    public const string SacFile = "own/bosses/rotfeast_sac.png";
    private Primitives _prim = null!;
    private Texture2D? _sac, _wounds;

    public void Begin(Primitives prim, Texture2D? sac, Texture2D? wounds) =>
        (_prim, _sac, _wounds) = (prim, sac, wounds);

    public static float Veil(Enemy e, int tick) =>
        e.FadeOutTicks > 0 ? Math.Clamp((tick - e.FadeOutTick) / (float)e.FadeOutTicks, 0, 1) :
        e.HiddenUntilTick > 0 ? Math.Clamp((e.WakeTick - tick) / (float)Math.Max(1, e.WakeTick - e.HiddenUntilTick), 0, 1) : 0;

    // 쓰러지는 모션은 각 보스의 사망 클립이 맡고, 그 자세에 맞춰 남은 마력을 방출한다.
    public void Finale(SpriteBatch batch, WorldFrame f, in CorpseSpawned corpse, float time, float alpha)
    {
        var id = corpse.Enemy.Id;
        bool king = id == "skeleton_king", rot = id == "rotfeast";
        var tint = king ? new Color(222, 49, 33) : rot ? new Color(176, 165, 54) : new Color(255, 136, 38);
        var foot = corpse.Pos;
        var depth = Math.Clamp(foot.Y / 4096f, 1e-5f, 1f);
        float power = alpha * MathF.Pow(1 - time / 1.4f, 2);
        f.ShortLights.Add(new PointLight(foot, king ? 210 : 155, new Rgb(tint.R, tint.G, tint.B), power * 1.6f, 32));
        for (int i = 0; i < (king ? 45 : 28); i++)
        {
            float u = time - (i % 7) * .046f;
            if (u <= 0) continue;
            var phi = i * 2.4f;
            var extent = (24 + i % 5 * 14) * (1 - MathF.Exp(-u * 5));
            var pos = foot + MathX.FromAngle(phi + (king ? u * 3 : 0)) * new Vector2(extent, extent * .34f);
            float height = rot ? 49 + 100 * u - 240 * u * u : 17 + u * (48 + i % 7 * 12);
            if (height < 0) continue;
            pos.Y -= height;
            var tex = rot ? _prim.Circle : _prim.Diamond;
            batch.Draw(tex, pos.ToXna(), null, tint * power, phi + time,
                new XnaVector2(tex.Width, tex.Height) * .5f, new XnaVector2(3f / tex.Width, (king ? 13f : 5f) / tex.Height),
                SpriteEffects.None, depth);
        }
    }

    public static float Thrust(float t) => Math.Clamp(1 - MathF.Abs(t - Knife.Impact) / .18f, 0, 1);

    public void Draw(SpriteBatch batch, WorldFrame f, Enemy e, Vector2 foot, float alpha, float fog,
                     int pose, PatternAbility? boss, float depth)
    {
        var tick = f.World.Tick;
        var clock = tick * World.Dt;
        var action = e.Action;
        var dir = e.Facing;
        var scale = e.Def.Scale;

        void Stamp(Texture2D tex, Vector2 pos, float w, float h, float angle, Color tint)
        {
            batch.Draw(tex, pos.ToXna(), null, tint, angle, new XnaVector2(tex.Width / 2f, tex.Height / 2f),
                new XnaVector2(w / tex.Width, h / tex.Height), SpriteEffects.None, depth);
        }

        void Stroke(Vector2 a, Vector2 b, float width, Color tint)
        {
            var v = b - a;
            Stamp(_prim.Pixel, (a + b) * .5f, v.Length(), width, MathF.Atan2(v.Y, v.X), tint);
        }

        void Organ(Vector2 pos, float w, float h, bool open, float angle)
        {
            if (_sac is not { } tex) return;
            int half = tex.Width / 2;
            var src = new Rectangle(open ? half : 0, 0, half, tex.Height);
            batch.Draw(tex, pos.ToXna(), src, Color.White * alpha, angle, new XnaVector2(half / 2f, tex.Height / 2f),
                new XnaVector2(w / half, h / tex.Height), SpriteEffects.None, depth);
        }

        void Burst(Vector2 pos, float age, Color color, float spread)
        {
            if (age is < 0 or > .52f) return;
            float u = age / .52f;
            for (int i = 0; i < 16; i++)
            {
                var v = MathX.FromAngle(i * 2.4f) * (spread * (.5f + i % 4 * .14f));
                var at = pos + u * (v + new Vector2(0, -20 + 54 * u));
                Stamp(_prim.Light, at, 11, 8, i, color * (alpha * (1 - u)));
                Stamp(_prim.Circle, at, 2 + i % 3, 2, i, color * (alpha * (1 - u)));
            }
        }

        if (_wounds is { } patches && e.DamageStage > 0 &&
            e.Def.Id is "zombie" or "ghoul" or "gravedigger" or "skeleton_captain" or "skeleton_guard" or "rotfeast" or "blackash" or "skeleton_king" &&
            !(e.Def.Id == "ghoul" && action.Active) &&
            !(e.Def.Id == "blackash" && (boss is { Actions: [RetreatShot] } || action.Stage == RetreatShot.EscapeStage)))
        {
            bool plate = e.Def.Id is "skeleton_captain" or "skeleton_guard" or "blackash" or "skeleton_king";
            float height = e.Def.Sprites.Def.BodyHeight * scale;
            float size = height * (e.Def.Id == "rotfeast" ? .24f : .19f);
            var anchor = e.Def.Id == "rotfeast"
                ? foot + RotfeastArt.BellyOffset(e, pose) + new Vector2(-4, -7) * scale
                : foot + height * new Vector2(dir.X * .06f - dir.Y * .06f, plate ? -.69f : -.60f);
            void Patch(int index, Vector2 at, float extent, float rotation, float opacity)
            {
                batch.Draw(patches, at.ToXna(), new Rectangle(index * 128, plate ? 128 : 0, 128, 128),
                    Color.White * (opacity * alpha), rotation, new XnaVector2(64), extent / 128f, SpriteEffects.None, depth);
            }
            Patch(e.DamageStage - 1, anchor, size, dir.X * .25f, .85f);
            float elapsed = (tick - e.DamageTick) * World.Dt;
            if (elapsed is >= 0 and < .46f)
            {
                for (int j = 0; j < 4; j++)
                {
                    var away = new Vector2(43 * (j % 2 == 0 ? -1 : 1) * (1 + j * .25f), -81 + j * 24 + 492 * elapsed);
                    Patch(2, anchor + elapsed * away, size * (.35f + .07f * j), j + elapsed * 11, 1 - elapsed / .46f);
                }
            }
        }
        if (e.Def.Id == "rotfeast")
        {
            var open = e.RuptureTick >= 0;
            var swell = action.Stage == 0 && boss?.Def.Id is "rupture" or "belly_spray"
                ? Math.Clamp(action.T / (boss.Def.Telegraph?.Time ?? 1f), 0f, 1f) : 0;
            var age = (tick - e.RuptureTick) * World.Dt;
            var pulse = .5f + .5f * MathF.Sin(clock * (swell > 0 ? 14 : 5));
            var pos = foot + RotfeastArt.BellyOffset(e, pose);
            // 독주머니는 몸 원화의 일부다. 뒤돌거나 땅에 엎드리면 빛을 가린다.
            if (pose != 16 && pose != RotfeastArt.Feast + 1 && FacingMath.ToColumn(dir, 8) is not (3 or 4 or 5))
            {
                var glow = open ? new Color(255, 92, 23) : new Color(198, 186, 43);
                float size = scale * (open ? 23 : 18);
                float power = (open ? .46f : .22f) + pulse * .22f + swell * .36f;
                Stamp(_prim.Light, pos, size, size * .9f, 0, glow * (alpha * power));
            }
            if (open) Burst(pos, age, new Color(186, 165, 39), 56);
            return;
        }
        if (e.Def.Id == "skeleton_king")
        {
            if (action.Stage == 1 && boss is { Def.Id: "eclipse", Actions: [Barrage spiral] })
            {
                int wave = BossWarningArt.NextWave(spiral, tick, action, out float charge);
                if (wave > 0)
                {
                    // 특수 동작 마지막 프레임에서 왕홀 천구의 중심. 세 개의 불씨가 다음 탄의 방향으로 돌아간다.
                    ReadOnlySpan<Vector2> orb = [new(-43,-130), new(-44,-130), new(-57,-130), new(-31,-127),
                        new(39,-127), new(31,-127), new(57,-130), new(44,-130)];
                    var center = foot + orb[FacingMath.ToColumn(action.Dir, 8)] * scale;
                    var ctx = new EnemyCtx(f.World, e);
                    float angle = spiral.WaveAngle(ctx, action.Dir, wave);
                    float turn = spiral.Params.Turn * MathX.DegToRad;
                    var flame = new Color(255, 68, 22) * alpha;
                    var gold = new Color(255, 231, 155) * alpha;
                    float spinAngle = angle - turn * (1 - charge);
                    Stamp(_prim.Light, center, 54, 54, 0, flame * (.24f + .28f * charge));
                    Stamp(_prim.Ring, center, 45, 23, spinAngle, gold);
                    Stamp(_prim.Ring, center, 38, 17, -spinAngle, gold * .75f);
                    for (int k = 0; k < spiral.Params.Count; k++)
                    {
                        var axis = spiral.ShotDirection(angle, k);
                        for (int j = 0; j < 7; j++)
                        {
                            float u = charge - j * .065f;
                            float spin = angle + turn * (u - 1);
                            var pos = center + spiral.ShotDirection(spin, k) * (21 + 7 * MathF.Max(u, 0));
                            Stamp(_prim.Light, pos, 16 - j, 16 - j, 0, flame * (1 - j / 7f));
                            if (j == 0) Stamp(_prim.Diamond, pos, 10, 5, spin + MathF.Tau * k / spiral.Params.Count, gold);
                        }
                        // 왕홀에서 탄이 생성될 자리까지 짧은 잔광을 흘린다.
                        var end = foot + axis * e.Radius - new Vector2(0, 24);
                        for (int j = 0; j < 5; j++)
                        {
                            float u = charge - j * .045f;
                            if (u <= 0) break;
                            var pos = Vector2.Lerp(center, end, u) + axis * (MathF.Sin(u * MathF.PI) * 20);
                            Stamp(_prim.Light, pos, 13 - j, 13 - j, 0, flame * (.8f - .12f * j));
                            if (j == 0) Stamp(_prim.Circle, pos, 3, 3, 0, gold);
                        }
                    }
                    f.ShortLights.Add(new PointLight(foot, 118, new Rgb(255, 64, 26), alpha * (.35f + charge * .35f), 125));
                }
            }
            var shoulder = foot + new Vector2(13, -96);
            if (e.TendrilExposed)
            {
                var size = 20 + 2 * MathF.Sin(clock * 13);
                Organ(shoulder, size, size * 1.25f, true, -.45f);
                Stamp(_prim.Light, shoulder, 47, 47, 0, new Color(255, 62, 27) * (.56f * alpha));
            }
            else if (e.TendrilBroken)
            {
                Burst(shoulder, (tick - e.SeverTick) * World.Dt, new Color(202, 43, 33), 60);
                Organ(shoulder, 16, 12, true, -.45f);
                float age = (tick - e.SeverTick) * World.Dt;
                for (int j = 0; j < 14; j++)
                {
                    float t = age - j * .023f;
                    if (t is < 0 or > .42f) continue;
                    var v = new Vector2(60 + j % 5 * 25, -100 + j % 4 * 34);
                    var end = e.SeverPos + new Vector2(13, -96) + t * (v + Vector2.UnitY * (550 * t));
                    Stroke(end, end - .046f * (v + Vector2.UnitY * (1100 * t)), 2 - t * 3,
                        new Color(159, 19, 11) * (alpha * (1 - t * 2)));
                }
            }
            return;
        }
        if (e.Def.Id == "mourning_bride" && (e.FadeOutTicks > 0 || e.HiddenUntilTick > 0 && tick < e.WakeTick))
        {
            var k = Veil(e, tick);
            for (int i = 0; i < 13; i++)
            {
                var phi = i * 2.4f + clock * 3;
                var drift = new Vector2(MathF.Cos(phi) * (12 + 26 * k), -9 - i * 4 + MathF.Sin(phi) * 9);
                Stamp(_prim.Light, foot + drift, 55, 24 + i * 2, phi, new Color(155, 209, 196) * (fog * k * .38f));
            }
            return;
        }
        if (e.Order.Kind == OrderKind.Rush)
        {
            var at = foot - new Vector2(0, 56 * scale);
            Stamp(_prim.Light, at, 29, 23, 0, new Color(254, 148, 40) * (alpha * .7f));
        }
        if (!action.Active) return;
        switch (e.Kit.Part(e.PhaseIdx, action.PartIndex))
        {
            case Charge when action is { Stage: 2, Sub: 1 }:
                Burst(foot - new Vector2(0, 16), action.T, new Color(169, 139, 110), 40);
                break;
            case Rally:
            {
                var u = Math.Clamp(action.T / Rally.Signal, 0, 1);
                var at = foot - new Vector2(0, (75 + u * 7) * scale);
                var gold = new Color(255, 203, 107) * (alpha * Math.Clamp((1.2f - action.T) * 3, 0, 1));
                f.ShortLights.Add(new PointLight(foot, 105, new Rgb(255, 172, 69), gold.A / 255f * (1 + u), 69));
                Stamp(_prim.Light, at, 68, 43, 0, gold * (.45f + .45f * u));
                for (int i = -1; i <= 1; i++)
                {
                    var tip = at + new Vector2(i * 8, Math.Abs(i) * 4 - u * 7);
                    Stamp(_prim.Diamond, tip, 5, 9, 0, gold);
                    Stroke(tip, at + new Vector2(i * 5, 7), 1.4f, gold);
                }
                Stroke(at + new Vector2(-6, 7), at + new Vector2(6, 7), 2, gold);
                if (action.Hit) Burst(at, action.T - Rally.Signal, gold, 36);
                break;
            }
        }
    }
}
