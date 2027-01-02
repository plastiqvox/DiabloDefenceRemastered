namespace DiabloDefenceRemastered.Core.Sim.Weapons;

/// <summary>
/// 잡은 대상(2026-11-15 사용자 결정 "키보드나 게임패드로 동작하게 — 타게팅으로"): 매 틱 <c>Hero.TargetId</c> 를 고친다(무기 단계 앞).
/// 2026-11-29 사용자 "대상 전환 매커니즘을 바꾸고 싶네 — 나중에 게임패드 지원" → <b>소프트 타깃 + 잠금</b>(액션 RPG 콘솔판에서 흔한 꼴):
/// <list type="bullet">
/// <item>소프트(기본, <c>Hero.TargetLocked</c> 거짓): 범위(<c>rules.hero.target_range</c>) 안 조준 가능한 적 중 비용이 가장 낮은 적 — 비용 = 거리 ÷ 범위 +
/// 바라보는 방향과의 각도(<see cref="AngleWeight"/> — 붙은 적은 빼고, <see cref="CloseRange"/>) − 보스·중간 보스(<see cref="BossBonus"/>)·정예(<see cref="EliteBonus"/>) − 지금 대상(<see cref="StickBonus"/> — 튀지 않게).
/// 바라보는 방향은 걸을 때 이동 쪽, 설 때 대상 쪽(<c>HeroControlSystem</c>)이라 키보드 방향키·나중의 왼쪽 스틱이 곧 조준이다.
/// 명령에 조준 방향(<c>PlayerCommand.Aim</c> — 나중 오른쪽 스틱, 자동 조작)이 있으면 바라보는 방향 대신 그것.</item>
/// <item><see cref="CommandButtons.TargetNext"/>(F 짧게): 잠금이 없으면 지금 소프트 대상을 잠그고, 잠겨 있으면 바라보는 쪽 ±60° 안 적을 가까운 순으로 세워
/// 다음으로 넘긴다(끝이면 처음, 앞쪽에 아무도 없으면 둘레 전체 — 2026-11-18 "바라보는 방향에서 가까운 순으로 스위칭").</item>
/// <item><see cref="CommandButtons.TargetUnlock"/>(F 길게): 잠금 해제. 잠근 적이 죽거나 범위·시야를 벗어나도 풀린다.</item>
/// </list>
/// 후보는 모두 시야 안 적뿐이다(<see cref="Targetings.Visible"/> — 2026-12-07 사용자 "타게팅이 시야 안에 있는 것만"). 잠근 적이 시야를 벗어나도 잠금이 풀린다.
/// 같은 비용·거리는 저장소 순서(결정적).
/// </summary>
public sealed class TargetLockSystem : ISimSystem
{
    /// <summary>바라보는 방향과의 각도 비용 최대(정반대 = 이 값, 범위 비율과 같은 단위 — 0.5 = 범위의 절반만큼 먼 것과 같음).</summary>
    public const float AngleWeight = 0.5f;
    /// <summary>
    /// 붙은 적은 방향을 안 본다(2026-11-29 사용자 선택 "가까운 적 우선"): 거리 <see cref="CloseRange"/> 안은 각도 비용 0, <see cref="CloseRange"/> + <see cref="CloseFade"/> 부터 전부
    /// (사이는 smoothstep). 달아나며 싸울 때(바라보는 쪽 = 달아나는 쪽) 앞쪽 먼 적 대신 뒤에 붙은 적을 친다 — 각도 비용만 두면 자동 조작 2번 방 처치가 54 → 36 으로 줄었다.
    /// </summary>
    public const float CloseRange = 150f, CloseFade = 100f;
    /// <summary>보스·중간 보스, 정예·우두머리 우선(비용에서 뺌).</summary>
    public const float BossBonus = 0.25f, EliteBonus = 0.12f;
    /// <summary>지금 대상 유지 가산(비용에서 뺌) — 비슷한 두 적 사이에서 대상이 틱마다 튀지 않게.</summary>
    public const float StickBonus = 0.1f;

    private readonly List<(float D2, int Index)> _sorted = new(64);

    public void Tick(World world)
    {
        var hero = world.Hero;
        if (hero.Dead)
        {
            hero.TargetId = EntityId.None;
            hero.TargetLocked = false;
            return;
        }
        var range = world.Defs.Rules.Hero?.TargetRange ?? 480f;
        var r2 = range * range;
        var buttons = world.Command.Buttons;
        var tap = (buttons & CommandButtons.TargetNext) != 0;
        if ((buttons & CommandButtons.TargetUnlock) != 0) hero.TargetLocked = false;

        if (hero.TargetLocked)
        {
            if (world.Enemies.Get(hero.TargetId) is { IsTargetable: true } cur && Targetings.Visible(world, cur) && Vector2.DistanceSquared(cur.Pos, hero.Pos) <= r2)
            {
                if (tap) Cycle(world, r2);
                return;
            }
            hero.TargetLocked = false;   // 잠근 적이 죽거나 범위·시야를 벗어남 — 소프트로
        }

        hero.TargetId = SoftPick(world, range);
        if (tap && hero.TargetId != EntityId.None) hero.TargetLocked = true;
    }

    /// <summary>소프트 대상: 비용이 가장 낮은 적(없으면 없음). 비용은 클래스 설명.</summary>
    public static EntityId SoftPick(World world, float range)
    {
        var hero = world.Hero;
        var aim = world.Command.Aim;
        var facing = aim.LengthSquared() > 0.01f ? Vector2.Normalize(aim)
            : hero.Facing.LengthSquared() > 1e-6f ? Vector2.Normalize(hero.Facing) : new Vector2(0f, 1f);
        var r2 = range * range;
        var best = EntityId.None;
        var bestCost = float.PositiveInfinity;
        foreach (var e in world.Enemies.Items)
        {
            if (!e.IsTargetable || !Targetings.Visible(world, e)) continue;
            if (e.Id != hero.TargetId && Enemies.Parts.Captain.PassedOver(world, e)) continue;
            var to = e.Pos - hero.Pos;
            var d2 = to.LengthSquared();
            if (d2 > r2) continue;
            var d = MathF.Sqrt(d2);
            var cos = d > 1e-3f ? Vector2.Dot(to / d, facing) : 1f;
            var far = Math.Clamp((d - CloseRange) / CloseFade, 0f, 1f);
            far = far * far * (3f - 2f * far);
            var cost = d / range + AngleWeight * far * (1f - cos) * 0.5f;
            if (e.Def.Rank is DefRank.Miniboss or DefRank.Boss) cost -= BossBonus;
            else if (e.Rank != EnemyRank.Normal) cost -= EliteBonus;
            if (e.Id == hero.TargetId) cost -= StickBonus;
            if (cost < bestCost)
            {
                bestCost = cost;
                best = e.Id;
            }
        }
        return best;
    }

    /// <summary>잠근 채 다음 대상: 바라보는 쪽 ±60° 안 가까운 순에서 지금 대상 다음(앞쪽에 아무도 없으면 둘레 전체).</summary>
    private void Cycle(World world, float r2)
    {
        var hero = world.Hero;
        Collect(world, r2, cone: true);
        if (_sorted.Count == 0) Collect(world, r2, cone: false);
        if (_sorted.Count == 0) return;
        _sorted.Sort((a, b) => a.D2 != b.D2 ? a.D2.CompareTo(b.D2) : a.Index.CompareTo(b.Index));
        var enemies = world.Enemies.Items;
        var pick = 0;
        for (var k = 0; k < _sorted.Count; k++)
            if (enemies[_sorted[k].Index].Id == hero.TargetId) { pick = (k + 1) % _sorted.Count; break; }
        hero.TargetId = enemies[_sorted[pick].Index].Id;
    }

    /// <summary>
    /// 잠근 채 전환이 보는 앞쪽 부채의 반각 코사인(2026-11-18 사용자 결정 "바라보는 방향에서 가까운 순으로 스위칭" — 앞 ±60°).
    /// </summary>
    public const float FacingConeCos = 0.5f;

    /// <summary>범위 안 조준 가능한 적(<paramref name="cone"/> 이면 주인공이 바라보는 쪽 ±60° 안만)을 <see cref="_sorted"/> 에.</summary>
    private void Collect(World world, float r2, bool cone)
    {
        var hero = world.Hero;
        var facing = hero.Facing.LengthSquared() > 1e-6f ? Vector2.Normalize(hero.Facing) : new Vector2(0f, 1f);
        var enemies = world.Enemies.Items;
        _sorted.Clear();
        for (var i = 0; i < enemies.Length; i++)
        {
            var e = enemies[i];
            if (!e.IsTargetable || !Targetings.Visible(world, e)) continue;
            var to = e.Pos - hero.Pos;
            var d2 = to.LengthSquared();
            if (d2 > r2) continue;
            if (cone && d2 > 1e-6f && Vector2.Dot(to / MathF.Sqrt(d2), facing) < FacingConeCos) continue;
            _sorted.Add((d2, i));
        }
    }

    /// <summary>바꿀 다른 대상이 있나(범위·시야 안 조준 가능한 적 중 지금 대상 말고 하나 이상) — 화면의 대상 전환 안내(2026-11-15)가 읽는다.</summary>
    public static bool HasOtherTarget(World world)
    {
        var hero = world.Hero;
        if (hero.Dead) return false;
        var range = world.Defs.Rules.Hero?.TargetRange ?? 480f;
        var r2 = range * range;
        foreach (var e in world.Enemies.Items)
            if (e.IsTargetable && e.Id != hero.TargetId && Targetings.Visible(world, e) && Vector2.DistanceSquared(e.Pos, hero.Pos) <= r2) return true;
        return false;
    }
}
