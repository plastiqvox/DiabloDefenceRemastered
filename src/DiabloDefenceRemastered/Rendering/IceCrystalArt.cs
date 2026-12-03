using DiabloDefenceRemastered.Core.Sim.Projectiles;
using Microsoft.Xna.Framework.Graphics;
using Matrix = Microsoft.Xna.Framework.Matrix;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 얼음 투사체 3D 결정(2026-12-03 사용자 "얼음 투사체를 입체 결정으로 — 아이스볼트·글레이셜 스파이크·프로즌 오브, 아이스 블라스트도"). 3D 방이면 원화 대신
/// 블리자드와 같은 코드로 지은 결정(<see cref="IceShardMesh"/> — 면마다 번쩍임, 속 금·기포)으로 그린다. 3D 방이 아니면 원화 그대로.
/// <list type="bullet">
/// <item>아이스 볼트: 가늘고 긴 6면 결정 하나, 축 둘레로 빠르게 돌며 난다.</item>
/// <item>아이스 블라스트: 굵은 결정 하나 + 뒤쪽으로 비스듬한 작은 결정 셋(얼음 덩어리).</item>
/// <item>글레이셜 스파이크: 길고 날카로운 5면 창 + 뒤쪽 둘레 들쭉날쭉한 결정 넷.</item>
/// <item>프로즌 오브: 가운데에서 사방으로 뻗은 양끝 뾰족 결정 열 개가 함께 돈다(성게 모양). 튀는 얼음 탄은 작은 양끝 뾰족 파편.</item>
/// </list>
/// 높이는 주인공이 쏜 탄이면 손 높이(<see cref="StaffLaunch.HandHeight"/>), 아니면 <see cref="DefaultHeight"/>. 자리·모양은 탄 id·나이만의 함수(상태 없음).
/// 색(같은 날 사용자 "기존의 푸른빛이 도는 얼음이면" — 아이스볼트·아이스 블라스트·프로즌 오브, 이어서 "글레이셜 스파이크도"): 블리자드처럼 화면을 굴절하면 몸이 투명한 청백이라
/// 원화의 푸른 얼음과 달라, 굴절 없이 짙은 냉기색 몸·속 푸른 빛(<see cref="BlueBody"/>)으로 그리고 둘레에 푸른 빛 번짐(<see cref="Halos"/> — 그리기가 가산 층에 더함)을 둔다.
/// </summary>
public sealed class IceCrystalArt : IDisposable
{
    /// <summary>주인공 손에서 나가지 않은 탄(프로즌 오브 조각 등)의 높이(월드 px).</summary>
    public const float DefaultHeight = 24f;

    /// <summary>푸른 얼음 색: 몸·가장자리·속 빛, 둘레 번짐 색.</summary>
    public static readonly Rgb BlueBody = new(70, 140, 255), BlueRim = new(130, 195, 255), BlueInner = new(60, 125, 255), HaloColor = new(90, 160, 255);
    /// <summary>가장자리 야광 세기·둘레 번짐 세기·면 번쩍임 배율(큰 면이 빛을 향할 때 결정 전체가 하얗게 번쩍여 낮춤).</summary>
    public const float BlueGlow = 1.1f, HaloAlpha = 0.45f, BlueSpec = 0.3f;

    private readonly IceShardMesh _mesh;
    private IsoMath? _iso;
    private bool _any;

    /// <summary>이번 프레임 얼음 탄 둘레 빛 번짐(화면 월드 px 가운데·반지름) — 그리기가 가산 층에 더한다.</summary>
    public List<(Vector2 Center, float Radius)> Halos { get; } = [];

    private IceCrystalArt(IceShardMesh mesh) => _mesh = mesh;

    public static IceCrystalArt? TryLoad(GraphicsDevice device, IAppLog log) => IceShardMesh.TryLoad(device, log) is { } mesh ? new IceCrystalArt(mesh) : null;

    public static bool IsTarget(Projectile p) => p.Def.Id is "pj_ice_bolt" or "pj_ice_blast" or "pj_glacial_spike" or "pj_frozen_bolt" or "pj_frozen_orb";

    /// <summary>프레임 시작. <paramref name="iso"/> = 3D 방 투영(없으면 이번 프레임은 원화로).</summary>
    public void Begin(IsoMath? iso)
    {
        _iso = iso;
        _any = false;
        _mesh.Clear();
        Halos.Clear();
    }

    /// <summary>결정으로 그릴 탄이면 모아 두고 참(원화는 그리지 않는다).</summary>
    public bool Add(Projectile p, float interpolation)
    {
        if (_iso is not { } iso || p.Removed || !IsTarget(p)) return false;
        var age = MathF.Max(0f, p.Age + interpolation * World.Dt);
        var fade = Math.Clamp(age / 0.04f, 0f, 1f) * Math.Clamp(p.TimeLeft / 0.06f, 0f, 1f);
        var scale = p.Scale > 0f ? p.Scale : 1f;
        var seed = StableHash.Of((uint)p.Id.Slot, (uint)p.Id.Gen, 7u);
        float R(uint salt) => StableHash.ToUnit(StableHash.Of(seed, salt));
        var height = StaffLaunch.Rise(p, 0f) > 0f ? StaffLaunch.HandHeight : DefaultHeight;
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
                Spear(center, dir, 1.0f * scale, 0.17f * scale, 6, seed, age * 8f, fade);
                for (var i = 0; i < 3; i++)   // 뒤쪽으로 비스듬한 작은 결정 — 덩어리 느낌
                {
                    var a = (i / 3f + R(10 + (uint)i) * 0.2f) * MathF.Tau + age * 8f;
                    var off = side * MathF.Cos(a) + Vector3.UnitZ * MathF.Sin(a);
                    var axis = Vector3.Normalize(dir * 0.7f + off * 0.55f);
                    var len = (0.38f + 0.12f * R(20 + (uint)i)) * scale;
                    _mesh.AddCrystal(center - dir * (0.18f * scale) + axis * len, axis, len, 0.09f * scale, 5, StableHash.Of(seed, (uint)i, 31u), a, fade, prism: true);
                }
                break;
            case "pj_glacial_spike":
                Spear(center, dir, 1.3f * scale, 0.13f * scale, 5, seed, age * 6f, fade);
                for (var i = 0; i < 4; i++)   // 뒤쪽 둘레 들쭉날쭉한 결정
                {
                    var a = (i / 4f + R(40 + (uint)i) * 0.25f) * MathF.Tau + age * 6f;
                    var off = side * MathF.Cos(a) + Vector3.UnitZ * MathF.Sin(a);
                    var axis = Vector3.Normalize(dir * 0.45f + off * 0.8f);
                    var len = (0.3f + 0.2f * R(50 + (uint)i)) * scale;
                    _mesh.AddCrystal(center - dir * (0.35f * scale) + axis * len, axis, len, 0.07f * scale, 5, StableHash.Of(seed, (uint)i, 61u), a, fade, prism: true);
                }
                break;
            case "pj_frozen_bolt":
                _mesh.AddCrystal(center + dir * (0.22f * scale), dir, 0.42f * scale, 0.075f * scale, 5, seed, age * 20f, fade, prism: false);
                break;
            case "pj_frozen_orb":
            {
                // 사방으로 뻗은 결정 열 개가 함께 돎(바닥 축 둘레로 돌고 조금 기울어짐)
                var spin = age * 2.4f + R(1) * MathF.Tau;
                var (s, c) = MathF.SinCos(spin);
                for (var i = 0; i < 10; i++)
                {
                    var z = 1f - 2f * (i + 0.5f) / 10f;                  // 구 위에 고르게(황금각 나선)
                    var r = MathF.Sqrt(MathF.Max(0f, 1f - z * z));
                    var phi = i * 2.3999632f + R(70 + (uint)i) * 0.4f;
                    var d = new Vector3(r * MathF.Cos(phi), r * MathF.Sin(phi), z);
                    d = new Vector3(d.X * c - d.Y * s, d.X * s + d.Y * c, d.Z);
                    var len = (0.45f + 0.15f * R(80 + (uint)i)) * scale;
                    _mesh.AddCrystal(center + d * len, d, len * 1.6f, 0.085f * scale, 5, StableHash.Of(seed, (uint)i, 91u), spin * 2f, fade, prism: false);
                }
                break;
            }
            default:
                return false;
        }
        var halo = p.Def.Id switch { "pj_ice_blast" => 24f, "pj_frozen_orb" => 30f, "pj_glacial_spike" => 22f, "pj_frozen_bolt" => 10f, _ => 15f } * scale;
        Halos.Add((StaffLaunch.Pos(p, interpolation) - new Vector2(0f, height), halo * fade));
        _any = true;
        return true;
    }

    /// <summary>앞으로 뾰족한 결정 하나 — 가운데가 <paramref name="center"/>, 끝이 날아가는 쪽.</summary>
    private void Spear(Vector3 center, Vector3 dir, float length, float radius, int sides, uint seed, float spin, float alpha) =>
        _mesh.AddCrystal(center + dir * (length * 0.55f), dir, length, radius, sides, seed, spin, alpha, prism: true);

    /// <summary>모은 결정을 그린다(빛 곱한 뒤, 7층 — 블리자드 결정과 같은 차례). <paramref name="depth"/> = 방 깊이 읽기.</summary>
    public void Draw(GraphicsDevice device, Matrix world, Int2 size, DepthStencilState? depth)
    {
        if (!_any || _iso is not { } iso) return;
        _mesh.Draw(device, world * Matrix.CreateOrthographicOffCenter(0, size.X, size.Y, 0, 0, -1), iso, depth, BlueBody, BlueRim, BlueInner, BlueGlow, spec: BlueSpec);
    }

    public void Dispose() => _mesh.Dispose();
}
