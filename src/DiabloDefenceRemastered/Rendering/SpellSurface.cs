using DiabloDefenceRemastered.Core.Sim.Projectiles;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>주문이 지나간 바닥 좌표. 흔적은 틱 기준으로 남기고 충격파는 안개와 굴절이 같은 반경을 쓴다.</summary>
public sealed class SpellSurface : IDisposable
{
    public readonly record struct Scar(Vector2 From, Vector2 To, float Born, float Seed);
    public readonly record struct Frost(Vector2 Pos, float Radius, float Born, float Seed);
    public readonly record struct Wake(Vector2 Pos, Vector2 Dir, float Born, float Radius);
    internal readonly record struct Draft(Vector2 Pos, Vector2 Dir, float Born, float Radius, float Strength);
    public readonly record struct Wave(Vector2 Pos, float Radius, float Width, float Strength, float Dust, Texture2D? Mask = null);

    public const float ScarLife = 5f, FrostLife = 7f, WakeLife = 0.52f;
    private const int ScarCap = 320, FrostCap = 64, WakeCap = 96;
    internal Queue<Scar> Scars { get; } = new(ScarCap);
    internal Queue<Frost> Ice { get; } = new(FrostCap);
    internal Queue<Wake> Wakes { get; } = new(WakeCap);
    internal const float DraftLife = 1.15f;
    private const int DraftCap = 48;
    internal Queue<Draft> Drafts { get; } = new(DraftCap);
    private float _stride;
    private const int WallCap = 48;
    internal List<WallImpact> Walls { get; } = new(WallCap);
    private readonly List<Wave> _waves = new(16);
    private readonly Texture2D[] _masks = new Texture2D[FrostNovaArt.MaxWaves];
    private readonly Color[] _maskData = new Color[FrostNovaArt.MaskSize];
    private int _lastTick = -1;
    public IReadOnlyList<Wave> Waves => _waves;
    public bool HasMarks => Scars.Count + Ice.Count > 0;
    public bool HasFlow => Wakes.Count + Drafts.Count + _waves.Count > 0;

    public void Clear()
    {
        Scars.Clear();
        Ice.Clear();
        Wakes.Clear();
        Drafts.Clear();
        _stride = 0;
        Walls.Clear();
        _waves.Clear();
        _lastTick = -1;
    }

    internal void HitWall(in WallImpact hit)
    {
        // 연사로 같은 자리가 검게 쌓이지 않게 가까운 흔적은 수명만 갱신한다.
        for (var i = Walls.Count - 1; i >= 0; i--)
        {
            var mark = Walls[i];
            if (mark.Element != hit.Element || Vector2.DistanceSquared(mark.Pos, hit.Pos) > 14f * 14f) continue;
            Walls.RemoveAt(i);
            Walls.Add(mark with { Tick = hit.Tick, Radius = Math.Max(mark.Radius, hit.Radius) });
            return;
        }
        if (Walls.Count == WallCap) Walls.RemoveAt(0);
        Walls.Add(hit);
    }

    internal static float WallLife(Element element) => element switch
    {
        Element.Fire => 22f,
        Element.Cold => 8f,
        _ => 0.85f
    };

    public void Track(in ProjectileTrace trace)
    {
        if (trace.Def.Id is not ("pj_lightning" or "pj_chain_lightning") || trace.From == trace.To) return;
        if (Scars.Count == ScarCap) Scars.Dequeue();
        Scars.Enqueue(new Scar(trace.From, trace.To, trace.Tick * World.Dt,
            StableHash.ToUnit(StableHash.Of(trace.Id.Key, (uint)trace.Tick))));
    }

    private void PushAir(Draft draft)
    {
        if (Drafts.Count == DraftCap) Drafts.Dequeue();
        Drafts.Enqueue(draft);
    }

    // 실제 이동 거리로 간격을 맞춘다. 제자리 달리기와 순간이동에는 흔적이 생기지 않는다.
    internal void MoveHero(Hero hero, float now)
    {
        var dash = hero.DashTime > 0f;
        var delta = hero.Pos - hero.PrevPos;
        var floor = new Vector2(delta.X, 2f * delta.Y);
        var length = floor.Length();
        if (hero.Dead || (!dash && !hero.Sprinting) || length < 0.01f || length > 48f)
        {
            _stride = 0;
            return;
        }
        const float spacing = 13f;
        _stride += length;
        while (_stride >= spacing)
        {
            _stride -= spacing;
            // 이동 경로에서 여러 겹 합산돼도 바닥에 선처럼 선명한 틈이 생기지 않게 한다.
            var radius = (dash ? 48f : 33f) * (1f + 0.12f * MathF.Sin(now * 17f));
            PushAir(new Draft(hero.Pos - delta * (_stride / length), floor / length, now,
                radius, dash ? 0.28f : 0.18f));
        }
    }

    // 서리 셰이더가 가장자리를 깎으므로, 블라스트는 떨어진 파편 아래까지 성에와 젖은 흔적을 함께 넓힌다.
    internal static float FrostRadius(in FxEvent fx) => fx.ProjectileId == "pj_ice_blast" ? fx.Radius * 1.65f : fx.Radius;

    public void Impact(in FxEvent fx)
    {
        // 폭발의 밀려난 안개만 남긴다. 화면 굴절이나 먼지의 수명은 늘리지 않는다.
        if (fx.Def.Id is "fx_meteor_explode" or "fx_burning_dead_burst" or "fx_ash_rain_burst" or "fx_fireball_explosion" or "fx_fire_explosion" or "fx_corpse_explode")
            PushAir(new Draft(fx.Pos, Vector2.Zero, fx.Tick * World.Dt, Math.Clamp(fx.Radius, 52f, 145f), 0.88f));
        if (fx.Def.Procedural != FrostNovaArt.Impact && fx.Def.Id is not ("fx_ice_hit" or "fx_glacial_explode" or "fx_frostnova_hit" or "fx_iceorb_explode" or FrostBlade.BurstId)) return;
        var pos = fx.Pos;
        var radius = Math.Clamp(FrostRadius(fx), 27f, fx.Def.Id == "fx_glacial_explode" ? 116f : 76f);
        var time = fx.Tick * World.Dt;
        foreach (var mark in Ice)
            if (time - mark.Born < 0.4f && Vector2.DistanceSquared(mark.Pos, pos) < 14f * 14f && mark.Radius >= radius) return;
        if (Ice.Count == FrostCap) Ice.Dequeue();
        Ice.Enqueue(new Frost(pos, radius, time, StableHash.ToUnit(StableHash.Of((uint)fx.Tick, (uint)(int)pos.X, (uint)(int)pos.Y))));
    }

    public void Dispose()
    {
        foreach (var mask in _masks) mask?.Dispose();
    }

    public void Prepare(GraphicsDevice device, WorldFrame frame, float interpolation, ReadOnlySpan<ActiveFx> effects)
    {
        var tick = frame.StageTick;
        var time = (tick + interpolation) * World.Dt;
        for (var i = Walls.Count - 1; i >= 0; i--)
            if (time - Walls[i].Tick * World.Dt >= WallLife(Walls[i].Element)) Walls.RemoveAt(i);
        while (Scars.TryPeek(out var s) && time - s.Born >= ScarLife) Scars.Dequeue();
        while (Ice.TryPeek(out var f) && time - f.Born >= FrostLife) Ice.Dequeue();
        while (Wakes.TryPeek(out var w) && time - w.Born >= WakeLife) Wakes.Dequeue();
        while (Drafts.TryPeek(out var draft) && time - draft.Born >= DraftLife) Drafts.Dequeue();
        _waves.Clear();
        var masks = 0;
        foreach (var p in frame.World.Projectiles.Items)
        {
            if (p.Removed || p.Faction != Faction.Hero) continue;
            if (NovaArt.IsTarget(p))
            {
                var radius = NovaWave.Radius(p, interpolation);
                var energy = NovaArt.Energy(p, radius);
                if (energy <= 0.01f) continue;
                Texture2D? mask = null;
                if (p.Def.BlockedByObstacles && frame.World.Nav is not null)
                {
                    if (masks == _masks.Length) continue;
                    mask = _masks[masks++] ??= new Texture2D(device, FrostNovaArt.MaskSize, 1, false, SurfaceFormat.Color);
                    FrostNovaArt.FillMask(mask, _maskData, frame.World, p.Pos, radius, true);
                }
                _waves.Add(new Wave(p.Pos, radius, 18f, energy * 0.22f, 0.65f, mask));
                continue;
            }
            // 3틱마다 한 번만 찍는다. 멈춘 투사체와 진행하지 않은 프레임은 제외한다.
            // 손 높이로 날아가는 화염탄은 바닥 안개에 일정 간격의 흔적을 남기지 않는다.
            if (tick == _lastTick || p.Motion == MotionKind.NovaRing || FireSpellArt.IsTarget(p.Def.Id) || FireballArt.IsTarget(p)) continue;
            if (_lastTick >= 0 && (tick + p.Id.Slot) / 3 == (_lastTick + p.Id.Slot) / 3) continue;
            var delta = p.Pos - p.PrevPos;
            if (delta.LengthSquared() < 0.01f) continue;
            if (Wakes.Count == WakeCap) Wakes.Dequeue();
            Wakes.Enqueue(new Wake(p.Pos, Vector2.Normalize(new Vector2(delta.X, delta.Y * 2f)), tick * World.Dt,
                Math.Clamp(p.Radius * 3f + 22f, 32f, 70f)));
        }
        _lastTick = tick;
        foreach (ref readonly var fx in effects)
        {
            var ev = fx.Event;
            var meteor = ev.Def.Id == "fx_meteor_explode";
            var power = ev.Def.Shake?.Px ?? 0f;
            if (power <= 0f && !meteor) continue;
            var t = (tick - ev.Tick + interpolation) * World.Dt / Distortion.WaveTime;
            if (t < 0f || t >= 1f) continue;
            var range = (ev.Radius > 0f ? ev.Radius : Distortion.WaveBaseRadius * fx.Scale) * Distortion.WaveReach;
            var strength = Math.Min(Distortion.WaveMaxStrength, power * Distortion.WavePerShakePx);
            if (ev.Def.Id == FrostBlade.BurstId) strength *= .28f;      // 여럿이 겹쳐 터지면 그 위를 지나는 머리카락 굵기의 궤적이 계단처럼 떨린다
            var fade = 1f - t;
            // 기존 폭발은 원래의 감쇠를 유지한다. 메테오는 먼지가 퍼질 때까지 굴절을 조금 더 오래 남긴다.
            var reach = meteor ? range : range + Distortion.WaveWidth;
            var width = Distortion.WaveWidth * (meteor ? 0.8f + t : 0.6f + 0.6f * t);
            var gain = meteor ? Math.Max(1.1f, strength) * fade : strength * fade * fade;
            _waves.Add(new Wave(ev.Pos, reach * (1f - fade * fade), width, gain, meteor ? 1f : 0f));
        }
    }
}
