using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Director;

namespace DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

public sealed record ZombieMaulParams
{
    /// <summary>한 번의 피해(기본 피해에 곱한다): 후려치기, 덮쳐 붙들기, 물어뜯기(두 번), 발목 낚아채기와 물기.</summary>
    public float Flail { get; init; } = 1f;
    public float Catch { get; init; } = .4f;
    public float Bite { get; init; } = .7f;
    public float Snatch { get; init; } = .7f;
    /// <summary>덮치고 나서 다시 덮칠 때까지(초).</summary>
    public float LungeCooldown { get; init; } = 4.5f;
    /// <summary>처음 쓰러진 뒤에 남는 체력(최대 체력에 대한 비율)과 기는 속도(px/s).</summary>
    public float CrawlHp { get; init; } = .4f;
    public float CrawlSpeed { get; init; } = 40f;
    /// <summary>남은 체력보다 최대 체력의 이만큼 넘게 맞으면 몸이 부서져 다시 일어나지 않는다.</summary>
    public float Overkill { get; init; } = 1.6f;
}

/// <summary>
/// 좀비의 공격. 서 있을 때는 축 늘어진 팔로 후려치거나 두 팔을 뻗고 덮친다. 덮쳐서 붙들면 두 번 물어뜯고, 빗나가면 제 무게에 엎어져 한참 버둥댄다.
/// 처음 쓰러질 때는 죽지 않고 엎드려 죽은 척하다 기어와 발목을 낚아챈다(2026-12-25 사용자 "한 번 쓰러지면 쓰러진 상태로 기어가서 때린다거나").
/// 부채꼴로 재지 않고 그림과 같은 표(<see cref="ZombieBody"/>)로 움직이는 팔과 입이 실제로 닿은 몸만 맞는다.
/// </summary>
public sealed class ZombieMaul(ZombieMaulParams p, float? damage)
{
    private const float TurnSpeed = 2.6f;   // 라디안/초
    private const float ArmWidth = 6f, CatchFrom = .12f;

    public ZombieMaulParams Params => p;

    private static float Now(World world) => world.Tick * World.Dt;
    public static bool CanLunge(World world, in PartSlot slot) => Now(world) >= slot.Timer;

    /// <summary>후려치기, 덮치기, 낚아채기를 시작하는 거리.</summary>
    private static float FlailReach(in EnemyCtx ctx) => MathF.Max(ctx.Contact + 3f, (56f * ZombieBody.Squash(ctx.DirToHero) + 9f) * ctx.Self.Def.Scale);
    private static float LungeReach(in EnemyCtx ctx) => (82f * ZombieBody.Squash(ctx.DirToHero) + 9f) * ctx.Self.Def.Scale;
    private static float SnatchReach(in EnemyCtx ctx) => MathF.Max(ctx.Contact + 3f, (54f * ZombieBody.Squash(ctx.DirToHero) + 7f) * ctx.Self.Def.Scale + Dive(ctx.Self, ctx.DirToHero));

    /// <summary>
    /// 낚아챌 때 팔과 함께 몸을 던져 더 나아가는 거리. 위아래로는 눌려 보이는 팔 길이만큼 바짝 붙어서 상체를 세우게 되고,
    /// 그러면 전조가 주인공 몸에 가려지므로 멀리서 시작해 몸을 던진다.
    /// </summary>
    private static float Dive(Enemy e, Vector2 dir) => 70f * (1f - ZombieBody.Squash(dir)) * e.Def.Scale;
    private static float Thrown(float t)
    {
        float u = Math.Clamp((t - ZombieBody.Snatch.Contact + .38f) / .36f, 0f, 1f);
        return u * u * (3f - 2f * u);
    }

    // slot.Counter 는 덮친 뒤 후려친 횟수, slot.Timer 는 다시 덮칠 수 있는 때다.
    public bool TryBegin(in EnemyCtx ctx, ref PartSlot slot, ref ActionState action)
    {
        var self = ctx.Self;
        if (!ctx.World.Nav.ProjectileLineClear(self.Pos, ctx.HeroPos)) return false;
        if (self.Downed)
        {
            // 팔을 마저 젓고 나서 상체를 세운다.
            if (!AtSeam(self.Haul) || ctx.DistToHero > SnatchReach(ctx)) return false;
            Begin(ctx, ref action, ZombieMove.Snatch);
            action.Count = MathF.Abs(self.Haul - .5f) < .25f ? 1 : 0;
            return true;
        }
        bool near = ctx.DistToHero <= FlailReach(ctx);
        if (CanLunge(ctx.World, slot) && ctx.DistToHero <= LungeReach(ctx) && (!near || slot.Counter >= 2) && Open(ctx))
        {
            slot.Counter = 0;
            slot.Timer = Now(ctx.World) + p.LungeCooldown;
            Begin(ctx, ref action, ZombieMove.Lunge);
            return true;
        }
        if (!near) return false;
        slot.Counter++;
        Begin(ctx, ref action, ZombieMove.Flail);
        return true;
    }

    /// <summary>덮칠 길에 다른 적이 서 있지 않은지. 방패 든 해골을 뚫고 덮치지 않는다.</summary>
    private static bool Open(in EnemyCtx ctx)
    {
        var self = ctx.Self;
        var dir = ctx.DirToHero;
        foreach (var e in ctx.World.Enemies.Items)
        {
            if (e == self || e.Downed || !e.IsTargetable) continue;
            var gap = e.Pos - self.Pos;
            float along = Vector2.Dot(gap, dir);
            if (along > 0f && along < ctx.DistToHero && MathF.Abs(gap.X * dir.Y - gap.Y * dir.X) < (self.Radius + e.Radius) * .8f) return false;
        }
        return true;
    }

    private static void Begin(in EnemyCtx ctx, ref ActionState action, ZombieMove move)
    {
        action.Sub = (byte)move;
        action.T = 0f;
        action.Count = 0;
        action.Hit = false;
        action.Dir = ctx.DirToHero;
        // 몸은 좀비 시트가 그리지만, 공격 클립을 같은 길이로 흘려 클립을 읽는 쪽에서도 공격 중으로 보이게 한다.
        var length = ctx.ClipLength(ClipKind.Attack);
        ctx.Self.Anim.Play(ClipKind.Attack, loop: false, length > 0f ? length / ZombieBody.Of(move).End : 1f);
    }

    public ActionStatus Tick(in EnemyCtx ctx, ref ActionState action)
    {
        var self = ctx.Self;
        float scale = self.Def.Scale, before = action.T, now = action.T = before + ctx.Dt;
        float body = ctx.Decoy is { } decoy ? decoy.Radius * .5f : ctx.World.Hero.Radius;
        var hero = ctx.HeroPos;
        var move = (ZombieMove)action.Sub;
        var clip = ZombieBody.Of(move);
        ctx.AdvanceClip();
        switch (move)
        {
            case ZombieMove.Flail:
                if (now < clip.Contact - .2f) Aim(ctx, ref action);
                if (Passes(before, now, clip.Contact - .2f)) Growl(ctx);
                if (!action.Hit && now > clip.Contact - .07f && before < clip.Contact + .11f && ArmTouches(ctx, action, clip, before, now, hero, body, false))
                {
                    action.Hit = true;
                    Hurt(ctx, p.Flail);
                }
                break;

            case ZombieMove.Lunge:
                if (now < clip.Contact - .4f) Aim(ctx, ref action);
                if (Passes(before, now, clip.Contact - .95f)) Growl(ctx);
                if (now > clip.Contact - CatchFrom && !Evading(ctx) && ArmTouches(ctx, action, clip, before, now, hero, body, true))
                {
                    action.Sub = (byte)ZombieMove.Hold;
                    action.Count = 0;
                    Hurt(ctx, p.Catch, DamageFlags.Grab);
                }
                else if (now >= clip.Contact)
                {
                    action.Sub = (byte)ZombieMove.Miss;
                    action.T = 0f;
                    self.Intent = MoveIntent.Hold;
                    return ActionStatus.Running;
                }
                break;

            case ZombieMove.Hold:
                if (action.Count < ZombieBody.Bites.Length && now >= ZombieBody.Bites[action.Count])
                {
                    action.Count++;
                    if (Bites(ctx, action, clip, body)) Hurt(ctx, p.Bite);
                }
                // 붙든 상대가 걸어서 달아나면 매달려 끌려간다. 회피로 뿌리치면 놓친다.
                if (now < ZombieBody.Bites[^1] + .1f && (ctx.World.Hero.GrabTime > 0f || now < clip.Contact + .05f))
                {
                    Aim(ctx, ref action);
                    float gap = ctx.DistToHero - ctx.Contact;
                    self.Intent = gap > .5f ? Moving(ctx, ctx.DirToHero, MathF.Min(gap, 70f * ctx.Dt)) : MoveIntent.Hold;
                    return ActionStatus.Running;
                }
                break;

            case ZombieMove.Feign:
                // 방에 마지막으로 남은 무리는 기다리게 하지 않는다.
                if (now is >= ZombieBody.Settled and < ZombieBody.Stirs && ctx.World.Room is { Phase: RoomPhase.Cleanup }) now = action.T = ZombieBody.Stirs;
                if (now >= clip.End) self.Haul = 0f;
                break;

            case ZombieMove.Snatch:
                if (now < clip.Contact - .4f) Aim(ctx, ref action);
                if (Passes(before, now, clip.Contact - .42f)) Growl(ctx);
                if (!action.Hit && now > clip.Contact - .06f && before < clip.Contact + .1f && ArmTouches(ctx, action, clip, before, now, hero, body, false))
                {
                    action.Hit = true;
                    Hurt(ctx, p.Snatch, DamageFlags.Grab);
                }
                if (action.Hit && Passes(before, now, ZombieBody.SnatchBite) && Bites(ctx, action, clip, body)) Hurt(ctx, p.Bite);
                if (now >= clip.End) self.Haul = 0f;
                // 붙든 발목을 당겨 몸을 끌어다 붙인다.
                if (action.Hit && now < ZombieBody.SnatchBite && ctx.World.Hero.GrabTime > 0f)
                {
                    float gap = ctx.DistToHero - ctx.Contact;
                    self.Intent = gap > .5f ? Moving(ctx, ctx.DirToHero, MathF.Min(gap, 50f * ctx.Dt)) : MoveIntent.Hold;
                    return ActionStatus.Running;
                }
                break;
        }

        float step = ZombieBody.Advance(clip, before, now, scale, action.Dir);
        if (move == ZombieMove.Snatch) step += Dive(self, action.Dir) * (Thrown(now) - Thrown(before));
        // 상대의 몸에 막히면 더 밀고 들어가지 않는다.
        if (step > 0f && move != ZombieMove.Feign && Vector2.Dot(ctx.DirToHero, action.Dir) > 0f && ctx.DistToHero - step < ctx.Contact) step = 0f;
        self.Intent = MathF.Abs(step) > 1e-3f ? Moving(ctx, action.Dir * MathF.Sign(step), MathF.Abs(step)) : MoveIntent.Hold;
        return now >= clip.End ? ActionStatus.Done : ActionStatus.Running;
    }

    private static bool Passes(float before, float now, float at) => before < at && now >= at;
    private static bool Evading(in EnemyCtx ctx) => ctx.Decoy is null && ctx.World.Hero is { BlinkInvulnTime: > 0f };

    private static void Aim(in EnemyCtx ctx, ref ActionState action)
    {
        // 등 뒤로 돌아간 상대는 쫓아 돌지 않는다.
        if (Vector2.Dot(action.Dir, ctx.DirToHero) > 0f) action.Dir = RoyalCombo.Turn(action.Dir, ctx.DirToHero, TurnSpeed * ctx.Dt);
    }

    private static void Growl(in EnemyCtx ctx) =>
        ctx.World.Presentation.Cue(new CueEvent(ctx.Tick, CueKind.EnemyAttack, ctx.Self.Pos, ctx.Self.Def, ctx.Self.Id));

    private static bool ArmTouches(in EnemyCtx ctx, in ActionState action, ZombieBody.Clip clip, float before, float now, Vector2 hero, float body, bool both) =>
        ZombieBody.ArmTouches(clip, ctx.Self.Pos, ctx.Self.Def.Scale, action.Dir, before, now, hero, body, both, ArmWidth) &&
        ctx.World.Nav.ProjectileLineClear(ctx.Self.Pos, hero);

    // 몸끼리는 둥글게 막혀, 눌려 보이는 위아래로는 맞닿아도 그림의 입이 모자란다. 붙든 채 맞닿은 상대는 물린다.
    private static bool Bites(in EnemyCtx ctx, in ActionState action, ZombieBody.Clip clip, float body) =>
        ZombieBody.MouthTouches(clip, action.T, ctx.Self.Pos, ctx.Self.Def.Scale, action.Dir, ctx.HeroPos, body) ||
        (ctx.World.Hero.GrabTime > 0f && ctx.DistToHero <= ctx.Contact + 3f);

    private void Hurt(in EnemyCtx ctx, float share, DamageFlags flags = DamageFlags.None) =>
        ctx.HitHero(ctx.FinalDamage((damage ?? ctx.Self.Def.Damage) * share), extraFlags: flags);

    // 둔화되면 걸음도 그만큼 짧다.
    private static MoveIntent Moving(in EnemyCtx ctx, Vector2 dir, float distance) =>
        MoveIntent.Straight(dir, distance / ctx.Dt / MathF.Max(1f, ctx.Self.PhaseSpeed > 0f ? ctx.Self.PhaseSpeed : ctx.Self.BaseMoveSpeed));

    // ── 쓰러짐과 기어가기 ──

    public static bool Feigning(Enemy e) => e.Downed && e.Action.Active && (ZombieMove)e.Action.Sub == ZombieMove.Feign;

    /// <summary>체력이 다한 순간에 부른다. 죽지 않고 엎드린 몸으로 남으면 참이고, 그러면 처치도 보상도 다음에 숨질 때 센다.</summary>
    public static bool TryTopple(World world, Enemy e)
    {
        if (e.Downed || e.Hp > 0f || e.Kit is null || e.Life is not (LifeState.Active or LifeState.Stunned) || e.FrozenTime > 0f) return false;
        for (int s = 0; s < e.Kit.Count; s++)
        {
            if (e.Kit.Part(e.PhaseIdx, s) is not ChaseMelee { Maul: { Params: var p } }) continue;
            if (-e.Hp > p.Overkill * e.MaxHp) return false;
            EnemyThinkSystem.Interrupt(new(world, e), InterruptReason.Death);
            e.Downed = true;
            e.Hp = MathF.Max(1f, MathF.Round(e.MaxHp * p.CrawlHp));
            e.BodyTop *= .35f;
            e.PhaseSpeed = p.CrawlSpeed;
            e.Order = default;
            e.Haul = 0f;
            e.Parts[s].Cooldown = 0f;
            e.Action = ActionState.None;
            e.Action.PartIndex = (sbyte)s;
            e.Action.Sub = (byte)ZombieMove.Feign;
            e.Action.Dir = e.Facing;
            e.Anim.Play(ClipKind.Idle, loop: true);
            world.Presentation.Cue(new CueEvent(world.Tick, CueKind.EnemyToppled, e.Pos, e.Def, e.Id));
            return true;
        }
        return false;
    }

    private static bool AtSeam(float phase) => phase * 2f % 1f < .09f;

    /// <summary>기는 몸이 이번 틱에 낼 속도의 배율. 팔을 당길 때만 앞으로 나가고, 그림은 실제로 나아간 만큼 넘어가 짚은 손이 미끄러지지 않는다.</summary>
    public static float Haul(Enemy e, bool moving)
    {
        // 멈출 때도 젓던 팔은 마저 짚는다.
        if (!moving && AtSeam(e.Haul)) return 0f;
        float squash = ZombieBody.Squash(e.Facing), keep = MathF.Max(.75f, squash), pull = MathF.Max(.05f, ZombieBody.Pull(e.Haul));
        float beat = e.MoveSpeed * keep / (ZombieBody.Stroke * e.Def.Scale * squash);
        float pace = moving ? Math.Clamp(e.Vel.Length() / MathF.Max(1f, e.MoveSpeed * keep * pull), .35f, 1.6f) : 1.4f;
        e.Haul = (e.Haul + World.Dt * beat * pace) % 1f;
        return moving ? keep * pull : 0f;
    }
}
