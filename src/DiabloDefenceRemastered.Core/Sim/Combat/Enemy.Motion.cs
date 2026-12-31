namespace DiabloDefenceRemastered.Core.Sim;

// 연출에서만 읽는 기록. 발사 직후 행동 슬롯이 사라져도 마지막 반동은 그릴 수 있어야 한다.
public enum BodyCue : byte { None, Block, Break, Stagger, Thaw, Spray, Brake }

public readonly record struct BodyBeat(BodyCue Kind, int Tick, Vector2 Direction, float StrideTime = 0);

public sealed partial class Enemy
{
    public BodyBeat Beat;

    /// <summary>그림이 보이는 방향. 모르덴만 쓴다. 겨눈 방향은 <see cref="Facing"/> 이다.</summary>
    public Art.BodyTurn Turn;

    /// <summary>마지막으로 움찔한 틱과, 맞은 쪽으로 밀린 거리(그림의 px). 자리와 판정은 그대로다(<see cref="Art.CryptCombatArt.Flinch"/>).</summary>
    public int FlinchTick = -FlinchTicks;
    public Vector2 FlinchPush;
    /// <summary>무거운 한 방에 밀렸는지. 밀린 채 잠깐 버티다가 천천히 돌아온다.</summary>
    public bool FlinchHeavy;
    public const int FlinchTicks = 11, HeavyFlinchTicks = 24;

    /// <summary>직격을 맞고 움찔한다(2026-12-28). 아픈 만큼 크게 밀리고, 무거운 적일수록 작다. 연타에는 앞의 움찔이 끝나 갈 때만 다시 밀려 떨지 않는다.</summary>
    /// <param name="share">최대 체력에서 이 한 방이 깎은 몫. 쉬지 않고 맞히는 주문은 0으로 준다. 그때는 잔떨림으로 보이지 않게 조금만 밀린다.</param>
    /// <param name="heavy">무거운 한 방(<see cref="Contracts.DamageFlags.Heavy"/>). 보스도 알아볼 만큼 밀린다.</param>
    public void Flinch(Vector2 away, float share, int tick, bool heavy = false)
    {
        if (away == Vector2.Zero || FrozenTime > 0 || InEgg) return;
        float push = heavy
            ? Def.Rank != DefRank.Normal ? Math.Clamp(5.5f + 30f * share, 5.5f, 7f) : Rank == EnemyRank.Normal ? 8f : 6.5f
            : Def.Rank != DefRank.Normal
            ? share > 0f ? Math.Clamp(1.4f + 110f * share, 1.4f, 4.5f) : .9f        // 보스는 체력이 많아 같은 한 방의 몫이 아주 작다
            : (Rank == EnemyRank.Normal ? 1f : .75f) * (share > 0f ? Math.Clamp(3.2f + 8f * share, 3.2f, 6f) : 1.6f);
        if (tick - FlinchTick < (FlinchHeavy ? HeavyFlinchTicks : FlinchTicks) - 2 && push < FlinchPush.Length() + .8f) return;
        (FlinchTick, FlinchHeavy) = (tick, heavy);
        FlinchPush = away * push;
    }

    public void React(BodyCue kind, int tick)
    {
        if (Def.Rank != DefRank.Normal || Action.Active || FrozenTime > 0) return;
        // 연타와 해빙이 방패가 깨지는 동작을 끊지 않게 한다.
        if (Beat.Kind == BodyCue.Break && tick - Beat.Tick < .65f / World.Dt) return;
        if (kind == Beat.Kind && tick - Beat.Tick < (kind == BodyCue.Block ? .14f : .38f) / World.Dt) return;
        Beat = new(kind, tick, Facing);
    }
}
