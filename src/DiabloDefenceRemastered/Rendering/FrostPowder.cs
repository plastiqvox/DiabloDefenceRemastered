using DiabloDefenceRemastered.Core.Sim.Weapons;
using Microsoft.Xna.Framework.Graphics;

namespace DiabloDefenceRemastered.Rendering;

// 프리징 스트라이크의 얼음가루 검기(2026-12-27 사용자 "마지막 3타는 얼음가루(조각 파편들이 뒤섞인) 검기가 나가게", "1,2타도 약간 날리게"). 앞의 두 번은 같은 것을 적고 작게 낸다.
// 칼이 지나간 자리마다 얼음가루가 뭉게뭉게 부풀고, 앞쪽 것은 판정의 초승달(HeroStrike.Gust)과 같이 날아간다. 파편은 가루 속에서 구르다 떨어져 미끄러진다.
internal sealed partial class FrostBlade
{
    private const int Bins = 24, Edge = 40;
    private readonly List<(float Depth, Vector3 At, Vector2 Along, float Across, Vector2 Grain, float Age, float Shine, float Alpha, float Seed, bool Front)> _lumps = [];

    // 바닥에서 잰 앞쪽과의 각(코사인)
    private static float Facing(Swipe s, in Slice p)
    {
        var ray = p.Edge - p.Foot;
        return (ray.X * s.Dir.X + 4f * ray.Y * s.Dir.Y) / (MathF.Max(1f, new Vector2(ray.X, 2f * ray.Y).Length()) * MathF.Max(1e-4f, new Vector2(s.Dir.X, 2f * s.Dir.Y).Length()));
    }

    // 한 바퀴 도는 세 번째 칼자국은 등 뒤에서 옅게 시작해 앞에서 짙어진다. 고르게 두면 앞으로 그은 자국이 아니라 몸을 두른 고리로 보인다
    private static float Bow(Swipe s, in Slice p) => s.Heavy ? .28f + .72f * Smooth(-.70f, .15f, Facing(s, p)) : 1f;

    /// <summary>칼자국의 <paramref name="p"/> 자리에서 놓인 것이 <paramref name="t"/> 초 뒤까지 앞으로 나아간 거리(월드 px 벡터). 벽에 닿으면 거기서 멈춘다.</summary>
    private static Vector2 Carried(WorldFrame f, Swipe s, in Slice p, float t)
    {
        if (t <= 0f) return default;
        var ray = p.Edge - p.Foot;
        var way = HeroStrike.Along(s.Dir) * Ahead(s, p);
        var bin = Math.Clamp((int)(p.Q * Bins), 0, Bins - 1);
        if (float.IsNaN(s.Room[bin]))
        {
            var room = s.Wave.Run;
            if (f.World.Nav is { } nav)
                for (var d = 12f; d <= room; d += 12f)
                    if (!nav.ProjectileLineClear(p.Foot + ray * .8f, p.Edge + way * d))
                    {
                        room = d - 12f;
                        break;
                    }
            s.Room[bin] = room;
        }
        return way * MathF.Min(s.Wave.Travel(t * s.Rate), s.Room[bin]);
    }

    // 판정의 양옆 끝까지는 같이 가고, 그 바깥은 제자리에서 조금 밀리기만 한다
    private static float Ahead(Swipe s, in Slice p) => .10f + .90f * Smooth(-.05f, .62f, Facing(s, p));

    // 검기도 비스듬히 벤 칼처럼 기울어, 칼이 지나간 높이에서 떠나 나아가며 내려앉는다(월드 px)
    private static float Aloft(in Slice p, float age) => .72f * MathF.Max(0f, p.Tip.Z * IceShardMesh.PxPerZ - 24f) * (1f - .45f * Math.Clamp(age, 0f, 1f));

    // 칼이 느려지는 끝자락에는 덜 놓는다. 그러지 않으면 한자리에 뭉친다
    private static float Quick(Swipe s, float q)
    {
        var i = Math.Clamp((int)(q * (s.To - s.From) * Beat), 1, Math.Max(1, s.Path.Count - 1));
        return i < s.Path.Count ? Smooth(3f, 22f, MathF.Abs(s.Path[i].Way - s.Path[i - 1].Way) * Beat * s.Rate) : 0f;
    }

    private static Slice? At(Swipe s, float q)
    {
        var i = (int)(q * (s.To - s.From) * Beat);
        return i >= 0 && i < s.Path.Count && s.Path[i] is { Open: true } p ? p : null;
    }

    private void Powder(WorldFrame f, Swipe s, IsoMath iso, IceCrystalArt? crystals)
    {
        if (s.Path.Count < 2) return;
        _lumps.Clear();
        // 앞의 두 번은 옅고 잘고 금방 걷힌다
        var (lumps, veils, bulk, thick) = s.Heavy ? (560, 60, 1f, .92f) : (330, 44, .72f, .74f);
        for (uint j = 0; j < lumps + veils; j++)
        {
            var veil = j >= lumps;
            var key = StableHash.Of(s.Seed, 17u, j);
            float R(uint salt) => StableHash.ToUnit(StableHash.Of(key, salt));
            // 앞쪽에 더 몰아 둔다
            var q = veil ? s.Front.From + (s.Front.To - s.Front.From) * (j - lumps + R(1)) / veils : (j + R(1)) / lumps;
            if (!veil) q = .06f + .93f * (q * .40f + .60f * Smooth(-.10f, 1.10f, q));
            if (At(s, q) is not { } p) continue;
            float t = _clock - p.Born - .035f * R(2), life = (s.Heavy ? .34f : .24f) + (s.Heavy ? .44f : .30f) * R(3) * R(3);
            if (t <= 0f || t >= life) continue;
            var ray = p.Edge - p.Foot;
            var swell = 1f - MathF.Exp(-10f * t);
            // 앞선 것은 날에 붙어 가고, 처진 것은 뒤로 길게 끌린다
            var lag = R(6) * R(6) * (s.Heavy ? 1f : .7f);
            var front = Smooth(-.35f, .45f, Facing(s, p));
            var start = p.Foot + ray * (veil ? .84f + .22f * R(4) : s.Heavy ? .56f + .54f * MathF.Sqrt(R(4)) : .74f + .32f * MathF.Sqrt(R(4)));
            Vector2 now = Carried(f, s, p, t * (1.02f - .62f * lag)), next = Carried(f, s, p, t * (1.02f - .62f * lag) + .01f);
            var at = start + ray * (.10f * swell * R(5)) + now;
            var pace = (next - now) * 100f;
            var fast = MathF.Min(1f, pace.Length() / 700f);
            var way = pace.LengthSquared() > 1f ? Vector2.Normalize(new Vector2(pace.X, -pace.Y)) : new Vector2(1f, 0f);
            var across = bulk * (6.5f + 12f * R(7) * R(7) + (veil ? 3f : 0f)) * (.45f + .85f * swell) * (.72f + .28f * front);
            var high = 8f + 26f * R(8) * R(8) + 11f * swell + Aloft(p, t / life);
            var fade = thick * Smooth(0f, .025f, t) * Smooth(0f, .16f, p.Q) * (s.Heavy ? .32f + .68f * front : .60f + .40f * front) * (1f - .35f * lag) * Quick(s, q);
            _lumps.Add((at.Y, IceShardMesh.ToIso(iso, at, high), way * across * (1.10f + .95f * fast * MathF.Abs(way.X)), across, new Vector2(start.X, high - start.Y), t / life, .30f + .70f * R(11), (veil ? .42f : .92f) * fade, R(9), veil));
        }
        _lumps.Sort(static (a, b) => a.Depth.CompareTo(b.Depth));
        foreach (var l in _lumps) _ice.AddPuff(l.At, l.Along, l.Across, l.Grain, l.Age, l.Shine, l.Alpha, l.Seed, l.Front);
        Rim(f, s, iso);
        Shards(f, s, iso);
        Grains(f, s, iso);
        if (crystals is null || !s.Heavy) return;
        for (uint j = 0; j < 12; j++)
        {
            var key = StableHash.Of(s.Seed, 19u, j);
            float R(uint salt) => StableHash.ToUnit(StableHash.Of(key, salt));
            if (At(s, .38f + .52f * (j + R(1)) / 12f) is not { } p || _clock <= p.Born + .05f) continue;
            var t = _clock - p.Born - .05f;
            crystals.Fog.Add(new ColdFog.Puff(p.Foot + (p.Edge - p.Foot) * (.70f + .24f * R(2)) + Carried(f, s, p, t) * .92f, 32f + 14f * R(3), Vector2.Zero, 10f + 6f * R(4), .40f + .20f * R(5), t, 1.0f + .7f * R(6)));
        }
    }

    // 날아가는 초승달의 앞날. 제자리에 남는 칼자국에서 떨어져 나간다
    private void Rim(WorldFrame f, Swipe s, IsoMath iso)
    {
        var count = 0;
        for (var k = 0; k <= Edge; k++)
        {
            if (At(s, float.Lerp(s.Front.From, s.Front.To, k / (float)Edge)) is not { } p) continue;
            var t = _clock - p.Born;
            var age = t * s.Rate / (s.Wave.Life * (s.Heavy ? 1.06f : 1.7f));
            if (t <= 0f || age >= 1f) continue;
            var ray = p.Edge - p.Foot;
            var go = Carried(f, s, p, t);
            var side = MathF.Sin(MathF.PI * k / Edge);
            var lift = 22f * (1f - .5f * age) + Aloft(p, age);
            _in[count] = IceShardMesh.ToIso(iso, p.Foot + ray * (1f - (.16f + .34f * side)) + go, lift);
            _out[count] = IceShardMesh.ToIso(iso, p.Foot + ray * (1f + (.04f + .085f * side)) + go, lift);
            _age[count] = MathF.Max(0f, age);
            _power[count] = Smooth(0f, .30f, side) * Smooth(0f, .05f, t) * Smooth(.72f, 1f, Ahead(s, p));      // 뒤처지는 옆구리는 꺾여 보이므로 일찍 지운다
            _way[count++] = p.Way;
        }
        if (count > 1) _ice.AddSweep(_in.AsSpan(0, count), _out.AsSpan(0, count), _age.AsSpan(0, count), _power.AsSpan(0, count), _way.AsSpan(0, count), 17f + 40f * StableHash.ToUnit(s.Seed), s.Heavy ? 1f : .85f);
    }

    // 가루보다 잘게 부서진 얼음 알갱이. 칼끝을 따라 촘촘히 떠서 앞으로 쓸려 가며 반짝이다 가라앉는다
    private void Grains(WorldFrame f, Swipe s, IsoMath iso)
    {
        var many = s.Heavy ? 620 : 300;
        for (uint j = 0; j < many; j++)
        {
            var key = StableHash.Of(s.Seed, 37u, j);
            float R(uint salt) => StableHash.ToUnit(StableHash.Of(key, salt));
            var q = (j + R(1)) / many;
            q = .04f + .95f * (q * .60f + .40f * Smooth(-.10f, 1.10f, q));
            if (At(s, q) is not { } p) continue;
            float t = _clock - p.Born - .02f * R(2), life = (s.Heavy ? .40f : .28f) + (s.Heavy ? .60f : .40f) * R(3);
            if (t <= 0f || t >= life) continue;
            var ray = p.Edge - p.Foot;
            var lag = 1.10f - .85f * R(4) * R(4);
            var start = p.Foot + ray * (.52f + .56f * MathF.Pow(R(5), .6f));
            Vector2 now = Carried(f, s, p, t * lag), next = Carried(f, s, p, t * lag + .01f);
            var curl = new Vector2(-ray.Y * 2f, ray.X * .5f) * (.16f * (R(6) - .35f) * (1f - MathF.Exp(-4f * t)));
            var at = start + now * (.75f + .45f * R(7)) + ray * (.16f * R(8) * (1f - MathF.Exp(-6f * t))) + curl;
            var high = MathF.Max(1f, 6f + 34f * R(9) + 26f * R(10) * t - 70f * t * t + Aloft(p, t / life));
            var pace = (next - now) * 100f;
            var fast = MathF.Min(1f, pace.Length() / 700f);
            var way = pace.LengthSquared() > 1f ? Vector2.Normalize(new Vector2(pace.X, -pace.Y)) : Vector2.Normalize(new Vector2(R(11) - .5f, R(12) - .5f) + new Vector2(.01f, 0f));
            var across = .75f + 1.15f * R(13) * R(13);
            _ice.AddGrain(IceShardMesh.ToIso(iso, at, high), way * across * (1.3f + 3.6f * fast), across, t / life, R(14), Smooth(0f, .03f, t) * (1f - Smooth(.45f, 1f, t / life)) * Quick(s, q), R(15));
        }
    }

    // 가루 속에 뒤섞인 얼음 파편. 큰 것 몇 개에 잔부스러기가 많다. 앞으로 쓸려 가다 떨어져 바닥에서 미끄러진다
    private void Shards(WorldFrame f, Swipe s, IsoMath iso)
    {
        const float gravity = 13f;
        var many = s.Heavy ? 240 : 80;
        for (uint j = 0; j < many; j++)
        {
            var key = StableHash.Of(s.Seed, 23u, j);
            float R(uint salt) => StableHash.ToUnit(StableHash.Of(key, salt));
            var q = (j + R(1)) / many;
            q = .12f + .86f * (q * .45f + .55f * Smooth(-.10f, 1.10f, q));
            if (At(s, q) is not { } p || R(17) > Quick(s, q)) continue;
            var t = _clock - p.Born - .02f * R(2);
            if (t <= 0f) continue;
            var big = j % 12 == 0 && s.Heavy;
            var ray = p.Edge - p.Foot;
            float from = (8f + 34f * R(3) + Aloft(p, 0f)) / IceShardMesh.PxPerZ, rise = .4f + 3.1f * R(4);
            var land = (rise + MathF.Sqrt(rise * rise + 2f * gravity * from)) / gravity;
            var rest = land + .16f + .34f * R(5);
            if (t >= rest + .30f) continue;
            var fly = MathF.Min(t, land);
            var slide = 1f - MathF.Exp(-7f * (t - fly));
            var at = p.Foot + ray * (.62f + .42f * MathF.Sqrt(R(6))) + Carried(f, s, p, fly * (.72f + .5f * R(7))) * (.80f + .32f * R(8))
                   + ray * (.10f * fly + .035f * slide) + new Vector2(-ray.Y * 2f, ray.X * .5f) * (.10f * (R(9) - .3f) * fly);
            var center = IceShardMesh.ToIso(iso, at, 0f);
            center.Z = MathF.Max(.03f, from + rise * fly - .5f * gravity * fly * fly);
            var (sin, cos) = MathF.SinCos(R(10) * MathF.Tau + fly * (6f + 15f * R(11)) * (big ? .55f : 1f));
            var axis = Vector3.Normalize(new Vector3(cos, sin * (R(12) - .5f) * 1.6f, t < land ? sin : .06f) + new Vector3(.01f, 0f, 0f));
            var size = big ? .20f + .20f * R(13) : .045f + .13f * R(13) * R(13);
            _ice.AddChip(center, axis, size, size * (big ? .26f + .16f * R(14) : .26f + .24f * R(14)), key, R(15) * MathF.Tau, 1f - Smooth(rest, rest + .30f, t), white: big ? .15f + .5f * R(16) : .5f + .8f * R(16));
        }
    }
}
