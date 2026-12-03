using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>짧은 푸른 방전이 실제 굽은 경로를 따라 지면을 기어간다. 긴 광선이나 둥근 탄으로 그리지 않는다.</summary>
public sealed class ChargedBoltArt
{
    private const float TrailTime = 0.12f, Lift = 2f;
    private readonly Dictionary<EntityId, Tail> _tails = new();
    private readonly List<EntityId> _expired = new();
    private readonly record struct Sample(float Time, Vector2 Position);
    private sealed class Tail
    {
        public readonly List<Sample> Samples = new(16);
        public float Updated;
        public uint Seed;
    }

    public void Clear() => _tails.Clear();

    public void Add(in ProjectileTrace trace)
    {
        if (!_tails.TryGetValue(trace.Id, out var tail))
        {
            if (_tails.Count >= 400) return;
            tail = new Tail { Seed = StableHash.Of((uint)trace.Id.Slot, (uint)trace.Id.Gen, (uint)trace.Tick) };
            // 주인공이 쏜 것이면 첫 점을 손으로(2026-12-03 사용자 "인페르노 빼고 손으로") — 손에서 튀어 바닥으로 떨어져 기어감. 꼬리가 짧아(TrailTime) 금방 바닥 줄기만 남는다
            var start = StaffLaunch.HandFrom(trace.From, trace.To - trace.From) is { } hand ? trace.From + hand + new Vector2(0f, Lift) : trace.From;
            tail.Samples.Add(new Sample((trace.Tick - 1) * World.Dt, start));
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
                var duration = Math.Max(World.Dt * 0.5f, b.Time - a.Time);
                if (count == 0)
                    points[count++] = Vector2.Lerp(a.Position, b.Position, Math.Clamp((startTime - a.Time) / duration, 0f, 1f));
                points[count++] = Vector2.Lerp(a.Position, b.Position, Math.Clamp((time - a.Time) / duration, 0f, 1f));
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
                points[i].Y -= Lift;
                if (i > 0 && i + 1 < count)
                    points[i] += normal * StableHash.ToSigned(StableHash.Of(seed, (uint)i)) * 2.4f;
                // 머리처럼 굵어지는 끝과 날개처럼 되감기는 분기 없이, 가는 전류만 불규칙하게 꺾인다.
                if (i + 1 < count) widths[i] = 0.45f + 0.2f * StableHash.ToUnit(StableHash.Of(seed, 80u + (uint)i));
            }
            ribbon.Add(points[..count], widths[..(count - 1)], material, alpha * 0.45f, seed, 1f,
                groundPlane: true, depthLift: Lift, tint: new Color(65, 135, 255), widthScale: 1.4f);
            ribbon.Add(points[..count], widths[..(count - 1)], material, alpha, seed, 1f,
                groundPlane: true, depthLift: Lift, tint: new Color(135, 205, 255), widthScale: 0.85f);
            ribbon.Add(points[..count], widths[..(count - 1)], material, alpha * 0.4f, seed, 1f,
                groundPlane: true, depthLift: Lift, tint: new Color(225, 245, 255), widthScale: 0.5f);
        }
    }
}
