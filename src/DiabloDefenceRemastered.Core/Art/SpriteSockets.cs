using DiabloDefenceRemastered.Core.Assets;

namespace DiabloDefenceRemastered.Core.Art;

/// <summary>
/// 2D 캐릭터의 칸마다 3D를 붙일 자리와, 그 자리의 그림에서 뽑은 살색(어두운 골 → 밝은 살 네 단계). <c>tools/SpriteSockets</c> 가 만든다.
/// 그림을 새로 그리거나 시트를 더하면 도구를 다시 돌린다. 원화의 해시가 다르면 시험이 알려 준다.
/// </summary>
public sealed record SocketMap
{
    public string Unit { get; init; } = "";
    public IReadOnlyList<int[]> Flesh { get; init; } = [];
    public IReadOnlyList<SocketSheet> Sheets { get; init; } = [];

    public static SocketMap Read(string path) => AssetJson.Read<SocketMap>(path);
}

public sealed record SocketSheet
{
    /// <summary>동작 시트의 파일, 또는 묶음 그림의 이름(확장자 없음 — <see cref="Action"/> 이 있을 때).</summary>
    public string File { get; init; } = "";
    /// <summary>묶음 그림의 동작. 비면 고른 칸의 시트.</summary>
    public string Action { get; init; } = "";
    public int[] Cell { get; init; } = [];
    public int Columns { get; init; }
    /// <summary>한 줄이 한 방향인 시트. 아니면 자세마다 여덟 방향이 이어진다.</summary>
    public bool ByDirection { get; init; }
    public int Poses { get; init; }
    public string Sha256 { get; init; } = "";
    /// <summary>자세 × 8방향 × (x, y). 발에서 잰 월드 px, 적 배율 1.</summary>
    public int[] Points { get; init; } = [];

    public (int X, int Y) CellAt(int pose, int dir)
    {
        if (ByDirection) return (pose * Cell[0], dir * Cell[1]);
        int slot = pose * 8 + dir;
        return (slot % Columns * Cell[0], slot / Columns * Cell[1]);
    }
}
