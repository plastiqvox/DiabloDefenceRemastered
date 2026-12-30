using DiabloDefenceRemastered.Core.Geometry;
using System.Globalization;

namespace DiabloDefenceRemastered.Core.Art;

/// <summary>아르켄의 동작. <c>ActionState.Stage</c> 에 담긴다.</summary>
public enum ArkenMove : byte
{
    None,
    /// <summary>세 번의 판결 · 셋째를 머리 위에서 더 버티는 엇박 · 유령 호위대를 부르는 왕의 행차 · 봉인 · 세 번의 노크 · 호위 부르기.</summary>
    Cuts, CutsLate, Parade, Seal, Knock, Guard,
    /// <summary>가슴을 누르던 손이 밀려나고 촉수가 일어선다.</summary>
    Wake,
    /// <summary>지팡이를 땅에 박아 발밑과 그 바깥을 차례로 흔드는 지진 · 상대 양옆에서 솟아 닫히는 문 · 2페이즈에만 있는 둘: 촉수로 낚아채 끌어와 내려치기, 지팡이와 촉수가 따로 치는 갈라진 몸.</summary>
    Quake, Doors, Hook, Twin,
    /// <summary>2페이즈. 촉수 휘두르기 · 어깨 너머 촉수가 넷째를 치는 판결과 그 엇박 · 행차 · 금이 뻗는 봉인 · 촉수가 둘러싸는 노크.</summary>
    Lash, Cuts2, Cuts2Late, Parade2, Seal2, Knock2,
    /// <summary>닫히는 문 · 돌아보지 않고 촉수로 등 뒤를 쓸기.</summary>
    Doors2, Tail2,
    /// <summary>촉수가 왕을 땅속으로 끌고 들어가 상대 곁에서 솟게 한다. 솟으면 늘 판결로 잇는다.</summary>
    Sink,
    /// <summary>갈비뼈가 벌어지고 왕의 다리가 부러진 자리에서 뼈 다리 여섯이 돋는다.</summary>
    Opened,
    /// <summary>3페이즈. 지팡이에 이어 두 앞다리 · 앞다리로 셋을 찌르기 · 덮치기 · 갈비뼈에서 나온 손이 땅을 쥐고 몸을 끌어온다 · 왕이 제 가슴을 붙든다(공격이 없다).</summary>
    Smash, Stab, Pounce, Grasp, Hold,
    /// <summary>벌어진 가슴에서 새는 빛으로 바닥을 훑는 문빛 · 등 뒤를 촉수로 쓸기 · 빨아들여 갈비뼈로 물기 · 여섯 다리로 한 바퀴를 찍고 배로 내리깔기.</summary>
    Shine, Tail3, Maw, Gyre,
}

/// <summary>
/// 아르켄의 동작 시간과 닿는 자리(2026-12-29). 그림과 판정이 같은 악보에서 나온 표(<see cref="ArkenMoves"/>)를 읽어, 보이는 지팡이가 몸에 닿거나 찍은 자리 안에 있어야 맞는다. 지팡이는 날이 아니라 문을 두드리는 몽둥이라, 옆으로 베지 않고 모두 찍는다.
/// 자리는 모형 단위이고 앞이 -y, 그의 왼쪽이 +x 다. 화면으로 돌리는 셈은 문지기 기사와 같다(<see cref="GateKnightBody.Floor"/>).
/// </summary>
public static class ArkenBody
{
    public const float Unit = GateKnightRig.Unit;
    /// <summary>한 손으로 찍은 지팡이의 밑동 둘레에서 맞는 반경(땅 기준 px).</summary>
    public const float ThudBurst = 36f;
    /// <summary>셋째 판결이 땅을 찍는 때와 엇박에서 더 버티는 시간, 봉인이 찍는 때(초).</summary>
    public const float VerdictAt = 2.55f, Held = .6f, SealAt = 1.35f;
    /// <summary>2페이즈의 셋째 판결과 엇박에서 더 버티는 시간. 촉수의 대답은 늘 그 <see cref="Fuse"/> 뒤에 땅에 닿는다.</summary>
    public const float Verdict2At = 2.7635f, Held2 = .55f;
    /// <summary>봉인의 금에서 촉수가 솟는 때, 금 끝까지 솟는 데 걸리는 시간(초), 금의 길이와 폭의 반(땅 기준 px), 금 사이의 각(라디안)과 수.</summary>
    public const float VeinAt = SealAt + Fuse, VeinRun = .18f, VeinLong = 17f * Unit, VeinWide = 13f, VeinGap = .62f;
    public const int Veins = 5;
    /// <summary>노크한 자리를 둘러싸는 촉수의 뿌리까지 거리(땅 기준 px). 셋째는 더 멀리서 다섯이 덮는다.</summary>
    public const float RingNear = 6.6f * Unit, RingFar = 7.6f * Unit;
    /// <summary>노크 뒤 땅이 터지기까지, 호위가 일어서는 때, 가슴이 열리는 때(초).</summary>
    public const float Fuse = .75f, GuardAt = 1.2f, OpenAt = 1.68f;
    /// <summary>땅속으로 다 끌려 들어간 때, 거기서 상대 곁까지 금이 달리는 동안, 다시 다 솟는 때(초. 땅속에 있는 동안은 동작의 시간이 멎는다)와 잠기는 깊이(모형 단위).</summary>
    public const float SunkAt = .6f, Under = .8f, RisenAt = SunkAt + .4f, Deep = 21f;
    /// <summary>갈비뼈가 터지며 몸이 바뀌는 때와 뼈 다리로 다 일어서는 때(초). 그때까지는 다치지 않는다.</summary>
    public const float GoreAt = 1.65f, RootedAt = 3.3f;
    /// <summary>내려찍기의 지팡이가 땅에 닿는 때(초). 앞다리는 <see cref="Fuse"/> 뒤에 찍는다.</summary>
    public const float SmashAt = 1.35f;
    /// <summary>덮치기: 뛰는 때와 여섯 다리가 땅에 박히는 때, 치켜든 앞다리를 내려 딛는 때(초), 악보에서 뛰는 거리와 상대에 맞춰 그 거리를 줄이고 늘리는 배율, 여섯 다리가 짚는 자리의 반경(땅 기준 px).</summary>
    public const float LeapAt = .96f, LandAt = 1.60f, RearAt = .79f, Leap = 20f * Unit, LeapLeast = .5f, LeapMost = 1.9f, Splay = 11f * Unit;
    /// <summary>닫히는 문: 솟아서 쾅 닫히기까지 · 다 솟는 데 걸리는 시간 · 닫히는 데 걸리는 시간(초), 문짝의 길이와 상대에게서 경첩까지의 거리(땅 기준 px), 벌어진 각의 반(라디안).
    /// 경첩은 왕의 반대쪽이라 벌어진 쪽이 늘 왕을 향한다.</summary>
    public const float DoorShut = .95f, DoorRise = .28f, DoorSwing = .17f, DoorLong = 14.6f * Unit, DoorBack = 74f, DoorWide = .86f;
    /// <summary>지팡이를 꽂아 첫 문이 솟는 때와, 비틀어 닫는 때 둘(초). 첫 문을 닫을 때 둘째 문이 솟는다.</summary>
    public static ReadOnlySpan<float> Turns => [.55f, 1.50f, 2.45f];
    /// <summary>행차: 호위대가 상대 뒤에 서는 때와 한 줄씩 달려오는 때 둘(초).</summary>
    public const float CallAt = .5f;
    public static ReadOnlySpan<float> Calls => [1.22f, 2.22f];
    /// <summary>한 줄의 칸 수와 칸 사이, 줄 뒤에 겹쳐 선 줄 수와 그 사이, 상대에게서 떨어져 서는 거리, 다 달릴 때의 빠르기(땅 기준 px, px/초), 유령 하나의 몸(px),
    /// 왕에게서 이만큼 안으로는 들어오지 못하고 흩어지는 거리(땅 기준 px).</summary>
    public const int Lanes = 7, Ranks = 2;
    public const float LaneGap = 42f, RankGap = 46f, EscortFrom = 125f, EscortPace = 300f, EscortBody = 13f, EscortEnd = 92f;
    /// <summary>낚아챈 촉수가 다 뻗은 때와 그 끝까지의 거리, 끌고 온 자리를 내려찍는 때(초, 모형 단위, 초).</summary>
    public const float HookAt = 1f, HookLong = 29.5f, HookSlamAt = 1.75f;
    /// <summary>지진: 지팡이를 박아 발밑이 흔들리는 때(초), 첫 진동이 닿는 반경과 여진이 닿는 바깥 반경(땅 기준 px), 여진이 솟는 자리의 수.</summary>
    public const float QuakeAt = .95f, QuakeNear = 100f, QuakeFar = 205f;
    public const int Heaves = 12;
    /// <summary>첫 진동이 일으킨 먼지가 걷히는 때(진동에서 잰 초). 여진이 솟기 전에 안쪽이 비어 보여야 한다.</summary>
    public const float CalmBy = .44f;
    /// <summary>문빛: 훑기 시작하고 끝나는 때, 되돌아오기 시작하고 끝나는 때(초), 정면에서 양쪽으로 벌어진 각(라디안), 빛이 땅에 닿기 시작하는 거리(땅 기준 px)와 빛 폭의 반(라디안).</summary>
    public const float ShineFrom = 1.15f, ShineTo = 3.15f, ShineBack = 3.65f, ShineEnd = 4.75f, ShineSpan = 72f * MathF.PI / 180f, ShineNear = 120f, ShineWide = .055f;
    /// <summary>들이켜기: 빨아들이기 시작하고 끝나는 때와 무는 때(초), 빨려 드는 거리와 무는 거리(땅 기준 px), 무는 각의 반(라디안).</summary>
    public const float MawFrom = .72f, MawTo = 2.42f, BiteAt = 2.64f, MawReach = 430f, Bite = 118f, BiteWide = 1.1f;
    /// <summary>여섯 다리: 배가 땅에 떨어지는 때(초)와 깔리는 반경(땅 기준 px), 그 앞에 다리가 찍는 수.</summary>
    public const float BellyAt = 2.62f, Belly = 92f;
    public const int Gyres = 6;
    /// <summary>갈비뼈에서 나온 손이 땅을 쥐는 때(초).</summary>
    public const float ClawAt = 1.25f;
    /// <summary>고리가 타격보다 이만큼 먼저 빛난다(초).</summary>
    public const float Glint = .3f;
    /// <summary>땅을 두드리는 때(초).</summary>
    public static ReadOnlySpan<float> Knocks => [.70f, 1.45f, 2.20f];

    /// <summary>노크할 때 지팡이가 땅을 두드리는 자리(발밑 기준, 모형 단위).</summary>
    public static readonly Vector2 KnockSpot = new(-1.5f, -6.5f);

    private const int Moves = (int)ArkenMove.Gyre + 1;
    private const float Way40 = 40f, Beat = 120f, Early = .1f;
    private static readonly float[] Lengths = new float[Moves];
    private static readonly float[][] Ways = new float[Moves][];
    private static readonly (float On, float Off)[][] Strikes = new (float, float)[Moves][];
    private static readonly float[][][] Staffs = new float[Moves][][];
    private static readonly Dictionary<(ArkenMove Move, int Blow), (float From, float[] Path)> Fleshes = [];
    private static readonly Dictionary<(ArkenMove Move, int Blow), float[][]> Bones = [];

    static ArkenBody()
    {
        for (var m = 0; m < Moves; m++) (Ways[m], Strikes[m], Staffs[m]) = ([0f, 0f, 0f, 0f], [], []);
        foreach (var (move, length, way, blows) in ArkenMoves.All)
        {
            int m = (int)move;
            (Lengths[m], Ways[m]) = (length, Read(way));
            (Strikes[m], Staffs[m]) = ([.. blows.Select(b => (b.On, b.Off))], [.. blows.Select(b => Read(b.Staff))]);
        }
        Lengths[(int)ArkenMove.Sink] = RisenAt;
        foreach (var (move, blow, from, path) in ArkenMoves.Flesh) Fleshes[(move, blow)] = (from, Read(path));
        foreach (var legs in ArkenMoves.Legs.GroupBy(l => (l.Move, l.Blow))) Bones[legs.Key] = [.. legs.Select(l => Read(l.Path))];
        static float[] Read(string s) => [.. s.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => float.Parse(w, CultureInfo.InvariantCulture))];
    }

    public static float Length(ArkenMove move) => Lengths[(int)move];

    /// <summary>지팡이가 닿으면 맞는 동안.</summary>
    public static ReadOnlySpan<(float On, float Off)> Blows(ArkenMove move) => Strikes[(int)move];

    public static bool Cuts(ArkenMove move) => move is ArkenMove.Cuts or ArkenMove.CutsLate or ArkenMove.Cuts2 or ArkenMove.Cuts2Late;
    public static bool Parades(ArkenMove move) => move is ArkenMove.Parade or ArkenMove.Parade2;
    public static bool Seals(ArkenMove move) => move is ArkenMove.Seal or ArkenMove.Seal2;
    public static bool Knocking(ArkenMove move) => move is ArkenMove.Knock or ArkenMove.Knock2;
    public static bool Gates(ArkenMove move) => move is ArkenMove.Doors or ArkenMove.Doors2;
    /// <summary>등 뒤로 돌아간 상대를 촉수로 쓰는 동작인가.</summary>
    public static bool Tails(ArkenMove move) => move is ArkenMove.Tail2 or ArkenMove.Tail3;
    /// <summary>한 손으로 짧게 찍는 타격인가. 찍은 자리 둘레(<see cref="ThudBurst"/>)만 맞는다.</summary>
    public static bool Thuds(ArkenMove move, int n) => Cuts(move) && n < 2 || move == ArkenMove.Twin && n % 3 == 0;
    /// <summary>한 손으로 찍은 지팡이가 땅에 닿는 때(초).</summary>
    public static float ThudAt(ArkenMove move, int n) => Strikes[(int)move][n].On + .06f;
    /// <summary>상대의 몸에 막히지 않고 지나가는 동작인가.</summary>
    public static bool Passes(ArkenMove move) => move is ArkenMove.Pounce or ArkenMove.Grasp;

    /// <summary><paramref name="n"/> 번째 타격이 온 힘으로 내려찍는 것인가(<see cref="SlamAt"/>). 판결의 1·2타는 한 손으로 짧게 찍는다(<see cref="Thuds"/>).</summary>
    public static bool Chops(ArkenMove move, int n) => Seals(move) || n == ChopOf(move);
    /// <summary>내려찍는 타격이 몇 번째인가. 없으면 음수다.</summary>
    public static int ChopOf(ArkenMove move) => Cuts(move) ? 2 : Seals(move) || move is ArkenMove.Smash or ArkenMove.Quake ? 0 : move == ArkenMove.Hook ? 1 : -1;
    /// <summary>지팡이가 아니라 촉수나 갈비뼈에서 나온 손이 치는가.</summary>
    public static bool Flesh(ArkenMove move, int n) => Fleshes.ContainsKey((move, n));
    /// <summary>몸이 끌려가며 지나는 길의 것을 치는가. 갈비뼈에서 나온 손은 앞으로 끌고 간다.</summary>
    public static bool Drags(ArkenMove move, int n) => n == 1 && move == ArkenMove.Grasp;
    /// <summary>이 타격에서 땅을 찍는 뼈 다리의 수.</summary>
    public static int Legs(ArkenMove move, int n) => Bones.TryGetValue((move, n), out var legs) ? legs.Length : 0;

    /// <summary>내려찍은 지팡이가 땅에 닿는 때(초). 없으면 음수다.</summary>
    public static float SlamAt(ArkenMove move) => move switch
    {
        ArkenMove.Cuts => VerdictAt,
        ArkenMove.CutsLate => VerdictAt + Held,
        ArkenMove.Cuts2 => Verdict2At,
        ArkenMove.Cuts2Late => Verdict2At + Held2,
        ArkenMove.Seal or ArkenMove.Seal2 => SealAt,
        ArkenMove.Smash => SmashAt,
        ArkenMove.Hook => HookSlamAt,
        ArkenMove.Quake => QuakeAt,
        _ => -1f,
    };

    /// <summary>둘레의 땅을 흔드는 때(초). 지진과, 들이켠 끝에 온몸으로 땅을 물어뜯을 때다. 없으면 음수다.</summary>
    public static float ShakeAt(ArkenMove move) => move switch { ArkenMove.Quake => QuakeAt, ArkenMove.Maw => BiteAt, _ => -1f };

    /// <summary>흔들린 땅의 바깥 둘레가 뒤따라 솟는 때(초). 들이켜기는 버티느라 기력을 쓴 뒤라 지진보다 늦고, 다른 땅의 대답처럼 <see cref="Fuse"/> 뒤다. 없으면 음수다.</summary>
    public static float AfterAt(ArkenMove move) => move switch { ArkenMove.Quake => QuakeAt + .55f, ArkenMove.Maw => BiteAt + Fuse, _ => -1f };

    /// <summary>연타의 둘째가 지나가고 셋째를 들기 직전(초). 여기서 멀리 빠진 상대를 따라붙을지 정한다. 없으면 음수다.</summary>
    public static float TurnAt(ArkenMove move) => move switch
    {
        ArkenMove.Cuts or ArkenMove.CutsLate => 1.76f,
        ArkenMove.Cuts2 or ArkenMove.Cuts2Late => 1.97f,
        ArkenMove.Stab => 1.55f,
        _ => -1f,
    };

    /// <summary>판결 뒤에 어깨 너머 촉수가 땅을 치는 때(초). 없으면 음수다.</summary>
    public static float AnswerAt(ArkenMove move) => move is ArkenMove.Cuts2 or ArkenMove.Cuts2Late ? SlamAt(move) + Fuse : -1f;

    /// <summary>마지막 타격이 끝나 빈틈이 시작되는 때(초).</summary>
    public static float Open(ArkenMove move) => move switch
    {
        ArkenMove.Knock2 => Knocks[^1] + Fuse,
        ArkenMove.Seal2 => VeinAt + VeinRun,
        ArkenMove.Doors or ArkenMove.Doors2 => Turns[^1],
        ArkenMove.Parade or ArkenMove.Parade2 => Calls[^1],
        ArkenMove.Shine => ShineEnd,
        ArkenMove.Quake or ArkenMove.Maw => AfterAt(move),
        _ => Strikes[(int)move] is [.., var last] ? last.Off : Lengths[(int)move],
    };

    /// <summary>땅속에 잠긴 깊이(모형 단위). 발목이 잡혀 조금 가라앉았다가 단숨에 끌려 들어가고, 솟을 때는 튀어 오른다.</summary>
    public static float Depth(float t)
    {
        if (t >= SunkAt) return Deep * MathF.Pow(1f - Math.Clamp((t - SunkAt) / (RisenAt - SunkAt), 0f, 1f), 3f);
        float hold = Math.Clamp(t / .22f, 0f, 1f), pull = Math.Clamp((t - .22f) / (SunkAt - .22f), 0f, 1f);
        return .8f * hold * hold + (Deep - .8f) * pull * pull;
    }

    /// <summary>그때까지 몸이 옮겨 간 자리(모형 단위, 앞이 -y). <paramref name="stretch"/> 는 덮치거나 파고들 때 상대와의 거리에 맞춰 앞으로 나아가는 몫에 곱하는 배율이다(<see cref="Stretch"/>). 파고들 때는 발이 닿기까지만 곱해, 디딘 발이 미끄러지지 않는다.</summary>
    public static Vector2 Way(ArkenMove move, float t, float stretch = 1f)
    {
        var way = Ways[(int)move];
        float at = Math.Clamp(t * Way40, 0f, way.Length / 2 - 1.001f);
        int k = (int)at * 2;
        var to = k + 3 >= way.Length ? new Vector2(way[^2], way[^1]) : Vector2.Lerp(new(way[k], way[k + 1]), new(way[k + 2], way[k + 3]), at - (int)at);
        return to.Y >= 0f ? to : to with { Y = to.Y * stretch };
    }

    /// <summary>지금 동작의 나아가는 배율. 덮치기만 뛰는 순간에 정한다.</summary>
    public static float Stretch(in Sim.Enemies.ActionState action) =>
        (ArkenMove)action.Stage == ArkenMove.Pounce && action.T >= LeapAt ? action.From.X : 1f;

    /// <summary>치는 동안의 뼈 다리 하나. 끝과 무릎(발밑 기준, 모형 단위).</summary>
    public static (Vector3 Tip, Vector3 Knee) Leg(ArkenMove move, int n, int leg, float t)
    {
        var path = Bones[(move, n)][leg];
        float at = Math.Clamp((t - Strikes[(int)move][n].On + Early) * Beat, 0f, path.Length / 6 - 1.001f), q = at - (int)at;
        var a = path.AsSpan((int)at * 6, 12);
        return (Vector3.Lerp(new(a[0], a[1], a[2]), new(a[6], a[7], a[8]), q), Vector3.Lerp(new(a[3], a[4], a[5]), new(a[9], a[10], a[11]), q));
    }

    /// <summary>발밑에서 본, 뼈 다리가 땅을 찍은 자리(화면 px).</summary>
    public static Vector2 LegSpot(ArkenMove move, int n, int leg, Vector2 dir)
    {
        var (tip, _) = Leg(move, n, leg, Strikes[(int)move][n].Off);
        return GateKnightBody.Floor(new(tip.X, tip.Y), dir);
    }

    /// <summary>발밑에서 본, 갈비뼈에서 나온 손이 땅을 쥔 자리(화면 px).</summary>
    public static Vector2 ClawSpot(Vector2 dir)
    {
        Span<Vector3> joints = stackalloc Vector3[8];
        Flesh(ArkenMove.Grasp, 0, ClawAt, joints);
        return GateKnightBody.Floor(new(joints[7].X, joints[7].Y), dir);
    }

    /// <summary>치는 동안의 지팡이 밑동과 쥔 손(발밑 기준, 모형 단위).</summary>
    public static (Vector3 Tip, Vector3 Hand) Staff(ArkenMove move, int n, float t)
    {
        var path = Staffs[(int)move][n];
        float at = Math.Clamp((t - Strikes[(int)move][n].On + Early) * Beat, 0f, path.Length / 6 - 1.001f), q = at - (int)at;
        var a = path.AsSpan((int)at * 6, 12);
        return (Vector3.Lerp(new(a[0], a[1], a[2]), new(a[6], a[7], a[8]), q), Vector3.Lerp(new(a[3], a[4], a[5]), new(a[9], a[10], a[11]), q));
    }

    /// <summary>치는 동안의 촉수. 뿌리에서 끝까지 여덟 점(발밑 기준, 모형 단위)을 채운다.</summary>
    public static void Flesh(ArkenMove move, int n, float t, Span<Vector3> joints)
    {
        var (from, path) = Fleshes[(move, n)];
        float at = Math.Clamp((t - from) * 20f, 0f, path.Length / 24 - 1.001f), q = at - (int)at;
        // 장 사이가 20분의 1초라 곧게 이으면 끝의 길이 각진다. 앞뒤 장까지 보고 둥글게 잇는다.
        int k = (int)at, last = path.Length / 24 - 1;
        for (var j = 0; j < 8; j++) joints[j] = Round(Joint(Math.Max(0, k - 1), j), Joint(k, j), Joint(Math.Min(last, k + 1), j), Joint(Math.Min(last, k + 2), j), q);

        static Vector3 Round(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float q) =>
            b + .5f * q * (c - a + q * (2f * a - 5f * b + 4f * c - d + q * (3f * (b - c) + d - a)));
        Vector3 Joint(int frame, int j) => new(path[frame * 24 + j * 3], path[frame * 24 + j * 3 + 1], path[frame * 24 + j * 3 + 2]);
    }

    /// <summary>솟은 지 <paramref name="age"/> 초인 문짝이 벌어진 각의 반(라디안). 닫히기 직전에 조금 더 벌어졌다가 단숨에 맞닿는다.</summary>
    public static float DoorTurn(float age)
    {
        float draw = Math.Clamp((age - DoorShut + DoorSwing + .20f) / .20f, 0f, 1f), shut = Math.Clamp((age - DoorShut + DoorSwing) / DoorSwing, 0f, 1f);
        return DoorWide * (1f + .07f * draw * draw * (3f - 2f * draw)) * (1f - shut * shut);
    }

    /// <summary>문짝의 끝(화면 px). <paramref name="axis"/> 는 경첩에서 왕을 보는 쪽(땅 기준, 길이 1), <paramref name="side"/> 는 -1 이나 1 이다.</summary>
    public static Vector2 DoorTip(Vector2 hinge, Vector2 axis, int side, float turn)
    {
        var (s, c) = MathF.SinCos(turn * side);
        return hinge + new Vector2(axis.X * c - axis.Y * s, (axis.X * s + axis.Y * c) / FacingMath.IsoYScale) * DoorLong;
    }

    /// <summary>행차의 앞줄이 떠난 지 <paramref name="t"/> 초에 나아간 거리(땅 기준 px). 첫 0.2초에 속도가 붙는다.</summary>
    public static float EscortWay(float t) => t <= 0f ? 0f : EscortPace * (t < .2f ? t * t * 2.5f : t - .1f);

    /// <summary>발밑에서 본 바닥 자리(화면 px). 내려찍은 지팡이 밑동이 땅에 닿은 곳이다.</summary>
    public static Vector2 Spot(ArkenMove move, Vector2 dir) => Spot(move, ChopOf(move), dir);

    /// <summary><paramref name="n"/> 번째로 찍은 지팡이 밑동이 땅에 닿은 자리(화면 px).</summary>
    public static Vector2 Spot(ArkenMove move, int n, Vector2 dir)
    {
        var (tip, _) = Staff(move, n, Thuds(move, n) ? ThudAt(move, n) : SlamAt(move));
        return GateKnightBody.Floor(new(tip.X, tip.Y), dir);
    }

    /// <summary>발밑에서 본, 어깨 너머로 넘어온 촉수의 끝이 땅을 치는 자리(화면 px). 늘 그의 왼쪽 앞이다.</summary>
    public static Vector2 AnswerSpot(ArkenMove move, Vector2 dir) => Lands(move, 3, AnswerAt(move) + .06f, dir);

    /// <summary>발밑에서 본, 그때 촉수 끝의 자리(화면 px).</summary>
    public static Vector2 Lands(ArkenMove move, int n, float t, Vector2 dir)
    {
        Span<Vector3> joints = stackalloc Vector3[8];
        Flesh(move, n, t, joints);
        return GateKnightBody.Floor(new(joints[7].X, joints[7].Y), dir);
    }

    /// <summary>다음에 찍을 자리가 상대에게 떨어지려면 몸이 향해야 하는 쪽. 한 손으로 찍는 자리는 정면이 아니라 왼쪽 앞, 오른쪽 앞이다.</summary>
    public static Vector2 Toward(ArkenMove move, float t, Vector2 hero)
    {
        int n = Cuts(move) ? t < ThudAt(move, 0) ? 0 : t < ThudAt(move, 1) ? 1 : 2 : -1;
        if (n < 0) return hero;
        var spot = Spot(move, n, Vector2.UnitY);
        float lean = MathF.Atan2(spot.Y * FacingMath.IsoYScale, spot.X) - MathF.PI * .5f;
        var (s, c) = MathF.SinCos(MathF.Atan2(hero.Y * FacingMath.IsoYScale, hero.X) - lean);
        return Vector2.Normalize(new(c, s / FacingMath.IsoYScale));
    }

    /// <summary>여진이 솟는 자리(왕의 발밑에서 잰 화면 px). 왕이 어디를 보든 늘 같은 자리다. 고리 전체가 맞으므로, 안팎으로 어긋나게 놓아 금 사이에 설 자리가 있어 보이지 않게 한다. <paramref name="other"/> 면 같은 쪽에서 금이 비킨 자리다.</summary>
    public static Vector2 Heave(int k, bool other = false)
    {
        var (s, c) = MathF.SinCos((k + .12f * MathF.Sin(k * 2.4f)) * MathF.Tau / Heaves);
        return new Vector2(c, s / FacingMath.IsoYScale) * (other ? k % 2 == 0 ? QuakeFar - 17f : QuakeNear + 15f : (QuakeNear + QuakeFar) * .5f + (k % 2 == 0 ? -17f : 17f) + 5f * MathF.Sin(k * 4.1f));
    }

    /// <summary>문빛이 지금 비추는 각(라디안, 정면이 0 이고 그의 왼쪽이 +)과 밝기, 몇 번째로 훑는 중인가. 훑는 동안이 아니면 차례가 음수다.</summary>
    public static (float Turn, float Much, int Sweep) Beam(float t)
    {
        if (t < ShineFrom) return (ShineSpan, .45f * GateKnightBody.Ease(.80f, ShineFrom, t), -1);
        if (t <= ShineTo) return (ShineSpan * (1f - 2f * (t - ShineFrom) / (ShineTo - ShineFrom)), GateKnightBody.Ease(ShineFrom - .15f, ShineFrom + .1f, t), 0);
        // 숨을 들이켜는 동안 가늘게 꺼져 가다가, 되튀듯 다시 켜진다
        if (t < ShineBack) return (-ShineSpan, 1f - .85f * GateKnightBody.Ease(ShineTo, ShineTo + .16f, t) + .85f * GateKnightBody.Ease(ShineBack - .14f, ShineBack, t), -1);
        if (t <= ShineEnd) return (ShineSpan * (2f * (t - ShineBack) / (ShineEnd - ShineBack) - 1f), 1f, 1);
        return (ShineSpan, 1f - GateKnightBody.Ease(ShineEnd, ShineEnd + .28f, t), -1);
    }

    /// <summary>발밑에서 본, 정면에서 <paramref name="turn"/>(라디안, 그의 왼쪽이 +) 만큼 돌아간 쪽의 바닥 자리(화면 px). <paramref name="far"/> 는 땅 기준 px 다.</summary>
    public static Vector2 Bearing(float turn, float far, Vector2 dir)
    {
        var (s, c) = MathF.SinCos(turn);
        return GateKnightBody.Floor(new Vector2(s, -c) * (far / Unit), dir);
    }

    /// <summary>숨이 상대를 빨아들이는 세기(0~1). 멀수록 약하고, 코앞에서는 멎는다.</summary>
    public static float Draft(float t, float far) => t is < MawFrom or > MawTo ? 0f :
        GateKnightBody.Ease(MawFrom, MawFrom + .35f, t) * Math.Clamp((MawReach - far) / 170f, 0f, 1f) * Math.Clamp((far - 62f) / 34f, 0f, 1f);

    /// <summary>봉인이 찍은 자리에서 <paramref name="vein"/> 번째 금이 <paramref name="far"/>(0~1)만큼 간 곳(화면 px).</summary>
    public static Vector2 Vein(int vein, float far, Vector2 dir)
    {
        var (s, c) = MathF.SinCos((vein - (Veins - 1) / 2) * VeinGap);
        return GateKnightBody.Floor(new Vector2(s, -c) * (VeinLong / Unit * far), dir);
    }

    /// <summary>노크마다 솟는 촉수의 수.</summary>
    public static int Arms(int knock) => knock == Knocks.Length - 1 ? 5 : 3;

    /// <summary>노크한 자리에서 본 촉수의 뿌리(화면 px). 셋째는 왕이 있는 쪽 하나만 비운다.</summary>
    public static Vector2 Arm(int knock, int arm, Vector2 toKing)
    {
        float king = MathF.Atan2(toKing.Y * FacingMath.IsoYScale, toKing.X);
        float turn = king + MathF.PI / 180f * (Arms(knock) == 5 ? 60f * (arm + 1) : (knock == 0 ? 90f : 30f) + 120f * arm);
        return new Vector2(MathF.Cos(turn), MathF.Sin(turn) / FacingMath.IsoYScale) * (Arms(knock) == 5 ? RingFar : RingNear);
    }

    /// <summary>둘러싼 촉수가 내려친 순간 <paramref name="hero"/> 가 맞는 자리에 있는가. <paramref name="burst"/> 는 한가운데의 반경이다.</summary>
    public static bool Circled(int knock, Vector2 at, Vector2 king, Vector2 hero, float burst, float radius)
    {
        if (Near(hero - at, Vector2.Zero, Vector2.Zero) < burst + radius) return true;
        for (var arm = 0; arm < Arms(knock); arm++)
            if (Near(hero - at, Vector2.Zero, Arm(knock, arm, king - at)) < (Arms(knock) == 5 ? 26f : 12f) + radius) return true;
        return false;
    }

    private const float Tall = 9.6f, Thick = 4f, Fat = 11f;      // 이보다 높이 지나가면 머리 위다(모형 단위). 지팡이와, 치는 순간 부푼 촉수의 굵기(px)
    private const float LegTall = 7f, LegThick = 9f;

    /// <summary><paramref name="before"/>~<paramref name="now"/> 사이에 지팡이나 촉수, 다리가 몸을 지나갔는가.</summary>
    public static bool Touches(ArkenMove move, int n, float before, float now, Vector2 foot, Vector2 dir, Vector2 hero, float radius)
    {
        var (on, off) = Strikes[(int)move][n];
        if (now < on || before > off) return false;
        if (move == ArkenMove.Maw) return now >= BiteAt && Bitten(hero - foot, dir, radius);
        if (move == ArkenMove.Gyre && n == Gyres) return now >= BellyAt && Near(hero - foot, Vector2.Zero, Vector2.Zero) < Belly + radius;
        if (move == ArkenMove.Pounce) return now >= LandAt && Near(hero - foot, Vector2.Zero, Vector2.Zero) < Splay + radius;
        for (var leg = 0; leg < Legs(move, n); leg++)
            for (var i = 0; i <= 6; i++)
            {
                // 끝에서 머리 높이까지의 뼈가 몸에 닿는다. 무릎은 머리 위에 있다
                var (tip, knee) = Leg(move, n, leg, Math.Clamp(MathX.Lerp(before, now, i / 6f), on, off));
                if (tip.Z > LegTall) continue;
                var up = Vector3.Lerp(tip, knee, Math.Clamp((LegTall - tip.Z) / MathF.Max(.5f, knee.Z - tip.Z), 0f, 1f));
                if (Near(hero - foot, GateKnightBody.Floor(new(tip.X, tip.Y), dir), GateKnightBody.Floor(new(up.X, up.Y), dir)) < radius + LegThick) return true;
            }
        if (Legs(move, n) > 0) return false;
        if (Drags(move, n)) return Near(hero - foot, Vector2.Zero, GateKnightBody.Floor(Way(move, before) - Way(move, now), dir)) < radius + 24f;
        if (Flesh(move, n))
        {
            Span<Vector3> joints = stackalloc Vector3[8];
            for (var i = 0; i <= 6; i++)
            {
                Flesh(move, n, Math.Clamp(MathX.Lerp(before, now, i / 6f), on, off), joints);
                for (var j = 1; j < 8; j++)
                    if (MathF.Min(joints[j - 1].Z, joints[j].Z) < 6f &&
                        Near(hero - foot, GateKnightBody.Floor(new(joints[j - 1].X, joints[j - 1].Y), dir), GateKnightBody.Floor(new(joints[j].X, joints[j].Y), dir)) < radius + (move == ArkenMove.Grasp ? j == 7 ? 20f : 8f : Fat)) return true;
            }
            return false;
        }
        for (var i = 0; i <= 6; i++)
        {
            var (tip, hand) = Staff(move, n, Math.Clamp(MathX.Lerp(before, now, i / 6f), on, off));
            if (tip.Z > Tall) continue;
            var root = GateKnightBody.Floor(new(hand.X, hand.Y), dir);
            if (Near(hero - foot, root, GateKnightBody.Floor(new(tip.X, tip.Y), dir)) < radius + Thick) return true;
        }
        return false;
    }

    // 몸을 앞으로 덮친 채 문다. 옆으로 비켜 돌았거나 다리 사이로 빠져나간 상대는 놓친다
    private static bool Bitten(Vector2 at, Vector2 dir, float radius)
    {
        at.Y *= FacingMath.IsoYScale;
        float far = at.Length(), off = MathF.Abs(MathF.IEEERemainder(MathF.Atan2(at.Y, at.X) - MathF.Atan2(dir.Y * FacingMath.IsoYScale, dir.X), MathF.Tau));
        return far < 34f + radius || far < Bite + radius && off * far < BiteWide * far + radius;
    }

    /// <summary>바닥은 세로로 눌려 있어 펴서 잰 선분까지의 거리(px).</summary>
    public static float Near(Vector2 at, Vector2 a, Vector2 b)
    {
        at.Y *= FacingMath.IsoYScale;
        a.Y *= FacingMath.IsoYScale;
        b.Y *= FacingMath.IsoYScale;
        return Vector2.Distance(at, Geo.ClosestOnSegment(at, a, b));
    }

    /// <summary>그때 상대 쪽으로 돌아서는 빠르기(라디안/초). 치기 0.3초 전부터는 굳어서, 고리가 빛난 뒤에 비켜나면 놓친다.</summary>
    public static float Aim(ArkenMove move, float t) => move switch
    {
        ArkenMove.Cuts or ArkenMove.CutsLate => t < .55f ? 3.2f : t is >= .94f and < 1.30f ? 3.2f : t >= 1.76f && t < 2.25f + (move == ArkenMove.CutsLate ? Held : 0f) ? 2f : 0f,
        ArkenMove.Cuts2 or ArkenMove.Cuts2Late => t < 1f ? 2.8f : t is >= 1.38f and < 1.56f ? 4.6f : t >= 1.98f && t < 2.46f + (move == ArkenMove.Cuts2Late ? Held2 : 0f) ? 2f : 0f,
        ArkenMove.Lash => t < .95f ? 2.4f : 0f,
        // 문은 지팡이를 꽂은 뒤로는 돌지 않는다. 행차는 고리로 가리키는 동안까지 상대를 좇는다
        ArkenMove.Doors or ArkenMove.Doors2 => t < .45f ? 3f : 0f,
        ArkenMove.Parade or ArkenMove.Parade2 => t < .45f ? 3f : t is >= .62f and < 1.1f ? 1.6f : 0f,
        ArkenMove.Seal or ArkenMove.Seal2 => t < 1.05f ? 2.2f : 0f,
        ArkenMove.Knock or ArkenMove.Knock2 => t < 2f ? 1.4f : 0f,
        // 등 뒤의 상대를 촉수로 쓸 때는 치고 난 뒤에야 돌아본다. 지진은 둘레를 다 흔들어 아예 돌지 않는다
        ArkenMove.Tail2 or ArkenMove.Tail3 => t >= 1.2f ? 2.6f : 0f,
        ArkenMove.Hook => t < .67f ? 2.6f : t is >= 1.16f and < 1.45f ? 2.2f : 0f,
        ArkenMove.Twin => t < .72f ? 2.6f : t is >= 1.22f and < 1.36f or >= 1.86f and < 2.12f ? 2.2f : 0f,
        // 숨은 상대를 따라 천천히 돈다. 바짝 붙어 옆으로 달리면 앞지른다
        ArkenMove.Shine => t < .95f ? 2.6f : 0f,
        ArkenMove.Maw => t < MawFrom ? 2.6f : t < MawTo - .1f ? 1.15f : 0f,
        ArkenMove.Gyre => t < .6f ? 1.6f : 0f,
        ArkenMove.Smash => t < .95f ? 2.2f : 0f,
        ArkenMove.Stab => t < .5f ? 2.4f : t is >= 1f and < 1.1f or >= 1.8f and < 2.4f ? 2f : 0f,
        ArkenMove.Pounce or ArkenMove.Grasp => t < .86f ? 2.6f : 0f,
        _ => 0f,
    };
}
