using Microsoft.Xna.Framework.Graphics;
using Matrix = Microsoft.Xna.Framework.Matrix;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;
using XnaVector4 = Microsoft.Xna.Framework.Vector4;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 방 메시에 함께 구워진 관 뚜껑을 떼어 낸 것(2026-12-26 깨어나는 컷신). 평소에는 관 옆에 누워 있고, 컷신이 <see cref="Pose"/> 로 닫힌 자리부터 움직인다.
/// 모형 좌표는 x = 폭, y = 머리 쪽, z = 손톱자국이 있는 안쪽 면이 보는 쪽이다.
/// </summary>
internal sealed class LooseLid
{
    private static readonly XnaVector3 Low = new(-0.46f, -1.085f, -0.024f), High = new(0.42f, 1.045f, 0.112f);

    internal sealed record Piece(VertexBuffer Vertices, IndexBuffer Indices, int Triangles, RoomVertex[] Model, RoomVertex[] Placed, int[] Order);

    private readonly List<Piece> _pieces = [];
    private readonly Matrix _baked;
    private Matrix _pose;

    internal LooseLid(RoomSky.LidMark mark)
    {
        _baked = Lie(mark.At, mark.Head);
        _pose = Rest = Lie(mark.At, mark.Rest);
    }

    /// <summary>안쪽이 위로 오게 누운 자리.</summary>
    internal Matrix Rest { get; }

    private static Matrix Lie(XnaVector3 at, Vector2 head)
    {
        // Ty 는 메시의 -Y 다
        var y = XnaVector3.Normalize(new XnaVector3(head.X, -head.Y, 0f));
        return new Matrix(y.Y, -y.X, 0f, 0f, y.X, y.Y, 0f, 0f, 0f, 0f, 1f, 0f, at.X, -at.Y, at.Z, 1f);
    }

    /// <summary>뚜껑의 재질이면 상자 안의 조각을 떼어 가고 <paramref name="idx"/> 에는 나머지만 남긴다.</summary>
    internal Piece? Take(GraphicsDevice device, string material, RoomVertex[] verts, ref int[] idx)
    {
        if (material is not ("wild_wood" or "wild_iron" or "wild_scratch")) return null;
        var home = Matrix.Invert(_baked);
        bool Inside(int v)
        {
            var p = XnaVector3.Transform(verts[v].Pos, home);
            return p.X > Low.X && p.Y > Low.Y && p.Z > Low.Z && p.X < High.X && p.Y < High.Y && p.Z < High.Z;
        }
        var kept = new List<int>(idx.Length);
        var order = new List<int>();
        var model = new List<RoomVertex>();
        var moved = new Dictionary<int, int>();
        for (var t = 0; t + 2 < idx.Length; t += 3)
        {
            if (!(Inside(idx[t]) && Inside(idx[t + 1]) && Inside(idx[t + 2])))
            {
                kept.Add(idx[t]);
                kept.Add(idx[t + 1]);
                kept.Add(idx[t + 2]);
                continue;
            }
            for (var k = 0; k < 3; k++)
            {
                var v = idx[t + k];
                if (!moved.TryGetValue(v, out var at))
                {
                    moved[v] = at = model.Count;
                    model.Add(Move(verts[v], home));
                }
                order.Add(at);
            }
        }
        if (order.Count == 0) return null;
        idx = [.. kept];
        var piece = new Piece(new VertexBuffer(device, RoomVertex.Declaration, model.Count, BufferUsage.WriteOnly),
            new IndexBuffer(device, IndexElementSize.ThirtyTwoBits, order.Count, BufferUsage.WriteOnly), order.Count / 3, [.. model], new RoomVertex[model.Count], [.. order]);
        piece.Indices.SetData(piece.Order);
        Place(piece);
        _pieces.Add(piece);
        return piece;
    }

    internal Matrix Pose
    {
        set
        {
            if (_pose == value) return;
            _pose = value;
            foreach (var piece in _pieces) Place(piece);
        }
    }

    private void Place(Piece piece)
    {
        for (var i = 0; i < piece.Model.Length; i++) piece.Placed[i] = Move(piece.Model[i], _pose);
        piece.Vertices.SetData(piece.Placed);
    }

    private static RoomVertex Move(RoomVertex v, Matrix by)
    {
        var along = XnaVector3.TransformNormal(new XnaVector3(v.Tangent.X, v.Tangent.Y, v.Tangent.Z), by);
        return new RoomVertex(XnaVector3.Transform(v.Pos, by), XnaVector3.TransformNormal(v.Normal, by), new XnaVector4(along, v.Tangent.W), v.Uv);
    }
}
