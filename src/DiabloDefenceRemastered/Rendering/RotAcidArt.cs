using DiabloDefenceRemastered.Core.Art;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;
using XnaVector4 = Microsoft.Xna.Framework.Vector4;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>로트피스트 부식액. 주변 조명에 젖은 표면이 반사되고, 착탄 지점에 약한 점광원이 남는다.</summary>
internal sealed class RotAcidArt(Effect effect, Texture3D noise) : IDisposable
{
    private readonly record struct Pool(Vector2 Pos, float Radius, float Age, float Fade, float Seed);
    private readonly record struct Drop(Vector2 Foot, float Height, float Radius, float Angle, float Stretch, float Seed, float Alpha);
    private readonly List<Pool> _pools = new(10);
    private readonly XnaVector4[] _field = new XnaVector4[10];   // RotAcid.fx의 Pools와 같은 크기
    private readonly XnaVector4[] _flow = new XnaVector4[10];
    private readonly List<Drop> _drops = new(96);
    private static readonly Rgb PoolColor = new(151, 139, 68);

    public static RotAcidArt? TryLoad(GraphicsDevice device, IAppLog log)
    {
        Effect? shader = null;
        try
        {
            shader = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "RotAcid.mgfxo")));
            var art = new RotAcidArt(shader, VolumeFireArt.NoiseTexture(device));
            log.Info("ROTACID shader=on");
            return art;
        }
        catch (Exception e)
        {
            shader?.Dispose();
            log.Info($"ROTACID shader=off fallback=sprites reason=\"{e.Message}\"");
            return null;
        }
    }

    public void Begin()
    {
        _pools.Clear();
        _drops.Clear();
    }

    public bool AddPool(WorldFrame frame, Hazard h, Vector2 pos, float age)
    {
        if (h.Effect?.Id != RotAcidMotion.PoolId) return false;
        var seed = StableHash.ToUnit(StableHash.Of(h.Id.Key, (uint)h.SpawnTick));
        var fade = Math.Clamp(h.TimeLeft / 0.42f, 0f, 1f);
        _pools.Add(new Pool(pos, h.Radius, age, fade, seed));
        var impact = Math.Clamp(1f - age / 0.32f, 0f, 1f);
        frame.ShortLights.Add(new PointLight(pos, h.Radius * 1.3f + 14f, PoolColor,
            (0.064f + 0.115f * impact) * fade, 9f + impact * 12f));

        if (age < 0.44f) AddBurst(h.Id.Key, pos, h.Radius, age, seed, 7 + (int)(seed * 6f));
        return true;
    }

    /// <summary>기생체가 뱉은 독이 터진 자리와 알이 떨어지거나 터진 자리. 장판 없이 잔방울만 튄다.</summary>
    public void AddSplats(IEnumerable<FxSystem.Splat> splats, float tick)
    {
        foreach (var s in splats)
        {
            var age = (tick - s.Tick) * World.Dt;
            if (age is < 0f or >= 0.44f) continue;
            var key = StableHash.Of((uint)s.Tick, (uint)(int)s.Pos.X, (uint)(int)s.Pos.Y);
            AddBurst(key, s.Pos, 21f * s.Size, age, StableHash.ToUnit(key), (int)(10f * s.Size));
        }
    }

    // 한쪽으로 더 많이 튀도록 방향과 거리를 착탄마다 바꾼다.
    private void AddBurst(uint key, Vector2 pos, float radius, float age, float seed, int count)
    {
        for (var i = 0; i < count; i++)
        {
            var u = StableHash.ToUnit(StableHash.Of(key, (uint)i));
            var t = Math.Clamp(age / (0.23f + 0.21f * u), 0f, 1f);
            if (t >= 1f) continue;
            var a = seed * MathF.Tau + (i + u * 0.7f) * 2.4f;
            var offset = new Vector2(MathF.Cos(a), MathF.Sin(a) * 0.72f) * (radius * (0.34f + 0.69f * u) * t);
            var z = (8f + 16f * u) * (4f * t * (1f - t));
            _drops.Add(new Drop(pos + offset, z, 1.3f + 1.55f * u, a, 1.12f, u, 1f - t * t));
        }
    }

    public void AddGlob(WorldFrame frame, Projectile p, float interpolation, CarriedLightDef light)
    {
        var foot = Vector2.Lerp(p.PrevPos, p.Pos, interpolation);
        var speed = p.Vel.Length();
        var lag = Vector2.Distance(p.Pos, foot);
        var distance = Math.Max(0f, p.Age * speed - lag);
        var remaining = p.RangeLeft + lag;
        var spit = p.Def.Id == RotAcidMotion.SpitId;
        if (spit && distance < RotAcidMotion.SpitReach) return;   // 아직 입속을 지나는 중
        float HeightAt(float back) => spit ? RotAcidMotion.SpitHeight(distance - back, remaining + back, speed) : RotAcidMotion.Height(distance - back, remaining + back);
        var height = HeightAt(0f);
        var seed = StableHash.ToUnit(StableHash.Of(p.Id.Key, (uint)p.SpawnTick));
        var angle = MathF.Atan2(p.Vel.Y, p.Vel.X);
        var radius = p.Radius * 1.26f;
        frame.ShortLights.Add(new PointLight(foot, light.Radius, light.Color, light.Intensity, height));

        // 작은 방울도 앞서 지나간 궤적에서 떨어진다. 지면을 따라가는 입자는 남기지 않는다.
        for (var i = 7; i >= 1; i--)
        {
            var delay = i * (0.017f + 0.003f * i);
            var back = delay * speed;
            if (back > distance) continue;
            var wave = MathF.Sin((p.Age - delay) * 29f + seed * MathF.Tau);
            var z = HeightAt(back) - 190f * delay * delay;
            var trail = foot - p.Vel * delay + new Vector2(wave, -wave * 0.6f) * (i * 0.8f);
            _drops.Add(new Drop(trail, Math.Max(0f, z), radius * (0.72f - i * 0.086f) * (1f + wave * 0.21f), angle, 1.55f, seed, 1f - i * 0.09f));
        }
        _drops.Add(new Drop(foot, height, radius, angle, 1.16f, seed, 1f));
    }

    public void Draw(SpriteBatch batch, Texture2D pixel, Matrix world, Int2 size, Texture2D? ground, Texture2D light,
                     Vector2 camera, Vector2 viewSize, float time, RoomMesh? room, IsoMath? iso)
    {
        if (_pools.Count == 0 && _drops.Count == 0) return;
        var p = effect.Parameters;
        p["MatrixTransform"].SetValue(world * Matrix.CreateOrthographicOffCenter(0, size.X, size.Y, 0, 0, -1));
        p["Time"].SetValue(time);
        p["Camera"].SetValue(camera.ToXna());
        p["ViewSize"].SetValue(viewSize.ToXna());
        p["Occlude"].SetValue(ground is null ? 0f : 1f);
        if (ground is not null) p["GroundTexture"].SetValue(ground);
        if (room?.Heights is { } heights && iso is { } map)
        {
            p["HeightMap"].SetValue(heights);
            p["Iso"].SetValue(new XnaVector4(32f * map.N, map.H + 16f, map.N, room.HeightCells));
        }
        else p["Iso"].SetValue(XnaVector4.Zero);
        p["NoiseVolume"].SetValue(noise);
        p["LightTexture"].SetValue(light);
        batch.Begin(SpriteSortMode.Immediate, BlendState.AlphaBlend, SamplerState.LinearClamp, null, RasterizerState.CullNone, effect);
        effect.CurrentTechnique = effect.Techniques["Pool"];
        // 겹친 웅덩이의 안쪽 경계와 광택을 중복해서 그리지 않는다.
        for (var start = 0; start < _pools.Count; start += _field.Length)
        {
            var min = new Vector2(float.MaxValue);
            var max = new Vector2(float.MinValue);
            var count = Math.Min(_pools.Count - start, _field.Length);
            for (var i = 0; i < count; i++)
            {
                var pool = _pools[start + i];
                var margin = new Vector2(pool.Radius * 1.14f);
                min = Vector2.Min(min, pool.Pos - margin);
                max = Vector2.Max(max, pool.Pos + margin);
                _field[i] = new XnaVector4(pool.Pos.X, pool.Pos.Y, pool.Radius,
                    pool.Fade < 1f ? pool.Fade - 1f : RotAcidMotion.Spread(pool.Age, pool.Seed));
                var angle = pool.Seed * MathF.Tau;
                _flow[i] = new XnaVector4(MathF.Cos(angle), MathF.Sin(angle), MathF.Sin(5f * angle), MathF.Cos(7f * angle));
            }
            // 남는 칸은 같은 웅덩이를 반복한다. 방향이 0인 가짜 물길이 모든 위치를 채우지 않게 한다.
            Array.Fill(_field, _field[0], count, _field.Length - count);
            Array.Fill(_flow, _flow[0], count, _flow.Length - count);
            p["Pools"].SetValue(_field);
            p["Flows"].SetValue(_flow);
            BatchX.Centered(batch, pixel, (min + max) * 0.5f, max - min, Color.White);
        }
        batch.End();
        if (_drops.Count == 0) return;
        // 물방울마다 다른 값은 정점에 실어 꼬리와 튀는 방울까지 한 묶음으로 그린다.
        effect.CurrentTechnique = effect.Techniques["Glob"];
        batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, null, RasterizerState.CullNone, effect);
        foreach (var d in _drops)
        {
            var pos = d.Foot - new Vector2(0f, d.Height * RotAcidMotion.Projection);
            var span = 3f * d.Radius;
            batch.Draw(pixel, pos.ToXna(), null, new Color(d.Seed, 0.5f + 0.5f * MathF.Cos(d.Angle), 0.5f + 0.5f * MathF.Sin(d.Angle), d.Alpha), d.Angle,
                new XnaVector2(pixel.Width, pixel.Height) * 0.5f,
                new XnaVector2(span * d.Stretch / pixel.Width, span / pixel.Height), SpriteEffects.None,
                Math.Clamp(d.Foot.Y / 4096f, 0f, 1f));
        }
        batch.End();
    }

    public void Dispose()
    {
        effect.Dispose();
        noise.Dispose();
    }
}
