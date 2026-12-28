using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

namespace DiabloDefenceRemastered.Core.Art;

public enum BossMarkKind : byte { None, Blast, Dash, Shot, Wall, Lance }
/// <summary>
/// 예고를 그리는 마법의 결(2026-12-23 사용자 "예고색이 주황이지 말고 그럴듯한 마법 이펙트처럼", "캐릭터설정이나 마법 종류에 맞게").
/// 모르덴은 뱃속의 담즙, 이셀라는 재 위에 붙는 붉은 불, 아르켄은 핏빛 저주. 독액은 누가 뿜든 담즙이다. Ember 는 보스가 아닌 적의 불 예고.
/// </summary>
public enum WarningMagic : byte { Ember, Curse, AshFire, Bile }
public readonly record struct BossMark(BossMarkKind Kind, Vector2 From, Vector2 To, float Size, float Progress, WarningMagic Magic);

/// <summary>폭발은 예약된 판정 자체를 쓰고, 나머지는 현재 준비 중인 공격만 표시한다. 시뮬레이션의 예고 수명과 난수는 건드리지 않는다.</summary>
public static class BossWarningArt
{
    public const string LanceId = "pj_ash_lance";

    public static PatternAbility? Current(Enemy e, bool includeRecovery = false)
    {
        ref readonly var a = ref e.Action;
        if (!e.IsAlive || e.Def.Rank == DefRank.Normal || !a.Active || (!includeRecovery && a.Stage > 1)) return null;
        return e.Kit.Part(e.PhaseIdx, a.PartIndex) switch
        {
            PatternAbility p => p,
            PatternSequence seq => seq.Current(e.Parts[a.PartIndex]),
            _ => null,
        };
    }

    public static WarningMagic MagicOf(Enemy e) => e.Def.Id switch
    {
        "rotfeast" => WarningMagic.Bile,
        "blackash" => WarningMagic.AshFire,
        "skeleton_king" => WarningMagic.Curse,
        _ => WarningMagic.Ember,
    };

    /// <summary>
    /// 담즙을 쓰는 공격은 바닥에 길이나 방향, 범위를 긋지 않는다(2026-12-23 사용자 "없어도 되지 않나 알약 마크", "시전하기 전에 캐릭터에서 이펙트를 주는 것",
    /// 내려찍기 원은 "이것도 표식보단 몸에서 표현하는 게 맞을 것 같은데"). 모르덴은 <see cref="RotfeastArt.TryHeave"/>, 아르켄의 촉수는 끝에 부푸는 독주머니가 대신 알린다.
    /// 이셀라의 화살은 시위에 걸린 불붙은 촉이, 광란의 폭발은 몸으로 빨려 드는 불티가 알린다. 꿰뚫는 저격만 길을 달군다.
    /// </summary>
    public static bool ShownOnBody(in BossMark mark) => mark is { Magic: WarningMagic.Bile, Kind: BossMarkKind.Dash or BossMarkKind.Shot or BossMarkKind.Blast }
        or { Magic: WarningMagic.AshFire, Kind: BossMarkKind.Shot or BossMarkKind.Blast };

    /// <summary>예고가 시작되어 판정이 나올 때까지의 시간. 공격 그림의 이벤트 프레임이 더 늦으면 거기까지 센다.</summary>
    public static float Duration(in EnemyCtx ctx, PatternAbility pattern) =>
        MathF.Max(pattern.Def.Telegraph?.Time ?? 0f, ctx.EventTime(pattern.Clip, pattern.Def.EventFrame ?? 0) / MathF.Max(0.001f, ctx.Self.Anim.Rate));

    /// <summary>저격을 당기는 중이면 예고 진행률. 자리를 옮겨 다시 당길 때도 센다.</summary>
    public static bool Drawing(in EnemyCtx ctx, PatternAbility pattern, out float progress)
    {
        ref readonly var a = ref ctx.Self.Action;
        progress = 0f;
        if (pattern.Actions is not [Barrage { Params.Projectile.Id: LanceId }, ..]) return false;
        if (a.Stage == 0) progress = Math.Clamp(a.T / Duration(ctx, pattern), 0f, 1f);
        else if (a is { Stage: 1, Sub: CinderSnipe.Drawing } && pattern.Actions[^1] is CinderSnipe again) progress = again.Progress(a.T, pattern.Def.AimLockLead);
        else return false;
        return true;
    }

    public static Vector2 FanCenter(in EnemyCtx ctx, Barrage fan) =>
        MathX.FromAngle(fan.WaveAngle(ctx, ctx.Self.Action.Dir, 0));

    // 화면은 EndTick 뒤에 그린다. 방금 발사한 파도는 빼고 다음 발사까지의 진행률을 돌려준다.
    public static int NextWave(Barrage barrage, int tick, in ActionState action, out float progress)
    {
        int age = tick - 1 - action.BeginTick;
        int previous = 0;
        for (int k = 1; k < barrage.Params.Waves; k++)
        {
            int next = barrage.WaveOffset(k);
            if (next > age)
            {
                progress = Math.Clamp((age - previous) / (float)(next - previous), 0f, 1f);
                return k;
            }
            previous = next;
        }
        progress = 1f;
        return -1;
    }

    public static void Collect(World world, Enemy e, List<BossMark> marks)
    {
        ref readonly var a = ref e.Action;
        var pattern = Current(e);
        if (pattern?.Def.Telegraph is not { Time: > 0f }) return;
        var ctx = new EnemyCtx(world, e);
        if (a.SightGated && !pattern.Sighted(ctx)) return;

        // 조준이 끝난 공격은 고정된 방향을 보여 준다.
        var progress = Math.Clamp(a.T / Duration(ctx, pattern), 0f, 1f);
        var magic = MagicOf(e);
        // 꺾을 수 있는 돌진의 길은 끝까지 달아오르지 않다가, 직진만 남는 순간 확 타오른다.
        float decided = RoyalRush.TryHeading(world, e, pattern, out _, out bool turning) && turning ? RoyalRush.Undecided : 1f;
        for (var i = 0; i < pattern.Actions.Count; i++)
        {
            switch (pattern.Actions[i])
            {
                case Tendril t when a.Stage == 0:
                    Sweep(ctx, t, a.Dir, progress, marks);
                    break;
                case MeleeSlam { Params.Radius: { } radius } when a.Stage == 0:
                    marks.Add(new(BossMarkKind.Blast, e.Pos, e.Pos, radius + world.Hero.Radius, progress, magic));
                    break;
                case FistBlow { Params: { Radius: { } burst } blow } fist when a.Stage == 0:
                    var under = MordenBody.Impact(blow.Motion, 1, fist.Footing(ctx, a, a.T - pattern.Def.Telegraph.Time), e.Def.Scale, a.Dir, drawn: false);
                    marks.Add(new(BossMarkKind.Blast, under, under, burst + world.Hero.Radius, progress, magic));
                    break;
                case Barrage b when a.Stage == 0 && b.Params.Delay <= 0f && b.Enabled(ctx):
                    Shots(ctx, b, progress, marks);
                    break;
                case Barrage again when a.Stage == 1 && Drawing(ctx, pattern, out var drawn):
                    Shots(ctx, again, drawn, marks);
                    break;
                case Barrage spiral when a.Stage == 1 && pattern.Def.Id == "eclipse":
                    var wave = NextWave(spiral, world.Tick, a, out var charge);
                    if (wave > 0) Shots(ctx, spiral, charge, marks, wave);
                    break;
                case Pounce leap when a is { Stage: 1, Sub: Pounce.Airborne }:
                    var crash = Pounce.LandingPoint(ctx, a);
                    marks.Add(new(BossMarkKind.Blast, crash, crash, leap.Params.Radius + world.Hero.Radius, Math.Clamp(a.T / MordenBody.Air, 0f, 1f), magic));
                    break;
                case Submerge breach when a is { Stage: 1, Sub: Submerge.Breaching }:
                    if (a.DashLength > 0f) marks.Add(new(BossMarkKind.Dash, e.Pos, Submerge.EndPoint(ctx, a), breach.Params.Body + world.Hero.Radius, 1f, magic));
                    else marks.Add(new(BossMarkKind.Blast, e.Pos, e.Pos, breach.Params.Radius + world.Hero.Radius, 1f, magic));
                    break;
                case Dash { Params.FollowUp.Radius: { } r } slam when a is { Stage: 1, Sub: Dash.WindingUp }:
                    var fall = slam.LandingPoint(ctx, a);
                    marks.Add(new(BossMarkKind.Blast, fall, fall, r + world.Hero.Radius,
                        Math.Clamp(a.T / slam.Params.FollowUpTime, 0f, 1f), magic));
                    break;
                case Dash { Params: { TurnDegrees: > 0, EndSlam: null } } moving when a is { Stage: 1, Sub: 1, Hit: false }:
                    var ahead = moving.EndPoint(ctx, e.Pos, a.Dir, a.T);
                    if (Vector2.DistanceSquared(e.Pos, ahead) > e.Radius * e.Radius)
                        marks.Add(new(BossMarkKind.Dash, e.Pos, ahead, ctx.Contact + DashBody.Slack, decided, magic));
                    break;
                case Dash dash when a.Stage == 0 || (a.Sub == 0 && a.Count > 0 && dash.Params.ChainPause > 0f):
                    if (a.Stage == 1) progress = Math.Clamp(a.T / dash.Params.ChainPause, 0f, 1f);
                    var end = dash.EndPoint(ctx, e.Pos, a.Dir);
                    if (end != e.Pos) marks.Add(new(BossMarkKind.Dash, e.Pos, end, ctx.Contact + DashBody.Slack, progress * decided, magic));
                    break;
            }
        }
    }

    // 채워진 부채꼴 대신 외곽과 두 끝만 긋는다. 출발점부터 빛이 한 바퀴의 절반을 훑는다.
    private static void Sweep(in EnemyCtx ctx, Tendril lash, Vector2 forward, float progress, List<BossMark> marks)
    {
        const int steps = 36;
        var magic = MagicOf(ctx.Self);
        var origin = ctx.Self.Pos;
        var previous = origin;
        Span<Vector2> path = stackalloc Vector2[Tendril.Segments + 1];
        for (int i = 0; i <= steps; i++)
        {
            float u = (float)i / steps;
            int count = lash.Ray(ctx.World.Nav, origin, forward, u, path);
            var end = path[count - 1];
            if (count == path.Length)
                end += (end - origin) / lash.Reach * (lash.Radius + ctx.World.Hero.Radius);
            if (i == 0 || i == steps)
                marks.Add(new(BossMarkKind.Wall, origin, end, 3f, progress, magic));
            if (i > 0 && Vector2.DistanceSquared(previous, end) < 48f * 48f)
            {
                float pulse = Math.Clamp(1f - MathF.Abs(progress - u) * 8f, 0f, 1f);
                marks.Add(new(BossMarkKind.Wall, previous, end, 4f + pulse * 4f, .35f + .35f * progress + .3f * pulse, magic));
            }
            previous = end;
        }
    }

    private static void Shots(in EnemyCtx ctx, Barrage b, float progress, List<BossMark> marks, int wave = 0)
    {
        var p = b.Params;
        var angle = b.WaveAngle(ctx, wave > 0 || p.LockAim || p.CommitOnWarning || b.LockBeforeRelease ? ctx.Self.Action.Dir : ctx.DirToHero, wave);
        var nav = ctx.World.Nav;
        var magic = p.Projectile.Id == RotAcidMotion.GlobId ? WarningMagic.Bile : MagicOf(ctx.Self);
        if (p.Shape == BarrageShape.Wall)
        {
            // 빈틈은 첫 발사 틱에 뽑는다. 미리 통로를 암시하지 않고 탄이 생길 선만 밝힌다.
            if (p.Wall is not { } wall) return;
            var dir = MathX.FromAngle(angle);
            var center = ctx.HeroPos - dir * wall.Distance;
            var side = new Vector2(-dir.Y, dir.X);
            var spacing = MathF.Max(1f, wall.Spacing);
            var half = MathF.Floor(wall.Width / spacing) * spacing * 0.5f;
            var left = Reach(nav, center, -side, half);
            var right = Reach(nav, center, side, half);
            if (left + right > 0f) marks.Add(new(BossMarkKind.Wall, center - side * left, center + side * right, 4f, progress, magic));
            return;
        }

        var dist = p.CommitOnWarning ? Vector2.Distance(ctx.Self.Pos, ctx.Self.Action.Point) : ctx.DistToHero;
        var ring = p.Shape == BarrageShape.Ring;
        for (var i = 0; i < Math.Max(1, p.Count); i++)
        {
            var dir = b.ShotDirection(angle, i);
            var from = ctx.Self.Pos + dir * ctx.Self.Radius;
            if (!EnemyShots.CanSpawn(ctx.World, from)) continue;
            var range = b.ShotRange(dist, i);
            var length = range > 0f ? range : p.Projectile.Def.Range ?? 82f;
            if (!p.LockAim) length = MathF.Min(ring && wave == 0 ? 32f : 82f, length);
            if (p.Projectile.Def.BlockedByObstacles) length = Reach(nav, from, dir, length);
            if (length < 4f) continue;
            if (p.LockAim)
                marks.Add(new(p.Projectile.Id == LanceId ? BossMarkKind.Lance : BossMarkKind.Dash, from, from + dir * length,
                    p.Projectile.Def.Radius + (p.Projectile.Def.HeroHitRadius ?? ctx.World.Hero.Radius), progress, magic));
            else
                marks.Add(new(BossMarkKind.Shot, from, from + dir * length, ring ? 2.8f : 3.6f, progress, magic));
        }
    }

    private static float Reach(INavWorld? nav, Vector2 from, Vector2 dir, float distance)
    {
        if (nav is null) return distance;
        var end = from + dir * distance;
        if (nav.IsInsideMap(end) && nav.ProjectileLineClear(from, end)) return distance;
        var lo = 0f;
        while (distance - lo > 1f)
        {
            var mid = (lo + distance) * 0.5f;
            end = from + dir * mid;
            if (nav.IsInsideMap(end) && nav.ProjectileLineClear(from, end)) lo = mid;
            else distance = mid;
        }
        return lo;
    }
}
