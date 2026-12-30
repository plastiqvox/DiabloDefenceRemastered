using MathHelper = Microsoft.Xna.Framework.MathHelper;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>불 주문 시작 지점에 남는 입체 불길과 양옆의 점광원을 같은 시계로 갱신한다.</summary>
public sealed class FireCastArt
{
    /// <summary>솟는 시간(초)의 위 한계, 쏜 뒤 가닥으로 갈라지며 꺼지는 시간, 대시로 끊겼을 때 꺼지는 시간.</summary>
    private const float Rise = 0.16f, Release = 0.30f, Cut = 0.18f;
    private readonly List<Flare> _flares = new(8);
    private World? _world;
    private int _lastTick, _lastSlot = -1;
    private float _remaining, _animTime, _now, _activeBorn;
    private bool _charging, _animActive;
    private WeaponDef? _spell;
    private readonly record struct Flare(Vector2 Foot, float Born, float Cast, float Seed, float End = float.PositiveInfinity);

    public void Update(World world, Vector2 foot, float interpolation)
    {
        if (!ReferenceEquals(_world, world) || world.Tick < _lastTick)
        {
            _flares.Clear(); _charging = _animActive = false; _remaining = _animTime = 0f; _spell = null;
        }
        _world = world; _lastTick = world.Tick;
        _now = Math.Max(0f, (world.Tick - 1 + interpolation) * World.Dt);
        for (var i = _flares.Count - 1; i >= 0; i--)
            if (_now >= Math.Min(_flares[i].Born + _flares[i].Cast + Release, _flares[i].End)) _flares.RemoveAt(i);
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
        // 대시·취소 때 남은 불만 짧게 소멸시킨다. 정상 발사 뒤에는 잔불이 자연스럽게 식는다.
        if (_charging && !charging && _remaining > World.Dt * 2f)
            for (var i = 0; i < _flares.Count; i++)
                if (_flares[i].Born == _activeBorn) _flares[i] = _flares[i] with { End = _now + Cut };
        _charging = charging; _remaining = hero.SpellCast; _lastSlot = slot; _spell = spell;
        _animActive = animActive; _animTime = hero.Anim.Time;
    }

    private void Add(Vector2 foot, float elapsed, float duration)
    {
        if (_flares.Count == 8) _flares.RemoveAt(0);
        _activeBorn = _now - elapsed;
        _flares.Add(new Flare(foot, _activeBorn, Math.Max(World.Dt, duration), StableHash.ToUnit(StableHash.Of((uint)_lastTick, 71u))));
    }

    public void Collect(WorldFrame frame, VolumeFireArt? fire, float pivotWeight)
    {
        foreach (var flare in _flares)
        {
            var age = _now - flare.Born;
            // 짧은 시전에서도 불길이 다 솟은 순간이 보이도록 시전의 앞 절반 안에 솟고, 쏠 때까지 버틴 뒤 꺼진다.
            var rise = MathHelper.SmoothStep(0f, 1f, Math.Clamp(age / Math.Min(Rise, flare.Cast * 0.6f), 0f, 1f));
            var life = 1f - Math.Clamp((age - flare.Cast) / Release, 0f, 1f);
            life = MathF.Min(life, Math.Clamp((flare.End - _now) / Cut, 0f, 1f));
            var energy = MathF.Sqrt(rise) * life;
            var height = (0.25f + 0.75f * rise) * (0.45f + 0.55f * life);
            // 발을 바꿔 딛는 동안만 이번 시전의 불길을 낮추고 엷게 한다. 먼저 쏜 잔불은 그대로 둔다.
            if (_charging && _spell?.Id == "firebolt" && flare.Born == _activeBorn)
            {
                energy *= 1f - .5f * pivotWeight;
                height *= 1f - .4f * pivotWeight;
            }
            if (energy <= 0.01f) continue;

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
