using DiabloDefenceRemastered.Core.Sim.Projectiles;
using Color = Microsoft.Xna.Framework.Color;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 볼 라이트닝(2026-12-24 사용자 "1로 가자"). 첫 판은 전류 가닥을 구에 감은 뭉치라 밝고 단색인 공으로 보였다. 라이트닝 센트리와 같은 폭풍 구체(<see cref="StormOrbs"/>)로 바꾸되,
/// 센트리가 제자리에 떠서 쏘는 구체라면 이것은 땅을 훑으며 나아가는 폭풍이다.
/// <list type="bullet">
/// <item>몸: 먹빛 연기가 감겨 돌며 뒤로 길게 끌리고, 그 틈으로 흰 심이 샌다. 적을 지질 때마다 심이 뛴다.</item>
/// <item>길: 다가오면 바닥의 돌조각이 떠올라 딸려 가다가 뒤처져 떨어진다. 지나온 바닥에는 전류가 잠깐 긴다.</item>
/// <item>지지기: 심에서 적까지 한 줄. 앞으로 뻗는 줄기라 가지를 치지 않는다(번개 줄기에 가지를 치면 나무처럼 보인다는 사용자 지적).</item>
/// <item>끝: 조여들며 달아오르다 터진다. 심이 번쩍하고, 전류가 바닥에 꽂히며 고리로 퍼지고, 떠 있던 돌이 튕겨 나가고, 연기가 풀린다.</item>
/// </list>
/// 그림만 맡는다. 전투 난수를 읽지 않는다(<see cref="StableHash"/> 만). 셰이더가 없으면 번짐과 <see cref="LightningArcs"/> 줄기로 대신한다.
/// </summary>
public sealed class BallLightningArt
{
    /// <summary>끝 터짐 효과의 <c>procedural</c> 이름.</summary>
    public const string BurstEffect = "ball_burst";

    /// <summary>다 자란 구체의 반지름·바닥에서 뜬 높이(월드 px), 손에서 떠올라 다 자라는 초, 끝나기 전 달아오르는 초.</summary>
    private const float Radius = 22f, Height = 40f, Gather = 0.32f, Warn = 0.45f;
    /// <summary>지지는 전류가 타는 초·연기까지 걷히는 초·뿌리가 구체를 따라가는 초, 터진 뒤 다 가라앉는 초.</summary>
    private const float ZapLife = 0.24f, HazeLife = 0.6f, ZapHold = 0.1f, BurstLife = 0.42f, Settle = 1.15f;
    /// <summary>전류가 꽂히는 적 몸의 높이.</summary>
    private const float Chest = 24f;
    /// <summary>돌조각: 길 위의 간격(px), 구체가 닿기 전 떠오르기 시작하는 초, 떨어지는 빠르기(px/초²).</summary>
    private const float StoneGap = 5.5f, StoneLead = 0.17f, Gravity = 460f;
    private const float WakeLife = 0.8f, WakeStep = 26f;
    /// <summary>젖은 바닥에 비치는 몫. 몸이 어두운 구체라 바닥의 흰 자국이 더 밝으면 눈이 그리로 간다.</summary>
    public const float Gloss = 0.4f;

    private static readonly Color Pale = new(150, 190, 255);
    private static readonly Rgb Body = new(38, 74, 190), Hot = new(215, 228, 255);
    private static readonly StormOrbs.Beam Zap = new(1.15f, 13f, 38f), Jump = new(0.30f, 15f, 20f), Blast = new(1.25f, 17f, 42f);

    /// <summary>둥근 번짐 하나 — 그리는 쪽이 빛 그림으로 찍는다(가산).</summary>
    public readonly record struct Glow(Vector2 Center, float HalfWidth, float HalfHeight, Rgb Color, float Alpha);

    /// <summary>구체 하나의 이번 모습. 사라진 뒤에도 <c>Last</c>(마지막으로 본 스테이지 초)부터 돌이 떨어지고 연기가 풀리는 모습을 이어 그린다. <c>Reach</c> = 터진 반경(아직이면 0).</summary>
    private struct Ball
    {
        public EntityId Id;
        public uint Seed;
        public Vector2 Foot, Center, Dir;
        public float Age, Speed, Travelled, Grow, Strain, Heat, Last, Reach;
        public bool Live;
    }

    private readonly List<ProjectileZap> _zaps = new(16);
    private readonly List<Ball> _balls = new(4);
    private readonly List<Glow> _glows = new(24);

    public IReadOnlyList<Glow> Glows => _glows;

    public static bool IsTarget(Projectile p) => p.Def.Id == "pj_ball_lightning";

    public void Add(in ProjectileZap zap) => _zaps.Add(zap);

    public void Expire(float time) => _zaps.RemoveAll(z => time - z.Tick * World.Dt > HazeLife + World.Dt);

    public void Clear()
    {
        _zaps.Clear();
        _balls.Clear();
        _glows.Clear();
    }

    private static float Ease(float t) => t * t * (3f - 2f * t);

    private static float U(uint seed, uint salt) => StableHash.ToUnit(StableHash.Of(seed, salt));

    private static float Signed(uint seed, uint salt) => StableHash.ToSigned(StableHash.Of(seed, salt));

    private static Ball Read(Projectile p, float interpolation)
    {
        var late = (1f - interpolation) * World.Dt;
        var age = MathF.Max(0f, p.Age - late);
        var grow = Ease(Math.Clamp(age / Gather, 0f, 1f));
        var foot = StaffLaunch.Pos(p, interpolation);
        var hover = new Vector2(0f, -Height - 2.2f * MathF.Sin(age * 3.3f));
        return new Ball
        {
            Id = p.Id, Seed = StableHash.Of((uint)p.Id.Slot, (uint)p.Id.Gen, (uint)p.SpawnTick), Live = true,
            Foot = foot, Center = foot + Vector2.Lerp(StaffLaunch.Hand(p.Vel), hover, grow), Dir = MathX.NormalizeOr(p.Vel, Vector2.UnitX),
            Age = age, Speed = p.Speed, Travelled = age * p.Speed, Grow = grow,
            // 끝나기 직전 0..1 — 조여들며 달아올라 곧 터질 것을 알린다
            Strain = 1f - Math.Clamp((p.RangeLeft / MathF.Max(1f, p.Speed) + late) / Warn, 0f, 1f),
        };
    }

    /// <summary>전류와 같이 떠는 빛. 손에서 떠오르는 동안 높이와 세기가 함께 자란다.</summary>
    public static PointLight Light(Projectile p, CarriedLightDef light, float interpolation)
    {
        var b = Read(p, interpolation);
        var beat = b.Age * 22f;
        var step = (uint)beat;
        var flicker = float.Lerp(U(b.Seed, step), U(b.Seed, step + 1u), beat - step);
        return new PointLight(new Vector2(b.Center.X, b.Foot.Y), light.Radius * (0.55f + 0.45f * b.Grow), light.Color,
            light.Intensity * (0.4f + 0.6f * b.Grow) * (0.78f + 0.22f * flicker) * (1f + 0.5f * b.Strain), b.Foot.Y - b.Center.Y) { Gloss = Gloss };
    }

    /// <summary>이번 프레임의 구체·전류·돌을 <paramref name="mesh"/> 에 모으고 번짐(<see cref="Glows"/>)을 다시 채운다. 셰이더가 없으면(null) 번짐과 <paramref name="arcs"/> 줄기로 대신한다.</summary>
    public void Build(StormOrbs? mesh, LightningArcs? arcs, World world, IEnumerable<FxEvent> bursts, float time, float interpolation)
    {
        _glows.Clear();
        var balls = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_balls);
        foreach (ref var b in balls) b.Live = false;
        foreach (var p in world.Projectiles.Items)
        {
            if (p.Removed || !IsTarget(p)) continue;
            var now = Read(p, interpolation) with { Last = time };
            var kick = 0f;
            foreach (var zap in _zaps)
                if (zap.Id == p.Id) kick = MathF.Max(kick, 1f - Math.Clamp((time - zap.Tick * World.Dt) / 0.17f, 0f, 1f));
            now.Heat = MathF.Max(0.12f + 0.45f * kick * kick, now.Strain * now.Strain * (0.85f + 0.15f * U(now.Seed, (uint)(time * 30f))));
            var at = _balls.FindIndex(b => b.Id == now.Id && b.Seed == now.Seed);
            if (at >= 0) _balls[at] = now;
            else _balls.Add(now);
        }
        balls = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_balls);
        foreach (var burst in bursts)
            foreach (ref var b in balls)
                if (!b.Live && b.Reach <= 0f && Vector2.DistanceSquared(b.Foot, burst.Pos) < 40f * 40f)
                {
                    (b.Foot, b.Reach, b.Last) = (burst.Pos, burst.Radius > 0f ? burst.Radius : 64f, burst.Tick * World.Dt);
                    break;
                }
        _balls.RemoveAll(b => !b.Live && !(time >= b.Last && time - b.Last < Settle));
        foreach (var b in _balls)
        {
            if (mesh is not null) Debris(mesh, b, time);
            if (b.Live) Draw(mesh, arcs, b, time);
            else if (b.Reach > 0f) Burst(mesh, arcs, b, time - b.Last);
        }
        foreach (var zap in _zaps) Strike(mesh, arcs, zap, time - zap.Tick * World.Dt);
    }

    /// <summary>짧게 살았다 다른 자리에서 다시 튀는 전류의 박자: <paramref name="k"/> 번째가 지금 몇 번째 삶의 어디(0..1)인가.</summary>
    internal static uint Beat(uint seed, uint k, float time, float shortest, float longest, out float life)
    {
        var own = StableHash.Of(seed, k, 3u);
        var period = float.Lerp(shortest, longest, StableHash.ToUnit(own));
        var t = time / period + StableHash.ToUnit(StableHash.Of(own));
        var turn = MathF.Floor(t);
        life = t - turn;
        return StableHash.Of(own, (uint)Math.Max(0f, turn));
    }

    private void Draw(StormOrbs? mesh, LightningArcs? arcs, in Ball b, float time)
    {
        if (mesh is null)
        {
            _glows.Add(new Glow(b.Center, 58f, 58f, Body, 0.6f * b.Grow));
            for (var i = 0; i < 3; i++) _glows.Add(new Glow(b.Center, 15f, 15f, Hot, b.Grow));
            return;
        }
        var seed = StableHash.ToUnit(b.Seed);
        var power = Math.Clamp(b.Age / 0.08f, 0f, 1f);
        var radius = Radius * (0.34f + 0.66f * b.Grow);
        mesh.Floor(b.Foot, Radius * 2.7f, seed, b.Heat, b.Grow, time);
        for (var j = (int)(b.Travelled / WakeStep); j > 0; j--)   // 지나온 바닥을 기는 전류
        {
            var behind = b.Travelled - j * WakeStep;
            var old = behind / MathF.Max(1f, b.Speed) / WakeLife;
            if (old >= 1f) break;
            var one = StableHash.Of(b.Seed, (uint)j, 0xD4u);
            mesh.Floor(b.Foot - b.Dir * behind + new Vector2(8f * Signed(one, 1u), 4f * Signed(one, 2u)), 30f + 10f * U(one, 3u), U(one, 4u), 0.25f, 0.8f * (1f - old) * (1f - old) * Math.Clamp(old * 5f, 0f, 1f), time);
        }
        mesh.Orb(b.Center, b.Foot.Y, radius, seed, b.Grow, b.Heat, power, 0f, time, -b.Dir * b.Grow * (1f - 0.55f * b.Strain));
        // 바닥으로 내려치는 짧은 전류. 끝이 가까울수록 잦다
        for (var k = 0u; k < 3u && b.Grow > 0.6f; k++)
        {
            var one = Beat(b.Seed ^ 0xB2u, k, time, 0.42f, 0.95f, out var life);
            var lit = 0.16f + 0.40f * b.Strain;
            if (life > lit) continue;
            var to = b.Foot + Flatten(MathF.Tau * U(one, 1u)) * Radius * (0.5f + 1.7f * U(one, 2u));
            mesh.Bolt(b.Center, b.Foot.Y, to, to.Y, Jump, U(one, 3u), U(one, (uint)(time * 30f)), 0.7f * (1f - life / lit), 0f, 0f);
        }
        if (arcs is null) return;
        for (var k = 0u; k < 7u; k++)
        {
            var one = Beat(b.Seed ^ 0xC3u, k, time, 0.34f, 0.62f, out var life);
            Ember(arcs, one, b.Center, b.Foot.Y, Radius * 0.8f, 26f + 44f * U(one, 2u), life * 0.5f, b.Grow * (1f - life));
        }
    }

    /// <summary>겉에서 튀어나와 떨어지는 불티 하나.</summary>
    internal static void Ember(LightningArcs arcs, uint seed, Vector2 center, float ground, float start, float speed, float age, float power)
    {
        var angle = MathF.Tau * U(seed, 1u);
        var direction = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
        Vector2 At(float t) => center + direction * (start + speed * t) + new Vector2(0f, 120f * t * t);
        var head = At(age);
        if (head.Y > ground) return;
        arcs.Spark(At(MathF.Max(0f, age - 0.035f)), head, ground, Pale, 0.5f, power);
    }

    /// <summary>
    /// 길 위의 돌조각. 구체가 다가오면 바닥에서 떠올라 둘레를 돌며 딸려 가다가, 저마다 정해진 때에 힘이 풀려 떨어진다. 구체가 터지면 떠 있던 돌은 바깥으로 튕겨 나간다.
    /// 곧게 나아가므로 자리는 모두 지난 거리에서 되짚어 셈한다.
    /// </summary>
    private static void Debris(StormOrbs mesh, in Ball b, float time)
    {
        var ended = b.Live ? 0f : time - b.Last;
        var speed = MathF.Max(1f, b.Speed);
        var first = Math.Max(0, (int)((b.Travelled - speed * (1.7f - ended)) / StoneGap));
        var last = (int)((b.Travelled + speed * StoneLead) / StoneGap);
        for (var j = first; j <= last; j++)
        {
            var one = StableHash.Of(b.Seed, (uint)j, 0x57u);
            if (U(one, 0u) < 0.22f) continue;
            var since = (b.Travelled - j * StoneGap) / speed + StoneLead * (0.35f + 0.65f * U(one, 9u));   // 떠오르기 시작한 뒤 초(터질 때까지)
            if (since <= 0f) continue;
            var hold = 0.28f + 0.55f * U(one, 3u) * U(one, 4u);
            var held = MathF.Min(since, hold);
            var flung = !b.Live && since < hold;
            var fall = MathF.Max(0f, since - hold) + ended;
            // 떠 있는 동안의 자리: 멈춘 데서 끌려 나아가며 둘레를 돈다
            var pull = held * held / (held + 0.10f);
            var angle = MathF.Tau * U(one, 5u) - 3.4f * pull;
            var orbit = Radius * (0.55f + 0.95f * U(one, 6u));
            var foot = b.Foot + b.Dir * (j * StoneGap - b.Travelled + 0.82f * speed * pull) + Flatten(angle) * orbit;
            var lift = 8f + (Height + 12f) * U(one, 7u);
            var rise = Math.Clamp(held / 0.34f, 0f, 1f);
            var height = lift * (1f - MathF.Pow(1f - rise, 2.4f));
            var alpha = Math.Clamp(held * 22f, 0f, 1f);
            if (fall > 0f)
            {
                var up = flung ? 60f + 110f * U(one, 8u) : 14f;
                var land = (up + MathF.Sqrt(up * up + 4f * Gravity * height)) / (2f * Gravity);
                var away = flung ? MathX.NormalizeOr(foot - b.Foot, Flatten(angle)) * (70f + 150f * U(one, 14u)) : b.Dir * speed * 0.45f;
                foot += (flung ? new Vector2(away.X, away.Y * 0.6f) : away) * MathF.Min(fall, land);
                height = MathF.Max(0f, height + up * fall - Gravity * fall * fall);
                alpha *= 1f - Math.Clamp((fall - land - 0.08f) / 0.28f, 0f, 1f);
            }
            var at = foot - new Vector2(0f, height);
            var glow = (0.55f + 1.5f * b.Heat) * (b.Live ? 1f : 1.8f * (1f - Math.Clamp(ended / 0.16f, 0f, 1f)));
            mesh.Stone(at, foot.Y, 1.1f + 3.4f * U(one, 1u) * U(one, 2u) * U(one, 15u) + 0.9f * U(one, 16u), one, since + ended, new Vector3(at.X - b.Center.X, at.Y - b.Center.Y, (foot.Y - b.Foot.Y) * 1.74f), glow, Radius, alpha);
        }
    }

    /// <summary>심에서 적까지 한 줄. 치는 순간에는 뿌리가 구체를 따라가고, 식으면 그 자리에 연기만 남는다.</summary>
    private void Strike(StormOrbs? mesh, LightningArcs? arcs, in ProjectileZap zap, float age)
    {
        if (age < 0f || age >= HazeLife) return;
        var (from, ground) = (zap.From - new Vector2(0f, Height), zap.From.Y);
        foreach (var b in _balls)
        {
            if (b.Id != zap.Id) continue;
            var passed = MathF.Max(0f, Vector2.Dot(b.Foot - zap.From, b.Dir) - b.Speed * ZapHold);
            (from, ground) = (b.Center - b.Dir * passed, b.Foot.Y - b.Dir.Y * passed);
        }
        var to = zap.To - new Vector2(0f, Chest);
        var seed = StableHash.Of((uint)zap.Tick, (uint)(int)zap.To.X, (uint)(int)zap.To.Y);
        var power = LightningArcs.Flash(age, ZapLife);
        var jitter = LightningArcs.Stroke(seed, age);
        if (mesh is not null) mesh.Bolt(from, ground, to, zap.To.Y, Zap, StableHash.ToUnit(seed), StableHash.ToUnit(jitter), power, age, 0.75f * MathF.Pow(1f - age / HazeLife, 1.6f));
        else arcs?.Add(from, ground, to, zap.To.Y, seed, jitter, new LightningArcs.Style(Pale, 1.05f, 13f, 11f), power);
        if (power <= 0f) return;
        _glows.Add(new Glow(to, 17f, 17f, Body, 0.6f * power));
        _glows.Add(new Glow(to, 5f, 5f, Hot, 0.7f * power));
    }

    /// <summary>끝: 심이 번쩍하고 전류가 둘레 바닥에 꽂힌다. 연기는 크게 부풀며 풀린다.</summary>
    private void Burst(StormOrbs? mesh, LightningArcs? arcs, in Ball b, float age)
    {
        var u = Math.Clamp(age / BurstLife, 0f, 1f);
        var left = (1f - u) * (1f - u);
        _glows.Add(new Glow(b.Center, 46f + 40f * u, 46f + 40f * u, Body, 0.45f * left));
        var flash = Math.Clamp(1f - age / 0.12f, 0f, 1f);
        for (var i = 0; i < 4; i++) _glows.Add(new Glow(b.Center, 16f + (30f - 6f * i) * flash, 16f + (30f - 6f * i) * flash, Hot, flash));
        // 굵은 줄기 둘은 양옆 바닥에 꽂히고, 가는 전류는 때를 달리해 바닥과 허공으로 번갈아 튄다. 한꺼번에 바닥으로만 뻗으면 다리 여럿 달린 모양이 된다
        for (var k = 0u; k < 14u; k++)
        {
            var one = StableHash.Of(b.Seed, k, 5u);
            var thick = k < 2u;
            var own = age - (thick ? 0.05f * k : 0.17f * U(one, 1u));
            var life = thick ? BurstLife * 0.8f : 0.08f + 0.10f * U(one, 4u);
            if (own < 0f || own >= (thick ? HazeLife : life)) continue;
            var floor = thick || k % 3u == 0u;
            var angle = thick ? MathF.PI * k + 0.8f * Signed(one, 2u) : (k * 0.382f + 0.10f * Signed(one, 2u) + StableHash.ToUnit(b.Seed)) * MathF.Tau;
            var reach = b.Reach * ((thick ? 0.75f : 0.45f) + (thick ? 0.25f : 0.55f) * U(one, 3u));
            var to = floor ? b.Foot + Flatten(angle) * reach : b.Center + new Vector2(MathF.Cos(angle), MathF.Sin(angle) * 0.8f) * reach * 0.85f;
            var ground = floor ? to.Y : b.Foot.Y;
            var power = LightningArcs.Flash(own, life);
            var jitter = LightningArcs.Stroke(one, own);
            if (mesh is not null) mesh.Bolt(b.Center, b.Foot.Y, to, ground, (thick ? Blast : Jump) with { Open = floor ? 0.35f : 1f }, U(one, 6u), StableHash.ToUnit(jitter), power, own, thick ? 0.8f * MathF.Pow(1f - own / HazeLife, 1.6f) : 0f);
            else arcs?.Add(b.Center, b.Foot.Y, to, ground, one, jitter, new LightningArcs.Style(Pale, thick ? 1.1f : 0.5f, 11f, 12f), power, floor ? 0.3f : 1f);
        }
        if (arcs is not null)
            for (var k = 0u; k < 16u && u < 1f; k++)
            {
                var one = StableHash.Of(b.Seed, k, 7u);
                Ember(arcs, one, b.Center, b.Foot.Y, 12f, 70f + 130f * U(one, 2u), age, 1f - u);
            }
        if (mesh is null) return;
        var seed = StableHash.ToUnit(b.Seed);
        var spread = 1f - MathF.Pow(1f - Math.Clamp(age / 0.36f, 0f, 1f), 2f);
        mesh.Floor(b.Foot, b.Reach * 1.2f, seed, 1.5f, 1f - spread * spread, b.Last + age, 0.12f + 0.80f * spread);
        var loose = Math.Clamp((age - 0.08f) / 0.95f, 0f, 1f);
        var open = 1f - (1f - loose) * (1f - loose);
        mesh.Orb(b.Center - new Vector2(0f, 10f * open), b.Foot.Y, Radius * (1f + 0.35f * Math.Clamp(age / 0.08f, 0f, 1f) + 0.6f * open), seed, 1f, 1.9f * MathF.Exp(-age * 5.5f), 1f - loose * loose, open, b.Last + age);
    }

    /// <summary>바닥에 누운 방향(화면 세로는 절반).</summary>
    internal static Vector2 Flatten(float angle) => new(MathF.Cos(angle), MathF.Sin(angle) * 0.5f);
}
