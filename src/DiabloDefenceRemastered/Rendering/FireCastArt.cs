using MathHelper = Microsoft.Xna.Framework.MathHelper;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>불 주문 시작 지점에 남는 입체 불길과 양옆의 점광원을 같은 시계로 갱신한다.</summary>
public sealed class FireCastArt
{
    private const float Release = 0.18f;
    private readonly List<Flare> _flares = new(8);
    private World? _world;
    private int _lastTick, _lastSlot = -1;
    private float _remaining, _animTime, _now, _activeBorn;
    private bool _charging, _animActive;
    private WeaponDef? _spell;
    private readonly record struct Flare(Vector2 Foot, float Born, float Duration, float Seed, float End = float.PositiveInfinity);

    public void Update(World world, Vector2 foot, float interpolation)
    {
        if (!ReferenceEquals(_world, world) || world.Tick < _lastTick)
        {
            _flares.Clear(); _charging = _animActive = false; _remaining = _animTime = 0f; _spell = null;
        }
        _world = world; _lastTick = world.Tick;
        _now = Math.Max(0f, (world.Tick - 1 + interpolation) * World.Dt);
        for (var i = _flares.Count - 1; i >= 0; i--)
            if (_now >= Math.Min(_flares[i].Born + _flares[i].Duration, _flares[i].End)) _flares.RemoveAt(i);
        var hero = world.Hero;
        var slot = hero.SpellCastSlot;
        var spell = slot is >= 0 and < WeaponSlots.SlotCount ? hero.Weapons[slot].Def : hero.CastAnimSpell;
        var charging = !hero.Dead && spell?.Element == Element.Fire && hero.SpellCast > 0f && hero.SpellCastTotal > 0f && slot >= 0;
        var animActive = !hero.Dead && !hero.Anim.Done && hero.Anim.Clip is ClipKind.CastFire or ClipKind.CastLightning or ClipKind.CastMagic
            && Particles.CastElement(hero) == Element.Fire;
        if (charging && (!_charging || slot != _lastSlot || !ReferenceEquals(spell, _spell) || hero.SpellCast > _remaining + World.Dt * 1.5f))
            Add(foot, Math.Max(0f, hero.SpellCastTotal - hero.SpellCast), hero.SpellCastTotal);
        else if (!charging && (spell is null || spell.CastTime <= 0f) && animActive && (!_animActive || hero.Anim.Time + World.Dt < _animTime))
        {
            var set = world.HeroClass?.Sprites.Def;
            var clip = set?.Clips.Get(hero.Anim.Clip);
            var duration = clip is null ? 0.6f : clip.Sprite.Def.Frames * (clip.FrameTime ?? set!.FrameTime);
            Add(foot, hero.Anim.Time, duration);
        }
        // 순간이동·취소 때 남은 불만 짧게 소멸시킨다. 정상 발사 뒤에는 잔불이 자연스럽게 식는다.
        if (_charging && !charging && _remaining > World.Dt * 2f)
            for (var i = 0; i < _flares.Count; i++)
                if (_flares[i].Born == _activeBorn) _flares[i] = _flares[i] with { End = _now + Release };
        _charging = charging; _remaining = hero.SpellCast; _lastSlot = slot; _spell = spell;
        _animActive = animActive; _animTime = hero.Anim.Time;
    }

    private void Add(Vector2 foot, float elapsed, float duration)
    {
        if (_flares.Count == 8) _flares.RemoveAt(0);
        _activeBorn = _now - elapsed;
        _flares.Add(new Flare(foot, _activeBorn, Math.Max(World.Dt, duration) + Release, StableHash.ToUnit(StableHash.Of((uint)_lastTick, 71u))));
    }

    public void Collect(WorldFrame frame, VolumeFireArt? fire)
    {
        foreach (var flare in _flares)
        {
            var age = _now - flare.Born;
            var p = Math.Clamp(age / flare.Duration, 0f, 1f);
            var rise = MathHelper.SmoothStep(0f, 1f, p / 0.26f);
            var fade = Math.Clamp((flare.End - _now) / Release, 0f, 1f);
            var energy = MathF.Sqrt(rise) * MathHelper.SmoothStep(1f, 0f, (p - 0.36f) / 0.64f) * fade;
            if (energy <= 0.01f) continue;

            var height = (0.25f + 0.75f * rise) * MathF.Sqrt(energy);
            fire?.AddCast(flare.Foot, height, energy, flare.Seed);
            // 양쪽 불길이 번갈아 일렁여도 전체 밝기는 일정하게 유지한다.
            var sway = 0.16f * MathF.Sin(age * 23f + flare.Seed * MathF.Tau);
            for (var side = -1; side <= 1; side += 2)
            {
                var pos = flare.Foot + new Vector2(side * 17f, 0f);
                frame.ShortLights.Add(new PointLight(pos, 47f, Particles.CastColor(Element.Fire),
                    0.34f * energy * (1f + side * sway), 4f + 8f * height));
            }
        }
    }
}
