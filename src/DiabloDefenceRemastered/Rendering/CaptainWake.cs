using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Rectangle = Microsoft.Xna.Framework.Rectangle;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 해골 대장이 지나온 자리(2027-01-01): 문이 된 기사의 칼과 같은 굵은 유리 띠로 남는 미늘창의 궤적(<see cref="KnightTrail"/>), 내려앉거나 벽에 부딪힐 때의 먼지와 돌, 대답의 외침에 밀리는 공기, 부하 셋을 끌고 메치는 사슬.
/// 깃대를 뽑은 뒤에는 몸보다 무거운 종이 끌리고 박히고 뽑히는 장마다, 발을 구르는 장마다 바닥이 깎이고 튄다(<see cref="CaptainBody.Work"/>).
/// 몸은 1/15초마다 끊어 보이지만 궤적은 그 사이의 날을 이어 그린다. 모두 보이는 것뿐이고 판정은 <see cref="Captain"/> 이 한다.
/// </summary>
internal sealed class CaptainWake
{
    private sealed class Track
    {
        public uint Key;
        public int Begin, Shown = -1;                                              // 시작한 틱, 마지막에 보인 장
        public byte Stage;
        public int Blow;
        public float Was;
        public bool Seen;
        public readonly List<(float Clock, Vector2 Foot, float Lift)> Path = [];    // 지나온 발 자리(오래된 쪽부터)
        public readonly List<(float Clock, PointLight Light)> Flares = [];          // 잦아드는 번뜩임
        public Vector2 Struck;                                                     // 튀어 찍은 종이 닿은 자리
    }

    // 사슬에 끌리거나 휘둘리는 부하
    private sealed class Load
    {
        public uint Key;
        public float Down, Clock, Until = float.MinValue;      // 쓰러진 몫(0~1), 마지막으로 본 때, 이때까지 눕혀 둔다
        public Vector2 Dust;                                   // 마지막으로 먼지를 낸 자리
        public bool Seen;
        public float High, Sink;                               // 바닥에서 뜬 높이(px)와 놓쳐서 떨어지는 빠르기
        // 메쳐지는 동안: 떨어진 때부터 센 초, 도끼를 놓친 때, 앞으로 기운 각과 그 빠르기, 걸린 턱의 자리와 빠르기(바닥 둘, 높이)
        public float Since = float.NaN, Stop = float.MaxValue, Pitch, Spin;
        public Vector3 Hook, Pace;
        public Rope? Chain;
    }

    /// <summary>마디마다 무게가 있는 사슬. 두 끝은 대장의 손과 부하의 턱에 매이고 나머지는 떨어지고 늦게 따라오고 바닥에 눕는다. 자리는 (바닥 가로, 바닥 깊이, 높이).</summary>
    private sealed class Rope
    {
        public const int Joints = 30;
        public readonly Vector3[] At = new Vector3[Joints + 1], Was = new Vector3[Joints + 1];
        public float Clock = float.MinValue, Length;

        public void Step(Vector3 from, Vector3 to, float clock, bool flies, bool pulled)
        {
            float far = Vector3.Distance(from, to);
            if (clock - Clock is > .2f or < 0f)
            {
                Length = far * 1.04f;
                for (int i = 0; i <= Joints; i++) At[i] = Was[i] = Vector3.Lerp(from, to, i / (float)Joints);
                Clock = clock;
                return;
            }
            const float h = 1f / 240f;
            var (head, tail) = (At[0], At[Joints]);
            int steps = (int)MathF.Round((clock - Clock) / h);
            for (int n = 1; n <= steps; n++)
            {
                float u = n / (float)steps, want = Vector3.Distance(Vector3.Lerp(head, from, u), Vector3.Lerp(tail, to, u));
                // 어깨에 감아 둔 사슬이 날아가는 만큼 풀리고, 떨어진 뒤에는 남은 길이가 바닥에 처진다. 챌 때는 팽팽히 감긴다.
                float goal = want * (pulled ? 1.002f : flies ? 1.05f : 1.13f);
                Length = MathF.Max(want * 1.001f, Length + (goal - Length) * (1f - MathF.Exp(-h * (goal > Length ? 26f : 15f))));
                for (int i = 1; i < Joints; i++)
                {
                    var v = (At[i] - Was[i]) * (At[i].Z <= 1.6f ? .93f : .9965f);
                    Was[i] = At[i];
                    At[i] += v + new Vector3(0f, 0f, -980f * h * h);
                }
                At[0] = Vector3.Lerp(head, from, u);
                At[Joints] = Vector3.Lerp(tail, to, u);
                float link = Length / Joints;
                for (int k = 0; k < 24; k++)
                    for (int j = 0; j < Joints; j++)
                    {
                        int i = (k & 1) == 0 ? j : Joints - 1 - j;
                        var d = At[i + 1] - At[i];
                        float l = d.Length();
                        if (l <= link) continue;
                        d *= (l - link) / l;
                        if (i == 0) At[1] -= d;
                        else if (i == Joints - 1) At[i] += d;
                        else
                        {
                            At[i] += d * .5f;
                            At[i + 1] -= d * .5f;
                        }
                    }
                for (int i = 1; i < Joints; i++) At[i].Z = MathF.Max(1.5f, At[i].Z);
            }
            if (steps > 0) Clock = clock;
        }

        public (Vector2 Foot, float High) Sample(float u)
        {
            float s = Math.Clamp(u, 0f, 1f) * Joints;
            int i = Math.Min(Joints - 1, (int)s);
            var p = Vector3.Lerp(At[i], At[i + 1], s - i);
            return (new(p.X, p.Y / FacingMath.IsoYScale), p.Z);
        }
    }

    private const int Scrapes = 7, Torn = 6;         // 끌어 쓸기에서 종이 바닥을 긁는 횟수와 한 번에 뜯겨 나가는 바닥돌
    private const float F = CaptainBody.F, Kept = .7f, Flared = .13f;
    private const float Clear = .78f;          // 유리 띠가 뒤 풍경을 덜 꺾는 정도. 가까이서 여러 번 이어 베므로 띠 속의 주인공이 여럿으로 갈라지지 않게 한다
    private static readonly Rgb Scorched = new(226, 150, 96);
    private static readonly Vector3 Grip = new(0f, 0f, 38f);     // 미늘창의 앞손 바로 위. 여기부터 창끝까지가 자국을 남긴다
    private readonly List<Track> _tracks = [];
    private readonly List<Load> _loads = [];
    private World? _world;

    /// <summary>프레임마다 한 번, 적을 그리기 전에 부른다.</summary>
    public void Begin(World world)
    {
        if (!ReferenceEquals(_world, world))
        {
            _world = world;
            _tracks.Clear();
            _loads.Clear();
        }
        _tracks.RemoveAll(t => !t.Seen);
        foreach (var t in _tracks) t.Seen = false;
        _loads.RemoveAll(l => !l.Seen);
        foreach (var l in _loads) l.Seen = false;
    }

    /// <summary>한 대장의 지금 동작에서 새로 생긴 것을 적는다.</summary>
    public void Follow(WorldFrame frame, Enemy e, Vector2 origin, float lift, float alpha, float interpolation, IsellaRig rig, GraveSweep sweep, GraveDirtArt dirt)
    {
        float clock = (frame.StageTick + interpolation) * World.Dt, zoom = e.Def.Scale;
        var track = _tracks.Find(t => t.Key == e.Id.Key);
        if (track is null) _tracks.Add(track = new() { Key = e.Id.Key, Begin = -1 });
        track.Seen = true;
        if (track.Path.Count == 0 || clock > track.Path[^1].Clock) track.Path.Add((clock, origin, lift));
        track.Path.RemoveAll(p => p.Clock < clock - Kept);
        track.Flares.RemoveAll(f => clock - f.Clock > Flared);
        foreach (var (born, light) in track.Flares) frame.ShortLights.Add(light with { Intensity = light.Intensity * MathF.Pow(1f - (clock - born) / Flared, 2f) });

        var a = e.Action;
        bool acting = Captain.Acting(e, out var stage);
        float now = a.T - (1f - interpolation) * World.Dt, strike = Captain.Windup(a), to = a.T - strike;
        int column = FacingMath.ToColumn(acting ? a.Dir : e.Facing, IsellaRig.Directions), before = track.Shown, shown = CaptainBody.Frame(e, frame.World.Tick - 1);
        uint seed = StableHash.Of(e.Id.Key, (uint)a.BeginTick, stage);
        track.Shown = shown;
        foreach (var id in Captain.Slot(e).Men)
            if (frame.World.Enemies.TryGet(id, out var man) && man.IsAlive && man.Life == LifeState.Active) Haul(man);
        if (alpha <= 0f) return;
        if (before >= 0 && CaptainBody.Work(before, shown) is not CaptainBody.Toil.None and var toil) Labour(toil);
        if (!acting) return;
        if (track.Begin != a.BeginTick || track.Stage != stage || track.Blow != a.Count)
            // 안개 밖에서 들어온 동작은 지나간 것을 몰아서 터뜨리지 않는다.
            (track.Begin, track.Stage, track.Blow, track.Was) = (a.BeginTick, stage, a.Count, now < .1f ? -1f : now);
        float was = track.Was;
        track.Was = now;
        bool Passed(float at) => was < at && at <= now;
        bool Open(Vector2 foot) => frame.World.Nav.ProjectileLineClear(e.Pos, foot);

        switch (stage)
        {
            case Captain.Cut:
                int blows = Math.Max(1, (int)a.Sub);
                if (a.Count > 0) Cleave(a.Count - 1, a.T, now);              // 앞 타의 끝 자세가 남아 있는 동안
                Cleave(a.Count, to, now - strike);
                // 마지막 타는 두 장 뒤에 바닥에 박혀 멎는다.
                void Cleave(int blow, float at, float time) => Carve((uint)blow, CaptainBody.Swing(blow, blows), at, time, -2.8f, blow == blows - 1 ? 2f : 2.8f, blow == blows - 1);
                break;
            case Captain.Nail:
                Carve(0, CaptainBody.Nail, to, now - strike, -2.6f, 0f, true, thrust: true);
                if (Passed(Captain.NailLock)) Kick(origin, 7, 46f);
                if (Passed(strike) && Open(a.Point)) Slam(a.Point, 1f);
                break;
            case Captain.Slam:
                if (Passed(2f * F)) Kick(origin + Gravedigger.OnFloor(a.Dir, 8f), 4, 30f);              // 미늘창을 옆에 꽂는다
                foreach (ref readonly var thrown in Captain.Slot(e).Throws.AsSpan())
                {
                    if (!thrown.Held) continue;
                    if (Passed(thrown.Fall)) Slam(thrown.Land, 1.15f);
                    if (thrown.Armed && Passed(thrown.Fall + Captain.AxeCut + .02f)) Kick(thrown.Land + Gravedigger.OnFloor(thrown.Face, 30f), 4, 34f);
                }
                break;
            case Captain.Spring:
                if (Passed(Captain.SpringLock)) Kick(origin, 6, 40f);
                if (Passed(strike) && Open(a.Point)) Slam(a.Point, 1.25f);
                if (Passed(strike + .01f))
                {
                    var (at, go) = Point(CaptainBody.Vault, .5f);
                    Crush(at, go, 1.35f);
                    Shatter(a.Point, go, 30, Captain.SpringRadius, .25f);
                    Lip(at);
                    track.Struck = at;
                }
                // 막힌 종의 울림이 바닥을 타고 번진다. 피해는 없다.
                for (int i = 0; i < Ripples; i++)
                    if (Passed(strike + .05f + i * .05f) && track.Struck != default) Ripple(track.Struck, Captain.SpringRadius + 60f * i / (Ripples - 1f), (uint)i);
                break;
            case Captain.Sweep:
                for (int i = 0; i < Scrapes; i++)
                    if (Passed(strike + Scraped(i) * F)) Scrape(i);
                if (Passed(strike + Captain.SweepBite) && Point(CaptainBody.Drag, 2.6f) is var bite)
                {
                    Crush(bite.Foot, bite.Go, 1f);
                    Shatter(bite.Foot, bite.Go, 16, 52f, .8f);
                    Lip(bite.Foot);
                }
                if (Passed(strike + Captain.RubbleAfter)) Patter();
                break;
            case Captain.Wall:
                if (Passed(0f)) Kick(origin + Gravedigger.OnFloor(a.Dir, 24f), 6, 46f);              // 몸이 먼저 부딪히고 종은 두 장 뒤에 벽을 친다
                break;
            case Captain.Answer:
                Shout();
                for (int i = 1; i <= 3; i++)
                    if (Passed(Captain.NailEvery * i)) Wrench((uint)i);
                break;
        }

        // ── 끌리는 부하 ──────────────────────────────────────

        // 제 발로 가지 않고 사슬이 당겨 옮긴 만큼이면 무릎부터 꺾여 엎드리고, 놓이면 천천히 일어난다.
        void Haul(Enemy man)
        {
            var load = _loads.Find(l => l.Key == man.Id.Key);
            if (load is null) _loads.Add(load = new() { Key = man.Id.Key, Clock = clock, Dust = man.Pos });
            load.Seen = true;
            bool called = acting && stage == Captain.Bell;
            int chain = acting && stage == Captain.Slam ? Captain.Chain(Captain.Slot(e), man.Id) : -1;
            float step = Math.Clamp(clock - load.Clock, 0f, .1f);
            load.Clock = clock;
            // 들고 있던 사슬이 끊기거나 놓이면 그 높이에서부터 떨어진다.
            if (man.Aloft > 0f) (load.High, load.Sink) = (CaptainBody.Carried * man.Aloft, 0f);
            else if (load.High > 0f)
            {
                load.Sink += 980f * step;
                load.High = MathF.Max(0f, load.High - load.Sink * step);
            }
            if (load.High > 0f || !called && Gravedigger.Ground(man.Pos - man.PrevPos - man.Vel * World.Dt).Length() > Pulled * World.Dt) load.Until = clock + .1f;
            if (chain >= 0 && Captain.Slot(e).Throws[chain].Held) Tumble(load, man, chain, step);
            else (load.Since, load.Chain) = (float.NaN, null);
            load.Down = Math.Clamp(load.Down + (clock < load.Until ? step / FallTime : -step / (RiseTime * (.8f + .3f * Math.Max(0, chain)))), 0f, 1f);          // 셋이 한꺼번에 일어서지 않는다
            // 바닥을 긁고 온 길을 따라 흙먼지가 낮게 남는다.
            var go = man.Pos - load.Dust;
            float far = Gravedigger.Ground(go).Length();
            bool scrapes = load.Down > .25f && load.High <= 5.5f && far <= 90f;
            if (scrapes && far < 13f) return;
            if (!scrapes || alpha <= 0f)
            {
                load.Dust = man.Pos;
                return;
            }
            uint salt = StableHash.Of(man.Id.Key, (uint)(clock * 60f));
            for (uint i = 0; i < 3; i++)
            {
                float k = StableHash.ToUnit(StableHash.Of(salt, i)), side = StableHash.ToUnit(StableHash.Of(salt, i, 1u)) - .5f;
                var foot = Vector2.Lerp(load.Dust, man.Pos, (i + k) / 3f) + new Vector2(side * 14f, side * 5f);
                dirt.Dust(clock, foot, go * .5f + new Vector2(side * 22f, 0f), 1f, 6f, 10f, 21f, .34f + .16f * k, .34f * alpha, foot.Y < man.Pos.Y - 2f);
                if (i == 0) dirt.Drop(clock, foot, go * .9f + new Vector2(side * 60f, 0f), 1f, 40f + 50f * k, 1.1f + 1.2f * k, .22f, StableHash.Of(salt, 2u));
            }
            load.Dust = man.Pos;
        }

        // 날아가는 몸은 턱에 매달린 추다. 턱이 빨라지고 느려지는 만큼 다리가 밀리고, 도끼를 든 자세로 버티는 힘이 되잡는다.
        void Tumble(Load load, Enemy man, int chain, float step)
        {
            ref readonly var thrown = ref Captain.Slot(e).Throws[chain];
            var at = Vector2.Lerp(man.PrevPos, man.Pos, interpolation);
            var hook = new Vector3(at.X, at.Y * FacingMath.IsoYScale, load.High * man.Def.Scale + JawHeight);
            bool fresh = float.IsNaN(load.Since);
            float since = load.Since = now - thrown.Fall;
            if (fresh) (load.Hook, load.Pace, load.Pitch, load.Spin, load.Stop) = (hook, default, 0f, 0f, float.MaxValue);
            // 내려찍기가 맞았거나 벽에 걸려 도끼를 놓치면 그때부터 일어서지 못한다.
            if (!thrown.Armed && load.Stop == float.MaxValue && since < Captain.AxeCut + .2f)
                load.Stop = MathF.Max(since, Captain.Slot(e).Wrecked && since < .05f ? 0f : .20f);
            if (fresh || step <= 0f) return;
            var pace = (hook - load.Hook) / step;
            var push = (pace - load.Pace) / step;
            (load.Hook, load.Pace) = (hook, pace);
            if (since < -Captain.SlamToss) { (load.Pitch, load.Spin) = (.62f, 0f); return; }
            var ahead = Gravedigger.Ground(thrown.Face);
            float fore = Vector2.Dot(new Vector2(push.X, push.Y), MathX.NormalizeOr(ahead, Vector2.UnitX)), up = push.Z;
            const float limit = 5200f;
            float shove = Math.Clamp(fore * MathF.Cos(load.Pitch) - up * MathF.Sin(load.Pitch), -limit, limit) / 46f * .10f;
            // 끌려 오를 때는 앞으로 채이고, 머리 위에서는 도끼를 들며 뒤로 젖혔다가, 내려찍으며 앞으로 접힌다.
            float want = since < -.31f ? .45f : since < -.10f ? -.36f : since < .07f ? .40f : since < .2f ? .10f : since < .54f ? -.16f : since < .72f ? .18f : 0f, hold = since < 0f ? 21f : 26f;
            for (int i = 0; i < 4; i++)
            {
                float h = step / 4f;
                load.Spin += ((want - load.Pitch) * hold * hold - 2f * .42f * hold * load.Spin + shove) * h;
                load.Pitch = Math.Clamp(load.Pitch + load.Spin * h, -.62f, .8f);
            }
        }

        // ── 궤적 ─────────────────────────────────────────────

        // 미늘창이 훑거나 내리꽂힌 자리. at: 보이는 장의 시각, time: 지금 시각(둘 다 치는 순간이 0), on~off: 자국을 남기는 장
        void Carve(uint blow, MordenBody.Clip clip, float at, float time, float on, float off, bool heavy, bool thrust = false)
        {
            float seen = clip.From + (clip.At(at) - clip.Start) * F;
            sweep.Knight.Swing(frame, StableHash.Of(seed, blow), alpha, seen, on * F, off * F, thrust, heavy, Clear, t =>
            {
                // 보이는 날에 붙은 머리는 식지 않고, 지나온 자리만 시계를 따라 사그라든다.
                float then = t < seen ? clock - (time - t) : clock;
                var (near, far, high) = Edge(clip, (t - clip.From) / F);
                var (foot, up) = Back(track, then, origin, lift);
                float ground = far.Y + high;
                // 몸 뒤로 돌아간 날은 띠를 좁혀 등을 덮지 않고, 내리꽂는 날은 떨어질수록 짙어져 몸을 가리지 않는다.
                float behind = Math.Clamp((-ground - 4f) / 14f, 0f, 1f) * Smooth((98f * zoom - MathF.Abs(far.X)) / (84f * zoom));
                return (then, foot + far - new Vector2(0f, up), far - near, high + up, Open(foot + new Vector2(far.X, ground)), thrust ? .08f + .87f * Math.Clamp((t / F - on) / (off - on), 0f, 1f) : 1f - .72f * behind);
            });
        }

        // 장과 장 사이의 날: 앞뒤 네 장을 지나는 매끄러운 줄로 잇는다.
        (Vector2 Near, Vector2 Far, float Lift) Edge(MordenBody.Clip clip, float s)
        {
            int k = Math.Clamp((int)MathF.Floor(s), 0, clip.Count - 1);
            float q = s - k;
            Span<CaptainFleshArt.Spot> near = stackalloc CaptainFleshArt.Spot[4], far = stackalloc CaptainFleshArt.Spot[4];
            for (int i = 0; i < 4; i++)
            {
                var bone = rig.Frame(clip.Start + Math.Clamp(k - 1 + i, 0, clip.Count - 1))[CaptainBody.Halberd];
                (near[i], far[i]) = (CaptainFleshArt.Place(bone, Grip, column, zoom), CaptainFleshArt.Place(bone, CaptainBody.Tip, column, zoom));
            }
            return (new(Round(near[0].At.X, near[1].At.X, near[2].At.X, near[3].At.X, q), Round(near[0].At.Y, near[1].At.Y, near[2].At.Y, near[3].At.Y, q)),
                new(Round(far[0].At.X, far[1].At.X, far[2].At.X, far[3].At.X, q), Round(far[0].At.Y, far[1].At.Y, far[2].At.Y, far[3].At.Y, q)),
                MathF.Max(0f, Round(far[0].Lift, far[1].Lift, far[2].Lift, far[3].Lift, q)));
        }

        // ── 먼지와 돌 ────────────────────────────────────────

        float Unit(uint i, uint salt) => StableHash.ToUnit(StableHash.Of(seed, i, StableHash.Of(salt, (uint)(clock * 60f))));

        // 몸에 가려질 자리의 불꽃은 몸 위로 비치지 않게 만들지 않는다.
        void Spark(Vector2 foot, Vector2 go, float lift, float up, float life, uint i)
        {
            if (foot.Y < origin.Y - 2f && MathF.Abs(foot.X - origin.X) < 20f * zoom && lift < 90f) return;
            dirt.Spark(clock, foot, go, lift, up, life, StableHash.Of(seed, i, (uint)(clock * 60f)));
        }

        void Flash(Vector2 at, float radius, Rgb color, float power, float high)
        {
            var light = new PointLight(at, radius, color, power * alpha, high);
            frame.ShortLights.Add(light);
            track.Flares.Add((clock, light));
        }

        // 발을 구른 자리
        void Kick(Vector2 foot, uint count, float push, bool back = false)
        {
            for (uint i = 0; i < count; i++)
            {
                var way = MathX.FromAngle(i * 2.4f + 6f * Unit(i, 1)) * new Vector2(1f, .5f);
                if (back) way = way * .5f - a.Dir * .8f;
                dirt.Dust(clock, foot + way * 5f, way * (push * (.7f + .6f * Unit(i, 2))), 2f, 9f, 13f, 20f, .34f + .1f * Unit(i, 3), .34f * alpha, foot.Y + way.Y * 5f < origin.Y - 2f);
                if (i % 2 == 0) dirt.Drop(clock, foot + way * 4f, way * (push * 1.1f), 1f, 50f + 60f * Unit(i, 4), (1.2f + 1.4f * Unit(i, 5)) * zoom, .15f, StableHash.Of(seed, i, (uint)(clock * 60f)));
            }
        }

        // 창끝과 몸이 함께 내려앉은 자리
        void Slam(Vector2 at, float size)
        {
            for (uint i = 0; i < 11; i++)
            {
                var way = MathX.FromAngle(i * .571f + .5f * Unit(i, 6)) * new Vector2(1f, .5f);
                dirt.Drop(clock, at + way * 6f, way * ((70f + 100f * Unit(i, 7)) * size), 2f, 90f + 110f * Unit(i, 8), (1.6f + 2.6f * Unit(i, 9) * Unit(i, 10)) * zoom, .5f, seed + 40u + i);
            }
            for (uint i = 0; i < 14; i++)
            {
                var way = MathX.FromAngle(i * .449f + .3f * Unit(i, 11)) * new Vector2(1f, .5f);
                dirt.Dust(clock, at + way * 8f, way * ((90f + 60f * Unit(i, 12)) * size), 2f, 10f + 14f * Unit(i, 13), 20f, 32f, .34f + .14f * Unit(i, 14), .54f * alpha, at.Y + way.Y * 8f < origin.Y - 2f);
            }
            for (uint i = 0; i < 9; i++)
            {
                var way = MathX.FromAngle(i * .698f + Unit(i, 15)) * new Vector2(1f, .7f);
                Spark(at + way * 7f, way * (90f + 120f * Unit(i, 16)), 4f, 50f + 110f * Unit(i, 48), .14f + .18f * Unit(i, 49), i);
            }
            Flash(at, 84f, GraveSweep.SteelLight, .6f, 16f);
        }

        // 그 장의 망치 입이 닿은 바닥
        (Vector2 Foot, Vector2 Go) Point(MordenBody.Clip clip, float beat)
        {
            CaptainFleshArt.Spot At(float b) => CaptainFleshArt.Place(rig.Frame(clip.At(b * F))[CaptainBody.Pole], CaptainBody.Striker, column, zoom);
            var (here, before) = (At(beat), At(beat - 1f));
            Vector2 foot = new(here.At.X, here.At.Y + here.Lift), old = new(before.At.X, before.At.Y + before.Lift);
            return (origin + foot, MathX.NormalizeOr(foot - old, a.Dir));
        }

        // 망치가 돌바닥을 긁고 지나간다: 종의 입술을 따라 쇳가루가 흩어지고 흙먼지가 낮게 끌린다
        void Scrape(int nth)
        {
            float beat = Scraped(nth);
            var (at, go) = Point(CaptainBody.Drag, beat);
            if (!Open(at)) return;
            uint salt = (uint)(beat * 10f + 20f);
            for (uint i = 0; i < 4; i++)
            {
                var way = go + MathX.FromAngle(6.28f * Unit(i, 50 + salt)) * new Vector2(.5f, .3f);
                Spark(at + way * (4f * i), way * (150f + 190f * Unit(i, 90 + salt)), 3f, 30f + 100f * Unit(i, 92 + salt), .12f + .18f * Unit(i, 94 + salt), i + salt * 8u);
                dirt.Dust(clock, at - go * (5f * i), go * (50f + 50f * Unit(i, 130 + salt)) + way * 12f, 2f, 8f, 14f, 26f, .34f + .1f * Unit(i, 170 + salt), .4f * alpha, at.Y < origin.Y - 2f);
            }
            // 뜯긴 바닥돌이 바깥으로 떠올랐다가 둘째 타의 시각에 그 범위로 한꺼번에 떨어진다.
            for (uint i = 0; i < Torn; i++)
            {
                var (land, size) = Fallen(nth, i);
                float fly = Captain.RubbleAfter - beat * F + .05f * (Unit(i, 634 + salt) - .5f);
                var from = at + MathX.FromAngle(6.28f * (i + Unit(i, 638 + salt)) / Torn) * new Vector2(1f, .5f) * (5f + 15f * Unit(i, 642 + salt));
                if (Open(land)) dirt.Break(clock, from, land, GraveDirtArt.Heavy * .5f * fly, size, .6f + .5f * Unit(i, 630 + salt), StableHash.Of(seed, i, salt));
            }
        }

        static float Scraped(int nth) => nth * .5f - 1.2f;

        // 뜯긴 바닥돌이 떨어질 자리와 크기. 튀길 때와 떨어질 때 같은 값을 쓴다
        (Vector2 Land, float Size) Fallen(int nth, uint i)
        {
            float K(uint salt) => StableHash.ToUnit(StableHash.Of(seed, (uint)nth * Torn + i, salt));
            var off = MathX.NormalizeOr(Gravedigger.Ground(Point(CaptainBody.Drag, Scraped(nth)).Foot - origin), Vector2.UnitY);
            var (sin, cos) = MathF.SinCos(.9f * (K(610) - .5f));
            float far = float.Lerp(Captain.RubbleNear, Captain.RubbleFar, (i + K(614)) / Torn), big = K(622) * K(626);
            return (origin + new Vector2(off.X * cos - off.Y * sin, (off.X * sin + off.Y * cos) / FacingMath.IsoYScale) * far, (3.6f + 9f * big) * zoom);
        }

        // 망치가 내려앉은 자리: 가던 쪽으로 돌조각이 튀고, 흙먼지가 바닥에 낮게 둥글게 밀려 나간다
        void Crush(Vector2 at, Vector2 go, float size)
        {
            if (!Open(at)) return;
            for (uint i = 0; i < 18; i++)
            {
                var ring = MathX.FromAngle(i * .349f + .2f * Unit(i, 219)) * new Vector2(1f, .5f);
                dirt.Dust(clock, at + ring * 12f, ring * ((120f + 50f * Unit(i, 220)) * size), 1f, 5f, 18f, 34f, .42f + .16f * Unit(i, 221), .55f * alpha, at.Y + ring.Y * 12f < origin.Y - 2f);
                // 온몸으로 내리찍은 자리는 종 둘레에 짙은 먼지가 한 겹 더 천천히 밀려 나간다
                if (size > 1.2f) dirt.Dust(clock, at + ring * 20f, ring * (70f + 70f * Unit(i, 224)), 1f, 8f, 20f, 40f, .55f + .3f * Unit(i, 225), .42f * alpha, at.Y + ring.Y * 20f < origin.Y - 2f);
                var way = go * (.5f + .9f * Unit(i, 210)) + MathX.FromAngle(i * 2.4f) * new Vector2(.6f, .3f);
                dirt.Drop(clock, at + way * 4f, way * ((60f + 90f * Unit(i, 211)) * size), 3f, 100f + 120f * Unit(i, 212), (1.9f + 3.6f * Unit(i, 213) * Unit(i, 214)) * zoom, .7f, seed + 130u + i);
                Spark(at + way * 5f, way * ((90f + 190f * Unit(i, 218)) * size), 4f, 60f + 170f * Unit(i, 222), .16f + .26f * Unit(i, 223), i);
                if (i % 2 > 0) continue;
                // 가던 쪽으로 쓸려 나가는 먼지는 길게 흩는다. 같은 만큼 날아가면 한 덩어리 공으로 보인다.
                float far = Unit(i, 215);
                var sweep = go * (.1f + 1.3f * far) + MathX.FromAngle(i * 1.2f) * new Vector2(.7f, .35f);
                dirt.Dust(clock, at + sweep * (6f + 14f * far), sweep * ((70f + 150f * far) * size), 2f, 4f + 9f * Unit(i, 216), 12f + 6f * far, 24f + 14f * far, .34f + .26f * Unit(i, 217), .4f * alpha, at.Y < origin.Y - 2f);
            }
            Flash(at, 90f, GraveSweep.SteelLight, .55f * size, 10f);
        }

        // 종이 깨뜨린 바닥돌이 솟구쳐 사방으로 떨어진다. reach 는 대부분이 떨어지는 반경(바닥 px)으로 판정에 맞추고, lean 은 가던 쪽으로 쏠리는 몫이다.
        void Shatter(Vector2 at, Vector2 go, uint count, float reach, float lean)
        {
            if (!Open(at)) return;
            for (uint i = 0; i < count; i++)
            {
                float k = Unit(i, 600), big = Unit(i, 601) * Unit(i, 602);
                var way = MathX.FromAngle((i + .7f * Unit(i, 603)) * 6.283f / count) * new Vector2(1f, .5f);
                way = MathX.NormalizeOr(way + go * lean * .8f, way) * (way + go * lean * .8f).Length();
                // 큰 돌은 가까이 낮게, 잔돌은 멀리 높게 튄다.
                var (from, land) = (at + way * 9f, at + way * (reach * (.45f + .75f * k) * (1f - .25f * big)));
                if (!Open(land)) land = Vector2.Lerp(from, land, .3f);
                dirt.Break(clock, from, land, 210f + 250f * Unit(i, 604) * (1f - .45f * big), (2.8f + 8.2f * big) * zoom, .9f + .8f * Unit(i, 605), StableHash.Of(seed, i, (uint)(clock * 60f)));
            }
        }

        // 울림이 지나가는 자리: 바닥의 잔돌이 들썩이고 먼지가 낮게 밀린다. 드문드문 비워 고리로 이어져 보이지 않게 한다
        void Ripple(Vector2 at, float radius, uint wave)
        {
            for (uint i = 0; i < 20; i++)
            {
                uint salt = 500u + wave * 32u;
                if (Unit(i, salt) < .42f) continue;
                float far = radius * (.84f + .30f * Unit(i, salt + 1u)), k = Unit(i, salt + 2u);
                var way = MathX.FromAngle(i * .314f + .4f * Unit(i, salt + 3u)) * new Vector2(1f, .5f);
                var foot = at + way * far;
                if (!Open(foot)) continue;
                dirt.Dust(clock, foot, way * (90f + 60f * k), 1f, 4f + 6f * k, 8f + 5f * k, 17f + 9f * k, .22f + .14f * k, (.40f - .05f * wave) * alpha, foot.Y < origin.Y - 2f);
                if (k > .35f) dirt.Drop(clock, foot, way * (26f + 40f * k), 0f, 40f + 70f * Unit(i, salt + 4u), (1f + 1.7f * Unit(i, salt + 5u)) * zoom, .3f, StableHash.Of(seed, i, salt));
            }
        }

        // 박힌 종 둘레로 들떠 솟은 바닥돌. 종이 뽑힐 때까지 남는다
        void Lip(Vector2 at)
        {
            if (!Open(at)) return;
            float stay = MathF.Max(.2f, Captain.Length(e) - a.T - 3.5f * F);
            for (uint i = 0; i < 14; i++)
            {
                float k = Unit(i, 320);
                var way = MathX.FromAngle(i * .449f + .3f * k) * new Vector2(1f, .5f);
                // 대장의 그림은 발 자리에서 한 번에 그려지므로, 종 뒤의 돌은 종 위로 올라온다.
                if (at.Y > origin.Y && way.Y < -.12f) continue;
                dirt.Drop(clock, at + way * ((12f + 7f * k) * zoom), way * 8f, 0f, 24f + 40f * k, (1.9f + 2.9f * Unit(i, 321)) * zoom, stay, StableHash.Of(seed, i, 322u));
            }
        }

        // ── 무거운 종 ────────────────────────────────────────

        // 보이는 장이 바뀌는 순간, 끌리는 종과 구르는 발이 바닥에 남기는 것
        void Labour(CaptainBody.Toil what)
        {
            bool drawing = CaptainBody.Answer.Holds(shown), running = CaptainBody.Gallop.Holds(shown);
            var (at, old) = (Under(shown, origin), Under(before, Back(track, clock - F, origin, lift).Foot));
            switch (what)
            {
                case CaptainBody.Toil.Rake:
                    Plough(old, at);
                    break;
                case CaptainBody.Toil.Stomp:
                    var (r, l) = (Sole(CaptainBody.FootR), Sole(CaptainBody.FootL));
                    Kick(r.Fell > l.Fell ? r.Foot : l.Foot, running ? 4u : 11u, running ? 38f : 70f);
                    if (running) Plough(old, at);
                    break;
                case CaptainBody.Toil.Slump:
                    Kick(Sole(CaptainBody.Hip).Foot, 10, 58f);
                    break;
                case CaptainBody.Toil.Tug when drawing:
                    Chips(4, .6f);
                    break;
                case CaptainBody.Toil.Tug:
                    for (uint i = 0; i < 7; i++)
                    {
                        var way = MathX.FromAngle(i * 2.4f + Unit(i, 400)) * new Vector2(1f, .5f);
                        dirt.Drop(clock, at + way * 13f, way * (10f + 18f * Unit(i, 401)), 1f, 45f + 55f * Unit(i, 402), (1.1f + 1.4f * Unit(i, 403)) * zoom, .2f, StableHash.Of(seed, i, 404u));
                        if (i % 2 == 0) dirt.Dust(clock, at + way * 11f, way * 20f, 2f, 8f, 11f, 17f, .32f, .34f * alpha, at.Y + way.Y * 11f < origin.Y - 2f);
                    }
                    break;
                case CaptainBody.Toil.Free when drawing:
                    Chips(15, 1f);
                    break;
                case CaptainBody.Toil.Free:
                    Wrest(old, MathX.NormalizeOr(at - old, -a.Dir));
                    break;
                case CaptainBody.Toil.Set:
                    Kick(at, 8, 48f);
                    break;
                case CaptainBody.Toil.Pound:
                    Crush(at, MathX.NormalizeOr(at - old, a.Dir), .85f);
                    Shatter(at, MathX.NormalizeOr(at - old, a.Dir), 7, 40f, .8f);
                    if (!drawing) Lip(at);
                    break;
                case CaptainBody.Toil.Ram:
                    if (Struck() is var struck && Walled(struck)) Crumble(struck);
                    break;
                case CaptainBody.Toil.Grow:
                    Forge();
                    break;
            }
        }

        // 벽을 치는 장에서 종의 입이 있는 자리와, 그 너머가 벽인지
        CaptainFleshArt.Spot Struck() => CaptainFleshArt.Place(rig.Frame(CaptainBody.Crash.Start + 2)[CaptainBody.Pole], CaptainBody.Striker, column, zoom);
        bool Walled(CaptainFleshArt.Spot spot) => frame.World.Nav.Clearance(origin + new Vector2(spot.At.X, spot.At.Y + spot.Lift) + Gravedigger.OnFloor(a.Dir, 10f)) < 4f;

        // 그 장에서 종의 가장 낮은 곳이 놓이는 바닥
        Vector2 Under(int pose, Vector2 body)
        {
            var bone = rig.Frame(pose)[CaptainBody.Pole];
            var low = CaptainFleshArt.Place(bone, CaptainBody.Rim[0], column, zoom);
            foreach (var edge in CaptainBody.Rim.AsSpan(1))
                if (CaptainFleshArt.Place(bone, edge, column, zoom) is var spot && spot.Lift < low.Lift) low = spot;
            return body + new Vector2(low.At.X, low.At.Y + low.Lift);
        }

        // 그 뼈 밑의 바닥과, 지난 장보다 내려온 높이
        (Vector2 Foot, float Fell) Sole(int bone)
        {
            var (here, past) = (CaptainFleshArt.Place(rig.Frame(shown)[bone], default, column, zoom), CaptainFleshArt.Place(rig.Frame(before)[bone], default, column, zoom));
            return (origin + new Vector2(here.At.X, here.At.Y + here.Lift), past.Lift - here.Lift);
        }

        // 끌리는 종: 지나온 길을 따라 흙먼지가 낮게 일고 입술에서 불꽃이 튄다. 많이 끌릴수록 많다
        void Plough(Vector2 from, Vector2 at)
        {
            float far = Gravedigger.Ground(at - from).Length();
            if (far < 3f || !Open(at)) return;
            var go = (at - from) / F;
            uint many = (uint)Math.Clamp(far * .3f, 2f, 9f);
            for (uint i = 0; i < many; i++)
            {
                var foot = Vector2.Lerp(from, at, (i + Unit(i, 410)) / many);
                var way = MathX.FromAngle(6.28f * Unit(i, 411)) * new Vector2(1f, .5f);
                dirt.Dust(clock, foot + way * 5f, go * .10f + way * 20f, 1f, 7f, 11f, 23f, .32f + .16f * Unit(i, 412), .38f * alpha, foot.Y + way.Y * 5f < origin.Y - 2f);
                Spark(foot, go * (.25f + .45f * Unit(i, 413)) + way * 55f, 2f, 30f + 100f * Unit(i, 414), .12f + .18f * Unit(i, 415), i);
                if (i % 3 == 0) dirt.Drop(clock, foot + way * 6f, go * .18f + way * 36f, 1f, 40f + 70f * Unit(i, 416), (1.1f + 1.6f * Unit(i, 417)) * zoom, .25f, StableHash.Of(seed, i, (uint)(clock * 60f)));
            }
        }

        // 뽑히는 종: 들떠 있던 돌과 흙이 당기는 쪽으로 딸려 솟는다
        void Wrest(Vector2 hole, Vector2 pull)
        {
            for (uint i = 0; i < 14; i++)
            {
                var way = MathX.FromAngle(i * .449f + .4f * Unit(i, 420)) * new Vector2(1f, .5f);
                dirt.Drop(clock, hole + way * 8f, way * (26f + 50f * Unit(i, 421)) + pull * (30f + 70f * Unit(i, 422)), 2f, 80f + 130f * Unit(i, 423), (1.5f + 2.9f * Unit(i, 424) * Unit(i, 425)) * zoom, .55f, StableHash.Of(seed, i, 426u));
                if (i % 2 == 0) dirt.Dust(clock, hole + way * 8f, way * (26f + 26f * Unit(i, 427)) + pull * 34f, 2f, 16f + 16f * Unit(i, 428), 16f, 28f, .4f + .16f * Unit(i, 429), .5f * alpha, hole.Y + way.Y * 8f < origin.Y - 2f);
            }
        }

        // 등에서 깃대가 뽑히며 부러지는 등뼈
        void Chips(uint count, float hard)
        {
            var back = CaptainFleshArt.Place(rig.Frame(shown)[CaptainBody.Chest], new(0f, -7f, 0f), column, zoom);
            var foot = origin + new Vector2(back.At.X, back.At.Y + back.Lift);
            for (uint i = 0; i < count; i++)
            {
                var way = MathX.FromAngle(i * 2.4f + Unit(i, 430)) * new Vector2(1f, .5f) - a.Dir * .5f;
                // 덩이 그림의 열여섯째가 뼛조각이다.
                dirt.Drop(clock, foot + way * 4f, way * ((34f + 60f * Unit(i, 431)) * hard), back.Lift, (40f + 110f * Unit(i, 432)) * hard, (1.5f + 1.7f * Unit(i, 433)) * zoom, .8f, StableHash.Of(seed, i, 434u) | 15u);
            }
        }

        // 가로대에 쇠가 엉겨 붙는다: 흩어진 쇳조각이 불꽃을 끌며 한 점으로 모인다
        void Forge()
        {
            var bar = CaptainFleshArt.Place(rig.Frame(shown)[CaptainBody.Pole], CaptainBody.Striker, column, zoom);
            var foot = origin + new Vector2(bar.At.X, bar.At.Y + bar.Lift);
            for (uint i = 0; i < 30; i++)
            {
                float life = .09f + .15f * Unit(i, 440), rise = 34f * (Unit(i, 441) - .5f);
                var off = MathX.FromAngle(i * 2.4f) * new Vector2(1f, .6f) * (30f + 38f * Unit(i, 442));
                dirt.Spark(clock, foot + off, off / -life, MathF.Max(2f, bar.Lift + rise), GraveDirtArt.SparkFall * .5f * life - rise / life, life, StableHash.Of(seed, i, 443u));
            }
            Flash(foot, 110f, Scorched, .8f, bar.Lift);
        }

        // 떠올랐던 바닥돌이 앞 바닥에 쏟아지는 순간: 떨어진 자리마다 흙먼지가 낮게 터지고 부스러기가 튄다
        void Patter()
        {
            for (int nth = 0; nth < Scrapes; nth++)
                for (uint i = 0; i < Torn; i++)
                {
                    var (at, size) = Fallen(nth, i);
                    if (!Open(at)) continue;
                    uint salt = 700u + (uint)nth * 16u;
                    var way = MathX.NormalizeOr(at - origin, a.Dir);
                    float heft = size / (12f * zoom);
                    dirt.Dust(clock, at, way * (30f + 50f * Unit(i, salt)), 1f, 9f + 12f * Unit(i, salt + 1u), 11f + 10f * heft, 24f + 18f * heft, .34f + .2f * Unit(i, salt + 2u), (.5f + .3f * heft) * alpha, at.Y < origin.Y - 2f);
                    for (uint chip = 0; chip < 2; chip++)
                        dirt.Drop(clock, at, way * (20f + 50f * Unit(chip, salt + 3u + i)) + MathX.FromAngle(6.28f * Unit(chip, salt + 9u + i)) * new Vector2(34f, 17f), 1f, 70f + 90f * Unit(chip, salt + 15u + i), (1f + 1.5f * Unit(chip, salt + 21u + i)) * zoom, .4f, StableHash.Of(seed, i * 2u + chip, salt));
                }
        }

        // 못 하나가 입에서 뜯겨 나오는 순간: 쇳가루가 튀고 입가가 짧게 환해진다
        void Wrench(uint nail)
        {
            var mouth = CaptainFleshArt.Place(rig.Frame(CaptainBody.Frame(e, frame.World.Tick - 1))[CaptainBody.Head], CaptainBody.Mouth, column, zoom);
            var foot = origin + new Vector2(mouth.At.X, mouth.At.Y + mouth.Lift);
            for (uint i = 0; i < 9; i++)
            {
                var way = MathX.FromAngle((i + Unit(i, 40 + nail)) * .698f) * new Vector2(1f, .8f) + a.Dir * .7f;
                Spark(foot + way * 2f, way * (70f + 90f * Unit(i, 44 + nail)), mouth.Lift, 20f + 90f * Unit(i, 56 + nail), .14f + .18f * Unit(i, 52 + nail), i);
            }
            Flash(foot, 70f, GraveSweep.SteelLight, .7f, mouth.Lift);
        }

        // 쇠가 벽을 친 순간: 닿은 자리에서 불꽃이 튀고 벽가루가 쏟아진다
        void Crumble(CaptainFleshArt.Spot tip)
        {
            var (foot, high) = (origin + new Vector2(tip.At.X, tip.At.Y + tip.Lift), MathF.Max(8f, tip.Lift));
            for (uint i = 0; i < 20; i++)
            {
                var way = -a.Dir * (20f + 110f * Unit(i, 17)) + MathX.FromAngle(i * 2.4f) * new Vector2(54f, 27f) * Unit(i, 18);
                dirt.Drop(clock, foot - a.Dir * 8f, way, high * (.5f + .7f * Unit(i, 19)), 30f + 110f * Unit(i, 20), (1.6f + 3.2f * Unit(i, 21) * Unit(i, 21)) * zoom, 1.1f, seed + 70u + i);
            }
            // 돌가루는 벽을 따라 퍼지며 흘러내린다. 한자리에 겹치면 뭉친 덩어리로 보인다.
            var along = new Vector2(-a.Dir.Y, a.Dir.X) * new Vector2(1f, .5f);
            for (uint i = 0; i < 20; i++)
            {
                float side = i / 9.5f - 1f;
                var from = foot - a.Dir * (4f + 12f * Unit(i, 24)) + along * (side * 36f);
                var way = along * (side * (60f + 90f * Unit(i, 22))) - a.Dir * (16f + 80f * Unit(i, 48));
                dirt.Dust(clock, from, way, high * (.2f + 1.3f * Unit(i, 23)), -high * .5f * Unit(i, 49), 17f, 40f, .55f + .6f * Unit(i, 50), .46f * alpha, true);
            }
            for (uint i = 0; i < 32; i++)
            {
                // 무기가 물린 쪽으로 더 많이 튄다.
                float side = MathF.CopySign(1f, (foot.X - origin.X) * along.X) * (i % 4 == 3 ? -1f : 1f);
                var way = along * (side * (.2f + 1.2f * Unit(i, 25))) - a.Dir * (.1f + .7f * Unit(i, 52));
                var from = foot + way * (4f + 16f * Unit(i, 51));
                // 몸에 가린 벽에서 튄 불꽃은 몸 옆으로 빠져나온 자리부터 보인다.
                float beside = (20.5f + 14f * Unit(i, 54)) * zoom;
                if (from.Y < origin.Y - 2f && MathF.Abs(from.X - origin.X) < beside) from.X = origin.X + MathF.CopySign(beside, side * along.X);
                Spark(from, way * (110f + 250f * Unit(i, 26)), high * (.35f + .9f * Unit(i, 53)), 20f + 170f * Unit(i, 46), .18f + .28f * Unit(i, 47), i);
            }
            // 젖은 바닥에 비친 빛이 부딪힌 자리보다 밝아지지 않을 만큼만 번쩍인다
            Flash(foot, 120f, GraveSweep.SteelLight, .6f, high);
        }

        // 목에서 빠진 못 자리로 터지는 외침. 공기가 부채꼴로 밀려 나간다. 범위는 밀치는 판정(반각 45도, 200px)과 같다.
        void Shout()
        {
            const float life = .42f;
            float since = now - strike;
            if (Passed(strike))
                for (uint i = 0; i < 16; i++)
                {
                    var way = Fan((i + Unit(i, 27)) / 16f * 1.5f - .75f);
                    dirt.Dust(clock, origin + way * 30f, way * (190f + 190f * Unit(i, 28)), 3f, 8f, 18f, 30f, .44f + .2f * Unit(i, 29), .42f * alpha, way.Y < 0f);
                }
            if (since is < 0f or > life) return;
            Span<Vector2> near = stackalloc Vector2[17], far = stackalloc Vector2[17];
            Span<float> along = stackalloc float[17];
            for (int ring = 0; ring < 3; ring++)
            {
                float u = (since - .07f * ring) / (life - .14f);
                if (u is <= 0f or >= 1f) continue;
                float reach = MathX.Lerp(26f, Captain.ShoutReach, 1f - (1f - u) * (1f - u)), wide = 16f + 20f * u;
                for (int i = 0; i < near.Length; i++)
                {
                    float k = i / (near.Length - 1f);
                    var way = Fan((k - .5f) * MathF.PI * .5f);
                    (near[i], far[i], along[i]) = (origin + way * (reach - wide) - new Vector2(0f, 30f * (1f - u)), origin + way * reach - new Vector2(0f, 30f * (1f - u)), MathF.Sin(k * MathF.PI));
                }
                sweep.Bend(near, far, along, alpha * 1.5f * (1f - u));
            }
        }

        Vector2 Fan(float turn)
        {
            var g = Vector2.Normalize(Gravedigger.Ground(a.Dir));
            var (sin, cos) = MathF.SinCos(turn);
            return new(g.X * cos - g.Y * sin, (g.X * sin + g.Y * cos) / FacingMath.IsoYScale);
        }
    }

    // 그때의 발 자리와 높이
    private static (Vector2 Foot, float Lift) Back(Track track, float clock, Vector2 foot, float lift)
    {
        var later = (Clock: float.MaxValue, Foot: foot, Lift: lift);
        for (int i = track.Path.Count - 1; i >= 0; i--)
        {
            var p = track.Path[i];
            if (p.Clock <= clock)
            {
                if (later.Clock == float.MaxValue) return (p.Foot, p.Lift);
                float u = (clock - p.Clock) / MathF.Max(1e-4f, later.Clock - p.Clock);
                return (Vector2.Lerp(p.Foot, later.Foot, u), MathX.Lerp(p.Lift, later.Lift, u));
            }
            later = p;
        }
        return (later.Foot, later.Lift);
    }

    private static float Smooth(float x)
    {
        x = Math.Clamp(x, 0f, 1f);
        return x * x * (3f - 2f * x);
    }

    private static float Round(float a, float b, float c, float d, float q) => b + (c - a + (2f * a - 5f * b + 4f * c - d + (3f * (b - c) + d - a) * q) * q) * (.5f * q);

    // ── 부하를 끄는 사슬 ──────────────────────────────────────

    private const float Texel = 1.15f / 3f, Pitch = 5.4f, JawHeight = 47f, Hung = 7f;      // 고리의 배율과 간격, 선 부하의 턱, 갈비에서 쥔 손까지 처지는 길이
    private const float Pulled = 90f, FallTime = .13f, RiseTime = .42f;      // 이보다 빨리(px/초) 당겨지면 쓰러진다, 엎드리고 일어나는 시간

    private const int Ripples = 6;

    /// <summary>끌리거나 메쳐진 부하의 그림: 장의 차례(1부터), 그 장을 고를 방향, 발에서 잰 턱의 화면 자리, 턱을 축으로 돌릴 각, 그 장이 든 동작.</summary>
    /// <param name="Glint">붉어진 도끼날의 세기.</param>
    /// <param name="Axe">발에서 잰 도끼날의 자리.</param>
    /// <param name="Lit">공중에 뜬 몸이 받는 빛.</param>
    public readonly record struct Slump(int Frame, Vector2 Facing, Vector2 Jaw, float Turn, ClipKind Clip = ClipKind.Die, float Glint = 0f, Vector2 Axe = default, float Lit = 0f);

    /// <summary>부하가 보이는 높이(px). 붙들려 있지 않으면 떨어지는 중이다.</summary>
    public float Air(Enemy man) => man.Aloft > 0f ? CaptainBody.Carried * man.Aloft : _loads.Find(l => l.Key == man.Id.Key)?.High ?? 0f;

    // 도끼를 든 넷째, 다섯째, 여섯째 장에서 날이 있는 자리(같은 칸)
    private static readonly (byte X, byte Y)[][] Blades =
    [
        [(60, 77), (60, 68), (73, 63)], [(101, 68), (100, 70), (84, 63)], [(108, 71), (100, 67), (73, 65)], [(100, 73), (92, 70), (82, 60)],
        [(94, 67), (92, 69), (83, 68)], [(58, 73), (66, 71), (77, 61)], [(58, 73), (65, 67), (88, 67)], [(65, 67), (63, 68), (76, 63)],
    ];

    // 도끼질 그림(칸 160×192, 발 80·136)에서 머리가 있는 자리. 방향 여덟, 장 열둘
    private static readonly (byte X, byte Y)[][] Skulls =
    [
        [(84, 74), (88, 74), (87, 73), (86, 72), (86, 72), (86, 72), (82, 76), (79, 78), (76, 80), (75, 85), (78, 81), (82, 77)],
        [(81, 74), (84, 75), (78, 74), (71, 72), (69, 76), (70, 76), (80, 80), (83, 80), (87, 80), (90, 84), (88, 81), (85, 77)],
        [(73, 74), (70, 77), (69, 75), (68, 74), (69, 74), (69, 74), (64, 79), (66, 80), (69, 80), (65, 85), (65, 81), (65, 77)],
        [(69, 75), (65, 76), (64, 75), (62, 75), (63, 76), (63, 76), (60, 78), (62, 79), (64, 81), (62, 83), (64, 79), (67, 76)],
        [(77, 73), (70, 73), (69, 73), (69, 73), (69, 78), (69, 78), (71, 77), (70, 77), (70, 77), (73, 82), (73, 80), (71, 76)],
        [(90, 75), (94, 76), (95, 75), (97, 75), (96, 76), (96, 76), (99, 78), (97, 79), (95, 81), (97, 83), (95, 79), (92, 76)],
        [(85, 74), (88, 77), (89, 75), (90, 74), (89, 74), (89, 74), (94, 79), (92, 80), (89, 80), (93, 85), (93, 81), (93, 77)],
        [(78, 73), (75, 74), (81, 73), (88, 71), (89, 76), (89, 76), (79, 79), (76, 79), (72, 79), (69, 83), (71, 80), (74, 77)],
    ];

    // 던져진 부하의 장. 떨어진 때를 0 으로 센 초마다 (도끼질 장, 음수면 쓰러지는 장)
    private static readonly (float From, int Frame)[] Tossed =
        [(-.42f, 2), (-.35f, 4), (-.27f, 5), (-.16f, 6), (-.08f, 7), (-.03f, 9), (.03f, 10), (.10f, 10), (.133f, -5), (.20f, -3), (.267f, 4), (.37f, 5), (.50f, 6), (.567f, 7), (.633f, 9), (.69f, 10), (.80f, -5), (.867f, -7), (.933f, -9), (1f, -10)];

    // 도끼를 놓친 뒤: 무릎까지 일어나다 사슬에 채여 도로 엎어진다
    private static readonly (float From, int Frame)[] Yanked = [(0f, -3), (.133f, -5), (.20f, -7), (.267f, -9), (.333f, -10)];

    // 던져져 떨어지고, 일어나 베고, 엎어지는 모습. 거두려고 사슬이 팽팽해지면 끌리는 모습으로 넘긴다.
    private static Slump? Hurled(Load load, Enemy man, Enemy master)
    {
        if (float.IsNaN(load.Since) || load.Since is var t && t < -Captain.SlamToss) return null;
        int chain = Captain.Chain(Captain.Slot(master), man.Id);
        if (chain < 0 || master.Action.T > Captain.Hauls(master, chain) - .5f * F) return null;
        int frame = Tossed[Array.FindLastIndex(Tossed, f => f.From <= t)].Frame;
        if (t >= load.Stop) frame = Yanked[Array.FindLastIndex(Yanked, f => f.From <= t - load.Stop)].Frame;
        var face = Captain.Slot(master).Throws[chain].Face;
        float turn = t is < .2f || t < load.Stop && t is >= .567f and < .8f ? load.Pitch * Math.Clamp(MathX.NormalizeOr(face, Vector2.UnitX).X * 1.25f, -1f, 1f) : 0f;
        if (MathF.Abs(turn) < .01f) turn = 0f;
        int column = FacingMath.ToColumn(face, 8);
        // 옆과 뒤에서는 머리 위의 도끼가 두개골에 겹치므로 뒤로 젖힌 장을 붙들고, 옆에서는 뻗은 도끼로 바닥을 찍는다.
        if (frame == 6 && column is 2 or 4 or 6) frame = 5;
        if (column is 2 or 6 && t < load.Stop && t is >= -.05f and < .10f) frame = 7;
        if (frame < 0)
        {
            int way = column switch { 1 => 7, 7 => 1, _ => column };
            return new(-frame, FacingMath.FromColumn(way, 8), (Vector2.Lerp(Jaws[way].Kneel, Jaws[way].Prone, Math.Clamp((-frame - 4) / 5f, 0f, 1f)) - new Vector2(80f, 136f)) * man.Def.Scale, turn);
        }
        var (x, y) = Skulls[column][frame - 1];
        // 도끼가 내려오기 시작하면 날의 자리를 모르므로 신호도 끈다.
        bool raised = frame is >= 4 and <= 6;
        float glint = raised && t is >= Captain.AxeWarn + .05f and < Captain.AxeCut ? Smooth((t - Captain.AxeWarn - .05f) / .1f) : 0f;
        var axe = raised && Blades[column][frame - 4] is var (bx, by) ? new Vector2(bx - 80f, by - 136f) * man.Def.Scale : default;
        return new(frame, FacingMath.FromColumn(column, 8), new Vector2(x - 80f, y + 6f - 136f) * man.Def.Scale, turn, ClipKind.Attack, glint, axe, t < .05f ? .30f : 0f);
    }

    // 쓰러지는 그림(칸 160×192, 발 80·136)에서 턱이 있는 자리. 무릎 꿇은 넷째 장과 엎드린 아홉째 장, 그리고 엎드린 장에서 발이 놓인 쪽
    private static readonly (Vector2 Kneel, Vector2 Prone, Vector2 Legs)[] Jaws =
    [
        (new(81, 94), new(80, 119), new(0, -1)), (new(88, 95), new(99, 118), new(-1, .04f)), (new(61, 93), new(52, 122), new(1, .11f)), (new(56, 82), new(47, 97), new(.88f, .47f)),
        (new(62, 82), new(55, 97), new(.69f, .72f)), (new(104, 82), new(113, 97), new(-.88f, .47f)), (new(99, 93), new(108, 122), new(-1, .11f)), (new(72, 95), new(61, 118), new(1, .04f)),
    ];

    /// <summary>사슬이 당겨 쓰러진 부하면 그 모습. 턱이 걸린 쪽으로 머리를 두고 다리가 뒤에 끌린다.</summary>
    public Slump? Fallen(Enemy man, Enemy master)
    {
        if (_loads.Find(l => l.Key == man.Id.Key) is not { Down: > .02f } load) return null;
        if (Hurled(load, man, master) is { } hurled) return hurled;
        var to = MathX.NormalizeOr(master.Pos - man.Pos, man.Facing);
        int way = FacingMath.ToColumn(to, 8), column = way switch { 1 => 7, 7 => 1, _ => way };      // 앞 대각선 두 방향은 쓰러지는 쪽이 서로 바뀌어 그려져 있다
        bool prone = load.Down > .6f;
        var (kneel, flat, legs) = Jaws[column];
        float turn = 0f;
        if (prone)
        {
            turn = MathF.Atan2(legs.X * -to.Y - legs.Y * -to.X, legs.X * -to.X + legs.Y * -to.Y);
            turn = Math.Clamp(turn, -.62f, .62f);
        }
        return new(load.Down > .6f ? 9 : load.Down > .25f ? 4 : 2, FacingMath.FromColumn(column, 8), ((prone ? flat : kneel) - new Vector2(80f, 136f)) * man.Def.Scale, turn);
    }

    /// <summary>부하의 발에서 잰, 사슬이 걸린 턱의 바닥 자리와 높이.</summary>
    private (Vector2 At, float Lift) Jaw(Enemy man, Enemy master)
    {
        float air = Air(man) * man.Def.Scale;
        if (Fallen(man, master) is not { } low) return (man.Facing * 10f, JawHeight * man.Def.Scale + air);
        // 그림에서 낮게 놓인 턱일수록 바닥에 가깝다.
        float high = low.Clip == ClipKind.Attack ? MathF.Max(8f, -low.Jaw.Y) : MathF.Max(6f, (low.Frame == 9 ? 10f : 40f) * man.Def.Scale);
        return (low.Jaw + new Vector2(0f, high), high + air);
    }

    private static readonly Rectangle Flat = new(0, 0, 32, 24), Side = new(32, 0, 32, 24);

    private static readonly Color Gripped = new(150, 118, 88, 0);          // 주먹 바로 바깥의 고리에 얹는 빛. 사슬이 어디서 당겨지는지 보인다

    /// <summary>사슬이 팽팽히 당겨진 순간부터 잦아드는 몫(1~0). 쇠가 번쩍이고 부하가 대장 쪽으로 채인다.</summary>
    public static float Snap(CaptainState s, float clock) => s.Taut && clock - s.TautTick * World.Dt is >= 0f and var t ? MathF.Exp(-t * 7f) : 0f;

    /// <summary>갈비뼈의 고리에서 부하의 턱까지 사슬 셋을 놓는다. 팽팽하면 곧고, 아니면 처져 바닥에 끌린다.</summary>
    /// <param name="front">대장의 몸보다 앞쪽 바닥에 있는 마디만 그릴지, 뒤쪽 마디만 그릴지. 몸을 그리기 앞뒤로 한 번씩 부른다.</param>
    /// <param name="held">이 부하의 턱에 가까운 쪽 절반만 그린다. 대장보다 앞에 선 부하는 대장보다 나중에 그리므로 그때 마저 잇는다.</param>
    /// <param name="lift">대장이 뜬 높이.</param>
    public void DrawChains(SpriteBatch batch, Texture2D sheet, WorldFrame frame, Enemy e, Vector2 origin, float lift, float alpha, float interpolation, CaptainFleshArt body, bool front, bool room, Enemy? held = null)
    {
        var s = Captain.Slot(e);
        if (s.Late) return;
        float zoom = e.Def.Scale, clock = (frame.StageTick + interpolation) * World.Dt, pulled = Math.Clamp(((frame.StageTick - s.TautTick) + interpolation) * World.Dt / .16f, 0f, 1f);
        if (!s.Taut) pulled = 1f - pulled;
        int shown = body.Shown(e.Id.Key);
        bool gathers = CaptainBody.Gathers(shown);
        for (int i = 0; i < Captain.Chains; i++)
        {
            if (!frame.World.Enemies.TryGet(s.Men[i], out var man) || !man.IsAlive || held is not null && man != held || body.Ring(e.Id.Key, i, zoom) is not { } ring) continue;
            var at = Vector2.Lerp(man.PrevPos, man.Pos, interpolation);
            bool swung = man.Aloft > 0f, ahead = at.Y > origin.Y, slams = Captain.Acting(e, out var stage) && stage == Captain.Slam;
            if (held is not null && !ahead) return;
            var (jaw, high) = Jaw(man, e);
            var (from, to) = (origin + new Vector2(ring.At.X, ring.At.Y + ring.Lift), at + jaw);
            float far = Gravedigger.Ground(to - from).Length(), up = ring.Lift + lift;
            // 휘두르거나 점호로 내보낼 때는 늘 팽팽하다. 느슨하면 남는 길이만큼 처진다.
            // 비키려고 당길 때는 비킬 쪽의 사슬만 팽팽해진다.
            bool pulls = (s.Pulls >> i & 1) != 0;
            float taut = swung || far > Captain.ChainLength ? 1f : pulls ? pulled : 0f, slack = MathF.Max(0f, 1f - far / Captain.ChainLength), snap = pulls ? Snap(s, clock) : 0f;
            // 왼손이 사슬을 쥐고 당긴다. 갈비의 고리에서 손까지는 처지고 손에서 턱까지가 팽팽하다. 메친 뒤 무방비인 동안에는 놓고 있다.
            bool gripped = false;
            if ((gathers || swung && !(slams && CaptainBody.LetsGo(shown))) && body.Fist(e.Id.Key, zoom) is { } fist)
            {
                var grip = origin + new Vector2(fist.At.X, fist.At.Y + fist.Lift);
                if (held is null) Strand(from, up, grip, fist.Lift + lift, 0f, Hung, false);
                (from, up, gripped) = (grip, fist.Lift + lift, true);
            }
            Strand(from, up, to, high, taut, MathX.Lerp(16f + 46f * slack, .4f + (.5f + 2.2f * snap) * MathF.Sin(clock * 62f + i), taut), ahead, gripped);

            void Strand(Vector2 from, float up, Vector2 to, float high, float taut, float sag, bool ahead, bool gripped = false)
            {
                Rope? rope = null;
                if (slams && sag != Hung && e.Action.T >= .40f + .18f * i && _loads.Find(l => l.Key == man.Id.Key) is { Since: var since } load && !float.IsNaN(since))
                {
                    // 어깨에 멘 뒤부터 다 끌려 돌아올 때까지는 마디마다 무게를 셈한다.
                    rope = load.Chain ??= new();
                    rope.Step(Deep(from, up), Deep(to, high), clock, since < .02f, since < -Captain.SlamToss || since > 0f && e.Action.T > Captain.Hauls(e, i) - 1.4f * F);
                    taut = since < .05f ? .7f : .12f;
                    Vector3 Deep(Vector2 p, float z) => new(p.X, p.Y * FacingMath.IsoYScale, z);
                }
                // 처진 사슬은 그늘에 묻히고, 팽팽한 사슬은 쇳빛이 돌아 어두운 바닥에서도 곧은 줄로 읽힌다. 알파가 0 이라 더해지기만 한다.
                var iron = Color.Lerp(new Color(214, 214, 214), Color.White, taut) * alpha;
                var gleam = new Color(176, 134, 98, 0) * (alpha * taut * (.50f + .50f * (swung ? .5f : snap)));
                var side = MathX.NormalizeOr(new Vector2(from.Y - to.Y, to.X - from.X), Vector2.UnitX) * new Vector2(1f, .5f);
                int samples = rope is null ? 26 : 60;
                var (last, lastUp) = (from, up);
                float left = Pitch * .5f * zoom;
                int links = 0;
                for (int n = 1; n <= samples; n++)
                {
                    float u = n / (float)samples, bow = 4f * u * (1f - u), raw = MathX.Lerp(up, high, u) - sag * bow, lies = Math.Clamp(1f - raw / 6f, 0f, 1f);
                    var foot = Vector2.Lerp(from, to, u) + side * (bow * (1f - taut) * (2.5f * MathF.Sin(clock * 1.7f + i * 2f + u * 4f) + 4f * lies * MathF.Sin(u * 19f + i)));
                    if (rope is not null) (foot, raw) = rope.Sample(u);
                    float now = MathF.Max(1f, raw), step = Vector2.Distance(last - new Vector2(0f, lastUp), foot - new Vector2(0f, now));
                    if (step < 1e-3f) continue;
                    var way = (foot - last - new Vector2(0f, now - lastUp)) / step;
                    for (; left <= step; left += Pitch * zoom)
                    {
                        float q = left / step;
                        var (p, l) = (Vector2.Lerp(last, foot, q), MathX.Lerp(lastUp, now, q));
                        links++;
                        bool near = ahead && u > .5f;
                        if (held is null ? near || p.Y >= origin.Y != front : !near) continue;
                        // 고리마다 닳은 만큼 밝기와 크기가 다르고, 처졌을 때는 제멋대로 틀어진다.
                        float worn = StableHash.ToUnit(StableHash.Of((uint)links, (uint)i, 91u)), skew = StableHash.ToUnit(StableHash.Of((uint)links, (uint)i, 92u)) - .5f;
                        float turn = MathF.Atan2(way.Y, way.X) + skew * MathX.Lerp(.5f, .1f, taut), size = Texel * zoom * (.94f + .14f * worn), deep = room ? Math.Clamp((p.Y + 2f) / 4096f, 1e-5f, 1f) : 0f;
                        var box = links % 2 == 0 ? Flat : Side;
                        batch.Draw(sheet, (p - new Vector2(0f, l)).ToXna(), box, Color.Lerp(iron, Color.Black * alpha, .2f * (1f - worn)), turn, new XnaVector2(16f, 12f), size, SpriteEffects.None, deep);
                        if (gripped && links <= 3) batch.Draw(sheet, (p - new Vector2(0f, l)).ToXna(), box, Gripped * (alpha * (.45f + .55f * taut)), turn, new XnaVector2(16f, 12f), size, SpriteEffects.None, deep);
                        if (taut > .05f) batch.Draw(sheet, (p - new Vector2(0f, l)).ToXna(), box, gleam * (.7f + .5f * worn), turn, new XnaVector2(16f, 12f), size, SpriteEffects.None, deep);
                    }
                    left -= step;
                    (last, lastUp) = (foot, now);
                }
            }
        }
    }
}
