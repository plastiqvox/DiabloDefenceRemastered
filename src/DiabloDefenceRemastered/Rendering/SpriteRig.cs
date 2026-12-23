using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Assets;
using DiabloDefenceRemastered.Loading;
using Microsoft.Xna.Framework.Graphics;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 2D 유닛에 3D를 붙이는 자리(<see cref="SocketMap"/>)를 실제로 그린 칸에서 찾는다(2026-12-23).
/// 텍스처와 원본 사각형으로 찾으므로 어떤 동작 시트가 골랐는지 몰라도 되고, 시트를 더할 때 그리는 코드를 고치지 않는다.
/// </summary>
internal sealed class SpriteRig(SocketMap map)
{
    /// <param name="Point">발에서 잰 월드 px. 적 배율 1.</param>
    /// <param name="Column">그 칸이 그려진 방향(8방향 열).</param>
    /// <param name="Cell">칸의 번호. 그림이 다음 장으로 넘어간 순간을 안다.</param>
    public readonly record struct Socket(Vector2 Point, int Column, int Cell);

    private readonly Dictionary<(Texture2D Texture, int X, int Y), Socket> _cells = [];
    private readonly HashSet<Texture2D> _known = [];

    /// <summary>그 자리의 그림에서 뽑은 살색. 어두운 골 → 밝은 살.</summary>
    public IReadOnlyList<int[]> Flesh => map.Flesh;

    public static SpriteRig? Load(string assetRoot, string unit, IAppLog log)
    {
        var path = Path.Combine(assetRoot, "own", "rigs", unit + ".json");
        try
        {
            return new SpriteRig(SocketMap.Read(path));
        }
        catch (Exception e)
        {
            log.Info($"RIG unit={unit} off reason=\"{e.Message}\"");
            return null;
        }
    }

    /// <summary>방금 고른 칸의 자리. 자리를 찍지 않은 그림이면 거짓.</summary>
    public bool TryFind(ArtServices art, SpriteSetDef set, string variant, Texture2D texture, RectI src, out Socket socket)
    {
        // 그림을 다시 읽으면 텍스처가 바뀐다. 처음 보는 텍스처일 때만 표를 다시 만든다.
        if (!_known.Contains(texture)) Build(art, set, variant, texture);
        return _cells.TryGetValue((texture, src.X0, src.Y0), out socket);
    }

    private void Build(ArtServices art, SpriteSetDef set, string variant, Texture2D texture)
    {
        _cells.Clear();
        _known.Clear();
        _known.Add(texture);
        int cell = 0;
        foreach (var sheet in map.Sheets)
        {
            if (sheet.Action.Length == 0)
            {
                if (art.Store.Peek(sheet.File) is not { } page) { cell += sheet.Poses; continue; }
                _known.Add(page);
                for (int i = 0; i < sheet.Poses * 8; i++)
                {
                    var (x, y) = sheet.CellAt(i / 8, i % 8);
                    _cells[(page, x, y)] = At(sheet, i, cell);
                }
            }
            else
            {
                bool clip = false;
                foreach (var kind in Enum.GetValues<ClipKind>())
                {
                    if (set.Clips.Get(kind)?.Sprite.Def is not { } sprite || sprite.Action != sheet.Action || SpriteMeta.MetaFile(sprite.File) != SpriteMeta.MetaFile(sheet.File)) continue;
                    clip = true;
                    if (!art.TryGetSprite(sprite, variant, out var handle)) continue;
                    foreach (var page in handle.Pages) _known.Add(page);
                    for (int i = 0; i < sheet.Poses * 8; i++)
                        if (art.Source(sprite, handle, i % 8, i / 8 + 1, out int page, out var src, out _, Vector2.Zero, 1f))
                            _cells[(handle.Pages[page], src.X0, src.Y0)] = At(sheet, i, cell);
                }
                // 클립이 아닌 묶음(전투 자세 시트)은 메타에서 바로 읽는다.
                if (!clip && art.Store.Meta(SpriteMeta.MetaFile(sheet.File)) is { } meta && meta.Actions.TryGetValue(sheet.Action, out var action) && action.Frames == sheet.Poses)
                    for (int i = 0; i < sheet.Poses * 8; i++)
                    {
                        var r = action.Rect(i % 8, i / 8 + 1);
                        if (art.Store.Peek(SpriteMeta.PageFile(sheet.File, r.Page)) is not { } page) continue;
                        _known.Add(page);
                        _cells[(page, r.X, r.Y)] = At(sheet, i, cell);
                    }
            }
            cell += sheet.Poses;
        }

        static Socket At(SocketSheet sheet, int slot, int cell) =>
            new(new Vector2(sheet.Points[slot * 2], sheet.Points[slot * 2 + 1]), slot % 8, cell + slot / 8);
    }
}
