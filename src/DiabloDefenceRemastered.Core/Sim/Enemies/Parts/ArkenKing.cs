using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Director;

namespace DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

/// <summary>난이도를 맞추는 수는 모두 여기에 있다. 신호와 박자(<see cref="ArkenBody"/>)는 바꾸지 않고 이것만 움직인다.</summary>
public sealed record ArkenKingParams
{
    /// <summary>체력이 이 비율 아래로 내려가면 하던 동작을 마치고 가슴이 열린다. 0 이면 열리지 않는다.</summary>
    public float Wake { get; init; } = .6f;
    /// <summary>체력이 이 비율 아래로 내려가면 갈비뼈가 벌어지고 뼈 다리가 돋는다. 0 이면 2페이즈로 끝까지 싸운다.</summary>
    public float Open { get; init; } = .25f;
    /// <summary>3페이즈에서 체력이 이 비율 아래로 내려가면 왕이 한 번 제 가슴을 붙들어 공격이 멎는다. 0 이면 하지 않는다.</summary>
    public float Hold { get; init; } = .1f;
    /// <summary>한 동작을 마치고 다음 동작을 고르기까지(초). 2페이즈와, 2페이즈에서 노크를 마친 뒤, 3페이즈.</summary>
    public float Rest { get; init; } = .45f;
    public float Rest2 { get; init; } = .6f;
    public float KnockRest { get; init; } = 1f;
    public float Rest3 { get; init; } = .5f;
    /// <summary>다가서는 빠르기(땅 기준 px/초)와 멀 때의 배율(페이즈마다).</summary>
    public float Walk { get; init; } = 72f;
    public float Hurry { get; init; } = 1.5f;
    public float Hurry2 { get; init; } = 1.8f;
    /// <summary>뼈 다리로 달리는 빠르기(화면 기준 px/초)와 멀 때의 배율. 주인공의 달리기(148)보다 빠르다.</summary>
    public float Walk3 { get; init; } = 165f;
    public float Hurry3 { get; init; } = 1.25f;
    /// <summary>판결의 1·2타 · 셋째 · 셋째가 연 균열.</summary>
    public float Cut { get; init; } = 22f;
    public float Verdict { get; init; } = 32f;
    public float Rift { get; init; } = 18f;
    /// <summary>행차의 유령 한 줄 · 닫히는 문 · 봉인 · 봉인의 파장 · 노크 둘 · 넓은 셋째 노크.</summary>
    public float Escort { get; init; } = 24f;
    public float Shut { get; init; } = 30f;
    public float Seal { get; init; } = 38f;
    public float Ring { get; init; } = 22f;
    public float Knock { get; init; } = 18f;
    public float LastKnock { get; init; } = 28f;
    /// <summary>2페이즈에 더해지는 것: 둘러싼 촉수 둘과 다섯이 덮는 셋째 · 촉수 휘두르기 · 판결 뒤의 촉수 · 금에서 솟는 촉수.</summary>
    public float Clutch { get; init; } = 30f;
    /// <summary>1페이즈와 같이 쓰는 공격(베기 · 판결 · 행차 · 문 · 봉인 · 파장)이 2페이즈에서 세지는 배율.</summary>
    public float Fury { get; init; } = 1f;
    public float LastClutch { get; init; } = 44f;
    public float Lash { get; init; } = 40f;
    public float Answer { get; init; } = 34f;
    public float Vein { get; init; } = 28f;
    /// <summary>빈틈에 최대 체력의 이만큼을 맞히면 촉수가 처져 다음 대답 한 번을 거른다.</summary>
    public float Limp { get; init; } = .04f;
    /// <summary>노크가 터지는 반경(땅 기준 px)과 넓은 셋째의 반경, 내려찍은 자리가 터지는 반경.</summary>
    public float Burst { get; init; } = 34f;
    public float LastBurst { get; init; } = 58f;
    public float Slam { get; init; } = 42f;
    public float AnswerBurst { get; init; } = 40f;
    public DefRef<ProjectileDef>? RiftWave { get; init; }
    public DefRef<ProjectileDef>? SealWave { get; init; }
    public EffectRef? Impact { get; init; }
    public EffectRef? SealImpact { get; init; }
    public EffectRef? KnockImpact { get; init; }
    /// <summary>부르는 호위. 살아 있는 수가 <see cref="GuardBelow"/> 아래일 때만, 다른 동작을 <see cref="GuardEvery"/> 번 한 뒤에 부른다.</summary>
    public SummonParams? Guard { get; init; }
    public int GuardBelow { get; init; } = 2;
    public int GuardEvery { get; init; } = 4;
    /// <summary>왕이 무엇을 하든 이만큼(초)마다 호위가 모자라면 상대 둘레의 땅에서 <see cref="RiseCount"/> 마리씩 일어난다. 0 이면 부를 때와 두드릴 때만 나온다. 2페이즈의 상한은 따로 둔다.</summary>
    public float RiseEvery { get; init; }
    public float RiseEvery2 { get; init; }
    public int RiseCount { get; init; } = 2;
    public int RiseCap2 { get; init; } = 4;
    /// <summary>2페이즈에 왕의 동작과 따로 솟는 촉수: 쉬는 사이(초) · 상대를 쫓는 한 줄의 수와 간격(초) · 상대 둘레의 땅에서 한꺼번에 솟는 밭의 수 · 피해 · 반경(px).</summary>
    public float JabEvery { get; init; }
    public int JabRun { get; init; } = 3;
    public float JabGap { get; init; } = .34f;
    public int JabField { get; init; } = 7;
    public float Jab { get; init; } = 20f;
    public float JabBurst { get; init; } = 22f;
    /// <summary>2페이즈에 땅속으로 다니는 것: 다시 쓰기까지(초, 0 이면 쓰지 않는다) · 이보다 멀 때(땅 기준 px) · 솟는 자리에 선 상대가 받는 피해.</summary>
    public float SinkEvery { get; init; }
    public float SinkFrom { get; init; } = 230f;
    public float Gate { get; init; } = 18f;
    /// <summary>3페이즈: 내려찍는 지팡이와 뒤따르는 앞다리 · 앞다리 찌르기 둘과 함께 꽂는 셋째 · 덮치기 · 갈비뼈에서 나온 손과 끌려오는 몸.</summary>
    public float Smash { get; init; } = 30f;
    public float Paw { get; init; } = 22f;
    public float Stab { get; init; } = 20f;
    public float LastStab { get; init; } = 34f;
    public float Pounce { get; init; } = 34f;
    public float Grasp { get; init; } = 16f;
    public float Haul { get; init; } = 26f;
    /// <summary>지진의 첫 진동과 여진 · 등 뒤를 쓰는 촉수 · 낚아채는 촉수와 끌고 온 자리를 내려찍는 지팡이 · 갈라진 몸의 지팡이와 촉수.</summary>
    public float Quake { get; init; } = 28f;
    public float Aftershock { get; init; } = 22f;
    public float Tail { get; init; } = 32f;
    public float Hook { get; init; } = 18f;
    public float HookSlam { get; init; } = 38f;
    public float Twin { get; init; } = 22f;
    /// <summary>문빛이 한 번 지나갈 때 · 갈비뼈로 물기 · 여섯 다리 하나와 내리깔리는 배.</summary>
    public float Shine { get; init; } = 28f;
    public float Maw { get; init; } = 40f;
    public float Gyre { get; init; } = 20f;
    public float Belly { get; init; } = 32f;
    /// <summary>문빛을 다시 쓰기까지(초)와, 빨아들이는 빠르기(화면 px/초). 주인공은 걸어서 66, 뛰어서 148 이다.</summary>
    public float ShineEvery { get; init; } = 14f;
    public float Draft { get; init; } = 96f;
    /// <summary>마지막 타격 뒤 이만큼(초) 지났을 때 상대가 멀리 달아나 있으면 자세를 다 되찾지 않고 뒤쫓는다. 붙어 있는 상대에게는 빈틈이 끝까지 남는다. 0 이면 늘 끝까지 쉰다.</summary>
    public float Haste { get; init; }
    /// <summary>덮친 뒤에도 상대가 멀리 있으면 이만큼까지 거푸 뛴다.</summary>
    public int Leaps { get; init; } = 2;
    /// <summary>연타의 둘째가 끝났을 때 상대가 이보다 멀리 있으면 셋째를 버리고 마법으로 잇는다(땅 기준 px). 0 이면 늘 셋까지 친다.</summary>
    public float Chase { get; init; }
    /// <summary>덮칠 자리를 상대가 달리는 쪽으로 이만큼 앞질러 잡는다(초). 똑바로 달아나면 맞고, 웅크린 것을 보고 꺾으면 비낀다.</summary>
    public float Lead { get; init; } = .35f;
    /// <summary>시험용: 0 이 아니면 이 번호의 공격(<see cref="ArkenMove"/>)만 되풀이한다. 등 뒤를 치는 공격이면 상대를 등지고 시작한다.</summary>
    public int Only { get; init; }
    /// <summary>3페이즈에 땅속의 촉수가 쫓는 사이(초). 0 이면 나오지 않는다.</summary>
    public float JabEvery3 { get; init; }
}

/// <summary>
/// 몰락한 현왕 아르켄(2026-12-29). 1페이즈에서는 왼손으로 가슴을 누른 채 지팡이 하나로 싸운다. 바닥에 표시를 그리지 않고 몸짓과 고리의 빛이 예고다.
/// 공격마다 치는 순간과 뒤따르는 것이 늘 같아, 보고 외우면 피할 수 있다. 1페이즈의 첫 공격은 늘 노크이고, 아직 보이지 않은 공격을 먼저 낸다.
/// 2페이즈는 가슴에서 나온 촉수가 왕의 공격 0.75초 뒤에 한 번 더 친다. 첫 공격은 늘 촉수 휘두르기이고, 나머지는 1페이즈의 공격에 하나씩만 더한 것이다.
/// 왕의 공격과 따로 도는 압박이 한 겹 더 있다(<see cref="Press"/>). 두드린 자리와 상대 둘레에서 죽은 호위가 거듭 일어나고, 2페이즈에는 땅속의 촉수가 상대를 쫓아 줄지어 솟는다. 촉수가 처지면 땅속의 것도 멎는다.
/// 왕은 달려들지 않는다. 떨어져 있는 상대는 양옆에서 닫히는 문과 뒤에서 달려오는 유령 호위대가 왕 쪽으로 몰고(<see cref="ArkenCourt"/>), 붙어 있거나 등 뒤로 돌아간 상대에게는 돌아보지 않고 지팡이를 땅에 박아 발밑과 그 바깥을 차례로 흔든다. 2페이즈에는 촉수로 쓸거나, 낚아채 끌어온다. 지팡이에 맞으면 제자리에서 맞지만, 촉수에 맞으면 크게 밀려나고 잠깐 감긴다(대시로 풀린다).
/// 3페이즈는 골반에서 돋은 뼈 다리 여섯으로 싸운다. 첫 공격은 늘 덮치기이고, 지팡이는 앞다리와 한 박자 엇갈려 떨어진다. 벌어진 갈비뼈는 숨을 들이켜 상대를 빨아들여 물고, 안에서 새는 빛으로 바닥을 훑는다. 죽기 전에 한 번, 왕이 제 가슴을 붙들어 공격이 멎는다.
/// 근접과 마법은 쉬지 않고 이어진다(<see cref="Link"/>). 무엇으로 이어질지는 운이 아니라 상대가 선 거리가 정한다. 한 번 이어진 동작은 다시 이어지지 않아, 끝에는 늘 빈틈이 온다. 행차를 따라 걸어 들어와 치는 것만은 새로 시작한 공격으로 친다. 같은 판결에는 늘 같은 답이 통해야 한다.
/// </summary>
/// <remarks>
/// 슬롯: <c>Fired</c> 싸움이 시작됐다, <c>Form</c> 페이즈(0부터), <c>Cooldown</c> 쉬는 시간, <c>Timer</c> 쉼이 끝나는 틱, <c>Wound</c>·<c>Seen</c>·<c>Limp</c> 빈틈에 맞은 피해와 처진 촉수,
/// <c>Counter</c> 아래 4비트씩 지난 두 동작 · 8비트부터 이번 페이즈에 보인 동작(열두 자리) · 20비트부터 판결을 낸 수(셋까지) · 24비트부터 호위를 부른 뒤의 동작 수. 동작은 페이즈와 상관없이 1페이즈의 이름으로 적고, 2페이즈에서는 호위 자리에 촉수 휘두르기가, 전환 자리에 땅속으로 다니기가, 지진 자리에 등 뒤를 쓰는 촉수가 들어간다. 3페이즈는 갈비뼈가 벌어지는 동작에서 센 차례(<see cref="Turn"/>)로 적는다.
/// 행동: <c>Stage</c> 는 <see cref="ArkenMove"/>, <c>Count</c> 는 이미 맞힌 타격(비트), <c>Point</c> 는 곧 터질 노크의 자리나 봉인이 찍은 자리, <c>Sub</c> 는 터질 노크의 차례(1부터, 0 이면 없음)다. 덮칠 때 <c>From.X</c> 는 뛰는 거리의 배율(<see cref="ArkenBody.Stretch"/>)이고, <c>Sub</c> 는 거푸 뛴 수다. 그 밖에서 1 이면 다른 동작에서 이어진 것이라 다시 이어지지 않는다.
/// </remarks>
public sealed partial class ArkenKing(ArkenKingParams p) : IAbilityPart, IPositioningPart, IDeathHookPart
{
    /// <summary>그림이 읽는 것: 몇 번째 페이즈(0부터)인가, 촉수가 처져 있는가.</summary>
    public static (int Form, bool Limp) Look(Enemy e)
    {
        for (var s = 0; e.Kit is { } kit && s < kit.Count; s++)
            if (kit.Part(e.PhaseIdx, s) is ArkenKing) return (e.Parts[s].Form, e.Parts[s].Limp);
        return default;
    }

    /// <summary>쉬거나 걷는 동안 몸을 돌리는 빠르기(라디안/초).</summary>
    public const float TurnSpeed = 2.8f;
    /// <summary>판결 · 봉인이 닿는 거리, 걸음을 재촉하는 거리와 멎는 거리(땅 기준 px).</summary>
    private const float CutsTo = 160f, SealTo = 190f, HurryFrom = 150f, Stand = 95f;
    /// <summary>닫히는 문 · 행차 · 낚아채기 · 문빛 · 들이켜기 · 여섯 다리를 고르는 거리(땅 기준 px).</summary>
    private const float DoorsFrom = 150f, ParadeFrom = 175f, HookFrom = 110f, HookTo = 280f, ShineFar = 130f, MawFrom = 95f, MawTo = 390f, GyreTo = 180f;
    /// <summary>마법을 마치고 걸어 들어와 치는 동안의 빠르기 배율과, 따라잡지 못하면 그만두는 때(초).</summary>
    private const float Stalk = 1.5f, StalkFor = 1.5f;
    /// <summary>마법을 쓴 뒤 다음 마법을 고르기 전에 걸어서 다가오는 동안(초).</summary>
    private const float StrideFor = .65f;
    /// <summary>이만큼(라디안) 넘게 옆이나 뒤로 돌아간 상대를 촉수로 쓸거나 땅을 흔든다. 그때 상대가 있어야 하는 거리와, 앞에 있는 상대에게 땅을 흔드는 거리(땅 기준 px).</summary>
    private const float Behind = 1.25f, Beyond = 1.6f, QuakeTo = 155f, TailTo = 190f, Hug = 105f;
    /// <summary>달아난 것으로 치는 거리(땅 기준 px)와, 뒤쫓기 전의 짧은 쉼(초).</summary>
    private const float FledFrom = 240f, FledRest = .1f;
    /// <summary>촉수에 맞은 상대가 밀려나는 거리(px). 지팡이의 서너 배다.</summary>
    private const float Fling = 58f;
    /// <summary>금에서 솟은 촉수에 맞았음을 적는 비트.</summary>
    private const int VeinBit = 6;
    /// <summary>휘두른 촉수의 끝이 지나가는 거리(땅 기준 px).</summary>
    private const float LashReach = 190f;
    /// <summary>쉼이 끝난 뒤 이만큼 다가가도 닿지 않으면 멀리 닿는 공격을 다시 고른다(초).</summary>
    private const float Patience = 1.1f;
    /// <summary>땅속에서 솟는 자리: 상대에게서 떨어진 거리와 터지는 반경(땅 기준 px).</summary>
    private const float GateFar = 122f, GateBurst = 46f;
    /// <summary>3페이즈: 앞다리가 닿는 거리 · 덮치기와 손을 고르는 거리(땅 기준 px). 덮치기는 다른 것이 닿지 않을 만큼 멀 때만 한다.</summary>
    private const float PawsTo = 170f, StabTo = 215f, PounceFrom = 260f, GraspFrom = 190f, GraspTo = 330f;
    /// <summary>손에 끌려온 뒤 이 때까지도 상대가 이 거리 안에 있으면 바로 내려찍기로 잇는다(초, 땅 기준 px).</summary>
    private const float HaulAt = 2.72f, HaulTo = 200f;
    /// <summary>덮친 뒤 이 때까지 상대가 이 거리 밖에 있으면 주저앉지 않고 다시 뛴다. 앞다리를 거의 치켜든 데서 시작한다(초, 땅 기준 px, 초). 그보다 가까우면 다리로 찌르며 쫓고, 품에 붙어 있으면 가장 긴 빈틈을 준다.</summary>
    private const float AgainAt = 2.16f, AgainFrom = 235f, AgainSkip = .5f, ChaseFrom = 120f;
    /// <summary>앞질러 덮칠 때 이보다 빠른 것은 이만큼으로 친다(px/초).</summary>
    private const float LeadMost = 240f;
    /// <summary>호위가 땅에서 다 일어나기까지(초).</summary>
    private const float RiseTime = .7f;

    private readonly Summon? _guard = p.Guard is { } guard ? new Summon(guard) : null;

    public ArkenKingParams Params => p;

    public static bool Is(Enemy e) => Part(e) is not null;

    private static ArkenKing? Part(Enemy e)
    {
        for (var s = 0; e.Kit is { } kit && s < kit.Count; s++)
            if (kit.Part(e.PhaseIdx, s) is ArkenKing king) return king;
        return null;
    }

    public bool TryBegin(in EnemyCtx ctx, ref PartSlot slot, ref ActionState action)
    {
        var self = ctx.Self;
        if (!slot.Fired)
        {
            // 등장 연출 동안 서서 지켜본다.
            slot.Fired = true;
            slot.Cooldown = 1.4f;
            slot.Timer = ctx.Tick + slot.Cooldown * World.TicksPerSecond;
            slot.Seen = slot.Start = self.Hp;
            // 시험용: 처음부터 가슴이나 갈비뼈가 열려 있다. 한 페이즈의 난이도만 잴 때 쓴다
            if (p.Wake > .99f) slot.Form = 1;
            if (p.Open > .99f) slot.Form = 2;
            return false;
        }
        Bleed(ctx, ref slot, slot.Form == 1);
        Press(ctx, ref slot);
        Reign(ctx, ref slot);
        action.Dir = self.Facing;
        if (slot.Form == 0 && p.Wake > 0f && self.Hp < self.MaxHp * p.Wake) return Change(ctx, ref slot, ref action, ArkenMove.Wake);
        if (slot.Form == 1 && self.Hp < self.MaxHp * p.Open) return Change(ctx, ref slot, ref action, ArkenMove.Opened);
        if (slot.Form == 2 && !slot.Held && self.Hp < self.MaxHp * p.Hold)
        {
            slot.Held = true;
            return Change(ctx, ref slot, ref action, ArkenMove.Hold);
        }
        if (slot.Cooldown > 0f) return false;
        float far = Ground(ctx.HeroPos - self.Pos).Length(), off = MathF.Abs(KnightGait.Wrap(GateKnightBody.Yaw(self.Facing) - GateKnightBody.Yaw(ctx.HeroPos - self.Pos))), waited = (ctx.Tick - slot.Timer) * ctx.Dt;
        bool clear = ctx.World.Nav.ProjectileLineClear(self.Pos, ctx.HeroPos), dives = slot.Form == 1 && !slot.Limp && p.SinkEvery > 0f && (slot.Counter >> 8 & Shown) != 0 && ctx.Tick >= slot.NextSink;
        if (slot.Next != 0)
        {
            // 마법 뒤로 걸어 들어오는 중이다. 닿으면 그대로 친다
            bool there = clear && far < CutsTo - 14f && off < 1f;
            if (!there && ctx.Tick < slot.NextBy) return false;
            var chase = (ArkenMove)slot.Next;
            slot.Next = 0;
            if (there)
            {
                action = Begin(ctx, ref slot, chase == ArkenMove.Twin && (slot.Form != 1 || slot.Limp) ? ArkenMove.Cuts : chase);
                return true;
            }
        }
        if (!clear && !dives) return false;
        if (slot.Form == 2) return Third(ctx, ref slot, ref action, far, off, waited);
        int counter = slot.Counter, guards = 0;
        var last = (ArkenMove)(counter & 15);
        if (_guard is not null)
            foreach (var e in ctx.World.Enemies.Items)
                if (e.IsAlive && e.Summoner == self.Id) guards++;
        bool risen = slot.Form > 0, calls = !risen && _guard is not null && guards < p.GuardBelow && (counter >> 24 & 15) >= p.GuardEvery;
        Span<float> rate = stackalloc float[(int)ArkenMove.Twin + 1];
        rate.Clear();
        // 새 페이즈의 첫 공격은 정해져 있다. 촉수 휘두르기는 닿는 데까지 다가가서 내되, 상대가 계속 달아나면 못 닿아도 한 번 보여 준다.
        bool lash = risen && !slot.Limp && far < SealTo && off < 1.4f, first = (counter >> 8 & Shown) == 0, arm = risen && !slot.Limp;
        if (!clear) rate[(int)ArkenMove.Wake] = 1f;
        else if (first && risen && !slot.Limp)
        {
            if (lash || waited > Patience) rate[(int)ArkenMove.Guard] = 1f;
        }
        else if (first && !risen) rate[(int)ArkenMove.Knock] = 1f;
        else
        {
            if (far < CutsTo && off < 1f) rate[(int)ArkenMove.Cuts] = arm ? 1.8f : 3f;
            if (far < SealTo && off < 1.2f) rate[(int)ArkenMove.Seal] = 1.8f;
            // 떨어진 상대에게는 다가가지 않고 마법으로 불러들인다. 마법과 마법 사이에는 잠깐 걷는다. 2페이즈에는 제 몸에서 나온 것을 먼저 쓴다
            bool strides = last is ArkenMove.Doors or ArkenMove.Parade or ArkenMove.Hook or ArkenMove.Knock && waited < StrideFor;
            if (far > DoorsFrom && !strides) rate[(int)ArkenMove.Doors] = arm ? 1.2f : 2.4f;
            if (far > ParadeFrom && !strides) rate[(int)ArkenMove.Parade] = arm ? 1.2f : 2.2f;
            if (arm && far is > HookFrom and < HookTo && off < 1f && !strides) rate[(int)ArkenMove.Hook] = 3f;
            if (arm && far < CutsTo + 14f && off < 1f) rate[(int)ArkenMove.Twin] = 3.4f;
            if (off > (arm ? Behind : Beyond) && far < (arm ? TailTo : QuakeTo)) rate[(int)ArkenMove.Quake] = 6f;
            else if (!arm && far < Hug) rate[(int)ArkenMove.Quake] = 1.4f;
            if (far < CutsTo || !strides) rate[(int)ArkenMove.Knock] = arm ? 2f : 1.6f;
            if (calls) rate[(int)ArkenMove.Guard] = 3f;
            if (lash) rate[(int)ArkenMove.Guard] = 2.8f;
            // 멀리 떨어진 상대에게는 땅속으로 간다. 기둥 뒤에 숨은 상대에게는 이것뿐이다.
            if (dives && far > p.SinkFrom) rate[(int)ArkenMove.Wake] = 4f;
        }
        if (p.Only > 0) Single(ctx, rate, p.Only, arm ? ArkenMove.Quake : ArkenMove.None, far);
        if (Choose(ctx, p.Only > 0 ? 0 : counter, rate, waited) is not (> 0 and var pick)) return false;
        action = Begin(ctx, ref slot, (ArkenMove)pick);
        return true;
    }

    /// <summary>이번 페이즈에 보인 동작을 적는 열두 자리.</summary>
    private const int Shown = 4095;

    // 시험용(ArkenKingParams.Only): 한 공격만 남긴다.
    private static void Single(in EnemyCtx ctx, Span<float> rate, int only, ArkenMove rear, float far)
    {
        bool ready = rate[only] > 0f;
        rate.Clear();
        if (!ready && far > QuakeTo) return;
        if (only == (int)rear) ctx.Self.Facing = -ctx.DirToHero;
        rate[only] = 1f;
    }

    // 무게대로 하나를 고른다. 낼 것이 없으면 0 이다.
    private static int Choose(in EnemyCtx ctx, int counter, Span<float> rate, float waited)
    {
        float sum = 0f;
        for (var m = 1; m < rate.Length; m++)
        {
            // 같은 동작을 거듭하지 않고, 이번 페이즈에 아직 안 보인 것을 먼저 낸다.
            if (m == (counter & 15) && !(waited > Patience * 2f)) rate[m] = 0f;
            else if (m == (counter >> 4 & 15)) rate[m] *= .6f;
            if ((counter >> 8 + m & 1) == 0) rate[m] *= 6f;
            sum += rate[m];
        }
        if (sum <= 0f) return 0;
        float roll = ctx.Rng.NextFloat() * sum;
        var pick = 0;
        for (var m = 1; m < rate.Length; m++)
        {
            if (rate[m] <= 0f) continue;
            pick = m;
            if ((roll -= rate[m]) < 0f) break;
        }
        return pick;
    }

    // 페이즈를 넘기거나 붙드는 동작. 날아가던 것과 땅속의 것은 거둔다.
    private static bool Change(in EnemyCtx ctx, ref PartSlot slot, ref ActionState action, ArkenMove move)
    {
        action.Stage = (byte)move;
        slot.Next = 0;
        Projectiles(ctx);
        Dismiss(ctx);
        return true;
    }

    // 3페이즈의 공격을 고른다. 첫 공격은 늘 덮치기다.
    private bool Third(in EnemyCtx ctx, ref PartSlot slot, ref ActionState action, float far, float off, float waited)
    {
        int counter = slot.Counter;
        Span<float> rate = stackalloc float[Turn(ArkenMove.Gyre) + 1];
        rate.Clear();
        if ((counter >> 8 & Shown) == 0) rate[Turn(ArkenMove.Pounce)] = 1f;
        else
        {
            if (far < PawsTo && off < 1f) rate[Turn(ArkenMove.Smash)] = 2.4f;
            if (far < StabTo && off < .8f) rate[Turn(ArkenMove.Stab)] = 2.4f;
            if (far < GyreTo) rate[Turn(ArkenMove.Gyre)] = 2.4f;
            if (far is > MawFrom and < MawTo && off < 1.2f) rate[Turn(ArkenMove.Maw)] = 2.8f;
            // 문빛은 이 몸의 가장 큰 마법이라 때가 되면 거의 먼저 나온다
            if (far > ShineFar && off < 1.2f && ctx.Tick >= slot.NextSink) rate[Turn(ArkenMove.Shine)] = 9f;
            if (off > Behind && far < TailTo) rate[Turn(ArkenMove.Tail3)] = 6f;
            if (off < 1.2f && (far > PounceFrom || waited > Patience)) rate[Turn(ArkenMove.Pounce)] = 1.2f;
            if (off < 1f && far is > GraspFrom and < GraspTo) rate[Turn(ArkenMove.Grasp)] = 2.2f;
        }
        if (p.Only > 0) Single(ctx, rate, Turn((ArkenMove)p.Only), (ArkenMove)Turn(ArkenMove.Tail3), far);
        if (Choose(ctx, p.Only > 0 ? 0 : counter, rate, waited) is not (> 0 and var pick)) return false;
        action = Take(ctx, ref slot, (ArkenMove)((int)ArkenMove.Opened + pick));
        return true;
    }

    private static int Turn(ArkenMove move) => move - ArkenMove.Opened;

    // 3페이즈의 동작을 적어 두고 시작한다.
    private ActionState Take(in EnemyCtx ctx, ref PartSlot slot, ArkenMove move)
    {
        int counter = slot.Counter, pick = Turn(move);
        var action = ActionState.None;
        (action.Dir, action.Stage, action.From) = (ctx.Self.Facing, (byte)move, Vector2.UnitX);
        slot.Counter = pick | (counter & 15) << 4 | (counter >> 8 & Shown | 1 << pick) << 8;
        if (move == ArkenMove.Shine) slot.NextSink = Later(ctx, p.ShineEvery);
        Cue(ctx, CueKind.EnemyWindup, ctx.Self.Pos, move is ArkenMove.Smash or ArkenMove.Shine or ArkenMove.Gyre ? "judgment" : "royal_cuts");
        return action;
    }

    // 고른 동작을 적어 두고 시작한다.
    private static ActionState Begin(in EnemyCtx ctx, ref PartSlot slot, ArkenMove pick)
    {
        int counter = slot.Counter, cuts = counter >> 20 & 3, since = Math.Min(15, (counter >> 24 & 15) + 1);
        var action = ActionState.None;
        (action.Dir, action.Stage, action.From) = (ctx.Self.Facing, (byte)pick, Vector2.UnitX);
        // 바른 박자를 두 번 보여 준 뒤로는 셋에 한 번꼴로 셋째를 늦춘다.
        if (pick == ArkenMove.Cuts)
        {
            if (cuts >= 2 && ctx.Rng.NextFloat() < .36f) action.Stage = (byte)ArkenMove.CutsLate;
            cuts = Math.Min(3, cuts + 1);
        }
        // 촉수가 처져 있으면 1페이즈의 공격이 그대로 나온다. 한 번 거르고 나면 다시 일어선다.
        if (slot.Form > 0 && !slot.Limp)
            action.Stage = (byte)((ArkenMove)action.Stage switch
            {
                ArkenMove.Cuts => ArkenMove.Cuts2, ArkenMove.CutsLate => ArkenMove.Cuts2Late, ArkenMove.Parade => ArkenMove.Parade2,
                ArkenMove.Seal => ArkenMove.Seal2, ArkenMove.Knock => ArkenMove.Knock2, ArkenMove.Wake => ArkenMove.Sink,
                ArkenMove.Quake => ArkenMove.Tail2, ArkenMove.Doors => ArkenMove.Doors2, ArkenMove.Hook => ArkenMove.Hook, ArkenMove.Twin => ArkenMove.Twin, _ => ArkenMove.Lash,
            });
        slot.Limp = false;
        slot.Wound = 0f;
        if (pick == ArkenMove.Guard) since = 0;
        slot.Counter = (int)pick | (counter & 15) << 4 | (counter >> 8 & Shown | 1 << (int)pick) << 8 | cuts << 20 | since << 24;
        switch (pick)
        {
            case ArkenMove.Cuts or ArkenMove.Twin: Cue(ctx, CueKind.EnemyWindup, ctx.Self.Pos, "royal_cuts"); break;
            case ArkenMove.Seal or ArkenMove.Hook or ArkenMove.Doors or ArkenMove.Parade or ArkenMove.Quake: Cue(ctx, CueKind.EnemyWindup, ctx.Self.Pos, "judgment"); break;
            case ArkenMove.Guard when slot.Form == 0: Cue(ctx, CueKind.EnemyWindup, ctx.Self.Pos, "crown"); break;
            case ArkenMove.Wake: Cue(ctx, CueKind.KnightSpike, ctx.Self.Pos, "vein"); break;
        }
        return action;
    }

    public ActionStatus Tick(in EnemyCtx ctx, ref PartSlot slot, ref ActionState action)
    {
        var self = ctx.Self;
        var move = (ArkenMove)action.Stage;
        float before = action.T, now = action.T = before + ctx.Dt;
        if (ArkenBody.Aim(move, now) is > 0f and var rate) action.Dir = RoyalCombo.Turn(action.Dir, move == ArkenMove.Pounce ? MathX.NormalizeOr(Ahead(ctx) - self.Pos, ctx.DirToHero) : ArkenBody.Toward(move, now, ctx.DirToHero), rate * ctx.Dt);
        Advance(ctx, action, move, before, now);
        // 빛이 훑거나 숨이 빨아들이는 동안에는 땅속도 멎는다. 한 번에 하나만 피하게 한다
        if (Hush(move, now) is > 0f and var hush) slot.NextJab = Math.Max(slot.NextJab, Later(ctx, hush));
        if (move is not (ArkenMove.Shine or ArkenMove.Maw or ArkenMove.Wake or ArkenMove.Opened or ArkenMove.Hold)) Press(ctx, ref slot);
        Reign(ctx, ref slot);
        if (move == ArkenMove.Sink) return Sink(ctx, ref slot, ref action, before, now);
        // 기다렸다가 빈틈에 쏟아부은 만큼만 촉수에 쌓인다.
        Bleed(ctx, ref slot, slot.Form == 1 && now > ArkenBody.Open(move));
        if (move > ArkenMove.Opened) Bones(ctx, ref action, move, before, now);
        var blows = ArkenBody.Blows(move);
        for (var n = 0; n < blows.Length; n++)
        {
            bool chop = ArkenBody.Chops(move, n), thud = ArkenBody.Thuds(move, n), drag = ArkenBody.Drags(move, n), bones = move > ArkenMove.Opened && !chop;
            if (ArkenBody.Flesh(move, n) || drag || bones)
            {
                if (Passed(blows[n].On - .2f) && move is not (ArkenMove.Pounce or ArkenMove.Maw)) Cue(ctx, move is ArkenMove.Lash or ArkenMove.Hook || ArkenBody.Tails(move) || ArkenBody.Legs(move, n) > 0 ? CueKind.TendrilSweep : CueKind.KnightLash, self.Pos);
                if ((action.Count >> n & 1) != 0 || !ArkenBody.Touches(move, n, before, now, self.Pos, action.Dir, ctx.HeroPos, Body(ctx))) continue;
                action.Count |= 1 << n;
                if (move == ArkenMove.Hook)
                {
                    // 낚아챈 상대를 곧 내려찍을 자리로 끌고 온다. 감긴 채로는 느려서, 고리가 빛날 때까지 대시로 뿌리쳐야 한다
                    var to = self.Pos + GateKnightBody.Floor(ArkenBody.Way(move, ArkenBody.HookSlamAt) - ArkenBody.Way(move, now), action.Dir) + ArkenBody.Spot(move, action.Dir) - ctx.HeroPos;
                    Hit(ctx, p.Hook, MathX.NormalizeOr(to, -action.Dir), to.Length(), flags: DamageFlags.Grab);
                    continue;
                }
                bool whip = !drag && !bones && ArkenBody.Flesh(move, n) || ArkenBody.Tails(move);
                var (hurt, push) = move switch
                {
                    ArkenMove.Smash => (p.Paw, 16f),
                    ArkenMove.Stab => n == 2 ? (p.LastStab, 30f) : (p.Stab, 14f),
                    ArkenMove.Pounce => (p.Pounce, 40f),
                    ArkenMove.Grasp => drag ? (p.Haul, 36f) : (p.Grasp, 10f),
                    ArkenMove.Maw => (p.Maw, 8f),      // 곧 바깥이 솟으므로 멀리 밀어내지 않는다
                    ArkenMove.Gyre => n == ArkenBody.Gyres ? (p.Belly, 44f) : (p.Gyre, 14f),
                    ArkenMove.Twin => (p.Twin, Fling),
                    ArkenMove.Tail2 or ArkenMove.Tail3 => (p.Tail, Fling),
                    _ => (move == ArkenMove.Lash ? p.Lash : p.Answer, Fling),
                };
                Hit(ctx, hurt, ctx.DirToHero, push, flags: whip ? DamageFlags.Grab : DamageFlags.None);
                continue;
            }
            if (Passed(blows[n].On - .16f)) Cue(ctx, CueKind.EnemyAttack, self.Pos);
            if (thud && Passed(ArkenBody.ThudAt(move, n))) Thud(ctx, ref action, move, n);
            // 벽 너머로 지나간 지팡이는 맞힌 것으로 적지 않는다. 적으면 뒤이은 지진의 첫 진동까지 지나친다
            if ((action.Count >> n & 1) != 0 || !ArkenBody.Touches(move, n, before, now, self.Pos, action.Dir, ctx.HeroPos, Body(ctx)) || !ctx.World.Nav.ProjectileLineClear(self.Pos, ctx.HeroPos)) continue;
            action.Count |= 1 << n;
            Hit(ctx, (thud ? Tap(move) : Chop(move)) * Fury(move), action.Dir, thud ? 12f : 28f);
        }
        if (ArkenBody.SlamAt(move) is > 0f and var slam && Passed(slam)) Slam(ctx, ref action, move, ArkenBody.ChopOf(move));
        if (ArkenBody.AnswerAt(move) is > 0f and var answer && Passed(answer)) Answer(ctx, ref action, move);
        switch (move)
        {
            case ArkenMove.Knock or ArkenMove.Knock2: Knock(ctx, ref action, move == ArkenMove.Knock2, before, now); break;
            case ArkenMove.Seal2: Veins(ctx, ref action, before, now); break;
            case ArkenMove.Quake or ArkenMove.Maw when Passed(ArkenBody.AfterAt(move)): Aftershock(ctx, action); break;
            case ArkenMove.Doors or ArkenMove.Doors2: Lock(ctx, ref slot, ref action, Fury(move), before, now); break;
            case ArkenMove.Parade or ArkenMove.Parade2: Call(ctx, ref slot, action, Fury(move), before, now); break;
            case ArkenMove.Twin:
                // 촉수 끝이 땅을 때린다
                for (var n = 0; n < blows.Length; n++)
                    if (ArkenBody.Flesh(move, n) && Passed(blows[n].On + .05f))
                    {
                        Cue(ctx, CueKind.KnightSlam, self.Pos + ArkenBody.Lands(move, n, now, action.Dir), "answer");
                        ctx.World.Presentation.Shake(new ShakeEvent(ctx.Tick, 2.8f, .16f));
                    }
                break;
            case ArkenMove.Hook when Passed(ArkenBody.HookAt):
                Cue(ctx, CueKind.KnightSlam, self.Pos + GateKnightBody.Floor(new(0f, -ArkenBody.HookLong), action.Dir), "answer");
                ctx.World.Presentation.Shake(new ShakeEvent(ctx.Tick, 3f, .16f));
                break;
            case ArkenMove.Guard when Passed(ArkenBody.GuardAt):
                var call = ActionState.None;
                _guard?.Begin(ctx, ref call);
                break;
            case ArkenMove.Wake:
                if (now < ArkenBody.OpenAt) self.InvulnUntilTick = ctx.Tick + 2;
                if (Passed(.02f))
                {
                    ctx.World.CollapseEnemies(self.Id);
                    Cue(ctx, CueKind.BossPhase, self.Pos);      // 전환 대사와 음악, 방의 불빛, 시점이 이 신호를 듣는다
                }
                if (Passed(ArkenBody.OpenAt)) ctx.World.Presentation.Shake(new ShakeEvent(ctx.Tick, 4f, .4f));
                break;
            case ArkenMove.Opened:
                // 전환 대사와 음악은 2페이즈의 것이라 다시 부르지 않는다. 몸이 찢기는 소리와 다리가 땅을 찍는 소리로만 알린다
                if (now < ArkenBody.RootedAt) self.InvulnUntilTick = ctx.Tick + 2;
                if (Passed(.02f)) ctx.World.CollapseEnemies(self.Id);
                if (Passed(.45f)) Cue(ctx, CueKind.KnightSwell, self.Pos, "gore");
                if (Passed(ArkenBody.GoreAt))
                {
                    Cue(ctx, CueKind.KnightSpike, self.Pos, "gore");
                    ctx.World.Presentation.Shake(new ShakeEvent(ctx.Tick, 6f, .45f));
                }
                if (Passed(2f)) Cue(ctx, CueKind.TendrilSnap, self.Pos);
                foreach (float at in (ReadOnlySpan<float>)[2.44f, 2.67f, 2.86f])
                {
                    if (!Passed(at)) continue;
                    Cue(ctx, CueKind.KnightSlam, self.Pos, "root");
                    ctx.World.Presentation.Shake(new ShakeEvent(ctx.Tick, 2.4f, .14f));
                }
                break;
        }
        if (Link(ctx, ref slot, action, move, before, now) is var next && next.Stage != 0)
        {
            next.PartIndex = action.PartIndex;
            action = next;
            return ActionStatus.Running;
        }
        // 행차의 마지막 줄을 보내고는 그 뒤를 따라 걸어 들어온다. 닿는 거리에 들면 쉬지 않고 친다
        if (ArkenBody.Parades(move) && action.Sub == 0 && Passed(ArkenBody.Calls[^1] + .38f))
        {
            (slot.Next, slot.NextBy) = ((byte)(slot.Form == 1 ? ArkenMove.Twin : ArkenMove.Cuts), Later(ctx, StalkFor));
            (slot.Cooldown, slot.Timer) = (0f, ctx.Tick);
            return ActionStatus.Done;
        }
        bool fled = p.Haste > 0f && move is not (ArkenMove.Wake or ArkenMove.Opened or ArkenMove.Hold or ArkenMove.Guard) && now >= ArkenBody.Open(move) + p.Haste &&
            Ground(ctx.HeroPos - self.Pos).Length() > FledFrom && ctx.World.Nav.ProjectileLineClear(self.Pos, ctx.HeroPos);
        if (now < ArkenBody.Length(move) && !fled) return ActionStatus.Running;
        slot.Cooldown = fled ? FledRest : ctx.Cooldown(slot.Form switch { 0 => p.Rest, 1 => ArkenBody.Knocking(move) ? p.KnockRest : p.Rest2, _ => p.Rest3 }) * ctx.Rng.Range(.85f, 1.15f);
        if (move is ArkenMove.Wake or ArkenMove.Opened) (slot.Form, slot.Counter, slot.Cooldown, slot.Wound, slot.Limp) = ((byte)(move == ArkenMove.Wake ? 1 : 2), 0, .3f, 0f, false);
        slot.Timer = ctx.Tick + slot.Cooldown * World.TicksPerSecond;
        // 새 몸이 첫 공격을 보여 줄 때까지는 땅속이 조용하다
        if (move is ArkenMove.Wake or ArkenMove.Opened) (slot.NextJab, slot.NextRise, slot.JabsLeft, slot.NextSink) = (Later(ctx, 4f), Later(ctx, 2.5f), 0, 0);
        return ActionStatus.Done;

        bool Passed(float at) => before < at && now >= at;
    }

    // 근접에서 마법으로, 마법에서 근접으로 쉬지 않고 잇는다. 무엇으로 이을지는 상대가 선 거리가 정하므로 보고 외울 수 있다. 이을 것이 없으면 Stage 가 0 이다.
    // 찍기 둘 뒤에 물러나면 문이 닫히고, 문에서 왕 쪽으로 빠져나오면 그 자리를 찍는다. 땅을 흔들었는데 달아나면 유령이 쫓는다.
    // 2페이즈는 끝을 촉수가 맺는다: 문에 갇히거나 꼬리에 밀려난 상대를 낚아챈다. 3페이즈는 찌르기에서 물러난 상대를 빛으로 훑고, 손으로 끌어와 내려찍는다.
    private ActionState Link(in EnemyCtx ctx, ref PartSlot slot, in ActionState action, ArkenMove move, float before, float now)
    {
        var none = ActionState.None;
        none.Stage = 0;
        var self = ctx.Self;
        float at = move switch
        {
            ArkenMove.Cuts or ArkenMove.CutsLate or ArkenMove.Cuts2 or ArkenMove.Cuts2Late or ArkenMove.Stab => ArkenBody.TurnAt(move),
            ArkenMove.Doors or ArkenMove.Doors2 => ArkenBody.Turns[^1] + .32f,
            ArkenMove.Quake => 2.25f,
            ArkenMove.Tail2 => 1.95f,
            ArkenMove.Pounce => AgainAt,
            ArkenMove.Grasp => HaulAt,
            _ => -1f,
        };
        if (at < 0f || before >= at || now < at || !ctx.World.Nav.ProjectileLineClear(self.Pos, ctx.HeroPos)) return none;
        float far = Ground(ctx.HeroPos - self.Pos).Length(), off = MathF.Abs(KnightGait.Wrap(GateKnightBody.Yaw(action.Dir) - GateKnightBody.Yaw(ctx.HeroPos - self.Pos)));
        bool arm = slot.Form == 1 && !slot.Limp, snatch = arm && far is > HookFrom and < HookTo && off < 1.2f, lit = ctx.Tick >= slot.NextSink;
        if (move == ArkenMove.Pounce)
        {
            // 덮친 뒤: 조금 물러난 상대는 다리로 찌르며 쫓고, 멀리 달아난 상대는 빛으로 훑는다. 품에 붙어 있으면 가장 긴 빈틈을 준다
            if (far <= ChaseFrom) return none;
            if (far <= AgainFrom) return Then(ctx, ref slot, ArkenMove.Stab);
            if (action.Sub >= p.Leaps) return lit ? Then(ctx, ref slot, ArkenMove.Shine) : none;
            var again = Then(ctx, ref slot, ArkenMove.Pounce);
            (again.Sub, again.T) = ((byte)(action.Sub + 1), AgainSkip);
            return again;
        }
        if (move == ArkenMove.Grasp) return far < HaulTo ? Then(ctx, ref slot, ArkenMove.Smash) : none;
        if (action.Sub != 0) return none;
        switch (move)
        {
            case ArkenMove.Stab: return p.Chase > 0f && far > p.Chase && lit ? Then(ctx, ref slot, ArkenMove.Shine) : none;
            case ArkenMove.Doors or ArkenMove.Doors2:
                if (snatch) return Then(ctx, ref slot, ArkenMove.Hook);
                return far < CutsTo && off < 1.4f ? Then(ctx, ref slot, arm ? ArkenMove.Twin : ArkenMove.Seal) : none;
            case ArkenMove.Quake: return far > ParadeFrom ? Then(ctx, ref slot, ArkenMove.Parade) : none;
            case ArkenMove.Tail2: return snatch ? Then(ctx, ref slot, ArkenMove.Hook) : none;
            default: return p.Chase > 0f && far > p.Chase ? Then(ctx, ref slot, snatch ? ArkenMove.Hook : ArkenMove.Doors) : none;
        }
    }

    private ActionState Then(in EnemyCtx ctx, ref PartSlot slot, ArkenMove move)
    {
        var next = move > ArkenMove.Opened ? Take(ctx, ref slot, move) : Begin(ctx, ref slot, move);
        next.Sub = 1;
        return next;
    }

    // 덮칠 자리. 대시로 훌쩍 뛴 것까지 앞지르지는 않는다.
    private Vector2 Ahead(in EnemyCtx ctx)
    {
        if (ctx.Decoy is not null) return ctx.HeroPos;
        var run = ctx.World.Hero.Vel;
        float speed = run.Length();
        return speed < 1f ? ctx.HeroPos : ctx.HeroPos + run / speed * MathF.Min(speed, LeadMost) * p.Lead;
    }

    // 뼈 다리로 싸우는 동작에서 치는 것 말고 일어나는 일: 덮칠 거리 정하기, 다리와 손이 박힌 땅.
    private void Bones(in EnemyCtx ctx, ref ActionState action, ArkenMove move, float before, float now)
    {
        var self = ctx.Self;
        var w = ctx.World;
        var blows = ArkenBody.Blows(move);
        for (var n = 0; n < blows.Length; n++)
            for (var leg = 0; leg < ArkenBody.Legs(move, n) && Passed(blows[n].Off); leg++)
            {
                Cue(ctx, CueKind.KnightSlam, self.Pos + ArkenBody.LegSpot(move, n, leg, action.Dir), "paw");
                if (leg == 0) w.Presentation.Shake(new ShakeEvent(ctx.Tick, move == ArkenMove.Stab && n == 2 ? 4f : 2.4f, .16f));
            }
        switch (move)
        {
            case ArkenMove.Pounce when Passed(.16f): Cue(ctx, CueKind.KnightSwell, self.Pos, "gore"); break;
            case ArkenMove.Pounce when Passed(ArkenBody.RearAt): Cue(ctx, CueKind.KnightSlam, self.Pos + GateKnightBody.Floor(new(0f, -8.6f), action.Dir), "root"); break;
            case ArkenMove.Pounce when Passed(ArkenBody.LandAt - .3f): Cue(ctx, CueKind.TendrilSweep, self.Pos); break;
            case ArkenMove.Pounce when Passed(ArkenBody.LeapAt):
                action.From = new(Math.Clamp(Ground(Ahead(ctx) - self.Pos).Length() / ArkenBody.Leap, ArkenBody.LeapLeast, ArkenBody.LeapMost), 0f);
                Cue(ctx, CueKind.ArkenLaunch, self.Pos);
                break;
            case ArkenMove.Pounce when Passed(ArkenBody.LandAt):
                EnemyFx.Effect(w, p.Impact, self.Pos, ArkenBody.Splay * .8f, action.Dir);
                Cue(ctx, CueKind.KnightSlam, self.Pos, "pounce");
                w.Presentation.Shake(new ShakeEvent(ctx.Tick, 9f, .34f));
                Crush(ctx, self.Pos, ArkenBody.Splay * .8f);
                break;
            case ArkenMove.Grasp when Passed(ArkenBody.ClawAt):
                Cue(ctx, CueKind.KnightSlam, self.Pos + ArkenBody.ClawSpot(action.Dir), "claw");
                w.Presentation.Shake(new ShakeEvent(ctx.Tick, 3f, .16f));
                break;
            case ArkenMove.Grasp when Passed(ArkenBody.Blows(move)[1].On - .1f):
                Cue(ctx, CueKind.ArkenLaunch, self.Pos);
                break;
            case ArkenMove.Shine: Shine(ctx, ref action, before, now); break;
            case ArkenMove.Maw:
                float draft = ArkenBody.Draft(now, Ground(ctx.HeroPos - self.Pos).Length());
                if (Passed(.30f)) Cue(ctx, CueKind.KnightSwell, self.Pos, "gore");
                if (Passed(ArkenBody.MawFrom)) Cue(ctx, CueKind.KnightSwell, self.Pos, "inhale");
                // 기둥 뒤까지는 빨아들이지 못한다
                if (draft > 0f && ctx.Decoy is null && w.Nav.ProjectileLineClear(self.Pos, ctx.HeroPos)) w.Hero.Drift = -ctx.DirToHero * (p.Draft * draft);
                if (Passed(ArkenBody.BiteAt))
                {
                    // 땅까지 물어뜯어 둘레가 흔들린다. 1페이즈의 지진처럼 바깥이 뒤따라 솟으므로, 숨을 버티고 달아난 사람은 이번에는 다리 사이로 들어온다
                    action.Point = self.Pos + GateKnightBody.Floor(ArkenBody.Way(move, ArkenBody.AfterAt(move)) - ArkenBody.Way(move, now), action.Dir);
                    Cue(ctx, CueKind.KnightSlam, self.Pos + ArkenBody.Bearing(0f, 60f, action.Dir), "bite");
                    Cue(ctx, CueKind.KnightSwell, self.Pos, "quake");
                    w.Presentation.Shake(new ShakeEvent(ctx.Tick, 7f, .3f));
                    w.Presentation.Shake(new ShakeEvent(ctx.Tick, 1.6f, ArkenBody.Fuse));
                }
                break;
            case ArkenMove.Gyre when Passed(ArkenBody.BellyAt):
                EnemyFx.Effect(w, p.Impact, self.Pos, ArkenBody.Belly * .8f, action.Dir);
                Cue(ctx, CueKind.KnightSlam, self.Pos, "pounce");
                w.Presentation.Shake(new ShakeEvent(ctx.Tick, 8f, .3f));
                break;
            case ArkenMove.Hold when Passed(1.22f):
                Cue(ctx, CueKind.KnightSlam, self.Pos, "knock");
                w.Presentation.Shake(new ShakeEvent(ctx.Tick, 2f, .14f));
                break;
        }

        bool Passed(float at) => before < at && now >= at;
    }

    // 가슴의 빛이 상대를 지나가는 순간 맞는다. 다리 사이에는 닿지 않고, 기둥 뒤로는 새지 않는다. 구르며 지나가도 된다.
    private void Shine(in EnemyCtx ctx, ref ActionState action, float before, float now)
    {
        var self = ctx.Self;
        if (Passed(.72f)) Cue(ctx, CueKind.KnightSwell, self.Pos, "gore");
        if (Passed(ArkenBody.ShineFrom - .18f) || Passed(ArkenBody.ShineBack - .14f))
        {
            Cue(ctx, CueKind.KnightSwell, self.Pos, now < ArkenBody.ShineTo ? "shine" : "shine_back");
            ctx.World.Presentation.Shake(new ShakeEvent(ctx.Tick, 2f, .5f));
        }
        var (turn, _, sweep) = ArkenBody.Beam(now);
        var dir = action.Dir;
        if (sweep < 0 || (action.Count >> sweep & 1) != 0) return;
        var way = ctx.HeroPos - self.Pos;
        float far = Ground(way).Length();
        if (far < ArkenBody.ShineNear) return;
        float gap = Off(turn), was = Off(ArkenBody.Beam(before).Turn);
        if (MathF.Abs(gap) > ArkenBody.ShineWide + Body(ctx) / far && (gap * was > 0f || MathF.Abs(gap - was) > 1f)) return;
        action.Count |= 1 << sweep;
        Hit(ctx, p.Shine, ctx.DirToHero, 26f);

        float Off(float beam)
        {
            Vector2 to = Ground(ArkenBody.Bearing(beam, 100f, dir)), at = Ground(way);
            return MathF.IEEERemainder(MathF.Atan2(at.Y, at.X) - MathF.Atan2(to.Y, to.X), MathF.Tau);
        }

        bool Passed(float at) => before < at && now >= at;
    }

    // 한 손으로 찍은 자리가 쿵 울린다. 지팡이에 닿지 않아도 바로 곁이면 맞는다.
    private void Thud(in EnemyCtx ctx, ref ActionState action, ArkenMove move, int n)
    {
        var at = ctx.Self.Pos + ArkenBody.Spot(move, n, action.Dir);
        Cue(ctx, CueKind.KnightSlam, at, "thud");
        ctx.World.Presentation.Shake(new ShakeEvent(ctx.Tick, 2.6f, .14f));
        if ((action.Count >> n & 1) != 0 || !Within(ctx, at, ArkenBody.ThudBurst)) return;
        action.Count |= 1 << n;
        Hit(ctx, Tap(move) * Fury(move), ctx.DirToHero, 12f);
    }

    private float Tap(ArkenMove move) => move == ArkenMove.Twin ? p.Twin : p.Cut;

    // 촉수에 끌려 땅속으로 들어가면, 금이 상대 곁까지 달려간 자리에서 솟아 판결로 잇는다. 땅속에 있는 동안에는 깨어날 때까지 시간이 멎는다.
    private ActionStatus Sink(in EnemyCtx ctx, ref PartSlot slot, ref ActionState action, float before, float now)
    {
        var self = ctx.Self;
        var w = ctx.World;
        self.Intent = MoveIntent.Hold;
        if (now > .3f && now < ArkenBody.SunkAt + .1f) self.InvulnUntilTick = ctx.Tick + 2;
        if (before < ArkenBody.SunkAt && now >= ArkenBody.SunkAt)
        {
            slot.NextSink = Later(ctx, p.SinkEvery);
            Dismiss(ctx);
            action.From = self.Pos;
            action.Point = Gate(ctx);
            self.Pos = self.PrevPos = action.Point;
            self.Vel = Vector2.Zero;
            self.Life = LifeState.Emerging;
            self.WakeTick = self.HiddenUntilTick = Later(ctx, ArkenBody.Under);
            self.InvulnUntilTick = self.WakeTick + 2;
            Cue(ctx, CueKind.KnightSwell, action.Point, "gate");
            var mark = w.Spawner.SpawnTelegraph(new TelegraphSpawn(null, TelegraphShape.Circle, action.Point, action.Point, GateBurst, ArkenBody.Under, Faction.Enemy, self.Id,
                                                                   new BlastSpec(GateBurst, ctx.FinalDamage(p.Gate * p.Fury), null, 24f)));
            if (w.Telegraphs.TryGet(mark, out var gate)) gate.Gate = true;
            action.Sub = 1;
            return ActionStatus.Running;
        }
        if (now < ArkenBody.SunkAt) return ActionStatus.Running;
        if (action.Sub == 1)
        {
            action.Sub = 2;
            action.Dir = ctx.DirToHero;
            w.Presentation.Shake(new ShakeEvent(ctx.Tick, 4f, .25f));
        }
        if (now < ArkenBody.RisenAt) return ActionStatus.Running;
        var next = Begin(ctx, ref slot, ArkenMove.Cuts);
        next.PartIndex = action.PartIndex;
        action = next;
        return ActionStatus.Running;
    }

    // 솟을 자리. 상대의 양옆을 먼저 보고, 막혀 있으면 앞뒤로 돌아가며 찾는다.
    private static Vector2 Gate(in EnemyCtx ctx)
    {
        var w = ctx.World;
        var line = Ground(ctx.Self.Pos - ctx.HeroPos);
        float king = MathF.Atan2(line.Y, line.X), side = ctx.Rng.NextFloat() < .5f ? -1f : 1f;
        ReadOnlySpan<float> turns = [90f, -90f, 60f, -60f, 125f, -125f, 30f, -30f, 180f, 0f];
        foreach (float turn in turns)
        {
            var (s, c) = MathF.SinCos(king + side * turn * MathF.PI / 180f);
            var wish = ctx.HeroPos + new Vector2(c, s / FacingMath.IsoYScale) * GateFar;
            if (EnemyPlacement.TryPlace(w.Nav, ctx.HeroPos, wish, ctx.Self.Radius, new Nav.PlaceReach(ctx.HeroPos, w.Defs.Rules.Spawn?.PathDetour ?? 1.5f, FromHero: true), out var at) &&
                Ground(at - ctx.HeroPos).Length() > GateFar * .7f && w.Nav.ProjectileLineClear(at, ctx.HeroPos)) return at;
        }
        return ctx.Self.Pos;
    }

    private static int Later(in EnemyCtx ctx, float seconds) => ctx.Tick + MathX.SecondsToTicks(seconds, World.Dt);

    // 왕이 무엇을 하든 따로 도는 것: 모자란 호위가 상대 둘레에서 일어나고, 2페이즈에는 땅속의 촉수가 상대를 쫓아 줄지어 솟는다.
    private void Press(in EnemyCtx ctx, ref PartSlot slot)
    {
        if (slot.Form == 2)
        {
            // 땅속에 남은 촉수는 상대를 쫓는 한 줄로만 솟는다. 밭은 2페이즈의 것이다
            if (p.JabEvery3 <= 0f || ctx.Tick < slot.NextJab) return;
            if (slot.JabsLeft == 0)
            {
                Cue(ctx, CueKind.KnightSwell, ctx.HeroPos, "jab");
                slot.JabsLeft = (byte)p.JabRun;
            }
            slot.JabsLeft--;
            slot.NextJab = Later(ctx, slot.JabsLeft > 0 ? p.JabGap : p.JabEvery3 * ctx.Rng.Range(.85f, 1.15f));
            Jab(ctx, ctx.HeroPos, 0f);
            return;
        }
        bool risen = slot.Form > 0;
        float rise = risen ? p.RiseEvery2 : p.RiseEvery;
        if (rise > 0f && slot.NextRise == 0) slot.NextRise = Later(ctx, rise);
        if (rise > 0f && ctx.Tick >= slot.NextRise)
        {
            slot.NextRise = Later(ctx, rise * ctx.Rng.Range(.8f, 1.2f));
            float turn = ctx.Rng.Angle();
            for (var i = 0; i < p.RiseCount; i++)
                Rise(ctx, ctx.HeroPos + new Vector2(MathF.Cos(turn + i * 2.4f), MathF.Sin(turn + i * 2.4f) * .7f) * ctx.Rng.Range(105f, 175f), risen);
        }
        if (!risen || p.JabEvery <= 0f) return;
        if (slot.NextJab == 0) slot.NextJab = Later(ctx, 4f);
        // 처진 촉수는 땅속에서도 힘을 못 쓴다
        if (slot.Limp) (slot.NextJab, slot.JabsLeft) = (Math.Max(slot.NextJab, Later(ctx, 1f)), 0);
        if (ctx.Tick < slot.NextJab) return;
        float rest = p.JabEvery * ctx.Rng.Range(.85f, 1.15f);
        if (slot.JabsLeft == 0)
        {
            Cue(ctx, CueKind.KnightSwell, ctx.HeroPos, "jab");
            slot.Field = !slot.Field;
            if (slot.Field)
            {
                // 밭: 상대 발밑과 그 둘레가 안쪽부터 솟는다. 촉수와 촉수 사이는 몸 하나가 설 만큼 비어 있다.
                slot.NextJab = Later(ctx, rest);
                float turn = ctx.Rng.Angle();
                Jab(ctx, ctx.HeroPos, 0f);
                for (var i = 1; i < p.JabField; i++)
                {
                    float far = i <= p.JabField / 2 ? 78f : 150f, a = turn + i * MathF.Tau / (p.JabField / 2) + (far > 100f ? .5f : 0f) + ctx.Rng.Range(-.2f, .2f);
                    Jab(ctx, ctx.HeroPos + new Vector2(MathF.Cos(a), MathF.Sin(a) * .6f) * far, .05f * i);
                }
                return;
            }
            slot.JabsLeft = (byte)p.JabRun;
        }
        slot.JabsLeft--;
        slot.NextJab = Later(ctx, slot.JabsLeft > 0 ? p.JabGap : rest);
        Jab(ctx, ctx.HeroPos, 0f);
    }

    // 땅속의 촉수가 새로 솟기 시작하지 못하는 동안(초). 이미 금이 간 자리는 그대로 솟는다.
    // 갈라진 몸은 왕 앞의 어디가 비었는지를 몸짓으로 가르치므로, 마지막 타격까지 빈자리에 다른 것이 솟지 않는다. 덮칠 때는 떨어지는 몸과 솟는 촉수가 한자리에 겹치지 않게 뛰기 전부터 비운다.
    private static float Hush(ArkenMove move, float t) => move switch
    {
        ArkenMove.Shine or ArkenMove.Maw => .8f,
        ArkenMove.Twin when t < ArkenBody.Open(move) => .8f,
        ArkenMove.Pounce when t > ArkenBody.LandAt - .3f - ArkenBody.Fuse => ArkenBody.LandAt + .2f - t,
        _ => 0f,
    };

    private void Jab(in EnemyCtx ctx, Vector2 at, float late)
    {
        var w = ctx.World;
        if (!w.Nav.IsInsideMap(at) || w.Nav.Clearance(at) < 12f) return;
        var mark = w.Spawner.SpawnTelegraph(new TelegraphSpawn(null, TelegraphShape.Circle, at, at, p.JabBurst, ArkenBody.Fuse + late, Faction.Enemy, ctx.Self.Id,
                                                               new BlastSpec(p.JabBurst, ctx.FinalDamage(p.Jab), null, 10f)));
        if (w.Telegraphs.TryGet(mark, out var sprout)) sprout.Sprout = true;
    }

    // 죽은 호위 하나가 그 자리의 땅에서 일어난다. 병종마다 정해 둔 수에서 가장 모자란 것이 먼저다.
    private void Rise(in EnemyCtx ctx, Vector2 at, bool risen)
    {
        if (p.Guard is not { } guard) return;
        var w = ctx.World;
        Span<int> lacks = stackalloc int[8];
        int kinds = Math.Min(8, guard.Spawns.Count), alive = 0, pick = 0;
        for (var i = 0; i < kinds; i++) lacks[i] = guard.Spawns[i].Count;
        foreach (var e in w.Enemies.Items)
        {
            if (!e.IsAlive || e.Summoner != ctx.Self.Id) continue;
            alive++;
            for (var i = 0; i < kinds; i++)
                if (guard.Spawns[i].Enemy.Id == e.Def.Id) lacks[i]--;
        }
        if (kinds == 0 || alive >= (risen ? p.RiseCap2 : guard.AliveCap)) return;
        for (var i = 1; i < kinds; i++)
            if (lacks[i] > lacks[pick]) pick = i;
        if (!guard.Spawns[pick].Enemy.IsBound || SpawnGate.Reserve(w, SpawnSource.Summon, 1) < 1) return;
        var def = guard.Spawns[pick].Enemy.Def;
        if (!EnemyPlacement.TryPlace(w.Nav, ctx.Self.Pos, at, EnemyFactory.BodyRadius(w, def, EnemyRank.Normal), new Nav.PlaceReach(ctx.Self.Pos, w.Defs.Rules.Spawn?.PathDetour ?? 1.5f), out var pos)) return;
        var guardsman = EnemyFactory.Create(w, def, EnemyRank.Normal, [], pos, new SpawnContext(SpawnSource.Summon, ctx.Self.Id), LifeState.Emerging);
        guardsman.Summoner = ctx.Self.Id;
        guardsman.DamageMul *= guard.DamageMul;
        guardsman.WakeTick = Later(ctx, RiseTime);
        Cue(ctx, CueKind.KnightSlam, pos, "rise");
    }

    // 줄어든 체력을 센다. 빈틈에 정해진 만큼 맞으면 촉수가 축 처진다.
    private void Bleed(in EnemyCtx ctx, ref PartSlot slot, bool open)
    {
        float lost = slot.Seen - ctx.Self.Hp;
        slot.Seen = ctx.Self.Hp;
        if (!open || lost <= 0f || slot.Limp || p.Limp <= 0f || (slot.Wound += lost) < ctx.Self.MaxHp * p.Limp) return;
        (slot.Limp, slot.Wound) = (true, 0f);
        Cue(ctx, CueKind.TendrilSnap, ctx.Self.Pos);
        ctx.World.Presentation.Shake(new ShakeEvent(ctx.Tick, 1.6f, .14f));
    }

    // 표에 적힌 길만큼 몸을 옮긴다. 상대 몸에 닿으면 더 밀고 들어가지 않지만, 덮치기는 지나간다.
    private static void Advance(in EnemyCtx ctx, in ActionState action, ArkenMove move, float before, float now)
    {
        var self = ctx.Self;
        float stretch = ArkenBody.Stretch(action);
        var go = ArkenBody.Way(move, now, stretch) - ArkenBody.Way(move, before, stretch);
        var step = GateKnightBody.Floor(go, action.Dir);
        if (go.Y < 0f && !ArkenBody.Passes(move) && Vector2.Dot(ctx.HeroPos - self.Pos, action.Dir) > 0f && ctx.DistToHero - step.Length() <= ctx.Contact) return;
        float far = step.Length();
        if (far > 1e-4f) self.Intent = MoveIntent.Straight(step / far, far / ctx.Dt / MathF.Max(1f, self.MoveSpeed));
    }

    // 내려찍은 자리가 터지고 제 호위까지 부순다. 판결의 셋째는 앞으로 균열을 열고, 봉인은 둘레로 파장을 보낸다. 나머지는 그 자리뿐이다.
    private void Slam(in EnemyCtx ctx, ref ActionState action, ArkenMove move, int n)
    {
        var self = ctx.Self;
        var w = ctx.World;
        bool seal = ArkenBody.Seals(move);
        var at = self.Pos + ArkenBody.Spot(move, action.Dir);
        if (seal) action.Point = at;
        if (move == ArkenMove.Quake)
        {
            Shock(ctx, ref action, at, n);
            return;
        }
        EnemyFx.Effect(w, seal ? p.SealImpact ?? p.Impact : p.Impact, at, p.Slam, action.Dir);
        w.Presentation.Shake(new ShakeEvent(ctx.Tick, seal ? 5f : 3.5f, .2f));
        Crush(ctx, at, p.Slam);
        if ((action.Count >> n & 1) == 0 && Within(ctx, at, p.Slam))
        {
            action.Count |= 1 << n;
            Hit(ctx, Chop(move) * Fury(move), ctx.DirToHero, 28f);
        }
        if (!seal && !ArkenBody.Cuts(move)) return;
        if ((seal ? p.SealWave : p.RiftWave) is not { } wave) return;
        var shot = w.Spawner.SpawnProjectile(new EnemyProjectileSpawn(wave.Def, at, action.Dir, ctx.FinalDamage((seal ? p.Ring : p.Rift) * Fury(move)), self.Id, EntityId.Hero));
        EnemyShots.Cue(ctx, wave.Def);
        // 지팡이에 이미 맞은 상대는 거기서 퍼진 균열과 파장에 다시 맞지 않는다.
        if ((action.Count >> n & 1) != 0 && w.Projectiles.TryGet(shot, out var flying)) flying.AddHit(ctx.Decoy?.Id ?? w.Hero.Id);
    }

    // 지진. 지팡이를 박은 순간 왕의 둘레가 통째로 흔들린다. 등 뒤도 마찬가지라 돌아볼 까닭이 없다. 구르며 흘리면 무릎 꿇은 왕이 앞에 남는다.
    private void Shock(in EnemyCtx ctx, ref ActionState action, Vector2 staff, int n)
    {
        var self = ctx.Self;
        action.Point = self.Pos;
        EnemyFx.Effect(ctx.World, p.Impact, staff, p.Slam, action.Dir);
        Cue(ctx, CueKind.KnightSlam, self.Pos, "quake");
        Cue(ctx, CueKind.KnightSwell, self.Pos, "quake");
        ctx.World.Presentation.Shake(new ShakeEvent(ctx.Tick, 7f, .3f));
        ctx.World.Presentation.Shake(new ShakeEvent(ctx.Tick, 1.6f, ArkenBody.AfterAt(ArkenMove.Quake) - ArkenBody.QuakeAt));
        Crush(ctx, self.Pos, ArkenBody.QuakeNear * .8f);
        if ((action.Count >> n & 1) != 0 || !Within(ctx, self.Pos, ArkenBody.QuakeNear)) return;
        action.Count |= 1 << n;
        Hit(ctx, p.Quake, ctx.DirToHero, 8f, true);
    }

    // 여진은 이미 터진 안쪽을 비우고 그 바깥만 친다. 달아난 사람이 맞고, 버틴 사람은 산다.
    private void Aftershock(in EnemyCtx ctx, in ActionState action)
    {
        Cue(ctx, CueKind.KnightSlam, action.Point, "aftershock");
        ctx.World.Presentation.Shake(new ShakeEvent(ctx.Tick, 6f, .3f));
        if (Ground(ctx.HeroPos - action.Point).Length() is var far && (far < ArkenBody.QuakeNear + Body(ctx) || far > ArkenBody.QuakeFar)) return;
        Hit(ctx, p.Aftershock, ctx.DirToHero, 24f, true);
    }

    // 왕의 몸에서 그 자리까지와 둘레에 있던 제 부하를 부순다.
    private static void Crush(in EnemyCtx ctx, Vector2 at, float radius)
    {
        foreach (var e in ctx.World.Enemies.Items)
        {
            if (!e.IsAlive || e.Summoner != ctx.Self.Id || ArkenBody.Near(e.Pos, ctx.Self.Pos, at) > radius * .6f + e.Radius && Ground(e.Pos - at).Length() > radius + e.Radius) continue;
            e.Dead = true;
            e.KillCause = KillCause.Collapse;
        }
    }

    private float Chop(ArkenMove move) => move == ArkenMove.Smash ? p.Smash : move == ArkenMove.Hook ? p.HookSlam : move == ArkenMove.Quake ? p.Quake : ArkenBody.Seals(move) ? p.Seal : p.Verdict;

    // 셋째를 찍은 0.75초 뒤, 어깨 너머로 넘어온 촉수가 늘 같은 자리(그의 왼쪽 앞)를 친다.
    private void Answer(in EnemyCtx ctx, ref ActionState action, ArkenMove move)
    {
        var at = ctx.Self.Pos + ArkenBody.AnswerSpot(move, action.Dir);
        Cue(ctx, CueKind.KnightSlam, at, "answer");
        ctx.World.Presentation.Shake(new ShakeEvent(ctx.Tick, 3f, .18f));
        if ((action.Count >> 3 & 1) != 0 || !Within(ctx, at, p.AnswerBurst)) return;
        action.Count |= 1 << 3;
        Hit(ctx, p.Answer, MathX.NormalizeOr(ctx.HeroPos - at, ctx.DirToHero), Fling, true, DamageFlags.Grab);
    }

    // 찍은 자리에서 뻗은 금 다섯을 따라 촉수가 안쪽부터 솟는다. 금과 금 사이는 비어 있다.
    private void Veins(in EnemyCtx ctx, ref ActionState action, float before, float now)
    {
        if (before < ArkenBody.VeinAt && now >= ArkenBody.VeinAt)
        {
            Cue(ctx, CueKind.KnightSpike, action.Point, "vein");
            ctx.World.Presentation.Shake(new ShakeEvent(ctx.Tick, 3.4f, .22f));
        }
        if (now < ArkenBody.VeinAt || now > ArkenBody.VeinAt + ArkenBody.VeinRun + .1f || (action.Count >> VeinBit & 1) != 0) return;
        float far = Math.Clamp((now - ArkenBody.VeinAt) / ArkenBody.VeinRun, .15f, 1f);
        for (var v = 0; v < ArkenBody.Veins; v++)
        {
            if (ArkenBody.Near(ctx.HeroPos - action.Point, Vector2.Zero, ArkenBody.Vein(v, far, action.Dir)) >= ArkenBody.VeinWide + Body(ctx)) continue;
            action.Count |= 1 << VeinBit;
            Hit(ctx, p.Vein, MathX.NormalizeOr(ctx.HeroPos - action.Point, ctx.DirToHero), 16f, true);
            return;
        }
    }

    // 두드린 순간 상대가 선 땅이 0.75초 뒤에 터진다. 멈추지 않고 걸으면 앞의 둘은 벗어난다. 2페이즈에는 터지는 대신 둘레에서 솟은 촉수가 내려친다.
    private void Knock(in EnemyCtx ctx, ref ActionState action, bool ring, float before, float now)
    {
        var knocks = ArkenBody.Knocks;
        for (var k = 0; k < knocks.Length; k++)
        {
            float at = knocks[k];
            if (before < at + ArkenBody.Fuse && now >= at + ArkenBody.Fuse)
            {
                bool wide = k == knocks.Length - 1;
                float radius = wide ? p.LastBurst : p.Burst;
                if (ring)
                {
                    Cue(ctx, CueKind.KnightSlam, action.Point, wide ? "ring_wide" : "ring");
                    ctx.World.Presentation.Shake(new ShakeEvent(ctx.Tick, wide ? 4f : 2.4f, .16f));
                    if (ArkenBody.Circled(k, action.Point, ctx.Self.Pos, ctx.HeroPos, wide ? 24f : p.Burst, Body(ctx)))
                        Hit(ctx, wide ? p.LastClutch : p.Clutch, MathX.NormalizeOr(ctx.HeroPos - action.Point, ctx.DirToHero), wide ? 40f : 20f, true, DamageFlags.Grab);
                    action.Sub = 0;
                    continue;
                }
                EnemyFx.Effect(ctx.World, p.KnockImpact, action.Point, radius);
                Cue(ctx, CueKind.KnightSlam, action.Point, wide ? "burst_wide" : "burst");
                ctx.World.Presentation.Shake(new ShakeEvent(ctx.Tick, wide ? 4f : 2f, .16f));
                if (Within(ctx, action.Point, radius)) Hit(ctx, wide ? p.LastKnock : p.Knock, MathX.NormalizeOr(ctx.HeroPos - action.Point, ctx.DirToHero), wide ? 26f : 12f, true);
                // 깨진 땅에서 죽은 호위가 일어난다
                for (var i = 0; i < (wide ? 2 : 1); i++) Rise(ctx, action.Point + new Vector2(i == 0 ? -14f : 18f, i == 0 ? 0f : 8f), false);
                action.Sub = 0;
            }
            if (before >= at || now < at) continue;
            action.Point = ctx.HeroPos;
            action.Sub = (byte)(k + 1);
            Cue(ctx, CueKind.KnightSlam, ctx.Self.Pos + GateKnightBody.Floor(ArkenBody.KnockSpot, action.Dir), "knock");
            Cue(ctx, CueKind.KnightSwell, action.Point, "knock");
            ctx.World.Presentation.Shake(new ShakeEvent(ctx.Tick, k == knocks.Length - 1 ? 2.6f : 1.4f, .1f));
        }
    }

    /// <summary>방금 울린 땅이 깨지는 넓이(px)와, 금이 보는 쪽으로 뻗는가.</summary>
    public static (float Size, bool Points) Crater(string? pattern) => pattern switch
    {
        "burst" => (30f, false),
        "burst_wide" => (48f, false),
        "ring" => (22f, false),
        "ring_wide" => (34f, false),
        "answer" => (30f, false),
        "gate" => (40f, false),
        "vein" => (26f, false),
        "jab" => (13f, false),
        "rise" => (16f, false),
        "gore" => (34f, false),
        "root" => (24f, false),
        "paw" => (20f, false),
        "claw" => (28f, false),
        "pounce" or "quake" => (80f, false),
        "aftershock" => (0f, false),
        "door" => (42f, false),
        "thud" => (26f, false),
        "bite" => (58f, false),
        _ => (12f, false),
    };

    public bool TryPosition(in EnemyCtx ctx, ref PartSlot slot, out MoveIntent intent)
    {
        intent = MoveIntent.Hold;
        if (!slot.Fired) return true;
        float far = Ground(ctx.HeroPos - ctx.Self.Pos).Length();
        bool open = ctx.World.Nav.ProjectileLineClear(ctx.Self.Pos, ctx.HeroPos);
        if (open && far < Stand) return true;
        float speed = slot.Form == 2 ? p.Walk3 * (!open || far > HurryFrom ? p.Hurry3 : 1f) : p.Walk * (!open || far > HurryFrom ? slot.Form > 0 ? p.Hurry2 : p.Hurry : 1f);
        // 사람 몸으로는 땅의 거리대로 걷는다. 뼈 다리로는 주인공처럼 화면의 어느 쪽으로든 같은 빠르기로 달려, 뛰어서는 떼어 낼 수 없다
        if (slot.Next != 0) speed *= Stalk;
        float slant = slot.Form == 2 ? 1f : MathF.Max(.1f, Ground(ctx.DirToHero).Length());
        intent = MoveIntent.SeekHero(speed / slant / MathF.Max(1f, ctx.Self.MoveSpeed));
        return true;
    }

    /// <summary>걷거나 쉬는 동안의 바라보는 쪽. 무거운 몸을 천천히 돌린다.</summary>
    internal static Vector2 Watch(Enemy e, Vector2 hero) => RoyalCombo.Turn(e.Facing, hero - e.Pos, TurnSpeed * World.Dt);

    public void Interrupt(in EnemyCtx ctx, ref PartSlot slot, ref ActionState action, InterruptReason why) { }

    // 왕이 쓰러지면 날아가던 균열과 솟으려던 촉수도 함께 멎는다. 이긴 뒤에 맞는 일이 없어야 한다.
    public void OnDeath(in EnemyCtx ctx)
    {
        Projectiles(ctx);
        Dismiss(ctx);
    }

    private static void Projectiles(in EnemyCtx ctx)
    {
        PhaseController.ClearProjectiles(ctx.World, ctx.Self);
        for (var i = ctx.World.Telegraphs.Count - 1; i >= 0; i--)
            if (ctx.World.Telegraphs[i] is { } mark && (mark.Sprout || mark.Gate) && mark.Owner == ctx.Self.Id) ctx.World.Telegraphs.RemoveAt(i);
    }

    /// <param name="ground">땅이 터진 것은 벽과 거리를 가리지 않는다.</param>
    private static void Hit(in EnemyCtx ctx, float damage, Vector2 dir, float knock, bool ground = false, DamageFlags flags = DamageFlags.None)
    {
        if (!ground && !ctx.World.Nav.ProjectileLineClear(ctx.Self.Pos, ctx.HeroPos)) return;
        int final = ctx.FinalDamage(damage);
        if (ctx.Decoy is { } golem) Weapons.SummonPattern.Hurt(ctx.World, golem, final);
        else ctx.HitHero(final, dir, knock, extraFlags: flags);
    }

    private float Fury(ArkenMove move) => move is >= ArkenMove.Lash and < ArkenMove.Opened ? p.Fury : 1f;

    private static bool Within(in EnemyCtx ctx, Vector2 at, float radius) => Ground(ctx.HeroPos - at).Length() < radius + Body(ctx);

    private static void Cue(in EnemyCtx ctx, CueKind kind, Vector2 at, string? pattern = null) =>
        ctx.World.Presentation.Cue(new CueEvent(ctx.Tick, kind, at, ctx.Self.Def, ctx.Self.Id, pattern));

    private static float Body(in EnemyCtx ctx) => ctx.Decoy is { } decoy ? decoy.Radius * .5f : ctx.World.Hero.Radius;

    private static Vector2 Ground(Vector2 v) => new(v.X, v.Y * FacingMath.IsoYScale);

    /// <summary>자동 조작이 읽는 것: 다음에 닿을 선분에서 <paramref name="reach"/>(px) 안에 <paramref name="time"/> 초 뒤 남아 있으면 맞는다.</summary>
    internal static bool Danger(Enemy e, Vector2 hero, float heroRadius, int tick, out Vector2 from, out Vector2 to, out float reach, out float time)
    {
        bool closing = Closing(e, hero, heroRadius, tick, out from, out to, out reach, out time);
        if (Staffed(e, hero, heroRadius, out var a, out var b, out float wide, out float soon) && (!closing || soon < time)) (closing, from, to, reach, time) = (true, a, b, wide, soon);
        return closing;
    }

    // 왕의 몸과 지팡이, 촉수가 곧 칠 자리
    private static bool Staffed(Enemy e, Vector2 hero, float heroRadius, out Vector2 from, out Vector2 to, out float reach, out float time)
    {
        (from, to, reach, time) = (e.Pos, e.Pos, 0f, 0f);
        if (e is not { IsAlive: true, Action.Active: true } || Part(e) is not { } king) return false;
        var p = king.Params;
        var move = (ArkenMove)e.Action.Stage;
        float t = e.Action.T;
        var dir = e.Action.Dir;
        if (ArkenBody.Knocking(move))
        {
            int k = e.Action.Sub - 1;
            if (k < 0) return false;
            time = MathF.Max(0f, ArkenBody.Knocks[k] + ArkenBody.Fuse - t);
            from = to = e.Action.Point;
            // 화면의 세로는 눌려 있어, 피하는 쪽에서 재면 반경이 달라진다.
            bool wide = k == ArkenBody.Knocks.Length - 1;
            reach = (move == ArkenMove.Knock2 ? wide ? ArkenBody.RingFar + 8f : ArkenBody.RingNear : wide ? p.LastBurst : p.Burst) / Ground(MathX.NormalizeOr(hero - from, Vector2.UnitX)).Length() + heroRadius;
            return true;
        }
        if ((move == ArkenMove.Quake || move == ArkenMove.Maw && t >= ArkenBody.BiteAt) && t < ArkenBody.AfterAt(move))
        {
            var heart = t < ArkenBody.ShakeAt(move) ? e.Pos : e.Action.Point;
            var way = MathX.NormalizeOr(hero - heart, dir);
            float far = Ground(hero - heart).Length(), slant = Ground(way).Length();
            if (t < ArkenBody.ShakeAt(move) && far < ArkenBody.QuakeNear + heroRadius)
            {
                // 첫 진동은 땅이 울리는 순간 구르며 흘린다. 미리 달아나면 여진이 기다린다
                if (ArkenBody.QuakeAt - t > .34f) return false;
                (from, to, reach, time) = (hero, hero, heroRadius + 150f, ArkenBody.QuakeAt - t);
                return true;
            }
            if (far < ArkenBody.QuakeNear + heroRadius || far > ArkenBody.QuakeFar) return false;
            // 여진은 가까운 쪽으로 벗어난다. 안쪽은 첫 진동이 지나간 뒤에야 비어 있다
            bool inside = t >= ArkenBody.ShakeAt(move) && far < (ArkenBody.QuakeNear + ArkenBody.QuakeFar) * .5f + 20f;
            from = to = hero + way * (inside ? 24f : -24f);
            (reach, time) = (24f + (inside ? far - ArkenBody.QuakeNear : ArkenBody.QuakeFar - far) / slant + 14f, ArkenBody.AfterAt(move) - t);
            return true;
        }
        if (move == ArkenMove.Shine)
        {
            // 빛이 곧 지나갈 쪽에 있으면 왕의 다리 사이로 파고들게 한다. 가까이 가야 사는 공격이라, 피할 점을 상대의 뒤에 둔다
            var way = hero - e.Pos;
            float far = Ground(way).Length(), turn = KnightGait.Wrap(GateKnightBody.Yaw(way) - GateKnightBody.Yaw(dir)), side = Vector2.Dot(Ground(ArkenBody.Bearing(1f, 100f, dir)), Ground(way)) >= Vector2.Dot(Ground(ArkenBody.Bearing(-1f, 100f, dir)), Ground(way)) ? MathF.Abs(turn) : -MathF.Abs(turn);
            if (far < ArkenBody.ShineNear || MathF.Abs(side) > ArkenBody.ShineSpan + .1f) return false;
            float part = .5f - side / ArkenBody.ShineSpan * .5f, first = ArkenBody.ShineFrom + part * (ArkenBody.ShineTo - ArkenBody.ShineFrom), second = ArkenBody.ShineEnd - part * (ArkenBody.ShineEnd - ArkenBody.ShineBack);
            float due = t < first ? first : t < second ? second : -1f;
            if (due < 0f) return false;
            if (due - t < .4f || far > ArkenBody.ShineNear + 130f)
            {
                // 다리 사이까지 갈 틈이 없으면 빛이 닿는 순간 구른다. 미리 알리면 달아나느라 구를 기력을 다 쓴다
                if (due - t > .34f) return false;
                from = to = hero;
                (reach, time) = (heroRadius + 150f, due - t);      // 훑는 빛은 옆으로 뛰어도 따라잡는다. 뛰어서 벗어날 수 있다고 읽지 않게 넓게 적는다
                return true;
            }
            var away = MathX.NormalizeOr(way, dir);
            from = to = hero + away * 24f;
            (reach, time) = (24f + (far - ArkenBody.ShineNear) / Ground(away).Length() + 14f, due - t);
            return true;
        }
        var blows = ArkenBody.Blows(move);
        float stretch = ArkenBody.Stretch(e.Action);
        for (var n = 0; n < blows.Length; n++)
        {
            var (on, off) = blows[n];
            if (t > off || (e.Action.Count >> n & 1) != 0) continue;
            if (move == ArkenMove.Pounce)
            {
                // 뛰기 전에는 지금 선 자리로, 뛴 뒤에는 정해진 자리로 떨어진다
                bool leapt = t >= ArkenBody.LeapAt;
                from = to = leapt ? e.Pos + GateKnightBody.Floor(ArkenBody.Way(move, off, stretch) - ArkenBody.Way(move, t, stretch), dir) : hero;
                (reach, time) = (ArkenBody.Splay / Ground(MathX.NormalizeOr(hero - from, dir)).Length() + heroRadius, MathF.Max(0f, ArkenBody.LandAt - t));
                return true;
            }
            if (ArkenBody.Drags(move, n))
            {
                to = e.Pos + GateKnightBody.Floor(ArkenBody.Way(move, off) - ArkenBody.Way(move, t), dir);
                (reach, time) = (24f + heroRadius, MathF.Max(0f, on - t));
                return true;
            }
            if (move == ArkenMove.Maw || move == ArkenMove.Gyre && n == ArkenBody.Gyres)
            {
                bool bite = move == ArkenMove.Maw;
                from = to = e.Pos + (bite ? GateKnightBody.Floor(ArkenBody.Way(move, off) - ArkenBody.Way(move, t), dir) + ArkenBody.Bearing(0f, 40f, dir) : Vector2.Zero);
                (reach, time) = ((bite ? ArkenBody.Bite - 20f : ArkenBody.Belly) / Ground(MathX.NormalizeOr(hero - from, dir)).Length() + heroRadius, MathF.Max(0f, (bite ? ArkenBody.BiteAt : ArkenBody.BellyAt) - t));
                return true;
            }
            bool follows = ArkenBody.Aim(move, t) > 0f, chop = ArkenBody.Chops(move, n), thud = ArkenBody.Thuds(move, n);
            var facing = follows ? ArkenBody.Toward(move, t, MathX.NormalizeOr(hero - e.Pos, dir)) : dir;
            var foot = GateKnightBody.Floor(ArkenBody.Way(move, off, stretch) - ArkenBody.Way(move, t, stretch), facing);
            time = MathF.Max(0f, (chop ? ArkenBody.SlamAt(move) : thud ? ArkenBody.ThudAt(move, n) : on + (off - on) * .4f) - t);
            if (ArkenBody.Legs(move, n) is > 0 and var legs)
            {
                // 두 다리가 함께 찍으면 가까운 쪽을 피한다
                float best = float.MaxValue;
                for (var leg = 0; leg < legs; leg++)
                {
                    var spot = e.Pos + foot + ArkenBody.LegSpot(move, n, leg, facing);
                    if (ArkenBody.Near(hero, spot, spot) is var gap && gap >= best) continue;
                    (best, from, to) = (gap, spot, e.Pos + foot);
                }
                reach = 26f + heroRadius;
            }
            else if (move == ArkenMove.Grasp)
            {
                (from, to) = (e.Pos, e.Pos + ArkenBody.ClawSpot(facing));
                reach = 24f + heroRadius;
            }
            else if (move == ArkenMove.Hook && n == 0) (to, reach) = (e.Pos + GateKnightBody.Floor(new(0f, -ArkenBody.HookLong), facing), 16f + heroRadius);
            else if (move == ArkenMove.Twin)
            {
                // 지팡이와 촉수가 함께 떨어진다. 가까운 쪽을 피하면 가운데나 바깥이다
                float best = float.MaxValue;
                foreach (int blow in (ReadOnlySpan<int>)(n < 2 ? [0, 1] : n == 2 ? [2] : [3, 4]))
                {
                    var spot = e.Pos + foot + (ArkenBody.Thuds(move, blow) ? ArkenBody.Spot(move, blow, facing) : ArkenBody.Lands(move, blow, blows[blow].On + .05f, facing));
                    if (ArkenBody.Near(hero, e.Pos + foot, spot) is var gap && gap >= best) continue;
                    (best, from, to) = (gap, e.Pos + foot, spot);
                }
                (reach, time) = (30f + heroRadius, MathF.Max(0f, on + .05f - t));
                return true;
            }
            else if (ArkenBody.Flesh(move, n))
            {
                bool sweep = move == ArkenMove.Lash || ArkenBody.Tails(move);
                from = to = e.Pos + foot + (sweep ? Vector2.Zero : ArkenBody.AnswerSpot(move, facing));
                reach = (sweep ? LashReach : p.AnswerBurst) / Ground(MathX.NormalizeOr(hero - from, facing)).Length() + heroRadius;
                time = MathF.Max(0f, (sweep ? on + .06f : ArkenBody.AnswerAt(move)) - t);
            }
            else if (chop)
            {
                (from, to) = (e.Pos + foot, e.Pos + foot + ArkenBody.Spot(move, facing));
                reach = p.Slam + heroRadius;
            }
            else
            {
                (from, to) = (e.Pos + foot, e.Pos + foot + ArkenBody.Spot(move, n, facing));
                reach = ArkenBody.ThudBurst * .8f + heroRadius;
            }
            // 아직 따라 도는 중이면 어디로 가든 마주 보고 친다. 고리가 빛난 뒤에 비켜야 놓친다.
            if (follows) reach += 150f;
            return true;
        }
        if (move == ArkenMove.Seal2 && t < ArkenBody.VeinAt + ArkenBody.VeinRun)
        {
            float best = float.MaxValue;
            for (var v = 0; v < ArkenBody.Veins; v++)
            {
                var end = ArkenBody.Vein(v, 1f, dir);
                float gap = ArkenBody.Near(hero - e.Action.Point, Vector2.Zero, end);
                if (gap >= best) continue;
                (best, from, to) = (gap, e.Action.Point, e.Action.Point + end);
            }
            (reach, time) = (ArkenBody.VeinWide + heroRadius, MathF.Max(0f, ArkenBody.VeinAt - t));
            return true;
        }
        return false;
    }
}
