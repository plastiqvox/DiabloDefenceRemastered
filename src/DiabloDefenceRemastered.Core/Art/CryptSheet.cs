using DiabloDefenceRemastered.Core.Assets;

namespace DiabloDefenceRemastered.Core.Art;

// 동작의 두 원화와 사이에 넣을 자세 수. 반대 방향의 동작은 같은 중간 자세를 거꾸로 읽는다.
public readonly record struct PoseStep(int From, int To, float T);

public sealed class CryptSheet(string file, int width, int height, int ground, int density, int poses,
    params (int From, int To, int Count)[] transitions)
{
    public string File { get; } = file;
    public string MetaFile { get; } = SpriteMeta.MetaFile(file);
    private readonly string _secondPage = SpriteMeta.PageFile(file, 1);
    public string Page(int index) => index switch { 0 => File, 1 => _secondPage, _ => SpriteMeta.PageFile(File, index) };
    public int Width { get; } = width;
    public int Height { get; } = height;
    public int Ground { get; } = ground;
    public int Density { get; } = density;
    public int Poses { get; } = poses;
    public int Frames => _steps.Length;
    private readonly PoseStep[] _steps = Steps(poses, transitions);

    private static PoseStep[] Steps(int keys, (int From, int To, int Count)[] pairs)
    {
        var steps = new List<PoseStep>();
        for (int i = 0; i < keys; i++) steps.Add(new(i, i, 0));
        foreach (var (from, to, count) in pairs)
            for (int i = 1; i <= count; i++) steps.Add(new(from, to, i / (float)(count + 1)));
        return steps.ToArray();
    }

    public PoseStep Step(int index) => _steps[index];

    public int Between(int from, int to, float t)
    {
        if (t <= 0) return from;
        if (t >= 1) return to;
        int start = Poses;
        foreach (var (a, b, count) in transitions)
        {
            if ((from == a && to == b) || (from == b && to == a))
            {
                int i = (int)MathF.Round((from == a ? t : 1 - t) * (count + 1));
                return i == 0 ? a : i > count ? b : start + i - 1;
            }
            start += count;
        }
        throw new ArgumentException($"{File} 연결되지 않은 자세 {from} → {to}");
    }

    public static readonly CryptSheet King = new("own/bosses/arken_combat.png", 424, 312, 300, 2, 16,
        (0, 1, 3), (1, 2, 2), (2, 3, 1), (3, 4, 1), (1, 11, 4), (11, 12, 1), (12, 13, 2),
        (13, 4, 1), (4, 0, 2), (8, 5, 5), (6, 7, 1), (7, 5, 1), (8, 9, 2), (9, 10, 3),
        (5, 6, 1), (15, 14, 5));
    // 지팡이 3연타. 지팡이 없는 몸만 1/15초마다 한 장씩 모두 그렸으므로 중간 자세가 없다. 지팡이는 RoyalStaff 가 맡는다.
    public static readonly CryptSheet Combo = new("own/bosses/arken_combo.png", 640, 544, 444, 2, 48);
    public static readonly CryptSheet Spray = new("own/bosses/morden_spray.png", 336, 288, 252, 3, 9,
        (0, 1, 6), (1, 2, 5), (2, 3, 1), (4, 0, 1));
    // 모르덴의 온몸 동작. 1/15초마다 한 장씩 모두 있어 중간 자세가 없다. 장 번호는 MordenBody 가 정한다.
    // 그림은 시트가 아니라 3D 몸(FleshMesh)이 그린다. 칸의 크기와 발 기준점은 배 지도와 흉터 자리가 함께 쓴다.
    public static readonly CryptSheet Morden = new(FleshMesh.File, 504, 432, 348, 3, MordenBody.Frames);
    // 이셀라의 온몸 동작. 1/15초마다 한 장씩 모두 있어 중간 자세가 없다. 장 번호는 IsellaBody 가 정한다. 그림은 3D 몸(IsellaRig)이 그린다.
    public static readonly CryptSheet Isella = new(IsellaRig.File, 504, 480, 384, 3, IsellaBody.Frames);
    // 무덤지기의 온몸 동작. 장 번호는 GraveBody 가 정하고 그림은 3D 몸(GraveBody.File)이 그린다.
    public static readonly CryptSheet Grave = new(GraveBody.File, 720, 672, 516, 3, GraveBody.Frames);
    // 해골 대장의 온몸 동작. 장 번호는 CaptainBody 가 정하고 그림은 3D 몸(CaptainBody.File)이 그린다.
    public static readonly CryptSheet Captain = new(CaptainBody.File, CaptainBody.Width * 3, CaptainBody.Height * 3, CaptainBody.RootY * 3, 3, CaptainBody.Frames);
    public static readonly CryptSheet Bow = new("own/bosses/isella_bow.png", 288, 264, 232, 3, 5,
        (0, 1, 7), (1, 2, 6), (3, 1, 1), (4, 0, 4));
    public static readonly CryptSheet Guard = new("own/monsters/guard_react.png", 264, 264, 240, 3, 5,
        (1, 0, 4), (2, 3, 3), (3, 4, 5));

    private static CryptSheet Rise(string path) => new(path, 240, 208, 184, 2, 5,
        (0, 1, 2), (1, 2, 4), (3, 2, 4), (4, 3, 2));

    // 도끼 해골의 원투쓰리. 1/30초마다 한 장씩 모두 있어 중간 자세가 없다. 늘 여러 마리가 나오므로 압축된 채로 올린다. 장 번호는 BoneAxe 가 정한다.
    public static readonly CryptSheet BoneCombo = new("own/monsters/bone_combo.bc3", 528, 528, 372, 3, 78);
    // 좀비의 공격과 쓰러진 뒤의 몸. 1/30초마다 한 장씩 모두 있어 중간 자세가 없다. 장 번호는 ZombieBody 가 정한다.
    public static readonly CryptSheet Zombie = new("own/monsters/zombie_body.bc3", 528, 528, 372, 3, ZombieBody.Frames);
    public static readonly CryptSheet Bone = Rise("own/monsters/bone_react.png");
    public static readonly CryptSheet Flesh = Rise("own/monsters/flesh_react.png");
}
