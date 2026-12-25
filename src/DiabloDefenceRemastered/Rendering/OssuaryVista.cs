using DiabloDefenceRemastered.Loading;
using Microsoft.Xna.Framework.Graphics;
using XnaVector4 = Microsoft.Xna.Framework.Vector4;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>납골당 바깥 원경. 방 안의 이동과 시야 판정에는 관여하지 않는다.</summary>
public readonly record struct OssuaryVista(Texture2D Texture, Texture2D Stone, XnaVector4 Edge, XnaVector4 UV, float Time)
{
    internal const string Gallery = "own/r3d/gallery.png", Chasm = "own/r3d/chasm.png", Court = "own/r3d/court.png";

    internal static string? FileFor(int floor) => floor switch
    {
        1 => Gallery, 2 => Chasm, 3 or 4 => Court, _ => null
    };

    internal static OssuaryVista? Prepare(WorldFrame frame, IsoMath iso, ArtServices art, float time)
    {
        if (frame.World.Room is not { Plan.Act: 1 } room) return null;
        var plan = room.Plan;
        var file = FileFor(plan.Def.Floor);
        if (file is null || art.Store.Peek(file) is not { } image || art.FrontStone is not { } stone) return null;
        var (width, alignY) = file switch
        {
            Gallery => (1.14f, 0.85f),
            Chasm => (1.24f, 0.10f),
            _ => (1.18f, 0f)
        };
        var view = frame.World.ViewSize;
        var size = new Vector2(image.Width, image.Height) * Math.Max(view.X * width / image.Width, view.Y / image.Height);
        var travel = Vector2.Max(Vector2.One, iso.BoxSize - view);
        // 원경은 두 축에 같은 시차를 준다. 남는 여백으로 석관과 왕 석상의 높이를 맞춘다.
        var margin = size - view;
        var pan = Math.Clamp(Math.Min(margin.X / travel.X, margin.Y / travel.Y), 0f, 0.14f);
        var origin = (margin - travel * pan) * new Vector2(0.5f, alignY)
            + Vector2.Clamp(frame.Camera, Vector2.Zero, travel) * pan;
        // 매달린 석관을 왼쪽 구슬과 겹치지 않게 오른쪽에 둔다.
        if (file == Chasm || plan.Mirrored)
        {
            origin.X = size.X - origin.X;
            view.X = -view.X;
        }
        // export_room.py의 바닥 범위(-0.5 ~ N - 1.85)에 석벽을 맞춘다.
        float half = (iso.N - 1.35f) * IsoMath.HalfWidth;
        var edge = new XnaVector4(frame.Camera.X - iso.N * IsoMath.HalfWidth, frame.Camera.Y - iso.H, half, 0f);
        return new OssuaryVista(image, stone, edge, new XnaVector4(origin.X / size.X, origin.Y / size.Y,
            view.X / size.X, view.Y / size.Y), time);
    }
}
