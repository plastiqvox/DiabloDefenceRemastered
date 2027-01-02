using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 무덤지기의 삽이 일으키는 것(2026-12-31): 삽날이 지나간 흙갈색 띠, 튀는 흙덩이와 먼지, 박힌 자리의 흙더미, 해골이 올라올 자리의 들썩임, 깨진 등불의 유리와 불티.
/// 몸은 1/15초마다 끊어 보이지만 띠는 그 사이의 날을 이어 그린다. 모두 보이는 것뿐이고 판정은 <see cref="Gravedigger"/> 가 한다.
/// </summary>
/// <remarks>기사의 칼은 흰 유리, 이셀라의 단검은 얇은 유리다. 이 띠는 두껍고 울퉁불퉁하며 뒤쪽이 부서져 흙가루로 흩어진다.</remarks>
internal sealed class GraveDirtArt
{
    // 띠: 폭의 두 끝(px), 가장 긴 길이(px), 남는 시간(초), 세기
    private readonly record struct Smear(float Narrow, float Wide, float Long, float Life, float Power);

    // 포물선을 그리는 흙덩이. 바닥에 닿으면 조금 구르다 Stay 초 뒤에 사라진다.
    private readonly record struct Clod(float Born, Vector2 Foot, Vector2 Go, float Lift, float Up, float Radius, float Spin, float Stay, uint Key);

    // 깨져 튀는 바닥돌. 구르며 날아가 두 번 튀고 누운 채 Stay 초 남는다. Row 는 구르는 축이 다른 그림의 줄, Halves 는 눕기까지 도는 반 바퀴 수(뒤로 구르면 음수)다.
    private readonly record struct Rubble(float Born, Vector2 Foot, Vector2 Go, float Up, float Radius, float Stay, int Row, int Halves)
    {
        public float Fly => 2f * Up / Heavy;
        public float Rest => Fly * (1f + Bounce + Bounce * Bounce);
    }

    // 밀려 나가며 퍼지는 먼지. Behind 는 몸보다 뒤쪽 땅에서 인 것으로, 유닛 층에서 그려 몸이 가린다.
    private readonly record struct Puff(float Born, Vector2 Foot, Vector2 Go, float Lift, float Rise, float Size, float Grow, float Life, float Alpha, bool Behind);

    // 깨진 등불에서 튀는 유리 조각과 불티, 쇠가 돌을 긁는 불꽃. Streak 는 불꽃이 끄는 꼬리(초)이고 0 이면 등불의 불티다.
    private readonly record struct Shard(float Born, Vector2 Foot, Vector2 Go, float Lift, float Up, float Life, bool Glass, uint Key, float Streak = 0f);

    private sealed class Digger
    {
        public uint Key;
        public int Begin;
        public byte Stage;
        public float Was;
        public bool Seen;
    }

    /// <summary>유닛과 함께 앞뒤를 가려 그릴 덩이 하나. <see cref="Haze"/> 는 먼지이고, 그때 <paramref name="Turn"/> 은 살아온 몫이다.</summary>
    public readonly record struct Lump(Vector2 Foot, float Lift, float Radius, float Turn, float Alpha, int Kind);

    /// <summary>흙덩이 다섯, 돌 둘, 뼛조각 하나(<c>art-previews/…/gravedigger-3d-1231/model/clods.py</c>). 한 칸이 32화소고 덩이의 반지름은 12화소다.</summary>
    public const string File = "own/monsters/grave_clods.png";
    /// <summary>부서진 바닥돌 여섯 줄이 한 바퀴 구르는 열여섯 장(<c>art-previews/…/captain-3d-0101/model/rubble.py</c>). 한 칸이 64화소고 돌의 반지름은 26화소다.</summary>
    public const string RubbleFile = "own/monsters/rubble.png";
    private const int Cell = 32, Haze = -1, Stones = 100, StoneCell = 64, StoneRows = 6, StoneTurns = 16;          // Stones 부터는 돌이고, 나머지가 줄이다
    /// <summary>돌이 떨어지는 빠르기(px/s²). 흙보다 빠르다.</summary>
    public const float Heavy = 1100f;
    private const float CellRadius = 12f, StoneRadius = 26f, Bounce = .36f, Drag = .45f;          // 튀어 오르는 빠르기와 나아가는 빠르기가 바닥에 닿을 때마다 남는 몫

    private const float Gravity = 620f, Fade = .22f, F = GraveBody.F;
    /// <summary>불티와 불꽃이 떨어지는 빠르기(px/s²).</summary>
    public const float SparkFall = Gravity * .5f;
    private const int Fine = 8;                                  // 한 장을 나눈 칸 수
    // 이보다 느린 날은 띠를 남기지 않고, 이보다 빠르면 다 남긴다(px/초).
    private const float Slow = 420f, Fast = 1000f;
    // 날의 네 귀(날의 틀)와 자루 쪽 끝
    private static readonly Vector3[] Corners = [new(-GraveBody.BladeHalf, 0f, -13f), new(GraveBody.BladeHalf, 0f, -13f), new(-GraveBody.BladeHalf * .8f, 0f, -28f), new(GraveBody.BladeHalf * .8f, 0f, -28f), GraveBody.Tip];

    private readonly List<Digger> _diggers = [];
    private readonly List<Clod> _clods = [];
    private readonly List<Rubble> _rubble = [];
    private readonly List<Puff> _puffs = [];
    private readonly List<Shard> _shards = [];
    private readonly List<(Vector2 Foot, float Rise, float Clock, uint Key)> _mounds = [];
    private readonly Vector2[] _inner = new Vector2[64], _outer = new Vector2[64];
    private readonly float[] _along = new float[64], _lifts = new float[64], _powers = new float[64], _faces = new float[64];
    private World? _world;
    private float _settled;

    public List<Lump> Lumps { get; } = [];

    /// <summary>프레임마다 한 번, 무덤지기들을 보기 전에 부른다.</summary>
    public void Begin(World world)
    {
        if (!ReferenceEquals(_world, world))
        {
            _world = world;
            _diggers.Clear();
            _clods.Clear();
            _rubble.Clear();
            _puffs.Clear();
            _shards.Clear();
        }
        _diggers.RemoveAll(d => !d.Seen);
        foreach (var d in _diggers) d.Seen = false;
    }

    /// <summary>한 무덤지기의 지금 동작에서 새로 생긴 것을 적는다.</summary>
    public void Follow(WorldFrame frame, Enemy e, Vector2 origin, float alpha, float interpolation, GraveFleshArt body, KnightSlash slash)
    {
        if (!Gravedigger.Acting(e, out var stage) || alpha <= 0f) return;
        var a = e.Action;
        var digger = _diggers.Find(d => d.Key == e.Id.Key);
        float now = a.T - (1f - interpolation) * World.Dt, clock = (frame.StageTick + interpolation) * World.Dt, zoom = e.Def.Scale;
        if (digger is null) _diggers.Add(digger = new() { Key = e.Id.Key, Begin = -1 });
        if (digger.Begin != a.BeginTick || digger.Stage != stage)
            // 안개 밖에서 들어온 동작은 지나간 것을 몰아서 터뜨리지 않는다.
            (digger.Begin, digger.Stage, digger.Was) = (a.BeginTick, stage, now < .1f ? -1f : now);
        float was = digger.Was;
        (digger.Was, digger.Seen) = (now, true);
        int column = FacingMath.ToColumn(a.Dir, IsellaRig.Directions);
        uint seed = StableHash.Of(e.Id.Key, (uint)a.BeginTick, stage);
        float strike = Gravedigger.Windup(a);
        bool Passed(float at) => was < at && at <= now;
        bool Open(Vector2 foot) => frame.World.Nav.ProjectileLineClear(e.Pos, foot);

        switch (stage)
        {
            case Gravedigger.Sweep:
                Trail(GraveBody.Sweep, new(34f, 42f, 122f, .18f, 1.35f));
                Fling(GraveBody.Sweep, 6, -1.9f, .8f, 3.0f, 6.6f);
                break;
            case Gravedigger.Return:
                Trail(GraveBody.Return, new(30f, 38f, 108f, .15f, 1.2f));
                Fling(GraveBody.Return, 5, -1.9f, .8f, 2.8f, 5.6f);
                break;
            case Gravedigger.Slam or Gravedigger.Drop:
                Trail(stage == Gravedigger.Drop && now < strike ? GraveBody.Drop : GraveBody.Slam, new(38f, 46f, 128f, .17f, 1.2f));
                if (Passed(strike) && Open(Gravedigger.Landing(e.Pos, a.Dir))) Bury(Gravedigger.Landing(origin, a.Dir));
                break;
            case Gravedigger.Dirt:
                if (Passed(strike - 7f * F)) Bite(GraveBody.Dirt.At(-7f * F), 6);
                for (int i = 0; i < 5; i++)
                    if (Passed(strike - (4.6f - .7f * i) * F)) Spill(GraveBody.Dirt.At(-(4.6f - .7f * i) * F), i);
                Trail(GraveBody.Dirt, new(32f, 42f, 114f, .16f, 1.15f));
                // 끝거리의 흙도 피해가 들어가는 순간에는 닿아 있게 한 장과 한 틱 먼저 뿌린다.
                if (Passed(strike - F - World.Dt)) Scatter();
                break;
            case Gravedigger.Skull:
                if (Passed(strike - 11f * F)) Bite(GraveBody.Skull.At(-11f * F), 5);
                if (Passed(strike)) for (uint i = 0; i < 4; i++) Spill(GraveBody.Skull.At(0f), (int)i);
                break;
            case Gravedigger.Dig:
                foreach (float bite in Gravedigger.Bites)
                    if (Passed(bite)) Bite(GraveBody.Dig.At(bite), 9);
                foreach (int toss in (ReadOnlySpan<int>)[11, 18])
                    if (Passed(toss * F)) for (int i = 0; i < 4; i++) Spill(GraveBody.Dig.At(toss * F), i);
                Stir();
                break;
            case Gravedigger.Burst:
                if (Passed(Gravedigger.LampBreaks)) Shatter();
                break;
        }

        GraveFleshArt.Spot Place(int pose, Vector3 local) => GraveFleshArt.Place(body.Rig.Frame(pose)[GraveBody.Blade], local, column, zoom);

        // ── 띠 ───────────────────────────────────────────────

        void Trail(MordenBody.Clip clip, in Smear look)
        {
            float x = (now - strike - clip.From) / F;
            // 띠의 머리는 보이는 장의 날에 붙어 있고 꼬리만 시계를 따라 이어서 사그라든다.
            int head = clip.At(a.T - strike) - clip.Start;
            float tail = MathF.Max(0f, x - look.Life / F);
            if (tail >= head) return;
            Span<Vector2> middle = stackalloc Vector2[_inner.Length], low = stackalloc Vector2[_inner.Length], spread = stackalloc Vector2[_inner.Length];
            int count = 0;
            float went = 0f, side = 0f;
            for (float s = head; s > tail && count < _inner.Length; s -= 1f / Fine)
            {
                var (mid, lift, near) = Edge(clip, s, Vector2.Zero, out _);
                var (ahead, liftA, _) = Edge(clip, MathF.Min(s + .1f, head), Vector2.Zero, out _);
                var (back, liftB, _) = Edge(clip, MathF.Max(s - .1f, 0f), Vector2.Zero, out _);
                float over = MathF.Min(s + .1f, head) - MathF.Max(s - .1f, 0f);
                var go = ahead - back;
                if (over <= 0f || go.LengthSquared() < 1e-3f) break;
                // 이쪽으로 내려찍는 날은 화면에서 느려 보인다. 바닥과 높이의 빠르기로 잰다.
                var floor = new Vector2(go.X, (go.Y + liftA - liftB) * FacingMath.IsoYScale);
                float speed = MathF.Sqrt(floor.LengthSquared() + MathF.Pow((liftA - liftB) / .866f, 2f)) / (over * F);
                if (count > 0) went += Vector2.Distance(mid, middle[count - 1]);
                float age = MathF.Max(0f, (x - s) * F), u = 1f - MathF.Max(age / look.Life, went / look.Long);
                if (u <= 0f) break;
                var across = Vector2.Normalize(new Vector2(-go.Y, go.X));
                Edge(clip, s, across, out var reach);
                if (side == 0f) side = Vector2.Dot(across, near) < 0f ? -1f : 1f;
                float power = Math.Clamp((speed - Slow) / (Fast - Slow), 0f, 1f);
                // 몸 뒤로 돌아간 날의 띠가 등을 덮지 않게 한다.
                float ground = mid.Y + lift, hidden = Math.Clamp((-ground - 4f) / 14f, 0f, 1f) * Math.Clamp((40f * zoom - MathF.Abs(mid.X)) / 14f, 0f, 1f);
                power *= 1f - .85f * hidden;
                if (!Open(origin + new Vector2(mid.X, ground))) power = 0f;
                float center = (reach.X + reach.Y) * .5f, half = Math.Clamp((reach.Y - reach.X) * .5f, look.Narrow * .5f, look.Wide * .5f) * (.72f + .28f * u);
                (middle[count], low[count], spread[count]) = (mid, mid + across * center, across * (half * side));
                (_along[count], _lifts[count], _powers[count], _faces[count]) = (u, lift, power, 1f);
                count++;
            }
            if (count < 3) return;
            // KnightSlash 는 오래된 쪽부터 받는다.
            for (int i = 0; i < count; i++) (_inner[i], _outer[i]) = (origin + low[count - 1 - i] - spread[count - 1 - i], origin + low[count - 1 - i] + spread[count - 1 - i]);
            Array.Reverse(_along, 0, count);
            Array.Reverse(_lifts, 0, count);
            Array.Reverse(_powers, 0, count);
            slash.Band(_inner.AsSpan(0, count), _outer.AsSpan(0, count), _along.AsSpan(0, count), _lifts.AsSpan(0, count), _powers.AsSpan(0, count), _faces.AsSpan(0, count),
                alpha * look.Power, .62f, StableHash.ToUnit(seed) * 40f, earth: true);
        }

        // 장과 장 사이의 날: 앞뒤 네 장을 지나는 매끄러운 줄로 잇는다. reach 는 가운데에서 across 쪽으로 날이 뻗은 두 끝.
        (Vector2 Mid, float Lift, Vector2 Out) Edge(MordenBody.Clip clip, float s, Vector2 across, out Vector2 reach)
        {
            int k = Math.Clamp((int)MathF.Floor(s), 0, clip.Count - 1);
            float q = s - k;
            Span<Vector2> at = stackalloc Vector2[Corners.Length];
            var middle = Vector2.Zero;
            float lift = 0f;
            for (int c = 0; c < Corners.Length; c++)
            {
                var (p0, l0) = Pose(k - 1, c);
                var (p1, l1) = Pose(k, c);
                var (p2, l2) = Pose(k + 1, c);
                var (p3, l3) = Pose(k + 2, c);
                at[c] = new(Round(p0.X, p1.X, p2.X, p3.X, q), Round(p0.Y, p1.Y, p2.Y, p3.Y, q));
                middle += at[c] / Corners.Length;
                lift += MathF.Max(0f, Round(l0, l1, l2, l3, q)) / Corners.Length;
            }
            reach = new(float.MaxValue, float.MinValue);
            foreach (var p in at)
            {
                float d = Vector2.Dot(p - middle, across);
                reach = new(MathF.Min(reach.X, d), MathF.Max(reach.Y, d));
            }
            // 내디디는 동안 날이 지나간 자리는 그만큼 뒤에 남는다.
            return (middle + Left(clip.From + s * F), lift, at[^1] - (at[0] + at[1]) * .5f);

            GraveFleshArt.Spot Pose(int i, int c) => Place(clip.Start + Math.Clamp(i, 0, clip.Count - 1), Corners[c]);
        }

        Vector2 Left(float to) => Gravedigger.Strode(a, strike + to) - Gravedigger.Strode(a, now) is var gone && gone != 0f ? Gravedigger.OnFloor(a.Dir, gone) : Vector2.Zero;

        // ── 흙덩이와 먼지 ────────────────────────────────────

        // 휘두르는 날에서 앞으로 떨어져 나가는 흙
        void Fling(MordenBody.Clip clip, int count, float from, float to, float small, float big)
        {
            for (uint i = 0; i < count; i++)
            {
                float k = Unit(i, 1), t = strike + MathX.Lerp(from, to, (i + k) / count) * F;
                if (!Passed(t)) continue;
                float s = (t - strike - clip.From) / F;
                var (at, lift, _) = Edge(clip, s, Vector2.Zero, out _);
                var (next, _, _) = Edge(clip, s + .2f, Vector2.Zero, out _);
                var go = (next - at) / (.2f * F);
                if (go.Length() is > 520f and var hard) go *= 520f / hard;
                var foot = origin + at + new Vector2(0f, lift);
                Drop(foot, go * (.18f + .30f * Unit(i, 2)) + new Vector2(at.X, at.Y + lift) * .6f, lift, 30f + 90f * Unit(i, 3), MathX.Lerp(small, big, k * k), .10f + .25f * k, seed + i);
                if (i % 2 == 0) Dust(foot, go * .10f, lift, 6f, 16f, 20f, .30f, .20f);
            }
        }

        // 날이 땅에 박히며 튀는 흙
        void Bite(int pose, int count)
        {
            var (at, _) = Place(pose, GraveBody.Tip);
            var foot = origin + at;
            for (uint i = 0; i < count; i++)
            {
                var way = MathX.FromAngle(i * 2.4f + Unit(i, 4)) * new Vector2(1f, .5f);
                Drop(foot + way * 5f, way * (34f + 60f * Unit(i, 5)), 1f, 70f + 90f * Unit(i, 6), 1.8f + 2.6f * Unit(i, 7), .3f, StableHash.Of(seed, i, (uint)pose));
            }
            for (uint i = 0; i < 4; i++) Dust(foot, MathX.FromAngle(i * 1.6f + Unit(i, 8)) * new Vector2(34f, 17f), 2f, 16f, 18f, 26f, .42f, .26f);
        }

        // 들어 올린 날에서 흘러내리는 흙
        void Spill(int pose, int n)
        {
            var (at, lift) = Place(pose, new((Unit((uint)n, 9) - .5f) * 20f, 0f, -24f));
            Drop(origin + at + new Vector2(0f, lift), new Vector2(Unit((uint)n, 10) - .5f, (Unit((uint)n, 11) - .5f) * .5f) * 50f, lift, 10f, 1.6f + 2.2f * Unit((uint)n, 12), .15f, StableHash.Of(seed, (uint)n, (uint)pose, 3u));
        }

        // 내려찍은 자리: 낮게 퍼지는 먼지, 굴러가는 돌, 1초쯤 남는 흙더미
        void Bury(Vector2 at)
        {
            for (uint i = 0; i < 9; i++)
            {
                var way = MathX.FromAngle(i * .698f + .5f * Unit(i, 13)) * new Vector2(1f, .5f);
                Drop(at + way * 6f, way * (70f + 90f * Unit(i, 14)), 2f, 95f + 110f * Unit(i, 15), 1.8f + 2.7f * Unit(i, 16) * Unit(i, 17), .45f, seed + 40u + i);
            }
            for (uint i = 0; i < 9; i++)
            {
                float k = Unit(i, 18);
                var way = MathX.FromAngle(i * 2.4f) * new Vector2(1f, .5f);
                Drop(at + way * (4f + 11f * MathF.Sqrt(k)), default, 0f, 26f + 30f * k, 3.2f + 2.6f * (1f - k), .95f + .25f * k, seed + 60u + i);
            }
            for (uint i = 0; i < 12; i++)
            {
                var way = MathX.FromAngle(i * .5236f + .3f * Unit(i, 19)) * new Vector2(1f, .5f);
                Dust(at + way * 8f, way * (80f + 55f * Unit(i, 20)), 2f, 10f + 14f * Unit(i, 21), 20f, 30f, .32f + .13f * Unit(i, 22), .56f);
            }
        }

        // 앞으로 끼얹는 흙. 판정과 같은 40도이고, 주인공의 몸이 닿는 끝(172px)까지 흩어진다. 맞는 순간에 흙이 와 있도록 한 장 먼저 떠난다.
        void Scatter()
        {
            for (uint i = 0; i < 40; i++)
            {
                float k = Unit(i, 23), turn = (Unit(i, 24) - .5f) * 2f * .33f, fly = .045f + .022f * k;
                var way = Fan(turn);
                var (start, end) = (origin + Gravedigger.OnFloor(way, 34f + 34f * Unit(i, 25)), origin + Gravedigger.OnFloor(way, 74f + 98f * k));
                if (!Open(end)) end = Vector2.Lerp(start, end, .3f);
                float lift = 26f + 26f * Unit(i, 26);
                Drop(start, (end - start) / fly, lift, (Gravity * .5f * fly * fly - lift) / fly, 1.6f + 3.6f * Unit(i, 27) * Unit(i, 28), .25f + .3f * k, seed + 90u + i);
            }
            for (uint i = 0; i < 22; i++)
            {
                float k = (i + Unit(i, 29)) / 22f;
                var way = Fan((Unit(i, 30) - .5f) * .62f);
                var foot = origin + Gravedigger.OnFloor(way, 40f + 50f * k);
                Dust(foot, Gravedigger.OnFloor(way, 240f + 340f * k), 26f * (1f - .5f * k), -6f, 22f, 38f, .36f + .16f * k, .46f);
            }
        }

        Vector2 Fan(float turn)
        {
            var g = Vector2.Normalize(Gravedigger.Ground(a.Dir));
            var (sin, cos) = MathF.SinCos(turn);
            return new(g.X * cos - g.Y * sin, (g.X * sin + g.Y * cos) / FacingMath.IsoYScale);
        }

        // 해골이 올라올 자리. 0.4초 동안 흙이 점점 크게 들썩인다.
        void Stir()
        {
            ref var sites = ref Gravedigger.Slot(e).Sites;
            float rise = (now - Gravedigger.DigSites) / (Gravedigger.DigRise - Gravedigger.DigSites);
            if (rise is <= 0f or > 1f) return;
            for (int i = 0; i < 3; i++)
            {
                if (!sites.Has(i)) continue;
                _mounds.Add((sites[i], rise, clock, StableHash.Of(seed, (uint)i, 71u)));
                for (int n = 0; n < 9; n++)
                {
                    if (!Passed(Gravedigger.DigSites + (n + .3f * i) * .043f)) continue;
                    uint j = (uint)(i * 16 + n);
                    var way = MathX.FromAngle(n * 2.4f + i) * new Vector2(1f, .5f);
                    Drop(sites[i] + way * 6f, way * (12f + 26f * Unit(j, 31)), 1f, 60f + 80f * rise * Unit(j, 32), 1.5f + 1.8f * Unit(j, 33), .2f, StableHash.Of(seed, j, 5u));
                    if (n % 2 == 0) Dust(sites[i] + way * 5f, way * 16f, 2f, 16f, 14f, 20f, .34f, .22f);
                }
            }
        }

        // 등불이 깨진다. 유리는 앞으로 쏟아지고 불티는 날 쪽으로 옮겨 간다.
        void Shatter()
        {
            if (body.Lamp(e.Id.Key, zoom) is not { } lamp) return;
            var blade = body.Shovel(e.Id.Key, zoom) ?? lamp;
            var foot = origin + new Vector2(lamp.At.X, lamp.At.Y + lamp.Lift);
            // 뒤에서 보아도 몸 옆으로 튀어나온다.
            for (uint i = 0; i < 12; i++)
            {
                var way = new Vector2(i % 2 == 0 ? 1f : -1f, (Unit(i, 41) - .5f) * .5f);
                _shards.Add(new(clock, foot, way * (90f + 90f * Unit(i, 42)), lamp.Lift, 50f + 90f * Unit(i, 43), .6f + .25f * Unit(i, 44), i % 3 > 0, seed + 60u + i));
            }
            for (uint i = 0; i < 18; i++)
            {
                var way = MathX.FromAngle(i * 2.4f + Unit(i, 34)) * new Vector2(1f, .5f);
                _shards.Add(new(clock, foot, way * (34f + 80f * Unit(i, 35)) + a.Dir * 40f, lamp.Lift, 30f + 100f * Unit(i, 36), .55f + .3f * Unit(i, 37), true, seed + i));
            }
            var over = new Vector2(blade.At.X - lamp.At.X, blade.At.Y + blade.Lift - lamp.At.Y - lamp.Lift);
            for (uint i = 0; i < 26; i++)
            {
                float life = .34f + .34f * Unit(i, 38);
                var way = MathX.FromAngle(i * 2.4f) * new Vector2(16f, 8f) * Unit(i, 39);
                _shards.Add(new(clock + .012f * i, foot, i % 3 == 0 ? way * 5f : (over + way) / life, lamp.Lift, i % 3 == 0 ? 60f + 60f * Unit(i, 40) : (blade.Lift - lamp.Lift + Gravity * .25f * life * life) / life, life, false, seed + 30u + i));
            }
            Dust(foot, default, lamp.Lift, 26f, 26f, 30f, .5f, .30f);
        }

        float Unit(uint i, uint salt) => StableHash.ToUnit(StableHash.Of(seed, i, salt));

        void Drop(Vector2 foot, Vector2 go, float lift, float up, float radius, float stay, uint key)
        {
            // 벽 너머로 떨어질 것은 앞에 떨어뜨린다.
            float fly = (up + MathF.Sqrt(up * up + 2f * Gravity * MathF.Max(0f, lift))) / Gravity;
            if (!Open(foot + go * fly)) go *= .25f;
            _clods.Add(new(clock, foot, go, MathF.Max(0f, lift), up, radius * zoom, 5f + 9f * StableHash.ToUnit(key), stay, key));
        }

        void Dust(Vector2 foot, Vector2 go, float lift, float rise, float size, float grow, float life, float power) =>
            _puffs.Add(new(clock, foot, go, lift, rise, size, grow, life, power * alpha, foot.Y < origin.Y - 2f));
    }

    /// <summary>다른 적이 튀기는 돌과 일으키는 먼지.</summary>
    public void Drop(float clock, Vector2 foot, Vector2 go, float lift, float up, float radius, float stay, uint key) =>
        _clods.Add(new(clock, foot, go, MathF.Max(0f, lift), up, radius, 5f + 9f * StableHash.ToUnit(key), stay, key));

    /// <summary>깨진 바닥돌 하나를 <paramref name="land"/>에 떨어지게 튀긴다. 그 뒤로 조금 더 튀며 구른다.</summary>
    public void Break(float clock, Vector2 foot, Vector2 land, float up, float radius, float stay, uint key)
    {
        var go = (land - foot) * (Heavy / (2f * up));
        // 날아가는 쪽으로 앞구르기를 하는 줄을 고른다. 반 바퀴 떨어진 축은 거꾸로 돌린다.
        float axis = MathF.Atan2(-go.Y * FacingMath.IsoYScale, go.X) / MathF.PI * StoneRows + StoneRows * .5f + (key % 3u) - 1f;
        int row = (int)MathF.Round(axis), half = (int)MathF.Floor(row / (float)StoneRows), turns = 2 + (int)(key / 3u % 4u);
        _rubble.Add(new(clock, foot, go, up, radius, stay, row - half * StoneRows, half % 2 == 0 ? turns : -turns));
    }

    public void Dust(float clock, Vector2 foot, Vector2 go, float lift, float rise, float size, float grow, float life, float power, bool behind) =>
        _puffs.Add(new(clock, foot, go, lift, rise, size, grow, life, power, behind));

    /// <summary>쇠가 돌이나 벽을 긁고 칠 때의 불꽃. 몸보다 나중에 그리므로 몸 뒤에서 이는 것은 부르지 않는다.</summary>
    public void Spark(float clock, Vector2 foot, Vector2 go, float lift, float up, float life, uint key) =>
        _shards.Add(new(clock, foot, go, MathF.Max(0f, lift), up, life, false, key, .022f));

    private static float Round(float a, float b, float c, float d, float q) => b + (c - a + (2f * a - 5f * b + 4f * c - d + (3f * (b - c) + d - a) * q) * q) * (.5f * q);

    /// <summary>지금 보일 흙덩이를 모은다. 유닛 층을 줄 세우기 전에 부른다.</summary>
    public void Settle(float clock)
    {
        Lumps.Clear();
        foreach (var (foot, rise, time, key) in _mounds)
        {
            // 갈라지며 부풀어 오르는 흙. 가운데가 먼저 솟고 둘레가 따라 들린다.
            for (uint i = 0; i < 9; i++)
            {
                float k = StableHash.ToUnit(StableHash.Of(key, i)), shake = MathF.Abs(MathF.Sin(time * (26f + 9f * k) + i * 1.7f));
                var way = MathX.FromAngle(i * 2.4f + k) * new Vector2(1f, .5f) * (4f + 12f * MathF.Sqrt(i / 9f) * (.6f + .4f * rise));
                float grown = Math.Clamp(rise * 1.6f - i * .07f, 0f, 1f);
                Lumps.Add(new(foot + way, (1f + 4.5f * shake) * grown, (2.2f + 2.8f * k) * grown, i + .5f * shake, grown, (int)(i % 5)));
            }
        }
        _mounds.Clear();
        for (int i = _rubble.Count - 1; i >= 0; i--)
        {
            var r = _rubble[i];
            float age = clock - r.Born, rest = age - r.Rest;
            if (age < -.1f || rest > r.Stay + Fade)
            {
                _rubble.RemoveAt(i);
                continue;
            }
            if (age < 0f) continue;
            float went = 0f, left = age, up = r.Up, pace = 1f, lift = 0f;
            for (int hop = 0; hop < 3 && left > 0f; hop++)
            {
                float fly = 2f * up / Heavy, t = MathF.Min(left, fly);
                went += pace * t;
                lift = left < fly ? (up - Heavy * .5f * t) * t : 0f;
                (left, up, pace) = (left - fly, up * Bounce, pace * Drag);
            }
            var foot = r.Foot + r.Go * went;
            // 처음 떨어진 자리에서 먼지가 낮게 인다.
            if (_settled - r.Born < r.Fly && age >= r.Fly && r.Radius > 3.5f) _puffs.Add(new(clock, r.Foot + r.Go * r.Fly, r.Go * .12f, 1f, 5f, r.Radius * 1.5f, r.Radius * 2.6f, .3f, .3f, true));
            // 처음에는 빠르게, 튀며 느리게 돌다 바닥에 누운 장에서 멎는다.
            float u = Math.Clamp(age / r.Rest, 0f, 1f), turn = MathF.PI * r.Halves * (1f - MathF.Pow(1f - u, 1.6f));
            Lumps.Add(new(foot, lift, r.Radius, turn, Math.Clamp((r.Stay + Fade - rest) / Fade, 0f, 1f), Stones + r.Row));
        }
        _settled = clock;
        foreach (var p in _puffs)
            if (p.Behind && Spread(p, clock) is { } haze) Lumps.Add(haze);
        for (int i = _clods.Count - 1; i >= 0; i--)
        {
            var c = _clods[i];
            float age = clock - c.Born, fly = (c.Up + MathF.Sqrt(c.Up * c.Up + 2f * Gravity * c.Lift)) / Gravity, rest = age - fly;
            if (age < -.1f || rest > c.Stay + Fade)
            {
                _clods.RemoveAt(i);
                continue;
            }
            if (age < 0f) continue;
            float lift = rest < 0f ? c.Lift + (c.Up - Gravity * .5f * age) * age : MathF.Max(0f, 22f * rest * (1f - rest / .16f)), roll = MathF.Min(age, fly + .07f * (1f - MathF.Exp(-MathF.Max(0f, rest) * 14f)));
            uint kind = c.Key % 16u;
            Lumps.Add(new(c.Foot + c.Go * roll, lift, c.Radius, MathF.Min(age, fly + .1f) * c.Spin + kind, Math.Clamp((c.Stay + Fade - rest) / Fade, 0f, 1f), kind < 12u ? (int)(kind % 5u) : kind < 15u ? 5 + (int)(kind % 2u) : 7));
        }
    }

    /// <summary>덩이 하나와 그 그림자. 유닛 층에서 부르므로 방의 빛과 앞뒤 순서를 그대로 받는다.</summary>
    public static void DrawLump(SpriteBatch batch, Primitives prim, Texture2D sheet, Texture2D? rubble, in Lump lump, bool room)
    {
        float depth = room ? Math.Clamp((lump.Foot.Y + 1f) / 4096f, 1e-5f, 1f) : 0f;
        if (lump.Kind == Haze)
        {
            DrawHaze(batch, prim, lump, depth);
            return;
        }
        float high = Math.Clamp(lump.Lift / 40f, 0f, 1f), wide = lump.Radius * (2.9f + 1.6f * high);
        batch.Draw(prim.Light, lump.Foot.ToXna(), null, Color.Black * (.62f * lump.Alpha * (1f - .7f * high)), 0f, new XnaVector2(prim.Light.Width, prim.Light.Height) * .5f, new XnaVector2(wide / prim.Light.Width, wide * .5f / prim.Light.Height), SpriteEffects.None, depth);
        if (lump.Kind >= Stones)
        {
            if (rubble is null) return;
            int turn = (int)MathF.Round(lump.Turn / MathF.Tau * StoneTurns) & (StoneTurns - 1);
            batch.Draw(rubble, (lump.Foot - new Vector2(0f, lump.Lift + lump.Radius * .3f)).ToXna(), new Microsoft.Xna.Framework.Rectangle(turn * StoneCell, (lump.Kind - Stones) * StoneCell, StoneCell, StoneCell), Color.White * lump.Alpha, 0f,
                new XnaVector2(StoneCell * .5f), lump.Radius / StoneRadius, SpriteEffects.None, depth);
            return;
        }
        batch.Draw(sheet, (lump.Foot - new Vector2(0f, lump.Lift + lump.Radius * .35f)).ToXna(), new Microsoft.Xna.Framework.Rectangle(lump.Kind * Cell, 0, Cell, Cell), Color.White * lump.Alpha, lump.Turn, new XnaVector2(Cell * .5f), lump.Radius / CellRadius, SpriteEffects.None, depth);
    }

    // 지금 퍼진 먼지. 다 흩어졌으면 null 이다.
    private static Lump? Spread(in Puff p, float clock)
    {
        float t = (clock - p.Born) / p.Life;
        if (t is >= 1f or < -.5f) return null;
        float push = 1f - MathF.Pow(1f - MathF.Max(0f, t), 2.4f);
        return new(p.Foot + p.Go * (p.Life * .42f * push), p.Lift + p.Rise * push, p.Size + p.Grow * push, t, p.Alpha * MathF.Min(1f, t * 9f + .3f) * MathF.Pow(1f - t, 1.3f), Haze);
    }

    private static void DrawHaze(SpriteBatch batch, Primitives prim, in Lump haze, float depth) =>
        batch.Draw(prim.Light, (haze.Foot - new Vector2(0f, haze.Lift)).ToXna(), null, Color.Lerp(new Color(134, 106, 77), new Color(84, 70, 56), haze.Turn) * haze.Alpha, 0f,
            new XnaVector2(prim.Light.Width, prim.Light.Height) * .5f, new XnaVector2(haze.Radius / prim.Light.Width, haze.Radius * .66f / prim.Light.Height), SpriteEffects.None, depth);

    /// <summary>몸 앞의 먼지와 깨진 등불의 조각. 알파로 섞는 층에서 부른다.</summary>
    public void Draw(SpriteBatch batch, Primitives prim, float clock)
    {
        for (int i = _puffs.Count - 1; i >= 0; i--)
        {
            var p = _puffs[i];
            if (Spread(p, clock) is not { } haze) _puffs.RemoveAt(i);
            else if (!p.Behind) DrawHaze(batch, prim, haze, 0f);
        }
        for (int i = _shards.Count - 1; i >= 0; i--)
        {
            var s = _shards[i];
            float age = clock - s.Born, t = age / s.Life;
            if (t is >= 1f or < -4f)
            {
                _shards.RemoveAt(i);
                continue;
            }
            if (age < 0f) continue;
            float pull = s.Glass ? Gravity : SparkFall, lift = MathF.Max(1f, s.Lift + (s.Up - pull * .5f * age) * age);
            var center = s.Foot + s.Go * (lift > 1f ? age : MathF.Min(age, .5f)) - new Vector2(0f, lift);
            float left = 1f - t * t;
            if (s.Glass)
            {
                // 도는 유리는 불빛을 받을 때만 반짝인다.
                float gleam = MathF.Pow(MathF.Abs(MathF.Sin(age * 19f + s.Key % 7)), 3f);
                var dir = MathX.FromAngle(age * 15f + s.Key % 11) * 2.2f;
                BatchX.Line(batch, prim.Pixel, center - dir, center + dir, 1.3f, Color.Lerp(new Color(92, 62, 44), new Color(255, 205, 140), gleam) * left);
                continue;
            }
            if (s.Streak > 0f)
            {
                var spark = Color.Lerp(new Color(255, 226, 170), new Color(214, 92, 30), t);
                BatchX.Centered(batch, prim.Light, center, new Vector2(7f), spark * (.5f * left));
                BatchX.Line(batch, prim.Pixel, center - (s.Go - new Vector2(0f, lift > 1f ? s.Up - pull * age : 0f)) * s.Streak, center, 1.1f, spark * left);
                continue;
            }
            var ember = Color.Lerp(new Color(255, 190, 104), new Color(204, 62, 14), t);
            BatchX.Centered(batch, prim.Light, center, new Vector2(12f), ember * (.55f * left));
            BatchX.Line(batch, prim.Pixel, center - s.Go * .016f, center, 1.3f, ember * left);
        }
    }
}
