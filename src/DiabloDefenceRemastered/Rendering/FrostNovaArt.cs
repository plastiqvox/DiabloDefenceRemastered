using System.Text.Json;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 프로스트 노바 원화(2026-12-01 — <c>OwnAssets/effects/frost_nova/wave</c>, 사용자 "프로스트 노바 에셋 만들었어 반영"). 퍼지는 냉기 띠 한 장(16칸, 마지막 칸 생략).
/// 노바는 투사체 여러 발(패턴 fan)이라 같은 틱·같은 무기 칸에서 나간 <c>pj_frost_nova</c> 를 한 시전으로 묶어 띠 하나만 그린다(발마다 그리면 겹친다).
/// 띠 반경 = 실제 날아간 거리(속도 × 나이 — 가로로는 피해 판정과 같음. 발은 화면 원으로 퍼지고 띠는 바닥 2:1 이라 위아래는 띠가 발의 절반 자리), 칸 = 거리 / 사거리. 원화의 칸별 밝은 앞선 지름(<c>source_ellipse_diameters</c>)으로
/// 쿼드 크기를 칸마다 맞춰(가로 2R/폭, 세로 R/깊이 — 2:1 바닥) 앞선이 실제 반경에 놓인다. 원래 투사체 그림은 그리지 않고, 맞음 그림·빛·꼬리 김(FrostMist)은 그대로.
/// 빛 곱한 뒤(7층)에 칠 + 같은 그림을 약하게 덧그림. 못 읽으면 null(디아2 투사체 그림).
/// <para>색(2026-12-01 사용자 "너무 전기 마법처럼 보임 — 색 때문일까"): 처음엔 블리자드와 같은 짙은 파랑·덧그리기 0.5 라 번개 노바의 푸른 방전 고리와 겹쳐 보였다.
/// 얼음은 옅은 청록·흰 서리 쪽으로(<see cref="FrostTint"/>), 발광은 약하게(<see cref="Glow"/>).</para>
/// <para>가림(<c>FrostNova.fx</c>, 2026-12-01 사용자 "남은 거 적용" — 고리가 벽·기둥 위로 비쳤다): 바닥 y 버퍼로 앞에 선 벽·기둥·유닛 뒤의 바닥은 지우고,
/// 살아 있는 발 방향으로 만든 방향 마스크를 곱해 벽에 막혀 사라진 방향은 띠도 끊는다(그 방향 발이 사라진 순간부터).</para>
/// </summary>
public sealed class FrostNovaArt : IDisposable
{
    public const string TextureFile = "own/effects/frost_nova/wave.png", AnimationFile = "own/effects/frost_nova/wave.json";
    public const string ProjectileId = "pj_frost_nova";
    /// <summary>서리 색: 칠(옅은 청록 흰빛 — 원화 색을 거의 살림)·덧그리기(얕은 청록).</summary>
    public static readonly Rgb FrostTint = new(205, 232, 255), FrostGlowTint = new(150, 215, 245);
    /// <summary>덧그리기 세기(처음 0.5 — 전기처럼 빛나 0.2).</summary>
    public const float Glow = 0.2f;
    /// <summary>방향 마스크 칸 수(−π..π — 24발 간격 15° 의 끊김 폭보다 칸이 잘게)·동시에 그릴 수 있는 시전 수.</summary>
    public const int MaskSize = 128, MaxWaves = 4;

    private readonly GraphicsDevice _device;
    private readonly Effect _effect;
    private readonly Vector2[] _origins, _diameters;
    private readonly Wave[] _pool = [new(), new(), new(), new()];
    private int _waveCount;
    /// <summary>시전별 발 사이 각(본 것 중 가장 좁은 이웃 간격 — 막힌 발이 빠져도 남은 이웃 둘이면 정확).</summary>
    private readonly Dictionary<(int Tick, int Slot), float> _spacing = [];
    private readonly List<(int Tick, int Slot)> _stale = new(MaxWaves);
    private readonly Texture2D[] _masks = new Texture2D[MaxWaves];
    private readonly Color[] _maskData = new Color[MaskSize];

    private sealed class Wave
    {
        public int Tick, Slot;
        public Vector2 Center;
        public float Radius, Range;
        public readonly List<float> Angles = new(32);
    }

    private FrostNovaArt(GraphicsDevice device, Effect effect, Vector2[] origins, Vector2[] diameters) =>
        (_device, _effect, _origins, _diameters) = (device, effect, origins, diameters);

    public static bool IsTarget(Projectile p) => p.Def.Id == ProjectileId;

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
        for (var i = 0; i < _waveCount; i++) BuildMask(i, _pool[i]);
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
    /// 살아 있는 노바 발을 시전(생긴 틱·무기 칸)으로 묶는다. 중심 = 쏜 자리(직선이라 <c>Pos − Vel·Age</c> — 어느 발로 잡아도 같아 기준 발이 사라져도 안 튐),
    /// 반경 = 그리는 순간의 거리. 투사체는 틱 시작에 PrevPos 를 맞춘 뒤 Age 와 Pos 를 함께 늘리므로 보간 자리는 Age − Dt + t·Dt 시각이다
    /// (Age + t·Dt 로 잡으면 한 틱 — 속도 300 이면 5px — 앞서 발·빛보다 띠가 앞섰다). 할당 없이 미리 만든 Wave 를 다시 쓴다.
    /// </summary>
    private void Collect(World world, float interpolation)
    {
        _waveCount = 0;
        var t = Math.Clamp(interpolation, 0f, 1f);
        foreach (var p in world.Projectiles.Items)
        {
            if (p.Removed || !IsTarget(p)) continue;
            var speed = p.Vel.Length();
            if (speed <= 0f) continue;
            Wave? wave = null;
            for (var i = 0; i < _waveCount; i++)
                if (_pool[i].Tick == p.SpawnTick && _pool[i].Slot == p.WeaponSlot) { wave = _pool[i]; break; }
            if (wave is null)
            {
                if (_waveCount >= MaxWaves) continue;
                wave = _pool[_waveCount++];
                wave.Tick = p.SpawnTick;
                wave.Slot = p.WeaponSlot;
                wave.Center = p.Pos - p.Vel * p.Age;
                wave.Radius = speed * MathF.Max(0f, p.Age - World.Dt + t * World.Dt);
                wave.Range = MathF.Max(1f, p.Def.Range ?? 240f);
                wave.Angles.Clear();
            }
            wave.Angles.Add(MathF.Atan2(p.Vel.Y, p.Vel.X));
        }
        // 끝난 시전의 간격 기록은 버림
        _stale.Clear();
        foreach (var key in _spacing.Keys)
            if (!HasWave(key)) _stale.Add(key);
        foreach (var key in _stale) _spacing.Remove(key);
        for (var i = 0; i < _waveCount; i++)
        {
            var w = _pool[i];
            w.Angles.Sort();
            var gap = MinGap(w.Angles);
            var key = (w.Tick, w.Slot);
            _spacing[key] = _spacing.TryGetValue(key, out var seen) ? MathF.Min(seen, gap) : gap;
        }
    }

    private bool HasWave((int Tick, int Slot) key)
    {
        for (var i = 0; i < _waveCount; i++)
            if (_pool[i].Tick == key.Tick && _pool[i].Slot == key.Slot) return true;
        return false;
    }

    /// <summary>정렬된 각도에서 이웃(끝↔처음 포함) 사이 가장 좁은 간격. 한 발뿐이면 한 바퀴.</summary>
    private static float MinGap(List<float> sorted)
    {
        if (sorted.Count < 2) return MathF.Tau;
        var gap = sorted[0] + MathF.Tau - sorted[^1];
        for (var i = 1; i < sorted.Count; i++) gap = MathF.Min(gap, sorted[i] - sorted[i - 1]);
        return MathF.Max(gap, 1e-3f);
    }

    /// <summary>
    /// 방향 마스크: 칸 각도에서 가장 가까운 살아 있는 발까지의 각 거리(best)를 발 사이 절반(half)과 견준다. 이웃 두 발 한가운데(best = half)까지는 1,
    /// 사라진 발 자리(best ≈ 2·half)는 0, 사이(1.1~1.8·half)는 부드럽게. 처음엔 0.75~1.25·half 라 한 발만 막혀도 남은 발 사이마다 반 밝기 홈이 생겼다.
    /// </summary>
    private void BuildMask(int index, Wave w)
    {
        _masks[index] ??= new Texture2D(_device, MaskSize, 1, false, SurfaceFormat.Color);
        var half = 0.5f * _spacing.GetValueOrDefault((w.Tick, w.Slot), MathF.Tau);
        for (var i = 0; i < MaskSize; i++)
        {
            var a = ((i + 0.5f) / MaskSize - 0.5f) * MathF.Tau;
            var best = float.MaxValue;
            foreach (var b in w.Angles)
            {
                var d = MathF.Abs(MathF.IEEERemainder(a - b, MathF.Tau));
                if (d < best) best = d;
            }
            var k = Math.Clamp((best - half * 1.1f) / (half * 0.7f), 0f, 1f);
            var c = (byte)MathF.Round((1f - k * k * (3f - 2f * k)) * 255f);
            _maskData[i] = new Color(c, c, c, c);
        }
        _masks[index].SetData(_maskData);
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
