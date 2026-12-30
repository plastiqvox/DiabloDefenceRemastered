using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Rectangle = Microsoft.Xna.Framework.Rectangle;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;
using XnaVector4 = Microsoft.Xna.Framework.Vector4;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 방 메시에 함께 구워진 성문의 두 문짝을 떼어 안쪽으로 연다. 닫힌 모습은 구운 그대로다.
/// 문 좌표는 문틈이 원점이고 x = 바깥에서 볼 때 오른쪽, y = 문이 열리는 쪽, z = 위다(단위 = 하위 칸).
/// </summary>
internal sealed class SwingGate
{
    /// <summary>다 열리기까지의 시간(초)과 그때의 각(라디안). 옆벽에 파묻히지 않을 만큼만 돈다.</summary>
    internal const float OpenTime = 2.6f, Wide = 1.46f;

    internal sealed record Piece(VertexBuffer Vertices, IndexBuffer Indices, int Triangles, RoomVertex[] Model, RoomVertex[] Placed, sbyte[] Side, int[] Order);

    private readonly List<Piece> _pieces = [];
    private readonly RoomSky.DoorMark _mark;
    private readonly Vector2 _into, _right;
    private Texture2D? _heights;
    private Rectangle _patch;
    private Color[] _shut = [], _open = [];
    private bool _passes;
    private float _turn;

    internal SwingGate(RoomSky.DoorMark mark)
    {
        _mark = mark;
        _into = Vector2.Normalize(mark.Into);
        _right = new Vector2(-_into.Y, _into.X);
    }

    private float Half => _mark.Width * .5f;

    /// <summary>칸 좌표를 문 좌표로.</summary>
    private Vector2 Of(Vector2 tile) => new(Vector2.Dot(tile - _mark.At, _right), Vector2.Dot(tile - _mark.At, _into));

    private XnaVector3 Of(XnaVector3 mesh)
    {
        var p = Of(new Vector2(mesh.X, -mesh.Y));
        return new XnaVector3(p.X, p.Y, mesh.Z);
    }

    /// <summary>문짝의 재질이면 문 자리의 조각을 떼어 가고 <paramref name="idx"/> 에는 나머지만 남긴다.</summary>
    internal Piece? Take(GraphicsDevice device, string material, RoomVertex[] verts, ref int[] idx)
    {
        if (material is not ("wild_door" or "wild_gate_strap" or "wild_gate_brass" or "wild_gate_lock" or "wild_gate_scratch" or "wild_void")) return null;
        var spots = Array.ConvertAll(verts, v => Of(v.Pos));
        bool Inside(int v) => MathF.Abs(spots[v].X) < Half + .15f && MathF.Abs(spots[v].Y) < .6f;
        var kept = new List<int>(idx.Length);
        var (order, model, side) = (new List<int>(), new List<RoomVertex>(), new List<sbyte>());
        var moved = new Dictionary<(int, sbyte), int>();
        int Add(RoomVertex v, sbyte leaf)
        {
            // 닫힌 문을 기준으로 판재의 중앙 틈과 문설주 옆을 눌러 둔다. 문이 돌아도 그늘이 따라간다.
            if (material == "wild_door")
            {
                float x = MathF.Abs(Of(v.Pos).X);
                var tangent = v.Tangent;
                tangent.W *= 0.36f + 0.64f * Math.Clamp(MathF.Min(x, Half - x) / 0.14f, 0f, 1f);
                v = new RoomVertex(v.Pos, v.Normal, tangent, v.Uv);
            }
            model.Add(v);
            side.Add(leaf);
            return model.Count - 1;
        }
        int Move(int v, sbyte leaf) => moved.TryGetValue((v, leaf), out var at) ? at : moved[(v, leaf)] = Add(verts[v], leaf);
        for (var t = 0; t + 2 < idx.Length; t += 3)
        {
            var (a, b, c) = (idx[t], idx[t + 1], idx[t + 2]);
            if (!(Inside(a) && Inside(b) && Inside(c)))
            {
                kept.AddRange([a, b, c]);
                continue;
            }
            // 문 뒤를 막은 검은 판은 문이 열리면 걷는다
            if (material == "wild_void" && spots[a].Y + spots[b].Y + spots[c].Y > .15f)
            {
                order.AddRange([Move(a, 0), Move(b, 0), Move(c, 0)]);
                continue;
            }
            float low = MathF.Min(spots[a].X, MathF.Min(spots[b].X, spots[c].X)), high = MathF.Max(spots[a].X, MathF.Max(spots[b].X, spots[c].X));
            if (low > -.004f || high < .004f)
            {
                var leaf = (sbyte)(low + high > 0f ? 1 : -1);
                order.AddRange([Move(a, leaf), Move(b, leaf), Move(c, leaf)]);
                continue;
            }
            // 가운데 자물쇠처럼 문틈에 걸친 조각은 문틈에서 잘라 양쪽에 나눈다
            foreach (var leaf in (ReadOnlySpan<sbyte>)[-1, 1])
            {
                var fan = new List<RoomVertex>(4);
                for (var k = 0; k < 3; k++)
                {
                    var (p, q) = (idx[t + k], idx[t + (k + 1) % 3]);
                    float x = spots[p].X * leaf, next = spots[q].X * leaf;
                    if (x >= 0f) fan.Add(verts[p]);
                    if (x >= 0f != next >= 0f) fan.Add(Between(verts[p], verts[q], x / (x - next)));
                }
                var first = model.Count;
                foreach (var v in fan) Add(v, leaf);
                for (var k = 2; k < fan.Count; k++) order.AddRange([first, first + k - 1, first + k]);
            }
        }
        if (order.Count == 0) return null;
        idx = [.. kept];
        var piece = new Piece(new VertexBuffer(device, RoomVertex.Declaration, model.Count, BufferUsage.WriteOnly),
            new IndexBuffer(device, IndexElementSize.ThirtyTwoBits, order.Count, BufferUsage.WriteOnly), order.Count / 3, [.. model], [.. model], [.. side], [.. order]);
        piece.Indices.SetData(piece.Order);
        piece.Vertices.SetData(piece.Placed);
        _pieces.Add(piece);
        return piece;
    }

    /// <summary>
    /// 문 너머를 꾸민다. 문 뒤의 땅은 성벽에 가려 열린 문으로만 보인다. 그 자리의 숲 바닥을 걷고 문 앞의 포석을 두 벌 옮겨 깔아,
    /// 어둠 속으로 이어지는 돌길로 만든다.
    /// </summary>
    internal void Beyond(string material, ref RoomVertex[] verts, ref int[] idx)
    {
        var bare = material is "wild_ground" or "wild_leaf" or "wild_fern";
        var laid = material is "wild_pave" or "wild_leaf";
        if (!bare && !laid) return;
        var spots = Array.ConvertAll(verts, v => Of(v.Pos));
        bool Within(int v, float near, float far) => MathF.Abs(spots[v].X) < Half + .3f && spots[v].Y > near && spots[v].Y < far;
        var order = new List<int>(idx.Length);
        for (var t = 0; t + 2 < idx.Length; t += 3)
            if (!bare || !(Within(idx[t], .05f, Depth) && Within(idx[t + 1], .05f, Depth) && Within(idx[t + 2], .05f, Depth)))
                order.AddRange([idx[t], idx[t + 1], idx[t + 2]]);
        if (laid)
        {
            var all = new List<RoomVertex>(verts);
            for (var row = 0; row < 2; row++)
            {
                // 둘째 벌은 좌우를 뒤집어 같은 돌이 나란히 보이지 않게 한다
                var flip = row == 1;
                var moved = new Dictionary<int, int>();
                int Copy(int v)
                {
                    if (moved.TryGetValue(v, out var at)) return at;
                    var (p, w) = (spots[v], all[v]);
                    var spot = _mark.At + _right * (flip ? -p.X : p.X) + _into * (p.Y + Run * (row + 1) + Near);
                    XnaVector3 Way(XnaVector3 d)
                    {
                        d = Turned(d);
                        return Out(new XnaVector3(flip ? -d.X : d.X, d.Y, d.Z));
                    }
                    all.Add(new RoomVertex(new XnaVector3(spot.X, -spot.Y, w.Pos.Z - .012f * row), Way(w.Normal),
                        new XnaVector4(Way(new XnaVector3(w.Tangent.X, w.Tangent.Y, w.Tangent.Z)), flip ? -w.Tangent.W : w.Tangent.W), w.Uv));
                    return moved[v] = all.Count - 1;
                }
                for (var t = 0; t + 2 < idx.Length; t += 3)
                {
                    var (a, b, c) = (idx[t], idx[t + 1], idx[t + 2]);
                    if (!(Within(a, -Run - 1.7f, -1.7f) && Within(b, -Run - 1.7f, -1.7f) && Within(c, -Run - 1.7f, -1.7f))) continue;
                    order.AddRange(flip ? [Copy(a), Copy(c), Copy(b)] : [Copy(a), Copy(b), Copy(c)]);
                }
            }
            verts = [.. all];
        }
        idx = [.. order];
    }

    /// <summary>문 너머로 보이는 깊이, 옮겨 까는 포석 한 벌의 길이와 첫 벌이 시작하는 자리.</summary>
    private const float Depth = 7.4f, Run = 3.4f, Near = 1.95f;

    private static RoomVertex Between(RoomVertex a, RoomVertex b, float t) => new(XnaVector3.Lerp(a.Pos, b.Pos, t),
        XnaVector3.Normalize(XnaVector3.Lerp(a.Normal, b.Normal, t)), XnaVector4.Lerp(a.Tangent, b.Tangent, t), XnaVector2.Lerp(a.Uv, b.Uv, t));

    /// <summary>높이 지도에서 문 자리를 기억한다. 문이 열리면 빛이 문간을 지나간다.</summary>
    internal void Shade(Texture2D heights)
    {
        _heights = heights;
        int Texel(float v) => Math.Clamp((int)MathF.Floor((v + .5f) * RoomHeightMap.Res), 0, heights.Width - 1);
        var reach = Half + 1f;
        var (x0, y0, x1, y1) = (Texel(_mark.At.X - reach), Texel(_mark.At.Y - reach), Texel(_mark.At.X + reach), Texel(_mark.At.Y + reach));
        _patch = new Rectangle(x0, y0, x1 - x0 + 1, y1 - y0 + 1);
        _shut = new Color[_patch.Width * _patch.Height];
        heights.GetData(0, _patch, _shut, 0, _shut.Length);
        _open = [.. _shut];
        for (var i = 0; i < _open.Length; i++)
        {
            var at = Of(new Vector2(_patch.X + i % _patch.Width + .5f, _patch.Y + i / _patch.Width + .5f) / RoomHeightMap.Res - new Vector2(.5f));
            if (MathF.Abs(at.X) < Half - .1f && at.Y is > -.7f and < 1.3f) _open[i] = new Color(0, 0, 0, 255);
        }
    }

    /// <summary>컷신에서 밀어 둔 각을 이 문이 열린 만큼(0~1)으로 바꾼다.</summary>
    internal static float Pushed(float radians) => Math.Clamp(radians / Wide, 0f, 1f);

    /// <summary>열리기 시작한 지 <paramref name="age"/> 초의 각. <paramref name="ajar"/> = 이미 이만큼(0~1) 밀려 있었다.</summary>
    internal static float Opening(float age, float ajar) => Wide * (ajar + (1f - ajar) * AwakeningFilm.Ease(0f, OpenTime, age));

    /// <summary>문이 열린 만큼(0~1).</summary>
    internal float Ajar => _turn / Wide;

    /// <summary>문짝이 돌아간 각(라디안). 0 = 닫힘.</summary>
    internal float Turn
    {
        set
        {
            if (_turn == value) return;
            _turn = value;
            foreach (var piece in _pieces) Place(piece);
            var passes = value > .5f;
            if (passes == _passes || _heights is not { IsDisposed: false } map) return;
            _passes = passes;
            map.SetData(0, _patch, passes ? _open : _shut, 0, _shut.Length);
        }
    }

    private void Place(Piece piece)
    {
        var (sin, cos) = MathF.SinCos(_turn);
        for (var i = 0; i < piece.Model.Length; i++)
        {
            var (v, leaf) = (piece.Model[i], piece.Side[i]);
            if (_turn == 0f)
            {
                piece.Placed[i] = v;
                continue;
            }
            if (leaf == 0)
            {
                piece.Placed[i] = default;
                continue;
            }
            // 바깥 모서리의 경첩을 축으로 가운데가 안쪽으로 돈다
            XnaVector3 Spin(XnaVector3 d)
            {
                var (x, y) = (-d.X * leaf, d.Y);
                return new XnaVector3(-leaf * (x * cos - y * sin), x * sin + y * cos, d.Z);
            }
            var hinge = new XnaVector3(leaf * Half, 0f, 0f);
            var p = Spin(Of(v.Pos) - hinge) + hinge;
            var along = Out(Spin(Turned(new XnaVector3(v.Tangent.X, v.Tangent.Y, v.Tangent.Z))));
            var spot = _mark.At + _right * p.X + _into * p.Y;
            piece.Placed[i] = new RoomVertex(new XnaVector3(spot.X, -spot.Y, p.Z), Out(Spin(Turned(v.Normal))), new XnaVector4(along, v.Tangent.W), v.Uv);
        }
        piece.Vertices.SetData(piece.Placed);
    }

    // 방향만 메시 좌표와 문 좌표 사이에서 옮긴다
    private XnaVector3 Turned(XnaVector3 d) => new(d.X * _right.X - d.Y * _right.Y, d.X * _into.X - d.Y * _into.Y, d.Z);
    private XnaVector3 Out(XnaVector3 d)
    {
        var tile = _right * d.X + _into * d.Y;
        return new XnaVector3(tile.X, -tile.Y, d.Z);
    }

    /// <summary>문턱의 단을 딛고 선 높이(하위 칸). 단이 없는 자리는 0.</summary>
    internal float Lift(float tx, float ty)
    {
        var at = Of(new Vector2(tx, ty));
        if (MathF.Abs(at.X) > Half + .8f || at.Y > 4f) return 0f;
        var z = 0f;
        foreach (var (edge, top) in _mark.Steps) z += (top - z) * AwakeningFilm.Ease(edge - .10f, edge + .10f, at.Y);
        return z;
    }
}
