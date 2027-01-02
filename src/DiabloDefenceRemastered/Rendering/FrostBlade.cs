using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Weapons;
using Microsoft.Xna.Framework.Graphics;
using Matrix = Microsoft.Xna.Framework.Matrix;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 프리징 스트라이크의 얼음 검과 냉기 궤적(2026-12-27 사용자 "지팡이가 얼음대검이 돼서", 그 뒤 "대검 말고 그보다 작은 경대검", "검궤적이 얼음 냉기로", "흰색으로 하지 말고 우리 빙결마법 색깔 느낌으로").
/// 검은 3D 주인공의 지팡이(<see cref="LiveHero.Haft"/>)에 얼어붙고, 궤적은 휘두른 동작을 잘게 나눠 되짚어 그 자리에 남긴다. 화면이 끊겨도 호가 각지지 않고, 바깥쪽 끝은 판정(<see cref="HeroStrike.Reach"/>)과 같다.
/// 언 적이 터지는 그림은 다른 얼음 주문과 같은 <see cref="IceCrystalArt"/> 가 맡는다. 휘두를 때마다 나가는 얼음가루 검기는 FrostPowder.cs 에 있다.
/// </summary>
internal sealed partial class FrostBlade : IDisposable
{
    public const string BurstId = "fx_freezing_strike";

    /// <param name="Born">지나간 때(초).</param>
    /// <param name="Q">휘두르는 동안에서의 자리(0~1).</param>
    /// <param name="In">날의 안쪽(등각 공간).</param>
    /// <param name="Tip">칼끝. 냉기는 여기서 나와 <paramref name="Out"/>(판정의 끝)까지 금세 번진다.</param>
    /// <param name="Foot">그때의 발밑, 칼끝 바로 아래 바닥(월드 px).</param>
    /// <param name="Open">벽에 막히지 않았는가.</param>
    private readonly record struct Slice(float Born, float Q, float Way, Vector3 In, Vector3 Tip, Vector3 Out, Vector2 Foot, Vector2 Edge, bool Open);

    private sealed class Swipe
    {
        public uint Seed;
        public int Tick, Step;
        public bool Done;
        public float From, To, Reach, Rate;
        public Vector2 Dir;
        public HeroStrike.Gust Wave;
        public (float From, float To) Front => Heavy ? (.40f, .94f) : (.14f, .86f);      // 칼이 앞쪽을 지나는 동안
        public readonly List<Slice> Path = new(128);
        public readonly float[] Room = new float[Bins];     // 자리마다 검기가 벽까지 나아갈 수 있는 거리(아직 재지 않았으면 NaN)
        public Slice Now;
        public bool Heavy => Step == HeroStrike.Swings;
        public float Life => Heavy ? .86f : .58f;
    }

    // 1초를 나눈 칸 수, 띠의 안쪽이 날에서 시작하는 자리, 띠의 폭에서 판정의 끝이 놓이는 자리(IceShard.fx 의 Keen)
    private const float Beat = 240f, Inner = .10f, Keen = .80f;
    private const float Unit = 45.25f;                  // 하위 칸 하나(월드 px)
    private const int Pieces = 26, Motes = 620, Buds = 84;
    private const float Settle = .38f;                  // 다 맺힌 뒤 떨친 가루가 가라앉는 시간(초)
    private static readonly Rgb Light = new(105, 200, 235);

    private readonly IceShardMesh _ice;
    private readonly List<Swipe> _swipes = [];
    private readonly Stack<Swipe> _spare = new();
    private readonly List<(Vector2 At, Vector2 Drift, float Born, uint Seed)> _breath = [];
    // 베인 몸에서 튀는 조각: 닿은 자리, 칼이 지나간 쪽의 반대(등각 공간), 맞은 때
    private readonly List<(Vector3 At, Vector3 Back, float Born, uint Seed, bool Heavy)> _bites = [];
    private Vector3[] _in = new Vector3[256], _out = new Vector3[256];
    private float[] _age = new float[256], _power = new float[256], _way = new float[256];
    private IsoMath? _iso;
    private float _clock, _wasTime, _breathed;
    private Vector2 _wasFoot;
    // 마지막으로 그린 검. 부서질 때 이 자리에서 조각난다
    private (Vector3 Tail, Vector3 Axis, Vector3 Side, float Length, float Width)? _sword;
    private Vector2 _under, _lastUnder, _swing;
    private int _drawTick = -1;
    private float _broken = float.NegativeInfinity;
    private float _form = 1f, _formed = float.PositiveInfinity;     // 검이 맺힌 정도, 다 맺힌 뒤로 흐른 초(맺히는 중이면 음수)
    private Vector2 _root;                                          // 검을 맺기 시작한 발밑
    private uint _shape;
    private float _beat = float.NegativeInfinity;                   // 다음 타를 누를 때가 온 순간
    private float _left = float.PositiveInfinity;                   // 검이 부서질 때까지 남은 초
    private bool _onBeat;

    private const float Glint = .24f, Fraying = .45f;     // 누를 때를 알리는 빛이 날을 달리는 시간, 부서지기 전 가루가 새는 시간(초)
    private const float LightLines = .45f;     // 앞의 두 번에 긋는 호의 세기(세 번째 = 1)

    private FrostBlade(IceShardMesh ice) => _ice = ice;

    public static FrostBlade? TryLoad(GraphicsDevice device, IAppLog log, SceneCopy copy) => IceShardMesh.TryLoad(device, log, copy, 24000) is { } ice ? new FrostBlade(ice.WithPowder(device)) : null;

    private static float Smooth(float from, float to, float x)
    {
        x = Math.Clamp((x - from) / (to - from), 0f, 1f);
        return x * x * (3f - 2f * x);
    }

    // ── 적기 ─────────────────────────────────────────────────

    /// <summary>프레임 시작. <paramref name="iso"/> = 바닥 투영(없으면 그리지 않는다), <paramref name="clock"/> = 스테이지 초(보간 포함).</summary>
    public void Begin(IsoMath? iso, float clock)
    {
        if (clock < _clock - .5f || iso != _iso)
        {
            foreach (var s in _swipes) _spare.Push(s);
            _swipes.Clear();
            _breath.Clear();
            _bites.Clear();
            (_sword, _drawTick, _broken) = (null, -1, float.NegativeInfinity);
            (_beat, _onBeat) = (float.NegativeInfinity, false);
        }
        (_iso, _clock) = (iso, clock);
        _ice.Clear();
        _ice.Behind(null, default, 0f, 0f);
    }

    /// <summary>지금 보이는 검의 자리와 이번에 쓸고 간 자리를 적는다. 몸을 그린 다음에 부른다.</summary>
    public void Follow(WorldFrame f, LiveHero body, Vector2 cell, float interpolation)
    {
        if (_iso is not { } iso) return;
        var hero = f.World.Hero;
        ref readonly var s = ref hero.Strike;
        _ice.Behind(body.Depths, LiveHero.Cover(cell), f.HeroDraw.Y, f.HeroLift);
        Write(f, body, iso, interpolation);

        var beat = HeroStrike.OnBeat(f.World);
        if (beat && !_onBeat) _beat = _clock;
        _onBeat = beat;
        _left = beat && HeroStrike.HeldSlot(hero) is >= 0 and var slot ? hero.Weapons[slot].Pattern.Timer : float.PositiveInfinity;
        var held = HeroBlade.Out(s) && !hero.Dead;
        if (!held)
        {
            if (_sword is not null && _broken < 0f) _broken = _clock;
            return;
        }
        if (_drawTick != s.DrawTick) (_drawTick, _shape, _broken, _root) = (s.DrawTick, StableHash.Of((uint)s.DrawTick, 0xB1ADEu), float.NegativeInfinity, f.HeroDraw);
        (_form, _formed) = (HeroBlade.Formed(s, _clock), _clock - s.DrawTick * World.Dt - HeroStrike.Draw / MathF.Max(.1f, s.Rate));
        var (butt, axis, yaw) = body.Haft;
        Vector3 hilt = At(butt + axis * HeroBlade.Hilt), tip = At(butt + axis * HeroBlade.Tip);
        var way = tip - hilt;
        var length = way.Length();
        way /= length;
        // 날의 넓은 면은 늘 이쪽을 보되 조금 기울여, 휘두를 때 면마다 번쩍이는 자리가 옮겨 간다
        Vector3 eye = new(.6123724f, .6123724f, .5f), side = Vector3.Cross(eye, way);
        side = side.LengthSquared() < 1e-4f ? Vector3.UnitZ : Vector3.Normalize(side);
        var lean = Vector3.Cross(way, side);
        side = Vector3.Normalize(side * .94f + lean * .34f);
        _sword = (hilt, way, side, length, HeroBlade.Half * body.Mesh.Size / Unit);
        (_lastUnder, _under) = (_under, f.HeroDraw + body.Mesh.OnFloor(butt + axis * (HeroBlade.Hilt + .62f * (HeroBlade.Tip - HeroBlade.Hilt)), yaw).Ground);
        _swing = _under - _lastUnder;

        Vector3 At(Vector3 p)
        {
            var (ground, height) = body.Mesh.OnFloor(p, yaw);
            return IceShardMesh.ToIso(iso, f.HeroDraw + ground, height + f.HeroLift);
        }
    }

    private void Write(WorldFrame f, LiveHero body, IsoMath iso, float interpolation)
    {
        var hero = f.World.Hero;
        ref readonly var s = ref hero.Strike;
        var time = HeroBlade.Clock(hero, interpolation);
        var swipe = _swipes.Count > 0 ? _swipes[^1] : null;
        if (s.Step == 0 || swipe is not null && swipe.Tick != s.StartTick)
        {
            if (swipe is not null) swipe.Done = true;
            swipe = null;
            if (s.Step == 0) return;
        }
        if (swipe is null)
        {
            ref readonly var w = ref HeroStrike.Of(s.Cut);
            if (time > w.HitTo) return;
            swipe = _spare.TryPop(out var spare) ? spare : new Swipe();
            swipe.Path.Clear();
            (swipe.Dir, swipe.Wave) = (s.Dir, HeroStrike.WaveOf(s.Cut));
            Array.Fill(swipe.Room, float.NaN);
            var slot = hero.Weapons[s.Slot];
            var reach = slot.Def is { } def ? HeroStrike.Reach(WeaponStats.Resolve(def, slot.Level, hero.Stats, FirePatterns.Of(def)), s.Step) : 0f;
            (swipe.Tick, swipe.Step, swipe.Done, swipe.From, swipe.To, swipe.Reach, swipe.Rate, swipe.Seed, swipe.Now) =
                (s.StartTick, s.Step, false, w.HitFrom - .012f, w.HitTo + .035f, reach, MathF.Max(.1f, s.Rate), StableHash.Of((uint)s.StartTick, (uint)s.Step, 0x5F1Cu), default);
            _swipes.Add(swipe);
            (_wasFoot, _wasTime) = (f.HeroDraw, 0f);
        }
        if (!swipe.Done && body.Mesh.Find(HeroBlade.Cut(s.Cut, s.Dir)) is { } motion)
        {
            var (step, dir) = (s.Step, s.Dir);
            var way = swipe.Path.Count > 0 ? swipe.Path[^1].Way : 0f;
            for (float t; (t = swipe.From + swipe.Path.Count / Beat) <= MathF.Min(time, swipe.To);) swipe.Path.Add(Cut(t));
            if (time > swipe.From && swipe.Path.Count > 0) swipe.Now = Cut(MathF.Min(time, swipe.To));
            swipe.Done = time >= swipe.To;

            Slice Cut(float t)
            {
                var foot = time - _wasTime > 1e-4f ? Vector2.Lerp(_wasFoot, f.HeroDraw, Math.Clamp((t - _wasTime) / (time - _wasTime), 0f, 1f)) : f.HeroDraw;
                var (butt, axis) = body.Mesh.Haft(motion, t * HeroBlade.Fps);
                var yaw = HeroBlade.Yaw(step, t, dir);
                var (near, low) = body.Mesh.OnFloor(butt + axis * float.Lerp(HeroBlade.Hilt, HeroBlade.Tip, Inner), yaw);
                var (far, high) = body.Mesh.OnFloor(butt + axis * HeroBlade.Tip, yaw);
                // 냉기는 칼끝 너머 판정의 끝까지 번진다. 띠는 비스듬히 벤 칼과 같이 기울고, 검기가 떨어져 나가는 바닥 자리는 늘 판정의 끝이다
                var ground = new Vector2(far.X, 2f * far.Y);
                var edge = far * MathF.Max(1f, swipe.Reach / MathF.Max(1f, ground.Length()));
                var more = MathF.Max(1f, swipe.Reach / MathF.Max(1f, new Vector3(ground, high - low).Length()));
                Vector3 a = IceShardMesh.ToIso(iso, foot + near, low + f.HeroLift), b = IceShardMesh.ToIso(iso, foot + far * more, MathF.Max(2f, low + (high - low) * more) + f.HeroLift);
                if (swipe.Path.Count > 0) way = swipe.Path[^1].Way + Vector3.Distance(swipe.Path[^1].Out, b);
                return new(_clock - (time - t) / swipe.Rate, Math.Clamp((t - swipe.From) / (swipe.To - swipe.From), 0f, 1f), way, a, IceShardMesh.ToIso(iso, foot + far, high + f.HeroLift), b, foot, foot + edge,
                           f.World.Nav is not { } nav || nav.ProjectileLineClear(hero.Pos, hero.Pos + edge * .9f));
            }
        }
        (_wasFoot, _wasTime) = (f.HeroDraw, time);
    }

    // ── 짓기 ─────────────────────────────────────────────────

    /// <summary>검과 궤적, 거기서 흘러내리는 안개·부스러기·빛을 모은다. 바닥 안개를 그리기 전에 부른다.</summary>
    public void Build(WorldFrame f, IceCrystalArt? crystals, List<DamageNumber> cuts)
    {
        if (_iso is not { } iso)
        {
            cuts.Clear();
            return;
        }
        foreach (var cut in cuts) Bite(iso, cut, f.HeroDraw);
        cuts.Clear();
        Splinters();
        for (var i = _swipes.Count - 1; i >= 0; i--)
        {
            var s = _swipes[i];
            var age = _clock - (s.Path.Count > 0 ? s.Now.Born : _clock);
            if (s.Done && (s.Path.Count == 0 || age > 2.2f))
            {
                _spare.Push(s);
                _swipes.RemoveAt(i);
                continue;
            }
            Air(s, iso);
            Chips(s);
            Powder(f, s, iso, crystals);
            if (crystals is not null) Floor(f, s, crystals);
        }
        Sword(crystals);
    }

    /// <summary>검과 궤적이 비추는 빛. 빛 지도를 그리기 전에 부른다.</summary>
    public void AddLights(WorldFrame f)
    {
        if (_iso is null) return;
        foreach (var s in _swipes)
        {
            Shine(f, s, _clock);
            if (!s.Heavy || At(s, .66f) is not { } p || _clock <= p.Born) continue;
            var left = 1f - Math.Clamp((_clock - p.Born) / (s.Wave.Life * 1.2f), 0f, 1f);
            if (left > .1f) f.ShortLights.Add(new PointLight(p.Edge + Carried(f, s, p, _clock - p.Born), 175f, Light, .80f * left, 28f));
        }
        if (_sword is not { } b) return;
        var since = _clock - _broken;
        // 맺히는 동안 차츰 밝아지다가 다 된 순간 한 번 번쩍인다
        var flash = _formed >= 0f ? MathF.Exp(-9f * _formed) : 0f;
        if (_clock - _beat is >= 0f and < Glint and var run) flash = MathF.Max(flash, .55f * MathF.Sin(MathF.PI * run / Glint));
        var power = _broken >= 0f ? .55f * (1f - Math.Clamp(since / .22f, 0f, 1f)) : .10f + .20f * _form + .45f * flash;
        if (power > .02f) f.ShortLights.Add(new PointLight(_under, _broken >= 0f ? 110f : 84f + 50f * flash, Light, power, 25f));
    }

    // 벽에 막힌 자리에서 끊어 가며 띠를 잇는다.
    private void Air(Swipe s, IsoMath iso)
    {
        // 벤 자국은 칼에서 떨어져 벤 쪽으로 살짝 나아간다. 앞쪽일수록 멀리 가서 몸 앞에 떠 보인다
        var step = HeroStrike.Along(s.Dir) * (s.Heavy ? 54f : 15f);
        var ahead = IceShardMesh.ToIso(iso, step, 0f) - IceShardMesh.ToIso(iso, Vector2.Zero, 0f);
        var count = 0;
        var seed = StableHash.ToUnit(s.Seed) * 50f;
        for (var i = 0; i <= s.Path.Count; i++)
        {
            if (i == s.Path.Count && s.Path.Count == 0) break;
            var p = i < s.Path.Count ? s.Path[i] : s.Now;
            var age = (_clock - p.Born) / s.Life;
            if (age >= 1f) continue;
            if (!p.Open)
            {
                Flush();
                continue;
            }
            if (count == _in.Length)
            {
                var more = count * 2;
                Array.Resize(ref _in, more);
                Array.Resize(ref _out, more);
                Array.Resize(ref _age, more);
                Array.Resize(ref _power, more);
                Array.Resize(ref _way, more);
            }
            // 처음은 뾰족하게 벌어지고 끝은 다시 오므라드는 초승달. 식은 김은 밖으로 조금 밀려나며 가라앉는다
            age = MathF.Max(0f, age);
            var swell = (.10f + .90f * Smooth(0f, .34f, p.Q)) * (1f - .60f * Smooth(.74f, 1f, p.Q) * Smooth(.02f, .16f, age));
            var push = (p.Out - p.In) with { Z = 0f };
            push = push.LengthSquared() > 1e-6f ? Vector3.Normalize(push) * (.20f * (1f - (1f - age) * (1f - age))) : default;
            push.Z = -.16f * age * MathF.Min(1f, p.Out.Z);
            push += ahead * (Smooth(-.25f, .70f, Facing(s, p)) * (1f - MathF.Exp(-9f * MathF.Max(0f, _clock - p.Born))));
            var rim = Vector3.Lerp(p.Tip, p.Out, .10f + .90f * Smooth(-.01f, .075f, _clock - p.Born));
            var span = rim - p.In;
            _in[count] = rim - span * swell + push;
            _out[count] = p.In + span / Keen + push;
            _out[count].Z = MathF.Max(.03f, _out[count].Z);
            _age[count] = age;
            _power[count] = Smooth(0f, .10f, p.Q) * (1f - .55f * Smooth(.86f, 1f, p.Q)) * Bow(s, p);
            _way[count++] = p.Way;
        }
        Flush();

        void Flush()
        {
            if (count > 1) _ice.AddSweep(_in.AsSpan(0, count), _out.AsSpan(0, count), _age.AsSpan(0, count), _power.AsSpan(0, count), _way.AsSpan(0, count), seed, s.Heavy ? 1f : LightLines);
            count = 0;
        }
    }

    // 날 끝에서 튀어 떨어지는 얼음 부스러기
    private void Chips(Swipe s)
    {
        const float gravity = 21f;
        var many = s.Heavy ? 14 : 8;
        for (uint j = 0; j < many; j++)
        {
            var key = StableHash.Of(s.Seed, 7u, j);
            float R(uint salt) => StableHash.ToUnit(StableHash.Of(key, salt));
            var born = (int)((s.To - s.From) * Beat * (.12f + .80f * R(1)));
            if (born + 1 >= s.Path.Count) continue;
            var p = s.Path[born];
            float age = _clock - p.Born, life = .34f + .42f * R(2);
            if (!p.Open || age <= 0f || age >= life) continue;
            var go = (s.Path[born + 1].Out - p.Out) * Beat;
            var ray = Vector3.Normalize(p.Out - p.In);
            var at = Vector3.Lerp(p.In, p.Out, .45f + .55f * MathF.Sqrt(R(3)));
            var speed = go * (.05f + .13f * R(4)) + ray * (.6f + 2.2f * R(5)) + Vector3.UnitZ * (.6f + 2.4f * R(6));
            var land = (speed.Z + MathF.Sqrt(speed.Z * speed.Z + 2f * gravity * MathF.Max(0f, at.Z))) / gravity;
            var fly = MathF.Min(age, land);
            at += speed * fly - Vector3.UnitZ * (.5f * gravity * fly * fly);
            at.Z = MathF.Max(.02f, at.Z);
            var (sin, cos) = MathF.SinCos(R(7) * MathF.Tau + fly * (8f + 14f * R(8)));
            var axis = Vector3.Normalize(new Vector3(cos, sin * (R(9) - .5f), age < land ? sin : .05f) + new Vector3(.01f, 0f, 0f));
            var size = (.05f + .17f * R(10) * R(10)) * (s.Heavy ? 1.2f : 1f);
            _ice.AddChip(at, axis, size, size * (.22f + .20f * R(11)), key, R(12) * MathF.Tau, 1f - Smooth(.55f, 1f, age / life), white: .3f + .8f * R(13));
        }
    }

    // 칼이 몸에 박힌 자리를 적는다. 칼이 지나던 쪽을 되짚어, 조각은 그 반대로 튄다. 헛친 자리에는 아무것도 없다
    private void Bite(IsoMath iso, in DamageNumber cut, Vector2 hero)
    {
        var (body, born) = (cut.Impact, cut.Tick * World.Dt);
        // 큰 몸은 주인공 쪽으로 숙이고 덤비므로 그만큼 앞에서 닿는다
        var foot = cut.Pos - body.Direction * MathF.Max(body.Radius * .7f, MathF.Min(Vector2.Distance(cut.Pos, hero) * .4f, body.Height * .28f));
        var at = IceShardMesh.ToIso(iso, foot, body.Height * (body.Heavy ? .46f : .42f));
        var back = IceShardMesh.ToIso(iso, foot - body.Direction * Unit, 0f) - IceShardMesh.ToIso(iso, foot, 0f);
        foreach (var s in _swipes)
        {
            var i = (int)((born - (s.Path.Count > 0 ? s.Path[0].Born : _clock)) * s.Rate * Beat);
            if (i < 0 || i > s.Path.Count + 12 || s.Path.Count < 6) continue;
            i = Math.Clamp(i, 4, s.Path.Count - 1);
            var go = s.Path[i].Tip - s.Path[i - 4].Tip;
            if (go.LengthSquared() > 1e-6f) back = back * .55f - Vector3.Normalize(go);
        }
        if (_bites.Count == 32) _bites.RemoveAt(0);
        _bites.Add((at, Vector3.Normalize(back + new Vector3(0f, 0f, .001f)), born, StableHash.Of(cut.Target.Key, (uint)cut.Tick, 97u), body.Heavy));
    }

    private void Splinters()
    {
        const float gravity = 19f;
        for (var n = _bites.Count - 1; n >= 0; n--)
        {
            var (from, back, born, seed, heavy) = _bites[n];
            var age = _clock - born;
            if (age > 1f)
            {
                _bites.RemoveAt(n);
                continue;
            }
            if (age <= 0f) continue;
            var side = Vector3.Normalize(Vector3.Cross(back, Vector3.UnitZ) + new Vector3(.001f, 0f, 0f));
            for (uint j = 0; j < (heavy ? 32 : 17); j++)
            {
                var key = StableHash.Of(seed, j);
                float R(uint salt) => StableHash.ToUnit(StableHash.Of(key, salt));
                var life = (heavy ? .50f : .38f) + .40f * R(1);
                if (age >= life) continue;
                // 한 다발로 튀되 몇 개는 멀리 간다
                var speed = back * (1.8f + (heavy ? 7.2f : 5.2f) * R(2) * R(2)) + side * ((heavy ? 5f : 3.4f) * (R(3) - .5f)) + Vector3.UnitZ * (1.4f + (heavy ? 5.6f : 4.2f) * R(4));
                var start = from + side * (.30f * (R(5) - .5f)) + Vector3.UnitZ * (.50f * (R(6) - .5f));
                var land = (speed.Z + MathF.Sqrt(speed.Z * speed.Z + 2f * gravity * MathF.Max(0f, start.Z))) / gravity;
                var fly = MathF.Min(age, land);
                var at = start + speed * fly - Vector3.UnitZ * (.5f * gravity * fly * fly);
                at.Z = MathF.Max(.02f, at.Z);
                var (sin, cos) = MathF.SinCos(R(7) * MathF.Tau + fly * (10f + 16f * R(8)));
                var axis = Vector3.Normalize(new Vector3(cos, sin * (R(9) - .5f), age < land ? sin : .05f) + new Vector3(.01f, 0f, 0f));
                var size = (.11f + .27f * R(10) * R(10)) * (heavy ? 1.35f : 1f);
                _ice.AddChip(at, axis, size, size * (.26f + .20f * R(11)), key, R(12) * MathF.Tau, 1f - Smooth(.6f, 1f, age / life), white: .7f + .9f * R(13));
            }
            // 닿은 자리에서 잠깐 터지는 얼음가루
            for (uint j = 0; j < (heavy ? 90 : 48); j++)
            {
                var key = StableHash.Of(seed, j, 5u);
                float R(uint salt) => StableHash.ToUnit(StableHash.Of(key, salt));
                var u = age / ((heavy ? .26f : .19f) + .18f * R(1));
                if (u >= 1f) continue;
                var go = back * (.35f + 1.9f * R(2)) + side * (1.8f * (R(3) - .5f)) + Vector3.UnitZ * (1.7f * (R(4) - .35f));
                var at = from + go * ((heavy ? .95f : .70f) * (1f - MathF.Exp(-3.2f * u)));
                var (way, across) = (Screen(go), 1f + 1.9f * R(5) * R(5));
                _ice.AddGrain(at with { Z = MathF.Max(.05f, at.Z) }, Vector2.Normalize(way + new Vector2(.01f, 0f)) * across * (4.2f - 2.8f * u), across, u, R(6), 1f - u * u, R(7));
            }
        }
    }

    // 쓸고 간 바닥에 깔리는 냉기와, 큰 휘두르기가 바닥에 남기는 서리
    private void Floor(WorldFrame f, Swipe s, IceCrystalArt crystals)
    {
        var puffs = s.Heavy ? 15 : 7;
        for (uint j = 0; j < puffs; j++)
        {
            var key = StableHash.Of(s.Seed, 11u, j);
            float R(uint salt) => StableHash.ToUnit(StableHash.Of(key, salt));
            if (Born((j + .3f + .4f * R(1)) / puffs) is not { } p) continue;
            var ray = p.Edge - p.Foot;
            var at = p.Foot + ray * (.50f + .42f * R(2));
            crystals.Fog.Add(new ColdFog.Puff(at, (s.Heavy ? 40f : 30f) + 14f * R(3), ray * (.10f + .20f * R(4)), 11f + 7f * R(5), (s.Heavy ? .62f : .40f) + .22f * R(6), _clock - p.Born - .03f, 1.05f + .8f * R(7)));
        }
        if (!s.Heavy) return;
        if (Born(.5f) is { } half) crystals.AddFrost(half.Foot, half.Born, 2.4f, s.Reach * .92f, s.Seed);
        if (Born(.66f) is { } front) crystals.AddFrost(front.Foot + (front.Edge - front.Foot) * .55f + Carried(f, s, front, s.Wave.Life) * .8f, front.Born + .16f, 2.1f, s.Reach * .72f, StableHash.Of(s.Seed, 29u));

        Slice? Born(float q)
        {
            var i = (int)(q * (s.To - s.From) * Beat);
            return i < s.Path.Count && s.Path[i] is { Open: true } p && _clock > p.Born ? p : null;
        }
    }

    private static void Shine(WorldFrame f, Swipe s, float clock)
    {
        if (s.Path.Count == 0) return;
        var gone = Math.Clamp((clock - s.Now.Born) / .30f, 0f, 1f);
        Put(s.Now, s.Heavy ? 165f : 130f, (1f - gone) * (1f - gone) * (s.Heavy ? .85f : .62f));
        var back = s.Path[(int)(s.Path.Count * .45f)];
        Put(back, s.Heavy ? 150f : 110f, MathF.Pow(1f - Math.Clamp((clock - back.Born) / s.Life, 0f, 1f), 2f) * .38f);

        void Put(in Slice p, float radius, float power)
        {
            if (p.Open && power > .02f) f.ShortLights.Add(new PointLight(Vector2.Lerp(p.Foot, p.Edge, .7f), radius, Light, power, 26f));
        }
    }

    private void Sword(IceCrystalArt? crystals)
    {
        if (_sword is not { } b) return;
        var since = _clock - _broken;
        if (_broken >= 0f && since is >= 0f and var t)
        {
            if (t >= HeroBlade.Shatter) { _sword = null; return; }
            Shatter(b with { Length = b.Length * Math.Clamp(_form * 1.2f - .1f, .1f, 1f) }, t);
            crystals?.Fog.Add(new ColdFog.Puff(_under, 34f, Vector2.Zero, 14f, .55f, t, .9f));
            return;
        }
        if (_formed < Settle) Forge(b, crystals);
        if (_clock - _beat is >= 0f and < Glint + .16f and var run) Signal(b, run);
        if (_left < Fraying && _formed >= Settle) Fray(b, 1f - _left / Fraying);
        _ice.AddBlade(b.Tail, b.Axis, b.Side, b.Length, b.Width, b.Width * .42f, _shape, 1f, _form);
        var guard = Smooth(.10f, .42f, _form);
        // 손잡이 위에 엉겨 붙은 결정이 가드가 된다. 큰 둘은 양옆으로 곧게 뻗어 십자를 이룬다
        for (uint i = 0; i < 6; i++)
        {
            var key = StableHash.Of(_shape, i, 31u);
            float R(uint salt) => StableHash.ToUnit(StableHash.Of(key, salt));
            var hand = (i & 1) == 0 ? 1f : -1f;
            var big = i < 2;
            var flat = Vector3.Cross(b.Axis, b.Side);
            var way = Vector3.Normalize(b.Side * hand + b.Axis * (big ? .14f + .10f * R(1) : 1.1f * (R(1) - .30f)) + flat * ((big ? .2f : 1.3f) * (R(2) - .5f)));
            var size = guard * b.Width * (big ? 3.1f + .3f * R(3) : 1.5f + .7f * R(3));
            _ice.AddCrystal(b.Tail + b.Axis * (b.Width * (big ? .18f : .5f * R(4) - .1f)) + way * (size * .86f), way, size, guard * b.Width * (big ? .46f : .36f), 5, key, R(5) * MathF.Tau, 1f, prism: true);
        }
        if (crystals is null) return;
        // 검에서 바닥으로 흘러내리는 찬 김
        if (_clock - _breathed > .085f)
        {
            _breathed = _clock;
            _breath.Add((_under, _swing * 1.2f, _clock, StableHash.Of(_shape, (uint)(_clock * 60f))));
            if (_breath.Count > 24) _breath.RemoveAt(0);
        }
        Breath(crystals);
    }

    // 다음 타를 누를 때가 왔다: 빛이 손잡이에서 칼끝으로 날을 달리고 끝에서 튄다
    private void Signal((Vector3 Tail, Vector3 Axis, Vector3 Side, float Length, float Width) b, float t)
    {
        var flat = Vector3.Cross(b.Axis, b.Side);
        var way = Screen(b.Axis);
        way = way.LengthSquared() > 1e-4f ? Vector2.Normalize(way) : Vector2.UnitX;
        for (uint i = 0; i < 120; i++)
        {
            var key = StableHash.Of(_shape, i, 71u);
            float R(uint salt) => StableHash.ToUnit(StableHash.Of(key, salt));
            var along = (i + R(1)) / 120f;
            var u = (t - along * Glint * .72f) / (Glint * .5f);
            if (u is <= 0f or >= 1f) continue;
            var across = (1.1f + 1.7f * R(2) * R(2)) * (1f - .4f * along);
            _ice.AddGrain(b.Tail + b.Axis * (b.Length * along) + b.Side * (b.Width * (1.1f * R(3) - .55f)), way * across * (3.2f + 3f * R(4)), across, u * .5f, R(5), 1f - u * u, R(6));
        }
        for (uint i = 0; i < 34; i++)
        {
            var key = StableHash.Of(_shape, i, 73u);
            float R(uint salt) => StableHash.ToUnit(StableHash.Of(key, salt));
            var u = (t - Glint * .72f) / (.13f + .11f * R(1));
            if (u is <= 0f or >= 1f) continue;
            var (sin, cos) = MathF.SinCos(R(2) * MathF.Tau);
            var go = (b.Side * cos + flat * sin) * (.25f + .8f * R(3)) + b.Axis * (.7f * R(4));
            var (at, off) = (b.Tail + b.Axis * b.Length + go * (1f - MathF.Exp(-4f * u)), Screen(go));
            var across = .7f + .9f * R(5);
            _ice.AddGrain(at with { Z = MathF.Max(.05f, at.Z) }, Vector2.Normalize(off + new Vector2(.01f, 0f)) * across * (3.6f - 2.2f * u), across, u, R(6), 1f - u, R(7));
        }
    }

    // 부서질 때가 가까우면 날에서 가루가 샌다. 막바지일수록 많이 떨어진다
    private void Fray((Vector3 Tail, Vector3 Axis, Vector3 Side, float Length, float Width) b, float worn)
    {
        for (uint i = 0; i < 90; i++)
        {
            const float life = .30f;
            float phase = StableHash.ToUnit(StableHash.Of(_shape, i, 79u)), turn = _clock / life + phase, u = turn - MathF.Floor(turn);
            var key = StableHash.Of(_shape, i, (uint)MathF.Floor(turn), 83u);
            float R(uint salt) => StableHash.ToUnit(StableHash.Of(key, salt));
            if (R(1) > worn) continue;
            var drop = new Vector3(.25f * (R(2) - .5f), .25f * (R(3) - .5f), -(.15f + .5f * R(4)) * u - 1.1f * u * u * life);
            var at = b.Tail + b.Axis * (b.Length * R(5)) + b.Side * (b.Width * (1.6f * R(6) - .8f)) + drop;
            var across = .6f + .8f * R(7) * R(7);
            _ice.AddGrain(at with { Z = MathF.Max(.05f, at.Z) }, new Vector2(.12f, -1f) * across * (1.2f + 1.6f * u), across, u, R(8), 1f - u * u, R(9));
        }
    }

    // 등각 공간의 변화를 화면 px 로(위가 +)
    private static Vector2 Screen(Vector3 v) => new(32f * (v.X - v.Y), IceShardMesh.PxPerZ * v.Z - 16f * (v.X + v.Y));

    // 둘레에 뜬 얼음 알갱이가 지팡이를 감아 돌며 빨려 들어 붙고, 붙은 자리마다 잔결정이 돋았다가 굵어지는 날 속에 묻힌다. 다 맺히면 남은 가루를 떨친다
    private void Forge((Vector3 Tail, Vector3 Axis, Vector3 Side, float Length, float Width) b, IceCrystalArt? crystals)
    {
        var flat = Vector3.Cross(b.Axis, b.Side);
        for (uint i = 0; i < Motes; i++)
        {
            var key = StableHash.Of(_shape, i, 53u);
            float R(uint salt) => StableHash.ToUnit(StableHash.Of(key, salt));
            float along = R(1), fly = .30f + .34f * R(2), land = HeroBlade.Reached(along) + .16f * R(3) * R(3), u = (_form - land + fly) / fly;
            if (u <= 0f || u >= 1.35f) continue;
            float wide = .45f + 1.75f * R(4) * R(4), tall = 1.5f * (R(5) - .62f), spin = 2.2f + 2.4f * R(6), from = R(7) * MathF.Tau;
            Vector3 at = At(u), next = At(MathF.Min(1f, u + .05f));
            var way = Screen(next - at);
            var pace = way.Length();
            way = pace > .01f ? way / pace : Vector2.UnitX;
            var chip = i % 9 == 0;
            var fade = Smooth(0f, .32f, u) * Smooth(0f, .10f, _form) * (1f - Smooth(1f, 1.35f, u));
            if (chip && u < 1f)
            {
                var (sin, cos) = MathF.SinCos(from + 9f * u);
                var size = .035f + .065f * R(8) * R(8);
                _ice.AddChip(at, Vector3.Normalize(new Vector3(cos, sin, .5f - R(9))), size, size * .34f, key, from, fade, white: .4f + .8f * R(10));
                continue;
            }
            var across = (.55f + .75f * R(11) * R(11)) * (1f + .6f * Smooth(.9f, 1f, u));
            _ice.AddGrain(at, way * across * (1.2f + MathF.Min(2.4f, .35f * pace)), across, u, R(12), fade, R(13));

            Vector3 At(float x)
            {
                var left = 1f - MathF.Pow(Math.Clamp(x, 0f, 1f), 1.7f);
                var (sin, cos) = MathF.SinCos(from + spin * left);
                var p = b.Tail + b.Axis * (b.Length * along + tall * left) + (b.Side * cos + flat * sin) * (wide * left + b.Width * .45f * (1f - .7f * along));
                return p with { Z = MathF.Max(.05f, p.Z) };
            }
        }
        for (uint i = 0; i < Buds; i++)
        {
            var key = StableHash.Of(_shape, i, 59u);
            float R(uint salt) => StableHash.ToUnit(StableHash.Of(key, salt));
            var along = (i + R(1)) / Buds;
            var since = _form - HeroBlade.Reached(along) + .05f * R(2);
            var size = b.Width * (.80f + 1.30f * R(3)) * (1f - .45f * along) * Smooth(0f, .11f, since) * (1f - Smooth(.18f, HeroBlade.Swell + .10f, since));
            if (size <= .01f) continue;
            var (sin, cos) = MathF.SinCos(R(4) * MathF.Tau);
            var way = Vector3.Normalize(b.Side * cos + flat * sin + b.Axis * (.15f + .9f * R(5)));
            _ice.AddCrystal(b.Tail + b.Axis * (b.Length * along) + way * size, way, size, size * (.20f + .12f * R(6)), 4 + (int)(i & 1), key, R(7) * MathF.Tau, 1f, prism: (i & 3) == 0);
        }
        if (_formed >= 0f)
            for (uint i = 0; i < 150; i++)
            {
                var key = StableHash.Of(_shape, i, 61u);
                float R(uint salt) => StableHash.ToUnit(StableHash.Of(key, salt));
                var life = Settle * (.45f + .55f * R(1));
                if (_formed >= life) continue;
                var (sin, cos) = MathF.SinCos(R(2) * MathF.Tau);
                var go = (b.Side * cos + flat * sin) * (.35f + 1.3f * R(3)) + b.Axis * (.5f * R(4) - .1f) - Vector3.UnitZ * (1.1f * _formed);
                var gone = 1f - MathF.Exp(-7f * _formed);
                var at = b.Tail + b.Axis * (b.Length * R(5)) + go * gone;
                var way = Screen(go);
                var across = .55f + .60f * R(6) * R(6);
                _ice.AddGrain(at with { Z = MathF.Max(.05f, at.Z) }, Vector2.Normalize(way + new Vector2(.01f, 0f)) * across * (1.2f + 1.6f * (1f - gone)), across, _formed / life, R(7), 1f - Smooth(.3f, 1f, _formed / life), R(8));
            }
        if (crystals is null) return;
        var began = _clock - _formed - HeroStrike.Draw;
        crystals.AddFrost(_root, began, 1.7f, 52f, _shape);
        for (uint i = 0; i < 6; i++)
        {
            float R(uint salt) => StableHash.ToUnit(StableHash.Of(_shape, i, 67u + salt));
            var (sin, cos) = MathF.SinCos((i + R(1)) / 6f * MathF.Tau);
            var off = new Vector2(cos, .5f * sin) * (34f + 22f * R(2));
            crystals.Fog.Add(new ColdFog.Puff(_root + off, 20f + 9f * R(3), -off * .7f, 9f + 5f * R(4), .30f + .14f * R(5), _clock - began - .10f * R(6), .85f));
        }
    }

    private void Breath(IceCrystalArt crystals)
    {
        foreach (var (at, drift, born, seed) in _breath)
        {
            var size = StableHash.ToUnit(seed);
            crystals.Fog.Add(new ColdFog.Puff(at, 15f + 9f * size, drift, 8f + 4f * size, .20f + .10f * size, _clock - born, .95f));
        }
    }

    // 다 쓴 검은 끝에서 손잡이까지 금이 가 토막 나고, 토막은 떨어져 바닥에서 미끄러지다 꺼진다.
    private void Shatter((Vector3 Tail, Vector3 Axis, Vector3 Side, float Length, float Width) b, float t)
    {
        const float gravity = 24f;
        for (uint i = 0; i < Pieces; i++)
        {
            var key = StableHash.Of(_shape, i, 41u);
            float R(uint salt) => StableHash.ToUnit(StableHash.Of(key, salt));
            var along = (i + R(1)) / Pieces;
            var since = MathF.Max(0f, t - .07f * (1f - along));
            var from = b.Tail + b.Axis * (b.Length * along) + b.Side * (b.Width * 1.1f * (R(2) - .5f) * (1.2f - along));
            var (sin, cos) = MathF.SinCos(R(3) * MathF.Tau);
            var speed = new Vector3(cos, sin, 0f) * (.5f + 1.7f * R(4)) + b.Side * (1.6f * (R(5) - .5f)) + Vector3.UnitZ * (.4f + 2.0f * R(6));
            var land = (speed.Z + MathF.Sqrt(speed.Z * speed.Z + 2f * gravity * MathF.Max(0f, from.Z - .03f))) / gravity;
            var fly = MathF.Min(since, land);
            var at = from + speed * (fly + .06f * (1f - MathF.Exp(-9f * (since - fly)))) - Vector3.UnitZ * (speed.Z * .06f * (1f - MathF.Exp(-9f * (since - fly))) + .5f * gravity * fly * fly);
            at.Z = MathF.Max(.03f, at.Z);
            var fade = 1f - Smooth(land + .10f, MathF.Min(HeroBlade.Shatter, land + .34f + .2f * R(7)), since);
            if (fade <= 0f) continue;
            var (turnS, turnC) = MathF.SinCos(fly * (3f + 10f * R(8)));
            var axis = b.Axis * turnC + Vector3.Normalize(new Vector3(cos, sin, .4f)) * turnS;
            if (since > land) axis.Z *= MathF.Exp(-22f * (since - land));
            axis = Vector3.Normalize(axis + new Vector3(.001f, 0f, 0f));
            var size = b.Length / Pieces * (1.3f + 2.6f * R(9) * R(9));
            _ice.AddChip(at, axis, size, b.Width * (.45f + .60f * R(10)) * (1.15f - .5f * along), key, R(11) * MathF.Tau, fade, white: .1f + .8f * R(12));
        }
    }

    // ── 그리기 ───────────────────────────────────────────────

    /// <summary>모은 것을 뒤에서 앞으로 그린다. 인자는 <see cref="IceCrystalArt.Draw"/> 와 같다.</summary>
    public void Draw(SpriteBatch batch, RenderTarget2D target, Matrix world, DepthStencilState? depth, Texture2D? ground, Vector2 camera, Vector2 viewSize)
    {
        if (_iso is not { } iso || !_ice.Any) return;
        var toClip = world * Matrix.CreateOrthographicOffCenter(0, target.Width, target.Height, 0, 0, -1);
        // 가루 덩이 → 칼자국 → 검과 파편 → 알갱이 → 그 위를 스치는 옅은 가루
        _ice.DrawPuffs(batch.GraphicsDevice, toClip, iso, depth, ground, camera, viewSize, front: false);
        _ice.DrawSweeps(batch.GraphicsDevice, toClip, iso, depth, ground, camera, viewSize, _clock);
        if (_ice.Solid)
        {
            _ice.CopyScene(batch, target);
            _ice.Draw(batch.GraphicsDevice, toClip, iso, depth, 1f, ground, camera, viewSize, scene: true, _clock);
        }
        _ice.DrawGrains(batch.GraphicsDevice, toClip, iso, depth, ground, camera, viewSize, _clock);
        _ice.DrawPuffs(batch.GraphicsDevice, toClip, iso, depth, ground, camera, viewSize, front: true);
    }

    public void Dispose() => _ice.Dispose();
}
