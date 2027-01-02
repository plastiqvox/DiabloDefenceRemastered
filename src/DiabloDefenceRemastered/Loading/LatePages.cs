using System.Collections;
using Microsoft.Xna.Framework.Graphics;

namespace DiabloDefenceRemastered.Loading;

/// <summary>
/// 미리 올리지 않고 그릴 때 정하는 시트의 장들. 칸의 자리(메타)는 다른 시트처럼 바로 쓸 수 있다.
/// <paramref name="body"/> 가 있으면 그 3D 몸이 대신 보이는 시트이고, 없으면 입체 이펙트가 대신하는 평면 그림이다.
/// </summary>
internal sealed class LatePages(string? body, IReadOnlyList<string> files, Func<string?, string, Texture2D> page) : IReadOnlyList<Texture2D>
{
    public string? Body => body;
    public IReadOnlyList<string> Files => files;
    public int Count => files.Count;
    public Texture2D this[int index] => page(body, files[index]);

    public IEnumerator<Texture2D> GetEnumerator()
    {
        for (var i = 0; i < Count; i++) yield return this[i];
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
