using System.Text.Json;
using DiabloDefenceRemastered.Core.Art;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Graphics.PackedVector;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>원화 없이 변형되는 불핵·외곽 불길·열기 메시를 그린다. 실제 투사체·폭발을 읽고 HDR·가중 OIT로 합성한다.</summary>
public sealed class FireballArt : IDisposable
{
    public const string ImpactId = "fx_fireball_explosion";
    private readonly Effect _effect;
    private readonly Texture3D _noise;
    private readonly Effect _composite;
    private readonly Texture2D _blackbody;
    private readonly IAppLog _log;
    private readonly VertexBuffer _flameMesh;
    private readonly IndexBuffer _indices;
    private readonly int _triangles;
    private readonly Settings _settings;
    private readonly List<Flame> _flames = new(96);
    private RenderTarget2D? _accum, _reveal, _scene;
    private bool _hdrUnavailable, _hdrLogged;
    private sealed record Settings(float Radius, float TrailLife, float TrailStep, float ImpactLife, int ImpactCount, int Capacity);
    // Physical = (바닥 X, 바닥 Y × 2, 높이 / cos30). 방 법선·광원과 같은 등각 물리 좌표다.
    private readonly record struct Flame(Vector3 Center, Vector3 Radii, Vector3 Flow, float Age, float Seed, float Kind, float Alpha);
    private static readonly BlendState Accumulate = new()
    {
        Name = "FireballOitAccumulation", ColorSourceBlend = Blend.One, ColorDestinationBlend = Blend.One,
        AlphaSourceBlend = Blend.One, AlphaDestinationBlend = Blend.One,
    };
    private static readonly BlendState Reveal = new()
    {
        Name = "FireballOitTransmittance", ColorSourceBlend = Blend.Zero, ColorDestinationBlend = Blend.InverseSourceAlpha,
        AlphaSourceBlend = Blend.Zero, AlphaDestinationBlend = Blend.InverseSourceAlpha,
    };
    private static readonly BlendState Emissive = new()
    {
        Name = "FireballHdrEmission", ColorSourceBlend = Blend.One, ColorDestinationBlend = Blend.One,
        AlphaSourceBlend = Blend.Zero, AlphaDestinationBlend = Blend.One,
    };

    private FireballArt(GraphicsDevice device, Effect effect, Effect composite, Settings settings, IAppLog log)
    {
        (_effect, _composite, _settings, _log) = (effect, composite, settings, log);
        _blackbody = BlackbodyLut.Create(device);
        // 선형 FP16의 절차적 3D 노이즈장. 픽셀 셰이더가 다층 주파수로 조회한다.
        const int noiseSize = 64;
        var noise = new HalfVector4[noiseSize * noiseSize * noiseSize];
        for (var i = 0; i < noise.Length; i++)
        {
            var r = StableHash.ToUnit(StableHash.Of(0xF17EBA11u, (uint)i));
            var g = StableHash.ToUnit(StableHash.Of(0xC01D5A17u, (uint)i));
            var b = StableHash.ToUnit(StableHash.Of(0xA5C0F10Eu, (uint)i));
            noise[i] = new HalfVector4(r, g, b, 1f);
        }
        _noise = new Texture3D(device, noiseSize, noiseSize, noiseSize, false, SurfaceFormat.HalfVector4);
        _noise.SetData(noise);
        const int rings = 12, sides = 24;
        var vertices = new VertexPositionNormalTexture[(rings + 1) * (sides + 1)];
        var indices = new short[rings * sides * 6];
        for (var y = 0; y <= rings; y++)
            for (var x = 0; x <= sides; x++)
            {
                var t = y / (float)rings;
                var angle = MathF.Tau * x / sides;
                static float Profile(float v) => MathF.Pow(Math.Max(0f, MathF.Sin(MathF.PI * Math.Clamp(v, 0f, 1f))), 0.7f) * (1.15f - v * 0.7f);
                var radial = Profile(t);
                var slope = (Profile(t + 0.001f) - Profile(t - 0.001f)) / 0.002f;
                var normal = XnaVector3.Normalize(new XnaVector3(-slope, 2f * MathF.Cos(angle), 2f * MathF.Sin(angle)));
                vertices[y * (sides + 1) + x] = new VertexPositionNormalTexture(
                    new XnaVector3(t * 2f - 1f, radial * MathF.Cos(angle), radial * MathF.Sin(angle)), normal, new XnaVector2(t, x / (float)sides));
            }
        var at = 0;
        for (var y = 0; y < rings; y++)
            for (var x = 0; x < sides; x++)
            {
                var a = y * (sides + 1) + x; var b = a + sides + 1;
                indices[at++] = (short)a; indices[at++] = (short)b; indices[at++] = (short)(a + 1);
                indices[at++] = (short)(a + 1); indices[at++] = (short)b; indices[at++] = (short)(b + 1);
            }
        _flameMesh = new VertexBuffer(device, VertexPositionNormalTexture.VertexDeclaration, vertices.Length, BufferUsage.WriteOnly);
        _flameMesh.SetData(vertices);
        _indices = new IndexBuffer(device, IndexElementSize.SixteenBits, indices.Length, BufferUsage.WriteOnly);
        _indices.SetData(indices);
        _triangles = indices.Length / 3;
    }

    public bool Ready => true;
    public bool HasVisibleCore => _flames.Exists(static f => f.Kind == 0f && f.Age > 0.04f);
    public static bool IsTarget(Projectile p) => !p.Removed && p.Def.Id == "pj_fireball";

    internal static float FlightAge(Projectile p, float interpolation) =>
        Math.Max(0f, p.Age - (1f - interpolation) * World.Dt);

    public static FireballArt? TryLoad(GraphicsDevice device, IAppLog log)
    {
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Assets", "own/effects/fireball/volume.json")));
            var root = document.RootElement;
            var settings = new Settings(root.GetProperty("core_radius").GetSingle(), root.GetProperty("trail_lifetime").GetSingle(),
                root.GetProperty("trail_step").GetSingle(), root.GetProperty("impact_duration").GetSingle(),
                root.GetProperty("impact_particles").GetInt32(), root.GetProperty("max_particles").GetInt32());
            if (!float.IsFinite(settings.Radius + settings.TrailLife + settings.TrailStep + settings.ImpactLife)
                || settings.Radius <= 0f || settings.TrailLife <= 0f || settings.TrailStep < World.Dt || settings.ImpactLife <= 0f
                || settings.ImpactCount is < 1 or > 64 || settings.Capacity is < 16 or > 1024)
                throw new InvalidDataException("파이어볼 부피·입자 설정이 잘못되었습니다");
            var effect = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "Fireball.mgfxo")));
            var composite = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "FireballComposite.mgfxo")));
            log.Info($"FIREBALL shader=on geometry=layered_mesh sprites=0 noise=procedural_64x64x64 height=projectile_light capacity={settings.Capacity}");
            return new FireballArt(device, effect, composite, settings, log);
        }
        catch (Exception e) { log.Info($"FIREBALL shader=off reason=\"{e.Message}\""); return null; }
    }

    public void Begin() => _flames.Clear();
    private static Vector3 Physical(Vector2 foot, float height) => new(foot.X, foot.Y * 2f, height / 0.8660254f);
    private static XnaVector3 ToXna(Vector3 value) => new(value.X, value.Y, value.Z);
    private static float EruptionHeight(float radius, float age)
    {
        var rise = Math.Clamp((age - 0.065f) / 0.14f, 0f, 1f);
        return Math.Clamp(radius * 1.15f, 52f, 96f) * (1f - (1f - rise) * (1f - rise));
    }

    public bool AddProjectile(Projectile p, float interpolation)
    {
        if (!IsTarget(p)) return false;
        if (_flames.Count >= _settings.Capacity) return true;
        var age = FlightAge(p, interpolation);
        var scale = p.Scale > 0f ? p.Scale : 1f;
        var foot = StaffLaunch.Pos(p, interpolation);
        var height = p.Def.Light?.Height ?? StaffLaunch.HandHeight;
        var seed = StableHash.ToUnit(StableHash.Of((uint)p.Id.Slot, (uint)p.Id.Gen));
        var flow = new Vector3(p.Vel.X, p.Vel.Y * 2f, 0f);
        flow = flow.LengthSquared() > 1e-6f ? Vector3.Normalize(flow) : Vector3.UnitX;
        var fade = Math.Clamp(age / 0.035f, 0f, 1f) * Math.Clamp(p.TimeLeft / 0.06f, 0f, 1f);
        var core = _settings.Radius * scale;
        var trailScale = MathF.Sqrt(_settings.Radius / 12f);
        _flames.Add(new Flame(Physical(foot, height), new Vector3(core * 1.1f, core * 0.78f, core * 0.85f), flow, age, seed * 53f, 0f, fade));
        var normal = new Vector2(-flow.Y, flow.X * 0.5f); // 물리 공간에서 진행축에 수직인 축을 등각 바닥에 투영
        var last = (int)(age / _settings.TrailStep);
        var first = Math.Max(0, last - (int)MathF.Ceiling(_settings.TrailLife / _settings.TrailStep));
        for (var i = first; i <= last && _flames.Count < _settings.Capacity; i++)
        {
            var particleAge = age - i * _settings.TrailStep;
            if (particleAge < 0f || particleAge >= _settings.TrailLife) continue;
            var k = particleAge / _settings.TrailLife;
            // 한 흐름을 따라 회전한다. 알마다 다른 방향으로 튀어 꼬리가 끊어지지 않게 한다.
            var roll = particleAge * 19f + seed * MathF.Tau;
            var curl = core * 0.26f * MathF.Sin(k * MathF.PI);
            var at = foot - p.Vel * particleAge + normal * (MathF.Sin(roll) * curl);
            var width = (3.5f + 6.5f * (1f - k)) * scale * trailScale;
            var length = (9f + new Vector2(p.Vel.X, p.Vel.Y * 2f).Length() * _settings.TrailStep * 0.45f) * scale * trailScale;
            _flames.Add(new Flame(Physical(at, height + particleAge * 26f + MathF.Cos(roll) * curl),
                new Vector3(length * (1f - k * 0.25f), width, width * (1.1f + k)), flow,
                particleAge, seed * 53f + i * 0.16f, 1f, fade * MathF.Pow(1f - k, 1.3f) * 0.85f));
        }
        return true;
    }

    public bool AddImpact(ActiveFx fx, float age)
    {
        // 입체 불 셰이더를 쓸 수 없으면 불타는 해골과 불비도 화염 메시로 터뜨린다.
        if (fx.Event.Def.Id != ImpactId && fx.Event.Def.Procedural is not (VolumeFireArt.DetonationEffect or AshRainArt.Burst or GraveArt.SkullImpact)) return false;
        if (age < 0f || age >= Math.Min(fx.Life, _settings.ImpactLife) || _flames.Count >= _settings.Capacity) return true;
        var radius = fx.Event.Radius > 0f ? fx.Event.Radius : 50f * fx.Scale;
        var seed = StableHash.Of((uint)fx.Event.Tick, BitConverter.SingleToUInt32Bits(fx.Event.Pos.X), BitConverter.SingleToUInt32Bits(fx.Event.Pos.Y));
        if (age >= 0.065f && age < 0.48f)
        {
            var k = age / 0.48f;
            var height = EruptionHeight(radius, age);
            var width = radius * (0.15f + 0.08f * Math.Clamp(age / 0.12f, 0f, 1f)) * (1f - k * 0.2f);
            var fade = Math.Clamp((0.48f - age) / 0.28f, 0f, 1f);
            // 세로축은 Flow 방향이다. 바닥 접점을 유지하며 몬스터 몸 높이까지 솟는다.
            _flames.Add(new Flame(Physical(fx.Event.Pos, 2f + height * 0.5f), new Vector3(Math.Max(1f, height / (2f * 0.8660254f)), width, width),
                Vector3.UnitZ, age, StableHash.ToUnit(seed) * 53f, 0f,
                Math.Clamp((age - 0.065f) / 0.035f, 0f, 1f) * MathF.Pow(fade, 1.2f) * 0.65f));
        }
        // 중심 불기둥 뒤로 불길 여섯 가닥이 시차를 두고 올라가며 흩어진다.
        for (var i = 0; i < 6 && _flames.Count < _settings.Capacity; i++)
        {
            var noise = StableHash.ToUnit(StableHash.Of(seed, (uint)i, 4u));
            var t = age - 0.09f - noise * 0.035f;
            var life = 0.26f + noise * 0.07f;
            if (t < 0f || t >= life) continue;
            var k = t / life;
            var angle = noise * MathF.Tau;
            var direction = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            var foot = fx.Event.Pos + new Vector2(direction.X, direction.Y * 0.5f) * radius * (0.08f + k * 0.16f);
            var height = 5f + Math.Clamp(radius * 1.15f, 52f, 96f) * k * 0.85f;
            var width = radius * (0.10f + noise * 0.045f) * (1f - k * 0.35f);
            _flames.Add(new Flame(Physical(foot, height), new Vector3(width * (2.1f + k), width * 0.7f, width * 0.7f),
                Vector3.Normalize(new Vector3(direction * 0.15f, 1f)), t, noise * 53f, 2f,
                Math.Clamp(t / 0.025f, 0f, 1f) * MathF.Pow(1f - k, 1.3f) * 0.70f));
        }
        // 먼저 낮고 넓게 터지는 압력 전면. 둥근 고리 대신 서로 겹치는 불덩이가 바깥으로 밀린다.
        for (var i = 0; i < _settings.ImpactCount && _flames.Count < _settings.Capacity; i++)
        {
            var noise = StableHash.ToUnit(StableHash.Of(seed, (uint)i));
            var particleAge = age - noise * 0.012f;
            var life = 0.16f + noise * 0.05f;
            if (particleAge < 0f || particleAge >= life) continue;
            var k = particleAge / life;
            var angle = (i + noise * 0.6f) / _settings.ImpactCount * MathF.Tau;
            var direction = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            var expansion = 1f - (1f - k) * (1f - k);
            var spread = radius * (0.04f + expansion * (0.57f + noise * 0.10f));
            var foot = fx.Event.Pos + new Vector2(direction.X, direction.Y * 0.5f) * spread;
            var height = 3f + radius * 0.12f * MathF.Sin(k * MathF.PI);
            var size = radius * (0.20f + noise * 0.06f) * (1f + k * 0.35f);
            _flames.Add(new Flame(Physical(foot, height), new Vector3(size * 1.5f, size, size * 0.40f),
                Vector3.Normalize(new Vector3(direction, 0.10f)), particleAge,
                noise * 53f, 5f, Math.Clamp(particleAge / 0.012f, 0f, 1f) * MathF.Pow(1f - k, 1.1f) * 0.88f));
        }
        // 지면 확산이 잦아들 때 넓은 불길이 말려 올라와, 중심이 가느다란 막대로만 남지 않게 한다.
        for (var i = 0; i < _settings.ImpactCount && _flames.Count < _settings.Capacity; i++)
        {
            var noise = StableHash.ToUnit(StableHash.Of(seed, (uint)i, 5u));
            var t = age - 0.09f - noise * 0.035f;
            var life = 0.28f + noise * 0.06f;
            if (t < 0f || t >= life) continue;
            var k = t / life;
            var angle = (i + noise) / _settings.ImpactCount * MathF.Tau;
            var direction = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            var foot = fx.Event.Pos + new Vector2(direction.X, direction.Y * 0.5f) * radius * (0.10f + k * 0.32f);
            var height = radius * (0.10f + 0.28f * MathF.Sin(k * MathF.PI));
            var size = radius * (0.14f + noise * 0.06f) * (1f + k * 0.3f);
            _flames.Add(new Flame(Physical(foot, height), new Vector3(size * 1.65f, size * 0.72f, size * 0.85f),
                Vector3.Normalize(new Vector3(direction * 0.5f, 1f)), t, noise * 53f, 2f,
                Math.Clamp(t / 0.035f, 0f, 1f) * MathF.Pow(1f - k, 1.5f) * 0.65f));
        }
        // 높이를 가진 연기와 불티를 별도 메시로 그린다.
        for (var i = 0; i < 8 && _flames.Count < _settings.Capacity; i++)
        {
            var noise = StableHash.ToUnit(StableHash.Of(seed, (uint)i, 2u));
            var t = age - 0.015f;
            var life = 0.18f + noise * 0.14f;
            if (t < 0f || t >= life) continue;
            var angle = noise * MathF.Tau;
            var direction = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            var foot = fx.Event.Pos + new Vector2(direction.X, direction.Y * 0.5f) * (radius * (2f + noise) * t);
            var height = 3f + Math.Max(0f, radius * (1f + noise) * t - 90f * t * t);
            _flames.Add(new Flame(Physical(foot, height), new Vector3(2.8f, 0.42f, 0.42f),
                Vector3.Normalize(new Vector3(direction, 1f - t * 4f)), t, noise * 53f, 4f, (1f - t / life) * 0.85f));
        }
        for (var i = 0; i < 5 && _flames.Count < _settings.Capacity; i++)
        {
            var noise = StableHash.ToUnit(StableHash.Of(seed, (uint)i, 3u));
            var t = age - 0.07f - noise * 0.04f;
            if (t < 0f) continue;
            var k = t / 0.40f;
            var angle = noise * MathF.Tau;
            var foot = fx.Event.Pos + new Vector2(MathF.Cos(angle), MathF.Sin(angle) * 0.5f) * radius * t;
            var size = radius * (0.18f + t * 0.35f);
            _flames.Add(new Flame(Physical(foot, radius * (0.18f + t * 0.65f)), new Vector3(size * 1.4f, size, size),
                Vector3.UnitZ, t, noise * 53f, 3f, Math.Clamp(t / 0.06f, 0f, 1f) * Math.Max(0f, 1f - k) * 0.24f));
        }
        return true;
    }

    public void AddProjectileLights(WorldFrame f, Projectile p, float interpolation)
    {
        if (p.Def.Light is not { } light) return;
        var at = StaffLaunch.Pos(p, interpolation);
        var age = FlightAge(p, interpolation);
        var scale = p.Scale > 0f ? p.Scale : 1f;
        var fade = Math.Clamp(age / 0.055f, 0f, 1f) * Math.Clamp(p.TimeLeft / 0.06f, 0f, 1f);
        var breath = 0.91f + 0.06f * MathF.Sin(age * 17f + p.Id.Slot) + 0.03f * MathF.Sin(age * 31f + p.Id.Gen);
        var radius = light.Radius * scale;
        f.ShortLights.Add(new PointLight(at, radius, light.Color, light.Intensity * 0.36f * fade * breath, light.Height));
        // 뜨거운 머리와 식어 가는 꼬리를 분리한다. 발사 직후에는 지나온 거리까지만 비춘다.
        var tail = Math.Min(p.Vel.Length() * age, 43f * scale);
        if (tail > 0f)
            f.ShortLights.Add(new PointLight(at - MathX.NormalizeOr(p.Vel, Vector2.UnitX) * tail, radius * 0.59f,
                new Rgb(255, 87, 24), light.Intensity * 0.16f * fade * Math.Min(1f, tail / 24f), light.Height * 0.72f));
    }

    public bool AddImpactLights(WorldFrame f, ActiveFx fx, float interpolation)
    {
        if (fx.Event.Def.Id != ImpactId || fx.Event.Def.Light is not { } light) return false;
        var age = (f.StageTick - fx.Event.Tick + interpolation) * World.Dt;
        var duration = light.Duration ?? _settings.ImpactLife;
        if (age < 0f || age >= duration) return true;
        var progress = age / Math.Max(0.01f, duration);
        // 착탄 순간의 빛은 손 높이에서 바닥 쪽으로 가라앉고, 솟는 불길과 잔열은 VolumeFireArt가 이어받는다.
        var fade = Math.Clamp(age / 0.025f, 0f, 1f) * MathF.Exp(-5f * progress) * (1f - progress);
        var impactRadius = fx.Event.Radius > 0f ? fx.Event.Radius : 50f * fx.Scale;
        var open = Math.Clamp(age / 0.10f, 0f, 1f);
        var radius = impactRadius * light.RadiusMul * (0.85f + 0.28f * open);
        f.ShortLights.Add(new PointLight(fx.Event.Pos, radius, light.Color, light.Intensity * fade,
            StaffLaunch.HandHeight * (1f - open) + 9f * open));
        return true;
    }

    public void Draw(SpriteBatch batch, Matrix world, Int2 size, IsoMath? iso, DepthStencilState? depth,
        RenderTarget2D target, Texture2D? ground, Vector2 camera, Vector2 viewSize)
    {
        if (_flames.Count == 0) return;
        var device = batch.GraphicsDevice;
        if (!EnsureTargets(device, size)) throw new InvalidOperationException("파이어볼 FP16 합성 버퍼를 만들지 못했습니다. 로그를 확인하세요.");
        var accum = _accum!; var reveal = _reveal!;
        // 먼저 배경 사본을 읽는 열기 메시를 그리고, 그 위에 불핵·불길을 합성한다.
        var full = new Microsoft.Xna.Framework.Rectangle(0, 0, size.X, size.Y);
        device.SetRenderTarget(_scene);
        batch.Begin(SpriteSortMode.Deferred, BlendState.Opaque, SamplerState.PointClamp);
        batch.Draw(target, full, Color.White); batch.End();
        device.SetRenderTarget(target);
        _effect.Parameters["SceneTexture"]?.SetValue(_scene);
        DrawMeshes(device, world, size, iso, DepthStencilState.None, 4f, ground, camera, viewSize);
        device.SetRenderTarget(_scene);
        batch.Begin(SpriteSortMode.Deferred, BlendState.Opaque, SamplerState.PointClamp);
        batch.Draw(target, full, Color.White); batch.End();
        _composite.Parameters["SceneTexture"]?.SetValue(_scene);
        var renderSize = new Int2(accum.Width, accum.Height);
        device.SetRenderTarget(accum); device.Clear(Color.Transparent);
        DrawMeshes(device, world, renderSize, iso, DepthStencilState.None, 2f, ground, camera, viewSize);
        device.SetRenderTarget(reveal); device.Clear(Color.White);
        DrawMeshes(device, world, renderSize, iso, DepthStencilState.None, 3f, ground, camera, viewSize);
        _composite.Parameters["RevealTexture"]?.SetValue(reveal);
        _composite.CurrentTechnique = _composite.Techniques["Resolve"];
        device.SetRenderTarget(target);
        _composite.Parameters["MatrixTransform"]?.SetValue(Matrix.CreateOrthographicOffCenter(0, size.X, size.Y, 0, 0, -1));
        batch.Begin(SpriteSortMode.Deferred, BlendState.Opaque, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, _composite);
        batch.Draw(accum, new Microsoft.Xna.Framework.Rectangle(0, 0, size.X, size.Y), Color.White); batch.End();
    }

    private void DrawMeshes(GraphicsDevice device, Matrix world, Int2 size, IsoMath? iso, DepthStencilState? depth,
        float pass, Texture2D? ground, Vector2 camera, Vector2 viewSize)
    {
        _effect.Parameters["MatrixTransform"]?.SetValue(world * Matrix.CreateOrthographicOffCenter(0, size.X, size.Y, 0, 0, -1));
        _effect.Parameters["Depth3D"]?.SetValue(iso is null ? 0f : 1f);
        _effect.Parameters["IsoN"]?.SetValue((float)(iso?.N ?? 1)); _effect.Parameters["IsoH16"]?.SetValue((iso?.H ?? 0) + 16f);
        _effect.Parameters["OitPass"]?.SetValue(pass); _effect.Parameters["UseGround"]?.SetValue(iso is null || ground is null ? 0f : 1f);
        if (ground is not null) _effect.Parameters["GroundTexture"]?.SetValue(ground);
        _effect.Parameters["Camera"]?.SetValue(new XnaVector2(camera.X, camera.Y)); _effect.Parameters["ViewSize"]?.SetValue(new XnaVector2(viewSize.X, viewSize.Y));
        _effect.CurrentTechnique = _effect.Techniques[pass == 4f ? "Heat" : "Fireball"];
        device.BlendState = pass is 0f or 4f ? BlendState.AlphaBlend : pass == 2f ? Accumulate : pass == 3f ? Reveal : Emissive;
        device.DepthStencilState = depth ?? DepthStencilState.None; device.RasterizerState = RasterizerState.CullNone;
        _effect.Parameters["NoiseVolume"]?.SetValue(_noise);
        _effect.Parameters["BlackbodyTexture"]?.SetValue(_blackbody);
        device.SetVertexBuffer(_flameMesh); device.Indices = _indices;
        foreach (var flame in _flames)
        {
            if (pass == 4f && (flame.Kind is not (0f or 2f or 5f) || flame.Kind != 0f && flame.Age >= 0.12f)) continue;
            _effect.Parameters["Center"]?.SetValue(ToXna(flame.Center)); _effect.Parameters["Radii"]?.SetValue(ToXna(flame.Radii));
            _effect.Parameters["Flow"]?.SetValue(ToXna(flame.Flow)); _effect.Parameters["FlowAge"]?.SetValue(flame.Age);
            _effect.Parameters["Seed"]?.SetValue(flame.Seed); _effect.Parameters["Kind"]?.SetValue(flame.Kind); _effect.Parameters["Opacity"]?.SetValue(flame.Alpha);
            var firstLayer = pass == 4f ? 2 : flame.Kind == 0f ? 0 : 1;
            var lastLayer = pass == 4f ? 2 : 1;
            for (var layer = firstLayer; layer <= lastLayer; layer++)
            {
                _effect.Parameters["Shell"]?.SetValue((float)layer);
                _effect.CurrentTechnique.Passes[0].Apply();
                device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, _triangles);
            }
        }
        device.SetVertexBuffer(null); device.Indices = null;
    }

    private bool EnsureTargets(GraphicsDevice device, Int2 size)
    {
        if (_hdrUnavailable) return false;
        var w = Math.Max(1, size.X); var h = Math.Max(1, size.Y);
        if (_accum?.Width == w && _accum.Height == h) return true;
        DisposeTargets();
        try
        {
            _accum = new RenderTarget2D(device, w, h, false, SurfaceFormat.HalfVector4, DepthFormat.None);
            _reveal = new RenderTarget2D(device, w, h, false, SurfaceFormat.HalfVector4, DepthFormat.None);
            _scene = new RenderTarget2D(device, w, h, false, SurfaceFormat.HalfVector4, DepthFormat.None);
            if (!_hdrLogged) { _log.Info("FIREBALL hdr=HalfVector4 oit=weighted_blended pixel_raymarch=off layers=core+flame+heat blackbody=planck fresnel=schlick resolution=full sprites=0"); _hdrLogged = true; }
            return true;
        }
        catch (Exception e)
        {
            DisposeTargets(); _hdrUnavailable = true; _log.Info($"FIREBALL hdr=off allocation=failed reason=\"{e.Message}\""); return false;
        }
    }

    private void DisposeTargets()
    {
        _accum?.Dispose(); _reveal?.Dispose(); _scene?.Dispose(); _accum = _reveal = _scene = null;
    }
    public void Dispose()
    {
        DisposeTargets(); _noise.Dispose(); _flameMesh.Dispose(); _indices.Dispose(); _effect.Dispose(); _composite.Dispose(); _blackbody.Dispose();
    }
}
