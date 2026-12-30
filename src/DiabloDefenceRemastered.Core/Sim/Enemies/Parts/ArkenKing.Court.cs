using DiabloDefenceRemastered.Core.Art;

namespace DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

// 왕이 서서 쓰는 마법 둘: 닫히는 문과 왕의 행차. 둘 다 상대를 왕 쪽으로 몬다.
public sealed partial class ArkenKing
{
    /// <summary>둘째 문을 세우는 거리(땅 기준 px). 첫 문을 피해 이 안까지 다가왔으면 세우지 않는다.</summary>
    private const float AgainShut = 150f;
    /// <summary>문이 솟는 동안 이만큼 지나면 몸을 막고, 닫힌 뒤 이만큼 서 있다가 가라앉는다(초).</summary>
    private const float DoorSolid = .1f, DoorStay = .38f, DoorSink = .55f;
    /// <summary>둘째 문이 솟을 때 첫 문이 더 서 있는 시간과 가라앉는 시간, 그동안 둘째 문이 기다리는 시간(초). 두 문이 포개지면 닫힌 문이 도로 열리는 것처럼 보인다.</summary>
    private const float GiveStay = .08f, GiveFall = .18f, GiveWait = .16f;

    /// <summary>왕이 세워 둔 문과 유령. 없으면 null 이다.</summary>
    public static ArkenCourt? Court(Enemy e)
    {
        for (var s = 0; e.Kit is { } kit && s < kit.Count; s++)
            if (kit.Part(e.PhaseIdx, s) is ArkenKing) return e.Parts[s].Court;
        return null;
    }

    // 지팡이를 꽂으면 첫 문이 솟고, 비틀면 닫힌다. 아직 멀리 있는 상대에게만 둘째 문이 솟는다.
    private static void Lock(in EnemyCtx ctx, ref PartSlot slot, ref ActionState action, float power, float before, float now)
    {
        var turns = ArkenBody.Turns;
        if (before < turns[0] && now >= turns[0])
        {
            Cue(ctx, CueKind.KnightSlam, ctx.Self.Pos + GateKnightBody.Floor(ArkenBody.KnockSpot, action.Dir), "knock");
            Raise(ctx, ref slot, power);
        }
        if (before >= turns[1] || now < turns[1]) return;
        if (Ground(ctx.HeroPos - ctx.Self.Pos).Length() > AgainShut) Raise(ctx, ref slot, power);
        else action.T = turns[2];      // 두 번 비트는 자세가 같아 이어 붙여도 튀지 않는다
    }

    private static void Raise(in EnemyCtx ctx, ref PartSlot slot, float power)
    {
        var w = ctx.World;
        var axis = MathX.NormalizeOr(Ground(ctx.Self.Pos - ctx.HeroPos), Vector2.UnitX);
        var back = new Vector2(axis.X, axis.Y / FacingMath.IsoYScale);
        float far = ArkenBody.DoorBack;
        while (far > 30f && !w.Nav.IsInsideMap(ctx.HeroPos - back * far)) far -= 8f;
        var door = new ArkenCourt.Door { Hinge = ctx.HeroPos - back * far, Axis = axis, Tick = ctx.Tick, Down = Later(ctx, ArkenBody.DoorShut + DoorStay), Power = power };
        var court = slot.Court ??= new();
        foreach (var old in court.Doors)
        {
            old.Down = Math.Min(old.Down, old.Tick + (int)MathF.Round((ArkenBody.DoorShut + GiveStay) / World.Dt));
            (old.Fall, door.Late) = (GiveFall, GiveWait);
        }
        court.Doors.Add(door);
        Cue(ctx, CueKind.KnightSpike, door.Hinge - back * 16f, "door");   // 먼지가 문짝 한가운데서 잘리지 않게 경첩 뒤에서 인다
        w.Presentation.Shake(new ShakeEvent(ctx.Tick, 2.6f, .28f));
    }

    // 땅을 치면 호위대가 상대 뒤에 서고, 고리로 가리키면 달려온다. 첫 줄이 떠날 때 둘째 줄이 일어선다. 빈 통로는 둘째 줄에서 반대쪽으로 옮겨 간다.
    private static void Call(in EnemyCtx ctx, ref PartSlot slot, in ActionState action, float power, float before, float now)
    {
        var calls = ArkenBody.Calls;
        if (before < ArkenBody.CallAt && now >= ArkenBody.CallAt)
        {
            Cue(ctx, CueKind.KnightSlam, ctx.Self.Pos + GateKnightBody.Floor(ArkenBody.KnockSpot, action.Dir), "knock");
            Muster(ctx, ref slot, power, ctx.Rng.NextFloat() < .5f ? 1 : 4);
        }
        for (var n = 0; n < calls.Length; n++)
        {
            if (before >= calls[n] || now < calls[n] || slot.Court is not { Escorts: [.., var line] } || line.Go != 0) continue;
            line.Go = ctx.Tick;
            Cue(ctx, CueKind.EnemyAttack, line.At, "charge");
            ctx.World.Presentation.Shake(new ShakeEvent(ctx.Tick, 2.2f, .5f));
            if (n == 0) Muster(ctx, ref slot, power, line.Gap < 3 ? ctx.Rng.NextFloat() < .5f ? 4 : 5 : ctx.Rng.NextFloat() < .5f ? 0 : 1);
        }
    }

    private static void Muster(in EnemyCtx ctx, ref PartSlot slot, float power, int gap)
    {
        var way = Ground(ctx.Self.Pos - ctx.HeroPos);
        var line = new ArkenCourt.Escort { At = ctx.HeroPos, Axis = MathX.NormalizeOr(way, Vector2.UnitX), Tick = ctx.Tick, Gap = gap, Power = power, End = way.Length() - ArkenBody.EscortEnd };
        // 통로가 벽 속이면 반대쪽을, 거기도 막혔으면 가운데를 비운다
        if (!Room(ctx, line)) line.Gap = ArkenBody.Lanes - 2 - gap;
        if (!Room(ctx, line)) line.Gap = 2;
        (slot.Court ??= new()).Escorts.Add(line);
        Cue(ctx, CueKind.KnightSwell, line.Spot(-ArkenBody.EscortFrom, 0f), "escort");

        static bool Room(in EnemyCtx ctx, ArkenCourt.Escort line)
        {
            var at = line.Spot(0f, Aside(line.Gap + .5f));
            return ctx.World.Nav.IsInsideMap(at) && ctx.World.Nav.Clearance(at) > 14f;
        }
    }

    /// <summary><paramref name="lane"/> 번째 칸이 가운데에서 옆으로 떨어진 거리(땅 기준 px).</summary>
    public static float Aside(float lane) => (lane - (ArkenBody.Lanes - 1) * .5f) * ArkenBody.LaneGap;

    // 세워 둔 문과 유령을 움직인다. 왕이 무엇을 하든 돈다.
    private void Reign(in EnemyCtx ctx, ref PartSlot slot)
    {
        if (slot.Court is not { } court) return;
        var w = ctx.World;
        float body = Body(ctx);
        for (var i = court.Doors.Count - 1; i >= 0; i--)
        {
            var door = court.Doors[i];
            float age = (ctx.Tick - door.Tick) * World.Dt, turn = ArkenBody.DoorTurn(age);
            if (age > ArkenBody.DoorShut + DoorStay + DoorSink)
            {
                court.Doors.RemoveAt(i);
                continue;
            }
            bool swings = age >= ArkenBody.DoorShut - ArkenBody.DoorSwing;
            if (!swings && door.Left is null && age >= door.Late + DoorSolid)
            {
                (door.Left, door.Right) = (new(door.Hinge, ArkenBody.DoorTip(door.Hinge, door.Axis, -1, ArkenBody.DoorWide)), new(door.Hinge, ArkenBody.DoorTip(door.Hinge, door.Axis, 1, ArkenBody.DoorWide)));
                w.Barriers.Add(door.Left.Value);
                w.Barriers.Add(door.Right.Value);
            }
            if (!swings) continue;
            Loosen(w, door);
            if (!door.Struck && !door.Shut && Caught(door, ArkenBody.DoorTurn(age - World.Dt), ctx.HeroPos, body))
            {
                door.Struck = true;
                Hit(ctx, p.Shut * door.Power, Level(door.Axis), 46f, true);
            }
            if (door.Shut || age < ArkenBody.DoorShut) continue;
            door.Shut = true;
            Cue(ctx, CueKind.KnightSlam, Vector2.Lerp(door.Hinge, ArkenBody.DoorTip(door.Hinge, door.Axis, 1, 0f), .6f), "door");
            w.Presentation.Shake(new ShakeEvent(ctx.Tick, 6f, .3f));
        }
        for (var i = court.Escorts.Count - 1; i >= 0; i--)
        {
            var line = court.Escorts[i];
            if (line.Go == 0) continue;
            float front = line.Front(ctx.Tick);
            if (line.Gone == 0 && front >= line.End) line.Gone = ctx.Tick;
            if (front - ArkenBody.Ranks * ArkenBody.RankGap > line.End + 60f) court.Escorts.RemoveAt(i);
            else if (!line.Struck && Trampled(line, front, ctx.HeroPos, body))
            {
                line.Struck = true;
                Hit(ctx, p.Escort * line.Power, Level(line.Axis), 34f, true);
            }
        }
    }

    // 땅 기준의 쪽을 화면의 쪽으로 바꾼다
    private static Vector2 Level(Vector2 axis) => MathX.NormalizeOr(new(axis.X, axis.Y / FacingMath.IsoYScale), Vector2.UnitX);

    /// <summary>경첩에서 본 상대의 자리: 문짝의 길이 안에서, 닫히는 문짝이 이미 지나왔거나 곧 덮을 각 안에 있는가. <paramref name="turn"/> 은 문짝이 벌어진 각의 반이다.</summary>
    private static bool Caught(ArkenCourt.Door door, float turn, Vector2 hero, float body)
    {
        var at = Ground(hero - door.Hinge);
        float far = at.Length(), side = MathF.Abs(KnightGait.Wrap(MathF.Atan2(at.Y, at.X) - MathF.Atan2(door.Axis.Y, door.Axis.X)));
        // 문짝이 몸에 닿는 순간 맞는다. 가운데에 선 상대는 다 닫힐 때 맞는다
        return far < ArkenBody.DoorLong + body && side * far < turn * far + body && (turn - side) * far < body * 1.6f;
    }

    private static bool Trampled(ArkenCourt.Escort line, float front, Vector2 hero, float body)
    {
        var at = Ground(hero - line.At);
        float along = Vector2.Dot(at, line.Axis), side = line.Axis.X * at.Y - line.Axis.Y * at.X, touch = ArkenBody.EscortBody + body;
        if (along > line.End || along > front + touch || along < front - (ArkenBody.Ranks - 1) * ArkenBody.RankGap - touch) return false;
        for (var lane = 0; lane < ArkenBody.Lanes; lane++)
            if (line.Full(lane) && MathF.Abs(side - Aside(lane)) < touch) return true;
        return false;
    }

    private static void Loosen(World w, ArkenCourt.Door door)
    {
        if (door.Left is not { } left || door.Right is not { } right) return;
        w.Barriers.Remove(left);
        w.Barriers.Remove(right);
        (door.Left, door.Right) = (null, null);
    }

    // 왕이 쓰러지거나 몸이 바뀌면 문은 그대로 가라앉고 유령은 그 자리에서 흩어진다.
    private static void Dismiss(in EnemyCtx ctx)
    {
        if (Court(ctx.Self) is not { } court) return;
        foreach (var door in court.Doors)
        {
            Loosen(ctx.World, door);
            door.Down = Math.Min(door.Down, ctx.Tick);
        }
        foreach (var line in court.Escorts)
            if (line.Gone == 0) line.Gone = ctx.Tick;
        court.Doors.Clear();
        court.Escorts.Clear();
    }

    // 자동 조작이 읽는 것: 곧 닫힐 문과 달려올 줄 가운데 먼저 닿는 것.
    private static bool Closing(Enemy e, Vector2 hero, float body, int tick, out Vector2 from, out Vector2 to, out float reach, out float time)
    {
        (from, to, reach, time) = (e.Pos, e.Pos, 0f, float.MaxValue);
        if (Court(e) is not { } court) return false;
        foreach (var door in court.Doors)
        {
            float left = ArkenBody.DoorShut - .1f - (tick - door.Tick) * World.Dt;
            var at = Ground(hero - door.Hinge);
            float side = MathF.Abs(KnightGait.Wrap(MathF.Atan2(at.Y, at.X) - MathF.Atan2(door.Axis.Y, door.Axis.X)));
            if (door.Struck || door.Shut || side > ArkenBody.DoorWide + .1f || left >= time) continue;
            from = to = door.Hinge;
            (reach, time) = (ArkenBody.DoorLong / Ground(MathX.NormalizeOr(hero - door.Hinge, Level(door.Axis))).Length() + body, MathF.Max(0f, left));
        }
        foreach (var line in court.Escorts)
        {
            var at = Ground(hero - line.At);
            float along = Vector2.Dot(at, line.Axis), side = line.Axis.X * at.Y - line.Axis.Y * at.X, front = line.Front(tick), touch = ArkenBody.EscortBody + body;
            // 아직 서 있는 줄은 곧 떠난다고 본다
            float left = MathF.Max(0f, (along - front - touch) / ArkenBody.EscortPace) + (line.Go == 0 ? MathF.Max(0f, ArkenBody.Calls[0] - ArkenBody.CallAt - (tick - line.Tick) * World.Dt) : 0f);
            float safe = Aside(line.Gap + .5f), need = MathF.Abs(side - safe) - (1.5f * ArkenBody.LaneGap - touch);
            if (line.Struck || line.Gone != 0 || need <= 0f || along > line.End || along < front - ArkenBody.Ranks * ArkenBody.RankGap || left >= time) continue;
            // 통로의 반대쪽에 있는 것으로 셈해, 피하면 통로로 간다
            float push = side > safe ? 24f : -24f;
            from = to = line.Spot(along, side + push);
            (reach, time) = (Vector2.Distance(hero, from) + need, left);
        }
        return time < float.MaxValue;
    }
}
