using DiabloDefenceRemastered.Core.Sim.Projectiles;
using Microsoft.Xna.Framework.Graphics;
using Matrix = Microsoft.Xna.Framework.Matrix;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 3D 방의 냉기 결정. 얼음덩이는 튀며 구르고 얼음 창은 진행 방향으로 뻗는다.
/// 파편과 가시의 도달 시간은 <see cref="IceBurst"/>의 판정과 맞춘다. 3D를 쓸 수 없으면 원화로 그린다.
/// </summary>
public sealed class IceCrystalArt : IDisposable
{
    /// <summary>주인공 손에서 나가지 않은 탄(프로즌 오브 조각 등)의 높이(월드 px).</summary>
    public const float DefaultHeight = 24f;
    public const float CastRelease = 0.15f;

    /// <summary>푸른 얼음 색: 몸·가장자리·속 빛, 둘레 번짐 색.</summary>
    public static readonly Rgb BlueBody = new(70, 140, 255), BlueRim = new(130, 195, 255), BlueInner = new(60, 125, 255), HaloColor = new(90, 160, 255);
    /// <summary>가장자리 야광 세기·둘레 번짐 세기·면 번쩍임 배율(큰 면이 빛을 향할 때 결정 전체가 하얗게 번쩍여 낮춤).</summary>
    public const float BlueGlow = 1.1f, HaloAlpha = 0.45f, BlueSpec = 0.3f;

    // 양 어깨 위에서 가운데가 높은 호를 이룬다. 발사 직후에는 손 높이까지 내려온다.
    public static float BoltHeight(Projectile p, float age)
    {
        var x = p.BoltOffset / 36f;
        var hover = 86f - 20f * x * x + 1.6f * MathF.Sin(age * 5f + 2f * x);
        var rise = Math.Clamp(age / 0.22f, 0f, 1f);
        var drop = Math.Clamp((age - p.BoltDelay) / 0.14f, 0f, 1f);
        return StaffLaunch.HandHeight + (hover - StaffLaunch.HandHeight) * rise * (1f - drop);
    }

    public bool Replaces(in FxEvent fx) => _iso is not null &&
        (fx.Def.Id is "fx_glacial_explode" or "fx_iceorb_explode" ||
         fx.Def.Id == "fx_ice_hit" && fx.ProjectileId == "pj_frozen_bolt");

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

    /// <summary>이번 프레임 얼음 탄 둘레 빛 번짐(화면 월드 px 가운데·반지름) — 그리기가 가산 층에 더한다.</summary>
    public List<(Vector2 Center, float Radius)> Halos { get; } = [];
    public List<(Vector2 Center, float Radius, float Alpha)> Roots { get; } = [];

    private IceCrystalArt(IceShardMesh mesh) => _mesh = mesh;

    public static IceCrystalArt? TryLoad(GraphicsDevice device, IAppLog log) => IceShardMesh.TryLoad(device, log) is { } mesh ? new IceCrystalArt(mesh) : null;

    public static bool IsTarget(Projectile p) => p.Def.Id is "pj_ice_bolt" or "pj_ice_blast" or "pj_glacial_spike" or "pj_frozen_bolt" or "pj_frozen_orb";

    /// <summary>프레임 시작. <paramref name="iso"/> = 3D 방 투영(없으면 이번 프레임은 원화로).</summary>
    public void Begin(IsoMath? iso)
    {
        _iso = iso;
        _any = false;
        _mesh.Clear();
        _shatters.Clear();
        Halos.Clear();
        Roots.Clear();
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

    /// <summary>고리가 지날 때 바닥에 붙은 결정이 바깥으로 비스듬히 솟고 녹는다. 황금각으로 펼쳐 동심원 줄무늬를 피한다.</summary>
    public void AddNova(World world, Projectile wave, float interpolation)
    {
        if (_iso is not { } iso || wave.Removed) return;
        var radius = NovaWave.Radius(wave, interpolation);
        var strength = FrostNovaArt.Fade(wave, radius);
        if (strength <= 0f) return;
        var nav = wave.Def.BlockedByObstacles ? world.Nav : null;
        var key = StableHash.Of((uint)wave.Id.Slot, (uint)wave.Id.Gen, 71u);
        var start = StableHash.ToUnit(key) * MathF.Tau;
        const float spacing = 19f, wake = 64f;
        var inner = MathF.Max(0f, radius - wake);
        var first = (int)(inner * inner / (spacing * spacing));
        for (var i = first; ; i++)
        {
            var r = spacing * MathF.Sqrt(i + 0.5f);
            if (r >= radius) break;
            var age = (radius - r) / wake;
            if (age >= 1f) continue;
            var seed = StableHash.Of(key, (uint)i);
            float R(uint salt) => StableHash.ToUnit(StableHash.Of(seed, salt));
            var angle = start + i * 2.3999632f + R(1) * 0.08f;
            var at = wave.Pos + NovaWave.Offset(r, angle);
            if (nav is not null && !nav.ProjectileLineClear(wave.Pos, at)) continue;
            var foot = IceShardMesh.ToIso(iso, at, 0f);
            var (s, c) = MathF.SinCos(angle - MathF.PI / 4f);
            var axis = Vector3.Normalize(new Vector3(c, s, 0.55f + 1.5f * R(2)));
            var rise = MathF.Min(1f, age * 5f) * (1f - age * age);
            var length = (0.2f + 0.42f * R(3)) * rise;
            _mesh.AddCrystal(foot + axis * length, axis, length, length * 0.16f, 5, seed, angle,
                             strength * rise, prism: true);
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
            : StaffLaunch.Rise(p, 0f) > 0f ? StaffLaunch.HandHeight : DefaultHeight;
        var center = IceShardMesh.ToIso(iso, StaffLaunch.Pos(p, interpolation), height);
        // 날아가는 쪽(등각 공간 — 월드 px 속도를 바닥 칸 방향으로)
        var v = p.Vel;
        var dir = new Vector3((v.X / 32f + v.Y / 16f) * 0.5f, (v.Y / 16f - v.X / 32f) * 0.5f, 0f);
        dir = dir.LengthSquared() > 1e-8f ? Vector3.Normalize(dir) : new Vector3(1f, 0f, 0f);
        var side = Vector3.Normalize(Vector3.Cross(dir, Vector3.UnitZ));
        switch (p.Def.Id)
        {
            case "pj_ice_bolt":
                Spear(center, dir, 0.75f * scale, 0.085f * scale, 6, seed, age * 14f, fade);
                break;
            case "pj_ice_blast":
            {
                // 불규칙한 얼음덩이. 바닥에 튀면 각속도가 커지고 접점에 작은 알갱이가 떨어진다.
                var since = age - p.Duration * IceBurst.Bounce;
                var spin = age * 8f + Math.Max(0f, since) * 9f;
                var roll = dir * MathF.Cos(spin) - Vector3.UnitZ * MathF.Sin(spin);
                var up = Vector3.Cross(roll, side);
                Spear(center, roll, 0.58f * scale, 0.25f * scale, 7, seed, spin, fade);
                for (uint i = 0; i < 8; i++)
                {
                    var a = i * 2.39996f;
                    var axis = Vector3.Normalize(roll * (R(i + 10) * 2f - 1f) + side * MathF.Sin(a) + up * MathF.Cos(a));
                    var tip = center + axis * ((0.23f + R(i + 30) * 0.12f) * scale);
                    _mesh.AddCrystal(tip, axis, 0.39f * scale, 0.135f * scale, 5, StableHash.Of(seed, i), a, fade, prism: true);
                }
                if (since is >= 0f and < 0.18f)
                {
                    var foot = StaffLaunch.Pos(p, interpolation) - v * since;
                    for (uint i = 0; i < 9; i++)
                    {
                        var offset = NovaWave.Offset(since * (65f + R(i + 20) * 94f), i * 2.4f);
                        var z = Math.Max(0f, since * (160f * R(i + 42) - 770f * since));
                        var at = IceShardMesh.ToIso(iso, foot + offset, z);
                        _mesh.AddCrystal(at, up, 0.11f, 0.03f, 4, seed + i, spin, 1f - since / 0.18f, prism: false);
                    }
                }
                break;
            }
            case "pj_glacial_spike":
                Spear(center, dir, 2.4f * scale, 0.21f * scale, 6, seed, age * 5f, fade);
                for (uint i = 0; i < 5; i++)
                {
                    var a = i * MathF.Tau / 5f + age * 5f;
                    var off = side * MathF.Cos(a) + Vector3.UnitZ * MathF.Sin(a);
                    var axis = Vector3.Normalize(dir - off * 0.24f);
                    var tip = center + (dir * (0.24f + 0.45f * R(i + 20)) + off * 0.08f) * scale;
                    _mesh.AddCrystal(tip, axis, (1.4f + R(i + 40) * 0.45f) * scale, 0.097f * scale, 5, seed + i, a, fade, prism: false);
                }
                break;
            case "pj_frozen_bolt":
                _mesh.AddCrystal(center + dir * (0.4f * scale), dir, 0.82f * scale, 0.105f * scale, 5, seed, age * 20f, fade, prism: false);
                break;
            case "pj_frozen_orb":
            {
                var spin = age * 3.1f + R(1) * MathF.Tau;
                var radius = (0.34f + 0.08f * Math.Clamp(1f - p.RangeLeft / 40f, 0f, 1f)) * scale;
                _mesh.AddOrb(center, radius, spin, fade);
                for (uint i = 0; i < 12; i++)
                {
                    var axis = i % 2 == 0 ? Vector3.Normalize(side + Vector3.UnitZ) : Vector3.Normalize(side - Vector3.UnitZ);
                    var angle = i * 2.39996f + (i % 2 == 0 ? 1.7f : -1.4f) * spin;
                    var (sin, cos) = MathF.SinCos(angle);
                    var radial = dir * cos + axis * sin;
                    var tangent = axis * cos - dir * sin;
                    var tip = center + radial * radius * (1.32f + R(10 + i) * 0.33f);
                    _mesh.AddCrystal(tip, tangent, (0.14f + 0.22f * R(30 + i)) * scale, 0.05f * scale, 5,
                                     StableHash.Of(seed, i), angle, fade, prism: false);
                }
                break;
            }
            default:
                return false;
        }
        if (p.Motion == MotionKind.IceLob || p.Def.Id == "pj_glacial_spike")
        {
            for (uint i = 0; i < 11; i++)
            {
                var t = (age * 6f + R(i + 61)) % 1f;
                var lag = t * 0.16f;
                if (age < lag) continue;
                var z = p.Motion == MotionKind.IceLob ? LobHeight(p, age - lag) : height;
                var at = IceShardMesh.ToIso(iso, StaffLaunch.Pos(p, interpolation) - v * lag, z);
                var angle = i * 2.4f + age * 4f;
                at += (side * MathF.Sin(angle) + Vector3.UnitZ * MathF.Cos(angle)) * (0.10f + t * 0.21f);
                _mesh.AddCrystal(at, dir, 0.08f + R(i + 74) * 0.23f, 0.026f, 4, seed + i, angle, fade * (1f - t), prism: false);
            }
        }
        var halo = p.Def.Id switch { "pj_ice_blast" => 28f, "pj_frozen_orb" => 40f, "pj_glacial_spike" => 38f, "pj_frozen_bolt" => 12f, _ => 15f } * scale;
        Halos.Add((StaffLaunch.Pos(p, interpolation) - new Vector2(0f, height), halo * fade));
        _any = true;
        return true;
    }

    /// <summary>맞음 파편: 수·크기 배율·떠 있는 시간(초), 맞은 높이(월드 px), 중력(하위 칸/초² — 블리자드 파편과 같음).</summary>
    private const float HitHeight = 24f, Gravity = 28f;

    // 지면의 실제 피격 거리로 솟는 순서를 정한다. 스파이크는 바닥에서, 파편은 낮은 공중에서 바깥으로 뻗는다.
    private void AddFront(IsoMath iso, in FxEvent fx, float age, uint key, INavWorld? nav)
    {
        var spike = fx.ProjectileId == "pj_glacial_spike";
        var count = spike ? Math.Clamp((int)(fx.Radius * 0.18f), 12, 28) : 14;
        for (uint i = 0; i < count; i++)
        {
            var seed = StableHash.Of(key, i, 91u);
            float R(uint salt) => StableHash.ToUnit(StableHash.Of(seed, salt));
            var angle = i * 2.39996f + R(1) * 0.28f + StableHash.ToUnit(key) * MathF.Tau;
            var (s, c) = MathF.SinCos(angle);
            var fraction = spike ? MathF.Sqrt(i / (float)count) : Math.Min(1f, age / IceBurst.ShardTime);
            var start = spike ? fraction * IceBurst.SpikeTime : 0f;
            var t = age - start;
            if (t < 0f || t > (spike ? 0.31f : 0.17f)) continue;
            var offset = new Vector2(c, spike ? 0.5f * s : s);
            var at = fx.Pos + offset * (fx.Radius * fraction);
            if (nav is not null && !nav.ProjectileLineClear(fx.Pos, at)) continue;
            var radial = Vector3.Normalize(new Vector3(c + 2f * offset.Y, 2f * offset.Y - c, 0f));
            if (!spike)
            {
                var height = 9f + t * (50f + R(2) * 100f - 540f * t);
                var tip = IceShardMesh.ToIso(iso, at, height);
                _mesh.AddCrystal(tip, radial, 0.21f + R(3) * 0.24f, 0.054f, 5, seed, angle + t * 13f,
                                 Math.Clamp((0.17f - t) / 0.07f, 0f, 1f), prism: false);
                continue;
            }
            var rise = 1f - MathF.Pow(1f - Math.Min(1f, t / 0.065f), 3f);
            var fade = Math.Clamp((0.31f - t) / 0.16f, 0f, 1f);
            var length = (0.46f + 0.47f * R(3)) * (1.12f - fraction * 0.5f) * rise * MathF.Sqrt(fade);
            var foot = IceShardMesh.ToIso(iso, at, 0f);
            var axis = Vector3.Normalize(Vector3.UnitZ + radial * (0.12f + fraction * 0.38f));
            var width = (0.059f + R(4) * 0.059f) * rise * fade;
            Roots.Add((at, 14f + 42f * width, 0.27f * fade * rise));
            for (uint j = 0; j < 4; j++)
            {
                var (sy, cx) = MathF.SinCos(angle + j * 1.57f + R(9 + j));
                var ridge = Vector3.Normalize(new Vector3(cx, sy, 0.06f + 0.26f * R(15 + j)));
                var len = (0.09f + R(20 + j) * 0.28f) * rise;
                _mesh.AddCrystal(foot + ridge * len, ridge, len, width * 0.38f, 4, seed + j, angle, 0.67f * fade, prism: false);
            }
            _mesh.AddCrystal(foot + axis * length, axis, length * 1.09f, width, 6, seed, angle, fade, prism: true);
            var spur = Vector3.Normalize(axis + Vector3.Cross(radial, Vector3.UnitZ) * (R(5) - 0.5f) + radial * 0.32f);
            _mesh.AddCrystal(foot + spur * (length * 0.53f), spur, length * 0.6f, width * 0.7f, 5, seed, angle, fade, prism: false);
        }
    }

    /// <summary>
    /// 얼음 맞음·글레이셜 터짐·프로스트 노바 직격의 파편을 모은다. 방향·빠르기·크기는 효과 틱·자리 해시라 프레임마다 같다.
    /// 처음에 맞은 높이에서 사방(날아온 쪽 <see cref="FxEvent.Dir"/> 으로 조금 더)으로 튀어 올라 떨어지고, 바닥에 닿으면 그 자리에서 미끄러지며 줄어든다.
    /// </summary>
    public bool AddBurst(in FxEvent fx, float age, INavWorld? nav)
    {
        if (_iso is not { } iso) return false;
        var orb = fx.Def.Id == "fx_iceorb_explode";
        var chip = fx.ProjectileId == "pj_frozen_bolt";
        var burst = fx.Def.Id == "fx_glacial_explode" || orb;
        var nova = fx.Def.Procedural == FrostNovaArt.Impact;
        if (!burst && !nova && fx.Def.Id != "fx_ice_hit") return false;
        var life = nova ? 0.45f : orb ? 0.62f : chip ? 0.28f : burst ? 0.52f : 0.44f;
        if (age < 0f || age >= life) return false;
        var spread = orb ? 1.1f : burst ? Math.Clamp(fx.Radius / 80f, 0.5f, 1.4f) : 1f;
        var pieces = orb ? 21 : chip ? 3 : burst ? 14 : 7;
        var size = nova ? 0.82f : chip ? 0.65f : burst ? 1.3f * MathF.Sqrt(spread) : 1f;
        var key = StableHash.Of((uint)fx.Tick, (uint)(int)fx.Pos.X, (uint)(int)fx.Pos.Y);
        if (burst && !orb) AddFront(iso, fx, age, key, nav);
        var ground = IceShardMesh.ToIso(iso, fx.Pos, 0f);
        var height = orb ? StaffLaunch.HandHeight : nova ? 6f : burst ? 9f : HitHeight;
        if (burst && age < 0.16f) Halos.Add((fx.Pos - Vector2.UnitY * height, (orb ? 58f : 41f) * (1f - age / 0.16f)));
        var z0 = height / IceShardMesh.PxPerZ;
        var push = fx.Dir.LengthSquared() > 1e-6f
            ? Vector3.Normalize(new Vector3((fx.Dir.X / 32f + fx.Dir.Y / 16f) * 0.5f, (fx.Dir.Y / 16f - fx.Dir.X / 32f) * 0.5f, 0f))
            : Vector3.Zero;
        var fade = 1f - MathF.Pow(Math.Clamp((age / life - 0.5f) / 0.5f, 0f, 1f), 2f);
        Scatter(ground, z0, push, key, age, life, pieces, size, burst ? 1.6f * spread : size, fade, false);
        _any = true;
        return true;
    }

    // 해빙은 몸통에서 작은 조각만 떨어진다. 사망 파편과 달리 웅덩이를 남기지 않는다.
    internal void Thaw(Vector2 at, float age, float scale, float alpha, uint key)
    {
        const float life = .35f;
        if (_iso is not { } iso || age is < 0 or >= life) return;
        var ground = IceShardMesh.ToIso(iso, at, 0f);
        Scatter(ground, 32f * scale / IceShardMesh.PxPerZ, Vector3.Zero, key, age, life,
            6, .75f * scale, .72f, alpha * Math.Clamp((life - age) * 8, 0, 1), false);
        _any = true;
    }

    internal bool Shatter(Vector2 at, float age, float scale, float fade, uint key)
    {
        if (_iso is null) return false;
        _shatters.Add((at, age, scale, fade, key));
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
            if (shatter && age >= land)
            {
                axis.Z *= MathF.Exp(-(age-land)*25f);
                axis = Vector3.Normalize(axis);
            }
            // 몸이 깨질 때는 큰 덩어리 몇 개를 작은 파편 사이에 섞는다.
            var pieceSize = shatter && i % 4 == 0 ? size * 1.6f : size;
            var len = (0.12f + 0.1f * P(9)) * pieceSize;
            var shrink = age < land ? 1f : MathF.Max(0.3f, 1f - (age - land) / life);
            _mesh.AddCrystal(center + axis * (len * 0.5f), axis, len * shrink, (0.035f + 0.02f * P(10)) * pieceSize, 5, pk, 0f, fade, prism: false);
        }
    }

    /// <summary>앞으로 뾰족한 결정 하나 — 가운데가 <paramref name="center"/>, 끝이 날아가는 쪽.</summary>
    private void Spear(Vector3 center, Vector3 dir, float length, float radius, int sides, uint seed, float spin, float alpha) =>
        _mesh.AddCrystal(center + dir * (length * 0.55f), dir, length, radius, sides, seed, spin, alpha, prism: true);

    /// <summary>모은 결정을 그린다(빛 곱한 뒤, 7층 — 블리자드 결정과 같은 차례). <paramref name="depth"/> = 방 깊이 읽기.</summary>
    public void Draw(GraphicsDevice device, Matrix world, Int2 size, DepthStencilState? depth)
    {
        if (!_any || _iso is not { } iso) return;
        // 한꺼번에 깨져도 주문과 투사체에 먼저 정점을 배정한다.
        foreach (var s in _shatters)
        {
            var at = IceShardMesh.ToIso(iso, s.At, 0f);
            Scatter(at, s.Scale, Vector3.Zero, s.Key, s.Age, WorldRenderer.ShatterTime,
                    14, 1.18f*s.Scale, 0.9f*s.Scale, s.Fade*0.84f, true);
        }
        _mesh.Draw(device, world * Matrix.CreateOrthographicOffCenter(0, size.X, size.Y, 0, 0, -1), iso, depth, BlueBody, BlueRim, BlueInner, BlueGlow, spec: BlueSpec);
    }

    public void Dispose() => _mesh.Dispose();
}
