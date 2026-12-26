using System.Runtime.InteropServices;

/// <summary>.f32 그림: int32 너비, 높이, 채널 뒤에 float32 줄.</summary>
sealed class Picture(int w, int h, int channels, float[] data)
{
    public readonly int W = w, H = h, Channels = channels;
    public readonly float[] Data = data;

    public Picture(int w, int h, int channels) : this(w, h, channels, new float[w * h * channels]) { }

    public static Picture Read(string path)
    {
        using var file = new BinaryReader(File.OpenRead(path));
        var p = new Picture(file.ReadInt32(), file.ReadInt32(), file.ReadInt32());
        file.BaseStream.ReadExactly(MemoryMarshal.AsBytes(p.Data.AsSpan()));
        return p;
    }

    public void Write(string path)
    {
        using var file = new BinaryWriter(File.Create(path));
        file.Write(W);
        file.Write(H);
        file.Write(Channels);
        file.Write(MemoryMarshal.AsBytes(Data.AsSpan()));
    }

    /// <summary>반으로 줄이기. 네 점 가운데 가장 많은 재질만 평균하고, 결 각도는 반 바퀴가 같은 각도라 두 배로 늘려 섞는다.</summary>
    public Picture Half(int kind, int grain)
    {
        var o = new Picture(W / 2, H / 2, Channels);
        Parallel.For(0, o.H, y =>
        {
            for (int x = 0; x < o.W; x++)
            {
                int At(int k) => ((y * 2 + k / 2) * W + x * 2 + k % 2) * Channels;
                int best = 0, most = -1;
                for (int k = 0; k < 4; k++)
                {
                    int one = (int)Data[At(k) + kind], n = 0;
                    for (int m = 0; m < 4; m++)
                        if ((int)Data[At(m) + kind] == one) n++;
                    if (n > most || (n == most && one > best)) (most, best) = (n, one);
                }
                int to = (y * o.W + x) * Channels;
                float count = 0, cos = 0, sin = 0;
                for (int k = 0; k < 4; k++)
                {
                    int from = At(k);
                    if ((int)Data[from + kind] != best) continue;
                    count++;
                    for (int c = 0; c < Channels; c++) o.Data[to + c] += Data[from + c];
                    cos += MathF.Cos(2 * Data[from + grain]);
                    sin += MathF.Sin(2 * Data[from + grain]);
                }
                for (int c = 0; c < Channels; c++) o.Data[to + c] /= count;
                o.Data[to + kind] = best;
                o.Data[to + grain] = 0.5f * MathF.Atan2(sin, cos);
            }
        });
        return o;
    }

    /// <summary>물려받은 색(r g b 있음)을 반으로 줄이기. 네 점 가운데 둘 이상 있어야 있는 것으로 본다.</summary>
    public Picture HalfGiven()
    {
        var o = new Picture(W / 2, H / 2, 4);
        for (int y = 0; y < o.H; y++)
            for (int x = 0; x < o.W; x++)
            {
                int to = (y * o.W + x) * 4;
                float count = 0;
                for (int k = 0; k < 4; k++)
                {
                    int from = ((y * 2 + k / 2) * W + x * 2 + k % 2) * 4;
                    if (Data[from + 3] < 0.5f) continue;
                    count++;
                    for (int c = 0; c < 3; c++) o.Data[to + c] += Data[from + c];
                }
                if (count > 0)
                    for (int c = 0; c < 3; c++) o.Data[to + c] /= count;
                o.Data[to + 3] = count >= 2 ? 1 : 0;
            }
        return o;
    }
}
