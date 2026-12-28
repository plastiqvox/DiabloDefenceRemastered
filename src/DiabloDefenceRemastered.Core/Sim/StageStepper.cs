namespace DiabloDefenceRemastered.Core.Sim;

/// <summary>앱 틱 하나에서 일어난 일.</summary>
public enum StageStep : byte
{
    /// <summary>스테이지 틱을 하나 돌았다.</summary>
    Stepped,
    /// <summary>선택 대기(레벨업·상자·보상) — 오버레이가 받는다.</summary>
    AwaitingChoice,
    /// <summary>히트 스톱.</summary>
    Frozen,
    /// <summary>슬로모션 중 이번 앱 틱은 쌓기만 했다.</summary>
    Stretched,
    /// <summary>판이 끝났다(Victory·Defeat).</summary>
    Finished,
    /// <summary>방을 나간다(v0.7 — <c>Room.Phase == Exit</c>). 돌지 않는다 — 앱이 어두워짐 가운데 <c>RunSession.Advance()</c> 를 부른다(3.6).</summary>
    RoomExit,
}

/// <summary>
/// 스테이지 틱을 돌릴지 정하는 규칙 한 곳 (설계서 3.3). PlayScene.FixedTick 은 앱 틱마다 <see cref="AppTick"/> 를 부르기만 한다.
/// 판정 순서(v0.7.1 → v0.9): 끝난 판 → 선택 대기 → 상인 창 → 방 나감 → 히트 스톱 → 슬로모션.
/// - 선택 대기면 돌지 않는다(같은 앱 틱에 오버레이가 올라간다). 나감 단계와 선택 대기가 같이 있으면 선택 대기가 먼저다.
/// - 상인 창(v0.9, 6.19 — <c>Room.Shop.Open</c>)이면 돌지 않고(시간 멈춤) 명령을 상인 창에 넘긴다(<c>ShopInput.AppTick</c> — 입력 잠금·고르기·다시 굴리기·떠나기, WP3).
///   돌려주는 값은 <see cref="StageStep.AwaitingChoice"/>(<c>World.AwaitingChoice</c> 는 None 그대로 — 앱은 레벨업 오버레이를 올리지 않고 <c>Room.Shop.Open</c> 으로 상인 창을 그린다).
/// - 방 나감(<c>Room.Phase == Exit</c>)이면 돌지 않고 <see cref="StageStep.RoomExit"/>. <c>Outcome == Running</c> 일 때만 — 끝나 가는 판(<c>…Pending</c>)은 돌아서 끝난다.
/// - 히트 스톱: <see cref="World.FreezeTicks"/> 동안 돌지 않는다.
/// - 슬로모션: 틱 길이는 그대로, 앱 틱마다 배율을 쌓아 1 이 될 때만 한 번 돈다 → 고정 Dt·결정성 유지.
/// 일시정지는 여기 규칙이 아니다(오버레이 PausesBelow 가 PlayScene 을 부르지 않는다).
/// 도착 대기(2026-12-02 — <c>RoomFlow.ArrivalHold</c>): 방에 들어와 도착 포탈이 닫힐 때까지는 돌되 명령을 비운다.
/// </summary>
public static class StageStepper
{
    private const float StretchEpsilon = 1e-4f;

    public static StageStep AppTick(World world, PlayerCommand command)
    {
        var sim = world.Simulation ?? throw new InvalidOperationException("월드에 시뮬레이션이 없다(SimulationBuilder.Build 를 거치지 않음)");

        if (world.Outcome is RunOutcome.Victory or RunOutcome.Defeat) return StageStep.Finished;
        if (world.AwaitingChoice != ChoiceKind.None) return StageStep.AwaitingChoice;
        if (Shops.ShopInput.AppTick(world, command)) return StageStep.AwaitingChoice;   // v0.9 상인 창(WP3 이음새)
        if (world.Room?.Phase == RoomPhase.Exit && world.Outcome == RunOutcome.Running) return StageStep.RoomExit;

        world.FreezeHeld = world.FreezeTicks > 0;
        if (world.FreezeHeld)
        {
            world.FreezeTicks--;
            return StageStep.Frozen;
        }

        if (world.SlowMoAppTicks > 0)
        {
            world.SlowMoAppTicks--;
            world.SlowMoStretch += world.SlowMoScale;
            if (world.SlowMoStretch < 1f - StretchEpsilon) return StageStep.Stretched;
            world.SlowMoStretch = MathF.Max(0f, world.SlowMoStretch - 1f);
        }
        else world.SlowMoStretch = 0f;

        world.Command = Run.RoomFlow.ArrivalHold(world) ? PlayerCommand.None : command;   // 도착 포탈이 닫힐 때까지 명령을 받지 않음(2026-12-02)
        sim.Step();
        return StageStep.Stepped;
    }

    /// <summary>
    /// 보간 alpha (설계서 3.2). 슬로모션 중에는 늘임 누적값(앱 누적기 값을 쓰면 위치가 몇 프레임 멈췄다 뛴다), 아니면 누적기 값.
    /// 히트 스톱 동안은 1 — 틱은 그대로인데 누적기 값만 0 → 1 을 되풀이하면 움직이던 것이 한 틱 거리를 오가며 떨린다.
    /// 일시정지 중 마지막 값 고정·캡처 alpha = 1 은 부르는 쪽이 정한다.
    /// </summary>
    public static float Alpha(World world, float accumulatorAlpha) =>
        world.SlowMoAppTicks > 0 ? Math.Clamp(world.SlowMoStretch, 0f, 1f) : world.FreezeHeld ? 1f : accumulatorAlpha;
}
