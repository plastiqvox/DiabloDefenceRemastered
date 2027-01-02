using DiabloDefenceRemastered.Core.Sim.Weapons;

namespace DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

public sealed record CaptainParams
{
    /// <summary>사슬에 걸려 따라다니는 부하.</summary>
    public required DefRef<EnemyDef> Thrall { get; init; }
    public float CutDamage { get; init; } = 8f;
    public float LastCutDamage { get; init; } = 12f;
    /// <summary>메치기에서 부하의 몸에 깔릴 때와, 일어난 부하의 도끼에 맞을 때.</summary>
    public float SlamDamage { get; init; } = 14f;
    public float AxeDamage { get; init; } = 6f;
    public float NailDamage { get; init; } = 16f;
    public float FlailDamage { get; init; } = 11f;
    public float BellDamage { get; init; } = 6f;
    public float SweepDamage { get; init; } = 11f;
    public float RubbleDamage { get; init; } = 5f;
    public float LungeDamage { get; init; } = 11f;
    public float SpringDamage { get; init; } = 15f;
    /// <summary>공격 뒤 걷기만 하는 시간과, 깃대를 뽑은 뒤의 그 시간.</summary>
    public float Rest { get; init; } = 1.1f;
    public float LateRest { get; init; } = .8f;
    /// <summary>깃대를 뽑은 뒤의 걸음(px/s).</summary>
    public float LateSpeed { get; init; } = 68f;
}

/// <summary>대장 하나의 싸움 상태. 몸을 그리는 쪽은 읽기만 한다.</summary>
public sealed class CaptainState
{
    /// <summary>사슬 셋의 부하. 사슬은 부하가 부서져도 자리를 바꾸지 않는다. 빈 사슬은 <see cref="EntityId.None"/>.</summary>
    public readonly EntityId[] Men = new EntityId[Captain.Chains];
    /// <summary>갈비뼈에 걸린 턱 수. 셈 베기는 이보다 한 번 더 벤다.</summary>
    public int Jaws = 1;
    /// <summary>부하가 부서졌지만 아직 거두지 않은 턱.</summary>
    public int Owed;
    /// <summary>깃대를 뽑은 뒤.</summary>
    public bool Late;
    /// <summary>대답을 시작했다. 그 전에는 체력이 절반 아래로 내려가지 않는다.</summary>
    public bool Answered;
    /// <summary>사슬이 팽팽한지(비킬 마음이 있는지)와 그것이 바뀐 틱.</summary>
    public bool Taut;
    public int TautTick;
    /// <summary>팽팽해진 사슬(사슬마다 한 자리)과 그 사슬이 알리는 비킬 쪽. 대장이 상대를 볼 때 자기 오른쪽이 1, 왼쪽이 −1 이고 아직 모르면 0 이다.</summary>
    public byte Pulls;
    internal sbyte Lean;
    /// <summary>던지거나 휘두르려던 부하가 부서져 당기던 사슬이 갑자기 풀린 틱.</summary>
    public int SnapTick = -10000;
    /// <summary>어둠 속에서도 보이는 정도(0~1). 보이는 데서 시작한 공격은 주인공이 물러나도 끝까지 보인다.</summary>
    public float Lit;
    /// <summary>이번 공격이 빗나가 몸이 벌어져 있다. 행동이 끝나면 꺼진다.</summary>
    public bool Open;
    /// <summary>이 틱까지 남은 부하는 부서지지 않는다.</summary>
    public int GuardUntil;
    /// <summary>병사 추로 휘두르는 부하.</summary>
    public CaptainSwing Swing = CaptainSwing.None;
    /// <summary>사슬마다 메치기로 던진 부하.</summary>
    public readonly CaptainThrow[] Throws = new CaptainThrow[Captain.Chains];
    /// <summary>던진 부하의 몸이 맞힌 때(그 공격을 시작한 때부터 센 초). 맞히지 못했으면 음수.</summary>
    public float Struck = -1f;
    /// <summary>던진 부하가 벽에 부딪혀 끝난 메치기.</summary>
    public bool Wrecked;

    internal bool Called, Landed, Bitten, Frozen, Saw, Caught;
    internal int LitTick = -1, Born = -1, RollTick, Hops, HopTick = -10000, More, SeenTick;
    /// <summary>비키는 쪽. 자기 오른쪽이 1, 왼쪽이 −1 이다.</summary>
    public sbyte HopSide = 1;

    internal int SlamTick, FlailTick, BellTick, NailTick, SpringTick;
    internal byte Last = byte.MaxValue;
    internal float Run, Home, Hang;
    internal Vector2 Land;
    internal Vector2? Seen;

    /// <summary>사슬에 남은 부하 수.</summary>
    public int Count
    {
        get
        {
            int n = 0;
            foreach (var id in Men)
                if (id != EntityId.None) n++;
            return n;
        }
    }
}

/// <summary>
/// 병사 추에 들린 부하의 자리. <see cref="Angle"/>은 대장이 겨눈 쪽에서 바닥으로 잰 라디안(−100도에서 100도까지),
/// <see cref="Reach"/>는 바닥 px, <see cref="Height"/>는 들린 높이 0~1, <see cref="Side"/>는 각이 커지면 1, 작아지면 −1 이다.
/// </summary>
public struct CaptainSwing
{
    public sbyte Man;
    public sbyte Side;
    public float Angle, Reach, Height;
    internal Vector2 From;
    internal bool Stopped;

    public readonly bool Active => Man >= 0;
    public static CaptainSwing None => new() { Man = -1, Side = 1 };
}

/// <summary>
/// 해골 대장(2027-01-01 규칙). 거리로 공격을 고르고, 마지막 판정이 빗나가면 몸이 벌어져 <see cref="OpenTaken"/>배로 맞는다.
/// 걷는 동안에는 사슬이 팽팽할 때 날아오는 주문을 부하 쪽으로 비킨다. 체력이 절반이 되면 대답을 하고 등의 깃대를 뽑는다.
/// 거리는 모두 바닥에서 잰 px 이고 시각은 그 동작을 시작한 때부터 센 초다.
/// </summary>
public sealed partial class Captain(CaptainParams p) : IAbilityPart, IPositioningPart, IAuraPart, ISpawnHookPart
{
    public const string Id = "skeleton_captain", ThrallId = "captain_thrall";
    public const byte Cut = 0, Slam = 1, Nail = 2, Flail = 3, Bell = 4, Reap = 5, Answer = 6, Sweep = 7, Lunge = 8, Spring = 9;
    /// <summary>내달리기가 멎은 뒤, 내달리다 벽을 친 뒤, 사슬 비키기.</summary>
    public const byte Halt = 10, Wall = 11, Hop = 12;

    public const int Chains = 3, MostJaws = 3;
    public const float OpenTaken = 2.5f, AnswerAt = .5f;
    /// <summary>마지막 타가 맞았을 때 빈틈이 짧아지는 몫.</summary>
    public const float LandedRest = .6f;

    // 셈 베기
    public const float CutFirst = .70f, CutPerJaw = .12f, CutNext = .60f, CutLock = .30f;
    public const float CutReach = 115f, LastCutReach = 130f, CutStand = 70f, StrideTime = .25f;
    // 내달리기
    public const float LungeSpeed = 320f, RunOver = 90f, RunMost = 420f, RunHalf = 20f, RunTip = 30f;
    // 못박기와 튀어 찍기. 못박기는 곧게 솟아(Rise) 꼭대기에서 옮겨 가고 곧게 떨어진다(Fall).
    public const float NailLock = .70f, NailRise = .90f, NailFall = 1.25f, NailRadius = 46f;
    public const float SpringLock = .55f, SpringRadius = 70f, LeapMost = 300f, BareLeap = 420f, LeapShort = 26f;
    // 병사 추
    public const float SwingTime = .55f, SwingNear = 110f, SwingFar = 220f, SwingHit = 22f, SwingHalf = 100f * MathX.DegToRad, SwingDrop = .2f;
    // 점호
    public const float BellNear = 90f, BellFar = 230f, BellWide = 56f, BellNarrow = 35f;
    // 대답
    public const float NailEvery = .30f, ShoutReach = 200f, ShoutPush = 80f, DrawTime = 1f;
    // 끌어 쓸기
    public const float SweepReach = 140f, SweepStride = 40f, RubbleAfter = .40f, RubbleNear = 80f, RubbleFar = 150f;
    /// <summary>종 망치가 바닥이나 벽을 찧는 때. 쓸고 지나간 뒤(친 뒤 초), 깃대에 막 엉긴 종이 처음 떨어질 때(외친 뒤 초), 헛나간 내달리기에서 몸을 앞질러 처박힐 때와 벽을 칠 때(멎은 뒤 초). 화면이 흔들릴 뿐이고 판정은 없다.</summary>
    public const float SweepBite = .155f, DrawBite = .833f, TripBite = .2f, RamBite = .133f;
    // 사슬 비키기
    public const float LitAfter = 1.2f;
    public const float HopNear = 80f, HopSpan = 320f, HopMost = .90f, HopEvery = .70f, HopSettle = .25f;
    private const float HopBack = -.35f;      // 이보다 반대쪽에 있는 부하로는 비키지 못한다
    public const float HopLane = 40f, HopLead = .20f, HopLate = .12f, HopTime = .28f, HopFar = 96f, HopInvuln = .17f;
    private const float HopAngle = 55f * MathX.DegToRad, HopRefill = 1.8f, LateHopRefill = 1.4f, HopAgain = .5f;
    // 부하
    public const float GuardTime = 4f, SpillShare = .25f;
    // 걷기와 고르기
    private const float Quiet = 2f, SeenAgain = .30f, Hurried = 1.6f, HurryFrom = 260f, TurnSpeed = 5f, AimSpeed = 9f;
    private const float RunMin = 150f;
    private const float FlailFirst = 3f, FlailEvery = 7f, BellFirst = 2f, BellEvery = 6f, NailFirst = 4f, NailAgain = 9f, BareNail = 6f, SpringEvery = 6f;
    /// <summary>얼음이 풀린 뒤 다음 타격까지 적어도 이만큼은 남긴다(초).</summary>
    public const float ThawWarning = .25f;
    /// <summary>턱 소리가 "딱" 하고 명부가 빨갛게 켜지는 때. 첫 타격은 이만큼 앞서, 이어지는 타는 <see cref="WarnNext"/>만큼 앞서 켜진다.</summary>
    public const float WarnFirst = .45f, WarnNext = .30f, Hush = .60f;
    private static readonly float CutHalf = 55f * MathX.DegToRad, LastCutHalf = 80f * MathX.DegToRad, CutTurn = 14f * MathX.DegToRad,
        WideHalf = 100f * MathX.DegToRad, ShoutHalf = 45f * MathX.DegToRad;

    public CaptainParams Params => p;

    // ── 시각 ───────────────────────────────────────────────

    /// <summary>치는 순간(메치기는 첫 부하가 떨어질 차례, 내달리기는 출발, 병사 추는 휘두르기 시작, 거두기는 턱이 걸리는 때, 대답은 외침).</summary>
    public static float Windup(byte stage) => stage switch
    {
        Cut => CutFirst, Slam => 17f / 15f, Nail => 1.45f, Flail => 1.10f, Bell => 1.30f, Reap => .55f, Answer => NailEvery * 3f,
        Sweep => .80f, Lunge => .55f, Spring => 1.15f, _ => 0f,
    };

    /// <summary>셈 베기는 타마다 시계를 새로 센다. 첫 타는 턱 하나마다 늦고 그다음은 <see cref="CutNext"/>마다 온다.</summary>
    public static float Windup(in ActionState a) => a.Stage != Cut ? Windup(a.Stage) : a.Count > 0 ? CutNext : CutFirst + CutPerJaw * MathF.Max(0, a.Sub - 1);

    /// <summary>마지막 판정이 끝나는 때. 메치기는 마지막 부하가 떨어지는 때(셋이면 세 번째, 하나면 두 번째 박자)이고, 병사 추는 휘두르기가, 끌어 쓸기는 튄 바닥돌이 떨어지는 때다.</summary>
    public static float Ends(in ActionState a) => Windup(a) + (a.Stage switch { Slam => a.Sub == 1 ? SlamBeat : 2f * SlamBeat, Flail => SwingTime, Sweep => RubbleAfter, _ => 0f });

    /// <summary>마지막 판정 뒤의 빈틈. 셈 베기의 마지막 타가 아닌 타에는 없고, 메치기는 던진 부하가 적을수록 짧다.</summary>
    public static float Recovery(byte stage, int men = Chains) => stage switch
    {
        Cut => 1f, Slam => men switch { 1 => 1.1f, 2 => 1.25f, _ => 1.4f }, Nail => 1.5f, Flail => 1.2f, Bell => .8f, Reap => .25f, Answer => DrawTime, Sweep => 1f, Spring => 1.4f,
        Halt => 1.3f, Wall => 1.8f, _ => 0f,
    };

    /// <summary>이 적의 지금 행동이 끝나는 때. 마지막 타가 맞았으면 빈틈이 짧다.</summary>
    public static float Length(Enemy e)
    {
        ref readonly var a = ref e.Action;
        var s = Slot(e);
        if (a.Stage == Hop) return HopTime;
        if (a.Stage == Lunge) return float.PositiveInfinity;
        if (a.Stage == Cut && a.Count < a.Sub - 1) return Windup(a);
        return Ends(a) + Recovery(a.Stage, a.Stage == Slam && !s.Wrecked ? a.Sub : Chains) * (s.Open || a.Stage is Reap or Answer ? 1f : LandedRest);
    }

    /// <summary>방향이 굳는 때. 메치기는 부하마다 따로 굳고 이것은 마지막 부하의 때다.</summary>
    public static float Lock(in ActionState a) => a.Stage switch
    {
        Cut => Windup(a) - CutLock, Slam => Ends(a) - SlamAimed, Nail => NailLock, Flail or Bell or Answer => .60f, Sweep => .50f, Lunge => .25f, Spring => SpringLock, _ => 0f,
    };

    /// <summary>다음 타격을 이만큼 앞서 알린다.</summary>
    public static float Warn(in ActionState a) => a.Stage == Cut && a.Count > 0 ? WarnNext : WarnFirst;

    /// <summary>비킬 확률. 가까우면 0, 400px부터 90%.</summary>
    public static float HopChance(float floor) => HopMost * Math.Clamp((floor - HopNear) / HopSpan, 0f, 1f);

    // ── 읽기 ───────────────────────────────────────────────

    public static bool Is(Enemy e) => e.Def.Id == Id;

    /// <summary>진행 중인 행동의 단계. 이 적이 해골 대장이 아니거나 걷고 있으면 거짓.</summary>
    public static bool Acting(Enemy e, out byte stage)
    {
        stage = e.Action.Stage;
        return e.Action.Active && Is(e) && e.Kit.Part(e.PhaseIdx, e.Action.PartIndex) is Captain;
    }

    /// <summary>이 대장의 싸움 상태. 해골 대장이 아니면 쓰지 않는다.</summary>
    public static CaptainState Slot(Enemy e)
    {
        for (var i = 0; i < e.Kit.Count; i++)
            if (e.Kit.Part(e.PhaseIdx, i) is Captain) return e.Parts[i].Captain ??= new();
        return e.Parts[0].Captain ??= new();
    }

    /// <summary>무방비. 맞는 순간 이 값이 참이면 <see cref="OpenTaken"/>배로 들어간다.</summary>
    public static bool Exposed(Enemy e) => Acting(e, out _) && Slot(e).Open;

    /// <summary>셈 베기의 몇 번째 타인지(0부터)와 모두 몇 번인지. 셈 베기가 아니면 거짓.</summary>
    public static bool Blow(Enemy e, out int blow, out int blows)
    {
        (blow, blows) = (e.Action.Count, e.Action.Sub);
        return Acting(e, out var stage) && stage == Cut;
    }

    /// <summary>사슬을 당겨 비키는 중이면 그 화면 방향과 진행(0~1). 얼굴은 <c>Action.Dir</c> 로 상대를 본다.</summary>
    public static bool Hopping(Enemy e, out Vector2 dir, out float along)
    {
        (dir, along) = (e.Action.Point, Math.Clamp(e.Action.T / HopTime, 0f, 1f));
        return Acting(e, out var stage) && stage == Hop;
    }

    /// <summary>어둠 속에서도 보이는 정도(0~1).</summary>
    public static float Shown(Enemy e) => Slot(e).Lit;

    /// <summary>바닥에서 발이 떨어져 있다.</summary>
    public static bool Airborne(Enemy e) => Acting(e, out var stage) && !e.Action.Hit &&
        (stage == Nail && e.Action.T >= NailLock || stage == Spring && e.Action.T >= SpringLock);

    /// <summary>뛰어올라 옮겨 간 몫(0~1). 못박기는 꼭대기에서만 옮겨 간다.</summary>
    public static float Flown(byte stage, float t) => stage switch
    {
        Nail => Smooth((t - NailRise) / (NailFall - NailRise)), Spring => Math.Clamp((t - SpringLock) / (Windup(Spring) - SpringLock), 0f, 1f), _ => 0f,
    };

    /// <summary>행동의 시각 <paramref name="t"/>까지 내디딘 거리(바닥 px). 셈 베기와 끌어 쓸기만 내디딘다.</summary>
    public static float Strode(in ActionState a, float t) =>
        a.DashLength <= 0f || a.Stage is not (Cut or Sweep) ? 0f : a.DashLength * Smooth(1f + (t - Windup(a)) / StrideTime);

    /// <summary>다른 적이 몸에 걸리지 않고 지나간다.</summary>
    internal static bool Slips(Enemy e) => Acting(e, out var stage) && stage == Hop || Airborne(e);

    /// <summary>달리는 몸이 일반 적을 밀어낸다.</summary>
    internal static bool Barges(Enemy e) => Acting(e, out var stage) && stage == Lunge && e.Action.T >= Windup(stage);

    /// <summary>걷는 동안에도 상대를 보되 몸을 천천히 돌린다.</summary>
    internal static Vector2 Watch(Enemy e, Vector2 hero) => RoyalCombo.Turn(e.Facing, hero - e.Pos, TurnSpeed * World.Dt);

    /// <summary>얼음에 갇힌 틱마다 부른다. 풀린 뒤 첫 진행이 이것을 보고 예고를 되돌린다.</summary>
    internal static void Freeze(Enemy e) => Slot(e).Frozen = true;

    // ── 고르기 ─────────────────────────────────────────────

    public bool TryBegin(in EnemyCtx ctx, ref PartSlot slot, ref ActionState action)
    {
        var s = slot.Captain ??= new();
        int now = ctx.Tick;
        if (s.Born < 0) s.Born = now;
        action.Dir = ctx.DirToHero;
        if (Half(ctx.Self, s)) return Begin(ctx, s, ref action, Answer);
        if (s.Owed > 0 && !s.Late) return Begin(ctx, s, ref action, Reap);
        if (TryHop(ctx, s, ref action)) return true;

        bool sees = Sees(ctx);
        if (sees && !s.Saw && s.Seen is not null) s.SeenTick = now + Ticks(SeenAgain);
        s.Saw = sees;
        if (!sees) return false;
        s.Seen = ctx.HeroPos;
        if (now < s.SeenTick || now < s.Born + Ticks(Quiet) || slot.Cooldown > 0f || Pick(ctx, s) is not { } stage) return false;
        switch (stage)
        {
            case Cut: action.Sub = (byte)(Math.Clamp(s.Jaws, 0, MostJaws) + 1); break;
            case Slam: s.SlamTick = now + Ticks(SlamEvery); break;
            case Nail: s.NailTick = now + Ticks(NailAgain); break;
            case Flail: s.FlailTick = now + Ticks(FlailEvery); break;
            case Bell: s.BellTick = now + Ticks(BellEvery); break;
            case Spring: s.SpringTick = now + Ticks(SpringEvery); break;
        }
        return Begin(ctx, s, ref action, stage);
    }

    private static bool Begin(in EnemyCtx ctx, CaptainState s, ref ActionState a, byte stage)
    {
        Enter(ctx, s, ref a, stage);
        return true;
    }

    private static bool Half(Enemy e, CaptainState s) => !s.Answered && e.Hp <= e.MaxHp * AnswerAt + 1e-3f;

    private static bool Sees(in EnemyCtx ctx) => ctx.SeenClearly && ctx.World.Nav.ProjectileLineClear(ctx.Self.Pos, ctx.HeroPos);

    private byte? Pick(in EnemyCtx ctx, CaptainState s)
    {
        float floor = Floor(ctx);
        int now = ctx.Tick, age = now - s.Born;
        bool more = now >= s.More;
        if (s.Late)
        {
            if (floor <= SweepReach) return Sweep;
            if (floor <= LeapMost && now >= s.SpringTick && Landing(ctx, out _, out _)) return Spring;
            return floor is >= RunMin and <= RunMost && (s.Last != Lunge || more) ? Lunge : null;
        }
        // 부하를 모두 잃으면 던질 것이 없으므로 못박기가 더 멀리, 더 자주 나온다.
        bool nails = now >= s.NailTick - (s.Count == 0 ? Ticks(NailAgain - BareNail) : 0) && age >= Ticks(NailFirst) && Landing(ctx, out _, out _);
        if (floor <= SwingNear) return s.Last != Cut ? Cut : nails ? Nail : more ? Cut : null;
        int men = s.Count;
        if (floor <= SwingFar && men > 0 && now >= s.FlailTick && age >= Ticks(FlailFirst) && PickSwing(ctx, s, out s.Swing)) return Flail;
        if (floor is >= SlamNear and <= SlamFar && now >= s.SlamTick && age >= Ticks(SlamFirst) && now >= s.GuardUntil && Fit(ctx.World, s) > 0 && Alley(ctx)) return Slam;
        if (floor <= SwingFar && men >= 2 && now >= s.BellTick && age >= Ticks(BellFirst)) return Bell;
        return floor <= Reach(s) && nails ? Nail : null;
    }

    public bool TryPosition(in EnemyCtx ctx, ref PartSlot slot, out MoveIntent intent)
    {
        var s = slot.Captain ??= new();
        var self = ctx.Self;
        // 몸이 커서 주인공을 민다. 닿기 전에 서서 노려본다.
        intent = MoveIntent.Hold;
        if (ctx.SeenClearly && ctx.DistToHero < ctx.Contact + 12f) return true;
        float pace = s.Saw && Floor(ctx) <= HurryFrom ? 1f : Hurried;
        intent = MoveIntent.SeekHero(pace);
        if (s.Saw || s.Seen is not { } at) return true;
        // 놓치면 마지막으로 본 자리까지 간다. 그곳에 닿거나 곧게 갈 수 없으면 길을 찾아 뒤쫓는다.
        if (Vector2.Distance(at, self.Pos) < 30f || !ctx.World.Nav.HasClearLine(self.Pos, at, self.Radius)) s.Seen = null;
        else intent = MoveIntent.SeekPoint(at, pace);
        return true;
    }

    // ── 사슬 비키기 ─────────────────────────────────────────

    /// <summary>부하를 챙기고, 걷는 동안 비킬지를 미리 정해 사슬로 보인다.</summary>
    public void Tick(in EnemyCtx ctx, ref PartSlot slot)
    {
        var s = slot.Captain ??= new();
        if (s.Born < 0) s.Born = ctx.Tick;
        Muster(ctx, s);
        int now = ctx.Tick;
        // 공격하거나 비키는 동안 한 번이라도 보였으면 끝날 때까지 어둠에 묻히지 않는다. 물러나며 피하는 중에 다음 타격이 사라지면 읽을 수가 없다.
        s.Caught = ctx.Self.Action.Active && (s.Caught || ctx.SeenClearly);
        if (s.Caught || ctx.SeenClearly) s.LitTick = now + Ticks(LitAfter);          // 모퉁이를 스치거나 공격이 이어질 때 깜박이지 않는다
        s.Lit = Math.Clamp(s.Lit + ctx.Dt / (now <= s.LitTick ? .2f : -.4f), 0f, 1f);
        if (now - s.HopTick >= Ticks(s.Late ? LateHopRefill : HopRefill)) s.Hops = 0;
        if (ctx.Self.Action.Active)
        {
            Tense(s, false, now);
            if (ctx.Self.Action.Stage != Hop) s.RollTick = now + Ticks(.1f);
            return;
        }
        // 당기던 쪽이 막히거나 그 부하가 자리를 옮겼으면 다른 사슬을 새로 당긴다. 팽팽한 사슬이 가리키지 않는 쪽으로는 비키지 않는다.
        if (s.Taut && s.Lean != 0 && !Points(ctx, s, s.Lean, out _) && Draw(ctx, s) is var next && next != (s.Lean, s.Pulls)) (s.Lean, s.Pulls, s.TautTick) = (next.Lean, next.Pulls, now);
        if (now < s.RollTick) return;
        s.RollTick = now + Ticks(HopEvery);
        bool can = s.Hops < (s.Late ? 1 : s.Count), taut = ctx.Rng.NextFloat() < HopChance(Floor(ctx)) && can;
        if (taut && !s.Taut)
        {
            (s.Lean, s.Pulls) = Draw(ctx, s);
            if (!s.Late) Cue(ctx, "taut");
        }
        Tense(s, taut, now);
    }

    /// <summary>비킬 쪽과 그쪽에서 당길 사슬 하나. 남은 부하가 많은 쪽부터 보고, 비킬 길이 막혔거나 그쪽에 부하가 없으면 반대쪽을 본다.</summary>
    private static (sbyte Lean, byte Pulls) Draw(in EnemyCtx ctx, CaptainState s)
    {
        var to = MathX.NormalizeOr(Gravedigger.Ground(ctx.DirToHero), Vector2.UnitX);
        int more = 0;
        float wide = 0f;
        for (int i = 0; i < Chains; i++)
        {
            if (!Aside(ctx, s, i, to, out float side)) continue;
            more += MathF.Sign(side);
            wide = MathF.Abs(side) > MathF.Abs(wide) ? side : wide;
        }
        sbyte first = (sbyte)(more > 0 || more == 0 && wide >= 0f ? 1 : -1);
        if (!Points(ctx, s, first, out int chain) && Points(ctx, s, (sbyte)-first, out int other)) (first, chain) = ((sbyte)-first, other);
        return chain < 0 ? default : (first, (byte)(1 << chain));
    }

    /// <summary>사슬에 걸린 부하가 상대를 보는 방향에서 얼마나 옆에 있는가. 자기 오른쪽이 +1, 뒤가 0, 왼쪽이 −1 이다.</summary>
    private static bool Aside(in EnemyCtx ctx, CaptainState s, int chain, Vector2 to, out float side)
    {
        side = 0f;
        if (!ctx.World.Enemies.TryGet(s.Men[chain], out var man) || !man.IsAlive) return false;
        side = Cross(to, MathX.NormalizeOr(Gravedigger.Ground(man.Pos - ctx.Self.Pos), -to));
        return true;
    }

    /// <summary>그쪽으로 비킬 길이 트였고, 그쪽이나 등 뒤의 부하를 당겨 갈 수 있는가. <paramref name="chain"/>은 그쪽으로 가장 벌어진 부하다.</summary>
    private static bool Points(in EnemyCtx ctx, CaptainState s, sbyte lean, out int chain)
    {
        chain = -1;
        var to = MathX.NormalizeOr(Gravedigger.Ground(ctx.DirToHero), Vector2.UnitX);
        float most = float.MinValue;
        for (int i = 0; i < Chains; i++)
            if (Aside(ctx, s, i, to, out float side) && side * lean > most) (most, chain) = (side * lean, i);
        var (self, step) = (ctx.Self, Flat(Rotate(to, HopAngle * lean)) * HopFar);
        return lean != 0 && most > HopBack && ctx.World.Nav.HasClearLine(self.Pos, self.Pos + step, self.Radius);
    }

    private static void Tense(CaptainState s, bool taut, int now)
    {
        if (s.Taut == taut) return;
        s.Taut = taut;
        s.TautTick = now;
        if (!taut) s.Lean = 0;
    }

    private static bool TryHop(in EnemyCtx ctx, CaptainState s, ref ActionState a)
    {
        // 팽팽해진 것이 보인 뒤에야 효력이 있다. 처지면 바로 사라진다.
        if (!s.Taut || ctx.Tick - s.TautTick < Ticks(HopSettle) || !Threatened(ctx, out var off)) return false;
        var self = ctx.Self;
        var to = MathX.NormalizeOr(Gravedigger.Ground(ctx.DirToHero), Vector2.UnitX);
        // 팽팽한 사슬이 알린 쪽으로만 간다. 깃대를 뽑은 뒤에는 탄이 치우친 반대쪽으로 무너지고, 막히면 다른 쪽이다.
        float lean = s.Lean != 0 ? s.Lean : Draw(ctx, s).Lean;
        if (lean == 0f) lean = Cross(to, Gravedigger.Ground(off));
        if (lean == 0f) lean = ctx.Rng.NextFloat() < .5f ? -1f : 1f;
        for (int i = 0; i < (s.Late ? 2 : 1); i++)
        {
            var go = Rotate(to, HopAngle * (i == 0 ? MathF.Sign(lean) : -MathF.Sign(lean)));
            var step = Flat(go) * HopFar;
            if (!ctx.World.Nav.HasClearLine(self.Pos, self.Pos + step, self.Radius)) continue;
            a.Dir = ctx.DirToHero;
            Enter(ctx, s, ref a, Hop);
            (a.Point, a.DashLength) = (Vector2.Normalize(step), step.Length());
            s.HopSide = (sbyte)(Cross(to, go) < 0f ? -1 : 1);
            s.Hops++;
            s.HopTick = ctx.Tick;
            s.RollTick = ctx.Tick + Ticks(HopAgain);
            self.InvulnUntilTick = Math.Max(self.InvulnUntilTick, ctx.Tick + Ticks(HopInvuln));
            Cue(ctx, s.Late ? "slip" : "hop");
            return true;
        }
        return false;
    }

    /// <summary>주인공이 손수 쏜 탄이 곧 몸 곁을 지나는가. <paramref name="off"/>은 탄의 길에서 몸까지의 어긋남이다.</summary>
    private static bool Threatened(in EnemyCtx ctx, out Vector2 off)
    {
        off = default;
        var (w, e) = (ctx.World, ctx.Self);
        foreach (var b in w.Projectiles.Items)
        {
            if (b.Removed || b.Faction != Faction.Hero || b.Speed <= 1f || !Thrown(w, b)) continue;
            var dir = MathX.NormalizeOr(b.Vel, Vector2.Zero);
            var to = e.Pos - b.Pos;
            float along = Vector2.Dot(to, dir), body = b.Radius + e.Radius;
            if (dir == Vector2.Zero || along <= 0f) continue;
            var side = to - dir * along;
            float miss = side.Length();
            if (miss > MathF.Max(HopLane, body)) continue;
            float left = along - MathF.Sqrt(MathF.Max(0f, body * body - miss * miss));
            if (left > b.RangeLeft || left / b.Speed is < HopLate or > HopLead || !w.Nav.ProjectileLineClear(b.Pos, e.Pos)) continue;
            off = side;
            return true;
        }
        return false;
    }

    // 몸 둘레로 퍼지는 주문, 따라오는 탄, 소환물이 쏜 탄, 터져 나온 조각에는 비키지 않는다.
    private static bool Thrown(World w, Projectile b)
    {
        if (b.Weapon is not { } def || def.Pattern is "turret" or "sentry" or "storm" or "summon" or "nova" || def.Targeting?.Type == "facing") return false;
        if (def.Projectile is { IsBound: true } first && first.Def != b.Def) return false;
        if (b.NoHit && b.Def.Emit is null && b.Def.Zap is null) return false;
        return b.Motion switch
        {
            MotionKind.Straight or MotionKind.Wander => true,
            MotionKind.Ricochet => b.HitCount == 0,
            MotionKind.HoverBolt => !IceBoltPattern.Waiting(w, b),
            _ => false,
        };
    }

    // ── 진행 ───────────────────────────────────────────────

    private static void Enter(in EnemyCtx ctx, CaptainState s, ref ActionState a, byte stage)
    {
        a.Stage = stage;
        a.T = 0f;
        a.Hit = false;
        a.Count = 0;
        s.Hang = 0f;
        a.DashLength = stage is Cut or Sweep ? -1f : 0f;     // 음수는 아직 정하지 않은 걸음
        if (stage is not (Halt or Wall)) a.Point = ctx.HeroPos;
        a.From = ctx.Self.Pos;
        s.Landed = false;
        s.Open = stage is Reap or Wall;
        s.Run = 0f;
        ctx.Self.Anim.Play(stage is Cut or Sweep or Lunge ? ClipKind.Attack : ClipKind.Idle, loop: stage is not (Cut or Sweep));
        if (stage != Answer) return;
        s.Answered = true;
        ctx.Self.InvulnUntilTick = Math.Max(ctx.Self.InvulnUntilTick, ctx.Tick + Ticks(Windup(Answer)));
    }

    public ActionStatus Tick(in EnemyCtx ctx, ref PartSlot slot, ref ActionState action)
    {
        ref var a = ref action;
        var s = slot.Captain ??= new();
        var self = ctx.Self;
        if (s.Frozen)
        {
            s.Frozen = false;
            if (a.Stage == Slam) Resume(s, a);
            else Thaw(ref a);
        }
        // 몸이 벌어진 채 절반에 닿으면 기다리지 않고 대답한다.
        if (s.Open && Half(self, s))
        {
            Release(ctx.World, s);
            Enter(ctx, s, ref a, Answer);
            return ActionStatus.Running;
        }
        if (s.Hang > 0f)
        {
            s.Hang -= ctx.Dt;
            self.Vel = Vector2.Zero;
            return ActionStatus.Running;
        }
        float was = a.T;
        a.T += ctx.Dt;
        float now = a.T, windup = Windup(a);
        bool Passed(float at) => now + 1e-5f >= at && was + 1e-5f < at;
        bool strikes = Passed(windup);
        if (now < Lock(a) && a.Stage != Slam && !(a.Stage == Cut && a.Count > 0)) a.Dir = RoyalCombo.Turn(a.Dir, ctx.HeroPos - self.Pos, AimSpeed * ctx.Dt);
        if (a.Stage <= Spring && a.Stage is not (Reap or Answer) && Passed(MathF.Max(.01f, windup - Warn(a)))) Cue(ctx, "snap");
        self.Vel = Vector2.Zero;

        switch (a.Stage)
        {
            case Cut:
                if (a.Count > 0 && Passed(Lock(a))) a.Dir = RoyalCombo.Turn(a.Dir, ctx.HeroPos - self.Pos, CutTurn);
                if (Passed(windup - .11f)) Cue(ctx, a.Count == a.Sub - 1 && a.Sub > 1 ? "last_cut" : "cut");
                Tread(ctx, ref a, was, now, a.Count == 0 ? 22f : a.Count == a.Sub - 1 ? 95f : 55f);
                if (!strikes) break;
                bool last = a.Count == a.Sub - 1 && a.Sub > 1;
                s.Landed = last ? Touches(ctx, a.Dir, 0f, LastCutReach, LastCutHalf) && Strike(ctx, p.LastCutDamage, a.Dir, 12f)
                    : Touches(ctx, a.Dir, 0f, CutReach, CutHalf) && Strike(ctx, p.CutDamage, a.Dir, 0f);
                if (a.Count < a.Sub - 1)
                {
                    a.Count++;
                    a.T = now - windup;
                    a.DashLength = -1f;
                    return ActionStatus.Running;
                }
                Close(s, ref a);
                break;
            case Slam:
                if (!Heave(ctx, s, ref a, was, now)) return Snapped(ctx, s, ref slot, a);
                if (!a.Hit && Passed(Ends(a))) Close(s, ref a);
                break;
            case Lunge:
                if (strikes) Launch(ctx, s, ref a);
                else if (now >= windup) Rush(ctx, s, ref a);
                return ActionStatus.Running;
            case Nail or Spring:
                Leap(ctx, s, ref a, now, Passed(Lock(a)), strikes);
                break;
            case Flail:
                if (Passed(.05f)) Cue(ctx, "haul");
                if (!Whirl(ctx, s, ref a, was, now)) return Snapped(ctx, s, ref slot, a);
                if (Passed(Ends(a))) Close(s, ref a);
                break;
            case Bell:
                if (Passed(.35f)) Cue(ctx, "bell");
                if (!strikes) break;
                if (Mates(ctx, s) is >= 2 and var mates && InFile(ctx, a.Dir, mates > 2 ? BellWide : BellNarrow)) s.Landed = Strike(ctx, p.BellDamage, a.Dir, 0f);
                Cue(ctx, "stab");
                Close(s, ref a);
                break;
            case Reap:
                if (Passed(.05f)) Cue(ctx, "reap");
                if (!strikes) break;
                a.Hit = true;
                s.Jaws = Math.Min(MostJaws, s.Jaws + s.Owed);
                s.Owed = 0;
                Cue(ctx, "jaw");
                break;
            case Answer:
                for (int i = 1; i <= 3; i++)
                    if (Passed(NailEvery * i - .02f)) Cue(ctx, "nail_out");
                if (strikes) Shout(ctx, s, ref a);
                if (Passed(windup + DrawBite)) ctx.World.Presentation.Shake(new ShakeEvent(ctx.Tick, 3f, .2f));
                break;
            case Sweep:
                if (Passed(windup - .11f)) Cue(ctx, "sweep");
                Tread(ctx, ref a, was, now, SweepStride);
                if (strikes) s.Landed = Touches(ctx, a.Dir, 0f, SweepReach, WideHalf) && Strike(ctx, p.SweepDamage, a.Dir, 0f);
                if (Passed(windup + SweepBite)) ctx.World.Presentation.Shake(new ShakeEvent(ctx.Tick, 3f, .2f));
                if (!Passed(windup + RubbleAfter)) break;
                s.Landed |= Touches(ctx, a.Dir, RubbleNear, RubbleFar, WideHalf) && Strike(ctx, p.RubbleDamage, a.Dir, 0f);
                Cue(ctx, "rubble");
                Close(s, ref a);
                break;
            case Halt or Wall:
                if (Passed(a.Stage == Wall ? RamBite : TripBite)) ctx.World.Presentation.Shake(new ShakeEvent(ctx.Tick, a.Stage == Wall ? 4f : 2.5f, .2f));
                break;
            case Hop:
                // 행동이 끝나는 틱의 걸음은 버려지므로 한 틱 먼저 다 간다.
                float over = HopTime - World.Dt, gone = Math.Clamp(now / over, 0f, 1f) - Math.Clamp(was / over, 0f, 1f);
                if (gone > 0f) Go(ctx, a.Point * (a.DashLength * gone));
                break;
        }
        return now + 1e-5f < Length(self) ? ActionStatus.Running : End(ctx, s, ref slot, a);
    }

    // 당기던 부하가 부서졌다. 힘을 주고 있었으면 몸이 헛돈다.
    private ActionStatus Snapped(in EnemyCtx ctx, CaptainState s, ref PartSlot slot, in ActionState a)
    {
        if (a.T > .2f) s.SnapTick = ctx.Tick;
        return End(ctx, s, ref slot, a);
    }

    private ActionStatus End(in EnemyCtx ctx, CaptainState s, ref PartSlot slot, in ActionState a)
    {
        s.Open = false;
        if (a.Stage == Hop) return ActionStatus.Done;
        if (a.Stage == Slam) Release(ctx.World, s);
        bool free = a.Stage is Reap or Answer;
        if (a.Stage == Answer)
        {
            s.Late = true;
            ctx.Self.PhaseSpeed = p.LateSpeed;
        }
        float rest = ctx.Cooldown(s.Late ? p.LateRest : p.Rest);
        slot.Cooldown = free ? 0f : rest;
        s.More = ctx.Tick + Ticks(slot.Cooldown + rest);
        if (!free) s.Last = a.Stage is Halt or Wall ? Lunge : a.Stage;
        return ActionStatus.Done;
    }

    /// <summary>마지막 판정이 끝났다. 맞히지 못했으면 몸이 벌어진다.</summary>
    private static void Close(CaptainState s, ref ActionState a)
    {
        a.Hit = true;
        s.Open = !s.Landed;
    }

    public void Interrupt(in EnemyCtx ctx, ref PartSlot slot, ref ActionState action, InterruptReason why)
    {
        if (slot.Captain is not { } s) return;
        Release(ctx.World, s);
        s.Open = false;
    }

    /// <summary>치기 직전에 얼었다가 풀리면 준비 자세를 조금 되돌려 <see cref="ThawWarning"/>만큼 다시 알린다. 이미 치거나 달리는 중이면 그대로다.</summary>
    private static void Thaw(ref ActionState a)
    {
        if (a.Hit || a.T >= Windup(a) || a.Stage > Spring || a.Stage is Reap or Answer) return;
        a.T = MathF.Min(a.T, Windup(a) - ThawWarning);
    }

    // ── 베기 ───────────────────────────────────────────────

    // 상대와 70px이 될 만큼만 내디딘다. 벽이나 주인공의 몸 앞에서 멎는다.
    private static void Tread(in EnemyCtx ctx, ref ActionState a, float was, float now, float most)
    {
        float strike = Windup(a);
        var floor = Gravedigger.OnFloor(a.Dir, 1f);
        if (a.DashLength < 0f && now + 1e-5f >= strike - StrideTime)
        {
            a.DashLength = Math.Clamp(Floor(ctx) - CutStand, 0f, most);
            while (a.DashLength > 0f && !ctx.World.Nav.HasClearLine(ctx.Self.Pos, ctx.Self.Pos + floor * a.DashLength, ctx.Self.Radius))
                a.DashLength = MathF.Max(0f, a.DashLength - 8f);
        }
        if (a.DashLength <= 0f || was > strike) return;
        float step = (Strode(a, now) - Strode(a, was)) * floor.Length();
        if (step <= 0f || Vector2.Dot(ctx.HeroPos - ctx.Self.Pos, a.Dir) > 0f && ctx.DistToHero - step <= ctx.Contact) return;
        Go(ctx, a.Dir * step);
    }

    /// <summary>앞으로 벌어진 고리 조각에 주인공의 몸이 조금이라도 닿는가.</summary>
    private static bool Touches(in EnemyCtx ctx, Vector2 dir, float near, float far, float half)
    {
        var to = ctx.HeroPos - ctx.Self.Pos;
        float d = Gravedigger.Ground(to).Length(), body = Gravedigger.Body(ctx);
        return d <= far + body && d >= near - body && Gravedigger.Angle(dir, to) <= half + MathF.Asin(MathF.Min(1f, body / MathF.Max(1f, d))) &&
            ctx.World.Nav.ProjectileLineClear(ctx.Self.Pos, ctx.HeroPos);
    }

    /// <summary>때린다. 구르거나 방금 맞아 흘려보냈거나 받아쳤으면 빗나간 것으로 친다.</summary>
    private static bool Strike(in EnemyCtx ctx, float amount, Vector2 dir, float push, DamageCause cause = DamageCause.Body)
    {
        int damage = ctx.FinalDamage(amount);
        if (ctx.Decoy is { } golem)
        {
            SummonPattern.Hurt(ctx.World, golem, damage);
            return true;
        }
        var hero = ctx.World.Hero;
        bool lands = Lands(hero);
        ctx.HitHero(damage, dir, push, cause);
        return lands;
    }

    private static bool Lands(Hero hero) => !hero.Dead && hero.BlinkInvulnTime <= 0f && hero.InvulnTime <= 0f && !HeroGuard.Parrying(hero);

    // ── 내달리기 ────────────────────────────────────────────

    private void Launch(in EnemyCtx ctx, CaptainState s, ref ActionState a)
    {
        a.DashLength = MathF.Min(Floor(ctx) + RunOver, RunMost);
        a.From = ctx.Self.Pos;
        s.Run = 0f;
        Cue(ctx, "lunge");
        Rush(ctx, s, ref a);
    }

    private void Rush(in EnemyCtx ctx, CaptainState s, ref ActionState a)
    {
        var (w, self) = (ctx.World, ctx.Self);
        var tip = Gravedigger.OnFloor(a.Dir, RunTip);
        float reach = RunHalf + Gravedigger.Body(ctx);
        var hero = Gravedigger.Ground(ctx.HeroPos);
        // 지나온 길과 창끝까지를 함께 본다. 구르는 중에는 스쳐 지나가고, 끝나면 그 자리에서 다시 본다.
        if (MathX.DistanceSqToSegment(hero, Gravedigger.Ground(a.From), Gravedigger.Ground(self.Pos + tip)) <= reach * reach &&
            (ctx.Decoy != null || Lands(w.Hero)) && w.Nav.ProjectileLineClear(self.Pos, ctx.HeroPos))
        {
            s.Landed = Strike(ctx, p.LungeDamage, a.Dir, 20f, DamageCause.Charge);
            Stop(ctx, s, ref a, Halt);
            return;
        }
        s.Run += Gravedigger.Ground(self.Pos - a.From).Length();
        a.From = self.Pos;
        float step = MathF.Min(LungeSpeed * ctx.Dt, a.DashLength - s.Run);
        if (step <= .01f)
        {
            Stop(ctx, s, ref a, Halt);
            return;
        }
        var go = Gravedigger.OnFloor(a.Dir, step);
        // 비스듬히 스치는 벽은 타고 지나가고, 마주 박은 벽에서만 멎는다.
        float room = w.Nav.Clearance(self.Pos), ahead = w.Nav.Clearance(self.Pos + go + Vector2.Normalize(go));
        if (ahead < self.Radius && room - ahead > .35f * (go.Length() + 1f) || a.T > Windup(a) + .1f && self.MoveBlockedTime > .05f)
        {
            Cue(ctx, "ram");
            w.Presentation.Shake(new ShakeEvent(ctx.Tick, 2f, .1f));          // 종은 몸보다 늦게 벽을 친다
            Stop(ctx, s, ref a, Wall);
            a.Dir = Against(w.Nav, self.Pos, a.Dir);
            return;
        }
        self.Intent = MoveIntent.Straight(a.Dir, go.Length() / ctx.Dt / MathF.Max(1f, self.MoveSpeed));
    }

    /// <summary>달려온 쪽에서 가까운, 벽을 마주 보는 쪽. 비스듬히 박아도 몸이 벽을 향해 멎어 무기가 늘 같은 거리에서 벽에 닿는다.</summary>
    internal static Vector2 Against(INavWorld nav, Vector2 at, Vector2 dir)
    {
        const float near = 24f;
        var floor = Vector2.Normalize(Gravedigger.Ground(dir));
        var (best, least) = (dir, nav.Clearance(at + Flat(floor * near)));
        for (int i = 2; i <= 11; i++)          // 달려온 쪽에서 가까운 것부터 양쪽으로
        {
            var way = Flat(Rotate(floor, (i % 2 == 0 ? .25f : -.25f) * (i / 2)));
            float clear = nav.Clearance(at + way * near);
            if (clear < least) (best, least) = (Vector2.Normalize(way), clear);
        }
        return best;
    }

    private static void Stop(in EnemyCtx ctx, CaptainState s, ref ActionState a, byte stage)
    {
        bool landed = s.Landed;
        Enter(ctx, s, ref a, stage);
        s.Landed = landed;
        a.Hit = true;
        s.Open = !landed;
        ctx.Self.Intent = MoveIntent.Hold;
    }

    // ── 뛰기 ───────────────────────────────────────────────

    /// <summary>뛰어서 닿는 거리. 부하를 모두 잃은 못박기만 더 멀리 간다.</summary>
    private static float Reach(CaptainState s) => !s.Late && s.Count == 0 ? BareLeap : LeapMost;

    /// <summary>뛰어내릴 몸의 자리와 창끝이 박힐 자리. 몸이 설 곳이 없으면 거짓.</summary>
    private static bool Landing(in EnemyCtx ctx, out Vector2 land, out Vector2 at)
    {
        var (nav, self) = (ctx.World.Nav, ctx.Self);
        var to = ctx.HeroPos - self.Pos;
        float floor = MathF.Min(Floor(ctx), Reach(Slot(self)));
        var dir = MathX.NormalizeOr(to, self.Facing);
        for (float far = MathF.Max(0f, floor - LeapShort); ; far -= 12f)
        {
            far = MathF.Max(0f, far);
            (land, at) = (self.Pos + Gravedigger.OnFloor(dir, far), self.Pos + Gravedigger.OnFloor(dir, MathF.Min(floor, far + LeapShort)));
            if (far <= 0f || nav.HasClearLine(self.Pos, land, self.Radius)) return floor - far <= LeapShort + 24f;
        }
    }

    private void Leap(in EnemyCtx ctx, CaptainState s, ref ActionState a, float now, bool locks, bool lands)
    {
        var self = ctx.Self;
        if (locks)
        {
            a.From = self.Pos;
            Landing(ctx, out s.Land, out a.Point);
            a.Dir = MathX.NormalizeOr(ctx.HeroPos - self.Pos, a.Dir);
            a.DashLength = MathF.Max(1f, Vector2.Distance(a.From, s.Land));
            Cue(ctx, a.Stage == Spring ? "heave" : "leap");
        }
        if (now < Lock(a) || a.Hit) return;
        Go(ctx, Vector2.Lerp(a.From, s.Land, Flown(a.Stage, now)) - self.Pos);
        if (!lands) return;
        var nav = ctx.World.Nav;
        float radius = a.Stage == Nail ? NailRadius : SpringRadius;
        Cue(ctx, a.Stage == Spring ? "drop" : "land");
        if (a.Stage == Spring) ctx.World.Presentation.Shake(new ShakeEvent(ctx.Tick, 4f, .25f));
        s.Landed = Gravedigger.Ground(ctx.HeroPos - a.Point).Length() <= radius + Gravedigger.Body(ctx) && nav.ProjectileLineClear(self.Pos, ctx.HeroPos) &&
            Strike(ctx, a.Stage == Nail ? p.NailDamage : p.SpringDamage, MathX.NormalizeOr(ctx.HeroPos - a.Point, a.Dir), 22f);
        Close(s, ref a);
    }

    // ── 대답 ───────────────────────────────────────────────

    private static void Shout(in EnemyCtx ctx, CaptainState s, ref ActionState a)
    {
        var (w, self) = (ctx.World, ctx.Self);
        a.Hit = true;
        Cue(ctx, "answer");
        Dismiss(w, self, s);
        s.Jaws = s.Owed = 0;
        var to = ctx.HeroPos - self.Pos;
        if (ctx.Decoy != null || Gravedigger.Ground(to).Length() > ShoutReach + w.Hero.Radius || Gravedigger.Angle(a.Dir, to) > ShoutHalf ||
            !w.Nav.ProjectileLineClear(self.Pos, ctx.HeroPos)) return;
        var push = Gravedigger.OnFloor(to, ShoutPush);
        w.Damage.Add(new DamageRequest(EntityId.Hero, self.Id, Faction.Enemy, 0f, 0f, 0f, -1, push, push.Length(), DamageFlags.NoDamage));
    }

    // ── 받는 피해 ───────────────────────────────────────────

    /// <summary>대장과 부하가 받는 피해의 배율. 무방비면 2.5배, 대장을 겨눈 넓은 주문이 부하에 닿으면 25%다.</summary>
    internal static float Taken(World w, Enemy e, in DamageRequest r) =>
        r.From != Faction.Hero ? 1f : Is(e) ? Exposed(e) ? OpenTaken : 1f : IsThrall(e) && Spills(w, r) ? SpillShare : 1f;

    /// <summary>대답하기 전의 절반, 막 하나가 부서진 뒤의 부하처럼 더 내려갈 수 없는 체력에서 피해를 자른다.</summary>
    internal static int Hold(World w, Enemy e, int applied)
    {
        if (Is(e)) return Slot(e).Answered ? applied : Math.Min(applied, Math.Max(0, (int)MathF.Ceiling(e.Hp - e.MaxHp * AnswerAt)));
        if (!IsThrall(e) || Master(w, e) is not { } captain) return applied;
        var s = Slot(captain);
        if (w.Tick < s.GuardUntil) return Math.Min(applied, Math.Max(0, (int)MathF.Ceiling(e.Hp) - 1));
        if (applied >= e.Hp) Broke(w, s, e.Id);
        return applied;
    }

    // ── 자동 조작이 읽는 몸짓 ───────────────────────────────

    /// <summary>바닥 표시 없이 몸으로만 알리는 다음 타격.</summary>
    internal static bool Danger(Enemy e, Vector2 hero, float heroRadius, out Vector2 from, out Vector2 to, out float reach, out float time)
    {
        (from, to, reach, time) = (e.Pos, e.Pos, 0f, 0f);
        if (!Acting(e, out var stage)) return false;
        ref readonly var a = ref e.Action;
        var s = Slot(e);
        if (stage == Slam && Falling(e, s, hero, heroRadius, out from, out reach, out time))
        {
            to = from;
            return true;
        }
        if (a.Hit || stage == Slam) return false;
        float strike = Windup(a), floor = Gravedigger.Ground(hero - e.Pos).Length();
        time = MathF.Max(0f, strike - a.T);
        // 바닥 거리를 그 방향의 화면 거리로 줄인다.
        float squash = Gravedigger.Ground(MathX.NormalizeOr(hero - e.Pos, a.Dir)).Length(), angle = Gravedigger.Angle(a.Dir, hero - e.Pos);
        switch (stage)
        {
            case Cut:
                bool last = a.Count == a.Sub - 1 && a.Sub > 1;
                float stride = a.DashLength < 0f ? Math.Clamp(floor - CutStand, 0f, a.Count == 0 ? 22f : last ? 95f : 55f) : Strode(a, strike) - Strode(a, a.T);
                if (angle > (last ? LastCutHalf : CutHalf) + .4f) return false;
                from = to = e.Pos + Gravedigger.OnFloor(a.Dir, stride);
                reach = (last ? LastCutReach : CutReach) / squash + heroRadius;
                return true;
            case Sweep:
                from = to = e.Pos + Gravedigger.OnFloor(a.Dir, a.DashLength < 0f ? Math.Clamp(floor - CutStand, 0f, SweepStride) : Strode(a, strike) - Strode(a, a.T));
                reach = (a.T < strike ? SweepReach : RubbleFar) / squash + heroRadius;
                if (a.T >= strike) time = strike + RubbleAfter - a.T;
                return angle < WideHalf + .3f && (a.T < strike || floor > RubbleNear - heroRadius);
            case Lunge when a.T >= Lock(a):
                to = e.Pos + Gravedigger.OnFloor(a.Dir, a.T < strike ? MathF.Min(floor + RunOver, RunMost) : MathF.Max(0f, a.DashLength - s.Run));
                reach = RunHalf + heroRadius;
                time += MathF.Max(0f, floor - RunTip - heroRadius) / LungeSpeed;
                return angle < MathF.PI * .5f;
            case Nail or Spring when a.T >= Lock(a):
                from = to = a.Point;
                reach = (stage == Nail ? NailRadius : SpringRadius) / Gravedigger.Ground(MathX.NormalizeOr(hero - a.Point, a.Dir)).Length() + heroRadius;
                return true;
            case Flail when a.T >= Lock(a) && s.Swing.Active:
                if (angle > SwingHalf + .2f || MathF.Abs(floor - s.Swing.Reach) > SwingHit + heroRadius + 12f) return false;
                from = to = e.Pos + Gravedigger.OnFloor(hero - e.Pos, s.Swing.Reach);
                reach = SwingHit / squash + heroRadius;
                float at = MathF.Sign(Cross(Gravedigger.Ground(a.Dir), Gravedigger.Ground(hero - e.Pos))) * angle * s.Swing.Side;
                time = strike + SwingTime * (at + SwingHalf) / (2f * SwingHalf) - a.T;
                return time > 0f;
            case Bell when a.T >= Lock(a):
                (from, to) = (e.Pos + Gravedigger.OnFloor(a.Dir, BellNear), e.Pos + Gravedigger.OnFloor(a.Dir, BellFar));
                reach = (s.Count > 2 ? BellWide : BellNarrow) + heroRadius;
                return s.Count >= 2;
        }
        return false;
    }

    // ── 셈 ─────────────────────────────────────────────────

    private static float Floor(in EnemyCtx ctx) => Gravedigger.Ground(ctx.HeroPos - ctx.Self.Pos).Length();

    private static float Smooth(float u)
    {
        u = Math.Clamp(u, 0f, 1f);
        return u * u * (3f - 2f * u);
    }

    private static float Cross(Vector2 a, Vector2 b) => a.X * b.Y - a.Y * b.X;

    private static Vector2 Rotate(Vector2 v, float angle)
    {
        var (sin, cos) = MathF.SinCos(angle);
        return new(v.X * cos - v.Y * sin, v.X * sin + v.Y * cos);
    }

    /// <summary>바닥에서 잰 차이를 화면의 차이로 눌러 놓는다.</summary>
    private static Vector2 Flat(Vector2 floor) => new(floor.X, floor.Y / FacingMath.IsoYScale);

    /// <summary>이번 틱에 화면에서 <paramref name="step"/>만큼 옮긴다. 둔화는 걸음과 내달리기만 늦추고 이미 뗀 발은 늦추지 않는다.</summary>
    private static void Go(in EnemyCtx ctx, Vector2 step)
    {
        float far = step.Length();
        var self = ctx.Self;
        if (far < 1e-3f) return;
        float slow = self.SlowTime > 0f ? MathF.Max(.05f, 1f - self.SlowPct) : 1f;
        self.Intent = MoveIntent.Straight(step / far, far / ctx.Dt / MathF.Max(1f, self.MoveSpeed) / slow);
    }

    private static int Ticks(float seconds) => MathX.SecondsToTicks(seconds, World.Dt);

    private static void Cue(in EnemyCtx ctx, string pattern) =>
        ctx.World.Presentation.Cue(new CueEvent(ctx.Tick, CueKind.Captain, ctx.Self.Pos, ctx.Self.Def, ctx.Self.Id, pattern));
}
