using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

namespace DiabloDefenceRemastered.Core.Art;

// PackOssuaryCadence의 연속 자세 번호. -1은 원래 클립을 그대로 재생한다.
// 보행과 부유는 체격과 발 교대가 다른 두 시트를 섞지 않는다.
public static class OssuaryCadence
{
    // 22~30은 예전 모르덴이 일어나는 자세라 쓰지 않는다.
    public const int WailStart = 31, GrabStart = 40;

    private static int At(int first, int count, float fraction) =>
        first + Math.Clamp((int)(fraction * count), 0, count - 1);

    // 왕홀을 든 채 힘을 모으는 시간은 그대로 둔다. 마지막 8%에 두 번 가속하고 판정 틱에 닿는다.
    public static int ArkenSlam(bool windingUp, float progress, float clipTime) => windingUp
        ? progress switch { < .17f => 0, < .42f => 1, < .92f => 2, < .96f => 3, _ => 4 }
        : clipTime switch { < .56f => 5, < .64f => 6, < .71f => 7, _ => 0 };

    public static int Shovel(in ActionState a)
    {
        float windup = Gravedigger.Windup(a);
        float u = a.T / windup;
        float after = a.T - windup;
        // 삽을 들어 올리는 6장과 투척 준비 1장에 이어 실제 발사 틱부터 뻗는다.
        if (a.Stage is Gravedigger.Dirt or Gravedigger.Skull or Gravedigger.Hook)
            return a.Hit ? At(18, 4, after / Gravedigger.Recovery(a.Stage)) : At(11, 7, u);
        if (a.Stage is not (Gravedigger.Slam or Gravedigger.Drop)) return -1;
        // 정점에서 힘을 모으고 타격 직전에만 삽을 내린다. 타격 후 땅에 박힌 자세를 유지한다.
        if (!a.Hit) return u switch
        {
            < .16f => 0, < .32f => 1, < .50f => 2, < .73f => 3, < .91f => 4, _ => 5
        };
        return after switch
        {
            < .23f => 6, < .53f => 7, < .77f => 8, < 1.02f => 9, _ => 10
        };
    }

    public static int Sample(Enemy e, ClipKind clip)
    {
        if (clip == ClipKind.Walk) return -1;
        string id = e.Def.Id;
        if (id == "gravedigger" && e.Action.Active && clip is ClipKind.Channel or ClipKind.Special &&
            e.Kit.Part(e.PhaseIdx, e.Action.PartIndex) is Gravedigger)
            return Shovel(e.Action);

        bool wail = id == "mourning_bride" && clip == ClipKind.Attack;
        bool grab = id == "zombie" && clip == ClipKind.Special;
        if (!wail && !grab) return -1;
        var set = e.CurrentSprites;
        if (set.Clips.Get(clip) is not { EventFrame: > 1 } c) return -1;
        float step = c.FrameTime ?? set.FrameTime;
        float end = c.Sprite.Def.Frames * step;
        float impact = (c.EventFrame.Value - 1) * step;
        float time = e.Anim.Time;
        // 같은 원화 묶음에서 발사·접촉 자세를 고른다. 이벤트 한 틱만 옛 체격으로 바뀌지 않게 한다.
        int first = wail ? WailStart : GrabStart;
        int ready = wail ? 5 : 3;
        return time < impact ? At(first, ready, time / impact)
                             : At(first + ready, 4, (time - impact) / (end - impact));
    }
}
