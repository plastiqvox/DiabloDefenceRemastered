using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>직격 순간의 작은 파편. 발 위치와 들어온 방향으로 몸 표면을 추정하고 틱으로 궤적을 재생한다.</summary>
internal sealed class HitImpactArt
{
    private readonly DamageNumber[] _hits = new DamageNumber[96];
    private int _next, _count;

    public void Clear() => _next = _count = 0;

    public void Add(in DamageNumber hit)
    {
        if (hit.Value <= 0 || hit.Impact.Height <= 0f) return;
        // 같은 대상에 연속으로 닿는 탄은 한 번만 튀긴다.
        for (var i = 1; i <= _count; i++)
        {
            ref readonly var last = ref _hits[(_next + _hits.Length - i) % _hits.Length];
            if (hit.Tick - last.Tick > 3) break;
            if (last.Target == hit.Target && last.Impact.Element == hit.Impact.Element) return;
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
            Scatter(batch, prim, hit, age, alpha);
        }
        if (started) batch.End();
    }

    private static void Scatter(SpriteBatch batch, Primitives prim, in DamageNumber hit, float age, float alpha)
    {
        var surface = hit.Impact;
        var seed = StableHash.Of(hit.Target.Key, (uint)hit.Tick);
        var center = hit.Pos - surface.Direction * (surface.Radius * 0.56f);
        center.Y -= surface.Height * (0.45f + 0.21f * StableHash.ToUnit(seed));
        var depth = Math.Clamp(hit.Pos.Y / 4096f, 1e-5f, 1f);
        var tint = surface.Element switch
        {
            Element.Cold => new Color(156, 220, 249),
            Element.Fire => new Color(255, 156, 54),
            Element.Lightning => new Color(190, 209, 255),
            _ => surface.Bleeds ? new Color(175, 30, 16) : new Color(220, 197, 150)
        };
        if (age < 0.09f)
            batch.Draw(prim.Light, new XnaVector2(center.X, center.Y), null, tint * (alpha * (1f - age / 0.09f)), 0f,
                       new XnaVector2(prim.Light.Width * 0.5f), 34f / prim.Light.Width, SpriteEffects.None, depth);

        for (uint i = 0; i < (hit.Crit ? 10 : 7); i++)
        {
            var hash = StableHash.Of(seed, i);
            var life = 0.15f + StableHash.ToUnit(hash) * 0.19f;
            if (age >= life) continue;
            var blood = surface.Bleeds && (i < 2 || surface.Element is not (Element.Cold or Element.Fire or Element.Lightning));
            var ember = !blood && surface.Element == Element.Fire;
            var ice = !blood && surface.Element == Element.Cold;
            var vx = StableHash.ToSigned(StableHash.Of(hash, 1)) * 115f - surface.Direction.X * 46f;
            var vy = -StableHash.ToUnit(StableHash.Of(hash, 2)) * 120f - surface.Direction.Y * 32f;
            var gravity = ember ? -100f : 740f;
            var pos = new XnaVector2(center.X + vx * age, center.Y + (vy + 0.5f * gravity * age) * age);
            var angle = MathF.Atan2(vy + gravity * age, vx);
            var fade = alpha * Math.Clamp((life - age) * 10f, 0f, 1f);
            var color = blood ? new Color(146, 17, 9) : Color.Lerp(tint, Color.White, 0.36f * (1f - age / life));
            var size = new XnaVector2((ice ? 7f : 4.5f) * (1f - 0.65f * age / life), ice ? 2.1f : 1.4f);
            batch.Draw(prim.Pixel, pos, null, color * fade, angle, new XnaVector2(0.5f), size, SpriteEffects.None, depth);
            if (ice)
                batch.Draw(prim.Pixel, pos, null, Color.White * (fade * 0.8f), angle + 0.28f, new XnaVector2(0.5f),
                           size * 0.55f, SpriteEffects.None, depth);
        }
    }
}
