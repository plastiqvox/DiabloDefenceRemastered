using System.IO.Compression;
using System.Runtime.InteropServices;
using DiabloDefenceRemastered.Core.Art;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;
using XnaVector4 = Microsoft.Xna.Framework.Vector4;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 문지기 기사의 메시와 그림(굽는 법은 <c>tools/GateKnight/README.md</c>). 부품은 뼈 하나에 단단히 매달려 있고, 천 세 장은 푸는 격자만 들어 있다.
/// 들썩이는 돌은 여기서 만든다. 파일을 읽고 그림의 축소본을 만드는 일은 뒤에서 해 두고(<see cref="Read"/>), 그래픽 자원은 그리기 직전에 만든다.
/// </summary>
internal sealed class GateKnightMesh : IDisposable
{
    private const string MeshFile = "own/monsters/gate_knight.mesh", ColorFile = "own/monsters/gate_knight_color.png", ShapeFile = "own/monsters/gate_knight_shape.png", ArmFile = "own/monsters/gate_knight_arm.mesh", HelmFile = "own/monsters/gate_knight_helm.mesh";
    public const int Body = 0, Nape = 1, Sheath = 2, Groups = 3;

    [StructLayout(LayoutKind.Sequential)]
    private struct Solid : IVertexType
    {
        public Vector3 At;
        public Vector2 UV;
        public uint Bone;
        public static readonly VertexDeclaration Declaration = new(
            new VertexElement(0, VertexElementFormat.Vector3, VertexElementUsage.Position, 0),
            new VertexElement(12, VertexElementFormat.Vector2, VertexElementUsage.TextureCoordinate, 0),
            new VertexElement(20, VertexElementFormat.Byte4, VertexElementUsage.BlendIndices, 0));
        readonly VertexDeclaration IVertexType.VertexDeclaration => Declaration;
    }

    // 팔은 여러 뼈에 나눠 매달린다. 법선의 넷째 값은 쇠와 손톱의 몫, 색의 넷째 값은 틈의 그늘이다.
    [StructLayout(LayoutKind.Sequential)]
    private struct Skinned : IVertexType
    {
        public Vector3 At;
        public uint Normal, Color, Bones, Weights;
        public static readonly VertexDeclaration Declaration = new(
            new VertexElement(0, VertexElementFormat.Vector3, VertexElementUsage.Position, 0),
            new VertexElement(12, VertexElementFormat.Color, VertexElementUsage.Color, 0),
            new VertexElement(16, VertexElementFormat.Color, VertexElementUsage.Color, 1),
            new VertexElement(20, VertexElementFormat.Byte4, VertexElementUsage.BlendIndices, 0),
            new VertexElement(24, VertexElementFormat.Color, VertexElementUsage.BlendWeight, 0));
        readonly VertexDeclaration IVertexType.VertexDeclaration => Declaration;
    }

    private static readonly VertexDeclaration FoldDeclaration = new(
        new VertexElement(0, VertexElementFormat.Vector3, VertexElementUsage.Position, 0),
        new VertexElement(12, VertexElementFormat.Vector3, VertexElementUsage.TextureCoordinate, 1),
        new VertexElement(24, VertexElementFormat.Vector3, VertexElementUsage.TextureCoordinate, 2));
    private static readonly VertexDeclaration StillDeclaration = new(
        new VertexElement(0, VertexElementFormat.Vector2, VertexElementUsage.TextureCoordinate, 0),
        new VertexElement(8, VertexElementFormat.Vector3, VertexElementUsage.TextureCoordinate, 3));

    private sealed record Sheet(int Bone, int Nu, int Nv, int Ru, int Rv, int Pin, Vector3[] Rest, float[] Fold, Vector2[] UV);
    private sealed record Picture(int Size, List<byte[]> Levels);

    /// <summary>파일에서 읽은 것.</summary>
    public sealed class Raw
    {
        internal byte[] Solids = [], Corners = [], Arm = [], ArmCorners = [], Helm = [], HelmCorners = [];
        internal (Vector3 Low, Vector3 High) HelmBox;
        internal KnightHand Hand = null!;
        internal readonly (Vector3 Low, Vector3 High)[] ArmBoxes = new (Vector3, Vector3)[KnightArm.Bones];
        internal readonly int[] Triangles = new int[Groups];
        internal readonly (Vector3 Low, Vector3 High)[] Boxes = new (Vector3, Vector3)[KnightBones.Count];
        private readonly List<Sheet> _weaves = [];
        private Picture _color = null!, _shape = null!;
        internal IReadOnlyList<object> Weaves => _weaves;

        internal void Load(string assets)
        {
            var color = Task.Run(() => Decode(Path.Combine(assets, ColorFile), holes: true));
            var shape = Task.Run(() => Decode(Path.Combine(assets, ShapeFile), holes: false));
            var arm = Task.Run(() => LoadArm(assets));
            LoadHelm(assets);
            using var r = Unzip(Path.Combine(assets, MeshFile));
            if (r.ReadUInt32() != 0x314E4B47u) throw new InvalidDataException("gate_knight.mesh 머리글이 다르다");
            int points = r.ReadInt32(), corners = r.ReadInt32();
            if (points > 65535) throw new InvalidDataException("gate_knight.mesh 의 점이 너무 많다");
            for (var g = 0; g < Groups; g++) Triangles[g] = r.ReadInt32();
            var solids = new Solid[points];
            Array.Fill(Boxes, (new(float.MaxValue), new(float.MinValue)));
            foreach (ref var v in solids.AsSpan())
            {
                v.At = Vec3(r);
                v.UV = new(r.ReadUInt16() / 65535f, r.ReadUInt16() / 65535f);
                v.Bone = r.ReadUInt32();
                ref var box = ref Boxes[v.Bone & 255];
                box = (Vector3.Min(box.Low, v.At), Vector3.Max(box.High, v.At));
            }
            Solids = MemoryMarshal.AsBytes<Solid>(solids).ToArray();
            Corners = r.ReadBytes(corners * 2);
            for (int n = r.ReadInt32(); n > 0; n--)
            {
                int bone = r.ReadInt32(), nu = r.ReadInt32(), nv = r.ReadInt32(), ru = r.ReadInt32(), rv = r.ReadInt32(), pin = r.ReadInt32();
                var rest = new Vector3[(nu + 1) * (nv + 1)];
                foreach (ref var p in rest.AsSpan()) p = Vec3(r);
                var fold = new float[(ru + 1) * (rv + 1)];
                foreach (ref var p in fold.AsSpan()) p = r.ReadSingle();
                var uv = new Vector2[fold.Length];
                foreach (ref var p in uv.AsSpan()) p = new(r.ReadSingle(), r.ReadSingle());
                _weaves.Add(new(bone, nu, nv, ru, rv, pin, rest, fold, uv));
            }
            (_color, _shape) = (color.Result, shape.Result);
            arm.Wait();
        }

        private static Vector3 Vec3(BinaryReader r) => new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());

        private static BinaryReader Unzip(string file)
        {
            using var zip = new GZipStream(File.OpenRead(file), CompressionMode.Decompress);
            var all = new MemoryStream();
            zip.CopyTo(all);
            all.Position = 0;
            return new BinaryReader(all);
        }

        // 목에서 나오는 팔(tools/GateKnight/arm.py)
        private void LoadArm(string assets)
        {
            using var r = Unzip(Path.Combine(assets, ArmFile));
            if (r.ReadUInt32() != 0x4D52414Bu) throw new InvalidDataException("gate_knight_arm.mesh 머리글이 다르다");
            int points = r.ReadInt32(), corners = r.ReadInt32();
            Vector3[] joints = new Vector3[5 * 4], axes = new Vector3[5 * 9];
            for (var n = 0; n < 5; n++)
            {
                for (var k = 0; k < 4; k++) joints[n * 4 + k] = Vec3(r);
                for (var k = 0; k < 9; k++) axes[n * 9 + k] = Vec3(r);
            }
            Hand = new(joints, axes);
            Arm = r.ReadBytes(points * Skinned.Declaration.VertexStride);
            ArmCorners = r.ReadBytes(corners * 4);
            Array.Fill(ArmBoxes, (new(float.MaxValue), new(float.MinValue)));
            foreach (ref readonly var v in MemoryMarshal.Cast<byte, Skinned>(Arm))
            {
                ref var box = ref ArmBoxes[v.Bones & 255];
                box = (Vector3.Min(box.Low, v.At), Vector3.Max(box.High, v.At));
            }
        }

        // 벗겨져 떨어진 투구(tools/GateKnight/helm.py). 팔과 같은 꼭짓점에 뼈 하나다.
        private void LoadHelm(string assets)
        {
            using var r = Unzip(Path.Combine(assets, HelmFile));
            if (r.ReadUInt32() != 0x4D4C484Bu) throw new InvalidDataException("gate_knight_helm.mesh 머리글이 다르다");
            int points = r.ReadInt32(), corners = r.ReadInt32();
            Helm = r.ReadBytes(points * Skinned.Declaration.VertexStride);
            HelmCorners = r.ReadBytes(corners * 4);
            HelmBox = (new(float.MaxValue), new(float.MinValue));
            foreach (ref readonly var v in MemoryMarshal.Cast<byte, Skinned>(Helm)) HelmBox = (Vector3.Min(HelmBox.Low, v.At), Vector3.Max(HelmBox.High, v.At));
        }

        // 셰이더가 알파를 구멍과 매끈함으로 읽으므로 색에 곱하지 않는다. 멀리서 볼 때 쓰는 축소본은 뚫린 자리의 색을 섞지 않고 만든다.
        private static Picture Decode(string file, bool holes)
        {
            var image = StbImageSharp.ImageResult.FromMemory(File.ReadAllBytes(file), StbImageSharp.ColorComponents.RedGreenBlueAlpha);
            if (image.Width != image.Height || (image.Width & image.Width - 1) != 0) throw new InvalidDataException($"{file} 크기 {image.Width}×{image.Height}");
            var levels = new List<byte[]> { image.Data };
            for (int size = image.Width / 2; size > 0; size /= 2)
            {
                byte[] from = levels[^1], to = new byte[size * size * 4];
                Parallel.For(0, size, y =>
                {
                    for (var x = 0; x < size; x++)
                    {
                        int a = (y * 2 * size * 2 + x * 2) * 4, b = a + size * 8, o = (y * size + x) * 4;
                        ReadOnlySpan<int> at = [a, a + 4, b, b + 4];
                        int sum0 = 0, sum1 = 0, sum2 = 0, solid = 0, alpha = 0;
                        foreach (int k in at)
                        {
                            alpha += from[k + 3];
                            if (holes && from[k + 3] == 0) continue;
                            (sum0, sum1, sum2, solid) = (sum0 + from[k], sum1 + from[k + 1], sum2 + from[k + 2], solid + 1);
                        }
                        if (solid > 0) (to[o], to[o + 1], to[o + 2]) = ((byte)((sum0 + solid / 2) / solid), (byte)((sum1 + solid / 2) / solid), (byte)((sum2 + solid / 2) / solid));
                        to[o + 3] = (byte)((alpha + 2) / 4);
                    }
                });
                levels.Add(to);
            }
            return new(image.Width, levels);
        }

        internal KnightCloth Cloth(int k)
        {
            var w = _weaves[k];
            bool cloak = w.Bone == KnightBones.Chest;
            return new KnightCloth(w.Bone, w.Nu, w.Nv, w.Ru, w.Rv, w.Pin, w.Rest, [.. w.Fold], cloak, cloak ? _armor ??= Armor() : null);
        }

        private KnightRelief[]? _armor;

        // 망토가 덮는 등판과 허리, 엉덩이 옆 갑옷. 어깨 갑옷은 망토 위에 얹혀 있으므로 넣지 않는다.
        private KnightRelief[] Armor()
        {
            var points = MemoryMarshal.Cast<byte, Solid>(Solids);
            var corners = MemoryMarshal.Cast<byte, ushort>(Corners);
            var plates = new List<KnightRelief>();
            foreach (int bone in (ReadOnlySpan<int>)[KnightBones.Chest, KnightBones.Hip, KnightBones.TassetR, KnightBones.TassetL])
            {
                var faces = new List<Vector3>();
                for (var i = 0; i + 2 < corners.Length; i += 3)
                    if ((points[corners[i]].Bone & 255) == bone)
                        for (var k = 0; k < 3; k++) faces.Add(points[corners[i + k]].At);
                plates.Add(new KnightRelief(bone, CollectionsMarshal.AsSpan(faces)));
            }
            return [.. plates];
        }

        internal Vector2[] UV(int k) => _weaves[k].UV;

        /// <summary>모양 그림에 적힌, 그 자리의 면이 보는 쪽(뼈 기준).</summary>
        internal Vector3 Facing(Vector2 uv)
        {
            int size = _shape.Size, k = (Math.Clamp((int)(uv.Y * size), 0, size - 1) * size + Math.Clamp((int)(uv.X * size), 0, size - 1)) * 4;
            var at = _shape.Levels[0].AsSpan(k, 3);
            return new Vector3(at[0], at[1], at[2]) / 127.5f - Vector3.One;
        }

        internal Texture2D Upload(GraphicsDevice device, bool color)
        {
            var picture = color ? _color : _shape;
            var texture = new Texture2D(device, picture.Size, picture.Size, true, SurfaceFormat.Color);
            for (var level = 0; level < picture.Levels.Count; level++) texture.SetData(level, null, picture.Levels[level], 0, picture.Levels[level].Length);
            return texture;
        }
    }

    public static bool Exists(string assets) => File.Exists(Path.Combine(assets, MeshFile)) && File.Exists(Path.Combine(assets, ColorFile)) && File.Exists(Path.Combine(assets, ShapeFile)) && File.Exists(Path.Combine(assets, ArmFile)) && File.Exists(Path.Combine(assets, HelmFile));

    public static Raw Read(string assets)
    {
        var raw = new Raw();
        raw.Load(assets);
        return raw;
    }

    private sealed class Fabric : IDisposable
    {
        public required DynamicVertexBuffer Folds;
        public required VertexBuffer Still;
        public required IndexBuffer Corners;
        public required VertexBufferBinding[] Bound;
        public int Points, Triangles;
        public void Dispose()
        {
            Folds.Dispose();
            Still.Dispose();
            Corners.Dispose();
        }
    }

    private readonly Raw _raw;
    private readonly VertexBuffer _solids, _stones, _arm, _helm;
    private readonly IndexBuffer _corners, _stoneCorners, _armCorners, _helmCorners;
    private readonly Fabric[] _fabrics;
    private readonly KnightFold[] _folds;
    public readonly Texture2D Skin, Shape;

    public GateKnightMesh(GraphicsDevice device, Raw raw)
    {
        _raw = raw;
        Skin = raw.Upload(device, color: true);
        Shape = raw.Upload(device, color: false);
        _solids = Vertices(device, Solid.Declaration, raw.Solids);
        _corners = new IndexBuffer(device, IndexElementSize.SixteenBits, raw.Corners.Length / 2, BufferUsage.WriteOnly);
        _corners.SetData(raw.Corners);
        _fabrics = [.. Enumerable.Range(0, raw.Weaves.Count).Select(k => Sew(device, raw, k))];
        _folds = new KnightFold[_fabrics.Max(f => f.Points)];
        (_stones, _stoneCorners) = Stones(device);
        _arm = Vertices(device, Skinned.Declaration, raw.Arm);
        _armCorners = new IndexBuffer(device, IndexElementSize.ThirtyTwoBits, raw.ArmCorners.Length / 4, BufferUsage.WriteOnly);
        _armCorners.SetData(raw.ArmCorners);
        _helm = Vertices(device, Skinned.Declaration, raw.Helm);
        _helmCorners = new IndexBuffer(device, IndexElementSize.ThirtyTwoBits, raw.HelmCorners.Length / 4, BufferUsage.WriteOnly);
        _helmCorners.SetData(raw.HelmCorners);
    }

    public KnightHand Hand => _raw.Hand;
    public ReadOnlySpan<(Vector3 Low, Vector3 High)> ArmBoxes => _raw.ArmBoxes;
    public (Vector3 Low, Vector3 High) HelmBox => _raw.HelmBox;

    public int Points => _solids.VertexCount;
    public int Cloths => _fabrics.Length;
    public KnightCloth[] Weave() => [.. Enumerable.Range(0, _fabrics.Length).Select(_raw.Cloth)];
    public ReadOnlySpan<(Vector3 Low, Vector3 High)> Boxes => _raw.Boxes;

    private static VertexBuffer Vertices(GraphicsDevice device, VertexDeclaration declaration, byte[] data)
    {
        var buffer = new VertexBuffer(device, declaration, data.Length / declaration.VertexStride, BufferUsage.WriteOnly);
        buffer.SetData(data);
        return buffer;
    }

    private static IndexBuffer Indices(GraphicsDevice device, List<ushort> corners)
    {
        var buffer = new IndexBuffer(device, IndexElementSize.SixteenBits, corners.Count, BufferUsage.WriteOnly);
        buffer.SetData(corners.ToArray());
        return buffer;
    }

    private static Fabric Sew(GraphicsDevice device, Raw raw, int k)
    {
        var cloth = raw.Cloth(k);
        var uv = raw.UV(k);
        var still = new float[cloth.Points * 5];
        float facing = 0f;
        for (var p = 0; p < cloth.Points; p++)
        {
            var (at, normal) = cloth.RestOf(p);
            (still[p * 5], still[p * 5 + 1], still[p * 5 + 2], still[p * 5 + 3], still[p * 5 + 4]) = (uv[p].X, uv[p].Y, at.X, at.Y, at.Z);
            facing += Vector3.Dot(normal, raw.Facing(uv[p]));
        }
        // 그림이 구워진 면이 앞이 되게 감는다.
        var corners = new List<ushort>();
        int w = cloth.Ru + 1;
        for (var j = 0; j < cloth.Rv; j++)
            for (var i = 0; i < cloth.Ru; i++)
            {
                int a = j * w + i, b = a + 1, c = a + w, d = c + 1;
                corners.AddRange(facing >= 0f ? [(ushort)a, (ushort)b, (ushort)c, (ushort)b, (ushort)d, (ushort)c] : [(ushort)a, (ushort)c, (ushort)b, (ushort)b, (ushort)c, (ushort)d]);
            }
        var folds = new DynamicVertexBuffer(device, FoldDeclaration, cloth.Points, BufferUsage.WriteOnly);
        var fixedPart = Vertices(device, StillDeclaration, MemoryMarshal.AsBytes<float>(still).ToArray());
        return new Fabric { Folds = folds, Still = fixedPart, Corners = Indices(device, corners), Bound = [new(folds), new(fixedPart)], Points = cloth.Points, Triangles = corners.Count / 3 };
    }

    // 납작하게 깨진 돌 여럿. 저마다 다른 뼈에 매단다.
    private static (VertexBuffer, IndexBuffer) Stones(GraphicsDevice device)
    {
        const int rows = 7, columns = 10;
        var points = new List<Solid>();
        var corners = new List<ushort>();
        for (var n = 0; n < KnightSpikes.Stones; n++)
        {
            int first = points.Count;
            for (var j = 0; j <= rows; j++)
                for (var i = 0; i <= columns; i++)
                {
                    float a = MathF.Tau * (i % columns) / columns, e = MathF.PI * j / rows - MathF.PI / 2f;
                    // 윤곽은 모서리마다 달리 떨어져 나가고 위아래는 판판하다. 고르게 둥글면 자갈로 보인다
                    float bite = 1f - .42f * StableHash.ToUnit(StableHash.Of((uint)n, (uint)(i % columns / 2 * 2), 7u)), wide = MathF.Pow(MathF.Max(0f, MathF.Cos(e)), .42f) * bite, bump = 1f + .10f * (StableHash.ToUnit(StableHash.Of((uint)n, (uint)(i % columns), j is 0 or rows ? 99u : (uint)j)) - .5f);
                    var p = new Vector3(MathF.Cos(a) * wide, MathF.Sin(a) * wide, MathF.CopySign(MathF.Pow(MathF.Abs(MathF.Sin(e)), .45f), e)) * bump;
                    points.Add(new Solid { At = p * new Vector3(1f, .75f, .42f), UV = new((n + .5f) / KnightSpikes.Stones, .5f), Bone = (uint)n });
                    if (j == rows || i == columns) continue;
                    int k = first + j * (columns + 1) + i, q = k + columns + 1;
                    corners.AddRange([(ushort)k, (ushort)(k + 1), (ushort)q, (ushort)(k + 1), (ushort)(q + 1), (ushort)q]);
                }
        }
        return (Vertices(device, Solid.Declaration, MemoryMarshal.AsBytes<Solid>(points.ToArray()).ToArray()), Indices(device, corners));
    }

    /// <summary>천을 편다. 편 자리를 돌려주므로 칸에서 차지하는 자리를 잴 수 있다.</summary>
    public ReadOnlySpan<KnightFold> Drape(int k, KnightCloth cloth, float mix, Vector3 origin)
    {
        cloth.Drape(mix, origin, _folds);
        _fabrics[k].Folds.SetData(_folds, 0, _fabrics[k].Points, SetDataOptions.Discard);
        return _folds.AsSpan(0, _fabrics[k].Points);
    }

    public void DrawBody(GraphicsDevice device, bool nape, bool sheath)
    {
        device.SetVertexBuffer(_solids);
        device.Indices = _corners;
        int first = 0;
        for (var g = 0; g < Groups; first += _raw.Triangles[g++])
            if (g == Body || g == Nape && nape || g == Sheath && sheath) device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, first * 3, _raw.Triangles[g]);
    }

    public void DrawSheath(GraphicsDevice device)
    {
        device.SetVertexBuffer(_solids);
        device.Indices = _corners;
        device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, (_raw.Triangles[Body] + _raw.Triangles[Nape]) * 3, _raw.Triangles[Sheath]);
    }

    public void DrawCloth(GraphicsDevice device, int k)
    {
        device.SetVertexBuffers(_fabrics[k].Bound);
        device.Indices = _fabrics[k].Corners;
        device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, _fabrics[k].Triangles);
    }

    public void DrawArm(GraphicsDevice device)
    {
        device.SetVertexBuffer(_arm);
        device.Indices = _armCorners;
        device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, _armCorners.IndexCount / 3);
    }

    public void DrawHelm(GraphicsDevice device)
    {
        device.SetVertexBuffer(_helm);
        device.Indices = _helmCorners;
        device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, _helmCorners.IndexCount / 3);
    }

    public void DrawStones(GraphicsDevice device)
    {
        device.SetVertexBuffer(_stones);
        device.Indices = _stoneCorners;
        device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, _stoneCorners.IndexCount / 3);
    }

    public void Dispose()
    {
        foreach (var fabric in _fabrics) fabric.Dispose();
        foreach (var r in (IDisposable[])[_solids, _stones, _arm, _helm, _corners, _stoneCorners, _armCorners, _helmCorners, Skin, Shape]) r.Dispose();
    }
}
