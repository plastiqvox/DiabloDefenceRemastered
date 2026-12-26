namespace DiabloDefenceRemastered.Core.Audio;

/// <summary>숲길에서 들리는 단발음. 컷신과 이동이 같은 시계를 쓰고 전투 난수는 건드리지 않는다.</summary>
public sealed class ForestAmbience(ulong seed)
{
    private readonly RandomStream _random = new(seed ^ 0xF0E5_7A11UL);
    private static readonly string[] Woods = [UiKeys.ForestWood, UiKeys.ForestLeaves, UiKeys.ForestBrush];
    private int _woods, _crow, _dig, _next, _last = -1;

    public const string Stage = "stage_forest";
    public static float Gain(World world) => world.Road?.Fighting is null ? 1f : .56f;

    public void Reset()
    {
        _last = -1;
        _next = 0;
        _woods = Delay(2, 4);
        _dig = Delay(5, 7);
        _crow = Delay(12, 18);
    }

    private int Delay(int min, int max) => _random.RangeInclusive(min * World.TicksPerSecond, max * World.TicksPerSecond);

    public void Update(World world, SoundRouter router, SoundMixer mixer)
    {
        if (world.Stage?.Id != Stage || world.Road is not { } road || world.Hero.Dead || world.Outcome != RunOutcome.Running) return;
        int now = world.Tick;
        if (_dig == 0) Reset();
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
