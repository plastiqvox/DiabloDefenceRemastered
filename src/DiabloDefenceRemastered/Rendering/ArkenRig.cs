using System.IO.Compression;
using System.Runtime.InteropServices;
using DiabloDefenceRemastered.Core.Art;
using Microsoft.Xna.Framework.Graphics;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>아르켄의 몸 하나(모형 도구 bind.py 가 낸 파일): 뼈에 묶인 면과 장마다의 뼈, 그리고 그 몸을 그려 둘 칸.</summary>
internal sealed class ArkenRig : IDisposable
{
    public sealed record Batch(VertexBuffer Points, IndexBuffer Corners, int Faces, int Bones);

    /// <param name="Bones">[장, 뼈, 14]: 3×4 행렬, 돌아간 각, 보임. 몸이 있는 자리는 빼 두었다.</param>
    public sealed record Clip(string Name, int Count, bool Loop, float Length, float[] Bones, float[] Gleam, float[] Boxes, float[] Feet, float[] Lie, float[] Head, float[] Staff, float[] Hits);

    /// <summary>촉수와 종양의 젖은 빛의 세기. 견줘 볼 때 ARKEN_GLOSS=0 을 주면 그림에 구운 빛만 쓴다.</summary>
    public static readonly float Gloss = float.TryParse(Environment.GetEnvironmentVariable("ARKEN_GLOSS"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var g) ? g : 1f;

    public static readonly VertexDeclaration Layout = new(60,
    [
        new VertexElement(0, VertexElementFormat.Vector3, VertexElementUsage.Position, 0),
        new VertexElement(12, VertexElementFormat.Byte4, VertexElementUsage.BlendIndices, 0),
        new VertexElement(16, VertexElementFormat.Color, VertexElementUsage.BlendWeight, 0),
        new VertexElement(20, VertexElementFormat.Color, VertexElementUsage.Color, 0),
        .. Enumerable.Range(0, 8).Select(d => new VertexElement(24 + d * 4, VertexElementFormat.Color, VertexElementUsage.Color, d + 1)),
        new VertexElement(56, VertexElementFormat.Color, VertexElementUsage.Normal, 0),
    ]);

    /// <summary>몸 파일의 점(56바이트)에, 옆의 .wet 파일(모형 도구 wet.py)에 적힌 결과 젖은 정도(4바이트)를 붙인다. 파일이 없으면 마른 살이다.</summary>
    public static byte[] Soak(byte[] points, Stream? wet)
    {
        int n = points.Length / 56;
        var o = new byte[n * 60];
        var film = new byte[n * 4];
        wet?.ReadExactly(film);
        for (var i = 0; i < n; i++)
        {
            points.AsSpan(i * 56, 56).CopyTo(o.AsSpan(i * 60));
            film.AsSpan(i * 4, 4).CopyTo(o.AsSpan(i * 60 + 56));
        }
        return o;
    }

    public static Stream? Film(string path) => Path.ChangeExtension(path, ".wet") is var wet && Has(wet) ? Open(wet) : null;

    // 저장소에는 Brotli 로 줄인 것(.br, 모형 도구 pack.py)을 두고, 모형을 고치는 동안에는 줄이지 않은 것을 바로 읽는다
    public static bool Has(string path) => File.Exists(path) || File.Exists(path + ".br");
    public static Stream Open(string path) => File.Exists(path) ? File.OpenRead(path) : new BrotliStream(File.OpenRead(path + ".br"), CompressionMode.Decompress);

    public readonly List<Batch> Batches = [];
    public readonly Dictionary<string, Clip> Clips = [];
    public readonly int Bones, Wide, High, FootX, FootY;
    /// <summary>지금 보이는 자세와, 섞기 시작할 때의 자세.</summary>
    public readonly float[] Pose, Old;
    public RenderTarget2D? Color { get; private set; }
    public int Scale { get; private set; }

    public ArkenRig(GraphicsDevice device, string path)
    {
        using var file = Open(path);
        using var film = Film(path);
        if (!Bytes(4).AsSpan().SequenceEqual("ARR1"u8)) throw new InvalidDataException("아르켄 몸 파일이 아니다");
        for (int b = 0, many = Int(); b < many; b++)
        {
            int points = Int(), corners = Int(), bones = Int();
            var vb = new VertexBuffer(device, Layout, points, BufferUsage.WriteOnly);
            vb.SetData(Soak(Bytes(points * 56), film));
            var ib = new IndexBuffer(device, IndexElementSize.ThirtyTwoBits, corners, BufferUsage.WriteOnly);
            ib.SetData(Bytes(corners * 4));
            Batches.Add(new(vb, ib, corners / 3, bones));
        }
        Bones = Int();
        float side = 0f, above = 0f, under = 0f;
        for (int c = 0, many = Int(); c < many; c++)
        {
            var name = System.Text.Encoding.UTF8.GetString(Bytes(Int()));
            int n = Int();
            bool loop = Int() != 0;
            int l = Int(), h = Int();
            var clip = new Clip(name, n, loop, Floats(1)[0], Floats(n * Bones * 14), Floats(n), Floats(n * 64), Floats(n * 48), Floats(n * 36), Floats(n * 3), Floats(l * 8), Floats(h * 4));
            Clips[name] = clip;
            for (var i = 0; i < clip.Boxes.Length; i += 4)
                (side, above, under) = (MathF.Max(side, MathF.Max(-clip.Boxes[i], clip.Boxes[i + 2])), MathF.Max(above, -clip.Boxes[i + 1]), MathF.Max(under, clip.Boxes[i + 3]));
        }
        (FootX, FootY) = ((int)(side * ArkenBody.Unit) + 14, (int)(above * ArkenBody.Unit) + 14);
        (Wide, High) = (FootX * 2, FootY + (int)(under * ArkenBody.Unit) + 14);
        (Pose, Old) = (new float[Bones * 14], new float[Bones * 14]);

        byte[] Bytes(int many) { var b = new byte[many]; file.ReadExactly(b); return b; }
        int Int() => BitConverter.ToInt32(Bytes(4));
        float[] Floats(int many) { var f = new float[many]; file.ReadExactly(MemoryMarshal.AsBytes(f.AsSpan())); return f; }
    }

    public string Told => $"묶음 {Batches.Count} 면 {Batches.Sum(b => b.Faces)} 동작 {string.Join(',', Clips.Keys)} 칸 {Wide}x{High}";

    public void Size(GraphicsDevice device, int scale)
    {
        if (Scale == scale && Color is not null) return;
        Color?.Dispose();
        Color = new RenderTarget2D(device, Wide * scale, High * scale, false, SurfaceFormat.Color, DepthFormat.Depth24, 4, RenderTargetUsage.DiscardContents);
        Scale = scale;
    }

    public void Dispose()
    {
        foreach (var b in Batches) { b.Points.Dispose(); b.Corners.Dispose(); }
        Color?.Dispose();
    }
}
