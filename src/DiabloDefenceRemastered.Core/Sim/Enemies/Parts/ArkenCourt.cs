using DiabloDefenceRemastered.Core.Art;

namespace DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

/// <summary>
/// 왕이 불러낸 문과 유령 호위대(2026-12-29). 왕의 동작과 따로 끝까지 움직이고, 왕이 쓰러지거나 몸이 바뀌면 함께 거둔다. 그림도 이것을 읽는다.
/// </summary>
public sealed class ArkenCourt
{
    /// <summary>상대 양옆의 땅에서 솟아 닫히는 문. <c>Axis</c> 는 경첩에서 왕을 보는 쪽(땅 기준, 길이 1), <c>Tick</c> 은 솟기 시작한 때, <c>Down</c> 은 가라앉기 시작하는 때, <c>Fall</c> 은 다 가라앉는 데 걸리는 시간, <c>Late</c> 는 앞의 문이 비켜 주기를 기다렸다가 솟는 시간(초)이다.</summary>
    public sealed class Door
    {
        public Vector2 Hinge, Axis;
        public int Tick, Down;
        public float Power, Fall = .5f, Late;
        public bool Struck, Shut;
        public Road.Barrier? Left, Right;
    }

    /// <summary>
    /// 왕을 향해 달려오는 유령 한 줄. <c>At</c> 은 줄을 세운 순간 상대가 선 자리, <c>Axis</c> 는 거기서 왕을 보는 쪽(땅 기준, 길이 1), <c>Tick</c> 은 일어선 때, <c>Go</c> 는 떠나는 때(아직이면 0),
    /// <c>Gap</c> 은 빈 칸 둘 가운데 앞의 것, <c>End</c> 는 달리다 흩어지는 자리(<c>At</c> 에서 앞으로, 땅 기준 px), <c>Gone</c> 은 흩어지기 시작한 때(아직이면 0)다.
    /// </summary>
    public sealed class Escort
    {
        public Vector2 At, Axis;
        public int Tick, Go, Gap, Gone;
        public float Power, End;
        public bool Struck;

        /// <summary>앞줄이 지금 있는 자리(<c>At</c> 에서 앞으로, 땅 기준 px).</summary>
        public float Front(float tick) => ArkenBody.EscortWay(Go == 0 ? 0f : (tick - Go) * World.Dt) - ArkenBody.EscortFrom;

        /// <summary><paramref name="lane"/> 번째 칸에 유령이 서는가.</summary>
        public bool Full(int lane) => lane != Gap && lane != Gap + 1;

        /// <summary>앞으로 <paramref name="along"/>, 옆으로 <paramref name="side"/>(땅 기준 px)인 자리의 월드 px.</summary>
        public Vector2 Spot(float along, float side) => At + new Vector2(Axis.X * along - Axis.Y * side, (Axis.Y * along + Axis.X * side) / FacingMath.IsoYScale);
    }

    public readonly List<Door> Doors = [];
    public readonly List<Escort> Escorts = [];
}
