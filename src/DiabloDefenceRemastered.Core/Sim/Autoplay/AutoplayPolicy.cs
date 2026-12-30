using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Geometry;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using DiabloDefenceRemastered.Core.Sim.Projectiles;
using DiabloDefenceRemastered.Core.Sim.Heroes;

namespace DiabloDefenceRemastered.Core.Sim.Autoplay;

/// <summary>자동 조작 이동 모드(v0.6.1 — 9절 <c>--autoplay-visit</c>, 게임 <c>AppOptions.AutoplayVisit</c>). Core 에 두어 <c>Scenario</c> 시험도 쓴다.</summary>
public enum AutoplayVisit : byte
{
    /// <summary>보통 자동 조작.</summary>
    None,
    /// <summary>이동 규칙에 더해 맵의 방 기준점(<c>room_*</c>)을 이름 순으로 차례로 들른다(기준점 쪽 가중 0.8, 반경 60 안이면 다음 방, 40초 넘으면 넘김).</summary>
    Rooms,
}

/// <summary>방 들르기 기록 하나(닿음 또는 넘김). WP6 이 새 기록마다 로그 <c>VISIT</c>·<c>VISIT_SKIP</c> 줄을 쓴다. <paramref name="MapId"/>(v0.7) = 그 방 맵(로그 <c>map=</c>).</summary>
public readonly record struct RoomVisit(string MapId, string RoomId, int StageTick, bool Skipped);

/// <summary>안쪽 방 하나의 누적(판 끝 <c>VISITS</c> 줄): 들른 수·넘긴 수·방 안에 있던 틱·그동안 받은 피해. v0.7: 키 = (맵 ID, 기준점 ID) — 판 전체에서 그 판이 쓴 맵마다.</summary>
public readonly record struct RoomVisitStats(string MapId, string RoomId, int Visits, int Skips, int TicksInside, float DamageInside);

/// <summary>자동 조작이 문 단계를 <c>rules.rooms.autoplay_door_skip</c> 안에 못 끝내 <c>CommandButtons.Exit</c> 로 나간 기록(v0.7 — 로그 <c>DOOR_SKIP</c>, 시험 기준 0).</summary>
public readonly record struct DoorSkip(int Act, int Room, int StageTick);

/// <summary>보상·문 단계가 <c>autoplay_door_skip</c> 안에 안 끝난 기록(v0.7.1 — 로그 <c>REWARD_STALL</c>, 상태는 바꾸지 않음, 시험 기준 0).</summary>
public readonly record struct RewardStall(int Act, int Room, RoomPhase Phase, int StageTick);

/// <summary>
/// 자동 조작 정책 (설계서 3.4·8.1·9절, 기획 15절, 소유 WP4). 시험과 게임(--autoplay)이 같은 정책을 써서 같은 씨앗·같은 옵션이면 같은 판이 된다.
/// 판마다 인스턴스 하나(WP6 이 <c>new AutoplayPolicy(visit)</c>). 방 번호·다시 구할 시각 같은 상태는 인스턴스에 둔다 — 시뮬레이션 상태가 아니다(해시에 들지 않음, 같은 입력이면 같은 명령).
/// 안개를 무시한다(월드의 시야 상태를 읽지 않는다 — 10.1 소스 검사). 메뉴 넘김은 WP6 AutoplayDriver.
/// <list type="bullet">
/// <item>이동: 반경 200 안 적에게서 멀어짐(거리 역수 가중 합) + 반경 300 안 가장 가까운 획득물 쪽 0.6 + 맵 가장자리에서 가운데 쪽.</item>
/// <item>발 붙들기(2026-12-26, <see cref="Settle"/>): 합이 매 틱 뒤집혀도 가던 쪽을 잠깐 지킨다. 가던 쪽이 탄이나 예고에 걸릴 때만 바로 비킨다.</item>
/// <item>방(v0.7·v0.8): 정리 단계 남은 적 ≤ 10 이면 가장 가까운 적 쪽 길 방향 0.8, 정예 방 생성이 멈추면 중간 보스와 보스 거리를 지킴, 보상 단계는 보상 물체·<c>GatesExit</c> 상자로,
/// 문 단계는 문 우선순위로 고른 문의 나가는 자리로. 문 단계가 <c>autoplay_door_skip</c> 을 넘으면 <c>Exit</c> 명령 + <see cref="DoorSkips"/>, 보상 단계가 넘으면 <see cref="RewardStalls"/>.</item>
/// <item>방마다 판단 상태는 월드가 바뀔 때 비운다(v0.8 — 계단 저장으로 끊고 이은 판이 같게).</item>
/// <item>보스 탄막(v0.9.4, 6.20 ⑪ — 기획 15절): 다가오는 적 탄을 피해 탄 길에 수직으로 비킴(<see cref="Dodge"/>), 보스와 180~280 을 두고 한쪽으로 둘레를 돎(<see cref="BossOrbit"/>). 탄·보스가 없으면 0.</item>
/// <item>회피 대시(보스 묶음 B, 6.20 ㉒ — 기획 15절): <see cref="ShouldBlink"/> 이면 그 틱에 <c>Blink</c> + 이동 = 그 방향(물약 <c>Drink</c> 와 같은 길).</item>
/// </list>
/// </summary>
public sealed class AutoplayPolicy
{
    /// <summary>정리 단계에서 남은 적을 쫓기 시작하는 수(v0.8: 정책 상수 — <c>remaining_marker</c> 키는 없앰).</summary>
    public const int ChaseRemaining = 10;
    public const float AvoidRadius = 200f, PickupRadius = 300f, VisitReach = 60f, VisitTimeout = 40f;
    /// <summary>길 다음 칸을 다시 구하는 간격(틱, 0.5s).</summary>
    public const int PathRefreshTicks = 30;
    /// <summary>상인 문을 보물 상자와 같은 순위로 올리는 지갑(기획 15절 v0.9 첫 값 — 자동 조작 판이 상인 창을 지나가게).</summary>
    public const int MerchantGold = 150;
    /// <summary>탄 피하기(6.20 ⑪): 보는 반경(px)·앞을 보는 시간(초)·판정 여유(px)·가중.</summary>
    public const float DodgeRadius = 200f, DodgeLookahead = 0.8f, DodgeMargin = 10f, DodgeWeight = 2f;
    /// <summary>보스 둘레 돌기(6.20 ⑪): 거리 띠(px)·띠 밖 가중·접선 가중.</summary>
    public const float OrbitMin = 180f, OrbitMax = 280f, OrbitRadialWeight = 0.6f, OrbitTangentWeight = 0.4f;
    /// <summary>발 붙들기: 크게 꺾은 뒤 다시 크게 꺾기까지(틱, 0.5s)·이동 합을 따라가는 비율(틱마다)·걷기 시작하는 합·멈추는 합.</summary>
    public const int HoldTicks = 30;
    public const float SteadyRate = 0.15f, SteadyStart = 0.25f, SteadyStop = 0.1f;

    private readonly List<RoomVisit> _events = [];
    private readonly Dictionary<(string Map, string Room), (int Visits, int Skips, int Ticks, float Damage)> _stats = [];
    private readonly List<DoorSkip> _doorSkips = [];
    private readonly List<RewardStall> _rewardStalls = [];

    // 방(월드)마다 판단 상태
    private World? _world;
    private int _visitIndex;
    private int _visitStartTick;
    private bool _stallLogged;
    private bool _skipLogged;
    private bool _shopBought;
    private Vector2 _pathTarget;
    private Vector2 _pathNext;
    private int _pathTick = int.MinValue;
    private int _blockedSince = -1;
    // 발 붙들기: 다듬은 이동 합, 지금 딛는 쪽, 마지막으로 크게 꺾은 틱
    private Vector2 _drift, _held;
    private int _driftTick, _turnTick;
    private bool _onPath;            // 이번 틱의 이동은 벽을 끼고 도는 길이라 그대로 간다
    private float _orbitSide;        // 보스를 도는 쪽(+1·−1, 0 = 아직 안 정함)
    private int _orbitTick;

    /// <param name="human">있으면 싸움을 사람처럼 한다(<see cref="HumanPilot"/>). 없으면 검증용 정책 그대로.</param>
    public AutoplayPolicy(AutoplayVisit visit, HumanSkill? human = null)
    {
        Visit = visit;
        _pilot = human is null ? null : new HumanPilot(human, this);
    }

    private readonly HumanPilot? _pilot;

    public AutoplayVisit Visit { get; }

    /// <summary>방 들르기 기록(닿음·넘김, 일어난 순서). <see cref="AutoplayVisit.None"/> 이면 늘 빈 목록.</summary>
    public IReadOnlyList<RoomVisit> Events => _events;

    /// <summary>안쪽 방마다 누적((맵 ID, 방 ID) 서수 순).</summary>
    public IReadOnlyList<RoomVisitStats> RoomStats =>
        [.. _stats.OrderBy(kv => kv.Key.Map, StringComparer.Ordinal).ThenBy(kv => kv.Key.Room, StringComparer.Ordinal)
                  .Select(kv => new RoomVisitStats(kv.Key.Map, kv.Key.Room, kv.Value.Visits, kv.Value.Skips, kv.Value.Ticks, kv.Value.Damage))];

    /// <summary>문 단계 넘김 기록(v0.7, 일어난 순서). WP6 이 새 기록마다 로그 <c>DOOR_SKIP</c>.</summary>
    public IReadOnlyList<DoorSkip> DoorSkips => _doorSkips;

    /// <summary>보상 단계 멈춤 기록(v0.7.1, 일어난 순서 — 방마다 한 번). WP6 이 새 기록마다 로그 <c>REWARD_STALL</c>.</summary>
    public IReadOnlyList<RewardStall> RewardStalls => _rewardStalls;

    /// <summary>
    /// 이번 스테이지 틱의 명령(v0.7 — v0.6 의 <c>Move</c> 를 대신함): 이동(길이 ≤ 1) + 방 규칙(9절 — 정리 추적·보상 집기·문 우선순위),
    /// 문 단계가 <c>autoplay_door_skip</c> 안에 안 끝나면 <see cref="CommandButtons.Exit"/> + <c>ExitIndex</c>. 정책 인스턴스는 판마다 하나(월드가 바뀌어도 그대로).
    /// </summary>
    public PlayerCommand Next(World world)
    {
        if (!ReferenceEquals(world, _world)) BeginWorld(world);
        if (world.Room?.Shop is { Open: true } open) return ShopCommand(world, open);   // 상인 창 앱 틱(v0.9 — 판 틱이 돌지 않음)
        if (_pilot is not null) return _pilot.Next(world);
        if (RoadWay(world) is { } way) return way;
        var command = Decide(world);
        if (ShouldDrink(world)) command = command with { Buttons = command.Buttons | CommandButtons.Drink };
        if (ShouldDrinkMana(world)) command = command with { Buttons = command.Buttons | CommandButtons.DrinkMana };
        var guard = GuardButtons(world);
        command = command with { Buttons = command.Buttons | guard };
        // 2026-11-29 소프트 타깃: 달아나며 싸워 바라보는 쪽이 적 반대라, 조준은 가장 가까운 적 쪽(사람의 오른쪽 스틱 자리)
        var aim = NearestEnemyDir(world, out var distanceSq);
        var escape = WarningEscape(world, _held);
        if (guard == CommandButtons.None && ShouldBlink(world, escape, out var blink))
            return command with { Aim = aim, Move = Swerve(world, blink), Buttons = command.Buttons | CommandButtons.Blink };
        command = command with { Move = escape.Dir != Vector2.Zero ? Commit(world, escape.Dir, escape.Time > 0.35f ? HoldTicks : HoldTicks / 4) : Settle(world, command.Move) };
        if (ShouldSprint(world, command.Move, escape, aim, distanceSq))
            command = command with { Buttons = command.Buttons | CommandButtons.Sprint };
        // 새 시전은 발을 묶는다. 예고 범위에서 빠져나온 뒤 다시 공격한다.
        if (escape.Inside) return command with { Aim = aim };
        return command with { Aim = aim, Buttons = command.Buttons | SpellButtons(world, distanceSq, command.Move) };
    }

    /// <summary>
    /// 발 붙들기(2026-12-26): 이동 합은 매 틱 다시 구해, 다가가는 힘과 물러나는 힘이 비기는 자리에서 방향이 뒤집힌다. 합을 조금씩 따라가고,
    /// 크게 꺾은 뒤 <see cref="HoldTicks"/> 동안은 다시 크게 꺾지 않으며, 힘이 비기면 선다. 걷는 쪽이 탄에 걸리면 바로 비키고, 예고 안으로 들어가게 되면 터질 때까지 선다.
    /// 싸움이 끝난 뒤의 길과 벽을 끼고 도는 길은 그대로 간다.
    /// </summary>
    private Vector2 Settle(World world, Vector2 want)
    {
        if (_onPath || world.Room is { Phase: >= RoomPhase.Reward }) return Swerve(world, want);
        var before = _held;
        var move = Steady(world, want);
        if (!Struck(world, _held)) return _held != Vector2.Zero && Enters(world, _held) ? Vector2.Zero : move;
        if (before != Vector2.Zero && before != _held && !Struck(world, before)) return Swerve(world, before);
        var dodge = MathX.NormalizeOr(Dodge(world), Vector2.Zero);
        return dodge == Vector2.Zero ? dodge : Commit(world, Slip(world, dodge, before), HoldTicks / 3);   // 서 있으면 비껴가는 탄은 서서 보낸다
    }

    private Vector2 Steady(World world, Vector2 want)
    {
        var passed = Math.Max(1, world.Tick - _driftTick);
        _driftTick = world.Tick;
        _drift = _held == Vector2.Zero && _drift == Vector2.Zero || passed > HoldTicks ? want : _drift + (want - _drift) * (1f - MathF.Pow(1f - SteadyRate, passed));
        var len = _drift.Length();
        if (len < (_held == Vector2.Zero ? SteadyStart : SteadyStop))
        {
            _held = Vector2.Zero;
            return Vector2.Zero;
        }
        var dir = _drift / len;
        if (_held != Vector2.Zero && Vector2.Dot(dir, _held) < 0.5f)
        {
            if (Holding(world, HoldTicks)) return _held * MathF.Min(1f, len);
            _turnTick = world.Tick;
        }
        _held = dir;
        return len > 1f ? dir : _drift;
    }

    private bool Holding(World world, int ticks) =>
        world.Tick - _turnTick < ticks && (world.Nav is null || world.Nav.HasClearLine(world.Hero.Pos, world.Hero.Pos + _held * 24f, world.Hero.Radius));

    /// <summary>비키되 방금 고른 쪽을 <paramref name="ticks"/> 동안 지킨다. 조준선은 주인공을 따라 돌아서, 매번 가까운 쪽을 고르면 그 위에서 떤다.</summary>
    private Vector2 Commit(World world, Vector2 dir, int ticks) =>
        Swerve(world, _held != Vector2.Zero && Vector2.Dot(dir, _held) < 0.7f && Holding(world, ticks) ? _held : dir);

    /// <summary>붙들지 않고 바로 간다. 다음 걸음은 이 방향에서 이어진다.</summary>
    private Vector2 Swerve(World world, Vector2 move)
    {
        var dir = MathX.NormalizeOr(move, Vector2.Zero);
        if (Vector2.Dot(dir, _held) < 0.7f) _turnTick = world.Tick;
        (_held, _drift, _driftTick) = (dir, move, world.Tick);
        return move;
    }

    /// <summary><paramref name="dir"/> 로 걸으면(0 이면 서 있으면) <see cref="DodgeLookahead"/> 안에 적 탄에 맞는가. 넓은 날은 어느 쪽이든 <see cref="Dodge"/> 가 정한다.</summary>
    private static bool Struck(World world, Vector2 dir)
    {
        var hero = world.Hero;
        var step = dir * HeroStats.MoveSpeed(hero);
        foreach (var p in world.Projectiles.Items)
        {
            if (p.Removed || p.Faction != Faction.Enemy || p.Motion == MotionKind.Orbit) continue;
            if (p.Def.Wave is not null)
            {
                if (BladeWave.Approaches(p, hero.Pos, hero.Radius + DodgeMargin, out var reach, out _) && reach < DodgeLookahead) return true;
                continue;
            }
            var r = hero.Pos - p.Pos;
            if (r.LengthSquared() > DodgeRadius * DodgeRadius) continue;
            var v = p.Vel - step;
            var vv = v.LengthSquared();
            var vr = Vector2.Dot(v, r);
            if (vv < 1e-6f || vr <= 0f) continue;
            var hit = p.Radius + (p.Def.HeroHitRadius ?? hero.Radius) + DodgeMargin * 0.5f;
            if ((r - v * Math.Clamp(vr / vv, 0f, DodgeLookahead)).LengthSquared() < hit * hit) return true;
        }
        return false;
    }

    /// <summary>탄 사이로 빠지는 쪽: 맞지 않는 방향 가운데 비키는 쪽(<paramref name="dodge"/>)과 가던 쪽에 가까운 것. 없으면 비키는 쪽 그대로.</summary>
    private static Vector2 Slip(World world, Vector2 dodge, Vector2 going)
    {
        var hero = world.Hero;
        var best = dodge;
        var score = Struck(world, dodge) ? -9f : 1f + 0.5f * Vector2.Dot(dodge, going) + 1e-3f;
        for (var i = 0; i < 16; i++)
        {
            var dir = Compass(i);
            var s = Vector2.Dot(dir, dodge) + 0.5f * Vector2.Dot(dir, going);
            if (s <= score || Struck(world, dir) || !world.Nav.HasClearLine(hero.Pos, hero.Pos + dir * 40f, hero.Radius)) continue;
            (best, score) = (dir, s);
        }
        return best;
    }

    private static Vector2 Compass(int sixteenth) => new(MathF.Cos(sixteenth * MathF.PI / 8f), MathF.Sin(sixteenth * MathF.PI / 8f));

    /// <summary>예고 밖에 있다가 그쪽으로 걸으면 안으로 들어가는가.</summary>
    private static bool Enters(World world, Vector2 dir)
    {
        var at = world.Hero.Pos + dir * 30f;
        foreach (var t in world.Telegraphs.Items)
            if (!t.Removed && t.Faction == Faction.Enemy && t.TimeLeft > 0f && TryDanger(world, t, out var from, out var end, out var reach)
                && Vector2.Distance(at, Geo.ClosestOnSegment(at, from, end)) < reach + DodgeMargin) return true;
        return false;
    }

    /// <summary>대상 범위 안 가장 가까운 조준 가능한 적 쪽 단위 방향(없으면 0).</summary>
    private static Vector2 NearestEnemyDir(World world, out float distanceSq)
    {
        var hero = world.Hero;
        var range = world.Defs.Rules.Hero?.TargetRange ?? 480f;
        var best = range * range;
        var dir = Vector2.Zero;
        foreach (var e in world.Enemies.Items)
        {
            if (!e.IsTargetable) continue;
            var to = e.Pos - hero.Pos;
            var d2 = to.LengthSquared();
            if (d2 > best || d2 < 1e-6f) continue;
            best = d2;
            dir = to / MathF.Sqrt(d2);
        }
        distanceSq = dir == Vector2.Zero ? float.PositiveInfinity : best;
        return dir;
    }

    /// <summary>회피 대시 판단(6.20 ㉒): 탄이 닿을 시간(초)·판정 여유(px)·자동 조작이 요구하는 최소 거리(px)·체력 비율·닿은 적 수.</summary>
    public const float BlinkBulletTime = 0.3f, BlinkWaveTime = 0.09f, BlinkBulletMargin = 2f, BlinkMinDistance = 80f, BlinkLowHp = 0.5f;
    public const int BlinkTouching = 3;

    private readonly record struct Escape(Vector2 Dir, bool Inside, bool Urgent, float Time);

    // Size는 그림용이라 무덤지기 투척에는 이미 주인공 반경이 포함된다.
    // 예약 폭발은 시전자가 사라져도 유효하다. 나머지는 현재 동작의 실제 사거리를 쓴다.
    internal static bool TryDanger(World world, Telegraph t, out Vector2 from, out Vector2 end, out float reach)
    {
        var hero = world.Hero;
        from = t.Pos;
        end = t.Shape == TelegraphShape.Line ? t.End : from;
        reach = t.Size + hero.Radius;
        if (t.Blast.Radius > 0f)
        {
            reach = t.Blast.Radius + hero.Radius;
            return world.Nav.ProjectileLineClear(Geo.ClosestOnSegment(hero.Pos, from, end), hero.Pos);
        }
        bool ghoul = t.Effect?.Procedural == GhoulChargeArt.EyeEffect;
        if (!ghoul && !t.BossWarning) return true;
        if (world.Enemies.Get(t.Owner) is not { IsAlive: true } e) return false;
        if (ghoul)
        {
            reach = e.Radius + hero.Radius + DashBody.Slack;
            return e.ChargeWarn;
        }
        var ctx = new EnemyCtx(world, e);
        var pattern = BossWarningArt.Current(e);
        if (pattern == null || (e.Action.SightGated && !pattern.Sighted(ctx))) return false;
        from = end = e.Pos;
        switch (pattern.Actions)
        {
            case [.., Dash dash] when e.Action.Sub == Dash.WindingUp && dash.Params.FollowUp?.Radius is { } radius:
                from = end = dash.LandingPoint(ctx, e.Action);
                reach = (dash.Params.Spill?.Radius ?? radius) + hero.Radius;
                break;
            case [.., Dash dash]:
                reach = e.Radius + hero.Radius + DashBody.Slack;
                end = dash.EndPoint(ctx, from, e.Action.Dir);
                return true;
            case [.., MeleeSlam { Params.Radius: { } slam }]:
                reach = slam + hero.Radius;
                break;
            case [Pounce leap]:
                if (e.Action is not { Stage: 1, Sub: Pounce.Airborne }) return false;
                from = end = Pounce.LandingPoint(ctx, e.Action);
                reach = leap.Params.Radius + hero.Radius;
                break;
            case [CinderDrop cinder]:
                // 베인 자리는 한꺼번에 터진다. 난타 동안 미리 벗어난다.
                if (e.Action is not { Stage: 1, Sub: CinderDrop.Dropping, Hit: false }) return false;
                from = end = e.Action.Point;
                reach = cinder.Params.Radius + hero.Radius;
                break;
            case [Vomit vomit, ..]:
                // 지금 겨눈 자리로 쏟아진다.
                from = end = vomit.Path(e, e.Action, world.Tick)?.Aim(MordenBody.Pour) ?? e.Action.Point;
                reach = vomit.Params.Spread + vomit.Params.Pool.Radius + hero.Radius;
                break;
            case [Submerge breach]:
                if (e.Action is not { Stage: 1, Sub: Submerge.Breaching }) return false;
                if (e.Action.DashLength > 0f)
                {
                    end = Submerge.EndPoint(ctx, e.Action);
                    reach = breach.Params.Radius + hero.Radius;
                    return true;
                }
                reach = breach.Params.Swamp.Radius + hero.Radius;
                break;
            case [FistBlow { Params: { Radius: { } burst } blow } crush]:
                from = end = MordenBody.Impact(blow.Motion, 1, crush.Footing(ctx, e.Action, Beat(e, pattern)), e.Def.Scale, e.Action.Dir, drawn: false);
                reach = burst + hero.Radius;
                break;
            case [FistBlow fist]:
                // 내디딘 발이 닿을 자리에서 잰다.
                from = end = fist.Footing(ctx, e.Action, Beat(e, pattern));
                if (Vector2.Dot(hero.Pos - from, e.Action.Dir) < 0f) return false;
                reach = fist.Reach(e, MathX.NormalizeOr(hero.Pos - from, e.Action.Dir), hero.Radius);
                break;
            case [.., Tendril lash]:
                if (Vector2.Dot(hero.Pos - from, e.Action.Dir) < 0f) return false;
                reach = lash.Reach + lash.Radius + hero.Radius;
                break;
            case [.., RoyalCombo combo]:
                if (Vector2.Dot(hero.Pos - from, e.Action.Dir) < 0f) return false;
                reach = combo.Reach(MathX.NormalizeOr(hero.Pos - from, e.Action.Dir));
                break;
            case [Barrage { Params: { LockAim: true, Count: 1 } shot }, ..]:
                // 자리를 옮긴 뒤에는 다시 당기는 동안만 새 사선이 있다.
                if (e.Action.Stage == 1 && !(pattern.Actions[^1] is CinderSnipe && e.Action.Sub == CinderSnipe.Drawing)) return false;
                var projectile = shot.Projectile.Def;
                from += e.Action.Dir * e.Radius;
                end = from + e.Action.Dir * (projectile.Range ?? Vector2.Distance(t.Pos, t.End));
                reach = projectile.Radius + (projectile.HeroHitRadius ?? hero.Radius);
                return EnemyShots.CanSpawn(world, from) && world.Nav.ProjectileLineClear(from, hero.Pos);
            default:
                // 순간이동에는 피해가 없다. 탄막은 발사 뒤 실제 탄의 진행 방향과 도달 시간으로 피한다.
                return false;
        }
        return world.Nav.ProjectileLineClear(from, hero.Pos);
    }

    // 맨손 공격의 시계. 0 은 첫 주먹이 떨어지는 순간이다.
    private static float Beat(Enemy e, PatternAbility pattern) => e.Action.T - (e.Action.Stage == 0 ? pattern.Def.Telegraph?.Time ?? 0f : 0f);

    /// <param name="going">지금 걷는 쪽. 그쪽으로도 제때 빠져나가면 뒤돌지 않는다.</param>
    private static Escape WarningEscape(World world, Vector2 going = default)
    {
        var hero = world.Hero;
        if (hero.Dead || hero.DashTime > 0f || world.Outcome != RunOutcome.Running || world.Room is { Phase: >= RoomPhase.Reward })
            return default;

        // 피해 판정과 같은 선분·원 거리. 경계에서는 바로 되돌아가지 않도록 조금 더 벗어난다.
        var escape = default(Escape);
        var earliest = float.PositiveInfinity;
        var dangers = 0;
        foreach (var t in world.Telegraphs.Items)
        {
            if (t.Removed || t.Faction != Faction.Enemy || t.TimeLeft <= 0f) continue;
            if (TryDanger(world, t, out var from, out var end, out var reach)) Consider(from, end, reach, t.TimeLeft);
        }
        // 바닥 표시 없이 몸짓으로만 예고하는 공격
        foreach (var e in world.Enemies.Items)
            if (Gestures.Danger(e, hero.Pos, hero.Radius, world.Tick, out var from, out var end, out var reach, out var time) && time < 1.1f) Consider(from, end, reach, time);
        return dangers > 1 && escape is { Urgent: false } && escape.Dir != Vector2.Zero ? escape with { Dir = WayOut(world, escape.Dir, going) } : escape;

        void Consider(Vector2 from, Vector2 end, float reach, float time)
        {
            dangers++;
            var line = from != end;
            var origin = line ? Geo.ClosestOnSegment(hero.Pos, from, end) : from;
            var away = hero.Pos - origin;
            var depth = reach - away.Length();
            var inside = depth >= 0f;
            if (depth < -DodgeMargin || (!inside && escape.Inside)
                || (inside == escape.Inside && time >= earliest)) return;
            var center = world.MapSize * .5f - hero.Pos;
            var fallback = center;
            if (line)
            {
                var axis = end - from;
                fallback = new Vector2(-axis.Y, axis.X);
                if (Vector2.Dot(fallback, center) < 0f) fallback = -fallback;
            }
            var dir = MathX.NormalizeOr(away, MathX.NormalizeOr(fallback, Vector2.UnitY));
            var urgent = inside && world.Defs.Rules.Hero?.Blink is { } rules
                && time <= MathF.Max(World.Dt, HeroBlink.InvulnTime(hero, rules) - World.Dt);
            var probe = urgent ? BlinkMinDistance : Math.Clamp(depth + DodgeMargin, 16f, BlinkMinDistance);
            bool Clear(Vector2 d) => world.Nav.HasClearLine(hero.Pos, hero.Pos + d * probe, hero.Radius);
            if (!Clear(dir))
            {
                var side = new Vector2(-dir.Y, dir.X);
                if (Vector2.Dot(side, center) < 0f) side = -side;
                if (line && Clear(-dir)) dir = -dir;
                else if (Clear(side)) dir = side;
                else if (Clear(-side)) dir = -side;
                else dir = -dir;
            }
            if (going != Vector2.Zero && !urgent && Vector2.Dot(going, dir) < 0.5f && Outlasts(world, from, end, reach + DodgeMargin, going, time)) dir = going;
            escape = new Escape(dir, inside, urgent, time);
            earliest = time;
        }
    }

    /// <summary>
    /// 예고가 여럿일 때 나가는 쪽. 하나만 보고 비키면 옆 예고 안으로 들어갔다 나오기를 되풀이한다 — 모든 예고에서 벗어날 때까지 가장 짧은 쪽을 고른다.
    /// 그 길에서 맞는 쪽은 뒤로 미루고, 비슷하면 가던 쪽을 잇는다.
    /// </summary>
    private static Vector2 WayOut(World world, Vector2 dir, Vector2 going)
    {
        var hero = world.Hero;
        var speed = HeroStats.MoveSpeed(hero);
        var best = dir;
        var score = float.PositiveInfinity;
        for (var i = -2; i < 16; i++)
        {
            var d = i == -2 ? dir : i == -1 ? going : Compass(i);
            if (d == Vector2.Zero) continue;
            var cost = -20f * Vector2.Dot(d, going);
            foreach (var t in world.Telegraphs.Items)
            {
                if (t.Removed || t.Faction != Faction.Enemy || t.TimeLeft <= 0f || !TryDanger(world, t, out var from, out var end, out var reach)) continue;
                var at = hero.Pos + d * speed * t.TimeLeft;
                if (Vector2.Distance(at, Geo.ClosestOnSegment(at, from, end)) < reach) cost += 300f;
            }
            var s = 8f;
            for (; s < 240f; s += 8f)
            {
                var at = hero.Pos + d * s;
                var free = true;
                foreach (var t in world.Telegraphs.Items)
                {
                    if (t.Removed || t.Faction != Faction.Enemy || t.TimeLeft <= 0f || !TryDanger(world, t, out var from, out var end, out var reach)) continue;
                    if (Vector2.Distance(at, Geo.ClosestOnSegment(at, from, end)) < reach + DodgeMargin) { free = false; break; }
                }
                if (free) break;
            }
            cost += s;
            if (cost >= score || !world.Nav.HasClearLine(hero.Pos, hero.Pos + d * s, hero.Radius)) continue;
            (best, score) = (d, cost);
        }
        return best;
    }

    /// <summary><paramref name="dir"/> 로 계속 걸어도 <paramref name="time"/> 초 안에 넉넉히 범위를 벗어나는가.</summary>
    private static bool Outlasts(World world, Vector2 from, Vector2 end, float reach, Vector2 dir, float time)
    {
        var hero = world.Hero;
        var far = MathF.Min(HeroStats.MoveSpeed(hero) * time * 0.8f, 240f);
        for (var s = 12f; s <= far; s += 12f)
        {
            var at = hero.Pos + dir * s;
            if (Vector2.DistanceSquared(at, Geo.ClosestOnSegment(at, from, end)) >= reach * reach) return world.Nav.HasClearLine(hero.Pos, at, hero.Radius);
        }
        return false;
    }

    private static bool ShouldSprint(World world, Vector2 move, Escape escape, Vector2 aim, float distanceSq)
    {
        var hero = world.Hero;
        if (world.Defs.Rules.Hero?.Blink is not { } rules || hero.Dead || world.Outcome != RunOutcome.Running
            || hero.DashTime > 0f || hero.Exhausted || hero.KnockbackTime > 0f || hero.SpellCast > 0f
            || hero.ChannelSlot >= 0 || Weapons.HeroStrike.Swinging(hero) || world.Room is { Phase: >= RoomPhase.Reward }) return false;
        // 예고를 피할 때는 대시 한 번, 가까운 적과 거리를 벌릴 때는 두 번을 남긴다.
        if (!escape.Inside && (distanceSq > 80f * 80f || Vector2.Dot(move, aim) >= 0f)) return false;
        return hero.Stamina >= HeroBlink.Cost(hero, rules) * (escape.Inside ? 1 : 2) + rules.SprintDrain * World.Dt;
    }

    /// <summary>임박한 선·원 예고, 접근하는 탄, 저체력 포위 순으로 대시한다.</summary>
    public static bool ShouldBlink(World world, out Vector2 dir) => ShouldBlink(world, WarningEscape(world), out dir);

    /// <summary>지금 켤 방패의 주문 키(2026-12-24). 공격 주문(<see cref="SpellButtons"/>)과 따로 고른다.</summary>
    internal static CommandButtons GuardButtons(World world)
    {
        var hero = world.Hero;
        var buttons = CommandButtons.None;
        if (world.Outcome != RunOutcome.Running || hero.BlinkInvulnTime > 0f) return buttons;
        for (var i = 0; i < WeaponSlots.SlotCount; i++)
            if (Weapons.HeroGuard.Ready(hero, i) && Weapons.WeaponsSystem.SpellIndex(hero, i) is >= 0 and var key
                && ShouldGuard(world, hero.Weapons[i].Def!.Pattern == Weapons.SparkShieldPattern.Name)) buttons |= Weapons.WeaponsSystem.SpellButtons[key];
        return buttons;
    }

    /// <summary>라이트닝 실드는 탄이 닿기 직전, 프로스트 실드는 적이 붙었거나 탄이 곧 닿을 때.</summary>
    private static bool ShouldGuard(World world, bool spark)
    {
        var hero = world.Hero;
        foreach (var p in world.Projectiles.Items)
        {
            if (p.Removed || p.Faction != Faction.Enemy || p.Motion == MotionKind.Orbit) continue;
            var r = hero.Pos - p.Pos;
            if (p.Def.Wave is { } wave)
            {
                if (!(spark && wave.Ground) && BladeWave.Approaches(p, hero.Pos, hero.Radius, out var reach, out _) && reach < (spark ? 0.12f : 0.35f)) return true;
                continue;
            }
            var speed = p.Vel.Length();
            if (speed < 1f || Vector2.Dot(p.Vel, r) <= 0f) continue;
            var dir = p.Vel / speed;
            var along = Vector2.Dot(r, dir);
            if (along / speed > (spark ? 0.2f : 0.35f)) continue;
            if ((r - dir * along).Length() < p.Radius + (p.Def.HeroHitRadius ?? hero.Radius) + BlinkBulletMargin) return true;
        }
        if (spark) return false;
        foreach (var e in world.Enemies.Items)
            if (!e.Removed && e.IsAlive && Vector2.DistanceSquared(e.Pos, hero.Pos) < 70f * 70f) return true;
        return false;
    }

    private static bool ShouldBlink(World world, Escape escape, out Vector2 dir)
    {
        dir = Vector2.Zero;
        var hero = world.Hero;
        if (world.Defs.Rules.Hero?.Blink is not { } rules || hero.Dead || world.Outcome != RunOutcome.Running) return false;
        if (hero.DashTime > 0f || hero.BlinkInvulnTime > 0f || hero.Stamina < HeroBlink.Cost(hero, rules)) return false;

        if (escape.Urgent && Vector2.Distance(hero.Pos, HeroBlink.Destination(world, hero.Pos, escape.Dir, rules)) >= BlinkMinDistance)
        {
            dir = escape.Dir;
            return true;
        }
        Vector2? threat = null;
        foreach (var p in world.Projectiles.Items)
        {
            if (p.Removed || p.Faction != Faction.Enemy || p.Motion == MotionKind.Orbit) continue;
            if (p.Def.Wave is { } wave)
            {
                // 넓은 날은 닿기 직전에 구른다. 무적 시간이 짧아 미리 구르면 끝에서 맞는다.
                if (!wave.Ground && Weapons.HeroGuard.Parrying(hero)) continue;
                if (!BladeWave.Approaches(p, hero.Pos, hero.Radius + BlinkBulletMargin, out var reach, out _) || reach > BlinkWaveTime) continue;
                threat = p.Vel;
                break;
            }
            if (Weapons.HeroGuard.Parrying(hero)) break;   // 받아치는 중 — 피하면 놓친다
            var r = hero.Pos - p.Pos;
            var v = p.Vel;
            var vv = v.LengthSquared();
            var vr = Vector2.Dot(v, r);
            if (vv < 1e-6f || vr <= 0f) continue;
            var t = Math.Clamp(vr / vv, 0f, BlinkBulletTime);
            var hit = p.Radius + (p.Def.HeroHitRadius ?? hero.Radius) + BlinkBulletMargin;
            if ((r - v * t).LengthSquared() >= hit * hit) continue;
            threat = v;
            break;
        }
        var crowd = false;
        if (threat is null)
        {
            if (hero.MaxHp <= 0f || hero.Hp >= hero.MaxHp * BlinkLowHp || hero.TouchingCount < BlinkTouching) return false;
            crowd = true;
        }

        var want = crowd ? Avoid(world) : Dodge(world);
        if (want.LengthSquared() < 1e-6f)
        {
            var along = MathX.NormalizeOr(threat ?? Vector2.Zero, new Vector2(1, 0));
            want = new Vector2(-along.Y, along.X);
            var center = world.Resolved is { } rm && rm.TryGetAnchor(RoomMapRules.CenterAnchor, out var a) ? a : world.MapSize * 0.5f;
            if (Vector2.Dot(want, center - hero.Pos) < 0f) want = -want;
        }
        var d = MathX.NormalizeOr(want, Vector2.Zero);
        if (d == Vector2.Zero) return false;
        if (Vector2.Distance(hero.Pos, HeroBlink.Destination(world, hero.Pos, d, rules)) < BlinkMinDistance)
        {
            d = -d;
            if (Vector2.Distance(hero.Pos, HeroBlink.Destination(world, hero.Pos, d, rules)) < BlinkMinDistance) return false;
        }
        dir = d;
        return true;
    }

    /// <summary>
    /// 물약(v0.9.1 V9, 기획 15절·설계 6.19): 체력 &lt; 최대 × <c>rules.hero.potions.bot_threshold</c> ∧ 마시는 중이 아님 ∧ 물약 ≥ 1 이면 그 틱에 <c>Drink</c>.
    /// 끝난 판·죽은 주인공·물약 칸 규칙이 없는 정의는 마시지 않는다.
    /// </summary>
    public static bool ShouldDrink(World world)
    {
        var hero = world.Hero;
        if (world.Defs.Rules.Hero?.Potions is not { } potions || hero.Dead || world.Outcome != RunOutcome.Running) return false;
        return hero.MaxHp > 0f && hero.Hp < hero.MaxHp * potions.BotThreshold && !hero.Heal.Active && hero.Potions + hero.RejuvPotions > 0;
    }

    /// <summary>마나 물약(2026-11-15): 키 주문이 있고 마나 &lt; 최대 × <c>bot_mana_threshold</c> ∧ 마나 회복 중 아님 ∧ 마나·회복 물약 ≥ 1 이면 <c>DrinkMana</c>.</summary>
    public static bool ShouldDrinkMana(World world)
    {
        var hero = world.Hero;
        if (world.Defs.Rules.Hero?.Potions is not { } potions || hero.Dead || world.Outcome != RunOutcome.Running) return false;
        var max = hero.Stats[StatKey.MaxMana];
        if (max <= 0f || hero.ManaHeal.Active || hero.ManaPotions + hero.RejuvPotions <= 0 || hero.Mana >= max * potions.BotManaThreshold) return false;
        return Progression.Build.SkillCount(hero) > 0;
    }

    internal PlayerCommand Decide(World world)
    {
        var hero = world.Hero;
        var room = world.Room;
        var skip = world.Defs.Rules.Rooms?.AutoplayDoorSkip ?? 20f;

        if (room is { Phase: RoomPhase.Reward })
        {
            if (!_stallLogged && (world.Tick - room.PhaseTick) * World.Dt > skip)
            {
                _stallLogged = true;
                _rewardStalls.Add(new RewardStall(room.Plan.Act, room.Plan.Number, room.Phase, world.Tick));
            }
            if (NearestGatingPickup(world) is { } target) return new PlayerCommand(PathDir(world, target));
            // v0.9 상인 방: 창을 한 번 닫아야 보상을 받은 것 — 상인 자리(보상 자리)로 걸어가 연다(WP3 — 주인공 반경 + 20 안이면 열림)
            if (room.Shop is { Visited: false }) return new PlayerCommand(PathDir(world, Shops.ShopService.Spot(world)));   // 2026-11-28 행상 앞
            return new PlayerCommand(Avoid(world));
        }
        if (room is { Phase: RoomPhase.Doors } && room.Exits.Count > 0)
        {
            var index = ChooseDoor(world, room);
            if ((world.Tick - room.PhaseTick) * World.Dt > skip)
            {
                if (!_skipLogged)
                {
                    _skipLogged = true;
                    _doorSkips.Add(new DoorSkip(room.Plan.Act, room.Plan.Number, world.Tick));
                }
                return new PlayerCommand(Vector2.Zero, CommandButtons.Exit, (byte)index);
            }
            if (DoorPoint(world, room.Exits[index].GateId) is { } door) return new PlayerCommand(PathDir(world, door));
            return new PlayerCommand(Vector2.Zero, CommandButtons.Exit, (byte)index);
        }

        var move = Avoid(world);
        var committedChase = false;
        if (NearestPickup(world, PickupRadius) is { } gem) move += MathX.NormalizeOr(gem - hero.Pos, Vector2.Zero) * 0.6f;
        if (room is { Phase: RoomPhase.Cleanup })
        {
            var (count, nearest) = Remaining(world);
            if (count <= ChaseRemaining && nearest is { } n)
            {
                // 마지막 적이 벽 너머에 있으면 거리 유지와 아이템 추적이 우회를 상쇄할 수 있다.
                if (count > 2 || world.Nav.ProjectileLineClear(hero.Pos, n)) _blockedSince = -1;
                else if (_blockedSince < 0) _blockedSince = world.Tick;
                var chase = PathDir(world, n);
                if (_blockedSince >= 0 && world.Tick - _blockedSince >= 3 * World.TicksPerSecond)
                {
                    move = chase;
                    committedChase = true;
                }
                else move += chase * 0.8f;
            }
        }
        else if (Visit == AutoplayVisit.Rooms && EliteBoss(world) is { } mb) move += PathDir(world, mb.Pos) * 0.8f;
        if (Visit == AutoplayVisit.Rooms && (room is null || room.Phase <= RoomPhase.Cleanup) && VisitTarget(world) is { } anchor)
            move += PathDir(world, anchor) * 0.8f;
        _onPath = committedChase;
        move += BossOrbit(world);
        // 벽을 끼고 도는 동안 중앙 복귀가 경로를 상쇄하지 않게 한다.
        if (!committedChase) move += EdgePull(world);
        TrackInside(world);
        var len = move.Length();
        return new PlayerCommand(len > 1f ? move / len : move);
    }

    /// <summary>
    /// 진화 재료와 시작 주문의 초반 강화를 먼저 챙기고, 상위 주문 하나를 확보한 뒤에는 보유 주문 강화에 집중한다.
    /// 패시브끼리는 보유 원소와 생존·마나 부족, 레벨업 능력치끼리는 생존·마나 부족과 희귀도를 비교한다.
    /// 진화 재료 = 주인공이 그 진화의 재료 패시브를 가진 진화 전 무기(마지막으로 <see cref="Next"/> 를 받은 월드로 판단 — 아직 없으면 보통 무기 강화와 같음).
    /// </summary>
    public int PickCard(LevelUpOffer offer)
    {
        var best = 0;
        var bestRank = (int.MaxValue, 0);
        for (var i = 0; i < offer.Cards.Count; i++)
        {
            var card = offer.Cards[i];
            var rank = CardRank(card.Kind, card.Id);
            if (rank.CompareTo(bestRank) < 0 || (rank == bestRank && (card.Kind switch
                {
                    CardKind.PassiveUpgrade or CardKind.NewPassive => PassiveScore(offer.Cards[i]) > PassiveScore(offer.Cards[best]),
                    CardKind.Filler when offer.Source == OfferSource.LevelUp => StatScore(offer.Cards[i]) > StatScore(offer.Cards[best]),
                    _ => false,
                })))
            {
                bestRank = rank;
                best = i;
            }
        }
        return best;
    }

    private (int Group, int CircleOrder) CardRank(CardKind kind, string id)
    {
        if (kind is CardKind.NewPassive or CardKind.PassiveUpgrade) return (5, 0);
        if (kind is not (CardKind.NewWeapon or CardKind.WeaponUpgrade)) return (6, 0);
        var circle = _world is { } world && world.Defs.Weapons.TryGet(id, out var def) ? def.Circle : 1;
        if (_world is { } at && at.Defs.Weapons.TryGet(id, out var guard) && guard.Guard) return kind == CardKind.WeaponUpgrade ? (4, 0) : (6, 0);
        if (kind == CardKind.WeaponUpgrade)
        {
            if (IsEvolutionMaterial(id)) return (0, -circle);
            // 1서클 세 주문 모두 Lv3에 발사 수가 늘어난다.
            if (_world is { } w && circle == 1 && w.Hero.Weapons[0].Def?.Id == id && w.Hero.Weapons[0].Level < 3)
                return (1, -circle);
            return (3, -circle);
        }
        if (circle > 1 && _world is { } current)
        {
            for (var i = 0; i < WeaponSlots.SlotCount; i++)
                if (current.Hero.Weapons[i].Def is { Circle: > 1 }) return (4, -circle);
            return (2, -circle);
        }
        return (4, -circle);
    }

    private static bool LowMana(World world) =>
        world.Hero.Mana < world.Hero.Stats[StatKey.MaxMana] * .25f
        || (world.Combat.KeyReadyTicks >= 60 && world.Combat.KeyManaShortTicks * 4 >= world.Combat.KeyReadyTicks);

    private int PassiveScore(LevelUpCard card)
    {
        var upgrade = card.Kind == CardKind.PassiveUpgrade ? 5 : 0;
        if (_world is not { } world) return upgrade;
        var hero = world.Hero;
        var lowHealth = hero.Hp < hero.MaxHp * .6f;
        var lowMana = LowMana(world);
        var elements = 0;
        for (var i = 0; i < WeaponSlots.SlotCount; i++)
            if (hero.Weapons[i].Def is { } spell) elements |= 1 << (int)spell.Element;
        bool Has(Element element) => (elements & (1 << (int)element)) != 0;
        var score = card.Id switch
        {
            "fire_mastery" => Has(Element.Fire) ? 80 : 0,
            "cold_mastery" => Has(Element.Cold) ? 80 : 0,
            "lightning_mastery" => Has(Element.Lightning) ? 80 : 0,
            "element_cross" => (elements & (elements - 1)) != 0 ? 65 : 0,
            "mana_saving" or "mana_siphon" => lowMana ? 90 : 38,
            "mana_reserve" => lowMana ? 60 : 30,
            "guard" or "vitality" => lowHealth ? 100 : 70,
            "precision" => 55,
            "concentration" => 42,
            "breathing" => 35,
            _ => 20,
        };
        return score + upgrade;
    }

    private int StatScore(LevelUpCard card)
    {
        if (_world is not { } world) return 0;
        var hero = world.Hero;
        var combat = world.Combat;
        // 방을 넘어도 남는 실제 보너스로 판단한다. 희귀 카드나 성소에서 이미 얻은 양도 반영한다.
        var lowMana = LowMana(world);
        var score = card.Id switch
        {
            "stat_vitality" when hero.Hp < hero.MaxHp * .6f => 150,
            "stat_vitality" => combat.Mods[(int)StatKey.MaxHp] < 45f ? 100 : 70,
            "stat_mana" when lowMana => 110,
            "stat_mana" => combat.Mods[(int)StatKey.MaxMana] < 1f ? 90 : 40,
            "stat_precision" => 80,
            "stat_focus" => 50,
            "stat_endurance" => 30,
            "stat_dexterity" => 20,
            _ => 0,
        };
        return score + (score > 0 && card.Mul > 1f ? 35 : 0);
    }

    private bool IsEvolutionMaterial(string weaponId)
    {
        if (_world is not { } world) return false;
        foreach (var evo in world.Defs.Evolutions.All)
        {
            if (!string.Equals(evo.Weapon.Id, weaponId, StringComparison.Ordinal)) continue;
            for (var i = 0; i < PassiveSlots.SlotCount; i++)
                if (world.Hero.Passives[i].Def is { } p && string.Equals(p.Id, evo.Passive.Id, StringComparison.Ordinal)) return true;
        }
        return false;
    }

    private void BeginWorld(World world)
    {
        _world = world;
        _visitIndex = 0;
        _visitStartTick = world.Tick;
        _stallLogged = false;
        _skipLogged = false;
        _shopBought = false;
        _pathTick = int.MinValue;
        _blockedSince = -1;
        _roadStep = -1;
        _drift = _held = Vector2.Zero;
        _driftTick = _orbitTick = world.Tick;
        _turnTick = world.Tick - HoldTicks;
        _onPath = false;
        _orbitSide = 0f;
        _pilot?.Begin(world);
    }

    private int _roadStep;

    /// <summary>
    /// 길 스테이지에서 싸우지 않는 동안: 떨어진 물건을 줍고 맵의 <c>walk_n</c> 을 따라 끝까지 걷는다. 끝의 문이 열리면 들어간다.
    /// 둘째 구간부터는 하나씩 걸러 먼저 쏜다. 다가가 막히는 시작과 먼저 쏴서 막히는 시작을 모두 밟는다. 싸우는 중이거나 길이 아니면 null.
    /// </summary>
    internal PlayerCommand? RoadWay(World world)
    {
        if (world.Road is not { } road) return null;
        if (road.Fighting is not null)
        {
            _roadStep = -1;
            return null;
        }
        var hero = world.Hero;
        if (hero.Dead || world.Outcome != RunOutcome.Running) return PlayerCommand.None;
        if (NearestPickup(world, PickupRadius) is { } item) return new PlayerCommand(PathDir(world, item));
        if (world.Barriers.Exists(b => b != road.Door)) return PlayerCommand.None;   // 덤불이 물러나기를 기다린다
        if (road.DoorTick >= 0 && road.Sill is { } sill)
        {
            // 문이 열리기를 기다렸다가 문 안으로 들어간다
            if (world.Barriers.Count > 0) return PlayerCommand.None;
            var way = (sill.From + sill.To) * .5f;
            return new PlayerCommand(PathDir(world, way + MathX.NormalizeOr(way - road.End, Vector2.Zero) * 24f));
        }
        foreach (var leg in road.Legs)
        {
            if (leg.Index % 2 == 0 || leg.ShutTick >= 0 || !leg.Holds(hero.Pos)) continue;
            foreach (var folk in leg.Folk)
                if (!folk.Fallen && Vector2.DistanceSquared(folk.At, hero.Pos) < 280f * 280f && world.Nav.ProjectileLineClear(hero.Pos, folk.At))
                    return new PlayerCommand(Vector2.Zero, CommandButtons.Spell1) { Aim = MathX.NormalizeOr(folk.At - hero.Pos, hero.Facing) };
        }
        if (_roadStep < 0)
        {
            _roadStep = 1;
            for (var i = 1; world.Map!.AnchorsTile.ContainsKey(Step(i)); i++)
                if (Vector2.DistanceSquared(At(i), hero.Pos) < Vector2.DistanceSquared(At(_roadStep), hero.Pos)) _roadStep = i;
        }
        if (world.Map!.AnchorsTile.ContainsKey(Step(_roadStep)) && Vector2.DistanceSquared(At(_roadStep), hero.Pos) < 36f * 36f) _roadStep++;
        if (world.Map.AnchorsTile.ContainsKey(Step(_roadStep))) return new PlayerCommand(PathDir(world, At(_roadStep)));
        if (road.Door is not null) return new PlayerCommand(PathDir(world, road.End));
        if (road.Sill is not { } open) return PlayerCommand.None;
        // 늘 열려 있는 문: 문턱 너머로 걸어 들어간다
        Vector2 middle = (open.From + open.To) * .5f, along = MathX.NormalizeOr(open.To - open.From, Vector2.UnitX), inward = new(-along.Y, along.X);
        return new PlayerCommand(PathDir(world, middle + inward * (open.Side(middle + inward) * open.Side(road.End) < 0f ? 14f : -14f)));

        static string Step(int i) => $"walk_{i}";
        Vector2 At(int i) => world.Arena!.Iso.ToWorld(world.Map!.AnchorsTile[Step(i)]);
    }

    /// <summary>
    /// 상인 창(기획 12.8·15절 v0.9.1, 설계 6.19 — 열린 동안의 앱 틱마다): 입력 잠금(<c>World.Combat.ShopLockTicks</c>)이 남았으면 아무것도 누르지 않는다.
    /// 반지 바꾸기 중이면 견준 값이 작은 반지 자리(같으면 첫째)로 <c>Choice1/2</c>. 한 번 샀으면(또는 살 것이 없으면) <c>Skip</c> = 떠나기. 다시 굴리기는 하지 않는다.
    /// 장비 상인 = 살 수 있는 카드(산 것·값 &gt; 지갑 제외) 중 지금 칸 대비 <see cref="EquipValue"/> 차이가 가장 큰 것(같으면 왼쪽).
    /// 페핀 = 물약 칸이 비었으면 채우기 → 주머니 → 빠른 물약 중 살 수 있는 첫 것.
    /// </summary>
    private PlayerCommand ShopCommand(World world, ShopState shop)
    {
        if (world.Combat.ShopLockTicks > 0) return PlayerCommand.None;
        if (shop.RingPending >= 0)
        {
            _shopBought = true;
            return new PlayerCommand(Vector2.Zero, WeakerRing(world) == 0 ? CommandButtons.Choice1 : CommandButtons.Choice2);
        }
        if (_shopBought) return new PlayerCommand(Vector2.Zero, CommandButtons.Skip);
        var pick = PickShopCard(world, shop);
        if (pick < 0) return new PlayerCommand(Vector2.Zero, CommandButtons.Skip);
        _shopBought = true;
        return new PlayerCommand(Vector2.Zero, pick switch { 0 => CommandButtons.Choice1, 1 => CommandButtons.Choice2, 2 => CommandButtons.Choice3, _ => CommandButtons.Choice4 });
    }

    /// <summary>살 카드 번호(0부터, 없으면 −1) — <see cref="ShopCommand"/> 의 규칙. 시험이 합성 <c>ShopState</c> 로 부른다.</summary>
    public static int PickShopCard(World world, ShopState shop)
    {
        var hero = world.Hero;
        bool Affordable(ShopCard c) => !c.Bought && c.Price <= hero.Gold;
        if (shop.Cards.Count > 0 && shop.Cards.TrueForAll(c => c.Kind == ShopCardKind.Potion))
        {
            PotionUpgrade[] order = hero.Potions == 0 ? [PotionUpgrade.Refill, PotionUpgrade.Slots, PotionUpgrade.Speed] : [PotionUpgrade.Slots, PotionUpgrade.Speed];
            foreach (var u in order)
            {
                var k = shop.Cards.FindIndex(c => c.Upgrade == u && Affordable(c));
                if (k >= 0) return k;
            }
            return -1;
        }
        var best = -1;
        var bestGain = float.NegativeInfinity;
        for (var i = 0; i < shop.Cards.Count; i++)
        {
            var c = shop.Cards[i];
            if (c.Kind != ShopCardKind.Equip || c.Item is null || !Affordable(c)) continue;
            var gain = EquipGain(world, c.Item);
            if (gain > bestGain) { bestGain = gain; best = i; }
        }
        // 섞은 상인(2026-11-28): 살 장비가 없고 물약이 0 이면 물약 채우기
        if (best < 0 && hero.Potions == 0) best = shop.Cards.FindIndex(c => c.Kind == ShopCardKind.Potion && c.Upgrade == PotionUpgrade.Refill && Affordable(c));
        return best;
    }

    /// <summary>
    /// 견주는 값(기획 15절 v0.9 "최대 체력 + 10 × 방어"): 장비만의 능력치(<c>EquipStats.Sum</c>)의 <c>max_hp</c> + 10 × <c>armor</c>.
    /// <c>rules.equipment</c> 가 없는 정의는 0.
    /// </summary>
    public static float EquipValue(World world, IReadOnlyList<EquipItem?> equipment)
    {
        if (world.Defs.Rules.Equipment is not { } rules) return 0f;
        var s = EquipStats.Sum(equipment, world.Defs, rules);
        return s[StatKey.MaxHp] + 10f * s[StatKey.Armor];
    }

    /// <summary>이 장비를 끼웠을 때 견주는 값의 차이 — 그 칸(반지는 빈 칸 먼저, 둘 다 차면 값이 작은 반지 자리)을 바꾼 장비 칸으로 견준다.</summary>
    public static float EquipGain(World world, EquipItem item)
    {
        if (!world.Defs.ItemBases.TryGet(item.BaseId, out var b)) return float.NegativeInfinity;
        var now = world.Hero.Equipment;
        var slot = (int)HeroEquipment.SlotOf(b.Kind);
        if (b.Kind == EquipKind.Ring)
            slot = now[(int)EquipSlot.Ring1] is null ? (int)EquipSlot.Ring1
                 : now[(int)EquipSlot.Ring2] is null ? (int)EquipSlot.Ring2
                 : WeakerRing(world) == 0 ? (int)EquipSlot.Ring1 : (int)EquipSlot.Ring2;
        var next = (EquipItem?[])now.Clone();
        next[slot] = item;
        return EquipValue(world, next) - EquipValue(world, now);
    }

    /// <summary>두 반지 중 견주는 값이 작은 쪽(0 = 첫째, 1 = 둘째, 같으면 첫째).</summary>
    public static int WeakerRing(World world)
    {
        var now = world.Hero.Equipment;
        var a = EquipValue(world, [now[(int)EquipSlot.Ring1]]);
        var b = EquipValue(world, [now[(int)EquipSlot.Ring2]]);
        return b < a ? 1 : 0;
    }

    /// <summary>반경 200 안 적에게서 멀어지는 방향(거리 역수 가중 합, 길이 ≤ 1). 경계에서 갑자기 생겼다 사라지지 않게 바깥 60 은 옅어진다.</summary>
    private static Vector2 Avoid(World world)
    {
        var hero = world.Hero.Pos;
        var sum = Vector2.Zero;
        foreach (var e in world.Enemies.Items)
        {
            if (!e.IsAlive) continue;
            var d = hero - e.Pos;
            var len = d.Length();
            if (len > AvoidRadius || len < 1e-3f) continue;
            sum += d / (len * len) * 40f * MathF.Min(1f, (AvoidRadius - len) / 60f);
        }
        var l = sum.Length();
        return l > 1f ? sum / l : sum;
    }

    /// <summary>
    /// 탄 피하기(v0.9.4, 6.20 ⑪ — 기획 15절, 결정적): 주인공 200px 안 적 투사체마다 v = 속도, r = 주인공 − 탄. 다가오면(v·r &gt; 0) t* = clamp(v·r / |v|², 0, 0.8),
    /// 가까움 d = |r − v t*|. d &lt; 탄 반경 + (<c>hero_hit_radius</c> ?? 몸 반경) + 10 이면 normalize(r − v t*)(d ≈ 0 이면 v 의 왼쪽 수직) × (1 − t*/0.8) × 2.0 을 더한다.
    /// 넓은 날(<c>wave</c>)은 거리와 무관하게 가까운 끝 쪽으로 비켜나고, 둥근 파장은 안쪽으로 넘어간다. 탄이 없으면 0. 묶음 B 의 자동 회피 대시도 이 합을 방향으로 쓴다.
    /// </summary>
    public static Vector2 Dodge(World world)
    {
        var hero = world.Hero;
        if (hero.Dead) return Vector2.Zero;
        var sum = Vector2.Zero;
        foreach (var p in world.Projectiles.Items)
        {
            if (p.Removed || p.Faction != Faction.Enemy || p.Motion == MotionKind.Orbit) continue;
            if (p.Def.Wave is not null)
            {
                if (BladeWave.Approaches(p, hero.Pos, hero.Radius + DodgeMargin, out var reach, out var aside) && reach < DodgeLookahead)
                    sum += aside * (1f - reach / DodgeLookahead) * DodgeWeight;
                continue;
            }
            var r = hero.Pos - p.Pos;
            if (r.LengthSquared() > DodgeRadius * DodgeRadius) continue;
            var v = p.Vel;
            var vv = v.LengthSquared();
            var vr = Vector2.Dot(v, r);
            if (vv < 1e-6f || vr <= 0f) continue;
            var t = Math.Clamp(vr / vv, 0f, DodgeLookahead);
            var near = r - v * t;
            var d = near.Length();
            var hit = p.Radius + (p.Def.HeroHitRadius ?? hero.Radius) + DodgeMargin;
            if (d >= hit) continue;
            var away = d > 1e-3f ? near / d : Vector2.Normalize(new Vector2(-v.Y, v.X));
            sum += away * (1f - t / DodgeLookahead) * DodgeWeight;
        }
        return sum;
    }

    /// <summary>
    /// 보스 둘레 돌기(v0.9.4, 6.20 ⑪): 방이 생존 단계이고 정의 rank boss 가 들어와 살아 있으면(2026-12-26: 생성이 멈춘 정예 방의 중간 보스도) 거리를 [180, 280] 으로 —
    /// 180 안이면 멀어지기, 280 밖이거나 벽에 가리면 다가가기(길 방향) × 0.6(띠 끝 40px 에서 서서히 세짐), 그리고 접선 × 0.4. 도는 쪽은 처음에 방 가운데 기준점에 가까워지는 쪽으로 정하고 막힐 때만 바꾼다 —
    /// 매 틱 다시 고르면 보스가 방 가운데일 때 좌우로 떤다. 보스가 없으면 0. 방 들르기 모드(<see cref="AutoplayVisit.Rooms"/>)는 들르기가 목적이라 돌지 않는다.
    /// </summary>
    private Vector2 BossOrbit(World world)
    {
        if (Visit == AutoplayVisit.Rooms || world.Room is not { Phase: RoomPhase.Survive }) return Vector2.Zero;
        Enemy? boss = null;
        foreach (var e in world.Enemies.Items)
            if (e.IsAlive && e.Life != LifeState.Entering && e.Def.Rank == DefRank.Boss) { boss = e; break; }
        boss ??= EliteBoss(world);
        if (boss is null) return Vector2.Zero;
        var hero = world.Hero.Pos;
        var to = hero - boss.Pos;
        var dist = to.Length();
        if (dist < 1e-3f) return Vector2.Zero;
        var radial = to / dist;
        var move = Vector2.Zero;
        if (dist < OrbitMin) move += radial * OrbitRadialWeight * MathF.Min(1f, (OrbitMin - dist) / 40f);
        else if (!world.Nav.ProjectileLineClear(hero, boss.Pos)) return PathDir(world, boss.Pos) * OrbitRadialWeight;
        else if (dist > OrbitMax) move += PathDir(world, boss.Pos) * OrbitRadialWeight * MathF.Min(1f, (dist - OrbitMax) / 40f);
        var tangent = new Vector2(-radial.Y, radial.X);
        if (_orbitSide == 0f)
        {
            var center = world.Resolved is { } r && r.TryGetAnchor(RoomMapRules.CenterAnchor, out var a) ? a : world.MapSize * 0.5f;
            _orbitSide = Vector2.Dot(tangent, center - hero) < 0f ? -1f : 1f;
            _orbitTick = world.Tick;
        }
        else if (world.Tick - _orbitTick > World.TicksPerSecond && !world.Nav.HasClearLine(hero, hero + tangent * _orbitSide * 60f, world.Hero.Radius))
        {
            _orbitSide = -_orbitSide;
            _orbitTick = world.Tick;
        }
        return move + tangent * _orbitSide * OrbitTangentWeight;
    }

    /// <summary>맵 가장자리(경계까지 80px 안)에서 가운데 쪽으로.</summary>
    private static Vector2 EdgePull(World world)
    {
        if (world.Nav is null) return Vector2.Zero;
        var c = world.Nav.Clearance(world.Hero.Pos);
        if (c > 80f) return Vector2.Zero;
        var center = world.Resolved is { } r && r.TryGetAnchor(RoomMapRules.CenterAnchor, out var a) ? a : world.MapSize * 0.5f;
        return MathX.NormalizeOr(center - world.Hero.Pos, Vector2.Zero) * (1f - MathF.Max(0f, c) / 80f) * 1.5f;
    }

    /// <summary>목표 쪽 길 방향(<c>TryPathStep</c> 의 다음 꺾임점, 0.5초마다 다시 구함 — 길이 없으면 곧장).</summary>
    internal Vector2 PathDir(World world, Vector2 target)
    {
        var hero = world.Hero.Pos;
        if (_pathTick == int.MinValue || world.Tick - _pathTick >= PathRefreshTicks || Vector2.DistanceSquared(target, _pathTarget) > 32f * 32f
            || Vector2.DistanceSquared(hero, _pathNext) < 12f * 12f)
        {
            _pathTarget = target;
            _pathTick = world.Tick;
            _pathNext = world.Nav is not null && world.Nav.TryPathStep(hero, target, world.Hero.Radius, out var next) ? next : target;
        }
        return MathX.NormalizeOr(_pathNext - hero, Vector2.Zero);
    }

    private static Vector2? NearestGatingPickup(World world)
    {
        Vector2? best = null;
        var bestD = float.MaxValue;
        foreach (var p in world.Pickups.Items)
        {
            if (p.Removed || !p.GatesExit) continue;
            var d = Vector2.DistanceSquared(p.Pos, world.Hero.Pos);
            if (d < bestD) { bestD = d; best = p.Pos; }
        }
        return best;
    }

    internal static Vector2? NearestPickup(World world, float radius)
    {
        Vector2? best = null;
        var bestD = radius * radius;
        foreach (var p in world.Pickups.Items)
        {
            if (p.Removed || p.Emptied) continue;
            var d = Vector2.DistanceSquared(p.Pos, world.Hero.Pos);
            if (d <= bestD) { bestD = d; best = p.Pos; }
        }
        return best;
    }

    internal static (int Count, Vector2? Nearest) Remaining(World world)
    {
        var n = 0;
        Vector2? best = null;
        var bestD = float.MaxValue;
        foreach (var e in world.Enemies.Items)
        {
            if (!e.IsAlive) continue;
            n++;
            var d = Vector2.DistanceSquared(e.Pos, world.Hero.Pos);
            if (d < bestD) { bestD = d; best = e.Pos; }
        }
        return (n, best);
    }

    /// <summary>생성이 멈춘 정예 방의 중간 보스.</summary>
    private static Enemy? EliteBoss(World world)
    {
        if (world.Room is not { Phase: RoomPhase.Survive, SpawningOpen: false, Plan: { Kind: RoomKind.Elite, Def.Miniboss: { } mb } }) return null;
        foreach (var e in world.Enemies.Items)
            if (e.IsAlive && string.Equals(e.Def.Id, mb.Id, StringComparison.Ordinal)) return e;
        return null;
    }

    /// <summary>
    /// 문 우선순위(기획 15절 v0.9.1): 체력 &lt; 50% 이고 물약 칸이 비었으면 회복 문 > 마법서(무기 칸이 남았거나 Lv8 아닌 무기) > 보물 상자 = 상인(금화 ≥ 150) > 성소 > 나머지.
    /// 같은 순위의 마법서는 미리 보이는 카드를 비교한다. 그래도 같으면 화면 x, y, <c>Exits</c> 순서.
    /// </summary>
    private int ChooseDoor(World world, RoomState room)
    {
        var best = 0;
        (int Rank, (int, int) Card, float X, float Y) bestKey = (int.MaxValue, default, float.MaxValue, float.MaxValue);
        for (var i = 0; i < room.Exits.Count; i++)
        {
            var exit = room.Exits[i];
            var p = DoorPoint(world, exit.GateId) ?? new Vector2(float.MaxValue, float.MaxValue);
            var preview = exit.Reward?.Kind == RewardKind.WeaponCards && exit.Preview is { } card
                ? CardRank(card.Kind, card.Id) : (int.MaxValue, 0);
            var key = (RewardRank(world, exit.Reward), preview, p.X, p.Y);
            if (key.CompareTo(bestKey) < 0) { bestKey = key; best = i; }
        }
        return best;
    }

    private static int RewardRank(World world, RewardDef? reward)
    {
        if (reward is null) return 9;
        var hero = world.Hero;
        return reward.Kind switch
        {
            // v0.9.1(기획 15절): 체력 < 50% 이고 물약 칸이 비었으면 회복 문이 맨 앞
            RewardKind.HealNextRoom when hero.MaxHp > 0f && hero.Hp < hero.MaxHp * 0.5f && hero.Potions == 0 => 0,
            RewardKind.WeaponCards when TomeUseful(hero) => 1,
            RewardKind.WeaponBundle => 2,
            RewardKind.Merchant when hero.Gold >= MerchantGold => 2,   // v0.9(기획 15절): 금화 ≥ 150 이면 보물 상자와 같은 순위(첫 값)
            RewardKind.Shrine => 3 + ShrineOrder(reward.Id),
            RewardKind.MetaShards => 5,   // 영구 재화(2026-11-15) — 생존에는 상관없어 강화 뒤, 쓸모없는 마법서보다 앞
            RewardKind.WeaponCards => 6,
            _ => 7,
        };
    }

    /// <summary>동시에 누르면 앞 칸이 먼저 마나를 쓴다. 쓸 수 있는 주문 중 가장 높은 서클 하나만 누른다.</summary>
    internal static CommandButtons SpellButtons(World world, float distanceSq, Vector2 move)
    {
        var hero = world.Hero;
        if (hero.TargetId == EntityId.None) return CommandButtons.None;
        var best = CommandButtons.None;
        var bestCircle = -1;
        var saveMana = false;
        for (var i = 0; i < WeaponSlots.SlotCount; i++)
        {
            ref readonly var slot = ref hero.Weapons[i];
            if (slot.Def is not { Guard: false } def) continue;
            // 채널 유지에는 최초 마나가 필요 없다. 키를 일찍 떼면 소진 대기 없이 짧은 재시전이 반복된다.
            if (hero.ChannelSlot != i && slot.Cooldown > 1e-5f) continue;
            if (slot.Pattern.Active && !def.Strike && Weapons.FirePatterns.Of(def).HoldsCooldownWhileActive) continue;
            if (def.Strike && !Weapons.HeroStrike.Swinging(hero) && distanceSq > StrikeRange(def, slot) * StrikeRange(def, slot)) continue;
            if (def.Pattern == "stream" && def.Base.TryGetValue("range", out var range) && distanceSq > range * range) continue;
            if (def.Pattern == "nova" && def.Base.TryGetValue("radius", out var radius) && distanceSq > radius * radius) continue;
            if (def.Pattern == "teleport" && (move == Vector2.Zero || !def.Base.TryGetValue("range", out var travel)
                || distanceSq > travel * travel || !Weapons.TeleportPattern.CanStart(world, move))) continue;
            var key = Weapons.WeaponsSystem.SpellIndex(hero, i);
            if (key < 0) continue;
            var button = Weapons.WeaponsSystem.SpellButtons[key];
            if (hero.ChannelSlot == i) return button;
            if (slot.Pattern.Active && def.Strike) return !hero.Strike.Down && Weapons.HeroStrike.OnBeat(world) ? button : CommandButtons.None;   // 키를 떼었다 박자에 맞춰 누른다
            if (!Weapons.WeaponsSystem.CanCast(hero, slot))
            {
                // 1서클 연사로 마나 회복이 계속 밀리지 않게 한다. 적이 붙으면 즉시 반격한다.
                if (def.Circle >= 3 && distanceSq > 80f * 80f && hero.Stats[StatKey.ManaRegen] > 0f
                    && Weapons.WeaponStats.NextManaCost(def, hero) <= hero.Stats[StatKey.MaxMana]) saveMana = true;
                continue;
            }
            if (def.Circle <= bestCircle) continue;
            bestCircle = def.Circle;
            best = button;
        }
        return saveMana && bestCircle == 1 ? CommandButtons.None : best;
    }

    /// <summary>얼음 검을 휘두르러 다가갈 거리: 칼이 닿는 데에 다음 검기가 나아가는 몫을 조금 줄여 더한다.</summary>
    internal static float StrikeRange(WeaponDef def, in WeaponSlot slot)
    {
        var next = Weapons.HeroStrike.Left(slot) is > 0 and var left ? Weapons.HeroStrike.Swings - left + 1 : 1;
        return def.Base.GetValueOrDefault("radius", 100f) * .85f + Weapons.HeroStrike.WaveOf(next).Run * .7f;
    }

    private static int ShrineOrder(string id) =>
        id.Contains("enchanted", StringComparison.Ordinal) ? 0 : id.Contains("fascinating", StringComparison.Ordinal) ? 1 : 2;

    private static bool TomeUseful(Hero hero)
    {
        var owned = 0;
        for (var i = 0; i < WeaponSlots.SlotCount; i++)
        {
            var w = hero.Weapons[i];
            if (w.IsEmpty) continue;
            owned++;
            if (w.Level < 8) return true;
        }
        // 2026-11-15 줄 단위: 무기가 없거나, 스킬 줄·패시브 줄에 빈칸이 있으면 쓸모 있음(꽉 차면 교체뿐이라 만렙 빌드에는 안 감)
        return owned == 0 || Progression.Build.SkillCount(hero) < Progression.Build.ActiveCap(hero)
            || Progression.Build.PassiveRowCount(hero) < hero.PassiveSlotsOpen;
    }

    /// <summary>문 틈 칸 가운데(월드 px).</summary>
    private static Vector2? DoorPoint(World world, string gateId)
    {
        if (world.Arena is not { } arena || !world.Gates.TryGetValue(gateId, out var zone) || zone.Cells.Count == 0) return null;
        var sum = Vector2.Zero;
        foreach (var c in zone.Cells) sum += arena.Iso.CellCenter(c.X, c.Y);
        return sum / zone.Cells.Count;
    }

    /// <summary>방 들르기: 기준점(<c>room_*</c>, 이름 순)을 차례로 — 반경 60 안이면 닿음, 40초 넘으면 넘김.</summary>
    private Vector2? VisitTarget(World world)
    {
        if (world.Resolved is not { } map || world.Map is not { } mapDef) return null;
        var anchors = RoomAnchors(map);
        if (anchors.Count == 0) return null;
        if (_visitIndex >= anchors.Count) _visitIndex = 0;
        var (id, pos) = anchors[_visitIndex];
        var mapId = mapDef.MirrorOf ?? mapDef.Id;
        if (Vector2.Distance(world.Hero.Pos, pos) <= VisitReach)
        {
            _events.Add(new RoomVisit(mapId, id, world.Tick, false));
            Bump(mapId, id, visit: 1, skip: 0);
            _visitIndex = (_visitIndex + 1) % anchors.Count;
            _visitStartTick = world.Tick;
        }
        else if ((world.Tick - _visitStartTick) * World.Dt > VisitTimeout)
        {
            _events.Add(new RoomVisit(mapId, id, world.Tick, true));
            Bump(mapId, id, visit: 0, skip: 1);
            _visitIndex = (_visitIndex + 1) % anchors.Count;
            _visitStartTick = world.Tick;
        }
        return anchors[_visitIndex].Pos;
    }

    private static List<(string Id, Vector2 Pos)> RoomAnchors(ResolvedMap map)
    {
        var list = new List<(string, Vector2)>();
        foreach (var kv in map.Anchors)
            if (kv.Key.StartsWith("room_", StringComparison.Ordinal)) list.Add((kv.Key, kv.Value));
        list.Sort(static (a, b) => string.CompareOrdinal(a.Item1, b.Item1));
        return list;
    }

    private void Bump(string map, string room, int visit, int skip, int ticks = 0, float damage = 0f)
    {
        _stats.TryGetValue((map, room), out var s);
        _stats[(map, room)] = (s.Visits + visit, s.Skips + skip, s.Ticks + ticks, s.Damage + damage);
    }

    /// <summary>방 들르기 모드의 "방 안"(= <c>World.InnerRooms</c> 의 바닥 칸) 누적.</summary>
    private void TrackInside(World world)
    {
        if (Visit != AutoplayVisit.Rooms || world.Map is not { } mapDef) return;
        var index = world.InnerRooms.IndexAt(world.Hero.Pos);
        if (index < 0) return;
        var damage = 0f;
        foreach (ref readonly var d in world.Events.Previous.HeroDamaged.AsSpan()) damage += d.Applied;
        Bump(mapDef.MirrorOf ?? mapDef.Id, world.InnerRooms.Rooms[index].Id, 0, 0, 1, damage);
    }
}
