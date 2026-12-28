using DiabloDefenceRemastered.Core.Assets;

namespace DiabloDefenceRemastered.Core.Audio;

/// <summary>고르기에서 따로 세는 제한(기획 12.7 표). 어느 쪽인지는 신호를 소리로 바꾸는 쪽(<see cref="SoundRouter"/>)이 정한다.</summary>
public enum SoundLimit : byte
{
    None,
    /// <summary>몬스터 맞음 — 전체에서 <c>monster_hit_interval</c>(0.08s)에 한 번.</summary>
    MonsterHit,
    /// <summary>몬스터 죽음 — 동시 <c>monster_death.voices</c>, 같은 종(<see cref="SoundRequest.Group"/>) <c>same_kind_interval</c>에 한 번.</summary>
    MonsterDeath,
}

/// <summary>
/// 소리 요청 하나(7.9). <paramref name="Tick"/> = 생긴 틱(정렬 둘째 키 — 스테이지 틱 또는 UI 면 0), <paramref name="Pos"/> = 월드 px(null = 위치 없음: UI·좌우 0·화면 밖 검사 안 함),
/// <paramref name="Category"/> = 분류 덮어쓰기(보스·중간 보스가 낸 몬스터 소리 → <c>boss</c>, null = 정의 분류).
/// <paramref name="Source"/> = 소리를 낸 개체. 재생하는 동안 그 개체를 따라간다(<see cref="SoundFollow"/>).
/// </summary>
public readonly record struct SoundRequest(SoundDef Def, int Tick, Vector2? Pos = null, string? Category = null,
                                           SoundLimit Limit = SoundLimit.None, string? Group = null, EntityId Fuse = default, EntityId Source = default)
{
    public bool StoneStep { get; init; }
    /// <summary>정의 음량에 곱하는 세기. 같은 소리를 번갈아 여리게 낼 때 쓴다.</summary>
    public float Level { get; init; } = 1f;
}

/// <summary>
/// 고른 소리 하나. 재생 쪽(게임 <c>AudioSystem</c>)은 이것만 보고 튼다. <paramref name="Volume"/> = 분류 × 정의(설정 음량은 재생 쪽이 곱함),
/// <paramref name="Pan"/> −pan..+pan, <paramref name="Pitch"/> 재생 배율(1 = 그대로), <paramref name="EndTick"/> = 자리가 비는 앱 틱(소리 길이 색인).
/// </summary>
public readonly record struct SoundPlay(SoundDef Def, string File, string Category, float Volume, float Pan, float Pitch, long StartTick, long EndTick,
                                        RoomTone Tone = RoomTone.Dry, EntityId Fuse = default)
{
    /// <summary>재생 번호(1부터). 자리가 바뀔 때 <see cref="ISoundSink.Place"/> 가 이 번호로 찾는다.</summary>
    public int Id { get; init; }
    /// <summary>소리가 난 월드 자리. 없으면 따라가지 않는다.</summary>
    public Vector2? Pos { get; init; }
    public EntityId Source { get; init; }
    /// <summary>거리 배율을 곱하기 전 음량.</summary>
    public float Dry { get; init; }
    /// <summary>거리·벽 배율.</summary>
    public float Gain { get; init; } = 1f;
    /// <summary>분류가 방 잔향으로 보내는 양. 방 안에서 난 소리가 아니거나 경보면 0.</summary>
    public float Send { get; init; }
}

/// <summary>
/// 고르기 누적 수(종료 로그 <c>AUDIO muted=… requested=… played=… dropped_cap=… dropped_interval=… dropped_offscreen=…</c>, 7.9).
/// <see cref="MissingLength"/> = 길이 색인에 없는 파일을 고른 수(1틱으로 셈 — 시작 검사가 따로 잡는다).
/// </summary>
public readonly record struct AudioCounts(long Requested, long Played, long DroppedCap, long DroppedInterval, long DroppedOffscreen, long MissingLength)
{
    public long Dropped => DroppedCap + DroppedInterval + DroppedOffscreen;
}

/// <summary>소리 파일 길이(앱 틱, 높낮이 배율 반영). 0 = 모름.</summary>
public interface ISoundDurations
{
    int Ticks(string file, float pitch);
}

/// <summary>가져오기 출력 소리 색인(<c>d1/sound/index.json</c>)으로 길이를 센다 — 무음·소리 켬이 같은 색인을 써서 <c>AUDIO</c> 수가 같다(7.9).</summary>
public sealed class SoundIndexDurations(SoundIndex index) : ISoundDurations
{
    public int Ticks(string file, float pitch) =>
        index.TryGet(file, out var info) ? info.DurationTicks(pitch, SoundMixer.TicksPerSecond) : 0;
}

/// <summary>
/// 소리 고르기 (설계서 7.9, 기획 12.7 — 순수 로직, 소유 WP8). 한 프레임에 들어온 요청을 (분류 우선순위, 생긴 틱, 들어온 순서)로 정렬해 차례로 본다 → 결정적.
/// <para>
/// 버리는 규칙(값은 <c>rules.audio</c>): ① 화면 밖 — 분류가 <c>offscreen: false</c> 면 시야를 <c>offscreen_margin</c> 만큼 넓힌 사각형 밖(안개와 무관 — 시야 계산을 읽지 않는다)
/// ② 간격 — 같은 소리 ID <c>min_interval</c>(정의가 덮음), 몬스터 맞음 전체 <c>monster_hit_interval</c>, 몬스터 죽음 같은 종 <c>same_kind_interval</c>
/// ③ 자리 — 같은 소리 동시 <c>same_sound</c>(정의 <c>max_instances</c>), 몬스터 죽음 동시 <c>monster_death.voices</c>, 전체 동시 <c>voices</c>.
/// 일반 자리가 차면 경보만 여분 3자리를 쓴다. 대사 한 자리는 별도다. 우선순위가 높은 요청이 먼저 자리를 얻는다.
/// </para>
/// <para>
/// 시간 기준은 앱 틱(벽시계가 아님). 자리가 비는 시각은 소리 길이 색인의 끝 틱이다 — 재생 장치 상태(<c>SoundEffectInstance.State</c>)를 보지 않아 무음·소리 켬·장치 지연과 무관하게 같은 수를 센다.
/// 파일·높낮이 무작위는 게임 쪽 난수(시뮬레이션 <c>SimRandom</c> 과 따로 — 같은 씨앗이면 같은 고르기). 반복 소리는 따로(<see cref="HazardLoops"/>) — 이 동시 수에 들지 않는다.
/// </para>
/// </summary>
public sealed class SoundMixer
{
    public const int TicksPerSecond = 60;
    public const int AlertReserve = 3;
    private const int MaxFieldSounds = 2;

    // 간격 비교의 부동소수 여유(0.05s = 3틱이 정확히 3틱 뒤에 통과하게)
    private const double IntervalEpsilon = 1e-6;

    private readonly AudioRulesDef _rules;
    private readonly ISoundDurations _durations;
    private readonly RandomStream _random;
    private readonly Dictionary<string, int> _priority = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SoundCategoryDef> _categories = new(StringComparer.Ordinal);

    private readonly List<Pending> _pending = [];
    private readonly List<SoundPlay> _played = [];
    private readonly List<Voice> _voices = [];
    private readonly Dictionary<string, long> _lastById = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _lastVariant = new(StringComparer.Ordinal);
    private readonly Dictionary<string, long> _lastDeathByGroup = new(StringComparer.Ordinal);
    private long _lastMonsterHit = long.MinValue;
    private float _crowd;
    private long _crowdAt;
    private int _sequence, _plays;

    private long _requested, _playedCount, _droppedCap, _droppedInterval, _droppedOffscreen, _missingLength;

    public SoundMixer(AudioRulesDef rules, ISoundDurations durations, ulong seed = 0)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(durations);
        _rules = rules;
        _durations = durations;
        _random = new RandomStream(seed ^ 0x5EED_A0D1_0000_0008UL);
        for (var i = 0; i < rules.Categories.Count; i++)
        {
            var c = rules.Categories[i];
            if (_priority.TryAdd(c.Id, i)) _categories[c.Id] = c;
        }
    }

    public AudioRulesDef Rules => _rules;

    public AudioCounts Counts => new(_requested, _playedCount, _droppedCap, _droppedInterval, _droppedOffscreen, _missingLength);

    /// <summary>아직 고르지 않은 요청 수(이번 프레임).</summary>
    public int PendingCount => _pending.Count;

    internal bool FieldSoundsFull => _voices.Count(static voice => voice.FieldId != 0) >= MaxFieldSounds;

    /// <summary>이번 프레임에 요청을 쌓는다. 고르기는 <see cref="Mix"/>.</summary>
    public void Request(in SoundRequest request)
    {
        ArgumentNullException.ThrowIfNull(request.Def);
        _requested++;
        var category = request.Category ?? request.Def.Category;
        _pending.Add(new Pending(request, Priority(category), _sequence++));
    }

    /// <summary>
    /// 쌓인 요청을 고른다. <paramref name="now"/> = 지금 앱 틱, <paramref name="view"/> = 카메라 시야(월드 px — 화면 밖 판정·좌우 기준).
    /// 돌려주는 목록은 다음 <see cref="Mix"/> 까지 유효하다.
    /// </summary>
    public IReadOnlyList<SoundPlay> Mix(long now, RectF view, World? world = null)
    {
        _played.Clear();
        FreeVoices(now);
        if (_pending.Count == 0) return _played;

        _pending.Sort(static (a, b) =>
        {
            var c = a.Priority.CompareTo(b.Priority);
            if (c != 0) return c;
            c = a.Request.Tick.CompareTo(b.Request.Tick);
            return c != 0 ? c : a.Sequence.CompareTo(b.Sequence);
        });

        var wide = view.Inflate(_rules.OffscreenMargin);
        foreach (var p in _pending) Consider(p.Request, now, view, wide, world);
        _pending.Clear();
        _sequence = 0;
        return _played;
    }

    /// <summary>지금 나는(자리를 차지한) 소리 수.</summary>
    public int ActiveVoices(long now)
    {
        FreeVoices(now);
        return _voices.Count;
    }

    /// <summary>
    /// 새 월드를 받음(v0.7.1, <c>IWorldBound</c>): 간격 기록(쿨다운)을 비운다. 나는 소리의 자리는 그대로 둔다 —
    /// 방이 바뀌어도 재생 중인 소리를 끊지 않으므로 그 소리가 끝날 때까지 자리를 차지한다(7.9).
    /// </summary>
    public void ResetCooldowns()
    {
        _lastById.Clear();
        _lastVariant.Clear();
        _lastDeathByGroup.Clear();
        _lastMonsterHit = long.MinValue;
        _crowd = 0f;
    }

    // 점화 도중 죽거나 경직된 해골만 끊는다. 같은 칸에 새로 나온 개체와 구분한다.
    public void StopInactiveFuses(World? world, ISoundSink? sink)
    {
        for (int i = _voices.Count - 1; i >= 0; i--)
        {
            var id = _voices[i].Fuse;
            if (id.IsNone || world?.Enemies.Get(id) is { Igniting: true, Dead: false }) continue;
            sink?.StopFuse(id);
            _voices.RemoveAt(i);
        }
    }

    public void StopDialogue() => _voices.RemoveAll(static v => v.Dialogue);

    // 다음 장면에 숲의 기척이 남지 않도록 짧게 잦아들게 한다.
    internal void StopFieldSounds(ISoundSink? sink, string? soundId = null)
    {
        for (int i = _voices.Count - 1; i >= 0; i--)
        {
            if (_voices[i].FieldId == 0 || (soundId != null && _voices[i].SoundId != soundId)) continue;
            sink?.StopOneShot(_voices[i].FieldId);
            _voices.RemoveAt(i);
        }
    }

    private string NextVariant(SoundDef def)
    {
        int count = def.Files.Count;
        int next = _lastVariant.TryGetValue(def.Id, out int previous)
            ? (previous + 1 + _random.Index(count - 1)) % count
            : _random.Index(count);
        _lastVariant[def.Id] = next;
        return def.Files[next];
    }

    private void Consider(in SoundRequest r, long now, RectF view, RectF wide, World? world)
    {
        var def = r.Def;
        var categoryId = r.Category ?? def.Category;
        _categories.TryGetValue(categoryId, out var category);

        // ① 화면 밖. 분류를 덮어쓴 요청(보스 몬스터 소리)은 그 분류 값을 따른다 — 정의 덮어쓰기는 정의 분류일 때만
        var offscreenOk = r.Category is null ? def.Offscreen ?? category?.Offscreen ?? true : category?.Offscreen ?? true;
        bool field = IsFieldSound(def);
        if (r.Pos is { } pos && ((!offscreenOk && !wide.Contains(pos)) ||
            (field && world is not null && GroundDistance(pos, world.Hero.Pos) >= def.HearRadius)))
        {
            _droppedOffscreen++;
            return;
        }

        // ② 간격
        if (Within(_lastById, def.Id, now, def.MinInterval ?? _rules.MinInterval)
            || (r.Limit == SoundLimit.MonsterHit && Elapsed(_lastMonsterHit, now) < _rules.MonsterHitInterval - IntervalEpsilon)
            || (r.Limit == SoundLimit.MonsterDeath && Within(_lastDeathByGroup, r.Group ?? def.Id, now, _rules.MonsterDeath.SameKindInterval)))
        {
            _droppedInterval++;
            return;
        }

        // ③ 자리
        var maxSame = def.MaxInstances ?? _rules.SameSound;
        // 바람은 반복 칸에서, 발자국은 평소처럼 따로 센다. 숲의 단발 환경음만 두 자리까지.
        int same = 0, deaths = 0, effects = 0, fields = 0;
        foreach (var v in _voices)
        {
            if (v.Dialogue) continue;
            effects++;
            if (string.Equals(v.SoundId, def.Id, StringComparison.Ordinal)) same++;
            if (v.Death) deaths++;
            if (v.FieldId != 0) fields++;
        }
        // 대사에는 별도 한 자리를 보장한다. 이전 대사는 실제 재생 쪽에서도 동시에 중단한다.
        var dialogue = categoryId == SoundRouter.BossVoiceCategory;
        if (dialogue) StopDialogue();
        if (!dialogue && (effects >= _rules.Voices + (def.Alert ? AlertReserve : 0) || same >= maxSame
            || (field && fields >= MaxFieldSounds) || (r.Limit == SoundLimit.MonsterDeath && deaths >= _rules.MonsterDeath.Voices)))
        {
            _droppedCap++;
            return;
        }

        // 고름: 파일·높낮이 무작위(게임 쪽 난수), 길이 색인으로 끝 틱
        var file = def.Files.Count switch
        {
            0 => "",
            1 => def.Files[0],
            _ when def.AvoidRepeat => NextVariant(def),
            _ => def.Files[_random.Index(def.Files.Count)],
        };
        var pitch = def.Pitch * (def.PitchJitter > 0f ? 1f + _random.Range(-def.PitchJitter, def.PitchJitter) : 1f);
        var ticks = file.Length > 0 ? _durations.Ticks(file, pitch) : 0;
        if (ticks > 0 && def.Start > 0f) ticks = Math.Max(1, ticks - (int)MathF.Round(def.Start * TicksPerSecond / pitch));   // 앞을 건너뛴 만큼 짧다
        if (def.Envelope.FadeEnd > 0f)
            ticks = Math.Min(ticks, (int)MathF.Ceiling(def.Envelope.FadeEnd * TicksPerSecond / pitch));
        if (ticks <= 0)
        {
            _missingLength++;
            ticks = 1;
        }

        var dry = (category?.Volume ?? 1f) * def.Volume * r.Level * (r.Limit == SoundLimit.None ? 1f : Crowded(now));
        var inRoom = world != null && r.Pos != null;
        var (gain, pan, tone) = inRoom ? Place(world!, view, r.Pos!.Value, categoryId, def) : (1f, Pan(r.Pos, view), RoomTone.Dry);
        // 제사장은 천장이 열려 있다. 돌벽의 초기 반사만 남기고 긴 잔향은 빼 둔다.
        if (r.StoneStep) tone = RoomTone.Stone;
        var end = now + ticks;
        int id = ++_plays;
        _voices.Add(new Voice(def.Id, end, r.Limit == SoundLimit.MonsterDeath, dialogue, r.Fuse, field ? id : 0));
        _lastById[def.Id] = now;
        if (r.Limit == SoundLimit.MonsterHit) _lastMonsterHit = now;
        if (r.Limit == SoundLimit.MonsterDeath) _lastDeathByGroup[r.Group ?? def.Id] = now;
        _played.Add(new SoundPlay(def, file, categoryId, dry * gain, pan, pitch, now, end, tone, r.Fuse)
        {
            Id = id, Pos = r.Pos, Source = r.Source, Dry = dry, Gain = gain,
            Send = inRoom && !def.Alert && !field && !r.StoneStep ? category?.Send ?? 0f : 0f,
        });
        _playedCount++;
    }

    // 난전에서는 뼈와 신음이 이어져 어느 적이 달려드는지 묻힌다. 짧은 사이에 몰린 만큼만 뒤의 것을 여리게 한다.
    private float Crowded(long now)
    {
        var rule = _rules.Crowd;
        if (now > _crowdAt) _crowd *= MathF.Exp((_crowdAt - now) / (rule.Fade * TicksPerSecond));
        _crowdAt = now;
        float level = Math.Clamp(1f - rule.Step * MathF.Max(0f, _crowd - rule.Free), rule.Floor, 1f);
        _crowd++;
        return level;
    }

    /// <summary>자리에 따른 크기와 좌우. 소리가 난 순간과 따라가는 동안(<see cref="SoundFollow"/>) 같은 식을 쓴다.</summary>
    internal (float Gain, float Pan, RoomTone Tone) Place(World world, RectF view, Vector2 at, string category, SoundDef def)
    {
        var pan = Pan(at, view);
        if (category is not ("monster" or "monster_hit" or "boss" or "weapon_hit" or "weapon_fire" or "ambient")) return (1f, pan, RoomTone.Dry);
        var listener = world.Hero.Pos;
        if (IsFieldSound(def))
        {
            // 숲에서는 길을 막는 나무를 석벽으로 보지 않는다. 세로로 눌린 화면을 실제 바닥 거리로 돌린다.
            return (HazardLoops.GainAt(GroundDistance(at, listener), def.HearRadius!.Value) * ForestAmbience.Gain(world), pan, RoomTone.Dry);
        }
        var distance = Vector2.Distance(listener, at);
        var blocked = distance > 8f && world.Nav != null && !world.Nav.ProjectileLineClear(listener, at);
        var (gain, tone) = RoomAcoustics.At(distance, blocked, def.Alert, category == SoundRouter.BossCategory);
        return (gain, pan, tone);
    }

    /// <summary>좌우: (x − 화면 가운데 x) / (화면 폭 / 2) × pan, ±pan 으로 자름. 위치 없음이면 0.</summary>
    public float Pan(Vector2? pos, RectF view) => Pan(pos, view, _rules.Pan);

    internal static float Pan(Vector2? pos, RectF view, float pan)
    {
        if (pos is not { } p || view.Width <= 0f) return 0f;
        var v = (p.X - view.Center.X) / (view.Width * 0.5f) * pan;
        return Math.Clamp(v, -pan, pan);
    }

    private int Priority(string category) => _priority.TryGetValue(category, out var i) ? i : _priority.Count;

    private void FreeVoices(long now)
    {
        var w = 0;
        for (var i = 0; i < _voices.Count; i++)
            if (_voices[i].EndTick > now) _voices[w++] = _voices[i];
        _voices.RemoveRange(w, _voices.Count - w);
    }

    private static bool Within(Dictionary<string, long> last, string key, long now, float interval) =>
        last.TryGetValue(key, out var t) && Elapsed(t, now) < interval - IntervalEpsilon;

    private static double Elapsed(long since, long now) => since == long.MinValue ? double.MaxValue : (now - since) / (double)TicksPerSecond;

    private readonly record struct Pending(SoundRequest Request, int Priority, int Sequence);

    private static bool IsFieldSound(SoundDef sound) => sound is { Category: "ambient", Loop: false, HearRadius: > 0f };
    internal static float GroundDistance(Vector2 a, Vector2 b) => new Vector2(a.X - b.X, (a.Y - b.Y) * FacingMath.IsoYScale).Length();

    private readonly record struct Voice(string SoundId, long EndTick, bool Death, bool Dialogue, EntityId Fuse, int FieldId);
}
