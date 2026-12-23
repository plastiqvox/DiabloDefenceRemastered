namespace DiabloDefenceRemastered.Core.Sim;

// 연출에서만 읽는 기록. 발사 직후 행동 슬롯이 사라져도 마지막 반동은 그릴 수 있어야 한다.
public enum BodyCue : byte { None, Block, Break, Stagger, Thaw, Volley, Snipe, Spray, Brake }

public readonly record struct BodyBeat(BodyCue Kind, int Tick, Vector2 Direction, float StrideTime = 0);

public sealed partial class Enemy
{
    public BodyBeat Beat;

    public void React(BodyCue kind, int tick)
    {
        if (Def.Rank != DefRank.Normal || Action.Active || FrozenTime > 0) return;
        // 연타와 해빙이 방패가 깨지는 동작을 끊지 않게 한다.
        if (Beat.Kind == BodyCue.Break && tick - Beat.Tick < .65f / World.Dt) return;
        if (kind == Beat.Kind && tick - Beat.Tick < (kind == BodyCue.Block ? .14f : .38f) / World.Dt) return;
        Beat = new(kind, tick, Facing);
    }
}
