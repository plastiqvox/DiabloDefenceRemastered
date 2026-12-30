// 원화 조각(본보기)의 붓질을 모형에 옮긴다: brush <본보기.f32> <가지 수>
// 표준 입력 한 줄이 칸 하나다: 대상|결과[|물려받은 색]. 칠이 끝날 때마다 ok 를 쓴다.
//
// 대상의 점마다 둘레 다섯 칸이 닮은 본보기 자리를 찾고(이웃의 답을 물려받고 가까운 곳을 흩뿌려 찾는다),
// 겹친 조각들의 색을 섞는다. 결 각도만큼 조각을 돌려 붓질이 팔다리를 따라 흐른다. 굵은 배율에서 고운 배율로 네 번 되풀이한다.
var threads = new ParallelOptions { MaxDegreeOfParallelism = int.Parse(args[1]) };
var samples = new Sample[Painter.Levels];
var sheet = Picture.Read(args[0]);
for (int level = 0; level < samples.Length; level++)
{
    samples[level] = new Sample(sheet);
    sheet = sheet.Half(Sample.Kind, Sample.Grain);
}
for (string? line; (line = Console.ReadLine()) is not null;)
{
    var files = line.Trim().Split('|');
    Painter.Paint(samples, files[0], files[1], files.Length > 2 ? files[2] : null, threads);
    Console.WriteLine("ok");
    Console.Out.Flush();
}

/// <summary>본보기 한 배율. 채널은 r g b 밝기순위 재질 결각도.</summary>
sealed class Sample
{
    public const int Channels = 6, Rank = 3, Kind = 4, Grain = 5;
    public readonly int W, H;
    public readonly float[] Data;
    public readonly byte[] Kinds;
    /// <summary>재질마다 쓸 수 있는 자리. 밝기 순위대로 늘어놓았다.</summary>
    public readonly int[][] Pools = new int[64][];
    public readonly int Filled;

    public Sample(Picture p)
    {
        (W, H, Data) = (p.W, p.H, p.Data);
        Kinds = new byte[W * H];
        for (int i = 0; i < Kinds.Length; i++) Kinds[i] = (byte)Data[i * Channels + Kind];
        Filled = Kinds.Count(k => k > 0);
        for (int k = 0; k < Pools.Length; k++)
            Pools[k] = k == 0 ? [] : [.. Enumerable.Range(0, Kinds.Length).Where(i => Kinds[i] == k).OrderBy(i => Data[i * Channels + Rank])];
    }
}
