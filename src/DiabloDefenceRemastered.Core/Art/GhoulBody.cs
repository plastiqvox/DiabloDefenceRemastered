using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

namespace DiabloDefenceRemastered.Core.Art;

/// <summary>구울의 몸(2027-01-01). 두 발로 서고 걷다가 네 발로 뛰는 3D 몸(<c>own/monsters/ghoul.rig</c>)의 장을 시뮬레이션 시계로 고른다.</summary>
/// <remarks>
/// 돌진의 때는 <see cref="GhoulChargeArt"/> 와 같다. 소리와 눈빛이 그쪽의 장 번호를 읽으므로, 손이 바닥을 치는 장이 같은 틱에 보이게 맞춰 두었다.
/// 구간 표는 <c>art-previews/…/ghoul-3d-0101/model/bind.py</c> 가 적는 순서와 같다. 어긋나면 <c>GhoulBodyTests</c> 가 잡는다.
/// </remarks>
public static class GhoulBody
{
    public const string Id = "ghoul", File = "own/monsters/ghoul.rig";
    public const float F = 1f / 15f;
    /// <summary>몸의 한 단위가 월드 px 로 몇인지. 선 키와 네 발로 뛸 때의 높이를 2D 그림과 맞췄다.</summary>
    public const float Size = .92f;
    /// <summary>네 발로 뛰는 빠르기(초당 장 수). 한 바퀴 여섯 장에 70px 를 간다.</summary>
    public const float Pace = 24f;

    public static readonly MordenBody.Clip Idle = new(0, 30, 0f), Walk = new(30, 18, 0f), Crouch = new(48, 8, 0f), Gallop = new(56, 6, 0f, 1f / Pace),
        Leap = new(62, 8, 0f), Land = new(70, 2, 0f, 1f / Pace), Brake = new(72, 12, 0f), Crash = new(84, 24, 0f), Die = new(108, 12, 0f), Drop = new(120, 12, 0f);
    public const int Frames = 132;

    /// <summary>따로 부르는 뼈.</summary>
    public const int Hip = 0, Waist = 1, Chest = 2, Neck = 3, Head = 4, ThighR = 30, ThighL = 34, Rag = 38;
    /// <summary>허리에서 늘어진 자락의 수. 자락마다 뼈 둘이다.</summary>
    public const int Rags = 9;

    /// <summary>지금 보일 장.</summary>
    public static int Frame(Enemy e)
    {
        ref readonly var a = ref e.Action;
        if (!a.Active || e.Kit.Part(e.PhaseIdx, a.PartIndex) is not Charge charge)
        {
            var set = e.CurrentSprites;
            bool walking = e.Anim.Clip == ClipKind.Walk;
            if ((walking ? set.Clips.Walk : set.Clips.Idle) is not { } clip) return Idle.Start;
            return (walking ? Walk : Idle).Loop(e.Anim.Time / MathF.Max(.01f, clip.Sprite.Def.Frames * (clip.FrameTime ?? set.FrameTime)));
        }
        var p = charge.Params;
        switch (a.Stage)
        {
            case 0:
                // 손이 바닥을 치는 다섯째 장이 예고의 6할에서 보인다.
                return Crouch.At(a.T / MathF.Max(World.Dt, p.Telegraph?.Time ?? 0f) * Crouch.Count * F + F * .5f);
            case 1:
                if (GhoulChargeArt.Leaping(a.T, GhoulChargeArt.Landing(a, p)) is not { } u) return Gallop.Loop(a.T * Pace / Gallop.Count);
                return u < 1f ? Leap.Start + Math.Clamp((int)(u * Leap.Count), 0, Leap.Count - 1) : Land.At(a.T - GhoulChargeArt.Landing(a, p));
            default:
                return a.Sub == 1 ? Crash.At(a.T) : Brake.At(a.T / MathF.Max(World.Dt, p.Stun) * Brake.Count * F);
        }
    }

    /// <summary>쓰러지는 동작. 뒤로 무너지는 것과 앞으로 엎어지는 것 가운데 개체마다 하나다. 여럿이 한꺼번에 죽어도 같은 모양으로 눕지 않는다.</summary>
    public static MordenBody.Clip Fall(uint key) => StableHash.ToSigned(StableHash.Of(key, 62u)) < 0f ? Die : Drop;

    /// <summary>보일 방향. 돌진하는 동안과 그 뒤에 쉬는 동안에는 달린 쪽이다.</summary>
    public static Vector2 Facing(Enemy e) => e.Action.Active && e.Kit.Part(e.PhaseIdx, e.Action.PartIndex) is Charge ? e.Action.Dir : e.Facing;
}
