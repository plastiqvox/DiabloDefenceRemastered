namespace DiabloDefenceRemastered.Rendering;

/// <summary>평면 여러 장으로 깎아 모난 돌을 만든다. 메테오 본체와 파편이 함께 써서 같은 돌에서 떨어져 나온 것처럼 보인다.</summary>
internal static class CutRock
{
    /// <summary>삼각형 꼭짓점. Edge = 면 가운데 0 .. 모서리 1, Core = 돌 안쪽이 드러난 면.</summary>
    internal readonly record struct Corner(Vector3 Pos, Vector3 Normal, float Edge, float Core);

    /// <summary>안쪽 = N·p ≤ D.</summary>
    internal readonly record struct Plane(Vector3 N, float D, float Core);

    /// <summary>평면마다 나머지 평면으로 다각형을 잘라 삼각형 부채로 넣는다. 다른 평면에 다 잘려 나간 면은 건너뛴다.</summary>
    public static void Carve(List<Plane> planes, List<Corner> corners, List<Vector3>? faces = null)
    {
        List<Vector3> polygon = [], next = [];
        for (var k = 0; k < planes.Count; k++)
        {
            var (n, d, core) = planes[k];
            var u = Vector3.Normalize(Vector3.Cross(n, MathF.Abs(n.Z) < 0.8f ? Vector3.UnitZ : Vector3.UnitX));
            var v = Vector3.Cross(n, u);
            polygon.Clear();
            polygon.AddRange([n * d + (u + v) * 4f, n * d + (v - u) * 4f, n * d - (u + v) * 4f, n * d + (u - v) * 4f]);
            for (var j = 0; j < planes.Count; j++)
            {
                if (j == k) continue;
                var (m, e, _) = planes[j];
                next.Clear();
                for (var i = 0; i < polygon.Count; i++)
                {
                    var a = polygon[i];
                    var b = polygon[(i + 1) % polygon.Count];
                    float da = Vector3.Dot(a, m) - e, db = Vector3.Dot(b, m) - e;
                    if (da <= 0f) next.Add(a);
                    if (da * db < 0f) next.Add(Vector3.Lerp(a, b, da / (da - db)));
                }
                (polygon, next) = (next, polygon);
            }
            if (polygon.Count < 3) continue;
            var middle = Vector3.Zero;
            foreach (var p in polygon) middle += p;
            middle /= polygon.Count;
            faces?.Add(n);
            for (var i = 0; i < polygon.Count; i++)
            {
                corners.Add(new Corner(middle, n, 0f, core));
                corners.Add(new Corner(polygon[i], n, 1f, core));
                corners.Add(new Corner(polygon[(i + 1) % polygon.Count], n, 1f, core));
            }
        }
    }
}
