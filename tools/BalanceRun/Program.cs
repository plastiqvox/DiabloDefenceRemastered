using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using DiabloDefenceRemastered.Core.Data.Loading;
using DiabloDefenceRemastered.Core.Modules;
using DiabloDefenceRemastered.Core.Sim.Autoplay;
using DiabloDefenceRemastered.Core.Sim.Progression;

// 화면 없이 자동 조작 판을 한꺼번에 돌려 방별 표를 낸다(2026-12-25 — 밸런스 확인용). 쓰는 법은 README.md.
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
Console.OutputEncoding = new UTF8Encoding(false);
var o = Args.Parse(args);
if (o is null) return 2;

var context = GameModules.CreateContext();
var loaded = DataLoader.Load(o.Data, context.Parts, context.Validators);
if (loaded.HasErrors)
{
    foreach (var e in loaded.Errors) Console.Error.WriteLine(e);
    return 1;
}
var defs = loaded.Defs;
var watch = Stopwatch.StartNew();
// 묶음 이름은 조작하는 사람, 주문 묶음이 여럿이면 "사람/주문"이다.
var builds = o.Builds.Count > 0 ? o.Builds : [o.Weapons];
var groups = (from who in o.Players from build in builds select (Name: o.Builds.Count > 0 ? $"{who}/{string.Join('+', build.Select(b => $"{b.Id}:{b.Level}"))}" : who, who, build)).ToList();
var jobs = from g in groups from n in Enumerable.Range(0, o.Runs) select (g, seed: o.Seed + (ulong)n);
var done = new ConcurrentBag<RunRow>();
Parallel.ForEach(Partitioner.Create(jobs.ToArray(), loadBalance: true), new ParallelOptions { MaxDegreeOfParallelism = o.Jobs },
    job => done.Add(Runner.Play(defs, o with { Weapons = job.g.build }, job.g.who, job.seed) with { Player = job.g.Name }));
var order = groups.Select(g => g.Name).ToList();
var rows = done.OrderBy(r => order.IndexOf(r.Player)).ThenBy(r => r.Seed).ToList();
var seconds = watch.Elapsed.TotalSeconds;
var simulated = rows.Sum(r => (double)r.Ticks) * World.Dt;

foreach (var who in order) Report.Print(who, rows.Where(r => r.Player == who).ToList());
Console.WriteLine();
Console.WriteLine($"{rows.Count}판 · 게임 시간 {simulated / 3600:0.0}시간을 {seconds:0.0}초에 돌림({simulated / seconds:0}배속)");
KingClock.Print();
if (o.Csv is { } csv) { Report.Csv(csv, rows); Console.WriteLine($"판·방별 원자료: {csv}"); }
return 0;

/// <summary>아르켄이 동작마다 쓴 시간과, 아무것도 하지 않고 쉬거나 걸은 사이(시험용).</summary>
internal sealed class KingClock
{
    private static readonly ConcurrentDictionary<string, (long Ticks, long Times)> Spent = new();
    private static readonly ConcurrentBag<(int Form, float Seconds)> Gaps = [];
    private static readonly long[] Near = new long[9];          // 페이즈마다 160 안, 300 안, 모두(틱)
    private int _idle, _form;
    private string _last = "";

    public void Step(World w)
    {
        foreach (var e in w.Enemies.Items)
        {
            if (!e.IsAlive || e.Def.Id != "skeleton_king") continue;
            int form = 0;
            for (var s = 0; s < e.Kit.Count; s++)
                if (e.Kit.Part(e.PhaseIdx, s) is DiabloDefenceRemastered.Core.Sim.Enemies.Parts.ArkenKing) form = e.Parts[s].Form;
            var far = new System.Numerics.Vector2(w.Hero.Pos.X - e.Pos.X, (w.Hero.Pos.Y - e.Pos.Y) * 2f).Length();
            var key = $"{form + 1}페이즈 " + (e.Action.Active ? ((DiabloDefenceRemastered.Core.Art.ArkenMove)e.Action.Stage).ToString() : far < 160f ? "쉼·걷기 가까이" : far < 300f ? "쉼·걷기 160~300" : "쉼·걷기 300 밖");
            bool fresh = key != _last;
            if (far < 160f) Interlocked.Increment(ref Near[form * 3]);
            if (far < 300f) Interlocked.Increment(ref Near[form * 3 + 1]);
            Interlocked.Increment(ref Near[form * 3 + 2]);
            Spent.AddOrUpdate(key, (1, 1), (_, v) => (v.Ticks + 1, v.Times + (fresh ? 1 : 0)));
            _last = key;
            if (!e.Action.Active) { _idle++; _form = form; }
            else if (_idle > 0) { Gaps.Add((_form, _idle * World.Dt)); _idle = 0; }
        }
    }

    public static void Print()
    {
        if (Spent.IsEmpty) return;
        foreach (var g in Spent.GroupBy(k => k.Key[..1]).OrderBy(g => g.Key))
        {
            float sum = g.Sum(k => k.Value.Ticks);
            Console.WriteLine($"왕 {g.Key}: " + string.Join(", ", g.OrderByDescending(k => k.Value.Ticks).Select(k => $"{k.Key[5..]} {k.Value.Ticks / sum:0%}({k.Value.Times / (sum * World.Dt / 60f):0.0}/분)")));
        }
        for (var f = 0; f < 3; f++)
            if (Near[f * 3 + 2] > 0) Console.WriteLine($"거리 {f + 1}페이즈: 160 안 {Near[f * 3] / (float)Near[f * 3 + 2]:0%}, 300 안 {Near[f * 3 + 1] / (float)Near[f * 3 + 2]:0%}");
        foreach (var g in Gaps.GroupBy(x => x.Form).OrderBy(g => g.Key))
        {
            var v = g.Select(x => x.Seconds).Order().ToArray();
            Console.WriteLine($"공격 사이 {g.Key + 1}페이즈: 가운데 {v[v.Length / 2]:0.0}초, 열에 하나 {v[v.Length * 9 / 10]:0.0}초 이상, 가장 긴 것 {v[^1]:0.0}초");
        }
    }
}

/// <summary>실행 옵션.</summary>
internal sealed record Args
{
    public int Runs { get; init; } = 100;
    public ulong Seed { get; init; } = 1;
    public string Meta { get; init; } = "none";
    public List<string> Players { get; init; } = ["bot"];
    public int Room { get; init; } = 1;
    /// <summary>이만큼의 방만 돌고 끝낸다(0 = 끝까지).</summary>
    public int Rooms { get; init; }
    public int? Level { get; init; }
    public List<LoadoutEntry> Weapons { get; init; } = [];
    /// <summary>시작 주문 묶음 여럿을 차례로 견준다(<c>--each a:1;b:1,c:2</c>).</summary>
    public List<List<LoadoutEntry>> Builds { get; init; } = [];
    public bool God { get; init; }
    /// <summary>틱마다 체력을 채워 죽지 않게 한다. 무적과 달리 받은 피해는 적힌다(주문끼리 견줄 때).</summary>
    public bool Undying { get; init; }
    public int Jobs { get; init; } = Math.Max(1, Environment.ProcessorCount - 2);
    public string Data { get; init; } = "";
    public string? Csv { get; init; }
    public bool Trace { get; init; }

    public static Args? Parse(string[] a)
    {
        var o = new Args { Data = FindData() };
        for (var i = 0; i < a.Length; i++)
        {
            string Next() => ++i < a.Length ? a[i] : throw new ArgumentException($"{a[i - 1]} 에 값이 없다");
            switch (a[i])
            {
                case "--runs": o = o with { Runs = int.Parse(Next()) }; break;
                case "--seed": o = o with { Seed = ulong.Parse(Next()) }; break;
                case "--meta": o = o with { Meta = Next() }; break;
                case "--player": o = o with { Players = [.. Next().Split(',')] }; break;
                case "--room": o = o with { Room = int.Parse(Next()) }; break;
                case "--rooms": o = o with { Rooms = int.Parse(Next()) }; break;
                case "--level": o = o with { Level = int.Parse(Next()) }; break;
                case "--weapons":
                    o = o with { Weapons = Loadout(Next()) };
                    break;
                case "--each": o = o with { Builds = [.. Next().Split(';').Select(Loadout)] }; break;
                case "--undying": o = o with { Undying = true }; break;
                case "--god": o = o with { God = true }; break;
                case "--jobs": o = o with { Jobs = int.Parse(Next()) }; break;
                case "--data": o = o with { Data = Next() }; break;
                case "--csv": o = o with { Csv = Next() }; break;
                case "--trace": o = o with { Trace = true, Jobs = 1 }; break;
                default: Console.Error.WriteLine($"모르는 옵션 {a[i]} — tools/BalanceRun/README.md 를 본다"); return null;
            }
        }
        return o;
    }

    private static List<LoadoutEntry> Loadout(string text) =>
        [.. text.Split(',').Select(w => w.Split(':')).Select(p => new LoadoutEntry(p[0], p.Length > 1 ? int.Parse(p[1]) : 1))];

    // 실행 파일에서 위로 올라가며 저장소의 데이터 폴더를 찾는다.
    private static string FindData()
    {
        foreach (var start in new[] { Environment.CurrentDirectory, AppContext.BaseDirectory })
            for (var d = new DirectoryInfo(start); d is not null; d = d.Parent)
                if (Path.Combine(d.FullName, "src", "DiabloDefenceRemastered", "Data") is var p && Directory.Exists(p)) return p;
        return "Data";
    }
}

/// <summary>방 하나에서 한 일(로그 <c>ROOM</c> 줄과 같은 뜻).</summary>
internal sealed record RoomRow(int Number, bool Died, float Damage, int Blinks, int Casts, int Kills, int ClearTicks, int BossTicks, int Drunk, float HpIn, Slain Slain);

/// <summary>보통 적을 몇 번 맞혀 얼마 만에 잡았는지. 최대 체력의 5% 를 넘게 깎은 틱을 한 대로 센다(불붙음 같은 지속 피해는 빠진다).</summary>
internal readonly record struct Slain(int Kills, int One, int Hits, int Ticks);

internal sealed record RunRow(string Player, ulong Seed, bool Victory, int Depth, int Level, int Kills, int Ticks, IReadOnlyList<RoomRow> Rooms,
                              IReadOnlyDictionary<string, float> DamageBy, string? KilledBy, SpellTally[] Spells, string? Stuck, ulong Hash);

internal static class Runner
{
    /// <summary>방 하나가 이 시간을 넘으면 멈춘 판으로 적고 그만둔다.</summary>
    private const int RoomLimit = 10 * 60 * World.TicksPerSecond;

    public static RunRow Play(GameDefs defs, Args o, string player, ulong seed)
    {
        var act = RunPlanner.ActAt(defs, 1)!;
        var index = act.Rooms.ToList().FindIndex(r => r.Number == o.Room);
        var options = new RunOptions
        {
            God = o.God, Level = o.Level, Weapons = o.Weapons,
            MetaRanks = MetaProgress.Preset(defs.Rules.Meta, o.Meta), Milestones = MetaProgress.PresetMilestones(defs.Rules.Meta, o.Meta),
        };
        var session = new RunSession(defs, GameModules.CreateContext(), new RunStart(seed, act, defs.HeroClasses.All.First(h => h.Id == "sorcerer"), options, index));
        var policy = new AutoplayPolicy(AutoplayVisit.None, HumanSkill.Find(player));
        var rooms = new List<RoomRow>();
        var damageBy = new Dictionary<string, float>(StringComparer.Ordinal);
        var names = new Dictionary<EntityId, string>();
        string? last = null;
        World? world = null;
        int blinks = 0, ticks = 0;
        var wounds = new Dictionary<EntityId, (float Hp, int Hits, int First, bool Normal)>();
        var slain = default(Slain);
        var king = new KingClock();
        var hash = 14695981039346656037UL;

        void Close(World w, bool died)
        {
            var r = session.Run.Rooms[^1];
            rooms.Add(new RoomRow(r.Number, died, r.DamageTaken, session.Run.Stats.Blinks - blinks, w.Combat.KeyCasts, r.Kills, r.ClearTick, r.BossClockTicks, r.Drunk, r.HpIn, slain));
            slain = default;
            blinks = session.Run.Stats.Blinks;
        }

        RunRow Finish(bool victory, string? stuck)
        {
            var stats = session.Run.Stats;
            return new RunRow(player, seed, victory, session.Run.Depth.Room, session.World.Progression!.Level, stats.Kills, ticks, rooms, damageBy, victory ? null : last, stats.Spells, stuck, hash);
        }

        while (true)
        {
            var w = session.World;
            if (!ReferenceEquals(w, world)) { world = w; names.Clear(); wounds.Clear(); }
            if (w.AwaitingChoice != ChoiceKind.None) { Choose(w, policy); continue; }
            if (w.Tick > RoomLimit) return Finish(false, $"{w.Room?.Plan.Number}번 방 {w.Room?.Phase}{(o.Trace ? Around(w) : "")}");
            if (o.Undying) w.Hero.Hp = w.Hero.MaxHp;
            w.Command = policy.Next(w);
            if (StageStepper.AppTick(w, w.Command) == StageStep.Stepped)
            {
                ticks++;
                foreach (ref readonly var hit in w.Events.Previous.HeroDamaged.AsSpan())
                {
                    if (hit.Applied <= 0) continue;
                    last = w.Enemies.Get(hit.Attacker) is { } e ? names[hit.Attacker] = e.Def.Id == "skeleton_king" ? $"아르켄 {(DiabloDefenceRemastered.Core.Art.ArkenMove)e.Action.Stage}" : e.Def.Name : names.GetValueOrDefault(hit.Attacker, "장판·남은 탄");
                    damageBy[last] = damageBy.GetValueOrDefault(last) + hit.Applied;
                    if (o.Trace) Trace(w, last, hit.Applied);
                }
                foreach (ref readonly var k in w.Events.Previous.EnemyKilled.AsSpan())
                {
                    if (!wounds.Remove(k.Id, out var wound) || !wound.Normal || k.Cause != KillCause.Damage) continue;
                    var hits = wound.Hits + (wound.Hp > 0f ? 1 : 0);
                    slain = new Slain(slain.Kills + 1, slain.One + (hits <= 1 ? 1 : 0), slain.Hits + hits, slain.Ticks + (wound.First > 0 ? w.Tick - wound.First : 0));
                }
                king.Step(w);
                foreach (var e in w.Enemies.Items)
                {
                    if (!wounds.TryGetValue(e.Id, out var wound)) wound = (e.MaxHp, 0, 0, e.Rank == EnemyRank.Normal && e.Def.Rank == DefRank.Normal);
                    if (e.Hp < wound.Hp - e.MaxHp * 0.05f) wound = wound with { Hits = wound.Hits + 1, First = wound.First > 0 ? wound.First : w.Tick };
                    wounds[e.Id] = wound with { Hp = e.Hp };
                }
                if (w.Tick % 60 == 0)
                {
                    foreach (var e in w.Enemies.Items) names[e.Id] = e.Def.Name;
                    foreach (var v in new[] { w.Hero.Pos.X, w.Hero.Pos.Y, w.Hero.Hp }) hash = (hash ^ BitConverter.SingleToUInt32Bits(v)) * 1099511628211UL;
                }
            }
            if (w.Outcome is RunOutcome.Victory or RunOutcome.Defeat)
            {
                session.Conclude();
                Close(w, w.Outcome == RunOutcome.Defeat);
                return Finish(w.Outcome == RunOutcome.Victory, null);
            }
            if (w.Room is { Phase: RoomPhase.Exit })
            {
                session.Advance();
                Close(w, false);
                if (rooms.Count == o.Rooms) return Finish(false, null);
            }
        }
    }

    /// <summary>맞은 순간의 형편 한 줄: 시전 중이었는지, 어느 쪽으로 걷던 중인지, 둘레에 몇이 있었는지.</summary>
    private static void Trace(World w, string who, float damage)
    {
        var h = w.Hero;
        var near = w.Enemies.Items.ToArray().Where(e => e.IsAlive).Select(e => (e, d: Vector2.Distance(e.Pos, h.Pos) - e.Radius - h.Radius)).Where(x => x.d < 200f).OrderBy(x => x.d).ToList();
        Console.WriteLine($"HIT\t{w.Room?.Plan.Number}\t{w.Tick * World.Dt:0.00}\t{who}\t{damage:0}\thp {h.Hp:0}\tcast {h.SpellCast:0.00}\tmove {w.Command.Move.X:0.0},{w.Command.Move.Y:0.0}\tv {((h.Pos - h.PrevPos) / World.Dt).Length():0}\tst {h.Stamina:0}\tnear60 {near.Count(x => x.d < 60f)}\tnear200 {near.Count}\t" +
            string.Join(' ', near.Take(4).Select(x => $"{x.e.Def.Id}@{x.d:0}{(x.e.Action.Active ? $"*{x.e.Action.T:0.00}" : "")}")));
    }

    private static string Around(World w) => $" 주인공 {w.Hero.Pos} 마나 {w.Hero.Mana:0} 대상 {w.Hero.TargetId} 누름 {w.Command.Move} {w.Command.Buttons} · " +
        string.Join(' ', w.Enemies.Items.ToArray().Where(e => e.IsAlive).Take(5).Select(e => $"{e.Def.Id} {e.Pos} 체력 {e.Hp:0} 거리 {Vector2.Distance(e.Pos, w.Hero.Pos):0} 보임 {w.Visibility.IsVisible(e.Pos)} {e.Life}"));

    private static void Choose(World w, AutoplayPolicy policy)
    {
        var p = w.Progression!;
        switch (w.AwaitingChoice)
        {
            case ChoiceKind.Chest: p.OpenChest(); break;
            case ChoiceKind.Reward:
                var reward = p.RewardOffer();
                p.ChooseReward(Math.Clamp(policy.PickCard(reward), 0, reward.Cards.Count - 1));
                break;
            default:
                var offer = p.Offer();
                if (offer.Cards.Count == 0) p.Skip();
                else p.Choose(Math.Clamp(policy.PickCard(offer), 0, offer.Cards.Count - 1));
                break;
        }
    }
}

internal static class Report
{
    private static float Median(IEnumerable<float> v)
    {
        var a = v.Order().ToArray();
        return a.Length == 0 ? float.NaN : a[(a.Length - 1) / 2];
    }

    private static string F(float v, string format = "0.0") => float.IsNaN(v) ? "-" : v.ToString(format);

    public static void Print(string who, List<RunRow> runs)
    {
        if (runs.Count == 0) return;
        Console.WriteLine();
        Console.WriteLine($"## {who} — {runs.Count}판 · 승리 {runs.Count(r => r.Victory)}({100f * runs.Count(r => r.Victory) / runs.Count:0}%) · 평균 도달 {runs.Average(r => r.Depth):0.0}번 방 · 평균 레벨 {runs.Average(r => r.Level):0.0}");
        foreach (var g in runs.Where(r => r.Stuck is not null).GroupBy(r => r.Stuck)) Console.WriteLine($"멈춘 판 {g.Count()}: {g.Key} (씨앗 {string.Join(",", g.Select(r => r.Seed).Take(8))})");
        Console.WriteLine("방\t판\t죽음\t죽음%\t피해중앙\t피해평균\t대시/분\t시전/분\t처치/분\t정리초\t보스초\t물약\t타수\t한방%\t처치초");
        for (var n = 1; n <= 9; n++)
        {
            var rooms = runs.SelectMany(r => r.Rooms).Where(r => r.Number == n).ToList();
            if (rooms.Count == 0) continue;
            var clear = rooms.Where(r => r.ClearTicks > 0).ToList();
            float PerMinute(Func<RoomRow, float> f) => clear.Count == 0 ? float.NaN : clear.Average(r => f(r) * 3600f / r.ClearTicks);
            var died = rooms.Count(r => r.Died);
            Console.WriteLine(string.Join('\t', n, rooms.Count, died, F(100f * died / rooms.Count, "0"), F(Median(rooms.Select(r => r.Damage)), "0"), F(rooms.Average(r => r.Damage), "0"),
                F(PerMinute(r => r.Blinks)), F(PerMinute(r => r.Casts)), F(PerMinute(r => r.Kills)), F(Median(clear.Select(r => r.ClearTicks * World.Dt))),
                F(Median(rooms.Where(r => r.BossTicks > 0).Select(r => r.BossTicks * World.Dt))), F((float)rooms.Average(r => r.Drunk)),
                F(rooms.Sum(r => r.Slain.Hits) / (float)Math.Max(1, rooms.Sum(r => r.Slain.Kills)), "0.00"), F(100f * rooms.Sum(r => r.Slain.One) / Math.Max(1, rooms.Sum(r => r.Slain.Kills)), "0"),
                F(rooms.Sum(r => r.Slain.Ticks) * World.Dt / Math.Max(1, rooms.Sum(r => r.Slain.Kills)), "0.00")));
        }
        var total = runs.Sum(r => r.DamageBy.Values.Sum());
        Console.WriteLine("받은 피해: " + string.Join(" · ", runs.SelectMany(r => r.DamageBy).GroupBy(x => x.Key).Select(g => (g.Key, Sum: g.Sum(x => x.Value)))
            .OrderByDescending(x => x.Sum).Take(8).Select(x => $"{x.Key} {100 * x.Sum / total:0}%")));
        Console.WriteLine("마지막 일격: " + string.Join(" · ", runs.Where(r => r.KilledBy is not null).GroupBy(r => r.KilledBy).OrderByDescending(g => g.Count()).Take(8).Select(g => $"{g.Key} {g.Count()}")));
        var dealt = runs.Sum(r => r.Spells.Sum(s => s.Damage));
        Console.WriteLine("준 피해: " + string.Join(" · ", runs.SelectMany(r => r.Spells).GroupBy(s => s.Id).Select(g => (g.Key, Sum: g.Sum(s => s.Damage), Runs: g.Count()))
            .OrderByDescending(x => x.Sum).Take(10).Select(x => $"{x.Key} {100 * x.Sum / dealt:0}%({x.Runs}판)")));
    }

    public static void Csv(string path, List<RunRow> runs)
    {
        using var w = new StreamWriter(path, false, new UTF8Encoding(false));
        w.WriteLine("player,seed,victory,depth,level,room,died,damage,blinks,casts,kills,clear_s,boss_s,drunk,hp_in,killed_by,hash,slain,one_hit,hits,slain_s,dealt,spell_casts");
        foreach (var r in runs)
            foreach (var m in r.Rooms)
                w.WriteLine(string.Join(',', r.Player, r.Seed, r.Victory ? 1 : 0, r.Depth, r.Level, m.Number, m.Died ? 1 : 0, m.Damage, m.Blinks, m.Casts, m.Kills,
                    (m.ClearTicks * World.Dt).ToString("0.0"), (m.BossTicks * World.Dt).ToString("0.0"), m.Drunk, m.HpIn, m.Died ? r.KilledBy : "", r.Hash.ToString("x"),
                    m.Slain.Kills, m.Slain.One, m.Slain.Hits, (m.Slain.Ticks * World.Dt).ToString("0.0"), r.Spells.Sum(x => x.Damage).ToString("0"), r.Spells.Sum(x => x.Casts)));
    }
}
