namespace DiabloDefenceRemastered.Core.Audio;

/// <summary>
/// 장판 반복 소리 (설계서 7.9, 기획 12.7 "장판 수와 상관없이 하나" — 순수 로직, 소유 WP8). 프레임마다 <c>World.Hazards</c> 에서
/// <c>hazard_loops</c> 에 연결된 이펙트의 장판이 하나라도 살아 있는지 보고, 소리 ID 마다 반복 하나를 켜 두거나 끈다.
/// 반복 소리는 <see cref="SoundMixer"/> 의 동시 수에 들지 않는다(재생 쪽 반복 칸 — 7.9 "목소리 칸").
/// 2026-12-02: 채널 무기(<c>Hero.ChannelSlot</c> — 인페르노)를 누르고 있는 동안 그 무기의 <c>weapons.*.loop</c> 도 같은 방식으로 켜 둔다.
/// 2026-12-22: 좌우(<see cref="Pan"/>)는 그 소리를 내는 장판·횃불들의 자리를 크게 들리는 쪽에 무게를 두고 평균한다.
/// 2026-12-02: 소리에 <c>hear_radius</c> 가 있으면 주인공과 가장 가까운 그 장판 가장자리까지의 거리로 크기(<see cref="Gain"/>)도 센다 — 다가가면 커지고 멀어지면 0.
/// </summary>
public sealed class HazardLoops(SoundRouter router)
{
    private readonly HashSet<string> _want = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, SoundDef> _active = new(StringComparer.Ordinal);
    private readonly List<string> _scratch = [];
    private readonly Dictionary<string, float> _gain = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (float Sum, float Weight)> _sides = new(StringComparer.Ordinal);
    private readonly Dictionary<string, float> _pan = new(StringComparer.Ordinal);
    private float _windGain = 1f;
    private float _cliffGain = 1f;

    /// <summary>켜 둔 반복 소리의 크기 배율(0..1 — 거리·남은 시간에 따른 감쇠가 없으면 1).</summary>
    public float Gain(string soundId) => _gain.TryGetValue(soundId, out var g) ? g : 1f;

    /// <summary>켜 둔 반복 소리의 좌우. 가까운 장판이 바뀌어도 튀지 않게 이어진다.</summary>
    public float Pan(string soundId) => _pan.GetValueOrDefault(soundId);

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
    public void Update(World world, List<SoundDef> started, List<SoundDef> stopped, IReadOnlyList<Vector2>? torches = null, float gateWind = 0f)
    {
        var side = router.Defs.Rules.Audio?.Pan ?? 0f;
        var loops = router.Defs.SoundBindings.HazardLoops;
        _want.Clear();
        _gain.Clear();
        _sides.Clear();
        // 숲 바람은 싸움 중 약 5dB 낮춘다. 길목이 열려도 처음부터 다시 틀지 않는다.
        var shrine = world.Stage?.Id == ShrineAmbience.Stage;
        if (world.Stage?.Id == ForestAmbience.Stage && gateWind < 1f && router.Ui(UiKeys.ForestWind) is { } wind)
        {
            _windGain = SoundFollow.Approach(_windGain, ForestAmbience.Gain(world));
            _gain[wind.Id] = _windGain * MathF.Sqrt(1f - gateWind);
            _want.Add(wind.Id);
            if (_active.TryAdd(wind.Id, wind)) started.Add(wind);
        }
        // 두 바람의 전력을 맞춰 넘긴다. 컷신을 건너뛰어도 남은 크기에서 이어 간다.
        if ((shrine || gateWind > 0f) && router.Ui(UiKeys.ShrineWind) is { } cliff)
        {
            _cliffGain = shrine ? SoundFollow.Approach(_cliffGain, ShrineAmbience.WindGain(world)) : MathF.Sqrt(gateWind);
            _gain[cliff.Id] = _cliffGain;
            _want.Add(cliff.Id);
            if (_active.TryAdd(cliff.Id, cliff)) started.Add(cliff);
        }
        if (loops.Count > 0)
        {
            var hero = world.Hero.Pos;
            foreach (var h in world.Hazards.Items)
            {
                if (h.Removed || h.Effect is null || !loops.TryGetValue(h.Effect.Id, out var r)) continue;
                if (router.Resolve(r) is not { } sound) continue;
                var g = 1f;
                var near = h.Nearest(hero);
                if (sound.HearRadius is not null || sound.HazardFadeOut > 0f)
                {
                    g = sound.HearRadius is { } hear
                        ? GainAt(MathF.Max(0f, Vector2.Distance(hero, near) - h.Radius), hear) : 1f;
                    if (sound.HazardFadeOut > 0f)
                        g *= Math.Clamp(h.TimeLeft / sound.HazardFadeOut, 0f, 1f);
                    if (h.Rise > 0f) g *= Math.Clamp(h.Age / h.Rise, 0f, 1f);   // 차오르는 만큼 끓는 소리도 커진다
                    _gain[sound.Id] = _gain.TryGetValue(sound.Id, out var old) ? MathF.Max(old, g) : g;
                }
                Side(sound.Id, near, g);
                if (_want.Add(sound.Id) && !_active.ContainsKey(sound.Id))
                {
                    _active[sound.Id] = sound;
                    started.Add(sound);
                }
            }
        }
        // 켜진 횃불 중 가장 가까운 하나의 크기로만 재생한다. 경계에서 살짝 멀어져도 재시작하지 않는다.
        var torchDistance = float.PositiveInfinity;
        float FireDistance(Vector2 at) => shrine ? SoundMixer.GroundDistance(world.Hero.Pos, at) : Vector2.Distance(world.Hero.Pos, at);
        if (torches is not null)
            foreach (var t in torches) torchDistance = MathF.Min(torchDistance, FireDistance(t));
        if (router.Ui(shrine ? UiKeys.ShrineBrazier : UiKeys.TorchLow) is { HearRadius: { } radius } torch &&
            torchDistance < radius + (_active.ContainsKey(torch.Id) ? 32f : 0f))
        {
            _gain[torch.Id] = GainAt(torchDistance, radius);
            foreach (var t in torches!) Side(torch.Id, t, GainAt(FireDistance(t), radius));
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
            _pan.Remove(id);
        }
        foreach (var id in _active.Keys)
        {
            var (sum, weight) = _sides.GetValueOrDefault(id);
            var pan = weight > 0f ? sum / weight : _pan.GetValueOrDefault(id);
            _pan[id] = _pan.TryGetValue(id, out var old) ? SoundFollow.Approach(old, pan) : pan;
        }

        void Side(string id, Vector2 at, float gain)
        {
            var (sum, weight) = _sides.GetValueOrDefault(id);
            var w = gain * gain;
            _sides[id] = (sum + SoundMixer.Pan(at, world.ViewRect, side) * w, weight + w);
        }
    }

    /// <summary>옛 월드 반복을 끈다. 성문에서 제사장으로 넘어갈 때만 절벽 바람을 유지한다.</summary>
    public void Clear(List<SoundDef> stopped, bool keepCliffWind = false)
    {
        SoundDef? carry = null;
        if (keepCliffWind && router.Ui(UiKeys.ShrineWind) is { } cliff) _active.Remove(cliff.Id, out carry);
        stopped.AddRange(_active.Values);
        _active.Clear();
        if (carry is not null) _active.Add(carry.Id, carry);
        else _cliffGain = 1f;
        _windGain = 1f;
        _pan.Clear();
    }
}
