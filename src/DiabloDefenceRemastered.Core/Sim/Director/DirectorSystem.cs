using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

namespace DiabloDefenceRemastered.Core.Sim.Director;

/// <summary>감독 상태 (World 조각, 방 수명). 시험·로그가 계측 값을 읽는다.</summary>
public sealed class DirectorState
{
    public bool Started;
    /// <summary>방 월드의 방 이벤트 일정(방 시계 순).</summary>
    public RoomSchedule? Schedule;
    public int NextEvent;
    /// <summary>생존이 끝나 남은 방 이벤트를 버렸다.</summary>
    public bool EventsClosed;
    /// <summary>일반 생성 누적기(마리).</summary>
    public float Accumulator;
    /// <summary>생성 수를 모으는 동안 다음 무리를 뽑아 둔 구간.</summary>
    internal SpawnIntervalDef? GroupInterval;
    public EnemyDef? NextDef;
    public int NextSize;
    /// <summary>일반 생성 무리 순번(방 체류 압박의 every_nth).</summary>
    public int Groups;
    /// <summary>최종 보스가 나왔다(<c>during: boss</c> 구간).</summary>
    public bool BossSpawned;
    /// <summary>일반 생성 자리 수·그중 입구 대체 수(R23 계측).</summary>
    public int BandSpawns;
    public int EntryFallbacks;
    /// <summary>일반 생성으로 낸 마리 수(시험).</summary>
    public int IntervalSpawned;
    /// <summary>방 체류 압박으로 낸 무리 수(시험).</summary>
    public int PressureSpawns;
    public RingResult? LastRing;
    /// <summary>앞의 강한 적이 쓰러지기를 기다리는 강한 적.</summary>
    public readonly Queue<EscortEvent> StrongWait = new();
    /// <summary>강한 적이 살아 있던 마지막 틱.</summary>
    public int StrongTick = int.MinValue / 2;
    /// <summary>이 방에서 일반 무리에 섞여 나온 강한 적의 종류. 처치해도 같은 종을 다시 뽑지 않는다.</summary>
    internal readonly HashSet<string> StrongSpawned = new(StringComparer.Ordinal);
}

/// <summary>
/// 2단계 <c>Director</c> (설계서 3.5·6.12·3.6). 방 월드: 첫 틱에 방 문구 → 방 이벤트(<c>RoomEvents.Schedule</c>, 방 시계)·강한 적의 차례·일반 생성.
/// <c>Room.SpawningOpen</c> 이 거짓이면(유예·정리·보상·문, 정예 방 2:30 뒤) 생성·이벤트를 하지 않고, 생존이 끝나면 남은 이벤트를 버린다.
/// 구간·배율은 <see cref="World.DifficultyMinutes"/>, 동시 최대 × <c>Room.AreaScale</c>(반올림). 방 없는 월드는 v0.6 대로 스테이지 시각으로 이벤트를 낸다.
/// 늘 하는 일: 안쪽 방 체류(<c>InnerRoomPresence</c>) 갱신·누적, 방 체류 압박.
/// </summary>
public sealed class DirectorSystem : ISimSystem
{
    public void Tick(World world)
    {
        var st = world.DirectorState;
        if (!st.Started) Start(world, st);
        UpdatePresence(world);
        if (StrongAlive(world)) st.StrongTick = world.Tick;
        if (world.Outcome != RunOutcome.Running) return;

        if (world.Room is { } room)
        {
            if (room.Phase > RoomPhase.Survive || world.Events.Previous.RoomSurviveEnded.Count > 0) st.EventsClosed = true;
            if (!room.SpawningOpen) return;
            FireRoomEvents(world, st, room);
        }
        else FireStageEvents(world, st);
        if (!st.EventsClosed && st.StrongWait.Count > 0 && StrongFree(world)) st.StrongWait.Dequeue().Enter(world);
        Intervals(world, st);
    }

    /// <summary>강한 적 하나가 죽고 다음 하나가 나오기까지의 시간(초).</summary>
    public const float StrongGap = 15f;

    private static bool StrongAlive(World world)
    {
        foreach (var e in world.Enemies.Items)
            if (e.IsAlive && e.Def.Strong) return true;
        return false;
    }

    /// <summary>강한 적이 들어와도 되는가. 앞의 것이 살아 있거나 죽은 지 <see cref="StrongGap"/>초가 안 되었으면 거짓.</summary>
    internal static bool StrongFree(World world) =>
        world.Tick - world.DirectorState.StrongTick >= MathX.SecondsToTicks(StrongGap, World.Dt) && !StrongAlive(world);

    public static int GraceTicks(World world) =>
        world.Defs.Rules.Rooms is { } r ? MathX.SecondsToTicks(r.Grace, World.Dt) : 0;

    private static void Start(World world, DirectorState st)
    {
        st.Started = true;
        if (world.Room is { } room && world.Stage is { } stage && world.Defs.Rules.Rooms is { } rules)
        {
            st.Schedule = RoomEvents.Schedule(stage, room.Plan, rules, room.ClockTicks);
            var floor = room.Plan.Def.Floor;
            var text = floor > 0 ? $"{stage.Name} {floor}층 · {room.Plan.Number}번 방" : $"{stage.Name} · {room.Plan.Number}번 방";   // 2026-12-04 문구 정리: "대성당 2층 — 3" 의 숫자가 무엇인지 몰라
            // 길은 방을 세지 않으므로 이름만, 다시 깨어났을 때는 띄우지 않는다.
            if (world.Road is null) world.Banner.Show(text, world.Tick, RoomBannerSeconds);
            else if (world.Run is not { ElapsedTicks: > 0 }) world.Banner.Show(stage.Name, world.Tick, RoomBannerSeconds * 2f);
        }
    }

    /// <summary>방 문구 시간(초).</summary>
    public const float RoomBannerSeconds = 1.5f;

    private static void FireRoomEvents(World world, DirectorState st, RoomState room)
    {
        if (st.EventsClosed || st.Schedule is not { } schedule) return;
        var events = schedule.Events;
        while (st.NextEvent < events.Count && events[st.NextEvent].ClockTick <= room.ClockTicks)
        {
            Fire(world, events[st.NextEvent].Event);
            st.NextEvent++;
        }
    }

    private static void FireStageEvents(World world, DirectorState st)
    {
        if (world.Stage is not { } stage) return;
        var events = stage.Events;
        var now = world.StageTime;
        while (st.NextEvent < events.Count)
        {
            var e = events[st.NextEvent];
            if (e.At is { } at && at.Seconds > now) break;
            Fire(world, e);
            st.NextEvent++;
        }
    }

    private static void Fire(World world, PartDef e)
    {
        if (e.Instance is IStageEvent ev) ev.Fire(world);
        else if (e.Params is LightChangeParams change) world.Lighting.Apply(change);
    }

    /// <summary>지금 t(난이도 분)의 생성 구간: [from, to) 에 드는 것, 보스가 나온 보스 방이면 <c>during: boss</c>.</summary>
    public static SpawnIntervalDef? CurrentInterval(World world)
    {
        if (world.Stage is not { } stage) return null;
        var boss = world.DirectorState.BossSpawned && (world.Room is null || world.Room.Plan.Kind == RoomKind.Boss);
        var seconds = world.DifficultyMinutes * 60f;
        SpawnIntervalDef? hit = null;
        foreach (var iv in stage.SpawnIntervals)
        {
            if (iv.During is not null)
            {
                if (boss && iv.During == "boss") return iv;
                continue;
            }
            var from = iv.From?.Seconds ?? 0f;
            var to = iv.To?.Seconds ?? float.PositiveInfinity;
            if (seconds >= from && seconds < to) hit = iv;
        }
        return hit;
    }

    /// <summary>
    /// 생성 간격 배율(0..1): 일반 방 생존이 끝나기 <c>rules.rooms.spawn_taper</c> 초 전부터 남은 시간 비율(끝에 0), 그 밖은 1.
    /// 2026-11-19 — 정리 시간 한도를 없앤 뒤 초반(광역기 없음)에 남은 적을 하나씩 잡느라 정리가 늘어졌다.
    /// </summary>
    public static float Taper(World world)
    {
        if (world.Room is not { SurviveTicks: > 0 } room || world.Defs.Rules.Rooms is not { SpawnTaper: > 0f } r) return 1f;
        var window = MathX.SecondsToTicks(r.SpawnTaper, World.Dt);
        return Math.Clamp((room.SurviveTicks - room.ClockTicks) / (float)window, 0f, 1f);
    }

    private static void Intervals(World world, DirectorState st)
    {
        if (CurrentInterval(world) is not { } interval || interval.Weights.Count == 0) return;
        // 구간이 바뀌면 새 병종표로 뽑는다. 아직 쓰지 않은 생성 수는 이월한다.
        if (st.GroupInterval is { } previous && !ReferenceEquals(previous, interval)) st.NextDef = null;
        st.GroupInterval = interval;
        var rules = world.Defs.Rules.Spawn ?? new SpawnRulesDef();
        var taper = Taper(world);
        if (taper <= 0f) return;
        var maxAlive = world.Room is { } room ? (int)MathF.Round(interval.MaxAlive * room.AreaScale * taper) : interval.MaxAlive;
        if (world.Defs.Rules.Caps is { } caps) maxAlive = Math.Min(maxAlive, caps.Enemies);
        var alive = SpawnGate.Alive(world);
        st.Accumulator += interval.PerSecond * taper * World.Dt;
        var hold = rules.AccumulatorHold > 0f ? rules.AccumulatorHold : 3f;
        if (alive >= maxAlive)
        {
            st.Accumulator = MathF.Min(st.Accumulator, hold);
            return;
        }
        // 방의 첫 무리는 생성이 열린 틱(시작 유예 끝)에 바로 낸다. 누적기가 0 에서 무리 크기까지 차오르는 1~3초 동안 방이 비어 보였다
        // (첫 플레이 관찰 "방 2 의 1:12 에 적이 없음" — RealSpawnGapTests 가 그 틈이 유예 뒤 첫머리뿐임을 보였다). 그 뒤는 누적기대로.
        if (world.Room is not null && st.Groups == 0)
        {
            if (st.NextDef is null) PickGroup(world, st, interval, maxAlive - alive);
            if (st.NextDef is not null) st.Accumulator = MathF.Max(st.Accumulator, st.NextSize);
        }
        for (var guard = 0; guard < 64; guard++)
        {
            if (st.NextDef is null) PickGroup(world, st, interval, maxAlive - alive);
            if (st.NextDef is not { } def)
            {
                // 모든 후보가 상한에 닿아도 다음 구간에 한꺼번에 쏟아지지 않도록 한다.
                st.Accumulator = MathF.Min(st.Accumulator, hold);
                break;
            }
            if (st.Accumulator < st.NextSize || alive >= maxAlive) break;
            // 무리를 뽑은 뒤 실제 생성 전까지 이벤트나 소환으로 같은 종이 늘 수 있다.
            var size = Math.Min(st.NextSize, Remaining(world, def, maxAlive - alive));
            st.NextDef = null;
            if (size == 0) continue;
            var made = SpawnGroup(world, st, def, Math.Min(size, maxAlive - alive));
            st.Accumulator -= size;
            if (made > 0 && def.Strong)
            {
                st.StrongSpawned.Add(def.Id);
                st.StrongTick = world.Tick;
                alive = SpawnGate.Alive(world);   // 대장이 데려온 부하 셋도 동시 상한에 포함한다.
            }
            else alive += made;
        }
    }

    private static int Remaining(World world, EnemyDef def, int slots)
    {
        if (def.Strong)
        {
            // 방 입장 직후와 끝의 정리 구간은 피한다. 뽑은 뒤 자리가 막히면 다른 무리를 뽑는다.
            if (world.Room is not { Plan.Kind: RoomKind.Normal } room ||
                room.ClockTicks < MathX.SecondsToTicks(RoomEvents.StrongEarliest.Seconds, World.Dt) || Taper(world) < 1f ||
                world.DirectorState.StrongSpawned.Contains(def.Id) || !StrongFree(world)) return 0;
            if (def.Id == Captain.Id && slots < 1 + Captain.Chains) return 0;
            return 1;
        }
        if (def.IntervalLimit is not { } limit) return int.MaxValue;
        int alive = 0;
        foreach (var enemy in world.Enemies.Items)
            if (enemy.IsAlive && enemy.Def.Id == def.Id) alive++;
        return Math.Max(0, limit - alive);
    }

    private static void PickGroup(World world, DirectorState st, SpawnIntervalDef interval, int slots)
    {
        var rng = world.Rng.Spawn;
        var sum = 0f;
        foreach (var w in interval.Weights)
            if (w.Ref.IsBound && Remaining(world, w.Ref.Def, slots) > 0) sum += w.Weight;
        if (sum <= 0f) return;
        var x = rng.NextFloat() * sum;
        EnemyDef? pick = null;
        foreach (var w in interval.Weights)
        {
            if (!w.Ref.IsBound || w.Weight <= 0f || Remaining(world, w.Ref.Def, slots) == 0) continue;
            pick = w.Ref.Def;
            x -= w.Weight;
            if (x < 0f) break;
        }
        if (pick is null) return;
        var group = pick.SpawnGroup ?? world.Defs.Rules.Spawn?.Group ?? [1, 3];
        st.NextDef = pick;
        st.NextSize = Math.Max(1, rng.RangeInclusive(group[0], group.Length > 1 ? group[1] : group[0]));
    }

    private static int SpawnGroup(World world, DirectorState st, EnemyDef def, int size)
    {
        size = SpawnGate.Reserve(world, SpawnSource.Interval, size);
        if (size <= 0) return 0;
        st.Groups++;
        var r = EnemyFactory.BodyRadius(world, def, EnemyRank.Normal);
        // 갈고리와 사슬을 피할 거리가 필요하다. 막다른 방 안에 바로 놓지 않는다.
        if (!def.Strong && TryPressure(world, st, def, size, r, out var pressured)) return pressured;

        st.BandSpawns++;
        if (DirectorSpawns.TryBandPoint(world, r, out var center))
        {
            var groupRadius = world.Defs.Rules.Spawn?.GroupRadius ?? 40f;
            var made = 0;
            for (var i = 0; i < size; i++)
            {
                var wish = center + (i == 0 ? Vector2.Zero : MathX.FromAngle(MathF.Tau * i / size + 0.3f) * groupRadius);
                if (!EnemyPlacement.TryPlace(world.Nav, center, wish, r, null, out var pos)) pos = center;
                EnemyFactory.Create(world, def, EnemyRank.Normal, [], pos, new SpawnContext(SpawnSource.Interval, EntityId.None));
                made++;
            }
            st.IntervalSpawned += made;
            return made;
        }
        st.EntryFallbacks++;
        if (DirectorSpawns.FarEntry(world) is not { } entry) return 0;
        var list = DirectorSpawns.AtEntry(world, def, EnemyRank.Normal, [], entry, size, SpawnSource.Interval);
        if (def.Id == Captain.Id && list.Count > 0) Captain.Call(world, list[0]);
        st.IntervalSpawned += list.Count;
        return list.Count;
    }

    /// <summary>
    /// 방 체류 압박(6.12 v0.6.3): 주인공이 문 하나인 안쪽 방에 <c>after</c> 초 넘게 있으면 일반 생성 무리 <c>every_nth</c> 번째마다 하나를
    /// 그 방 바닥 칸 중 주인공에서 <c>min_distance</c> 이상인 걷기 칸에 등장 연출로. 다 실패하면 보통 자리(false).
    /// </summary>
    private static bool TryPressure(World world, DirectorState st, EnemyDef def, int size, float r, out int made)
    {
        made = 0;
        var pressure = world.Defs.Rules.Spawn?.RoomPressure;
        var presence = world.InnerRoomPresence;
        if (pressure is null || presence.Current < 0 || world.Arena is not { } arena) return false;
        var floor = world.InnerRooms.Rooms[presence.Current];
        if (!floor.OneDoor || (world.Tick - presence.EnteredTick) * World.Dt <= pressure.After) return false;
        if (pressure.EveryNth <= 0 || st.Groups % pressure.EveryNth != 0) return false;
        var tries = Math.Max(1, world.Defs.Rules.Spawn?.Tries ?? 12);
        for (var t = 0; t < tries; t++)
        {
            var cell = floor.Cells[world.Rng.Spawn.Index(floor.Cells.Count)];
            var p = arena.Iso.CellCenter(cell.X, cell.Y);
            if (Vector2.Distance(p, world.Hero.Pos) < pressure.MinDistance || world.Nav.Clearance(p) < r + 4f) continue;
            for (var i = 0; i < size; i++)
            {
                var e = EnemyFactory.Create(world, def, EnemyRank.Normal, [], p, new SpawnContext(SpawnSource.Interval, EntityId.None), LifeState.Emerging);
                e.WakeTick = world.Tick + MathX.SecondsToTicks(Enemies.Parts.Summon.EmergeSeconds, World.Dt);
                made++;
            }
            st.PressureSpawns++;
            st.IntervalSpawned += made;
            return true;
        }
        return false;
    }

    /// <summary>주인공이 선 안쪽 방(<c>Current</c>·<c>EnteredTick</c>)과 방마다 누적(체류 틱·앞 틱의 받은 피해·주운 보급).</summary>
    private static void UpdatePresence(World world)
    {
        var rooms = world.InnerRooms;
        if (rooms.Rooms.Count == 0) return;
        var presence = world.InnerRoomPresence;
        var index = rooms.IndexAt(world.Hero.Pos);
        if (index != presence.Current)
        {
            presence.Current = index;
            presence.EnteredTick = world.Tick;
        }
        if (index >= 0)
        {
            presence.TicksInside[index]++;
            foreach (ref readonly var d in world.Events.Previous.HeroDamaged.AsSpan()) presence.DamageInside[index] += d.Applied;
        }
        foreach (ref readonly var s in world.Events.Previous.SupplyCollected.AsSpan())
            for (var i = 0; i < rooms.Rooms.Count; i++)
                if (string.Equals(rooms.Rooms[i].Id, s.RoomId, StringComparison.Ordinal)) presence.SuppliesTaken[i]++;
    }
}
