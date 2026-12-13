using DiabloDefenceRemastered.Core.Audio;
using DiabloDefenceRemastered.Core.Sim.Heroes;
using DiabloDefenceRemastered.Rendering;

namespace DiabloDefenceRemastered.Scenes;

/// <summary>이동과 충돌이 끝난 판 틱에만 진행한다. 미리보기에서도 같은 간격과 음량을 확인한다.</summary>
internal sealed class HeroMovementAudio
{
    private readonly Footsteps _footsteps = new();
    private readonly SprintBreathing _breathing = new();

    public void Reset()
    {
        _footsteps.Reset();
        _breathing.Reset();
    }

    public void Tick(World world, IAudioServices? audio, WorldRenderer? renderer)
    {
        var hero = world.Hero;
        if (audio is null || hero.Dead || world.Outcome != RunOutcome.Running) return;
        var max = HeroBlink.MaxStamina(world);
        if (max > 0f && _breathing.Advance(hero.Sprinting, hero.Stamina / max) is { } breath)
            audio.PlayUi(breath);

        var walking = hero.DashTime <= 0f && hero.Anim.Clip is ClipKind.Walk or ClipKind.Run;
        if (!_footsteps.Advance(hero.Pos - hero.PrevPos, walking)) return;
        var weight = Core.Sim.Items.HeroLook.BodyWeight(hero.Equipment, world.Defs);
        audio.PlayAt(UiKeys.Step(weight), hero.Pos);
        if (renderer?.InWater(hero.Pos, world.StageTime) == true)
            audio.PlayAt(UiKeys.StepWater, hero.Pos);
    }
}
