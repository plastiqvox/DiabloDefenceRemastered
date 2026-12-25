using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Nav;

namespace DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

public sealed record CinderSnipeParams
{
    /// <summary>첫 발 뒤에 자리를 옮겨 더 쏘는 횟수.</summary>
    public int Shots { get; init; } = 2;
    /// <summary>사라져 있는 시간(초).</summary>
    public float Hide { get; init; } = .26f;
    /// <summary>나타나서 다시 놓기까지 당기는 시간(초). 첫 발보다 짧지만 조준을 멈추는 시점은 같은 <c>aim_lock_lead</c> 를 쓴다.</summary>
    public float Draw { get; init; } = 10 * IsellaBody.F;
    /// <summary>[최소, 최대] 표적에게서 떨어져 나타나는 거리(px).</summary>
    public float[] Distance { get; init; } = [180f, 250f];
    /// <summary>마지막 발 뒤 무릎을 꿇은 채 일어서기까지의 빈틈(초).</summary>
    public float Recovery { get; init; } = 16 * IsellaBody.F;
}

/// <summary>
/// 저격한 자리에서 불티로 흩어져 표적의 다른 쪽에 나타나 다시 쏜다(2026-12-25 사용자 "차지해서 쏘는 거 2페이지에서는 연속으로", "한 군데만 연속은 아니고 첫 발 이후는 옮겨 가며 쏠 것").
/// 쏘는 것은 같은 패턴에서 이 동작 앞에 적힌 동작들이다. 자리를 옮길 때마다 그대로 되풀이하므로 화살과 길 폭발의 수치를 따로 두지 않는다.
/// 발마다 새 사선을 보여 주고 놓기 전에 조준을 멈춘다. 사라진 동안은 순간이동과 같은 <c>LifeState.Emerging</c> 이다.
/// </summary>
public sealed class CinderSnipe(CinderSnipeParams p) : IEnemyAction
{
    public const byte Loosed = 1, Rising = 2, Hidden = 3, Drawing = 4;
    /// <summary>화살을 놓고 반동이 풀려 흩어지기까지.</summary>
    public const float Recoil = 2 * IsellaBody.F;

    public CinderSnipeParams Params => p;
    public bool MultiTick => true;
    public bool OwnsState => true;

    /// <summary>더 쏠 화살이 남았는지. 없으면 <see cref="Loosed"/> 는 빈틈이다.</summary>
    public bool More(in ActionState action) => action.Count < p.Shots;
    public float HiddenFor(Enemy e, int tick) => p.Hide - (e.WakeTick - tick) * World.Dt;

    /// <summary>다시 당기는 동안의 예고 진행률. 첫 발과 똑같이 조준을 멈추는 순간이 <c>.8</c> 이 되게 나눠 매긴다.</summary>
    public float Progress(float t, float lockLead)
    {
        float locked = MathF.Max(.01f, p.Draw - lockLead);
        return t < locked ? .8f * MathF.Max(0f, t) / locked : MathF.Min(1f, .8f + .2f * (t - locked) / MathF.Max(.01f, p.Draw - locked));
    }

    public void Begin(in EnemyCtx ctx, ref ActionState action)
    {
        action.Count = 0;
        Loose(ctx, ref action);
    }

    private static void Loose(in EnemyCtx ctx, ref ActionState action)
    {
        action.Sub = Loosed;
        action.T = 0f;
        action.BeginTick = ctx.Tick;
        ctx.Self.Intent = MoveIntent.Hold;
        ctx.Self.Vel = Vector2.Zero;
    }

    public ActionStatus Tick(in EnemyCtx ctx, ref ActionState action)
    {
        var self = ctx.Self;
        float before = action.T;
        action.T += ctx.Dt;
        self.Intent = MoveIntent.Hold;
        switch (action.Sub)
        {
            case Loosed:
                if (!More(action)) return action.T + 1e-4f < p.Recovery ? ActionStatus.Running : ActionStatus.Done;
                if (action.T + 1e-4f >= Recoil) Vanish(ctx, ref action);
                return ActionStatus.Running;
            case Rising:
                if (action.T + 1e-4f < IsellaBody.F) return ActionStatus.Running;
                self.Life = LifeState.Emerging;
                self.WakeTick = self.HiddenUntilTick = ctx.Tick + MathX.SecondsToTicks(p.Hide, World.Dt);
                action.Sub = Hidden;
                return ActionStatus.Running;
            case Hidden:
                Appear(ctx, ref action);
                return ActionStatus.Running;
        }
        if (self.Kit.Part(self.PhaseIdx, action.PartIndex) is not PatternAbility pattern) return ActionStatus.Done;
        float locked = p.Draw - pattern.Def.AimLockLead;
        if (before < locked) Aim(ctx, pattern, ref action);
        if (before < locked && action.T >= locked)
            ctx.World.Presentation.Cue(new CueEvent(ctx.Tick, CueKind.IsellaLock, self.Pos, self.Def, self.Id));
        if (action.T + 1e-4f < p.Draw) return ActionStatus.Running;
        action.Count++;
        Loose(ctx, ref action);
        for (int i = 0; i < pattern.Actions.Count && pattern.Actions[i] != this; i++) pattern.Actions[i].Begin(ctx, ref action);
        return ActionStatus.Running;
    }

    private void Vanish(in EnemyCtx ctx, ref ActionState action)
    {
        var self = ctx.Self;
        action.Sub = Rising;
        action.T = 0f;
        action.From = self.Pos;
        action.BeginTick = ctx.Tick;
        action.Point = Place(ctx);
        self.InvulnUntilTick = Math.Max(self.InvulnUntilTick, ctx.Tick + MathX.SecondsToTicks(IsellaBody.F + p.Hide, World.Dt) + 1);
        ctx.World.Presentation.Cue(new CueEvent(ctx.Tick, CueKind.VeilVanish, self.Pos, self.Def, self.Id));
    }

    // 표적을 끼고 옆이나 뒤로 돌아간다. 같은 쪽에서 다시 쏘면 방금 비킨 길로 또 비키면 그만이다.
    private Vector2 Place(in EnemyCtx ctx)
    {
        var self = ctx.Self;
        var away = MathX.NormalizeOr(self.Pos - ctx.HeroPos, new Vector2(0f, -1f));
        float heading = MathF.Atan2(away.Y, away.X), side = ctx.Rng.Range(0f, 1f) < .5f ? -1f : 1f, far = ctx.Rng.Range(p.Distance[0], p.Distance[1]);
        ReadOnlySpan<float> turns = [112f, 142f, 86f, -112f, -142f, -86f, 180f, 58f, -58f];
        for (int ring = 0; ring < 3; ring++)
        {
            float distance = ring switch { 0 => far, 1 => p.Distance[0], _ => p.Distance[0] * .75f };
            foreach (float turn in turns)
            {
                var dir = MathX.FromAngle(heading + side * turn * MathX.DegToRad);
                // 화면은 가로로 길다. 위아래로는 조금 더 가까이 선다.
                var wish = ctx.HeroPos + new Vector2(dir.X, dir.Y * .74f) * distance;
                if (PlacementResolver.TryPlace(ctx.World.Nav, ctx.HeroPos, wish, self.Radius, out var at) && Vector2.DistanceSquared(at, wish) <= 18f * 18f && Sees(ctx, at))
                    return at;
            }
        }
        return self.Pos;
    }

    private static bool Sees(in EnemyCtx ctx, Vector2 at) => ctx.World.Nav.ProjectileLineClear(at, ctx.HeroPos);

    private void Appear(in EnemyCtx ctx, ref ActionState action)
    {
        var self = ctx.Self;
        // 숨은 사이 표적이 벽 뒤로 들어갔으면 보이는 자리를 다시 찾는다.
        self.Pos = self.PrevPos = Sees(ctx, action.Point) ? action.Point : Place(ctx);
        self.Vel = Vector2.Zero;
        action.Sub = Drawing;
        action.T = 0f;
        action.From = default;
        action.BeginTick = ctx.Tick;
        action.Point = ctx.HeroPos;
        action.Dir = MathX.NormalizeOr(ctx.HeroPos - self.Pos, action.Dir);
        ctx.World.Presentation.Cue(new CueEvent(ctx.Tick, CueKind.VeilReturn, self.Pos, self.Def, self.Id));
        ctx.World.Presentation.Cue(new CueEvent(ctx.Tick, CueKind.IsellaDraw, self.Pos, self.Def, self.Id));
        ctx.World.Spawner.SpawnTelegraph(new TelegraphSpawn(null, TelegraphShape.Line, self.Pos, self.Pos + action.Dir * PatternAbility.DefaultLineLength, self.Radius, p.Draw, Faction.Enemy, self.Id));
    }

    private static void Aim(in EnemyCtx ctx, PatternAbility pattern, ref ActionState action)
    {
        if (!Sees(ctx, ctx.Self.Pos) || pattern.Actions[0] is not Barrage shot) return;
        action.Point = BossTactics.LanceTarget(ctx, shot.Params, pattern.Def.AimLockLead, ref action.From);
        action.Dir = MathX.NormalizeOr(action.Point - ctx.Self.Pos, action.Dir);
    }
}
