using System.Runtime.InteropServices;
using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using DiabloDefenceRemastered.Core.Sim.Projectiles;
using Microsoft.Xna.Framework.Graphics;
using Matrix = Microsoft.Xna.Framework.Matrix;
using XnaVector4 = Microsoft.Xna.Framework.Vector4;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 아르켄 1·2타의 궤적. 지팡이 끝에서 더 길게 뻗은 붉은 날이 지나간 자리로, 판정(<see cref="RoyalStaff.Slashes"/>)과 같은 <see cref="RoyalStaff.Blade"/> 를 읽는다.
/// 밖으로 날아가지 않고 그 자리에서 식으며, 뒤로 비치는 것을 비튼다(<see cref="Distortion"/>).
/// </summary>
internal sealed class RoyalArcArt : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Vertex(Vector2 at, XnaVector4 blade, XnaVector4 place) : IVertexType
    {
        public XnaVector2 Position = new(at.X, at.Y);
        public XnaVector4 Blade = blade, Place = place;

        private static readonly VertexDeclaration Declaration = new(
            new VertexElement(0, VertexElementFormat.Vector2, VertexElementUsage.Position, 0),
            new VertexElement(8, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 0),
            new VertexElement(24, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 1));
        readonly VertexDeclaration IVertexType.VertexDeclaration => Declaration;
    }

    private sealed class Swing
    {
        public required EntityId King;
        public required int Blow;
        public Vector2 At, Dir;
        /// <summary>연타의 시각 0 이 온 때와, 휘두름이 이어진 마지막 연타 시각.</summary>
        public float Zero, Front;
        public float Scale, Reach, Seed;
        /// <summary>검기가 떠나는 휘두름은 옅고 빨리 식어, 뒤이어 날아가는 검기와 겹쳐 보이지 않는다.</summary>
        public float Power, Haste;
        public readonly float[] Open = new float[Steps + 1];
    }

    private const float Lift = .8660254f, Life = .36f;   // 높이가 눌리는 비율, 굴절이 가라앉을 때까지
    private const int Steps = 64, Lanes = 16;

    private readonly Effect _fx;
    private readonly List<Swing> _swings = [];
    private readonly Vertex[] _sheet = new Vertex[(Steps + 1) * (Lanes + 1)];
    private readonly int[] _index = new int[Steps * Lanes * 6];
    private float _time;

    public RoyalArcArt(GraphicsDevice device, Texture3D noise)
    {
        _fx = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "RoyalArc.mgfxo")));
        _fx.Parameters["NoiseVolume"].SetValue(noise);
        for (int i = 0, n = 0; i < Steps; i++)
        for (int k = 0; k < Lanes; k++, n += 6)
        {
            int a = i * (Lanes + 1) + k, b = a + Lanes + 1;
            ((int[])[a, b, a + 1, a + 1, b, b + 1]).CopyTo(_index, n);
        }
        // 첫 휘두름에서 화면이 멈칫하지 않게 셰이더를 미리 번역시킨다(BladeWaveArt 와 같다).
        foreach (var technique in _fx.Techniques)
        {
            technique.Passes[0].Apply();
            device.DrawUserPrimitives(PrimitiveType.TriangleList, new Vertex[3], 0, 1);
        }
    }

    public void Clear() => _swings.Clear();

    public void Update(WorldFrame f, float interpolation)
    {
        _time = (f.StageTick + interpolation) * World.Dt;
        foreach (var e in f.World.Enemies.Items)
        {
            if (BossWarningArt.Current(e) is not { Actions: [RoyalCombo { ArcReach: > 0f } combo] } pattern) continue;
            float t = RoyalStaff.Clock(e.Action, pattern.Def.Telegraph?.Time ?? 0f, (1f - interpolation) * World.Dt);
            for (int i = 0; i < RoyalStaff.Slices.Length; i++)
            {
                var (on, off) = RoyalStaff.Slices[i];
                if (t < on || t > off + RoyalStaff.Trailing) continue;
                var king = Vector2.Lerp(e.PrevPos, e.Pos, interpolation);
                var swing = _swings.Find(s => s.King == e.Id && s.Blow == i && MathF.Abs(s.Zero - (_time - t)) < .1f);
                bool fresh = swing is null;
                if (swing is null) _swings.Add(swing = new Swing { King = e.Id, Blow = i, Zero = _time - t, Seed = (StableHash.Of(e.Id.Key, (uint)f.StageTick) & 1023) / 1024f });
                (swing.At, swing.Dir, swing.Front) = (king + RoyalStaff.Pivot(e.Def.Scale), e.Action.Dir, t);
                (swing.Scale, swing.Reach) = (e.Def.Scale, combo.ArcReach);
                (swing.Power, swing.Haste) = combo.Throws ? (.5f, 1.7f) : (1f, 1f);
                if (fresh) Measure(f.World, king, swing);
            }
        }
        _swings.RemoveAll(s => _time - s.Zero > RoyalStaff.Slices[s.Blow].Off + RoyalStaff.Trailing + Life || _time < s.Zero - 1f);
    }

    // 각도마다 벽까지 닿는 만큼을 한 번 재 둔다.
    private static void Measure(World world, Vector2 king, Swing s)
    {
        for (int i = 0; i <= Steps; i++)
        {
            RoyalStaff.Blade(When(s, i), 1f, s.Dir, s.Scale, s.Reach, out var floor, out _);
            s.Open[i] = RoyalCombo.Open(world, king, s.At + new Vector2(floor.X, floor.Y * .5f + BladeWave.Sole)) * floor.Length();
        }
    }

    private static float When(Swing s, int i)
    {
        var (on, off) = RoyalStaff.Slices[s.Blow];
        return on + (off - on) * i / Steps;
    }

    public void AddLights(WorldFrame f)
    {
        foreach (var s in _swings)
        {
            float now = _time - s.Zero;
            var (on, off) = RoyalStaff.Slices[s.Blow];
            foreach (float u in (ReadOnlySpan<float>)[.30f, .82f])
            {
                float at = MathF.Min(MathF.Min(now, s.Front) - RoyalStaff.Trailing * u, off);
                if (at < on) continue;
                float power = .85f * s.Power * MathF.Exp(-(now - at - RoyalStaff.Trailing * u) / .05f);
                if (power < .03f) continue;
                RoyalStaff.Blade(at, u, s.Dir, s.Scale, s.Reach, out var floor, out float height);
                if (floor.Length() > s.Open[(int)((at - on) / (off - on) * Steps)]) continue;   // 벽 너머는 비추지 않는다
                f.ShortLights.Add(new PointLight(s.At + new Vector2(floor.X, floor.Y * .5f), 128f, new Rgb(255, 62, 44), power, height));
            }
        }
    }

    /// <summary>궤적을 한 겹 그린다. <c>Arc</c> 날, <c>Cast</c> 바닥에 비친 빛, <c>Bend</c> 굴절(왜곡 지도).</summary>
    /// <returns>그린 것이 있으면 참.</returns>
    public bool Draw(GraphicsDevice device, Matrix toClip, string technique, Texture2D ground, Vector2 camera, Vector2 viewSize)
    {
        if (_swings.Count == 0) return false;
        var p = _fx.Parameters;
        p["MatrixTransform"].SetValue(toClip);
        p["Camera"].SetValue(camera.ToXna());
        p["ViewSize"].SetValue(viewSize.ToXna());
        p["GroundTexture"].SetValue(ground);
        device.BlendState = technique == "Bend" ? Distortion.Add : BlendState.AlphaBlend;
        device.DepthStencilState = DepthStencilState.None;
        device.RasterizerState = RasterizerState.CullNone;
        foreach (var s in _swings)
        {
            float turn = Sheet(s, technique == "Cast" ? 0f : 1f);
            p["Seed"].SetValue(s.Seed);
            p["Since"].SetValue(MathF.Max(0f, _time - s.Zero - s.Front) * s.Haste);
            p["Turn"].SetValue(turn);
            p["Power"].SetValue(s.Power);
            p["Middle"].SetValue(s.At.ToXna());
            _fx.CurrentTechnique = _fx.Techniques[technique];
            _fx.CurrentTechnique.Passes[0].Apply();
            device.DrawUserIndexedPrimitives(PrimitiveType.TriangleList, _sheet, 0, _sheet.Length, _index, 0, _index.Length / 3);
        }
        return true;
    }

    private float Sheet(Swing s, float raised)
    {
        float now = _time - s.Zero, turned = 0f, last = 0f;
        for (int i = 0; i <= Steps; i++)
        {
            float at = When(s, i);
            RoyalStaff.Blade(at, 1f, s.Dir, s.Scale, s.Reach, out var edge, out _);
            float span = edge.Length(), angle = MathF.Atan2(edge.Y, edge.X);
            if (i > 0) turned += MathF.IEEERemainder(angle - last, MathF.Tau);
            last = angle;
            for (int k = 0; k <= Lanes; k++)
            {
                float u = (float)k / Lanes;
                RoyalStaff.Blade(at, u, s.Dir, s.Scale, s.Reach, out var floor, out float height);
                var foot = s.At + new Vector2(floor.X, floor.Y * .5f);
                float r = floor.Length(), open = Math.Clamp(1f + (s.Open[i] - r) / 20f, 0f, 1f);
                _sheet[i * (Lanes + 1) + k] = new(foot - new Vector2(0f, raised * height * Lift),
                    new(u, (now - at - RoyalStaff.Trailing * u) * s.Haste, turned, open), new(foot.Y, r, span, (float)i / Steps));
            }
        }
        return MathF.Sign(turned);
    }

    public void Dispose() => _fx.Dispose();
}
