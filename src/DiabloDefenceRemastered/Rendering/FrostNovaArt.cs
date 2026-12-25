using DiabloDefenceRemastered.Core.Sim.Projectiles;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 프로스트 노바가 지나간 바닥의 서리. 판정 고리가 사라진 뒤에도 서리와 가시(<see cref="IceCrystalArt.AddNova"/>)가 녹을 때까지 시전마다 하나씩 기억한다(2026-12-24).
/// 방사형 마스크(<see cref="FillMask"/>)는 번개 노바의 굴절도 쓴다.
/// </summary>
public sealed class FrostNovaArt : IDisposable
{
    public const string ProjectileId = "pj_frost_nova", Impact = "frost_nova_impact";
    /// <summary>방향 마스크 칸 수(−π..π)·동시에 그릴 수 있는 시전 수.</summary>
    public const int MaskSize = 128, MaxWaves = 4;

    private readonly GraphicsDevice _device;
    private readonly Effect _effect;
    private readonly Texture2D?[] _masks = new Texture2D?[MaxWaves];   // 다시 쓸 마스크
    private readonly Color[] _maskData = new Color[MaskSize];
    private readonly List<Wave> _waves = new(MaxWaves);
    private float _now;

    /// <summary>닿은 자리의 서리가 남는 시간(초). 조각마다 이 앞뒤로 다른 때에 녹는다.</summary>
    public const float FrostLife = 1.5f;

    /// <summary>시전 하나. 막힌 방향은 막힌 거리(<see cref="Reach"/>)까지만 언다.</summary>
    internal sealed class Wave
    {
        public required EntityId Id { get; init; }
        public required uint Key { get; init; }
        public required Vector2 Center { get; init; }
        public required float Speed { get; init; }
        /// <summary>끝까지 퍼졌을 때 반경(월드 px).</summary>
        public required float Range { get; init; }
        /// <summary>방향(−π..π 를 <see cref="MaskSize"/> 칸)마다 냉기가 닿는 거리.</summary>
        public float[] Reach { get; } = new float[MaskSize];
        public Texture2D? Mask { get; set; }
        /// <summary>앞선 반경, 고리가 사라진 뒤 지난 시간(초).</summary>
        public float Radius, Since;
        internal float Seen;

        public float ReachAt(float angle)
        {
            var turn = angle / MathF.Tau + 0.5f;
            return Reach[Math.Min(MaskSize - 1, (int)((turn - MathF.Floor(turn)) * MaskSize))];
        }
    }

    internal IReadOnlyList<Wave> Waves => _waves;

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

    /// <summary>퍼지는 고리를 따라가고, 사라진 고리는 서리가 녹을 때까지 남긴다. <paramref name="now"/> = 스테이지 초(보간 포함).</summary>
    public void Track(World world, float interpolation, float now)
    {
        if (now < _now - 0.5f)   // 방 이동·새 판
            while (_waves.Count > 0) Drop(0);
        _now = now;
        foreach (var p in world.Projectiles.Items)
        {
            if (p.Removed || !IsRing(p)) continue;
            var radius = NovaWave.Radius(p, interpolation);
            if (radius < 1f) continue;
            var wave = _waves.Find(w => w.Id == p.Id);
            if (wave is null)
            {
                if (_waves.Count == MaxWaves) Drop(0);
                wave = new Wave
                {
                    Id = p.Id, Key = StableHash.Of((uint)p.Id.Slot, (uint)p.Id.Gen, 7u), Center = p.Pos,
                    Speed = MathF.Max(1f, p.Speed), Range = MathF.Max(1f, p.NovaRadius + p.RangeLeft),
                };
                Measure(wave, p.Def.BlockedByObstacles ? world.Nav : null);
                _waves.Add(wave);
            }
            wave.Radius = MathF.Min(radius, wave.Range);
            wave.Seen = now;
        }
        for (var i = _waves.Count - 1; i >= 0; i--)
        {
            var wave = _waves[i];
            wave.Since = now - wave.Seen;
            if (wave.Since > 1.6f * FrostLife) Drop(i);   // 맨 바깥 가시의 안개가 걷힐 때까지
        }
    }

    private void Drop(int index)
    {
        var mask = _waves[index].Mask;
        _waves.RemoveAt(index);
        if (mask is null) return;
        for (var i = 0; i < _masks.Length; i++)
            if (_masks[i] is null) { _masks[i] = mask; return; }
        mask.Dispose();
    }

    /// <summary>방향(−π..π 를 <see cref="MaskSize"/> 칸)마다 벽에 막히기 전까지 닿는 거리(번개 노바도 쓴다).</summary>
    internal static void MeasureReach(INavWorld? nav, Vector2 center, float range, Span<float> reaches)
    {
        for (var i = 0; i < MaskSize; i++)
        {
            var dir = NovaWave.Offset(1f, ((i + 0.5f) / MaskSize - 0.5f) * MathF.Tau);
            var reach = range;
            if (nav is not null && !nav.ProjectileLineClear(center, center + dir * reach))
            {
                var low = 0f;
                for (var step = 0; step < 6; step++)
                {
                    var mid = (low + reach) * 0.5f;
                    if (nav.ProjectileLineClear(center, center + dir * mid)) low = mid;
                    else reach = mid;
                }
                reach = low;
            }
            reaches[i] = reach;
        }
    }

    private void Measure(Wave wave, INavWorld? nav)
    {
        MeasureReach(nav, wave.Center, wave.Range, wave.Reach);
        for (var i = 0; i < MaskSize; i++)
        {
            var v = wave.Reach[i] / wave.Range;
            _maskData[i] = new Color(v, v, v, 1f);
        }
        for (var i = 0; i < _masks.Length && wave.Mask is null; i++)
            (wave.Mask, _masks[i]) = (_masks[i], null);
        wave.Mask ??= new Texture2D(_device, MaskSize, 1, false, SurfaceFormat.Color);
        wave.Mask.SetData(_maskData);
    }

    /// <summary>판정 반경과 같은 앞선이 지나간 자리의 서리(빛 곱한 뒤). 벽 뒤와 유닛에 가린 바닥은 셰이더에서 뺀다. <paramref name="light"/> = 빛 지도.</summary>
    public void Draw(SpriteBatch batch, Texture2D pixel, Matrix toTarget, Int2 size, Texture2D? ground, Texture2D? light, Vector2 camera, Vector2 viewSize)
    {
        if (_waves.Count == 0) return;
        var p = _effect.Parameters;
        p["MatrixTransform"].SetValue(toTarget * Matrix.CreateOrthographicOffCenter(0, size.X, size.Y, 0, 0, -1));
        p["Camera"].SetValue(camera.ToXna());
        p["ViewSize"].SetValue(viewSize.ToXna());
        p["Life"].SetValue(FrostLife);
        p["Occlude"].SetValue(ground is null ? 0f : 1f);
        p["HasLight"].SetValue(light is null ? 0f : 1f);
        if (ground is not null) p["GroundTexture"].SetValue(ground);
        if (light is not null) p["LightTexture"].SetValue(light);
        batch.Begin(SpriteSortMode.Immediate, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, null, _effect);
        foreach (var wave in _waves)
        {
            p["MaskTexture"].SetValue(wave.Mask);
            p["MaskRange"].SetValue(wave.Range);
            p["Center"].SetValue(wave.Center.ToXna());
            p["Radius"].SetValue(wave.Radius);
            p["Speed"].SetValue(wave.Speed);
            p["Since"].SetValue(wave.Since);
            var r = wave.Radius + 14f;
            batch.Draw(pixel, wave.Center.ToXna(), null, Color.White, 0f, new XnaVector2(0.5f), new XnaVector2(2f * r, r), SpriteEffects.None, 0f);
        }
        batch.End();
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
        foreach (var w in _waves) w.Mask?.Dispose();
    }
}
