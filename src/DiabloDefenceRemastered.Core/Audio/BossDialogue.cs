namespace DiabloDefenceRemastered.Core.Audio;

/// <summary>한 방의 보스 대사. 죽음과 전환만 앞 대사를 끊고, 놓친 공격 대사는 뒤늦게 재생하지 않는다.</summary>
internal sealed class BossDialogue(SoundRouter router)
{
    private EnemySoundsDef? _lines;
    private string? _boss;
    private EntityId _source;
    private bool _challenge, _wounded;
    private int _rest;
    private string? _last;
    private SoundRequest? _phase;

    public void Reset()
    {
        _boss = null;
        _lines = null;
        _last = null;
        _phase = null;
        _rest = 0;
    }

    public void Tick()
    {
        if (_rest > 0) _rest--;
    }

    public SoundRequest? Select(PresentationBuffer buffer, World world, bool holdPhase)
    {
        SoundRequest? story = null;
        bool heroDied = false;
        string? attack = null;
        foreach (ref readonly var cue in buffer.Cues.AsSpan())
        {
            if (cue.Kind is CueKind.BossArrived or CueKind.BossPhase)
            {
                if (cue.Subject is not EnemyDef boss) continue;
                if (cue.Kind == CueKind.BossArrived)
                {
                    Reset();
                    _boss = boss.Id;
                    _source = cue.Source;
                    _lines = router.Defs.SoundBindings.Enemies.GetValueOrDefault(boss.Id);
                    _wounded = true;
                }
                _challenge = cue.Kind == CueKind.BossArrived;
                if (router.TryCue(cue, world, out var request))
                {
                    if (cue.Kind == CueKind.BossPhase && holdPhase) _phase = request;
                    else story = request;
                }
            }
            else if (cue.Kind == CueKind.HeroDied) heroDied = true;
            else if (cue.Source == _source && cue.Pattern is not null) attack = cue.Pattern;
        }

        if (_lines is not { Dialogue.Count: > 0 }) return story;
        foreach (ref readonly var corpse in buffer.Corpses.AsSpan())
            if (!corpse.Vanish && corpse.Enemy.Id == _boss)
                return Finish("death", world.Tick);
        if (heroDied) return Finish("victory", world.Tick);
        if (_phase is { } phase)
        {
            if (holdPhase) return null;
            _phase = null;
            return phase with { Tick = world.Tick };
        }
        if (story is not null || _rest > 0) return story;

        if (_wounded && _lines.Dialogue.ContainsKey("wounded") &&
            world.Enemies.TryGet(_source, out var enemy) && enemy.Hp <= enemy.MaxHp * 0.2f)
        {
            _wounded = false;
            return Line("wounded", world.Tick);
        }
        if (attack is null) return null;
        if (Line(attack, world.Tick) is { } call && call.Def.Id != _last)
        {
            _last = call.Def.Id;
            return call;
        }
        if (!_challenge) return null;
        _challenge = false;
        return Line("challenge", world.Tick);
    }

    // 실제 재생 길이에 여백을 더한다. 상점·일시정지 중에도 자막과 같은 시계를 쓴다.
    public void Started(int ticks) => _rest = ticks + 5 * SoundMixer.TicksPerSecond;

    private SoundRequest? Line(string key, int tick) =>
        _lines!.Dialogue.TryGetValue(key, out var id) && router.Resolve(id) is { } sound
            ? new SoundRequest(sound, tick) : null;

    private SoundRequest? Finish(string key, int tick)
    {
        var result = Line(key, tick);
        Reset();
        return result;
    }
}
