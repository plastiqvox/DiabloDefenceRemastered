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
    /// <summary>주인공에게만 더하는 달빛 테. 둘레가 어두울수록 또렷하고, 밝은 불 옆에서는 <see cref="MoonLeast"/>까지 묻힌다. 스스로 빛나는 테두리로 보이지 않게 위쪽 두 방향에서만 온다.
    /// 납골당은 바닥이 숲보다 밝아 같은 세기로는 묻히므로 <see cref="MoonIndoors"/> 배로 비춘다.</summary>
    public const float MoonLeast = 0.7f, MoonIndoors = 1.8f;
    private static readonly (Vector2 Dir, float Power)[] Moon = [(Vector2.Normalize(new(-.55f, -.84f)), .42f), (Vector2.Normalize(new(.80f, -.60f)), .24f)];
    private static readonly Vector3 MoonColor = new(.60f, .74f, .95f);
    /// <summary>밝은 불에 둘러싸였을 때 주인공의 머리와 어깨 깃을 드는 세기, 들기 시작하는 둘레 불빛과 다 드는 불빛, 따라가는 시간(초). 폭발마다 번쩍이지 않게 천천히 따라간다.</summary>
    private const float Lift = .95f, LiftFrom = .18f, LiftFull = .85f, LiftTime = .22f;
    private static readonly Vector3 LiftColor = new(1f, .97f, .93f);
    private float _lift, _liftAt;
    internal ClearingShade Shade;
    /// <summary>적이 가까이 있는가. 싸움이 없는 곳의 화로와 촛불 곁에서는 주인공을 들지 않는다(깃 끝이 빛나는 테두리처럼 떴다).</summary>
    internal bool Fray;
    internal const float FrayRange = 480f;
    /// <summary>화상 불꽃이 몸 윤곽 위로 솟는 높이(잔불만 이는 보스, 활활 타는 적)와 옆으로 흔들리는 폭. 크기 1에서 월드 px.</summary>
    internal const float EmberReach = 12f, FlameReach = 26f, FlameSway = 8f;

    /// <summary>화상은 도약을 반영한 그림 기준점에 붙이고, 가림 판정은 원래 발 위치를 따른다. <c>BurnScale</c> = 불꽃 크기(보스 1), <c>Soot</c> = 검댕의 짙기, <c>Flare</c> = 불길의 기세(보스 0, 일반 적 1), <c>Bare</c> = 그을지 않는 자리.</summary>
    public readonly record struct Affliction(float Shock, float Burn, float Frost, float Seed, float Discharge = 0f,
        float GhoulGlow = 0f, Vector2? BurnAnchor = null, float BurnScale = 1f, float Soot = 0f, float Flare = 0f, Vector2? Bare = null, Fold Fold = default);
    /// <summary>바탕이 어두운 적에게 더하는 은은한 면빛. <c>High</c> = 발에서 어깨까지(월드 px), 0 이면 없음.</summary>
    public readonly record struct Fold(Vector3 Color, float High)
    {
        /// <summary>비탄의 신부는 바랜 면사포 빛, 구울은 마른 가죽 빛, 해골 대장은 묵은 뼈와 무명의 빛이다. 둘레가 어두워도 이만큼은 보이고, 불빛 아래에서는 조금 더 뜬다.</summary>
        public static Fold Of(string enemy, float scale) => enemy switch
        {
            "mourning_bride" => new(new(.30f, .27f, .28f), 66f * scale),
            "ghoul" => new(new(.31f, .27f, .19f), 52f * scale),
            "skeleton_captain" => new(new(.27f, .25f, .22f), 78f * scale),
            _ => default
        };
    }
    /// <summary>림라이트를 받을 그림 하나(그린 그림 그대로, 알파 = 안개 등 투명도).</summary>
    public readonly record struct Target(Texture2D Texture, Rectangle Source, RectF Dest, Vector2 Foot, float Alpha, Affliction Status, bool Hero);

    private readonly Effect _effect;
    private readonly List<Target> _targets = new(128);

    // 알파는 화상의 검댕만 쓴다. 나머지 빛은 알파 0이라 그대로 더해진다.
    private static readonly BlendState Light = new()
    {
        Name = "RimLight",
        ColorBlendFunction = BlendFunction.Add, ColorSourceBlend = Blend.One, ColorDestinationBlend = Blend.InverseSourceAlpha,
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

    internal (Vector2 Floor, float GlowY, float Lift, float Heat)? Hearth;

    public void Clear()
    {
        _targets.Clear();
        Hearth = null;
    }

    public void Add(Texture2D texture, Rectangle source, RectF dest, Vector2 foot, float alpha, Affliction status = default, bool hero = false)
    {
        if (alpha > 0.05f) _targets.Add(new Target(texture, source, dest, foot, alpha, status, hero));
    }

    /// <summary>
    /// 지금 걸린 타깃(<c>WorldRT</c>)에 더한다. <paramref name="toTarget"/> = 월드 → 타깃 px, <paramref name="flatHeight"/> = 높이 0 인 빛을 볼 높이(월드 px), <paramref name="indoors"/> = 벽으로 둘러싸인 방인가.
    /// </summary>
    public void Draw(SpriteBatch batch, Matrix toTarget, Int2 targetSize, ReadOnlySpan<PointLight> lights, Vector2 camera, Vector2 viewSize,
                     RenderTarget2D ground, float flatHeight, float time, bool indoors, float valleyLift)
    {
        if (_targets.Count == 0) return;
        var p = _effect.Parameters;
        p["Time"]?.SetValue(time);
        Shade.Apply(p);
        var plumage = _effect.Techniques["Plumage"];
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
        batch.Begin(SpriteSortMode.Immediate, Light, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone, _effect);
        foreach (var t in _targets)
        {
            // 등불 높이는 평면 기준이고 그림은 이미 계단을 올라선 자리다.
            var lift = t.Hero ? valleyLift : 0f;
            var chest = lift + (t.Foot.Y - lift - t.Dest.Y0) * 0.5f;
            var n = 0;
            var lit = 0f;
            for (var i = 0; i < lights.Length; i++)
            {
                var (pos, radius, color, k, height, lantern) = lights[i];
                var lh = height > 0f ? height : flatHeight;
                var floor = new Vector2(pos.X - t.Foot.X, pos.Y - t.Foot.Y);
                var v = 1f - new Vector3(floor.X, floor.Y * lights[i].FloorAspect, lh - chest).Length() / radius;
                if (v <= 0f) continue;
                if (!lantern) lit += v * v * k;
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
            if (n == 0 && t.Status == default && !t.Hero) continue;
            var tex = t.Texture;
            p["SrcMin"]?.SetValue(new XnaVector2((t.Source.X + 0.5f) / tex.Width, (t.Source.Y + 0.5f) / tex.Height));
            p["SrcMax"]?.SetValue(new XnaVector2((t.Source.Right - 0.5f) / tex.Width, (t.Source.Bottom - 0.5f) / tex.Height));
            p["FootY"]?.SetValue(t.Foot.Y);
            // 조명 개수와 무관하게 상태 무늬는 한 번만 더한다. 같은 몸 마스크와 지형 깊이를 쓴다.
            if (t.Status != default)
            {
                _effect.CurrentTechnique = status;
                var (dest, source) = (t.Dest, t.Source);
                if (t.Status.BurnAnchor is { } anchor)
                {
                    _effect.CurrentTechnique = smoulder;
                    p["BurnAnchor"].SetValue(new XnaVector2(anchor.X, anchor.Y));
                    p["BurnScale"].SetValue(t.Status.BurnScale);
                    p["Soot"].SetValue(t.Status.Soot);
                    p["Flare"].SetValue(t.Status.Flare);
                    var reach = float.Lerp(EmberReach, FlameReach, t.Status.Flare);
                    p["FlameReach"].SetValue(reach);
                    p["Bare"].SetValue(t.Status.Bare is { } bare ? new Microsoft.Xna.Framework.Vector3(bare.X, bare.Y, 15f) : new Microsoft.Xna.Framework.Vector3(0f, 0f, 1e-3f));
                    // 몸에 맞춰 잘라 묶은 칸은 여백이 없다. 불꽃이 솟을 자리만큼 원본과 화면 사각형을 같은 비율로 넓힌다.
                    var (sx, sy) = (dest.Width / source.Width, dest.Height / source.Height);
                    var side = (int)MathF.Ceiling(FlameSway * t.Status.BurnScale / sx);
                    var rise = (int)MathF.Ceiling(reach * t.Status.BurnScale / sy);
                    source = new Rectangle(source.X - side, source.Y - rise, source.Width + side * 2, source.Height + rise);
                    dest = new RectF(dest.X0 - side * sx, dest.Y0 - rise * sy, dest.X1 + side * sx, dest.Y1);
                }
                p["PhaseSeed"]?.SetValue(t.Status.Seed);
                p["Discharge"]?.SetValue(t.Status.Discharge);
                p["GhoulGlow"]?.SetValue(t.Status.GhoulGlow);
                var fold = t.Status.Fold;
                var sheen = fold.Color * ((.72f + .28f * Math.Min(1f, lit * 1.6f)) * (1f - .7f * t.Status.Frost));
                p["Folds"]?.SetValue(new Microsoft.Xna.Framework.Vector4(sheen.X, sheen.Y, sheen.Z, fold.High));
                BatchX.Blit(batch, tex, dest, source, new Color(t.Status.Shock, t.Status.Burn, t.Status.Frost, t.Alpha));
            }
            _effect.CurrentTechnique = rim;
            for (var s = 0; s < n; s++)
            {
                var (w, dir, rgb) = best[s];
                var c = rgb * MathF.Min(1f, w * Strength) * t.Alpha;
                p["LightDir"]?.SetValue(new XnaVector2(dir.X, dir.Y));
                BatchX.Blit(batch, tex, t.Dest, t.Source, new Color(c.X, c.Y, c.Z, 1f));
            }
            if (!t.Hero) continue;
            if (Hearth is { } fire)
            {
                var delta = fire.Floor - t.Foot;
                var fall = 1f - (delta * new Vector2(1, 2)).Length() / 320f;
                var dir = new Vector2(delta.X, fire.GlowY - (t.Foot.Y - fire.Lift - 42f));
                if (fall > 0 && dir.LengthSquared() > 0.01f)
                {
                    dir = Vector2.Normalize(dir);
                    var k = fall * fall * (0.29f + 0.14f * fire.Heat) * t.Alpha;
                    _effect.CurrentTechnique = _effect.Techniques["Hearth"];
                    p["LightDir"].SetValue(new XnaVector2(dir.X, dir.Y));
                    p["Lift"].SetValue(fire.Lift);
                    BatchX.Blit(batch, tex, t.Dest, t.Source, new Color(k, k * 0.43f, k * 0.14f, 1f));
                    _effect.CurrentTechnique = rim;
                }
            }
            var goal = Fray ? Math.Clamp((lit - LiftFrom) / (LiftFull - LiftFrom), 0f, 1f) : 0f;
            var step = time - _liftAt;
            _lift = step is < 0f or > .5f ? goal : _lift + (goal - _lift) * (1f - MathF.Exp(-step / LiftTime));
            _liftAt = time;
            if (_lift > .01f)
            {
                var c = LiftColor * (Lift * _lift * t.Alpha);
                _effect.CurrentTechnique = plumage;
                BatchX.Blit(batch, tex, t.Dest, t.Source, new Color(c.X, c.Y, c.Z, 1f));
                _effect.CurrentTechnique = rim;
            }
            var dark = Math.Clamp(1f - lit, MoonLeast, 1f) * (indoors ? MoonIndoors : 1f) * t.Alpha;
            // 제사장에서는 탑으로 올라갈수록 호수 쪽 달빛을 등지고 선다. 화로 곁은 원래 비율을 유지한다.
            var open = Math.Clamp((lift / RoomHeightMap.ZPx - 1f) / 4f, 0f, 1f);
            foreach (var (dir, power) in Moon)
            {
                var c = MoonColor * ((power + open * (dir.X > 0f ? .42f : -.24f)) * dark);
                p["LightDir"]?.SetValue(new XnaVector2(dir.X, dir.Y));
                BatchX.Blit(batch, tex, t.Dest, t.Source, new Color(c.X, c.Y, c.Z, 1f));
            }
        }
        batch.End();
    }

    public void Dispose() => _effect.Dispose();
}
