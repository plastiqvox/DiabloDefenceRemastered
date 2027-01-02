using System.Globalization;
using DiabloDefenceRemastered.Core.Sim.Projectiles;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;
using Rectangle = Microsoft.Xna.Framework.Rectangle;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 틸트 시프트 + 비네트(2026-11-15 사용자 요청 "HD-2D게임들의 기법을 조금" — 설계서 7.7 ⑦c, 블룸 뒤·디버그 겹침·8층 화면 효과 앞).
/// 주인공 높이와 보이는 유닛·투사체는 선명하게 남기고 위아래의 배경만 흐린다.
/// 셰이더를 못 읽으면 null(효과 없음).
/// </summary>
public sealed class TiltShiftRenderer : IDisposable
{
    /// <summary>또렷한 띠 반폭(화면 높이 비율).</summary>
    public const float Band = 0.24f;
    /// <summary>띠 끝에서 최대 흐림까지(화면 높이 비율).</summary>
    public const float Ramp = 0.28f;
    /// <summary>최대 흐림 반경(월드 px — 그림 배율을 곱해 타깃 px).</summary>
    public const float MaxBlurWorld = 1.6f;
    /// <summary>모서리 어둡기.</summary>
    public const float Vignette = 0.45f;

    private readonly GraphicsDevice _device;
    private readonly Effect _effect;
    private RenderTarget2D? _tmp;
    private RenderTarget2D? _mask;

    private TiltShiftRenderer(GraphicsDevice device, Effect effect)
    {
        _device = device;
        _effect = effect;
    }

    public static TiltShiftRenderer? TryLoad(GraphicsDevice device, IAppLog log)
    {
        try
        {
            var effect = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "TiltShift.mgfxo")));
            log.Info("TILTSHIFT shader=on");
            return new TiltShiftRenderer(device, effect);
        }
        catch (Exception e)
        {
            log.Info(string.Create(CultureInfo.InvariantCulture, $"TILTSHIFT shader=off reason=\"{e.GetType().Name}: {e.Message}\""));
            return null;
        }
    }

    private void DrawMask(SpriteBatch batch, Texture2D spot, WorldFrame frame, float alpha, float focus)
    {
        var size = frame.World.ViewSize;
        var mask = _mask!;
        _device.SetRenderTarget(mask);
        _device.Clear(Color.Transparent);
        var transform = Matrix.CreateTranslation(-frame.Camera.X, -frame.Camera.Y, 0) *
                        Matrix.CreateScale(mask.Width / (float)size.X, mask.Height / (float)size.Y, 1f);
        batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, transformMatrix: transform);
        void Protect(Vector2 pos, float rx, float ry, float strength)
        {
            // 초점 띠 안쪽의 유닛은 그리지 않아도 된다.
            if (MathF.Abs(pos.Y-frame.Camera.Y-focus*size.Y)+ry <= Band*size.Y) return;
            BatchX.Blit(batch, spot, new RectF(pos.X-rx, pos.Y-ry, pos.X+rx, pos.Y+ry), spot.Bounds, Color.White * strength);
        }
        foreach (var actor in frame.Shapes)
        {
            if (!actor.Caster || actor.Alpha <= 0f) continue;
            var h = Math.Clamp(actor.Dest.Height, 54f, 160f);
            Protect(actor.Foot - Vector2.UnitY * (actor.Lift + 0.38f*h), h*0.81f, h, actor.Alpha);
        }
        foreach (var p in frame.World.Projectiles.Items)
        {
            if (p.Removed) continue;
            var foot = StaffLaunch.Pos(p, alpha);
            if (!frame.View.Inflate(145).Contains(foot)) continue;
            var visible = frame.Fog ? FogMath.PosAlpha(frame.World.Visibility, foot, frame.StageTick, frame.HeroDraw) : 1f;
            if (visible <= 0f) continue;
            var age = Math.Max(0f, p.Age - (1f - alpha) * World.Dt);
            var height = p.BoltDelay > 0f ? IceCrystalArt.BoltHeight(p, age)
                : p.Motion == MotionKind.IceLob ? IceCrystalArt.LobHeight(p, age)
                : p.Def.Id == EnemyMagic.ShardId ? EnemyMagic.ShardHeight(age) : p.Def.Light?.Height ?? 16f;
            var r = Math.Clamp(32f + p.Radius*2f, 40f, 96f);
            Protect(foot - Vector2.UnitY*height, r, r+16f, visible);
        }
        batch.End();
    }

    /// <summary><paramref name="world"/> 를 흐린 그림을 돌려준다. <paramref name="into"/> 가 있으면 거기에, 없으면 제 타깃에 그린다.</summary>
    public RenderTarget2D Apply(SpriteBatch batch, RenderTarget2D world, RenderTarget2D? into, WorldFrame frame, float alpha, int artScale, Texture2D spot)
    {
        // 카메라와 같은 높이에서 초점을 잡는다. HeroDraw는 계단 높이가 반영되지 않은 평면 좌표다.
        var focus = Math.Clamp((frame.HeroDraw.Y - frame.HeroLift - 30f - frame.Camera.Y) / frame.World.ViewSize.Y, 0f, 1f);
        if (_mask is null || _mask.Width != world.Width / (4 * artScale) || _mask.Height != world.Height / (4 * artScale))
        {
            _mask?.Dispose();
            _mask = new RenderTarget2D(_device, world.Width / (4 * artScale), world.Height / (4 * artScale));
        }
        if (into is null && (_tmp is null || _tmp.Width != world.Width || _tmp.Height != world.Height))
        {
            _tmp?.Dispose();
            _tmp = new RenderTarget2D(_device, world.Width, world.Height, false, SurfaceFormat.HalfVector4, DepthFormat.None, 0, RenderTargetUsage.DiscardContents);
        }
        var target = into ?? _tmp!;
        DrawMask(batch, spot, frame, alpha, focus);
        var p = _effect.Parameters;
        p["FocusMask"]?.SetValue(_mask);
        p["MatrixTransform"]?.SetValue(Matrix.CreateOrthographicOffCenter(0, world.Width, world.Height, 0, 0, -1));
        p["TexelSize"]?.SetValue(new XnaVector2(1f / world.Width, 1f / world.Height));
        p["Focus"]?.SetValue(focus);
        p["Band"]?.SetValue(Band);
        p["Ramp"]?.SetValue(Ramp);
        p["MaxBlur"]?.SetValue(MaxBlurWorld * artScale);
        p["Vignette"]?.SetValue(Vignette);
        p["Aspect"]?.SetValue(world.Width / (float)world.Height);

        _device.SetRenderTarget(target);
        batch.Begin(SpriteSortMode.Immediate, BlendState.Opaque, SamplerState.LinearClamp, null, null, _effect);
        batch.Draw(world, new Rectangle(0, 0, target.Width, target.Height), Color.White);
        batch.End();
        return target;
    }

    public void Dispose()
    {
        _mask?.Dispose();
        _tmp?.Dispose();
        _effect.Dispose();
    }
}
