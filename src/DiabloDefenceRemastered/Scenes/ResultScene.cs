using DiabloDefenceRemastered.Core.Sim.Progression;
using DiabloDefenceRemastered.Loading;
using DiabloDefenceRemastered.Rendering;
using DiabloDefenceRemastered.UI;

namespace DiabloDefenceRemastered.Scenes;

/// <summary>무기 칸 하나의 결과(기획 12.4 무기별 피해 표).</summary>
public readonly record struct WeaponDamageLine(WeaponDef Weapon, float Damage, float PerSecond);

/// <summary>
/// 결과 화면이 읽는 것 (설계서 8.1 — v0.7.1: <c>RunSession.Conclude()</c> 뒤의 <see cref="RunState"/> 만). 저장 결과(<see cref="RunResult"/>)·앞 기록·방 줄·무기별 피해.
/// 단계 2 wp6(기획 12.4 v0.9): <paramref name="GoldSpent"/> = <c>RunStats.GoldSpent</c>(<c>쓴 금화</c>·<c>RESULT gold_spent</c>), <paramref name="Equipment"/> = 판 끝 장비 여섯 칸.
/// </summary>
public sealed record ResultSummary(RunResult Result, ulong Seed, StageDef StartAct, HeroClassDef? Hero, StageDef ReachedAct,
                                   IReadOnlyList<RoomRecord> Rooms, IReadOnlyList<WeaponDamageLine> Weapons, RunRecord? Previous,
                                   int GoldSpent = 0, IReadOnlyList<EquipItem?>? Equipment = null, int Shards = 0, bool Forfeited = false)
{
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
        var damage = run.Stats.DamageByWeapon;
        for (var i = 0; i < WeaponSlots.SlotCount; i++)
        {
            var slot = lastWorld.Hero.Weapons[i];
            if (slot.Def is not { } def) continue;
            var d = i < damage.Length ? damage[i] : 0f;
            weapons.Add(new WeaponDamageLine(def, d, seconds > 0f ? d / seconds : 0f));
        }
        var previous = heroId.Length > 0 ? flow.App.Save.BestRecord(run.StartAct.Id, heroId) : null;
        return new ResultSummary(result, run.Seed, run.StartAct, hero, run.Act.Act, [.. run.Rooms], weapons, previous,
                                 run.Stats.GoldSpent, [.. lastWorld.Hero.Equipment], run.Stats.Shards,
                                 Forfeited: !victory && !lastWorld.Hero.Dead);
    }

    public bool NewRecord => RunText.IsNewRecord(Previous, Result);
}

/// <summary>
/// 결과 (설계서 8.1, 기획 12.4). 들어올 때 <c>RESULT</c> 로그 한 줄 → <c>RecordResult</c> → 음악 <c>title</c> → 화면 신호 <c>result</c>(<c>--capture-on result</c>·<c>--exit-on-result</c>).
/// 메뉴 <c>다시 도전</c>(같은 시작 액트·직업, 새 씨앗) / <c>메인 메뉴로</c>. 자동 조작은 메뉴 대기 뒤 다시 도전.
/// 보스 묶음 B: 열린 뒤 <c>rules.level_up.input_lock</c>(0.4s) 동안 메뉴 입력을 버린다 — 판 중 순간이동 키 <c>Space</c> 가 <c>Confirm</c> 도 겸해서,
/// 연타하다 죽으면 결과 화면이 열리자마자 <c>다시 도전</c>으로 넘어가 결과를 못 본다(레벨업 창과 같은 잠금).
/// </summary>
public sealed class ResultScene(GameFlow flow, ResultSummary summary) : IScene
{
    private readonly MenuList _menu = CreateMenu();
    private readonly IReadOnlyList<EquipItem?> _equipment = summary.Equipment ?? new EquipItem?[EquipSlots.Count];
    private readonly RoomStripCell[] _path = ResultPath(summary);
    private Vector2? _mouse;

    // 미리 보기에서도 저장이나 판 종료 처리 없이 실제 선택지를 그린다.
    private static MenuList CreateMenu()
    {
        var menu = new MenuList(Theme.Width / 2, 444, spacing: 37, width: 238) { TextSize = 19 };
        menu.SetItems([new MenuItem("다시 도전"), new MenuItem("메인 메뉴로")]);
        return menu;
    }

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
        var reached = Core.Sim.Progression.MetaProgress.Reached(flow.Defs, summary.ReachedAct.Id, summary.Result.Reached, summary.Result.Victory);
        var saved = flow.App.Save.RecordRunEnd(summary.Shards, summary.Result.Victory ? summary.ReachedAct.Id : null, reached);
        NewMilestones = saved.NewMilestones ?? [];
        foreach (var id in NewMilestones) flow.Log.Info($"META milestone={id}");
        ClearNth = saved.ClearNth;
        ClearShards = saved.ClearShards;
        Saved = saved.Saved;
        if (summary.Result.Victory) flow.Log.Info(RunLog.Clear(summary.ReachedAct.Id, ClearNth, ClearShards));
        flow.App.Audio?.PlayMusic("title");
        flow.Signal("result");
        if (flow.App.Options.ExitOnResult) flow.Quit();   // --exit-on-result(밸런스 측정): RESULT 를 쓴 뒤 바로 끝
    }

    public void Exit() { }

    public void FixedTick(in AppTick t, InputFrame input)
    {
        flow.Now = t;
        _mouse = flow.MouseVirtual(input);
        if (InputLocked) return;
        var pick = _menu.Update(input, _mouse, out var moved);
        if (moved) flow.App.Audio?.PlayUi("menu_move");
        if (pick >= 0) Choose(pick);
    }

    public void AutoStep(IAutoplayDriver bot)
    {
        if (!InputLocked && bot.Ready(this)) Choose(0);
    }

    public void Choose(int index)
    {
        flow.App.Audio?.PlayUi("menu_select");
        if (index == 0) _stack?.Replace(TitleScene.StartRun(flow, summary.Hero));
        else _stack?.Replace(new TitleScene(flow));
    }

    public void Draw(RenderContext rc, float alpha)
    {
        if (flow.Canvas is not { } c) return;
        c.Begin(rc);
        c.Fill(Ui.Screen, new Rgb(12, 10, 10));
        if (flow.App.Art is ArtServices art && art.Store.Load("own/ui/ossuary-vigil.png") is { } bg)
        {
            var scale = MathF.Max(Theme.Width / bg.Width, Theme.Height / bg.Height);
            var w = bg.Width * scale / 2;
            var h = bg.Height * scale / 2;
            var dest = new RectF(480 - w, 270 - h, 480 + w, 270 + h);
            c.Texture(bg, new RectI(0, 0, bg.Width, bg.Height), dest, Rgb.White);
            if (rc is GameRenderContext render)
                Candlelight(c, render, dest.Min, scale, (flow.Now.Value - _openTick + alpha) / World.TicksPerSecond);
        }

        DrawHeading(c);
        var pathY = 102f;
        RoomPathArt.Draw(c, flow.App, _path, pathY, _mouse, out var hovered);
        DrawRecord(c);
        DrawDamage(c);
        DrawRewards(c);
        var gear = Hud.DrawEquipmentRow(c, flow.App, _equipment, 537, 324, 30, 35, _mouse);
        _menu.Draw(c);

        if (hovered >= 0)
        {
            var cell = _path[hovered];
            var tip = RoomPathArt.Tip(flow.App, cell);
            var state = cell.Current ? (summary.Forfeited ? "포기한 방" : "전사한 방") : cell.Past ? "돌파한 방" : "미도달";
            string[] lines = cell.RewardId is { } id && flow.Defs.Rewards.TryGet(id, out var reward) ? [reward.Name] : [];
            Hud.DrawTip(c, tip with { Sub = state, Lines = lines }, RoomPathArt.Box(hovered, _path.Length, pathY));
        }
        if (gear is { } hit)
        {
            var name = ItemText.SlotName(hit.Slot);
            var item = _equipment[(int)hit.Slot];
            Hud.DrawTip(c, item is null ? new SkillTip(name, "미착용", [], [])
                : new SkillTip(ItemText.Name(item, flow.Defs), item.Magic ? $"마법 · {name}" : name,
                    [ItemText.OneLine(item, flow.Defs, flow.Defs.Rules.Equipment)], []), hit.Box);
        }
        c.End();
    }

    // ossuary-vigil.png 원화의 촛불 위치. 글자와 메달은 밝기가 변하지 않도록 배경에만 그린다.
    private static void Candlelight(UiCanvas c, GameRenderContext render, Vector2 origin, float scale, float seconds)
    {
        ReadOnlySpan<Vector2> flames = [new(279, 341), new(18, 657), new(220, 759), new(256, 772),
            new(1357, 751), new(1397, 686), new(1417, 721), new(1445, 582), new(1472, 493), new(1493, 636)];
        var light = render.Primitives.Light;
        var source = new RectI(0, 0, light.Width, light.Height);
        for (var i = 0; i < flames.Length; i++)
        {
            var at = origin + flames[i] * scale;
            var pulse = 0.78f + 0.15f * MathF.Sin(seconds * 4.7f + i * 2.1f) + 0.07f * MathF.Sin(seconds * 11 + i);
            var r = (i == 0 ? 68 : 44) * scale * pulse;
            c.Texture(light, source, new RectF(at.X - r, at.Y - r, at.X + r, at.Y + r), new Rgb(255, 159, 65), 0.21f * pulse);
        }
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

        var place = RunText.RoomLine(summary.ReachedAct, r.Reached.Room);
        if (r.Victory && summary.ReachedAct.Rooms.LastOrDefault()?.Boss is { IsBound: true } boss)
            place += $"   ·   {boss.Def.Name} 처치";
        if (summary.NewRecord) place += summary.Previous?.BestDepth is null ? "   ·   첫 기록" : "   ·   최고 기록 경신";
        Ui.Centered(c, place, 480, 74, 17, summary.NewRecord ? Theme.Focus : Theme.Text);
    }

    private static readonly Rgb Engraving = new(211, 177, 117);
    private static void Divider(UiCanvas c, float y)
    {
        Ui.Rule(c, 208, 746, y, Theme.Brass, 0.75f);
        Ui.Stud(c, 442, y, Theme.Brass);
    }

    private void DrawRecord(UiCanvas c)
    {
        var r = summary.Result;
        c.Text("전투 기록", new Vector2(216, 149), 16, Engraving);
        Divider(c, 173);
        var y = 181f;
        void Row(string label, string value)
        {
            c.Text(label, new Vector2(216, y), 15, Theme.TextDim);
            Ui.Right(c, value, 419, y, 16, Theme.Text);
            y += 26;
        }
        Row("전투 시간", RunText.ClockSeconds(r.RunTime));
        Row("최종 레벨", RunText.Number(r.Level));
        Row("처치 수", RunText.Number(r.Kills));
        Row("획득 금화", RunText.Number(r.Gold));
        Row("사용한 금화", RunText.Number(summary.GoldSpent));
        Divider(c, 313);
        c.Text("착용 장비", new Vector2(463, 329), 15, Theme.TextDim);
    }

    private void DrawDamage(UiCanvas c)
    {
        c.Text("주문", new Vector2(463, 149), 16, Engraving);
        Ui.Right(c, "총 피해", 655, 150, 14, Engraving);
        Ui.Right(c, "초당 피해", 742, 150, 14, Engraving);
        if (summary.Weapons.Count == 0)
        {
            Ui.Centered(c, "배운 주문이 없습니다", 602, 231, 14, Theme.TextDim);
            return;
        }

        // 통상 주문은 네 칸이다. 추가 칸이 있을 때도 장비 줄 위에 모두 넣는다.
        var step = MathF.Min(33, 132f / summary.Weapons.Count);
        var size = MathF.Min(14, step * 0.72f);
        var icon = step - 5;
        var total = summary.Weapons.Sum(w => w.Damage);
        var y = 178f;
        foreach (var w in summary.Weapons)
        {
            var box = new RectF(463, y, 463 + icon, y + icon);
            UiRelief.Slot(c, box, false, 1);
            Ui.Icon(c, flow.Defs, w.Weapon.Icon, box.Inflate(-1.5f));
            var left = box.X1 + 7;
            var label = w.Weapon.Name;
            var labelSize = size * MathF.Min(1, (590 - left) / MathF.Max(1, c.MeasureText(label, size).X));
            var bar = total > 0 && step >= 25;
            c.Text(label, new Vector2(left, box.Center.Y - labelSize * 0.65f - (bar ? 3 : 0)), labelSize, Theme.Text);
            if (bar)
                Ui.Bar(c, new RectF(left, y + 22, 586, y + 24), w.Damage / total, Theme.Brass, new Rgb(59, 44, 32));
            Ui.Right(c, RunText.Number((long)w.Damage), 655, box.Center.Y - size * 0.65f, size, Theme.Text);
            Ui.Right(c, RunText.Number((long)w.PerSecond), 742, box.Center.Y - size * 0.65f, size, Theme.TextDim);
            y += step;
        }
    }

    private void DrawRewards(UiCanvas c)
    {
        if (flow.Defs.Rules.Meta is not { } meta) return;
        c.Text(meta.Currency.Name, new Vector2(216, 323), 16, Engraving);
        Ui.Right(c, $"+{RunText.Number(summary.Shards + ClearShards)}", 419, 321, 19, Theme.Focus);
        // 미리 보기에서는 실제 저장 잔액과 예시 획득량을 섞지 않는다.
        if (_stack is not null)
            Ui.Right(c, Saved ? $"보유 {RunText.Number(flow.App.Save.MetaShards)}" : "저장되지 않았습니다",
                     419, 345, 13, Saved ? Theme.TextDim : new Rgb(241, 137, 111));
        var y = 368f;
        if (ClearShards > 0)
        {
            var count = ClearNth == 1 ? "첫 승리" : $"{ClearNth}번째 승리";
            Ui.Centered(c, $"{count} 보상으로 {meta.Currency.Name} {RunText.Number(ClearShards)}개를 얻었습니다", 480, y, 14, Theme.Gold);
            y += 17;
        }
        foreach (var id in NewMilestones)
        {
            if (meta.Milestones.FirstOrDefault(m => m.Id == id) is not { } ms) continue;
            var line = $"{ms.Name}   ·   {MetaProgress.Opens(flow.Defs, ms)} 해금";
            var size = 13 * MathF.Min(1, 550 / MathF.Max(1, c.MeasureText(line, 13).X));
            Ui.Centered(c, line, 480, y, size, Theme.Text);
            y += 17;
        }
    }
}
