namespace DiabloDefenceRemastered.Core.Audio;

/// <summary>
/// 재생 중인 단발음의 자리(2026-12-22 사용자 승인). 소리를 낸 적과 주인공, 화면이 움직이면 좌우와 거리 음량이 함께 따라간다.
/// 주인공이 낸 소리는 주인공에게 붙어 있다. 적이 죽거나 순간이동하면 소리는 마지막 자리에 남는다. 소리 고르기에는 관여하지 않는다.
/// </summary>
internal sealed class SoundFollow(SoundMixer mixer)
{
    // 몸에서 난 소리만 따라간다. 촉수 끝이나 던진 묘비처럼 떨어진 곳에서 난 소리는 그 자리에 둔다
    private const float Body = 28f;
    // 한 틱에 이보다 멀리 움직이면 순간이동으로 본다(px)
    private const float Jump = 40f;
    // 벽에 가리거나 드러나는 순간에도 튀지 않게 약 0.15초에 걸쳐 옮긴다
    private const float Ease = .2f;

    private readonly List<Item> _items = [];

    public int Count => _items.Count;

    public void Clear() => _items.Clear();

    public void Add(in SoundPlay play, World world)
    {
        if (play.Pos is not { } pos) return;
        var item = new Item { Play = play, Pos = pos, Gain = play.Gain, Pan = play.Pan };
        if (play.Source.IsHero) item.Source = play.Source;
        else if (!play.Source.IsNone && world.Enemies.Get(play.Source) is { } e && Vector2.DistanceSquared(e.Pos, pos) <= Body * Body)
        {
            item.Source = play.Source;
            item.Last = e.Pos;
        }
        _items.Add(item);
    }

    public void Update(World world, long now, ISoundSink sink)
    {
        for (var i = _items.Count - 1; i >= 0; i--)
        {
            var item = _items[i];
            if (item.Play.EndTick <= now)
            {
                _items.RemoveAt(i);
                continue;
            }
            if (item.Source.IsHero) item.Pos = world.Hero.Pos;
            else if (!item.Source.IsNone)
            {
                if (world.Enemies.Get(item.Source) is { Dead: false } e && Vector2.DistanceSquared(e.Pos, item.Last) <= Jump * Jump)
                {
                    item.Pos += e.Pos - item.Last;
                    item.Last = e.Pos;
                }
                else item.Source = default;
            }

            var (gain, pan, _) = mixer.Place(world, world.ViewRect, item.Pos, item.Play.Category, item.Play.Def.Alert);
            gain = Approach(item.Gain, gain);
            pan = Approach(item.Pan, pan);
            if (gain == item.Gain && pan == item.Pan) continue;
            (item.Gain, item.Pan) = (gain, pan);
            sink.Place(item.Play.Id, item.Play.Dry * gain, pan, RoomAcoustics.Send(item.Play.Send, gain));
        }
    }

    internal static float Approach(float from, float to) => MathF.Abs(to - from) < .002f ? to : from + (to - from) * Ease;

    private sealed class Item
    {
        public required SoundPlay Play { get; init; }
        public EntityId Source;
        public Vector2 Pos, Last;
        public float Gain, Pan;
    }
}
