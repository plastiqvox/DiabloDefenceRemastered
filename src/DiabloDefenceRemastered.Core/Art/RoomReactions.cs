namespace DiabloDefenceRemastered.Core.Art;

/// <summary>방 안의 충격과 표면 반응. 월드 좌표와 시뮬레이션 시간만 쓰고 전투 상태는 바꾸지 않는다.</summary>
public sealed class RoomReactions
{
    public enum Kind { Step, Current, Steam, MixedSteam, Fracture }
    public readonly record struct Patch(Kind Kind, Vector2 Pos, float Born, float Radius, float Seed);
    private readonly record struct Front(Vector2 Pos, float Born, float Reach);
    private readonly record struct Contact(Vector2 Pos, float Born, float Radius, bool Hot);
    private readonly record struct Walker(Vector2 Pos, float Travel, bool Left, int Tick);

    private readonly List<Front> _fronts = new(12);
    private readonly List<Contact> _contacts = new(48);
    private readonly Dictionary<EntityId, Walker> _walkers = [];
    private readonly List<EntityId> _expired = [];
    private readonly List<Patch> _steps = new(64), _sparks = new(32), _steam = new(32), _chips = new(36);
    public IReadOnlyList<Patch> Steps => _steps;
    public IReadOnlyList<Patch> Sparks => _sparks;
    public IReadOnlyList<Patch> Steam => _steam;
    public IReadOnlyList<Patch> Chips => _chips;
    public bool HasWaterEffects => _steps.Count + _sparks.Count + _steam.Count > 0;
    public bool HasGust => _fronts.Count > 0;
    public const float StepLife = 3.6f, CurrentLife = 0.38f, SteamLife = 1.35f;

    public void Clear()
    {
        _fronts.Clear();
        _contacts.Clear();
        _walkers.Clear();
        _steps.Clear();
        _sparks.Clear();
        _steam.Clear();
        _chips.Clear();
    }

    private static void Push<T>(List<T> items, T value)
    {
        if (items.Count == items.Capacity) items.RemoveAt(0);
        items.Add(value);
    }

    private static float Seed(Vector2 pos, float time) =>
        StableHash.ToUnit(StableHash.Of((uint)(int)pos.X, (uint)(int)pos.Y, (uint)(time * World.TicksPerSecond)));

    public void Advance(int tick)
    {
        var now = tick * World.Dt;
        while (_fronts.Count > 0 && now - _fronts[0].Born > 1.6f) _fronts.RemoveAt(0);
        for (var i = _contacts.Count - 1; i >= 0; i--)
            if (now - _contacts[i].Born >= (_contacts[i].Hot ? 2f : 7f)) _contacts.RemoveAt(i);
        Trim(_steps, StepLife);
        Trim(_sparks, CurrentLife);
        Trim(_steam, SteamLife);
        if (tick % World.TicksPerSecond != 0) return;
        _expired.Clear();
        foreach (var (id, walker) in _walkers)
            if (tick - walker.Tick > World.TicksPerSecond) _expired.Add(id);
        foreach (var id in _expired) _walkers.Remove(id);

        void Trim(List<Patch> items, float life)
        {
            while (items.Count > 0 && now - items[0].Born >= life) items.RemoveAt(0);
        }
    }

    public void Walk(EntityId id, Vector2 prev, Vector2 pos, int tick)
    {
        // 한 화면에 여러 틱이 지난 경우 마지막으로 본 자리부터 거리를 센다.
        var known = _walkers.TryGetValue(id, out var w);
        if (known && w.Tick == tick) return;
        var delta = pos - (known ? w.Pos : prev);
        delta.Y *= 2f;
        var distance = delta.Length();
        if (distance < 0.01f) return;
        if (distance > 32f) { _walkers.Remove(id); return; } // 순간이동
        var travel = w.Travel + distance;
        var left = w.Left;
        if (travel >= 23f)
        {
            travel %= 23f;
            left = !left;
            var offset = new Vector2(-delta.Y, 0.5f * delta.X) * ((left ? 3.5f : -3.5f) / distance);
            var angle = MathF.Atan2(delta.Y, delta.X) / MathF.Tau + 0.5f;
            var radius = 23f + 12f * StableHash.ToUnit(StableHash.Of(id.Key, (uint)tick));
            Push(_steps, new Patch(Kind.Step, pos + offset, tick * World.Dt, radius, angle));
        }
        _walkers[id] = new Walker(pos, travel, left, tick);
    }

    public void Blast(Vector2 pos, float radius, float now, bool fracture = true)
    {
        foreach (var f in _fronts)
            if (now - f.Born < 0.12f && Vector2.DistanceSquared(pos, f.Pos) < 18f * 18f) return;
        Push(_fronts, new Front(pos, now, Math.Clamp(180f + radius * 1.5f, 210f, 360f)));
        if (!fracture) return;
        // 같은 돌을 다시 치면 금이 넓어진다. 방이 바뀔 때까지 최근 36곳만 남긴다.
        var size = Math.Clamp(radius * 1.34f, 54f, 106f);
        for (var i = _chips.Count - 1; i >= 0; i--)
        {
            var c = _chips[i];
            if (Vector2.DistanceSquared(pos, c.Pos) > 25f * 25f) continue;
            _chips.RemoveAt(i);
            Push(_chips, c with { Radius = Math.Min(118f, Math.Max(c.Radius + 4f, size)) });
            return;
        }
        Push(_chips, new Patch(Kind.Fracture, pos, now, size, Seed(pos, now)));
    }

    // 파면이 도착한 뒤 한 번 밀렸다가 제자리로 돌아오는 감쇠 진동. 화면의 세로 거리는 절반이다.
    public Vector2 Gust(Vector2 pos, float now)
    {
        var sum = Vector2.Zero;
        foreach (var front in _fronts)
        {
            var d = pos - front.Pos;
            d.Y *= 2f;
            var len2 = d.LengthSquared();
            if (len2 >= front.Reach * front.Reach) continue;
            var r = MathF.Sqrt(len2);
            var age = now - front.Born - r / 780f;
            if (age <= 0f || age >= 1.12f) continue;
            var k = MathF.Sin(age * 14f) * MathF.Exp(-3.7f * age) * (1f - r / front.Reach);
            sum += d * (2.6f * k / Math.Max(8f, r));
        }
        return Vector2.Clamp(sum, -Vector2.One, Vector2.One);
    }

    public void Arc(Vector2 pos, float now)
    {
        foreach (var s in _sparks)
            if (now - s.Born < 0.16f && Vector2.DistanceSquared(pos, s.Pos) < 38f * 38f) return;
        Push(_sparks, new Patch(Kind.Current, pos, now, 46f, Seed(pos, now)));
    }

    public void ContactAt(Vector2 pos, float radius, float now, bool hot)
    {
        radius = Math.Clamp(radius, 14f, 78f);
        var mixed = false;
        var at = pos;
        for (var i = _contacts.Count - 1; i >= 0; i--)
        {
            var other = _contacts[i];
            var delta = other.Pos - pos;
            delta.Y *= 2f;
            if (other.Hot == hot)
            {
                if (now - other.Born < 0.25f && delta.LengthSquared() < 16f * 16f && other.Radius >= radius) return;
                continue;
            }
            var reach = radius + other.Radius;
            if (delta.LengthSquared() > reach * reach) continue;
            at = Vector2.Lerp(pos, other.Pos, radius / reach);
            mixed = true;
            break;
        }
        Push(_contacts, new Contact(pos, now, radius, hot));
        if (!hot && !mixed) return;
        var kind = mixed ? Kind.MixedSteam : Kind.Steam;
        foreach (var puff in _steam)
            if (kind == puff.Kind && now - puff.Born < 0.45f && Vector2.DistanceSquared(at, puff.Pos) < 26f * 26f) return;
        Push(_steam, new Patch(kind, at, now, Math.Clamp(radius * 0.7f + 20f, 32f, 65f), Seed(at, now)));
    }
}
