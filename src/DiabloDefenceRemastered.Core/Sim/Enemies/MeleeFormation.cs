namespace DiabloDefenceRemastered.Core.Sim.Enemies;

/// <summary>같은 표적을 노리는 가까운 근접 적만 모은다. 공격 중인 적은 그대로 두고 빈 자리에 다음 공격자를 들인다.</summary>
internal sealed class MeleeFormation
{
    private const float Radius = 155f;
    private const int Front = 3;
    private const int Spacing = 14; // 60Hz에서 약 0.23초
    private readonly List<(Enemy Enemy, float Cost)> _line = [];
    private Vector2 _exit;
    private int _exitUntil;
    internal Enemy? Shield { get; private set; }

    public void Prepare(World w)
    {
        _line.Clear();
        var hero = w.Hero.Pos;
        var attacking = 0;
        var canStart = true;
        Enemy? lead = null;
        Shield = null;
        foreach (var e in w.Enemies.Items)
        {
            if (e.Kit is not { GroupMeleeSlot: >= 0 } kit) continue;
            e.WaitForTurn = false;
            e.GroupMove = null;
            // 엎드려 기는 좀비는 차례도 자리도 다투지 않는다.
            if (e.Downed || !e.IsTargetable || e.SpawnTick >= w.Tick || e.WakeTick > w.Tick || e.Stunned ||
                e.Order.Kind is not (OrderKind.None or OrderKind.Rush) || Vector2.DistanceSquared(e.Pos, hero) > Radius * Radius) continue;
            var ctx = new EnemyCtx(w, e);
            if (ctx.Decoy is not null || !w.Nav.ProjectileLineClear(e.Pos, hero)) continue;
            if (e.Def.FrontGuard > 0f && !e.GuardBroken && e.FrozenTime <= 0f && ctx.DistToHero <= 105f &&
                (Shield == null || Vector2.DistanceSquared(e.Pos, hero) < Vector2.DistanceSquared(Shield.Pos, hero)))
                Shield = e;
            if (e.Action.Active)
            {
                if (e.Action.PartIndex != kit.GroupMeleeSlot) continue;
                lead ??= e;
                attacking++;
                if (w.Tick - e.Action.BeginTick < Spacing) canStart = false;
                continue;
            }
            // 다음 틱에 바로 공격할 수 있는 적이 재사용 대기 중인 적보다 먼저 자리를 잡는다.
            var gap = ctx.DistToHero - ctx.Contact - kit.MeleeReachOver;
            var cooldown = MathF.Max(0f, e.Parts[kit.GroupMeleeSlot].Cooldown - World.Dt);
            _line.Add((e, MathF.Max(0f, gap) + cooldown * e.BaseMoveSpeed));
        }
        if (attacking + _line.Count < 5) _exitUntil = 0;
        if (_line.Count == 0 || attacking + _line.Count < 2) return;
        _line.Sort(static (a, b) =>
        {
            var cost = a.Cost.CompareTo(b.Cost);
            if (cost != 0) return cost;
            // 동시에 사거리에 든 경우 오래 기다린 적에게 먼저 기회를 준다.
            var turn = a.Enemy.LastGroupAttack.CompareTo(b.Enemy.LastGroupAttack);
            return turn != 0 ? turn : a.Enemy.Id.Slot.CompareTo(b.Enemy.Id.Slot);
        });
        lead ??= _line[0].Enemy;
        var front = MathX.NormalizeOr((Shield ?? lead).Pos - hero, Vector2.UnitX);
        var side = new Vector2(-front.Y, front.X);
        if (attacking + _line.Count >= 5) LeaveExit(w, front, side);
        var open = Math.Max(0, Front - attacking);
        var flanking = false;
        if (_line.Count > open && Vector2.Dot(_line[open].Enemy.Pos - hero, side) < 0f) side = -side;
        for (var i = 0; i < _line.Count; i++)
        {
            var e = _line[i].Enemy;
            e.WaitForTurn = !canStart || i != 0 || open == 0;
            var offset = e.Pos - hero;
            if (i < open)
            {
                // 방패가 정면을 맡으면 뒤의 좀비 한 마리가 옆구리로 파고든다. 이미 닿은 적은 물러나지 않는다.
                if (!flanking && Shield != null && e.Def.Id == "zombie" && e.Order.Kind == OrderKind.None &&
                    offset.Length() > e.Radius + w.Hero.Radius + e.Kit.MeleeReachOver &&
                    Vector2.Dot(offset, front) > 18f && MathF.Abs(Vector2.Dot(offset, side)) < 33f)
                {
                    var flank = Vector2.Dot(offset, side) < 0f ? -side : side;
                    // 덮칠 수 없을 때는 방패 옆으로 돌아 후려칠 팔이 닿는 데까지 들어간다.
                    bool close = !Parts.ZombieMaul.CanLunge(w, e.Parts[e.Kit.GroupMeleeSlot]);
                    var via = hero + front * (close ? 5f : 16f);
                    float width = close ? 30f : 43f;
                    if (TryFlank(w, e, via + flank * width) || TryFlank(w, e, via - flank * width))
                    {
                        flanking = true;
                        continue;
                    }
                }
                if (e.WaitForTurn && offset.Length() <= e.Radius + w.Hero.Radius + e.Kit.MeleeReachOver)
                    e.GroupMove = MoveIntent.Hold;
                continue;
            }

            // 방패를 든 전열은 공격 차례를 기다리면서도 정면을 지킨다.
            if (e == Shield && offset.Length() <= e.Radius + w.Hero.Radius + e.Kit.MeleeReachOver)
            {
                e.GroupMove = MoveIntent.Hold;
                continue;
            }
            // 정면에서 출발하면 먼저 바깥으로 벌려 주인공 몸을 가로지르지 않는다.
            if (i < open + 2)
            {
                var flank = i == open ? side : -side;
                var ahead = Vector2.Dot(offset, front);
                // 등이 벽에 닿아 옆길을 비웠다면 2열도 그 길로 들어가지 않는다.
                var target = hero + flank * 55f;
                if (w.Tick < _exitUntil && Vector2.Dot(flank, _exit) > .6f)
                    target = hero + front * 49f + flank * 38f;
                else if (Vector2.Dot(offset, flank) < 35f)
                    target += front * Math.Clamp(ahead, -54f, 54f);
                if (w.Nav.HasClearLine(e.Pos, target, e.Radius))
                {
                    e.GroupMove = Vector2.DistanceSquared(e.Pos, target) < 8f * 8f
                        ? MoveIntent.Hold : MoveIntent.SeekPoint(target);
                    continue;
                }
            }
            // 2열은 한 걸음 밖에서 기다린다. 멀거나 벽이 막은 곳에서는 기존 길찾기를 유지한다.
            if (offset.LengthSquared() <= 64f * 64f) e.GroupMove = MoveIntent.Hold;
        }
    }

    // 공격 중인 적과 돌격 지시는 건드리지 않는다. 교대 때마다 퇴로가 바뀌지 않도록 잠시 유지한다.
    private void LeaveExit(World w, Vector2 front, Vector2 side)
    {
        var hero = w.Hero.Pos;
        bool Open(Vector2 dir) => w.Nav.HasClearLine(hero, hero + dir * 84f, w.Hero.Radius);
        if (w.Tick >= _exitUntil || !Open(_exit))
        {
            _exit = Open(-front) ? -front : Open(side) ? side : Open(-side) ? -side : default;
            if (_exit == default)
            {
                _exitUntil = 0;
                return;
            }
            _exitUntil = w.Tick + 42;
        }
        var across = new Vector2(-_exit.Y, _exit.X);
        int keep = 0;
        for (int i = 0; i < _line.Count; i++)
        {
            var e = _line[i].Enemy;
            var offset = e.Pos - hero;
            float along = Vector2.Dot(offset, _exit), lateral = Vector2.Dot(offset, across);
            if (e.Order.Kind == OrderKind.None && along is > 8f and < 92f && MathF.Abs(lateral) < w.Hero.Radius + e.Radius + 4f)
            {
                var at = hero + _exit * MathF.Min(along, 16f);
                var shift = across * (lateral < 0f ? -47f : 47f);
                if (TryFlank(w, e, at + shift) || (along > 35f && TryFlank(w, e, at - shift)))
                {
                    e.WaitForTurn = true;
                    continue;
                }
            }
            _line[keep++] = _line[i];
        }
        _line.RemoveRange(keep, _line.Count - keep);
    }

    private static bool TryFlank(World w, Enemy e, Vector2 at)
    {
        if (!w.Nav.HasClearLine(e.Pos, at, e.Radius) || !w.Nav.HasClearLine(at, w.Hero.Pos, e.Radius)) return false;
        e.GroupMove = MoveIntent.SeekPoint(at);
        return true;
    }
}
