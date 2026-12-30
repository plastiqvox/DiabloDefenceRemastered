using DiabloDefenceRemastered.Core.Audio;
using DiabloDefenceRemastered.Core.Sim.Heroes;
using DiabloDefenceRemastered.Rendering;

namespace DiabloDefenceRemastered.Scenes;

/// <summary>이동과 충돌이 끝난 판 틱에만 진행한다. 미리보기에서도 같은 간격과 음량을 확인한다.</summary>
internal sealed class HeroMovementAudio
{
    private readonly Footsteps _footsteps = new();
    private readonly SprintBreathing _breathing = new();

    // 환경음은 전투 난수와 분리한다.
    private readonly Random _ambient = new(1221);
    private int _nextKnock, _nextChains, _nextBones;
    private int? _falls;      // 지난 틱까지 보이는 몸이 디딘 걸음의 수
    private CapeRustle _cape;

    public void Reset()
    {
        _nextKnock = _nextChains = _nextBones = 0;
        _falls = null;
        _footsteps.Reset();
        _breathing.Reset();
        _cape.Reset();
    }

    public void Tick(World world, IAudioServices? audio, WorldRenderer? renderer)
    {
        var hero = world.Hero;
        if (audio is null || hero.Dead || world.Outcome != RunOutcome.Running) return;
        if (renderer is not null && world.Stage?.Id is "stage_cathedral" or ShrineAmbience.Stage)
            audio.SetTorches(renderer.TorchSpots);
        if (renderer is not null && world.Stage?.Id == "stage_cathedral")
        {
            if (renderer.DripAt(hero.Pos, world.StageTime) is { } drip)
                audio.PlayAt(UiKeys.CryptDrip, drip);
            if (_nextKnock == 0) _nextKnock = _ambient.Next(900, 1920);
            if (_nextChains == 0) _nextChains = world.Tick + _ambient.Next(720, 1440);
            if (world.Tick >= _nextChains && world.BossBars.Count == 0 && !world.CombatOver &&
                Math.Abs(world.Tick - _nextKnock) > 4 * World.TicksPerSecond)
            {
                audio.PlayAt(UiKeys.CryptChains, hero.Pos + new Vector2(_ambient.Next(2) == 0 ? -235 : 235, -46));
                _nextChains = world.Tick + _ambient.Next(2700, 4800);
            }
            if (world.Tick >= _nextKnock)
            {
                audio.PlayAt(UiKeys.CoffinKnock, hero.Pos + new Vector2(_ambient.Next(2) == 0 ? -270 : 270, 0));
                _nextKnock = world.Tick + _ambient.Next(1800, 3300);
            }
        }
        var max = HeroBlink.MaxStamina(world);
        if (max > 0f && _breathing.Advance(hero.Sprinting, hero.Stamina / max) is { } breath)
            audio.PlayUi(breath);

        var walking = hero.DashTime <= 0f && hero.Anim.Clip is ClipKind.Walk or ClipKind.Run;
        bool landed = _footsteps.Advance(hero.Pos - hero.PrevPos, walking, hero.Anim.Clip == ClipKind.Run);
        // 3D 몸은 돌아서고 멈추며 걸음의 시계를 따로 이으므로, 보이는 발이 땅에 닿는 때를 따른다
        var falls = renderer?.HeroFalls;
        if (falls is not null) landed = _falls is { } last && last != falls;
        _falls = falls;
        // 구르는 동안은 회피 소리에 천이 들어 있다
        if (falls is not { } steps || hero.DashTime > 0f) _cape.Reset();
        else if (_cape.Advance(renderer!.HeroCape, steps, walking, hero.Anim.Clip == ClipKind.Run) is { } rustle) audio.PlayAt(rustle, hero.Pos);
        if (!landed) return;
        var ground = world.Stage?.Id == ForestAmbience.Stage ? UiKeys.ForestStep
            : UiKeys.Step(Core.Sim.Items.HeroLook.BodyWeight(hero.Equipment, world.Defs));
        audio.PlayAt(ground, hero.Pos);
        if (renderer?.InWater(hero.Pos, world.StageTime) == true)
            audio.PlayAt(UiKeys.StepWater, hero.Pos);
        else if (world.Stage?.Id == "stage_cathedral" && renderer?.OnBones(hero.Pos) == true && _ambient.Next(3) == 0)
        {
            bool collapse = world.Tick >= _nextBones && _ambient.Next(3) == 0;
            if (collapse) _nextBones = world.Tick + 9 * World.TicksPerSecond;
            audio.PlayAt(collapse ? UiKeys.BoneFall : UiKeys.BoneStep, hero.Pos);
        }
    }
}
