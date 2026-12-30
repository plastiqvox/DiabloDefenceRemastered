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
    /// <summary>아르켄 3타의 구슬이 바닥을 찍은 자리. 메테오와 같은 깨진 판·돌·먼지를 불 없이 작게 쓴다.</summary>
    public const string SlamEffect = "staff_slam";
    public const float RockRadius = 35f, RockLift = 34f;
    private const float Lean = 0.29f;
    private readonly Effect _effect;
    private readonly MeteorRockMesh? _mesh;
    private readonly MeteorDebris? _debris;
    private readonly Texture3D? _ownedNoise;
    private Texture2D _pixel = null!;
    private readonly List<Layer> _ground = new(4), _floor = new(6), _air = new(8), _scatter = new(32), _sheath = new(4);
    private RenderTarget2D? _scene;
    private readonly List<Rock> _rocks = new(16);
    private const float SmokeLife = 1.85f, DustLife = 0.62f;
    private readonly record struct Impact(Vector2 Foot, float Radius, int Tick, uint Seed);
    private readonly List<Impact> _impacts = new(4);
    internal ClearingShade Shade;
    private const float SlamLife = 3.4f, SkirtLife = 0.95f, HeaveLife = 1.10f, SlamUnit = 0.90f;   // Unit = 깨진 바닥 그림의 단위 길이(효과 반경 배)
    private readonly record struct Slam(Vector2 Foot, Vector2 Aim, float Radius, int Tick, uint Seed, float Ember = 1f, float Clear = 0f, float Settle = 0f, int Shape = -1);
    private readonly List<Slam> _slams = new(2);

    public void ClearImpacts()
    {
        _impacts.Clear();
        _slams.Clear();
        _debris?.Clear();
    }

    private readonly record struct Layer(string Technique, Vector2 Foot, Vector2 Center, Vector2 Size, float Progress, float Seed, float Alpha, float TickAge = 0f, Vector2 Aim = default, float Ember = 1f, float Hollow = 0f)
    {
        /// <summary>원래 바닥 그림을 실은 판이 움직인다.</summary>
        public bool Breaks => Technique is "Crater" or "Break";
    }
    private readonly record struct Rock(Vector2 Foot, float Height, float Radius, float Spin, float Alpha, float Heat, uint Key, bool Earth = false);
    private readonly record struct Seal(Vector2 Foot, float Radius, float Strength);
    private readonly List<Seal> _seals = new(4);

    public bool HasGround => _ground.Count > 0;
    public static bool IsTarget(Projectile p) => !p.Removed && p.Def.Id == "pj_meteor";

    private readonly Action<MeteorDebris.Pose, float, uint> _mark;

    private MeteorArt(GraphicsDevice device, Effect effect, Texture3D? noise, IAppLog log)
    {
        _mark = MarkDebris;
        _effect = effect;
        if (noise is null) _ownedNoise = VolumeFireArt.NoiseTexture(device);
        _effect.Parameters["NoiseVolume"].SetValue(noise ?? _ownedNoise!);
        _mesh = MeteorRockMesh.TryLoad(device, log);
        _debris = MeteorDebris.TryLoad(device, log);
        Warm(device);
    }

    // 드라이버는 셰이더를 처음 그릴 때 마저 번역한다. 넓이가 없는 삼각형을 미리 그려 첫 착탄에서 화면이 멈칫하지 않게 한다.
    private void Warm(GraphicsDevice device)
    {
        device.BlendState = BlendState.AlphaBlend;
        device.DepthStencilState = DepthStencilState.None;
        device.RasterizerState = RasterizerState.CullNone;
        var dot = new VertexPositionColorTexture[3];
        foreach (var technique in _effect.Techniques)
        {
            technique.Passes[0].Apply();
            device.DrawUserPrimitives(PrimitiveType.TriangleList, dot, 0, 1);
        }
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
        _floor.Clear();
        _seals.Clear();
        _air.Clear();
        _sheath.Clear();
        _rocks.Clear();
    }

    // 운석·불씨·광원이 같은 가속 궤도를 쓴다. 실제 폭발 중심은 움직이지 않는다.
    public static Vector2 FallOffset(float height, float progress)
    {
        var t = Math.Clamp(progress, 0f, 1f);
        return new Vector2(-Lean * (1f - t), -(1f - t) * (1f + 0.61f * t)) * height;
    }

    /// <summary><paramref name="hasMask"/> = 바닥 가림 버퍼가 있다. 있으면 문양을 빛 합성 뒤에 그려 스스로 빛나게 한다.</summary>
    public void AddProjectile(Projectile p, float interpolation, bool hasMask)
    {
        if (!IsTarget(p) || p.Def.Fall is not { } fall || p.Duration <= 0f || !float.IsFinite(p.Duration)) return;
        var age = Math.Max(0f, p.Age + interpolation * World.Dt);
        var t = Math.Clamp(age / p.Duration, 0f, 1f);
        var foot = Vector2.Lerp(p.PrevPos, p.Pos, interpolation);
        var radius = p.ExplodeRadius > 0f ? p.ExplodeRadius : 70f;
        var key = StableHash.Of((uint)p.Id.Slot, (uint)p.Id.Gen, 77u);
        var seed = StableHash.ToUnit(key);
        var fade = Math.Clamp(age / 0.08f, 0f, 1f);
        // 문양의 선에서 불꽃이 올라오므로 바닥 타원보다 위로 넓게 잡는다.
        (hasMask ? _floor : _ground).Add(new("Seal", foot, foot - Vector2.UnitY * (0.14f * radius), new Vector2(2.2f, 1.38f) * radius, t, seed, fade));
        _seals.Add(new(foot, radius, fade * (0.30f + 0.45f * t * t)));
        var delta = FallOffset(fall.Height, t);
        var lift = RockLift * fall.Scale - delta.Y;
        var r = RockRadius * fall.Scale;
        var origin = foot + new Vector2(delta.X, 0f);
        var center = origin - Vector2.UnitY * lift;
        _air.Add(new("Plume", foot, center - new Vector2(0.9f, 2.45f) * r, new Vector2(5.4f, 7.7f) * r, t, seed, fade));
        _sheath.Add(new("Sheath", foot, center - new Vector2(0.15f, 0.55f) * r, new Vector2(3.6f, 4.3f) * r, t, seed, fade));
        // 무거운 돌은 천천히 구른다.
        _rocks.Add(new(origin, lift, r, age * (1.15f + seed * 0.6f), fade, 0.58f + 0.42f * t, key));
    }

    // 무덤지기가 내려찍을 때 튀는 돌도 돌 표면과 깊이 판정을 공유한다. 열기와 발광은 없다.
    internal bool AddEarth(Vector2 foot, float height, float radius, float spin, float alpha, uint seed)
    {
        if (_mesh is null) return false;
        _rocks.Add(new(foot, height, radius, spin, alpha, 0f, seed, Earth: true));
        return true;
    }

    public void AddLights(WorldFrame frame)
    {
        // 이 단계에는 낙하 중인 본체만 수집되어 있다. 낙석은 이후 공중 층에서 수집한다.
        foreach (var rock in _rocks)
            frame.ShortLights.Add(new PointLight(rock.Foot, rock.Radius * 5.8f, new Rgb(255, 141, 46),
                rock.Heat * rock.Alpha * 0.86f, rock.Height));
        foreach (var seal in _seals)
            frame.ShortLights.Add(new PointLight(seal.Foot, seal.Radius * 1.5f, new Rgb(255, 158, 62), seal.Strength, 9f));
    }

    public float AddGround(Hazard hazard, Vector2 pos, float interpolation, bool hasMask)
    {
        // 가림 버퍼가 없으면 벽과 캐릭터가 덮을 수 있게 먼저 그린다.
        var layers = hasMask ? _floor : _ground;
        var age = hazard.Age + interpolation * World.Dt;
        var t = hazard.Duration > 0f ? Math.Clamp(age / hazard.Duration, 0f, 1f) : hazard.Progress;
        // HazardsSystem은 타격 직후 NextTickIn에서 한 틱을 뺀다. 첫 타격 전에는 발광하지 않는다.
        var tickAge = hazard.Age <= 0f ? 1f : Math.Max(0f, hazard.TickInterval - hazard.NextTickIn - (1f - interpolation) * World.Dt);
        // 실제 장판 판정은 월드 좌표의 원이다. 원근은 셰이더에서 깨진 바닥에만 준다.
        // 번호 자체는 자리를 다시 쓰면 거의 같은 값이라, 섞지 않으면 매번 같은 모양으로 깨진다.
        var seed = StableHash.ToUnit(StableHash.Of(hazard.Id.Key));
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

    public bool AddImpact(ActiveFx fx, float age, VolumeFireArt? fire, ArenaGrid? arena)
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
        _debris?.Add(foot, radius, fx.Event.Tick, seed, arena);
        return true;
    }

    /// <summary>새로 찍힌 자리를 기억하고, 남아 있는 깨진 바닥을 모은다. 바닥 층보다 먼저 불러야 한다.</summary>
    internal void AddSlams(ReadOnlySpan<ActiveFx> effects, IEnumerable<FxSystem.Knock> knocks, float time, ArenaGrid? arena, bool hasMask)
    {
        // 기사의 칼과 발이 울린 자리. 같은 판과 돌을 붉은 기운 없이 쓴다.
        foreach (var k in knocks)
        {
            if (_slams.Exists(s => s.Tick == k.Tick && s.Foot == k.At)) continue;
            var seed = StableHash.Of((uint)k.Tick, BitConverter.SingleToUInt32Bits(k.At.X), BitConverter.SingleToUInt32Bits(k.At.Y));
            var floor = new Vector2(k.Dir.X, k.Dir.Y * 2f);
            var aim = floor.LengthSquared() > 1e-4f ? Vector2.Normalize(floor) : Vector2.UnitY;
            _slams.Add(new(k.At, aim, k.Radius, k.Tick, seed, Ember: 0f, Clear: k.Clear, Settle: k.Settle));
            _debris?.AddSlab(k.At, aim, k.Radius, k.Tick, seed, arena, glow: 0f, clear: k.Clear);
        }
        foreach (ref readonly var fx in effects)
        {
            var ev = fx.Event;
            if (ev.Def.Procedural != SlamEffect || _slams.Exists(s => s.Tick == ev.Tick && s.Foot == ev.Pos)) continue;
            var seed = StableHash.Of((uint)ev.Tick, BitConverter.SingleToUInt32Bits(ev.Pos.X), BitConverter.SingleToUInt32Bits(ev.Pos.Y));
            var floor = new Vector2(ev.Dir.X, ev.Dir.Y * 2f);
            var aim = floor.LengthSquared() > 1e-4f ? Vector2.Normalize(floor) : Vector2.UnitY;
            var radius = ev.Radius > 0f ? ev.Radius : 46f * fx.Scale;
            _slams.Add(new(ev.Pos, aim, radius, ev.Tick, seed));
            _debris?.AddSlab(ev.Pos, aim, radius, ev.Tick, seed, arena);
        }
        for (int n = _slams.Count - 1; n >= 0; n--)
        {
            var s = _slams[n];
            var age = time - s.Tick * World.Dt;
            if (age < -World.Dt || age >= SlamLife)
            {
                _slams.RemoveAt(n);
                continue;
            }
            age = Math.Max(0f, age);
            var seed = StableHash.ToUnit(s.Seed);
            (hasMask ? _floor : _ground).Add(new("Break", s.Foot, s.Foot, new Vector2(4.6f * SlamUnit * s.Radius), age / SlamLife, seed, 1f, age, s.Aim, s.Ember));
        }
    }

    /// <summary>찍힌 자리에서 달려 나가는 균열을 따라 튀는 돌.</summary>
    public void AddRift(Vector2 foot, Vector2 dir, float length, float speed, int tick, uint seed, ArenaGrid? arena) =>
        _debris?.AddRift(foot, dir, length, speed, tick, seed, arena);

    /// <summary>여러 자리의 바닥이 한꺼번에 들려 깨진다. 돌은 한 번의 충돌로 묶는다(충돌마다 따로 두면 앞의 것이 밀려난다).</summary>
    public void AddHeave(Vector2 center, IReadOnlyList<Vector2> spots, IReadOnlyList<int> shapes, float radius, int tick, uint seed, ArenaGrid? arena)
    {
        for (var i = 0; i < spots.Count; i++)
        {
            var out_ = new Vector2(spots[i].X - center.X, (spots[i].Y - center.Y) * 2f);
            _slams.Add(new(spots[i], out_.LengthSquared() > 1e-4f ? Vector2.Normalize(out_) : Vector2.UnitY, radius, tick, StableHash.Of(seed, (uint)i), Ember: .35f, Shape: shapes[i]));
        }
        _debris?.AddHeave(spots, radius, tick, seed, arena);
    }

    /// <summary>둥글게 퍼지는 파장을 따라 튀는 돌.</summary>
    public void AddRing(Vector2 foot, float[] lanes, float range, float speed, int tick, uint seed, ArenaGrid? arena) =>
        _debris?.AddRing(foot, lanes, range, speed, tick, seed, arena);

    /// <summary>틈을 비집고 나오는 벌레에 밀려나는 잔돌.</summary>
    public void AddSpill(IReadOnlyList<(Vector2 Foot, Vector2 Dir, float Delay)> holes, int tick, uint seed, ArenaGrid? arena, float late = .30f) =>
        _debris?.AddSpill(holes, tick, seed, arena, late);

    /// <summary>찍힌 순간의 불빛. 놋쇠가 돌에 부딪힌 번쩍임 뒤에 붉은 기운이 짧게 남는다.</summary>
    public static bool AddSlamLight(WorldFrame frame, ActiveFx fx, EffectLightDef light, float age)
    {
        if (fx.Event.Def.Procedural != SlamEffect) return false;
        var flash = MathF.Exp(-age * 26f);
        var ember = MathF.Exp(-age * 5.2f) * Math.Clamp(1f - age / (light.Duration ?? fx.Life), 0f, 1f);
        var radius = fx.Event.Radius * light.RadiusMul;
        if (flash > 0.02f) frame.ShortLights.Add(new PointLight(fx.Event.Pos, radius * 1.25f, new Rgb(255, 196, 140), 0.85f * flash, 16f));
        if (ember > 0.02f) frame.ShortLights.Add(new PointLight(fx.Event.Pos, radius, light.Color, light.Intensity * ember, 9f));
        return true;
    }

    // 찍힌 자리에서 바닥을 따라 밀려나는 돌먼지
    private void AddSkirts(float time)
    {
        foreach (var s in _slams)
        {
            var age = time - s.Tick * World.Dt;
            if (age < 0f || age >= (s.Shape < 0 ? SkirtLife : HeaveLife)) continue;
            var unit = SlamUnit * s.Radius;
            if (s.Shape >= 0)
            {
                // 열두 자리에 같은 먼지를 두르면 도넛을 늘어놓은 것처럼 보인다. 솟는 먼지, 쏟아지는 흙, 돌만 튀는 자리(먼지는 작고 짧게)로 나눈다
                var vary = StableHash.ToUnit(s.Seed);
                var life = (s.Shape switch { 0 => 1.10f, 1 => .90f, _ => .50f }) * (.85f + .15f * vary);
                unit *= (s.Shape switch { 0 => .95f, 1 => 1.15f, _ => .55f }) * (.75f + .5f * vary);
                if (age < life) _scatter.Add(new("Upheave", s.Foot + Vector2.UnitY * unit, s.Foot - Vector2.UnitY * (.80f * unit), new Vector2(5.2f, 3.9f) * unit, age / life, vary, 1f, Aim: s.Aim, Ember: s.Shape == 1 ? 1f : 0f));
                continue;
            }
            _scatter.Add(new("Skirt", s.Foot, s.Foot - Vector2.UnitY * (0.45f * unit), new Vector2(5.2f, 3.2f) * unit, age / SkirtLife,
                StableHash.ToUnit(s.Seed), s.Settle > 0f ? Math.Clamp((s.Settle - age) / .20f, 0f, 1f) : 1f, Aim: s.Aim, Ember: s.Ember, Hollow: s.Clear / unit));
        }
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
        }
    }

    // 접지 그늘이 돌의 높이를 알려 준다. 착지하는 순간에는 바닥 먼지가 낮게 밀려난다.
    private void MarkDebris(MeteorDebris.Pose pose, float radius, uint key)
    {
        var lift = Math.Max(0f, pose.Height) / Math.Max(radius, 1f);
        _scatter.Add(new("Contact", pose.Foot, pose.Foot, new Vector2(3.3f, 1.65f) * radius * (1f + 0.16f * lift), 0f, 0f,
            pose.Alpha * (pose.Slab ? 0.50f : 0.86f) / (1f + 0.55f * lift)));
        if (pose.Landed < 0f || pose.Landed >= DustLife || radius < 4.5f) return;
        var t = pose.Landed / DustLife;
        _scatter.Add(new("Dust", pose.Foot, pose.Foot - Vector2.UnitY * (radius * (0.35f + 0.8f * t)),
            new Vector2(8.6f, 5.0f) * radius, t, StableHash.ToUnit(key), Math.Clamp(radius / 13f, 0.45f, 1f)));
    }

    public void DrawGround(SpriteBatch batch, Matrix world, Int2 size)
    {
        _effect.Parameters["Occlude"].SetValue(0f);
        _effect.Parameters["HasScene"].SetValue(0f);
        Draw(batch, world, size, _ground);
    }

    /// <summary>빛 합성이 끝난 바닥 위에 예고 문양과 균열을 그린다.</summary>
    public void DrawFloor(SpriteBatch batch, Matrix world, Int2 size, Texture2D ground, Vector2 camera, Vector2 viewSize, RenderTarget2D scene)
    {
        if (_floor.Count == 0) return;
        var p = _effect.Parameters;
        if (_floor.Exists(static layer => layer.Breaks))
        {
            CopyFloor(batch, world, scene);
            p["SceneTexture"].SetValue(_scene);
            p["HasScene"].SetValue(1f);
        }
        p["Occlude"].SetValue(1f);
        p["GroundTexture"].SetValue(ground);
        p["Camera"].SetValue(camera.ToXna());
        p["ViewSize"].SetValue(viewSize.ToXna());
        Draw(batch, world, size, _floor);
    }

    // 깨진 석판에 원래 바닥 그림을 싣기 위해 균열 둘레의 화면만 복사한다.
    private void CopyFloor(SpriteBatch batch, Matrix world, RenderTarget2D scene)
    {
        var device = batch.GraphicsDevice;
        if (_scene is null || _scene.Width != scene.Width || _scene.Height != scene.Height || _scene.Format != scene.Format)
        {
            _scene?.Dispose();
            _scene = new RenderTarget2D(device, scene.Width, scene.Height, false, scene.Format, DepthFormat.None, 0, RenderTargetUsage.DiscardContents);
        }
        device.SetRenderTarget(_scene);
        batch.Begin(SpriteSortMode.Deferred, BlendState.Opaque, SamplerState.PointClamp);
        foreach (var layer in _floor)
        {
            if (!layer.Breaks) continue;
            var a = XnaVector2.Transform((layer.Center - layer.Size * 0.5f).ToXna(), world);
            var b = XnaVector2.Transform((layer.Center + layer.Size * 0.5f).ToXna(), world);
            var area = Microsoft.Xna.Framework.Rectangle.Intersect(scene.Bounds,
                new((int)a.X - 2, (int)a.Y - 2, (int)(b.X - a.X) + 5, (int)(b.Y - a.Y) + 5));
            if (!area.IsEmpty) batch.Draw(scene, area, area, Color.White);
        }
        batch.End();
        device.SetRenderTarget(scene);
    }

    public void DrawAir(SpriteBatch batch, Matrix world, Int2 size, IsoMath? iso, DepthStencilState? depth, float time,
        Texture2D? ground, Texture2D? light, Vector2 camera, Vector2 viewSize, Vector2 heroFoot, Texture2D? rockSurface)
    {
        AddAftermath(time);
        _scatter.Clear();
        _debris?.Collect(time, _mark);
        AddSkirts(time);
        if (_air.Count == 0 && _rocks.Count == 0 && _scatter.Count == 0) return;
        var p = _effect.Parameters;
        p["Time"].SetValue(time);
        Shade.Apply(p);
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
        // 충돌 지점보다 뒤에 있는 돌은 불길과 연기에 가리고, 앞에 있는 돌은 그 위로 튀어나온다.
        var toClip = world * Matrix.CreateOrthographicOffCenter(0, size.X, size.Y, 0, 0, -1);
        Draw(batch, world, size, _scatter);
        _debris?.Draw(batch.GraphicsDevice, toClip, iso, depth, front: false, rockSurface ?? _pixel, ground, light, camera, viewSize);
        Draw(batch, world, size, _air);
        _debris?.Draw(batch.GraphicsDevice, toClip, iso, depth, front: true, rockSurface ?? _pixel, ground, light, camera, viewSize);
        if (_mesh is not null && iso is not null && _rocks.Count > 0)
        {
            _mesh.Clear();
            foreach (var r in _rocks)
            {
                var at = IceShardMesh.ToIso(iso.Value, r.Foot, r.Height);
                var scale = r.Radius / MeteorRockMesh.PxPerIsoUnit;
                if (r.Earth) _mesh.AddRock(at, scale, r.Key, r.Spin, r.Alpha);
                else _mesh.AddBody(at, scale, r.Key, r.Spin, r.Alpha, r.Heat, 0.012f + 0.075f * Math.Clamp((r.Heat - 0.62f) / 0.38f, 0f, 1f), new Vector2(Lean, 1f));
            }
            _mesh.Draw(batch.GraphicsDevice, toClip, iso.Value, depth, rockSurface ?? _pixel);
        }
        // 앞에서 갈라져 돌을 감싸고 뒤로 흐르는 불길은 돌 위에 덮는다.
        Draw(batch, world, size, _sheath);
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
            p["Aim"].SetValue(layer.Aim.ToXna());
            p["Ember"].SetValue(layer.Ember);
            p["Hollow"].SetValue(layer.Hollow);
            p["Seed"].SetValue(layer.Seed);
            p["FootY"].SetValue(layer.Foot.Y);
            p["Unit"].SetValue(layer.Size.X / 4.6f);
            batch.Draw(_pixel, (layer.Center - layer.Size * 0.5f).ToXna(), null, Color.White * layer.Alpha,
                0f, XnaVector2.Zero, new XnaVector2(layer.Size.X / _pixel.Width, layer.Size.Y / _pixel.Height), SpriteEffects.None, 0f);
        }
        batch.End();
    }

    public void Dispose()
    {
        _mesh?.Dispose();
        _debris?.Dispose();
        _effect.Dispose();
        _scene?.Dispose();
        _ownedNoise?.Dispose();
    }
}
