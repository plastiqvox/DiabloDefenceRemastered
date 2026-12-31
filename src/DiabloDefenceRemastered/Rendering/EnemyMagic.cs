using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>적 탄막과 등급 오라. 시뮬레이션의 위치를 보간해 점광원과 그림이 한 중심을 따라간다.</summary>
internal sealed class EnemyMagic : IDisposable
{
    private readonly record struct Shot(Vector2 Foot, Vector2 Direction, float Lift, float Size, float Seed, float Age, Rgb Tint, float Travel = 0f, Vector2 Shift = default);
    private readonly record struct Veil(Vector2 Foot, float Width, float Height, float Phase, Rgb Tint, float Alpha);
    private readonly List<Shot> _arrows = new(24), _lances = new(2), _souls = new(80), _hits = new(12);
    private readonly record struct Sentence(Vector2 Foot, float Radius, float Seed, float Age);
    internal const string SentenceEffect = "royal_sentence";
    private const string JudgmentEffect = "royal_judgment";
    private readonly List<Sentence> _sentences = new(3), _judgments = new(1);
    private readonly List<Veil> _veils = new(16);
    private readonly record struct Shard(Vector2 Foot, Vector2 Center, Vector2 Dir, float Seed, float Age, float Alpha);
    private readonly List<Shard> _shards = new(24);
    private readonly List<Veil> _hems = new(8);
    private Effect? _shader;
    public bool HasShader => _shader is not null;
    private Texture3D? _ownedNoise;

    /// <summary>이셀라의 화살이 활에서 떠난 자리. Offset = 판정 경로에서 벗어난 만큼.</summary>
    private readonly record struct Release(Vector2 Offset, float Reach, int Tick);
    private readonly Dictionary<EntityId, Release> _releases = [];
    private readonly List<EntityId> _stale = [];

    public void Load(GraphicsDevice device, IAppLog log, Texture3D? sharedNoise)
    {
        try
        {
            _shader = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "EnemyMagic.mgfxo")));
            // 화염과 같은 잡음을 읽는다. 화염 셰이더를 못 읽은 경우에만 별도로 만든다.
            _shader.Parameters["NoiseVolume"].SetValue(sharedNoise ?? (_ownedNoise = VolumeFireArt.NoiseTexture(device)));
            log.Info("ENEMYMAGIC shader=on");
        }
        catch (Exception e)
        {
            Dispose();
            log.Info($"ENEMYMAGIC shader=off fallback=primitives reason=\"{e.Message}\"");
        }
    }

    // 비탄의 신부가 팔을 내민 높이에서 출발해 서서히 낮아진다. 파편과 잔광이 같은 궤도를 쓴다.
    public const string ShardId = "pj_mourning_shard";
    public const float ShardLaunchHeight = 52f;

    public static float ShardHeight(float age)
    {
        var t = Math.Clamp(age / 0.62f, 0f, 1f);
        return ShardLaunchHeight - (ShardLaunchHeight - 18f) * t * t * (3f - 2f * t);
    }

    public void Begin()
    {
        _arrows.Clear();
        _lances.Clear();
        _souls.Clear();
        _hits.Clear();
        _sentences.Clear();
        _judgments.Clear();
        _veils.Clear();
        _hems.Clear();
        _shards.Clear();
    }

    public bool AddShard(Vector2 foot, Vector2 center, Vector2 dir, float seed, float age, float alpha)
    {
        if (_shader is null) return false;
        _shards.Add(new Shard(foot, center, dir, seed, age, alpha));
        return true;
    }

    public bool AddProjectile(WorldFrame f, Projectile p, CarriedLightDef light, float interpolation)
    {
        if (light.Fx is not (LightFx.AshArrow or LightFx.SoulOrb)) return false;
        var arrow = light.Fx == LightFx.AshArrow;
        var foot = Vector2.Lerp(p.PrevPos, p.Pos, interpolation);
        var dir = p.Vel.LengthSquared() > 0.001f ? Vector2.Normalize(p.Vel) : Vector2.UnitX;
        var age = Math.Max(0f, p.Age - (1f - interpolation) * World.Dt);
        var seed = StableHash.ToUnit(StableHash.Of(p.Id.Key));
        var pulse = MathF.Sin(age * (arrow ? 31f : 9f) + seed * MathF.Tau);
        var lift = light.Height + (arrow ? 0f : 1.4f * pulse);
        var size = arrow ? 1f : p.Radius + 2.5f;
        var lance = p.Def.Id == BossWarningArt.LanceId;
        var shots = lance ? _lances : arrow ? _arrows : _souls;
        // 관통 화살의 꼬리는 실제 비행 거리만큼만 노출한다.
        var travel = age * p.Vel.Length();
        var shift = Vector2.Zero;
        if (arrow && ReleaseOf(f, p, dir, foot - dir * travel, lift, lance) is { Reach: > 0f } release)
            shift = IsellaBow.Settle(release.Offset, dir, travel, release.Reach, out dir);
        shots.Add(new Shot(foot, dir, lift, size, seed, age, light.Color, lance ? travel : 0f, shift));
        f.ShortLights.Add(new PointLight(foot + new Vector2(shift.X, 0f), light.Radius, light.Color, light.Intensity * (1f + 0.12f * pulse), lift - shift.Y));
        return true;
    }

    /// <summary>시위를 당긴 관통 화살. 촉에 불이 모이며, 겨누는 쪽을 활에서 바로 알린다. 얼굴을 덮지 않게 쏜 화살보다 작고 짧다. <paramref name="progress"/> = 예고 진행(0~1).</summary>
    public void AddDrawn(Enemy archer, Vector2 foot, Vector2 dir, float progress, int tick)
    {
        var grow = Math.Clamp((progress - .42f) / .5f, 0f, 1f);
        if (grow <= 0f) return;
        grow *= grow * (3f - 2f * grow);
        if (archer.PhaseIdx == 0) grow *= .55f;      // 활에 불이 붙기 전에는 작은 불씨만 맺힌다
        // 그림 속 화살촉에 불이 모인다.
        var hand = Bow(archer, BossWarningArt.Current(archer), tick, IsellaBody.Spot.Tip) - dir * 4f * grow;
        _lances.Add(new Shot(foot, dir, 0f, .34f + .16f * grow, StableHash.ToUnit(StableHash.Of(archer.Id.Key)), 0f, new Rgb(255, 110, 40), 12f + 20f * grow, hand));
    }

    // 지금 그려지는 장의 활 자리. 뛰어올랐으면 그만큼 높다.
    private static Vector2 Bow(Enemy archer, PatternAbility? pattern, int tick, IsellaBody.Spot spot) =>
        IsellaBody.Offset(archer, IsellaBody.Frame(archer, pattern, tick), spot, IsellaBody.Kick(archer, pattern, tick)) - new Vector2(0f, IsellaBody.Height(archer, pattern?.Def.Telegraph?.Time ?? 0f));

    // 처음 본 순간의 자세로 정한다. 쏜 뒤에 돌아서거나 착지해도 날아가는 화살은 흔들리지 않는다.
    private Release ReleaseOf(WorldFrame f, Projectile p, Vector2 dir, Vector2 start, float lift, bool lance)
    {
        if (_releases.TryGetValue(p.Id, out var known) && f.StageTick >= known.Tick) return known;
        if (_releases.Count > 128)
        {
            _stale.Clear();
            foreach (var (id, r) in _releases) if (f.StageTick < r.Tick || f.StageTick - r.Tick > 300) _stale.Add(id);
            foreach (var id in _stale) _releases.Remove(id);
        }
        var release = new Release(default, 0f, f.StageTick);
        // 광란의 불은 활이 아니라 온몸에서 터져 나온다.
        if (p.Age < 0.06f && f.World.Enemies.Get(p.Owner) is { Def.Id: "blackash" } archer && BossWarningArt.Current(archer, includeRecovery: true) is { Def.Id: not "frenzy" } pattern)
        {
            var hand = archer.Pos + Bow(archer, pattern, f.World.Tick - 1, IsellaBody.Spot.Grip);
            release = release with
            {
                Offset = hand - (start - Vector2.UnitY * lift),
                Reach = IsellaBow.Reach(Vector2.Distance(start, f.World.Hero.Pos))
            };
        }
        return _releases[p.Id] = release;
    }

    public void AddRainArrow(WorldFrame f, in AshRainArt arrow)
    {
        var color = new Rgb(255, 129, 38);
        var size = 1.32f * Math.Clamp(arrow.Age / 0.065f, 0f, 1f);
        _arrows.Add(new Shot(arrow.Foot, arrow.Direction, arrow.Lift, size, arrow.Seed, arrow.Age, color));
        // 바닥에 가까워질 때만 룬과 주변 돌을 비춘다.
        var heat = Math.Clamp(1f - arrow.Lift / 116f, 0f, 1f);
        if (heat > 0f)
            f.ShortLights.Add(new PointLight(arrow.Foot, 78f, color, 0.65f * heat, 5f + arrow.Lift / HydraPose.Projection));
    }

    public bool AddImpact(WorldFrame f, ActiveFx fx, EffectLightDef light, float interpolation)
    {
        var ev = fx.Event;
        if (ev.Def.Procedural is not ("ash_impact" or "soul_impact" or SentenceEffect or JudgmentEffect or MeteorArt.SlamEffect)) return false;
        var t = (f.StageTick - ev.Tick + interpolation) * World.Dt / (light.Duration ?? fx.Life);
        if (t < 0f || t >= 1f) return true;
        var seed = StableHash.ToUnit(StableHash.Of((uint)ev.Tick, (uint)ev.Pos.X, (uint)ev.Pos.Y));
        if (ev.Def.Procedural is SentenceEffect or JudgmentEffect)
        {
            // 보스의 원형 예고와 같은 경계. 회피했어도 처음 찍힌 바닥에서 터진다.
            float radius = ev.Radius + f.World.Hero.Radius;
            var seals = ev.Def.Procedural == JudgmentEffect ? _judgments : _sentences;
            seals.Add(new Sentence(ev.Pos, radius, seed, t));
            f.ShortLights.Add(new PointLight(ev.Pos, radius * light.RadiusMul, light.Color,
                light.Intensity * (1 - t) * (1 - t), 14 + radius * MathF.Min(1, t * 4)));
            return true;
        }
        _hits.Add(new Shot(ev.Pos, ev.Dir, 21f, 32f * fx.Scale, seed, t, ev.Def.Tint));
        f.ShortLights.Add(new PointLight(ev.Pos, 48f * fx.Scale * light.RadiusMul, light.Color, light.Intensity * (1f - t), 21f));
        return true;
    }

    public void AddAura(World world, Enemy enemy, Vector2 foot, float alpha)
    {
        if (!enemy.IsAlive || alpha <= 0f) return;
        EffectDef? aura = null;
        for (var i = 0; i < AffixSlots.MaxAffixes; i++)
            if (enemy.AffixIdx[i] >= 0 && world.Defs.Affixes[enemy.AffixIdx[i]].Overlay is { } overlay)
            {
                aura = overlay.Effect.Def;
                break;
            }

        var ranked = enemy.Rank != EnemyRank.Normal;
        var phase = StableHash.ToUnit(StableHash.Of(enemy.Id.Key)) * MathF.Tau;
        var width = Math.Clamp(enemy.Radius * 1.32f, 18f, 43f);
        var height = Math.Clamp(enemy.BodyTop * 0.78f, 40f, 122f);
        if (enemy.Def.Id == "mourning_bride")
            _hems.Add(new Veil(foot, 33f * enemy.Def.Scale, 54f * enemy.Def.Scale, phase, default, alpha));
        if (ranked || aura is not null)
        {
            var tint = aura?.Tint ?? enemy.Visual.GlowColor;
            _veils.Add(new Veil(foot, width, height, phase, tint, alpha * (enemy.Rank == EnemyRank.Unique ? 1f : 0.78f)));
        }
        if (aura is null && enemy.Visual.BuffOverlay > 0 && world.Defs.Buffs[enemy.Visual.BuffOverlay - 1].Overlay is { } buff)
            _veils.Add(new Veil(foot, width * 0.86f, height * 0.46f, phase, buff.Effect.Def.Tint, alpha * 0.48f));
    }

    public void Draw(SpriteBatch batch, Primitives prim, Matrix world, Int2 size, Texture2D? ground, Vector2 camera, Vector2 viewSize,
        float time, Microsoft.Xna.Framework.Vector4 roomEdge)
    {
        if (_veils.Count + _arrows.Count + _lances.Count + _souls.Count + _hits.Count + _hems.Count + _shards.Count + _sentences.Count + _judgments.Count == 0) return;
        if (_shader is null)
        {
            // 셰이더 초기화 실패 시에도 피해야 할 탄의 중심은 반드시 보인다.
            batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, transformMatrix: world);
            foreach (var s in _judgments)
            {
                float fade = 1 - s.Age;
                BatchX.Centered(batch, prim.Light, s.Foot, new Vector2(2 * s.Radius), new Color(196, 10, 28) * fade);
                BatchX.Centered(batch, prim.Ring, s.Foot, new Vector2(2 * s.Radius), new Color(255, 48, 62) * fade);
                BatchX.Centered(batch, prim.Ring, s.Foot, new Vector2(2 * s.Radius * MathF.Min(1, .15f + s.Age * 4)),
                    new Color(255, 168, 172) * fade);
            }
            foreach (var s in _sentences)
            {
                float fade = 1 - s.Age;
                BatchX.Centered(batch, prim.Ring, s.Foot, new Vector2(2 * s.Radius * MathF.Min(1, .28f + s.Age * 3)),
                    new Color(255, 72, 84) * fade);
                BatchX.Centered(batch, prim.Light, s.Foot - Vector2.UnitY * s.Radius * s.Age,
                    new Vector2(s.Radius * fade, 2 * s.Radius), new Color(222, 18, 36) * fade);
            }
            foreach (var shot in _lances)
                BatchX.Line(batch, prim.Pixel, shot.Foot + shot.Shift - shot.Direction * 60, shot.Foot + shot.Shift, 18, shot.Tint.ToXna());
            foreach (var shot in _arrows) BatchX.Centered(batch, prim.Diamond, shot.Foot + shot.Shift - Vector2.UnitY * shot.Lift, new Vector2(15f), shot.Tint.ToXna());
            foreach (var shot in _souls) BatchX.Centered(batch, prim.Circle, shot.Foot - Vector2.UnitY * shot.Lift, new Vector2(2f * shot.Size), shot.Tint.ToXna());
            foreach (var v in _veils) BatchX.Centered(batch, prim.Light, v.Foot - Vector2.UnitY * v.Height * 0.4f, new Vector2(v.Width * 3f, v.Height), v.Tint.ToXna(0.4f * v.Alpha));
            batch.End();
            return;
        }

        var p = _shader.Parameters;
        p["MatrixTransform"].SetValue(world * Matrix.CreateOrthographicOffCenter(0, size.X, size.Y, 0, 0, -1));
        p["Time"].SetValue(time);
        p["Camera"].SetValue(camera.ToXna());
        p["ViewSize"].SetValue(viewSize.ToXna());
        p["Occlude"].SetValue(ground is null ? 0f : 1f);
        if (ground is not null) p["GroundTexture"].SetValue(ground);
        if (_hems.Count > 0)
        {
            _shader.CurrentTechnique = _shader.Techniques["Hem"];
            batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, null, RasterizerState.CullNone, _shader);
            foreach (var v in _hems)
                batch.Draw(prim.Pixel, v.Foot.ToXna(), null, new Color(v.Phase / MathF.Tau, 0f, 0f, v.Alpha),
                    0f, new XnaVector2(0.5f, 0.78f), new XnaVector2(v.Width * 2f, v.Height), SpriteEffects.None, Depth(v.Foot));
            batch.End();
        }
        if (_veils.Count > 0)
        {
            _shader.CurrentTechnique = _shader.Techniques["Veil"];
            batch.Begin(SpriteSortMode.Immediate, BlendState.AlphaBlend, SamplerState.LinearClamp, null, RasterizerState.CullNone, _shader);
            foreach (var v in _veils)
            {
                p["VeilShape"].SetValue(new Microsoft.Xna.Framework.Vector3(v.Width, v.Height, v.Phase));
                batch.Draw(prim.Pixel, v.Foot.ToXna(), null, new Color(v.Tint.R, v.Tint.G, v.Tint.B, (byte)(255 * v.Alpha)),
                    0f, new XnaVector2(0.5f, 0.80f), new XnaVector2(v.Width * 2.8f, v.Height * 1.55f),
                    SpriteEffects.None, Depth(v.Foot));
            }
            batch.End();
        }
        if (_shards.Count > 0)
        {
            _shader.CurrentTechnique = _shader.Techniques["Shard"];
            batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, null, RasterizerState.CullNone, _shader);
            foreach (var s in _shards)
            {
                var data = new Color(s.Seed, Math.Clamp(s.Age * 5f, 0f, 1f), 0f, s.Alpha);
                batch.Draw(prim.Pixel, s.Center.ToXna(), null, data, MathF.Atan2(s.Dir.Y, s.Dir.X),
                    new XnaVector2(0.75f, 0.5f), new XnaVector2(64f, 32f), SpriteEffects.None, Depth(s.Foot));
            }
            batch.End();
        }
        if (_sentences.Count + _judgments.Count > 0)
        {
            p["RoomEdge"].SetValue(roomEdge);
            DrawSeals(batch, prim.Pixel, _judgments, "Judgment", new XnaVector2(.5f), new XnaVector2(2.4f));
            DrawSeals(batch, prim.Pixel, _sentences, "Sentence", new XnaVector2(.5f, .7f), new XnaVector2(2.4f, 4f));
        }
        DrawShots(batch, prim.Pixel, _lances, "Lance", new XnaVector2(200, 64), new XnaVector2(.88f, .5f));
        DrawShots(batch, prim.Pixel, _arrows, "Arrow", new XnaVector2(88f, 36f), new XnaVector2(0.8f, 0.5f));
        DrawShots(batch, prim.Pixel, _souls, "Soul", new XnaVector2(8f, 4f), new XnaVector2(0.75f, 0.5f));
        DrawShots(batch, prim.Pixel, _hits, "Impact", new XnaVector2(2f), new XnaVector2(0.5f));
    }

    private static float Depth(Vector2 foot) => Math.Clamp(foot.Y / 4096f, 1e-5f, 1f);

    private void DrawSeals(SpriteBatch batch, Texture2D pixel, List<Sentence> seals, string technique, XnaVector2 origin, XnaVector2 span)
    {
        if (seals.Count == 0) return;
        _shader!.CurrentTechnique = _shader.Techniques[technique];
        batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, null, RasterizerState.CullNone, _shader);
        foreach (var s in seals)
            batch.Draw(pixel, s.Foot.ToXna(), null, new Color(s.Seed, 0f, 0f, s.Age), 0f,
                origin, span * s.Radius, SpriteEffects.None, Depth(s.Foot));
        batch.End();
    }

    private void DrawShots(SpriteBatch batch, Texture2D pixel, List<Shot> shots, string technique, XnaVector2 span, XnaVector2 origin)
    {
        if (shots.Count == 0) return;
        _shader!.CurrentTechnique = _shader.Techniques[technique];
        batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, null, RasterizerState.CullNone, _shader);
        foreach (var s in shots)
        {
            var dir = s.Direction;
            var data = technique == "Impact" ? new Color(s.Tint.R, s.Tint.G, s.Tint.B, (byte)(255 * s.Age))
                : new Color(0.5f + dir.X * 0.5f, 0.5f + dir.Y * 0.5f, s.Seed, Math.Min(1f, technique == "Lance" ? s.Travel / 165f : s.Age * 4f));
            batch.Draw(pixel, new XnaVector2(s.Foot.X + s.Shift.X, s.Foot.Y + s.Shift.Y - s.Lift), null, data, MathF.Atan2(dir.Y, dir.X),
                origin, span * s.Size, SpriteEffects.None, Depth(s.Foot));
        }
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
