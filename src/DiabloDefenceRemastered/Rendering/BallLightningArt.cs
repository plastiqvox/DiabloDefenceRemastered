using DiabloDefenceRemastered.Core.Sim.Projectiles;
using Color = Microsoft.Xna.Framework.Color;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 볼 라이트닝(2026-12-24 사용자 "1로 가자" — 초안 1번). 껍질 있는 구슬이 아니라 전류가 뒤엉켜 공처럼 뭉친 덩어리다.
/// <list type="bullet">
/// <item>몸: 구 겉과 속을 기는 전류 가닥들. 가닥마다 제 박자로 짧게 살았다 다른 자리에서 다시 튄다. 뭉치 전체는 나아가는 쪽으로 구르고, 뒤로 넘어간 가닥은 어둡다.</item>
/// <item>둘레: 겉으로 삐져나온 짧은 전류, 바닥을 기는 전류, 지나온 바닥에 잠깐 남는 전류, 불티.</item>
/// <item>지지기: 뭉치에서 적까지 꺾인 전류. 가지는 치지 않는다(번개 줄기에 가지를 치면 나무처럼 보인다는 사용자 지적).</item>
/// </list>
/// 그림만 맡는다. 전투 난수를 읽지 않고(<see cref="StableHash"/> 만), 줄기는 <see cref="LightningArcs"/> 로 그린다.
/// </summary>
public sealed class BallLightningArt
{
    /// <summary>끝 터짐 효과의 <c>procedural</c> 이름.</summary>
    public const string BurstEffect = "ball_burst";

    /// <summary>다 자란 뭉치의 반지름·바닥에서 뜬 높이(월드 px), 손에서 떠올라 다 자라는 초.</summary>
    private const float Radius = 22f, Height = 40f, Gather = 0.32f;
    private const float ZapLife = 0.2f, BurstLife = 0.42f, WakeLife = 0.85f, WakeStep = 21f;
    /// <summary>전류가 꽂히는 적 몸의 높이.</summary>
    private const float Chest = 24f;
    private const int Threads = 34, ThreadPoints = 36;
    /// <summary>가닥 마디 하나가 도는 각(라디안) — 성기면 모난 다면체로 보인다.</summary>
    private const float ThreadStep = 0.165f;

    /// <summary>뭉치 가닥의 막은 짙고 어둡게 — 서른 가닥의 막이 겹쳐도 속이 파스텔 원판으로 차오르지 않고 흰 심이 결로 남는다.</summary>
    private static readonly Color Skin = new(24, 66, 205), Pale = new(96, 152, 255), Deep = new(48, 108, 255);
    private static readonly Rgb Body = new(16, 58, 255), Core = new(34, 92, 255), Hot = new(205, 224, 255);

    /// <summary>둥근 번짐 하나 — 그리는 쪽이 빛 그림으로 찍는다(가산).</summary>
    public readonly record struct Glow(Vector2 Center, float HalfWidth, float HalfHeight, Rgb Color, float Alpha);

    private readonly record struct Pose(EntityId Id, Vector2 Foot, Vector2 Center, float Radius);

    private readonly List<ProjectileZap> _zaps = new(16);
    private readonly List<Pose> _poses = new(4);
    private readonly List<Glow> _glows = new(24);

    public IReadOnlyList<Glow> Glows => _glows;

    public static bool IsTarget(Projectile p) => p.Def.Id == "pj_ball_lightning";

    public void Add(in ProjectileZap zap) => _zaps.Add(zap);

    public void Expire(float time) => _zaps.RemoveAll(z => time - z.Tick * World.Dt > ZapLife + World.Dt);

    public void Clear()
    {
        _zaps.Clear();
        _poses.Clear();
        _glows.Clear();
    }

    private static float Age(Projectile p, float interpolation) => MathF.Max(0f, p.Age - (1f - interpolation) * World.Dt);

    private static float Ease(float t) => t * t * (3f - 2f * t);

    private static uint Seed(Projectile p) => StableHash.Of((uint)p.Id.Slot, (uint)p.Id.Gen, (uint)p.SpawnTick);

    /// <summary>끝나기 직전 0..1 — 뭉치가 부풀며 거칠어져 곧 터질 것을 알린다.</summary>
    private static float Strain(Projectile p, float interpolation) =>
        1f - Math.Clamp((p.RangeLeft / MathF.Max(1f, p.Speed) + (1f - interpolation) * World.Dt) / 0.45f, 0f, 1f);

    private static Pose Place(Projectile p, float interpolation)
    {
        var age = Age(p, interpolation);
        var grow = Ease(Math.Clamp(age / Gather, 0f, 1f));
        var foot = StaffLaunch.Pos(p, interpolation);
        var hover = new Vector2(0f, -Height - 2.2f * MathF.Sin(age * 3.3f));
        var radius = Radius * (0.28f + 0.72f * grow) * (1f + 0.02f * MathF.Sin(age * 19f) + 0.20f * Strain(p, interpolation));
        return new Pose(p.Id, foot, foot + Vector2.Lerp(StaffLaunch.Hand(p.Vel), hover, grow), radius);
    }

    /// <summary>전류와 같이 떠는 빛. 손에서 떠오르는 동안 높이와 세기가 함께 자란다.</summary>
    public static PointLight Light(Projectile p, CarriedLightDef light, float interpolation)
    {
        var pose = Place(p, interpolation);
        var age = Age(p, interpolation);
        var grow = Math.Clamp(age / Gather, 0f, 1f);
        var beat = age * 22f;
        var step = (uint)beat;
        var flicker = float.Lerp(StableHash.ToUnit(StableHash.Of(Seed(p), step)), StableHash.ToUnit(StableHash.Of(Seed(p), step + 1u)), beat - step);
        return new PointLight(new Vector2(pose.Center.X, pose.Foot.Y), light.Radius * (0.55f + 0.45f * grow), light.Color,
            light.Intensity * (0.4f + 0.6f * grow) * (0.78f + 0.22f * flicker) * (1f + 0.5f * Strain(p, interpolation)), pose.Foot.Y - pose.Center.Y);
    }

    /// <summary>이번 프레임의 줄기를 <paramref name="arcs"/> 에 모으고 번짐(<see cref="Glows"/>)을 다시 채운다. 셰이더가 없으면 번짐만.</summary>
    public void Build(LightningArcs? arcs, World world, IEnumerable<FxEvent> bursts, float time, float interpolation)
    {
        _poses.Clear();
        _glows.Clear();
        foreach (var p in world.Projectiles.Items)
        {
            if (p.Removed || !IsTarget(p)) continue;
            var pose = Place(p, interpolation);
            _poses.Add(pose);
            var power = 0.55f + 0.45f * Math.Clamp(Age(p, interpolation) / Gather, 0f, 1f);
            var strain = Strain(p, interpolation);
            var r = pose.Radius;
            _glows.Add(new Glow(pose.Center, r * 2.7f, r * 2.7f, Body, 0.42f * power));
            // 속불: 흰 심과 그 둘레의 푸른 살. 화면은 마지막에 밝은 쪽을 눌러 보이므로(HdrScene.fx) 심은 여러 겹을 겹쳐야 하얗게 탄다
            _glows.Add(new Glow(pose.Center, r * 1.15f, r * 1.1f, Core, 0.75f * power));
            for (var i = 0; i < 4; i++)
            {
                var size = r * (0.86f - 0.14f * i + 0.35f * strain);
                _glows.Add(new Glow(pose.Center - new Vector2(r * 0.05f), size, size * 0.95f, Hot, power));
            }
            _glows.Add(new Glow(pose.Foot, r * 2.8f, r * 1.4f, Body, 0.40f * power));
            if (arcs is null) continue;
            var seed = Seed(p);
            var travelled = Age(p, interpolation) * p.Speed;
            Knot(arcs, pose, MathX.NormalizeOr(p.Vel, Vector2.UnitX), travelled / Radius * 0.8f, seed, time, power, strain);
            Fringe(arcs, pose, seed, time, power, strain);
            Wake(arcs, p, pose, travelled, seed, time);
        }
        foreach (var zap in _zaps) Strike(arcs, zap, time - zap.Tick * World.Dt);
        foreach (var burst in bursts) Burst(arcs, burst, time - burst.Tick * World.Dt);
    }

    /// <summary>가닥 하나의 박자: <paramref name="k"/> 번째 가닥이 지금 몇 번째 삶의 어디(0..1)인가.</summary>
    internal static uint Beat(uint seed, uint k, float time, float shortest, float longest, out float life)
    {
        var own = StableHash.Of(seed, k, 3u);
        var period = float.Lerp(shortest, longest, StableHash.ToUnit(own));
        var t = time / period + StableHash.ToUnit(StableHash.Of(own));
        var turn = MathF.Floor(t);
        life = t - turn;
        return StableHash.Of(own, (uint)Math.Max(0f, turn));
    }

    /// <summary>켜질 때 확 밝고 곧 가라앉는다.</summary>
    private static float Fade(float life) => life < 0.22f ? 1f : 1f - 0.62f * (life - 0.22f) / 0.78f;

    private static void Knot(LightningArcs arcs, in Pose pose, Vector2 heading, float roll, uint seed, float time, float power, float strain)
    {
        // 앞면이 나아가는 쪽으로 구르게: 축 = 화면에 누운, 진행 방향과 직각인 선
        var turn = Quaternion.CreateFromAxisAngle(new Vector3(-heading.Y, heading.X, 0f), roll);
        for (var k = 0u; k < Threads; k++)
        {
            var one = Beat(seed, k, time, 0.09f, 0.26f, out var life);
            var depth = k % 5 < 2 ? 0.52f + 0.26f * StableHash.ToUnit(StableHash.Of(one, 1u)) : 0.86f + 0.16f * StableHash.ToUnit(StableHash.Of(one, 1u));
            Crawl(arcs, pose.Center, pose.Foot.Y, pose.Radius * depth, turn, one, time, power * Fade(life) * (0.75f + 0.65f * StableHash.ToUnit(StableHash.Of(one, 2u))),
                0.30f + 0.34f * StableHash.ToUnit(StableHash.Of(one, 4u)) + 0.12f * strain, 0.055f + 0.09f * strain);
        }
    }

    /// <summary>구 겉을 비틀거리며 기는 가닥. <paramref name="rough"/> = 겉에서 들쭉날쭉한 정도(반지름 배).</summary>
    private static void Crawl(LightningArcs arcs, Vector2 center, float ground, float radius, Quaternion turn, uint seed, float time, float power, float core, float rough)
    {
        var count = 13 + (int)(StableHash.ToUnit(StableHash.Of(seed, 10u)) * (ThreadPoints - 13));
        var up = 2f * StableHash.ToUnit(StableHash.Of(seed, 11u)) - 1f;
        var around = MathF.Tau * StableHash.ToUnit(StableHash.Of(seed, 12u));
        var flat = MathF.Sqrt(MathF.Max(0f, 1f - up * up));
        var at = new Vector3(flat * MathF.Cos(around), flat * MathF.Sin(around), up);
        var along = Vector3.Cross(at, MathF.Abs(at.X) < 0.8f ? Vector3.UnitX : Vector3.UnitY);
        along = Vector3.Normalize(Vector3.Transform(along, Quaternion.CreateFromAxisAngle(at, MathF.Tau * StableHash.ToUnit(StableHash.Of(seed, 13u)))));
        var shiver = StableHash.Of(seed, (uint)(time * 30f));
        Span<Vector3> points = stackalloc Vector3[ThreadPoints];
        Span<float> widths = stackalloc float[ThreadPoints];
        Span<float> shade = stackalloc float[ThreadPoints];
        for (var i = 0; i < count; i++)
        {
            var v = Vector3.Transform(at, turn);
            var r = radius * (1f + rough * StableHash.ToSigned(StableHash.Of(shiver, (uint)i)));
            points[i] = new Vector3(center.X + v.X * r, center.Y + v.Y * r, ground);
            var end = MathF.Min(1f, MathF.Min(i, count - 1 - i) / 4f + 0.12f);
            var front = 0.5f + 0.5f * v.Z;
            widths[i] = 0.55f + 0.45f * end;
            shade[i] = (0.16f + 0.84f * front * front) * end;
            var bend = 0.90f * StableHash.ToSigned(StableHash.Of(seed, 20u + (uint)i));
            along = Vector3.Normalize(along * MathF.Cos(bend) + Vector3.Cross(at, along) * MathF.Sin(bend));
            var next = Vector3.Normalize(at + along * ThreadStep);
            along = Vector3.Normalize(along - next * Vector3.Dot(along, next));
            at = next;
        }
        arcs.Thread(points[..count], widths[..count], shade[..count], Skin, core, power);
    }

    /// <summary>겉으로 삐져나온 전류·발밑을 기는 전류·불티.</summary>
    private static void Fringe(LightningArcs arcs, in Pose pose, uint seed, float time, float power, float strain)
    {
        var hair = new LightningArcs.Style(Deep, 0.42f, 5f, 8f);
        Span<Vector3> spine = stackalloc Vector3[4];
        for (var k = 0u; k < 8u; k++)
        {
            var one = Beat(seed ^ 0xA1u, k, time, 0.08f, 0.21f, out var life);
            var a = MathF.Tau * StableHash.ToUnit(StableHash.Of(one, 1u));
            var sweep = (0.45f + 0.75f * StableHash.ToUnit(StableHash.Of(one, 2u))) * (StableHash.ToSigned(StableHash.Of(one, 4u)) < 0f ? -1f : 1f);
            var reach = 0.22f + 0.36f * StableHash.ToUnit(StableHash.Of(one, 3u)) + 0.35f * strain;
            for (var i = 0; i < spine.Length; i++)
            {
                var t = i / (spine.Length - 1f);
                var at = pose.Center + Direction(a + sweep * t) * pose.Radius * (0.9f + reach * t * t);
                spine[i] = new Vector3(at.X, at.Y, pose.Foot.Y);
            }
            arcs.Add(spine, one, StableHash.Of(one, (uint)(time * 30f)), hair, power * Fade(life) * 0.85f, 1f);
        }
        var crawl = new LightningArcs.Style(Deep, 0.5f, 6f, 8f, Flat: true);
        for (var k = 0u; k < 5u; k++)
        {
            var one = Beat(seed ^ 0xB2u, k, time, 0.14f, 0.32f, out var life);
            var a = MathF.Tau * StableHash.ToUnit(StableHash.Of(one, 1u));
            var reach = pose.Radius * (1.3f + 1.1f * StableHash.ToUnit(StableHash.Of(one, 2u)));
            var from = pose.Foot + Flatten(a) * 5f;
            var to = pose.Foot + Flatten(a + 0.4f * StableHash.ToSigned(StableHash.Of(one, 3u))) * reach;
            arcs.Add(from, from.Y, to, to.Y, one, StableHash.Of(one, (uint)(time * 24f)), crawl, power * Fade(life) * 0.62f, 1f);
        }
        for (var k = 0u; k < 12u; k++)
        {
            var one = Beat(seed ^ 0xC3u, k, time, 0.34f, 0.62f, out var life);
            Ember(arcs, one, pose.Center, pose.Foot.Y, pose.Radius * 0.9f, 26f + 40f * StableHash.ToUnit(StableHash.Of(one, 2u)), life * 0.5f, power * (1f - life));
        }
    }

    /// <summary>겉에서 튀어나와 떨어지는 불티 하나.</summary>
    internal static void Ember(LightningArcs arcs, uint seed, Vector2 center, float ground, float start, float speed, float age, float power)
    {
        var direction = Direction(MathF.Tau * StableHash.ToUnit(StableHash.Of(seed, 1u)));
        Vector2 At(float t) => center + direction * (start + speed * t) + new Vector2(0f, 120f * t * t);
        var head = At(age);
        if (head.Y > ground) return;
        arcs.Spark(At(MathF.Max(0f, age - 0.035f)), head, ground, Pale, 0.5f, power);
    }

    /// <summary>지나온 바닥에 남아 가끔 되살아나는 짧은 전류. 곧게 나아가므로 지난 자리는 되짚어 셈한다.</summary>
    private static void Wake(LightningArcs arcs, Projectile p, in Pose pose, float travelled, uint seed, float time)
    {
        var back = MathX.NormalizeOr(p.Vel, Vector2.UnitX);
        var style = new LightningArcs.Style(Deep, 0.5f, 6f, 4f, Flat: true);
        for (var j = (int)(travelled / WakeStep); j > 0; j--)
        {
            var behind = travelled - j * WakeStep;
            var age = behind / MathF.Max(1f, p.Speed) / WakeLife;
            if (age >= 1f) break;
            var one = StableHash.Of(seed, (uint)j, 0xD4u);
            if (StableHash.ToUnit(StableHash.Of(one, (uint)(time * 13f))) < 0.25f + 0.45f * age) continue;
            var at = pose.Foot - back * behind + new Vector2(10f * StableHash.ToSigned(StableHash.Of(one, 1u)), 5f * StableHash.ToSigned(StableHash.Of(one, 2u)));
            var half = Flatten(MathF.Tau * StableHash.ToUnit(StableHash.Of(one, 3u))) * (9f + 8f * StableHash.ToUnit(StableHash.Of(one, 4u)));
            arcs.Add(at - half, at.Y - half.Y, at + half, at.Y + half.Y, one, StableHash.Of(one, (uint)(time * 20f)), style, 0.7f * (1f - age) * (1f - age));
        }
    }

    /// <summary>뭉치에서 적까지 꺾인 전류. 뭉치가 아직 있으면 뿌리가 따라간다.</summary>
    private void Strike(LightningArcs? arcs, in ProjectileZap zap, float age)
    {
        var power = LightningArcs.Flash(age, ZapLife);
        if (power <= 0f) return;
        var pose = new Pose(zap.Id, zap.From, zap.From - new Vector2(0f, Height), Radius);
        foreach (var live in _poses)
            if (live.Id == zap.Id) pose = live;
        var to = zap.To - new Vector2(0f, Chest);
        var from = pose.Center + MathX.NormalizeOr(to - pose.Center, Vector2.UnitX) * pose.Radius * 0.6f;
        _glows.Add(new Glow(to, 15f, 15f, Body, 0.6f * power));
        _glows.Add(new Glow(to, 5.5f, 5.5f, Hot, 0.8f * power));
        if (arcs is null) return;
        var seed = StableHash.Of((uint)zap.Tick, (uint)(int)zap.To.X, (uint)(int)zap.To.Y);
        var jitter = LightningArcs.Stroke(seed, age);
        arcs.Add(from, pose.Foot.Y, to, zap.To.Y, seed, jitter, new LightningArcs.Style(Pale, 1.05f, 13f, 11f), power);
        arcs.Add(from, pose.Foot.Y, to, zap.To.Y, seed ^ 0x77u, jitter ^ 0x77u, new LightningArcs.Style(Deep, 0.55f, 0f, 16f), power * 0.62f);
    }

    /// <summary>끝: 뭉치가 풀리며 전류가 사방 바닥으로 달아난다.</summary>
    private void Burst(LightningArcs? arcs, in FxEvent e, float age)
    {
        if (age < 0f || age >= BurstLife) return;
        var u = age / BurstLife;
        var open = 1f - (1f - u) * (1f - u);
        var flash = LightningArcs.Flash(age, BurstLife);
        var center = e.Pos - new Vector2(0f, Height);
        var blast = e.Radius > 0f ? e.Radius : 64f;
        var left = (1f - u) * (1f - u);
        _glows.Add(new Glow(center, 34f + 62f * open, 34f + 62f * open, Body, 0.8f * left));
        _glows.Add(new Glow(center, 24f + 14f * open, 24f + 14f * open, Hot, flash * left));
        _glows.Add(new Glow(e.Pos, blast * 1.25f, blast * 0.62f, Body, 0.55f * left));
        if (arcs is null) return;
        var seed = StableHash.Of((uint)e.Tick, (uint)(int)e.Pos.X, (uint)(int)e.Pos.Y);
        var jitter = LightningArcs.Stroke(seed, age);
        for (var k = 0u; k < 16u; k++)
            Crawl(arcs, center, e.Pos.Y, Radius * (0.9f + 1.5f * open) * (0.75f + 0.35f * StableHash.ToUnit(StableHash.Of(seed, k, 1u))), Quaternion.Identity,
                StableHash.Of(seed, k), time: age, left, 0.75f, 0.14f);
        var run = new LightningArcs.Style(Pale, 1.0f, 11f, 10f, Flat: true);
        for (var k = 0u; k < 9u; k++)
        {
            var one = StableHash.Of(seed, k, 5u);
            var a = (k + 0.7f * StableHash.ToUnit(StableHash.Of(one, 1u))) / 9f * MathF.Tau;
            var to = e.Pos + Flatten(a) * blast * (0.72f + 0.30f * StableHash.ToUnit(StableHash.Of(one, 2u)));
            arcs.Add(e.Pos, e.Pos.Y, to, to.Y, one, StableHash.Of(jitter, k), run, flash, 0.8f);
        }
        var hair = new LightningArcs.Style(Pale, 0.85f, 8f, 7f);
        for (var k = 0u; k < 7u; k++)
        {
            var one = StableHash.Of(seed, k, 6u);
            var a = (k + 0.8f * StableHash.ToUnit(StableHash.Of(one, 1u))) / 7f * MathF.Tau;
            arcs.Add(center, e.Pos.Y, center + Direction(a) * (34f + 26f * StableHash.ToUnit(StableHash.Of(one, 2u))), e.Pos.Y, one, StableHash.Of(jitter, k, 1u), hair, flash * 0.9f, 1f);
        }
        for (var k = 0u; k < 18u; k++)
        {
            var one = StableHash.Of(seed, k, 7u);
            Ember(arcs, one, center, e.Pos.Y, 14f, 70f + 130f * StableHash.ToUnit(StableHash.Of(one, 2u)), age, 1f - u);
        }
    }

    private static Vector2 Direction(float angle) => new(MathF.Cos(angle), MathF.Sin(angle));

    /// <summary>바닥에 누운 방향(화면 세로는 절반).</summary>
    internal static Vector2 Flatten(float angle) => new(MathF.Cos(angle), MathF.Sin(angle) * 0.5f);
}
