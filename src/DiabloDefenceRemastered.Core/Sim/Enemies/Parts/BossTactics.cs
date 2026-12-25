using DiabloDefenceRemastered.Core.Nav;

namespace DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

// 개체별 전투 기억. 입력과 남은 자원은 보지 않고 시야 안에서 끝난 회피와 진행 중인 동작만 센다.
internal sealed class BossTactics(int drinks)
{
    private int _drinks = drinks, _drinkTick = -1000, _dashTick = -1000;
    private int _casting, _far, _nextScan, _shotTick = -1000, _pressureUntil;
    private Vector2 _lastDash;
    private int _dodgeStreak;
    private string? _last, _previous, _venom;
    private int _lastTick;
    private bool _lastDelayed;
    private int _finisherPhase = -1;
    private bool _ringNext;

    public Vector2 Dodge { get; private set; }
    public Vector2 Escape { get; private set; }
    public bool Trapped { get; private set; }
    public bool Opening { get; private set; }
    public bool Kiting { get; private set; }
    public bool Supported => Escape != Vector2.Zero;
    public bool Wounded { get; private set; }

    public void Observe(in EnemyCtx ctx)
    {
        var w = ctx.World;
        var hero = w.Hero;
        Wounded = ctx.Self.Hp <= ctx.Self.MaxHp * .3f;
        bool drank = w.RunStats.PotionsDrunk > _drinks;
        _drinks = w.RunStats.PotionsDrunk;
        if (ctx.Decoy is not null || !ctx.SeenClearly || !w.Nav.ProjectileLineClear(ctx.Self.Pos, hero.Pos))
        {
            _casting = _far = 0;
            Opening = Trapped = Kiting = false;
            Dodge = Escape = default;
            _nextScan = 0;
            return;
        }

        if (hero.LandingTick == ctx.Tick)
        {
            _dodgeStreak = ctx.Tick - _dashTick <= 6 * World.TicksPerSecond && Vector2.Dot(_lastDash, hero.BlinkDir) >= .8f
                ? _dodgeStreak + 1 : 1;
            _lastDash = hero.BlinkDir;
            _dashTick = ctx.Tick;
        }
        // 같은 방향으로 세 번 피할 때마다 한 번은 예측을 쉬어 반격할 여지를 둔다.
        Dodge = _dodgeStreak >= 2 && _dodgeStreak % 3 != 0 && ctx.Tick - _dashTick <= 5 * World.TicksPerSecond ? _lastDash : default;
        if (drank) _drinkTick = ctx.Tick;
        _casting = hero.SpellCast > 0f || hero.ChannelSlot >= 0 ? _casting + 1 : 0;
        Opening = ctx.Tick - _drinkTick is >= 15 and < 90 || _casting >= 15;
        _far = ctx.DistToHero >= 210f ? _far + 1 : 0;
        // 주문 발사는 적 판단 뒤에 처리되므로 지난 틱에 실제로 나간 것만 본다.
        if (_far > 0 && hero.CastReleaseTick >= 0 && hero.CastReleaseTick == ctx.Tick - 1)
        {
            if (ctx.Tick - _shotTick <= 2 * World.TicksPerSecond) _pressureUntil = ctx.Tick + World.TicksPerSecond;
            _shotTick = ctx.Tick;
        }
        Kiting = _far >= World.TicksPerSecond * 2 || _far > 0 && ctx.Tick < _pressureUntil;

        // 0.2초마다 가장 가까이 붙은 자기 소환수와 독늪을 확인한다.
        if (ctx.Tick < _nextScan) return;
        _nextScan = ctx.Tick + 12;
        Escape = default;
        var best = 115f * 115f;
        foreach (var ally in w.Enemies.Items)
        {
            if (ally.Summoner != ctx.Self.Id || !ally.IsAlive || ally.Life != LifeState.Active || ally.Stunned) continue;
            var delta = hero.Pos - ally.Pos;
            if (delta.LengthSquared() >= best || !w.Nav.ProjectileLineClear(ally.Pos, hero.Pos)) continue;
            best = delta.LengthSquared();
            Escape = MathX.NormalizeOr(delta, ctx.DirToHero);
        }
        Trapped = false;
        if (ctx.Self.Def.Id != "rotfeast") return;
        foreach (var pool in w.Hazards.Items)
        {
            if (pool.Removed || pool.Faction != Faction.Enemy || pool.CapGroup is not ("poison" or "rot_glob" or "rot_trail") || pool.TimeLeft < 1f) continue;
            var near = pool.Nearest(hero.Pos);
            if (Vector2.Distance(hero.Pos, near) > pool.Radius + 65f) continue;
            if (!w.Nav.ProjectileLineClear(near, hero.Pos)) continue;
            Trapped = true;
            break;
        }
    }

    public void Remember(string? pattern, int tick)
    {
        (_previous, _last, _lastTick) = (_last, pattern, tick);
        if (pattern is "spit" or "belly_spray") _venom = pattern;
    }

    /// <summary>붙었을 때 다음에 쓸 맨손 공격의 점수. 직전 공격을 시작한 틱으로 정해 순서를 외울 수 없고, 살펴보기만 해서는 바뀌지 않는다.</summary>
    public int Fist(string? id, int slot) => (int)(StableHash.Of((uint)_lastTick, (uint)slot, 0xC7u) % 5u) - (id == _last ? 3 : 0);

    public int Priority(string? id)
    {
        if (id is null) return 0;
        int score = id == _last ? -6 : id == _previous ? -2 : 0;
        return score + (id switch
        {
            "backstep" => 25,
            "belly_rush" => (Trapped || Opening ? 8 : 0) + (Wounded ? 4 : 0),
            // 발 디딜 곳을 줄이는 공격이다. 이미 장판에 갇혀 있으면 아낀다.
            // 장판과 탄막은 섞지 않고 번갈아 쓴다. 앞의 것이 걷힌 짧은 틈에만 나올 수 있으니 제 차례에는 먼저 고른다.
            "spit" => Trapped ? 0 : (Dodge != default || Kiting || Supported ? 6 : 3) + (_venom == "belly_spray" ? 4 : 0),
            "belly_spray" => _venom == "belly_spray" ? 1 : 6,
            // 걸음이 느려 멀리서 쏘기만 하면 따라붙지 못한다. 떨어져 있으면 뛰거나 늪으로 건너간다.
            "pounce" => Kiting || Opening ? 8 : 2,
            "submerge" => Kiting || Dodge != default ? 9 : 3,
            // 멀리서 쏘기만 하거나 같은 쪽으로 피하면 머리 위로 건너간다.
            "ambush" => Kiting || Dodge != default ? 9 : 4,
            "fire_rain" when Opening || Kiting => 9,
            "fire_trap" when Supported || Dodge != default => 8,
            "blazing_volley" when Wounded => 6,
            _ => 0,
        });
    }

    // 회피가 반복되거나 체력이 낮을 때 2타를 늦춘다. 두 연격에 연달아 쓰지는 않는다.
    public bool DelaySecond()
    {
        _lastDelayed = !_lastDelayed && (Dodge != default || Wounded);
        return _lastDelayed;
    }

    // 연타의 마무리를 번갈아 바꾼다. 페이즈마다 첫 연타는 균열이다.
    public bool RingFinisher(int phase)
    {
        bool ring = phase == _finisherPhase && _ringNext;
        (_finisherPhase, _ringNext) = (phase, !ring);
        return ring;
    }

    public static bool Blocked(in EnemyCtx ctx, Dash dash)
    {
        var distance = ctx.DistToHero;
        var reach = MathF.Min(dash.LengthFor(distance) * .65f, distance - ctx.Contact);
        return reach > 0f && !ctx.World.Nav.HasClearLine(ctx.Self.Pos, ctx.Self.Pos + ctx.DirToHero * reach, ctx.Self.Radius);
    }

    // 관통 사격은 이미 보인 이동 속도만 반영한다. 대시 속도를 연장하거나 벽 너머를 겨누지 않는다.
    public static Vector2 LanceTarget(in EnemyCtx ctx, BarrageParams shot, float lockLead, ref Vector2 offset)
    {
        var hero = ctx.World.Hero;
        if (ctx.Decoy is not null || hero.DashTime > 0f || hero.KnockbackTime > 0f)
        {
            offset = default;
            return ctx.HeroPos;
        }
        var speed = shot.Speed > 0f ? shot.Speed : shot.Projectile.Def.Speed ?? 0f;
        var travel = MathF.Max(0f, ctx.DistToHero - ctx.Self.Radius) / MathF.Max(1f, speed);
        var lead = hero.Vel * (.93f * (lockLead + travel));
        const float limit = 72f;
        if (lead.LengthSquared() > limit * limit) lead = Vector2.Normalize(lead) * limit;
        // 급선회할 때 예상 위치가 좌우로 순간 이동하지 않도록 보정량만 따라간다.
        offset = Vector2.Lerp(offset, lead, .24f);
        var target = hero.Pos + offset;
        var nav = ctx.World.Nav;
        return nav.HasClearLine(hero.Pos, target, hero.Radius) && nav.ProjectileLineClear(ctx.Self.Pos, target)
            ? target : hero.Pos;
    }
}
