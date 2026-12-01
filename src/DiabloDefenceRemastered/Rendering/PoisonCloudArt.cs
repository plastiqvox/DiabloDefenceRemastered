using System.Text.Json;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;
using Rectangle = Microsoft.Xna.Framework.Rectangle;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>실제 독 장판 안에서 높이·수명이 다른 연기 입자를 띄운다. 표시 전용 궤적이며 전투 난수·판정은 건드리지 않는다.</summary>
public sealed class PoisonCloudArt : IDisposable
{
    public const string TextureFile = "own/effects/poison/cloud.png";
    private const string AnimationFile = "own/effects/poison/cloud.json";
    private const int Capacity = 192, BurstCount = 10, SporeCapacity = 256;
    private const float EmitStep = 0.14f, PuffLife = 1.15f, BurstLife = 1.35f;
    private readonly Effect? _effect;
    private readonly Texture3D? _noise;
    private readonly Texture2D? _quad;
    private readonly Vector2[] _origins;
    private readonly List<Cloud> _clouds = new(24);
    private readonly List<Puff> _puffs = new(Capacity);
    private Texture2D? _texture;
    private static readonly Rgb GasLight = new(95, 255, 45);
    private readonly record struct Cloud(Vector2 Foot, float Radius, float Age, float Left, float Alpha, uint Seed);
    // Position = 바닥의 등각 월드 좌표 X·Y와 바닥 위 높이 Z(px). 방 메시와 같은 투영·깊이를 쓴다.
    private readonly record struct Puff(Vector3 Position, Vector2 Size, int Frame, int Next, float Blend, float Alpha, float Depth, float Age, Vector3 NoiseOffset);
    private static readonly BlendState Emissive = new()
    {
        Name = "PoisonGasEmission", ColorSourceBlend = Blend.One, ColorDestinationBlend = Blend.One,
        AlphaSourceBlend = Blend.Zero, AlphaDestinationBlend = Blend.One,
    };

    private PoisonCloudArt(GraphicsDevice device, Effect? effect, Vector2[] origins)
    {
        (_effect, _origins) = (effect, origins);
        if (effect is null) return;
        _noise = NoiseTexture(device);
        _quad = new Texture2D(device, 1, 1);
        _quad.SetData(new[] { Color.White });
    }
    public bool Ready => _effect is not null || _texture is not null;
    public bool HasClouds => Ready && _clouds.Count > 0;
    public static float Fade(Hazard hazard, float age) => Math.Clamp(age / 0.08f, 0f, 1f) * Math.Clamp(hazard.TimeLeft / 0.48f, 0f, 1f);

    public static PoisonCloudArt? TryLoad(GraphicsDevice device, IAppLog log)
    {
        try
        {
            using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Assets", AnimationFile)));
            var origins = json.RootElement.GetProperty("origins").EnumerateArray().Select(o => new Vector2(o[0].GetSingle(), o[1].GetSingle())).ToArray();
            if (origins.Length != 16 || origins.Any(o => !float.IsFinite(o.X + o.Y) || o.X is < 0 or > 1 || o.Y is < 0 or > 1))
                throw new InvalidDataException("독가스 원화의 발 기준점이 잘못되었습니다");
            Effect? effect = null;
            try { effect = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "PoisonCloud.mgfxo"))); }
            catch (Exception e) { log.Info($"POISONCLOUD shader=off fallback=emissive_billboards reason=\"{e.Message}\""); }
            log.Info($"POISONCLOUD shader={(effect is null ? "off" : "on")} mode={(effect is null ? "atlas_fallback" : "3d_volume")} capacity={Capacity}");
            return new PoisonCloudArt(device, effect, origins);
        }
        catch (Exception e) { log.Info($"POISONCLOUD disabled reason=\"{e.Message}\""); return null; }
    }

    public void Begin(Texture2D? texture) { _texture = texture; _clouds.Clear(); }

    public bool Add(Hazard hazard, Vector2 pos, float age)
    {
        if (!Ready || hazard.Removed || hazard.Effect?.Id != "fx_poison_cloud") return false;
        _clouds.Add(new Cloud(pos, hazard.Radius, Math.Max(0f, age), hazard.TimeLeft, Fade(hazard, age), StableHash.Of(hazard.Id.Key, (uint)hazard.SpawnTick)));
        return true;
    }

    /// <summary>연기 높이에 놓인 녹색 점 빛 두 개. 바닥·벽·캐릭터는 기존 3D 조명 경로가 비춘다.</summary>
    public void AddLights(WorldFrame frame, Hazard hazard, Vector2 pos, float age)
    {
        var alpha = Fade(hazard, age);
        var breath = 0.93f + 0.07f * MathF.Sin(age * 4.2f);
        frame.ShortLights.Add(new PointLight(pos, hazard.Radius * 1.05f, GasLight, 0.22f * alpha * breath, 18f));
        var angle = age * 0.8f;
        var drift = new Vector2(MathF.Cos(angle), MathF.Sin(angle) * 0.5f) * hazard.Radius * 0.35f;
        frame.ShortLights.Add(new PointLight(pos + drift, hazard.Radius * 0.65f, new Rgb(140, 255, 65), 0.08f * alpha, 28f));
    }

    private void Prepare(IsoMath? iso)
    {
        _puffs.Clear();
        foreach (var cloud in _clouds)
        {
            // 생긴 시각·입자 번호에서 궤적을 재구성한다. 멈춤·월드 전환·낮은 프레임에서도 같은 시각은 같은 모양이다.
            for (var i = 0; i < BurstCount; i++)
                AddPuff(cloud, i, cloud.Age - i * 0.012f, BurstLife, true, iso);
            var last = (int)MathF.Floor(cloud.Age / EmitStep);
            var first = Math.Max(0, last - (int)MathF.Ceiling(PuffLife / EmitStep));
            for (var i = first; i <= last && _puffs.Count < Capacity; i++)
                AddPuff(cloud, BurstCount + i, cloud.Age - i * EmitStep - 0.18f, PuffLife, false, iso);
        }
        _puffs.Sort(static (a, b) => b.Depth.CompareTo(a.Depth));
    }

    private void AddPuff(Cloud cloud, int index, float age, float life, bool burst, IsoMath? iso)
    {
        if (age < 0f || age >= life || _puffs.Count >= Capacity) return;
        var u = (uint)index;
        float R(uint salt) => StableHash.ToUnit(StableHash.Of(cloud.Seed, u, salt));
        var k = age / life;
        var spread = 1f - (1f - k) * (1f - k);
        var angle = (burst ? (index + R(1) * 0.6f) / BurstCount : R(1)) * MathF.Tau;
        var radial = cloud.Radius * (burst ? 0.04f + 0.60f * spread : 0.14f + 0.35f * spread) * (0.7f + 0.3f * R(2));
        var ground = cloud.Foot + new Vector2(MathF.Cos(angle) * radial, MathF.Sin(angle) * radial * 0.5f);
        ground += new Vector2(MathF.Sin(age * 2.4f + R(3) * MathF.Tau) * 3f, MathF.Cos(age * 1.8f + R(4) * MathF.Tau) * 1.5f);
        var size = cloud.Radius * (burst ? 0.44f + 0.34f * spread : 0.48f + 0.24f * spread) * (0.8f + 0.3f * R(6));
        var vertical = size * (burst ? 0.8f : 0.65f);
        var height = vertical * 0.5f + (burst ? 5f + 10f * MathF.Sin(k * MathF.PI) : 3f + 5f * MathF.Sin(k * MathF.PI));
        var alpha = cloud.Alpha * (burst ? 0.55f : 0.28f) * Math.Clamp(age / 0.08f, 0f, 1f)
            * Math.Clamp((1f - k) / 0.5f, 0f, 1f);
        var t = cloud.Left < 0.48f ? 12f + Math.Clamp(1f - cloud.Left / 0.48f, 0f, 1f) * 3f
            : age < 0.12f ? age / 0.03f : 4f + ((age - 0.12f) / 0.075f + R(7) * 8f) % 8f;
        var f = (int)t;
        var next = f == 11 ? 4 : Math.Min(15, f + 1);
        var depth = 0f;
        if (iso is { } projection)
        {
            var range = RoomMeshRenderer.DepthRange(projection);
            var d = -0.6123724f * (ground.Y - projection.H - 16f) / 16f - 0.5f * height / 39.1918f;
            depth = Math.Clamp((d - range.Min) * range.Inv, 0f, 1f);
        }
        _puffs.Add(new Puff(new Vector3(ground, height), new Vector2(size, vertical), f, next, t - f, alpha, depth,
            age, new Vector3(R(8), R(9), R(10))));
    }

    /// <summary>빛 곱한 뒤·블룸 전에 그린다. 반투명 몸과 녹색 발광을 분리하고 3D 방의 깊이는 읽기만 한다.</summary>
    public void Draw(SpriteBatch batch, Matrix world, Int2 size, DepthStencilState? depth, IsoMath? iso)
    {
        if (!Ready || _clouds.Count == 0) return;
        var texture = _texture ?? _quad!;
        Prepare(iso);
        if (_effect is { } effect)
        {
            effect.Parameters["MatrixTransform"]?.SetValue(world * Matrix.CreateOrthographicOffCenter(0, size.X, size.Y, 0, 0, -1));
            effect.Parameters["Depth3D"]?.SetValue(iso is null ? 0f : 1f);
            effect.Parameters["IsoN"]?.SetValue((float)(iso?.N ?? 1));
            effect.Parameters["IsoH16"]?.SetValue((iso?.H ?? 0) + 16f);
            effect.Parameters["NoiseVolume"]?.SetValue(_noise);
            effect.Parameters["Spore"]?.SetValue(0f);
        }
        for (var pass = 0; pass < 2; pass++)
        {
            _effect?.Parameters["Emission"]?.SetValue((float)pass);
            batch.Begin(_effect is null ? SpriteSortMode.Deferred : SpriteSortMode.Immediate, pass == 0 ? BlendState.AlphaBlend : Emissive,
                SamplerState.LinearClamp, depth, RasterizerState.CullNone, _effect, _effect is null ? world : null);
            foreach (var puff in _puffs)
            {
                var at = new XnaVector2(puff.Position.X, puff.Position.Y - puff.Position.Z);
                if (_effect is { } fx)
                {
                    fx.Parameters["FlowAge"]?.SetValue(puff.Age);
                    fx.Parameters["NoiseOffset"]?.SetValue(new Microsoft.Xna.Framework.Vector3(puff.NoiseOffset.X, puff.NoiseOffset.Y, puff.NoiseOffset.Z));
                    batch.Draw(_quad!, at, null, Color.White * puff.Alpha, 0f,
                        new XnaVector2(0.5f, 0.5f),
                        new XnaVector2(puff.Size.X, puff.Size.Y), SpriteEffects.None,
                        iso is null ? 0f : Math.Clamp(puff.Position.Y / 4096f, 1e-5f, 1f));
                }
                else
                {
                    var frame = puff.Blend < 0.5f ? puff.Frame : puff.Next;
                    if (frame == 15) continue;
                    int x = (int)MathF.Round(frame % 4 * texture.Width / 4f), y = (int)MathF.Round(frame / 4 * texture.Height / 4f);
                    int right = (int)MathF.Round((frame % 4 + 1) * texture.Width / 4f), bottom = (int)MathF.Round((frame / 4 + 1) * texture.Height / 4f);
                    var tint = pass == 0 ? new Color(30, 75, 12) * (puff.Alpha * 0.18f) : new Color(85, 255, 28) * (puff.Alpha * 0.45f);
                    batch.Draw(texture, at + new XnaVector2(0f, puff.Size.Y * 0.5f), new Rectangle(x, y, right - x, bottom - y), tint, 0f,
                        new XnaVector2((right - x) * _origins[frame].X, (bottom - y) * _origins[frame].Y),
                        new XnaVector2(puff.Size.X / (right - x), puff.Size.Y / (bottom - y)), SpriteEffects.None, puff.Depth);
                }
            }
            batch.End();
        }
        DrawSpores(batch, depth, iso);
    }

    /// <summary>구름 덩어리 안에서 느리게 흐르는 포자. 연기와 같은 표시 시각·수명·깊이를 쓰고 전투 난수는 소비하지 않는다.</summary>
    private void DrawSpores(SpriteBatch batch, DepthStencilState? depth, IsoMath? iso)
    {
        if (_effect is not { } effect || _quad is null) return;
        effect.Parameters["Spore"]?.SetValue(1f);
        batch.Begin(SpriteSortMode.Deferred, Emissive, SamplerState.LinearClamp, depth, RasterizerState.CullNone, effect);
        var count = 0;
        foreach (var puff in _puffs)
            for (var i = 0; i < 2 && count < SporeCapacity; i++, count++)
            {
                var seed = puff.NoiseOffset;
                var phase = (seed.X + i * 0.39f) * MathF.Tau;
                var turn = phase + puff.Age * (0.38f + seed.Y * 0.22f) * (i == 0 ? 1f : -1f);
                var radial = puff.Size.X * (0.1f + 0.13f * seed.Z);
                var ground = new Vector2(puff.Position.X + MathF.Cos(turn) * radial,
                    puff.Position.Y + MathF.Sin(turn) * radial * 0.5f);
                var height = puff.Position.Z + puff.Size.Y * (0.22f * MathF.Sin(puff.Age * 1.4f + phase)) + puff.Age * (2f + seed.Z * 2f);
                var diameter = 3.4f + 2.2f * (i == 0 ? seed.Y : seed.Z);
                var alpha = puff.Alpha * (0.72f + 0.28f * MathF.Sin(puff.Age * 1.8f + phase));
                var color = Color.Lerp(new Color(110, 185, 38), new Color(210, 235, 100), seed.Z) * alpha;
                batch.Draw(_quad, new XnaVector2(ground.X, ground.Y - height), null, color, 0f,
                    new XnaVector2(0.5f, 0.5f), new XnaVector2(diameter, diameter * (0.85f + seed.X * 0.3f)), SpriteEffects.None,
                    iso is null ? 0f : Math.Clamp(ground.Y / 4096f, 1e-5f, 1f));
            }
        batch.End();
    }

    private static Texture3D NoiseTexture(GraphicsDevice device)
    {
        const int size = 32;
        float Noise(float x, float y, float z, int cells)
        {
            x *= cells; y *= cells; z *= cells;
            var ix = (int)x; var iy = (int)y; var iz = (int)z;
            float Ease(float a) => a * a * (3f - 2f * a);
            var fx = Ease(x - ix); var fy = Ease(y - iy); var fz = Ease(z - iz);
            float At(int dx, int dy, int dz) => StableHash.ToUnit(StableHash.Of((uint)((ix + dx) % cells), (uint)((iy + dy) % cells), (uint)((iz + dz) % cells), 0x90150u));
            var a = float.Lerp(float.Lerp(At(0, 0, 0), At(1, 0, 0), fx), float.Lerp(At(0, 1, 0), At(1, 1, 0), fx), fy);
            var b = float.Lerp(float.Lerp(At(0, 0, 1), At(1, 0, 1), fx), float.Lerp(At(0, 1, 1), At(1, 1, 1), fx), fy);
            return float.Lerp(a, b, fz);
        }
        var pixels = new Color[size * size * size];
        for (var z = 0; z < size; z++)
            for (var y = 0; y < size; y++)
                for (var x = 0; x < size; x++)
                {
                    var u = (x + 0.5f) / size; var v = (y + 0.5f) / size; var w = (z + 0.5f) / size;
                    pixels[(z * size + y) * size + x] = new Color(Noise(u, v, w, 4), Noise(u, v, w, 8), Noise(u, v, w, 16));
                }
        var texture = new Texture3D(device, size, size, size, false, SurfaceFormat.Color);
        texture.SetData(pixels);
        return texture;
    }

    public void Dispose()
    {
        _quad?.Dispose();
        _noise?.Dispose();
        _effect?.Dispose();
    }
}
