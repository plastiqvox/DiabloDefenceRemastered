using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;
using XnaVector4 = Microsoft.Xna.Framework.Vector4;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 썬더 스톰(2026-12-24): 주인공 머리 위에 뜬 두꺼운 먹구름과 거기서 내리꽂히는 벼락.
/// 구름은 <c>StormCloud.fx</c> 가 부피로 쌓고, 벼락은 가지 치는 줄기(<see cref="LightningArcs"/>)다. 치기 직전에 구름 속이 달아올라 곧 칠 것을 알린다.
/// 보이는 벼락 = 피해를 준 벼락(<c>fx_thunder_strike</c>) — 구름이 저절로 땅을 치지는 않고, 속에서만 번쩍인다. 빗줄기는 <see cref="WhirlwindArt.StormRain"/>.
/// </summary>
public sealed class StormArt : IDisposable
{
    /// <summary>구름 가운데의 높이(px). 주인공 위쪽 적이 구름에 덜 가리도록 벼락 둘레 위로 띄운다.</summary>
    public const float Height = 182f;
    /// <summary>벼락이 다 식는 초·치기 전 달아오르는 초.</summary>
    public const float StrikeLife = 0.42f, ChargeTime = 0.26f;

    private static readonly LightningArcs.Style Trunk = new(new Color(92, 158, 255), 2.3f, 34f, 13f, 2.6f, 2);

    /// <summary>판 반폭·반높이(구름 반지름 배) — 부푼 가장자리까지.</summary>
    private static readonly Vector2 Reach = new(1.62f, 0.86f);

    private readonly Effect _fx;
    private readonly Texture3D _noise;
    private (Vector2 Foot, float Radius, float Fade, float Rise, uint Seed)? _cloud;
    private Vector4 _flash, _glow;

    private StormArt(Effect fx, Texture3D noise) => (_fx, _noise) = (fx, noise);

    public static StormArt? TryLoad(GraphicsDevice device, Texture3D? noise, IAppLog log)
    {
        if (noise is null) return null;
        try
        {
            var fx = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "StormCloud.mgfxo")));
            log.Info("STORMCLOUD shader=on");
            return new StormArt(fx, noise);
        }
        catch (Exception e)
        {
            log.Info($"STORMCLOUD shader=off reason=\"{e.GetType().Name}: {e.Message}\"");
            return null;
        }
    }

    /// <summary>
    /// 이번 프레임 구름. <paramref name="untilStrike"/> = 다음 벼락까지 초(적이 없어 못 치고 있으면 음수), <paramref name="effects"/> 에서 방금 내리친 벼락을 찾아 구름 속을 밝힌다.
    /// </summary>
    public void Set(Vector2 foot, float radius, float fade, float rise, uint seed, float untilStrike, float time, ReadOnlySpan<ActiveFx> effects, string strikeId)
    {
        _cloud = (foot, radius, fade, rise, seed);
        _flash = default;
        foreach (var fx in effects)
        {
            if (fx.Event.Def.Id != strikeId) continue;
            var k = LightningArcs.Flash(MathF.Max(0f, time - fx.Event.Tick * World.Dt), StrikeLife);
            if (k <= _flash.W) continue;
            var off = (Root(fx.Event, foot, radius).At - foot) / radius;
            _flash = new Vector4(off.X, 0f, -0.05f, k);
        }
        // 칠 벼락이 없을 때도 구름 속 어딘가가 이따금 번쩍인다
        var slot = MathF.Floor(time / 0.55f);
        var h = StableHash.Of(seed, (uint)slot, 0x610Bu);
        float R(uint k) => StableHash.ToUnit(StableHash.Of(h, k));
        var idle = R(1) < 0.6f ? 0.42f * LightningArcs.Flash(time - slot * 0.55f - 0.2f * R(2), 0.3f) : 0f;
        var charge = untilStrike is > 0f and < ChargeTime ? 1f - untilStrike / ChargeTime : 0f;
        charge *= charge * (0.7f + 0.3f * StableHash.ToUnit(StableHash.Of(seed, (uint)(time * 30f))));
        _glow = new Vector4((R(3) - 0.5f) * 1.1f, (R(4) - 0.75f) * 0.55f, 0.12f * R(5), MathF.Max(idle, 0.85f * charge));
    }

    /// <summary>벼락이 구름에서 나오는 자리(화면에 놓인 월드 px)와 그 아래 바닥 y. 구름 밖 먼 적은 구름 가장자리에서 비스듬히 뻗는다.</summary>
    public static (Vector2 At, float Ground) Root(in FxEvent strike, Vector2 foot, float radius)
    {
        var off = strike.Pos - foot;
        off = new Vector2(Math.Clamp(off.X, -radius * 0.58f, radius * 0.58f), Math.Clamp(off.Y, -radius * 0.08f, radius * 0.12f));   // 구름은 앞뒤로 얕다(StormCloud.fx 의 Lobe)
        off.X += StableHash.ToSigned(StableHash.Of((uint)strike.Tick, 3u)) * radius * 0.16f;
        var ground = foot + off;
        return (new Vector2(ground.X, ground.Y - Height - radius * 0.14f), ground.Y);
    }

    /// <summary>
    /// 내리꽂는 벼락: 굵은 줄기 하나와 허공에서 사라지는 가지들, 맞은 바닥을 따라 터지는 폭(<see cref="FxEvent.Radius"/>)만큼 기어 나가는 전류, 튀는 불티.
    /// <paramref name="scale"/> = 굵기 배율(감전은 가늘게).
    /// </summary>
    public static void Strike(LightningArcs arcs, in FxEvent e, Vector2 from, float fromGround, float age, float scale, Color? tint = null)
    {
        var power = LightningArcs.Flash(age, StrikeLife);
        if (power <= 0f) return;
        var seed = StableHash.Of((uint)e.Tick, (uint)(int)e.Pos.X, (uint)(int)e.Pos.Y);
        var jitter = LightningArcs.Stroke(seed, age);
        var trunk = Trunk with { Core = Trunk.Core * scale, Halo = Trunk.Halo * scale, Tint = tint ?? Trunk.Tint };
        // 곧장 떨어지지 않고 한 번 휘어 꽂힌다
        var side = StableHash.ToSigned(StableHash.Of(seed, 5u));
        var mid = Vector2.Lerp(from, e.Pos, 0.45f) + new Vector2(side * 20f, 0f);
        ReadOnlySpan<Vector3> spine = [new(from.X, from.Y, fromGround), new(mid.X, mid.Y, float.Lerp(fromGround, e.Pos.Y, 0.45f)), new(e.Pos.X, e.Pos.Y, e.Pos.Y + 2f)];
        arcs.Add(spine, seed, jitter, trunk, power);

        var radius = e.Radius > 0f ? e.Radius : 34f;
        var grow = 1f - MathF.Pow(1f - Math.Clamp(age / 0.10f, 0f, 1f), 2f);
        var crawl = new LightningArcs.Style(trunk.Tint, 0.95f * scale, 13f * scale, 6f, 2.4f, 2, Flat: true);
        var beat = StableHash.Of(seed, (uint)(age * 24f));
        const int runners = 8;
        for (var k = 0; k < runners; k++)
        {
            float R(uint salt) => StableHash.ToUnit(StableHash.Of(seed, 20u + (uint)k, salt));
            var angle = (k + 0.7f * R(1)) / runners * MathF.Tau;
            var reach = radius * (0.55f + 0.45f * R(2)) * (0.25f + 0.75f * grow);
            var to = e.Pos + new Vector2(MathF.Cos(angle) * reach, MathF.Sin(angle) * reach * 0.5f);
            arcs.Add(e.Pos, e.Pos.Y, to, to.Y, StableHash.Of(seed, 40u + (uint)k), beat, crawl, power * (0.6f + 0.4f * R(3)), 0.9f);
        }

        var hit = e.Pos;
        for (var k = 0; k < 16; k++)
        {
            float R(uint salt) => StableHash.ToUnit(StableHash.Of(seed, 60u + (uint)k, salt));
            var fly = new Vector2((R(1) - 0.5f) * 250f, -60f - 170f * R(2)) * MathF.Sqrt(scale);
            Vector2 At(float t) => hit + fly * t + new Vector2(0f, 420f * t * t);
            var fade = Math.Clamp(1f - age / (StrikeLife * (0.55f + 0.45f * R(3))), 0f, 1f);
            arcs.Spark(At(MathF.Max(0f, age - 0.026f)), At(age), e.Pos.Y + 2f, trunk.Tint, 0.7f, fade);
        }
    }

    public void Begin() => _cloud = null;

    /// <summary>구름을 그린다(빛 곱한 뒤, 벼락 다음 — 줄기 윗동이 구름 속에서 나온다).</summary>
    public void Draw(SpriteBatch batch, Texture2D pixel, Matrix world, Int2 size, DepthStencilState? depth, IsoMath? iso, float time)
    {
        if (_cloud is not { Fade: > 0.01f } c) return;
        var p = _fx.Parameters;
        p["MatrixTransform"]?.SetValue(world * Matrix.CreateOrthographicOffCenter(0, size.X, size.Y, 0, 0, -1));
        p["Time"]?.SetValue(time);
        p["Depth3D"]?.SetValue(iso is null ? 0f : 1f);
        p["IsoN"]?.SetValue((float)(iso?.N ?? 1));
        p["IsoH16"]?.SetValue((iso?.H ?? 0) + 16f);
        p["Reach"]?.SetValue(Reach.ToXna());
        p["Rise"]?.SetValue(c.Rise);
        // 걸은 만큼의 절반만 잡음을 옮긴다 — 구름이 머리에 붙은 그림이 아니라 방에 낀 구름처럼 흐른다(바닥 y 는 화면에서 절반으로 눌려 있다)
        var seed = StableHash.ToUnit(c.Seed);
        p["Field"]?.SetValue(new Microsoft.Xna.Framework.Vector3(seed * 7.3f + 0.5f * c.Foot.X / c.Radius, seed * 3.1f + c.Foot.Y / c.Radius, 0f));
        p["Grain"]?.SetValue(new XnaVector2(Reach.X, Reach.Y) * c.Radius * 4f);
        p["Flash"]?.SetValue(new XnaVector4(_flash.X, _flash.Y, _flash.Z, _flash.W));
        p["Glow"]?.SetValue(new XnaVector4(_glow.X, _glow.Y, _glow.Z, _glow.W));
        p["NoiseVolume"]?.SetValue(_noise);
        var half = Reach * c.Radius;
        batch.Begin(SpriteSortMode.Immediate, BlendState.AlphaBlend, SamplerState.LinearClamp, depth, RasterizerState.CullNone, _fx);
        batch.Draw(pixel, new XnaVector2(c.Foot.X - half.X, c.Foot.Y - Height - half.Y), null,
            new Color((byte)255, (byte)255, (byte)255, (byte)(Math.Clamp(c.Fade, 0f, 1f) * 255f)), 0f, XnaVector2.Zero,
            new XnaVector2(half.X * 2f / pixel.Width, half.Y * 2f / pixel.Height), SpriteEffects.None, depth is null ? 0f : Math.Clamp(c.Foot.Y / 4096f, 1e-5f, 1f));
        batch.End();
    }

    public void Dispose() => _fx.Dispose();
}
