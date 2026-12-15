using DiabloDefenceRemastered.Core.Art;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>낙하 예고는 유닛 아래, 발광 균열과 분출은 가림 버퍼를 읽어 빛 합성 뒤에 그린다.</summary>
public sealed class MeteorArt : IDisposable
{
    public const string ImpactId = "fx_meteor_explode";
    public const string FissureId = RotAcidMotion.LavaId;
    public const float RockRadius = 35f, RockLift = 34f;
    private const float Lean = 0.29f;
    private readonly Effect _effect;
    private readonly MeteorRockMesh? _mesh;
    private readonly Texture3D? _ownedNoise;
    private Texture2D _pixel = null!;
    private readonly List<Layer> _ground = new(4), _fissures = new(4), _air = new(8);
    private readonly List<Rock> _rocks = new(28);
    private const float SmokeLife = 1.85f;
    private readonly record struct Impact(Vector2 Foot, float Radius, int Tick, uint Seed);
    private readonly List<Impact> _impacts = new(4);

    public void ClearImpacts() => _impacts.Clear();
    private readonly record struct Layer(string Technique, Vector2 Foot, Vector2 Center, Vector2 Size, float Progress, float Seed, float Alpha, float TickAge = 0f);
    private readonly record struct Rock(Vector2 Foot, float Height, float Radius, float Spin, float Alpha, float Heat, uint Key, bool Fragment = false);

    public bool HasGround => _ground.Count > 0;
    public static bool IsTarget(Projectile p) => !p.Removed && p.Def.Id == "pj_meteor";

    private MeteorArt(GraphicsDevice device, Effect effect, Texture3D? noise, IAppLog log)
    {
        _effect = effect;
        if (noise is null) _ownedNoise = VolumeFireArt.NoiseTexture(device);
        _effect.Parameters["NoiseVolume"].SetValue(noise ?? _ownedNoise!);
        _mesh = MeteorRockMesh.TryLoad(device, log);
    }

    public static MeteorArt? TryLoad(GraphicsDevice device, Texture3D? noise, IAppLog log)
    {
        try
        {
            var effect = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "Meteor.mgfxo")));
            var art = new MeteorArt(device, effect, noise, log);
            log.Info("METEOR shader=on procedural");
            return art;
        }
        catch (Exception e)
        {
            log.Info($"METEOR shader=off reason=\"{e.Message}\"");
            return null;
        }
    }

    public void Begin(Texture2D pixel, Texture2D? rockSurface)
    {
        _pixel = pixel;
        _effect.Parameters["StoneTexture"].SetValue(rockSurface ?? pixel);
        _effect.Parameters["HasStone"].SetValue(rockSurface is null ? 0f : 1f);
        _ground.Clear();
        _fissures.Clear();
        _air.Clear();
        _rocks.Clear();
    }

    // 운석·불씨·광원이 같은 가속 궤도를 쓴다. 실제 폭발 중심은 움직이지 않는다.
    public static Vector2 FallOffset(float height, float progress)
    {
        var t = Math.Clamp(progress, 0f, 1f);
        return new Vector2(-Lean * (1f - t), -(1f - t) * (1f + 0.61f * t)) * height;
    }

    public void AddProjectile(Projectile p, float interpolation)
    {
        if (!IsTarget(p) || p.Def.Fall is not { } fall || p.Duration <= 0f || !float.IsFinite(p.Duration)) return;
        var age = Math.Max(0f, p.Age + interpolation * World.Dt);
        var t = Math.Clamp(age / p.Duration, 0f, 1f);
        var foot = Vector2.Lerp(p.PrevPos, p.Pos, interpolation);
        var radius = p.ExplodeRadius > 0f ? p.ExplodeRadius : 70f;
        var key = StableHash.Of((uint)p.Id.Slot, (uint)p.Id.Gen, 77u);
        var seed = StableHash.ToUnit(key);
        var fade = Math.Clamp(age / 0.08f, 0f, 1f);
        _ground.Add(new("Target", foot, foot, new Vector2(2.2f, 1.1f) * radius, t, seed, fade));
        var delta = FallOffset(fall.Height, t);
        var lift = RockLift * fall.Scale - delta.Y;
        var r = RockRadius * fall.Scale;
        var origin = foot + new Vector2(delta.X, 0f);
        var center = origin - Vector2.UnitY * lift;
        _air.Add(new("Plume", foot, center - new Vector2(0.9f, 2.45f) * r, new Vector2(5.4f, 7.7f) * r, t, seed, fade));
        _rocks.Add(new(origin, lift, r, age * (2.2f + seed * 1.35f), fade, 0.58f + 0.42f * t, key));
    }

    // 무덤지기가 내려찍을 때 튀는 돌도 돌 표면과 깊이 판정을 공유한다. 열기와 발광은 없다.
    internal bool AddEarth(Vector2 foot, float height, float radius, float spin, float alpha, uint seed)
    {
        if (_mesh is null) return false;
        _rocks.Add(new(foot, height, radius, spin, alpha, 0f, seed, Fragment: true));
        return true;
    }

    public void AddLights(WorldFrame frame)
    {
        // 이 단계에는 낙하 중인 본체만 수집되어 있다. 착탄 파편은 이후 공중 층에서 수집한다.
        foreach (var rock in _rocks)
            frame.ShortLights.Add(new PointLight(rock.Foot, rock.Radius * 5.8f, new Rgb(255, 141, 46),
                rock.Heat * rock.Alpha * 0.86f, rock.Height));
    }

    public float AddGround(Hazard hazard, Vector2 pos, float interpolation, bool hasMask)
    {
        // 가림 버퍼가 없으면 벽과 캐릭터가 덮을 수 있게 먼저 그린다.
        var layers = hasMask ? _fissures : _ground;
        var age = hazard.Age + interpolation * World.Dt;
        var t = hazard.Duration > 0f ? Math.Clamp(age / hazard.Duration, 0f, 1f) : hazard.Progress;
        // HazardsSystem은 타격 직후 NextTickIn에서 한 틱을 뺀다. 첫 타격 전에는 발광하지 않는다.
        var tickAge = hazard.Age <= 0f ? 1f : Math.Max(0f, hazard.TickInterval - hazard.NextTickIn - (1f - interpolation) * World.Dt);
        // 실제 장판 판정은 월드 좌표의 원이다. 원근은 셰이더에서 돌판에만 준다.
        var seed = StableHash.ToUnit(hazard.Id.Key);
        layers.Add(new("Crater", pos, pos, new Vector2(4.6f * hazard.Radius), t, seed, 1f, tickAge));
        _air.Add(new("Vapor", pos, pos - Vector2.UnitY * (0.55f * hazard.Radius),
            new Vector2(2.95f, 3.35f) * hazard.Radius, t, seed, 1f));
        return Math.Min(tickAge / 0.06f, Math.Max(0f, (0.38f - tickAge) / 0.32f));
    }

    public void AddIgnitions(WorldFrame frame, Hazard lava, float interpolation, VolumeFireArt? fire)
    {
        foreach (var acid in frame.World.Hazards.Items)
        {
            if (!RotAcidMotion.TryIgnition(acid, lava, interpolation, out var foot, out var age)) continue;
            var seed = StableHash.ToUnit(StableHash.Of(acid.Id.Key, lava.Id.Key));
            var r = Math.Min(acid.Radius, lava.Radius) * (0.85f + 0.20f * seed);
            if (age < 0.42f)
            {
                _air.Add(new("Ignition", foot, foot - Vector2.UnitY * (0.60f * r),
                    new Vector2(3.2f, 2.7f) * r, age / 0.42f, seed, 1f));
                var flash = 1f - age / 0.42f;
                frame.ShortLights.Add(new PointLight(foot, r * 2.9f, new Rgb(255, 176, 48), flash * flash * 0.86f, 14f));
            }
            fire?.AddAcidSparks(foot, r, age, seed);
            var t = age / 0.82f;
            var center = foot + new Vector2((seed - 0.5f) * t, -0.48f - t * 1.18f) * r;
            _air.Add(new("Smoke", foot, center, new Vector2(3.5f, 2.85f) * r, t, seed, 0.86f));
        }
    }

    public bool AddImpact(ActiveFx fx, float age, VolumeFireArt? fire)
    {
        if (fx.Event.Def.Id != ImpactId) return false;
        var t = Math.Clamp(age / Math.Max(fx.Life, World.Dt), 0f, 1f);
        var radius = fx.Event.Radius > 0f ? fx.Event.Radius : 90f * fx.Scale;
        var foot = fx.Event.Pos;
        var seed = StableHash.Of((uint)fx.Event.Tick, BitConverter.SingleToUInt32Bits(foot.X), BitConverter.SingleToUInt32Bits(foot.Y));
        fire?.AddMeteorSparks(foot, radius, age, StableHash.ToUnit(seed));
        _air.Add(new("Impact", foot, foot - Vector2.UnitY * (0.60f * radius),
            new Vector2(3.2f, 2.7f) * radius, t, StableHash.ToUnit(seed), 1f));

        // 한 번 수집한 충돌은 폭발 효과가 끝난 뒤에도 파편과 연기가 남는다.
        foreach (var impact in _impacts)
            if (impact.Tick == fx.Event.Tick && impact.Foot == foot) return true;
        _impacts.Add(new Impact(foot, radius, fx.Event.Tick, seed));
        return true;
    }

    private void AddAftermath(float time)
    {
        for (int n = _impacts.Count - 1; n >= 0; n--)
        {
            var impact = _impacts[n];
            var age = time - impact.Tick * World.Dt;
            if (age < -World.Dt || age >= SmokeLife)
            {
                _impacts.RemoveAt(n);
                continue;
            }
            var t = Math.Clamp(age / SmokeLife, 0f, 1f);
            var seed = StableHash.ToUnit(impact.Seed);
            var center = impact.Foot + new Vector2((seed - 0.5f) * t, -0.48f - t * 1.18f) * impact.Radius;
            _air.Add(new("Smoke", impact.Foot, center, new Vector2(3.5f, 2.85f) * impact.Radius, t, seed, 1f));
            if (age < 1.55f) AddFragments(impact, age);
        }
    }

    private void AddFragments(Impact impact, float age)
    {
        const uint large = 9, small = 16;
        for (uint i = 0; i < large + small; i++)
        {
            var key = StableHash.Of(impact.Seed, i);
            float R(uint salt) => StableHash.ToUnit(StableHash.Of(key, salt));
            var chip = i >= large;
            var t = age - R(0) * 0.074f;
            var life = chip ? 0.60f + R(6) * 0.42f : 1.12f + R(6) * 0.34f;
            if (t <= 0f || t >= life) continue;
            var angle = ((chip ? i - large : i) + R(1) * 0.86f) * MathF.Tau / (chip ? small : large);
            var flight = chip ? 0.21f + R(2) * 0.21f : 0.48f + R(2) * 0.28f;
            var rad = impact.Radius * (chip ? 0.016f + R(3) * 0.023f : 0.054f + R(3) * 0.064f);
            // 착지 뒤에는 반발 계수만큼 비행 시간이 줄고 지면 마찰로 수평 속도가 감쇠한다.
            var bounce = flight * (chip ? 0.26f : 0.36f);
            var after = Math.Max(0f, t - flight);
            var up = t < flight ? t * (flight - t) : after * Math.Max(0f, bounce - after);
            var height = rad * 0.75f + impact.Radius * 9f * up;
            var range = impact.Radius * ((chip ? 1.24f : 0.92f) + 0.72f * R(4));
            var slide = (1f - MathF.Exp(-8f * after)) * 0.17f;
            var dist = range * (Math.Min(1f, t / flight) + slide);
            var at = impact.Foot + new Vector2(MathF.Cos(angle), MathF.Sin(angle) * 0.5f) * dist;
            var spin = (Math.Min(t, flight) + Math.Min(bounce, after) * 0.58f) * (9f + R(5) * 11f);
            var fade = Math.Clamp(t / 0.04f, 0f, 1f) * Math.Clamp((life - t) / 0.28f, 0f, 1f);
            var heat = Math.Clamp(1.1f - t / life, 0.1f, 1f);
            _rocks.Add(new(at, height, rad, spin, fade, heat, key, Fragment: true));
        }
    }

    public void DrawGround(SpriteBatch batch, Matrix world, Int2 size)
    {
        _effect.Parameters["Occlude"].SetValue(0f);
        Draw(batch, world, size, _ground);
    }

    public void DrawFissures(SpriteBatch batch, Matrix world, Int2 size, Texture2D ground, Vector2 camera, Vector2 viewSize)
    {
        if (_fissures.Count == 0) return;
        var p = _effect.Parameters;
        p["Occlude"].SetValue(1f);
        p["GroundTexture"].SetValue(ground);
        p["Camera"].SetValue(camera.ToXna());
        p["ViewSize"].SetValue(viewSize.ToXna());
        Draw(batch, world, size, _fissures);
    }

    public void DrawAir(SpriteBatch batch, Matrix world, Int2 size, IsoMath? iso, DepthStencilState? depth, float time,
        Texture2D? ground, Vector2 camera, Vector2 viewSize, Vector2 heroFoot, Texture2D? rockSurface)
    {
        AddAftermath(time);
        if (_air.Count == 0 && _rocks.Count == 0) return;
        var p = _effect.Parameters;
        p["Time"].SetValue(time);
        p["Occlude"].SetValue(ground is null ? 0f : 1f);
        if (ground is not null) p["GroundTexture"].SetValue(ground);
        p["Camera"].SetValue(camera.ToXna());
        p["ViewSize"].SetValue(viewSize.ToXna());
        p["HeroFoot"].SetValue(heroFoot.ToXna());
        if (_mesh is null || iso is null)
        {
            foreach (var r in _rocks)
                _air.Add(new("Core", r.Foot, r.Foot - Vector2.UnitY * r.Height, new Vector2(r.Radius * 2.2f), r.Heat, StableHash.ToUnit(r.Key), r.Alpha));
        }
        Draw(batch, world, size, _air);
        if (_mesh is null || iso is null || _rocks.Count == 0) return;
        _mesh.Clear();
        foreach (var r in _rocks)
            _mesh.AddRock(IceShardMesh.ToIso(iso.Value, r.Foot, r.Height), r.Radius / MeteorRockMesh.PxPerIsoUnit, r.Key, r.Spin, r.Alpha, r.Heat, r.Fragment);
        _mesh.Draw(batch.GraphicsDevice, world * Matrix.CreateOrthographicOffCenter(0, size.X, size.Y, 0, 0, -1), iso.Value, depth, time, rockSurface ?? _pixel);
    }

    private void Draw(SpriteBatch batch, Matrix world, Int2 size, List<Layer> layers)
    {
        if (layers.Count == 0) return;
        var p = _effect.Parameters;
        p["MatrixTransform"].SetValue(world * Matrix.CreateOrthographicOffCenter(0, size.X, size.Y, 0, 0, -1));
        batch.Begin(SpriteSortMode.Immediate, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, _effect);
        foreach (var layer in layers)
        {
            _effect.CurrentTechnique = _effect.Techniques[layer.Technique];
            p["Progress"].SetValue(layer.Progress);
            p["TickAge"].SetValue(layer.TickAge);
            p["Seed"].SetValue(layer.Seed);
            p["FootY"].SetValue(layer.Foot.Y);
            batch.Draw(_pixel, (layer.Center - layer.Size * 0.5f).ToXna(), null, Color.White * layer.Alpha,
                0f, XnaVector2.Zero, new XnaVector2(layer.Size.X / _pixel.Width, layer.Size.Y / _pixel.Height), SpriteEffects.None, 0f);
        }
        batch.End();
    }

    public void Dispose()
    {
        _mesh?.Dispose();
        _effect.Dispose();
        _ownedNoise?.Dispose();
    }
}
