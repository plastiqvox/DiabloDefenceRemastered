namespace DiabloDefenceRemastered.Core.Audio;

/// <summary>지속 입력과 한 번에 여러 적을 맞힌 공격은 짧은 소리 하나로 알린다.</summary>
internal sealed class HeroSounds
{
    private int _pulse;
    private bool _short;

    public void Reset()
    {
        _pulse = 0;
        _short = false;
    }

    public void Update(PresentationBuffer buffer, World world, SoundRouter router, SoundMixer mixer)
    {
        var hero = world.Hero;
        if (hero.Dead || world.Outcome != RunOutcome.Running)
        {
            Reset();
            return;
        }
        bool denied = false;
        foreach (ref readonly var cue in buffer.Cues.AsSpan())
            if (cue.Kind == CueKind.ManaShort) { denied = true; break; }
        if (denied && !_short) Play(UiKeys.ManaShort);
        _short = denied;

        bool struck = false, heavy = false;
        DamageNumber strongest = default;
        foreach (ref readonly var hit in buffer.DamageNumbers.AsSpan())
        {
            if (hit.Impact.Radius <= 0) continue;   // 화상·독·장판의 지속 피해 제외
            if (hit.ToHero)
            {
                struck |= hit.Value > 0;
                heavy |= hit.Value * 20 >= hero.MaxHp * 3;   // 최대 체력의 15%. 딱 15%인 공격도 들어가게 정수 비로 견준다
            }
            else if (hit.Crit && !hit.GuardBreak && hit.Value > strongest.Value) strongest = hit;
        }
        if (struck) Play(UiKeys.BodyHit);
        if (heavy) Play(UiKeys.HeavyHit);
        else if (strongest.Value > 0) Play(UiKeys.CriticalHit, strongest.Pos);

        if (hero.Hp <= 0 || hero.Hp > hero.MaxHp * .20f || world.CombatOver) _pulse = 0;
        else if (heavy) _pulse = world.Tick + World.TicksPerSecond / 2;
        else if (world.Tick >= _pulse)
        {
            Play(UiKeys.LowPulse);
            _pulse = world.Tick + World.TicksPerSecond * 3 / 2;
        }

        void Play(string key, Vector2? pos = null)
        {
            if (router.TryUi(key, out var sound)) mixer.Request(sound with { Tick = world.Tick, Pos = pos });
        }
    }
}
