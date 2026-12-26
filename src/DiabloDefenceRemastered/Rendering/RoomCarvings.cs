using System.Runtime.InteropServices;
using DiabloDefenceRemastered.Core.Assets;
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
        if (count is < 1 or > 10) throw new InvalidDataException(path);
        var surfaces = new Surface[count];
        for (var i = 0; i < count; i++)
        {
            var name = reader.ReadInt32() switch
            {
                0 => "wall", 1 => "gilt", 2 => "iron",
                12 => "rubble", // 기둥 파편도 방에 깔린 잔해와 같은 버퍼에 합친다.
                int id when id >= 3 && id - 3 < Finishes.Length => Finishes[id - 3].Name,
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
            var pos = ReadVector();
            var scale = ReadVector();
            var rot = ReadVector();
            if (!(scale.X > 0 && scale.Y > 0 && scale.Z > 0)) throw new InvalidDataException(name);
            var model = Matrix.CreateScale(scale) * Matrix.CreateRotationX(rot.X) * Matrix.CreateRotationY(rot.Y)
                      * Matrix.CreateRotationZ(rot.Z) * Matrix.CreateTranslation(pos);
            Place(root, name, model);
        }
    }

    private void Place(string root, string name, Matrix model)
    {
        if (!_models.TryGetValue(name, out var surfaces))
            _models[name] = surfaces = ReadModel(Path.Combine(root, "own", "r3d", "crypt", name + ".bin"));
        var normal = Matrix.Transpose(Matrix.Invert(model));
        foreach (var surface in surfaces) _placements.Add(new Instance(surface, model, normal));
    }

    // floor_sculpt.py의 CRY1 재질 3~11번. 12번은 위의 rubble로 예약한다.
    internal static readonly (string Name, string Texture, V4 Color, bool Normal)[] Finishes =
    [
        ("effigy", "rock_surface", new(.72f,.71f,.66f,1), true),
        ("ormolu", "rock_surface", new(.85f,.66f,.37f,1), true),
        ("links", "rusty_metal_04", new(.73f,.68f,.61f,1), true),
        ("pall", "royal_velvet", new(.94f,.85f,.83f,1), false),
        ("emblem", "royal_seal", new(1.28f,1.17f,1.01f,1), false),
        ("briar", "rock_surface", new(.35f,.165f,.157f,1), true),
        ("runner", "royal_velvet", new(1.08f,1.02f,.99f,1), false),
        ("vault", "rock_surface", new(.72f,.70f,.67f,1), true),
        ("mourner", "rock_surface", new(.70f,.68f,.64f,1), true),
    ];

    internal void Dress(string root, int floor, MapDef map)
    {
        int n = map.Size * 2;
        bool throne = map.Id == "cathedral_arena";
        if (!throne && n != 32) return;
        float center = (n - 1) * .5f;
        // 월드 축이 바뀐 거울판도 양쪽 뒷벽의 벽감(3칸 간격) 안에 둔다. 가운데 출입구는 비운다.
        for (var side = 0; side < 2; side++)
        {
            bool left = side == 0;
            void Wall(string name, float along, float depth, float z, float width, float height)
            {
                var pos = left ? new V3(depth, -along, z) : new V3(along, -depth, z);
                Place(root, name, Matrix.CreateScale(width, width, height)
                    * Matrix.CreateRotationZ(left ? MathF.PI / 2 : 0) * Matrix.CreateTranslation(pos));
            }

            // export_room.py의 두 뒷벽(-0.5 ~ N-2.5) 위에만 걸친다. 주두가 출입문 가운데로 오지 않게 한다.
            int bays = throne ? 7 : 5;
            float span = (n - 2f) / bays;
            for (int i = 0; i < bays; i++)
                Wall("vault", (i + .5f) * span - .5f, 0, 0, span / 6, 1);
            if (throne)
            {
                Wall("mourner", 15, .54f, 0, .95f, 1.04f);
                Wall("mourner", 24, .54f, 0, .95f, .97f);
                Wall("roots", left ? 12 : 27, .43f, 0, 1.12f, 1);
                continue;
            }
            bool reverse = left ^ map.IsMirror;
            if (floor == 1)
            {
                Wall("mourner", reverse ? 6 : 3, .51f, 0, .8f, .86f);
                Wall("mourner", 12, .54f, 0, .91f, .98f);
                Wall("mourner", reverse ? 24 : 21, .50f, 0, .86f, .91f);
            }
            else if (floor == 2)
            {
                Wall("coffin", reverse ? 3 : 6, .62f, 1.18f, .91f, .62f);
                Wall("coffin", 12, .65f, .74f, .95f, .76f);
                Wall("coffin", reverse ? 21 : 24, .61f, 1.01f, .94f, .67f);
            }
            else
            {
                Wall("standard", 6, .34f, .16f, .88f, .98f);
                Wall("standard", 12, .47f, .19f, 1.03f, .97f);
                Wall("standard", reverse ? 21 : 24, .36f, .22f, .94f, .92f);
                Wall("roots", reverse ? 9 : 18, .48f, 0, .87f, .96f);
                if (floor == 4)
                {
                    Wall("roots", reverse ? 24 : 9, .46f, 0, 1.19f, 1.04f);
                    Wall("mourner", reverse ? 18 : 27, .5f, 0, .86f, .93f);
                }
            }
        }
        if (!throne && floor >= 3)
        {
            // 십자 통로에만 깐다. 중앙 원판과 출입구, 양쪽 묘판을 남겨 둔다.
            var origin = Matrix.CreateTranslation(center, -center, 0);
            for (int i = 0; i < 4; i += floor == 3 ? 2 : 1)
                Place(root, "aisle", Matrix.CreateTranslation(0, 4.07f, 0) * Matrix.CreateRotationZ(i * MathF.PI / 2)
                    * origin);
            if (floor == 4)
            {
                Place(root, "creep", Matrix.CreateRotationZ(.23f) * origin);
                Place(root, "creep", Matrix.CreateScale(1.08f,.96f,1) * Matrix.CreateRotationZ(3.69f) * origin);
            }
        }
    }

    // 기존 재질 버퍼에 합쳐서 기둥 수가 늘어도 그리기 호출 수는 늘지 않는다.
    public (RoomVertex[], int[]) ReadPart(Stream stream, string material, int v, int k, bool packed = false)
    {
        var nv = v;
        var ni = k;
        foreach (var (s, _, _) in _placements)
            if (s.Material == material) { nv += s.Vertices.Length; ni += s.Indices.Length; }
        var verts = new RoomVertex[nv];
        var idx = new int[ni];
        var ownVerts = MemoryMarshal.AsBytes(verts.AsSpan(0, v));
        var ownIdx = MemoryMarshal.AsBytes(idx.AsSpan(0, k));
        if (packed) RoomPack.ReadPart(stream, ownVerts, ownIdx);
        else
        {
            stream.ReadExactly(ownVerts);
            stream.ReadExactly(ownIdx);
        }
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
