using DiabloDefenceRemastered.Core.Sim.Projectiles;
using System.Text.Json;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 프로스트 노바 원화(2026-12-01 — <c>OwnAssets/effects/frost_nova/wave</c>, 사용자 "프로스트 노바 에셋 만들었어 반영"). 퍼지는 냉기 띠 한 장(16칸, 마지막 칸 생략).
/// 2026-12-03 사용자 "얼음 김이 전기 노바처럼 퍼지게, 모양·각도도 전기 노바와 같게": 프로스트 노바도 전기 노바와 같은 <c>nova</c> 패턴 — 바닥(2:1)으로 퍼지는 고리 하나
/// (<see cref="NovaWave"/>, 적마다 한 번, 벽 뒤엔 안 닿음). 예전엔 발 16~24개가 화면 원으로 퍼져 띠(바닥 2:1)보다 위아래로 멀리 맞혔고, 김은 발마다 바퀴살처럼 남았다.
/// 띠 반경 = 고리 반경(<see cref="NovaWave.Radius"/> — 판정과 같음), 칸 = 반경 / 끝 반경. 원화의 칸별 밝은 앞선 지름(<c>source_ellipse_diameters</c>)으로
/// 쿼드 크기를 칸마다 맞춰(가로 2R/폭, 세로 R/깊이 — 2:1 바닥) 앞선이 실제 반경에 놓인다. 원래 투사체 그림은 그리지 않고, 맞음 그림·빛·꼬리 김(FrostMist)은 그대로.
/// 빛 곱한 뒤(7층)에 칠 + 같은 그림을 약하게 덧그림. 못 읽으면 null(디아2 투사체 그림).
/// <para>색(2026-12-01 사용자 "너무 전기 마법처럼 보임 — 색 때문일까"): 처음엔 블리자드와 같은 짙은 파랑·덧그리기 0.5 라 번개 노바의 푸른 방전 고리와 겹쳐 보였다.
/// 얼음은 옅은 청록·흰 서리 쪽으로(<see cref="FrostTint"/>), 발광은 약하게(<see cref="Glow"/>).</para>
/// <para>가림(<c>FrostNova.fx</c>, 2026-12-01 사용자 "남은 거 적용" — 고리가 벽·기둥 위로 비쳤다): 바닥 y 버퍼로 앞에 선 벽·기둥·유닛 뒤의 바닥은 지우고,
/// 방향 마스크(각도마다 중심 → 고리 자리가 투사체 선으로 트였는지 — 판정의 벽 검사와 같은 <c>ProjectileLineClear</c>)를 곱해 벽 너머 방향은 띠도 끊는다.</para>
/// </summary>
public sealed class FrostNovaArt : IDisposable
{
    public const string TextureFile = "own/effects/frost_nova/wave.png", AnimationFile = "own/effects/frost_nova/wave.json";
    public const string ProjectileId = "pj_frost_nova";
    /// <summary>서리 색: 칠(옅은 청록 흰빛 — 원화 색을 거의 살림)·덧그리기(얕은 청록).</summary>
    public static readonly Rgb FrostTint = new(205, 232, 255), FrostGlowTint = new(150, 215, 245);
    /// <summary>덧그리기 세기(처음 0.5 — 전기처럼 빛나 0.2).</summary>
    public const float Glow = 0.2f;
    /// <summary>방향 마스크 칸 수(−π..π)·동시에 그릴 수 있는 시전 수.</summary>
    public const int MaskSize = 128, MaxWaves = 4;

    private readonly GraphicsDevice _device;
    private readonly Effect _effect;
    private readonly Vector2[] _origins, _diameters;
    private readonly Wave[] _pool = [new(), new(), new(), new()];
    private int _waveCount;
    private readonly Texture2D[] _masks = new Texture2D[MaxWaves];
    private readonly Color[] _maskData = new Color[MaskSize];

    private sealed class Wave
    {
        public Vector2 Center;
        public float Radius, Range;
        public bool Blocked;
    }

    private FrostNovaArt(GraphicsDevice device, Effect effect, Vector2[] origins, Vector2[] diameters) =>
        (_device, _effect, _origins, _diameters) = (device, effect, origins, diameters);

    public static bool IsTarget(Projectile p) => p.Def.Id == ProjectileId;
    /// <summary>
    /// 밝은 띠 원화를 그릴지(2026-12-03 사용자 "중간에 밝은 링이 아니라 얼음 안개·김이 노바 모양으로 퍼졌으면 — 지금은 전기 같아 보임" → 끔).
    /// 노바는 김 고리(<see cref="FrostMist"/> NovaRing)가 그린다. 띠 그리기·원화는 되돌릴 때를 위해 남긴다.
    /// </summary>
    public const bool ShowBand = false;
    /// <summary>퍼지는 고리(프로스트 노바 투사체이면서 <see cref="NovaWave"/> 고리).</summary>
    public static bool IsRing(Projectile p) => IsTarget(p) && NovaWave.IsTarget(p);

    /// <summary>고리 둘레 빛(번개 노바 <see cref="NovaArt.AddLights"/> 와 같은 자리 — 서리 색, 더 약하게). 벽 너머는 없음.</summary>
    public static void AddLights(WorldFrame frame, Projectile p, float interpolation)
    {
        if (p.Def.Light is not { } light) return;
        var radius = NovaWave.Radius(p, interpolation);
        var total = MathF.Max(1f, p.NovaRadius + p.RangeLeft);
        var energy = Math.Clamp(radius / 20f, 0f, 1f) * Math.Clamp((1f - radius / total) / 0.2f, 0f, 1f);
        if (energy <= 0.01f) return;
        for (var i = 0; i < 8; i++)
        {
            var point = p.Pos + NovaWave.Offset(radius, i * MathF.Tau / 8f);
            if (p.Def.BlockedByObstacles && frame.World.Nav is { } nav && !nav.ProjectileLineClear(p.Pos, point)) continue;
            frame.ShortLights.Add(new PointLight(point, light.Radius, light.Color, light.Intensity * energy * 0.2f, light.Height));   // 안개가 주인공 — 빛 고리로 보이지 않게 약하게
        }
    }

    public static FrostNovaArt? TryLoad(GraphicsDevice device, IAppLog log)
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Assets", AnimationFile.Replace('/', Path.DirectorySeparatorChar))));
            var a = doc.RootElement;
            static Vector2[] Pairs(JsonElement e) => e.EnumerateArray().Select(o => new Vector2(o[0].GetSingle(), o[1].GetSingle())).ToArray();
            var origins = Pairs(a.GetProperty("origins"));
            var diameters = Pairs(a.GetProperty("source_ellipse_diameters"));
            if (a.GetProperty("columns").GetInt32() != 4 || a.GetProperty("rows").GetInt32() != 4 || origins.Length != 16 || diameters.Length != 16
                || origins.Any(o => !float.IsFinite(o.X + o.Y) || o.X is < 0f or > 1f || o.Y is < 0f or > 1f)
                || diameters.Any(d => !float.IsFinite(d.X + d.Y) || d.X <= 0f || d.Y <= 0f))
                throw new InvalidDataException("프로스트 노바 4×4·16프레임 규격이 잘못되었습니다");
            var effect = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "FrostNova.mgfxo")));
            log.Info("FROSTNOVA shader=on frames=16");
            return new FrostNovaArt(device, effect, origins, diameters);
        }
        catch (Exception e)
        {
            log.Info($"FROSTNOVA shader=off reason=\"{e.GetType().Name}: {e.Message}\"");
            return null;
        }
    }

    /// <summary>
    /// 띠를 그린다(빛 곱한 뒤). 같은 시전의 투사체 중 처음 만난 것으로 중심·반경을 잡는다.
    /// <paramref name="ground"/> = 바닥 y 버퍼(없으면 가리지 않음 — 셰이더 빛이 꺼진 경우), <paramref name="camera"/>·<paramref name="viewSize"/> = 월드 px.
    /// </summary>
    public void Draw(SpriteBatch batch, Texture2D? texture, World world, float interpolation, Matrix toTarget, Int2 size,
                     Texture2D? ground, Vector2 camera, Vector2 viewSize)
    {
        if (texture is null) return;
        Collect(world, interpolation);
        if (_waveCount == 0) return;
        for (var i = 0; i < _waveCount; i++) BuildMask(i, _pool[i], world);
        var p = _effect.Parameters;
        p["MatrixTransform"]?.SetValue(toTarget * Matrix.CreateOrthographicOffCenter(0, size.X, size.Y, 0, 0, -1));
        p["Camera"]?.SetValue(camera.ToXna());
        p["ViewSize"]?.SetValue(viewSize.ToXna());
        p["Occlude"]?.SetValue(ground is null ? 0f : 1f);
        if (ground is not null) p["GroundTexture"]?.SetValue(ground);
        for (var pass = 0; pass < 2; pass++)
        {
            batch.Begin(SpriteSortMode.Immediate, pass == 0 ? BlendState.AlphaBlend : GlowBlend, SamplerState.LinearClamp, DepthStencilState.None, null, _effect);
            for (var i = 0; i < _waveCount; i++)
            {
                var w = _pool[i];
                var frame = Math.Clamp((int)(w.Radius / w.Range * 15f), 0, 14);   // 16번째(빈 칸)는 그리지 않음
                var r = MathF.Max(2f, w.Radius);
                var quad = new Vector2(2f * r / _diameters[frame].X, r / _diameters[frame].Y);
                p["FrameRect"]?.SetValue(new Microsoft.Xna.Framework.Vector4(frame % 4 / 4f + 0.5f / texture.Width, frame / 4 / 4f + 0.5f / texture.Height,
                                                                            0.25f - 1f / texture.Width, 0.25f - 1f / texture.Height));
                p["Center"]?.SetValue(w.Center.ToXna());
                p["MaskTexture"]?.SetValue(_masks[i]);
                var color = pass == 0 ? FrostTint.ToXna(1f) : FrostGlowTint.ToXna(Glow);
                batch.Draw(texture, w.Center.ToXna(), null, color, 0f,
                    new XnaVector2(texture.Width * _origins[frame].X, texture.Height * _origins[frame].Y),
                    new XnaVector2(quad.X / texture.Width, quad.Y / texture.Height), SpriteEffects.None, 0f);
            }
            batch.End();
        }
    }

    /// <summary>
    /// 퍼지는 고리(<see cref="IsRing"/>)마다 띠 하나. 중심 = 쏜 자리(고리 투사체는 움직이지 않음), 반경 = 보간한 고리 반경(판정과 같음),
    /// 끝 반경 = 지금 반경 + 남은 거리. 할당 없이 미리 만든 Wave 를 다시 쓴다.
    /// </summary>
    private void Collect(World world, float interpolation)
    {
        _waveCount = 0;
        foreach (var p in world.Projectiles.Items)
        {
            if (p.Removed || !IsRing(p) || _waveCount >= MaxWaves) continue;
            var w = _pool[_waveCount++];
            w.Center = p.Pos;
            w.Radius = NovaWave.Radius(p, interpolation);
            w.Range = MathF.Max(1f, p.NovaRadius + p.RangeLeft);
            w.Blocked = p.Def.BlockedByObstacles;
        }
    }

    /// <summary>
    /// 방향 마스크: 칸 각도(바닥 2:1 을 편 각 — 셰이더 <c>atan2(2dy, dx)</c>, <see cref="NovaWave.Offset"/> 의 각과 같음)마다 중심 → 지금 고리 자리가 트였으면 1, 벽에 막혔으면 0.
    /// 판정(<c>HitNova</c>)이 적마다 같은 선 검사를 하므로 띠가 끊긴 쪽 적은 맞지 않는다.
    /// </summary>
    private void BuildMask(int index, Wave w, World world)
    {
        _masks[index] ??= new Texture2D(_device, MaskSize, 1, false, SurfaceFormat.Color);
        FillMask(_masks[index], _maskData, world, w.Center, w.Radius, w.Blocked);
    }

    internal static void FillMask(Texture2D mask, Color[] data, World world, Vector2 center, float radius, bool blocked)
    {
        var r = MathF.Max(1f, radius);
        var nav = blocked ? world.Nav : null;
        for (var i = 0; i < MaskSize; i++)
        {
            var a = ((i + 0.5f) / MaskSize - 0.5f) * MathF.Tau;
            var open = nav is null || nav.ProjectileLineClear(center, center + NovaWave.Offset(r, a));
            data[i] = open ? Color.White : Color.Transparent;
        }
        mask.SetData(data);
    }

    private static readonly BlendState GlowBlend = new()
    {
        Name = "FrostNovaGlow",
        ColorSourceBlend = Blend.One, ColorDestinationBlend = Blend.One,
        AlphaSourceBlend = Blend.Zero, AlphaDestinationBlend = Blend.One,
    };

    public void Dispose()
    {
        _effect.Dispose();
        foreach (var m in _masks) m?.Dispose();
    }
}
