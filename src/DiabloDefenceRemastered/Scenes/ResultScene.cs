using DiabloDefenceRemastered.Core.Sim.Progression;
using DiabloDefenceRemastered.Rendering;
using DiabloDefenceRemastered.UI;

namespace DiabloDefenceRemastered.Scenes;

public readonly record struct WeaponDamageLine(WeaponDef Weapon, float Damage, float PerSecond, int Level, int Casts, int Kills);
public readonly record struct PassiveLine(PassiveDef Def, int Level, SkillTip Tip);

/// <summary>
/// 결과 화면이 읽는 것 (설계서 8.1 — v0.7.1: <c>RunSession.Conclude()</c> 뒤의 <see cref="RunState"/> 만). 저장 결과(<see cref="RunResult"/>)·앞 기록·방 줄·무기별 피해.
/// 단계 2 wp6(기획 12.4 v0.9): <see cref="GoldSpent"/> = <c>RunStats.GoldSpent</c>(<c>쓴 금화</c>·<c>RESULT gold_spent</c>), <paramref name="Equipment"/> = 판 끝 장비 여섯 칸.
/// </summary>
public sealed record ResultSummary(RunResult Result, ulong Seed, StageDef StartAct, HeroClassDef? Hero, StageDef ReachedAct,
                                   IReadOnlyList<RoomRecord> Rooms, IReadOnlyList<WeaponDamageLine> Weapons, RunRecord? Previous,
                                   RunStats Stats, IReadOnlyList<PassiveLine> Passives, string? FatalHit,
                                   IReadOnlyList<EquipItem?> Equipment, bool Forfeited = false)
{
    public int GoldSpent => Stats.GoldSpent;
    public int Shards => Stats.Shards;
    /// <summary>죽은 판이면 저장에 남길 한 줄, 이겼거나 포기했으면 null.</summary>
    public Core.Save.FallenData? Fallen { get; init; }

    public static List<PassiveLine> PassiveLines(World world)
    {
        var list = new List<PassiveLine>();
        for (var i = 0; i < PassiveSlots.SlotCount; i++)
            if (world.Hero.Passives[i] is { Def: { } def } slot && SkillInfo.Passive(world, i) is { } tip)
                list.Add(new PassiveLine(def, slot.Level, tip));
        return list;
    }

    private static string? Death(World world)
    {
        if (!world.Hero.Dead) return null;
        var attack = world.FatalCause switch
        {
            DamageCause.Charge => "돌진", DamageCause.Projectile => "투사체",
            DamageCause.Hazard => "지속 피해", DamageCause.Explosion => "자폭",
            DamageCause.Telegraph => "폭발", _ => "공격"
        };
        return world.FatalEnemy is { } enemy ? $"{enemy}의 {attack}" : attack;
    }
    /// <summary>
    /// 판 끝 정산 뒤 값으로 결과를 만든다(8.3): <c>HeroClassId = World.HeroClass.Id</c>(없으면 <c>rules.hero.class</c>), 깊이 = <c>RunState.Depth</c>·그 액트,
    /// 걸린 시간 = <c>ElapsedTicks</c> 초, 레벨 = 마지막 방의 성장 모듈(없으면 짐), 처치·금화 = <c>RunState.Stats</c>.
    /// 앞 기록(<c>BestRecord</c>)은 <c>RecordResult</c> 전에 읽는다(<c>새 기록</c> 표시).
    /// </summary>
    public static ResultSummary From(GameFlow flow, RunState run, World lastWorld)
    {
        var hero = lastWorld.HeroClass ?? run.HeroClass ?? flow.DefaultHero();
        var heroId = hero?.Id ?? "";
        var victory = lastWorld.Outcome == RunOutcome.Victory;
        var seconds = run.ElapsedTicks / (float)World.TicksPerSecond;
        var level = lastWorld.Progression?.Level ?? run.Carry?.Level ?? 1;
        var result = new RunResult(run.StartAct.Id, heroId, victory, run.Depth, run.Act.Act.Id, seconds, level, run.Stats.Kills, run.Stats.Gold);

        var weapons = new List<WeaponDamageLine>();
        // 도중에 교체한 주문을 남기고, 한 번도 쓰지 않은 최종 주문도 함께 표시한다.
        var spells = run.Stats.Spells.ToDictionary(s => s.Id);
        for (var i = 0; i < WeaponSlots.SlotCount; i++)
        {
            var slot = lastWorld.Hero.Weapons[i];
            if (slot.Def is not { } def) continue;
            spells[def.Id] = spells.GetValueOrDefault(def.Id) with { Id = def.Id, Level = slot.Level };
        }
        foreach (var s in spells.Values.OrderByDescending(s => s.Damage))
            if (flow.Defs.Weapons.TryGet(s.Id, out var def))
                weapons.Add(new WeaponDamageLine(def, s.Damage, seconds > 0f ? s.Damage / seconds : 0f, s.Level, s.Casts, s.Kills));
        var previous = heroId.Length > 0 ? flow.App.Save.BestRecord(run.StartAct.Id, heroId) : null;
        return new ResultSummary(result, run.Seed, run.StartAct, hero, run.Act.Act, [.. run.Rooms], weapons, previous,
                                 run.Stats, PassiveLines(lastWorld), victory ? null : Death(lastWorld), [.. lastWorld.Hero.Equipment],
                                 Forfeited: !victory && !lastWorld.Hero.Dead)
        {
            Fallen = victory ? null : Core.Save.FallenData.From(lastWorld, run.Act.Act.Id, run.Depth.Room, level),
        };
    }

    public bool NewRecord => RunText.IsNewRecord(Previous, Result);
}

/// <summary>
/// 결과 (설계서 8.1, 기획 12.4). 들어올 때 <c>RESULT</c> 로그 한 줄 → <c>RecordResult</c> → 음악 <c>title</c> → 화면 신호 <c>result</c>(<c>--capture-on result</c>·<c>--exit-on-result</c>).
/// 메뉴 <c>제사장에서 깨어나기</c> / <c>바로 다시 내려가기</c>(같은 시작 액트·직업, 새 씨앗) / <c>타이틀로 나가기</c>. 자동 조작은 메뉴 대기 뒤 바로 다시 내려간다.
/// 보스 묶음 B: 열린 뒤 <c>rules.level_up.input_lock</c>(0.4s) 동안 메뉴 입력을 버린다 — 판 중 대시 키 <c>Space</c> 가 <c>Confirm</c> 도 겸해서,
/// 연타하다 죽으면 결과 화면이 열리자마자 다음으로 넘어가 결과를 못 본다(레벨업 창과 같은 잠금).
/// </summary>
public sealed partial class ResultScene(GameFlow flow, ResultSummary summary) : IScene
{
    private readonly MenuList _menu = CreateMenu();
    private readonly IReadOnlyList<EquipItem?> _equipment = summary.Equipment;
    private readonly RoomStripCell[] _path = ResultPath(summary);
    private Vector2? _mouse;

    // 미리 보기에서도 저장이나 판 종료 처리 없이 실제 선택지를 그린다.
    private static MenuList CreateMenu()
    {
        // 위쪽은 보상과 이정표에 445까지 내주고, 두 번째 줄 아래는 대사 자리로 남긴다.
        var menu = new MenuList(480, 449, spacing: 34, width: 260) { TextSize = 16 };
        menu.SetItems([
            new MenuItem("제사장에서 깨어나기") { TextSize = 20 },
            new MenuItem("바로 다시 내려가기") { Bounds = new RectF(267, 483, 473, 507) },
            new MenuItem("타이틀로 나가기") { Bounds = new RectF(487, 483, 693, 507) },
        ]);
        return menu;
    }

    private const int Wake = 0, Again = 1;

    private static RoomStripCell[] ResultPath(ResultSummary run)
    {
        var depth = run.Result.Reached;
        return run.ReachedAct.Rooms.Select(room =>
        {
            var record = run.Rooms.FirstOrDefault(r => r.Act == depth.Act && r.Number == room.Number);
            var last = room.Number == depth.Room && !run.Result.Victory;
            return new RoomStripCell(room.Number, room.Kind, !last && record.Number != 0, last, record.RewardId);
        }).ToArray();
    }

    private readonly SpellChoice _choice = new(flow);
    private SceneStack? _stack;
    private long _openTick;

    public bool PausesBelow => false;
    public bool DrawsBelow => false;
    public ResultSummary Summary => summary;
    public MenuList Menu => _menu;
    /// <summary>이긴 판이면 이번이 그 액트의 몇 번째 클리어인지(1 = 첫 클리어, 2026-11-18), 아니면(또는 세지 않는 저장) 0.</summary>
    public int ClearNth { get; private set; }
    /// <summary>클리어 파편 덩이(액트 <c>rewards.clear_shards</c>, 판에 모은 파편과 함께 저장에 더함). 0 이면 없음.</summary>
    public int ClearShards { get; private set; }
    public int BossShards { get; private set; }
    /// <summary>읽기 전용 저장이면 보유량 대신 저장 실패 안내를 보인다.</summary>
    public bool Saved { get; private set; } = true;
    /// <summary>이 판에서 처음 넘은 해금 이정표.</summary>
    public IReadOnlyList<string> NewMilestones { get; private set; } = [];

    private int LockTicks => (int)MathF.Round((flow.Defs.Rules.LevelUp?.InputLock ?? 0.4f) * World.TicksPerSecond);

    /// <summary>열린 뒤 메뉴 입력 잠금이 아직 걸려 있나(앱 틱으로 셈).</summary>
    public bool InputLocked => flow.Now.Value - _openTick < LockTicks;

    public void Enter(SceneStack stack)
    {
        _stack = stack;
        _openTick = flow.Now.Value;
        flow.LogScene("Result");
        flow.Log.Info(RunLog.Result(summary.Result, summary.Seed, summary.GoldSpent));
        if (summary.Result.HeroClassId.Length > 0) flow.App.Save.RecordResult(summary.Result);
        // 2026-11-18 첫 클리어 플래그(육성 개편 1단계 — 요구 7): 이긴 판이면 그 액트 클리어 수를 세고 몇 번째인지에 따라 파편 덩이(첫 +200 · 둘째 +40 · 그 뒤 +15 — 액트 clear_shards)
        // 영구 재화(2026-11-15 — 죽어도 모은 만큼 남음)와 클리어 수·덩이를 한 번에 쓴다(사이에 꺼져 덩이만 빠지는 일이 없게)
        // 도달 깊이로 넘은 이정표를 같이 쓰고 이번에 해금된 항목을 보인다.
        var reached = Core.Sim.Progression.MetaProgress.Reached(flow.Defs, summary.ReachedAct.Id, summary.Result.Reached, summary.Result.Victory,
            summary.Rooms.Any(room => room.Act == summary.Result.Reached.Act && room.Number == summary.Result.Reached.Room && room.ClearTick >= 0));
        // 심연에 놓일 시체는 사람이 실제로 죽은 판이어야 한다: 자동 조작·개발 옵션 실행은 남기지 않는다
        var saved = flow.App.Save.RecordRunEnd(summary.Shards, summary.Result.Victory ? summary.ReachedAct.Id : null, reached,
            flow.App.Options.DevRun ? null : summary.Fallen);
        NewMilestones = saved.NewMilestones ?? [];
        foreach (var id in NewMilestones) flow.Log.Info($"META milestone={id}");
        ClearNth = saved.ClearNth;
        ClearShards = saved.ClearShards;
        BossShards = saved.BossShards;
        Saved = saved.Saved;
        if (Saved && summary.Result.Victory) _choice.Open();
        if (summary.Result.Victory) flow.Log.Info(RunLog.Clear(summary.ReachedAct.Id, ClearNth, ClearShards));
        flow.App.Audio?.PlayMusic("title");
        if (Saved && summary.Shards + ClearShards + BossShards > 0)
            flow.App.Audio?.PlayUi(Core.Audio.UiKeys.ShardGain);
        flow.Signal("result");
        if (flow.App.Options.ExitOnResult) flow.Quit();   // --exit-on-result(밸런스 측정): RESULT 를 쓴 뒤 바로 끝
    }

    public void Exit() => flow.App.Audio?.StopDialogue();

    public void FixedTick(in AppTick t, InputFrame input)
    {
        flow.Now = t;
        _mouse = flow.MouseVirtual(input);
        if (InputLocked) return;
        if (_choice.Handle(input, _mouse)) return;
        if (ChangeTab(input)) return;
        var pick = _menu.Update(input, _mouse, out var moved);
        if (moved) flow.App.Audio?.PlayUi("menu_move");
        if (pick >= 0) Choose(pick);
    }

    public void AutoStep(IAutoplayDriver bot)
    {
        if (!InputLocked && bot.Ready(this)) Choose(Again);
    }

    public void Choose(int index)
    {
        flow.App.Audio?.PlayUi("menu_select");
        _stack?.Replace(index switch
        {
            Wake => flow.Journey.WakeAtShrine(summary.Hero),
            Again => flow.Journey.Descend(summary.Hero),
            _ => new TitleScene(flow),
        });
    }

    public void Draw(RenderContext rc, float alpha)
    {
        if (flow.Canvas is not { } c) return;
        c.Begin(rc);
        OssuaryBackdrop.Draw(c, flow.App, (flow.Now.Value - _openTick + alpha) / World.TicksPerSecond);

        DrawHeading(c);
        var pathY = 102f;
        RoomPathArt.Draw(c, flow.App, _path, pathY, _mouse, out var hovered);
        DrawStats(c);
        Divider(c, 313);
        c.Text("착용 장비", new Vector2(463, 329), 15, Theme.TextDim);
        DrawRewards(c);
        var gear = Hud.DrawEquipmentRow(c, flow.App, _equipment, 537, 324, 30, 35, _mouse);
        Ui.Stud(c, 480, 495, Theme.Brass);
        _menu.Draw(c);
        DrawStatTip(c);

        if (hovered >= 0)
        {
            var cell = _path[hovered];
            var tip = RoomPathArt.Tip(flow.App, cell);
            var state = cell.Current ? (summary.Forfeited ? "포기한 방" : "전사한 방") : cell.Past ? "돌파한 방" : "미도달";
            Hud.DrawTip(c, tip with { Sub = state, Lines = RoomLines(cell) }, RoomPathArt.Box(hovered, _path.Length, pathY));
        }
        if (gear is { } hit)
        {
            var name = ItemText.SlotName(hit.Slot);
            var item = _equipment[(int)hit.Slot];
            Hud.DrawTip(c, item is null ? new SkillTip(name, "미착용", [], [])
                : new SkillTip(ItemText.Name(item, flow.Defs), item.Magic ? $"마법 · {name}" : name,
                    [ItemText.OneLine(item, flow.Defs, flow.Defs.Rules.Equipment)], []), hit.Box);
        }
        _choice.Draw(c);
        PlayScene.DrawSubtitle(c, flow.App.Audio?.Subtitle, 524f);
        c.End();
    }

    private void DrawHeading(UiCanvas c)
    {
        var r = summary.Result;
        var title = r.Victory ? "승리" : summary.Forfeited ? "도전을 포기했습니다" : "당신은 죽었습니다";
        var tint = r.Victory ? Theme.Focus : new Rgb(210, 78, 58);
        var half = c.MeasureText(title, 40).X / 2 + 17;
        Ui.Rule(c, 254, 480 - half, 46, Theme.Brass);
        Ui.Rule(c, 480 + half, 706, 46, Theme.Brass);
        Ui.Stud(c, 480 - half, 46, Theme.Brass);
        Ui.Stud(c, 480 + half, 46, Theme.Brass);
        Ui.Centered(c, title, 480, 23, 40, r.Victory ? Theme.Bronze : Theme.DarkRed);
        Ui.Centered(c, title, 480, 21.5f, 40, tint);

        var place = RunText.RoomLine(summary.ReachedAct, r.Reached.Room) + $"   ·   Lv {r.Level}";
        if (summary.FatalHit is { } cause) place += $"   ·   사망 원인   {cause}";
        if (r.Victory && summary.ReachedAct.Rooms.LastOrDefault()?.Boss is { IsBound: true } boss)
            place += $"   ·   {boss.Def.Name} 처치";
        if (summary.NewRecord) place += summary.Previous?.BestDepth is null ? "   ·   첫 기록" : "   ·   최고 기록 경신";
        Ui.Centered(c, place, 480, 74, Fit(c, place, 17, 605), summary.NewRecord ? Theme.Focus : Theme.Text);
    }

    private static readonly Rgb Engraving = new(211, 177, 117);
    private static void Divider(UiCanvas c, float y)
    {
        Ui.Rule(c, 208, 746, y, Theme.Brass, 0.75f);
        Ui.Stud(c, 480, y, Theme.Brass);
    }

    private void DrawRewards(UiCanvas c)
    {
        if (flow.Defs.Rules.Meta is not { } meta) return;
        c.Text(meta.Currency.Name, new Vector2(216, 323), 16, Engraving);
        Ui.Right(c, $"+{RunText.Number(summary.Shards + ClearShards + BossShards)}", 419, 321, 19, Theme.Focus);
        // 미리 보기에서는 실제 저장 잔액과 예시 획득량을 섞지 않는다.
        if (_stack is not null)
            Ui.Right(c, Saved ? $"보유 {RunText.Number(flow.App.Save.MetaShards)}" : "저장되지 않았습니다",
                     419, 345, 13, Saved ? Theme.TextDim : new Rgb(241, 137, 111));
        var y = 368f;
        if (ClearShards + BossShards > 0)
        {
            var rewards = new List<string>();
            if (BossShards > 0) rewards.Add($"중간 보스 처치 +{BossShards}");
            if (ClearShards > 0) rewards.Add($"{(ClearNth == 1 ? "첫 승리" : $"{ClearNth}번째 승리")} +{ClearShards}");
            Ui.Centered(c, string.Join("   ·   ", rewards), 480, y, 14, Theme.Gold);
            y += 17;
        }
        foreach (var id in NewMilestones)
        {
            if (meta.Milestones.FirstOrDefault(m => m.Id == id) is not { } ms) continue;
            var line = $"{ms.Name}   ·   {MetaProgress.Opens(flow.Defs, ms)} 해금";
            var label = Ui.FitLine(c, line, 550, 13);
            Ui.Centered(c, label.Text, 480, y, label.Size, Theme.Text);
            y += 17;
        }
    }
}
