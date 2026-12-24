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

    /// <summary>전류와 같은 박자로 떨리고, 손에서 땅으로 내려오는 동안 높이를 따라간다.</summary>
    public PointLight AdjustLight(EntityId id, PointLight light, float age, float time)
    {
        if (_tails.TryGetValue(id, out var tail)) light = light with { Intensity = light.Intensity * Flicker(tail.Seed, time, out _) };
        if (age >= DescentTime) return light;
        var offset = Offset(tail?.Hand ?? _hand, age, light.Height);
        return light with { Pos = light.Pos + new Vector2(offset.X, 0f), Height = -offset.Y };
    }

    /// <summary><paramref name="hand"/> = 떠난 높이가 지팡이가 아닐 때(라이트닝 실드가 받아친 볼트 — <see cref="GuardArt.BoltLift"/>).</summary>
    public void Add(in ProjectileTrace trace, Vector2? hand = null)
    {
        if (!_tails.TryGetValue(trace.Id, out var tail))
        {
            if (_tails.Count >= 400) return;
            tail = new Tail
            {
                Seed = StableHash.Of((uint)trace.Id.Slot, (uint)trace.Id.Gen, (uint)trace.Tick),
                Born = (trace.Tick - 1) * World.Dt,
                Hand = hand ?? _hand,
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

    /// <summary>박자마다 달라지는 세기 0.75..1 — 전류와 그 빛이 같이 떤다.</summary>
    private static float Flicker(uint tailSeed, float time, out uint seed)
    {
        seed = StableHash.Of(tailSeed, (uint)Math.Max(0f, MathF.Floor(time * 28f)));
        return 0.75f + 0.25f * StableHash.ToUnit(seed);
    }

    /// <summary><paramref name="arcs"/> 가 있으면 같은 길에 흰 심과 바닥으로 번지는 빛을 얹는다(없으면 재질을 넓게 겹친 후광).</summary>
    public void Build(LightningCastRibbon ribbon, Texture2D material, float time, LightningArcs? arcs = null)
    {
        Span<Vector2> points = stackalloc Vector2[17];
        Span<float> lifts = stackalloc float[17];
        Span<float> widths = stackalloc float[16];
        Span<Vector2> soft = stackalloc Vector2[3];
        Span<float> softLifts = stackalloc float[3];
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
            var alpha = Flicker(tail.Seed, time, out var seed) * Math.Clamp(1f - Math.Max(0f, time - tail.Updated) / TrailTime, 0f, 1f);
            for (var i = 0; i < count; i++)
            {
                if (i > 0 && i + 1 < count)
                    points[i] += normal * StableHash.ToSigned(StableHash.Of(seed, (uint)i)) * 2.4f;
                // 머리처럼 굵어지는 끝과 날개처럼 되감기는 분기 없이, 가는 전류만 불규칙하게 꺾인다.
                if (i + 1 < count) widths[i] = 0.45f + 0.2f * StableHash.ToUnit(StableHash.Of(seed, 80u + (uint)i));
            }
            if (arcs is not null)
            {
                // 번짐은 잔꺾임을 건너뛴 세 점으로 — 촘촘한 꺾임마다 넓은 띠가 겹치면 네모난 얼룩이 된다
                var mid = count / 2;
                (soft[0], soft[1], soft[2]) = (points[0], points[mid], points[count - 1]);
                (softLifts[0], softLifts[1], softLifts[2]) = (lifts[0], lifts[mid], lifts[count - 1]);
                if (count > 2) arcs.Trace(soft, [1f, 1f], Lift, softLifts, new Color(44, 116, 255), 0f, 16f, alpha * 0.75f);
                arcs.Trace(points[..count], widths[..(count - 1)], Lift, lifts[..count], new Color(110, 170, 255), 0.85f, 0f, alpha * 0.9f);
            }
            else
                ribbon.Add(points[..count], widths[..(count - 1)], material, alpha * 0.45f, seed, 1f,
                    groundPlane: true, pointLifts: lifts[..count], tint: new Color(65, 135, 255), widthScale: 1.4f);
            ribbon.Add(points[..count], widths[..(count - 1)], material, alpha, seed, 1f,
                groundPlane: true, pointLifts: lifts[..count], tint: new Color(135, 205, 255), widthScale: 0.85f);
            ribbon.Add(points[..count], widths[..(count - 1)], material, alpha * 0.4f, seed, 1f,
                groundPlane: true, pointLifts: lifts[..count], tint: new Color(225, 245, 255), widthScale: 0.5f);
        }
    }
}
