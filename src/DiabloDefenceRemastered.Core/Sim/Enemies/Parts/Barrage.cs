namespace DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

// 탄막 동작 barrage (설계서 6.20 ①, 기획 9.5 "보스전 = 탄막 액션"·38.1, 13.3). 고리·나선·노린 연사·빈틈 벽·속도 섞기·바닥액이 모두 이 동작 하나의 쓰임이다.

/// <summary>탄막 모양: <c>ring</c> 사방 등간격 · <c>fan</c> <c>arc</c> 안 등간격(1발이면 가운데) · <c>wall</c> 주인공 앞에서 밀려오는 줄.</summary>
public enum BarrageShape : byte { Ring, Fan, Wall }

/// <summary>기준 방향: <c>hero</c> 주인공 쪽 · <c>facing</c> 바라보는 쪽 · <c>fixed</c> 화면 남(0°)에서 <c>angle</c>.</summary>
public enum BarrageAim : byte { Hero, Facing, Fixed }

/// <summary>빈틈 벽 <c>{ "distance", "width", "spacing", "gap", "gap_range", "gap_shift" }</c>.</summary>
public sealed record BarrageWallParams
{
    /// <summary>주인공에서 보스 쪽으로 줄까지(px).</summary>
    public float Distance { get; init; } = 260f;
    public float Width { get; init; } = 560f;
    public float Spacing { get; init; } = 24f;
    /// <summary>빈 탄 수(빈틈 가운데에 가장 가까운 탄부터).</summary>
    public int Gap { get; init; } = 3;
    /// <summary>첫 빈틈 가운데의 가로 범위(±px).</summary>
    public float GapRange { get; init; } = 160f;
    /// <summary>다음 파도 빈틈 이동 한도(±px).</summary>
    public float GapShift { get; init; } = 100f;
}

public sealed record BarrageParams
{
    public bool RequiresTendril { get; init; }
    public bool Rupture { get; init; }
    public BarrageShape Shape { get; init; }
    public required DefRef<ProjectileDef> Projectile { get; init; }
    /// <summary>파도 하나의 발 수(<c>ring</c>·<c>fan</c>). <c>wall</c> 은 폭/간격이 정한다.</summary>
    public int Count { get; init; } = 1;
    /// <summary><c>fan</c> 의 전체 퍼짐각(도).</summary>
    public float Arc { get; init; }
    /// <summary>0 이면 정의 속도.</summary>
    public float Speed { get; init; }
    /// <summary>기본 피해(null = 그 적의 damage).</summary>
    public float? Damage { get; init; }
    public BarrageAim Aim { get; init; } = BarrageAim.Hero;
    public bool LockAim { get; init; }
    /// <summary>시야 안에서 예고한 탄막은 마지막으로 보인 지점에 발사하고, 남은 파도도 그 방향으로 마저 쏟는다.</summary>
    public bool CommitOnWarning { get; init; }
    /// <summary>단독 탄막 준비·연사 중 주인공이 최소 사거리 안에 들어오면 물러난다.</summary>
    public bool KeepDistance { get; init; }
    /// <summary>기준에 더하는 각(도).</summary>
    public float Angle { get; init; }
    /// <summary>기준에 더하는 각(도) — "빈틈 조준"(고리16 = 11.25) 용 이름.</summary>
    public float Offset { get; init; }
    public int Waves { get; init; } = 1;
    /// <summary>파도 간격(초).</summary>
    public float Interval { get; init; }
    /// <summary>첫 파도를 늦추는 시간(초). 한 패턴의 여러 탄막을 엇갈려 낸다. 예고에는 늦지 않은 탄막만 보인다.</summary>
    public float Delay { get; init; }
    /// <summary>파도 k 에 더하는 각 = k × turn(도, 나선).</summary>
    public float Turn { get; init; }
    /// <summary>참이면 파도마다 그 틱의 주인공 쪽(노린 연사).</summary>
    public bool Reaim { get; init; }
    /// <summary>부채·고리의 i번째 탄 사거리 = 주인공까지 × (a + (b − a) × i/(n − 1)), [40, 정의 사거리]로 자름.</summary>
    public float[]? RangeToHero { get; init; }
    /// <summary>마지막 파도 뒤 자세를 되찾는 시간(초). 이동도 다음 공격도 하지 않는 빈틈이다.</summary>
    public float Recovery { get; init; }
    public BarrageWallParams? Wall { get; init; }
}

/// <summary>
/// 탄막(6.20 ①). 파도 k(0부터)는 <c>ActionState.BeginTick + round((delay + k × interval) / Dt)</c> 틱에 나간다 — 상태를 들고 다니지 않으므로 한 패턴의 여러 <c>barrage</c> 가
/// 같은 <see cref="ActionState"/> 로 함께 돈다. <see cref="Begin"/> 이 그 틱까지 차례가 된 파도(<c>delay</c> 가 없으면 파도 0), <see cref="Tick"/> 이 그 틱이 차례인 파도를 낸다(한 틱에 둘 이상이면 차례로).
/// 각 = 기준(<c>reaim</c> 이면 그 파도 틱의 주인공 쪽, 아니면 <c>ActionState.Dir</c>) + <c>angle</c> + <c>offset</c> + k × <c>turn</c>.
/// 고리·부채는 보스 발 + 방향 × 몸 반경에서, 벽은 주인공(첫 파도 틱, <c>ActionState.From</c>) − 기준 × distance 를 가운데로 한 수직 줄에서 나온다.
/// 벽 빈틈: 파도 0 = <c>World.Rng.Ai</c> 로 [−gap_range, gap_range], 다음은 앞 빈틈(<c>ActionState.Point.X</c>) ± gap_shift 를 그 범위로 자름. 맵 밖·길 막힌 벽 탄은 빠진다.
/// 어느 모양이든 주인공 발에서 <c>rules.enemies.barrage.spawn_clear</c> 안의 탄은 빠진다(<see cref="EnemyShots.FireClear"/>).
/// </summary>
public sealed class Barrage(BarrageParams p) : IEnemyAction, IDamageInfo
{
    /// <summary>바닥액 사거리 하한(px, 기획 9.4).</summary>
    public const float MinRange = 40f;

    public BarrageParams Params => p;
    // 거리를 벌리는 단발 부채 사격은 발사 직전 방향을 고정하되 시야 검사는 유지한다.
    public bool LockBeforeRelease => p.KeepDistance && !p.Reaim && p.Shape == BarrageShape.Fan;
    public bool Enabled(in EnemyCtx ctx) => (!p.RequiresTendril || !ctx.Self.TendrilBroken) &&
        (!p.Rupture || ctx.SeenClearly);
    public float? BaseDamage => p.Damage;
    public float? AreaRadius => null;
    public bool MultiTick => p.Waves > 1 || p.Delay > 0f || p.Recovery > 0f;
    /// <summary>다 쏘고 자세를 되찾는 중인지.</summary>
    public bool Recovering(in ActionState action, int tick) => p.Recovery > 0f && action.Stage == 1 && tick - action.BeginTick > WaveOffset(Math.Max(1, p.Waves) - 1);

    /// <summary>뿌린 탄이 <paramref name="after"/>초 뒤에도 날고 있는가.</summary>
    internal static bool Flying(in EnemyCtx ctx, float after)
    {
        foreach (var shot in ctx.World.Projectiles.Items)
            if (!shot.Removed && shot.Owner == ctx.Self.Id && shot.RangeLeft > shot.Vel.Length() * after) return true;
        return false;
    }

    /// <summary>파도 k 의 틱 오프셋(BeginTick 부터).</summary>
    public int WaveOffset(int k) => (int)MathF.Round((p.Delay + k * p.Interval) / World.Dt, MidpointRounding.AwayFromZero);

    public void Begin(in EnemyCtx ctx, ref ActionState action)
    {
        if (p.Rupture)
        {
            ctx.Self.RuptureTick = ctx.Tick;
            ctx.World.Presentation.Cue(new CueEvent(ctx.Tick, CueKind.BellyRupture, ctx.Self.Pos, ctx.Self.Def, ctx.Self.Id));
        }
        if (p.Shape == BarrageShape.Wall) action.From = ctx.HeroPos;
        for (var k = 0; k < Math.Max(1, p.Waves); k++)
            if (WaveOffset(k) <= 0) Wave(ctx, ref action, k);
    }

    public ActionStatus Tick(in EnemyCtx ctx, ref ActionState action)
    {
        var since = ctx.Tick - action.BeginTick;
        var waves = Math.Max(1, p.Waves);
        for (var k = 0; k < waves; k++)
        {
            var at = WaveOffset(k);
            if (at > 0 && at == since) Wave(ctx, ref action, k);
        }
        return since >= WaveOffset(waves - 1) + MathX.SecondsToTicks(p.Recovery, World.Dt) ? ActionStatus.Done : ActionStatus.Running;
    }

    // 첫 파도의 예고도 발사와 같은 조준·오프셋·사거리를 사용한다.
    public float WaveAngle(in EnemyCtx ctx, Vector2 aim, int k)
    {
        var baseDir = p.Aim switch
        {
            BarrageAim.Facing => ctx.Self.Facing,
            BarrageAim.Fixed => new Vector2(0f, 1f),
            _ => p.Reaim ? ctx.DirToHero : MathX.NormalizeOr(aim, ctx.DirToHero),
        };
        return MathF.Atan2(baseDir.Y, baseDir.X) + (p.Angle + p.Offset + k * p.Turn) * MathX.DegToRad;
    }

    public Vector2 ShotDirection(float angle, int i)
    {
        var n = Math.Max(1, p.Count);
        if (p.Shape == BarrageShape.Ring) return MathX.FromAngle(angle + MathF.Tau * i / n);
        var arc = p.Arc * MathX.DegToRad;
        return MathX.FromAngle(n == 1 ? angle : angle - arc * 0.5f + arc * i / (n - 1));
    }

    internal float ShotRange(float dist, int i)
    {
        if (p.Shape == BarrageShape.Wall || p.RangeToHero is not { Length: 2 } rh) return 0f;
        var n = Math.Max(1, p.Count);
        var mul = n == 1 ? (rh[0] + rh[1]) * 0.5f : rh[0] + (rh[1] - rh[0]) * i / (n - 1);
        return Math.Clamp(dist * mul, MinRange, p.Projectile.Def.Range ?? float.MaxValue);
    }

    private void Wave(in EnemyCtx ctx, ref ActionState action, int k)
    {
        // 재조준 연사는 매번 시야를 확인한다. 첫 발은 이벤트 프레임에서 확인했다.
        if (!Enabled(ctx) || (WaveOffset(k) > 0 && action.SightGated && !ctx.ShotOpen)) return;
        var self = ctx.Self;
        var def = p.Projectile.Def;
        var damage = ctx.FinalDamage(p.Damage);
        var angle = WaveAngle(ctx, action.Dir, k);
        var fired = 0;
        switch (p.Shape)
        {
            case BarrageShape.Ring:
            case BarrageShape.Fan:
            {
                var n = Math.Max(1, p.Count);
                var dist = p.CommitOnWarning ? Vector2.Distance(self.Pos, action.Point) : ctx.DistToHero;
                for (var i = 0; i < n; i++)
                {
                    var dir = ShotDirection(angle, i);
                    var range = ShotRange(dist, i);
                    fired += EnemyShots.FireClear(ctx, def, self.Pos + dir * self.Radius, dir, damage, action.SightGated || p.Rupture, p.Speed, range) ? 1 : 0;
                }
                break;
            }
            case BarrageShape.Wall when p.Wall is { } wall:
                fired = WallWave(ctx, ref action, k, wall, MathX.FromAngle(angle), def, damage);
                break;
        }
        if (fired == 0) return;
        // 실제로 발사한 파도만 기록한다.
        if (self.Def.Id == "rotfeast" && !p.Rupture && def.Id is "pj_rot_shot" or "pj_rot_glob")
            self.Beat = new(BodyCue.Spray, ctx.Tick, self.Facing);
        // 같은 불화살도 연사와 일제 사격을 구별한다. 막혀서 한 발도 안 나간 파도는 위에서 걸렀다.
        var pattern = self.Def.Id == "blackash" && action.Active && self.Kit.Part(self.PhaseIdx, action.PartIndex) is PatternAbility part ? part.Def.Id : null;
        EnemyShots.Cue(ctx, def, pattern);
    }

    /// <summary>벽 한 파도: 가운데 C = 주인공(첫 파도 틱) − 기준 × distance, 수직 줄에 spacing 간격, 빈틈 가운데에 가까운 gap 발을 뺌.</summary>
    private int WallWave(in EnemyCtx ctx, ref ActionState action, int k, BarrageWallParams wall, Vector2 dir, ProjectileDef def, int damage)
    {
        var rng = ctx.Rng;
        var gap = k == 0
            ? rng.Range(-wall.GapRange, wall.GapRange)
            : Math.Clamp(action.Point.X + rng.Range(-wall.GapShift, wall.GapShift), -wall.GapRange, wall.GapRange);
        action.Point = new Vector2(gap, action.Point.Y);
        var center = action.From - dir * wall.Distance;
        var perp = new Vector2(-dir.Y, dir.X);
        var spacing = MathF.Max(1f, wall.Spacing);
        var count = (int)MathF.Floor(wall.Width / spacing) + 1;
        var half = (count - 1) * spacing * 0.5f;
        // 빈틈 가운데에 가장 가까운 gap 발: 가로 자리 j × spacing − half 와 gap 의 거리 순(같으면 작은 j)
        var skipFrom = (int)MathF.Round((gap + half) / spacing - (wall.Gap - 1) * 0.5f, MidpointRounding.AwayFromZero);
        skipFrom = Math.Clamp(skipFrom, 0, Math.Max(0, count - wall.Gap));
        var nav = ctx.World.Nav;
        var fired = 0;
        for (var j = 0; j < count; j++)
        {
            if (j >= skipFrom && j < skipFrom + wall.Gap) continue;
            var pos = center + perp * (j * spacing - half);
            if (nav is not null && (!nav.IsInsideMap(pos) || !nav.ProjectileLineClear(center, pos))) continue;
            fired += EnemyShots.FireClear(ctx, def, pos, dir, damage, action.SightGated, p.Speed, 0f, cue: false) ? 1 : 0;
        }
        return fired;
    }
}
