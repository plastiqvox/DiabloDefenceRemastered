using System.Globalization;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;
using Rectangle = Microsoft.Xna.Framework.Rectangle;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 림라이트(2026-11-29 사용자 "림라이트 추가" — 셰이더 빛이고 바닥 y 버퍼가 있을 때, <c>RimLight.fx</c>).
/// 주인공·적 그림마다 둘레 빛 가운데 센 것 <see cref="MaxLightsPerUnit"/> 개를 골라, 빛 쪽 가장자리를 그 빛 색으로 더한다(빛 지도 곱한 뒤·블룸 앞이라 함께 번짐).
/// <list type="bullet">
/// <item>감쇠: 빛(바닥 자리 + 높이)과 몸 가운데(발에서 그림 높이의 절반 위) 사이 3D 거리.</item>
/// <item>방향: 화면에서 몸 가운데 → 빛(높이만큼 위). 뒤(화면 위)에서 오는 빛일수록 세게 — 앞에서 비추는 빛은 테가 아니라 정면광이라 약하게.</item>
/// <item>몸 바로 위 빛(주인공 등불이 주인공에게)은 방향이 없어 바닥 거리 <see cref="NearFade"/> 안에서 줄인다.</item>
/// </list>
/// 셰이더를 못 읽으면 null(효과 없음).
/// </summary>
public sealed class RimLight : IDisposable
{
    /// <summary>테 두께(월드 px)·세기·한 유닛에 쓰는 빛 수·이보다 약한 빛은 건너뜀.</summary>
    public const float Width = 1.2f, Strength = 1.5f, MinLight = 0.04f;
    public const int MaxLightsPerUnit = 2;
    /// <summary>앞(화면 아래)에서 오는 빛의 세기 배율(뒤에서 오는 빛 = 1).</summary>
    public const float FrontFactor = 0.35f;
    /// <summary>주인공 등불 배율 — 늘 가까이 있어 세면 둘레 적이 다 하얗게 뜬다.</summary>
    public const float LanternFactor = 0.5f;
    /// <summary>몸 바로 위 빛을 줄이는 바닥 거리(월드 px).</summary>
    public const float NearFade = 20f;

    /// <summary>보스 화상은 도약을 반영한 그림 기준점에 붙이고, 가림 판정은 원래 발 위치를 따른다.</summary>
    public readonly record struct Affliction(float Shock, float Burn, float Frost, float Seed, float Discharge = 0f,
        float GhoulGlow = 0f, Vector2? BurnAnchor = null);
    /// <summary>림라이트를 받을 그림 하나(그린 그림 그대로, 알파 = 안개 등 투명도).</summary>
    public readonly record struct Target(Texture2D Texture, Rectangle Source, RectF Dest, Vector2 Foot, float Alpha, Affliction Status);

    private readonly Effect _effect;
    private readonly List<Target> _targets = new(128);

    private static readonly BlendState Additive = new()
    {
        Name = "RimLightAdd",
        ColorBlendFunction = BlendFunction.Add, ColorSourceBlend = Blend.One, ColorDestinationBlend = Blend.One,
        AlphaBlendFunction = BlendFunction.Add, AlphaSourceBlend = Blend.Zero, AlphaDestinationBlend = Blend.One,
    };

    private RimLight(Effect effect) => _effect = effect;

    public static RimLight? TryLoad(GraphicsDevice device, IAppLog log, Texture3D? fireNoise)
    {
        try
        {
            var effect = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "RimLight.mgfxo")));
            if (fireNoise is not null) effect.Parameters["NoiseVolume"].SetValue(fireNoise);
            log.Info("RIMLIGHT shader=on");
            return new RimLight(effect);
        }
        catch (Exception e)
        {
            log.Info(string.Create(CultureInfo.InvariantCulture, $"RIMLIGHT shader=off reason=\"{e.GetType().Name}: {e.Message}\""));
            return null;
        }
    }

    public int Count => _targets.Count;

    public void Clear() => _targets.Clear();

    public void Add(Texture2D texture, Rectangle source, RectF dest, Vector2 foot, float alpha, Affliction status = default)
    {
        if (alpha > 0.05f) _targets.Add(new Target(texture, source, dest, foot, alpha, status));
    }

    /// <summary>
    /// 지금 걸린 타깃(<c>WorldRT</c>)에 더한다. <paramref name="toTarget"/> = 월드 → 타깃 px, <paramref name="flatHeight"/> = 높이 0 인 빛을 볼 높이(월드 px).
    /// </summary>
    public void Draw(SpriteBatch batch, Matrix toTarget, Int2 targetSize, ReadOnlySpan<PointLight> lights, Vector2 camera, Vector2 viewSize,
                     RenderTarget2D ground, float flatHeight, float time)
    {
        if (_targets.Count == 0) return;
        var p = _effect.Parameters;
        p["Time"]?.SetValue(time);
        var rim = _effect.Techniques["Rim"];
        var status = _effect.Techniques["Status"];
        var smoulder = _effect.Techniques["Smoulder"];
        p["MatrixTransform"]?.SetValue(toTarget * Matrix.CreateOrthographicOffCenter(0, targetSize.X, targetSize.Y, 0, 0, -1));
        p["Camera"]?.SetValue(new XnaVector2(camera.X, camera.Y));
        p["ViewSize"]?.SetValue(new XnaVector2(viewSize.X, viewSize.Y));
        p["GroundTexture"]?.SetValue(ground);
        p["RimPixels"]?.SetValue(Width * targetSize.X / viewSize.X);
        Span<(float W, Vector2 Dir, Vector3 Rgb)> best = stackalloc (float, Vector2, Vector3)[MaxLightsPerUnit];
        // 원본 사각형·빛 방향·발 y 가 그림마다 달라 바로 그리기(Immediate 는 그릴 때마다 효과를 다시 적용)
        batch.Begin(SpriteSortMode.Immediate, Additive, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone, _effect);
        foreach (var t in _targets)
        {
            var chest = (t.Foot.Y - t.Dest.Y0) * 0.5f;
            var n = 0;
            for (var i = 0; i < lights.Length; i++)
            {
                var (pos, radius, color, k, height, lantern) = lights[i];
                var lh = height > 0f ? height : flatHeight;
                var floor = new Vector2(pos.X - t.Foot.X, pos.Y - t.Foot.Y);
                var v = 1f - new Vector3(floor.X, floor.Y, lh - chest).Length() / radius;
                if (v <= 0f) continue;
                var dir = new Vector2(floor.X, floor.Y - lh + chest);
                var len = dir.Length();
                if (len < 1e-3f) continue;
                dir /= len;
                var w = v * v * k * (lantern ? LanternFactor : 1f) * Math.Clamp(floor.Length() / NearFade, 0f, 1f) * (FrontFactor + (1f - FrontFactor) * Math.Clamp(-dir.Y * 0.5f + 0.5f, 0f, 1f));
                if (w < MinLight) continue;
                // 센 것 MaxLightsPerUnit 개만(약한 쪽을 밀어냄)
                var slot = n < best.Length ? n++ : -1;
                if (slot < 0)
                {
                    slot = 0;
                    for (var s = 1; s < best.Length; s++) if (best[s].W < best[slot].W) slot = s;
                    if (best[slot].W >= w) continue;
                }
                best[slot] = (w, dir, new Vector3(color.R / 255f, color.G / 255f, color.B / 255f));
            }
            if (n == 0 && t.Status == default) continue;
            var tex = t.Texture;
            p["SrcMin"]?.SetValue(new XnaVector2((t.Source.X + 0.5f) / tex.Width, (t.Source.Y + 0.5f) / tex.Height));
            p["SrcMax"]?.SetValue(new XnaVector2((t.Source.Right - 0.5f) / tex.Width, (t.Source.Bottom - 0.5f) / tex.Height));
            p["FootY"]?.SetValue(t.Foot.Y);
            // 조명 개수와 무관하게 상태 무늬는 한 번만 더한다. 같은 몸 마스크와 지형 깊이를 쓴다.
            if (t.Status != default)
            {
                _effect.CurrentTechnique = status;
                if (t.Status.BurnAnchor is { } anchor)
                {
                    _effect.CurrentTechnique = smoulder;
                    p["BurnAnchor"].SetValue(new XnaVector2(anchor.X, anchor.Y));
                }
                p["PhaseSeed"]?.SetValue(t.Status.Seed);
                p["Discharge"]?.SetValue(t.Status.Discharge);
                p["GhoulGlow"]?.SetValue(t.Status.GhoulGlow);
                BatchX.Blit(batch, tex, t.Dest, t.Source, new Color(t.Status.Shock, t.Status.Burn, t.Status.Frost, t.Alpha));
            }
            _effect.CurrentTechnique = rim;
            for (var s = 0; s < n; s++)
            {
                var (w, dir, rgb) = best[s];
                var c = rgb * MathF.Min(1f, w * Strength) * t.Alpha;
                p["LightDir"]?.SetValue(new XnaVector2(dir.X, dir.Y));
                BatchX.Blit(batch, tex, t.Dest, t.Source, new Color(c.X, c.Y, c.Z, 1f));
            }
        }
        batch.End();
    }

    public void Dispose() => _effect.Dispose();
}
