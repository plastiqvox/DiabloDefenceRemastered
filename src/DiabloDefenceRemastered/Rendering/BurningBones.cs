using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;
using V3 = Microsoft.Xna.Framework.Vector3;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>불타는 해골의 자폭 전용. 불꽃과 수명을 분리하고 전투 틱으로 낙하와 회전을 재생한다.</summary>
internal sealed class BurningBones : IDisposable
{
    private const int Count = 16;
    private const float Gravity = 930f;
    private enum Shape { Skull, Long, Rib, Broken, Chip }
    private readonly record struct Piece(Shape Shape, int Tick, Vector2 Origin, Vector2 Travel,
        float Radius, float Lift, float Flight, float Bounce, float Spin, V3 Axis, float Yaw, float Life);
    private readonly Piece[] _pieces = new Piece[Count * 8];
    private int _next, _count;
    private readonly List<(Piece Piece, float Age, Vector2 At, float Height, float Alpha)> _visible = new(Count * 2);
    private RoomMesh? _mesh;
    private Effect? _shader;

    public void Load(GraphicsDevice device, string root, IAppLog log)
    {
        try
        {
            _shader = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "BurningBones.mgfxo")));
            _mesh = RoomMesh.Load(device, Path.Combine(root, "own", "effects", "burning_dead", "bones.r3d"), root);
            foreach (var shape in Enum.GetValues<Shape>())
                if (!string.Equals(_mesh.Parts[(int)shape].Name, shape.ToString(), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException($"bones.r3d: {shape}");
        }
        catch (Exception e)
        {
            Dispose();
            log.Info($"BURNING_BONES off reason=\"{e.Message}\"");
        }
    }

    public void Clear() => _next = _count = 0;

    public void Burst(in FxEvent e, ArenaGrid arena)
    {
        if (_mesh is null) return;
        var seed = StableHash.Of((uint)e.Tick, BitConverter.SingleToUInt32Bits(e.Pos.X), BitConverter.SingleToUInt32Bits(e.Pos.Y));
        var start = StableHash.ToUnit(seed) * MathF.Tau;
        for (uint i = 0; i < Count; i++)
        {
            float R(uint salt) => StableHash.ToUnit(StableHash.Of(seed, i, salt));
            var shape = i switch { 0 => Shape.Skull, 1 or 5 => Shape.Long, 3 or 7 => Shape.Broken, < 8 => Shape.Rib, _ => Shape.Chip };
            var chip = shape == Shape.Chip;
            var skull = shape == Shape.Skull;
            var radius = shape switch
            {
                Shape.Skull => 5.7f, Shape.Long => 9.6f, Shape.Rib => 9f, Shape.Broken => 6f, _ => 1.8f + R(0) * 2f
            };
            var angle = start + (i % 8 + R(1) * .66f + (chip ? .5f : 0f)) * MathF.Tau / 8;
            var dir = new Vector2(MathF.Cos(angle), .5f * MathF.Sin(angle));
            // 벽과 석관을 넘지 않도록 반동까지 포함한 이동 거리를 미리 줄인다.
            var distance = e.Radius * (1.02f + R(2) * .88f + (chip ? .28f : 0f));
            for (var d = 5f; d <= distance + radius; d += 5f)
            {
                var cell = arena.Iso.CellOf(e.Pos + dir * d);
                if (arena.IsWalkable(cell.X, cell.Y)) continue;
                distance = MathF.Max(0f, d - radius - 5f);
                break;
            }
            var lift = skull ? 46f : 21f + R(3) * 16f;
            var speed = skull ? 248f : chip ? 45f + R(4) * 172f : 115f + R(4) * 129f;
            var landingSpeed = MathF.Sqrt(speed * speed + 2f * Gravity * lift);
            var flight = (speed + landingSpeed) / Gravity;
            var bounce = 2f * landingSpeed / Gravity * (chip ? .18f : .23f + R(5) * .12f);
            var axis = V3.Normalize(new V3(R(6) - .5f, .38f + R(7), R(8) - .5f));
            var spin = (i % 2 == 0 ? 1f : -1f) * (skull ? 10f : 12f + 14f * R(9));
            var yaw = skull ? 2.36f + (R(10) - .5f) * 1.4f : R(10) * MathF.Tau;
            var life = flight + bounce + (chip ? .28f : .79f) + .27f * R(11);
            _pieces[_next] = new(shape, e.Tick, e.Pos, dir * distance, radius, lift, flight, bounce, spin, axis, yaw, life);
            _next = (_next + 1) % _pieces.Length;
            _count = Math.Min(_count + 1, _pieces.Length);
        }
    }

    private void Collect(WorldFrame f, float interpolation)
    {
        _visible.Clear();
        var view = f.View.Inflate(160);
        for (var i = 1; i <= _count; i++)
        {
            ref readonly var b = ref _pieces[(_next + _pieces.Length - i) % _pieces.Length];
            var age = (f.StageTick - b.Tick + interpolation) * World.Dt;
            if (age > 2.2f) { _count = i - 1; break; }
            if (age < 0 || age >= b.Life || !view.Contains(b.Origin)) continue;
            var t = Math.Min(age, b.Flight);
            var hop = Math.Clamp(age - b.Flight, 0f, b.Bounce);
            var height = b.Lift * (1f - t / b.Flight) + .5f * Gravity * (t * (b.Flight - t) + hop * (b.Bounce - hop));
            var travel = (t + hop * .44f) / (b.Flight + b.Bounce * .44f);
            var at = b.Origin + b.Travel * travel;
            var alpha = Math.Clamp((b.Life - age) / .34f, 0f, 1f) * Math.Min(1f, age * 36f);
            if (f.Fog) alpha *= FogMath.PosAlpha(f.World.Visibility, at, f.StageTick, f.HeroDraw);
            if (alpha > 0f) _visible.Add((b, age, at, height, alpha));
        }
    }

    public void Draw(SpriteBatch batch, Primitives prim, WorldFrame f, float interpolation, Matrix world, Int2 size,
                     RoomMesh? room, Texture2D? ground, Effect? noShadow)
    {
        if (_count == 0 || _shader is null || _mesh is null || f.World.Arena is not { } arena) return;
        Collect(f, interpolation);
        if (_visible.Count == 0) return;
        var dot = prim.Light;
        var center = new XnaVector2(dot.Width, dot.Height) * .5f;
        batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp,
            room is null ? DepthStencilState.None : DepthStencilState.DepthRead, RasterizerState.CullNone, noShadow, world);
        foreach (var (b, age, at, h, alpha) in _visible)
        {
            var scale = (b.Radius * 3.6f + h * .11f) / dot.Width;
            var depth = Math.Clamp(at.Y / 4096f, .0001f, 1f);
            batch.Draw(dot, at.ToXna(), null, Color.Black * (alpha * .8f / (1f + h * .09f)), 0f,
                center, new XnaVector2(scale, scale * .45f), SpriteEffects.None, depth);
            // 착지할 때만 첫 접점에 타다 남은 재를 턴다.
            var dust = (age - b.Flight) / .23f;
            if (b.Shape != Shape.Chip && dust is >= 0 and < 1)
            {
                var hit = b.Origin + b.Travel * (b.Flight / (b.Flight + b.Bounce * .44f));
                var sizePx = b.Radius * (1.8f + 2f * dust);
                batch.Draw(dot, (hit - Vector2.UnitY * (dust * 7f)).ToXna(), null,
                    new Color(180, 143, 107) * (.39f * (1 - dust) * alpha), 0f, center,
                    new XnaVector2(sizePx, sizePx * .53f) / dot.Width, SpriteEffects.None, depth);
            }
        }
        batch.End();

        var device = batch.GraphicsDevice;
        var p = _shader.Parameters;
        var iso = arena.Iso;
        p["ToClip"].SetValue(world * Matrix.CreateOrthographicOffCenter(0, size.X, size.Y, 0, 0, -1));
        p["Iso"].SetValue(new XnaVector2(iso.N, iso.H + 16));
        p["Camera"].SetValue(f.Camera.ToXna());
        p["ViewSize"].SetValue(f.World.ViewSize.ToXna());
        p["Ground"].SetValue(ground ?? prim.Pixel);
        p["Occlude"].SetValue(ground is null ? 0f : 1f);
        // 바닥의 뼈 더미와 같은 질감을 빌린다.
        p["BoneSurface"].SetValue(room?.Parts.FirstOrDefault(part => part.Name is "loose_bones" or "bone_stack" or "front_bones")?.Diffuse ?? prim.Pixel);
        device.BlendState = BlendState.AlphaBlend;
        device.DepthStencilState = DepthStencilState.Default;
        device.RasterizerState = RasterizerState.CullNone;
        foreach (var (b, age, at, h, alpha) in _visible)
        {
            // 바닥에 눕는 자세에서 거꾸로 회전량을 적분한다. 첫 충돌 때 회전 속도도 함께 줄어든다.
            var remaining = Math.Max(0, b.Flight - age) + .44f * Math.Clamp(b.Flight + b.Bounce - age, 0f, b.Bounce);
            var rot = Matrix.CreateFromAxisAngle(b.Axis, remaining * b.Spin) * Matrix.CreateRotationZ(b.Yaw);
            if (b.Shape == Shape.Skull) rot = Matrix.CreateRotationX(-.32f) * rot;
            var rest = b.Shape switch { Shape.Skull => .94f, Shape.Rib => .11f, Shape.Chip => .31f, _ => .17f };
            var lift = h + .87f * b.Radius * Math.Max(rest, MathF.Abs(rot.M13)) + .6f;
            var pos = IceShardMesh.ToIso(iso, at, lift);
            var model = Matrix.CreateScale(b.Radius / MeteorRockMesh.PxPerIsoUnit) * rot * Matrix.CreateTranslation(pos.X, pos.Y, pos.Z);
            p["Model"].SetValue(model);
            p["HeatAlpha"].SetValue(new XnaVector2(Math.Max(0f, 1f - age / .72f), alpha));
            var part = _mesh.Parts[(int)b.Shape];
            device.SetVertexBuffer(part.Vertices);
            device.Indices = part.Indices;
            _shader.CurrentTechnique.Passes[0].Apply();
            device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, part.Triangles);
        }
        device.SetVertexBuffer(null);
        device.Indices = null;
        p["BoneSurface"].SetValue(prim.Pixel);
        p["Ground"].SetValue(prim.Pixel);
    }

    public void Dispose()
    {
        _mesh?.Dispose();
        _shader?.Dispose();
        _mesh = null;
        _shader = null;
    }
}
