using DiabloDefenceRemastered.Core.Save;

namespace DiabloDefenceRemastered.Scenes;

/// <summary>
/// 이야기의 흐름과 저장 슬롯(2026-12-28). 숲길 → 제사장 → 납골당을 한 줄기로 잇고, 슬롯이 멈춘 자리의 장면을 만든다.
/// <list type="bullet">
/// <item>새 게임 = <see cref="Begin"/>: 슬롯을 비우고 숲길의 컷신부터.</item>
/// <item>이어 하기·불러오기 = <see cref="Resume"/>: 납골당 안이면 그 방의 입구, 아니면 숲길의 그 구간이나 제사장.</item>
/// <item>납골당의 판이 끝나면 <see cref="WakeAtShrine"/> 으로 제사장의 관 곁에서 깨어나거나 <see cref="Descend"/> 로 바로 다시 내려간다.</item>
/// </list>
/// 장면을 만들기만 한다. 스택에 올리는 것은 부르는 화면이 한다.
/// </summary>
public sealed class Journey(GameFlow flow)
{
    private ISaveService Save => flow.App.Save;

    /// <summary>새 이야기를 <paramref name="slot"/> 에 시작한다. 그 슬롯에 있던 진행은 지워진다(묻는 것은 화면).</summary>
    public IScene Begin(int slot)
    {
        Save.Create(slot);
        return flow.NeedsHeroSelect() ? new HeroSelectScene(flow, hero => Walk(Save.Place, hero)) : Walk(Save.Place, flow.ResolveHero());
    }

    /// <summary>슬롯이 멈춘 자리에서 잇는다. 비었거나 읽을 수 없는 슬롯이면 null.</summary>
    public IScene? Resume(int slot)
    {
        if (!Save.Select(slot)) return null;
        var hero = flow.ResolveHero();
        if (!Save.HasRun) return Walk(Save.Place, hero);
        string why;
        if (Save.PeekRun() is { } run)
        {
            try
            {
                var o = flow.App.Options.Run with { MetaRanks = Save.MetaRanks, Milestones = Save.Milestones, FirstRun = flow.FirstRun };
                return new PlayScene(flow, new RunSession(flow.Defs, flow.App.Modules, run, o), continued: true);
            }
            catch (RunSnapshotMismatchException e) { why = e.Message; }
        }
        else why = "깨진 파일";
        // 게임이 바뀌어 하던 판을 이을 수 없으면 그 판만 치우고 제사장에서 다시 시작한다
        flow.Log.Warn($"이어 하기 못 함: {why}");
        Save.RejectRun(why);
        return Walk(Save.Place, hero, lostRun: true);
    }

    /// <summary>납골당의 판이 끝난 뒤 제사장의 관 곁에서 깨어난다. 제사장이 없는 시험 데이터면 타이틀로 간다.</summary>
    public IScene WakeAtShrine(HeroClassDef? hero) =>
        Save.Hub is { } hub ? Walk(new PlaceData { Stage = hub.Id, Awake = true, Returned = true }, hero) : new TitleScene(flow);

    /// <summary>납골당으로 내려간다. 새 판이 1번 방부터 시작한다.</summary>
    public PlayScene Descend(HeroClassDef? hero, StageDef? act = null) => new(flow, NewRun(hero, act));

    private PlayScene Walk(PlaceData place, HeroClassDef? hero, bool lostRun = false) =>
        new(flow, NewRun(hero, flow.Defs.Stages.Get(place.Stage), place.ToMemory()), continued: place.Awake) { LostRun = lostRun };

    /// <summary>판 하나 열기: 씨앗 = <see cref="GameFlow.NextSeed"/>, 다음 판은 새 씨앗.</summary>
    private RunSession NewRun(HeroClassDef? hero, StageDef? stage, Core.Sim.Road.RoadMemory? road = null)
    {
        var seed = flow.NextSeed;
        flow.NextSeed = GameFlow.Reseed(seed);
        return new RunSession(flow.Defs, flow.App.Modules, flow.CreateRunStart(hero, seed, stage) with { Road = road });
    }
}
