namespace DiabloDefenceRemastered.Core.Art;

/// <summary>
/// 뼈 하나에 매달린 갑옷의 뒤쪽 윤곽(2026-12-28 사용자 "문지기 기사 망토가 갑옷에 파묻히는 것도"). 가로·세로 칸마다 가장 뒤로 나온 깊이를 적어 두고 망토를 그 밖으로 민다.
/// 마디(<see cref="KnightCapsule"/>)만으로는 등판의 모서리와 엉덩이 옆 갑옷이 천을 뚫고 나왔다.
/// </summary>
public sealed class KnightRelief
{
    private const float Cell = .16f, Slope = 1.3f, None = -1e3f;
    // 몸의 앞쪽으로 넘어온 천까지 등 뒤로 끌어내지는 않는다.
    private const float Front = -.8f;

    public readonly int Bone;
    private readonly int _w, _h;
    private readonly Vector2 _low;
    private readonly float[] _back;

    /// <param name="faces">뼈 기준의 세모들. 점 셋씩 이어져 있다.</param>
    public KnightRelief(int bone, ReadOnlySpan<Vector3> faces)
    {
        Bone = bone;
        Vector2 low = new(float.MaxValue), high = new(float.MinValue);
        foreach (var p in faces) (low, high) = (Vector2.Min(low, new(p.X, p.Z)), Vector2.Max(high, new(p.X, p.Z)));
        const int skirt = 6;                    // 갑옷 끝에서 비스듬히 내려가는 둘레
        _low = low - new Vector2(skirt * Cell);
        (_w, _h) = ((int)((high.X - low.X) / Cell) + 2 * skirt + 2, (int)((high.Y - low.Y) / Cell) + 2 * skirt + 2);
        var deep = new float[_w * _h];
        Array.Fill(deep, None);
        for (var i = 0; i + 2 < faces.Length; i += 3)
        {
            Vector3 a = faces[i], u = faces[i + 1] - a, v = faces[i + 2] - a;
            int n = Math.Max(1, (int)(MathF.Max(u.Length(), v.Length()) / (Cell * .6f)) + 1);
            for (var j = 0; j <= n; j++)
                for (var k = 0; k <= n - j; k++)
                {
                    var p = a + u * ((float)j / n) + v * ((float)k / n);
                    ref var d = ref deep[(int)((p.Z - _low.Y) / Cell + .5f) * _w + (int)((p.X - _low.X) / Cell + .5f)];
                    d = MathF.Max(d, p.Y);
                }
        }
        _back = new float[deep.Length];
        for (var z = 0; z < _h; z++)
            for (var x = 0; x < _w; x++)
            {
                float most = None;
                for (var j = Math.Max(0, z - skirt); j <= Math.Min(_h - 1, z + skirt); j++)
                    for (var i = Math.Max(0, x - skirt); i <= Math.Min(_w - 1, x + skirt); i++)
                        most = MathF.Max(most, deep[j * _w + i] - Slope * Cell * MathF.Sqrt((i - x) * (i - x) + (j - z) * (j - z)));
                _back[z * _w + x] = most;
            }
    }

    /// <summary>뼈 기준의 자리가 갑옷 속이면 뒤로 밀어낸다. <paramref name="gap"/> 은 갑옷에서 띄우는 거리다.</summary>
    public bool Push(ref Vector3 at, float gap)
    {
        if (at.Y < Front) return false;
        float x = (at.X - _low.X) / Cell, z = (at.Z - _low.Y) / Cell;
        int i = (int)MathF.Floor(x), j = (int)MathF.Floor(z);
        if (i < 0 || j < 0 || i + 1 >= _w || j + 1 >= _h) return false;
        int k = j * _w + i;
        float fx = x - i, fz = z - j;
        float back = float.Lerp(float.Lerp(_back[k], _back[k + 1], fx), float.Lerp(_back[k + _w], _back[k + _w + 1], fx), fz) + gap;
        if (at.Y >= back) return false;
        at.Y = back;
        return true;
    }
}
