namespace DiabloDefenceRemastered.Core.Sim.Weapons;

/// <summary>
/// 잡은 대상(2026-11-15 사용자 결정 "키보드나 게임패드로 동작하게 — 타게팅으로"): 매 틱 <c>Hero.TargetId</c> 를 고친다(무기 단계 앞).
/// <list type="bullet">
/// <item>지금 대상이 조준할 수 있고 <c>rules.hero.target_range</c> 안이면 그대로(대상이 바뀌어 튀지 않게).</item>
/// <item>아니면 범위 안 가장 가까운 적(없으면 없음).</item>
/// <item><see cref="CommandButtons.TargetNext"/>: 범위 안 적을 가까운 순으로 세워 지금 대상 다음(끝이면 처음).</item>
/// </list>
/// 같은 거리는 저장소 순서(결정적).
/// </summary>
public sealed class TargetLockSystem : ISimSystem
{
    private readonly List<(float D2, int Index)> _sorted = new(64);

    public void Tick(World world)
    {
        var hero = world.Hero;
        if (hero.Dead) { hero.TargetId = EntityId.None; return; }
        var range = world.Defs.Rules.Hero?.TargetRange ?? 480f;
        var r2 = range * range;
        var enemies = world.Enemies.Items;
        var next = (world.Command.Buttons & CommandButtons.TargetNext) != 0;

        if (!next && world.Enemies.Get(hero.TargetId) is { IsTargetable: true } cur && Vector2.DistanceSquared(cur.Pos, hero.Pos) <= r2) return;

        _sorted.Clear();
        for (var i = 0; i < enemies.Length; i++)
        {
            var e = enemies[i];
            if (!e.IsTargetable) continue;
            var d2 = Vector2.DistanceSquared(e.Pos, hero.Pos);
            if (d2 <= r2) _sorted.Add((d2, i));
        }
        if (_sorted.Count == 0) { hero.TargetId = EntityId.None; return; }
        _sorted.Sort((a, b) => a.D2 != b.D2 ? a.D2.CompareTo(b.D2) : a.Index.CompareTo(b.Index));
        var pick = 0;
        if (next)
            for (var k = 0; k < _sorted.Count; k++)
                if (enemies[_sorted[k].Index].Id == hero.TargetId) { pick = (k + 1) % _sorted.Count; break; }
        hero.TargetId = enemies[_sorted[pick].Index].Id;
    }

    /// <summary>바꿀 다른 대상이 있나(범위 안 조준 가능한 적 중 지금 대상 말고 하나 이상) — 화면의 대상 전환 안내(2026-11-15)가 읽는다.</summary>
    public static bool HasOtherTarget(World world)
    {
        var hero = world.Hero;
        if (hero.Dead) return false;
        var range = world.Defs.Rules.Hero?.TargetRange ?? 480f;
        var r2 = range * range;
        foreach (var e in world.Enemies.Items)
            if (e.IsTargetable && e.Id != hero.TargetId && Vector2.DistanceSquared(e.Pos, hero.Pos) <= r2) return true;
        return false;
    }
}
