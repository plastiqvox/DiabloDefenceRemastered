namespace DiabloDefenceRemastered.Core.Common;

/// <summary>화면 문구의 한국어 조사(2026-12-04 문구 정리 — 문 위 "대성당으로"·"지하묘지로").</summary>
public static class KoreanText
{
    /// <summary>
    /// <paramref name="word"/> + 로/으로: 마지막 글자에 받침이 있으면 "으로", 받침이 없거나 ㄹ 받침이면 "로".
    /// 한글 음절이 아닌 끝 글자(숫자·영문)는 "로".
    /// </summary>
    public static string To(string word)
    {
        if (word.Length == 0) return word;
        var last = word[^1];
        if (last is < '가' or > '힣') return word + "로";
        var final = (last - '가') % 28;   // 0 = 받침 없음, 8 = ㄹ
        return word + (final is 0 or 8 ? "로" : "으로");
    }
}
