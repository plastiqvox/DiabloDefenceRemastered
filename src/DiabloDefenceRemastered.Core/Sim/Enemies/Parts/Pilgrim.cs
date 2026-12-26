using DiabloDefenceRemastered.Core.Art;

namespace DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

public sealed record PilgrimParams
{
    /// <summary>촉수 끝에 모아 쏘는 볼트. 순례자마다 하나씩만 안다.</summary>
    public required DefRef<ProjectileDef> Spell { get; init; }
    /// <summary>한 번의 피해(기본 피해에 곱한다).</summary>
    public float Swing { get; init; } = 1.3f;
    public float Lash { get; init; } = 1f;
    public float Bolt { get; init; } = .8f;
    /// <summary>같은 공격을 다시 하기까지(초).</summary>
    public float SwingCooldown { get; init; } = 4.5f;
    public float BoltCooldown { get; init; } = 7f;
    /// <summary>무엇이든 한 번 하고 나서 쉬는 시간(초).</summary>
    public float Rest { get; init; } = 1.4f;
}

/// <summary>
/// 순례자. 길에 서 있을 때는 비석을 더듬거나 엎드려 빌 뿐이고, 길목이 막히거나 맞으면 돌아본다(<c>World.Road</c>). 길이 아닌 데서 나오면 처음부터 깨어 있다.
/// 깨어나면 느리게 다가와 멀리서는 볼트를 쏘고, 손닿는 데 들면 고꾸라지듯 달려들며 지팡이를 한 번 휘두르거나 소매 속 촉수로 후려친다.
/// 부채꼴이나 거리로 재지 않고 그림과 같은 표(<see cref="PilgrimBody"/>)의 지팡이와 촉수가 실제로 몸에 닿아야 맞는다. 여럿이어도 한꺼번에 덤비지 않는다.
/// </summary>
/// <remarks>
/// 슬롯: <c>Fired</c> 깨어났다, <c>Cooldown</c> 쉬는 시간, <c>Counter</c> 다시 휘두를 수 있는 틱, <c>Timer</c> 다시 쏠 수 있는 틱, <c>LastRanged</c> 지난 공격 뒤로 한 번 비틀거렸다.
/// 행동: <c>Stage</c> 는 <see cref="PilgrimMove"/>, <c>DashLength</c> 는 달려드는 거리의 배율, <c>Point</c> 는 볼트를 겨눈 자리다.
/// </remarks>
public sealed class Pilgrim(PilgrimParams p) : IAbilityPart, IPositioningPart, IHurtHookPart
{
    /// <summary>엎드려 비는 중(<c>ActionState.Sub</c>). 아니면 비석을 더듬는다.</summary>
    public const byte Praying = 1;

    /// <summary>공격마다 시작하는 거리(땅 기준 px, 한 칸이 45px). 볼트는 발 앞 75px 의 촉수 끝에서 떠나므로 그보다 멀어야 쏜다.</summary>
    public const float SwingReach = 168f, LashReach = 88f, BoltNear = 124f, BoltFar = 360f;
    /// <summary>이만큼 떨어지면 비척거리며 서두른다(땅 기준 px, 가장 빠를 때의 배율). 멀리 선 채로 볼트만 맞다 쓰러지지 않게 한다.</summary>
    private const float HurryFrom = 190f, HurryFull = 330f, Hurry = 2.3f;
    /// <summary>차례인 하나가 다가서는 거리와 나머지가 둘러서는 거리(땅 기준 px).</summary>
    private const float Close = 78f, Around = 132f;
    /// <summary>겨눈 쪽이 굳고 볼트가 떠나기까지(초). 굳은 뒤에 비키면 빗나간다.</summary>
    private const float BoltHeld = .4f;
    /// <summary>공격을 시작하고 이만큼은 맞으면 멈춘다(초). 그 뒤로는 멈추지 않는다.</summary>
    private const float Waver = .4f;
    /// <summary>하나가 공격을 마치고 다음 하나가 나서기까지(초).</summary>
    private const float Breath = .7f;
    /// <summary>몸을 45도씩 돌리는 간격(틱).</summary>
    private const int TurnEvery = 8;

    public PilgrimParams Params => p;

    /// <summary>주인공을 알아챘는가. 아니면 아직 비석을 보거나 빈다.</summary>
    public static bool Awake(Enemy e) => Slot(e) is >= 0 and var s && e.Parts[s].Fired;

    /// <summary>지팡이나 촉수로 치는 중인가.</summary>
    public static bool Strikes(Enemy e) => e is { IsAlive: true, Action.Active: true } && (PilgrimMove)e.Action.Stage is PilgrimMove.Swing or PilgrimMove.Lash && Slot(e) >= 0;

    public bool TryBegin(in EnemyCtx ctx, ref PartSlot slot, ref ActionState action)
    {
        var self = ctx.Self;
        if (!slot.Fired)
        {
            if (ctx.World.Road?.Of(self.Id) is not { } folk) slot.Fired = true;
            else
            {
                action.Stage = (byte)PilgrimMove.Keep;
                action.Sub = folk.Prays ? Praying : (byte)0;
                action.Dir = self.Facing;
                return true;
            }
        }
        if (slot.Cooldown > 0f || !ctx.SeenClearly || !ctx.World.Nav.ProjectileLineClear(self.Pos, ctx.HeroPos)) return false;
        float far = Ground(ctx.HeroPos - self.Pos).Length();
        var (blows, bolts, awake) = Others(ctx);
        // 넷이 넘게 깨어 있으면 하나가 휘두르는 동안 다른 하나가 쏠 수 있다. 둘이 함께 휘두르지는 않는다.
        bool crowd = awake >= 3;
        if (blows == 0 && (bolts == 0 || crowd))
        {
            if (far <= SwingReach && ctx.Tick >= slot.Counter && ctx.World.Nav.HasClearLine(self.Pos, ctx.HeroPos, self.Radius))
            {
                // 지팡이가 앞을 쓸 때 상대가 손과 끝 사이에 들게 달려드는 거리를 맞춘다.
                action.DashLength = Math.Clamp((far - 58f) / 91f, .35f, 1.12f);
                return Start(ctx, ref action, PilgrimMove.Swing);
            }
            if (far <= LashReach) return Start(ctx, ref action, PilgrimMove.Lash);
        }
        return bolts == 0 && (blows == 0 || crowd) && far is >= BoltNear and <= BoltFar && ctx.Tick >= slot.Timer && Start(ctx, ref action, PilgrimMove.Cast);
    }

    private static bool Start(in EnemyCtx ctx, ref ActionState action, PilgrimMove move)
    {
        action.Stage = (byte)move;
        action.Dir = ctx.DirToHero;
        action.Point = ctx.HeroPos;
        return true;
    }

    public ActionStatus Tick(in EnemyCtx ctx, ref PartSlot slot, ref ActionState action)
    {
        var move = (PilgrimMove)action.Stage;
        float before = action.T, now = action.T = before + ctx.Dt;
        switch (move)
        {
            case PilgrimMove.Keep:
                if (ctx.World.Road?.Of(ctx.Self.Id) is not { } folk || folk.WakeTick >= 0 && ctx.Tick >= folk.WakeTick)
                {
                    action.Stage = (byte)(action.Sub == Praying ? PilgrimMove.Rise : PilgrimMove.Notice);
                    action.T = 0f;
                    ctx.World.Presentation.Cue(new CueEvent(ctx.Tick, CueKind.PilgrimWake, ctx.Self.Pos, ctx.Self.Def, ctx.Self.Id));
                }
                return ActionStatus.Running;
            case PilgrimMove.Notice or PilgrimMove.Rise:
                // 고개부터 들고, 발을 조금씩 옮겨 돌아선다.
                if (now >= 2 * TurnEvery * ctx.Dt) Turn(ctx, ref action, now);
                break;
            case PilgrimMove.Swing:
                // 경직으로 취소되는 구간이 끝나면 먼저 힘을 주고, 지팡이가 가장 세게 스치는 순간을 판정 시작에 맞춘다.
                if (Passed(PilgrimBody.SwingOn - .38f)) Sound(ctx, CueKind.PilgrimEffort);
                if (Passed(PilgrimBody.SwingOn - .23f)) Sound(ctx, CueKind.EnemyAttack);
                Swing(ctx, ref action, before, now);
                break;
            case PilgrimMove.Lash:
                if (now < PilgrimBody.LashOn - .22f) Turn(ctx, ref action, now);
                if (Passed(PilgrimBody.LashOn - .12f)) Sound(ctx, CueKind.EnemySpecial);
                if (!action.Hit && PilgrimBody.LashTouches(ctx.Self.Pos, Column(action), now, ctx.HeroPos, Body(ctx))) Hit(ctx, ref action, p.Lash);
                break;
            case PilgrimMove.Cast:
                Cast(ctx, ref action, before, now);
                break;
        }
        if (now < PilgrimBody.Length(move)) return ActionStatus.Running;
        if (move is PilgrimMove.Notice or PilgrimMove.Rise)
        {
            slot.Fired = true;
            slot.Cooldown = .25f;
        }
        else if (move != PilgrimMove.Stagger)
        {
            slot.Cooldown = ctx.Cooldown(p.Rest);
            slot.LastRanged = false;
            if (move == PilgrimMove.Swing) slot.Counter = ctx.Tick + MathX.SecondsToTicks(ctx.Cooldown(p.SwingCooldown), ctx.Dt);
            if (move == PilgrimMove.Cast) slot.Timer = ctx.Tick + MathX.SecondsToTicks(ctx.Cooldown(p.BoltCooldown), ctx.Dt);
        }
        return ActionStatus.Done;

        bool Passed(float at) => before < at && now >= at;
    }

    // 몸이 앞으로 쏠려 네 걸음을 달려든다. 겨눈 쪽은 첫 걸음까지만 고친다.
    private void Swing(in EnemyCtx ctx, ref ActionState action, float before, float now)
    {
        var self = ctx.Self;
        if (now < PilgrimBody.SwingAim) action.Dir = RoyalCombo.Turn(action.Dir, ctx.DirToHero, 2.2f * ctx.Dt);
        float step = (PilgrimBody.Lunge(now) - PilgrimBody.Lunge(before)) * action.DashLength / MathF.Max(1e-4f, Ground(action.Dir).Length());
        // 몸이 닿으면 더 밀고 들어가지 않는다.
        float ahead = Vector2.Dot(ctx.HeroPos - self.Pos, action.Dir);
        if (step > 0f && (ahead <= 0f || ctx.DistToHero - step > ctx.Contact))
            self.Intent = MoveIntent.Straight(action.Dir, step / ctx.Dt / MathF.Max(1f, self.BaseMoveSpeed));
        if (!action.Hit && PilgrimBody.StaffTouches(self.Pos, Column(action), before, now, ctx.HeroPos, Body(ctx))) Hit(ctx, ref action, p.Swing);
    }

    // 촉수 끝에 볼트를 모았다가 튕기는 장에 그 자리에서 쏜다.
    private void Cast(in EnemyCtx ctx, ref ActionState action, float before, float now)
    {
        const float release = PilgrimBody.CastRelease * PilgrimBody.FrameTime;
        if (now < release - BoltHeld)
        {
            action.Point = ctx.HeroPos;
            Turn(ctx, ref action, now);
        }
        if (before >= release || now < release) return;
        var w = ctx.World;
        var from = ctx.Self.Pos + PilgrimBody.CastTip(Column(action), PilgrimBody.CastRelease).Ground;
        if (!w.Nav.ProjectileLineClear(ctx.Self.Pos, from)) return;
        var spell = p.Spell.Def;
        w.Spawner.SpawnProjectile(new EnemyProjectileSpawn(spell, from, MathX.NormalizeOr(action.Point - from, action.Dir), ctx.FinalDamage(ctx.Self.Def.Damage * p.Bolt), ctx.Self.Id, EntityId.Hero, 0f, SightGated: true));
        EnemyShots.Cue(ctx, spell);
    }

    public bool TryPosition(in EnemyCtx ctx, ref PartSlot slot, out MoveIntent intent)
    {
        var self = ctx.Self;
        intent = MoveIntent.Hold;
        if (!slot.Fired) return true;
        // 한 번 움직이고 나면 숨을 고르며 서 있다. 이때가 주인공이 되갚을 틈이다.
        if (slot.Cooldown > p.Rest - .8f) return true;
        float far = Ground(ctx.HeroPos - self.Pos).Length();
        bool first = true;
        foreach (var other in ctx.World.Enemies.Items)
        {
            if (other == self || !Fights(other)) continue;
            float its = Ground(ctx.HeroPos - other.Pos).Length();
            if (its >= far) continue;
            first = false;
            // 앞사람을 밀고 들어가지 않는다.
            if (Ground(other.Pos - self.Pos).Length() < 44f) return true;
        }
        float stand = first ? Close : Around;
        // 선 자리에서 조금씩 들썩이지 않게, 멈춘 뒤에는 어느 만큼 멀어져야 다시 걷는다.
        if (self.Anim.Clip != ClipKind.Walk) stand += 18f;
        if (far <= stand && ctx.World.Nav.ProjectileLineClear(self.Pos, ctx.HeroPos)) return true;
        intent = MoveIntent.SeekHero(float.Lerp(1f, Hurry, Math.Clamp((far - HurryFrom) / (HurryFull - HurryFrom), 0f, 1f)));
        return true;
    }

    public void OnHurt(in EnemyCtx ctx, ref PartSlot slot, in HitLanded hit)
    {
        var self = ctx.Self;
        if (!slot.Fired)
        {
            if (ctx.World.Road?.Of(self.Id) is { } folk && (folk.WakeTick < 0 || folk.WakeTick > ctx.Tick)) folk.WakeTick = ctx.Tick;
            return;
        }
        // 공격 한 번에 한 번만 비틀거린다. 잇따라 맞혀 아무것도 못 하게 묶어 둘 수는 없다.
        if (slot.LastRanged || self.Action.Active && ((PilgrimMove)self.Action.Stage < PilgrimMove.Swing || self.Action.T > Waver)) return;
        slot.LastRanged = true;
        slot.Cooldown = MathF.Max(slot.Cooldown, .5f);
        self.Action = ActionState.None with { PartIndex = (sbyte)Slot(self), Stage = (byte)PilgrimMove.Stagger, Dir = self.Facing };
    }

    /// <summary>깨어 싸우는 다른 순례자 중 휘두르는 수, 쏘는 수, 모두 몇인지. 방금 마친 하나도 잠깐은 덤비는 중으로 센다.</summary>
    private static (int Blows, int Bolts, int Awake) Others(in EnemyCtx ctx)
    {
        var (blows, bolts, awake) = (0, 0, 0);
        foreach (var other in ctx.World.Enemies.Items)
        {
            if (other == ctx.Self || !Fights(other)) continue;
            awake++;
            int s = Slot(other);
            if (other.Action.Active)
            {
                if ((PilgrimMove)other.Action.Stage is PilgrimMove.Swing or PilgrimMove.Lash) blows++;
                else if ((PilgrimMove)other.Action.Stage == PilgrimMove.Cast) bolts++;
            }
            else if (other.Kit.Part(other.PhaseIdx, s) is Pilgrim part && other.Parts[s].Cooldown > part.Params.Rest - Breath) blows++;
        }
        return (blows, bolts, awake);
    }

    private static bool Fights(Enemy e) => e is { IsAlive: true, Life: LifeState.Active } && Awake(e);

    private static int Slot(Enemy e)
    {
        for (var s = 0; s < e.Kit.Count; s++)
            if (e.Kit.Part(e.PhaseIdx, s) is Pilgrim) return s;
        return -1;
    }

    private void Hit(in EnemyCtx ctx, ref ActionState action, float mul)
    {
        if (!ctx.World.Nav.ProjectileLineClear(ctx.Self.Pos, ctx.HeroPos)) return;
        action.Hit = true;
        ctx.HitHero(ctx.FinalDamage(ctx.Self.Def.Damage * mul), action.Dir);
    }

    private static void Sound(in EnemyCtx ctx, CueKind kind) =>
        ctx.World.Presentation.Cue(new CueEvent(ctx.Tick, kind, ctx.Self.Pos, ctx.Self.Def, ctx.Self.Id));

    private static float Body(in EnemyCtx ctx) => ctx.Decoy is { } decoy ? decoy.Radius * .5f : ctx.World.Hero.Radius;

    private static int Column(in ActionState action) => FacingMath.ToColumn(action.Dir, 8);

    /// <summary>상대 쪽으로 한 번에 한 방향씩 돌아선다.</summary>
    private static void Turn(in EnemyCtx ctx, ref ActionState action, float now)
    {
        if ((int)MathF.Round(now / ctx.Dt) % TurnEvery != 0) return;
        var (from, to) = (Column(action), FacingMath.ToColumn(ctx.DirToHero, 8));
        if (from != to) action.Dir = FacingMath.FromColumn((from + ((to - from + 8) % 8 <= 4 ? 1 : 7)) % 8, 8);
    }

    /// <summary>화면의 세로를 땅 기준으로 편다.</summary>
    private static Vector2 Ground(Vector2 v) => new(v.X, v.Y * FacingMath.IsoYScale);
}
