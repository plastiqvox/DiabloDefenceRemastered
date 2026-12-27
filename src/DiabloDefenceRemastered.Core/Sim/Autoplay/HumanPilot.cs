using DiabloDefenceRemastered.Core.Geometry;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using DiabloDefenceRemastered.Core.Sim.Heroes;
using DiabloDefenceRemastered.Core.Sim.Projectiles;

namespace DiabloDefenceRemastered.Core.Sim.Autoplay;

/// <summary>
/// 사람이 키보드로 하는 것처럼 싸우는 손(2026-12-25 — <c>--autoplay-player</c>, 밸런스 확인용 <c>tools/BalanceRun</c>). 카드·문·상인은 <see cref="AutoplayPolicy"/> 가 그대로 고른다.
/// <list type="bullet">
/// <item>눈: 화면 안이고 시야 안인 것만 안다. 예고·탄·공격 준비는 보인 때부터 <see cref="HumanSkill.Reaction"/> 이 지나야 알아차리고, 급한 <see cref="HumanSkill.Attention"/> 개만 챙긴다.</item>
/// <item>발: 방향키 여덟 방향과 멈춤을 견줘 가장 덜 위험한 쪽을 고르고, <see cref="HumanSkill.Think"/> 동안 그 키를 붙든다. 급하지 않으면 뒤돌거나 방금 떠난 쪽으로 되돌아가지 않는다.
/// 싸우지 않을 때는 스틱을 민 것처럼 곧장 걷는다(아이소메트릭 길은 여덟 방향 사이로 뻗어, 키로 걸으면 계단처럼 꺾인다).</item>
/// <item>손: 조준 입력을 쓰지 않는다(바라보는 쪽으로 저절로 잡히는 대상). 서서 쏴도 되겠다 싶을 때 주문을 누르고, 걸어서 못 피하면 대시한다. 누르는 때는 조금씩 어긋난다.</item>
/// </list>
/// 난수는 판 씨앗과 방에서 나온 자기 흐름 하나만 쓴다 — 월드 난수를 건드리지 않아 같은 씨앗이면 같은 판이다.
/// </summary>
internal sealed class HumanPilot(HumanSkill skill, AutoplayPolicy policy)
{
    private const float HalfWidth = 480f, HalfHeight = 270f;
    /// <summary>이 시간(초) 앞까지 내다본다.</summary>
    private const float Horizon = 0.9f;

    private struct Notice
    {
        public int Tick;         // 이 틱부터 안다
        public float Error;      // 거리 어림 오차(px) — 위협마다 한 번 정한다
        public bool Dash;        // 급하면 대시를 떠올리나
        public int Seen;
    }

    private enum Kind : byte { Blast, Shot, Wave, Rush, Pool }

    private readonly record struct Threat(Kind Kind, Vector2 From, Vector2 To, Vector2 Vel, float Reach, float Time, bool Dash, Projectile? Blade = null);

    private static readonly Vector2[] Keys = [.. Enumerable.Range(0, 8).Select(i => new Vector2(MathF.Cos(i * MathF.PI / 4f), MathF.Sin(i * MathF.PI / 4f)))];

    private readonly Dictionary<EntityId, Notice> _notices = [];
    private readonly Dictionary<EntityId, Notice> _windups = [];
    private readonly List<EntityId> _stale = [];
    private readonly List<Threat> _threats = [];
    private readonly List<Enemy> _near = [];
    private RandomStream _rng = new(1);
    private Vector2 _move;
    private bool _sprint;
    private int _thinkAt, _phaseTick, _castAt, _blinkAt, _blinkLock, _drinkAt, _guardAt, _freeUntil;
    private Vector2 _blinkDir;
    private CommandButtons _spell;
    private RoomPhase _phase;
    private float _potionAt;
    private float _escape;   // 지금 고른 발걸음에 남는 위험. 비켜도 나아지지 않으면 쏘면서 버틴다.
    private Vector2 _lastPos;
    private int _movedTick;
    private Vector2 _left;   // 마지막으로 놓은 키와 그 틱
    private int _leftTick;
    private readonly float[] _whim = new float[Keys.Length + 1];
    private int _whimAt;

    /// <summary>놓은 지 이만큼(초) 안 된 쪽으로는 웬만하면 되돌아가지 않는다.</summary>
    private const float Memory = 1f;

    public void Begin(World world)
    {
        _rng = new RandomStream(world.Rng.Seed ^ StableHash.Of(skill.Id) ^ ((ulong)(world.Room?.Plan.Number ?? 0) << 40));
        _notices.Clear();
        _windups.Clear();
        _move = Vector2.Zero;
        _sprint = false;
        _spell = CommandButtons.None;
        _thinkAt = _phaseTick = _movedTick = world.Tick;
        _castAt = _blinkAt = _drinkAt = _guardAt = -1;
        _blinkLock = _freeUntil = 0;
        _left = Vector2.Zero;
        _leftTick = 0;
        _whimAt = world.Tick;
        _phase = world.Room?.Phase ?? RoomPhase.Survive;
        _potionAt = PotionLine();
        _lastPos = world.Hero.Pos;
    }

    private float PotionLine() => Math.Clamp(skill.PotionAt + Gauss() * 0.07f, 0.12f, 0.8f);

    private float Gauss()
    {
        // 두 값의 합으로 종 모양을 어림한다. 끝이 ±2.4 에서 잘려 터무니없는 반응이 나오지 않는다.
        return (_rng.NextFloat() + _rng.NextFloat() + _rng.NextFloat() + _rng.NextFloat() - 2f) * 1.2f / 0.69f;
    }

    private static int Ticks(float seconds) => Math.Max(0, (int)MathF.Round(seconds * World.TicksPerSecond));

    private int Delay(float mean) => Ticks(MathF.Max(mean * 0.45f, mean * (1f + Gauss() * skill.ReactionSpread)));

    public PlayerCommand Next(World world)
    {
        var hero = world.Hero;
        var phase = world.Room?.Phase ?? RoomPhase.Survive;
        if (phase != _phase)
        {
            _phase = phase;
            _phaseTick = world.Tick + Delay(0.5f);
            _thinkAt = world.Tick;
        }
        if (hero.Dead || world.Outcome != RunOutcome.Running) return PlayerCommand.None;
        if (phase >= RoomPhase.Reward) return Stroll(world);
        if (policy.RoadWay(world) is { } way)
        {
            Travel(world, way.Move);
            return way with { Move = _move };
        }

        var alerted = Look(world);
        var buttons = Potions(world) | Guard(world);
        // 새 위협이 잇따라 보여도 방금 바꾼 키는 손이 따라올 만큼 붙든다.
        var settled = _leftTick + Ticks(MathF.Max(0.15f, skill.Think * 0.7f));
        if (world.Tick >= _thinkAt || (alerted && world.Tick >= settled))
        {
            Think(world);
            _thinkAt = world.Tick + Math.Max(3, Delay(skill.Think));
        }
        if (_blinkAt >= 0 && world.Tick >= _blinkAt)
        {
            _blinkAt = -1;
            if (CanBlink(world))
            {
                _blinkLock = world.Tick + Ticks(0.35f);
                _thinkAt = world.Tick + Ticks(0.2f);
                Press(world, _blinkDir);
                return new PlayerCommand(_blinkDir, buttons | CommandButtons.Blink);
            }
        }
        buttons |= Spells(world);
        if (_sprint && _move != Vector2.Zero) buttons |= CommandButtons.Sprint;
        return new PlayerCommand(_move, buttons);
    }

    // ── 싸움이 끝난 뒤 ─────────────────────────────────────

    /// <summary>한숨 돌리고 보상과 문으로 걷는다. 길은 정책이 고른다.</summary>
    private PlayerCommand Stroll(World world)
    {
        var plan = policy.Decide(world);
        if ((plan.Buttons & CommandButtons.Exit) != 0) return plan;
        if (world.Tick < _phaseTick) return PlayerCommand.None;
        Travel(world, plan.Move);
        return new PlayerCommand(_move);
    }

    /// <summary>길을 따라 곧장 걷는다. 꺾이는 곳에서만 방향을 바꾼다.</summary>
    private void Travel(World world, Vector2 want)
    {
        if (world.Tick < _thinkAt) return;
        want = MathX.NormalizeOr(want, Vector2.Zero);
        if (Vector2.Dot(want, _move) < 0.998f) Press(world, want);
        _thinkAt = world.Tick + Ticks(0.1f);
    }

    /// <summary>싸우는 동안 목표 쪽으로 걷는다.</summary>
    private void Walk(World world, Vector2 want)
    {
        var hero = world.Hero;
        if (Vector2.DistanceSquared(hero.Pos, _lastPos) > 9f || want == Vector2.Zero)
        {
            _lastPos = hero.Pos;
            _movedTick = world.Tick;
        }
        // 모서리에 걸리면 잠깐 정확한 각도로 빠져나온다(사람은 키를 번갈아 눌러 빠져나온다).
        if (world.Tick - _movedTick > World.TicksPerSecond / 2) _freeUntil = world.Tick + World.TicksPerSecond / 2;
        if (want == Vector2.Zero) Press(world, want);
        else if (world.Tick < _freeUntil) Press(world, MathX.NormalizeOr(want, want));
        else if (!Holds(world, want)) Press(world, Snap(want));
    }

    /// <summary>누른 키가 아직 쓸 만한가. 목표가 두 키 사이에 있으면 한 키로 쭉 가다가 한 번만 꺾는다 — 매번 가까운 키를 고르면 지그재그로 걷는다.</summary>
    private bool Holds(World world, Vector2 want) =>
        Array.IndexOf(Keys, _move) >= 0 && Vector2.Dot(_move, MathX.NormalizeOr(want, want)) > 0.76f
        && world.Nav.HasClearLine(world.Hero.Pos, world.Hero.Pos + _move * 30f, world.Hero.Radius);

    private void Press(World world, Vector2 dir)
    {
        if (dir == _move) return;
        if (_move != Vector2.Zero) _left = _move;
        _leftTick = world.Tick;
        _move = dir;
    }

    private static Vector2 Snap(Vector2 want)
    {
        var best = Keys[0];
        foreach (var k in Keys) if (Vector2.Dot(k, want) > Vector2.Dot(best, want)) best = k;
        return best;
    }

    // ── 눈 ───────────────────────────────────────────────

    private static bool OnScreen(World world, Vector2 p, float slack = 0f)
    {
        var d = Vector2.Abs(p - world.Hero.Pos);
        return d.X <= HalfWidth + slack && d.Y <= HalfHeight + slack && world.Visibility.IsVisible(p);
    }

    private bool Track(Dictionary<EntityId, Notice> seen, EntityId id, int tick, float reaction)
    {
        if (seen.TryGetValue(id, out var n))
        {
            seen[id] = n with { Seen = tick };
            return n.Tick == tick;
        }
        n = new Notice { Tick = tick + Delay(reaction), Error = Gauss() * skill.Judge, Dash = _rng.NextFloat() < skill.DashSense, Seen = tick };
        seen[id] = n;
        return false;
    }

    /// <summary>보이는 위협을 적어 둔다. 이번 틱에 새로 알아차린 것이 있으면 참.</summary>
    private bool Look(World world)
    {
        var tick = world.Tick;
        var alerted = false;
        foreach (var t in world.Telegraphs.Items)
            if (!t.Removed && t.Faction == Faction.Enemy && t.TimeLeft > 0f && (OnScreen(world, t.Pos) || OnScreen(world, t.End))) alerted |= Track(_notices, t.Id, tick, skill.Reaction);
        foreach (var p in world.Projectiles.Items)
            if (!p.Removed && p.Faction == Faction.Enemy && OnScreen(world, p.Pos)) alerted |= Track(_notices, p.Id, tick, skill.Reaction);
        foreach (var h in world.Hazards.Items)
            if (!h.Removed && h.Faction == Faction.Enemy && OnScreen(world, h.Nearest(world.Hero.Pos))) alerted |= Track(_notices, h.Id, tick, skill.Reaction);
        _near.Clear();
        foreach (var e in world.Enemies.Items)
        {
            if (!e.IsAlive || !OnScreen(world, e.Pos)) continue;
            _near.Add(e);
            // 공격 동작은 시작한 뒤에야 알아본다. 끝나면 지워 다음 공격을 새로 본다.
            if (e.Action.Active || e.Igniting) alerted |= Track(_windups, e.Id, tick, skill.Reaction);
        }
        Forget(_notices, tick);
        Forget(_windups, tick);
        return alerted;
    }

    private void Forget(Dictionary<EntityId, Notice> seen, int tick)
    {
        _stale.Clear();
        foreach (var (id, n) in seen) if (n.Seen < tick - 2) _stale.Add(id);
        foreach (var id in _stale) seen.Remove(id);
    }

    private void Gather(World world)
    {
        var hero = world.Hero;
        var tick = world.Tick;
        _threats.Clear();
        foreach (var t in world.Telegraphs.Items)
        {
            if (t.Removed || !_notices.TryGetValue(t.Id, out var n) || n.Tick > tick || t.TimeLeft <= 0f) continue;
            if (!AutoplayPolicy.TryDanger(world, t, out var from, out var end, out var reach)) continue;
            _threats.Add(new Threat(Kind.Blast, from, end, default, reach + 6f + n.Error, t.TimeLeft, n.Dash));
        }
        foreach (var p in world.Projectiles.Items)
        {
            if (p.Removed || !_notices.TryGetValue(p.Id, out var n) || n.Tick > tick) continue;
            if (p.Def.Wave is not null)
            {
                if (BladeWave.Approaches(p, hero.Pos, hero.Radius + 8f, out var wave, out var aside)) _threats.Add(new Threat(Kind.Wave, p.Pos, aside, p.Vel, 0f, wave, n.Dash, p));
                continue;
            }
            var hit = p.Radius + (p.Def.HeroHitRadius ?? hero.Radius) + 6f + n.Error * 0.6f;
            var r = hero.Pos - p.Pos;
            var speed = p.Vel.Length();
            if (speed < 1f) { _threats.Add(new Threat(Kind.Pool, p.Pos, p.Pos, default, hit, 0f, n.Dash)); continue; }
            var along = Vector2.Dot(r, p.Vel) / speed;
            // 지나갔거나 멀리 비껴가는 탄은 신경 쓰지 않는다.
            if (along < -hit || along > speed * 1.4f || (r - p.Vel / speed * along).Length() > hit + 90f) continue;
            _threats.Add(new Threat(Kind.Shot, p.Pos, p.Pos, p.Vel, hit, MathF.Max(0f, along / speed), n.Dash));
        }
        foreach (var h in world.Hazards.Items)
            if (!h.Removed && _notices.TryGetValue(h.Id, out var n) && n.Tick <= tick)
                _threats.Add(new Threat(Kind.Pool, h.Pos, h.Pos + h.Span, default, h.Radius + hero.Radius * 0.5f + 4f + n.Error * 0.6f, 0f, false));
        foreach (var e in _near)
        {
            var vel = (e.Pos - e.PrevPos) / World.Dt;
            if (e.Def.Id == GateKnight.Id)
            {
                // 문지기 기사는 몸이 아니라 칼이 다친다. 달려와도 칼이 오는 때를 본다.
                if (_windups.TryGetValue(e.Id, out var strike) && strike.Tick <= tick && GateKnight.Danger(e, hero.Pos, hero.Radius, out var from, out var to, out var reach, out var due))
                    _threats.Add(new Threat(Kind.Blast, from, to, default, reach + 6f + strike.Error, due, strike.Dash));
                continue;
            }
            // 걷는 적보다 훨씬 빠르면 달려드는 중이다.
            if (vel.LengthSquared() < 190f * 190f || !_windups.TryGetValue(e.Id, out var n) || n.Tick > tick) continue;
            var r = hero.Pos - e.Pos;
            if (Vector2.Dot(r, vel) <= 0f) continue;
            _threats.Add(new Threat(Kind.Rush, e.Pos, e.Pos, vel, e.Radius + hero.Radius + 8f + n.Error, r.Length() / vel.Length(), n.Dash));
        }
        _threats.Sort(static (a, b) => a.Time.CompareTo(b.Time));
        if (_threats.Count > skill.Attention) _threats.RemoveRange(skill.Attention, _threats.Count - skill.Attention);
    }

    // ── 발 ───────────────────────────────────────────────

    /// <summary><paramref name="dir"/> 로 <paramref name="speed"/> 만큼 걸을 때 맞을 위험. 0 이면 안전하다. 가장 급한 것의 시각도 준다.</summary>
    private float Harm(World world, Vector2 dir, float speed, float horizon, out float soonest, out bool dash)
    {
        var hero = world.Hero.Pos;
        var harm = 0f;
        soonest = float.PositiveInfinity;
        dash = false;
        foreach (var t in _threats)
        {
            var hit = false;
            var time = t.Time;
            switch (t.Kind)
            {
                case Kind.Blast:
                {
                    if (time > horizon + 0.7f) break;
                    var at = hero + dir * speed * MathF.Min(time, 1.2f);
                    var depth = t.Reach - Vector2.Distance(at, Geo.ClosestOnSegment(at, t.From, t.To));
                    if (depth <= 0f) break;
                    hit = true;
                    harm += 5f + depth * 0.06f;
                    break;
                }
                case Kind.Shot or Kind.Rush:
                {
                    var r = hero - t.From;
                    var v = dir * speed - t.Vel;
                    var vv = v.LengthSquared();
                    time = vv < 1f ? 0f : Math.Clamp(-Vector2.Dot(r, v) / vv, 0f, horizon);
                    var gap = (r + v * time).Length() - t.Reach;
                    if (gap < 0f)
                    {
                        hit = true;
                        harm += 5f * (1f - 0.5f * time / Horizon);
                    }
                    else if (gap < 14f) harm += 0.7f * (1f - gap / 14f);
                    break;
                }
                case Kind.Wave:
                    if (time > horizon) break;
                    harm += 3f - 2.5f * Vector2.Dot(dir, t.To);
                    hit = true;
                    break;
                default:
                {
                    var at = hero + dir * speed * MathF.Min(horizon, 0.35f);
                    var depth = t.Reach - Vector2.Distance(at, Geo.ClosestOnSegment(at, t.From, t.To));
                    if (depth > 0f) harm += 2.2f + depth * 0.05f;
                    break;
                }
            }
            if (!hit || time >= soonest) continue;
            soonest = time;
            dash = t.Dash;
        }
        return harm;
    }

    /// <summary>적마다 몸 둘레의 위험한 거리(두 몸 사이 px). 공격 동작을 알아본 적은 더 넓게 본다.</summary>
    private float Swing(World world, Enemy e, out bool striking)
    {
        striking = _windups.TryGetValue(e.Id, out var n) && n.Tick <= world.Tick;
        if (e.Igniting && striking) return 62f - e.Radius + n.Error * 0.5f;
        return striking ? e.TouchReach + 28f + n.Error * 0.5f : e.TouchReach + 14f;
    }

    /// <summary><paramref name="t"/> 초 뒤 <paramref name="at"/> 에 있을 때 둘레 적이 주는 부담. 적은 그사이 이쪽으로 걸어온다고 본다.</summary>
    private float Pressure(World world, Vector2 at, float t)
    {
        var hero = world.Hero;
        var sum = 0f;
        foreach (var e in _near)
        {
            if (e.Life is LifeState.Entering or LifeState.Emerging) continue;
            var body = e.Radius + hero.Radius;
            var to = at - e.Pos;
            var dist = to.Length();
            var swing = Swing(world, e, out var striking);
            // 휘두르는 중인 적은 조금만 다가온다.
            var gap = MathF.Max(0f, dist - body);
            var d = MathF.Max(0f, gap - MathF.Min(gap, e.MoveSpeed * t * (striking ? 0.35f : 0.9f)));
            if (d > 150f) continue;
            if (d < swing) sum += (striking ? 2.6f : 1.5f) * (1f - d / swing) + (striking ? 1.2f : 0.3f);
            var u = 1f - d / 150f;
            sum += 0.55f * u * u;
        }
        return sum;
    }

    /// <summary>그쪽으로 막히지 않고 갈 수 있는 거리(px).</summary>
    private static float Free(World world, Vector2 dir, float length)
    {
        var hero = world.Hero;
        float lo = 0f, hi = length;
        if (world.Nav.HasClearLine(hero.Pos, hero.Pos + dir * hi, hero.Radius)) return hi;
        for (var i = 0; i < 3; i++)
        {
            var mid = (lo + hi) * 0.5f;
            if (world.Nav.HasClearLine(hero.Pos, hero.Pos + dir * mid, hero.Radius)) lo = mid;
            else hi = mid;
        }
        return lo;
    }

    // 내다보는 때(초)와 무게. 뒤의 것은 막다른 곳으로 몰리지 않게 한다.
    private static readonly (float T, float Weight)[] Ahead = [(0.25f, 0.4f), (0.6f, 0.35f), (1.1f, 0.25f)];

    private void Think(World world)
    {
        var hero = world.Hero;
        var tick = world.Tick;
        Gather(world);
        var rules = world.Defs.Rules.Hero?.Blink;
        var stamina = rules is null ? 0f : hero.Stamina - HeroBlink.Cost(hero, rules);
        var speed = hero.MoveSpeed > 0f && !hero.Sprinting && hero.SpellCast <= 0f && hero.ChannelSlot < 0 && !Weapons.HeroStrike.Swinging(hero) ? hero.MoveSpeed : HeroStats.MoveSpeed(hero);
        var (goal, weight) = Goal(world);
        var target = Target(world);
        var (near, far) = Range(world);
        var best = float.PositiveInfinity;
        var pick = Vector2.Zero;
        float pickHarm = 0f, pickSoon = float.PositiveInfinity, pickFree = 0f;
        bool pickDash = false, run = false;
        // 달리기는 대시 한 번 분을 남기고 쓴다.
        var gaits = rules is not null && !hero.Exhausted && stamina > 8f ? 2 : 1;
        // 마음이 끌리는 쪽은 천천히 바뀐다. 볼 때마다 새로 뽑으면 갈팡질팡한다.
        if (tick >= _whimAt)
        {
            for (var i = 0; i < _whim.Length; i++) _whim[i] = _rng.NextFloat() * 0.18f;
            _whimAt = tick + Ticks(0.9f);
        }
        var recent = tick - _leftTick < Ticks(Memory) ? _left : Vector2.Zero;
        var going = _move != Vector2.Zero ? _move : recent;
        for (var gait = 0; gait < gaits; gait++)
        for (var i = gait == 0 ? -1 : 0; i < Keys.Length; i++)
        {
            var dir = i < 0 ? Vector2.Zero : Keys[i];
            var v = gait == 0 ? speed : speed * rules!.SprintMultiplier;
            var free = i < 0 ? 0f : Free(world, dir, v * Ahead[^1].T);
            var cost = Harm(world, dir, MathF.Min(v, free / 0.35f), Horizon, out var soon, out var dash);
            var harm = cost;
            foreach (var (t, w) in Ahead) cost += w * Pressure(world, hero.Pos + dir * MathF.Min(free, v * t), t);
            var left = cost;
            var at = hero.Pos + dir * MathF.Min(free, v * 0.45f);
            if (i >= 0)
            {
                if (free < 24f) cost += 1.6f;
                if (world.Nav.Clearance(at) is < 60f and var room) cost += 0.7f * (1f - MathF.Max(0f, room) / 60f);
                cost -= weight * Vector2.Dot(dir, goal);
                var turn = Vector2.Dot(dir, going);
                cost += turn > 0.9f ? -0.35f : turn < -0.5f ? 0.7f : 0f;
                if (turn < 0.9f && Vector2.Dot(dir, recent) > 0.9f) cost += 0.5f;
                if (gait == 1) cost += 0.3f + 0.5f * (1f - stamina / 70f) - (target is null && weight > 0f && stamina > 45f ? 0.4f : 0f);
            }
            else if (_move == Vector2.Zero) cost -= 0.15f;
            if (target is not null)
            {
                var d = Vector2.Distance(at, target.Pos);
                if (d < near) cost += (near - d) / 90f;
                else if (d > far) cost += (d - far) / 110f;
            }
            cost += _whim[i + 1];
            if (cost >= best) continue;
            best = cost;
            pick = dir;
            run = gait == 1;
            _escape = left;
            (pickHarm, pickSoon, pickDash, pickFree) = (harm, soon, dash, MathF.Min(free, v * 0.3f));
        }
        if (goal != Vector2.Zero && best < 1f && target is null) Walk(world, goal);
        else
        {
            _movedTick = tick;   // 서서 쏜 시간은 모서리에 걸린 시간이 아니다
            Press(world, pick);
        }
        _sprint = run;
        // 걸어서는 휘두르는 거리를 못 벗어나는 적이 있으면 구른다.
        foreach (var e in _near)
        {
            var swing = Swing(world, e, out var striking);
            if (!striking || !_windups[e.Id].Dash || e.Def.Id == GateKnight.Id) continue;
            var body = e.Radius + hero.Radius;
            if (Vector2.Distance(hero.Pos + pick * pickFree, e.Pos) - body > swing * 0.75f) continue;
            pickHarm = MathF.Max(pickHarm, 3f);
            pickSoon = MathF.Min(pickSoon, 0.3f);
            pickDash = true;
            break;
        }
        PlanDash(world, pickHarm, pickSoon, pickDash, best);
        if (_castAt >= 0 && tick > _castAt + World.TicksPerSecond) _castAt = -1;
    }

    /// <summary>싸울 상대가 안 보일 때 갈 곳: 남은 적, 중간 보스, 떨어진 물건.</summary>
    private (Vector2 Dir, float Weight) Goal(World world)
    {
        var hero = world.Hero;
        if (AutoplayPolicy.NearestPickup(world, AutoplayPolicy.PickupRadius) is { } gem && OnScreen(world, gem)) return (MathX.NormalizeOr(policy.PathDir(world, gem), Vector2.Zero), 0.9f);
        if (_near.Count > 0 && Target(world) is not null) return default;
        var hunt = _phase == RoomPhase.Cleanup || world.Room is { Plan.Kind: not RoomKind.Normal };
        if (AutoplayPolicy.Remaining(world).Nearest is { } n && (hunt || Vector2.Distance(n, hero.Pos) < 700f)) return (policy.PathDir(world, n), hunt ? 1.4f : 0.5f);
        return default;
    }

    private static Enemy? Target(World world) =>
        world.Enemies.Get(world.Hero.TargetId) is { IsTargetable: true } e && world.Visibility.IsVisible(e.Pos) ? e : null;

    /// <summary>지금 든 주문으로 싸우기 좋은 거리. 둘레를 때리는 주문이 준비되면 다가간다.</summary>
    private static (float Near, float Far) Range(World world)
    {
        var hero = world.Hero;
        for (var i = 0; i < WeaponSlots.SlotCount; i++)
        {
            ref readonly var slot = ref hero.Weapons[i];
            if (slot.Def is not { Guard: false } def || !(hero.ChannelSlot == i || Weapons.WeaponsSystem.CanCast(hero, slot))) continue;
            if (def.Pattern == "nova") return (55f, Weapons.WeaponStats.Resolve(def, slot.Level, hero.Stats, Weapons.FirePatterns.Of(def)).Radius * 0.75f);
            if (def.Pattern == "stream" && def.Base.TryGetValue("range", out var reach)) return (70f, reach * 0.75f);
            if (def.Strike) return (70f, AutoplayPolicy.StrikeRange(def, slot) * 0.9f);
        }
        return Target(world) is { Def.Rank: not DefRank.Normal } ? (185f, 290f) : (130f, 270f);
    }

    // ── 대시 ─────────────────────────────────────────────

    private bool CanBlink(World world)
    {
        var hero = world.Hero;
        return world.Defs.Rules.Hero?.Blink is { } rules && hero.DashTime <= 0f && hero.Stamina >= HeroBlink.Cost(hero, rules) && world.Tick >= _blinkLock;
    }

    /// <summary>걸어서는 못 피할 때만 구른다. 빠져나갈 자리가 있으면 바로, 없으면 맞는 순간에 맞춰 — 누르는 때는 솜씨만큼 어긋난다.</summary>
    private void PlanDash(World world, float harm, float soon, bool dash, float cost)
    {
        if (_blinkAt >= 0 || !CanBlink(world) || world.Defs.Rules.Hero?.Blink is not { } rules) return;
        var hero = world.Hero;
        var trapped = hero.TouchingCount >= 2 && cost > 2.5f || cost > 4.5f || hero.GrabTime > 0f;
        var threatened = harm >= 2.5f && soon <= 0.75f && dash;
        if (!threatened && !trapped)
        {
            // 스태미나가 차 있으면 자리를 옮길 때도 굴러 간다. 사람은 꼭 필요하지 않아도 분당 대여섯 번은 구른다.
            if (_move != Vector2.Zero && harm <= 0f && hero.Stamina >= HeroBlink.MaxStamina(world) - 8f && _rng.Chance(_near.Count == 0 ? 0.08f : 0.03f)) (_blinkAt, _blinkDir) = (world.Tick, _move);
            return;
        }
        var length = HeroBlink.Distance(hero, rules);
        var best = float.PositiveInfinity;
        var dir = Vector2.Zero;
        foreach (var k in Keys)
        {
            var land = HeroBlink.Destination(world, hero.Pos, k, rules);
            var gone = Vector2.Distance(hero.Pos, land);
            if (gone < 60f) continue;
            // 내린 자리에 남는 위험만 본다. 구르는 동안은 맞지 않는다.
            var left = 0.6f * Pressure(world, land, 0.35f) + 0.4f * Pressure(world, land, 0.9f) + (length - gone) * 0.01f;
            foreach (var t in _threats)
                if (t.Kind == Kind.Wave) left -= Vector2.Dot(k, -MathX.NormalizeOr(t.Vel, k));
                else if (t.Kind is Kind.Blast or Kind.Pool && t.Reach - Vector2.Distance(land, Geo.ClosestOnSegment(land, t.From, t.To)) is > 0f and var depth) left += 3f + depth * 0.03f;
                else if (t.Kind is Kind.Shot or Kind.Rush && MathF.Abs(Vector2.Dot(k, MathX.NormalizeOr(t.Vel, k))) is var along) left += along;
            left += _rng.NextFloat() * 0.2f;
            if (left >= best) continue;
            best = left;
            dir = k;
        }
        if (dir == Vector2.Zero) return;
        // 구르면 빠져나가는 자리면 알아챈 대로, 못 빠져나가면 닿는 순간에 무적을 맞춘다.
        var wait = threatened && (best > 2.5f || soon < 0.2f || _threats.Count > 0 && _threats[0].Kind == Kind.Wave) ? soon - 0.09f + Gauss() * skill.DashTiming : MathF.Abs(Gauss()) * 0.05f;
        _blinkDir = dir;
        _blinkAt = world.Tick + Ticks(MathF.Max(0f, wait));
    }

    // ── 손 ───────────────────────────────────────────────

    private CommandButtons Spells(World world)
    {
        var hero = world.Hero;
        // 얼음 검은 박자에 맞춰 한 번씩 누른다. 때가 아니면 손을 뗀다
        if (Weapons.HeroStrike.HeldSlot(hero) >= 0 && !Weapons.HeroStrike.OnBeat(world))
        {
            _castAt = -1;
            return _spell = CommandButtons.None;
        }
        if (hero.SpellCast > 0f) return _spell;      // 누른 채로 기다린다
        var d = Target(world) is { } e ? Vector2.DistanceSquared(e.Pos, hero.Pos) : float.PositiveInfinity;
        var want = AutoplayPolicy.SpellButtons(world, d, _move);
        if (want == CommandButtons.None)
        {
            _castAt = -1;
            return _spell = CommandButtons.None;
        }
        // 서서 쏘는 동안 맞겠다 싶으면 참는다. 채널은 한창 쏘는 중이라 조금 더 버틴다.
        var risk = Harm(world, Vector2.Zero, 0f, 0.42f, out _, out _) + Pressure(world, hero.Pos, 0.35f);
        if (risk > skill.Greed * (hero.ChannelSlot >= 0 ? 1.4f : 1f) && risk > _escape * 1.15f + 0.3f)
        {
            _castAt = -1;
            return _spell = CommandButtons.None;
        }
        if (hero.ChannelSlot >= 0 && want == _spell) return want;
        if (_castAt < 0) _castAt = world.Tick + Delay(skill.CastDelay * Rhythm(hero, want));
        if (world.Tick < _castAt) return CommandButtons.None;
        _castAt = -1;
        return _spell = want;
    }

    /// <summary>금세 다시 쓰는 주문은 키를 누른 채로 쏘므로 누르기까지 늦는 시간도 짧다. 얼음 검의 다음 타도 고르는 것이 아니라 박자를 따라 누르는 것이라 빠르다.</summary>
    private static float Rhythm(Hero hero, CommandButtons want)
    {
        for (var i = 0; i < WeaponSlots.SlotCount; i++)
        {
            ref readonly var slot = ref hero.Weapons[i];
            if (slot.Def is not { } def || Weapons.WeaponsSystem.SpellIndex(hero, i) is not (>= 0 and var key) || Weapons.WeaponsSystem.SpellButtons[key] != want) continue;
            if (def.Strike && slot.Pattern.Active) return 0.4f;
            var stats = Weapons.WeaponStats.Resolve(def, slot.Level, hero.Stats, Weapons.FirePatterns.Of(def));
            return stats.HasCooldown ? Math.Clamp(stats.Cooldown / 0.8f, 0.1f, 1f) : 1f;
        }
        return 1f;
    }

    private CommandButtons Guard(World world)
    {
        var want = AutoplayPolicy.GuardButtons(world);
        if (want == CommandButtons.None)
        {
            _guardAt = -1;
            return want;
        }
        if (_guardAt < 0) _guardAt = world.Tick + Ticks(MathF.Abs(Gauss()) * skill.DashTiming);
        return world.Tick >= _guardAt ? want : CommandButtons.None;
    }

    private CommandButtons Potions(World world)
    {
        var hero = world.Hero;
        var buttons = CommandButtons.None;
        if (AutoplayPolicy.ShouldDrinkMana(world) && _rng.Chance(0.05f)) buttons |= CommandButtons.DrinkMana;
        if (hero.Heal.Active || hero.Potions + hero.RejuvPotions <= 0 || hero.Hp >= hero.MaxHp * _potionAt) { _drinkAt = -1; return buttons; }
        if (_drinkAt < 0) _drinkAt = world.Tick + Delay(skill.Reaction * 1.5f);
        if (world.Tick < _drinkAt) return buttons;
        _drinkAt = -1;
        _potionAt = PotionLine();
        return buttons | (hero.Potions > 0 ? CommandButtons.Drink : CommandButtons.DrinkRejuv);
    }
}
