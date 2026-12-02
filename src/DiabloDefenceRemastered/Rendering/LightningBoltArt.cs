using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>이동하는 번개 머리까지 이어지는 방전. 실제 충돌·튕김 경로만 사용하며 전투 난수를 읽지 않는다.</summary>
public sealed class LightningBoltArt
{
    private const float Lift = 24f, FadeTime = 0.22f;
    private readonly Dictionary<EntityId, Path> _paths = new();
    private readonly List<EntityId> _expired = new();

    private sealed class Path
    {
        public readonly List<Leg> Legs = new(10);
        public Leg? Current;
        public float Updated;
        public bool Chain;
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
            ReadOnlySpan<Vector2> hands = [new(-9,-29), new(-12,-30), new(-8,-31), new(-11,-32),
                new(9,-30), new(11,-32), new(8,-31), new(12,-30)];
            path = new Path
            {
                Chain = trace.Def.Id == "pj_chain_lightning",
                Seed = StableHash.Of((uint)trace.Id.Slot, (uint)trace.Id.Gen, (uint)trace.Tick),
                // 지팡이 끝 좌표가 있는 주인공 그림이면 거기서(2026-12-03 지팡이 주인공 — 쏜 순간의 발사 프레임), 없으면 예전 손 자리 표
                Muzzle = StaffLaunch.TipFrom(trace.From) ?? hands[FacingMath.ToColumn(trace.To - trace.From, 8)],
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
            if (time - path.Updated > FadeTime + World.Dt * 2f) _expired.Add(id);
        foreach (var id in _expired) _paths.Remove(id);
    }

    private static float Alpha(Path path, Leg leg, float time) =>
        Math.Clamp(1f - Math.Max(0f, time - Math.Min(leg.Closed, path.Updated + World.Dt * 2f)) / FadeTime, 0f, 1f);

    public void AddLights(WorldFrame frame, float time)
    {
        foreach (var path in _paths.Values)
            foreach (var leg in path.Legs)
            {
                var alpha = Alpha(path, leg, time);
                if (alpha <= 0f) continue;
                frame.ShortLights.Add(new PointLight(leg.Points[leg.Points.Count / 2], 100f,
                    new Rgb(130, 180, 255), alpha * (path.Chain ? 0.35f : 0.28f), Lift * 2f));
            }
    }

    public static void BuildImpact(LightningCastRibbon ribbon, Texture2D texture, in FxEvent effect, float age)
    {
        if (age < 0f || age >= 0.16f) return;
        var alpha = 1f - age / 0.16f;
        var seed = StableHash.Of((uint)effect.Tick, (uint)MathF.Floor(age * 30f), 0xB017u);
        var center = effect.Pos - new Vector2(0f, Lift);
        Span<Vector2> points = stackalloc Vector2[4];
        ReadOnlySpan<float> widths = [0.8f, 0.55f, 0.25f];
        for (var ray = 0; ray < 5; ray++)
        {
            var angle = ray * MathF.Tau / 5f + StableHash.ToSigned(StableHash.Of(seed, (uint)ray)) * 0.3f;
            var direction = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            var normal = new Vector2(-direction.Y, direction.X);
            var reach = 10f + 8f * StableHash.ToUnit(StableHash.Of(seed, 10u + (uint)ray));
            for (var i = 0; i < 4; i++)
                points[i] = center + direction * (2f + reach * i / 3f)
                    + normal * (i is 1 or 2 ? StableHash.ToSigned(StableHash.Of(seed, (uint)(ray * 4 + i))) * 3f : 0f);
            ribbon.Add(points, widths, texture, alpha * 0.8f, seed, 1f, groundPlane: true, depthLift: Lift, tint: new Color(220, 240, 255));
        }
    }

    public void Build(LightningCastRibbon ribbon, Texture2D texture, float time)
    {
        var phase = (uint)Math.Max(0f, MathF.Floor(time * 26f));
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
                var seed = StableHash.Of(path.Seed, (uint)legIndex, phase);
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
                var pulse = 0.82f + 0.18f * StableHash.ToUnit(StableHash.Of(seed, 99u));
                if (!path.Chain)
                {
                    // 넓고 약한 푸른 후광과 밝은 흰 심을 겹쳐 가시보다 빛나는 방전으로 읽히게 한다.
                    ribbon.Add(points[..(count + 1)], widths[..count], texture, alpha * pulse * 0.32f, seed, 1f,
                        groundPlane: true, depthLift: Lift, tint: new Color(85, 155, 255), widthScale: 2.6f);
                    ribbon.Add(points[..(count + 1)], widths[..count], texture, alpha * pulse * 0.65f, seed, 1f,
                        groundPlane: true, depthLift: Lift, tint: Color.White, widthScale: 1.15f);
                }
                ribbon.Add(points[..(count + 1)], widths[..count], texture, alpha * pulse, seed, 1f, groundPlane: true, depthLift: Lift,
                    tint: path.Chain ? new Color(225, 240, 255) : Color.White);
                // 체인은 주 줄기를 가리지 않도록 긴 구간에만 약한 잔가지를 남긴다.
                for (var b = 0; b < count / (path.Chain ? 18 : 12); b++)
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
                    ribbon.Add(branch, branchWidths, texture, alpha * (path.Chain ? 0.3f : 0.55f), branchSeed, 1f, groundPlane: true, depthLift: Lift, tint: new Color(185, 220, 255));
                }
            }
    }

    private static Vector2 Point(Leg leg, int index) => leg.Points[index] + (index == 0 ? leg.Offset : new Vector2(0f, -Lift));
}
