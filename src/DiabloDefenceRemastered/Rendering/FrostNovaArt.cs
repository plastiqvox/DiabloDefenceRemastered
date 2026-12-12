using DiabloDefenceRemastered.Core.Sim.Projectiles;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>프로스트 노바의 냉기가 지나간 바닥에 서리 결을 그린다. 방사형 마스크는 번개 노바의 굴절과 공유한다.</summary>
public sealed class FrostNovaArt : IDisposable
{
    public const string ProjectileId = "pj_frost_nova", Impact = "frost_nova_impact";
    /// <summary>방향 마스크 칸 수(−π..π)·동시에 그릴 수 있는 시전 수.</summary>
    public const int MaskSize = 128, MaxWaves = 4;

    private readonly GraphicsDevice _device;
    private readonly Effect _effect;
    private readonly Texture2D[] _masks = new Texture2D[MaxWaves];
    private readonly Color[] _maskData = new Color[MaskSize];

    private FrostNovaArt(GraphicsDevice device, Effect effect) => (_device, _effect) = (device, effect);

    public static bool IsTarget(Projectile p) => p.Def.Id == ProjectileId;
    /// <summary>퍼지는 고리(프로스트 노바 투사체이면서 <see cref="NovaWave"/> 고리).</summary>
    public static bool IsRing(Projectile p) => IsTarget(p) && NovaWave.IsTarget(p);

    /// <summary>고리 둘레 빛(번개 노바 <see cref="NovaArt.AddLights"/> 와 같은 자리 — 서리 색, 더 약하게). 벽 너머는 없음.</summary>
    public static void AddLights(WorldFrame frame, Projectile p, float interpolation)
    {
        if (p.Def.Light is not { } light) return;
        var radius = NovaWave.Radius(p, interpolation);
        var energy = Fade(p, radius);
        if (energy <= 0.01f) return;
        for (var i = 0; i < 8; i++)
        {
            var point = p.Pos + NovaWave.Offset(radius, i * MathF.Tau / 8f);
            if (p.Def.BlockedByObstacles && frame.World.Nav is { } nav && !nav.ProjectileLineClear(p.Pos, point)) continue;
            frame.ShortLights.Add(new PointLight(point, light.Radius, light.Color, light.Intensity * energy * 0.2f, light.Height));   // 안개가 주인공 — 빛 고리로 보이지 않게 약하게
        }
    }

    public static FrostNovaArt? TryLoad(GraphicsDevice device, IAppLog log)
    {
        try
        {
            var effect = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "FrostNova.mgfxo")));
            log.Info("FROSTNOVA shader=on procedural");
            return new FrostNovaArt(device, effect);
        }
        catch (Exception e)
        {
            log.Info($"FROSTNOVA shader=off reason=\"{e.GetType().Name}: {e.Message}\"");
            return null;
        }
    }

    /// <summary>판정 반경과 같은 앞선이 지나간 자리만 드러낸다. 방과 유닛에 가린 바닥은 셰이더에서 제외한다.</summary>
    public void Draw(SpriteBatch batch, Texture2D pixel, World world, float interpolation, Matrix toTarget, Int2 size,
                     Texture2D? ground, Vector2 camera, Vector2 viewSize)
    {
        var p = _effect.Parameters;
        var count = 0;
        foreach (var wave in world.Projectiles.Items)
        {
            if (wave.Removed || !IsRing(wave)) continue;
            var radius = NovaWave.Radius(wave, interpolation);
            if (radius < 1f) continue;
            if (count == 0)
            {
                p["MatrixTransform"].SetValue(toTarget * Matrix.CreateOrthographicOffCenter(0, size.X, size.Y, 0, 0, -1));
                p["Camera"].SetValue(camera.ToXna());
                p["ViewSize"].SetValue(viewSize.ToXna());
                p["Occlude"].SetValue(ground is null ? 0f : 1f);
                if (ground is not null) p["GroundTexture"].SetValue(ground);
                batch.Begin(SpriteSortMode.Immediate, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, null, _effect);
            }
            var mask = _masks[count] ??= new Texture2D(_device, MaskSize, 1, false, SurfaceFormat.Color);
            FillMask(mask, _maskData, world, wave.Pos, radius, wave.Def.BlockedByObstacles);
            p["MaskTexture"].SetValue(mask);
            p["Center"].SetValue(wave.Pos.ToXna());
            p["Radius"].SetValue(radius);
            p["Strength"].SetValue(Fade(wave, radius));
            var r = radius + 12f;
            batch.Draw(pixel, wave.Pos.ToXna(), null, Color.White, 0f, new XnaVector2(0.5f), new XnaVector2(2f * r, r), SpriteEffects.None, 0f);
            if (++count == MaxWaves) break;
        }
        if (count > 0) batch.End();
    }

    internal static float Fade(Projectile wave, float radius) =>
        Math.Clamp(radius / 24f, 0f, 1f) * Math.Clamp((wave.NovaRadius + wave.RangeLeft - radius) / 44f, 0f, 1f);

    internal static void FillMask(Texture2D mask, Color[] data, World world, Vector2 center, float radius, bool blocked)
    {
        var r = MathF.Max(1f, radius);
        var nav = blocked ? world.Nav : null;
        for (var i = 0; i < MaskSize; i++)
        {
            var a = ((i + 0.5f) / MaskSize - 0.5f) * MathF.Tau;
            var open = nav is null || nav.ProjectileLineClear(center, center + NovaWave.Offset(r, a));
            data[i] = open ? Color.White : Color.Transparent;
        }
        mask.SetData(data);
    }

    public void Dispose()
    {
        _effect.Dispose();
        foreach (var m in _masks) m?.Dispose();
    }
}
