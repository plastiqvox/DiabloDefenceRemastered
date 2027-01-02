using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 문지기 기사의 칼이 지나온 자리. 휘두르는 동안 칼날의 화면 자리를 적어 두고 그 자리에서 사그라들게 그린다.
/// 기사가 돌아서거나 곧바로 다음 동작으로 넘어가도 남은 자국은 따라 돌지 않는다. 해골 대장의 미늘창도 같은 자국을 남긴다(<see cref="Swing"/>).
/// </summary>
/// <remarks>
/// 한 번 벤 자국은 세 겹이다: 날이 가른 두꺼운 바람(<see cref="KnightSlash.Band"/>, 뒤 풍경이 꺾여 비친다), 날에서 튀는 쇳가루, 바람이 부서지며 떠오르는 티끌.
/// 바람의 밝은 끝줄이 실제로 베이는 끝이다(<see cref="GateKnightBody.Keen"/>).
/// </remarks>
internal sealed class KnightTrail(GraveSweep sweep, KnightSlash slash)
{
    private enum Shape : byte { Cut, Thrust, Lash }

    /// <param name="T">지나간 때(초, 스테이지 시계).</param>
    /// <param name="Q">휘두르는 동안에서의 자리(0~1).</param>
    /// <param name="Tip">칼끝(찌르기는 그 끝의 바람까지).</param>
    /// <param name="Fan">날 끝에서 바깥으로 날 하나의 길이.</param>
    /// <param name="Go">날 끝의 빠르기(px/초).</param>
    /// <param name="Lift">바닥에서 떠 있는 높이(px).</param>
    /// <param name="Open">벽에 막히지 않았는가.</param>
    /// <param name="Seen">보이는 정도(0~1). 벤 자국은 이만큼 좁아지고 찌른 자국은 이만큼 옅어진다.</param>
    private readonly record struct Slice(float T, float Q, Vector2 Tip, Vector2 Fan, Vector2 Go, float Lift, bool Open, float Seen = 1f);

    private sealed class Swipe
    {
        public uint Key, Seed;
        public Shape Shape;
        public bool Heavy, Done;
        public float Alpha;
        /// <summary>뒤 풍경을 덜 꺾는 정도(0~1).</summary>
        public float Calm;
        /// <summary>칼이 간 쪽의 어느 옆이 바깥인가(+1·−1).</summary>
        public float Side;
        /// <summary>처음부터 끝까지 적을 칸 수.</summary>
        public int Whole;
        public readonly List<Slice> Path = new(128);
        /// <summary>칸과 칸 사이에 있는 지금의 날.</summary>
        public Slice Now;
        public float Life => Shape == Shape.Lash ? .2f : Heavy ? .52f : .40f;
    }

    // 1초를 나눈 칸 수, 자국과 티끌이 모두 사라지기까지(초)
    private const float Beat = 240f, Gone = 1.4f;
    private const float Keen = GateKnightBody.Keen / GateKnightBody.Edge;
    // 띠가 날 끝에서 안쪽과 바깥쪽으로 벌어지는 폭(날 길이에 견준 비)과, 그 폭에서 밝은 끝줄의 자리
    private const float Inside = .96f, Rim = Keen + .15f, Core = (Inside + Keen) / (Inside + Rim);
    // 칼이 도는 면을 비스듬히 볼 때와 똑바로 옆에서 볼 때 남는 바람의 두께, 찌르기의 반폭(px).
    // 정면으로 내려찍는 칼은 폭이 모두 눌리므로 더 두껍게 남긴다.
    private const float Least = 30f, Edgewise = 64f, Lance = 32f;
    // 모형 높이 하나가 화면에서 올라가는 px
    private const float Rise = GateKnightRig.Unit * .8660254f;
    private static readonly Rgb SteelLight = new(186, 208, 250);

    private readonly List<Swipe> _swipes = [];
    private readonly Stack<Swipe> _spare = new();
    private Vector2[] _inner = new Vector2[256], _outer = new Vector2[256];
    private float[] _u = new float[256], _lifts = new float[256], _powers = new float[256], _faces = new float[256];

    // ── 적기 ─────────────────────────────────────────────────

    /// <summary>지금 휘두르는 칼이 지난 자리를 적는다.</summary>
    public void Follow(WorldFrame frame, Enemy e, Vector2 origin, float alpha, float interpolation)
    {
        var action = e.Action;
        if (alpha <= 0f || !e.IsAlive || !action.Active) return;
        var move = (KnightMove)action.Stage;
        float time = action.T - (1f - interpolation) * World.Dt, clock = (frame.StageTick + interpolation) * World.Dt, stretch = action.DashLength;
        Vector2 ahead = GateKnightBody.Floor(-Vector2.UnitY, action.Dir), beside = GateKnightBody.Floor(Vector2.UnitX, action.Dir);
        float went = GateKnightBody.Way(move, time, stretch), aside = GateKnightBody.Aside(move, time, stretch);
        uint key = StableHash.Of(e.Id.Key, (uint)action.BeginTick);
        var blows = GateKnightBody.Blows(move);
        for (var n = 0; n < blows.Length; n++)
        {
            var blow = blows[n];
            Gleam(blow);
            Write(n, blow.On - .05f, blow.Off + .03f, move == KnightMove.Thrust && n == 0 ? Shape.Thrust : Shape.Cut, blow.Damage >= 1.3f);
        }
        // 바닥을 쓰는 손은 쇳빛 없이 공기만 비튼다.
        if (move == KnightMove.Sweep) Write(7, GateKnightBody.LashAt - .09f, GateKnightBody.LashAt + .17f, Shape.Lash, false);

        void Write(int n, float on, float off, Shape shape, bool heavy)
        {
            this.Write(StableHash.Of(key, (uint)n), (uint)frame.StageTick, alpha, time, on, off, shape, heavy, Cut);

            Slice Cut(float t)
            {
                var (at, fan, tip) = Edge(t);
                var (was, _, _) = Edge(t - 1f / Beat);
                bool open = frame.World.Nav.ProjectileLineClear(e.Pos, Foot(t) + GateKnightBody.Floor(new(tip.X, tip.Y), action.Dir));
                var go = (at - was) * Beat;
                // 다 뻗은 뒤 거두거나 땅에 박혀 멎는 칼은 자국에 넣지 않는다.
                if (shape == Shape.Thrust) open &= Vector2.Dot(go, fan) > 520f * fan.Length();
                else if (shape == Shape.Cut) open &= t < (on + off) * .5f || go.LengthSquared() > 420f * 420f;
                return new(clock - (time - t), Math.Clamp((t - on) / (off - on), 0f, 1f), at, fan, go, MathF.Max(0f, tip.Z) * Rise, open);
            }

            (Vector2 At, Vector2 Fan, Vector3 Tip) Edge(float t)
            {
                Vector3 hilt, tip;
                if (shape == Shape.Lash)
                {
                    var (az, reach) = GateKnightBody.Lash(t);
                    (hilt, tip) = (new(0f, 0f, 9f), GateKnightRig.Toward(az, 0f) * reach + new Vector3(0f, 0f, 3.4f));
                }
                else (hilt, tip) = GateKnightBody.Swing(move, n, t);
                var foot = Foot(t);
                Vector2 at = Screen(foot, tip), fan = at - Screen(foot, hilt);
                return (shape == Shape.Thrust ? at + fan * Keen : at, fan, tip);
            }
        }

        // 휘두르기 직전에 빛 한 줄이 날을 타고 끝으로 흐르고, 휘두르는 동안에는 날이 하얗게 단다.
        void Gleam(in KnightBlow blow)
        {
            float run = (time - blow.On + .39f) / .26f, hot = Math.Clamp((time - blow.On + .05f) / .05f, 0f, 1f) * Math.Clamp((blow.Off + .16f - time) / .14f, 0f, 1f);
            if (run is <= 0f or >= 1f && hot <= 0f) return;
            var (hilt, tip) = GateKnightBody.Blade(move, time);
            Vector2 grip = Screen(origin, hilt), edge = Screen(origin, tip) - grip;
            float lift = MathF.Max(0f, tip.Z) * Rise;
            if (run is > 0f and < 1f) slash.Fleck(grip + edge * (.05f + .95f * run), edge * .30f, 2.6f, alpha * MathF.Sin(run * MathF.PI) * (blow.Damage >= 1.3f ? 1.6f : 1.1f), lift);
            if (hot > 0f) slash.Fleck(grip + edge, edge * .94f, 3.2f, alpha * hot * .8f, lift);
        }

        Vector2 Screen(Vector2 foot, Vector3 p) => foot + GateKnightBody.Floor(new(p.X, p.Y), action.Dir) - new Vector2(0f, p.Z * Rise);

        // 나아가는 동안 지나온 발밑
        Vector2 Foot(float t) => origin - ahead * (went - GateKnightBody.Way(move, t, stretch)) - beside * (aside - GateKnightBody.Aside(move, t, stretch));
    }

    /// <summary>다른 적이 휘두르거나 내리꽂는 긴 날도 같은 자국을 남긴다(해골 대장의 미늘창).</summary>
    /// <param name="id">한 번 휘두른 것의 표시.</param>
    /// <param name="time">보이는 날의 때. 몸을 장마다 끊어 보이면 보이는 장의 때여서, 자국의 머리가 보이는 날에 붙는다.</param>
    /// <param name="on">자국이 시작하는 때. <paramref name="off"/> 에 멎는다.</param>
    /// <param name="edge">그때의 날: 지나간 때(스테이지 시계), 실제로 베이는 끝, 자루에서 그 끝까지, 바닥에서 떠 있는 높이, 벽에 막히지 않았는가, 보이는 정도(벤 자국은 폭, 찌른 자국은 세기).</param>
    /// <param name="calm">뒤 풍경을 덜 꺾는 정도(0~1). 짧은 사이로 이어 치는 날은 상대의 모습이 자국 속에서 계속 읽혀야 한다.</param>
    public void Swing(WorldFrame frame, uint id, float alpha, float time, float on, float off, bool thrust, bool heavy, float calm, Func<float, (float Clock, Vector2 Edge, Vector2 Fan, float Lift, bool Open, float Seen)> edge) =>
        // 띠의 밝은 끝줄은 날 끝보다 바깥에 놓인다. 그 줄이 실제로 베이는 끝에 오도록 당겨 둔다.
        Write(id, (uint)frame.StageTick, alpha, time, on, off, thrust ? Shape.Thrust : Shape.Cut, heavy, t => Cut(t, on, off, edge, thrust ? 0f : Keen), calm);

    private static Slice Cut(float t, float on, float off, Func<float, (float Clock, Vector2 Edge, Vector2 Fan, float Lift, bool Open, float Seen)> edge, float back)
    {
        var (at, was) = (edge(t), edge(t - 1f / Beat));
        return new(at.Clock, Math.Clamp((t - on) / (off - on), 0f, 1f), at.Edge - at.Fan * back, at.Fan, (at.Edge - was.Edge) * Beat, at.Lift, at.Open, at.Seen);
    }

    private void Write(uint id, uint tick, float alpha, float time, float on, float off, Shape shape, bool heavy, Func<float, Slice> cut, float calm = 0f)
    {
        if (time <= on || time > off + .1f) return;
        // 같은 동작을 곧바로 이으면 표시가 같다. 끝난 자국인데 아직 휘두르기 전이면 새로 벤 것이다.
        var swipe = _swipes.FindLast(s => s.Key == id && !(s.Done && time < off));
        if (swipe is null)
        {
            // 다 지나간 뒤에 처음 보면(안개 밖에서 들어온 때) 새로 만들지 않는다.
            if (time > off) return;
            swipe = _spare.TryPop(out var spare) ? spare : new Swipe();
            swipe.Path.Clear();
            (swipe.Key, swipe.Seed, swipe.Shape, swipe.Heavy, swipe.Calm, swipe.Done, swipe.Whole) = (id, StableHash.Of(id, tick), shape, heavy, calm, false, (int)((off - on) * Beat) + 1);
            float side = 0f;
            for (var i = 3; i < swipe.Whole && shape != Shape.Thrust; i += 3)
            {
                Slice a = cut(on + (i - 3) / Beat), b = cut(on + i / Beat);
                side += (b.Tip.X - a.Tip.X) * b.Fan.Y - (b.Tip.Y - a.Tip.Y) * b.Fan.X;
            }
            swipe.Side = side < 0f ? -1f : 1f;
            _swipes.Add(swipe);
        }
        if (swipe.Done) return;
        swipe.Alpha = alpha;
        for (int i; (i = swipe.Path.Count) < swipe.Whole && on + i / Beat <= time;) swipe.Path.Add(cut(on + i / Beat));
        swipe.Now = cut(MathF.Min(time, off));
        swipe.Done = time >= off;
    }

    // ── 그리기 ───────────────────────────────────────────────

    /// <summary>남은 자국을 모두 그릴 것에 보탠다. 화면마다 한 번 부른다.</summary>
    public void Show(WorldFrame frame, float clock)
    {
        for (var i = _swipes.Count - 1; i >= 0; i--)
        {
            var s = _swipes[i];
            float age = clock - s.Now.T;
            if (age is < -.2f or > Gone)
            {
                _spare.Push(s);
                _swipes.RemoveAt(i);
                continue;
            }
            Bands(s, clock);
            if (s.Shape == Shape.Lash) continue;
            Sparks(s, clock);
            Motes(s, clock);
            Lights(frame, s, clock);
        }
    }

    private static float Ease(float from, float to, float x)
    {
        x = Math.Clamp((x - from) / (to - from), 0f, 1f);
        return x * x * (3f - 2f * x);
    }

    // 네 점을 지나는 매끄러운 줄에서 가운데 두 점 사이
    private static Vector2 Round(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float q) =>
        b + (c - a + (2f * a - 5f * b + 4f * c - d + (3f * (b - c) + d - a) * q) * q) * (.5f * q);

    // 찌른 자리에는 칼을 통째로 감싼 창 모양의 바람이 남는다. 지나온 끝만 이으면 짧은 조각이 된다.
    private void Spear(Swipe s, float clock)
    {
        const int parts = 28;
        int first = -1, last = -1;
        for (var i = 0; i <= s.Path.Count; i++)
        {
            if (!(i < s.Path.Count ? s.Path[i] : s.Now).Open) continue;
            if (first < 0) first = i;
            last = i;
        }
        if (last <= first) return;
        Slice from = s.Path[first], to = last < s.Path.Count ? s.Path[last] : s.Now;
        Vector2 rear = from.Tip - from.Fan * (.85f + Keen), whole = to.Tip - rear;
        float length = whole.Length(), left = 1f - Math.Clamp((clock - to.T) / .26f, 0f, 1f), seed = StableHash.ToUnit(s.Seed) * 60f;
        if (left <= 0f || length < 30f) return;
        Span<Vector2> middle = stackalloc Vector2[parts + 1];
        var side = new Vector2(-whole.Y, whole.X) / length;
        for (var hand = -1; hand <= 1; hand += 2)
        {
            for (var k = 0; k <= parts; k++)
            {
                float q = k / (float)parts, wide = q < .74f ? MathF.Pow(MathF.Sin(q / .74f * MathF.PI * .5f), 1.25f) : MathF.Sqrt(MathF.Max(0f, 1f - (q - .74f) * (q - .74f) / .0676f));
                middle[k] = rear + whole * q;
                _inner[k] = middle[k] + side * (hand * (.6f + Lance * wide * MathF.Pow(left, .3f)));
                _u[k] = MathF.Min(.965f, left * (.36f + .64f * q));
                (_lifts[k], _powers[k], _faces[k]) = (float.Lerp(from.Lift, to.Lift, q), Ease(0f, .22f, q) * float.Lerp(from.Seen, to.Seen, q), .30f);
            }
            slash.Band(_inner.AsSpan(0, parts + 1), middle, _u.AsSpan(0, parts + 1), _lifts.AsSpan(0, parts + 1), _powers.AsSpan(0, parts + 1), _faces.AsSpan(0, parts + 1), s.Alpha * (s.Heavy ? 1.2f : 1f), 1f, seed + hand, calm: s.Calm);
        }
    }

    // 벽에 막힌 자리에서 끊어 가며 띠를 잇는다.
    private void Bands(Swipe s, float clock)
    {
        if (s.Shape == Shape.Thrust)
        {
            Spear(s, clock);
            return;
        }
        bool lash = s.Shape == Shape.Lash;
        var (inside, rim) = lash ? (.60f, .17f) : (Inside, Rim);
        float life = s.Life, seed = StableHash.ToUnit(s.Seed) * 60f;
        int count = 0;
        // 지금 잇는 띠의 마지막 칸이 적힌 때, 그 띠가 막힌 자리 뒤에서 다시 시작했는가
        float newest = 0f;
        bool torn = false;
        for (var i = 0; i <= s.Path.Count; i++)
        {
            var p = At(i);
            if (clock - p.T >= life) continue;
            if (!p.Open)
            {
                Flush();
                torn = true;
                continue;
            }
            // 한 칸에 멀리 간 빠른 칼은 사이를 둥글게 채운다. 곧게 이으면 테두리가 각져 보인다.
            if (count > 0)
            {
                Slice from = At(i - 1), before = At(Math.Max(0, i - 2)), after = At(Math.Min(s.Path.Count, i + 1));
                int parts = Math.Clamp((int)(Vector2.Distance(from.Tip, p.Tip) / 6f), 1, 8);
                for (var k = 1; k < parts; k++)
                {
                    float q = k / (float)parts;
                    Add(new(float.Lerp(from.T, p.T, q), float.Lerp(from.Q, p.Q, q), Round(before.Tip, from.Tip, p.Tip, after.Tip, q),
                        Round(before.Fan, from.Fan, p.Fan, after.Fan, q), default, float.Lerp(from.Lift, p.Lift, q), true, float.Lerp(from.Seen, p.Seen, q)), Heading(i - 1 + q));
                }
            }
            Add(p, Heading(i));
        }
        Flush();

        Slice At(int i) => i < s.Path.Count ? s.Path[i] : s.Now;

        // 앞뒤 몇 칸에 걸쳐 본, 칼이 간 쪽
        Vector2 Heading(float i)
        {
            int k = (int)i;
            var one = At(Math.Min(s.Path.Count, k + 4)).Tip - At(Math.Max(0, k - 4)).Tip;
            var two = At(Math.Min(s.Path.Count, k + 5)).Tip - At(Math.Max(0, k - 3)).Tip;
            var go = Vector2.Lerp(one, two, i - k);
            return go / MathF.Max(1e-3f, go.Length());
        }

        void Add(in Slice p, Vector2 go)
        {
            float age = (clock - p.T) / life;
            // 처음은 뾰족하게 벌어지고, 오래된 자리는 안쪽부터 사그라든다. 밝은 끝줄은 그때 베인 끝에 그대로 머문다.
            float swell = lash ? 1f : (.15f + .85f * Ease(0f, .26f, p.Q)) * (1f - .40f * Ease(.80f, 1f, p.Q)) * p.Seen, width = MathF.Pow(1f - MathF.Max(0f, age), lash ? .55f : .26f) * swell, edge = lash ? 0f : Keen;
            if (count == _inner.Length)
            {
                int more = count * 2;
                Array.Resize(ref _inner, more);
                Array.Resize(ref _outer, more);
                Array.Resize(ref _u, more);
                Array.Resize(ref _lifts, more);
                Array.Resize(ref _powers, more);
                Array.Resize(ref _faces, more);
            }
            Vector2 at = p.Tip + p.Fan * edge, fan = p.Fan, side = new Vector2(-go.Y, go.X);
            if (!lash)
            {
                // 칼이 도는 면을 옆에서 보면 훑은 폭이 선으로 눌린다. 바람에는 두께가 있으므로 칼이 간 쪽의 옆으로 벌려 둔다.
                float flat = Vector2.Dot(fan, side), thick = float.Lerp(Edgewise, Least, Ease(12f, 60f, MathF.Abs(flat))), lean = flat + .4f * thick * s.Side;
                fan += side * (lean / MathF.Sqrt(lean * lean + thick * thick * .1f) * MathF.Sqrt(lean * lean + thick * thick) - flat);
                _faces[count] = float.Lerp(.5f, 1f, Ease(6f, 52f, MathF.Abs(flat)));
            }
            (_inner[count], _outer[count]) = (at - fan * ((inside + edge) * width), at + fan * ((rim - edge) * width));
            _u[count] = 1f - Math.Clamp(age, 0f, 1f);
            _powers[count] = Ease(0f, .10f, p.Q);
            _lifts[count++] = p.Lift;
            newest = p.T;
        }

        void Flush()
        {
            if (count >= 2 && !lash)
            {
                Point();
                // 베기 시작한 끝은 길게 뾰족해진다. 짧게 오므리면 넓은 띠가 비스듬히 잘린 것처럼 보인다.
                Taper(torn ? 110f : 150f, false, torn ? 1f : 3f);
            }
            if (count >= 2)
            {
                if (lash) sweep.Bend(_inner.AsSpan(0, count), _outer.AsSpan(0, count), _u.AsSpan(0, count), s.Alpha * 1.6f);
                else slash.Band(_inner.AsSpan(0, count), _outer.AsSpan(0, count), _u.AsSpan(0, count), _lifts.AsSpan(0, count), _powers.AsSpan(0, count), _faces.AsSpan(0, count), s.Alpha * (s.Heavy ? 1.2f : 1f), Core, seed, calm: s.Calm);
            }
            count = 0;
        }

        // 날이 떠난 뒤에는 자국의 끝을 뾰족하게 오므린다. 나무나 벽에 막힌 자리는 날이 이미 지나갔으므로
        // 휘두르는 동안에도 바로, 더 길게 흐려지며 오므라든다. 그러지 않으면 반듯하게 잘린 단면이 남는다.
        void Point()
        {
            float gone = clock - newest;
            if (newest >= s.Now.T) Taper(64f * Ease(0f, .10f, gone), true, 5f);
            else Taper(84f * Ease(-.03f, .07f, gone), true, 1f);
        }

        // 띠의 한쪽 끝을 밝은 끝줄로 모은다. fade 가 클수록 끝까지 밝다.
        void Taper(float tip, bool end, float fade)
        {
            if (tip < 1f) return;
            float far = 0f;
            Vector2 last = default;
            for (var k = 0; k < count && far < tip; k++)
            {
                int i = end ? count - 1 - k : k;
                var edge = Vector2.Lerp(_inner[i], _outer[i], Core);
                if (k > 0) far += Vector2.Distance(edge, last);
                last = edge;
                float q = Math.Clamp(far / tip, 0f, 1f), open = end ? MathF.Sqrt(q) : q * (2f - q);
                (_inner[i], _outer[i]) = (Vector2.Lerp(edge, _inner[i], open), Vector2.Lerp(edge, _outer[i], open));
                _powers[i] *= Math.Clamp(q * fade, 0f, 1f);
            }
        }
    }

    // 날에서 떨어져 날아가는 쇳가루. 땅을 스친 자리에서 더 높이 튄다.
    private void Sparks(Swipe s, float clock)
    {
        const float fall = 330f;
        int many = s.Heavy ? 48 : 28;
        for (uint j = 0; j < many; j++)
        {
            uint key = StableHash.Of(s.Seed, 5u, j);
            float R(uint salt) => StableHash.ToUnit(StableHash.Of(key, salt));
            int born = (int)(s.Whole * (.16f + .80f * R(1)));
            if (born >= s.Path.Count) continue;
            var p = s.Path[born];
            float age = clock - p.T, life = .18f + .52f * R(2) * R(3);
            if (!p.Open || age <= 0f || age >= life) continue;
            bool scraped = p.Lift < 1.2f * Rise;
            var speed = p.Go * (.08f + .26f * R(6) * R(6)) + p.Fan * (1.1f * R(11)) + new Vector2((R(7) - .5f) * 150f, -(scraped ? 70f + 190f * R(8) : 20f + 80f * R(8)));
            // 가벼운 가루일수록 금세 느려진다.
            float drag = 1.5f + 3.5f * R(12), went = (1f - MathF.Exp(-drag * age)) / drag;
            var at = p.Tip + p.Fan * (.10f - .55f * R(4) * R(5)) + speed * went + new Vector2(0f, fall * .5f * age * age);
            var now = speed * MathF.Exp(-drag * age) + new Vector2(0f, fall * age);
            float left = 1f - age / life, big = R(9);
            slash.Fleck(at, now * .018f + Vector2.Normalize(now + new Vector2(1e-3f, 0f)) * 1.8f, .8f + 1.8f * big * big, s.Alpha * p.Seen * MathF.Sqrt(left) * (.7f + 1.4f * R(10)), p.Lift);
        }
    }

    // 띠가 부서지며 생긴 티끌. 휘두른 바람에 실려 흐르다 떠오르며 깜박이고 꺼진다.
    private void Motes(Swipe s, float clock)
    {
        int many = s.Heavy ? 40 : 24;
        for (uint j = 0; j < many; j++)
        {
            uint key = StableHash.Of(s.Seed, 23u, j);
            float R(uint salt) => StableHash.ToUnit(StableHash.Of(key, salt));
            int born = (int)(s.Whole * (.08f + .92f * R(1)));
            if (born >= s.Path.Count) continue;
            var p = s.Path[born];
            float age = clock - p.T - .04f - .14f * R(2), life = .30f + .85f * R(3) * R(4);
            if (!p.Open || age <= 0f || age >= life) continue;
            float slow = 1f - MathF.Exp(-5f * age), turn = 3f + 5f * R(5), phase = R(6) * 6.28f, swing = 5f + 9f * R(7), climb = 8f + 26f * R(8);
            var at = p.Tip + p.Fan * (Keen + .06f - .62f * R(9) * R(9)) + p.Go * (.012f + .034f * R(10)) * slow + new Vector2(MathF.Sin(phase + turn * age) - MathF.Sin(phase), 0f) * swing - new Vector2(0f, climb * age);
            var now = p.Go * (.012f + .034f * R(10)) * 5f * (1f - slow) + new Vector2(MathF.Cos(phase + turn * age) * turn * swing, -climb);
            float left = 1f - age / life, blink = .55f + .45f * MathF.Sin(phase + age * (16f + 22f * R(11))), big = R(12);
            slash.Fleck(at, now * .012f + Vector2.Normalize(now + new Vector2(1e-3f, 0f)) * 1.3f, .7f + 1.3f * big * big * big, s.Alpha * p.Seen * left * blink * Math.Clamp(age * 20f, 0f, 1f) * (.5f + 1.1f * R(13)), p.Lift);
        }
    }

    // 날과 함께 달리는 빛, 그 뒤에 남는 여린 빛
    private static void Lights(WorldFrame frame, Swipe s, float clock)
    {
        float gone = Math.Clamp((clock - s.Now.T) / .22f, 0f, 1f), much = s.Heavy ? 1.25f : .95f;
        Put(s.Now, s.Heavy ? 150f : 122f, (1f - gone) * (1f - gone) * much);
        for (var i = 1; i <= 2; i++)
        {
            int k = s.Path.Count - 1 - (int)(s.Whole * .3f * i);
            if (k <= 0) break;
            float age = Math.Clamp((clock - s.Path[k].T) / (s.Life * .8f), 0f, 1f);
            Put(s.Path[k], 105f, (1f - age) * (1f - age) * .5f * much);
        }

        void Put(in Slice p, float radius, float power)
        {
            if (p.Open && power > .02f) frame.ShortLights.Add(new PointLight(p.Tip + new Vector2(0f, p.Lift), radius, SteelLight, s.Alpha * power, p.Lift));
        }
    }
}
