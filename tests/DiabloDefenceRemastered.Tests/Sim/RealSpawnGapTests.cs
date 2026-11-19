using DiabloDefenceRemastered.Core.Data.Loading;
using DiabloDefenceRemastered.Core.Modules;
using DiabloDefenceRemastered.Core.Sim.Autoplay;
using DiabloDefenceRemastered.Core.Sim.Director;
using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Sim;

/// <summary>
/// 첫 플레이(2026-11-11) 관찰 "방 2 의 1:12 에 적이 하나도 없는 틈" — 실제 데이터 판에서 생존 단계(유예 뒤) 틱마다 살아 있는 적 수(시야 밖 포함)를 세어
/// 0 이 이어지는 가장 긴 구간을 본다. 방 첫머리(유예 3초 뒤 누적기가 0 에서 차오르는 동안 — 기획 2.4·2.5 대로)는 따로 적고,
/// 그 방에 첫 적이 나온 뒤의 틈도 단언한다. 관찰된 "방 2 의 1:12"(남은 시간 — 방 2 는 75초라 방 시계 0:03 = 유예 끝)는 이 첫머리였다(최대 2.5초) —
/// 방의 첫 무리를 생성이 열린 틱에 바로 내게 고친 뒤로는 첫머리도 0.5초 안이어야 한다.
/// </summary>
public sealed class RealSpawnGapTests(ITestOutputHelper output)
{
    /// <summary>
    /// 생존 단계에서 적 0 이 이만큼(초) 넘게 이어지면 틈으로 본다 — 바닥값. 2026-11-18 육성 개편 1단계: 실제 기준은 그 순간 생성 구간에서 유도한 값
    /// max(이 값, 다음 무리 크기 ÷ per_second)다(<see cref="AllowedEmptySeconds"/>). 감독은 누적기가 무리 크기만큼 차야 무리를 내므로, 주인공이 나오자마자 다 지우면
    /// 다음 무리까지 그만큼 비는 것이 데이터 대로다(방 1 = 0.8/초·해골 ×3 → 3.75초). 시작 마법서에서 포이즌 익스플로전이 빠져 자동 조작의 첫 주문이 세지자
    /// 씨앗 1 방 1(39.3s)에서 2.07초 틈이 드러났다 — 생성률 데이터는 그대로 두고 시험이 데이터에서 기준을 읽게 했다.
    /// </summary>
    private const float MaxEmptySeconds = 2f;

    /// <summary>지금 틱의 허용 틈(초): max(<see cref="MaxEmptySeconds"/>, 다음 무리 크기 ÷ 지금 구간 per_second).</summary>
    private static float AllowedEmptySeconds(World w) =>
        DirectorSystem.CurrentInterval(w) is { PerSecond: > 0f } iv ? MathF.Max(MaxEmptySeconds, Math.Max(1, w.DirectorState.NextSize) / iv.PerSecond) : MaxEmptySeconds;

    [Theory, Trait("Category", TestCategories.Scenario)]
    [InlineData(1UL)]
    [InlineData(7UL)]
    [InlineData(23UL)]
    public void Act1_SurvivePhase_NeverEmptyForLong(ulong seed)
    {
        TestCategories.RequireEnabled(TestCategories.Scenario);
        var ctx = GameModules.CreateContext();
        var data = DataLoader.Load(RealData.Dir, ctx.Parts, ctx.Validators);
        Assert.False(data.HasErrors, string.Join("\n", data.Errors));
        var defs = data.Defs;
        var session = new RunSession(defs, GameModules.CreateContext(),
            new RunStart(seed, defs.Stages.Get("stage_cathedral"), null, new RunOptions { God = true }, 0));
        var policy = new AutoplayPolicy(AutoplayVisit.None);
        var limit = MathX.SecondsToTicks(40 * 60f, World.Dt);
        var worst = 0;
        var worstAt = "";
        var worstOver = float.NegativeInfinity;   // (틈 − 허용) 가장 큰 값(초)
        var worstOverAt = "";
        var streak = 0;
        var startWorst = 0;
        var startStreak = 0;
        RoomState? seenRoom = null;
        for (var ticks = 0; ticks < limit; ticks++)
        {
            var w = session.World;
            while (w.AwaitingChoice != ChoiceKind.None) Choose(w, policy);
            w.Command = policy.Next(w);
            w.Simulation!.Step();
            if (w.Outcome is RunOutcome.Victory or RunOutcome.Defeat) break;
            // 해골왕 처치 뒤 승리 대기(3s — 남은 적은 무너짐)는 판이 끝나는 중이라 틈으로 보지 않는다. 보스 방 "보스 중" 이 40/1.2(v0.9.5 — 기획 10.3)로 줄어
            // 그 3초 안에 새 무리가 오지 않을 수 있다(보스 묶음 A 에서 드러남 — 씨앗 7 의 2.98s)
            if (w.Outcome == RunOutcome.VictoryPending) { streak = 0; continue; }
            // 생존 끝 생성 줄임(2026-11-19 spawn_taper — 일부러 적을 줄여 정리를 짧게) 구간은 틈으로 보지 않는다
            if (w.Room is { } room && room.SpawningOpen && Core.Sim.Director.DirectorSystem.Taper(w) >= 1f)
            {
                var alive = SpawnGate.Alive(w);
                if (alive > 0) seenRoom = room;
                if (!ReferenceEquals(seenRoom, room))
                {
                    startStreak++;
                    startWorst = Math.Max(startWorst, startStreak);
                }
                else if (alive == 0)
                {
                    streak++;
                    var over = streak * World.Dt - AllowedEmptySeconds(w);
                    if (over > worstOver)
                    {
                        worstOver = over;
                        worstOverAt = $"방 {room.Plan.Number} 방 시계 {room.ClockTicks * World.Dt:0.0}s 틈 {streak * World.Dt:0.00}s 허용 {AllowedEmptySeconds(w):0.00}s";
                    }
                }
                else streak = 0;
                if (streak > worst)
                {
                    worst = streak;
                    worstAt = $"방 {room.Plan.Number} 방 시계 {room.ClockTicks * World.Dt:0.0}s 누적 {w.DirectorState.Accumulator:0.00} 다음 {w.DirectorState.NextDef?.Id}×{w.DirectorState.NextSize}"
                              + $" 띠 {w.DirectorState.BandSpawns} 입구 대체 {w.DirectorState.EntryFallbacks} 낸 수 {w.DirectorState.IntervalSpawned}";
                }
            }
            else streak = startStreak = 0;
            if (w.Room is { Phase: RoomPhase.Exit }) session.Advance();
        }
        Assert.True(startWorst * World.Dt <= 0.5f, $"유예 뒤 첫 적까지 {startWorst * World.Dt:0.00}s — 방의 첫 무리는 생성이 열린 틱에 나와야 한다");
        output.WriteLine($"seed={seed} 방 첫머리(유예 뒤 첫 적까지) 가장 김 = {startWorst * World.Dt:0.00}s, 첫 적 뒤 가장 긴 적 0 = {worst * World.Dt:0.00}s ({worstAt})");
        Assert.True(worstOver <= 0f, $"생존 단계에서 적 0 이 생성률 허용보다 {worstOver:0.00}s 더 이어졌다: {worstOverAt} (가장 긴 틈 {worst * World.Dt:0.00}s — {worstAt})");
    }

    private static void Choose(World w, AutoplayPolicy policy)
    {
        var p = w.Progression!;
        switch (w.AwaitingChoice)
        {
            case ChoiceKind.Chest:
                p.OpenChest();
                break;
            case ChoiceKind.Reward:
            {
                var offer = p.RewardOffer();
                p.ChooseReward(Math.Clamp(policy.PickCard(offer), 0, offer.Cards.Count - 1));
                break;
            }
            default:
            {
                var offer = p.Offer();
                if (offer.Cards.Count == 0) p.Skip();
                else p.Choose(Math.Clamp(policy.PickCard(offer), 0, offer.Cards.Count - 1));
                break;
            }
        }
    }
}
