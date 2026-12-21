namespace DiabloDefenceRemastered.Core.Audio;

/// <summary>
/// 장판 반복 소리 (설계서 7.9, 기획 12.7 "장판 수와 상관없이 하나" — 순수 로직, 소유 WP8). 프레임마다 <c>World.Hazards</c> 에서
/// <c>hazard_loops</c> 에 연결된 이펙트의 장판이 하나라도 살아 있는지 보고, 소리 ID 마다 반복 하나를 켜 두거나 끈다.
/// 반복 소리는 <see cref="SoundMixer"/> 의 동시 수에 들지 않는다(재생 쪽 반복 칸 — 7.9 "목소리 칸").
/// 2026-12-02: 채널 무기(<c>Hero.ChannelSlot</c> — 인페르노)를 누르고 있는 동안 그 무기의 <c>weapons.*.loop</c> 도 같은 방식으로 켜 둔다.
/// 2026-12-02: 소리에 <c>hear_radius</c> 가 있으면 주인공과 가장 가까운 그 장판 가장자리까지의 거리로 크기(<see cref="Gain"/>)도 센다 — 다가가면 커지고 멀어지면 0.
/// </summary>
public sealed class HazardLoops(SoundRouter router)
{
    private readonly HashSet<string> _want = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, SoundDef> _active = new(StringComparer.Ordinal);
    private readonly List<string> _scratch = [];
    private readonly Dictionary<string, float> _gain = new(StringComparer.Ordinal);

    /// <summary>켜 둔 반복 소리의 크기 배율(0..1 — 거리·남은 시간에 따른 감쇠가 없으면 1).</summary>
    public float Gain(string soundId) => _gain.TryGetValue(soundId, out var g) ? g : 1f;

    /// <summary>거리 → 크기(가장자리 0 이면 1, <paramref name="radius"/> 에서 0, 부드럽게).</summary>
    public static float GainAt(float distance, float radius)
    {
        var t = Math.Clamp(1f - distance / MathF.Max(radius, 1f), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    /// <summary>지금 켜 둔 반복 소리(소리 ID 서수 순).</summary>
    public IEnumerable<SoundDef> Active => _active.Values;

    public int Count => _active.Count;

    /// <summary>
    /// 월드의 장판으로 켤 반복 소리를 다시 센다. 새로 켤 것은 <paramref name="started"/>(장판 저장소 순서), 끌 것은 <paramref name="stopped"/>(소리 ID 서수 순)에 더한다.
    /// </summary>
    public void Update(World world, List<SoundDef> started, List<SoundDef> stopped, float torchDistance = float.PositiveInfinity)
    {
        var loops = router.Defs.SoundBindings.HazardLoops;
        _want.Clear();
        _gain.Clear();
        if (loops.Count > 0)
        {
            var hero = world.Hero.Pos;
            foreach (var h in world.Hazards.Items)
            {
                if (h.Removed || h.Effect is null || !loops.TryGetValue(h.Effect.Id, out var r)) continue;
                if (router.Resolve(r) is not { } sound) continue;
                if (sound.HearRadius is not null || sound.HazardFadeOut > 0f)
                {
                    var g = sound.HearRadius is { } hear
                        ? GainAt(MathF.Max(0f, Vector2.Distance(hero, h.Pos) - h.Radius), hear) : 1f;
                    if (sound.HazardFadeOut > 0f)
                        g *= Math.Clamp(h.TimeLeft / sound.HazardFadeOut, 0f, 1f);
                    _gain[sound.Id] = _gain.TryGetValue(sound.Id, out var old) ? MathF.Max(old, g) : g;
                }
                if (_want.Add(sound.Id) && !_active.ContainsKey(sound.Id))
                {
                    _active[sound.Id] = sound;
                    started.Add(sound);
                }
            }
        }
        // 켜진 횃불 중 가장 가까운 하나만 재생한다. 경계에서 살짝 멀어져도 재시작하지 않는다.
        if (router.Ui(UiKeys.TorchLow) is { HearRadius: { } radius } torch &&
            torchDistance < radius + (_active.ContainsKey(torch.Id) ? 32f : 0f))
        {
            _gain[torch.Id] = GainAt(torchDistance, radius);
            _want.Add(torch.Id);
            if (!_active.ContainsKey(torch.Id))
            {
                _active[torch.Id] = torch;
                started.Add(torch);
            }
        }
        // 채널 무기를 누르고 있는 동안의 반복(주인공이 내는 소리 — 거리 없음)
        if (world.Hero.ChannelSlot >= 0 && world.Hero.Weapons[world.Hero.ChannelSlot].Def is { } channel
            && router.Defs.SoundBindings.Weapons.TryGetValue(channel.Id, out var ws) && router.Resolve(ws.Loop) is { } channelLoop
            && _want.Add(channelLoop.Id) && !_active.ContainsKey(channelLoop.Id))
        {
            _active[channelLoop.Id] = channelLoop;
            started.Add(channelLoop);
        }

        _scratch.Clear();
        foreach (var id in _active.Keys)
            if (!_want.Contains(id)) _scratch.Add(id);
        foreach (var id in _scratch)
        {
            stopped.Add(_active[id]);
            _active.Remove(id);
        }
    }

    /// <summary>모두 끈다(새 월드를 받을 때 — 옛 월드의 장판에 묶인 반복). 끈 것은 <paramref name="stopped"/> 에.</summary>
    public void Clear(List<SoundDef> stopped)
    {
        stopped.AddRange(_active.Values);
        _active.Clear();
    }
}
