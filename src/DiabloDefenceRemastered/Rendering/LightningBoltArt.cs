using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>이동하는 번개 머리까지 이어지는 방전. 실제 충돌·튕김 경로만 사용하며 전투 난수를 읽지 않는다.</summary>
public sealed class LightningBoltArt
{
    private const float Lift = 24f;
    public static readonly Rgb ChainLight = new(165, 112, 255), BoltLight = new(112, 168, 255);
    private static readonly Color ChainHalo = new(185, 82, 255), BoltHalo = new(77, 157, 255);
    /// <summary>모양 위에 얹는 번짐·심의 색(<see cref="LightningArcs.Trace"/>).</summary>
    private static readonly Color ChainGlow = new(140, 70, 255), ChainCore = new(180, 135, 255), BoltGlow = new(48, 122, 255);
    private static float Growth(int level) => Math.Clamp((level - 1) / 7f, 0f, 1f);
    private readonly Dictionary<EntityId, Path> _paths = new();
    private readonly List<EntityId> _expired = new();

    private sealed class Path
    {
        public readonly List<Leg> Legs = new(10);
        public Leg? Current;
        public float Updated;
        public bool Chain;
        public float Power;
        public float FadeTime => (Chain ? 0.18f : 0.22f) + 0.10f * Power;
        public uint Seed;
        public Vector2 Muzzle;
    }

    private sealed class Leg(Vector2 from, Vector2 offset)
    {
        public readonly Vector2 From = from, Offset = offset;
        public readonly List<Vector2> Points = [from];
        public Vector2 To = from;
        public float Closed = float.PositiveInfinity;
    }

    public void Clear() => _paths.Clear();

    public void Add(in ProjectileTrace trace)
    {
        if (!_paths.TryGetValue(trace.Id, out var path))
        {
            if (_paths.Count >= 400) return;
            path = new Path
            {
                Chain = trace.Def.Id == "pj_chain_lightning",
                Power = Growth(trace.Level),
                Seed = StableHash.Of((uint)trace.Id.Slot, (uint)trace.Id.Gen, (uint)trace.Tick),
                // 손에서(2026-12-03 사용자 "인페르노 빼고 손으로" — 지팡이 끝은 그만둠). 주인공 발에서 나간 경로가 아니어도 같은 손 자리 표
                Muzzle = StaffLaunch.HandFrom(trace.From, trace.To - trace.From) ?? StaffLaunch.Hand(trace.To - trace.From),
            };
            _paths.Add(trace.Id, path);
        }
        path.Updated = trace.Tick * World.Dt;
        if (path.Current is null)
        {
            path.Current = new Leg(trace.From, path.Legs.Count == 0 ? path.Muzzle : new Vector2(0f, -Lift));
            path.Legs.Add(path.Current);
        }
        path.Current.To = trace.To;
        path.Current.Points.Add(trace.To);
        if (trace.Turn || trace.End)
        {
            path.Current.Closed = path.Updated;
            path.Current = null;
        }
    }

    public void Expire(float time)
    {
        _expired.Clear();
        foreach (var (id, path) in _paths)
            if (time - path.Updated > path.FadeTime + World.Dt * 2f) _expired.Add(id);
        foreach (var id in _expired) _paths.Remove(id);
    }

    private static float Alpha(Path path, Leg leg, float time) =>
        Math.Clamp(1f - Math.Max(0f, time - Math.Min(leg.Closed, path.Updated + World.Dt * 2f)) / path.FadeTime, 0f, 1f);

    /// <summary>길을 따라 이 간격(px)마다 빛 하나. 가운데 하나만 두면 긴 번개의 양 끝 바닥이 어두웠다.</summary>
    private const float LightSpacing = 92f;

    public void AddLights(WorldFrame frame, float time)
    {
        foreach (var path in _paths.Values)
            for (var legIndex = 0; legIndex < path.Legs.Count; legIndex++)
            {
                var leg = path.Legs[legIndex];
                var alpha = Alpha(path, leg, time);
                if (alpha <= 0f) continue;
                var length = 0f;
                for (var k = 1; k < leg.Points.Count; k++) length += Vector2.Distance(leg.Points[k - 1], leg.Points[k]);
                if (length < 2f) continue;
                // 줄기와 같은 박자로 떨리고, 줄기보다 먼저 꺼진다
                var power = MathF.Pow(alpha, 1.5f) * Pulse(LegSeed(path, legIndex, leg, time)) * (path.Chain ? 0.46f : 0.40f);
                var count = Math.Clamp((int)MathF.Round(length / LightSpacing), 1, 7);
                var next = 0;
                var passed = 0f;
                for (var k = 1; k < leg.Points.Count && next < count; k++)
                {
                    var step = Vector2.Distance(leg.Points[k - 1], leg.Points[k]);
                    for (var at = length * (next + 0.5f) / count; next < count && passed + step >= at; at = length * (++next + 0.5f) / count)
                        frame.ShortLights.Add(new PointLight(Vector2.Lerp(leg.Points[k - 1], leg.Points[k], (at - passed) / MathF.Max(step, 1e-3f)),
                            98f + 24f * path.Power, path.Chain ? ChainLight : BoltLight, power, Lift * 1.6f));
                    passed += step;
                }
            }
    }

    /// <summary>한 구간의 이번 모양 씨앗. 닫힌 구간은 마지막 모양을 유지해 연쇄 순서를 읽을 수 있게 한다.</summary>
    private static uint LegSeed(Path path, int legIndex, Leg leg, float time) =>
        StableHash.Of(path.Seed, (uint)legIndex, time >= leg.Closed ? (uint)(leg.Closed * 26f) : (uint)Math.Max(0f, MathF.Floor(time * 26f)));

    private static float Pulse(uint seed) => 0.82f + 0.18f * StableHash.ToUnit(StableHash.Of(seed, 99u));

    public static void BuildImpact(LightningCastRibbon ribbon, Texture2D texture, in FxEvent effect, float age)
    {
        if (age < 0f || age >= 0.16f) return;
        var alpha = 1f - age / 0.16f;
        var chain = effect.ProjectileId == "pj_chain_lightning";
        var piercing = effect.ProjectileId == "pj_lightning";
        var power = chain || piercing ? Growth(effect.Level) : 0f;
        var seed = StableHash.Of((uint)effect.Tick, (uint)(int)effect.Pos.X, (uint)(int)effect.Pos.Y);
        var phase = StableHash.Of(seed, (uint)MathF.Floor(age * 30f));
        if (!chain && !piercing) seed = phase = StableHash.Of((uint)effect.Tick, (uint)MathF.Floor(age * 30f), 0xB017u);
        var center = effect.Pos - new Vector2(0f, Lift);
        Span<Vector2> points = stackalloc Vector2[4];
        ReadOnlySpan<float> widths = [0.8f, 0.55f, 0.25f];
        var rays = (chain ? 8 : 5) + (int)(4f * power);
        var heading = MathF.Atan2(effect.Dir.Y, effect.Dir.X);
        for (var ray = 0; ray < rays; ray++)
        {
            // 관통은 진행 방향 양옆으로 튀고 연쇄는 새 대상에 닿을 때마다 사방으로 터진다.
            var spread = StableHash.ToSigned(StableHash.Of(seed, (uint)ray));
            var angle = piercing ? heading + (ray % 2 == 0 ? 1.25f : -1.25f) + spread * 0.8f
                                 : ray * MathF.Tau / rays + spread * 0.3f;
            var direction = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            var normal = new Vector2(-direction.Y, direction.X);
            var reach = 10f + 8f * StableHash.ToUnit(StableHash.Of(seed, 10u + (uint)ray));
            if (chain || piercing) reach *= (chain ? 1.45f : 1.1f) + power * 0.45f;
            for (var i = 0; i < 4; i++)
                points[i] = center + direction * (2f + reach * i / 3f)
                    + normal * (i is 1 or 2 ? StableHash.ToSigned(StableHash.Of(phase, (uint)(ray * 4 + i))) * 3f : 0f);
            ribbon.Add(points, widths, texture, alpha * (chain ? 1f : 0.8f), phase, 1f, groundPlane: true, depthLift: Lift,
                       tint: chain ? new Color(232, 150, 255) : new Color(220, 240, 255), widthScale: 1f + 0.38f * power);
            if ((!chain && !piercing) || ray % 2 != 0) continue;
            // 불티은 방전이 사라지는 동안 같은 방향으로 빠져나간다.
            points[0] = center + direction * reach * (0.45f + (1f - alpha) * 1.25f);
            points[1] = points[0] + direction * (3f + 5f * alpha);
            ribbon.Add(points[..2], widths[..1], texture, alpha, seed, 1f, groundPlane: true, depthLift: Lift,
                       tint: chain ? ChainHalo : BoltHalo, widthScale: 0.65f, fadeEnds: false);
        }
    }

    /// <summary>
    /// 줄기의 모양은 재질 띠가 정한다. <paramref name="arcs"/> 가 있으면 같은 길에 흰 심과 부드러운 번짐을 얹고(2026-12-24 사용자 "기존 모양은 괜찮음, 광원이나 그래픽만 조금"),
    /// 없으면 재질을 넓게 겹쳐 후광을 흉내 낸다.
    /// </summary>
    public void Build(LightningCastRibbon ribbon, Texture2D texture, float time, LightningArcs? arcs = null)
    {
        Span<Vector2> points = stackalloc Vector2[65];
        Span<float> widths = stackalloc float[64];
        Span<Vector2> branch = stackalloc Vector2[4];
        Span<float> branchWidths = stackalloc float[3];
        foreach (var path in _paths.Values)
            for (var legIndex = 0; legIndex < path.Legs.Count; legIndex++)
            {
                var leg = path.Legs[legIndex];
                var alpha = Alpha(path, leg, time);
                if (alpha <= 0f) continue;
                var from = leg.From + leg.Offset;
                var to = leg.To - new Vector2(0f, Lift);
                var delta = to - from;
                var length = 0f;
                for (var k = 1; k < leg.Points.Count; k++)
                    length += Vector2.Distance(Point(leg, k - 1), Point(leg, k));
                if (length < 2f) continue;
                var direction = delta / MathF.Max(delta.Length(), 1e-4f);
                var normal = new Vector2(-direction.Y, direction.X);
                var seed = LegSeed(path, legIndex, leg, time);
                var count = Math.Clamp((int)MathF.Ceiling(length / 12f), 3, 64);
                // 두 번개 모두 주 줄기가 크게 꺾인다. 시작·명중·연쇄 지점은 고정한다.
                var amplitude = Math.Min(18f, length * (path.Chain ? 0.14f : 0.1f));
                var coarseStep = path.Chain ? 3 : 5;
                var segment = 1;
                var traversed = 0f;
                var segmentFrom = Point(leg, 0);
                var segmentTo = Point(leg, 1);
                var segmentLength = Vector2.Distance(segmentFrom, segmentTo);
                for (var i = 0; i <= count; i++)
                {
                    var t = i / (float)count;
                    var coarse0 = StableHash.ToSigned(StableHash.Of(seed, 400u + (uint)(i / coarseStep)));
                    var coarse1 = StableHash.ToSigned(StableHash.Of(seed, 401u + (uint)(i / coarseStep)));
                    var coarse = coarse0 + (coarse1 - coarse0) * (i % coarseStep / (float)coarseStep);
                    var fine = StableHash.ToSigned(StableHash.Of(seed, (uint)i));
                    var offset = i == 0 || i == count ? 0f : (coarse * 1.3f + fine * 0.24f) * amplitude;
                    if (i > 0 && i < count) t += StableHash.ToSigned(StableHash.Of(seed, 500u + (uint)i)) * 0.25f / count;
                    var distance = length * t;
                    // 실제로 지나간 꺾인 경로 위를 거리로 보간해 명중 궤적과 그림을 맞춘다.
                    while (segment < leg.Points.Count - 1 && traversed + segmentLength < distance)
                    {
                        traversed += segmentLength;
                        segmentFrom = segmentTo;
                        segmentTo = Point(leg, ++segment);
                        segmentLength = Vector2.Distance(segmentFrom, segmentTo);
                    }
                    var localDirection = (segmentTo - segmentFrom) / MathF.Max(segmentLength, 1e-4f);
                    var localNormal = new Vector2(-localDirection.Y, localDirection.X);
                    points[i] = Vector2.Lerp(segmentFrom, segmentTo, Math.Clamp((distance - traversed) / MathF.Max(segmentLength, 1e-4f), 0f, 1f))
                        + localNormal * offset;
                    if (i < count) widths[i] = (path.Chain ? 1.15f : 1.25f)
                        * (0.85f + 0.2f * StableHash.ToUnit(StableHash.Of(seed, 100u + (uint)i)));
                }
                var pulse = Pulse(seed);
                var width = (path.Chain ? 1.0f : 1.22f) + path.Power * (path.Chain ? 0.4f : 0.65f);
                var glow = path.Chain ? ChainHalo : BoltHalo;
                if (arcs is not null)
                {
                    // 식을 때는 심이 먼저 색으로 가라앉고 번짐이 뒤에 남는다
                    arcs.Trace(points[..(count + 1)], widths[..count], Lift, default, path.Chain ? ChainGlow : BoltGlow, 0f,
                        (path.Chain ? 24f : 27f) + 8f * path.Power, MathF.Sqrt(alpha) * pulse * (path.Chain ? 0.62f : 0.55f));
                    // 라이트닝은 재질의 잔가시 결이 심 노릇을 한다. 체인은 결이 흐려 또렷한 심을 따로 얹는다
                    if (path.Chain)
                        arcs.Trace(points[..(count + 1)], widths[..count], Lift, default, ChainCore, 0.42f + 0.22f * path.Power, 0f, alpha * alpha);
                }
                else
                    ribbon.Add(points[..(count + 1)], widths[..count], texture, alpha * pulse * (path.Chain ? 0.62f : 0.39f), seed, 1f,
                               groundPlane: true, depthLift: Lift, tint: glow, widthScale: width * 2.55f);
                if (!path.Chain)
                {
                    ribbon.Add(points[..(count + 1)], widths[..count], texture, alpha * alpha * pulse * 0.73f, seed, 1f,
                        groundPlane: true, depthLift: Lift, tint: Color.White, widthScale: width * 1.12f);
                }
                else if (leg == path.Current)
                {
                    // 점등 중인 구간의 선두만 희게 빛난다. 튕겼던 지점은 보랏빛 잔광으로 남는다.
                    var start = Math.Max(0, count - 3);
                    ribbon.Add(points[start..(count + 1)], widths[start..count], texture, 0.85f, seed, 1f,
                               groundPlane: true, depthLift: Lift, tint: new Color(210, 225, 255), widthScale: width, fadeEnds: false);
                }
                ribbon.Add(points[..(count + 1)], widths[..count], texture, alpha * pulse, seed, 1f, groundPlane: true, depthLift: Lift,
                    tint: path.Chain ? new Color(253, 154, 255) : Color.Lerp(BoltHalo, Color.White, alpha), widthScale: width);
                // 체인은 주 줄기를 가리지 않도록 긴 구간에만 약한 잔가지를 남긴다.
                var branches = count / ((path.Chain ? 18 : 12) - (int)(path.Power * (path.Chain ? 11f : 5f)));
                for (var b = 0; b < branches; b++)
                {
                    var branchSeed = StableHash.Of(seed, 200u + (uint)b);
                    var at = 1 + (int)(StableHash.ToUnit(branchSeed) * (count - 1));
                    var side = StableHash.ToSigned(StableHash.Of(branchSeed, 1u)) < 0f ? -1f : 1f;
                    var reach = path.Chain ? 6f + StableHash.ToUnit(StableHash.Of(branchSeed, 2u)) * 6f
                        : 18f + StableHash.ToUnit(StableHash.Of(branchSeed, 2u)) * 22f;
                    for (var j = 0; j < 4; j++)
                    {
                        branch[j] = points[at] + (direction * (path.Chain ? 0.5f : 0.45f) + normal * side * (path.Chain ? 1f : 0.9f)) * (reach * j / 3f)
                            + direction * (j == 0 ? 0f : StableHash.ToSigned(StableHash.Of(branchSeed, 3u + (uint)j)) * 3f);
                        if (j < 3) branchWidths[j] = 0.55f - j * 0.15f;
                    }
                    ribbon.Add(branch, branchWidths, texture, alpha * (path.Chain ? 0.48f : 0.6f), branchSeed, 1f, groundPlane: true, depthLift: Lift,
                               tint: path.Chain ? ChainHalo : new Color(185, 220, 255));
                }
            }
    }

    private static Vector2 Point(Leg leg, int index) => leg.Points[index] + (index == 0 ? leg.Offset : new Vector2(0f, -Lift));
}
