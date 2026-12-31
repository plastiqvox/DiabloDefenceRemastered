using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Nav;

namespace DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

public sealed record CinderDropParams
{
    public required float Damage { get; init; }
    public float Knockback { get; init; }
    /// <summary>베인 자리가 터질 때 맞는 반경.</summary>
    public float Radius { get; init; } = 92f;
    /// <summary>표적에게서 이만큼 떨어진 곳에 내려선다(px).</summary>
    public float Stand { get; init; } = 46f;
    /// <summary>사라져 있는 시간(초).</summary>
    public float Hide { get; init; } = .5f;
    /// <summary>잇달아 내려찍는 횟수.</summary>
    public int Chain { get; init; } = 1;
    /// <summary>두 번째부터 사라져 있는 시간(초).</summary>
    public float ChainHide { get; init; } = .36f;
    /// <summary>난타와 그 사이 동작의 빠르기. 마지막에 일어서는 동작은 빨라지지 않아 반격할 틈이 줄지 않고, 1보다 느리면 함께 느려진다.</summary>
    public float Pace { get; init; } = 1f;
    /// <summary>마지막에 베인 자리가 터지며 날아가는 검기. 겨눈 쪽을 가운데로 <see cref="FinishArc"/>도에 <see cref="FinishCount"/>갈래.</summary>
    public DefRef<ProjectileDef>? Finish { get; init; }
    public int FinishCount { get; init; } = 3;
    public float FinishArc { get; init; } = 84f;
    public float FinishDamage { get; init; }
    public EffectRef? Impact { get; init; }
    public ShakeDef? Shake { get; init; }
}

/// <summary>
/// 불티로 흩어져 사라졌다가 표적의 머리 위에서 떨어지며 단검으로 난타한다(2026-12-25 사용자 "주인공 쪽으로 순간이동하려고 넣은 거야,
/// 위에서 사라진 후 뛰어내리면서 단검 난타 모션 후 검 베기 이펙트로 데미지"). 칼질 자체는 다치게 하지 않는다. 공중에 남은 베인 자리가 한꺼번에 터질 때만 맞는다.
/// 터질 자리는 떨어지기 시작하는 순간 표적이 선 곳이고 그 뒤로 따라가지 않는다. 난타를 보고 물러나면 벗어나고, 그동안 서 있는 몸은 반격할 틈이 된다.
/// 사라진 동안은 순간이동과 같은 <c>LifeState.Emerging</c> 이라 겨눌 수도 맞힐 수도 없다.
/// </summary>
public sealed class CinderDrop(CinderDropParams p) : IEnemyAction, IDamageInfo
{
    public const byte Rising = 1, Hidden = 2, Dropping = 3, Crouching = 4;
    /// <summary>잇달아 사라질 때 웅크리는 시간과, 터진 뒤 다시 웅크리기까지.</summary>
    public const float Crouch = 6 * IsellaBody.F, Again = 4 * IsellaBody.F;

    public CinderDropParams Params => p;
    public float? BaseDamage => p.Damage;
    public float? AreaRadius => p.Radius;
    public bool MultiTick => true;
    public bool OwnsState => true;

    /// <summary>표적 곁에 내려설 틈이 있는지.</summary>
    public static bool Clear(in EnemyCtx ctx, float stand) => TryPlace(ctx, stand, ctx.DirToHero, out _);
    public bool Clear(in EnemyCtx ctx) => Clear(ctx, p.Stand);

    /// <summary>사라진 지 몇 초인지(<see cref="Hidden"/>). 깨어나기까지 남은 틱에서 거꾸로 센다.</summary>
    public float HiddenFor(Enemy e, int tick) => HideTime(e.Action) - (e.WakeTick - tick) * World.Dt;
    public float HideTime(in ActionState action) => action.Count > 0 ? p.ChainHide : p.Hide;

    private static bool TryPlace(in EnemyCtx ctx, float stand, Vector2 toward, out Vector2 at)
    {
        float heading = MathF.Atan2(toward.Y, toward.X);
        ReadOnlySpan<int> turns = [0, 1, -1, 2, -2, 3, -3, 4];
        foreach (int turn in turns)
        {
            var dir = MathX.FromAngle(heading + turn * MathF.PI / 4f);
            // 바닥의 세로는 눌려 보인다. 위아래로는 조금 더 가까이 선다.
            var wish = ctx.HeroPos - new Vector2(dir.X, dir.Y * .74f) * stand;
            if (PlacementResolver.TryPlace(ctx.World.Nav, ctx.HeroPos, wish, ctx.Self.Radius, out at) && Vector2.DistanceSquared(at, wish) <= 14f * 14f &&
                ctx.World.Nav.ProjectileLineClear(at, ctx.HeroPos)) return true;
        }
        at = ctx.Self.Pos;
        return false;
    }

    public void Begin(in EnemyCtx ctx, ref ActionState action)
    {
        action.Count = 0;
        Vanish(ctx, ref action);
    }

    private void Vanish(in EnemyCtx ctx, ref ActionState action)
    {
        var self = ctx.Self;
        action.Sub = Rising;
        action.T = 0f;
        action.Hit = false;
        action.From = self.Pos;
        action.BeginTick = ctx.Tick;
        self.Intent = MoveIntent.Hold;
        self.InvulnUntilTick = Math.Max(self.InvulnUntilTick, ctx.Tick + MathX.SecondsToTicks(IsellaBody.F + HideTime(action) + IsellaBody.Land / p.Pace, World.Dt) + 1);
        ctx.World.Presentation.Cue(new CueEvent(ctx.Tick, CueKind.IsellaVanish, self.Pos, self.Def, self.Id));
    }

    public ActionStatus Tick(in EnemyCtx ctx, ref ActionState action)
    {
        var self = ctx.Self;
        float before = action.T;
        bool rising = action.Sub == Dropping && action.Hit && action.Count + 1 >= p.Chain;
        action.T += ctx.Dt * (action.Sub is Dropping or Crouching ? rising ? MathF.Min(1f, p.Pace) : p.Pace : 1f);
        self.Intent = MoveIntent.Hold;
        switch (action.Sub)
        {
            case Rising:
                if (action.T + 1e-4f < IsellaBody.F) return ActionStatus.Running;
                self.Vel = Vector2.Zero;
                self.Life = LifeState.Emerging;
                self.WakeTick = self.HiddenUntilTick = ctx.Tick + MathX.SecondsToTicks(HideTime(action), World.Dt);
                action.Sub = Hidden;
                return ActionStatus.Running;
            case Hidden:
                Appear(ctx, ref action);
                return ActionStatus.Running;
            case Crouching:
                if (action.T + 1e-4f < Crouch) return ActionStatus.Running;
                action.Count++;
                Vanish(ctx, ref action);
                return ActionStatus.Running;
        }
        float from = before - IsellaBody.Lead, now = action.T - IsellaBody.Lead;
        foreach (float cut in IsellaBody.CutTimes)
            if (from < cut - .03f && now >= cut - .03f)
                ctx.World.Presentation.Cue(new CueEvent(ctx.Tick, CueKind.IsellaCut, self.Pos, self.Def, self.Id));
        if (before < IsellaBody.Land && action.T >= IsellaBody.Land)
        {
            ctx.World.Presentation.Cue(new CueEvent(ctx.Tick, CueKind.IsellaLand, self.Pos, self.Def, self.Id));
            ctx.World.Presentation.Shake(new ShakeEvent(ctx.Tick, self.PhaseIdx == 0 ? 1.6f : 2.5f, .14f));
        }
        if (from < 0f && now >= -1e-4f && !action.Hit) Burst(ctx, ref action);
        if (action.Count + 1 < p.Chain && now >= Again)
        {
            action.Sub = Crouching;
            action.T = 0f;
            return ActionStatus.Running;
        }
        return now >= IsellaBody.Rise ? ActionStatus.Done : ActionStatus.Running;
    }

    // 잇달아 올 때는 앞에 섰던 자리에서 셋째 몫씩 돌아 매번 다른 쪽에서 내려온다. 두 번뿐이면 반대편이다.
    private Vector2 Around(Vector2 dir) => MathX.FromAngle(MathF.Atan2(dir.Y, dir.X) + MathF.Tau / Math.Clamp(p.Chain, 2, 3));

    // 떨어지기 시작하는 순간 표적이 선 자리를 겨누고 그 뒤로 옮기지 않는다.
    private void Appear(in EnemyCtx ctx, ref ActionState action)
    {
        var self = ctx.Self;
        var toward = action.Count > 0 ? Around(action.Dir) : MathX.NormalizeOr(ctx.HeroPos - self.Pos, action.Dir);
        if (TryPlace(ctx, p.Stand, toward, out var at)) self.Pos = self.PrevPos = at;
        self.Vel = Vector2.Zero;
        action.Dir = MathX.NormalizeOr(ctx.HeroPos - self.Pos, toward);
        action.Point = ctx.HeroPos;
        action.Sub = Dropping;
        action.T = 0f;
        ctx.World.Presentation.Cue(new CueEvent(ctx.Tick, CueKind.IsellaFall, self.Pos, self.Def, self.Id));
        ctx.World.Spawner.SpawnTelegraph(new TelegraphSpawn(null, TelegraphShape.Circle, action.Point, action.Point, p.Radius, IsellaBody.Lead / p.Pace, Faction.Enemy, self.Id));
    }

    private void Burst(in EnemyCtx ctx, ref ActionState action)
    {
        action.Hit = true;
        var w = ctx.World;
        w.Presentation.Cue(new CueEvent(ctx.Tick, CueKind.IsellaBurst, action.Point, ctx.Self.Def, ctx.Self.Id));
        EnemyFx.Effect(w, p.Impact, action.Point, p.Radius, action.Dir);
        if (p.Shake is { } s) w.Presentation.Shake(new ShakeEvent(ctx.Tick, s.Px, s.Duration));
        float body = ctx.Decoy is { } decoy ? decoy.Radius * .5f : w.Hero.Radius;
        bool caught = MordenBody.Within(action.Point, p.Radius, ctx.HeroPos, body) && w.Nav.ProjectileLineClear(ctx.Self.Pos, ctx.HeroPos);
        if (action.Count + 1 >= p.Chain && p.Finish is { } wave) Scatter(ctx, wave.Def, action.Dir, caught);
        if (!caught) return;
        FistBlow.Hurt(ctx, ctx.FinalDamage(p.Damage), MathX.NormalizeOr(ctx.HeroPos - ctx.Self.Pos, action.Dir), p.Knockback);
    }

    // 폭발에 이미 맞은 상대는 같은 순간에 떠난 검기에 다시 맞지 않는다.
    private void Scatter(in EnemyCtx ctx, ProjectileDef wave, Vector2 dir, bool caught)
    {
        var w = ctx.World;
        float heading = MathF.Atan2(dir.Y, dir.X), arc = p.FinishArc * MathX.DegToRad;
        for (int i = 0; i < p.FinishCount; i++)
        {
            float turn = p.FinishCount == 1 ? 0f : arc * ((float)i / (p.FinishCount - 1) - .5f);
            var id = w.Spawner.SpawnProjectile(new EnemyProjectileSpawn(wave, ctx.Self.Pos, MathX.FromAngle(heading + turn), ctx.FinalDamage(p.FinishDamage), ctx.Self.Id, EntityId.Hero));
            if (caught && w.Projectiles.TryGet(id, out var flying)) flying.AddHit(ctx.Decoy?.Id ?? w.Hero.Id);
        }
        EnemyShots.Cue(ctx, wave);
    }
}
