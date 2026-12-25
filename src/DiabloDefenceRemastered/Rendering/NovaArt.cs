using DiabloDefenceRemastered.Core.Sim.Projectiles;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 노바. 첫 판은 바닥에 그린 가는 푸른 고리라 표시선처럼 보였다. 라이트닝 센트리·볼 라이트닝과 같은 재료(<see cref="StormOrbs"/>)로, 폭풍이 터져 밀려 나가는 전기 파도로 바꿨다(2026-12-24).
/// <list type="bullet">
/// <item>앞선: 바닥에서 솟은 먹빛 연기 둑이 고르지 않은 높이로 넘어지며 나아가고, 그 앞을 굵은 전류가 토막토막 이어 달린다. 토막은 짧게 살았다 다른 자리에서 다시 튄다.</item>
/// <item>지나간 자리: 바닥에 전류가 잠깐 기고, 돌조각이 튀어 올랐다 떨어진다.</item>
/// <item>끝: 전류가 먼저 꺼지고 연기가 풀린다.</item>
/// </list>
/// 앞선의 위치·반경은 피해 판정(<see cref="NovaWave"/>)과 같다. 벽에 막힌 방향은 막힌 거리까지만 간다. 셰이더가 없으면 첫 판의 고리(<see cref="BuildRing"/>)로 대신한다.
/// 그림만 맡는다. 전투 난수를 읽지 않는다(<see cref="StableHash"/> 만).
/// </summary>
public sealed class NovaArt
{
    private const int Segments = 64;
    private const float Lift = 5f;
    /// <summary>멎은 뒤 연기까지 다 풀리는 초, 전류 토막이 사는 초, 돌조각이 떨어지는 빠르기(px/초²).</summary>
    private const float Settle = 0.85f, ArcLife = 0.13f, Gravity = 520f;
    private static readonly StormOrbs.Beam Crest = new(1.05f, 15f, 38f), Stray = new(0.32f, 15f, 20f);

    /// <summary>시전 하나. 투사체가 사라진 뒤에도 <c>Last</c>(마지막으로 본 스테이지 초)부터 흩어지는 모습을 이어 그린다.</summary>
    private sealed class Surge
    {
        public required EntityId Id { get; init; }
        public required uint Seed { get; init; }
        public required Vector2 Center { get; init; }
        public required float Speed { get; init; }
        public required float Range { get; init; }
        public float[] Reach { get; } = new float[FrostNovaArt.MaskSize];
        public float Front, Last;

        public float ReachAt(float angle)
        {
            var turn = angle / MathF.Tau + 0.5f;
            return Reach[Math.Min(Reach.Length - 1, (int)((turn - MathF.Floor(turn)) * Reach.Length))];
        }
    }

    private readonly List<Surge> _surges = new(4);

    public void Clear() => _surges.Clear();

    /// <summary>번개 노바 고리 — 같은 고리 판정을 쓰는 프로스트 노바(<see cref="FrostNovaArt"/>, 2026-12-03)는 뺀다.</summary>
    public static bool IsTarget(Projectile p) => NovaWave.IsTarget(p) && !FrostNovaArt.IsTarget(p);

    internal static float Energy(Projectile p, float radius)
    {
        var total = Math.Max(1f, p.NovaRadius + p.RangeLeft);
        return Math.Clamp(radius / 15f, 0f, 1f) * Math.Clamp((1f - radius / total) / 0.16f, 0f, 1f);
    }

    private static bool Visible(World world, Projectile p, Vector2 point) =>
        !p.Def.BlockedByObstacles || world.Nav is not { } nav || nav.ProjectileLineClear(p.Pos, point);

    public static void AddLights(WorldFrame frame, Projectile p, float interpolation)
    {
        var radius = NovaWave.Radius(p, interpolation);
        var energy = Energy(p, radius) * Math.Clamp(radius / 60f, 0f, 1f);
        for (var i = 0; i < 10; i++)
        {
            var flicker = 0.7f + 0.5f * StableHash.ToUnit(StableHash.Of((uint)i, (uint)(p.Age * 24f)));
            var point = p.Pos + NovaWave.Offset(radius, i * MathF.Tau / 10f);
            if (energy <= 0.01f || !Visible(frame.World, p, point)) continue;
            frame.ShortLights.Add(new PointLight(point, 92f, new Rgb(90, 150, 255), energy * 0.26f * flicker, 14f) { Gloss = BallLightningArt.Gloss });
        }
    }

    private static float U(uint seed, uint salt) => StableHash.ToUnit(StableHash.Of(seed, salt));

    private static float Signed(uint seed, uint salt) => StableHash.ToSigned(StableHash.Of(seed, salt));

    /// <summary>퍼지는 고리를 따라가며 이번 프레임의 연기·전류·돌을 <paramref name="mesh"/> 에 모은다.</summary>
    public void Build(StormOrbs mesh, LightningArcs? arcs, World world, float time, float interpolation)
    {
        foreach (var p in world.Projectiles.Items)
        {
            if (p.Removed || !IsTarget(p)) continue;
            var seed = StableHash.Of((uint)p.Id.Slot, (uint)p.Id.Gen, (uint)p.SpawnTick);
            var surge = _surges.Find(s => s.Id == p.Id && s.Seed == seed);
            if (surge is null)
            {
                surge = new Surge { Id = p.Id, Seed = seed, Center = p.Pos, Speed = MathF.Max(1f, p.Speed), Range = MathF.Max(1f, p.NovaRadius + p.RangeLeft) };
                FrostNovaArt.MeasureReach(p.Def.BlockedByObstacles ? world.Nav : null, surge.Center, surge.Range, surge.Reach);
                _surges.Add(surge);
            }
            (surge.Front, surge.Last) = (NovaWave.Radius(p, interpolation), time);
        }
        _surges.RemoveAll(s => time < s.Last || time - s.Last >= Settle);
        foreach (var s in _surges) Draw(mesh, arcs, s, time);
    }

    private static void Draw(StormOrbs mesh, LightningArcs? arcs, Surge s, float time)
    {
        var since = time - s.Last;
        var front = s.Front + 34f * (1f - MathF.Exp(-4f * since));   // 멎은 뒤에도 연기는 조금 더 밀려간다
        if (front < 3f) return;
        var energy = Math.Clamp(front / 55f, 0f, 1f) * MathF.Exp(-9f * since);
        var fade = Math.Clamp(1f - since / Settle, 0f, 1f);
        mesh.Wave(s.Center, front, since, s.Range, s.Speed, StableHash.ToUnit(s.Seed), energy, Math.Clamp(front / 50f, 0f, 1f) * fade * fade, s.Reach, time);
        if (since < 0.16f)
            for (var chain = 0u; chain < 2u; chain++) Run(mesh, s, chain, time, 1f - since / 0.16f);
        Debris(mesh, s, since, energy);
        if (arcs is null || since > 0.05f) return;
        for (var k = 0u; k < 26u; k++)   // 앞선에서 튀는 불티
        {
            var one = BallLightningArt.Beat(s.Seed ^ 0xC3u, k, time, 0.20f, 0.42f, out var life);
            var angle = MathF.Tau * U(one, 3u);
            if (front > s.ReachAt(angle)) continue;
            var foot = s.Center + NovaWave.Offset(front, angle);
            BallLightningArt.Ember(arcs, one, foot - new Vector2(0f, 12f), foot.Y, 2f, 40f + 80f * U(one, 2u), life * 0.35f, energy * (1f - life));
        }
    }

    /// <summary>앞선을 따라 토막토막 이어 달리는 전류. 두 줄이 번갈아 살아 깜박임이 끊기지 않는다.</summary>
    private static void Run(StormOrbs mesh, Surge s, uint chain, float time, float power)
    {
        var beat = time / ArcLife + 0.5f * chain;
        var life = beat - MathF.Floor(beat);
        var seed = StableHash.Of(s.Seed, (uint)beat, chain + 0x31u);
        var glow = power * MathF.Min(1f, life * 8f) * (1f - life * life) * (chain == 0u ? 1f : 0.8f) * Math.Clamp(s.Front / 26f, 0f, 1f);
        var turn = U(seed, 0u) * MathF.Tau;
        // 막 터졌을 때 고리를 이으면 현이 길어 별 모양 도형이 된다. 그동안은 몸에서 밖으로 튀고, 고리는 어느 만큼 벌어진 뒤에 잇는다
        var burst = Math.Clamp((80f - s.Front) / 40f, 0f, 1f);
        for (var k = 0u; k < 3u && burst > 0.05f; k++)
        {
            var one = StableHash.Of(seed, k, 4u);
            var angle = turn + (k + 0.7f * Signed(one, 1u)) * MathF.Tau / 3f;
            if (s.Front > s.ReachAt(angle)) continue;
            var (near, far) = (s.Center + NovaWave.Offset(9f, angle + 0.8f * Signed(one, 7u)), s.Center + NovaWave.Offset(s.Front * (0.75f + 0.35f * U(one, 2u)), angle + 0.35f * Signed(one, 3u)));
            mesh.Bolt(near - new Vector2(0f, 5f + 34f * U(one, 4u)), near.Y, far - new Vector2(0f, 10f * U(one, 5u)), far.Y, k == 0u ? Crest : Stray, U(one, 6u), U(one, (uint)(time * 30f)), glow * burst, 0f, 0f);
        }
        glow *= 1f - 0.85f * burst;
        var count = Math.Clamp((int)(MathF.Tau * s.Front / 74f), 6, 24);
        (Vector2 Foot, float Height, bool Open) Knot(int index)
        {
            var one = StableHash.Of(seed, (uint)(index % count), 1u);
            var angle = turn + (index % count + 0.55f * Signed(one, 1u)) / count * MathF.Tau;
            var radius = s.Front - 5f + 6f * Signed(one, 2u);
            return (s.Center + NovaWave.Offset(radius, angle), 4f + 17f * U(one, 3u), radius < s.ReachAt(angle));
        }
        for (var k = 0; k < count; k++)
        {
            var one = StableHash.Of(seed, (uint)k, 2u);
            if (U(one, 1u) < 0.30f) continue;
            var (a, b) = (Knot(k), Knot(k + 1));
            if (!a.Open || !b.Open) continue;
            mesh.Bolt(a.Foot - new Vector2(0f, a.Height), a.Foot.Y, b.Foot - new Vector2(0f, b.Height), b.Foot.Y, Crest, U(one, 2u), U(one, (uint)(time * 30f)), glow * (0.45f + 0.55f * U(one, 3u)), 0f, 0f);
        }
        for (var k = 0u; k < 5u; k++)   // 뒤로 처져 바닥에 끌리는 가는 전류
        {
            var one = StableHash.Of(seed, k, 3u);
            var angle = MathF.Tau * U(one, 1u);
            var back = angle + 0.9f * Signed(one, 2u) * MathF.Min(1f, 60f / s.Front);
            var tail = s.Front - 30f - 60f * U(one, 3u);
            if (tail < 8f || s.Front > s.ReachAt(angle)) continue;
            var (from, to) = (s.Center + NovaWave.Offset(s.Front - 6f, angle), s.Center + NovaWave.Offset(tail, back));
            mesh.Bolt(from - new Vector2(0f, 9f), from.Y, to, to.Y, Stray, U(one, 4u), U(one, (uint)(time * 30f)), 0.8f * glow, 0f, 0f);
        }
    }

    /// <summary>앞선이 지나며 튀어 오른 돌조각. 저마다 정해진 자리에서 앞선이 닿는 순간 튄다.</summary>
    private static void Debris(StormOrbs mesh, Surge s, float since, float energy)
    {
        var count = (uint)(s.Range * 0.36f);
        for (var k = 0u; k < count; k++)
        {
            var one = StableHash.Of(s.Seed, k, 0x57u);
            var angle = MathF.Tau * U(one, 1u);
            var home = 14f + (s.Range - 14f) * MathF.Sqrt(U(one, 3u));
            var age = (s.Front - home) / s.Speed + since;
            if (age <= 0f || home > s.ReachAt(angle) - 6f) continue;
            var up = 70f + 110f * U(one, 4u);
            var land = 2f * up / Gravity;
            var alpha = 1f - Math.Clamp((age - land - 0.05f) / 0.22f, 0f, 1f);
            if (alpha <= 0f) continue;
            var foot = s.Center + NovaWave.Offset(home + (50f + 110f * U(one, 5u)) * MathF.Min(age, land), angle);
            var height = MathF.Max(0f, up * age - Gravity * age * age);
            var gap = NovaWave.Offset(MathF.Max(4f, s.Front - home), angle);
            mesh.Stone(foot - new Vector2(0f, height), foot.Y, 1.0f + 2.8f * U(one, 6u) * U(one, 7u) + 0.7f * U(one, 8u), one, age * 2.4f, new Vector3(-gap.X, 6f - gap.Y - height, -gap.Y * 1.7f), 1.5f * energy, 26f, alpha);
        }
    }

    /// <summary>셰이더가 없을 때의 대체 그림: 바닥에 붙은 푸른 방전 고리.</summary>
    public static void BuildRing(LightningCastRibbon ribbon, Texture2D? material, WorldFrame frame, float interpolation,
                             Action<Vector2, Vector2, float>? fallback = null)
    {
        Span<Vector2> ring = stackalloc Vector2[Segments + 1];
        Span<Vector2> run = stackalloc Vector2[Segments + 1];
        Span<float> widths = stackalloc float[Segments];
        Span<bool> visible = stackalloc bool[Segments + 1];
        foreach (var p in frame.World.Projectiles.Items)
        {
            if (p.Removed || !IsTarget(p)) continue;
            var radius = NovaWave.Radius(p, interpolation);
            var energy = Energy(p, radius);
            if (radius < 2f || energy < 0.01f) continue;
            var phase = (uint)Math.Max(0f, MathF.Floor((p.Age - World.Dt + interpolation * World.Dt) * 28f));
            for (var layer = 0; layer < 2; layer++)
            {
                var r = radius - layer * 8f;
                if (r < 2f) continue;
                var seed = StableHash.Of((uint)p.Id.Slot, (uint)p.Id.Gen, phase, (uint)layer);
                for (var i = 0; i <= Segments; i++)
                {
                    var index = (uint)(i % Segments);
                    var angle = i * MathF.Tau / Segments;
                    var jitter = StableHash.ToSigned(StableHash.Of(seed, index)) * Math.Min(3.5f, r * 0.06f);
                    ring[i] = p.Pos + NovaWave.Offset(r + jitter, angle);
                    visible[i] = Visible(frame.World, p, ring[i]);
                }
                ring[Segments] = ring[0]; visible[Segments] = visible[0];
                var count = 0;
                for (var i = 0; i < Segments; i++)
                {
                    var midpoint = Vector2.Lerp(ring[i], ring[i + 1], 0.5f);
                    if (visible[i] && visible[i + 1] && Visible(frame.World, p, midpoint))
                    {
                        if (count == 0) run[count++] = ring[i] - new Vector2(0f, Lift);
                        widths[count - 1] = 0.8f + 0.6f * StableHash.ToUnit(StableHash.Of(seed, 100u + (uint)i));
                        run[count++] = ring[i + 1] - new Vector2(0f, Lift);
                    }
                    else
                    {
                        Emit(ribbon, material, run[..count], widths, energy * (layer == 0 ? 1f : 0.45f), seed, fallback);
                        count = 0;
                    }
                }
                Emit(ribbon, material, run[..count], widths, energy * (layer == 0 ? 1f : 0.45f), seed, fallback);
            }
        }
    }

    private static void Emit(LightningCastRibbon ribbon, Texture2D? material, ReadOnlySpan<Vector2> points,
                             ReadOnlySpan<float> widths, float alpha, uint seed, Action<Vector2, Vector2, float>? fallback)
    {
        if (points.Length < 2) return;
        if (material is null)
        {
            for (var i = 1; i < points.Length; i++) fallback?.Invoke(points[i - 1], points[i], alpha);
            return;
        }
        var span = widths[..(points.Length - 1)];
        ribbon.Add(points, span, material, alpha * 0.48f, seed, 1f, groundPlane: true, depthLift: Lift,
            tint: new Color(45, 105, 255), widthScale: 2.6f, fadeEnds: false);
        ribbon.Add(points, span, material, alpha, seed, 1f, groundPlane: true, depthLift: Lift,
            tint: new Color(135, 200, 255), widthScale: 1.35f, fadeEnds: false);
        ribbon.Add(points, span, material, alpha * 0.48f, seed, 1f, groundPlane: true, depthLift: Lift,
            tint: new Color(225, 240, 255), widthScale: 0.7f, fadeEnds: false);
    }
}
