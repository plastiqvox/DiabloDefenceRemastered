using DiabloDefenceRemastered.Core.Sim.Weapons;
using Glow = DiabloDefenceRemastered.Rendering.BallLightningArt.Glow;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 방패 하나의 그림(2026-12-24). 규칙은 <see cref="HeroGuard"/> 가 맡고 여기서는 그 방패가 든 칸과 기록(<see cref="GuardMark"/>)을 읽어 그리기만 한다. 두 방패가 함께 켜질 수 있어 하나씩 따로 만든다.
/// <list type="bullet">
/// <item>프로스트 실드: 바닥에서 솟은 두꺼운 얼음판이 몸 둘레를 천천히 돈다. 판 하나가 막기 한 번이라 남은 수가 그대로 보인다.
/// 막으면 맞은 쪽 판이 하얗게 질리며 깨져 나가고, 마지막 판이 깨지면 바닥을 따라 가시가 번진다. 시간이 다 되면 판이 가라앉으며 녹는다.</item>
/// <item>라이트닝 실드: 몸을 감싼 폭풍 연기 자락 사이로 굵은 전류가 튄다. 둘레는 거의 둥글고 자락이 찢겨 있어 이어진 테두리로 보이지 않는다. 받아친 자리에서 섬광이 퍼지고 번개가 쏜 적에게 돌아간다
/// (<see cref="BoltId"/> — 줄기는 <see cref="LightningSentryArt"/> 와 같은 방전).</item>
/// </list>
/// 전투 난수를 읽지 않는다(<see cref="StableHash"/> 만). 3D 얼음이나 셰이더를 쓸 수 없으면 번짐과 <see cref="LightningArcs"/> 줄기로 대신한다.
/// </summary>
/// <param name="spark">라이트닝 실드인가(아니면 프로스트 실드).</param>
public sealed class GuardArt(bool spark)
{
    public const string BoltId = "pj_parry_bolt";
    /// <summary>받아칠 때 몸에서 튀는 차지드 볼트가 떠나는 높이 — 막 가운데에서 떨어져 바닥을 긴다.</summary>
    public static readonly Vector2 BoltLift = new(0f, -ShellHeight);

    /// <summary>얼음판이 도는 반지름·가운데 높이(월드 px), 솟는 초, 녹는 초, 깨진 조각이 남는 초.</summary>
    private const float Orbit = 27f, PlateHeight = 27f, Rise = 0.24f, Melt = 0.42f, Break = 0.60f;
    /// <summary>마지막 판이 깨진 뒤 가시가 다 꺼지는 초.</summary>
    private const float BurstLife = 1.1f;
    /// <summary>전기 막의 가운데 높이·반지름(월드 px), 켜지는 초, 꺼지는 초, 받아친 섬광이 남는 초.</summary>
    private const float ShellHeight = 30f, ShellOpen = 0.07f, ShellFade = 0.16f, ParryLife = 0.42f;
    private static readonly Vector2 ShellRadius = new(35f, 40f);

    private static readonly Rgb Frost = new(90, 185, 225), Body = new(38, 74, 190), Hot = new(215, 228, 255);
    private static readonly StormOrbs.Beam Jump = new(0.36f, 13f, 20f);

    private enum Fate { Live, Struck, Melted }

    private struct Plate
    {
        public uint Seed;
        public float Angle, Born, Gone;
        public Vector2 Dir;
        public Fate Fate;
    }

    private readonly List<Plate> _plates = new(10);
    private readonly List<(Vector2 Dir, int Tick)> _parries = new(8);
    private readonly List<Glow> _glows = new(24);
    private Vector2 _foot, _burstAt;
    private float _now, _burst = float.NegativeInfinity, _burstRadius, _spun, _end = float.PositiveInfinity;
    private int _start = -1;
    private uint _seed;
    private bool _sparkLive;

    public IReadOnlyList<Glow> Glows => _glows;

    public void Clear()
    {
        _plates.Clear();
        _parries.Clear();
        _glows.Clear();
        _start = -1;
        _burst = float.NegativeInfinity;
        _sparkLive = false;
    }

    /// <summary>탄을 받아쳤다(<c>CueKind.Parry</c>). <paramref name="offset"/> = 주인공에서 받아친 자리까지.</summary>
    public void Parried(Vector2 offset, int tick)
    {
        if (_parries.Count == 8) _parries.RemoveAt(0);
        _parries.Add((offset.LengthSquared() > 1e-4f ? Vector2.Normalize(offset) : Vector2.UnitX, tick));
    }

    private static float Ease(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    private static float U(uint seed, uint salt) => StableHash.ToUnit(StableHash.Of(seed, salt));

    /// <summary>방패가 든 칸을 읽어 판과 막의 모습을 맞춘다. <paramref name="time"/> = 스테이지 초(보간 포함).</summary>
    public void Track(World world, Vector2 foot, float time)
    {
        if (time < _now - 0.5f) Clear();
        var step = Math.Clamp(time - _now, 0f, 0.1f);
        (_now, _foot) = (time, foot);
        _spun += step;
        _glows.Clear();
        _parries.RemoveAll(p => time - p.Tick * World.Dt > ParryLife);
        var hero = world.Hero;
        var pattern = spark ? SparkShieldPattern.Name : FrostShieldPattern.Name;
        var slot = HeroGuard.SlotOf(hero, pattern) is >= 0 and var at ? hero.Weapons[at] : default;
        var mark = HeroGuard.MarkOf(hero, pattern);
        if (mark.Tick >= 0 && mark.Tick != _start && slot.Def is not null)
        {
            _start = mark.Tick;
            _seed = StableHash.Of((uint)_start, 0x6A4Du);
            _plates.RemoveAll(p => p.Fate == Fate.Live);
            for (var i = 0; !spark && i < slot.Pattern.BurstLeft; i++)
                _plates.Add(new Plate { Seed = StableHash.Of(_seed, (uint)i), Angle = i * MathF.Tau / slot.Pattern.BurstLeft + 0.9f, Born = _start * World.Dt + 0.035f * i });
        }
        var active = slot.Pattern.Active && !hero.Dead;
        _sparkLive = spark && active;
        // 켜진 채 다른 주문으로 바꾸면 끝난 틱이 없다 — 처음 꺼진 것을 본 때를 끝으로 삼는다
        _end = active ? float.PositiveInfinity : mark.EndTick >= 0 ? mark.EndTick * World.Dt : MathF.Min(_end, time);
        Trim(mark, active && !spark ? slot.Pattern.BurstLeft : 0, active, slot.Def, slot.Level, time);
        _plates.RemoveAll(p => p.Fate != Fate.Live && time - p.Gone > (p.Fate == Fate.Melted ? Melt : Break));
        Spread(step);
    }

    /// <summary>남은 막기 수보다 많은 판을 없앤다: 막았으면 맞은 쪽에 가장 가까운 판이 깨지고, 시간이 다 됐으면 모두 녹는다.</summary>
    private void Trim(in GuardMark mark, int left, bool active, WeaponDef? def, int level, float time)
    {
        var live = _plates.Count(p => p.Fate == Fate.Live);
        if (live <= left) return;
        var melted = !active && !mark.Shattered;
        var hit = mark.HitDir.LengthSquared() > 1e-4f ? mark.HitDir : Vector2.UnitY;
        for (; live > left; live--)
        {
            var best = -1;
            var near = float.NegativeInfinity;
            for (var i = 0; i < _plates.Count; i++)
            {
                if (_plates[i].Fate != Fate.Live) continue;
                var fit = Vector2.Dot(BallLightningArt.Flatten(At(_plates[i])), hit);
                if (fit > near) (near, best) = (fit, i);
            }
            var plate = _plates[best];
            (plate.Fate, plate.Dir) = (melted ? Fate.Melted : Fate.Struck, hit);
            plate.Gone = (melted ? mark.EndTick : mark.HitTick) * World.Dt;
            if (plate.Gone < 0f) plate.Gone = time;
            _plates[best] = plate;
        }
        if (active || !mark.Shattered || def is null) return;
        (_burst, _burstAt, _burstRadius) = (mark.EndTick * World.Dt, _foot, HeroGuard.Value(def, "radius", level));
    }

    private float At(in Plate p) => p.Angle + _spun * 0.95f;

    /// <summary>판이 줄면 남은 판끼리 서서히 고르게 벌어진다.</summary>
    private void Spread(float step)
    {
        var plates = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_plates);
        var n = 0;
        foreach (ref readonly var p in plates) if (p.Fate == Fate.Live) n++;
        if (n < 2) return;
        var k = 0;
        var first = float.NaN;
        foreach (ref var p in plates)
        {
            if (p.Fate != Fate.Live) continue;
            if (float.IsNaN(first)) first = p.Angle;
            var off = MathF.IEEERemainder(first + k++ * MathF.Tau / n - p.Angle, MathF.Tau);
            p.Angle += off * (1f - MathF.Exp(-step * 7f));
        }
    }

    /// <summary>얼음판·깨진 조각·번지는 가시. <paramref name="ice"/> 가 없거나 3D 방이 아니면 번짐만 그린다.</summary>
    public void BuildFrost(IceCrystalArt? ice, World world)
    {
        if (_start >= 0 && !spark && _now - _start * World.Dt < 1.5f) ice?.AddFrost(_foot, _start * World.Dt, 1.7f, 36f, StableHash.Of(_seed, 0xF1u));
        var most = 0f;
        foreach (var p in _plates)
        {
            var grow = 1f - MathF.Pow(1f - Math.Clamp((_now - p.Born) / Rise, 0f, 1f), 3f);
            var angle = At(p);
            var gone = p.Fate == Fate.Live ? 0f : MathF.Max(0f, _now - p.Gone);
            if (p.Fate == Fate.Struck)
            {
                // 맞은 쪽으로 가서 버티다 깨진다
                var at = _foot + new Vector2(p.Dir.X, p.Dir.Y) * (Orbit * 0.9f);
                if (gone < 0.05f) Slab(ice, at, PlateHeight + 2f, p.Dir, 1.04f, 0f, p.Seed, 1f, 1.4f);
                ice?.AddShards(at, PlateHeight + 12f, p.Dir, StableHash.Of(p.Seed, 3u), gone, Break, 17, 0.95f, 1.05f);
                var flash = Math.Clamp(1f - gone / 0.15f, 0f, 1f);
                if (flash > 0f) _glows.Add(new Glow(at - new Vector2(0f, PlateHeight), 34f, 38f, Frost, 0.75f * flash * flash));
                continue;
            }
            var melt = p.Fate == Fate.Melted ? Math.Clamp(gone / Melt, 0f, 1f) : 0f;
            most = MathF.Max(most, grow * (1f - melt));
            var dir = BallLightningArt.Flatten(angle);
            var bob = 1.5f * MathF.Sin(_now * 2.1f + 6f * U(p.Seed, 11u));
            var height = PlateHeight * grow - 16f * (1f - grow) + bob - 13f * melt * melt;
            Slab(ice, _foot + dir * Orbit, height, dir, (0.55f + 0.45f * grow) * (1f - 0.22f * melt), 0.10f * MathF.Sin(_now * 1.6f + 6f * U(p.Seed, 12u)), p.Seed, MathF.Min(1f, grow * 2f) * (1f - melt), 0f);
        }
        for (var i = 0u; ice is not null && most > 0.01f && i < 16u; i++)
        {
            var one = StableHash.Of(_seed, i, 0x70u);
            var turn = MathF.Tau * U(one, 1u) + _spun * (1.2f + 1.3f * U(one, 2u));
            var foot = _foot + BallLightningArt.Flatten(turn) * (Orbit * (0.86f + 0.42f * U(one, 3u)));
            ice.AddMote(foot, 7f + 44f * U(one, 4u) + 3f * MathF.Sin(_now * 2.4f + 6f * U(one, 5u)), 0.05f + 0.10f * U(one, 6u) * U(one, 6u), turn * 2f + 6f * U(one, 7u), one, 0.9f * most);
        }
        var since = _now - _burst;
        if (since < 0f || since > BurstLife) return;
        var key = StableHash.Of(_seed, 0xB0u);
        ice?.AddFrost(_burstAt, _burst, 2.0f, _burstRadius * 1.04f, key);
        ice?.AddShieldBurst(_burstAt, _burstRadius, since, key, world.Nav);
        ice?.AddShards(_burstAt, 40f, Vector2.Zero, StableHash.Of(key, 1u), since, 0.75f, 26, 1.15f, 1.7f);
        if (since < 0.18f) _glows.Add(new Glow(_burstAt - new Vector2(0f, 20f), 80f, 58f, Frost, 0.65f * (1f - since / 0.18f)));
    }

    private void Slab(IceCrystalArt? ice, Vector2 foot, float height, Vector2 dir, float scale, float lean, uint seed, float alpha, float white)
    {
        if (ice?.AddPlate(foot, height, dir, scale, lean, seed, alpha, white) == true) return;
        _glows.Add(new Glow(foot - new Vector2(0f, height), 10f * scale, 18f * scale, Frost, 0.8f * alpha));
    }

    /// <summary>전기 막과 받아친 섬광.</summary>
    public void BuildSpark(StormOrbs? mesh, LightningArcs? arcs)
    {
        var center = _foot - new Vector2(0f, ShellHeight);
        var (hit, since) = Latest();
        if (_start >= 0 && spark)
        {
            var age = _now - _start * World.Dt;
            var open = Math.Clamp(age / ShellOpen, 0f, 1f);
            var fade = _sparkLive ? 1f : 1f - Math.Clamp((_now - _end) / ShellFade, 0f, 1f);
            var power = MathF.Min(open, fade);
            if (age >= 0f && power > 0f)
            {
                // 확 부풀었다 자리를 잡고, 꺼질 때는 조금 벌어지며 흩어진다
                var radius = ShellRadius * (0.55f + 0.45f * open + 0.16f * MathF.Sin(MathF.PI * Math.Clamp(age / 0.16f, 0f, 1f)) + 0.12f * (1f - fade));
                var heat = MathF.Max(1f - Math.Clamp(age / 0.18f, 0f, 1f), since >= 0f ? 1f - Math.Clamp(since / 0.2f, 0f, 1f) : 0f);
                if (mesh is null) Fallback(arcs, center, radius, power, age);
                else
                {
                    var seed = StableHash.ToUnit(_seed);
                    var side = new Vector3(hit.X, -hit.Y * 0.35f, hit.Y);   // 바닥 방향 → 보는 쪽 좌표(위에서 내려다보므로 앞쪽은 조금 아래로)
                    side = side.LengthSquared() > 1e-4f ? Vector3.Normalize(side) : Vector3.UnitZ;
                    mesh.Shell(center, _foot.Y - 7f, radius, seed, false, heat, power, side, since, _now);
                    mesh.Shell(center, _foot.Y + 9f, radius, seed, true, heat, power, side, since, _now);
                    for (var k = 0u; k < 3u; k++)   // 막에서 바닥으로 이따금 튀는 짧은 전류
                    {
                        var one = BallLightningArt.Beat(_seed ^ 0x3Du, k, _now, 0.13f, 0.27f, out var life);
                        if (life > 0.55f) continue;
                        var angle = MathF.Tau * U(one, 1u);
                        var from = center + new Vector2(MathF.Cos(angle) * radius.X * 0.92f, MathF.Abs(MathF.Sin(angle)) * radius.Y * 0.35f);
                        var to = _foot + BallLightningArt.Flatten(angle) * (radius.X * (1.15f + 0.6f * U(one, 2u)));
                        mesh.Bolt(from, to.Y, to, to.Y, Jump, U(one, 3u), U(one, (uint)(_now * 30f)), 0.8f * power * (1f - life / 0.55f), 0f, 0f);
                    }
                }
            }
            if (age is >= 0f and < 0.26f) mesh?.Floor(_foot, 78f, StableHash.ToUnit(_seed), 1f, 1f - age / 0.26f, _now, 0.25f + age / 0.26f);
        }
        foreach (var (dir, tick) in _parries)
        {
            var age = _now - tick * World.Dt;
            if (age is < 0f or >= ParryLife) continue;
            var at = center + new Vector2(dir.X * ShellRadius.X, dir.Y * ShellRadius.X * 0.55f);
            var ground = _foot.Y + dir.Y * ShellRadius.X * 0.5f;
            var flash = LightningArcs.Flash(age, 0.26f);
            var key = StableHash.Of((uint)tick, (uint)(int)(dir.X * 90f), (uint)(int)(dir.Y * 90f));
            if (flash > 0f)
            {
                _glows.Add(new Glow(at, 46f, 46f, Body, 0.95f * flash));
                _glows.Add(new Glow(at, 15f, 15f, Hot, flash));
                _glows.Add(new Glow(at, 8f, 8f, Hot, flash));
                // 막을 타고 갈라져 흐르는 전류
                for (var k = 0u; mesh is not null && k < 5u; k++)
                {
                    var one = StableHash.Of(key, k);
                    var swing = MathF.Atan2(dir.Y, dir.X) + (k - 2f) * 0.55f + 0.35f * (U(one, 1u) - 0.5f);
                    var to = center + new Vector2(MathF.Cos(swing) * ShellRadius.X, (MathF.Sin(swing) * 0.55f + 0.75f * (U(one, 2u) - 0.5f)) * ShellRadius.Y);
                    mesh.Bolt(at, ground, to, ground, Jump with { Core = 0.55f }, U(one, 3u), U(one, (uint)(age * 40f)), flash, 0f, 0f);
                }
            }
            if (arcs is null) continue;
            for (var k = 0u; k < 16u; k++)
            {
                var one = StableHash.Of(key, k, 9u);
                BallLightningArt.Ember(arcs, one, at, _foot.Y + 12f, 3f, 80f + 190f * U(one, 2u), age, 1f - age / ParryLife);
            }
        }
    }

    private (Vector2 Dir, float Since) Latest()
    {
        if (_parries.Count == 0) return (Vector2.UnitX, -1f);
        var (dir, tick) = _parries[^1];
        return (dir, MathF.Max(0f, _now - tick * World.Dt));
    }

    private void Fallback(LightningArcs? arcs, Vector2 center, Vector2 radius, float power, float age)
    {
        _glows.Add(new Glow(center, radius.X * 1.3f, radius.Y * 1.3f, Body, 0.35f * power));
        if (arcs is null) return;
        var beat = (uint)(age * 24f);
        Span<Vector3> path = stackalloc Vector3[4];
        for (var k = 0u; k < 6u; k++)
        {
            var one = StableHash.Of(_seed, k, beat);
            var from = MathF.Tau * U(one, 1u);
            for (var i = 0; i < 4; i++)
            {
                var (s, c) = MathF.SinCos(from + i * 0.32f);
                path[i] = new Vector3(center.X + c * radius.X, center.Y + s * radius.Y, _foot.Y + 8f);
            }
            arcs.Add(path, one, one, new LightningArcs.Style(new Microsoft.Xna.Framework.Color(150, 190, 255), 0.7f, 8f, 5f), 0.85f * power, 0.4f);
        }
    }

    /// <summary>방패가 둘레를 비추는 빛과 받아치거나 깨질 때의 번쩍임. 빛은 그리기보다 먼저 모으므로 앞 프레임에 맞춘 모습을 쓴다.</summary>
    public void AddLights(WorldFrame frame, float time)
    {
        var foot = frame.HeroDraw;
        var ice = 0f;
        foreach (var p in _plates)
        {
            if (p.Fate == Fate.Struck)
            {
                var k = Math.Clamp(1f - (time - p.Gone) / 0.22f, 0f, 1f);
                if (k > 0f) frame.ShortLights.Add(new PointLight(foot + p.Dir * Orbit, 96f, IceCrystalArt.RootColor, 0.85f * k * k, PlateHeight));
            }
            else ice += Ease((time - p.Born) / Rise) * (p.Fate == Fate.Melted ? 1f - Ease((time - p.Gone) / Melt) : 1f);
        }
        if (ice > 0f) frame.ShortLights.Add(new PointLight(foot, 84f, IceCrystalArt.HaloColor, 0.20f + 0.07f * ice, 24f));
        var burst = time - _burst;
        if (burst is >= 0f and < 0.5f) frame.ShortLights.Add(new PointLight(_burstAt, _burstRadius * 1.6f, IceCrystalArt.RootColor, 1.1f * MathF.Pow(1f - burst / 0.5f, 2f), 22f));
        if (spark && _start >= 0)
        {
            var age = time - _start * World.Dt;
            var fade = _sparkLive ? 1f : 1f - Math.Clamp((time - _end) / ShellFade, 0f, 1f);
            if (age >= 0f && fade > 0f)
                frame.ShortLights.Add(new PointLight(foot, 112f, LightningBoltArt.BoltLight, fade * (0.42f + 0.6f * Math.Clamp(1f - age / 0.15f, 0f, 1f)) * (0.8f + 0.2f * U(_seed, (uint)(age * 30f))), ShellHeight));
        }
        foreach (var (dir, tick) in _parries)
        {
            var flash = LightningArcs.Flash(time - tick * World.Dt, 0.28f);
            if (flash > 0f) frame.ShortLights.Add(new PointLight(foot + dir * ShellRadius.X, 168f, LightningBoltArt.BoltLight, 1.1f * flash, ShellHeight));
        }
    }
}
