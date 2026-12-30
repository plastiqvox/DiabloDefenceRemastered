using System.Runtime.InteropServices;
using DiabloDefenceRemastered.Core.Sim.Projectiles;
using Microsoft.Xna.Framework.Graphics;
using Matrix = Microsoft.Xna.Framework.Matrix;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;
using XnaVector4 = Microsoft.Xna.Framework.Vector4;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 메테오가 부서지며 튀는 돌. 큰 덩어리는 낮게 밀려나 떨어지고 구르다가 균열 둘레에 멈춘다. 부스러기는 몇 갈래로 몰려 빠르게 흩어진다.
/// 모두 같은 중력을 받으므로 크기 차이는 튀는 높이와 구르는 거리에서 드러난다. 피해 판정은 없다.
/// 지팡이에 찍혀 깨진 석판(<see cref="AddSlab"/>)도 같은 궤도를 쓴다. 열이 없고 작으며 휘두른 쪽과 양옆으로 튄다.
/// </summary>
internal sealed class MeteorDebris : IDisposable
{
    public const float Life = 3.3f;
    private const int Chunks = 4, Rubble = 9, Chips = 36, Count = Chunks + Rubble + Chips;
    private const float Gravity = 24f;   // 폭발 반경/초²
    private const int MaxImpacts = 4;
    private const int SlabChunks = 4, SlabRubble = 11, SlabChips = 30;
    private const float SlabHeat = -1f;       // 셰이더가 석판 색을 고르는 표시
    private const float SlabGravity = 1750f;   // px/초². 찍힌 반경과 무관하게 떨어진다

    private enum Size : byte { Chunk, Rubble, Chip }

    /// <summary>한 조각의 궤도. 비행 → 짧은 반동 → 구르며 정지.</summary>
    private readonly record struct Piece(Size Size, Vector2 Origin, Vector2 Dir, float Radius, float Speed, float Lift, float Flight, float Hop,
        float Delay, float Drag, float Friction, float Spin, float End, float Heat, uint Key, int Shape);

    /// <summary>Glow = 충돌 지점의 불빛이 돌에 묻는 세기, Pool = 그 뒤에도 남는 용암빛.</summary>
    // Dusty 가 거짓이면 큰 조각이 떨어져도 먼지 고리를 두르지 않는다. 터뜨린 쪽이 먼지를 따로 그린다
    private readonly record struct Impact(Vector2 Foot, float Radius, int Tick, Piece[] Pieces, float Glow = 1f, float Pool = 1f, bool Dusty = true);

    /// <summary>한 순간의 자세. Landed = 첫 착지 뒤 지난 시간(전이면 음수), Settle = 바닥에 눕는 정도.</summary>
    internal readonly record struct Pose(Vector2 Foot, float Height, float Spin, float FinalSpin, float Settle, float Alpha, float Landed, bool Slab);

    private sealed record Shape(CutRock.Corner[] Corners, Vector3[] Faces);

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct Vertex(XnaVector3 position, XnaVector3 normal, XnaVector4 data, XnaVector4 local, XnaVector3 axis) : IVertexType
    {
        public XnaVector3 Position = position;
        public XnaVector3 Normal = normal;
        public XnaVector4 Data = data;
        public XnaVector4 Local = local;
        public XnaVector3 Axis = axis;

        public static readonly VertexDeclaration Declaration = new(
            new VertexElement(0, VertexElementFormat.Vector3, VertexElementUsage.Position, 0),
            new VertexElement(12, VertexElementFormat.Vector3, VertexElementUsage.Normal, 0),
            new VertexElement(24, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 0),
            new VertexElement(40, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 1),
            new VertexElement(56, VertexElementFormat.Vector3, VertexElementUsage.TextureCoordinate, 2));

        readonly VertexDeclaration IVertexType.VertexDeclaration => Declaration;
    }

    private static readonly Shape[] Boulders = [.. Enumerable.Range(0, 7).Select(i => Cut((uint)i, 15))];
    private static readonly Shape[] Splinters = [.. Enumerable.Range(0, 6).Select(i => Cut((uint)i + 40u, 8))];

    private readonly Effect _fx;
    private readonly List<Impact> _impacts = new(MaxImpacts);
    private readonly List<(Piece Piece, Pose Pose, Vector2 Stretch, float Age, Impact Impact)> _visible = new(Count * 2);
    private Vertex[] _verts = new Vertex[24576];
    private int _count;

    private MeteorDebris(Effect fx) => _fx = fx;

    public static MeteorDebris? TryLoad(GraphicsDevice device, IAppLog log)
    {
        try
        {
            var fx = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "MeteorDebris.mgfxo")));
            var debris = new MeteorDebris(fx);
            debris.Warm(device);
            log.Info("METEORDEBRIS shader=on");
            return debris;
        }
        catch (Exception e)
        {
            log.Info($"METEORDEBRIS shader=off reason=\"{e.GetType().Name}: {e.Message}\"");
            return null;
        }
    }

    // 드라이버는 셰이더를 처음 그릴 때 마저 번역한다. 넓이가 없는 삼각형을 미리 그려 첫 착탄에서 화면이 멈칫하지 않게 한다.
    private void Warm(GraphicsDevice device)
    {
        device.BlendState = BlendState.AlphaBlend;
        device.DepthStencilState = DepthStencilState.None;
        device.RasterizerState = RasterizerState.CullNone;
        _fx.CurrentTechnique.Passes[0].Apply();
        device.DrawUserPrimitives(PrimitiveType.TriangleList, _verts, 0, 1);
    }

    public void Clear() => _impacts.Clear();

    public void Add(Vector2 foot, float radius, int tick, uint seed, ArenaGrid? arena)
    {
        if (_impacts.Count == MaxImpacts) _impacts.RemoveAt(0);
        _impacts.Add(new Impact(foot, radius, tick, Shatter(foot, radius, seed, arena)));
    }

    /// <summary>지팡이에 찍힌 석판 조각. <paramref name="aim"/> = 휘두른 쪽(바닥 방향).</summary>
    /// <param name="clear">찍은 손이 덮은 반경(px). 돌이 그 바깥에서 둥글게 튄다. 가운데에서 튀면 착지 먼지가 손을 가린다.</param>
    public void AddSlab(Vector2 foot, Vector2 aim, float radius, int tick, uint seed, ArenaGrid? arena, float glow = 0.55f, float clear = 0f)
    {
        if (_impacts.Count == MaxImpacts) _impacts.RemoveAt(0);
        _impacts.Add(new Impact(foot, radius, tick, Chip(foot, aim, radius, seed, arena, clear), Glow: glow, Pool: 0f));
    }

    /// <summary>달리는 균열이 지나는 순간마다 양옆으로 들썩이는 돌. <paramref name="speed"/> = 머리의 속도(px/초).</summary>
    public void AddRift(Vector2 foot, Vector2 dir, float length, float speed, int tick, uint seed, ArenaGrid? arena)
    {
        if (length < 20f) return;
        if (_impacts.Count == MaxImpacts) _impacts.RemoveAt(0);
        var main = MathF.Atan2(dir.Y * 2f, dir.X);
        var step = 13f / new Vector2(dir.X, dir.Y * 2f).Length();
        var pieces = new Piece[(int)(length / step)];
        for (uint i = 0; i < pieces.Length; i++)
        {
            var key = StableHash.Of(seed, i, 73u);
            float R(uint salt) => StableHash.ToUnit(StableHash.Of(key, salt));
            var size = i % 14 == 5 ? Size.Chunk : i % 3 == 0 ? Size.Rubble : Size.Chip;
            var at = (i + R(14)) * step;
            var angle = main + (R(1) < 0.5f ? -1f : 1f) * (0.55f + 1.15f * R(6));
            var (rad, flight, range, hop, drag, friction, end) = size switch
            {
                Size.Chunk => (4.2f + 2.6f * R(2), 0.17f + 0.07f * R(3), 14f + 14f * R(4), 0.14f, 0f, 9f, 1.5f + 0.5f * R(5)),
                Size.Rubble => (1.6f + 2.2f * R(2) * R(7), 0.20f + 0.17f * R(3), 14f + 32f * R(4), 0.24f, 0f, 8f, 1.2f + 0.7f * R(5)),
                _ => (0.5f + 0.9f * R(2) * R(2), 0.16f + 0.30f * R(3), 14f + 56f * R(4) * R(11), 0.30f, 2.6f, 10f, 0.5f + 0.8f * R(5)),
            };
            var origin = foot + dir * at;
            var piece = Launch(size, origin, angle, rad, flight, range, hop, drag, friction, end, SlabHeat, SlabGravity, key, R(12), R(13), arena);
            pieces[i] = piece with { Delay = piece.Delay + at / speed };
        }
        _impacts.Add(new Impact(foot, 60f, tick, pieces, Glow: 0.4f, Pool: 0f));
    }

    /// <summary>둥글게 퍼지는 파장이 지나는 순간 들썩이는 돌. 바깥쪽일수록 드물어 앞날이 흐려지지 않는다.</summary>
    public void AddRing(Vector2 foot, float[] lanes, float range, float speed, int tick, uint seed, ArenaGrid? arena)
    {
        if (_impacts.Count == MaxImpacts) _impacts.RemoveAt(0);
        int count = (int)(range * .42f);
        var pieces = new List<Piece>(count);
        for (uint i = 0; i < count; i++)
        {
            var key = StableHash.Of(seed, i, 83u);
            float R(uint salt) => StableHash.ToUnit(StableHash.Of(key, salt));
            var size = i % 25 == 7 ? Size.Chunk : i % 3 == 0 ? Size.Rubble : Size.Chip;
            var angle = R(1) * MathF.Tau;
            var way = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            var at = 44f + (range - 90f) * MathF.Pow(R(14), 0.72f);
            if (at > ShockRing.Reach(lanes, way) - 12f) continue;
            var (rad, flight, reach, hop, drag, friction, end) = size switch
            {
                Size.Chunk => (3.4f + 2.2f * R(2), 0.17f + 0.07f * R(3), 10f + 12f * R(4), 0.13f, 0f, 9f, 1.0f + 0.5f * R(5)),
                Size.Rubble => (1.5f + 2.0f * R(2) * R(7), 0.20f + 0.16f * R(3), 10f + 26f * R(4), 0.22f, 0f, 8f, 0.8f + 0.6f * R(5)),
                _ => (0.5f + 0.9f * R(2) * R(2), 0.18f + 0.28f * R(3), 12f + 44f * R(4) * R(11), 0.28f, 2.6f, 10f, 0.5f + 0.6f * R(5)),
            };
            var piece = Launch(size, foot + new Vector2(way.X, way.Y * .5f) * at, angle + (R(6) - .5f) * 1.6f, rad, flight, reach, hop, drag, friction, end,
                SlabHeat, SlabGravity, key, R(12), R(13), arena);
            pieces.Add(piece with { Delay = piece.Delay + at / speed });
        }
        _impacts.Add(new Impact(foot, 60f, tick, [.. pieces], Glow: 0.4f, Pool: 0f));
    }

    /// <summary>한꺼번에 들려 깨지는 여러 자리에서 솟는 돌. 옆보다 위로 높이 튄다.</summary>
    public void AddHeave(IReadOnlyList<Vector2> spots, float radius, int tick, uint seed, ArenaGrid? arena)
    {
        if (spots.Count == 0) return;
        if (_impacts.Count == MaxImpacts) _impacts.RemoveAt(0);
        const int each = 16;
        var pieces = new Piece[spots.Count * each];
        for (uint i = 0; i < pieces.Length; i++)
        {
            var key = StableHash.Of(seed, i, 91u);
            float R(uint salt) => StableHash.ToUnit(StableHash.Of(key, salt));
            var size = i % each < 2 ? Size.Chunk : i % 3 == 0 ? Size.Rubble : Size.Chip;
            float angle = R(1) * MathF.Tau, far = radius * .8f * MathF.Sqrt(R(14));
            var (rad, flight, reach, hop, drag, friction, end) = size switch
            {
                Size.Chunk => (4.4f + 2.8f * R(2), 0.30f + 0.10f * R(3), 10f + 14f * R(4), 0.20f, 0f, 9f, 1.4f + 0.5f * R(5)),
                Size.Rubble => (1.8f + 2.2f * R(2) * R(7), 0.32f + 0.20f * R(3), 12f + 28f * R(4), 0.26f, 0f, 8f, 1.1f + 0.6f * R(5)),
                _ => (0.6f + 1.0f * R(2) * R(2), 0.26f + 0.34f * R(3), 14f + 46f * R(4) * R(11), 0.30f, 2.6f, 10f, 0.6f + 0.7f * R(5)),
            };
            pieces[i] = Launch(size, spots[(int)i / each] + new Vector2(MathF.Cos(angle), MathF.Sin(angle) * .5f) * far, angle + (R(6) - .5f) * 1.2f, rad, flight, reach, hop, drag, friction, end,
                SlabHeat, SlabGravity, key, R(12), R(13), arena);
        }
        _impacts.Add(new Impact(spots[0], 60f, tick, pieces, Glow: 0.4f, Pool: 0f, Dusty: false));
    }

    /// <summary>틈의 가장자리에서 밀려나 구르는 잔돌. 자리마다 <c>Delay</c> 초 뒤부터 <paramref name="late"/> 초 안에 떨어져 나온다.</summary>
    public void AddSpill(IReadOnlyList<(Vector2 Foot, Vector2 Dir, float Delay)> holes, int tick, uint seed, ArenaGrid? arena, float late = .30f)
    {
        if (_impacts.Count == MaxImpacts) _impacts.RemoveAt(0);
        const int each = 11;
        var pieces = new Piece[holes.Count * each];
        for (uint i = 0; i < pieces.Length; i++)
        {
            var (foot, dir, delay) = holes[(int)i / each];
            var key = StableHash.Of(seed, i, 79u);
            float R(uint salt) => StableHash.ToUnit(StableHash.Of(key, salt));
            var rubble = i % each < 4;
            // 몸이 미는 쪽으로 더 많이 밀린다
            var angle = MathF.Atan2(dir.Y, dir.X) + (R(6) + R(10) - 1f) * 2.3f;
            var origin = foot + new Vector2(MathF.Cos(angle), .5f * MathF.Sin(angle)) * (5f + 6f * R(7));
            var piece = rubble
                ? Launch(Size.Rubble, origin, angle, 1.3f + 1.5f * R(2), .13f + .10f * R(3), 5f + 13f * R(4), .10f, 0f, 9f, .9f + .5f * R(5), SlabHeat, SlabGravity, key, R(12), R(13), arena)
                : Launch(Size.Chip, origin, angle, .5f + .7f * R(2), .14f + .20f * R(3), 6f + 26f * R(4) * R(11), .16f, 2.6f, 10f, .5f + .5f * R(5), SlabHeat, SlabGravity, key, R(12), R(13), arena);
            pieces[i] = piece with { Delay = piece.Delay + delay + late * R(8) };
        }
        _impacts.Add(new Impact(holes[0].Foot, 60f, tick, pieces, Glow: 0f, Pool: 0f));
    }

    private static Piece[] Chip(Vector2 foot, Vector2 aim, float radius, uint seed, ArenaGrid? arena, float clear)
    {
        const int count = SlabChunks + SlabRubble + SlabChips;
        var pieces = new Piece[count];
        var main = MathF.Atan2(aim.Y, aim.X);
        // 앞과 양옆으로 갈라진 줄기. 자루가 있는 뒤쪽은 비운다.
        float Lane(uint k) => main + (k - 1.5f + 0.7f * (StableHash.ToUnit(StableHash.Of(seed, k, 7u)) - 0.5f)) * (clear > 0f ? MathF.Tau / SlabChunks : 1.15f);
        for (uint i = 0; i < count; i++)
        {
            var key = StableHash.Of(seed, i, 67u);
            float R(uint salt) => StableHash.ToUnit(StableHash.Of(key, salt));
            var size = i < SlabChunks ? Size.Chunk : i < SlabChunks + SlabRubble ? Size.Rubble : Size.Chip;
            var lane = Lane((uint)(R(1) * SlabChunks) % SlabChunks);
            // 무거운 조각은 낮게 들렸다 떨어지고, 잔돌은 높이 튄다. 크기 순서가 뒤집히면 스티로폼처럼 보인다.
            var (angle, rad, flight, range, hop, drag, friction, end) = size switch
            {
                Size.Chunk => (Lane(i), 5.2f + 3.4f * R(2), 0.20f + 0.08f * R(3), 0.42f + 0.34f * R(4), 0.16f, 0f, 8f, 2.5f + 0.7f * R(5)),
                Size.Rubble => (lane + (R(6) - 0.5f) * 1.1f, 1.8f + 2.5f * R(2) * R(7), 0.24f + 0.20f * R(3), 0.48f + 0.85f * R(4), 0.25f, 0f, 7f, 1.9f + 1.0f * R(5)),
                _ => (R(9) < 0.7f ? lane + (R(6) + R(10) - 1f) * 0.6f : R(6) * MathF.Tau, 0.55f + 0.95f * R(2) * R(2), 0.18f + 0.36f * R(3),
                    0.45f + 1.7f * R(4) * R(11), 0.30f, 2.6f, 10f, 0.65f + 1.1f * R(5)),
            };
            var rim = foot + new Vector2(MathF.Cos(angle), 0.5f * MathF.Sin(angle)) * clear;
            pieces[i] = Launch(size, rim, angle, clear > 0f ? rad * 0.8f : rad, flight, range * radius, hop, drag, friction, end, SlabHeat, SlabGravity, key, R(12), R(13), arena);
        }
        return pieces;
    }

    private static Piece[] Shatter(Vector2 foot, float radius, uint seed, ArenaGrid? arena)
    {
        var pieces = new Piece[Count];
        // 운석 본체의 크기는 단계와 무관하다. 폭발 반경이 커져도 조각은 덜 커진다.
        var scale = 30f + 0.65f * radius;
        var start = StableHash.ToUnit(StableHash.Of(seed, 1u)) * MathF.Tau;
        for (uint i = 0; i < Count; i++)
        {
            var key = StableHash.Of(seed, i, 61u);
            float R(uint salt) => StableHash.ToUnit(StableHash.Of(key, salt));
            var size = i < Chunks ? Size.Chunk : i < Chunks + Rubble ? Size.Rubble : Size.Chip;
            float angle, rad, flight, range, hop, drag = 0f, friction, end, heat;
            // 부스러기는 고르게 퍼지지 않고 큰 덩어리가 밀려난 쪽을 따라 줄기로 몰린다.
            float Ray(uint k) => start + (k + 0.62f * StableHash.ToUnit(StableHash.Of(seed, k, 7u))) * MathF.Tau / Chunks;
            var lane = Ray((uint)(R(1) * Chunks) % Chunks);
            switch (size)
            {
                case Size.Chunk:
                    angle = Ray(i);
                    rad = scale * (i == 0 ? 0.25f : 0.15f + 0.07f * R(2));
                    flight = 0.31f + 0.13f * R(3) - (i == 0 ? 0.04f : 0f);
                    range = 0.62f + 0.30f * R(4);
                    hop = 0.20f;
                    friction = 6.5f;
                    end = 2.75f + 0.45f * R(5);
                    heat = 1f;
                    break;
                case Size.Rubble:
                    angle = lane + (R(6) - 0.5f) * 1.25f;
                    rad = scale * (0.052f + 0.062f * R(2) * R(7));
                    flight = 0.34f + 0.24f * R(3);
                    range = 0.62f + 0.85f * R(4);
                    hop = 0.27f;
                    friction = 6f;
                    end = 2.1f + 0.8f * R(5);
                    heat = 0.55f + 0.45f * R(8);
                    break;
                default:
                    angle = R(9) < 0.72f ? lane + (R(6) + R(10) - 1f) * 0.55f : R(6) * MathF.Tau;
                    rad = scale * (0.013f + 0.027f * R(2) * R(2));
                    flight = 0.22f + 0.46f * R(3);
                    range = 0.55f + 1.75f * R(4) * R(11);
                    hop = 0.30f;
                    drag = 2.2f;
                    friction = 9f;
                    end = 0.75f + 1.25f * R(5);
                    heat = R(8) < 0.42f ? 1f : 0.25f;
                    break;
            }
            pieces[i] = Launch(size, foot, angle, rad, flight, range * radius, hop, drag, friction, end, heat, Gravity * radius, key, R(12), R(13), arena);
        }
        return pieces;
    }

    private static Piece Launch(Size size, Vector2 foot, float angle, float rad, float flight, float reach, float hop, float drag, float friction,
        float end, float heat, float gravity, uint key, float wait, float shape, ArenaGrid? arena)
    {
        var dir = new Vector2(MathF.Cos(angle), 0.5f * MathF.Sin(angle));
        const float carry = 1.42f;   // 착지 뒤 튀고 구르는 몫을 넉넉히 더한 거리
        if (arena is not null)
            for (var d = 6f; d <= reach * carry + rad; d += 6f)
            {
                var cell = arena.Iso.CellOf(foot + dir * d);
                if (arena.IsWalkable(cell.X, cell.Y)) continue;
                reach = Math.Max(0f, d - rad - 6f) / carry;
                break;
            }
        var speed = drag > 0f ? reach * drag / (1f - MathF.Exp(-drag * flight)) : reach / flight;
        var landing = drag > 0f ? speed * MathF.Exp(-drag * flight) : speed;
        // 구를 때 미끄러지지 않도록 회전은 땅에서의 속도와 반지름을 따른다.
        var spin = Math.Clamp(landing / Math.Max(rad, 1f), 2.5f, size == Size.Chip ? 26f : 13f);
        return new Piece(size, foot, dir, rad, speed, 0.5f * gravity * flight, flight, flight * hop,
            (size == Size.Chip ? 0.045f : 0.018f) * wait, drag, friction, spin, end, heat, key,
            (int)(shape * (size == Size.Chip ? Splinters.Length : Boulders.Length)));
    }

    private static bool TryPose(in Piece p, float age, out Pose pose)
    {
        pose = default;
        var t = age - p.Delay;
        if (t <= 0f || t >= p.End) return false;
        var g = 2f * p.Lift / p.Flight;
        var air = Math.Min(t, p.Flight);
        var hop = Math.Clamp(t - p.Flight, 0f, p.Hop);
        var roll = Math.Max(0f, t - p.Flight - p.Hop);
        var landing = p.Drag > 0f ? p.Speed * MathF.Exp(-p.Drag * p.Flight) : p.Speed;
        // 땅에 부딪힐 때마다 수평 속도를 크게 잃는다.
        var stop = (1f - MathF.Exp(-p.Friction * roll)) / p.Friction;
        var dist = (p.Drag > 0f ? p.Speed * (1f - MathF.Exp(-p.Drag * air)) / p.Drag : p.Speed * air) + landing * (0.46f * hop + 0.36f * stop);
        var height = 0.5f * g * (air * (p.Flight - air) + hop * (p.Hop - hop));
        var rate = p.Spin;
        float Turn(float flight, float bounce, float rest) => rate * (0.8f * flight + 0.62f * bounce + 0.36f * rest);
        var settle = Math.Clamp(roll * p.Friction / 2.4f, 0f, 1f);
        var fade = Math.Clamp((p.End - t) / 0.42f, 0f, 1f);
        // 사라질 때는 부서진 바닥 속으로 가라앉는다.
        height -= p.Radius * 0.55f * (1f - fade);
        pose = new Pose(p.Origin + p.Dir * dist, height, Turn(air, hop, stop), Turn(p.Flight, p.Hop, 1f / p.Friction),
            settle * settle * (3f - 2f * settle), Math.Min(1f, t / 0.03f) * fade, t - p.Flight, p.Heat < 0f);
        return true;
    }

    /// <summary>지금 보이는 조각을 모은다. <paramref name="mark"/> 는 큰 조각의 접지 그늘과 착지 먼지를 그리도록 자세를 넘긴다.</summary>
    public void Collect(float time, Action<Pose, float, uint> mark)
    {
        _visible.Clear();
        for (var n = _impacts.Count - 1; n >= 0; n--)
        {
            var impact = _impacts[n];
            var age = time - impact.Tick * World.Dt;
            if (age < -World.Dt || age >= Life)
            {
                _impacts.RemoveAt(n);
                continue;
            }
            foreach (ref readonly var p in impact.Pieces.AsSpan())
            {
                if (!TryPose(p, age, out var pose)) continue;
                var stretch = Vector2.Zero;
                if (p.Size == Size.Chip && pose.Landed < 0f && TryPose(p, age - 0.008f, out var before))
                    stretch = pose.Foot - before.Foot - new Vector2(0f, pose.Height - before.Height);
                _visible.Add((p, pose, stretch, age, impact));
                if (p.Size != Size.Chip) mark(impact.Dusty ? pose : pose with { Landed = -1f }, p.Radius, p.Key);
            }
        }
        _visible.Sort(static (a, b) => a.Pose.Foot.Y.CompareTo(b.Pose.Foot.Y));
    }

    public void Draw(GraphicsDevice device, Matrix toClip, IsoMath? iso, DepthStencilState? depth, bool front,
        Texture2D rockSurface, Texture2D? ground, Texture2D? light, Vector2 camera, Vector2 viewSize)
    {
        _count = 0;
        foreach (var v in _visible)
            if (v.Pose.Foot.Y > v.Impact.Foot.Y == front)
                Build(v.Piece, v.Pose, v.Stretch, v.Age, v.Impact, iso);
        if (_count == 0) return;
        var p = _fx.Parameters;
        p["ToClip"].SetValue(toClip);
        p["RockSurface"].SetValue(rockSurface);
        p["HasSurface"].SetValue(rockSurface.Width > 1 ? 1f : 0f);
        p["Occlude"].SetValue(ground is null ? 0f : 1f);
        if (ground is not null) p["GroundTexture"].SetValue(ground);
        p["HasLight"].SetValue(light is null ? 0f : 1f);
        if (light is not null) p["LightTexture"].SetValue(light);
        p["Camera"].SetValue(camera.ToXna());
        p["ViewSize"].SetValue(viewSize.ToXna());
        device.BlendState = BlendState.AlphaBlend;
        device.DepthStencilState = iso is null ? DepthStencilState.None : depth ?? DepthStencilState.None;
        device.RasterizerState = RasterizerState.CullNone;
        foreach (var pass in _fx.CurrentTechnique.Passes)
        {
            pass.Apply();
            device.DrawUserPrimitives(PrimitiveType.TriangleList, _verts, 0, _count / 3);
        }
    }

    private void Build(in Piece piece, in Pose pose, Vector2 stretch, float age, in Impact impact, IsoMath? iso)
    {
        var shape = (piece.Size == Size.Chip ? Splinters : Boulders)[piece.Shape];
        if (_count + shape.Corners.Length > _verts.Length) Array.Resize(ref _verts, _verts.Length * 2);
        var key = piece.Key;
        float R(uint salt) => StableHash.ToUnit(StableHash.Of(key, salt, 503u));
        // 바닥 방향(화면 px)을 등각 공간의 x·y 로 바꾼다. 구르는 축은 진행 방향에 직각으로 눕는다.
        static Vector3 Ground(Vector2 d) => new(d.X / 64f + d.Y / 32f, d.Y / 32f - d.X / 64f, 0f);
        var heading = Vector3.Normalize(Ground(piece.Dir));
        var axis = Vector3.Normalize(new Vector3(-heading.Y, heading.X, (R(4) - 0.5f) * 0.7f));
        var facing = Quaternion.Normalize(new Quaternion(R(1) - 0.5f, R(2) - 0.5f, R(3) - 0.5f, 0.2f + R(5)));
        var rot = Quaternion.CreateFromAxisAngle(axis, pose.Spin) * facing;
        if (pose.Settle > 0f)
        {
            // 멈출 때 바닥과 가장 가까운 면으로 눕는다. 모서리로 선 채 멈추면 돌이 가벼워 보인다.
            var last = Quaternion.CreateFromAxisAngle(axis, pose.FinalSpin) * facing;
            var down = Vector3.UnitZ;
            foreach (var face in shape.Faces)
            {
                var n = Vector3.Transform(face, last);
                if (n.Z < down.Z) down = n;
            }
            var tip = Vector3.Cross(down, -Vector3.UnitZ);
            var sin = tip.Length();
            if (sin > 1e-4f)
                rot = Quaternion.CreateFromAxisAngle(tip / sin, MathF.Asin(Math.Min(1f, sin)) * pose.Settle) * rot;
        }
        var low = 0f;
        foreach (ref readonly var c in shape.Corners.AsSpan())
            low = Math.Min(low, Vector3.Transform(c.Pos, rot).Z);

        const float unit = 1f / MeteorRockMesh.PxPerIsoUnit;
        // 땅에 닿은 돌은 바닥에 조금 박힌다.
        var bury = piece.Size == Size.Chip ? 0f : 0.10f * piece.Radius * Math.Clamp(pose.Landed / 0.05f, 0f, 1f);
        var baseZ = pose.Height / 39.1918f + (-low * piece.Radius - bury) * unit;
        var sum = iso is { } m ? (pose.Foot.Y - (m.H + 16f)) / 16f : 0f;
        var near = iso is { } map ? -0.6123724f * (2f * map.N + 2f) - 3f : 0f;
        var inv = 1f / (0.6123724f * 2f + 1f - near);

        var heat = piece.Heat < 0f ? piece.Heat : piece.Heat * MathF.Exp(-age * (piece.Size == Size.Chunk ? 1.05f : piece.Size == Size.Rubble ? 1.5f : 2.3f));
        // 충돌 섬광과 식어 가는 용암이 안쪽 면을 비춘다.
        var away = impact.Foot - pose.Foot;
        var far = new Vector2(away.X, away.Y * 2f).Length() / impact.Radius;
        var pool = (0.45f + 0.75f * MathF.Exp(-age * 0.95f)) * Math.Clamp((3f - age) / 0.6f, 0f, 1f);
        var fire = impact.Glow * (1.5f * MathF.Exp(-age * 5f) + 0.62f * pool * impact.Pool) / (0.55f + far * far);
        var toFire = Vector3.Normalize(Ground(away) * 32f / impact.Radius * 2f + new Vector3(0f, 0f, 0.22f + 0.3f * MathF.Exp(-age * 5f)));

        var span = stretch.Length();
        var along = span > 0.01f ? stretch / span : Vector2.Zero;
        var pull = Math.Min(span / Math.Max(piece.Radius, 0.5f), 1.9f);
        var shift = new XnaVector3(R(6), R(7), R(8)) * 40f;
        foreach (ref readonly var c in shape.Corners.AsSpan())
        {
            var o = Vector3.Transform(c.Pos, rot) * piece.Radius * unit;
            var n = Vector3.Transform(c.Normal, rot);
            var px = new Vector2(32f * (o.X - o.Y), 16f * (o.X + o.Y) - 39.1918f * (o.Z + baseZ));
            if (pull > 0f)
            {
                var fromCenter = px + new Vector2(0f, 39.1918f * baseZ);
                px += along * Vector2.Dot(fromCenter, along) * pull;
            }
            var d = iso is null ? 0f : (-0.6123724f * (sum + o.X + o.Y) - 0.5f * (o.Z + baseZ) - near) * inv;
            var glow = fire * Math.Clamp(0.12f + 0.88f * Vector3.Dot(n, toFire), 0f, 1f);
            _verts[_count++] = new Vertex(new XnaVector3(pose.Foot.X + px.X, pose.Foot.Y + px.Y, Math.Clamp(d, 0f, 1f)),
                new XnaVector3(n.X, n.Y, n.Z), new XnaVector4(pose.Alpha, heat, c.Edge, glow),
                new XnaVector4(c.Pos.X + shift.X, c.Pos.Y + shift.Y, c.Pos.Z + shift.Z, piece.Size == Size.Chip ? Math.Max(c.Core, heat > 0.3f ? 1f : 0f) : c.Core),
                new XnaVector3(c.Normal.X, c.Normal.Y, pose.Foot.Y));
        }
    }

    /// <summary>
    /// 납작한 덩어리를 여러 평면으로 깎아 모난 돌을 만든다. 넓은 한쪽 면은 운석 안쪽이 드러난 자리라 달아올라 있고, 나머지는 식은 껍질이다.
    /// </summary>
    private static Shape Cut(uint seed, int sides)
    {
        float R(uint i, uint salt) => StableHash.ToUnit(StableHash.Of(seed, i, salt, 509u));
        var half = new Vector3(0.92f + 0.20f * R(0, 1), 0.72f + 0.22f * R(0, 2), 0.54f + 0.20f * R(0, 3));
        // 평면 방향은 고르게 흩되 각도와 깊이를 흔든다. 축에 맞춘 평면은 돌을 상자처럼 보이게 한다.
        var planes = new List<CutRock.Plane>();
        for (uint i = 0; i < sides; i++)
        {
            var z = 1f - 2f * (i + 0.5f) / sides;
            var flat = MathF.Sqrt(1f - z * z);
            var a = i * 2.39996f + R(1, 8) * MathF.Tau;
            var n = new Vector3(flat * MathF.Cos(a), flat * MathF.Sin(a), z);
            n = Vector3.Normalize(n + new Vector3(R(i, 4) - 0.5f, R(i, 5) - 0.5f, R(i, 6) - 0.5f) * 0.85f);
            planes.Add(new(n, (n * half).Length() * (0.64f + 0.36f * R(i, 7)), Math.Clamp((n.Z - 0.42f) * 2.6f, 0f, 1f)));
        }
        var corners = new List<CutRock.Corner>();
        var faces = new List<Vector3>();
        CutRock.Carve(planes, corners, faces);
        return new Shape([.. corners], [.. faces]);
    }

    public void Dispose() => _fx.Dispose();
}
