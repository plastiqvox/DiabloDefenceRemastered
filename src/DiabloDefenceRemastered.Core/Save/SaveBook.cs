using System.Text.Json;
using System.Text.Json.Nodes;
using DiabloDefenceRemastered.Core.Sim.Progression;
using DiabloDefenceRemastered.Core.Sim.Run;

namespace DiabloDefenceRemastered.Core.Save;

/// <summary>
/// 저장 본문 (설계서 8.3, WP7): <c>save.json</c>(기록·금화·설정·마지막 직업)과 <c>run.json</c>(계단 저장 칸 하나). 파일 위치는 게임 쪽(<c>SaveStore</c>)이 정해 넘긴다.
/// <list type="bullet">
/// <item>폴더가 null(<see cref="InMemory"/>) — 개발 옵션 실행인데 <c>--save-dir</c> 가 없음: 읽지도 쓰지도 않고 기본값으로 메모리에만(9절 "사용자 데이터 보호").</item>
/// <item>읽기 규칙(v0.7.1): 모르는 키 무시, 기록 한 줄(직업 하나)이 깨지면 그 줄만 버림, 금화·설정은 기록이 깨져도 남김,
/// <c>version</c> 이 지금보다 높으면 읽기 전용(쓰기는 메모리에만), JSON 이 깨지면 <c>save.json.bad</c> 로 옮기고 기본값.</item>
/// <item>깊이: 액트가 지금 사슬에 없거나 <c>rooms_hash</c> 가 지금 표와 다르면 깊이만 비운다(나머지 기록은 남김).</item>
/// <item>쓰기: 임시 파일 → 바꿔치기.</item>
/// <item>계단 저장(v0.8): <c>{ "version": 1, "run": &lt;RunSnapshot&gt; }</c>. 꺼내기(<see cref="TakeRun"/>)는 읽는 순간 파일을 지운다. 깨진 JSON·<c>required</c> 빠짐은 <c>run.json.bad</c>.</item>
/// </list>
/// 로그는 <paramref name="log"/> 로 한 줄씩(<c>SAVE …</c>).
/// </summary>
public sealed class SaveBook
{
    public const string SaveFileName = "save.json";
    public const string RunFileName = "run.json";
    public const string BadSuffix = ".bad";
    /// <summary>계단 저장 파일의 감싸개 판.</summary>
    public const int RunFileVersion = 1;

    private readonly string? _dir;
    private readonly GameDefs _defs;
    private readonly Action<string> _log;
    private SaveData _data;

    private SaveBook(string? dir, GameDefs defs, Action<string>? log)
    {
        _dir = dir;
        _defs = defs;
        _log = log ?? (_ => { });
        _data = new SaveData();
        if (dir is not null)
        {
            _data = Read();
            Retire();
        }
    }

    /// <summary>
    /// 없앤 해금(2026-12-04 — <c>rules.meta.retired</c>, 케인 주문 해금을 이정표로 옮김)의 단계가 저장에 있으면 쓴 파편(<c>costs</c> 앞쪽 합)을 돌려주고 단계를 지운다.
    /// 돌려준 것이 있으면 바로 쓴다(로그 <c>SAVE retired</c>).
    /// </summary>
    private void Retire()
    {
        if (_defs.Rules.Meta is not { Retired.Count: > 0 } meta) return;
        var ranks = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var (k, v) in _data.MetaRanks) ranks[k] = v;
        var back = 0;
        foreach (var r in meta.Retired)
        {
            if (!ranks.TryGetValue(r.Id, out var rank) || rank <= 0) continue;
            var refund = r.Costs.Take(rank).Sum();
            back += refund;
            ranks.Remove(r.Id);
            _log($"SAVE retired {r.Id} rank={rank} refund={refund}");
        }
        if (back == 0 && ranks.Count == _data.MetaRanks.Count) return;
        _data = _data with { MetaRanks = new Dictionary<string, int>(ranks, StringComparer.Ordinal), MetaShards = _data.MetaShards + back };
        Write();
    }

    /// <summary>파일을 읽지도 쓰지도 않는 저장(개발 옵션 실행).</summary>
    public static SaveBook InMemory(GameDefs defs, Action<string>? log = null) => new(null, defs, log);

    /// <summary><paramref name="dir"/> 의 <c>save.json</c> 을 읽는다(없으면 기본값). 폴더는 처음 쓸 때 만든다.</summary>
    public static SaveBook Open(string dir, GameDefs defs, Action<string>? log = null) => new(dir, defs, log);

    public SaveData Data => _data;
    /// <summary>파일에 쓰는가(메모리 전용·읽기 전용이면 거짓).</summary>
    public bool Persistent => _dir is not null && !ReadOnly;
    /// <summary>파일의 판이 지금보다 높아 이번 실행은 덮어쓰지 않는다.</summary>
    public bool ReadOnly { get; private set; }
    public string? Directory => _dir;
    public string? SavePath => _dir is null ? null : Path.Combine(_dir, SaveFileName);
    public string? RunPath => _dir is null ? null : Path.Combine(_dir, RunFileName);

    public SettingsData Settings => _data.Settings;
    public int TotalGold => _data.TotalGold;
    public string? LastHero => _data.LastHero;
    public int MetaShards => _data.MetaShards;
    public IReadOnlyDictionary<string, int> MetaRanks => _data.MetaRanks;

    /// <summary>영구 재화 더하기(판 끝 — 죽어도, 2026-11-15).</summary>
    public void AddMetaShards(int amount)
    {
        if (amount <= 0) return;
        _data = _data with { MetaShards = _data.MetaShards + amount };
        Write();
    }

    /// <summary>액트(정의 ID)를 이긴 판 수(2026-11-18 첫 클리어 플래그 — 저장 <c>act_clears</c>). 0 = 한 번도 못 이김.</summary>
    /// <summary>끝난 판 기록(<c>records</c>)이 하나라도 있나(2026-11-22 첫 판 판단).</summary>
    public bool AnyRecord => _data.Records.Count > 0;

    public int ActClears(string actId) => _data.ActClears.TryGetValue(actId, out var n) ? n : 0;

    /// <summary>넘은 해금 이정표 ID(2026-12-04 — 저장 <c>milestones</c>).</summary>
    public IReadOnlyCollection<string> Milestones => _data.Milestones.Keys.ToArray();

    public WeaponDef[] PendingSpells => ReadOnly ? [] : MetaProgress.PendingSpells(_defs, _data.Milestones);

    /// <summary>주문 선택권과 선택한 주문도 이정표에 포함된다. 기록, 금화와 설정은 보존한다.</summary>
    public bool ResetProgression()
    {
        if (ReadOnly || PeekRun() is not null) return false;
        var previous = _data;
        var fresh = new SaveData();
        _data = previous with
        {
            MetaShards = 0, MetaRanks = fresh.MetaRanks,
            ActClears = fresh.ActClears, Milestones = fresh.Milestones,
        };
        try { Write(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _data = previous;
            _log($"SAVE reset: {ex.Message}");
            return false;
        }
        return true;
    }

    public bool ChooseSpell(string id)
    {
        if (!PendingSpells.Any(w => w.Id == id)) return false;
        var previous = _data;
        var passed = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var (key, count) in previous.Milestones) passed[key] = count;
        passed.Add(MetaProgress.SpellKey(id), 1);
        _data = previous with { Milestones = passed };
        try { Write(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _data = previous;
            _log($"SAVE spell: {ex.Message}");
            return false;
        }
        return true;
    }

    /// <summary>
    /// 판 끝 영구 재화(2026-11-18 — 결과 화면에서 한 번): 이긴 판이면(<paramref name="clearedActId"/>) 그 액트 클리어 수 +1 과 클리어 파편 덩이(액트 <c>rewards.clear_shards</c>
    /// — <c>StageRewardsDef.ClearShardsFor</c>)를, 판에 모은 <paramref name="shards"/> 와 함께 <b>한 번에</b> 쓴다(사이에 꺼져도 클리어 수만 오르고 덩이가 빠지는 일이 없게).
    /// 돌려주는 값: 몇 번째 클리어(못 이겼으면 0)·덩이·파일에 남았는가(읽기 전용 저장이면 거짓 — 메모리 저장은 참).
    /// </summary>
    /// <remarks>2026-12-04: <paramref name="milestones"/> = 이 판이 넘은 해금 이정표(<c>MetaProgress.Reached</c>) — 넘은 판 수를 세고, 처음 넘은 것을 돌려준다(같이 한 번에 씀).</remarks>
    /// <remarks>2026-12-26: <paramref name="fallen"/> = 죽은 판 한 줄. 죽음을 세고 최근 <see cref="SaveData.FallenLimit"/>개만 남긴다(같이 한 번에 씀).</remarks>
    public RunEndSaved RecordRunEnd(int shards, string? clearedActId, IReadOnlyList<string>? milestones = null, FallenData? fallen = null)
    {
        var fresh = new List<string>();
        var bossShards = 0;
        var passed = _data.Milestones;
        if (milestones is { Count: > 0 })
        {
            var sortedMs = new SortedDictionary<string, int>(StringComparer.Ordinal);
            foreach (var (k, v) in _data.Milestones) sortedMs[k] = v;
            foreach (var id in milestones.Distinct(StringComparer.Ordinal))
            {
                var before = sortedMs.TryGetValue(id, out var c) ? c : 0;
                if (_defs.Rules.Meta?.Milestones.FirstOrDefault(m => m.Id == id) is { } milestone)
                {
                    bossShards += before == 0 ? milestone.FirstShards : milestone.RepeatShards;
                    if (before == 0 && milestone.ChoiceCircle > 0) sortedMs[MetaProgress.ChoiceKey(milestone)] = 1;
                }
                if (before == 0) fresh.Add(id);
                sortedMs[id] = before + 1;
            }
            passed = new Dictionary<string, int>(sortedMs, StringComparer.Ordinal);
        }
        var nth = 0;
        var bonus = 0;
        var clears = _data.ActClears;
        if (clearedActId is not null)
        {
            var sorted = new SortedDictionary<string, int>(StringComparer.Ordinal);
            foreach (var (k, v) in _data.ActClears) sorted[k] = v;
            nth = (sorted.TryGetValue(clearedActId, out var n) ? n : 0) + 1;
            sorted[clearedActId] = nth;
            clears = new Dictionary<string, int>(sorted, StringComparer.Ordinal);
            bonus = _defs.Stages.TryGet(clearedActId, out var act) ? act.Rewards.ClearShardsFor(nth) : 0;
        }
        _data = _data with { ActClears = clears, Milestones = passed, MetaShards = _data.MetaShards + Math.Max(0, shards) + bonus + bossShards };
        if (fallen is not null)
        {
            var deaths = _data.Deaths + 1;
            _data = _data with { Deaths = deaths, Fallen = [.. _data.Fallen.TakeLast(SaveData.FallenLimit - 1), fallen with { Nth = deaths }] };
        }
        Write();
        return new RunEndSaved(nth, bonus, !ReadOnly, fresh.Count > 0 ? fresh : null, bossShards);
    }

    /// <summary>영구 해금 단계·남은 재화 바꾸기(사기 — 계산은 <c>MetaProgress.Buy</c>).</summary>
    public void SetMeta(IReadOnlyDictionary<string, int> ranks, int shards)
    {
        var sorted = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var (k, v) in ranks) if (v > 0) sorted[k] = v;
        _data = _data with { MetaRanks = new Dictionary<string, int>(sorted, StringComparer.Ordinal), MetaShards = Math.Max(0, shards) };
        Write();
    }

    public void SaveSettings(SettingsData settings)
    {
        _data = _data with { Settings = settings };
        Write();
    }

    public void SetLastHero(string heroClassId)
    {
        _data = _data with { LastHero = heroClassId };
        Write();
    }

    /// <summary>
    /// 한 판 결과: 금화를 더하고, (깊이, 승리, −시간) 비교로 나으면 <c>records.&lt;시작 액트&gt;.&lt;직업&gt;</c> 을 바꾼다. 방 종류·<c>rooms_hash</c> 는 지금 정의에서 계산한다.
    /// 직업은 결과에 실려 온다(늘 <c>sorcerer</c> 를 가정하지 않음).
    /// </summary>
    public void RecordResult(RunResultData r)
    {
        var records = Copy(_data.Records);
        if (!records.TryGetValue(r.StartActId, out var byHero)) records[r.StartActId] = byHero = new Dictionary<string, RecordData>(StringComparer.Ordinal);
        var old = byHero.TryGetValue(r.HeroClassId, out var o) ? o : null;
        var oldDepth = old is null ? (RunDepth?)null : DepthOf(old.BestDepth);
        var better = old is null || RecordCompare.IsBetter(r.Reached, r.Victory, r.RunTime, oldDepth, old.Victory, old.BestTime);
        if (better)
            byHero[r.HeroClassId] = new RecordData
            {
                BestDepth = MakeDepth(r.ReachedActId, r.Reached),
                Victory = r.Victory,
                BestTime = r.RunTime,
                Level = r.Level,
                Kills = r.Kills,
            };
        _data = _data with { TotalGold = _data.TotalGold + Math.Max(0, r.Gold), Records = Freeze(records) };
        Write();
    }

    /// <summary>시작 액트 × 직업 최고 기록. 없으면 null.</summary>
    public RecordView? BestRecord(string startActId, string heroClassId)
    {
        if (!_data.Records.TryGetValue(startActId, out var byHero) || !byHero.TryGetValue(heroClassId, out var rec)) return null;
        return new RecordView(DepthOf(rec.BestDepth), rec.Victory, rec.BestTime, rec.Level, rec.Kills);
    }

    private DepthData MakeDepth(string actId, RunDepth reached)
    {
        var act = _defs.Stages.TryGet(actId, out var a) ? a : null;
        var room = act?.Rooms.FirstOrDefault(x => x.Number == reached.Room);
        return new DepthData
        {
            Act = actId,
            ActNumber = reached.Act,
            Room = reached.Room,
            Kind = room is null ? "" : room.Kind.ToString().ToLowerInvariant(),
            RoomsHash = act is null ? "" : RunSnapshot.RoomsHash(act),
        };
    }

    /// <summary>깊이 기록 → 비교 키. 비운 깊이는 null. 액트 번호는 지금 사슬로 다시 센다.</summary>
    private RunDepth? DepthOf(DepthData? d) =>
        d is null || !_defs.Stages.TryGet(d.Act, out var act) ? null : new RunDepth(RunPlanner.ActNumber(_defs, act), d.Room);

    // ── 계단 저장 ─────────────────────────────────────────

    /// <summary>타이틀 이어 하기 한 줄용. 없거나 읽을 수 없으면 null(파일은 건드리지 않음).</summary>
    public RunSnapshot? PeekRun()
    {
        if (RunPath is not { } path || !File.Exists(path)) return null;
        try
        {
            return ParseRun(File.ReadAllText(path));
        }
        catch (Exception ex) when (ex is JsonException or IOException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>
    /// 이어 하기를 고른 순간: 읽고 <b>바로 지운다</b>. 없으면 null. JSON 이 깨졌거나 <c>required</c> 가 빠졌으면 <c>run.json.bad</c> 로 옮기고 null.
    /// 정의 불일치(<c>Format</c> 다름 포함)는 <c>RunSession</c> 이어 하기 생성자가 낸다 — 이때도 파일은 이미 지워졌다.
    /// </summary>
    public RunSnapshot? TakeRun()
    {
        if (RunPath is not { } path || !File.Exists(path)) return null;
        string text;
        try
        {
            text = File.ReadAllText(path);
        }
        catch (IOException ex)
        {
            _log($"SAVE run.json 을 읽지 못했다: {ex.Message}");
            return null;
        }
        try
        {
            var snap = ParseRun(text);
            File.Delete(path);
            _log($"SAVE run.json 을 꺼냈다(지움) next_act={snap.NextActId}");
            return snap;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or NotSupportedException)
        {
            MoveBad(path);
            _log($"SAVE run.json 이 깨져 {RunFileName}{BadSuffix} 로 옮겼다: {ex.Message}");
            return null;
        }
    }

    /// <summary>계단 저장 쓰기(있던 저장은 덮음). 메모리 전용이면 쓰지 않는다.</summary>
    public void SaveRun(RunSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (RunPath is not { } path) return;
        var root = new JsonObject
        {
            ["version"] = RunFileVersion,
            ["run"] = JsonNode.Parse(snapshot.ToJson()),
        };
        WriteAtomic(path, root.ToJsonString());
        _log($"SAVE run.json 을 썼다 next_act={snapshot.NextActId}");
    }

    /// <summary>새 게임으로 이어 할 판을 버린다(기록하지 않음).</summary>
    public void DiscardRun()
    {
        if (RunPath is not { } path || !File.Exists(path)) return;
        File.Delete(path);
        _log("SAVE run.json 을 버렸다");
    }

    private static RunSnapshot ParseRun(string text)
    {
        if (JsonNode.Parse(text, documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }) is not JsonObject root)
            throw new JsonException("run.json 은 객체여야 한다");
        if (root["version"] is not JsonValue v || !v.TryGetValue<int>(out var version)) throw new JsonException("run.json 에 version 이 없다");
        if (version != RunFileVersion) throw new JsonException($"run.json version {version} 을 모른다");
        if (root["run"] is not JsonObject run) throw new JsonException("run.json 에 run 이 없다");
        // 위치 record 의 생성자 인자는 STJ 기본 옵션에서 빠져도 기본값이 된다(RunSnapshot.JsonOptions 는 계약이라 여기서 막는다 — 8.3 "required 빠짐은 .bad")
        foreach (var name in SnapshotKeys)
            if (!run.ContainsKey(name)) throw new JsonException($"run.json 의 run 에 {name} 이 없다");
        return RunSnapshot.FromJson(run.ToJsonString());
    }

    /// <summary>RunSnapshot 생성자 인자의 JSON 이름(snake_case) — 모두 있어야 한다.</summary>
    private static readonly string[] SnapshotKeys =
    [
        .. typeof(RunSnapshot).GetConstructors().OrderByDescending(c => c.GetParameters().Length).First().GetParameters()
            .Select(p => JsonNamingPolicy.SnakeCaseLower.ConvertName(p.Name!)),
    ];

    // ── save.json 읽기·쓰기 ─────────────────────────────────

    private SaveData Read()
    {
        var path = SavePath!;
        if (!File.Exists(path)) return new SaveData();
        JsonObject root;
        try
        {
            var text = File.ReadAllText(path);
            root = JsonNode.Parse(text, documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }) as JsonObject
                   ?? throw new JsonException("save.json 은 객체여야 한다");
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException)
        {
            MoveBad(path);
            _log($"SAVE save.json 이 깨져 {SaveFileName}{BadSuffix} 로 옮기고 기본값으로 시작한다: {ex.Message}");
            return new SaveData();
        }

        var version = Int(root, "version") ?? 0;
        if (version > SaveData.CurrentVersion)
        {
            ReadOnly = true;
            _log($"SAVE save.json version {version} > {SaveData.CurrentVersion} — 읽기 전용(이번 실행은 덮어쓰지 않는다)");
        }

        var settings = new SettingsData();
        if (root["settings"] is JsonObject so)
        {
            try { settings = so.Deserialize<SettingsData>(SaveData.ReadOptions) ?? settings; }
            catch (JsonException ex) { _log($"SAVE settings 가 깨져 기본값을 쓴다: {ex.Message}"); }
        }

        var records = new Dictionary<string, Dictionary<string, RecordData>>(StringComparer.Ordinal);
        if (root["records"] is JsonObject ro)
            foreach (var (actId, byHeroNode) in ro)
            {
                if (byHeroNode is not JsonObject byHero)
                {
                    _log($"SAVE 기록 records.{actId} 가 객체가 아니라 버렸다");
                    continue;
                }
                var map = new Dictionary<string, RecordData>(StringComparer.Ordinal);
                foreach (var (heroId, recNode) in byHero)
                {
                    RecordData? rec = null;
                    try { rec = recNode?.Deserialize<RecordData>(SaveData.ReadOptions); }
                    catch (JsonException ex) { _log($"SAVE 기록 records.{actId}.{heroId} 가 깨져 그 줄만 버렸다: {ex.Message}"); continue; }
                    if (rec is null) continue;
                    if (rec.BestDepth is { } d && !DepthStillValid(d, out var why))
                    {
                        _log($"SAVE 기록 records.{actId}.{heroId} 의 깊이를 비웠다({why})");
                        rec = rec with { BestDepth = null };
                    }
                    map[heroId] = rec;
                }
                records[actId] = map;
            }

        var fallen = new List<FallenData>();
        if (root["fallen"] is JsonArray fa)
            foreach (var node in fa)
            {
                try { if (node?.Deserialize<FallenData>(SaveData.ReadOptions) is { } f) fallen.Add(f); }
                catch (JsonException ex) { _log($"SAVE 죽은 판 한 줄이 깨져 버렸다: {ex.Message}"); }
            }

        var ranks = ReadRanks(root["meta_ranks"]);
        var shards = Math.Max(0, Int(root, "meta_shards") ?? 0);
        if (version < 5)
        {
            // 4 → 5 가격 인하분만 돌려준다. 죽음 거부는 기존 구매자에게 추가 비용을 청구하지 않는다.
            var mana = MetaProgress.Rank(ranks, "growth_mana") switch { >= 5 => 8, 4 => 3, _ => 0 };
            var flow = MetaProgress.Rank(ranks, "growth_flow") switch { >= 3 => 7, 2 => 2, _ => 0 };
            shards = (int)Math.Min(int.MaxValue, (long)shards + mana + flow);
        }
        return new SaveData
        {
            Version = Math.Max(version, SaveData.CurrentVersion),
            TotalGold = Math.Max(0, Int(root, "total_gold") ?? 0),
            MetaShards = shards,
            MetaRanks = ranks,
            ActClears = ReadRanks(root["act_clears"]),   // 판 2(2026-11-18) — 판 1 저장에는 없음 = 빈 표
            Milestones = ReadRanks(root["milestones"]),   // 판 3(2026-12-04) — 앞 판 저장에는 없음 = 빈 표
            // 판 6(2026-12-26) — 앞 판 저장에는 없음 = 0·빈 목록. 이미 끝난 판이 있으면 튜토리얼을 다시 시키지 않는다
            Deaths = Math.Max(fallen.Count, Int(root, "deaths") ?? 0),
            Fallen = [.. fallen.TakeLast(SaveData.FallenLimit)],
            TutorialDone = records.Count > 0 || root["tutorial_done"] is JsonValue td && td.TryGetValue<bool>(out var done) && done,
            LastHero = root["last_hero"] is JsonValue lh && lh.TryGetValue<string>(out var s) ? s : null,
            Settings = settings,
            Records = Freeze(records),
        };
    }

    private bool DepthStillValid(DepthData d, out string why)
    {
        if (!_defs.Stages.TryGet(d.Act, out var act) || !InChain(act))
        {
            why = $"액트 {d.Act} 가 지금 사슬에 없다";
            return false;
        }
        var hash = RunSnapshot.RoomsHash(act);
        if (!string.Equals(hash, d.RoomsHash, StringComparison.Ordinal))
        {
            why = $"rooms_hash {d.RoomsHash} ≠ 지금 {hash}";
            return false;
        }
        why = "";
        return true;
    }

    private bool InChain(StageDef act)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var s = RunPlanner.Root(_defs); s is not null && seen.Add(s.Id); s = RunPlanner.Next(_defs, s))
            if (s.Id == act.Id) return true;
        return false;
    }

    private void Write()
    {
        if (SavePath is not { } path) return;
        if (ReadOnly) return;
        var data = _data with { Version = SaveData.CurrentVersion, Records = Freeze(Copy(_data.Records)) };
        WriteAtomic(path, JsonSerializer.Serialize(data, SaveData.WriteOptions));
    }

    private static void WriteAtomic(string path, string text)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) System.IO.Directory.CreateDirectory(dir);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, text);
        File.Move(tmp, path, overwrite: true);
    }

    private static void MoveBad(string path)
    {
        try { File.Move(path, path + BadSuffix, overwrite: true); }
        catch (IOException) { }
    }

    private static int? Int(JsonObject o, string key) =>
        o[key] is JsonValue v && v.TryGetValue<int>(out var i) ? i : (int?)null;

    /// <summary>영구 해금 단계 읽기(2026-11-15) — 숫자가 아닌 값·0 이하는 버림.</summary>
    private static IReadOnlyDictionary<string, int> ReadRanks(JsonNode? node)
    {
        var d = new Dictionary<string, int>(StringComparer.Ordinal);
        if (node is JsonObject o)
            foreach (var (k, v) in o)
                if (v is JsonValue jv && jv.TryGetValue<int>(out var r) && r > 0) d[k] = r;
        return d;
    }

    private static Dictionary<string, Dictionary<string, RecordData>> Copy(IReadOnlyDictionary<string, IReadOnlyDictionary<string, RecordData>> src)
    {
        var d = new Dictionary<string, Dictionary<string, RecordData>>(StringComparer.Ordinal);
        foreach (var (k, v) in src) d[k] = new Dictionary<string, RecordData>(v, StringComparer.Ordinal);
        return d;
    }

    /// <summary>키를 서수 정렬한 사전(같은 내용이면 같은 바이트).</summary>
    private static IReadOnlyDictionary<string, IReadOnlyDictionary<string, RecordData>> Freeze(Dictionary<string, Dictionary<string, RecordData>> src)
    {
        var outer = new SortedDictionary<string, IReadOnlyDictionary<string, RecordData>>(StringComparer.Ordinal);
        foreach (var (k, v) in src) outer[k] = new SortedDictionary<string, RecordData>(v, StringComparer.Ordinal);
        return outer;
    }
}
