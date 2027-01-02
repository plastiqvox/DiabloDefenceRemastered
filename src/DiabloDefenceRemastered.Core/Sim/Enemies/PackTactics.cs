using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

namespace DiabloDefenceRemastered.Core.Sim.Enemies;

// 주인공에게 향하는 공격의 준비와 예상 접촉을 분산한다. 방의 EnemyThinkSystem이 시간을 가진다.
internal sealed class PackTactics
{
    private int _shot, _charge, _ignite, _spit;
    // 무덤지기와 해골 대장의 큰 동작이 막는 때: 구울의 덮치기, 해골의 자폭, 일반 적의 새 공격. 풀린 뒤에는 한 마리씩 다시 시작한다.
    private int _noLeap, _noBlast, _quiet, _loosen, _turn;
    private int _contact = -1000;
    private EntityId _charger = EntityId.None;
    private Vector2 _chargeSide;
    private readonly MeleeFormation _formation = new();

    public SpellWallTactics Walls { get; } = new();

    public void Prepare(World world)
    {
        Walls.Prepare(world);
        _formation.Prepare(world);
        foreach (var e in world.Enemies.Items)
        {
            if (!e.IsAlive) continue;
            if (Captain.Acting(e, out var act))
            {
                // 대장의 공격과 빈틈에는 구울이 끼어들지 않고, 대답하는 동안에는 일반 적이 새로 치지 않는다.
                if (act != Captain.Hop) _noLeap = world.Tick + 1;
                if (act != Captain.Answer) continue;
                _quiet = _turn = world.Tick + 1;
                _loosen = world.Tick + 90;
                continue;
            }
            if (!Gravedigger.Acting(e, out var stage)) continue;
            bool hauls = stage is Gravedigger.Hook or Gravedigger.Yank || stage == Gravedigger.Drop && !e.Action.Hit;
            if (hauls || stage is Gravedigger.Sweep or Gravedigger.Return or Gravedigger.Slam or Gravedigger.Dig) _noLeap = world.Tick + 1;
            if (hauls) _noBlast = world.Tick + 1;
            // 걸린 순간부터 끌려온 뒤 0.5초까지. 놓치거나 헛던지면 그 틱에 풀린다.
            if (stage == Gravedigger.Yank || stage == Gravedigger.Drop && e.Action.T < .5f)
            {
                _quiet = _turn = world.Tick + 1;
                _loosen = world.Tick + 90;
            }
        }
    }

    /// <summary>지금 갈고리를 써도 되나. 이미 덮치는 구울이 있거나 끌어올 자리가 곧 터지면 미룬다.</summary>
    internal static bool HookOpen(in EnemyCtx ctx, Vector2 landing)
    {
        var w = ctx.World;
        float body = w.Hero.Radius + 16f;
        foreach (var t in w.Telegraphs.Items)
        {
            if (t.Removed || t.Faction != Faction.Enemy || t.Blast.Radius <= 0f || t.TimeLeft > 2f) continue;
            float d = t.Shape == TelegraphShape.Line ? MathF.Sqrt(MathX.DistanceSqToSegment(landing, t.Pos, t.End)) : Vector2.Distance(landing, t.Pos);
            if (d < t.Blast.Radius + body) return false;
        }
        foreach (var e in w.Enemies.Items)
        {
            if (!e.IsAlive) continue;
            if (e.Igniting && Vector2.Distance(e.Pos, landing) < 90f) return false;
            if (e.Def.Id == "ghoul" && e.Action is { Active: true, Stage: < 2 } && e.Kit.Part(e.PhaseIdx, e.Action.PartIndex) is Charge) return false;
        }
        return true;
    }

    // 이미 시작한 예고는 바꾸지 않는다. 다음 구울의 대기 중에만 현재 거리로 다시 계산한다.
    private static int ContactTick(in EnemyCtx ctx, Charge charge)
    {
        var p = charge.Params;
        var distance = MathF.Max(0f, ctx.DistToHero - ctx.Contact - DashBody.Slack);
        return ctx.Tick + MathX.SecondsToTicks(p.Telegraph?.Time ?? 0f, World.Dt)
            + MathX.SecondsToTicks(distance / MathF.Max(1f, p.Speed), World.Dt);
    }

    public bool Wait(in EnemyCtx ctx, IAbilityPart ability)
    {
        if (ctx.Decoy != null || ability is Gravedigger or Captain or CaptainThrall) return false;
        if (ctx.Self.Def.Rank == DefRank.Normal && (ctx.Tick < _quiet || (ctx.Tick < _loosen && ctx.Tick < _turn))) return true;
        if (ability is Charge && ctx.Self.Def.Id == "ghoul" && ctx.Tick < _noLeap) return true;
        if (ability is SelfDestruct && ctx.Tick < _noBlast) return true;
        if (ability is ShootProjectile && ctx.Self.Def.Id == "rot_larva" && HostSpraying(ctx)) return true;
        if (ability is Charge charge && ctx.Self.Def.Id == "ghoul")
            return ctx.Tick < _charge || (ctx.Tick < _contact && ContactTick(ctx, charge) < _contact + 18 &&
                ctx.World.Enemies.Get(_charger) is { IsAlive: true, Action: { Active: true, Stage: < 2 } });
        var until = (ctx.Self.Def.Id, ability) switch
        {
            ("skeleton_archer" or "mourning_bride", ShootProjectile) => _shot,
            ("burning_dead", SelfDestruct) => _ignite,
            ("rot_larva", ShootProjectile) => _spit,
            _ => 0,
        };
        return ctx.Tick < until;
    }

    // 숙주가 탄을 뿌리는 동안(예고부터) 새끼까지 뱉으면 고리 사이의 걸어 나갈 틈이 막힌다.
    private static bool HostSpraying(in EnemyCtx ctx)
    {
        if (ctx.Self.Summoner == EntityId.None || !ctx.World.Enemies.TryGet(ctx.Self.Summoner, out var host) ||
            BossWarningArt.Current(host) is not { } pattern) return false;
        foreach (var action in pattern.Actions)
            if (action is Barrage) return true;
        return false;
    }

    public void Started(in EnemyCtx ctx, IAbilityPart ability, ref ActionState action)
    {
        if (ctx.Decoy != null) return;
        // 0.15~0.30초씩 벌린다.
        if (ctx.Tick < _loosen && ctx.Self.Def.Rank == DefRank.Normal) _turn = ctx.Tick + 9 + (int)(StableHash.Of((uint)ctx.Tick, (uint)ctx.Self.Id.Slot) % 10);
        switch (ctx.Self.Def.Id, ability)
        {
            case ("skeleton_archer" or "mourning_bride", ShootProjectile):
                _shot = ctx.Tick + 18;
                // 준비 자세부터 예상 퇴로를 겨눈다. 발사 시점에는 다시 조준하지 않는다.
                var lead = MathF.Min(34f, ctx.DistToHero * .22f);
                var hero = ctx.World.Hero;
                var point = CoverPoint(ctx, lead);
                // 구울을 옆으로 피한 직후에는 착지 방향을 한 번만 읽는다.
                if (point == ctx.HeroPos && hero.LandingTick >= 0 && ctx.Tick - hero.LandingTick is >= 0 and <= 12 &&
                    Math.Abs(hero.LandingTick - _contact) <= 18 &&
                    ctx.World.Enemies.Get(_charger) is { IsAlive: true, Action: { Active: true, Stage: 1 } } ghoul &&
                    MathF.Abs(Vector2.Dot(hero.BlinkDir, ghoul.Action.Dir)) < .85f &&
                    ctx.World.Nav.ProjectileLineClear(ghoul.Pos, hero.Pos))
                    point = ClearLead(ctx, hero.BlinkDir * lead);
                action.Dir = MathX.NormalizeOr(point - ctx.Self.Pos, action.Dir);
                break;
            case ("rot_larva", ShootProjectile):
                // 여럿이 한꺼번에 뱉으면 피할 틈이 없다. 한 마리씩 돌아가며 뱉는다.
                _spit = ctx.Tick + 24;
                break;
            case ("ghoul", Charge charge):
                _charge = ctx.Tick + 42;
                _contact = ContactTick(ctx, charge);
                _charger = ctx.Self.Id;
                _ignite = Math.Max(_ignite, ctx.Tick + 18);
                _chargeSide = new Vector2(-action.Dir.Y, action.Dir.X);
                break;
            case ("burning_dead", SelfDestruct):
                _ignite = ctx.Tick + 27;
                // 점화 직후 구울이 같은 곳을 덮치지 않게 한다.
                if (_charge < ctx.Tick + 28)
                {
                    _charge = ctx.Tick + 28;
                    _chargeSide = new Vector2(-action.Dir.Y, action.Dir.X);
                }
                break;
        }
    }

    public MoveIntent Reposition(in EnemyCtx ctx, MoveIntent move)
    {
        var e = ctx.Self;
        if (e.Order.Kind != OrderKind.None) return move;
        // 같은 편에 선 궁수만 방패 뒤로 물러난다. 주인공을 가로질러 엄호를 받으러 가지 않는다.
        if (move.Kind == MoveKind.Away && e.Def.Id == "skeleton_archer" && _formation.Shield is { IsAlive: true, GuardBroken: false } guard &&
            ctx.Decoy == null && ctx.SeenClearly)
        {
            var dir = MathX.NormalizeOr(guard.Pos - ctx.HeroPos, Vector2.Zero);
            var target = ctx.HeroPos + dir * 210f;
            if (Vector2.Dot(dir, -ctx.DirToHero) > .65f && Vector2.Dot(target - e.Pos, -ctx.DirToHero) > 10f &&
                ctx.World.Nav.HasClearLine(e.Pos, target, e.Radius) && ctx.World.Nav.ProjectileLineClear(target, ctx.HeroPos))
                return MoveIntent.SeekPoint(target);
        }

        // 첫 구울이 뛰는 동안 다음 구울은 옆으로 벌려 진입한다. 길이 막히면 원래 길찾기에 맡긴다.
        if (ctx.Tick >= _charge || e.Def.Id != "ghoul" || move.Kind != MoveKind.SeekHero ||
            ctx.DistToHero is < 62f or > 235f || !ctx.SeenClearly || ctx.Decoy != null) return move;
        var offset = e.Pos - ctx.HeroPos;
        var side = Vector2.Dot(offset, _chargeSide);
        if (MathF.Abs(side) >= 55f) return move;
        var at = ctx.HeroPos + offset * .65f + _chargeSide * (side < 0f ? -60f : 60f);
        return ctx.World.Nav.HasClearLine(e.Pos, at, e.Radius) && ctx.World.Nav.HasClearLine(at, ctx.HeroPos, e.Radius)
            ? MoveIntent.SeekPoint(at) : move;
    }

    // 가장 가까운 전열 한 명만 기준으로 삼는다. 골렘을 노리거나 벽 건너에서 싸우는 적은 제외한다.
    internal static Vector2 Front(in EnemyCtx ctx)
    {
        var w = ctx.World;
        var hero = w.Hero.Pos;
        var best = 100f * 100f;
        var result = Vector2.Zero;
        foreach (var ally in w.Enemies.Items)
        {
            if (ally == ctx.Self || !ally.IsAlive || ally.Life != LifeState.Active || ally.Stunned || ally.FrozenTime > 0f || ally.WakeTick > ctx.Tick ||
                ally.Order.Kind == OrderKind.Flee || ally.SpawnTick >= ctx.Tick) continue;
            var offset = ally.Pos - hero;
            var d = offset.LengthSquared();
            if (d >= best || d < 1f) continue;
            bool pressing = ally.Def.Id switch
            {
                "skeleton_guard" => !ally.GuardBroken || ally.Action.Active,
                "skeleton" => ally.Action.Active,
                "zombie" => ally.Action.Active && !ZombieMaul.Feigning(ally),
                "burning_dead" => ally.Igniting,
                "ghoul" => ally.Action.Active && ally.Action.Stage < 2,
                Captain.Id => ally.Action.Active && ally.Action.Stage is Captain.Cut or Captain.Sweep,
                Gravedigger.Id => ally.Action.Active && (Gravedigger.Swings(ally.Action.Stage) || ally.Action.Stage == Gravedigger.Dirt),
                _ => false,
            };
            if (!pressing || new EnemyCtx(w, ally).Decoy != null || !w.Nav.ProjectileLineClear(ally.Pos, hero)) continue;
            best = d;
            result = Vector2.Normalize(offset);
        }
        return result;
    }

    // 전열을 피해 실제로 움직이고 있을 때만 조금 앞을 노린다. 벽에 막힌 길은 겨누지 않는다.
    internal static Vector2 CoverPoint(in EnemyCtx ctx, float lead)
    {
        var hero = ctx.World.Hero;
        var pos = ctx.HeroPos;
        if (ctx.Decoy != null || hero.Vel.LengthSquared() < 30f * 30f) return pos;
        var front = Front(ctx);
        var dir = Vector2.Normalize(hero.Vel);
        if (front == default || Vector2.Dot(front, dir) > .25f) return pos;
        return ClearLead(ctx, dir * lead);
    }

    private static Vector2 ClearLead(in EnemyCtx ctx, Vector2 offset)
    {
        var pos = ctx.HeroPos;
        var target = pos + offset;
        var nav = ctx.World.Nav;
        return nav.HasClearLine(pos, target, ctx.World.Hero.Radius) && nav.ProjectileLineClear(ctx.Self.Pos, target) ? target : pos;
    }
}
