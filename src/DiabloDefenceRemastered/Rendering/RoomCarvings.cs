using System.Runtime.InteropServices;
using Matrix = Microsoft.Xna.Framework.Matrix;
using V3 = Microsoft.Xna.Framework.Vector3;
using V4 = Microsoft.Xna.Framework.Vector4;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>방에서 처음 사용한 조각 원형만 보관한다. 변환한 정점과 GPU 버퍼는 현재 방의 수명을 따른다.</summary>
internal sealed class RoomCarvings
{
    private sealed record Surface(string Material, RoomVertex[] Vertices, int[] Indices);
    private readonly Dictionary<string, Surface[]> _models = new(StringComparer.Ordinal);
    private readonly record struct Instance(Surface Source, Matrix Model, Matrix Normal);
    private readonly List<Instance> _placements = [];

    public int Count => _models.Count;
    public void Clear()
    {
        _models.Clear();
        _placements.Clear();
    }

    private static Surface[] ReadModel(string path)
    {
        using var reader = new BinaryReader(File.OpenRead(path));
        if (reader.ReadUInt32() != 0x31595243) throw new InvalidDataException(path); // CRY1
        var count = reader.ReadInt32();
        if (count is < 1 or > 3) throw new InvalidDataException(path);
        var surfaces = new Surface[count];
        for (var i = 0; i < count; i++)
        {
            var name = reader.ReadInt32() switch
            {
                0 => "wall", 1 => "gilt", 2 => "iron", 3 => "floor",
                _ => throw new InvalidDataException(path)
            };
            var nv = reader.ReadInt32();
            var ni = reader.ReadInt32();
            if (nv is < 3 or > 500000 || ni is < 3 or > 1500000 || ni % 3 != 0) throw new InvalidDataException(path);
            var verts = new RoomVertex[nv];
            var idx = new int[ni];
            reader.BaseStream.ReadExactly(MemoryMarshal.AsBytes(verts.AsSpan()));
            reader.BaseStream.ReadExactly(MemoryMarshal.AsBytes(idx.AsSpan()));
            if (Array.Exists(idx, j => (uint)j >= nv)) throw new InvalidDataException(path);
            surfaces[i] = new Surface(name, verts, idx);
        }
        return surfaces;
    }

    public void Prepare(BinaryReader reader, string root, int count)
    {
        _placements.Clear();
        if (count is < 0 or > 128) throw new InvalidDataException("방 장식 수 오류");
        V3 ReadVector() => new(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
        for (var i = 0; i < count; i++)
        {
            var length = reader.ReadInt32();
            if (length is < 1 or > 64) throw new InvalidDataException("방 장식 이름 길이 오류");
            var name = System.Text.Encoding.ASCII.GetString(reader.ReadBytes(length));
            if (name.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_')) throw new InvalidDataException(name);
            if (!_models.TryGetValue(name, out var surfaces))
                _models[name] = surfaces = ReadModel(Path.Combine(root, "own", "r3d", "crypt", name + ".bin"));
            var pos = ReadVector();
            var scale = ReadVector();
            var rot = ReadVector();
            if (!(scale.X > 0 && scale.Y > 0 && scale.Z > 0)) throw new InvalidDataException(name);
            var model = Matrix.CreateScale(scale) * Matrix.CreateRotationX(rot.X) * Matrix.CreateRotationY(rot.Y)
                      * Matrix.CreateRotationZ(rot.Z) * Matrix.CreateTranslation(pos);
            var normal = Matrix.Transpose(Matrix.Invert(model));
            foreach (var surface in surfaces) _placements.Add(new Instance(surface, model, normal));
        }
    }

    // 기존 재질 버퍼에 합쳐서 기둥 수가 늘어도 그리기 호출 수는 늘지 않는다.
    public (RoomVertex[], int[]) ReadPart(Stream stream, string material, int v, int k)
    {
        var nv = v;
        var ni = k;
        foreach (var (s, _, _) in _placements)
            if (s.Material == material) { nv += s.Vertices.Length; ni += s.Indices.Length; }
        var verts = new RoomVertex[nv];
        var idx = new int[ni];
        stream.ReadExactly(MemoryMarshal.AsBytes(verts.AsSpan(0, v)));
        stream.ReadExactly(MemoryMarshal.AsBytes(idx.AsSpan(0, k)));
        foreach (var (s, model, normal) in _placements)
        {
            if (s.Material != material) continue;
            foreach (var j in s.Indices) idx[k++] = v + j;
            foreach (ref readonly var a in s.Vertices.AsSpan())
            {
                var n = V3.TransformNormal(a.Normal, normal);
                if (n.LengthSquared() > 1e-10f) n.Normalize();
                else n = V3.UnitZ;
                var t = V3.TransformNormal(new V3(a.Tangent.X, a.Tangent.Y, a.Tangent.Z), model);
                if (t.LengthSquared() > 1e-10f) t.Normalize();
                verts[v++] = new RoomVertex(V3.Transform(a.Pos, model), n, new V4(t, a.Tangent.W), a.Uv);
            }
        }
        return (verts, idx);
    }
}
