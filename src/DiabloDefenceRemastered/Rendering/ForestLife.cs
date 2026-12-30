using DiabloDefenceRemastered.Core.Map;
using Microsoft.Xna.Framework.Graphics;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;
using XnaVector4 = Microsoft.Xna.Framework.Vector4;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 숲에 도는 바람(2026-12-26). 잔바람 위로 돌풍이 띠를 이루어 지나간다. 고사리와 덤불을 눕히는 셰이더(<c>RoomMesh.fx</c> 의 Gust)와
/// 낙엽을 굴리는 <see cref="ForestLife"/> 가 같은 식을 써서, 풀이 눕는 자리에서 낙엽도 함께 날린다.
/// </summary>
internal static class ForestWind
{
    /// <summary>바람이 가는 쪽(Tx, Ty). 화면에서는 오른쪽으로 분다.</summary>
    public static readonly Vector2 Way = Vector2.Normalize(new Vector2(1f, -0.55f));

    /// <summary>그 자리에 지금 부는 돌풍(0~1). 셰이더의 식과 숫자가 같아야 한다.</summary>
    public static float Gust(float tx, float ty, float time)
    {
        var a = (tx * Way.X + ty * Way.Y) * 0.30f - time * 1.15f;
        var b = (ty * Way.X - tx * Way.Y) * 0.23f;
        var v = 0.5f + 0.5f * MathF.Sin(a + 1.4f * MathF.Sin(a * 0.37f + b));
        return v * v * v * (0.55f + 0.45f * MathF.Sin(time * 0.21f + b * 0.3f));
    }
}

/// <summary>
/// 숲길에서 불 말고도 움직이는 것들(2026-12-26): 떨어지고 바람에 구르는 낙엽, 그루터기와 비석에 앉았다가 다가가면 날아가는 까마귀, 등불에 꼬이는 하루살이, 시체에 꼬이는 파리.
/// 방 메시와 같은 재질·깊이·법선으로 그려 달빛과 불빛을 그대로 받는다. 표시 전용이라 판에는 닿지 않고 난수도 따로 쓴다.
/// </summary>
/// <remarks>좌표는 방 메시와 같다(X = Tx, Y = −Ty, Z = 위, 단위 = 하위 칸).</remarks>
internal sealed class ForestLife(string assetRoot) : IDisposable
{
    /// <summary>숲이 아닌 바깥 방(제사장)에서 날리는 잎과 꽃잎의 수. 셋에 하나가 꽃잎이다.</summary>
    private const int MaxDrift = 66;
    private const int MaxLeaves = 170, MaxCrows = 26, MaxFeathers = 24, GnatsPerLamp = 5, MaxGnats = 60, FliesPerBody = 3, MaxFlies = 48;
    /// <summary>까마귀가 놀라는 거리(칸)와, 날아간 뒤 다시 앉기까지의 시간(초).</summary>
    private const float Startle = 3.3f, Return = 45f;

    private enum Fall { Gone, Air, Rest, Roll }

    private struct Leaf
    {
        public Fall Is;
        public Vector3 At, Go;
        public float Size, Turn, Spin, Phase, Left, Lift;
        public XnaVector2 Uv;
    }

    private struct Crow
    {
        public Vector3 Home, At, Go;
        public float Face, Phase, Fled, Alarm, Look, LookTo, Tilt, TiltTo, NextLook, Peck, NextPeck, Hop, Walk, Paces, FaceTo, NextFuss, Fuss, Beat, Wing;
        public bool Flying, Shed;
    }

    /// <summary>날아오르며 떨군 깃.</summary>
    private struct Feather
    {
        public Vector3 At;
        public float Turn, Phase, Left, Length;
    }

    private readonly Random _rng = new(0xC40);
    private readonly Leaf[] _leaves = new Leaf[MaxLeaves];
    private Crow[] _crows = [];
    private readonly Feather[] _feathers = new Feather[MaxFeathers];
    private readonly CrowBody _body = new();
    private Texture2D? _plumage;
    private RoomMesh? _room;
    private bool _drift;   // 낙엽 더미가 없는 방: 담쟁이 잎과 꽃잎이 바람에 날린다
    private RoomVertex[] _vertices = [];
    private int[] _indices = [];
    private int _nv, _ni;
    private DynamicVertexBuffer? _vb;
    private DynamicIndexBuffer? _ib;
    private readonly List<RoomMesh.Part> _parts = [];
    private float _time = -1f;

    public IReadOnlyList<RoomMesh.Part> Parts => _parts;

    private float U(float a = 0f, float b = 1f) => a + (b - a) * _rng.NextSingle();
    private static float Smooth(float v) => (v = Math.Clamp(v, 0f, 1f)) * v * (3f - 2f * v);

    /// <summary>한 프레임 나아가고 정점을 다시 짓는다. <paramref name="time"/> = 스테이지 초, <paramref name="alarms"/> = 까마귀가 겁낼 자리들(Tx, Ty), <paramref name="walk"/> = 걷는 칸인가.</summary>
    public Vector2? Takeoff { get; private set; }

    public void Update(GraphicsDevice device, RoomMesh room, IsoMath iso, RectF view, float time, ReadOnlySpan<Vector2> alarms, Func<int, int, bool> walk)
    {
        if (!ReferenceEquals(room, _room))
        {
            _room = room;
            _drift = room.Walk is not null && !room.Parts.Any(p => p.Name == "wild_leaf");
            Array.Clear(_leaves);
            Array.Clear(_feathers);
            Perch(room, walk);
            _time = -1f;
        }
        var dt = _time < 0f ? 0f : Math.Clamp(time - _time, 0f, 0.1f);
        var fresh = _time < 0f;
        _time = time;
        (_nv, _ni) = (0, 0);
        _parts.Clear();
        var air = view.Inflate(70f);
        MoveLeaves(room, iso, air, time, dt, fresh);
        if (_drift)
        {
            var ivy = room.Parts.FirstOrDefault(p => p.Name == "wild_ivy");
            Lay(room, "wild_drift", new Coat(ivy?.Color ?? new XnaVector4(0.6f, 0.6f, 0.5f, 0.4f), 0.70f, ivy?.Diffuse), () => { for (var i = 0; i < MaxDrift; i++) if (i % 3 > 0) DrawLeaf(_leaves[i], time); });
            Lay(room, "wild_petal", null, () => { for (var i = 0; i < MaxDrift; i += 3) DrawLeaf(_leaves[i], time); });
        }
        else Lay(room, "wild_leaf", null, () => { foreach (ref var l in _leaves.AsSpan()) DrawLeaf(l, time); });
        Takeoff = null;
        for (var i = 0; i < _crows.Length; i++)
        {
            ref var crow = ref _crows[i];
            bool perched = !crow.Flying;
            MoveCrow(ref crow, i, time, dt, alarms);
            if (perched && crow.Flying && Seen(crow.At, view, iso))
                Takeoff ??= iso.ToWorld(new TileCoord(crow.At.X, -crow.At.Y));
        }
        MoveFeathers(room, time, dt);
        _plumage ??= RoomMesh.LoadMipmapped(device, Path.Combine(assetRoot, "own", "r3d", "wild", "crow_diff.png"));
        Lay(room, "wild_crow", new Coat(new XnaVector4(1.16f, 1.07f, 1.00f, 1f), 0.54f, _plumage), () =>
        {
            foreach (ref var c in _crows.AsSpan()) if (Seen(c.At, air)) DrawCrow(c, time);
            foreach (ref var f in _feathers.AsSpan()) if (f.Left > 0f && Seen(f.At, air)) DrawFeather(f);
        });
        Lay(room, "wild_gnat", new Coat(new XnaVector4(0.46f, 0.40f, 0.32f, 1f), 0.90f), () => DrawGnats(room, air, time));
        Lay(room, "wild_fly", new Coat(new XnaVector4(0.022f, 0.022f, 0.026f, 1f), 0.35f), () => DrawFlies(room, air, time));
        if (_ni == 0) return;
        if (_vb is null || _vb.VertexCount < _nv)
        {
            _vb?.Dispose();
            _vb = new DynamicVertexBuffer(device, RoomVertex.Declaration, _vertices.Length, BufferUsage.WriteOnly);
        }
        if (_ib is null || _ib.IndexCount < _ni)
        {
            _ib?.Dispose();
            _ib = new DynamicIndexBuffer(device, IndexElementSize.ThirtyTwoBits, _indices.Length, BufferUsage.WriteOnly);
        }
        _vb.SetData(_vertices, 0, _nv, SetDataOptions.Discard);
        _ib.SetData(_indices, 0, _ni, SetDataOptions.Discard);
        for (var i = 0; i < _parts.Count; i++) _parts[i] = _parts[i] with { Vertices = _vb, Indices = _ib };
    }

    /// <summary>방 메시에 없는 재질의 색과 거칠기.</summary>
    private sealed record Coat(XnaVector4 Color, float Rough, Texture2D? Diffuse = null);

    /// <summary>한 재질의 것들을 이어 짓고 그릴 조각으로 등록한다.</summary>
    private void Lay(RoomMesh room, string name, Coat? coat, Action draw)
    {
        var from = _ni;
        var like = coat is null ? room.Parts.FirstOrDefault(p => p.Name == name) : null;
        if (coat is null && like is null) return;      // 낙엽이 없는 방
        draw();
        if (_ni == from) return;
        _parts.Add(new RoomMesh.Part(name, coat?.Diffuse ?? like?.Diffuse, null, coat?.Color ?? like?.Color ?? XnaVector4.One, null!, null!, (_ni - from) / 3)
        {
            Rough = coat?.Rough ?? like?.Rough ?? 0.7f,
            Chunks = [new RoomMesh.Chunk(new RectF(-1e6f, -1e6f, 1e6f, 1e6f), from, (_ni - from) / 3)],
        });
    }

    private static bool Seen(Vector3 p, RectF view, IsoMath iso) => Inside(iso.ToWorld(new TileCoord(p.X, -p.Y)) - Vector2.UnitY * (p.Z * RoomHeightMap.ZPx), view);
    private static bool Inside(Vector2 p, RectF view) => p.X > view.X0 && p.X < view.X1 && p.Y > view.Y0 && p.Y < view.Y1;
    private IsoMath? _iso;
    private bool Seen(Vector3 p, RectF view) => _iso is { } iso && Seen(p, view, iso);

    // ── 낙엽 ─────────────────────────────────────────────────────

    /// <summary>잎이 눕는 높이. 층이 진 방에서는 걷는 돌바닥 위이고, 절벽 밖은 끝없이 떨어지게 아주 낮다.</summary>
    private static float FloorAt(RoomMesh room, float tx, float ty)
    {
        if (room.Walk is not { } walk) return (room.GroundAt(tx, ty) ?? 0f) + 0.012f;
        return room.GroundAt(tx, ty) is { } z ? MathF.Max(z, walk.At(new TileCoord(tx, ty))) + 0.03f : Abyss;
    }

    private const float Abyss = -9f;

    private void MoveLeaves(RoomMesh room, IsoMath iso, RectF view, float time, float dt, bool fresh)
    {
        _iso = iso;
        var born = 0;
        var count = _drift ? MaxDrift : _leaves.Length;
        for (var i = 0; i < count; i++)
        {
            ref var l = ref _leaves[i];
            if (l.Is == Fall.Gone)
            {
                // 화면 안 어느 땅 위에서든 떨어진다. 한꺼번에 쏟아지지 않게 한 프레임에 하나까지만 새로 난다
                if (!fresh && (born > 0 || U() > dt * 7f)) continue;
                var spot = iso.ToTile(new Vector2(U(view.X0, view.X1), U(view.Y0, view.Y1 + 120f)));
                var ground = room.GroundAt(spot.Tx, spot.Ty);
                if (ground is null) continue;
                born++;
                if (_drift) ground = FloorAt(room, spot.Tx, spot.Ty);
                var rest = fresh && i < count * 3 / 5;
                l = new Leaf
                {
                    Is = rest ? Fall.Rest : Fall.Air,
                    At = new Vector3(spot.Tx, -spot.Ty, ground.Value + (rest ? 0f : U(2.6f, 6.0f))),
                    Size = U(0.055f, 0.098f), Turn = U(0f, 6.28f), Spin = U(-2.2f, 2.2f), Phase = U(0f, 6.28f), Left = U(5f, 16f),
                    Uv = new XnaVector2(U(), U()),
                };
                if (_drift && i % 3 == 0) l.Size *= 0.62f;
                if (fresh && !rest && i % 4 > 0) l.Is = Fall.Gone;
                continue;
            }
            if (!Seen(l.At, view, iso) && !Seen(l.At with { Z = 0f }, view, iso)) { l.Is = Fall.Gone; continue; }
            var (tx, ty) = (l.At.X, -l.At.Y);
            var gust = ForestWind.Gust(tx, ty, time);
            var wind = new Vector3(ForestWind.Way.X, -ForestWind.Way.Y, 0f);
            var floor = FloorAt(room, tx, ty);
            if (floor <= Abyss && (l.Is == Fall.Rest || l.At.Z < Abyss + 0.5f)) { l.Is = Fall.Gone; continue; }
            switch (l.Is)
            {
                case Fall.Air:
                    // 좌우로 미끄러지며 내려온다. 끝에 닿을 때마다 잠깐 떠오르고 가운데를 지날 때 빠르게 떨어진다
                    l.Phase += dt * (2.5f + l.Spin * 0.35f);
                    var (swing, glide) = MathF.SinCos(l.Phase);
                    var side = new Vector3(MathF.Cos(l.Turn), MathF.Sin(l.Turn), 0f);
                    l.Go = Vector3.Lerp(l.Go, wind * (0.28f + 2.1f * gust) + side * (0.85f * glide) - Vector3.UnitZ * (0.36f + 0.62f * glide * glide - 0.35f * gust), MathF.Min(1f, dt * 5f));
                    l.At += l.Go * dt;
                    l.Turn += l.Spin * dt * (0.35f + 0.9f * gust);
                    l.Lift = 0.75f * swing;
                    if (l.At.Z <= floor) (l.Is, l.At.Z, l.Go) = (Fall.Rest, floor, Vector3.Zero);
                    break;
                case Fall.Rest:
                    l.Lift = float.Lerp(l.Lift, 0f, MathF.Min(1f, dt * 9f));
                    l.At.Z = floor;
                    l.Left -= dt;
                    if (gust > 0.5f && U() < dt * 2.4f * gust)
                        (l.Is, l.Go) = (Fall.Roll, wind * U(0.9f, 2.4f) + new Vector3(U(-0.5f, 0.5f), U(-0.5f, 0.5f), U(0.7f, 1.7f)));
                    else if (l.Left < 0f) l.Is = Fall.Gone;
                    break;
                case Fall.Roll:
                    // 돌풍에 들려 데굴데굴 구르다가 바람이 자면 눕는다
                    l.Go += (wind * (2.6f * gust) - l.Go with { Z = 0f }) * (dt * 1.6f) - Vector3.UnitZ * (dt * 3.4f);
                    l.At += l.Go * dt;
                    l.Turn += dt * 3.5f * l.Spin;
                    l.Phase += dt * 9f;
                    l.Lift = MathF.Sin(l.Phase) * 1.1f;
                    if (l.At.Z > floor) break;
                    l.At.Z = floor;
                    if (gust > 0.3f && l.Go.LengthSquared() > 0.5f) l.Go = l.Go with { Z = U(0.25f, 0.95f) * gust };
                    else (l.Is, l.Go, l.Left) = (Fall.Rest, Vector3.Zero, U(5f, 14f));
                    break;
            }
        }
    }

    /// <summary>가운데 잎맥에서 접힌 잎 한 장. 배경의 낙엽과 같은 모양이다.</summary>
    private void DrawLeaf(in Leaf l, float time)
    {
        if (l.Is == Fall.Gone) return;
        var size = l.Size * (l.Is == Fall.Rest ? Smooth(l.Left / 0.7f) : 1f);
        var (sin, cos) = MathF.SinCos(l.Turn);
        var (tipUp, tipFlat) = MathF.SinCos(l.Lift);
        var (rollUp, rollFlat) = MathF.SinCos(l.Is == Fall.Rest ? 0f : 0.6f * MathF.Sin(l.Phase * 1.3f + 1f));
        var y = new Vector3(cos * tipFlat, sin * tipFlat, tipUp) * size;
        var x = new Vector3(-sin * rollFlat, cos * rollFlat, rollUp) * size;
        var n = Vector3.Normalize(Vector3.Cross(y, x));
        if (n.Z < 0f) n = -n;
        var curl = n * (size * 0.34f);
        var at = _nv;
        // 바닥 판정(0.03)을 넘는 끝은 잎마다 까만 점으로 보이므로 누운 잎은 그 안에 둔다
        var low = l.Is == Fall.Rest && l.At.Z < 0.03f;
        Vector3 Flat(Vector3 p) => low ? p with { Z = MathF.Min(p.Z, 0.028f) } : p;
        Put(Flat(l.At - y), n, 0.95f, l.Uv);
        Put(Flat(l.At + x * 0.6f + curl), Vector3.Normalize(n - x / size * 0.35f), 0.95f, l.Uv + new XnaVector2(0.012f, 0f));
        Put(Flat(l.At + y * 1.1f + curl * 0.2f), n, 0.95f, l.Uv + new XnaVector2(0f, 0.012f));
        Put(Flat(l.At - x * 0.6f + curl), Vector3.Normalize(n + x / size * 0.35f), 0.80f, l.Uv + new XnaVector2(0.012f, 0.012f));
        Tri(at, at + 1, at + 2);
        Tri(at, at + 2, at + 3);
    }

    // ── 까마귀 ───────────────────────────────────────────────────

    /// <summary>길섶의 그루터기와 줄기(<see cref="RoomMesh.Perches"/>), 시체, 길 가장자리의 바닥에 몇 마리씩 무리를 지어 앉힌다.</summary>
    private void Perch(RoomMesh room, Func<int, int, bool> walk)
    {
        var crows = new List<Crow>();
        var taken = new List<Vector3>();
        bool Road(float x, float y, int reach)
        {
            for (var dy = -reach; dy <= reach; dy++)
                for (var dx = -reach; dx <= reach; dx++)
                    if (walk((int)MathF.Round(x) + dx, (int)MathF.Round(-y) + dy)) return true;
            return false;
        }
        var bodies = room.Carrion.ToHashSet();
        var spots = room.Perches.Concat(bodies).Where(p => Road(p.X, p.Y, 1)).ToList();
        for (var ty = 1; ty < room.HeightCells; ty++)
            for (var tx = 1; tx < room.HeightCells; tx++)
                if (walk(tx, ty) && !walk(tx - 1, ty) && room.GroundAt(tx, ty) is { } z && MathF.Abs(z) < 0.1f) spots.Add(new Vector3(tx, -ty, z));
        foreach (var p in spots.OrderBy(p => bodies.Contains(p) ? _rng.Next(600) : p.Z > 0.3f ? _rng.Next(1000) : 700 + _rng.Next(1000)))
        {
            if (crows.Count >= MaxCrows) break;
            if (taken.Exists(t => Vector3.Distance(t, p) < 6f)) continue;
            taken.Add(p);
            crows.Add(New(p));
            // 곁의 바닥에 한두 마리가 더 내려앉아 쫀다
            for (var k = _rng.Next(1, 3); k > 0; k--)
            {
                var (sin, cos) = MathF.SinCos(U(0f, 6.28f));
                var q = p + new Vector3(cos, sin, 0f) * U(0.8f, 1.5f);
                if (room.GroundAt(q.X, -q.Y) is { } z && MathF.Abs(z) < 0.5f) crows.Add(New(q with { Z = z }));
            }
        }
        _crows = [.. crows];
        Crow New(Vector3 at) => new() { Home = at, At = at, Face = U(0f, 6.28f), Phase = U(0f, 20f), Alarm = -1f, NextLook = U(0f, 2f), NextPeck = U(1f, 6f), Peck = -1f, Hop = -1f, NextFuss = U(1f, 8f), Fuss = -1f, Wing = U(0.92f, 1.06f) };
    }

    private void MoveCrow(ref Crow c, int index, float time, float dt, ReadOnlySpan<Vector2> alarms)
    {
        if (c.Flying)
        {
            c.Fled += dt;
            // 뛰어오르며 크게 몇 번 친 뒤 나무 위로 멀어진다. 내리칠 때 몸이 떠밀려 올라간다
            var push = MathF.Max(0f, -MathF.Cos(c.Beat));
            c.Beat += dt * (17.5f - 5.5f * Smooth(c.Fled / 1.6f));
            var climb = float.Lerp(3.0f, 1.9f, Smooth(c.Fled / 1.2f)) * (0.45f + 1.1f * push);
            c.Go += (new Vector3(MathF.Cos(c.Face), MathF.Sin(c.Face), 0f) * (2.6f + 3.2f * Smooth(c.Fled / 1.1f)) + Vector3.UnitZ * climb - c.Go) * MathF.Min(1f, dt * 5f);
            c.Tilt = 0.35f * MathF.Sin(c.Phase + c.Fled * 0.9f);
            c.Face += dt * c.Tilt;
            if (c.Fled < 6f) c.At += c.Go * dt;
            else if (c.Fled > Return && !Near(c.Home, alarms, 16f)) (c.Flying, c.At, c.Alarm, c.Tilt, c.TiltTo, c.Peck, c.Hop, c.Walk, c.Fuss, c.Shed) = (false, c.Home, -1f, 0f, 0f, -1f, -1f, 0f, -1f, false);
            if (!c.Shed && c.Fled > 0.14f)
            {
                c.Shed = true;
                for (var k = _rng.Next(0, 3); k > 0; k--) Moult(c.At + new Vector3(U(-0.2f, 0.2f), U(-0.2f, 0.2f), 0.25f));
            }
            return;
        }
        if (c.Alarm < 0f)
        {
            if (Near(c.At, alarms, Startle)) c.Alarm = 0f;
            // 곁의 새가 날면 따라 난다
            else for (var i = 0; i < _crows.Length; i++)
                if (i != index && _crows[i] is { Flying: true, Fled: < 0.6f } o && Vector3.Distance(o.Home, c.At) < 4f) { c.Alarm = 0f; break; }
        }
        if (c.Alarm >= 0f)
        {
            c.Alarm += dt;
            c.Peck = -1f;
            if (c.Alarm < 0.06f + 0.30f * (index * 0.618f % 1f)) return;
            var away = Vector2.Zero;
            foreach (var a in alarms)
            {
                var d = new Vector2(c.At.X, c.At.Y) - new Vector2(a.X, -a.Y);
                away += d / MathF.Max(0.3f, d.LengthSquared());
            }
            // 화면 위쪽 숲으로 달아난다
            away = Vector2.Normalize(away + new Vector2(-0.25f, 0.35f));
            (c.Flying, c.Fled, c.Beat, c.Face, c.Go) = (true, 0f, 0f, MathF.Atan2(away.Y, away.X) + U(-0.4f, 0.4f), new Vector3(away.X, away.Y, 0f) * 0.8f + Vector3.UnitZ * 2.6f);
            return;
        }
        var ground = c.Home.Z < 0.3f;
        // 고개는 홱 돌리고 멈춘다. 천천히 돌리면 새처럼 보이지 않는다
        if (time > c.NextLook)
        {
            (c.LookTo, c.TiltTo, c.NextLook) = (U(-1.15f, 1.15f), U() < 0.4f ? U(-0.45f, 0.45f) : 0f, time + U(0.35f, 2.2f));
            if (ground && c.Hop < 0f && c.Walk <= 0f && c.Peck < 0f)
            {
                var toward = c.Home - c.At + new Vector3(U(-0.7f, 0.7f), U(-0.7f, 0.7f), 0f);
                var what = U();
                if (what < 0.12f) (c.Hop, c.Go) = (0f, Vector3.Normalize(toward with { Z = 0f }) * 0.30f);
                else if (what < 0.40f) (c.Walk, c.FaceTo, c.LookTo, c.TiltTo) = (U(2f, 6f), MathF.Atan2(toward.Y, toward.X), 0f, 0f);
            }
        }
        c.Look += (c.LookTo - c.Look) * MathF.Min(1f, dt * 22f);
        c.Tilt += (c.TiltTo - c.Tilt) * MathF.Min(1f, dt * 16f);
        if (c.Peck < 0f && time > c.NextPeck && c.Walk <= 0f && c.Hop < 0f) c.Peck = 0f;
        if (c.Peck >= 0f && (c.Peck += dt * 2.6f) > 3f) (c.Peck, c.NextPeck) = (-1f, time + U(2f, 7f));
        // 이따금 깃을 부풀려 털고 날개를 추스른다
        if (c.Fuss < 0f && time > c.NextFuss && c.Peck < 0f) c.Fuss = 0f;
        if (c.Fuss >= 0f && (c.Fuss += dt) > 1.3f) (c.Fuss, c.NextFuss) = (-1f, time + U(5f, 14f));
        if (c.Walk > 0f)
        {
            // 한 걸음씩 뒤뚱거리며 걷는다. Paces = 걸음 수
            var turn = MathF.IEEERemainder(c.FaceTo - c.Face, MathF.Tau);
            c.Face += Math.Clamp(turn, -dt * 5f, dt * 5f);
            var pace = MathF.Min(c.Walk, dt * 2.7f);
            (c.Walk, c.Paces) = (c.Walk - pace, c.Paces + pace);
            var (sin, cos) = MathF.SinCos(c.Face);
            var next = c.At + new Vector3(cos, sin, 0f) * (pace * Stride);
            if (Vector3.Distance(next with { Z = 0f }, c.Home with { Z = 0f }) < 0.9f) c.At = next;
            else c.Walk = 0f;
        }
        // 멈추면 내딛던 발을 마저 디딘다
        else if (c.Paces % 1f is > 0f and var part) c.Paces = part + dt * 5f >= 1f ? MathF.Floor(c.Paces) + 1f : c.Paces + dt * 5f;
        if (c.Hop >= 0f)
        {
            c.Hop += dt * 3.6f;
            var next = c.At + c.Go * (dt * 3.6f);
            if (Vector3.Distance(next with { Z = 0f }, c.Home with { Z = 0f }) < 0.9f) c.At = next;
            c.Face += Math.Clamp(MathF.IEEERemainder(MathF.Atan2(c.Go.Y, c.Go.X) - c.Face, MathF.Tau), -dt * 12f, dt * 12f);
            c.At.Z = c.Home.Z + 0.10f * MathF.Sin(MathF.PI * MathF.Min(1f, c.Hop));
            if (c.Hop >= 1f) (c.Hop, c.At.Z) = (-1f, c.Home.Z);
        }
        static bool Near(Vector3 p, ReadOnlySpan<Vector2> from, float reach)
        {
            foreach (var a in from)
                if (Vector2.DistanceSquared(new Vector2(p.X, -p.Y), a) < reach * reach) return true;
            return false;
        }
    }

    /// <summary>까마귀의 크기와 한 걸음의 너비(칸).</summary>
    private const float CrowScale = 0.95f, Stride = 0.084f;

    /// <summary>지금 하는 짓에서 자세를 짓고 <see cref="CrowBody"/> 로 몸을 지어 그 자리에 놓는다.</summary>
    private void DrawCrow(in Crow c, float time)
    {
        if (c.Flying && c.Fled > 6f) return;
        CrowPose p;
        if (c.Flying)
        {
            // 웅크렸다 차고 오르고(처음 0.16초), 날개는 어깨가 먼저 치고 손목 바깥이 늦게 따라온다
            var open = Smooth(c.Fled / 0.17f);
            var (sin, cos) = MathF.SinCos(c.Beat);
            var wide = float.Lerp(1.05f, 0.72f, Smooth(c.Fled / 1.5f));
            var arm = 0.16f + wide * cos;
            var hand = arm * 0.55f + 0.95f * wide * MathF.Cos(c.Beat - 0.95f);
            var rise = MathF.Max(0f, -sin);      // 올려 치는 동안
            var level = Smooth((c.Fled - 0.25f) / 1.2f);
            p = new CrowPose
            {
                Pitch = float.Lerp(0.85f, 0.16f, level) * open + 0.30f * (1f - open) + 0.05f * cos,
                Roll = c.Tilt * 0.9f * level,
                Height = 0.150f + 0.03f * open,
                Open = open * (1f - 0.30f * rise),
                Arm = arm * open, Hand = hand * open,
                Bend = 0.24f * sin * open, Twist = -0.45f * sin * open,
                Fan = open * float.Lerp(1f, 0.35f, level), Tail = open * float.Lerp(0.55f, 0.06f, level),
                Tuck = Smooth((c.Fled - 0.12f) / 0.35f),
                Step = new Vector2(-0.02f, -0.02f),
            };
        }
        else
        {
            var dip = c.Peck >= 0f ? MathF.Pow(MathF.Max(0f, MathF.Sin(c.Peck * MathF.Tau * 0.5f)), 0.6f) : 0f;
            // 놀라면 몸을 낮췄다가 목을 뺀다
            var scare = c.Alarm >= 0f ? Smooth(c.Alarm / 0.08f) : 0f;
            // 깃 털기: 부풀리고(앞 0.9초) 떨다가 날개를 들썩여 접는다
            var puff = c.Fuss >= 0f ? Smooth(c.Fuss / 0.25f) * Smooth((1.05f - c.Fuss) / 0.3f) : 0f;
            var shake = puff * MathF.Sin(time * 52f);
            var shrug = c.Fuss > 0.75f ? MathF.Max(0f, MathF.Sin((c.Fuss - 0.75f) / 0.55f * MathF.PI)) : 0f;
            // 걸음: 디딘 발은 뒤로 밀리고 든 발은 앞으로 나간다. 머리는 걸음마다 앞으로 뺐다 멈춘다
            var pace = c.Paces % 1f;
            var moving = c.Walk > 0f || pace > 0f;
            var left = (int)c.Paces % 2 == 0;
            var (swing, stand) = moving ? (Stride / CrowScale * (Smooth(pace) - 0.5f), Stride / CrowScale * (0.5f - pace)) : (0f, 0f);
            var up = moving ? 0.030f * MathF.Sin(MathF.PI * pace) : 0f;
            var hop = c.Hop >= 0f ? MathF.Sin(MathF.PI * MathF.Min(1f, c.Hop)) : 0f;
            var sway = moving ? 0.07f * MathF.Sin(c.Paces * MathF.PI) : 0f;
            p = new CrowPose
            {
                Pitch = float.Lerp(0.44f, -0.36f, dip) + 0.10f * scare - 0.10f * hop + (moving ? -0.12f : 0f) + 0.012f * MathF.Sin(time * 2.1f + c.Phase),
                Roll = sway + 0.10f * shake,
                Height = 0.150f - 0.014f * scare + (moving ? 0.004f * MathF.Sin(MathF.PI * pace) : 0f) + 0.0015f * MathF.Sin(time * 3.3f + c.Phase),
                Dip = dip, Look = c.Look * (1f - dip) + 0.18f * shake, Tilt = c.Tilt * (1f - dip), Gape = 0.22f * scare,
                Puff = puff * 0.8f + 0.10f,
                Open = 0.10f * shrug + 0.16f * hop + 0.05f * scare, Arm = 0.35f * shrug + 0.5f * hop, Hand = 0.1f * shrug,
                Tail = 0.10f + 0.22f * MathF.Pow(MathF.Max(0f, MathF.Sin(time * 1.3f + c.Phase * 2f)), 24f) - 0.25f * dip, Fan = 0.35f * shrug + 0.3f * hop,
                Step = left ? new Vector2(swing, stand) : new Vector2(stand, swing), Lift = left ? new Vector2(up, 0f) : new Vector2(0f, up),
                Tuck = 0.25f * hop,
            };
        }
        _body.Build(p);
        Place(c.At, c.Face, CrowScale * c.Wing);
    }

    /// <summary>지은 몸을 방에 놓는다.</summary>
    private void Place(Vector3 at, float face, float scale)
    {
        var (sin, cos) = MathF.SinCos(face);
        var first = _nv;
        foreach (ref readonly var v in _body.Vertices)
            Put(at + new Vector3(v.Pos.X * cos - v.Pos.Y * sin, v.Pos.X * sin + v.Pos.Y * cos, v.Pos.Z) * scale, new Vector3(v.Normal.X * cos - v.Normal.Y * sin, v.Normal.X * sin + v.Normal.Y * cos, v.Normal.Z), v.Open, new XnaVector2(v.Uv.X, v.Uv.Y));
        var ix = _body.Indices;
        for (var i = 0; i < ix.Length; i += 3) Tri(first + ix[i], first + ix[i + 1], first + ix[i + 2]);
    }

    private void Moult(Vector3 at)
    {
        foreach (ref var f in _feathers.AsSpan())
            if (f.Left <= 0f)
            {
                f = new Feather { At = at, Turn = U(0f, 6.28f), Phase = U(0f, 6.28f), Left = U(9f, 16f), Length = U(0.11f, 0.17f) };
                return;
            }
    }

    /// <summary>떨어진 깃은 요람처럼 좌우로 미끄러지며 천천히 내려앉는다.</summary>
    private void MoveFeathers(RoomMesh room, float time, float dt)
    {
        foreach (ref var f in _feathers.AsSpan())
        {
            if (f.Left <= 0f) continue;
            var floor = (room.GroundAt(f.At.X, -f.At.Y) ?? 0f) + 0.034f;
            if (f.At.Z <= floor) { (f.At.Z, f.Left) = (floor, f.Left - dt); continue; }
            f.Phase += dt * 3.1f;
            var glide = MathF.Cos(f.Phase);
            var (sin, cos) = MathF.SinCos(f.Turn);
            var gust = 0.10f + 0.9f * ForestWind.Gust(f.At.X, -f.At.Y, time);
            f.At += (new Vector3(cos, sin, 0f) * (0.75f * glide) + new Vector3(ForestWind.Way.X, -ForestWind.Way.Y, 0f) * gust - Vector3.UnitZ * (0.16f + 0.34f * glide * glide)) * dt;
            f.Turn += dt * 0.7f;
        }
    }

    private void DrawFeather(in Feather f)
    {
        var tip = 0.55f * MathF.Sin(f.Phase) * Smooth((f.At.Z - 0.05f) / 0.3f);
        var (sin, cos) = MathF.SinCos(tip);
        _body.Shed(new Vector3(cos, 0f, sin), new Vector3(-sin, 0f, cos), f.Length * Smooth(f.Left / 0.8f));
        Place(f.At, f.Turn, 1f);
    }

    // ── 날벌레 ───────────────────────────────────────────────────

    /// <summary>
    /// 등불마다 하루살이 몇 마리가 불빛 위에서 떼 지어 떤다. 자리와 시각만으로 정해지므로 쌓아 두는 것이 없다.
    /// 날개를 그리면 나비로 읽혀(2026-12-26) 몸 하나만 점으로 찍는다.
    /// </summary>
    private void DrawGnats(RoomMesh room, RectF view, float time)
    {
        var count = 0;
        foreach (var lamp in room.Sky?.Lamps ?? [])
        {
            var at = new Vector3(lamp.At.X, -lamp.At.Y, lamp.At.Z);
            if (!Seen(at, view) || !Lit(room, lamp.At)) continue;
            for (var k = 0; k < GnatsPerLamp && count < MaxGnats; k++, count++)
            {
                var seed = at.X * 7.31f + at.Y * 3.17f + k * 2.399f;
                // 저마다 좁은 데를 맴돌며 잘게 떤다
                var home = new Vector3(MathF.Cos(seed), MathF.Sin(seed), 0f) * (0.08f + 0.13f * MathF.Abs(MathF.Sin(seed * 3.7f)));
                var p = at + home + new Vector3(
                    0.09f * MathF.Sin(time * 2.9f + seed) + 0.035f * MathF.Sin(time * 11.3f + seed * 2.1f),
                    0.09f * MathF.Sin(time * 3.7f + seed * 1.9f) + 0.035f * MathF.Sin(time * 9.1f + seed * 0.7f),
                    0.16f + 0.10f * MathF.Sin(time * 2.3f + seed * 1.3f) + 0.04f * MathF.Sin(time * 13.7f + seed));
                Speck(p, 0.0085f + 0.0035f * MathF.Abs(MathF.Sin(seed * 5.1f)));
            }
        }
    }

    /// <summary>시체마다 파리 몇 마리. 한자리에 붙어 있다가 불쑥 옮겨 앉는다.</summary>
    private void DrawFlies(RoomMesh room, RectF view, float time)
    {
        var count = 0;
        foreach (var body in room.Carrion)
        {
            if (!Seen(body, view)) continue;
            for (var k = 0; k < FliesPerBody && count < MaxFlies; k++, count++)
            {
                var seed = body.X * 5.13f + body.Y * 2.71f + k * 1.931f;
                // 한 바퀴(1.6~2.8초) 가운데 앞 3분의 1 만 난다
                var beat = time / (1.6f + 1.2f * MathF.Abs(MathF.Sin(seed * 1.7f))) + seed;
                var (turn, part) = (MathF.Floor(beat), Smooth((beat - MathF.Floor(beat)) * 3f));
                Vector3 Land(float n) => body + new Vector3(0.24f * MathF.Sin(n * 12.9898f + seed), 0.24f * MathF.Sin(n * 78.233f + seed * 2f), 0.02f);
                var p = Vector3.Lerp(Land(turn), Land(turn + 1f), part);
                var air = MathF.Sin(part * MathF.PI);
                p += new Vector3(0.09f * MathF.Sin(time * 17f + seed), 0.09f * MathF.Cos(time * 21f + seed), 0.26f + 0.05f * MathF.Sin(time * 27f + seed)) * air;
                Speck(p, 0.013f);
            }
        }
    }

    /// <summary>카메라를 보는 작은 네모.</summary>
    private void Speck(Vector3 p, float r)
    {
        var v = _nv;
        Vector3 right = new Vector3(0.7071f, 0.7071f, 0f) * r, up = new Vector3(-0.3536f, 0.3536f, 0.866f) * r;
        Put(p - up, Vector3.UnitZ, 1f, default);
        Put(p + right, Vector3.UnitZ, 1f, default);
        Put(p + up, Vector3.UnitZ, 1f, default);
        Put(p - right, Vector3.UnitZ, 1f, default);
        Tri(v, v + 1, v + 2);
        Tri(v, v + 2, v + 3);
    }

    /// <summary>불꽃이 있는 등불인가. 그늘을 받치는 빛에는 벌레가 꼬이지 않는다.</summary>
    private static bool Lit(RoomMesh room, XnaVector3 lamp)
    {
        foreach (var c in room.Candles)
            if (MathF.Abs(c.X - lamp.X) < 0.15f && MathF.Abs(c.Y - lamp.Y) < 0.15f && MathF.Abs(c.Z - lamp.Z) < 0.5f) return true;
        return false;
    }

    // ── 짓기 ─────────────────────────────────────────────────────

    private void Put(Vector3 p, Vector3 n, float open, XnaVector2 uv)
    {
        if (_nv == _vertices.Length) Array.Resize(ref _vertices, Math.Max(4096, _vertices.Length * 2));
        _vertices[_nv++] = new RoomVertex(new XnaVector3(p.X, p.Y, p.Z), new XnaVector3(n.X, n.Y, n.Z), new XnaVector4(1f, 0f, 0f, open), uv);
    }

    private void Tri(int a, int b, int c)
    {
        if (_ni + 3 > _indices.Length) Array.Resize(ref _indices, Math.Max(12288, _indices.Length * 2));
        (_indices[_ni], _indices[_ni + 1], _indices[_ni + 2]) = (a, b, c);
        _ni += 3;
    }

    public void Dispose()
    {
        _vb?.Dispose();
        _ib?.Dispose();
        _plumage?.Dispose();
    }
}
