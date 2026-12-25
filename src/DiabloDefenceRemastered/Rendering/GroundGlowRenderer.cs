using System.Globalization;
using DiabloDefenceRemastered.Core.Art;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;
using Rectangle = Microsoft.Xna.Framework.Rectangle;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 바닥 예고 불빛(2026-11-15 "붉은 궤적이 여전히 그림판으로 그린 느낌", "바닥에서 붉은 불빛이 나는 느낌으로" — <c>GroundGlow.fx</c>).
/// 예고(<see cref="GroundLight"/>) 하나에 둘레까지 넉넉한 사각형 하나 — 원은 반경 × <see cref="CircleSpill"/>, 막대는 폭 × <see cref="BarSpill"/>·끝으로 폭만큼 더.
/// 셰이더가 돌 틈의 열기와 경계의 잉걸·낮은 불꽃을 계산한다(2026-12-23 — 이어진 테두리 선은 없음). 보스의 예고는 마법의 결(<see cref="WarningMagic"/>)마다 무늬와 색이 다르다(<see cref="WarningPalette"/>). 쓰는 곳: 빛 지도(필터 → 가산 — 둘레가 붉게 물듦), 7층 발광(바닥에서 올라오는 불빛).
/// 셰이더를 못 읽으면 null(빛 지도는 예전 모양 텍스처로).
/// </summary>
public sealed class GroundGlowRenderer : IDisposable
{
    public const float CircleSpill = 1.45f, BarSpill = 3f;

    private readonly Effect _effect;

    private readonly Texture3D? _ownedNoise;
    private readonly List<(Texture2D, Rectangle, RectF, Color)> _sparks = [];

    private GroundGlowRenderer(GraphicsDevice device, Effect effect, Texture3D? sharedNoise)
    {
        _effect = effect;
        effect.Parameters["NoiseVolume"].SetValue(sharedNoise ?? (_ownedNoise = VolumeFireArt.NoiseTexture(device)));
    }

    public static GroundGlowRenderer? TryLoad(GraphicsDevice device, IAppLog log, Texture3D? sharedNoise)
    {
        try
        {
            var effect = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "GroundGlow.mgfxo")));
            var glow = new GroundGlowRenderer(device, effect, sharedNoise);
            log.Info("GROUNDGLOW shader=on");
            return glow;
        }
        catch (Exception e)
        {
            log.Info(string.Create(CultureInfo.InvariantCulture, $"GROUNDGLOW shader=off reason=\"{e.GetType().Name}: {e.Message}\""));
            return null;
        }
    }

    /// <summary>
    /// 지금 걸린 타깃에 예고 불빛을 그린다. <paramref name="toTarget"/> = 월드 px → 타깃 px, <paramref name="filter"/> 면 (1 − 색) × 값(블렌드가 곱하기 필터),
    /// 아니면 색 × 값(가산). <paramref name="strength"/> 는 예고 세기에 곱함.
    /// </summary>
    public void Draw(SpriteBatch batch, Texture2D pixel, IReadOnlyList<GroundLight> lights, Matrix toTarget, Int2 targetSize, BlendState blend,
                     bool filter, float strength, float time, bool occlude = false)
    {
        if (lights.Count == 0) return;
        var p = _effect.Parameters;
        p["Occlude"]?.SetValue(occlude ? 1f : 0f);
        // 바닥 면에 맞춤(2026-11-29 — GroundGlow.fx): 셰이더 빛의 바닥 y·법선 버퍼가 있을 때만
        if (Surface is { } s)
        {
            p["Conform"]?.SetValue(1f);
            p["Camera"]?.SetValue(new XnaVector2(s.Camera.X, s.Camera.Y));
            p["RoomEdge"].SetValue(s.Edge);
            p["ViewSize"]?.SetValue(new XnaVector2(s.ViewSize.X, s.ViewSize.Y));
            p["GroundTexture"]?.SetValue(s.Ground);
            p["NormalTexture"]?.SetValue(s.Normal ?? s.Ground);
        }
        else p["Conform"]?.SetValue(0f);
        p["PxPerWorld"]?.SetValue(toTarget.M11);   // 불꽃 높이와 경계 폭을 월드 px 로 재므로 늘 필요하다
        p["MatrixTransform"]?.SetValue(toTarget * Matrix.CreateOrthographicOffCenter(0, targetSize.X, targetSize.Y, 0, 0, -1));
        p["Time"]?.SetValue(time);
        p["Mode"]?.SetValue(filter ? 1f : 0f);
        // 색이나 마법의 결이 다른 예고는 배치를 나눈다(둘 다 효과 값) — 보통 한 보스의 예고뿐이라 한두 번
        (Rgb, WarningMagic)? current = null;
        var open = false;
        foreach (var g in lights)
        {
            if (current != (g.Color, g.Magic))
            {
                if (open) batch.End();
                current = (g.Color, g.Magic);
                var palette = WarningPalette.Of(g.Magic);
                p["Magic"].SetValue((float)g.Magic);
                p["CoreLow"].SetValue(palette.CoreLow);
                p["CoreHigh"].SetValue(palette.CoreHigh);
                p["FlameTip"].SetValue(palette.FlameTip);
                p["FlameRoot"].SetValue(palette.FlameRoot);
                p["Tint"]?.SetValue(new XnaVector3(g.Color.R / 255f, g.Color.G / 255f, g.Color.B / 255f));
                batch.Begin(SpriteSortMode.Deferred, blend, SamplerState.LinearClamp, null, null, _effect);
                open = true;
            }
            var k = Math.Clamp(g.Intensity * strength, 0f, 4f);
            // G 채널은 GroundGlow.fx와 공유한다. 일반 원 0, 보스 폭발·돌진·탄·벽 0.2~0.8, 관통 사격 0.9, 일반 줄 1.
            var shape = g.Mark switch
            {
                BossMarkKind.None => g.Line ? 1f : 0f,
                BossMarkKind.Lance => .9f,
                _ => (float)g.Mark * .2f,
            };
            if (g.Line)
            {
                var d = g.B - g.A;
                var len = d.Length();
                if (len < 0.5f) continue;
                var dir = d / len;
                var width = g.Size * 2f * BarSpill;
                var pad = g.Size * 2f;
                var start = g.A - dir * pad;
                var total = len + pad * 2f;
                batch.Draw(pixel, new XnaVector2(start.X, start.Y), null, new Color(g.Progress, shape, len / total, k / 4f),
                           MathF.Atan2(dir.Y, dir.X), new XnaVector2(0f, 0.5f), new XnaVector2(total, width), SpriteEffects.None, 0f);
            }
            else
            {
                var r = g.Size * CircleSpill;
                // 원은 길이가 없어 B에 아르켄의 낙인 여부를 싣는다.
                batch.Draw(pixel, new XnaVector2(g.A.X - r, g.A.Y - r), null, new Color(g.Progress, shape, g.RoyalSeal ? 1f : 0f, k / 4f),
                           0f, XnaVector2.Zero, new XnaVector2(r * 2f, r * 2f), SpriteEffects.None, 0f);
            }
        }
        if (open) batch.End();
    }

    /// <summary>
    /// 바닥 무늬 빛(2026-12-04 촛불 주술진 — <c>GroundGlow.fx</c> 의 <c>Decal</c>): 그림 × 색을 가산으로 그리되, 바닥 y·법선 버퍼(<see cref="Surface"/>)로
    /// 유닛·세로 벽·앞 벽 픽셀은 칠하지 않는다. 버퍼가 없으면 false(부르는 쪽이 다른 방식으로).
    /// </summary>
    public bool DrawDecals(SpriteBatch batch, IReadOnlyList<(Texture2D Texture, Rectangle Source, RectF Dest, Color Color)> decals, Matrix toTarget, Int2 targetSize)
    {
        if (Surface is not { } s || _effect.Techniques["Decal"] is not { } decal) return false;
        if (decals.Count == 0) return true;
        var p = _effect.Parameters;
        p["Conform"]?.SetValue(1f);
        p["Camera"]?.SetValue(new XnaVector2(s.Camera.X, s.Camera.Y));
        p["ViewSize"]?.SetValue(new XnaVector2(s.ViewSize.X, s.ViewSize.Y));
        p["GroundTexture"]?.SetValue(s.Ground);
        p["NormalTexture"]?.SetValue(s.Normal ?? s.Ground);
        p["MatrixTransform"]?.SetValue(toTarget * Matrix.CreateOrthographicOffCenter(0, targetSize.X, targetSize.Y, 0, 0, -1));
        var previous = _effect.CurrentTechnique;
        _effect.CurrentTechnique = decal;
        batch.Begin(SpriteSortMode.Deferred, BlendState.Additive, SamplerState.LinearClamp, null, null, _effect);
        foreach (var d in decals)
            batch.Draw(d.Texture, new XnaVector2(d.Dest.X0, d.Dest.Y0), d.Source, d.Color, 0f, XnaVector2.Zero,
                       new XnaVector2((d.Dest.X1 - d.Dest.X0) / d.Source.Width, (d.Dest.Y1 - d.Dest.Y0) / d.Source.Height), SpriteEffects.None, 0f);
        batch.End();
        _effect.CurrentTechnique = previous;
        return true;
    }

    // 예고가 사라지면 잔상도 바로 사라진다. 매 프레임 같은 씨앗으로 위치를 복원하고
    // 주술진 무늬와 같은 가림 검사를 거쳐 캐릭터나 벽을 불티로 덮지 않는다.
    public void DrawSparks(SpriteBatch batch, Texture2D glow, IReadOnlyList<GroundLight> lights, Matrix toTarget, Int2 size, float time)
    {
        if (lights.Count == 0 || Surface is not { } surface) return;
        _sparks.Clear();
        var src = glow.Bounds;
        foreach (var g in lights)
        {
            var path = g.B - g.A;
            float length = path.Length();
            if (g.Line && length < .5f) continue;
            if (g.Mark == BossMarkKind.Wall && length < 48f) continue; // 촉수 외곽의 잘게 나뉜 마디
            var side = g.Line ? new Vector2(-path.Y, path.X) / length : default;
            int count = g.Mark switch
            {
                BossMarkKind.Shot => 2,
                BossMarkKind.Wall => 9,
                _ => g.Line ? 26 : Math.Clamp((int)(g.Size * .56f), 12, 88),
            };
            if (g.Magic == WarningMagic.Bile) count /= 2;   // 담즙은 기포가 끓으므로 떠오르는 방울은 드물다
            var hue = WarningPalette.Of(g.Magic).Mote;
            for (uint i = 0; i < count; ++i)
            {
                float a = StableHash.ToUnit(StableHash.Of(i, 51));
                float b = StableHash.ToUnit(StableHash.Of(i, 84));
                float cycle = time * (1.35f + .95f * b) + a * 7;
                float age = cycle - MathF.Floor(cycle);
                float u = StableHash.ToUnit(StableHash.Of(i, (uint)cycle, 97));
                Vector2 pos;
                if (g.Line)
                {
                    float along = u * .7f + .3f * age;
                    pos = g.A + path * along + side * ((2 * a - 1) * g.Size * .88f);
                }
                else
                {
                    var (sin, cos) = MathF.SinCos(MathF.Tau * u + .38f * age);
                    pos = g.A + new Vector2(cos, sin) * (g.Size * (.98f - .23f * a - .22f * age * age));
                }
                var local = pos - surface.Camera;
                var edge = surface.Edge;
                if (edge.Z > 0 && local.Y + edge.Y + MathF.Abs(local.X + edge.X) * .5f > edge.Z) continue;
                pos.Y -= age * (6 + 17 * b);
                float brightness = MathF.Sin(MathF.PI * age) * (.5f + .5f * g.Progress);
                float r = .85f + .68f * b;
                _sparks.Add((glow, src, new RectF(pos.X - 5*r, pos.Y - 5*r, pos.X + 5*r, pos.Y + 5*r), g.Color.ToXna(.48f * brightness)));
                _sparks.Add((glow, src, new RectF(pos.X - r, pos.Y - 2*r, pos.X + r, pos.Y + 2*r), hue * brightness));
            }
        }
        DrawDecals(batch, _sparks, toTarget, size);
    }

    /// <summary>바닥 면에 맞출 때 쓰는 버퍼(셰이더 빛의 바닥 y·법선 — 둘 다 WorldRT 크기·카메라 기준). 프레임마다 <c>WorldRenderer</c> 가 넣는다. null = 화면에 그대로.</summary>
    public readonly record struct GlowSurface(Texture2D Ground, Texture2D? Normal, Vector2 Camera, Vector2 ViewSize,
        Microsoft.Xna.Framework.Vector4 Edge);

    public GlowSurface? Surface { get; set; }

    public void Dispose()
    {
        _effect.Dispose();
        _ownedNoise?.Dispose();
    }
}
