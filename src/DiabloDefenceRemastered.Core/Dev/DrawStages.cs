using System.Globalization;
using System.Text;

namespace DiabloDefenceRemastered.Core.Dev;

/// <summary>한 장을 그리는 단계. 차례는 그리는 순서이고 한 장에 여러 번 나오는 단계는 더한다. 보이는 이름은 <see cref="DrawStages.Name"/>.</summary>
public enum DrawStage : byte
{
    Setup, Film, Bosses, Foes, Hero, Room, Sprites, Ground, Normals, Decode, CopyBack,
    Lights, Sky, Bounce, UnitShadows, Ao, SpellLight, Fog, MinLight, ApplyLight,
    Water, Shafts, Display, Effects, Rim, Outline, Glow, Linear, Fireball,
    Bloom, Distortion, Tone, Tilt, Fxaa, Present, Hud,
}

/// <summary>단계별 시간(<see cref="DrawStage"/> 차례의 ms 배열)을 글로 쓴다. 로그에서 한 낱말로 읽히게 이름에는 띄어쓰기를 넣지 않는다.</summary>
public static class DrawStages
{
    private static readonly string[] Names =
    [
        "준비", "컷신", "보스몸", "적몸", "주인공몸", "방", "바닥과유닛", "발자리", "법선", "색풀기", "되복사",
        "빛", "하늘빛", "되비침", "유닛그림자", "주변광가림", "주문빛", "안개", "최소밝기", "빛입히기",
        "물", "빛줄기", "표시색", "효과", "림라이트", "윤곽선", "발광", "선형색", "파이어볼",
        "빛번짐", "왜곡", "톤매핑", "틸트시프트", "FXAA", "출력", "HUD",
    ];

    public static int Count => Names.Length;
    public static string Name(DrawStage stage) => Names[(int)stage];

    /// <summary>오래 걸린 차례의 단계 번호. <paramref name="least"/> ms 에 못 미치는 단계는 뺀다.</summary>
    public static int[] Slowest(ReadOnlySpan<float> ms, int top = int.MaxValue, float least = .005f)
    {
        var values = ms.ToArray();
        return [.. Enumerable.Range(0, values.Length).Where(i => values[i] >= least).OrderByDescending(i => values[i]).Take(top)];
    }

    /// <summary>오래 걸린 차례로 <c>빛=1.92 방=1.10</c>. 남는 단계가 없으면 <c>-</c>.</summary>
    public static string Format(ReadOnlySpan<float> ms, int top = int.MaxValue, float least = .005f, string equals = "=", string between = " ")
    {
        var text = new StringBuilder();
        foreach (int i in Slowest(ms, top, least))
        {
            if (text.Length > 0) text.Append(between);
            text.Append(Names[i]).Append(equals).Append(ms[i].ToString("0.00", CultureInfo.InvariantCulture));
        }
        return text.Length > 0 ? text.ToString() : "-";
    }
}
