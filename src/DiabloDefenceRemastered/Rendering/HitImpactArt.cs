using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>직격 순간의 작은 파편과 균열에 맞은 적의 발밑 불티. 피격 틱으로 궤적을 재생한다.</summary>
internal sealed class HitImpactArt
{
    private readonly DamageNumber[] _hits = new DamageNumber[96];
    private int _next, _count;

    /// <summary>얼음 검에 베인 기록. <see cref="FrostBlade"/> 가 조각을 튀기고 비운다.</summary>
    public List<DamageNumber> Cuts { get; } = [];

    public void Clear()
    {
        _next = _count = 0;
        Cuts.Clear();
    }

    public void Add(in DamageNumber hit)
    {
        if (hit.Value <= 0 || (hit.Impact.Height <= 0f && hit.FissureHitRadius <= 0f)) return;
        if (hit.Impact.Blade && Cuts.Count < 24) Cuts.Add(hit);
        // 같은 대상에 연속으로 닿는 탄은 한 번만 튀긴다.
        for (var i = 1; !hit.GuardBreak && i <= _count; i++)
        {
            ref readonly var last = ref _hits[(_next + _hits.Length - i) % _hits.Length];
            if (hit.Tick - last.Tick > 3) break;
            if (last.Target == hit.Target && last.WeakPoint == hit.WeakPoint && last.Impact.Element == hit.Impact.Element &&
                (last.FissureHitRadius > 0f) == (hit.FissureHitRadius > 0f)) return;
        }
        _hits[_next] = hit;
        _next = (_next + 1) % _hits.Length;
        _count = Math.Min(_hits.Length, _count + 1);
    }

    public void Draw(SpriteBatch batch, Primitives prim, WorldFrame f, float interpolation, Matrix transform,
                     DepthStencilState? depth, Effect? effect)
    {
        var started = false;
        for (var i = 1; i <= _count; i++)
        {
            ref readonly var hit = ref _hits[(_next + _hits.Length - i) % _hits.Length];
            var age = (f.StageTick - hit.Tick + interpolation) * World.Dt;
            if (age > 0.34f) { _count = i - 1; break; }
            if (age < 0f) continue;
            var alpha = 1f;
            if (f.Fog && !hit.ToHero)
                alpha = f.World.Enemies.TryGet(hit.Target, out var e)
                    ? FogMath.EnemyAlpha(f.World, e, f.StageTick, f.HeroDraw, e.Pos)
                    : FogMath.PosAlpha(f.World.Visibility, hit.Pos, f.StageTick, f.HeroDraw);
            if (alpha <= 0f) continue;
            if (!started)
            {
                batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, depth,
                            RasterizerState.CullNone, effect, transform);
                started = true;
            }
            if (hit.GuardBreak) BrokenShield(batch, prim, hit, age, alpha);
            else if (hit.FissureHitRadius > 0f) FissureHit(batch, prim, hit, age, alpha);
            else Scatter(batch, prim, hit, age, alpha);
        }
        if (started) batch.End();
    }

    private static void BrokenShield(SpriteBatch batch, Primitives prim, in DamageNumber hit, float age, float alpha)
    {
        var point = hit.Pos - hit.Impact.Direction * hit.Impact.Radius;
        var center = new XnaVector2(point.X, point.Y - hit.Impact.Height * .47f);
        var depth = Math.Clamp(hit.Pos.Y / 4096f, 1e-5f, 1f);
        var seed = StableHash.Of(hit.Target.Key, (uint)hit.Tick);
        var fade = alpha * Math.Clamp((.34f - age) * 15f, 0f, 1f);
        if (age < .1f)
            batch.Draw(prim.Light, center, null, new Color(255, 190, 94) * (alpha * (1f - age * 10f)), 0f,
                new XnaVector2(prim.Light.Width * .5f), 58f / prim.Light.Width, SpriteEffects.None, depth);
        // 산화된 금속 조각의 밝은 절단면과 짧게 튀는 불티.
        for (uint i = 0; i < 18; i++)
        {
            var h = StableHash.Of(seed, i);
            var spark = i >= 7;
            var angle = i * 2.4f + StableHash.ToSigned(h) * .35f;
            var speed = (spark ? 184f : 98f) * (.75f + .45f * StableHash.ToUnit(h));
            var v = new XnaVector2(MathF.Cos(angle) * speed, MathF.Sin(angle) * speed * .58f - 52f);
            var pos = center + v * age;
            pos.Y += 440f * age * age;
            var spin = spark ? MathF.Atan2(v.Y + 880f * age, v.X) : angle + age * (i % 2 == 0 ? 16f : -19f);
            var size = spark ? new XnaVector2(6f, 1f) : new XnaVector2(5f + i % 4, 2f + i % 3);
            var color = spark ? new Color(255, 204, 115) * MathF.Max(0f, 1f - age * 4.8f) : new Color(102, 67, 42);
            batch.Draw(prim.Pixel, pos, null, color * fade, spin, new XnaVector2(.5f), size, SpriteEffects.None, depth);
            if (!spark)
                batch.Draw(prim.Pixel, pos, null, new Color(237, 192, 122) * fade, spin, new XnaVector2(.5f, size.Y * .5f),
                    new XnaVector2(size.X * .84f, 1f), SpriteEffects.None, depth);
        }
    }

    private static void FissureHit(SpriteBatch batch, Primitives prim, in DamageNumber hit, float age, float alpha)
    {
        if (age >= 0.26f) return;
        var radius = Math.Clamp(hit.FissureHitRadius, 8f, 23f);
        var foot = new XnaVector2(hit.Pos.X, hit.Pos.Y - radius * 0.32f);
        var depth = Math.Clamp(hit.Pos.Y / 4096f, 1e-5f, 1f);
        var flash = Math.Max(0f, 1f - age / 0.15f);
        batch.Draw(prim.Light, foot, null, new Color(255, 104, 16) * (flash * alpha), 0f,
            new XnaVector2(prim.Light.Width * 0.5f), new XnaVector2(3.7f, 2.5f) * (radius / prim.Light.Width), SpriteEffects.None, depth);
        var seed = StableHash.Of(hit.Target.Key, (uint)hit.Tick);
        for (uint i = 0; i < 6; i++)
        {
            var hash = StableHash.Of(seed, i);
            var t = age / (0.15f + 0.11f * StableHash.ToUnit(hash));
            if (t >= 1f) continue;
            var spread = StableHash.ToSigned(StableHash.Of(hash, 1));
            var height = 10f + 19f * StableHash.ToUnit(StableHash.Of(hash, 2));
            var at = foot + new XnaVector2(spread * (radius * 0.56f + t * 10f), -height * t * (1.45f - 0.45f * t));
            var color = Color.Lerp(new Color(255, 221, 118), new Color(255, 69, 6), t);
            batch.Draw(prim.Pixel, at, null, color * (alpha * (1f - t * t)), spread * 0.49f,
                new XnaVector2(0.5f), new XnaVector2(1.2f, 5.2f - 4f * t), SpriteEffects.None, depth);
        }
    }

    private static void Scatter(SpriteBatch batch, Primitives prim, in DamageNumber hit, float age, float alpha)
    {
        var surface = hit.Impact;
        var seed = StableHash.Of(hit.Target.Key, (uint)hit.Tick);
        var center = hit.Pos - surface.Direction * (surface.Radius * 0.56f);
        center.Y -= surface.Height * (0.45f + 0.21f * StableHash.ToUnit(seed));
        var weak = hit.WeakPoint != WeakPoint.None;
        if (weak) center = hit.Pos + hit.WeakOffset;
        var depth = Math.Clamp(hit.Pos.Y / 4096f, 1e-5f, 1f);
        var tint = surface.Element switch
        {
            Element.Cold => new Color(118, 190, 222),
            Element.Fire => new Color(255, 156, 54),
            Element.Lightning => new Color(190, 209, 255),
            _ => surface.Bleeds ? new Color(175, 30, 16) : new Color(220, 197, 150)
        };
        if (weak) tint = new Color(255, 80, 55);
        if (age < 0.09f)
            batch.Draw(prim.Light, new XnaVector2(center.X, center.Y), null, tint * (alpha * (1f - age / 0.09f)), 0f,
                       new XnaVector2(prim.Light.Width * 0.5f), 34f / prim.Light.Width, SpriteEffects.None, depth);

        for (uint i = 0; i < (weak ? 13 : hit.Crit ? 10 : 7); i++)
        {
            var hash = StableHash.Of(seed, i);
            var life = 0.15f + StableHash.ToUnit(hash) * 0.19f;
            if (age >= life) continue;
            var blood = surface.Bleeds && (i < 2 || surface.Element is not (Element.Cold or Element.Fire or Element.Lightning));
            var ember = !blood && surface.Element == Element.Fire;
            var ice = !blood && surface.Element == Element.Cold;
            if (ice && surface.Blade) continue;     // 얼음 검에 튀는 조각은 FrostBlade 가 입체로 그린다
            var vx = StableHash.ToSigned(StableHash.Of(hash, 1)) * 115f - surface.Direction.X * 46f;
            var vy = -StableHash.ToUnit(StableHash.Of(hash, 2)) * 120f - surface.Direction.Y * 32f;
            var gravity = ember ? -100f : 740f;
            var pos = new XnaVector2(center.X + vx * age, center.Y + (vy + 0.5f * gravity * age) * age);
            var angle = MathF.Atan2(vy + gravity * age, vx);
            var fade = alpha * Math.Clamp((life - age) * 10f, 0f, 1f);
            if (weak)
            {
                var drop = prim.Diamond;
                var w = (1 - age / life) * 10f;
                var shade = Color.Lerp(tint, new Color(97, 8, 5), i % 4 / 3f);
                batch.Draw(drop, pos, null, shade * fade, angle, new XnaVector2(drop.Width / 2f, drop.Height / 2f),
                    new XnaVector2(w / drop.Width, (2 + i % 3) / (float)drop.Height), SpriteEffects.None, depth);
                continue;
            }
            var color = blood ? new Color(146, 17, 9) : Color.Lerp(tint, Color.White, 0.36f * (1f - age / life));
            if (ice)
            {
                // 각진 막대 대신 구르며 빛을 받았다 잃는 가는 얼음 조각
                var splinter = prim.Diamond;
                var long1 = (4f + 5f * StableHash.ToUnit(StableHash.Of(hash, 3))) * (1f - 0.5f * age / life);
                var turn = angle + StableHash.ToSigned(StableHash.Of(hash, 4)) * age * 26f;
                var glint = 0.35f + 0.65f * MathF.Abs(MathF.Sin(turn * 1.7f + i));
                batch.Draw(splinter, pos, null, color * (fade * glint), turn, new XnaVector2(splinter.Width / 2f, splinter.Height / 2f),
                    new XnaVector2(long1 / splinter.Width, (1.1f + 0.3f * (i % 3)) / splinter.Height), SpriteEffects.None, depth);
                continue;
            }
            var size = new XnaVector2(4.5f * (1f - 0.65f * age / life), 1.4f);
            batch.Draw(prim.Pixel, pos, null, color * fade, angle, new XnaVector2(0.5f), size, SpriteEffects.None, depth);
        }
    }
}
