using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using DiabloDefenceRemastered.Core.Sim.Road;

namespace DiabloDefenceRemastered.Core.Audio;

/// <summary>숲길에서 들리는 단발음. 컷신과 이동이 같은 시계를 쓰고 전투 난수는 건드리지 않는다.</summary>
public sealed class ForestAmbience(ulong seed)
{
    private readonly RandomStream _random = new(seed ^ 0xF0E5_7A11UL);
    private static readonly string[] Woods = [UiKeys.ForestWood, UiKeys.ForestLeaves, UiKeys.ForestBrush];
    private int _woods, _crow, _dig, _next, _last = -1;
    private readonly RandomStream _whispers = new(seed ^ 0xF0E5_7A12UL);
    private EntityId _speaker;
    private int _murmur;
    private int _settle;
    private bool _slowed;

    public const string Stage = "stage_forest";
    public static float Gain(World world) => world.Road?.Fighting is null ? 1f : .56f;

    public void Reset()
    {
        _speaker = default;
        _murmur = 0;
        _settle = 0;
        _slowed = false;
        _last = -1;
        _next = 0;
        _woods = Delay(2, 4);
        _dig = Delay(5, 7);
        _crow = Delay(12, 18);
    }

    // 길목이 닫히면 실제로 돌아보는 순서를 기다리지 않고 혼잣말만 잦아들게 한다.
    private void Murmur(World world, RoadState road, SoundRouter router, SoundMixer mixer, ISoundSink? sink, bool allowed)
    {
        if (!road.Placed || router.Ui(UiKeys.ForestMurmur) is not { Files.Count: > 0, HearRadius: { } radius } sound) return;
        if (!_speaker.IsNone && (!allowed || Reading(road.Of(_speaker)) is null))
        {
            mixer.StopFieldSounds(sink, sound.Id);
            _speaker = default;
        }
        // 삽질과 물방울이 두 자리를 모두 쓰면 빈자리가 날 때까지 첫마디를 미룬다.
        if (!allowed || world.Tick < _murmur || mixer.FieldSoundsFull) return;

        // 들리는 끝에서 첫마디를 흘리지 않게 조금 더 다가온 뒤 시작한다.
        float nearest = radius * .6f;
        Enemy? speaker = null;
        foreach (var leg in road.Legs)
            foreach (var folk in leg.Folk)
            {
                if (Reading(folk) is not { } e) continue;
                float distance = SoundMixer.GroundDistance(world.Hero.Pos, e.Pos);
                if (distance >= nearest) continue;
                nearest = distance;
                speaker = e;
            }
        if (speaker == null) return;
        _speaker = speaker.Id;
        _murmur = world.Tick + _whispers.RangeInclusive(7 * World.TicksPerSecond, 11 * World.TicksPerSecond);
        mixer.Request(new SoundRequest(sound, world.Tick, speaker.Pos, Source: speaker.Id));

        Enemy? Reading(RoadFolk? folk) =>
            folk is { Prays: false, Fallen: false, WakeTick: < 0 } && world.Enemies.Get(folk.Id) is
                { IsAlive: true, Action.Active: true } e && (PilgrimMove)e.Action.Stage == PilgrimMove.Keep &&
                e.Action.Sub != Pilgrim.Praying ? e : null;
    }

    private int Delay(int min, int max) => _random.RangeInclusive(min * World.TicksPerSecond, max * World.TicksPerSecond);

    public void Update(World world, SoundRouter router, SoundMixer mixer, ISoundSink? sink = null, bool opening = false)
    {
        if (world.Stage?.Id != Stage || world.Road is not { } road) return;
        if (_dig == 0) Reset();
        bool quiet = !opening && !world.Hero.Dead && world.Outcome == RunOutcome.Running;
        Murmur(world, road, router, mixer, sink, quiet && road.Fighting is null);
        if (!quiet) return;
        int now = world.Tick;
        if (!_slowed && road.SlowedTick >= 0)
        {
            _slowed = true;
            Play(UiKeys.ForestSlow, world.Hero.Pos);
        }
        // 컷신을 건너뛰어도 조작을 돌려받은 뒤 한 번만, 처음 눈을 뜨는 관에서.
        if (_settle == 0) _settle = now + World.TicksPerSecond;
        if (_settle > 0 && now >= _settle)
        {
            _settle = -1;
            if (road.Memory.Leg == 0 && road.Fighting is null && SoundMixer.GroundDistance(road.Start, world.Hero.Pos) < 400)
            {
                Play(UiKeys.ForestPile, road.Start);
                _next = Math.Max(_next, now + 2 * World.TicksPerSecond);
            }
        }
        // 앞 소리의 꼬리가 끝날 때까지 나머지 순서를 미룬다. 물방울이 들어올 한 자리는 남긴다.
        if (now < _next) return;
        if (now >= _crow)
        {
            Play(UiKeys.ForestCrow, Side(480, 630));
            _crow = now + Delay(30, 55);   // 삽질이 끝나기를 기다리는 최장 5초를 포함해 60초 이내
            _next = now + 4 * World.TicksPerSecond;
        }
        else if (now >= _dig)
        {
            // 성문에서 실제로 나는 소리라 걸어가는 중에도 방향과 거리가 바뀐다.
            Play(UiKeys.ForestDig, road.End);
            _dig = now + Delay(8, 13);
            _next = now + 5 * World.TicksPerSecond;
        }
        else if (now >= _woods)
        {
            _last = _last < 0 ? _random.Index(Woods.Length) : (_last + 1 + _random.Index(Woods.Length - 1)) % Woods.Length;
            Play(Woods[_last], Side(235, 400));
            _woods = now + Delay(7, 12);
            _next = now + 3 * World.TicksPerSecond;
        }

        Vector2 Side(float near, float far) => world.Hero.Pos +
            new Vector2((_random.Chance(.5f) ? -1 : 1) * _random.Range(near, far), _random.Range(-85f, 85f));

        void Play(string key, Vector2 pos)
        {
            if (router.Ui(key) is { } sound) mixer.Request(new SoundRequest(sound, now, pos));
        }
    }
}
