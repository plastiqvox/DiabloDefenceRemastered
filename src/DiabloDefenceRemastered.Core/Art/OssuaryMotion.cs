using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

namespace DiabloDefenceRemastered.Core.Art;

// 기존 자세 번호는 유지한다. First 이상은 PackOssuaryMotion의 추가 시트에서 읽는다.
// 추가 시트의 앞 25자세는 예전 모르덴, 다음 6자세는 예전 이셀라의 것이라 건너뛴다. 지금은 MordenBody 와 IsellaBody 를 쓴다.
public static class OssuaryMotion
{
    public const int First = 31;
    private const int Blade = First + 31, Roll = Blade + 6, Jump = Roll + 7;

    public static int Stab(float t) => t switch
    {
        < .08f => Blade, < .15f => 0, < .22f => Blade + 1, < .27f => 1,
        < Knife.Impact - .05f => Blade + 2, < Knife.Impact => Blade + 3,
        < .50f => 2, < .60f => Blade + 4, < .76f => 3, _ => Blade + 5
    };

    public static int Recover(float t, float stun) => t switch
    {
        < .07f => 4, < .15f => Roll, < .22f => Roll + 1, < .31f => 5, < .41f => Roll + 2,
        _ when t < stun => 6, // 쓰러진 채 기절
        _ => (t - stun) switch
        {
            < .12f => Roll + 3, < .24f => Roll + 4, < .36f => 7,
            < .50f => Roll + 5, < .63f => Roll + 6, _ => 8
        }
    };

    public static int Air(int step) => step switch { 1 => Jump, 2 => Jump + 1, 5 => Jump + 2, _ => -1 };
}
