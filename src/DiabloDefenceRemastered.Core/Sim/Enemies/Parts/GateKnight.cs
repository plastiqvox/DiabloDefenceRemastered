using DiabloDefenceRemastered.Core.Art;

namespace DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

public sealed record GateKnightParams
{
    /// <summary>체력이 이 비율 아래로 내려가면 하던 동작을 마치고 투구가 떨어진다.</summary>
    public float Unhelm { get; init; } = .5f;
    /// <summary>자세를 되찾지 않고 다음 동작을 바로 잇는 확률. 투구가 떨어지기 전과 뒤.</summary>
    public float Chain { get; init; } = .2f;
    public float LaterChain { get; init; } = .4f;
    /// <summary>첫 칼 뒤의 되베기를 잇는 확률. 늘 이으면 한 동작마다 두 번 굴러야 해서 스태미나가 남지 않는다.</summary>
    public float Follow { get; init; } = .35f;
    public float LaterFollow { get; init; } = .7f;
    /// <summary>투구가 떨어진 뒤, 콤보를 다 마쳤는데 상대가 아직 손이 닿는 데 있으면 손으로 한 번 더 치는 확률. 끝난 줄 알고 바로 파고드는 상대를 잡는다.</summary>
    public float Encore { get; init; } = .8f;
    /// <summary>한 동작을 마치고 다음 동작을 고르기까지(초). 투구가 떨어지기 전과 뒤. 성장하지 못한 주인공이 반격하고 스태미나를 되찾는 틈이다.</summary>
    public float Rest { get; init; } = 1.3f;
    public float LaterRest { get; init; } = .9f;
    /// <summary>노려보며 다가서는 빠르기(땅 기준 px/초), 달리는 빠르기, 옆으로 도는 빠르기.</summary>
    public float Walk { get; init; } = 66f;
    public float Run { get; init; } = 176f;
    public float Circle { get; init; } = 48f;
}

/// <summary>
/// 문지기 기사(2026-12-27). 성문 앞의 석상 하나가 깨어나 칼집을 땅에 꽂고 양손검으로 싸운다. 체력이 절반 아래로 내려가면 투구가 떨어지고 목에서 긴 팔이 나온다.
/// 바닥에 표시를 그리지 않는다. 몸짓이 예고이고, 그림과 같은 표(<see cref="GateKnightBody"/>)의 칼날과 손이 실제로 몸을 지나가야 맞는다.
/// 멀면 달려와 덮치고, 쉬는 동안에는 상대를 보며 옆으로 돈다. 가까이 붙으면 옆으로 빠지거나 뒤로 물러섰다가 파고든다. 때리기 직전에는 몸이 굳어 그때 비켜나면 놓친다.
/// </summary>
/// <remarks>
/// 슬롯: <c>Fired</c> 깨어났다, <c>Cooldown</c> 쉬는 시간, <c>Pursued</c> 투구가 떨어졌다, <c>Counter</c> 지난 두 동작(아래 8비트가 마지막, 투구가 떨어진 것도 적어 그다음 첫 공격을 정한다)과 이어 가는 중인지(<see cref="Chaining"/>), 달리는 중인지(<see cref="Running"/>), 이은 수, <c>LastRanged</c> 왼쪽으로 돈다, <c>Timer</c> 도는 쪽을 바꾼 틱이나 투구가 떨어지기 시작한 틱.
/// 행동: <c>Stage</c> 는 <see cref="KnightMove"/>(0 이면 길에서 상대를 기다린다), <c>DashLength</c> 는 뛰어드는 길이나 손바닥으로 내려치는 거리의 배율(옆으로 빠질 때는 부호가 쪽), <c>Count</c> 는 이미 맞힌 타격(비트), <c>Point</c> 는 다음 손이 솟을 자리나 덧치는 손바닥이 떨어질 자리(긁을 때는 겨눈 상대의 자리), <c>Sub</c> 가 1 이면 콤보 끝에 손이 덧친다(<see cref="GateKnightBody.Encore"/>).
/// </remarks>
public sealed class GateKnight(GateKnightParams p) : IAbilityPart, IPositioningPart
{
    public const string Id = "gate_knight";

    /// <summary>쉬거나 걷는 동안 몸을 돌리는 빠르기(라디안/초).</summary>
    public const float TurnSpeed = 3.6f;
    /// <summary>솟는 손과 내려치는 손바닥이 닿는 반경(땅 기준 px).</summary>
    public const float SpikeRadius = 25f, FlailRadius = 27f;
    /// <summary>콤보 끝에 덧치는 손바닥이 닿는 반경(땅 기준 px).</summary>
    public const float SlapRadius = 24f;
    /// <summary>손이 치기 전에 사슬이 당겨지는 소리가 나는 때(치기 전 초). 덧칠지 정한 뒤라야 하므로 <see cref="GateKnightBody.EncoreLead"/> 보다 짧다.</summary>
    private const float ReadyLead = .45f;
    /// <summary>쉬는 동안 상대와 두는 거리(땅 기준 px).</summary>
    private const float Stand = 142f;
    /// <summary>이보다 멀면 달린다. 달리다가 이 안에 들면 다시 걷는다(땅 기준 px).</summary>
    private const float RunFrom = 214f, RunTo = 176f;
    /// <summary>상대가 이보다 물러서 있으면 쉬는 시간의 이만큼을 남기고 거리를 좁히는 공격을 고른다(땅 기준 px, 비율). 크게 줄이면 멀리서 쏘는 상대에게는 틈이 없다.</summary>
    private const float Chase = 176f, ChaseRest = .2f;
    /// <summary>달아난 상대를 쫓을 때 쉬는 비율. 자세를 되찾지 않는 대신 바로 덤비지는 않는다.</summary>
    private const float FledRest = .7f;
    /// <summary>헛친 뒤 상대가 이보다 멀어졌으면 자세를 되찾지 않고 바로 쫓는다(땅 기준 px).</summary>
    private const float Fled = 236f;
    /// <summary>투구가 떨어진 뒤의 첫 공격은 늘 손바닥 내려치기다. 상대가 이보다 가까우면 손이 머리 위로 넘어가므로 베고 손으로 훑는다(땅 기준 px).</summary>
    private const float FlailFrom = 104f;
    /// <summary>첫 공격이 닿는 데까지 다가가 보는 시간(초). 상대가 계속 달아나거나 다가갈 수 없는 자리에 있으면 평소처럼 고른다.</summary>
    private const float OpeningWait = 4f;

    private const int Chaining = 1 << 16, Running = 1 << 17, Chained = 1 << 18;

    public GateKnightParams Params => p;

    // 고를 수 있는 거리(땅 기준 px), 1초에 고르는 빈도, 바라보는 쪽에서 벗어나도 되는 각(라디안), 연달아 하지 않는 긴 동작인가.
    private readonly record struct Choice(KnightMove Move, float Near, float Far, float Rate, float Wide, bool Long = false);
    private static readonly Choice[] First =
    [
        new(KnightMove.Cuts, 0f, 172f, 1.4f, .9f), new(KnightMove.Late, 0f, 172f, .8f, .6f), new(KnightMove.Stomp, 0f, 78f, 2f, 3.2f),
        new(KnightMove.Triple, 0f, 172f, .7f, .7f, true), new(KnightMove.Slip, 40f, 190f, 1.3f, 1.2f), new(KnightMove.Thrust, 126f, 420f, 1.3f, .5f),
        new(KnightMove.Leap, 170f, 330f, 1.2f, .5f), new(KnightMove.Rush, 196f, 430f, 1.6f, .5f),
    ];
    private static readonly Choice[] Later =
    [
        new(KnightMove.Cuts, 0f, 172f, .8f, .9f), new(KnightMove.Late, 0f, 172f, .5f, .6f), new(KnightMove.Stomp, 0f, 78f, 1.6f, 3.2f),
        new(KnightMove.Triple, 0f, 172f, .5f, .7f, true), new(KnightMove.Slip, 40f, 190f, 1.1f, 1.2f), new(KnightMove.Sweep, 0f, 160f, 1.2f, .8f, true),
        new(KnightMove.Thrust, 126f, 420f, .8f, .5f), new(KnightMove.Leap, 170f, 330f, .5f, .5f), new(KnightMove.Rush, 196f, 430f, 1f, .5f),
        new(KnightMove.Flail, FlailFrom, 206f, .9f, .6f), new(KnightMove.Flips, 110f, 330f, .8f, .6f, true), new(KnightMove.Burrow, 120f, 420f, .4f, 1.2f, true),
    ];

    /// <summary>투구가 떨어져 목이 드러났는가.</summary>
    public static bool Unhelmed(Enemy e) => Slot(e) is >= 0 and var s && e.Parts[s].Pursued;

    /// <summary>투구를 벗는 동작에 들어간 지 몇 초인가. 그 동작이 아니면 음수다.</summary>
    public static float Unhelming(Enemy e) => e.Def.Id == Id && e.Action is { Active: true, Stage: (byte)KnightMove.Unhelm } ? e.Action.T : -1f;

    public bool TryBegin(in EnemyCtx ctx, ref PartSlot slot, ref ActionState action)
    {
        var self = ctx.Self;
        action.Dir = self.Facing;
        action.DashLength = 1f;
        if (!slot.Fired)
        {
            if (ctx.World.Road?.Of(self.Id) is { } folk)
            {
                action.Stage = (byte)(folk.Woken ? KnightMove.None : KnightMove.Wake);
                self.InvulnUntilTick = ctx.Tick + 2;
                if (!folk.Woken) Cue(ctx, CueKind.KnightStir, self.Pos);
                return true;
            }
            slot.Fired = true;
            Announce(ctx);
        }
        if (!slot.Pursued && self.Hp < self.MaxHp * p.Unhelm)
        {
            slot.Pursued = true;
            slot.Counter = (int)KnightMove.Unhelm;
            slot.Timer = ctx.Tick;
            action.Stage = (byte)KnightMove.Unhelm;
            return true;
        }
        var to = Ground(ctx.HeroPos - self.Pos);
        float far = to.Length();
        bool chain = (slot.Counter & Chaining) != 0;
        slot.Counter &= ~Chaining;
        if (slot.Cooldown > (far > Chase ? ctx.Cooldown(Rest(slot)) * ChaseRest : 0f)) return false;
        float off = Angle(self.Facing, ctx.HeroPos - self.Pos);
        if (!ctx.World.Nav.ProjectileLineClear(self.Pos, ctx.HeroPos)) return false;
        var choices = slot.Pursued ? Later : First;
        var (last, before) = ((KnightMove)(slot.Counter & 255), (KnightMove)(slot.Counter >> 8 & 255));
        // 새 무기를 바로 알아보고 다음 판에는 미리 피하도록 2페이즈의 첫 공격은 정해 둔다. 닿는 거리에 들면 곧바로 한다.
        var opening = last != KnightMove.Unhelm || ctx.Tick - slot.Timer > (GateKnightBody.Length(KnightMove.Unhelm) + OpeningWait) * World.TicksPerSecond ? KnightMove.None : far < FlailFrom ? KnightMove.Sweep : KnightMove.Flail;
        float sum = 0f;
        foreach (var c in choices) sum += Rate(c);
        if (chain && sum <= 0f) slot.Cooldown = ctx.Cooldown(Rest(slot)) * .6f;
        float roll = ctx.Rng.NextFloat() * (chain || opening != KnightMove.None ? sum : 1f / ctx.Dt);
        if (roll >= sum) return false;
        foreach (var c in choices)
        {
            roll -= Rate(c);
            if (roll >= 0f) continue;
            action.Stage = (byte)c.Move;
            action.DashLength = c.Move == KnightMove.Slip ? Side(ctx, slot) : GateKnightBody.Stretch(c.Move, far);
            slot.Counter = (slot.Counter & 255) << 8 | (int)c.Move | (chain ? slot.Counter + Chained & ~(Chained - 1) : 0);
            if (c.Move == KnightMove.Burrow) action.Point = ctx.HeroPos;
            return true;
        }
        return false;

        // 같은 동작을 거듭하지 않고, 긴 동작 둘을 잇달아 하지 않는다.
        float Rate(in Choice c) => opening != KnightMove.None && c.Move != opening || far < c.Near || far > c.Far || off > c.Wide || c.Long && (IsLong(last) || IsLong(before)) ? 0f : c.Rate * (c.Move == last ? .2f : c.Move == before ? .7f : 1f);
        static bool IsLong(KnightMove m) => m is KnightMove.Triple or KnightMove.Sweep or KnightMove.Burrow or KnightMove.Flips;
    }

    // 옆으로 빠질 쪽(+1 = 그의 왼쪽). 돌던 쪽으로 가되 그 자리가 막혀 있으면 반대로 간다.
    private static float Side(in EnemyCtx ctx, in PartSlot slot)
    {
        var self = ctx.Self;
        float side = slot.LastRanged ? 1f : -1f;
        for (var i = 0; i < 2; i++, side = -side)
            if (ctx.World.Nav.ProjectileLineClear(self.Pos, self.Pos + GateKnightBody.Floor(new(side * 12f, 0f), self.Facing))) return side;
        return side;
    }

    public ActionStatus Tick(in EnemyCtx ctx, ref PartSlot slot, ref ActionState action)
    {
        var self = ctx.Self;
        var move = (KnightMove)action.Stage;
        float before = action.T, now = action.T = before + ctx.Dt;
        if (move == KnightMove.None)
        {
            // 한 번 깨어난 뒤에는 칼을 뽑아 든 채 길목이 막히기를 기다린다.
            self.InvulnUntilTick = ctx.Tick + 2;
            if (ctx.World.Road?.Of(self.Id) is { } folk && (folk.WakeTick < 0 || ctx.Tick < folk.WakeTick)) return ActionStatus.Running;
            slot.Fired = true;
            slot.Cooldown = .4f;
            Announce(ctx);
            return ActionStatus.Done;
        }
        if (move is KnightMove.Wake || move == KnightMove.Unhelm && now < GateKnightBody.BurstAt + 1.4f) self.InvulnUntilTick = ctx.Tick + 2;
        float stretch = action.DashLength;
        if (GateKnightBody.Aim(move, now) is > 0f and var rate) action.Dir = RoyalCombo.Turn(action.Dir, ctx.DirToHero, rate * ctx.Dt);
        Advance(ctx, action, move, before, now, stretch);
        if (move == KnightMove.Rush && Passed(.21f)) Cue(ctx, CueKind.KnightDrag, self.Pos);

        var blows = GateKnightBody.Blows(move);
        for (var i = 0; i < blows.Length; i++)
        {
            // 직선 공격 뒤의 되베기는 횡베기다. 칼바람이 가장 커지는 순간을 각 타격에 맞춘다.
            var (sound, lead) = (blows[i].Line, move) switch
            {
                (false, _) => (CueKind.KnightSwing, .18f),
                (true, KnightMove.Thrust) => (CueKind.KnightThrust, .19f),
                _ => (CueKind.KnightCleave, .23f),
            };
            if (Passed(blows[i].On - lead)) Cue(ctx, sound, self.Pos);
            if ((action.Count >> i & 1) != 0 || !GateKnightBody.BladeTouches(move, before, now, self.Pos, action.Dir, blows[i], ctx.HeroPos, Body(ctx))) continue;
            action.Count |= 1 << i;
            Hit(ctx, blows[i].Damage, blows[i].Knock);
        }
        foreach (var slam in GateKnightBody.Slams(move))
        {
            if (!Passed(slam.T)) continue;
            var at = Spot(self.Pos, action.Dir, move, slam.T, slam.X, slam.Y, stretch);
            Slam(ctx, move, at, slam.Burst > 0f ? 3f : 2f);
            if (slam.Burst > 0f && Within(ctx, at, slam.Burst)) Hit(ctx, .7f, 22f);
        }
        switch (move)
        {
            case KnightMove.Wake when Passed(GateKnightBody.DrawAt):
                Cue(ctx, CueKind.KnightDraw, self.Pos);
                Announce(ctx);
                break;
            case KnightMove.Unhelm when Passed(GateKnightBody.BurstAt):
                Cue(ctx, CueKind.KnightBurst, self.Pos);
                ctx.World.Presentation.Shake(new ShakeEvent(ctx.Tick, 3f, .5f));
                break;
            case KnightMove.Unhelm when Passed(KnightHelm.LandAt):
                Cue(ctx, CueKind.KnightHelmet, self.Pos + GateKnightBody.Floor(KnightHelm.Landed, action.Dir));
                break;
            case KnightMove.Unhelm when Passed(GateKnightBody.EmergeAt):
                Cue(ctx, CueKind.KnightEmerge, self.Pos);
                break;
            case KnightMove.Sweep:
                if (Passed(GateKnightBody.LashAt - ReadyLead)) Cue(ctx, CueKind.KnightReady, self.Pos);
                if (Passed(GateKnightBody.LashAt - .2f)) Cue(ctx, CueKind.KnightLash, self.Pos, nameof(KnightMove.Sweep));
                if (Passed(GateKnightBody.LashAt - .05f)) Cue(ctx, CueKind.KnightRake, self.Pos);
                if (!action.Hit && GateKnightBody.LashTouches(before, now, self.Pos, action.Dir, ctx.HeroPos, Body(ctx)))
                {
                    action.Hit = true;
                    Hit(ctx, .8f, 20f);
                }
                break;
            case KnightMove.Flail:
                if (Passed(GateKnightBody.FlailAt - ReadyLead)) Cue(ctx, CueKind.KnightReady, self.Pos);
                if (Passed(GateKnightBody.FlailAt - .2f)) Cue(ctx, CueKind.KnightLash, self.Pos);
                if (Passed(GateKnightBody.FlailAt) && Within(ctx, Landing(self.Pos, action), FlailRadius)) Hit(ctx, 1.3f, 24f);
                break;
            case KnightMove.Burrow:
                for (var k = 0; k < GateKnightBody.Spikes; k++)
                {
                    float at = GateKnightBody.Spike(k);
                    if (Passed(at))
                    {
                        Cue(ctx, CueKind.KnightSpike, action.Point);
                        if (Within(ctx, action.Point, SpikeRadius)) Hit(ctx, .7f, 10f);
                    }
                    // 그때 상대가 선 자리가 들썩인다. 멈추지 않고 걸으면 벗어난다.
                    if (k + 1 < GateKnightBody.Spikes && Passed(at) || k == 0 && Passed(at - GateKnightBody.SpikeSwell))
                    {
                        action.Point = ctx.HeroPos;
                        Cue(ctx, CueKind.KnightSwell, action.Point, Passed(at) ? Following : null);
                    }
                }
                break;
        }
        Encore(ctx, slot, ref action, move, before, now);
        // 상대가 되베기가 닿지 않는 데까지 벗어났으면 헛칼을 휘두르지 않는다.
        if (move is KnightMove.Cuts or KnightMove.Thrust or KnightMove.Late or KnightMove.Rush && Passed(blows[0].Off + .04f)
            && (ctx.Rng.NextFloat() >= (slot.Pursued ? p.LaterFollow : p.Follow) || Ground(ctx.HeroPos - self.Pos).Length() > GateKnightBody.Reach(move, 1) * GateKnightRig.Unit + 24f))
        {
            slot.Cooldown = ctx.Cooldown(Rest(slot)) * ctx.Rng.Range(.75f, 1.25f);
            return ActionStatus.Done;
        }
        if (action.Sub == 0 && Passed(GateKnightBody.Chain(move)) && slot.Counter / Chained < (slot.Pursued ? 2 : 1) && ctx.Rng.NextFloat() < (slot.Pursued ? p.LaterChain : p.Chain))
        {
            slot.Counter |= Chaining;
            slot.Cooldown = 0f;
            return ActionStatus.Done;
        }
        if (action.Sub == 0 && Passed(GateKnightBody.Chain(move)) && Ground(ctx.HeroPos - self.Pos).Length() > Fled)
        {
            slot.Counter |= Running;
            slot.Cooldown = ctx.Cooldown(Rest(slot)) * FledRest;
            return ActionStatus.Done;
        }
        if (now < GateKnightBody.Length(move) || action.Sub == 1 && now < GateKnightBody.Encore(move).At + GateKnightBody.EncoreRest) return ActionStatus.Running;
        slot.Fired = true;
        slot.Cooldown = move is KnightMove.Wake or KnightMove.Unhelm ? .3f : ctx.Cooldown(Rest(slot)) * ctx.Rng.Range(.75f, 1.25f);
        slot.LastRanged = ctx.Rng.NextFloat() < .5f;
        return ActionStatus.Done;

        bool Passed(float at) => before < at && now >= at;
    }

    // 칼 콤보를 다 마친 뒤 목의 손이 한 번 더 친다. 이어 갈지는 마지막 칼이 끝난 뒤에 정하므로, 물러난 상대에게는 치지 않는다. 덧친 뒤에는 다음 동작을 잇지 않고 비어 있다.
    private void Encore(in EnemyCtx ctx, in PartSlot slot, ref ActionState action, KnightMove move, float before, float now)
    {
        if (!slot.Pursued || GateKnightBody.Encore(move) is not (not KnightEncore.None and var kind, var at)) return;
        var self = ctx.Self;
        if (Passed(at - GateKnightBody.EncoreLead))
        {
            var to = ctx.HeroPos - self.Pos;
            bool near = kind == KnightEncore.Slap
                ? Ground(to).Length() < GateKnightBody.SlapReach * GateKnightRig.Unit + 24f && Angle(action.Dir, to) * 180f / MathF.PI < GateKnightBody.SlapWide
                : GateKnightBody.RakeCovers(self.Pos, action.Dir, ctx.HeroPos, Body(ctx));
            if (near && ctx.Rng.NextFloat() < p.Encore) action.Sub = 1;
        }
        if (action.Sub != 1) return;
        if (Passed(at - ReadyLead)) Cue(ctx, CueKind.KnightReady, self.Pos);
        if (before < at - GateKnightBody.EncoreAim) action.Point = kind == KnightEncore.Slap ? Slapped(self.Pos, action.Dir, ctx.HeroPos) : ctx.HeroPos;
        if (kind == KnightEncore.Slap)
        {
            if (Passed(at - .2f)) Cue(ctx, CueKind.KnightLash, self.Pos, nameof(KnightEncore.Slap));
            if (!Passed(at)) return;
            Slam(ctx, move, action.Point, 2f, nameof(KnightEncore.Slap));
            if (Within(ctx, action.Point, SlapRadius)) Hit(ctx, .7f, 16f);
            return;
        }
        if (Passed(at - .1f)) Cue(ctx, CueKind.KnightLash, self.Pos, nameof(KnightEncore.Rake));
        if (Passed(at)) Cue(ctx, CueKind.KnightRake, self.Pos);
        if (action.Hit || !GateKnightBody.RakeTouches(before - at, now - at, self.Pos, action.Dir, GateKnightBody.RakeTurn(action.Point - self.Pos, action.Dir), ctx.HeroPos, Body(ctx))) return;
        action.Hit = true;
        Hit(ctx, .7f, 20f);

        bool Passed(float t) => before < t && now >= t;
    }

    // 손바닥이 떨어질 자리. 상대가 선 곳이되 팔이 닿는 데까지다.
    private static Vector2 Slapped(Vector2 foot, Vector2 dir, Vector2 hero)
    {
        var to = hero - foot;
        float turn = Math.Clamp(KnightGait.Wrap(GateKnightBody.Yaw(to) - GateKnightBody.Yaw(dir)) * 180f / MathF.PI, -GateKnightBody.SlapWide, GateKnightBody.SlapWide);
        var at = GateKnightRig.Toward(turn, 0f) * Math.Clamp(Ground(to).Length() / GateKnightRig.Unit, GateKnightBody.SlapNear, GateKnightBody.SlapReach);
        return foot + GateKnightBody.Floor(new(at.X, at.Y), dir);
    }

    private float Rest(in PartSlot slot) => slot.Pursued ? p.LaterRest : p.Rest;

    // 표에 적힌 길만큼 몸을 옮긴다. 상대 몸에 닿으면 더 밀고 들어가지 않는다.
    private static void Advance(in EnemyCtx ctx, in ActionState action, KnightMove move, float before, float now, float stretch)
    {
        var self = ctx.Self;
        float ahead = GateKnightBody.Way(move, now, stretch) - GateKnightBody.Way(move, before, stretch), aside = GateKnightBody.Aside(move, now, stretch) - GateKnightBody.Aside(move, before, stretch);
        if (ahead > 0f && Vector2.Dot(ctx.HeroPos - self.Pos, action.Dir) > 0f && ctx.DistToHero - GateKnightBody.Floor(new(0f, -ahead), action.Dir).Length() <= ctx.Contact) ahead = 0f;
        var step = GateKnightBody.Floor(new(aside, -ahead), action.Dir);
        float far = step.Length();
        if (far > 1e-4f) self.Intent = MoveIntent.Straight(step / far, far / ctx.Dt / MathF.Max(1f, self.MoveSpeed));
    }

    public bool TryPosition(in EnemyCtx ctx, ref PartSlot slot, out MoveIntent intent)
    {
        var self = ctx.Self;
        intent = MoveIntent.Hold;
        if (!slot.Fired) return true;
        var to = Ground(ctx.HeroPos - self.Pos);
        float far = to.Length();
        if (!ctx.World.Nav.ProjectileLineClear(self.Pos, ctx.HeroPos))
        {
            intent = MoveIntent.SeekHero(Pace(ctx, ctx.DirToHero, p.Run * .7f));
            return true;
        }
        bool resting = slot.Cooldown > 0f;
        if (far > (resting ? Stand + 44f : Stand - 24f))
        {
            // 달리기 시작하면 가까워질 때까지 달린다.
            slot.Counter = far > RunFrom || far > RunTo && (slot.Counter & Running) != 0 ? slot.Counter | Running : slot.Counter & ~Running;
            intent = MoveIntent.SeekHero(Pace(ctx, ctx.DirToHero, (slot.Counter & Running) != 0 ? p.Run : p.Walk));
            return true;
        }
        slot.Counter &= ~Running;
        if (!resting) return true;
        // 벽에 막히면 도는 쪽을 바꾼다.
        if (self.MoveBlockedTime > .2f && ctx.Tick - slot.Timer > 50f)
        {
            slot.LastRanged = !slot.LastRanged;
            slot.Timer = ctx.Tick;
        }
        var ahead = far > 1e-3f ? to / far : Vector2.UnitY;
        var go = new Vector2(-ahead.Y, ahead.X) * (slot.LastRanged ? 1f : -1f) + ahead * Math.Clamp((far - Stand) / 60f, -.8f, .8f);
        go = Vector2.Normalize(new Vector2(go.X, go.Y / FacingMath.IsoYScale));
        intent = MoveIntent.Heading(go, Pace(ctx, go, p.Circle));
        return true;
    }

    /// <summary>그쪽으로 땅 기준 <paramref name="speed"/> 로 걷는 배율. 화면의 세로는 눌려 있어 방향마다 다르다.</summary>
    private static float Pace(in EnemyCtx ctx, Vector2 dir, float speed) => speed / MathF.Max(.1f, Ground(dir).Length()) / MathF.Max(1f, ctx.Self.MoveSpeed);

    /// <summary>걷거나 쉬는 동안의 바라보는 쪽. 옆으로 돌 때도 상대를 본다.</summary>
    internal static Vector2 Watch(Enemy e, Vector2 hero) => RoyalCombo.Turn(e.Facing, hero - e.Pos, TurnSpeed * World.Dt);

    public void Interrupt(in EnemyCtx ctx, ref PartSlot slot, ref ActionState action, InterruptReason why) { }

    /// <summary>방금 땅이 울린 자리가 깨지는 넓이(px)와, 금이 보는 쪽으로 뻗는가. 발을 구르거나 손이 솟은 자리는 둥글다.</summary>
    public static (float Size, bool Points) Crater(in ActionState action)
    {
        var size = (Size: 22f, Points: false);
        if (action.Sub == 1 && action.T >= GateKnightBody.Encore((KnightMove)action.Stage).At) return (26f, false);
        foreach (var slam in GateKnightBody.Slams((KnightMove)action.Stage))
            if (action.T >= slam.T) size = (slam.Crater, !slam.Round);
        return size;
    }

    /// <summary>크게 내려치는 손바닥이 떨어지는 자리.</summary>
    public static Vector2 Landing(Vector2 foot, in ActionState action) => foot + GateKnightBody.Floor(GateKnightBody.PalmAt(action.DashLength), action.Dir);

    // 표의 자리는 동작을 시작한 곳에서 쟀다. 그때까지 나아간 길을 빼면 지금 발밑에서 잰 자리가 된다.
    private static Vector2 Spot(Vector2 foot, Vector2 dir, KnightMove move, float t, float x, float y, float stretch) => move == KnightMove.Flail
        ? foot + GateKnightBody.Floor(GateKnightBody.PalmAt(stretch), dir)
        : foot + GateKnightBody.Floor(new(x, y + GateKnightBody.Way(move, t)), dir);

    private static void Slam(in EnemyCtx ctx, KnightMove move, Vector2 at, float shake, string? pattern = null)
    {
        // 땅을 찍는 순간의 동작을 보존한다. 틱이 끝나면 이미 다음 동작으로 넘어갈 수 있다.
        pattern ??= move switch
        {
            KnightMove.Wake => nameof(KnightMove.Wake),
            KnightMove.Stomp => nameof(KnightMove.Stomp),
            KnightMove.Flail => nameof(KnightMove.Flail),
            KnightMove.Burrow => nameof(KnightMove.Burrow),
            _ => null,
        };
        Cue(ctx, CueKind.KnightSlam, at, pattern);
        ctx.World.Presentation.Shake(new ShakeEvent(ctx.Tick, shake, .16f));
    }

    private static void Announce(in EnemyCtx ctx)
    {
        var (w, e) = (ctx.World, ctx.Self);
        foreach (var bar in w.BossBars)
            if (bar.Id == e.Id) return;
        if (e.Def.ShowBossBar) w.BossBars.Add(new BossBar(e.Id, e.Def.Name, true));
        if (e.Def.Arrival is { Banner.Length: > 0 } arrival) w.Banner.Show(arrival.Banner, w.Tick, arrival.Time > 0f ? arrival.Time : 2f);
        w.Presentation.Cue(new CueEvent(w.Tick, CueKind.BossArrived, e.Pos, e.Def, e.Id));
    }

    private static void Hit(in EnemyCtx ctx, float mul, float knock)
    {
        if (!ctx.World.Nav.ProjectileLineClear(ctx.Self.Pos, ctx.HeroPos)) return;
        ctx.HitHero(ctx.FinalDamage(ctx.Self.Def.Damage * mul), ctx.DirToHero, knock);
    }

    private static bool Within(in EnemyCtx ctx, Vector2 at, float radius) => Ground(ctx.HeroPos - at).Length() < radius + Body(ctx);

    /// <summary>앞 손이 솟는 바로 그때 들썩이기 시작하는 자리. 두 소리가 한 덩어리로 들리지 않게 전조를 따로 고른다.</summary>
    public const string Following = "following";

    private static void Cue(in EnemyCtx ctx, CueKind kind, Vector2 at, string? pattern = null) =>
        ctx.World.Presentation.Cue(new CueEvent(ctx.Tick, kind, at, ctx.Self.Def, ctx.Self.Id, pattern));

    private static float Body(in EnemyCtx ctx) => ctx.Decoy is { } decoy ? decoy.Radius * .5f : ctx.World.Hero.Radius;

    private static int Slot(Enemy e)
    {
        for (var s = 0; s < e.Kit.Count; s++)
            if (e.Kit.Part(e.PhaseIdx, s) is GateKnight) return s;
        return -1;
    }

    private static float Angle(Vector2 a, Vector2 b) => MathF.Abs(KnightGait.Wrap(GateKnightBody.Yaw(a) - GateKnightBody.Yaw(b)));

    /// <summary>화면의 세로를 땅 기준으로 편다.</summary>
    private static Vector2 Ground(Vector2 v) => new(v.X, v.Y * FacingMath.IsoYScale);

    // ── 자동 조작이 읽는 것 ─────────────────────────────

    /// <summary>
    /// 진행 중인 동작에서 다음에 닿을 것: 선분에서 <paramref name="reach"/>(px) 안에 <paramref name="time"/> 초 뒤 남아 있으면 맞는다. 옆으로 베는 칼은 몸 둘레의 원으로, 내려찍고 찌르는 칼은 앞으로 뻗은 선으로 본다.
    /// </summary>
    internal static bool Danger(Enemy e, Vector2 hero, float heroRadius, out Vector2 from, out Vector2 to, out float reach, out float time)
    {
        (from, to, reach, time) = (e.Pos, e.Pos, 0f, 0f);
        if (e is not { IsAlive: true, Action.Active: true } || Slot(e) < 0) return false;
        var move = (KnightMove)e.Action.Stage;
        float t = e.Action.T, stretch = e.Action.DashLength;
        var dir = e.Action.Dir;
        time = float.PositiveInfinity;
        var blows = GateKnightBody.Blows(move);
        for (var n = 0; n < blows.Length; n++)
        {
            var blow = blows[n];
            if (t > blow.Off) continue;
            // 아직 상대를 따라 도는 중이면 어디로 가든 마주 보고 벤다. 미리 굴러 봐야 따라오니 칼이 오는 순간에 맞춰야 한다.
            bool follows = GateKnightBody.Aims(move, t, blow.On);
            var shift = new Vector2(GateKnightBody.Aside(move, blow.Off, stretch) - GateKnightBody.Aside(move, t, stretch), GateKnightBody.Way(move, t, stretch) - GateKnightBody.Way(move, blow.Off, stretch));
            var facing = follows ? MathX.NormalizeOr(hero - e.Pos - GateKnightBody.Floor(new(shift.X, 0f), dir), dir) : dir;
            var foot = GateKnightBody.Floor(shift, facing);
            var lands = GateKnightBody.Lands(move, n, t, stretch, e.Pos, facing, hero, heroRadius);
            float far = GateKnightBody.Reach(move, n) * GateKnightRig.Unit;
            // 칼이 닿는 거리 안인데도 맞지 않으면 등 뒤거나 이미 지나간 칼이다. 다음 칼을 본다.
            if (lands is null && !follows && Ground(hero - e.Pos - foot).Length() < far) continue;
            time = MathF.Max(0f, (lands ?? blow.On + (blow.Off - blow.On) * .4f) - t);
            if (blow.Line)
            {
                float burst = 14f;
                foreach (var slam in GateKnightBody.Slams(move))
                    if (slam.T > blow.On && slam.T < blow.Off) burst = MathF.Max(burst, slam.Burst);
                (to, reach) = (e.Pos + foot + facing * (far / Ground(facing).Length()), burst + heroRadius);
            }
            else
            {
                from = to = e.Pos + foot;
                reach = far / Ground(MathX.NormalizeOr(hero - from, facing)).Length() + heroRadius;
            }
            if (follows) reach += 150f;
            return true;
        }
        if (e.Action.Sub == 1 && GateKnightBody.Encore(move) is var (kind, at) && t < at + (kind == KnightEncore.Rake ? GateKnightBody.RakeSpan : 0f))
        {
            time = MathF.Max(0f, at - t);
            if (kind == KnightEncore.Slap)
            {
                from = to = e.Action.Point;
                reach = SlapRadius + heroRadius + (t < at - GateKnightBody.EncoreAim ? 150f : 0f);
            }
            else reach = GateKnightBody.RakeReach * GateKnightRig.Unit / Ground(MathX.NormalizeOr(hero - from, dir)).Length() + heroRadius;
            return true;
        }
        switch (move)
        {
            case KnightMove.Sweep when t < GateKnightBody.LashAt + .15f:
                time = MathF.Max(0f, GateKnightBody.LashAt - t);
                reach = GateKnightBody.LashReach * GateKnightRig.Unit / Ground(MathX.NormalizeOr(hero - from, dir)).Length() + heroRadius;
                return true;
            case KnightMove.Flail when t < GateKnightBody.FlailAt:
                time = GateKnightBody.FlailAt - t;
                from = to = Landing(e.Pos, e.Action);
                reach = FlailRadius + heroRadius;
                return true;
            case KnightMove.Burrow when t > GateKnightBody.SpikeAt - GateKnightBody.SpikeSwell && t < GateKnightBody.Spike(GateKnightBody.Spikes - 1):
                time = GateKnightBody.SpikeEvery - (t - GateKnightBody.SpikeAt + GateKnightBody.SpikeSwell) % GateKnightBody.SpikeEvery;
                from = to = e.Action.Point;
                reach = SpikeRadius + heroRadius;
                return true;
        }
        return false;
    }
}
