namespace DiabloDefenceRemastered.Core.Sim.Enemies;

/// <summary>같은 표적을 노리는 가까운 근접 적만 모은다. 공격 중인 적은 그대로 두고 빈 자리에 다음 공격자를 들인다.</summary>
internal sealed class MeleeFormation
{
    private const float Radius = 155f;
    private const int Front = 3;
    private const int Spacing = 14; // 60Hz에서 약 0.23초
    private readonly List<(Enemy Enemy, float Cost)> _line = [];

    public void Prepare(World w)
    {
        _line.Clear();
        var hero = w.Hero.Pos;
        var attacking = 0;
        var canStart = true;
        Enemy? lead = null;
        foreach (var e in w.Enemies.Items)
        {
            if (e.Kit is not { GroupMeleeSlot: >= 0 } kit) continue;
            e.WaitForTurn = false;
            e.GroupMove = null;
            if (!e.IsTargetable || e.SpawnTick >= w.Tick || e.WakeTick > w.Tick || e.Stunned ||
                e.Order.Kind is not (OrderKind.None or OrderKind.Rush) || Vector2.DistanceSquared(e.Pos, hero) > Radius * Radius) continue;
            var ctx = new EnemyCtx(w, e);
            if (ctx.Decoy is not null || !w.Nav.ProjectileLineClear(e.Pos, hero)) continue;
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
        var front = MathX.NormalizeOr(lead.Pos - hero, Vector2.UnitX);
        var side = new Vector2(-front.Y, front.X);
        var open = Math.Max(0, Front - attacking);
        if (_line.Count > open && Vector2.Dot(_line[open].Enemy.Pos - hero, side) < 0f) side = -side;
        for (var i = 0; i < _line.Count; i++)
        {
            var e = _line[i].Enemy;
            e.WaitForTurn = !canStart || i != 0 || open == 0;
            var offset = e.Pos - hero;
            if (i < open)
            {
                if (e.WaitForTurn && offset.Length() <= e.Radius + w.Hero.Radius + e.Kit.MeleeReachOver)
                    e.GroupMove = MoveIntent.Hold;
                continue;
            }

            // 양쪽에서 퇴로로 돌아간다. 정면에서 출발하면 먼저 바깥으로 벌려 주인공 몸을 가로지르지 않는다.
            if (i < open + 2)
            {
                var flank = i == open ? side : -side;
                var target = hero + flank * 55f;
                var ahead = Vector2.Dot(offset, front);
                if (Vector2.Dot(offset, flank) < 35f) target += front * Math.Clamp(ahead, -54f, 54f);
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
}
