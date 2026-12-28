namespace DiabloDefenceRemastered.Core.Audio;

/// <summary>절벽에서 올라오는 바람은 제단 안쪽에서 잦아든다. 묘지의 열린 철문은 가끔만 흔들린다.</summary>
public sealed class ShrineAmbience(ulong seed)
{
    public const string Stage = "stage_shrine";
    private readonly RandomStream _random = new(seed ^ 0xC11F_7101UL);
    private int _next;

    public void Reset() => _next = 0;

    private static Vector2? Anchor(World world, string name) =>
        world.Arena is { } arena && world.Map?.AnchorsTile.TryGetValue(name, out var tile) == true
            ? arena.Iso.ToWorld(tile) : null;

    public static float WindGain(World world) => Anchor(world, "altar") is { } altar
        ? 1f - .4f * HazardLoops.GainAt(SoundMixer.GroundDistance(world.Hero.Pos, altar), 390f) : 1f;

    public void Update(World world, SoundRouter router, SoundMixer mixer)
    {
        if (world.Stage?.Id != Stage || world.Hero.Dead || world.Outcome != RunOutcome.Running ||
            router.Ui(UiKeys.ShrineGrate) is not { HearRadius: { } radius } grate ||
            Anchor(world, "cemetery") is not { } gate) return;
        if (SoundMixer.GroundDistance(world.Hero.Pos, gate) > radius * .78f)
        {
            _next = 0;
            return;
        }
        const int second = World.TicksPerSecond;
        if (_next == 0) _next = world.Tick + _random.RangeInclusive(second, 2 * second);
        if (world.Tick < _next || mixer.FieldSoundsFull) return;
        mixer.Request(new SoundRequest(grate, world.Tick, gate));
        _next = world.Tick + _random.RangeInclusive(17 * second, 32 * second);
    }
}
