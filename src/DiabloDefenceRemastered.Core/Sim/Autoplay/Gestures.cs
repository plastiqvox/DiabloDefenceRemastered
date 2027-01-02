using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

namespace DiabloDefenceRemastered.Core.Sim.Autoplay;

/// <summary>바닥 표시 없이 몸짓으로만 예고하는 적의 다음 공격. 자동 조작이 읽는다.</summary>
internal static class Gestures
{
    public static bool Speaks(Enemy e) => e.Def.Id == GateKnight.Id || ArkenKing.Is(e) || Gravedigger.Is(e) || Captain.Is(e);

    public static bool Danger(Enemy e, Vector2 hero, float heroRadius, int tick, out Vector2 from, out Vector2 to, out float reach, out float time) =>
        GateKnight.Danger(e, hero, heroRadius, out from, out to, out reach, out time) || ArkenKing.Danger(e, hero, heroRadius, tick, out from, out to, out reach, out time)
        || Gravedigger.Danger(e, hero, heroRadius, out from, out to, out reach, out time)
        || Captain.Danger(e, hero, heroRadius, out from, out to, out reach, out time);
}
