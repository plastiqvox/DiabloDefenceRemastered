using System.Runtime.InteropServices;
using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using DiabloDefenceRemastered.Core.Sim.Projectiles;
using Microsoft.Xna.Framework.Graphics;
using Matrix = Microsoft.Xna.Framework.Matrix;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 아르켄 3타의 파장. 석판이 물마루를 타고 솟았다 내려앉고, 자리와 벽에 끊긴 쪽은 판정(<see cref="ShockRing"/>)을 그대로 읽는다.
/// 지팡이를 치켜든 동안에는 왕 둘레의 석판이 들썩인다. 3타가 균열인지 파장인지는 이 전조와 달아오른 구슬로 읽힌다.
/// </summary>
internal sealed class ShockRingArt : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Vertex(Vector2 at) : IVertexType
    {
        public XnaVector2 Position = new(at.X, at.Y);
        private static readonly VertexDeclaration Declaration = new(new VertexElement(0, VertexElementFormat.Vector2, VertexElementUsage.Position, 0));
        readonly VertexDeclaration IVertexType.VertexDeclaration => Declaration;
    }

    private sealed class Ring
    {
        public required EntityId Id;
        public required CarriedLightDef? Light;
        public required Texture2D Reach;
        public Vector2 From;
        public float Speed, Range, Seed, Radius, Seen, Last;
        public float[] Lanes = [];
        public bool Moving, Ember;
    }

    private const float Afoot = BladeWave.Sole, Settle = .5f;
    private const int Around = 96;

    private readonly Effect _fx;
    private readonly List<Ring> _rings = [];
    private readonly Vertex[] _band = new Vertex[(Around + 1) * 2], _disc = new Vertex[Around + 2];
    private readonly int[] _bandIndex = new int[Around * 6], _discIndex = new int[Around * 3];
    private Vector2 _stirAt, _orb;
    private float _stir, _stirRange, _orbHeight;

    public ShockRingArt(GraphicsDevice device, Texture3D noise)
    {
        _fx = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "ShockRing.mgfxo")));
        _fx.Parameters["NoiseVolume"].SetValue(noise);
        for (int i = 0; i < Around; i++)
        {
            int a = i * 2;
            ((int[])[a, a + 1, a + 2, a + 2, a + 1, a + 3]).CopyTo(_bandIndex, i * 6);
            ((int[])[0, i + 1, i + 2]).CopyTo(_discIndex, i * 3);
        }
        // 첫 파장에서 화면이 멈칫하지 않게 셰이더를 미리 번역시킨다(BladeWaveArt 와 같다).
        foreach (var technique in _fx.Techniques)
        {
            technique.Passes[0].Apply();
            device.DrawUserPrimitives(PrimitiveType.TriangleList, new Vertex[3], 0, 1);
        }
    }

    public void Clear()
    {
        foreach (var r in _rings) r.Reach.Dispose();
        _rings.Clear();
        _stir = 0f;
    }

    public void Update(WorldFrame f, float interpolation, MeteorArt? stones, GraphicsDevice device)
    {
        float time = (f.StageTick + interpolation) * World.Dt;
        foreach (var r in _rings) r.Moving = false;
        foreach (var p in f.World.Projectiles.Items)
        {
            if (p.Removed || p.Def.Wave is not { Ring: true } || p.WaveLanes is not { } lanes) continue;
            var ring = _rings.Find(r => r.Id == p.Id);
            if (ring is null)
            {
                float range = p.Def.Range ?? 1f;
                ring = new Ring { Id = p.Id, Light = p.Def.Light, Reach = LaneTexture(device, lanes, range), From = p.WaveFrom, Speed = p.Speed, Range = range,
                    Lanes = [.. lanes], Seed = BladeWave.Seed(p), Ember = p.Def.Wave.Ember };
                _rings.Add(ring);
                stones?.AddRing(ring.From, ring.Lanes, range, ring.Speed, p.SpawnTick, StableHash.Of(p.Id.Key, (uint)p.SpawnTick), f.World.Arena);
            }
            ring.Radius = ring.Last = Vector2.Distance(ring.From, Vector2.Lerp(p.PrevPos, p.Pos, interpolation));
            ring.Seen = time;
            ring.Moving = true;
        }
        for (int i = _rings.Count - 1; i >= 0; i--)
        {
            var r = _rings[i];
            if (r.Moving) continue;
            float since = time - r.Seen;
            r.Radius = r.Last + r.Speed * since;   // 뒤따르는 석판과 먼지가 마저 가라앉는다
            if (since is >= 0f and <= Settle) continue;
            r.Reach.Dispose();
            _rings.RemoveAt(i);
        }
        Raise(f, interpolation);
    }

    // 3타를 파장으로 젖히는 동안. 들썩이는 석판의 범위가 파장이 닿을 범위다. 찍는 순간 떨어지고 그 자리에서 파장이 떠난다.
    private void Raise(WorldFrame f, float interpolation)
    {
        _stir = 0f;
        foreach (var e in f.World.Enemies.Items)
        {
            float heat = Gather(e, interpolation, out float t);
            if (heat <= 0f) continue;
            var king = Vector2.Lerp(e.PrevPos, e.Pos, interpolation);
            _stir = t < RoyalStaff.Third ? heat : 0f;
            _stirRange = BossWarningArt.Current(e)?.Actions is [RoyalCombo combo] ? combo.RingRange : 0f;
            _stirAt = RoyalStaff.Impact(king, e.Def.Scale, e.Action.Dir) - new Vector2(0f, Afoot);
            var orb = RoyalStaff.At(t, e.Action.Dir, RoyalStaff.Frame(t)).OrbFloor * (e.Def.Scale * .5f);
            (_orb, _orbHeight) = (king + new Vector2(orb.X, orb.Y), orb.Z / .8660254f);
            return;
        }
    }

    /// <summary>파장으로 끝낼 지팡이에 모인 기운(0~1). 젖히는 동안 차오르고 찍은 뒤 금세 식는다.</summary>
    public static float Gather(Enemy e, float interpolation, out float t)
    {
        t = 0f;
        if (!RoyalCombo.Rings(e.Action) || BossWarningArt.Current(e)?.Actions is not [RoyalCombo]) return 0f;
        t = RoyalStaff.Clock(e.Action, 0f, (1f - interpolation) * World.Dt);
        const float start = RoyalStaff.Second + RoyalStaff.Turnover;
        float u = Math.Clamp((t - start) / .42f, 0f, 1f);
        return t < RoyalStaff.Third ? u * u * (3f - 2f * u) : MathF.Exp(-(t - RoyalStaff.Third) / .16f);
    }

    private static Texture2D LaneTexture(GraphicsDevice device, float[] lanes, float range)
    {
        var texture = new Texture2D(device, lanes.Length, 1, false, SurfaceFormat.Color);
        var texels = new Microsoft.Xna.Framework.Color[lanes.Length];
        for (int i = 0; i < lanes.Length; i++) texels[i] = new(Math.Clamp(lanes[i] / range, 0f, 1f), 0f, 0f, 1f);
        texture.SetData(texels);
        return texture;
    }

    public void AddLights(WorldFrame f)
    {
        if (_stir > .05f)
        {
            var red = new Rgb(255, 62, 44);
            f.ShortLights.Add(new PointLight(_orb, 118f, red, .62f * _stir, _orbHeight));
            f.ShortLights.Add(new PointLight(_stirAt, 132f, red, .26f * _stir, 10f));
        }
        const int count = 10;
        foreach (var r in _rings)
        {
            if (r.Light is not { } light) continue;
            // 처음에는 빛들이 한데 모이므로 줄인다.
            float far = Math.Clamp((r.Range + 40f - r.Radius) / 90f, 0f, 1f) * Math.Clamp((r.Radius - 20f) / 210f, 0f, 1f);
            if (far < .02f) continue;
            for (int i = 0; i < count; i++)
            {
                var (sin, cos) = MathF.SinCos((i + r.Seed) * MathF.Tau / count);
                var way = new Vector2(cos, sin);
                if (r.Radius > ShockRing.Reach(r.Lanes, way)) continue;
                f.ShortLights.Add(new PointLight(r.From + new Vector2(cos, sin * .5f) * MathF.Max(0f, r.Radius - 8f), light.Radius, light.Color, light.Intensity * far, light.Height));
            }
        }
    }

    public bool Busy => _rings.Count > 0 || _stir > .01f;

    /// <summary>그릴 때마다 바뀐 바닥 그림을 받는다. <paramref name="copy"/> 는 주어진 화면 월드 영역의 지금 그림을 떠 준다.</summary>
    public void DrawFloor(GraphicsDevice device, Matrix world, Int2 size, Texture2D ground, Vector2 camera, Vector2 viewSize, float time, Func<RectF, Texture2D> copy)
    {
        Setup(world, size, ground, camera, viewSize, time);
        foreach (var r in _rings)
        {
            Aim(r);
            _fx.Parameters["Stir"].SetValue(XnaVector3.Zero);
            Band(r, 175f, 24f, 40f);
            _fx.Parameters["SceneTexture"].SetValue(copy(Bounds(_band)));
            Draw(device, "Heave", _band, _bandIndex);
        }
        if (_stir <= .01f) return;
        _fx.Parameters["Head"].SetValue(0f);
        _fx.Parameters["Tinder"].SetValue(0f);
        _fx.Parameters["Center"].SetValue(_stirAt.ToXna());
        _fx.Parameters["StirReach"].SetValue(_stirRange);
        _fx.Parameters["Stir"].SetValue(new XnaVector3(_stirAt.X, _stirAt.Y, _stir));
        _disc[0] = new(_stirAt);
        for (int i = 0; i <= Around; i++) _disc[i + 1] = new(Round(_stirAt, _stirRange + 16f, i));
        _fx.Parameters["SceneTexture"].SetValue(copy(Bounds(_disc)));
        Draw(device, "Heave", _disc, _discIndex);
    }

    public void DrawAir(GraphicsDevice device, Matrix world, Int2 size, Texture2D ground, Vector2 camera, Vector2 viewSize, float time)
    {
        if (_rings.Count == 0) return;
        Setup(world, size, ground, camera, viewSize, time);
        foreach (var r in _rings)
        {
            Aim(r);
            Band(r, r.Speed * .62f, 12f, 88f);
            Draw(device, "Dust", _band, _bandIndex);
        }
    }

    private void Setup(Matrix world, Int2 size, Texture2D ground, Vector2 camera, Vector2 viewSize, float time)
    {
        var p = _fx.Parameters;
        p["MatrixTransform"].SetValue(world * Matrix.CreateOrthographicOffCenter(0, size.X, size.Y, 0, 0, -1));
        p["Camera"].SetValue(camera.ToXna());
        p["ViewSize"].SetValue(viewSize.ToXna());
        p["GroundTexture"].SetValue(ground);
        p["Time"].SetValue(time);
    }

    private void Aim(Ring r)
    {
        var p = _fx.Parameters;
        p["Center"].SetValue((r.From - new Vector2(0f, Afoot)).ToXna());
        p["Head"].SetValue(r.Radius);
        p["Extent"].SetValue(r.Range);
        p["Pace"].SetValue(r.Speed);
        p["Seed"].SetValue(r.Seed);
        p["LaneTexture"].SetValue(r.Reach);
        p["Tinder"].SetValue(r.Ember ? 1f : 0f);
    }

    // 물마루를 덮는 고리. 들린 만큼 위로 그려지므로 rise(바닥 px)만큼 안팎으로 넓힌다.
    private void Band(Ring r, float inside, float outside, float rise)
    {
        var center = r.From - new Vector2(0f, Afoot);
        float low = MathF.Max(0f, MathF.Min(r.Radius, r.Range) - inside - rise), high = MathF.Min(r.Radius, r.Range) + outside + rise;
        for (int i = 0; i <= Around; i++) (_band[i * 2], _band[i * 2 + 1]) = (new(Round(center, low, i)), new(Round(center, high, i)));
    }

    // 다각형의 변이 안쪽으로 들어온 만큼 바깥을 조금 넓혀 둔다.
    private static Vector2 Round(Vector2 center, float radius, int i)
    {
        var (sin, cos) = MathF.SinCos(MathF.Tau * i / Around);
        return center + new Vector2(cos, sin * .5f) * radius;
    }

    private static RectF Bounds(Vertex[] vertices)
    {
        XnaVector2 low = new(float.MaxValue), high = new(float.MinValue);
        foreach (var v in vertices)
        {
            low = XnaVector2.Min(low, v.Position);
            high = XnaVector2.Max(high, v.Position);
        }
        return new RectF(low.X, low.Y, high.X, high.Y + 20f);   // 석판의 원래 자리는 아래쪽이다
    }

    private void Draw(GraphicsDevice device, string technique, Vertex[] vertices, int[] index)
    {
        device.BlendState = BlendState.AlphaBlend;
        device.DepthStencilState = DepthStencilState.None;
        device.RasterizerState = RasterizerState.CullNone;
        _fx.CurrentTechnique = _fx.Techniques[technique];
        _fx.CurrentTechnique.Passes[0].Apply();
        device.DrawUserIndexedPrimitives(PrimitiveType.TriangleList, vertices, 0, vertices.Length, index, 0, index.Length / 3);
    }

    public void Dispose()
    {
        Clear();
        _fx.Dispose();
    }
}
