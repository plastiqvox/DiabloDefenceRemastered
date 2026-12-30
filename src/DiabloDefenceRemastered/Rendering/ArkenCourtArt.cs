using System.Runtime.InteropServices;
using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Contracts;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Rectangle = Microsoft.Xna.Framework.Rectangle;
using XnaVector4 = Microsoft.Xna.Framework.Vector4;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 왕이 불러낸 문과 유령 호위대(<see cref="ArkenCourt"/>). 문짝은 room/gate.py 가 낸 모형을 몸과 같은 셰이더로 그리고, 세로로 잘라 조각마다 제 발 자리로 깊이를 잰다.
/// 유령은 방패 해골의 그림을 푸른 빛으로 겹쳐 그린다(WorldRenderer). 규칙이 거둔 것도 가라앉거나 흩어질 때까지 들고 있는다.
/// </summary>
internal sealed class ArkenCourtArt : IDisposable
{
    // 문짝 하나의 칸과 그 안의 경첩 자리, 칸을 모아 그리는 판(월드 px)
    private const int CellWide = 304, CellHigh = 290, FootX = 152, FootY = 208, Columns = 3, Rows = 2, Strips = 7;
    /// <summary>문짝의 높이와 땅 위로 솟는 만큼(모형 단위), 두 짝이 겹치지 않게 비켜 선 폭(땅 기준 px), 가라앉는 시간(초).</summary>
    private const float Tall = 15.2f, Shown = 11.2f, Aside = 8.6f;

    private readonly Effect _fx;
    private readonly EffectParameter _bones, _frame, _unit, _look;
    private readonly ArkenRig.Batch[] _leaves;
    private readonly XnaVector4[] _rows = new XnaVector4[240];
    private readonly List<ArkenCourt.Door> _doors = [];
    private readonly HashSet<ArkenCourt.Door> _slammed = [];
    private readonly List<GateKnightArt.Piece> _pieces = [];
    private readonly Dictionary<(ArkenCourt.Door Door, int Leaf), float> _thin = [];
    private RenderTarget2D? _color;
    private int _scale;
    private float _last;

    public readonly List<ArkenCourt.Escort> Escorts = [];
    public IReadOnlyList<GateKnightArt.Piece> Pieces => _pieces;
    /// <summary>달아오른 왕관이 둘레에 던지는 금빛(자리, 세기).</summary>
    public readonly List<(Vector2 At, float Much)> Gleams = [];

    public ArkenCourtArt(GraphicsDevice device, Effect fx, string path)
    {
        _fx = fx;
        (_bones, _frame, _unit, _look) = (fx.Parameters["Bones"], fx.Parameters["Frame"], fx.Parameters["Unit"], fx.Parameters["Look"]);
        using var file = ArkenRig.Open(path);
        if (!Bytes(4).AsSpan().SequenceEqual("ARD1"u8)) throw new InvalidDataException("문 파일이 아니다");
        _leaves = new ArkenRig.Batch[Int()];
        for (var k = 0; k < _leaves.Length; k++)
        {
            int points = Int(), corners = Int();
            var vb = new VertexBuffer(device, ArkenRig.Layout, points, BufferUsage.WriteOnly);
            vb.SetData(ArkenRig.Soak(Bytes(points * 56), null));
            var ib = new IndexBuffer(device, IndexElementSize.ThirtyTwoBits, corners, BufferUsage.WriteOnly);
            ib.SetData(Bytes(corners * 4));
            _leaves[k] = new(vb, ib, corners / 3, 1);
        }

        byte[] Bytes(int many) { var b = new byte[many]; file.ReadExactly(b); return b; }
        int Int() => BitConverter.ToInt32(Bytes(4));
    }

    /// <summary>왕이 새로 불러낸 것을 받아 든다.</summary>
    public void Follow(Enemy king)
    {
        if (ArkenKing.Court(king) is not { } court) return;
        foreach (var door in court.Doors) if (!_doors.Contains(door)) _doors.Add(door);
        foreach (var line in court.Escorts) if (!Escorts.Contains(line)) Escorts.Add(line);
    }

    // 땅 위로 솟은 높이(모형 단위). 튀어 오르듯 조금 넘쳤다가 앉고, 제 무게로 가라앉는다.
    private static float Lift(ArkenCourt.Door door, float tick)
    {
        float up = Math.Clamp(((tick - door.Tick) * World.Dt - door.Late) / ArkenBody.DoorRise, 0f, 1f), down = Math.Clamp((tick - door.Down) * World.Dt / door.Fall, 0f, 1f), back = up - 1f;
        return Shown * (1f + 2.2f * back * back * back + 1.2f * back * back) * (1f - down * down);
    }

    // 경첩은 규칙의 자리에서 옆으로 조금 비켜, 닫힌 두 짝이 나란히 맞닿는다
    private static (Vector2 Root, Vector2 Tip) Leaf(ArkenCourt.Door door, int side, float turn)
    {
        var off = new Vector2(-door.Axis.Y, door.Axis.X / FacingMath.IsoYScale) * (side * Aside);
        return (door.Hinge + off, ArkenBody.DoorTip(door.Hinge, door.Axis, side, turn) + off);
    }

    // 뒤에서 솟는 촉수를 이 문짝이 가리는가
    private static bool Hides(Vector2 root, Vector2 tip, List<Vector2> rising)
    {
        const float pad = 22f, high = Shown * ArkenBody.Unit * .866f;
        foreach (var at in rising)
        {
            if (at.X < MathF.Min(root.X, tip.X) - pad || at.X > MathF.Max(root.X, tip.X) + pad) continue;
            float far = MathF.Abs(tip.X - root.X) < 1f ? .5f : Math.Clamp((at.X - root.X) / (tip.X - root.X), 0f, 1f), before = float.Lerp(root.Y, tip.Y, far) - at.Y;
            if (before > 2f && before < high) return true;
        }
        return false;
    }

    /// <param name="rising">솟는 촉수의 자리(<see cref="ArkenSprouts.Rising"/>).</param>
    public void Prepare(GraphicsDevice device, World world, int scale, float interpolation, List<Vector2> rising)
    {
        float tick = world.Tick - 1 + interpolation, passed = Math.Clamp((tick - _last) * World.Dt, 0f, .1f);
        _last = tick;
        _doors.RemoveAll(d => tick < d.Tick - 200 || (tick - d.Down) * World.Dt > d.Fall);
        _slammed.RemoveWhere(d => !_doors.Contains(d));
        foreach (var key in _thin.Keys) if (!_doors.Contains(key.Door)) _thin.Remove(key);
        Escorts.RemoveAll(l => tick < l.Tick - 200 || l.Gone != 0 && (l.Front(tick) < l.End ? (tick - l.Gone) * World.Dt > .4f : l.Front(tick) - ArkenBody.Ranks * ArkenBody.RankGap > l.End + 60f));
        _pieces.Clear();
        Gleams.Clear();
        if (_doors.Count == 0) return;
        if (_color is null || _scale != scale)
        {
            _color?.Dispose();
            _color = new RenderTarget2D(device, CellWide * Columns * scale, CellHigh * Rows * scale, false, SurfaceFormat.Color, DepthFormat.Depth24, 4, RenderTargetUsage.DiscardContents);
            _scale = scale;
        }
        device.SetRenderTarget(_color);
        device.Clear(Color.Transparent);
        device.BlendState = BlendState.Opaque;
        device.DepthStencilState = DepthStencilState.Default;
        device.RasterizerState = RasterizerState.CullNone;
        var cell = 0;
        foreach (var door in _doors)
        {
            float age = (tick - door.Tick) * World.Dt, turn = ArkenBody.DoorTurn(age), lift = Lift(door, tick);
            if (!_slammed.Contains(door) && door.Shut)
            {
                // 맞닿은 줄을 따라 양옆으로 먼지가 밀려 나간다
                _slammed.Add(door);
                for (var j = 1; j <= 6; j++) ArkenKingArt.Dust(world, Vector2.Lerp(door.Hinge, ArkenBody.DoorTip(door.Hinge, door.Axis, 1, 0f), j / 6f) + new Vector2(j % 2 == 0 ? 9f : -9f, 0f), .7f);
                if (world.Defs.Effects.TryGet("fx_morden_slam", out var dust))
                    world.Presentation.Effect(new FxEvent(world.Tick, dust with { Id = GraveArt.Wave, Light = null, Shake = null, Alpha = 1f }, ArkenBody.DoorTip(door.Hinge, door.Axis, 1, 0f), 1f, Rgb.White, 84f));
            }
            // 솟을 때 어렴풋이, 닫히기 직전부터 닫힌 순간까지 왕관이 달아오른다
            float glow = MathF.Max(.25f * Math.Clamp(age / .3f, 0f, 1f), Math.Clamp((age - ArkenBody.DoorShut + .42f) / .24f, 0f, 1f)) * (1f - Math.Clamp((age - ArkenBody.DoorShut - .12f) / .4f, 0f, 1f));
            for (var k = 0; k < _leaves.Length && cell < Columns * Rows; k++, cell++)
            {
                var (root, tip) = Leaf(door, k == 0 ? 1 : -1, turn);
                float yaw = GateKnightBody.Yaw(tip - root);
                var (s, c) = MathF.SinCos(yaw);
                int x = cell % Columns * CellWide, y = cell / Columns * CellHigh;
                device.Viewport = new Viewport(x * scale, y * scale, CellWide * scale, CellHigh * scale);
                _frame.SetValue(new XnaVector4(FootX, FootY, CellWide, CellHigh));
                _unit.SetValue(new XnaVector4(ArkenBody.Unit, c, s, 0f));
                // 가리는 동안만 아랫부분을 흐린다. 왕관 장식과 솟은 높이는 그대로 보여 문이 있다는 것은 읽힌다
                float want = Hides(root, tip, rising) ? 1f : 0f, thin = _thin.GetValueOrDefault((door, k));
                _thin[(door, k)] = thin += Math.Clamp(want - thin, -passed / .25f, passed / .12f);
                _look.SetValue(new XnaVector4(yaw / (MathF.PI / 4f), glow, 0f, thin));
                (_rows[0], _rows[1], _rows[2], _rows[3]) = (new(1f, 0f, 0f, 0f), new(0f, 1f, 0f, 0f), new(0f, 0f, 1f, lift - Tall), new(0f, 1f, 0f, 0f));
                _bones.SetValue(_rows);
                _fx.CurrentTechnique.Passes[0].Apply();
                device.SetVertexBuffer(_leaves[k].Points);
                device.Indices = _leaves[k].Corners;
                device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, _leaves[k].Faces);
                Slice(root, tip - root, x, y, scale);
                if (glow > .02f) Gleams.Add((Vector2.Lerp(root, tip, .85f), glow * Math.Clamp(lift / Shown, 0f, 1f)));
            }
        }
        device.SetVertexBuffer(null);
        device.SetRenderTarget(null);
    }

    // 비스듬히 선 문짝은 발 자리가 앞뒤로 길다. 세로로 잘라, 주인공과 조각마다 앞뒤를 가린다.
    private void Slice(Vector2 root, Vector2 go, int x, int y, int scale)
    {
        const float pad = 13f;
        float left = MathF.Min(0f, go.X) - pad, right = MathF.Max(0f, go.X) + pad;
        int many = Math.Clamp((int)(MathF.Abs(go.X) / 14f), 1, Strips), from = (int)MathF.Floor(left);
        for (var i = 0; i < many; i++)
        {
            int to = i == many - 1 ? (int)MathF.Ceiling(right) : (int)MathF.Round(left + (right - left) * (i + 1) / many);
            float mid = (from + to) * .5f, far = MathF.Abs(go.X) < 1f ? .5f : Math.Clamp(mid / go.X, 0f, 1f);
            var foot = new Vector2(MathF.Round(go.X * far), MathF.Round(go.Y * far));
            _pieces.Add(new(_color!, null!, new Rectangle((x + FootX + from) * scale, y * scale, (to - from) * scale, CellHigh * scale),
                new RectF(from - foot.X, -FootY - foot.Y, to - foot.X, CellHigh - FootY - foot.Y), root + foot, i == many / 2));
            from = to;
        }
    }

    /// <summary>문짝 밑의 갈라진 땅과 그늘, 곧 닫힐 안쪽으로 모이는 어둠. 이어진 테두리 선은 긋지 않는다.</summary>
    public void Shade(SpriteBatch batch, Primitives prim, World world, float interpolation)
    {
        float tick = world.Tick - 1 + interpolation;
        foreach (var door in _doors)
        {
            float age = (tick - door.Tick) * World.Dt, turn = ArkenBody.DoorTurn(age), up = Math.Clamp(Lift(door, tick) / Shown, 0f, 1f), shut = Math.Clamp(age / ArkenBody.DoorShut, 0f, 1f);
            uint seed = StableHash.Of((uint)door.Tick, 0xD00Au);
            // 안쪽의 그늘: 가운데 줄에서 진하고 문짝 쪽으로 옅다. 닫힐 때가 가까울수록 짙어진다
            float dark = up * (.35f + .65f * shut * shut) * (1f - Math.Clamp((age - ArkenBody.DoorShut) / .12f, 0f, 1f));
            for (uint j = 0; j < 26 && dark > 0f; j++)
            {
                float far = MathF.Sqrt((j + .7f) / 26f), lean = (StableHash.ToUnit(StableHash.Of(seed, j)) * 2f - 1f) * turn * .82f, wide = (26f + 58f * far) * (.8f + .4f * StableHash.ToUnit(StableHash.Of(seed, j, 2u)));
                var at = Vector2.Lerp(door.Hinge, ArkenBody.DoorTip(door.Hinge, door.Axis, 1, lean), far);
                BatchX.Centered(batch, prim.Light, at, new Vector2(wide, wide * .5f), Color.Black * (.30f * dark));
            }
            for (var side = -1; side <= 1; side += 2)
            {
                var (root, tip) = Leaf(door, side, turn);
                float crack = Math.Clamp(age / .12f, 0f, 1f) * MathF.Max(up, .15f);
                for (uint j = 0; j <= 9; j++)
                {
                    var at = Vector2.Lerp(root, tip, j / 9f);
                    BatchX.Centered(batch, prim.Light, at + new Vector2(0f, 3f), new Vector2(50f, 25f), Color.Black * (.55f * crack));
                    BatchX.Centered(batch, prim.Light, at, new Vector2(26f, 13f), Color.Black * (.75f * crack));
                }
                // 솟을 때 밀려난 돌은 처음 솟은 자리에 남는다
                var (_, open) = Leaf(door, side, ArkenBody.DoorWide);
                for (uint j = 0; j < 15; j++)
                {
                    uint key = StableHash.Of(seed, 60u + j, (uint)(side + 1));
                    float k = StableHash.ToUnit(key), q = Math.Clamp((age - .02f * (j % 5u)) / .26f, 0f, 1f), hop = 15f * q * (1f - q) * (1f + k), big = 3.6f + 4.6f * StableHash.ToUnit(StableHash.Of(key, 2u));
                    var at = Vector2.Lerp(root, open, (j + k) / 15f) + new Vector2(0f, (j % 2u == 0 ? 1f : -1f) * (5f + 9f * StableHash.ToUnit(StableHash.Of(key, 3u))) * q) + new Vector2((k - .5f) * 14f * q, 0f);
                    float seen = q * Math.Clamp(1.4f - (tick - door.Down) * World.Dt / door.Fall, 0f, 1f);
                    BatchX.Centered(batch, prim.Light, at + new Vector2(0f, 1.5f), new Vector2(big * 2.6f, big * 1.3f), Color.Black * (.6f * seen));
                    BatchX.Centered(batch, prim.Diamond, at - new Vector2(0f, big * .28f + hop), new Vector2(big * 1.25f, big * .8f), Color.Lerp(new Color(58, 48, 42), new Color(112, 94, 78), k) * seen);
                }
            }
        }
        // 유령이 밟고 선 자리의 푸른 서리
        foreach (var line in Escorts)
            Ghosts(line, tick, (at, much, _, _) => BatchX.Centered(batch, prim.Light, at, new Vector2(54f, 27f), new Color(40, 84, 118, 0) * (.55f * much)));
    }

    /// <summary>한 줄의 유령마다 (발 자리, 보이는 만큼, 서 있는 줄의 깊이, 씨앗)을 부른다. 땅에서 일어서고, 왕 앞에서 흩어진다.</summary>
    public static void Ghosts(ArkenCourt.Escort line, float tick, Action<Vector2, float, int, uint> draw)
    {
        float front = line.Front(tick), age = (tick - line.Tick) * World.Dt, lost = line.Gone != 0 && front < line.End ? 1f - Math.Clamp((tick - line.Gone) * World.Dt / .4f, 0f, 1f) : 1f;
        for (var rank = ArkenBody.Ranks - 1; rank >= 0; rank--)
            for (var lane = 0; lane < ArkenBody.Lanes; lane++)
            {
                if (!line.Full(lane)) continue;
                uint seed = StableHash.Of((uint)line.Tick, (uint)(rank * 16 + lane));
                float late = .05f * rank + .10f * StableHash.ToUnit(seed), along = front - rank * ArkenBody.RankGap + 7f * (StableHash.ToUnit(StableHash.Of(seed, 2u)) - .5f);
                float much = Math.Clamp((age - late) / .3f, 0f, 1f) * lost * (1f - Math.Clamp((along - line.End) / 55f, 0f, 1f)) * (1f - .22f * rank);
                if (much > .01f) draw(line.Spot(along, ArkenKing.Aside(lane) + 6f * (StableHash.ToUnit(StableHash.Of(seed, 3u)) - .5f)), much, rank, seed);
            }
    }

    public void Dispose()
    {
        foreach (var leaf in _leaves) { leaf.Points.Dispose(); leaf.Corners.Dispose(); }
        _color?.Dispose();
    }
}
