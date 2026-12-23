using DiabloDefenceRemastered.Core.Art;
using Color = Microsoft.Xna.Framework.Color;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 바닥 예고의 마법별 색(<see cref="WarningMagic"/>). <see cref="Floor"/> = 바닥과 유닛에 비치는 빛, <see cref="CoreLow"/>·<see cref="CoreHigh"/> = 무늬 속불의 약한 색과 센 색,
/// <see cref="FlameTip"/>·<see cref="FlameRoot"/> = 경계에 선 불꽃의 끝과 뿌리, <see cref="Mote"/> = 떠오르는 티끌. 모양은 <c>GroundGlow.fx</c> 가 결마다 따로 그린다.
/// </summary>
internal sealed record WarningPalette(Rgb Floor, XnaVector3 CoreLow, XnaVector3 CoreHigh, XnaVector3 FlameTip, XnaVector3 FlameRoot, Color Mote)
{
    private static readonly WarningPalette Ember = new(new Rgb(255, 77, 32),
        new(1f, .30f, .055f), new(1f, .72f, .32f), new(1f, .24f, .035f), new(1f, .63f, .22f), new Color(255, 191, 83));

    // 아르켄: 핏빛 저주(2026-12-23 사용자 "아르켄은 이미 붉은 색이라 붉은색으로"). 영혼구와 같은 색이며, 불처럼 보이지 않게 초록을 파랑보다 높이지 않는다
    private static readonly WarningPalette Curse = new(new Rgb(226, 16, 40),
        new(1f, .035f, .085f), new(1f, .50f, .54f), new(.74f, .012f, .05f), new(1f, .20f, .25f), new Color(255, 120, 128));

    // 이셀라: 재 위에 붙는 붉은 불(2026-12-23 사용자 "보라색 말고 불화살이니까 붉은 계열 표식이 맞겠다"). 날아오는 불화살의 밝은 주황보다 짙게 두고,
    // 아르켄의 핏빛과 갈리도록 초록을 파랑보다 높인다
    private static readonly WarningPalette AshFire = new(new Rgb(255, 46, 18),
        new(1f, .13f, .028f), new(1f, .56f, .24f), new(1f, .10f, .016f), new(1f, .44f, .13f), new Color(255, 152, 88));

    // 모르덴과 독액: 끓는 담즙
    private static readonly WarningPalette Bile = new(new Rgb(150, 176, 40),
        new(.40f, .54f, .05f), new(.88f, .94f, .42f), new(.30f, .42f, .03f), new(.72f, .80f, .24f), new Color(205, 232, 96));

    public static WarningPalette Of(WarningMagic magic) => magic switch
    {
        WarningMagic.Curse => Curse,
        WarningMagic.AshFire => AshFire,
        WarningMagic.Bile => Bile,
        _ => Ember,
    };
}
