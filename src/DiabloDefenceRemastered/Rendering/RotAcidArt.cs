using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Geometry;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;
using XnaVector4 = Microsoft.Xna.Framework.Vector4;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>로트피스트 부식액: 웅덩이, 돌진길 독늪과 튀는 독물, 주먹에 엉겼다가 터지는 담즙, 날아가는 덩어리. 주변 조명에 젖은 표면이 반사되고 고인 자리에 약한 점광원이 남는다.</summary>
internal sealed class RotAcidArt(Effect effect, Texture3D noise) : IDisposable
{
    private readonly record struct Pool(Vector2 Pos, float Radius, float Age, float Fade, float Seed);
    private readonly record struct Bog(Vector2 From, Vector2 Span, float Radius, float Level, float Rising);
    private readonly record struct Burst(Vector2 Pos, float Radius, float Level, float Wet, float Age);
    private readonly record struct Stain(Vector2 Foot, float Radius, float Seed, float Alpha);
    private readonly List<Pool> _pools = new(10);
    private readonly XnaVector4[] _field = new XnaVector4[10];   // RotAcid.fx의 Pools와 같은 크기
    private readonly XnaVector4[] _flow = new XnaVector4[10];
    private readonly record struct Blob(Vector2 Foot, float Height, Vector2 Radius, float Angle, float Tone, float Weight, float Clot = 0f, float Glow = 0f);
    private readonly List<Bog> _bogs = new(2);
    private readonly List<Burst> _bursts = new(2);
    private readonly XnaVector4[] _splashes = new XnaVector4[8];   // RotAcid.fx의 Splashes와 같은 크기
    private readonly List<Blob> _film = new(1024);   // 공중에 뜬 독물. 모두 더한 두께가 한 액면이 된다
    private readonly List<Stain> _stains = new(256);
    private readonly List<(Vector2 Foot, float Strength)> _glows = new(128);
    // 준비가 끝난 순간 공중에 있던 담즙. 몸은 떠나도 이것은 마저 떨어진다.
    private (RotfeastArt.Heave Heave, Vector2 At, float Height, float Alpha, float Clock) _left;
    private bool _heaving;
    private RenderTarget2D? _thickness;
    private static readonly BlendState Gather = new()
    {
        ColorSourceBlend = Blend.One, ColorDestinationBlend = Blend.One,
        AlphaSourceBlend = Blend.One, AlphaDestinationBlend = Blend.One,
    };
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
        _bogs.Clear();
        _bursts.Clear();
        _film.Clear();
        _stains.Clear();
        _glows.Clear();
        _heaving = false;
        Array.Clear(_splashes);
    }

    public bool AddPool(WorldFrame frame, Hazard h, Vector2 pos, float age)
    {
        if (h.Effect?.Id != RotAcidMotion.PoolId) return false;
        if (h.Span != Vector2.Zero)
        {
            AddBog(frame, h, pos, age);
            return true;
        }
        var seed = StableHash.ToUnit(StableHash.Of(h.Id.Key, (uint)h.SpawnTick));
        var fade = Math.Clamp(h.TimeLeft / 0.42f, 0f, 1f);
        _pools.Add(new Pool(pos, h.Radius, age, fade, seed));
        var impact = Math.Clamp(1f - age / 0.32f, 0f, 1f);
        frame.ShortLights.Add(new PointLight(pos, h.Radius * 1.3f + 14f, PoolColor,
            (0.064f + 0.115f * impact) * fade, 9f + impact * 12f));

        if (age < 0.5f) AddBurst(h.Id.Key, pos, h.Radius, age, seed, 15, 0f);
        return true;
    }

    /// <summary>돌진길 독늪. 예고하는 동안 골에서 차오르고, 끝나면 같은 골로 빠진다.</summary>
    private void AddBog(WorldFrame frame, Hazard h, Vector2 pos, float age)
    {
        var rise = h.Rise > 0f ? Math.Clamp(age / h.Rise, 0f, 1f) : 1f;
        var level = MathF.Min(rise, Math.Clamp(h.TimeLeft / 0.55f, 0f, 1f));
        _bogs.Add(new Bog(pos, h.Span, h.Radius, level, 1f - rise));
        var count = 1 + (int)(h.Span.Length() / 70f);
        for (var i = 0; i <= count; i++)
            frame.ShortLights.Add(new PointLight(pos + h.Span * (i / (float)count), h.Radius * 2.1f, PoolColor,
                level * (0.055f + 0.10f * (1f - rise)), 9f));
    }

    /// <summary>
    /// 독늪을 디딘 발치의 물보라. 발 둘레로 물막이 왕관처럼 솟고 잔물줄기가 그 언저리에서 부서진다.
    /// 물방울을 따로 그리지 않고 두께만 더한다. 가까우면 한 덩어리로 붙고 벌어지면 줄기에서 방울로 저절로 끊긴다.
    /// 공중 궤적은 시각만으로 계산해 상태를 남기지 않는다. 그림뿐이므로 멀리 뻗지 않는다. 멀리 날아가는 것은 맞으면 다치는 탄(<see cref="AddGlob"/>)뿐이다.
    /// </summary>
    public void AddSplashes(IEnumerable<FxSystem.Splash> splashes, float tick)
    {
        var k = 0;
        foreach (var s in splashes)
        {
            var age = (tick - s.Tick) * World.Dt;
            if (age < 0f) continue;
            _splashes[k++ % _splashes.Length] = new XnaVector4(s.Pos.X, s.Pos.Y, age, s.Strength);
            AddCrown(s, age);
            AddJets(s, age);
        }
    }

    /// <summary>튄 덩어리가 떨어져 터진 자리. 잔방울이 튀고 납작한 자국이 잠깐 남는다.</summary>
    public void AddSplats(IEnumerable<FxSystem.Splat> splats, float tick)
    {
        foreach (var s in splats)
        {
            var age = (tick - s.Tick) * World.Dt;
            if (age < 0f) continue;
            var key = StableHash.Of((uint)s.Tick, (uint)(int)s.Pos.X, (uint)(int)s.Pos.Y);
            var seed = StableHash.ToUnit(key);
            if (age < 0.4f) AddBurst(key, s.Pos, 21f * s.Size, age, seed, (int)(12f * s.Size), 5f);
            if (InBog(s.Pos)) continue;
            var fade = 0.8f * Math.Clamp((1f - age) / 0.6f, 0f, 1f);
            for (var i = 0; i < 4; i++)
            {
                float u = StableHash.ToUnit(StableHash.Of(key, (uint)i, 0x71u)), v = StableHash.ToUnit(StableHash.Of(key, (uint)i, 0x72u));
                var at = i == 0 ? Vector2.Zero : new Vector2(MathF.Cos(v * MathF.Tau), 0.72f * MathF.Sin(v * MathF.Tau)) * ((4f + 7f * u) * s.Size);
                _stains.Add(new Stain(s.Pos + at, (i == 0 ? 4.6f : 1.4f + 1.6f * u) * s.Size * RotAcidMotion.Spread(age, 0f), v, fade));
            }
        }
    }

    /// <summary>넓게 내려찍은 순간. 주먹에 엉긴 담즙이 터져 맞는 범위 끝까지 물막으로 밀려나고, 줄기로 부서져 떨어진 뒤 석판 이음새로 빠진다. 얼마나 넓은 공격인지는 여기서 보인다.</summary>
    public void AddCrush(WorldFrame frame, Vector2 pos, float radius, float age, uint seed)
    {
        if (age is < 0f or >= 1.45f) return;
        var drain = Math.Clamp((age - 0.22f) / 0.95f, 0f, 1f);
        _bursts.Add(new Burst(pos, radius, 1f - drain * drain * (3f - 2f * drain), Math.Clamp((1.45f - age) / 0.6f, 0f, 1f), age));
        var flash = Math.Clamp(1f - age / 0.45f, 0f, 1f);
        frame.ShortLights.Add(new PointLight(pos, radius * 1.7f, HeaveLight, 0.05f * (1f - drain) + 0.55f * flash * flash, 24f));
        float Roll(int i, uint salt) => StableHash.ToUnit(StableHash.Of(seed, (uint)i, salt));

        // 밖으로 밀려나는 물막. 범위 끝에서 가라앉는다.
        const int around = 104, rows = 4;
        const float life = 0.38f;
        if (age < life)
            for (var i = 0; i < around; i++)
            {
                var a = (i + 0.7f * Roll(i, 0x61u)) / around * MathF.Tau;
                var dir = new Vector2(MathF.Cos(a), MathF.Sin(a));
                var finger = 0.5f + 0.5f * MathF.Sin(a * 9f + 6f * Roll(0, 0x62u) + 2.1f * MathF.Sin(a * 4f + 5f * Roll(1, 0x62u)));
                var pushed = (1f - MathF.Exp(-6.5f * age)) / (1f - MathF.Exp(-6.5f * life));
                // 갈래마다 밀려나는 거리가 달라 둥근 고리로 보이지 않는다.
                var ragged = 0.5f + 0.5f * MathF.Sin(a * 5f + 7f * Roll(2, 0x62u) + 1.8f * MathF.Sin(a * 2f + 4f * Roll(3, 0x62u)));
                var front = 14f + (radius * (0.56f + 0.24f * ragged + 0.12f * Roll(i, 0x68u)) - 14f) * pushed;
                var lift = 46f + 74f * finger + 46f * Roll(i, 0x63u);
                for (var j = 0; j < rows; j++)
                {
                    var along = (j + 0.6f * Roll(i * rows + j, 0x64u)) / (rows - 1);
                    var z = age * (lift * along - 0.5f * Gravity * age * (0.30f + 0.70f * along));
                    if (z < -2f) continue;
                    var size = 2.1f + 1.7f * Roll(i * rows + j, 0x65u) + front * 0.012f;
                    var gap = lift * age / rows * RotAcidMotion.Projection;
                    _film.Add(new Blob(pos + dir * (front + (0.75f * z + 6f) * along + 13f * (Roll(i * rows + j, 0x66u) - 0.5f)), MathF.Max(0f, z), new Vector2(size + 0.5f * gap, size),
                        MathF.Atan2(dir.Y * 60f - lift * RotAcidMotion.Projection, dir.X * 60f), Roll(i, 0x67u), (0.27f + 0.26f * finger) * Math.Clamp((life - age) / 0.18f, 0f, 1f), 0.1f, 0.12f));
                }
            }

        // 물막 위로 부서지는 줄기. 맞는 범위 안에 떨어진다.
        const int strands = 64, joints = 6;
        for (var i = 0; i < strands; i++)
        {
            float u = Roll(i, 0x71u), v = Roll(i, 0x72u);
            var a = (i + v) / strands * MathF.Tau * 5f;
            var dir = new Vector2(MathF.Cos(a), MathF.Sin(a));
            var start = 12f + 0.34f * radius * Roll(i, 0x73u);
            var lift = 105f + 165f * u * u;
            var reach = (0.96f * radius - start) * (0.30f + 0.70f * v) / (2f * lift / Gravity);
            for (var j = 0; j < joints; j++)
            {
                var w = Roll(i * joints + j, 0x74u);
                var along = (j + 0.75f * w) / (joints - 0.25f);
                var up = lift * (0.38f + 0.62f * along);
                var flight = 2f * up / Gravity;
                var ground = dir * (reach * (0.45f + 0.55f * along));
                var foot = pos + dir * start + ground * MathF.Min(age, flight);
                var size = 0.80f + 0.5f * w + 2.0f * w * w * w * w + 0.5f * along;
                if (age >= flight)
                {
                    var stain = 1f - (age - flight) / 0.6f;
                    if (stain > 0f && !InBog(foot)) _stains.Add(new Stain(foot, size * 1.25f, w, 0.7f * stain));
                    continue;
                }
                var gap = 0.6f * lift * age / joints;
                _film.Add(new Blob(foot, age * (up - 0.5f * Gravity * age), new Vector2(1.7f * size + 0.8f * gap * MathF.Exp(-10f * age), 1.55f * size),
                    MathF.Atan2(ground.Y - (up - Gravity * age) * RotAcidMotion.Projection, ground.X), w, 0.80f, 0.15f, 0.18f));
            }
        }
    }

    private const float Gravity = RotAcidMotion.Gravity;

    private static float Roll(FxSystem.Splash s, int i, uint salt) => StableHash.ToUnit(StableHash.Of((uint)s.Tick, (uint)i, salt));

    /// <summary>발 둘레의 물막. 위로 갈수록 빠르게 던져져 늘어나며 얇아지다가 구멍이 난다.</summary>
    private void AddCrown(FxSystem.Splash s, float age)
    {
        const int around = 40, rows = 5;
        const float life = 0.42f;
        if (age >= life) return;
        var side = new Vector2(-s.Dir.Y, s.Dir.X);
        for (var i = 0; i < around; i++)
        {
            var a = (i + 0.6f * Roll(s, i, 0x11u)) / around * MathF.Tau;
            var dir = side * MathF.Cos(a) + s.Dir * MathF.Sin(a);
            // 굵은 물기둥 몇 개 사이로 낮은 막이 이어진다. 다리가 지나가는 앞뒤는 낮고 양옆이 높다.
            var finger = 0.5f + 0.5f * MathF.Sin(a * 7f + 9f * Roll(s, 0, 0x12u) + 1.7f * MathF.Sin(a * 3f + 5f * Roll(s, 1, 0x12u)));
            var lift = (46f + 66f * MathF.Abs(MathF.Cos(a)) + 44f * finger + 26f * Roll(s, i, 0x17u)) * (0.55f + 0.45f * s.Strength);
            var outward = (60f + 40f * finger + 64f * Roll(s, i, 0x13u)) * s.Strength;
            for (var j = 0; j < rows; j++)
            {
                var along = (j + 0.5f * Roll(s, i * rows + j, 0x14u)) / (rows - 1);
                var z = age * (lift * along - 0.5f * Gravity * age * (0.35f + 0.65f * along));
                if (z < -2f) continue;
                var foot = s.Pos + s.Dir * (52f * age) + new Vector2(dir.X, dir.Y * 0.72f) * (9f + outward * age * (0.45f + 0.55f * along));
                var gap = lift * age / (rows - 1) * RotAcidMotion.Projection;
                var size = 3.1f + 1.7f * Roll(s, i * rows + j, 0x15u);
                _film.Add(new Blob(foot, MathF.Max(0f, z), new Vector2(size + 0.55f * gap, size), MathF.Atan2(dir.Y * 0.72f * outward - lift * RotAcidMotion.Projection, dir.X * outward), Roll(s, i, 0x16u),
                    (0.34f + 0.20f * finger) * Math.Clamp((life - age) / 0.20f, 0f, 1f)));
            }
        }
    }

    /// <summary>발치에서 부서지는 잔물줄기. 밑동에서 끝까지 조금씩 빠르게 던져진 마디들이 벌어지면서 방울로 끊겨 떨어진다.</summary>
    private void AddJets(FxSystem.Splash s, float age)
    {
        const int joints = 7;
        var side = new Vector2(-s.Dir.Y, s.Dir.X);
        var strands = (int)(13 * s.Strength);
        for (var i = 0; i < strands; i++)
        {
            float u = Roll(s, i, 0x51u), v = Roll(s, i, 0xA7u);
            var turn = (v - 0.22f) * 1.7f;
            var dir = side * ((i & 1) == 0 ? MathF.Cos(turn) : -MathF.Cos(turn)) + s.Dir * MathF.Sin(turn);
            var throwing = new Vector2(dir.X, dir.Y * 0.72f) * ((30f + 58f * u) * s.Strength);
            var lift = (84f + 150f * ((u * 7.3f + v) % 1f)) * (0.6f + 0.4f * s.Strength);
            for (var j = 0; j < joints; j++)
            {
                var w = Roll(s, i * joints + j, 0xE3u);
                // 마디 간격이 고르지 않아야 방울도 제각각 끊긴다.
                var along = (j + 0.75f * w) / (joints - 0.25f);
                var up = lift * (0.36f + 0.64f * along);
                var flight = 2f * up / Gravity;
                var air = MathF.Min(age, flight);
                // 굵기는 대부분 잘고 몇 개만 굵다. 옆으로 조금씩 흩어져 한 줄로 늘어서지 않는다.
                var r = Roll(s, i * joints + j, 0xE4u);
                var ground = throwing * (0.40f + 0.60f * along) + s.Dir * 24f
                           + new Vector2(r - 0.5f, 0.72f * (Roll(s, i * joints + j, 0xE5u) - 0.5f)) * (36f * s.Strength);
                var foot = s.Pos + dir * 8f + ground * air;
                var size = (0.62f + 0.5f * r + 1.7f * w * w * w * w * w + 0.7f * along * along * along) * (0.75f + 0.25f * s.Strength);
                if (age >= flight)
                {
                    // 떨어진 자리에 납작한 얼룩이 잠깐 남는다. 늪에 떨어진 것은 늪에 섞인다.
                    var stain = 1f - (age - flight) / 0.55f;
                    if (stain > 0f && !InBog(foot)) _stains.Add(new Stain(foot, size * 1.25f, w, 0.72f * stain));
                    continue;
                }
                var stretch = new Vector2(ground.X, ground.Y - (up - Gravity * air) * RotAcidMotion.Projection);
                var strand = new Vector2(throwing.X * 0.54f, throwing.Y * 0.54f - lift * 0.64f * RotAcidMotion.Projection);
                var joined = MathF.Exp(-13f * age);   // 1이면 줄기 방향, 0이면 날아가는 방향
                var heading = Vector2.Normalize(strand) * joined + Vector2.Normalize(stretch) * (1f - joined);
                var gap = strand.Length() * air / joints;
                _film.Add(new Blob(foot, air * (up - 0.5f * Gravity * air), new Vector2(1.6f * size * (1.12f + 0.0016f * stretch.Length()) + 0.8f * gap * joined, 1.6f * size),
                    MathF.Atan2(heading.Y, heading.X), w, 0.45f + 0.55f * MathF.Min(1f, 0.6f * gap / size)));   // 갓 나온 줄기는 마디가 겹쳐 있어 얇게 더한다
            }
        }
    }

    private bool InBog(Vector2 p)
    {
        foreach (var bog in _bogs)
            if (bog.Level > 0.7f && Vector2.Distance(Geo.ClosestOnSegment(p, bog.From, bog.From + bog.Span), p) < bog.Radius) return true;
        return false;
    }

    /// <summary>덩어리가 바닥에 부딪혀 터진 자리. 한쪽으로 더 많이 튀도록 방향과 거리를 착탄마다 바꾼다. <paramref name="rim"/>만큼 벌어진 데서 시작하면 방울이 한 점에 겹쳐 공처럼 부풀지 않는다.</summary>
    private void AddBurst(uint key, Vector2 pos, float radius, float age, float seed, int strands, float rim)
    {
        const int joints = 4;
        var lean = new Vector2(MathF.Cos(seed * MathF.Tau), MathF.Sin(seed * MathF.Tau));
        for (var i = 0; i < strands; i++)
        {
            float u = StableHash.ToUnit(StableHash.Of(key, (uint)i)), v = StableHash.ToUnit(StableHash.Of(key, (uint)i, 0x2Fu));
            var a = (i + 0.8f * v) / strands * MathF.Tau;
            var dir = new Vector2(MathF.Cos(a), MathF.Sin(a));
            var lift = (52f + 92f * u) * (rim > 0f ? 0.72f : 1f);
            var reach = radius * (0.42f + 0.60f * v) * (0.72f + 0.28f * Vector2.Dot(dir, lean)) / (2f * lift / Gravity);
            for (var j = 0; j < joints; j++)
            {
                var w = StableHash.ToUnit(StableHash.Of(key, (uint)(i * joints + j), 0x6Bu));
                var along = (j + 0.7f * w) / (joints - 0.3f);
                var up = lift * (0.35f + 0.65f * along);
                var z = age * (up - 0.5f * Gravity * age);
                if (z < 0f) continue;
                var ground = new Vector2(dir.X, dir.Y * 0.72f) * (reach * (0.4f + 0.6f * along));
                var size = (1.5f + 1.5f * w * w + 0.7f * along) * (rim > 0f ? 0.58f : 1f);
                var stretch = rim > 0f ? 3.1f : 1.5f;
                var gap = 0.65f * lift * age / joints;
                _film.Add(new Blob(pos + new Vector2(dir.X, dir.Y * 0.72f) * (rim * (0.45f + 0.75f * w)) + ground * age, z, new Vector2(stretch * size + 0.6f * gap * MathF.Exp(-9f * age), 1.5f * size),
                    MathF.Atan2(ground.Y - (up - Gravity * age) * RotAcidMotion.Projection, ground.X), w, rim > 0f ? 0.62f : 0.85f, 0.55f));
            }
        }
    }

    /// <summary>
    /// 모르덴이 공격을 준비하는 몸. 바닥에 길이나 방향을 긋지 않고 몸에서 끓어오르는 담즙으로 알린다.
    /// 돌진은 등과 어깨의 종기가 부풀고 침을 흘리며 뒷발로 바닥을 긁어 담즙을 뒤로 차올린다(튀는 반대쪽이 달려올 방향). 뿌리기는 바닥의 담즙을 배로 빨아올려 부풀리다 새어 나온다.
    /// 넓은 내려찍기는 배에서 팔을 타고 오른 담즙이 치켜든 주먹에 엉긴다.
    /// 다치지 않는 그림이라 몸 둘레를 벗어나지 않는다. 모두 준비를 시작한 뒤의 시간으로 계산한다. 돌려주는 값은 진행률(0..1).
    /// </summary>
    public float AddHeave(WorldFrame frame, Enemy e, in RotfeastArt.Heave h, Vector2 foot, int pose, float alpha, float interpolation)
    {
        var time = MathF.Max(0f, h.Time - (1f - interpolation) * World.Dt);
        var u = Math.Clamp(time / h.Duration, 0f, 1f);
        _heaving = true;
        _left = (h with { Time = time }, default, 0f, alpha, (frame.StageTick + interpolation) * World.Dt);
        if (h.Kind == RotfeastArt.HeaveKind.Rush) AddPawing(frame, e, h, foot, pose, time, u, alpha);
        else if (h.Kind == RotfeastArt.HeaveKind.Crush) AddClench(frame, e, h, foot, pose, time, u, alpha);
        else AddRetch(frame, h, foot, RotfeastArt.BellyOffset(e, pose), time, u, alpha);
        return u;
    }

    /// <summary>뿌리기 전. 배 거죽을 뚫고 물집이 부풀고 밑으로 새어 떨어진다.</summary>
    private void AddRetch(WorldFrame frame, in RotfeastArt.Heave h, Vector2 foot, Vector2 belly, float time, float u, float alpha)
    {
        var seed = h.Seed;
        float Roll(int i, uint salt) => StableHash.ToUnit(StableHash.Of(seed, (uint)i, salt));
        // 등을 보이면 배와 거기로 모이는 줄기는 몸 뒤로 넘어간다.
        var turned = h.Dir.Y < -0.35f;
        var front = turned ? -9f : 3f;
        var height = (front - belly.Y) / RotAcidMotion.Projection;
        var core = foot + new Vector2(belly.X, front);
        frame.ShortLights.Add(new PointLight(foot + new Vector2(h.Dir.X, h.Dir.Y * 0.72f) * 12f, 62f + 74f * u, HeaveLight, alpha * (0.12f + 0.95f * u * u), 44f));

        // 물집은 제각각 부풀었다 꺼지며 끝으로 갈수록 붙어 한 덩어리로 번들거린다.
        const int boils = 20;
        for (var i = 0; i < boils; i++)
        {
            float v = Roll(i, 0x81u), w = Roll(i, 0x82u);
            var start = 0.08f + 0.62f * i / boils;
            if (u < start) continue;
            var a = i * 2.4f + v;
            var spread = MathF.Sqrt((i + 0.5f) / boils);
            var swell = MathF.Min(1f, (u - start) / 0.22f) * (0.72f + 0.28f * MathF.Sin(time * (11f + 9f * w) + v * MathF.Tau));
            var size = (2.6f + 3.6f * w * w) * swell * (0.75f + 0.45f * u);
            var at = new Vector2(MathF.Cos(a) * 15f, MathF.Sin(a) * 13f) * spread;
            _film.Add(new Blob(core + new Vector2(at.X, 0f), height - at.Y / RotAcidMotion.Projection, new Vector2(1.7f * size, 1.55f * size), a, 0.6f + 0.4f * v,
                0.62f, 0.35f, 0.20f + 0.50f * u * u));
        }

        AddDrips(h, core, height, time, u, alpha);
        AddDraw(h, foot, core, height, time);
        _left = _left with { At = core, Height = height };
    }

    /// <summary>배 밑으로 새어 떨어지는 점액. 뒤로 갈수록 잦다.</summary>
    private void AddDrips(in RotfeastArt.Heave h, Vector2 core, float height, float time, float u, float alpha)
    {
        var seed = h.Seed;
        float Roll(int i, uint salt) => StableHash.ToUnit(StableHash.Of(seed, (uint)i, salt));
        for (var i = 0; i < 22; i++)
        {
            float v = Roll(i, 0x91u), w = Roll(i, 0x92u);
            var born = h.Duration * MathF.Sqrt((i + 0.6f * v) / 22f);
            var since = time - born;
            if (since < 0f) break;
            var top = height - 9f - 5f * w;
            var fall = MathF.Sqrt(2f * MathF.Max(1f, top) / Gravity);
            var at = core + new Vector2((v - 0.5f) * 30f, 3f * w);
            var size = 1.3f + 1.6f * w * w;
            if (since < fall)
                _film.Add(new Blob(at, top - 0.5f * Gravity * since * since, new Vector2(1.5f * size * (1.2f + 5f * since), 1.4f * size), MathF.PI / 2f, v, 0.95f, 0.2f, 0.6f * u));
            else if (!InBog(at))
                _stains.Add(new Stain(at, size * 1.5f, v, alpha * 0.8f * Math.Clamp(1f - (since - fall) / 0.8f, 0f, 1f)));
        }
    }

    private static readonly Rgb HeaveLight = new(176, 201, 52);

    /// <summary>
    /// 넓은 내려찍기 전. 맨주먹으로 치는 내려치기와 갈리는 표시라 드는 순간부터 다르다. 배에서 어깨를 넘어 오른 담즙이 주먹을 감싸 부풀고, 무거워진 만큼 줄줄 흘러내린다.
    /// </summary>
    private void AddClench(WorldFrame frame, Enemy e, in RotfeastArt.Heave h, Vector2 foot, int pose, float time, float u, float alpha)
    {
        var seed = h.Seed;
        float Roll(int i, uint salt) => StableHash.ToUnit(StableHash.Of(seed, (uint)i, salt));
        const float front = 4f;
        var shown = RotfeastArt.TryFist(e, u, out var fist);
        // 몸에 가려진 동안에는 어깨 너머로 빛만 샌다.
        if (!shown) fist = new Vector2(h.Dir.X * 8f, -92f);
        var height = (front - fist.Y) / RotAcidMotion.Projection;
        var core = foot + new Vector2(fist.X, front);
        frame.ShortLights.Add(new PointLight(core, 66f + 62f * u, HeaveLight, alpha * (0.22f + 0.95f * u * u), height));

        if (shown)
        {
            // 주먹을 감싼 덩어리. 아래로 처지고 끝으로 갈수록 커져 손보다 굵어진다.
            const int lumps = 26;
            var full = 0.45f + 0.75f * MathF.Min(1f, u / 0.75f);
            for (var i = 0; i < lumps; i++)
            {
                float v = Roll(i, 0x101u), w = Roll(i, 0x102u);
                if (u < 0.30f * i / lumps) continue;
                var a = i * 2.4f + 1.3f * v;
                var spread = MathF.Sqrt((i + 0.5f) / lumps);
                var throb = 0.86f + 0.14f * MathF.Sin(time * (12f + 9f * w) + v * MathF.Tau);
                var at = new Vector2(MathF.Cos(a) * 14f, MathF.Sin(a) * 12.5f + 4f * spread * u) * (spread * full);
                // 토해 낸 덩어리와 같은 재질이다. 셋 중 하나는 검은 찌꺼기라 한 색으로 뭉개지지 않는다.
                var dark = i % 3 == 0;
                var size = (dark ? 3.6f + 1.4f * w : 2.4f + 3.0f * w * w) * throb * (0.55f + 0.55f * full);
                _film.Add(new Blob(core + new Vector2(at.X, 0f), height - at.Y / RotAcidMotion.Projection, new Vector2(1.65f * size, 1.5f * size), a, dark ? 0f : 0.75f + 0.25f * v,
                    dark ? 0.85f : 0.52f, 1f, dark ? 0f : 0.10f + 0.62f * u * u));
            }

            // 배에서 어깨를 넘어 주먹으로 모이는 줄기.
            var belly = RotfeastArt.BellyOffset(e, pose);
            // 얼굴을 덮지 않게 치켜든 팔과 어깨 쪽으로 돌아 오른다.
            var shoulder = new Vector2(fist.X - h.Dir.X * 21f - 14f * (1f - MathF.Abs(h.Dir.X)), 0.5f * (fist.Y + belly.Y) - 4f);
            var bend = 2f * shoulder - 0.5f * (belly + fist);
            const int threads = 13, joints = 8;
            const float travel = 0.24f;
            for (var i = 0; i < threads; i++)
            {
                float v = Roll(i, 0x111u), w = Roll(i, 0x112u);
                var since = time - (h.Duration * 0.80f - travel) * (i + 0.6f * v) / threads;
                if (since < 0f || since > travel * 1.5f) continue;
                Vector2 At(float s)
                {
                    var from = belly + new Vector2((v - 0.5f) * 26f, (w - 0.5f) * 16f);
                    return from * ((1f - s) * (1f - s)) + (bend + new Vector2((w - 0.5f) * 30f, (v - 0.5f) * 16f)) * (2f * s * (1f - s)) + fist * (s * s);
                }
                for (var j = 0; j < joints; j++)
                {
                    var z = Roll(i * joints + j, 0x113u);
                    var q = since / travel - (j + 0.6f * z) * 0.060f;
                    if (q is < 0f or > 1f) continue;
                    var at = At(q);
                    var move = at - At(MathF.Max(0f, q - 0.05f));
                    var size = (1.75f - 0.12f * j + 0.7f * z) * (0.8f + 0.3f * u);
                    _film.Add(new Blob(foot + new Vector2(at.X, front), (front - at.Y) / RotAcidMotion.Projection, new Vector2(1.45f * size + 0.6f * move.Length(), 1.35f * size),
                        MathF.Atan2(move.Y, move.X), 0.5f + 0.5f * z, 0.78f, 0.35f, 0.10f + 0.30f * q));
                }
            }

            // 휘둘러 내리는 동안 주먹 뒤로 끌리는 자락.
            if (u > 0.87f && RotfeastArt.TryFist(e, 0.86f, out var top))
                for (var i = 0; i < 16; i++)
                {
                    float v = Roll(i, 0x121u), w = Roll(i, 0x122u);
                    var q = (i + v) / 16f;
                    var at = Vector2.Lerp(fist, top, q) + new Vector2(0f, -13f * MathF.Sin(q * MathF.PI));
                    var size = (4.6f - 3.0f * q) * (0.7f + 0.6f * w);
                    var turn = top - fist;
                    _film.Add(new Blob(foot + new Vector2(at.X, front), (front - at.Y) / RotAcidMotion.Projection, new Vector2(2.3f * size, 1.3f * size), MathF.Atan2(turn.Y, turn.X), w,
                        0.72f * (1f - 0.6f * q), 0.6f, 0.45f * (1f - q)));
                }
        }

        // 흘러내리는 담즙. 떨어져 나온 순간의 주먹에서 곧장 떨어진다.
        const int drips = 22;
        for (var i = 0; i < drips; i++)
        {
            float v = Roll(i, 0x131u), w = Roll(i, 0x132u);
            var born = h.Duration * (0.10f + 0.88f * MathF.Sqrt((i + 0.6f * v) / drips));
            var since = time - born;
            if (since < 0f) break;
            if (!RotfeastArt.TryFist(e, born / h.Duration, out var from)) continue;
            var top = (front - from.Y) / RotAcidMotion.Projection - 10f - 5f * w;
            var fall = MathF.Sqrt(2f * MathF.Max(1f, top) / Gravity);
            var at = foot + new Vector2(from.X + (v - 0.5f) * 24f, front + 2f * w);
            var size = 1.3f + 1.9f * w * w;
            if (since < fall)
                _film.Add(new Blob(at, top - 0.5f * Gravity * since * since, new Vector2(1.5f * size * (1.1f + 3.5f * since), 1.4f * size), MathF.PI / 2f, v, 0.95f, 0.3f, 0.15f + 0.30f * u));
            else if (!InBog(at))
                _stains.Add(new Stain(at, size * 1.6f, v, alpha * 0.8f * Math.Clamp(1f - (since - fall) / 0.8f, 0f, 1f)));
        }
    }

    /// <summary>돌진 전. 종기가 부풀고 침이 늘어지며 뒷발이 바닥을 긁는다.</summary>
    private void AddPawing(WorldFrame frame, Enemy e, in RotfeastArt.Heave h, Vector2 foot, int pose, float time, float u, float alpha)
    {
        var seed = h.Seed;
        float Roll(int i, uint salt) => StableHash.ToUnit(StableHash.Of(seed, (uint)i, salt));
        // 빛이 달려들 쪽으로 쏠리며 앞 바닥부터 물든다.
        frame.ShortLights.Add(new PointLight(foot + new Vector2(h.Dir.X, h.Dir.Y * 0.72f) * (10f + 34f * u), 64f + 70f * u, HeaveLight, alpha * (0.10f + 0.80f * u * u), 30f));

        // 등과 어깨의 종기. 몸을 돌려도 늘 보인다.
        const int sores = 15;
        for (var i = 0; i < sores; i++)
        {
            float v = Roll(i, 0xC1u), w = Roll(i, 0xC2u);
            var start = 0.04f + 0.60f * i / sores;
            if (u < start) continue;
            var a = i * 2.4f + v;
            var at = new Vector2(MathF.Cos(a) * 29f + h.Dir.X * 7f, -72f + MathF.Sin(a) * 20f) * new Vector2(MathF.Sqrt((i + 0.5f) / sores), 1f);
            var swell = MathF.Min(1f, (u - start) / 0.25f) * (0.80f + 0.20f * MathF.Sin(time * (13f + 8f * w) + v * MathF.Tau));
            var size = (1.9f + 2.1f * w * w) * swell * (0.8f + 0.35f * u);
            var on = foot + new Vector2(at.X, 3f);
            var z = (3f - at.Y) / RotAcidMotion.Projection;
            _film.Add(new Blob(on, z, new Vector2(1.75f * size, 1.6f * size), a, 0.7f + 0.3f * v, 1f, 0.3f, 0.25f + 0.35f * u * u));
            // 부푼 종기에서 한 줄기씩 흘러내린다.
            var run = MathF.Max(0f, u - start - 0.18f) * h.Duration;
            for (var j = 1; j <= 4 && run > 0f; j++)
            {
                var down = MathF.Min(26f, 60f * run) * j / 4f;
                _film.Add(new Blob(on + new Vector2(1.6f * MathF.Sin(down * 0.3f + v * 6f), 0f), z - down, new Vector2(2.2f + 0.42f * size, 1.25f + (j == 4 ? 0.9f : 0f)), MathF.PI / 2f, 0.6f, 0.75f, 0.2f, 0.35f * u));
            }
        }

        // 벌린 입에서 늘어지는 침.
        if (RotfeastArt.TryMouth(e, pose, out var mouth))
            for (var i = 0; i < 4; i++)
            {
                float v = Roll(i, 0xD1u), w = Roll(i, 0xD2u);
                var length = (10f + 34f * u) * (0.45f + 0.75f * w);
                for (var j = 0; j < 8; j++)
                {
                    var q = j / 7f;
                    var sway = -h.Dir.X * 9f * q * q * u + 2.4f * MathF.Sin(time * 9f + 3f * q + i * 2f) * q;
                    var size = j == 7 ? 1.7f + w : 1.25f - 0.45f * q;
                    _film.Add(new Blob(foot + new Vector2(mouth.X + (v - 0.5f) * 8f + sway, 4f), (4f - mouth.Y) / RotAcidMotion.Projection - length * q,
                        new Vector2(1.5f * size + 0.10f * length, 1.5f * size), MathF.PI / 2f, 0.7f, 0.80f, 0.15f, 0.45f));
                }
            }

        var heel = foot + RotfeastArt.HeelOffset(e);
        AddKicks(h, heel, time, alpha);
        _left = _left with { At = heel };
    }

    /// <summary>뒷발질마다 부챗살처럼 뒤로 튀는 담즙. 달려 나간 뒤에도 이미 찬 것은 마저 떨어진다.</summary>
    private void AddKicks(in RotfeastArt.Heave h, Vector2 heel, float time, float alpha)
    {
        const int strands = 11, joints = 6;
        const float beat = 0.19f;
        var seed = h.Seed;
        float Roll(int i, uint salt) => StableHash.ToUnit(StableHash.Of(seed, (uint)i, salt));
        var back = -h.Dir;
        var side = new Vector2(-h.Dir.Y, h.Dir.X);
        for (var k = 0; k * beat + 0.08f < MathF.Min(time, h.Duration); k++)
        {
            var age = time - 0.08f - k * beat;
            var force = 0.70f + 0.30f * MathF.Min(1f, k * beat / h.Duration * 1.4f);
            for (var i = 0; i < strands; i++)
            {
                var n = k * strands + i;
                float v = Roll(n, 0xA1u), w = Roll(n, 0xA2u);
                var turn = ((i + v) / strands - 0.5f) * 1.25f;
                var dir = back * MathF.Cos(turn) + side * MathF.Sin(turn);
                var throwing = new Vector2(dir.X, dir.Y * 0.72f) * ((62f + 104f * w) * force);
                var lift = (84f + 128f * v * v) * force;
                for (var j = 0; j < joints; j++)
                {
                    var z = Roll(n * joints + j, 0xA3u);
                    var along = (j + 0.7f * z) / joints;
                    var up = lift * (0.40f + 0.60f * along);
                    var flight = 2f * up / Gravity;
                    var ground = throwing * (0.45f + 0.55f * along);
                    var at = heel + ground * MathF.Min(age, flight);
                    var size = 0.95f + 1.3f * z * z * z + 0.6f * along;
                    if (age >= flight)
                    {
                        var stain = 1f - (age - flight) / 0.6f;
                        if (stain > 0f && !InBog(at)) _stains.Add(new Stain(at, size * 1.35f, z, 0.75f * stain * alpha));
                        continue;
                    }
                    var gap = throwing.Length() * 0.55f * age / joints;
                    _film.Add(new Blob(at, age * (up - 0.5f * Gravity * age), new Vector2(1.9f * size + 0.7f * gap * MathF.Exp(-7f * age), 1.55f * size),
                        MathF.Atan2(ground.Y - (up - Gravity * age) * RotAcidMotion.Projection, ground.X), z, 0.80f, 0.1f, 0.30f));
                }
            }
        }
    }

    /// <summary>뿌리기 전 들숨. 발 둘레 바닥에서 담즙 줄기가 떨어져 나와 배로 빨려 들어간다. 안으로만 움직이므로 날아오는 탄과 헷갈리지 않는다.</summary>
    private void AddDraw(in RotfeastArt.Heave h, Vector2 foot, Vector2 core, float height, float time)
    {
        const int threads = 16, joints = 9;
        const float travel = 0.34f;
        var seed = h.Seed;
        float Roll(int i, uint salt) => StableHash.ToUnit(StableHash.Of(seed, (uint)i, salt));
        for (var i = 0; i < threads; i++)
        {
            float v = Roll(i, 0xB1u), w = Roll(i, 0xB2u);
            // 마지막 줄기도 쏘기 직전에는 배에 닿는다.
            var born = (h.Duration - travel * 1.25f) * (i + 0.7f * v) / threads;
            var since = time - born;
            if (since < 0f || since > travel * 1.5f) continue;
            var a = i * 2.4f + v;
            var from = foot + new Vector2(MathF.Cos(a), 0.62f * MathF.Sin(a)) * (34f + 26f * w);
            for (var j = 0; j < joints; j++)
            {
                var z = Roll(i * joints + j, 0xB3u);
                var q = since / travel - (j + 0.6f * z) * 0.052f;
                if (q is < 0f or > 1f) continue;
                Vector2 At(float s) => Vector2.Lerp(from, core, s * s) + new Vector2(MathF.Sin(s * 3.1f) * 9f * (w - 0.5f), 0f);
                float Up(float s) => height * MathF.Pow(s, 1.5f);
                var s0 = MathF.Max(0f, q - 0.04f);
                var move = At(q) - At(s0) - new Vector2(0f, (Up(q) - Up(s0)) * RotAcidMotion.Projection);
                var size = (2.0f - 0.12f * j + 0.9f * z) * (1f - 0.35f * q);
                _film.Add(new Blob(At(q), Up(q), new Vector2(1.5f * size + 1.1f * move.Length(), 1.45f * size), MathF.Atan2(move.Y, move.X), 0.5f + 0.5f * z, 0.85f, 0.25f, 0.5f * q));
            }
        }
    }

    /// <summary>
    /// 토해 낸 담즙 덩어리. 매끈한 방울이 아니라 크기가 제각각인 살점과 점액이 엉겨 뒤집히며 날아가고, 끈적한 가닥이 뒤로 늘어지다 끊긴다.
    /// 지나온 길에는 흘린 점액이 떨어져 얼룩진다. 모두 지나온 궤적에서 계산하므로 꼬리도 포물선을 따른다.
    /// 늪에서 튄 독물과 뿌리는 탄막은 같은 재질을 작게 뭉친 것이다. 피해야 하는 것이라 여럿이 깔려도 읽히도록 속과 바닥이 빛난다.
    /// 튄 독물은 낮은 포물선으로 한 번에 떨어진다. 탄막은 빈틈이 읽히도록 단단히 뭉쳐, 찢긴 짧은 꼬리만 끌고 바닥을 스치며 나아간다.
    /// </summary>
    public void AddGlob(WorldFrame frame, Projectile p, float interpolation, CarriedLightDef light)
    {
        var shot = p.Def.Id == RotAcidMotion.ShotId;
        var small = RotAcidMotion.Small(p.Def.Id);
        var spit = p.Def.Id == RotAcidMotion.SpitId;
        var foot = Vector2.Lerp(p.PrevPos, p.Pos, interpolation);
        var speed = MathF.Max(1f, p.Vel.Length());
        var forward = p.Vel / speed;
        var lag = Vector2.Distance(p.Pos, foot);
        var distance = Math.Max(0f, p.Age * speed - lag);
        var remaining = p.RangeLeft + lag;
        var age = distance / speed;
        if (spit && distance < RotAcidMotion.SpitReach) return;   // 아직 입속을 지나는 중
        float Roll(int i, uint salt) => StableHash.ToUnit(StableHash.Of(p.Id.Key, (uint)(p.SpawnTick * 64 + i), salt));
        float HeightAt(float back) => shot ? RotAcidMotion.ShotHeight(age - back / speed)
            : spit ? RotAcidMotion.SpitHeight(distance - back, remaining + back, speed)
            : small ? RotAcidMotion.SpatterHeight(distance - back, remaining + back, speed)
            : RotAcidMotion.Height(distance - back, remaining + back);
        // 화면에서 나아가는 방향. 높이가 변하는 만큼 위아래로 기운다.
        Vector2 Heading(float back)
        {
            var climb = (HeightAt(back) - HeightAt(back + 3f)) / 3f;
            return Vector2.Normalize(new Vector2(forward.X, forward.Y - climb * RotAcidMotion.Projection));
        }

        // 작은 탄은 한꺼번에 수십 발이라 점광원 자리(LightMath.MaxLights)를 쓰지 않고 바닥 빛만 더한다.
        if (small) _glows.Add((foot, (shot ? 1f : 0.7f) * MathF.Min(1f, age / 0.1f) * (1f - 0.35f * MathF.Min(1f, HeightAt(0f) / 22f))));
        else frame.ShortLights.Add(new PointLight(foot, light.Radius, light.Color, light.Intensity, HeightAt(0f)));
        var heading = Heading(0f);
        var across = new Vector2(-heading.Y, heading.X);
        var radius = p.Radius * (small ? 1.45f : 1.15f);
        var angle = MathF.Atan2(heading.Y, heading.X);

        // 엉긴 덩어리. 조각마다 도는 빠르기가 달라 날아가는 동안 윤곽이 계속 뒤틀린다.
        for (var i = 0; i < (shot ? 7 : small ? 9 : 10); i++)
        {
            float u = Roll(i, 0x21u), v = Roll(i, 0x22u);
            var spin = v * MathF.Tau + i * 2.4f + age * (3f + 5f * u);
            var orbit = radius * (shot ? 0.12f + 0.50f * u : small ? 0.30f + 0.95f * u : 0.25f + 0.85f * u);
            var offset = heading * (MathF.Cos(spin) * orbit * 1.35f - radius * 0.25f) + across * (MathF.Sin(spin) * orbit * 0.84f);
            // 셋 중 하나는 삭다 만 검은 찌꺼기
            var dark = i % 3 == 0;
            var size = radius * (dark ? 0.40f + 0.14f * v : 0.36f + 0.36f * v * v) * (shot ? 1.12f : small ? 0.96f : 1f);
            _film.Add(new Blob(foot + new Vector2(offset.X, 0f), HeightAt(0f) - offset.Y / RotAcidMotion.Projection, new Vector2(size * ((shot ? 1.75f : 1.15f) + 0.5f * u), size * (shot ? 0.82f : 1f)),
                angle + (v - 0.5f) * (shot ? 0.7f : 1.6f), dark ? 0f : 0.75f + 0.25f * v, dark ? 1.15f : 0.70f, 1f, !small || dark ? 0f : shot ? 1f : 0.6f));
        }

        // 뒤로 끌리는 점액 가닥. 뿌리는 굵고 갈수록 가늘어지며 끝은 방울로 끊긴다.
        const int joints = 9;
        for (var s = 0; s < (shot ? 3 : small ? 2 : 4); s++)
        {
            float u = Roll(s, 0x31u), v = Roll(s, 0x32u);
            var length = MathF.Min(distance, shot ? 9f + 11f * u : small ? 9f + 9f * u : 20f + 30f * u);
            var root = radius * (shot ? 0.62f * (s - 1) + 0.3f * (v - 0.5f) : (v - 0.5f) * 1.25f);
            for (var j = 0; j < joints; j++)
            {
                var w = Roll(s * joints + j, 0x33u);
                var along = (j + 0.6f * w) / joints;
                var back = length * along + radius * 0.3f;
                if (back > distance) break;
                var turn = Heading(back);
                var side = new Vector2(-turn.Y, turn.X) * (root * (1f - (shot ? 0.1f : 0.55f) * along) + MathF.Sin(age * (9f + 3f * u) - along * 5.5f + s * 2.1f) * (shot ? 1.6f : 4.2f) * along);
                // 늦게 떨어져 나온 끝일수록 무거워 처진다.
                var sag = (small ? 3f : 15f) * along * along;
                var size = radius * (shot ? 0.52f - 0.42f * along : 0.40f - 0.25f * along) * (0.65f + 0.7f * w);
                _film.Add(new Blob(foot - forward * back + new Vector2(side.X, 0f), MathF.Max(0f, HeightAt(back) - sag - side.Y / RotAcidMotion.Projection),
                    new Vector2(size + 0.85f * length / joints * (1f - 0.55f * along * along), size), MathF.Atan2(turn.Y, turn.X), 0.55f + 0.45f * w,
                    0.88f - 0.22f * along, 0.75f, shot ? 0.8f * (1f - along) : 0f));
            }
        }

        if (shot)
        {
            // 바닥을 칠 때마다 자국만 남는다. 물보라까지 튀기면 탄과 섞여 빈틈이 안 읽힌다.
            for (var hit = age - RotAcidMotion.ShotDrop; hit > 0f; hit -= RotAcidMotion.ShotSkip)
            {
                if (hit > 0.6f) continue;
                var at = foot - forward * (hit * speed);
                var key = StableHash.Of(p.Id.Key, (uint)MathF.Round((age - hit) * 100f));
                if (!InBog(at)) _stains.Add(new Stain(at, 2.6f + 1.4f * StableHash.ToUnit(key), StableHash.ToUnit(key), 0.6f * (1f - hit / 0.6f)));
            }
            return;
        }

        // 지나온 길에 흘린 점액. 가까운 것은 아직 떨어지는 중이고 먼저 흘린 것은 바닥에 눌려 있다.
        const float drip = 17f;
        for (var i = (int)(distance / drip); i >= 1 && i > distance / drip - 9f; i--)
        {
            float u = Roll(i, 0x41u), v = Roll(i, 0x42u);
            if (u < (small ? 0.62f : 0.28f)) continue;
            var back = distance - (i - 0.8f * v) * drip;
            if (back < 4f) continue;
            var time = back / speed;
            var start = HeightAt(back) - 3f;
            var fall = MathF.Sqrt(MathF.Max(0f, 2f * start / Gravity));
            var carried = MathF.Min(time, fall) * 0.45f * speed;
            var at = foot - forward * (back - carried) + new Vector2(-forward.Y, forward.X * 0.72f) * ((v - 0.5f) * 9f);
            var size = 1.0f + 1.5f * u * v;
            if (time < fall)
                _film.Add(new Blob(at, start - 0.5f * Gravity * time * time, new Vector2(1.5f * size * (1f + 2.2f * time), 1.5f * size), MathF.PI / 2f, v, 1f, 0.6f));
            else if (!InBog(at))
                _stains.Add(new Stain(at, size * 1.5f, v, 0.75f * Math.Clamp(1f - (time - fall) / 0.7f, 0f, 1f) * Math.Clamp(remaining / speed / 0.12f, 0f, 1f)));
        }
    }

    public void Draw(SpriteBatch batch, Texture2D pixel, Matrix world, RenderTarget2D target, Texture2D? ground, Texture2D? normals, Texture2D light,
                     Vector2 camera, Vector2 viewSize, float time, RoomMesh? room, IsoMath? iso)
    {
        if (!_heaving && time - _left.Clock is > 0f and < 1.5f)
        {
            var h = _left.Heave;
            var since = h.Time + time - _left.Clock;
            if (h.Kind == RotfeastArt.HeaveKind.Rush) AddKicks(h, _left.At, since, _left.Alpha);
            else if (h.Kind == RotfeastArt.HeaveKind.Spray) AddDrips(h, _left.At, _left.Height, since, h.Time / h.Duration, _left.Alpha);
        }
        if (_pools.Count == 0 && _bogs.Count == 0 && _bursts.Count == 0 && _film.Count == 0 && _stains.Count == 0) return;
        var p = effect.Parameters;
        p["MatrixTransform"].SetValue(world * Matrix.CreateOrthographicOffCenter(0, target.Width, target.Height, 0, 0, -1));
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
        p["Joints"].SetValue(normals is null ? 0f : 1f);
        if (normals is not null) p["NormalTexture"].SetValue(normals);
        batch.Begin(SpriteSortMode.Immediate, BlendState.AlphaBlend, SamplerState.LinearClamp, null, RasterizerState.CullNone, effect);
        effect.CurrentTechnique = effect.Techniques["Crush"];
        foreach (var b in _bursts)
        {
            p["Burst"].SetValue(new XnaVector4(b.Pos.X, b.Pos.Y, b.Radius, b.Level));
            p["Struck"].SetValue(new XnaVector2(b.Age, b.Wet));
            BatchX.Centered(batch, pixel, b.Pos, new Vector2(2.04f * b.Radius), Color.White);
        }
        effect.CurrentTechnique = effect.Techniques["Swamp"];
        p["Splashes"].SetValue(_splashes);
        foreach (var bog in _bogs)
        {
            p["Path"].SetValue(new XnaVector4(bog.From.X, bog.From.Y, bog.Span.X, bog.Span.Y));
            p["Swamp"].SetValue(new XnaVector4(bog.Radius, bog.Level, bog.Rising, 0f));
            var width = 3.1f * bog.Radius;
            batch.Draw(pixel, (bog.From + bog.Span * 0.5f).ToXna(), null, Color.White, MathF.Atan2(bog.Span.Y, bog.Span.X),
                new XnaVector2(pixel.Width, pixel.Height) * 0.5f,
                new XnaVector2((bog.Span.Length() + width) / pixel.Width, width / pixel.Height), SpriteEffects.None, 0f);
        }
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
        if (_stains.Count > 0)
        {
            effect.CurrentTechnique = effect.Techniques["Stain"];
            batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, null, RasterizerState.CullNone, effect);
            foreach (var d in _stains)
                batch.Draw(pixel, d.Foot.ToXna(), null, new Color(d.Seed, 0f, 0f, d.Alpha), 0f, new XnaVector2(pixel.Width, pixel.Height) * 0.5f,
                    new XnaVector2(3.8f * d.Radius / pixel.Width, 2f * d.Radius / pixel.Height), SpriteEffects.None, 0f);
            batch.End();
        }
        if (_glows.Count > 0)
        {
            effect.CurrentTechnique = effect.Techniques["Glow"];
            batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, null, RasterizerState.CullNone, effect);
            foreach (var (foot, strength) in _glows)
                batch.Draw(pixel, foot.ToXna(), null, new Color(0f, 0f, 0f, strength), 0f, new XnaVector2(pixel.Width, pixel.Height) * 0.5f,
                    new XnaVector2(44f / pixel.Width, 25f / pixel.Height), SpriteEffects.None, 0f);
            batch.End();
        }
        if (_film.Count > 0) DrawFilm(batch, pixel, target);
    }

    /// <summary>공중의 독물: 두께를 따로 모은 뒤 문턱을 넘는 곳만 한 액면으로 그린다.</summary>
    private void DrawFilm(SpriteBatch batch, Texture2D pixel, RenderTarget2D target)
    {
        var device = batch.GraphicsDevice;
        if (_thickness is null || _thickness.Width != target.Width || _thickness.Height != target.Height)
        {
            _thickness?.Dispose();
            _thickness = new RenderTarget2D(device, target.Width, target.Height, false, SurfaceFormat.HalfVector4, DepthFormat.None, 0, RenderTargetUsage.DiscardContents);
        }
        device.SetRenderTarget(_thickness);
        device.Clear(Color.Transparent);
        effect.CurrentTechnique = effect.Techniques["Thickness"];
        batch.Begin(SpriteSortMode.Deferred, Gather, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, effect);
        var min = new Vector2(float.MaxValue);
        var max = new Vector2(float.MinValue);
        foreach (var b in _film)
        {
            var pos = b.Foot - new Vector2(0f, b.Height * RotAcidMotion.Projection);
            var reach = new Vector2(MathF.Max(b.Radius.X, b.Radius.Y));
            min = Vector2.Min(min, pos - reach);
            max = Vector2.Max(max, pos + reach);
            batch.Draw(pixel, pos.ToXna(), null, new Color(b.Tone, b.Clot, b.Glow, b.Weight), b.Angle, new XnaVector2(pixel.Width, pixel.Height) * 0.5f,
                new XnaVector2(2f * b.Radius.X / pixel.Width, 2f * b.Radius.Y / pixel.Height), SpriteEffects.None, Math.Clamp(b.Foot.Y / 4096f, 0f, 1f));
        }
        batch.End();
        device.SetRenderTarget(target);
        effect.Parameters["FilmTexture"].SetValue(_thickness);
        effect.Parameters["FilmTexel"].SetValue(new XnaVector2(1f / target.Width, 1f / target.Height));
        effect.CurrentTechnique = effect.Techniques["Film"];
        batch.Begin(SpriteSortMode.Immediate, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, effect);
        BatchX.Centered(batch, pixel, (min + max) * 0.5f, max - min, Color.White);
        batch.End();
    }

    public void Dispose()
    {
        _thickness?.Dispose();
        effect.Dispose();
        noise.Dispose();
    }
}
