using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Map;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Vertex = Microsoft.Xna.Framework.Graphics.VertexPositionColorTexture;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>방마다 한 번 배치한다. 거미줄은 양쪽 고정점을 유지하고 가운데 실만 충격에 휜다.</summary>
internal sealed class OssuaryDetails : IDisposable
{
    private Vertex[] _webs = [], _bones = [];
    private Vertex[] _silkMesh = [];
    private Texture2D? _silk, _ivory;
    private bool _loaded;
    public string Summary => $"webs={_webs.Length / 6} bones={_bones.Length / 6}";

    public void Setup(ArenaGrid grid, IReadOnlyList<XnaVector3>? torches)
    {
        _webs = _bones = [];
        if (torches is null || !grid.Map.Id.StartsWith("cathedral_", StringComparison.Ordinal)) return;
        var rng = new Random(unchecked((int)StableHash.Of(grid.Map.Id)));
        var iso = grid.Iso;
        var mid = (grid.Size - 1) * 0.5f;
        var webs = new List<Vertex>();
        var bones = new List<Vertex>();
        var scattered = new List<(Vector2 Pos, int Tile)>();

        void Scatter(int x, int y)
        {
            // 문에서 중앙으로 이어지는 통로와 문장은 비워 둔다.
            if (!grid.IsWalkable(x, y) || MathF.Abs(x - mid) < 2.5f || MathF.Abs(y - mid) < 2.5f) return;
            var pos = iso.CellCenter(x, y) + new Vector2(rng.Next(-7, 8), rng.Next(-3, 4));
            var tile = rng.Next(4);
            foreach (var other in scattered)
            {
                var spacing = tile == other.Tile ? 275f : 88f;
                if (Vector2.DistanceSquared(other.Pos, pos) < spacing * spacing) return;
            }
            scattered.Add((pos, tile));
            var size = rng.Next(28, 42);
            var angle = rng.NextSingle() * 0.8f - 0.4f;
            var across = new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * size;
            var down = new Vector2(-across.Y, across.X) * 0.86f;
            var uv = new XnaVector2(tile % 2, tile / 2) * 0.5f;
            var corner = pos - (across + down) * 0.5f;
            Quad(bones, corner, across, down, 0f, 0f, uv, 0.5f, rng.Next(2) == 0, Color.White * 0.94f);
        }

        // export_room.py의 뒤 벽기둥 간격은 세 칸이다. 아치나 출입문을 가로지르지 않는 구간만 고른다.
        foreach (var tip in torches)
        {
            if (MathF.Min(tip.X, tip.Y) >= 1.5f) continue;
            var alongX = tip.Y < 1.5f;
            var t = MathF.Max(tip.X, tip.Y);
            var step = t < mid ? 1f : -1f;
            if (MathF.Abs(t + step * 3f - mid) < 5f) continue;
            Vector2 Anchor(float at) => iso.ToWorld(alongX ? new(at, 0.48f) : new(0.48f, at));
            var a = Anchor(t + step * 0.16f);
            var b = Anchor(t + step * 2.84f);
            var lift = rng.Next(100, 114);
            var height = rng.Next(45, 71);
            Quad(webs, a - Vector2.UnitY * lift, b - a, Vector2.UnitY * height,
                lift, lift - height, XnaVector2.Zero, 1f, rng.Next(2) == 0, new Color(217, 219, 223) * 0.77f);
            var baseTile = (int)MathF.Round(t + step);
            Scatter(alongX ? baseTile : 2, alongX ? 2 : baseTile);
        }

        // 석관, 기둥, 벽 옆의 빈 칸에만 놓는다. 같은 맵에서는 카메라와 무관하게 자리가 고정된다.
        for (var i = 0; i < 600 && scattered.Count < grid.Size * 2 / 3; i++)
        {
            var x = rng.Next(1, grid.Size - 2);
            var y = rng.Next(1, grid.Size - 2);
            if (grid.BlocksWalk(x - 1, y) || grid.BlocksWalk(x, y - 1) ||
                grid.BlocksWalk(x + 1, y) || grid.BlocksWalk(x, y + 1)) Scatter(x, y);
        }
        _webs = webs.ToArray();
        _silkMesh = new Vertex[_webs.Length * 4];
        _bones = bones.ToArray();
    }

    // 네 꼭짓점의 바닥 y를 따로 넘긴다. 기울어진 벽을 따라 붙은 실과 바닥 파편이 기둥 뒤에서 잘리도록 한다.
    private static void Quad(List<Vertex> dest, Vector2 origin, Vector2 across, Vector2 down, float top, float bottom,
                             XnaVector2 uv, float span, bool mirror, Color tint)
    {
        Vertex At(Vector2 p, float lift, float u, float v) =>
            new(new XnaVector3(p.X, p.Y, (p.Y + lift + 0.6f) / 4096f), tint, uv + new XnaVector2(mirror ? 1f - u : u, v) * span);
        var a = At(origin, top, 0, 0);
        var b = At(origin + across, top, 1, 0);
        var c = At(origin + down, bottom, 0, 1);
        var d = At(origin + down + across, bottom, 1, 1);
        dest.Add(a); dest.Add(b); dest.Add(c);
        dest.Add(c); dest.Add(b); dest.Add(d);
    }

    private void BendSilk(RoomReactions reactions, float time)
    {
        for (var i = 0; i < _webs.Length; i += 6)
        {
            var mid = (_webs[i].Position + _webs[i + 1].Position) * 0.5f;
            var gust = reactions.Gust(new Vector2(mid.X, mid.Z * 4096f), time);
            Vertex At(int row, float u)
            {
                var a = _webs[i + row];
                var b = _webs[i + (row == 0 ? 1 : 5)];
                var p = XnaVector3.Lerp(a.Position, b.Position, u);
                var flex = u * (1f - u) * (row == 0 ? 12f : 44f);
                p.X += gust.X * flex;
                p.Y += (gust.Y * 0.6f - MathF.Abs(gust.X) * 0.25f) * flex;
                return new Vertex(p, a.Color, XnaVector2.Lerp(a.TextureCoordinate, b.TextureCoordinate, u));
            }
            for (var j = 0; j < 4; j++)
            {
                var k = i * 4 + j * 6;
                _silkMesh[k] = At(0, j * 0.25f);
                _silkMesh[k + 1] = _silkMesh[k + 4] = At(0, (j + 1) * 0.25f);
                _silkMesh[k + 2] = _silkMesh[k + 3] = At(2, j * 0.25f);
                _silkMesh[k + 5] = At(2, (j + 1) * 0.25f);
            }
        }
    }

    public void Draw(GraphicsDevice device, string assetRoot, Effect effect, DepthStencilState depth, RoomReactions reactions, float time)
    {
        if (_webs.Length == 0 && _bones.Length == 0) return;
        if (!_loaded)
        {
            _ivory = Load("ossuary_bones.png");
            _silk = Load("ossuary_web.png");
            _loaded = true;
        }
        device.BlendState = BlendState.AlphaBlend;
        device.DepthStencilState = depth;
        device.RasterizerState = RasterizerState.CullNone;
        device.SamplerStates[0] = SamplerState.LinearClamp;
        DrawLayer(_bones, _ivory);
        if (reactions.HasGust) BendSilk(reactions, time);
        DrawLayer(reactions.HasGust ? _silkMesh : _webs, _silk);

        Texture2D? Load(string file)
        {
            var path = Path.Combine(assetRoot, "own", "objects", file);
            return File.Exists(path) ? RoomMesh.LoadMipmapped(device, path) : null;
        }

        void DrawLayer(Vertex[] vertices, Texture2D? texture)
        {
            if (vertices.Length == 0 || texture is null) return;
            effect.Parameters["SpriteTexture"]?.SetValue(texture);
            foreach (var pass in effect.CurrentTechnique.Passes)
            {
                pass.Apply();
                device.DrawUserPrimitives(PrimitiveType.TriangleList, vertices, 0, vertices.Length / 3);
            }
        }
    }

    public void Dispose()
    {
        _ivory?.Dispose();
        _silk?.Dispose();
    }
}
