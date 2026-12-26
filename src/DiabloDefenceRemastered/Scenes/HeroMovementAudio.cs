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
    private int _nextKnock;

    public void Reset()
    {
        _nextKnock = 0;
        _footsteps.Reset();
        _breathing.Reset();
    }

    public void Tick(World world, IAudioServices? audio, WorldRenderer? renderer)
    {
        var hero = world.Hero;
        if (audio is null || hero.Dead || world.Outcome != RunOutcome.Running) return;
        if (renderer is not null && world.Stage?.Id == "stage_cathedral")
        {
            audio.SetTorches(renderer.TorchSpots);
            if (renderer.DripAt(hero.Pos, world.StageTime) is { } drip)
                audio.PlayAt(UiKeys.CryptDrip, drip);
            if (_nextKnock == 0) _nextKnock = _ambient.Next(900, 1920);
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
        if (!_footsteps.Advance(hero.Pos - hero.PrevPos, walking)) return;
        var ground = world.Stage?.Id == ForestAmbience.Stage ? UiKeys.ForestStep
            : UiKeys.Step(Core.Sim.Items.HeroLook.BodyWeight(hero.Equipment, world.Defs));
        audio.PlayAt(ground, hero.Pos);
        if (renderer?.InWater(hero.Pos, world.StageTime) == true)
            audio.PlayAt(UiKeys.StepWater, hero.Pos);
        else if (renderer?.OnBones(hero.Pos) == true && _ambient.Next(3) == 0)
            audio.PlayAt(UiKeys.BoneStep, hero.Pos);
    }
}
