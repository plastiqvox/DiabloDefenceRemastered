using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Director;

namespace DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

public sealed record VomitParams
{
    /// <summary>쏟아지는 줄기에 닿았을 때의 피해. 한 번 토하는 동안 한 번만 맞는다.</summary>
    public required float Damage { get; init; }
    public float Knockback { get; init; } = 20f;
    /// <summary>줄기가 떨어지는 거리의 [최소, 최대](px). 그 사이에서는 겨눈 자리까지 뻗는다.</summary>
    public float[] Reach { get; init; } = [80f, 510f];
    /// <summary>줄기의 반경(px).</summary>
    public float Width { get; init; } = 13f;
    /// <summary>겨눈 자리 둘레로 흩어지는 폭(px).</summary>
    public float Spread { get; init; } = 20f;
    /// <summary>토하는 동안 겨눈 자리가 주인공을 따라가는 빠르기(px/s). 걸음(80)보다 빠르고 달리기(148)보다 느리다.</summary>
    public float Follow { get; init; } = 135f;
    /// <summary>줄기가 떨어진 자리에 고이는 장판 하나.</summary>
    public required GroundHazardParams Pool { get; init; }
    /// <summary>있으면 줄기에 알이 섞여 나온다.</summary>
    public VomitEggsParams? Eggs { get; init; }
}

/// <summary>토사물에 섞여 나온 알. 장판에 떨어져 <see cref="Rest"/> 동안 그 독물을 먹고 자란 뒤 <see cref="Hatch"/> 동안 깬다. 그 전에 터뜨리면 벌레가 나오지 않는다(시간은 초).</summary>
public sealed record VomitEggsParams
{
    public required DefRef<EnemyDef> Enemy { get; init; }
    public int Count { get; init; } = 8;
    /// <summary>이 보스가 부른 같은 적의 동시 상한.</summary>
    public int AliveCap { get; init; } = 16;
    public float Rest { get; init; } = 1.5f;
    public float RestJitter { get; init; } = 0.6f;
    public float Hatch { get; init; } = 0.7f;
}

/// <summary>
/// 한 번 토하는 줄기의 길. 판정과 그림이 같이 쓴다. 시각은 입에서 나오기 시작한 뒤 초다.
/// <paramref name="Aims"/> 는 토한 틱마다 겨눈 자리이고 <paramref name="Known"/> 개까지 정해져 있다. 이미 날아가는 것은 나올 때 겨눈 자리로 떨어진다.
/// </summary>
public readonly record struct VomitPath(Vector2 Pos, Vector2 Front, float Scale, float Near, float Far, float Spread, float Turn, Vector2[] Aims, int Known)
{
    /// <summary><paramref name="t"/> 초에 겨눈 자리.</summary>
    public Vector2 Aim(float t)
    {
        float x = Math.Clamp(t / World.Dt, 0f, Known - 1);
        int i = Math.Min((int)x, Math.Max(0, Known - 2));
        return Vector2.Lerp(Aims[i], Aims[Math.Min(i + 1, Known - 1)], x - i);
    }

    /// <summary><paramref name="t"/> 초에 몸이 향한 쪽.</summary>
    public Vector2 Dir(float t) => MathX.NormalizeOr(Aim(t) - Pos, Front);

    // 겨눈 자리까지의 바닥. 눌려 보이는 세로를 펴서 잰다.
    private Vector2 Gap(float t)
    {
        var aim = Aim(t);
        return new(aim.X - Pos.X, (aim.Y - Pos.Y) * MordenBody.Depth);
    }

    /// <summary><paramref name="t"/> 초에 입에서 나온 것이 바닥에 떨어지기까지 걸리는 시간.</summary>
    public float Flight(float t) => MordenBody.Flight(Math.Clamp(Gap(t).Length(), Near, Far));

    /// <summary>입에서 마지막으로 나온 것이 떨어지는 때.</summary>
    public float End => MordenBody.Pour + Flight(MordenBody.Pour);

    /// <summary><paramref name="t"/> 초에 입에서 나온 것이 떨어지는 자리. 벽을 넘지 않는다.</summary>
    public Vector2 Land(INavWorld nav, float t)
    {
        var gap = Gap(t);
        float length = gap.Length(), u = Math.Clamp(t / MordenBody.Pour, 0f, 1f);
        var front = length > 1f ? gap / length : Vector2.Normalize(new Vector2(Front.X, Front.Y * MordenBody.Depth));
        // 겨눈 자리 둘레로 비틀거리며 쏟는다. 울컥일 때마다 멀리 나갔다가 짧아져 고른 모양이 되지 않는다.
        float reach = Math.Clamp(length, Near, Far) + Spread * (.55f * MathF.Sin(12.6f * u + 2.1f * Turn) + .25f * MathF.Sin(29f * u + Turn));
        // 가까이 토할 때 넓게 흔들면 짧은 줄기가 접혀 보인다.
        float turn = Spread / MathF.Max(reach, 170f) * (.75f * MathF.Sin(9.8f * u + Turn) + .25f * MathF.Sin(24f * u + 1.7f * Turn));
        float c = MathF.Cos(turn), s = MathF.Sin(turn);
        var at = Pos + new Vector2(front.X * c - front.Y * s, (front.X * s + front.Y * c) / MordenBody.Depth) * reach;
        if (nav.ProjectileLineClear(Pos, at)) return at;
        float open = 0f, shut = 1f;
        for (int i = 0; i < 6; i++)
        {
            float mid = (open + shut) * .5f;
            if (nav.ProjectileLineClear(Pos, Vector2.Lerp(Pos, at, mid))) open = mid;
            else shut = mid;
        }
        return Vector2.Lerp(Pos, at, open * .94f);
    }

    /// <summary>입 바로 아래의 바닥과 입의 높이. 방향은 그림의 여덟 방향이 아니라 실제로 겨눈 쪽이다.</summary>
    public Vector2 Mouth(float t, out float height) => Pos + MordenBody.Mouth(t, Scale, Dir(t), drawn: false, out height);

    /// <summary><paramref name="t"/> 초에 나온 것이 <paramref name="air"/> 초 날아간 자리와 높이.</summary>
    public Vector2 At(INavWorld nav, float t, float air, out float height)
    {
        var mouth = Mouth(t, out float top);
        float flight = Flight(t);
        height = Height(top, air, flight);
        return Vector2.Lerp(mouth, Land(nav, t), air / flight);
    }

    /// <summary><paramref name="top"/> 에서 나와 <paramref name="flight"/> 초 만에 바닥에 닿는 것의 높이.</summary>
    public static float Height(float top, float air, float flight) => top + air * (Lift(top, flight) - .5f * Pull(top, flight) * air);

    /// <summary>입에서 나올 때 위로 솟는 빠르기.</summary>
    public static float Lift(float top, float flight) => .5f * Pull(top, flight) * flight - top / flight;

    /// <summary>떨어지는 세기. 오래 나는 것은 여리게 당겨 입에서 머리 위로 솟구치지 않게 한다.</summary>
    public static float Pull(float top, float flight)
    {
        const float rise = 18f;
        float s = (MathF.Sqrt(2f * rise) + MathF.Sqrt(2f * (top + rise))) / flight;
        return MathF.Min(RotAcidMotion.Gravity, s * s);
    }
}

/// <summary>
/// 토하기(2026-12-25 사용자 "독장판 깔 때 입에서 토하는 게 독장판이 깔리는 걸로", "2페이지는 알까지 같이 토해내고 거기서 벌레가 자라는 걸로").
/// 입에서 이어진 줄기가 주인공에게 쏟아지고("토사물 주인공을 향하게") 떨어진 자리마다 장판이 고인다. 줄기는 그려진 자리에서 맞는다.
/// 토하는 동안 몸을 돌려 주인공을 따라가지만 달리는 것보다 느리고, 나온 뒤 거리에 따라 0.5~1.1초를 날아온다(2026-12-31 사용자 "도달하는 속도를 줄여줘"). 멈춰 있으면 맞고 달리거나 구르면 줄기가 뒤에 떨어진다.
/// 탄막은 섞지 않는다("독장판이랑 독방울 탄막을 동시에 하진 말고"). 장판이 마르기 전에는 탄막 패턴도 시작하지 않는다(<see cref="Drying"/>).
/// </summary>
public sealed class Vomit(VomitParams p) : IEnemyAction, IDamageInfo
{
    private const float Walk = 80f;   // 앞질러 겨누는 것은 걷는 몫까지만이다

    public VomitParams Params => p;
    public float? BaseDamage => p.Damage;
    public float? AreaRadius => null;
    public bool MultiTick => true;

    /// <summary>지금까지 겨눈 자리로 만든 줄기의 길. 아직 토하지 않았으면 <c>null</c>.</summary>
    public VomitPath? Path(Enemy e, in ActionState action, int tick)
    {
        if (action.Stage == 0 || e.VomitAims is not { } aims) return null;
        return new(e.Pos, action.Dir, e.Def.Scale, p.Reach[0], p.Reach[1], p.Spread, MathF.Tau * StableHash.ToUnit(StableHash.Of(e.Id.Key, (uint)action.BeginTick)),
                   aims, Math.Clamp(tick - action.BeginTick + 1, 1, aims.Length));
    }

    /// <summary>깔아 둔 독물이 <paramref name="after"/>초 뒤에도 남아 있는가.</summary>
    internal static bool Drying(in EnemyCtx ctx, float after)
    {
        foreach (var pool in ctx.World.Hazards.Items)
            if (!pool.Removed && pool.Owner == ctx.Self.Id && pool.TimeLeft > after) return true;
        return false;
    }

    /// <summary>살아 있는 벌레가 한 번에 토하는 수보다 적으면 알을 또 토하고 싶어 한다.</summary>
    internal bool Hungry(in EnemyCtx ctx) => p.Eggs is { } eggs && Alive(ctx, eggs) < eggs.Count;

    private static int Alive(in EnemyCtx ctx, VomitEggsParams eggs)
    {
        int n = 0;
        foreach (var e in ctx.World.Enemies.Items)
            if (e.IsAlive && e.Summoner == ctx.Self.Id && e.Def.Id == eggs.Enemy.Id) n++;
        return n;
    }

    /// <summary>줄기가 날아가는 동안 주인공이 걸어갈 몫. 걷기만 해서는 벗어나지 못하고, 달리면 여전히 뒤에 떨어진다.</summary>
    private static Vector2 Lead(in EnemyCtx ctx)
    {
        if (ctx.Decoy is not null) return Vector2.Zero;
        var pace = ctx.World.Hero.Vel;
        var gap = ctx.HeroPos - ctx.Self.Pos;
        float speed = pace.Length(), ahead = MordenBody.Flight(new Vector2(gap.X, gap.Y * MordenBody.Depth).Length());
        return speed > Walk ? pace * (Walk * ahead / speed) : pace * ahead;
    }

    public void Begin(in EnemyCtx ctx, ref ActionState action)
    {
        action.Hit = false;
        action.Count = 0;   // 고인 장판의 수
        // 앞서 토한 줄기를 아직 그리고 있을 수 있어 새로 만든다.
        ctx.Self.VomitAims = new Vector2[MathX.SecondsToTicks(MordenBody.Pour, World.Dt) + 1];
        Array.Fill(ctx.Self.VomitAims, ctx.World.Nav.ProjectileLineClear(ctx.Self.Pos, ctx.HeroPos) ? ctx.HeroPos + Lead(ctx) : action.Point);
        ctx.World.Presentation.Cue(new CueEvent(ctx.Tick, CueKind.MordenPour, ctx.Self.Pos, ctx.Self.Def, ctx.Self.Id));
    }

    public ActionStatus Tick(in EnemyCtx ctx, ref ActionState action)
    {
        int tick = ctx.Tick - action.BeginTick;
        float now = tick * ctx.Dt, before = (tick - 1) * ctx.Dt;   // 앞 틱의 now 와 같은 식이라야 경계에서 두 번 세지 않는다
        if (ctx.Self.VomitAims is { } aims && tick > 0 && tick < aims.Length)
        {
            var gap = ctx.HeroPos + Lead(ctx) - aims[tick - 1];
            // 바짝 붙어 돌면 몸이 다 따라 돌지 못한다. 줄기가 짧을수록 겨눈 자리도 느리게 옮긴다.
            float far = gap.Length(), step = MathF.Min(p.Follow, Vector2.Distance(aims[tick - 1], ctx.Self.Pos)) * ctx.Dt;
            var aim = !ctx.World.Nav.ProjectileLineClear(ctx.Self.Pos, ctx.HeroPos) ? aims[tick - 1] : far <= step ? aims[tick - 1] + gap : aims[tick - 1] + gap * (step / far);
            // 그림은 다음 틱을 앞질러 읽는다. 아직 겨누지 않은 틱도 지금 자리로 채워 둔다.
            Array.Fill(aims, aim, tick, aims.Length - tick);
            action.Dir = ctx.Self.Facing = MathX.NormalizeOr(aim - ctx.Self.Pos, action.Dir);
        }
        if (Path(ctx.Self, action, ctx.Tick) is not { } path) return ActionStatus.Done;
        for (int pools = p.Pool.Cap; action.Count < pools; action.Count++)
        {
            float t = MordenBody.Pour * (action.Count + .5f) / pools;
            if (now < t + path.Flight(t)) break;
            Puddle(ctx, path.Land(ctx.World.Nav, t), action.Count);
        }
        if (p.Eggs is { } eggs)
            for (int i = 0; i < eggs.Count; i++)
            {
                float t = MordenBody.Pour * (i + .5f) / eggs.Count;
                if (Crosses(before, now, t)) Lay(ctx, path, eggs, t);
            }
        if (!action.Hit && Touches(ctx, path, now))
        {
            action.Hit = true;
            FistBlow.Hurt(ctx, ctx.FinalDamage(p.Damage), ctx.DirToHero, p.Knockback);
        }
        return now >= path.End ? ActionStatus.Done : ActionStatus.Running;
    }

    private static bool Crosses(float before, float now, float at) => before < at && at <= now;

    private bool Touches(in EnemyCtx ctx, in VomitPath path, float now)
    {
        const int steps = 24;
        const float tall = 78f;   // 주인공 키(MordenBody 의 주먹 판정과 같다)
        float body = ctx.Decoy is { } decoy ? decoy.Radius * .5f : ctx.World.Hero.Radius;
        for (int k = 0; k <= steps; k++)
        {
            float air = MordenBody.Late * k / steps, t = now - air;
            if (t < 0f || t > MordenBody.Pour || air > path.Flight(t)) continue;
            var at = path.At(ctx.World.Nav, t, air, out float height);
            if (height < tall && MordenBody.Within(at, p.Width, ctx.HeroPos, body)) return ctx.World.Nav.ProjectileLineClear(ctx.Self.Pos, ctx.HeroPos);
        }
        return false;
    }

    private void Puddle(in EnemyCtx ctx, Vector2 at, int i)
    {
        float size = .86f + .3f * StableHash.ToUnit(StableHash.Of(ctx.Self.Id.Key, (uint)ctx.Tick, (uint)i));
        ctx.World.Spawner.SpawnHazard(new HazardSpawn(p.Pool.Effect, at, p.Pool.Radius * size, p.Pool.Duration, p.Pool.Tick, ctx.FinalDamage(p.Pool.Damage),
                                                      Faction.Enemy, ctx.Self.Id, CapGroup: p.Pool.CapGroup, Cap: p.Pool.Cap));
    }

    private static void Lay(in EnemyCtx ctx, in VomitPath path, VomitEggsParams p, float t)
    {
        var w = ctx.World;
        var self = ctx.Self;
        if (!p.Enemy.IsBound || Alive(ctx, p) >= p.AliveCap || SpawnGate.Reserve(w, SpawnSource.Summon, 1) < 1) return;
        var def = p.Enemy.Def;
        var wish = path.Land(w.Nav, t) + MathX.FromAngle(ctx.Rng.Angle()) * ctx.Rng.Range(6f, 34f);
        var reach = new Nav.PlaceReach(self.Pos, w.Defs.Rules.Spawn?.PathDetour ?? 1.5f);
        if (!EnemyPlacement.TryPlace(w.Nav, self.Pos, wish, EnemyFactory.BodyRadius(w, def, EnemyRank.Normal), reach, out var pos)) return;
        var e = EnemyFactory.Create(w, def, EnemyRank.Normal, [], pos, new SpawnContext(SpawnSource.Summon, self.Id), LifeState.Emerging);
        e.Summoner = self.Id;
        var mouth = path.Mouth(t, out float height);
        int land = w.Tick + MathX.SecondsToTicks(path.Flight(t), World.Dt);
        int hatch = land + MathX.SecondsToTicks(p.Rest + ctx.Rng.Range(0f, p.RestJitter), World.Dt);
        e.Egg = new EggClock(mouth, w.Tick, land, hatch, height);
        e.WakeTick = hatch + MathX.SecondsToTicks(p.Hatch, World.Dt);
        if (t < MordenBody.Pour / p.Count) w.Presentation.Cue(new CueEvent(w.Tick, CueKind.LarvaSpawn, self.Pos, def, e.Id));
    }
}
