using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>파이어 볼트. 발사한 거리만큼만 꼬리가 열리고, 맞은 자리에서 진행 방향을 따라 불티가 튄다.</summary>
public sealed class FireSpellArt : IDisposable
{
    public const string Impact = "firebolt_hit";
    private const float VisualScale = 0.8f;
    public static bool IsTarget(string id) => id is "pj_firebolt" or "pj_pilgrim_fire";

    private readonly record struct Flame(Vector2 Foot, Vector2 Axis, float Age, float Seed, float Travel, float Scale);
    private readonly record struct Spark(Vector2 Tip, Vector2 Streak, float FootY, float Heat);
    private readonly List<Flame> _bolts = new(16), _hits = new(16);
    private readonly List<Spark> _sparks = new(96);
    private Effect? _shader;
    private Texture3D? _ownedNoise;

    public void Load(GraphicsDevice device, IAppLog log, Texture3D? sharedNoise)
    {
        try
        {
            _shader = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "FireSpell.mgfxo")));
            _shader.Parameters["NoiseVolume"].SetValue(sharedNoise ?? (_ownedNoise = VolumeFireArt.NoiseTexture(device)));
            log.Info("FIRESPELL shader=on volume=1");
        }
        catch (Exception e)
        {
            Dispose();
            log.Info($"FIRESPELL shader=off reason=\"{e.GetType().Name}: {e.Message}\"");
        }
    }

    public void Begin()
    {
        _bolts.Clear();
        _hits.Clear();
        _sparks.Clear();
    }

    public void AddProjectile(Projectile p, float interpolation)
    {
        var age = Math.Max(0f, p.Age - (1f - interpolation) * World.Dt);
        var foot = StaffLaunch.Pos(p, interpolation);
        var axis = MathX.NormalizeOr(p.Vel, Vector2.UnitX);
        var seed = StableHash.ToUnit(StableHash.Of(p.Id.Key));
        var scale = VisualScale * (p.Scale > 0f ? p.Scale : 1f);
        _bolts.Add(new Flame(foot, axis, age, seed, p.Vel.Length() * age, scale));
    }

    public void AddImpact(in FxEvent fx, float age)
    {
        if (age < 0f || age >= 0.38f) return;
        var key = StableHash.Of((uint)fx.Tick, (uint)(int)fx.Pos.X, (uint)(int)fx.Pos.Y);
        var axis = MathX.NormalizeOr(fx.Dir, Vector2.UnitX);
        if (age < 0.23f)
            _hits.Add(new Flame(fx.Pos, axis, age, StableHash.ToUnit(key), 0f, fx.Scale * VisualScale));

        // 정면으로 터진 불티와 살짝 되튀는 불티. 수평 이동과 낙하를 나눠 높은 곳에서 아래로 떨어지게 한다.
        var side = new Vector2(-axis.Y, axis.X);
        for (uint i = 0; i < 12; i++)
        {
            float R(uint n) => StableHash.ToUnit(StableHash.Of(key, i, n));
            var life = 0.13f + 0.25f * R(1);
            if (age >= life) continue;
            var drift = axis * ((i % 4 == 0 ? -1f : 1f) * (40f + 132f * R(2))) + side * (174f * R(3) - 87f);
            var lift = 18f + 98f * R(4);
            var drag = MathF.Exp(-5f * age);
            var foot = fx.Pos + drift * ((1f - drag) / 5f * VisualScale);
            var z = StaffLaunch.HandHeight + age * (lift - 235f * age) * VisualScale;
            if (z <= 0f) continue;
            var velocity = drift * drag + Vector2.UnitY * (470f * age - lift);
            var heat = 1f - age / life;
            var streak = MathX.NormalizeOr(velocity, axis) * (1.8f + 0.038f * velocity.Length() * heat);
            _sparks.Add(new Spark(foot - Vector2.UnitY * z, streak * VisualScale, foot.Y, heat));
        }
    }

    public void Draw(SpriteBatch batch, Texture2D pixel, Matrix world, Int2 size, Texture2D? ground, Vector2 camera, Vector2 viewSize)
    {
        if (_bolts.Count + _hits.Count + _sparks.Count == 0) return;
        var lift = Vector2.UnitY * StaffLaunch.HandHeight;
        if (_shader is null)
        {
            batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, transformMatrix: world);
            foreach (var b in _bolts)
            {
                var head = b.Foot - lift;
                BatchX.Line(batch, pixel, head - b.Axis * Math.Min(b.Travel, 42f * b.Scale), head, 4f * b.Scale, new Color(240, 73, 12));
                BatchX.Line(batch, pixel, head - b.Axis * Math.Min(b.Travel, 17f * b.Scale), head, 2f * b.Scale, new Color(255, 211, 92));
            }
            foreach (var s in _sparks)
                BatchX.Line(batch, pixel, s.Tip - s.Streak, s.Tip, 1f, new Color(255, 160, 50) * s.Heat);
            batch.End();
            return;
        }

        var p = _shader.Parameters;
        p["MatrixTransform"].SetValue(world * Matrix.CreateOrthographicOffCenter(0, size.X, size.Y, 0, 0, -1));
        p["Camera"].SetValue(camera.ToXna());
        p["ViewSize"].SetValue(viewSize.ToXna());
        p["Occlude"].SetValue(ground is null ? 0f : 1f);
        if (ground is not null) p["GroundTexture"].SetValue(ground);
        batch.Begin(SpriteSortMode.Immediate, BlendState.AlphaBlend, SamplerState.LinearClamp, null, RasterizerState.CullNone, _shader);
        void Flames(List<Flame> list, string technique, XnaVector2 extent, float pivot)
        {
            if (list.Count == 0) return;
            _shader.CurrentTechnique = _shader.Techniques[technique];
            foreach (var b in list)
            {
                var angle = MathF.Atan2(b.Axis.Y, b.Axis.X);
                p["FlameScale"].SetValue(b.Scale);
                p["Flame"].SetValue(new Microsoft.Xna.Framework.Vector4(b.Age, b.Seed, b.Travel / b.Scale, angle));
                batch.Draw(pixel, (b.Foot - lift).ToXna(), null, Color.White, angle, new XnaVector2(pivot, 0.5f),
                    extent * b.Scale, SpriteEffects.None, b.Foot.Y / 4096f);
            }
        }
        Flames(_bolts, "Bolt", new XnaVector2(112f, 40f), 0.84f);
        Flames(_hits, "Hit", new XnaVector2(74f, 64f), 0.40f);
        _shader.CurrentTechnique = _shader.Techniques["Spark"];
        foreach (var s in _sparks)
            batch.Draw(pixel, s.Tip.ToXna(), null, Color.White * s.Heat, MathF.Atan2(s.Streak.Y, s.Streak.X),
                new XnaVector2(1f, 0.5f), new XnaVector2(s.Streak.Length(), 1.2f + s.Heat), SpriteEffects.None, s.FootY / 4096f);
        batch.End();
    }

    public void Dispose()
    {
        _shader?.Dispose();
        _ownedNoise?.Dispose();
        _shader = null;
        _ownedNoise = null;
    }
}
