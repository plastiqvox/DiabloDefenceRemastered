using DiabloDefenceRemastered.Core.Sim.Projectiles;
using Color = Microsoft.Xna.Framework.Color;
using Glow = DiabloDefenceRemastered.Rendering.BallLightningArt.Glow;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 라이트닝 센트리(2026-12-24 사용자 "시전자 앞에 삼각형으로 동그란 구체를 소환하고 구체에서 일렬로 전기가 세 번", "각 구에서 하나씩").
/// 첫 판은 전류로 그린 동그라미라 가벼워 보였다(사용자 "퀄리티가 안 좋은 듯, 디아4나 POE2에 있음직한 디자인으로"). 그래서 구체를 작은 폭풍으로 바꿨다.
/// <list type="bullet">
/// <item>구체: 먹빛 연기가 감겨 돌고 그 틈으로 흰 심이 샌다. 바닥에서 떠오른 돌조각이 둘레를 돈다. 쏘기 직전에 조여들며 달아오르고 쏘는 순간 돌이 밀려난다.</item>
/// <item>차례: 하나가 쏘고 풀리는 동안 다음 구체가 달아오른다. 쏜 구체와 다음 구체를 전류로 이으면 방전과 한 줄로 보여 어느 구체가 쏘는지 알 수 없다.</item>
/// <item>잇기: 구체끼리, 구체와 바닥 사이에 이따금 짧게 튄다. 늘 이어 두면 도형으로 보인다.</item>
/// <item>방전: 굵은 심에 가는 가닥이 감긴 한 줄. 식으면 구슬처럼 끊기고 옅은 연기가 남는다. 앞으로 뻗는 줄기라 가지를 치지 않는다.</item>
/// <item>끝: 심이 꺼지며 연기가 풀리고 돌은 바닥으로 떨어진다.</item>
/// </list>
/// 그림만 맡는다. 전투 난수를 읽지 않고(<see cref="StableHash"/> 만), <see cref="StormOrbs"/> 로 그린다. 셰이더가 없으면 번짐과 <see cref="LightningArcs"/> 줄기로 대신한다.
/// </summary>
public sealed class LightningSentryArt
{
    public const string OrbId = "pj_sentry_orb", BoltId = "pj_sentry_bolt";

    /// <summary>구체 반지름·바닥에서 뜬 높이(월드 px), 뭉치는 초, 쏘기 전 달아오르는 초, 쏜 뒤 식는 초, 쏘고 풀려 사라지는 초.</summary>
    private const float Radius = 15f, Height = 36f, Gather = 0.30f, Charge = 0.24f, Kick = 0.16f, Scatter = 0.62f;
    /// <summary>방전이 타는 초·연기까지 다 걷히는 초.</summary>
    private const float BoltLife = 0.32f, HazeLife = 0.75f;
    private const int Stones = 9;

    private static readonly Color Pale = new(150, 190, 255);
    private static readonly Rgb Body = new(38, 74, 190), Hot = new(215, 228, 255);
    private static readonly StormOrbs.Beam Main = new(1.6f, 12.5f, 44f), Jump = new(0.36f, 13f, 20f);

    private struct Bolt
    {
        public EntityId Id;
        public Vector2 Root, From, To;
        public int Tick, EndTick;
        public float Range;
        public uint Seed;
    }

    /// <summary>구체 하나의 이번 모습. 시각은 모두 스테이지 초. <c>Last</c> = 쏜 때(아직이면 양의 무한대) — 투사체가 사라진 뒤에도 흩어지는 모습을 이어 그린다.</summary>
    private struct Storm
    {
        public EntityId Id;
        public Vector2 Foot;
        public uint Seed;
        public int Cast;
        public float Age, Heat, Kicked, Last;
        public bool Live;
    }

    private readonly List<Bolt> _bolts = new(18);
    private readonly List<Storm> _storms = new(8);
    private readonly List<Glow> _glows = new(16);

    public IReadOnlyList<Glow> Glows => _glows;

    public static bool IsTarget(Projectile p) => p.Def.Id == OrbId;

    public void Add(in ProjectileTrace trace)
    {
        var bolts = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_bolts);
        foreach (ref var b in bolts)
        {
            if (b.Id != trace.Id || b.EndTick > 0) continue;
            (b.From, b.To, b.Tick) = (trace.From, trace.To, trace.Tick);
            if (trace.End) b.EndTick = trace.Tick;
            return;
        }
        _bolts.Add(new Bolt
        {
            Id = trace.Id, Root = trace.From, From = trace.From, To = trace.To, Tick = trace.Tick, EndTick = trace.End ? trace.Tick : 0, Range = trace.Def.Range ?? 400f,
            Seed = StableHash.Of((uint)trace.Id.Slot, (uint)trace.Id.Gen, (uint)trace.Tick),
        });
    }

    public void Expire(float time) => _bolts.RemoveAll(b => time - b.Tick * World.Dt > HazeLife + 2f * World.Dt);

    public void Clear()
    {
        _bolts.Clear();
        _storms.Clear();
        _glows.Clear();
    }

    private static float Ease(float t) => t * t * (3f - 2f * t);

    private static float U(uint seed, uint salt) => StableHash.ToUnit(StableHash.Of(seed, salt));

    private static Storm Read(Projectile p, float time, float interpolation)
    {
        var late = (1f - interpolation) * World.Dt;
        var emit = p.Def.Emit!;
        var wait = p.EmitTimer + late;
        var charge = p.EmitIndex < emit.Shots ? 1f - Math.Clamp(wait / Charge, 0f, 1f) : 0f;
        var since = p.EmitIndex > 0 ? MathF.Max(0f, emit.Interval - wait) : float.PositiveInfinity;   // 지난 발부터
        var kick = Math.Clamp(1f - since / Kick, 0f, 1f);
        return new Storm
        {
            Id = p.Id, Foot = p.Pos, Seed = StableHash.Of((uint)p.Id.Slot, (uint)p.Id.Gen, (uint)p.SpawnTick), Cast = p.SpawnTick * 16 + p.WeaponSlot, Live = true,
            Age = MathF.Max(0f, p.Age - late), Heat = MathF.Max(charge * charge, kick), Kicked = kick * kick, Last = p.EmitIndex >= emit.Shots ? time - since : float.PositiveInfinity,
        };
    }

    /// <summary>구체의 빛. 모이며 켜지고, 쏘는 순간 확 밝다.</summary>
    public static PointLight Light(Projectile p, CarriedLightDef light, float interpolation)
    {
        var s = Read(p, 0f, interpolation);
        var grow = Ease(Math.Clamp(s.Age / Gather, 0f, 1f));
        var fade = float.IsPositiveInfinity(s.Last) ? 1f : Math.Clamp(1f + s.Last / 0.3f, 0f, 1f);
        var flicker = 0.86f + 0.14f * U(s.Seed, (uint)(s.Age * 28f));
        return new PointLight(s.Foot, light.Radius * (0.75f + 0.45f * s.Heat), light.Color, light.Intensity * grow * fade * flicker * (0.7f + 1.5f * s.Heat), Height);
    }

    /// <summary>방전이 지나는 길의 빛. 잇따른 줄기가 겹치므로 줄기마다 자리를 어긋나게 두 개씩만 놓는다.</summary>
    public void AddLights(WorldFrame frame, float time)
    {
        foreach (var bolt in _bolts)
        {
            var age = bolt.EndTick > 0 ? time - bolt.EndTick * World.Dt : 0f;
            var power = LightningArcs.Flash(MathF.Max(0f, age), BoltLife * 0.8f);
            if (power <= 0f) continue;
            var shift = 0.12f * StableHash.ToSigned(bolt.Seed);
            foreach (var t in (ReadOnlySpan<float>)[0.36f + shift, 0.80f + shift])
                frame.ShortLights.Add(new PointLight(Vector2.Lerp(bolt.Root, bolt.To, t), 128f, LightningBoltArt.BoltLight, 0.34f * power, Height));
        }
    }

    /// <summary>이번 프레임의 구체·방전을 <paramref name="mesh"/> 에 모은다. 셰이더가 없으면(null) 번짐과 <paramref name="arcs"/> 줄기로 대신한다.</summary>
    public void Build(StormOrbs? mesh, LightningArcs? arcs, World world, float time, float interpolation)
    {
        mesh?.Clear();
        _glows.Clear();
        var storms = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_storms);
        foreach (ref var s in storms) s.Live = false;
        foreach (var p in world.Projectiles.Items)
        {
            if (p.Removed || !IsTarget(p)) continue;
            var now = Read(p, time, interpolation);
            var at = _storms.FindIndex(s => s.Id == now.Id && s.Seed == now.Seed);
            if (at >= 0) _storms[at] = now;
            else _storms.Add(now);
        }
        _storms.RemoveAll(s => !s.Live && !(time - s.Last < Scatter && time >= s.Last));
        _storms.Sort((a, b) => a.Foot.Y.CompareTo(b.Foot.Y));
        foreach (var s in _storms) Draw(mesh, s, time);
        for (var i = 0; mesh is not null && i < _storms.Count; i++)
            for (var j = i + 1; j < _storms.Count; j++)
                if (_storms[i].Cast == _storms[j].Cast) Link(mesh, _storms[i], _storms[j], time);
        foreach (var bolt in _bolts) Discharge(mesh, arcs, bolt, time);
    }

    private static Vector2 Center(in Storm s, float time) => s.Foot - new Vector2(0f, Height + 1.6f * MathF.Sin(time * 2.6f + 6f * StableHash.ToUnit(s.Seed)));

    private void Draw(StormOrbs? mesh, in Storm s, float time)
    {
        var grow = Ease(Math.Clamp(s.Age / Gather, 0f, 1f));
        var after = float.IsPositiveInfinity(s.Last) ? 0f : MathF.Max(0f, time - s.Last);
        var loose = Math.Clamp((after - 0.05f) / (Scatter - 0.05f), 0f, 1f);
        var center = Center(s, time);
        if (mesh is null)
        {
            _glows.Add(new Glow(center, 40f, 40f, Body, 0.6f * grow * (1f - loose)));
            for (var i = 0; i < 3; i++) _glows.Add(new Glow(center, 10f, 10f, Hot, grow * (1f - loose)));
            return;
        }
        // 뭉칠 때는 바닥에서 떠오른다
        center.Y += (Height - 8f) * (1f - grow) * (1f - grow);
        var seed = StableHash.ToUnit(s.Seed);
        var out3 = 1f - (1f - loose) * (1f - loose);
        mesh.Floor(s.Foot, Radius * 3.1f, seed, s.Heat, grow * (1f - Math.Clamp(after / 0.25f, 0f, 1f)), time);
        mesh.Orb(center, s.Foot.Y, Radius, seed, grow, s.Heat, Math.Clamp(s.Age / 0.08f, 0f, 1f) * (1f - loose * loose), out3, time);
        for (var k = 0u; k < Stones; k++) Stone(mesh, s, k, center, time, after);
        // 바닥으로 이따금 내려치는 짧은 전류
        for (var k = 0u; k < 2u && after < 0.1f && grow > 0.6f; k++)
        {
            var one = BallLightningArt.Beat(s.Seed ^ 0xB2u, k, time, 0.36f, 0.80f, out var life);
            if (life > 0.26f) continue;
            var to = s.Foot + BallLightningArt.Flatten(MathF.Tau * U(one, 1u)) * Radius * (0.5f + 1.5f * U(one, 2u));
            mesh.Bolt(center, s.Foot.Y, to, to.Y, Jump, U(one, 3u), U(one, (uint)(time * 30f)), 0.75f * (1f - life / 0.26f), 0f, 0f);
        }
    }

    /// <summary>떠올라 도는 돌조각 하나. 구체 쪽 면만 푸르게 빛난다. 쏘고 나면 힘이 풀려 떨어진다.</summary>
    private static void Stone(StormOrbs mesh, in Storm s, uint k, Vector2 center, float time, float after)
    {
        var one = StableHash.Of(s.Seed, k, 0x57u);
        var size = 1.0f + 2.1f * U(one, 1u) * U(one, 2u) + (k < 2u ? 0.9f : 0f);
        var orbit = Radius * (1.22f + 0.62f * U(one, 3u)) * (1f + 0.20f * s.Kicked - 0.10f * (s.Heat - s.Kicked));
        var angle = MathF.Tau * (k + 0.6f * U(one, 4u)) / Stones - s.Age * (1.5f + 1.1f * U(one, 5u));
        var lift = Height + Radius * 0.95f * StableHash.ToSigned(StableHash.Of(one, 6u)) + 1.5f * MathF.Sin(time * 3f + 6f * U(one, 7u));
        var rise = Math.Clamp((s.Age - 0.10f * U(one, 8u)) / 0.30f, 0f, 1f);
        var alpha = Math.Clamp(rise * 6f, 0f, 1f);
        var height = lift * (1f - MathF.Pow(1f - rise, 3f));
        var fall = after - 0.05f - 0.06f * U(one, 9u);
        if (fall > 0f)
        {
            var dropped = lift + 26f * fall - 460f * fall * fall;
            orbit += 34f * MathF.Min(fall, 0.32f);
            height = MathF.Max(0f, dropped);
            alpha *= Math.Clamp((Scatter - after) / 0.2f, 0f, 1f);
        }
        if (alpha <= 0.01f) return;
        var (sin, cos) = MathF.SinCos(angle);
        var foot = s.Foot + new Vector2(cos * orbit, sin * orbit * 0.5f);
        var at = foot - new Vector2(0f, height);
        // 보는 쪽 좌표: x 오른쪽, y 아래, z 앞. 빛은 구체 가운데에서 온다
        var away = new Vector3(at.X - center.X, at.Y - center.Y, sin * orbit * 0.87f);
        var distance = MathF.Max(away.Length(), 1f);
        var toLight = -away / distance;
        var light = (0.55f + 1.5f * s.Heat) * (1f - Math.Clamp(after / 0.12f, 0f, 1f)) * 3.2f / (0.5f + distance * distance / (Radius * Radius));
        var axis = Vector3.Normalize(new Vector3(StableHash.ToSigned(StableHash.Of(one, 10u)), StableHash.ToSigned(StableHash.Of(one, 11u)), 0.3f));
        var spin = Quaternion.CreateFromAxisAngle(axis, 6f * U(one, 12u) + MathF.Min(s.Age + MathF.Max(0f, fall) * 2f, 9f) * (1.5f + 3f * U(one, 13u)));
        Span<Vector3> tips = stackalloc Vector3[6];
        for (var i = 0; i < 6; i++)
        {
            var tip = new Vector3(i == 0 ? 1f : i == 1 ? -1f : 0f, i == 2 ? 1f : i == 3 ? -1f : 0f, i == 4 ? 1f : i == 5 ? -1f : 0f) * (0.62f + 0.75f * U(one, 20u + (uint)i));
            tip += new Vector3(StableHash.ToSigned(StableHash.Of(one, 30u + (uint)i)), StableHash.ToSigned(StableHash.Of(one, 40u + (uint)i)), StableHash.ToSigned(StableHash.Of(one, 50u + (uint)i))) * 0.22f;
            tips[i] = Vector3.Transform(tip * size, spin);
        }
        for (var face = 0; face < 8; face++)
        {
            var (a, b, c) = (tips[face & 1], tips[2 + (face >> 1 & 1)], tips[4 + (face >> 2 & 1)]);
            var normal = Vector3.Cross(b - a, c - a);
            if (Vector3.Dot(normal, a + b + c) < 0f) normal = -normal;
            normal = Vector3.Normalize(normal);
            if (normal.Z <= 0f) continue;
            var key = 0.5f + 0.5f * Vector3.Dot(normal, new Vector3(-0.42f, -0.80f, 0.43f));
            var glow = MathF.Max(0f, Vector3.Dot(normal, toLight)) * light;
            var color = new Vector3(0.215f, 0.205f, 0.190f) * (0.25f + 0.9f * key * key) + new Vector3(0.40f, 0.58f, 0.98f) * glow;
            mesh.Facet(sin > 0f, at + new Vector2(a.X, a.Y), at + new Vector2(b.X, b.Y), at + new Vector2(c.X, c.Y), foot.Y, color, alpha);
        }
    }

    /// <summary>구체 사이를 이따금 건너뛰는 전류.</summary>
    private static void Link(StormOrbs mesh, in Storm a, in Storm b, float time)
    {
        if (time > a.Last || time > b.Last || MathF.Min(a.Age, b.Age) < Gather) return;
        var one = BallLightningArt.Beat(StableHash.Of(a.Seed, b.Seed), 0u, time, 0.34f, 0.62f, out var life);
        if (life > 0.30f) return;
        mesh.Bolt(Center(a, time), a.Foot.Y, Center(b, time), b.Foot.Y, Jump, U(one, 3u), U(one, (uint)(time * 30f)), 1f - life / 0.30f, 0f, 0f);
    }

    /// <summary>구체에서 곧게 뻗은 방전. 뻗는 동안 다 밝고, 닿은 뒤 되치며 꺼지고, 길에 연기가 남는다.</summary>
    private void Discharge(StormOrbs? mesh, LightningArcs? arcs, in Bolt bolt, float time)
    {
        var step = Math.Clamp(time / World.Dt - (bolt.Tick - 1), 0f, 1f);
        var head = Vector2.Lerp(bolt.From, bolt.To, step);
        var age = bolt.EndTick > 0 ? MathF.Max(0f, time - bolt.EndTick * World.Dt) : 0f;
        if (Vector2.DistanceSquared(head, bolt.Root) < 4f) return;
        var power = LightningArcs.Flash(age, BoltLife);
        var lift = new Vector2(0f, Height);
        var (from, to) = (bolt.Root - lift, head - lift);
        // 사거리를 다 간 전류는 허공에서 가늘게 풀리고, 벽에 막힌 전류는 굵은 채 꽂힌다
        var open = bolt.EndTick > 0 && Vector2.Distance(bolt.Root, bolt.To) < bolt.Range - 4f ? 0f : 0.8f;
        var jitter = LightningArcs.Stroke(bolt.Seed, age);
        if (mesh is not null)
        {
            var haze = MathF.Pow(Math.Clamp(1f - age / HazeLife, 0f, 1f), 1.6f);
            mesh.Bolt(from, bolt.Root.Y, to, head.Y, Main with { Open = open }, StableHash.ToUnit(bolt.Seed), StableHash.ToUnit(jitter), power, age, haze);
        }
        else arcs?.Add(from, bolt.Root.Y, to, head.Y, bolt.Seed, jitter, new LightningArcs.Style(Pale, 1.3f, 16f, 5f), power, open);
        if (power <= 0f) return;
        _glows.Add(new Glow(from, 34f, 34f, Body, 0.55f * power));
        _glows.Add(new Glow(to, 18f, 18f, Body, 0.6f * power));
        if (arcs is null) return;
        for (var k = 0u; open < 0.5f && k < 8u; k++)   // 벽에 꽂힌 자리
        {
            var one = StableHash.Of(bolt.Seed, k, 7u);
            BallLightningArt.Ember(arcs, one, to, head.Y, 2f, 60f + 110f * U(one, 2u), age, power);
        }
    }
}
