using DiabloDefenceRemastered.Core.Art;

namespace DiabloDefenceRemastered.Core.Audio;

/// <summary>
/// 방 안의 생물 소리. 무리에서는 동작 중인 가장 가까운 한 마리만 들리고, 전투 난수는 쓰지 않는다.
/// 피할 단서가 되는 구울의 돌진만 마리마다 낸다.
/// </summary>
internal sealed class CreatureSounds
{
    private int _chain, _crawl, _weep, _slosh, _pulse, _gear;
    private readonly Dictionary<EntityId, int> _charge = [];   // 돌진 중인 구울이 마지막으로 보인 프레임

    public void Reset()
    {
        _chain = _crawl = _weep = _slosh = _pulse = _gear = 0;
        _charge.Clear();
    }

    public void Update(PresentationBuffer buffer, World world, SoundRouter router, SoundMixer mixer)
    {
        int tick = world.Tick;
        foreach (ref readonly var cue in buffer.Cues.AsSpan())
        {
            if (cue is not { Kind: CueKind.BossPhase, Subject.Id: "skeleton_king" }) continue;
            // 왕묘 전체를 울리는 저음은 가운데 둔다. 대사는 기존 BossDialogue에서 따로 고른다.
            if (router.TryUi(UiKeys.ArkenShift, out var shift)) mixer.Request(shift with { Tick = cue.Tick });
            _pulse = cue.Tick + PulseInterval;
        }

        Enemy? chain = null, crawl = null, weep = null, slosh = null, pulse = null, burning = null, pilgrim = null;
        var listener = world.Hero.Pos;
        foreach (var e in world.Enemies.Items)
        {
            if (!e.IsAlive || e.Life != LifeState.Active || e.WakeTick > tick || e.Stunned || e.FrozenTime > 0) continue;
            switch (e.Def.Id)
            {
                case "pilgrim_staff" or "pilgrim_bearer" or "pilgrim_lantern" when tick >= _gear && Walking(e):
                    Nearest(ref pilgrim, e, listener, 280);
                    break;
                case "gravedigger" when tick >= _chain && Walking(e):
                    Nearest(ref chain, e, listener, 320);
                    break;
                case "rot_larva" when tick >= _crawl && Walking(e):
                    Nearest(ref crawl, e, listener, 190);
                    break;
                case "mourning_bride" when tick >= _weep && !e.Action.Active &&
                    tick - e.SpawnTick >= 90 && Vector2.DistanceSquared(listener, e.Pos) >= 140 * 140:
                    Nearest(ref weep, e, listener, 430);
                    break;
                case "rotfeast" when tick >= _slosh && e.RuptureTick < 0 && Walking(e):
                    Nearest(ref slosh, e, listener, 340);
                    break;
                case "burning_dead" when !e.Igniting && Walking(e):
                    Nearest(ref burning, e, listener, 360);
                    break;
                case "ghoul":
                    Charge(e);
                    break;
                case "skeleton_king" when _pulse > 0 && tick >= _pulse && e.PhaseIdx > 0:
                    pulse = e;
                    break;
            }
        }

        Play(chain, UiKeys.GraveChain, ref _chain, 36, 17);
        Play(pilgrim, UiKeys.PilgrimGear, ref _gear, 74, 40);
        Play(crawl, UiKeys.LarvaCrawl, ref _crawl, 104, 49);
        Play(weep, UiKeys.BrideWeep, ref _weep, 630, 282);
        Play(slosh, UiKeys.VenomSlosh, ref _slosh, 119, 54);
        if (burning != null && FootDown(burning)) Request(burning, UiKeys.BurningStep);
        if (pulse != null)
        {
            // TendrilArt.Clench가 등 뒤 촉수를 움츠리는 박자. 공격 예고와 겹치면 한 박자 미루고, 놓친 박동은 몰아 틀지 않는다.
            bool busy = pulse.Action.Active && pulse.Action.Stage <= 1;
            if (!busy && router.TryUi(UiKeys.TendrilPulse, out var sound))
                mixer.Request(sound with { Tick = tick, Pos = pulse.Pos, Source = pulse.Id });
            _pulse = tick + (busy ? Beat : PulseInterval);
        }

        void Play(Enemy? e, string key, ref int next, int interval, int variation)
        {
            if (e == null) return;
            next = tick + interval + (tick * 31 + e.SpawnTick * 13) % variation;
            Request(e, key);
        }

        // 그림이 바뀌는 순간에 맞춘다. 손발이 바닥을 칠 때마다 맨발 소리, 뛰어오를 때 포효.
        void Charge(Enemy e)
        {
            int frame = GhoulChargeArt.Sample(e).Frame;
            _charge.TryGetValue(e.Id, out int last);
            if (frame == last) return;
            if (frame == 0)
            {
                _charge.Remove(e.Id);
                return;
            }
            _charge[e.Id] = frame;
            if (frame == GhoulChargeArt.LeapFrame) Request(e, UiKeys.GhoulLeap);
            else if (GhoulChargeArt.Touches(frame)) Request(e, UiKeys.GhoulStep);
        }

        void Request(Enemy e, string key)
        {
            if (router.TryUi(key, out var sound)) mixer.Request(sound with { Tick = tick, Pos = e.Pos, Source = e.Id });
        }
    }

    // RoyalHall의 초당 4.5라디안 박동 네 번에 한 번.
    private const int Beat = (int)(MathF.Tau / 4.5f * World.TicksPerSecond + .5f);
    private const int PulseInterval = 4 * Beat;

    private static bool Walking(Enemy e) => !e.Action.Active && e.Anim.Clip == ClipKind.Walk &&
        Vector2.DistanceSquared(e.PrevPos, e.Pos) > .001f;

    // 불타는 해골의 10장 중 2·7번째에 착지한다. 감속 중에도 해당 프레임에 들어선 틱에만 낸다.
    private static bool FootDown(Enemy e)
    {
        if (e.CurrentSprites.Clips.Walk is not { } walk) return false;
        float frame = walk.FrameTime ?? e.CurrentSprites.FrameTime;
        float step = frame * walk.Sprite.Def.Frames * .5f;
        float sinceFirst = e.Anim.Time - frame;
        return step > 0 && sinceFirst >= 0 && sinceFirst % step < e.Anim.Rate * World.Dt;
    }

    private static void Nearest(ref Enemy? nearest, Enemy e, Vector2 listener, float radius)
    {
        float d = Vector2.DistanceSquared(listener, e.Pos);
        if (d <= radius * radius && (nearest == null || d < Vector2.DistanceSquared(listener, nearest.Pos)))
            nearest = e;
    }
}
