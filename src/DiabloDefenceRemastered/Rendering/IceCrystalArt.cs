using DiabloDefenceRemastered.Core.Sim.Projectiles;
using Microsoft.Xna.Framework.Graphics;
using Matrix = Microsoft.Xna.Framework.Matrix;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 3D 방의 냉기 결정. 고드름 가시 볼트, 튀며 구르는 얼음덩이, 가시 박힌 오브, 바닥에서 솟는 얼음 기둥(2026-12-24 스킬 아이콘의 모양과 색에 맞춤).
/// 파편과 가시가 바깥까지 닿는 시간은 <see cref="IceBurst"/>의 판정과 맞춘다. 솟은 가시는 잠깐 서 있다가 부러지고, 프로스트 실드의 가시만 바닥으로 꺼진다.
/// 3D를 쓸 수 없으면 원화로 그린다.
/// </summary>
public sealed class IceCrystalArt : IDisposable
{
    /// <summary>주인공 손에서 나가지 않은 탄(프로즌 오브 조각 등)의 높이(월드 px).</summary>
    public const float DefaultHeight = 24f;
    public const float CastRelease = 0.15f;

    /// <summary>솟은 자리의 밑동 빛과 둘레 번짐 색. 얼음 재질의 청록과 같은 쪽이고, 결정의 날이 묻히지 않게 약하다.</summary>
    public static readonly Rgb RootColor = new(105, 200, 235), HaloColor = new(60, 150, 195);
    public const float HaloAlpha = 0.28f;

    // 양 어깨 위에서 가운데가 높은 호를 이룬다. 발사 직후에는 손 높이까지 내려온다.
    public static float BoltHeight(Projectile p, float age)
    {
        var x = p.BoltOffset / 36f;
        var hover = 86f - 20f * x * x + 1.6f * MathF.Sin(age * 5f + 2f * x);
        var rise = Math.Clamp(age / 0.22f, 0f, 1f);
        var drop = Math.Clamp((age - p.BoltDelay) / 0.14f, 0f, 1f);
        return StaffLaunch.HandHeight + (hover - StaffLaunch.HandHeight) * rise * (1f - drop);
    }

    public static bool IsImpact(string id) => id is "fx_glacial_explode" or "fx_iceorb_explode" or "fx_ice_hit" or FrostBlade.BurstId;
    public bool Replaces(in FxEvent fx) => _iso is not null && IsImpact(fx.Def.Id);

    // 첫 착지는 손 높이에서 시작하고, 한 번 낮게 튄 다음 두 번째 착지에서 부서진다.
    public static float LobHeight(Projectile p, float age)
    {
        var t = Math.Clamp(age / p.Duration, 0f, 1f);
        var first = t < IceBurst.Bounce;
        var u = first ? t / IceBurst.Bounce : (t - IceBurst.Bounce) / (1f - IceBurst.Bounce);
        var lift = Math.Clamp(p.Duration * 80f, 32f, 65f);
        return 9f + (first ? (StaffLaunch.HandHeight - 9f) * (1f - u) : 0f)
            + 4f * u * (1f - u) * (first ? lift : Math.Max(14f, lift * 0.32f));
    }

    private readonly IceShardMesh _mesh;
    private IsoMath? _iso;
    private bool _any;
    private readonly List<(Vector2 At, float Age, float Scale, float Fade, uint Key)> _shatters = [];
    // 폭발은 표시 이벤트보다 오래 서 있으므로 따로 들고 있는다. 서리 자리도 생긴 때부터 센다.
    private readonly List<(FxEvent Fx, uint Key)> _bursts = [];
    private readonly List<(Vector2 At, float Born, float Life, float Radius, uint Key)> _frosts = [];
    private readonly HashSet<uint> _known = [];
    private const float BurstLife = 1.15f, FogLife = 3.4f;   // 결정이 꺼진 뒤에도 안개는 남아 기어 나간다
    private const int MaxFrosts = 48;
    private float _now;

    /// <summary>이번 프레임 얼음 탄 둘레 빛 번짐(화면 월드 px 가운데·반지름) — 그리기가 가산 층에 더한다.</summary>
    public List<(Vector2 Center, float Radius)> Halos { get; } = [];
    public List<(Vector2 Center, float Radius, float Alpha)> Roots { get; } = [];
    /// <summary>이번 프레임 가시 밑동과 터진 자리에서 흘러나온 냉기 안개(<see cref="ColdFog"/>).</summary>
    public List<ColdFog.Puff> Fog { get; } = [];
    /// <summary>이번 프레임 노바·글레이셜 스파이크 가시의 몸에서 흘러내리는 김(<see cref="ColdFog.DrawVapors"/>).</summary>
    public List<ColdFog.Vapor> Vapors { get; } = [];

    private IceCrystalArt(IceShardMesh mesh) => _mesh = mesh;

    public static IceCrystalArt? TryLoad(GraphicsDevice device, IAppLog log, SceneCopy copy) => IceShardMesh.TryLoad(device, log, copy) is { } mesh ? new IceCrystalArt(mesh) : null;

    private static bool IsBolt(Projectile p) => p.Def.Id is "pj_ice_bolt" or "pj_pilgrim_ice";
    public static bool IsTarget(Projectile p) => IsBolt(p) || p.Def.Id is "pj_ice_blast" or "pj_glacial_spike" or "pj_frozen_bolt" or "pj_frozen_orb";

    /// <summary>프레임 시작. <paramref name="iso"/> = 3D 방 투영(없으면 이번 프레임은 원화로), <paramref name="now"/> = 스테이지 초(보간 포함).</summary>
    public void Begin(IsoMath? iso, float now)
    {
        if (now < _now - 0.5f)   // 방 이동·새 판
        {
            _bursts.Clear();
            _frosts.Clear();
            _known.Clear();
        }
        _now = now;
        _iso = iso;
        _any = false;
        _mesh.Clear();
        _shatters.Clear();
        Halos.Clear();
        Roots.Clear();
        Fog.Clear();
        Vapors.Clear();
        _frosts.RemoveAll(f => now - f.Born > f.Life);
        _bursts.RemoveAll(b => now - b.Fx.Tick * World.Dt > FogLife);
        if (_frosts.Count + _bursts.Count == 0) _known.Clear();
    }

    // 같은 사건은 프레임마다 다시 들어오므로 처음 한 번만 자리를 만든다.
    private void Frost(Vector2 at, float born, float life, float radius, uint key)
    {
        if (!_known.Add(StableHash.Of(key, 0xF057u))) return;
        if (_frosts.Count == MaxFrosts) _frosts.RemoveAt(0);
        _frosts.Add((at, born, life, radius, key));
    }

    private static float Smooth(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    /// <summary>
    /// 바닥을 뚫고 솟는 결정 하나. 크기를 키우지 않고 땅속에서 밀어 올리므로 돌바닥이 밑동을 가린다. 둘레에 잔가시가 붙는다.
    /// <paramref name="age"/> = 솟기 시작한 뒤 초, <paramref name="hold"/> = 서 있는 시간. 다 꺼졌으면 거짓.
    /// <paramref name="scatter"/> 가 0 이면 땅으로 꺼지고, 크면 바늘 돋친 포기로 서 있다가 부러져 그만큼 옆으로 튄다.
    /// </summary>
    // 밑동의 뾰족한 꼬리가 드러나면 꽂힌 결정이 아니라 떠 있는 꽃잎처럼 보인다.
    private const float Buried = 1.45f;

    /// <summary>
    /// 가시가 부러져 마지막 조각까지 사라지는 시간(초).
    /// 끝부터 둥글게 녹이면 날카로운 가시가 젤리처럼 뭉툭해져 어색했다.
    /// </summary>
    private const float SnapTime = 0.80f;
    /// <summary>벽 곁에서 부러질 때 조각이 옆으로 튀는 정도. 그대로 튀면 앞벽을 뚫고 방 바깥에 떨어진다.</summary>
    private const float NearWall = 0.12f;

    // 앞벽 두 쪽을 살펴 벽 가까이에서는 파편을 제자리로 떨어뜨린다.
    private static float SpikeScatter(INavWorld? nav, Vector2 at) =>
        nav is null || nav.ProjectileLineClear(at, at + new Vector2(26f, 13f)) && nav.ProjectileLineClear(at, at + new Vector2(-26f, 13f))
            ? 1f : NearWall;

    private bool Erupt(Vector3 foot, Vector3 axis, float length, float width, float age, float hold, uint seed, int spurs, float scatter = 0f)
    {
        const float up = 0.075f;
        var down = scatter > 0f ? SnapTime : 0.30f;
        if (age < 0f || age >= hold + down) return false;
        float R(uint salt) => StableHash.ToUnit(StableHash.Of(seed, salt));
        var rise = 1f - MathF.Pow(1f - MathF.Min(1f, age / up), 3f);
        rise += 0.07f * MathF.Sin(MathF.PI * Math.Clamp((age - up * 0.6f) / 0.14f, 0f, 1f));   // 조금 지나쳤다가 자리를 잡는다
        if (scatter > 0f)
        {
            Bristle(foot, axis, length, width, rise, age - hold, seed, spurs, scatter);
            return true;
        }
        var sink = Smooth((age - hold) / down);
        var fade = 1f - Smooth((age - hold - down * 0.35f) / (down * 0.65f));
        var shown = rise * (1f - 0.85f * sink);
        _mesh.AddCrystal(foot + axis * (length * shown), axis, length * Buried, width, 6, seed, R(1) * MathF.Tau, fade, prism: true);
        for (uint i = 0; i < spurs; i++)
        {
            var (s, c) = MathF.SinCos((i + 0.7f * R(20 + i)) / spurs * MathF.Tau + R(2) * MathF.Tau);
            var lean = Vector3.Normalize(axis + new Vector3(c, s, 0f) * (0.38f + 0.45f * R(30 + i)));
            var size = length * (0.26f + 0.30f * R(40 + i));
            _mesh.AddCrystal(foot + new Vector3(c, s, 0f) * (width * 0.9f) + lean * (size * shown), lean, size * Buried, width * (0.42f + 0.22f * R(50 + i)), 5,
                             StableHash.Of(seed, i, 7u), R(60 + i) * MathF.Tau, fade, prism: true);
        }
        return true;
    }

    // 가운데 가시에 높이가 제각각인 바늘이 붙어 윤곽이 들쭉날쭉하다.
    // t = 부러진 뒤 초(그 전은 음수).
    private void Bristle(Vector3 foot, Vector3 axis, float length, float width, float shown, float t, uint seed, int needles, float scatter)
    {
        float R(uint salt) => StableHash.ToUnit(StableHash.Of(seed, salt));
        void One(Vector3 root, Vector3 lean, float size, float radius, int sides, uint key, float spin)
        {
            if (t > 0f) Snap(root, lean, size, radius, key, t, scatter);
            else _mesh.AddSpike(root + lean * (size * shown), lean, size * Buried, radius, sides, key, spin, 1f);
        }
        width *= 1.45f;   // 곧장 가늘어지는 모양이라 밑동이 굵어야 얼음 덩치가 산다. 가늘면 풀잎처럼 보인다
        One(foot, axis, length, width, 6, seed, R(1) * MathF.Tau);
        for (uint i = 0; i < needles; i++)
        {
            var (s, c) = MathF.SinCos(i * 2.39996f + 0.8f * R(20 + i) + R(2) * MathF.Tau);
            var side = new Vector3(c, s, 0f);
            // 셋 중 둘은 몸통에 붙어 나란히 서고 하나는 옆으로 눕는다. 다 눕히면 별 모양으로 읽힌다
            var close = i % 3 != 2;
            var lean = Vector3.Normalize(axis + side * (close ? 0.10f + 0.28f * R(30 + i) : 0.45f + 0.50f * R(30 + i)));
            var size = length * (close ? 0.32f + 0.46f * R(40 + i) : 0.22f + 0.24f * R(40 + i));
            One(foot + side * (width * (close ? 0.60f + 0.45f * R(70 + i) : 0.85f)), lean, size, MathF.Max(0.026f, width * (0.34f + 0.42f * size / length)), 5,
                StableHash.Of(seed, i, 7u), R(60 + i) * MathF.Tau);
        }
    }

    // 가시의 몸에서 김이 배어 나온다. 부러지면 가시 모양으로 남은 김이 주저앉으며 바닥 안개로 이어진다.
    private void Breathe(Vector2 at, Vector3 axis, float length, float width, float age, float hold, float strength)
    {
        var since = age - hold;
        if (age <= 0.03f || since >= 0.75f) return;
        var rise = new Vector2(32f * (axis.X - axis.Y), 16f * (axis.X + axis.Y) - IceShardMesh.PxPerZ * axis.Z) * length;
        Vapors.Add(new ColdFog.Vapor(at, rise, 1.45f * width * IceShardMesh.PxPerZ, 1f - 0.85f * Smooth(since / 0.60f), strength * Smooth((age - 0.03f) / 0.12f) * (1f - Smooth((since - 0.20f) / 0.55f))));
    }

    // 가시 하나가 여러 토막으로 부러져 쏟아진다. 맨 위 토막은 뾰족한 끝을 간직하고, 토막마다 바닥에 닿은 뒤 조금 미끄러지다 옅어진다.
    private void Snap(Vector3 root, Vector3 lean, float size, float radius, uint key, float t, float scatter)
    {
        var pieces = size > 1.6f ? 6 : size > 0.9f ? 4 : size > 0.45f ? 2 : 1;   // 작은 가시까지 잘게 부수면 노바 바닥이 유리 조각으로 뒤덮인다
        var span = size / pieces;
        for (uint i = 0; i < pieces; i++)
        {
            float R(uint salt) => StableHash.ToUnit(StableHash.Of(key, i, salt));
            var height = (i + 0.5f) / pieces;
            var from = root + lean * (size * height);
            var since = MathF.Max(0f, t - 0.05f * R(41));
            var up = (0.3f + 1.7f * R(42)) * (1f - 0.6f * height);
            var land = (up + MathF.Sqrt(up * up + 2f * Gravity * MathF.Max(0f, from.Z - 0.04f))) / Gravity;
            var fade = 1f - Smooth((t - MathF.Max(0.14f, land) - 0.04f - 0.08f * R(43)) / 0.14f);
            if (fade <= 0f) continue;
            var fly = MathF.Min(since, land);
            var slide = 0.05f * (1f - MathF.Exp(-12f * (since - fly)));
            var (s, c) = MathF.SinCos(R(44) * MathF.Tau);
            var side = new Vector3(c, s, 0f);
            var at = from + side * (scatter * (0.4f + 1.5f * R(45)) * (fly + slide)) + Vector3.UnitZ * (up * fly - 0.5f * Gravity * fly * fly);
            var (turnS, turnC) = MathF.SinCos(fly * (3f + 8f * R(46)));
            var axis = Vector3.Normalize(lean * turnC + side * turnS);
            var thick = radius * (1.05f - 0.80f * height) * (0.8f + 0.35f * R(47));
            if (i == pieces - 1) _mesh.AddCrystal(at + axis * (0.6f * span), axis, 1.2f * span, thick, 5, StableHash.Of(key, i, 9u), R(48) * MathF.Tau, fade, prism: false);
            else _mesh.AddChip(at, axis, span * (0.80f + 0.45f * R(49)), thick, StableHash.Of(key, i, 9u), R(48) * MathF.Tau, fade, white: 0.15f + 0.75f * R(50));
        }
    }

    /// <summary>발 양옆에서 자란 결정이 몸을 감싸며 올라온다. 뒤쪽 결정은 몸에 가려지도록 양옆에서만 드러낸다.</summary>
    public void AddCast(Vector2 foot, float elapsed, float progress, float release, float strength)
    {
        if (_iso is not { } iso || strength <= 0f) return;
        var time = elapsed + release * CastRelease;
        for (var i = 0; i < 12; i++)
        {
            var seed = StableHash.Of(0xF2057u, (uint)i);
            var size = StableHash.ToUnit(seed);
            var phase = i * 2.39996f + time * 2.8f + progress * 0.9f;   // 황금각 간격으로 높이가 다른 결정이 겹치지 않게 배치
            var (sin, cos) = MathF.SinCos(phase);
            var radius = 21f + size * 9f - 5f * progress + release * 10f;
            var ground = foot + new Vector2(cos, sin * 0.5f) * radius;
            var height = 7f + (8f + 33f * progress) * StableHash.ToUnit(StableHash.Of(seed, 2u))
                + 3f * MathF.Sin(phase + time * 3f) + 8f * release;
            var center = IceShardMesh.ToIso(iso, ground, height);
            // 회전 방향으로 살짝 기울이고, 큰 결정 사이로 작은 파편이 반짝이게 한다.
            var axis = Vector3.Normalize(new Vector3(cos - sin, cos + sin, 1.6f + size));
            var length = (0.12f + 0.23f * size) * (0.5f + 0.5f * strength);
            var alpha = strength * (sin < 0f ? Math.Clamp((MathF.Abs(cos) - 0.42f) * 2f, 0f, 1f) : 0.9f);
            _mesh.AddCrystal(center + axis * (length * 0.5f), axis, length, length * 0.17f, 5, seed, phase + time * 6f, alpha, prism: false);
        }
        _any = true;
    }

    /// <summary>
    /// 쏘기 전 촉수 끝에 자라는 얼음 볼트. 둘레의 잔얼음이 끌려 들어와 굵어진다. <paramref name="charge"/> = 모은 정도(0~1), <paramref name="dir"/> = 쏠 쪽(월드 px).
    /// </summary>
    public void AddHeld(Vector2 foot, float height, Vector2 dir, float charge, float age, uint seed)
    {
        if (_iso is not { } iso || charge <= 0f) return;
        var aim = Vector3.Normalize(new Vector3((dir.X / 32f + dir.Y / 16f) * 0.5f, (dir.Y / 16f - dir.X / 32f) * 0.5f, 0.001f));
        var side = Vector3.Normalize(Vector3.Cross(aim, Vector3.UnitZ));
        var center = IceShardMesh.ToIso(iso, foot, height + 5f + 2f * charge);
        Thorn(center, aim, side, 0.7f * (0.25f + 0.75f * charge), seed, age * 2.2f, Math.Clamp(charge * 3f, 0f, 1f));
        for (uint i = 0; i < 9; i++)
        {
            var bit = StableHash.Of(seed, i, 21u);
            float R(uint salt) => StableHash.ToUnit(StableHash.Of(bit, salt));
            var t = (age * (1.5f + 0.8f * R(1)) + R(2)) % 1f;
            var (s, c) = MathF.SinCos(i * 2.39996f + t * 1.8f);
            var at = center + (side * c + aim * s * 0.7f + Vector3.UnitZ * (0.5f * s + 0.5f * R(3) - 0.3f)) * (0.50f * (1f - t));
            var size = (0.05f + 0.08f * R(4)) * (1f - 0.5f * t);
            _mesh.AddChip(at, Vector3.Normalize(center - at + aim * 0.05f), size, size * 0.35f, bit, i + age * 5f, MathF.Sin(MathF.PI * t) * Math.Clamp(charge * 2f, 0f, 1f), white: 1f);
        }
        Halos.Add((foot - new Vector2(0f, height + 5f), 9f + 8f * charge));
        _any = true;
    }

    private readonly List<(Vector2 Pos, float Radius)> _near = [];

    /// <summary>
    /// 앞선이 지나는 자리마다 얼음 가시가 바깥으로 비스듬히 솟아 잠깐 서 있다가 부러진다. 황금각으로 펼쳐 동심원 줄무늬를 피한다.
    /// 고리가 사라진 뒤에도 남은 가시가 차례로 부러지므로 투사체가 아니라 <see cref="FrostNovaArt.Wave"/> 를 따라간다.
    /// 안개는 앞선이 지나간 안쪽부터 걷힌다. 살아 있는 적의 몸 앞에 솟는 가시는 낮고 안개는 옅다. 얼어붙는 모습이 이 주문의 결과라 가리지 않는다.
    /// </summary>
    internal void AddNova(FrostNovaArt.Wave wave, ReadOnlySpan<Enemy> enemies)
    {
        if (_iso is not { } iso) return;
        _near.Clear();
        foreach (var e in enemies)
            if (e.IsAlive && Vector2.DistanceSquared(e.Pos, wave.Center) < (wave.Radius + 60f) * (wave.Radius + 60f)) _near.Add((e.Pos, MathF.Max(e.Radius, 12f)));
        // 화면에서 몸을 가리는 자리면 1
        float Covers(Vector2 at)
        {
            var most = 0f;
            foreach (var (pos, radius) in _near)
                most = MathF.Max(most, (1f - Smooth((MathF.Abs(at.X - pos.X) - radius) / 16f)) * Smooth((at.Y - pos.Y + 10f) / 12f) * (1f - Smooth((at.Y - pos.Y - 34f) / 26f)));
            return most;
        }
        var start = StableHash.ToUnit(wave.Key) * MathF.Tau;
        const float spacing = 19f;
        for (var i = 3; ; i++)
        {
            var r = spacing * MathF.Sqrt(i + 0.5f);
            if (r >= wave.Radius) break;
            var seed = StableHash.Of(wave.Key, (uint)i);
            float R(uint salt) => StableHash.ToUnit(StableHash.Of(seed, salt));
            var hold = 0.16f + 0.24f * R(6);
            var age = (wave.Radius - r) / wave.Speed + wave.Since;
            var angle = start + i * 2.3999632f + R(1) * 0.35f;
            var reach = wave.ReachAt(angle);
            if (r > reach) continue;
            // 큰 가시는 드물고 곧게, 잔가시는 많고 바깥으로 눕는다.
            var size = R(3) * R(3) * R(4);
            var at = wave.Center + NovaWave.Offset(r, angle);
            var body = Covers(at);
            var ebb = 0.40f + 0.34f * MathF.Min(1f, r / wave.Range);
            Fog.Add(new ColdFog.Puff(at, 34f + 16f * R(7) + 18f * size, NovaWave.Offset(MathF.Min(18f + 30f * R(8), reach - r), angle),
                                     12f + 6f * R(9) + 10f * size, (0.26f + 0.34f * R(10) + 0.7f * size) * (1f - 0.65f * body), age - 0.10f, (1.5f + 0.9f * R(11)) * ebb));   // 가시 몸의 김이 먼저 흘러내린 다음 바닥에 깔린다
            // 큰 가시가 부러질 때 서릿가루가 피어 조각이 갈라지는 순간을 덮는다
            if (size > 0.18f && age > hold) Fog.Add(new ColdFog.Puff(wave.Center + NovaWave.Offset(r, angle), 16f + 20f * size, Vector2.Zero, 10f + 12f * size, 0.40f, age - hold, 0.6f));
            if (age >= hold + SnapTime) continue;
            var (s, c) = MathF.SinCos(angle - MathF.PI / 4f);
            var axis = Vector3.Normalize(new Vector3(c, s, 1.15f + 1.2f * R(2) + 1.5f * size));
            var length = (0.42f + 0.40f * R(5) + 1.45f * size) * (1f - 0.55f * body);
            Breathe(wave.Center + NovaWave.Offset(r, angle), axis, length, 0.034f + length * 0.080f, age, hold, 0.75f + 0.6f * size);
            Erupt(IceShardMesh.ToIso(iso, wave.Center + NovaWave.Offset(r, angle), 0f), axis, length, 0.034f + length * 0.080f, age, hold, seed, size > 0.18f ? 4 : size > 0.05f ? 2 : R(12) < 0.5f ? 1 : 0, reach < wave.Radius - 1f && reach - r < 45f ? NearWall : 1f);
            _any = true;
        }
    }

    /// <summary>결정으로 그릴 탄이면 모아 두고 참(원화는 그리지 않는다).</summary>
    public bool Add(Projectile p, float interpolation)
    {
        if (_iso is not { } iso || p.Removed || !IsTarget(p)) return false;
        var age = MathF.Max(0f, p.Age - (1f - interpolation) * World.Dt);
        var fade = Math.Clamp(age / 0.04f, 0f, 1f);
        var scale = p.Scale > 0f ? p.Scale : 1f;
        var seed = StableHash.Of((uint)p.Id.Slot, (uint)p.Id.Gen, 7u);
        float R(uint salt) => StableHash.ToUnit(StableHash.Of(seed, salt));
        var height = p.BoltDelay > 0f ? BoltHeight(p, age)
            : p.Motion == MotionKind.IceLob ? LobHeight(p, age)
            : p.Def.Id == "pj_pilgrim_ice" || StaffLaunch.Rise(p, 0f) > 0f ? StaffLaunch.HandHeight : DefaultHeight;
        var center = IceShardMesh.ToIso(iso, StaffLaunch.Pos(p, interpolation), height);
        // 날아가는 쪽(등각 공간 — 월드 px 속도를 바닥 칸 방향으로)
        var v = p.Vel;
        var dir = new Vector3((v.X / 32f + v.Y / 16f) * 0.5f, (v.Y / 16f - v.X / 32f) * 0.5f, 0f);
        dir = dir.LengthSquared() > 1e-8f ? Vector3.Normalize(dir) : new Vector3(1f, 0f, 0f);
        var side = Vector3.Normalize(Vector3.Cross(dir, Vector3.UnitZ));
        switch (p.Def.Id)
        {
            case "pj_ice_bolt" or "pj_pilgrim_ice":
                Thorn(center, dir, side, scale, seed, age * 2.2f, fade);
                break;
            case "pj_ice_blast":
            {
                // 거칠게 떼어 낸 얼음덩이(2026-12-24 사용자 "덩어리 모양이 이질적"). 큰 덩이에 작은 덩이 몇이 엉겨 붙어 윤곽이 고르지 않다.
                // 뾰족한 결정을 박으면 철퇴로 보인다. 바닥에 튀면 각속도가 커지고 접점에서 조각이 떨어진다.
                var since = age - p.Duration * IceBurst.Bounce;
                var spin = age * 8f + Math.Max(0f, since) * 9f;
                var roll = dir * MathF.Cos(spin) - Vector3.UnitZ * MathF.Sin(spin);
                var up = Vector3.Cross(roll, side);
                _mesh.AddChunk(center, roll, side, 0.44f * scale, seed, fade);
                for (uint i = 0; i < 4; i++)
                {
                    var a = i * 2.39996f + R(i + 10) * 1.2f;
                    var lean = R(i + 20) * 1.5f - 0.75f;
                    var out3 = Vector3.Normalize(roll * lean + side * MathF.Sin(a) + up * MathF.Cos(a));
                    var size = (0.15f + 0.13f * R(i + 30)) * scale;
                    _mesh.AddChunk(center + out3 * ((0.24f + 0.10f * MathF.Abs(lean)) * scale), Vector3.Normalize(out3 + roll * 0.8f), Vector3.Cross(out3, roll), size, StableHash.Of(seed, i, 15u), fade, center, 0.31f * scale);
                }
                if (since is >= 0f and < 0.24f)
                {
                    var foot = StaffLaunch.Pos(p, interpolation) - v * since;
                    for (uint i = 0; i < 11; i++)
                    {
                        var offset = NovaWave.Offset(since * (65f + R(i + 20) * 94f), i * 2.4f);
                        var z = Math.Max(0f, since * (160f * R(i + 42) - 660f * since));
                        _mesh.AddChip(IceShardMesh.ToIso(iso, foot + offset, z + 1f), up, 0.10f + 0.12f * R(i + 60), 0.035f, seed + i, spin + i, 1f - since / 0.24f);
                    }
                }
                break;
            }
            case "pj_glacial_spike":
                Arrow(center, dir, side, 3.0f * scale, 0.19f * scale, seed, age * 4f, fade);
                // 창을 감싼 긴 결정들. 끝을 맞추지 않아 한 덩이로 얼어붙은 다발처럼 보인다.
                for (uint i = 0; i < 6; i++)
                {
                    var a = i * MathF.Tau / 6f + R(i + 70) * 0.5f + age * 4f;
                    var off = side * MathF.Cos(a) + Vector3.UnitZ * MathF.Sin(a);
                    var axis = Vector3.Normalize(dir - off * (0.05f + 0.09f * R(i + 80)));
                    _mesh.AddCrystal(center + (dir * (0.45f + 0.70f * R(i + 20)) + off * 0.13f) * scale, axis, (1.3f + R(i + 40) * 0.8f) * scale, 0.10f * scale, 5, seed + i, a, fade, prism: true);
                }
                break;
            case "pj_frozen_bolt":
                _mesh.AddCrystal(center + dir * (0.5f * scale), dir, 1.0f * scale, 0.10f * scale, 5, seed, age * 9f, fade, prism: true);
                _mesh.AddCrystal(center - dir * (0.25f * scale), dir, 0.8f * scale, 0.028f * scale, 3, seed + 1, 0f, 0.55f * fade, prism: false);
                break;
            case "pj_frozen_orb":
            {
                // 속에서 빛이 새는 핵에 크고 작은 가시가 박혀 돌고, 떨어져 나온 조각이 비스듬한 소용돌이로 둘레를 돈다.
                var spin = age * 3.1f + R(1) * MathF.Tau;
                var radius = (0.33f + 0.08f * Math.Clamp(1f - p.RangeLeft / 40f, 0f, 1f)) * scale;
                var pole = Vector3.Normalize(new Vector3(0.25f, -0.35f, 1f));
                var u = Vector3.Normalize(Vector3.Cross(pole, Vector3.UnitX));
                var w = Vector3.Cross(pole, u);
                Vector3 Around(float angle) => u * MathF.Cos(angle) + w * MathF.Sin(angle);
                _mesh.AddCore(center, pole, radius, 0.09f, seed, spin, fade);
                for (uint i = 0; i < 18; i++)
                {
                    var z = 1f - (i + 0.5f) / 9f;
                    var angle = i * 2.39996f + spin;
                    var ring = MathF.Sqrt(1f - z * z);
                    var out3 = Around(angle) * ring + pole * z;
                    // 도는 반대쪽으로 끌려 누운 가시
                    var axis = Vector3.Normalize(out3 - Around(angle + MathF.PI / 2f) * (0.45f * ring));
                    var length = radius * (0.55f + 1.05f * R(10 + i) * R(10 + i));
                    _mesh.AddCrystal(center + out3 * (radius * 0.80f) + axis * (length * 0.9f), axis, length, radius * (0.12f + 0.09f * R(30 + i)), 5, StableHash.Of(seed, i), angle, fade, prism: true);
                }
                for (uint i = 0; i < 16; i++)
                {
                    var turn = (age * (0.55f + 0.35f * R(50 + i)) + R(70 + i)) % 1f;   // 핵에서 떨어져 바깥으로 풀려 나간다
                    var angle = i * 2.39996f + spin * 1.35f + turn * 2.6f;
                    var far = radius * (1.45f + 1.5f * turn);
                    var at = center + Around(angle) * far + pole * (radius * 0.7f * (R(90 + i) * 2f - 1f));
                    var axis = Vector3.Normalize(Around(angle + MathF.PI / 2f) + Around(angle) * 0.45f);
                    _mesh.AddCrystal(at, axis, (0.16f + 0.26f * R(30 + i)) * scale, 0.034f * scale, 4, StableHash.Of(seed, i, 3u), angle,
                                     fade * MathF.Sin(MathF.PI * turn), prism: false);
                }
                break;
            }
            default:
                return false;
        }
        if (IsBolt(p))
        {
            Drip(center - dir * (0.10f * scale) - Vector3.UnitZ * (0.09f * scale), age, p.BoltDelay, StableHash.Of(seed, 1u, 13u), fade);
            Drip(center + dir * (0.26f * scale) - Vector3.UnitZ * (0.05f * scale), age, p.BoltDelay, StableHash.Of(seed, 2u, 13u), fade);
            // 부러진 꼬리에서 떨어지는 부스러기. 꼬리 바로 뒤에 몰려 있다가 뒤로 갈수록 성기고 작아진다.
            var flown = age - p.BoltDelay;
            for (uint i = 0; i < 16; i++)
            {
                var t = (age * (3.4f + 1.6f * R(i + 50)) + R(i + 61)) % 1f;
                var back = 0.44f + 0.85f * t * t;
                if (flown * v.Length() / 40f < back) continue;   // 아직 떠 있거나 막 쏜 탄은 뒤에 길이 없다
                var (s, c) = MathF.SinCos(i * 2.39996f + R(i + 40));
                var at = center - dir * (back * scale) + (side * s + Vector3.UnitZ * c) * ((0.05f + 0.10f * t) * R(i + 30) * scale) - Vector3.UnitZ * (0.10f * t * t);
                var axis = Vector3.Normalize(dir + (side * c - Vector3.UnitZ * s) * (0.4f + 1.4f * R(i + 20)));
                var size = (0.07f + 0.15f * R(i + 74) * R(i + 74)) * (1f - 0.55f * t) * scale;
                _mesh.AddChip(at, axis, size, size * (0.30f + 0.25f * R(i + 90)), StableHash.Of(seed, i, 9u), i * 1.7f + age * 6f, 0.95f * fade * (1f - t * t), white: 1.1f);
            }
        }
        if (p.Motion is MotionKind.IceLob or MotionKind.Straight && p.Def.Id is "pj_ice_blast" or "pj_glacial_spike")
        {
            // 지나간 길에 남는 얼음 바늘과 부스러기
            for (uint i = 0; i < 14; i++)
            {
                var t = (age * 6f + R(i + 61)) % 1f;
                var lag = t * 0.16f;
                if (age < lag) continue;
                var z = p.Motion == MotionKind.IceLob ? LobHeight(p, age - lag) : height;
                var at = IceShardMesh.ToIso(iso, StaffLaunch.Pos(p, interpolation) - v * lag, z);
                var angle = i * 2.4f + age * 4f;
                at += (side * MathF.Sin(angle) + Vector3.UnitZ * MathF.Cos(angle)) * (0.08f + t * 0.21f);
                if (p.Motion == MotionKind.IceLob)
                {
                    // 덩이에서 떨어진 부스러기는 구르며 처진다
                    var crumb = (0.05f + 0.12f * R(i + 74) * R(i + 74)) * scale;
                    _mesh.AddChip(at - Vector3.UnitZ * (0.5f * Gravity * lag * lag), Vector3.Normalize(dir * MathF.Cos(angle * 2f) + Vector3.UnitZ * MathF.Sin(angle * 2f)), crumb, crumb * (0.30f + 0.25f * R(i + 90)), seed + i, angle, fade * (1f - t), white: 1f);
                    continue;
                }
                _mesh.AddCrystal(at, dir, 0.10f + R(i + 74) * 0.30f, 0.018f + 0.012f * R(i + 90), 4, seed + i, angle, 0.8f * fade * (1f - t), prism: false);
            }
        }
        var halo = p.Def.Id switch { "pj_ice_blast" => 27f, "pj_frozen_orb" => 32f, "pj_glacial_spike" => 34f, "pj_frozen_bolt" => 9f, _ => 15f } * scale;
        Halos.Add((StaffLaunch.Pos(p, interpolation) - new Vector2(0f, height), halo * fade));
        _any = true;
        return true;
    }

    /// <summary>맞은 높이(월드 px), 중력(하위 칸/초² — 블리자드 파편과 같음).</summary>
    private const float HitHeight = 24f, Gravity = 28f;

    /// <summary>
    /// 글레이셜 스파이크: 맞은 자리에서 큰 기둥 셋이 솟고, 바깥으로 갈수록 낮고 누운 가시가 판정과 같은 순서로 뒤따른다.
    /// 다 솟은 다발은 잠깐 서 있다가 바깥부터 부러진다.
    /// </summary>
    private void Spikes(IsoMath iso, in FxEvent fx, float age, uint key, INavWorld? nav)
    {
        const int pillars = 3;
        var count = Math.Clamp((int)(fx.Radius * 0.24f), 18, 30);
        var turn = StableHash.ToUnit(key) * MathF.Tau;
        float Fraction(uint i) => i < pillars ? 0.07f + 0.05f * i : MathF.Sqrt((i - 1.6f) / (count - 1.6f));
        (float S, float C) Way(uint i) => MathF.SinCos(i * 2.39996f + StableHash.ToUnit(StableHash.Of(StableHash.Of(key, i, 91u), 1u)) * 0.35f + turn);
        // 뒤에서 앞으로 그린다. 순서가 섞이면 반투명한 가시들이 한 덩어리로 뭉갠 것처럼 보인다
        Span<float> rows = stackalloc float[count];
        Span<uint> order = stackalloc uint[count];
        for (var i = 0; i < count; i++) (rows[i], order[i]) = (Way((uint)i).S * Fraction((uint)i), (uint)i);
        rows.Sort(order);
        foreach (var i in order)
        {
            var seed = StableHash.Of(key, i, 91u);
            float R(uint salt) => StableHash.ToUnit(StableHash.Of(seed, salt));
            var pillar = i < pillars;
            var fraction = Fraction(i);
            var t = age - fraction * IceBurst.SpikeTime;
            var (s, c) = Way(i);
            var at = fx.Pos + new Vector2(c, 0.5f * s) * (fx.Radius * fraction);
            if (t < 0f || nav is not null && !nav.ProjectileLineClear(fx.Pos, at)) continue;
            var radial = Vector3.Normalize(new Vector3(c + s, s - c, 0f));
            var length = pillar ? 2.20f + 1.00f * R(3) - 0.25f * i : (1.60f - 0.90f * fraction) * (0.65f + 0.70f * R(3));
            var axis = Vector3.Normalize(Vector3.UnitZ + radial * (pillar ? 0.10f + 0.16f * R(5) : 0.16f + fraction * 0.55f));
            var hold = 0.62f - 0.20f * fraction + 0.12f * R(6);
            Pour(fx.Pos, at, new Vector2(c, 0.5f * s) * (10f + 46f * fraction + 18f * R(8)), 34f + 5f * length + 14f * R(9), 15f + 3f * length, pillar ? 1.2f : 0.60f + 0.40f * R(10), t - 0.12f, pillar ? 3.1f : 2.0f + 0.9f * R(11), nav);
            if (length > 0.9f) Pour(fx.Pos, at, Vector2.Zero, 16f + 9f * length, 12f + 5f * length, 0.45f, t - hold, 0.7f, nav);
            Breathe(at, axis, length, 0.026f + 0.092f * length, t, hold, pillar ? 0.75f : 0.50f);   // 촘촘히 서서 겹치므로 노바보다 옅게
            if (!Erupt(IceShardMesh.ToIso(iso, at, 0f), axis, length, 0.026f + length * (pillar ? 0.090f : 0.096f), t, hold, seed, pillar ? 5 : R(7) < 0.55f ? 3 : 2, SpikeScatter(nav, at))) continue;
            _any = true;
            var dim = Smooth((t - hold) / 0.2f);
            if (dim < 1f) Roots.Add((at, 16f + 13f * length, 0.20f * (1f - dim)));
        }
    }

    /// <summary>아이스 블라스트의 파편이 판정과 함께 퍼진 뒤 바닥에 누워 저마다 다른 속도로 녹는다.</summary>
    private void Splinters(IsoMath iso, in FxEvent fx, float age, uint key, INavWorld? nav)
    {
        const float life = 1.45f;
        if (age >= life) return;
        var turn = StableHash.ToUnit(key) * MathF.Tau;
        for (uint i = 0; i < 12; i++)
        {
            var seed = StableHash.Of(key, i, 91u);
            float R(uint salt) => StableHash.ToUnit(StableHash.Of(seed, salt));
            var size = R(3);
            var land = 0.18f + 0.14f * R(2);
            var melt = Smooth((age - land - 0.20f - 0.15f * R(5)) / (0.45f + 0.33f * size));
            if (melt >= 1f) continue;
            var angle = i * 2.39996f + R(1) * 0.28f + turn;
            var (s, c) = MathF.SinCos(angle);
            // 파편 피해는 화면 거리 기준이다. 일부는 안쪽에 떨어져 둥근 테두리가 생기지 않는다.
            var dir = new Vector2(c, s);
            var reach = i % 3 == 0 ? 1f : 0.35f + 0.62f * R(6);
            var t = Math.Min(1f, age / land);
            var travel = Math.Min(1f, age / IceBurst.ShardTime) * (0.88f + 0.12f * t);
            var at = fx.Pos + dir * (fx.Radius * reach * travel);
            if (nav is not null && !nav.ProjectileLineClear(fx.Pos, at)) continue;
            var height = (1f - t) * (9f + 0.5f * Gravity * IceShardMesh.PxPerZ * land * land * t);
            var axis = Vector3.Normalize(Push(dir) + Vector3.UnitZ * ((0.5f - t) * (1f - t)));
            var length = (0.18f + 0.30f * size) * (1f - melt);
            var width = length * (0.23f + 0.14f * R(4)) * (1f - 0.6f * melt);
            var center = IceShardMesh.ToIso(iso, at, height + width * IceShardMesh.PxPerZ * 0.5f);
            _mesh.AddChip(center, axis, length, width, seed, angle + t * 3f, 1f - melt);
            _any = true;
        }
    }

    /// <summary>착탄 직후 김이 바깥으로 밀려나며 가운데 파편과 서리 무늬가 먼저 드러난다.</summary>
    private void Gush(in FxEvent fx, float age, uint key, INavWorld? nav)
    {
        const int count = 15;
        for (uint i = 0; i < count; i++)
        {
            float R(uint salt) => StableHash.ToUnit(StableHash.Of(key, i, salt, 0xF06u));
            var (s, c) = MathF.SinCos(i * 2.39996f + 0.6f * R(1));
            var out2 = new Vector2(c, 0.5f * s) * fx.Radius;
            var core = i < 4;
            Pour(fx.Pos, fx.Pos + out2 * (core ? 0.18f : 0.30f + 0.25f * R(2)), out2 * (core ? 0.2f : 0.7f + 0.9f * R(3)), 26f + 16f * R(4),
                 core ? 12f : 15f + 8f * R(5), core ? 0.65f : 0.60f + 0.35f * R(6), age - 0.03f * R(7), core ? 0.65f : 1.2f + 0.65f * R(8), nav);
        }
    }

    /// <summary>안개 한 덩이. 벽에 막힌 쪽으로는 밀려나지 않는다.</summary>
    private void Pour(Vector2 from, Vector2 at, Vector2 drift, float radius, float thick, float strength, float age, float life, INavWorld? nav)
    {
        if (age <= 0f || age >= life) return;
        if (nav is not null && !nav.ProjectileLineClear(from, at + drift))
        {
            if (!nav.ProjectileLineClear(from, at)) return;
            drift = Vector2.Zero;
        }
        Fog.Add(new ColdFog.Puff(at, radius, drift, thick, strength, age, life));
    }

    /// <summary>
    /// 얼음 맞음·글레이셜 터짐·프로스트 노바 직격의 파편을 모은다. 방향·빠르기·크기는 효과 틱·자리 해시라 프레임마다 같다.
    /// 맞은 높이에서 사방(날아온 쪽 <see cref="FxEvent.Dir"/> 으로 조금 더)으로 튀어 올라 떨어지고, 바닥에 닿으면 그 자리에서 미끄러지며 줄어든다.
    /// 큰 폭발은 여기서 등록만 하고 <see cref="AddStanding"/> 이 끝까지 그린다.
    /// </summary>
    public bool AddBurst(in FxEvent fx, float age)
    {
        if (_iso is not { } iso) return false;
        var key = StableHash.Of((uint)fx.Tick, (uint)(int)fx.Pos.X, (uint)(int)fx.Pos.Y);
        var born = fx.Tick * World.Dt;
        if (fx.Def.Id is "fx_glacial_explode" or "fx_iceorb_explode" or FrostBlade.BurstId)
        {
            if (age >= 0f && _known.Add(key)) _bursts.Add((fx, key));
            return true;
        }
        var nova = fx.Def.Procedural == FrostNovaArt.Impact;
        if (!nova && fx.Def.Id != "fx_ice_hit") return false;
        var chip = fx.ProjectileId == "pj_frozen_bolt";
        var life = nova ? 0.50f : chip ? 0.30f : 0.50f;
        if (age < 0f || age >= life) return false;
        if (!nova && !chip) Frost(fx.Pos, born, 1.5f, 17f, key);
        var size = nova ? 0.82f : chip ? 0.65f : 1f;
        var fade = 1f - MathF.Pow(Math.Clamp((age / life - 0.5f) / 0.5f, 0f, 1f), 2f);
        Scatter(IceShardMesh.ToIso(iso, fx.Pos + new Vector2(0f, 3f), 0f), (nova ? 6f : HitHeight) / IceShardMesh.PxPerZ, Push(fx.Dir), key, age, life, chip ? 5 : 11, size, size, fade, false);
        _any = true;
        return true;
    }

    /// <summary>글레이셜 스파이크의 가시와 아이스 블라스트의 녹는 파편이 바닥을 비추는 냉기 빛.</summary>
    public void AddLights(List<PointLight> lights)
    {
        if (_iso is null) return;
        foreach (var (fx, _) in _bursts)
        {
            var blast = fx.ProjectileId == "pj_ice_blast";
            if (!blast && fx.ProjectileId != "pj_glacial_spike" && fx.Def.Id != FrostBlade.BurstId) continue;
            var age = _now - fx.Tick * World.Dt;
            var fade = blast ? Smooth((age - 0.60f) / 1.05f) : Smooth((age - 0.45f) / 0.5f);
            if (fade < 1f)
                lights.Add(new PointLight(fx.Pos, 60f + fx.Radius, RootColor, 0.24f * Smooth(age / 0.12f) * (1f - fade), 22f));
        }
    }

    /// <summary>등록해 둔 폭발을 그린다. 솟은 결정·날아간 조각·바닥 서리가 저마다의 시간에 사라진다.</summary>
    public void AddStanding(INavWorld? nav)
    {
        if (_iso is not { } iso) return;
        foreach (var (fx, key) in _bursts)
        {
            var born = fx.Tick * World.Dt;
            var age = _now - born;
            if (age < 0f) continue;
            var orb = fx.Def.Id == "fx_iceorb_explode";
            var spike = fx.ProjectileId == "pj_glacial_spike";
            var strike = fx.Def.Id == FrostBlade.BurstId;
            var spread = orb ? 1.1f : Math.Clamp(fx.Radius / 80f, 0.5f, 1.4f);
            if (spike) Spikes(iso, fx, age, key, nav);
            else if (strike)
            {
                Gush(fx, age, key, nav);
                Burst(iso, fx, age, key, nav);
            }
            else if (!orb)
            {
                Gush(fx, age, key, nav);
                Splinters(iso, fx, age, key, nav);
            }
            if (age >= BurstLife) continue;
            var frostRadius = orb ? 54f : MathF.Max(34f, spike ? fx.Radius * 1.12f : SpellSurface.FrostRadius(fx));
            Frost(fx.Pos, born, orb ? 2.0f : 2.6f, frostRadius, key);
            var height = orb ? StaffLaunch.HandHeight : strike ? HitHeight : 9f;
            if (age < 0.16f) Halos.Add((fx.Pos - Vector2.UnitY * height, (orb ? 58f : 41f) * (1f - age / 0.16f)));
            const float life = 0.85f;
            if (age < life)
            {
                var fade = 1f - MathF.Pow(Math.Clamp((age / life - 0.55f) / 0.45f, 0f, 1f), 2f);
                Scatter(IceShardMesh.ToIso(iso, fx.Pos, 0f), height / IceShardMesh.PxPerZ, Push(fx.Dir), key, age, life, orb ? 30 : spike ? 16 : strike ? 34 : 26, (strike ? 1.5f : 1.25f) * MathF.Sqrt(spread), (strike ? 2.3f : 1.6f) * spread, fade, strike);
            }
            _any = true;
        }
    }

    /// <summary>
    /// 언 적이 터진 자리(프리징 스트라이크). 몸을 감쌌던 얼음이 사방으로 눕는 가시가 되어 튀어나왔다가 곧바로 부러진다.
    /// 여럿이 한꺼번에 터지면 가시를 줄여 서로 겹쳐 뭉개지지 않게 한다. 둔화만 걸린 적의 약한 폭발은 반경이 작게 오므로 가시도 그만큼 적고 짧다.
    /// 몸이 큰 적(<see cref="FxEvent.Scale"/> &gt; 1)은 가시가 몸 겉에서부터 더 길게 뻗는다.
    /// </summary>
    private void Burst(IsoMath iso, in FxEvent fx, float age, uint key, INavWorld? nav)
    {
        var together = 0;
        foreach (var (other, _) in _bursts)
            if (other.Tick == fx.Tick) together++;
        var small = Math.Clamp(fx.Radius / 73f, 0.6f, 1f);
        var body = MathF.Max(1f, fx.Scale);
        var count = Math.Min(15, (int)((together > 5 ? 8 : together > 2 ? 11 : 15) * small * body));
        var turn = StableHash.ToUnit(key) * MathF.Tau;
        for (uint i = 0; i < count; i++)
        {
            var seed = StableHash.Of(key, i, 57u);
            float R(uint salt) => StableHash.ToUnit(StableHash.Of(seed, salt));
            var fraction = 0.16f + 0.62f * MathF.Sqrt((i + 0.5f) / count);
            var (s, c) = MathF.SinCos(i * 2.39996f + 0.5f * R(1) + turn);
            var at = fx.Pos + new Vector2(c, 0.5f * s) * (fx.Radius * fraction + 30f * (body - 1f));
            if (nav is not null && !nav.ProjectileLineClear(fx.Pos, at)) continue;
            var radial = Vector3.Normalize(new Vector3(c + s, s - c, 0f));
            var axis = Vector3.Normalize(Vector3.UnitZ * (1.05f - 0.55f * fraction) + radial * (0.45f + 0.75f * fraction));
            var length = (1.35f - 0.75f * fraction) * (0.62f + 0.70f * R(3)) * small * MathF.Sqrt(body);
            var t = age - 0.05f * fraction;
            var hold = 0.15f + 0.14f * R(4);
            Breathe(at, axis, length, 0.030f + 0.085f * length, t, hold, 0.55f);
            Erupt(IceShardMesh.ToIso(iso, at, 0f), axis, length, 0.030f + 0.085f * length, t, hold, seed, R(5) < 0.5f ? 2 : 1, SpikeScatter(nav, at));
        }
    }

    // 월드 px 방향 → 등각 공간의 바닥 방향
    private static Vector3 Push(Vector2 dir) => dir.LengthSquared() > 1e-6f
        ? Vector3.Normalize(new Vector3((dir.X / 32f + dir.Y / 16f) * 0.5f, (dir.Y / 16f - dir.X / 32f) * 0.5f, 0f))
        : Vector3.Zero;

    /// <summary>
    /// 몸 둘레에 뜬 얼음판 한 장(프로스트 실드 — <see cref="GuardArt"/>). <paramref name="foot"/> = 판 바로 밑 바닥, <paramref name="height"/> = 판 가운데의 높이(px),
    /// <paramref name="outward"/> = 바깥(월드 px 방향), <paramref name="lean"/> = 옆으로 기운 정도, <paramref name="white"/> = 맞아 하얗게 금 간 정도. 3D 를 쓸 수 없으면 거짓.
    /// </summary>
    internal bool AddPlate(Vector2 foot, float height, Vector2 outward, float scale, float lean, uint seed, float alpha, float white)
    {
        if (_iso is not { } iso) return false;
        float R(uint salt) => StableHash.ToUnit(StableHash.Of(seed, salt));
        var out3 = Push(outward);
        var side = Vector3.Cross(Vector3.UnitZ, out3);
        var up = Vector3.Normalize(Vector3.UnitZ + out3 * (0.10f + 0.10f * R(1)) + side * lean);
        _mesh.AddPlate(IceShardMesh.ToIso(iso, foot, height), up, Vector3.Normalize(out3 - up * Vector3.Dot(out3, up)), (0.86f + 0.22f * R(2)) * scale, (0.50f + 0.10f * R(3)) * scale, 0.105f * scale, seed, alpha, white);
        _any = true;
        return true;
    }

    /// <summary>판 사이를 떠도는 얼음 부스러기 하나.</summary>
    internal void AddMote(Vector2 foot, float height, float size, float turn, uint seed, float alpha)
    {
        if (_iso is not { } iso) return;
        var (s, c) = MathF.SinCos(turn);
        _mesh.AddChip(IceShardMesh.ToIso(iso, foot, height), Vector3.Normalize(new Vector3(c, 0.4f * s, s)), size, size * 0.34f, seed, turn, alpha, white: 0.7f);
        _any = true;
    }

    /// <summary>판이 깨져 바깥으로 튀는 조각들. <paramref name="push"/> = 튀는 쪽(월드 px 방향, 0 이면 사방).</summary>
    internal void AddShards(Vector2 foot, float height, Vector2 push, uint key, float age, float life, int pieces, float size, float speed)
    {
        if (_iso is not { } iso || age < 0f || age >= life) return;
        var fade = 1f - MathF.Pow(Math.Clamp((age / life - 0.5f) / 0.5f, 0f, 1f), 2f);
        Scatter(IceShardMesh.ToIso(iso, foot, 0f), height / IceShardMesh.PxPerZ, Push(push) * 1.6f, key, age, life, pieces, size, speed, fade, true);
        _any = true;
    }

    internal void AddFrost(Vector2 at, float born, float life, float radius, uint key) => Frost(at, born, life, radius, key);

    /// <summary>방패가 터지며 바닥을 따라 번지는 가시. <paramref name="radius"/>(바닥 거리)까지 얼어붙는 범위를 그대로 보인다.</summary>
    internal void AddShieldBurst(Vector2 center, float radius, float age, uint key, INavWorld? nav)
    {
        if (_iso is not { } iso) return;
        const int count = 34;
        var turn = StableHash.ToUnit(key) * MathF.Tau;
        for (uint i = 0; i < count; i++)
        {
            var seed = StableHash.Of(key, i, 37u);
            float R(uint salt) => StableHash.ToUnit(StableHash.Of(seed, salt));
            var fraction = MathF.Sqrt((i + 2.2f) / (count + 1.2f)) * (0.92f + 0.08f * R(1));
            var angle = i * 2.39996f + 0.5f * R(2) + turn;
            var (s, c) = MathF.SinCos(angle);
            var at = center + new Vector2(c, 0.5f * s) * (radius * fraction);
            if (nav is not null && !nav.ProjectileLineClear(center, at)) continue;
            var radial = Vector3.Normalize(new Vector3(c + s, s - c, 0f));
            var axis = Vector3.Normalize(Vector3.UnitZ + radial * (0.55f + 0.55f * R(3)));
            var length = (0.34f + 0.46f * R(4) * R(4)) * (1.15f - 0.35f * fraction);
            Erupt(IceShardMesh.ToIso(iso, at, 0f), axis, length, 0.026f + 0.082f * length, age - 0.13f * fraction, 0.34f + 0.26f * R(5), seed, R(6) < 0.4f ? 1 : 0);
        }
        _any = true;
    }

    // 해빙은 몸통에서 작은 조각만 떨어진다. 사망 파편과 달리 웅덩이를 남기지 않는다.
    internal void Thaw(Vector2 at, float age, float scale, float alpha, uint key)
    {
        const float life = .35f;
        if (_iso is not { } iso || age is < 0 or >= life) return;
        var ground = IceShardMesh.ToIso(iso, at, 0f);
        Scatter(ground, 32f * scale / IceShardMesh.PxPerZ, Vector3.Zero, key, age, life,
            9, .75f * scale, .72f, alpha * Math.Clamp((life - age) * 8, 0, 1), false);
        _any = true;
    }

    internal bool Shatter(Vector2 at, float age, float scale, float fade, uint key)
    {
        if (_iso is null) return false;
        _shatters.Add((at, age, scale, fade, key));
        Frost(at, _now - age, 2.2f, 27f * scale, key);
        _any = true;
        return true;
    }

    private void Scatter(Vector3 ground, float height, Vector3 push, uint key, float age, float life,
                         int pieces, float size, float speed, float fade, bool shatter)
    {
        for (var i = 0; i < pieces; i++)
        {
            var pk = StableHash.Of(key, (uint)i, 17u);
            float P(uint salt) => StableHash.ToUnit(StableHash.Of(pk, salt));
            var ang = (i + 0.6f * P(1)) / pieces * MathF.Tau;
            var flat = new Vector3(MathF.Cos(ang), MathF.Sin(ang), 0f) + push * 0.6f;
            var z0 = shatter ? height * (0.15f + 0.85f * P(11)) : height;
            var hs = (1.4f + 1.8f * P(2)) * speed;   // 가로 빠르기(하위 칸/초)
            var vz = (1.2f + 2.2f * P(3)) * MathF.Sqrt(size);       // 위로 튀는 빠르기
            // 떨어져 닿는 시각(z0 에서 위로 vz) — 그 뒤로는 바닥에서 미끄러지며 느려짐
            var land = (vz + MathF.Sqrt(vz * vz + 2f * Gravity * z0)) / Gravity;
            float z, travel;
            if (age < land)
            {
                z = z0 + vz * age - 0.5f * Gravity * age * age;
                travel = hs * age;
            }
            else
            {
                var slide = age - land;
                z = 0.02f;
                travel = hs * land + hs * 0.35f * (1f - MathF.Exp(-slide * 6f)) / 6f;
            }
            var center = ground + Vector3.Normalize(flat) * travel + new Vector3(0f, 0f, MathF.Max(0.02f, z));
            // 구르며 도는 축(면 번쩍임)
            var spinA = Vector3.Normalize(new Vector3(P(4) - 0.5f, P(5) - 0.5f, P(6) - 0.5f) + new Vector3(0.01f, 0f, 0f));
            var spinB = Vector3.Normalize(Vector3.Cross(spinA, MathF.Abs(spinA.Z) < 0.9f ? Vector3.UnitZ : Vector3.UnitX));
            var theta = P(7) * MathF.Tau + (10f + 14f * P(8)) * MathF.Min(age, land);
            var axis = spinA * MathF.Cos(theta) + spinB * MathF.Sin(theta);
            if (age >= land)
            {
                axis.Z *= MathF.Exp(-(age-land)*25f);
                axis = Vector3.Normalize(axis);
            }
            // 다섯에 하나는 큰 덩이, 나머지는 잘게 부서진 조각. 크기가 고르면 색종이처럼 보인다.
            var big = i % 5 == 0;
            var len = (big ? 0.24f + 0.16f * P(9) : 0.05f + 0.15f * P(9) * P(9)) * size;
            var shrink = age < land ? 1f : MathF.Max(0.35f, 1f - (age - land) / life);
            if (big) _mesh.AddChunk(center, axis, Vector3.Cross(spinA, spinB), len * 0.46f * shrink, pk, fade);
            else _mesh.AddChip(center, axis, len * shrink, len * (0.22f + 0.16f * P(10)) * shrink, pk, theta, fade);
        }
    }

    /// <summary>
    /// 아이스 볼트: 원화처럼 앞이 길게 빠지고 꼬리 쪽이 굵은 고드름 가시(2026-12-24 사용자 "화살은 이질감, 원본 가시 모양에 자연스러운 불규칙").
    /// 탄마다 길이·굵기·휨이 다르고, 셋에 하나쯤은 작은 가시가 몸에 파묻혀 턱이 진다. 곁가시가 벌어지면 다시 화살 미늘이나 집게로 보인다.
    /// </summary>
    private void Thorn(Vector3 center, Vector3 dir, Vector3 side, float scale, uint seed, float spin, float alpha)
    {
        float R(uint salt) => StableHash.ToUnit(StableHash.Of(seed, salt, 11u));
        var length = (0.94f + 0.30f * R(1)) * scale;
        var radius = (0.112f + 0.040f * R(2)) * scale;
        var tip = center + dir * (length * 0.5f);
        spin += R(3) * MathF.Tau;
        _mesh.AddThorn(tip, dir, length, radius, seed, spin, alpha);
        if (R(4) > 0.38f) return;
        var (s, c) = MathF.SinCos(spin);
        var off = side * s + Vector3.UnitZ * c;
        var size = length * (0.34f + 0.16f * R(5));
        var axis = Vector3.Normalize(dir + off * (0.03f * R(6)));
        var root = tip - dir * (length * (0.84f + 0.08f * R(7))) + off * (radius * 0.42f);
        _mesh.AddThorn(root + axis * size, axis, size, radius * (0.46f + 0.18f * R(8)), StableHash.Of(seed, 12u), spin, alpha);
    }

    /// <summary>
    /// 떠 있는 결정의 배에 맺혔다가 떨어지는 물방울. 바닥에 닿으면 잘게 튄다. <paramref name="until"/>(쏘는 때) 전에 바닥까지 갈 수 있을 때만 맺힌다.
    /// </summary>
    private void Drip(Vector3 from, float age, float until, uint seed, float alpha)
    {
        const float hang = 0.26f, splash = 0.16f;
        float R(uint salt) => StableHash.ToUnit(StableHash.Of(seed, salt));
        var fall = MathF.Sqrt(2f * MathF.Max(0f, from.Z) / Gravity);
        var span = hang + fall + splash;
        var t = age - 0.12f - 0.55f * R(1);
        if (t < 0f || t >= span || age - t + span > until) return;
        var size = 0.75f + 0.5f * R(2);
        if (t < hang + fall)
        {
            var swell = Smooth(t / hang);
            var drop = MathF.Max(0f, t - hang);
            var length = (0.030f + 0.030f * swell + 0.055f * MathF.Min(1f, drop * 4f)) * size;   // 빨라질수록 길어진다
            var top = from - Vector3.UnitZ * (0.5f * Gravity * drop * drop);
            _mesh.AddCrystal(top, Vector3.UnitZ, length, 0.016f * size * (0.4f + 0.6f * swell), 6, seed, 0f, alpha, prism: false);
            return;
        }
        var s = (t - hang - fall) / splash;
        for (uint i = 0; i < 5; i++)
        {
            var (sin, cos) = MathF.SinCos(i * MathF.Tau / 5f + R(3) * MathF.Tau);
            var at = new Vector3(from.X, from.Y, 0.02f) + new Vector3(cos, sin, 0f) * (0.20f * s * (0.6f + 0.4f * R(4 + i))) + Vector3.UnitZ * (0.5f * s * (1f - s) * (0.4f + 0.6f * R(10 + i)));
            _mesh.AddCrystal(at, Vector3.UnitZ, 0.030f * size, 0.010f * size, 4, seed + i, 0f, alpha * (1f - s), prism: false);
        }
    }

    /// <summary>글레이셜 스파이크 다발의 심(<paramref name="center"/> 중심, 끝이 날아가는 쪽): 가는 대, 넓은 촉, 뒤로 젖혀진 미늘.</summary>
    private void Arrow(Vector3 center, Vector3 dir, Vector3 side, float length, float radius, uint seed, float spin, float alpha)
    {
        var tip = center + dir * (length * 0.5f);
        _mesh.AddCrystal(tip - dir * (length * 0.06f), dir, length * 0.94f, radius, 5, seed, spin, alpha, prism: true);
        _mesh.AddCrystal(tip, dir, length * 0.52f, radius * 1.55f, 5, seed + 1, spin, alpha, prism: false);
        for (uint i = 0; i < 5; i++)
        {
            var back = 0.24f + 0.09f * i;   // 촉에서 꼬리 쪽으로 갈수록 작아진다
            var a = spin + i * 2.39996f;
            var off = side * MathF.Cos(a) + Vector3.UnitZ * MathF.Sin(a);
            var axis = Vector3.Normalize(off * 0.55f - dir);
            var size = length * (0.26f - 0.028f * i);
            _mesh.AddCrystal(tip - dir * (length * back) + axis * size, axis, size, radius * (0.70f - 0.06f * i), 4, StableHash.Of(seed, i, 5u), a, alpha, prism: false);
        }
    }

    /// <summary>바닥 서리를 그린다(빛 곱한 뒤, 7층의 맨 밑 — 냉기 안개가 그 위를 덮는다).</summary>
    public void DrawFrost(SpriteBatch batch, Texture2D pixel, RenderTarget2D target, Matrix world, Texture2D? ground, Vector2 camera, Vector2 viewSize)
    {
        if (_iso is null || _frosts.Count == 0) return;
        _mesh.CopyScene(batch, target);
        _mesh.BeginFrost(batch, world, new Int2(target.Width, target.Height), ground, camera, viewSize, _now);
        foreach (var f in _frosts)
            if (_now > f.Born) _mesh.Frost(batch, pixel, f.At, f.Radius, (_now - f.Born) / f.Life, 1f, StableHash.ToUnit(f.Key));
        IceShardMesh.EndFrost(batch);
    }

    /// <summary>
    /// 모은 결정을 그린다(빛 곱한 뒤, 7층 — 블리자드 결정과 같은 차례). <paramref name="target"/> = 지금 그리는 대상(결정 속에 비치는 화면),
    /// <paramref name="depth"/> = 방 깊이 읽기, <paramref name="ground"/> = 바닥 y 버퍼, <paramref name="fog"/> = 밑동이 잠길 냉기 안개(<see cref="ColdFog.Field"/>).
    /// </summary>
    public void Draw(SpriteBatch batch, RenderTarget2D target, Matrix world, DepthStencilState? depth, Texture2D? ground, Texture2D? fog, Vector2 camera, Vector2 viewSize)
    {
        if (_iso is not { } iso || !_any && _shatters.Count == 0) return;
        // 한꺼번에 깨져도 주문과 투사체에 먼저 정점을 배정한다.
        foreach (var s in _shatters)
        {
            var at = IceShardMesh.ToIso(iso, s.At, 0f);
            Scatter(at, s.Scale, Vector3.Zero, s.Key, s.Age, WorldRenderer.ShatterTime,
                    24, 1.18f*s.Scale, 0.9f*s.Scale, s.Fade*0.92f, true);
        }
        _mesh.CopyScene(batch, target);
        var size = new Int2(target.Width, target.Height);
        _mesh.Draw(batch.GraphicsDevice, world * Matrix.CreateOrthographicOffCenter(0, size.X, size.Y, 0, 0, -1), iso, depth, 0.8f, ground, camera, viewSize, scene: true, _now, fog);
    }

    public void Dispose() => _mesh.Dispose();
}
