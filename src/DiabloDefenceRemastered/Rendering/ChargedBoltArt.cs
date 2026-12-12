using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>짧은 푸른 방전이 실제 굽은 경로를 따라 지면을 기어간다. 긴 광선이나 둥근 탄으로 그리지 않는다.</summary>
public sealed class ChargedBoltArt
{
    private const float TrailTime = 0.12f, Lift = 2f, DescentTime = 0.16f;
    private Vector2 _hand;
    private readonly Dictionary<EntityId, Tail> _tails = new();
    private readonly List<EntityId> _expired = new();
    private readonly record struct Sample(float Time, Vector2 Position);
    private sealed class Tail
    {
        public readonly List<Sample> Samples = new(16);
        public Vector2 Hand;
        public float Born;
        public float Updated;
        public uint Seed;
    }

    public void Clear()
    {
        _tails.Clear();
        _hand = default;
    }

    // 기존 맨손 자세보다 지팡이를 쥔 손이 높다. 모으는 전류와 발사 지점에 같은 보정을 쓴다.
    public static Vector2 Hand(Vector2 facing) => StaffLaunch.Hand(facing) - new Vector2(0f, 9f);

    // 탄마다 첫 이동 방향이 다르므로 발사 순간의 손을 한 번만 정한다. 첫 이동 기록은 다음 틱에 온다.
    public void Launch(Vector2 facing) => _hand = Hand(facing);

    private static Vector2 Offset(Vector2 hand, float age, float lift) =>
        Vector2.Lerp(hand, new Vector2(0f, -lift), Math.Clamp(age / DescentTime, 0f, 1f));

    // 각 점이 지나간 시각의 높이를 쓴다. 머리가 땅에 닿아도 손 쪽 잔상은 공중에 남는다.
    private static Vector2 Project(Tail tail, Sample a, Sample b, float time, out float lift)
    {
        var offset = Offset(tail.Hand, time - tail.Born, Lift);
        lift = -offset.Y;
        return Vector2.Lerp(a.Position, b.Position, (time - a.Time) / Math.Max(World.Dt * 0.5f, b.Time - a.Time)) + offset;
    }

    public PointLight AdjustLight(EntityId id, PointLight light, float age)
    {
        if (age >= DescentTime) return light;
        var offset = Offset(_tails.TryGetValue(id, out var tail) ? tail.Hand : _hand, age, light.Height);
        return light with { Pos = light.Pos + new Vector2(offset.X, 0f), Height = -offset.Y };
    }

    public void Add(in ProjectileTrace trace)
    {
        if (!_tails.TryGetValue(trace.Id, out var tail))
        {
            if (_tails.Count >= 400) return;
            tail = new Tail
            {
                Seed = StableHash.Of((uint)trace.Id.Slot, (uint)trace.Id.Gen, (uint)trace.Tick),
                Born = (trace.Tick - 1) * World.Dt,
                Hand = _hand,
            };
            tail.Samples.Add(new Sample(tail.Born, trace.From));
            _tails.Add(trace.Id, tail);
        }
        tail.Updated = trace.Tick * World.Dt;
        tail.Samples.Add(new Sample(tail.Updated, trace.To));
        if (tail.Samples.Count > 16) tail.Samples.RemoveAt(0);
    }

    public void Expire(float time)
    {
        _expired.Clear();
        foreach (var (id, tail) in _tails)
            if (time - tail.Updated > TrailTime + World.Dt) _expired.Add(id);
        foreach (var id in _expired) _tails.Remove(id);
    }

    public void Build(LightningCastRibbon ribbon, Texture2D material, float time)
    {
        Span<Vector2> points = stackalloc Vector2[17];
        Span<float> lifts = stackalloc float[17];
        Span<float> widths = stackalloc float[16];
        foreach (var tail in _tails.Values)
        {
            var count = 0;
            var startTime = time - TrailTime;
            for (var i = 1; i < tail.Samples.Count; i++)
            {
                var a = tail.Samples[i - 1];
                var b = tail.Samples[i];
                if (b.Time < startTime || a.Time > time) continue;
                if (count == 0)
                {
                    points[count] = Project(tail, a, b, Math.Max(startTime, a.Time), out lifts[count]);
                    count++;
                }
                points[count] = Project(tail, a, b, Math.Min(time, b.Time), out lifts[count]);
                count++;
            }
            if (count < 2) continue;
            var delta = points[count - 1] - points[0];
            if (delta.LengthSquared() < 0.01f) continue;
            var normal = Vector2.Normalize(new Vector2(-delta.Y, delta.X));
            var seed = StableHash.Of(tail.Seed, (uint)Math.Max(0f, MathF.Floor(time * 28f)));
            var alpha = Math.Clamp(1f - Math.Max(0f, time - tail.Updated) / TrailTime, 0f, 1f)
                * (0.75f + 0.25f * StableHash.ToUnit(seed));
            for (var i = 0; i < count; i++)
            {
                if (i > 0 && i + 1 < count)
                    points[i] += normal * StableHash.ToSigned(StableHash.Of(seed, (uint)i)) * 2.4f;
                // 머리처럼 굵어지는 끝과 날개처럼 되감기는 분기 없이, 가는 전류만 불규칙하게 꺾인다.
                if (i + 1 < count) widths[i] = 0.45f + 0.2f * StableHash.ToUnit(StableHash.Of(seed, 80u + (uint)i));
            }
            ribbon.Add(points[..count], widths[..(count - 1)], material, alpha * 0.45f, seed, 1f,
                groundPlane: true, pointLifts: lifts[..count], tint: new Color(65, 135, 255), widthScale: 1.4f);
            ribbon.Add(points[..count], widths[..(count - 1)], material, alpha, seed, 1f,
                groundPlane: true, pointLifts: lifts[..count], tint: new Color(135, 205, 255), widthScale: 0.85f);
            ribbon.Add(points[..count], widths[..(count - 1)], material, alpha * 0.4f, seed, 1f,
                groundPlane: true, pointLifts: lifts[..count], tint: new Color(225, 245, 255), widthScale: 0.5f);
        }
    }
}
