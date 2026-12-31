using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

namespace DiabloDefenceRemastered.Core.Art;

/// <summary>이셀라의 몸. 대기부터 죽음까지의 장을 시뮬레이션 시계로 고르고, 3D 몸(<see cref="IsellaRig"/>)과 화살, 이펙트가 같은 장과 자리표를 쓴다.</summary>
/// <remarks>
/// 자리는 몸 좌표(오른쪽, 앞, 위)이고 바라보는 쪽으로 돌려 쓴다. 활은 늘 오른손, 뼈팔은 왼쪽이라 좌우 반전 없이 여덟 방향을 모두 둔다.
/// 시각 0 은 화살이 나가는 순간이다. 사라지기는 사라지는 순간, 내려찍기는 베인 자리가 한꺼번에 터지는 순간이 0 이다.
/// 1페이즈에는 줄에 매달린 듯 힘없는 동작(<see cref="Limp"/>)을, 광란부터는 절도 있는 동작을 쓴다. 힘없는 쪽은 준비하고 추스르는 데 1.4배쯤 걸리고, 놓는 순간의 반동만 똑같이 날카롭다.
/// </remarks>
public static partial class IsellaBody
{
    public const float F = 1f / 15f;

    public static readonly MordenBody.Clip Idle = new(0, 24, 0f), Walk = new(24, 16, 0f), Back = new(40, 16, 0f), Fan = new(56, 22, -10 * F),
        Volley = new(78, 35, -8 * F), Snipe = new(113, 34, -17 * F), Leap = new(147, 20, -7 * F), Rain = new(167, 22, -10 * F), Ember = new(189, 22, -11 * F),
        Raise = new(211, 24, -9 * F), Frenzy = new(235, 70, -Rouse), Die = new(305, 39, 0f), Gone = new(344, 12, -10 * F), Drop = new(356, 34, -19 * F);
    /// <summary>1페이즈의 동작.</summary>
    public static readonly Moves Limp = new(new(390, 48, 0f), new(438, 16, 0f), new(454, 16, 0f), new(470, 31, -14 * F), new(501, 48, -12 * F), new(549, 44, -22 * F), new(593, 22, -9 * F),
        new(615, 31, -14 * F), new(646, 30, -15 * F), new(676, 33, -13 * F), new(709, 16, -14 * F), new(725, 34, -19 * F));
    /// <summary>광란부터의 동작.</summary>
    public static readonly Moves Firm = new(Idle, Walk, Back, Fan, Volley, Snipe, Leap, Rain, Ember, Raise, Gone, Drop);
    public const int Frames = 759;

    /// <summary>한 페이즈가 쓰는 동작 한 벌.</summary>
    public sealed record Moves(MordenBody.Clip Idle, MordenBody.Clip Walk, MordenBody.Clip Back, MordenBody.Clip Fan, MordenBody.Clip Volley, MordenBody.Clip Snipe, MordenBody.Clip Leap,
        MordenBody.Clip Rain, MordenBody.Clip Ember, MordenBody.Clip Raise, MordenBody.Clip Gone, MordenBody.Clip Drop);

    public static Moves Of(Enemy e) => e.PhaseIdx == 0 ? Limp : Firm;

    /// <summary>2페이즈로 넘어가는 시간(광란의 예고). 무너져 무릎을 꿇었다가 활에 걸린 첫 불줄기에 팔부터 끌려 일어나고, 고개를 들어 한마디 하는 동안 불이 옮겨붙어 터진다.</summary>
    public const float Rouse = 54 * F;
    /// <summary>전환이 시작된 뒤 무릎이 바닥에 닿는 때와, 고개를 들기 시작하는 때, 눈에 불이 켜지는 때.</summary>
    public const float Kneel = 4 * F, Lifting = 1.60f, Kindle = 1.88f;
    /// <summary>몸이 줄에 채이듯 들리는 때. 앞의 둘은 활에 걸린 첫 불줄기가 팔을 끌어 올리는 때이고, 뒤의 둘은 불이 활에 마저 옮겨붙는 때다. 그 사이, 등이 다 펴져 멎고 세 장 뒤에 고개만 든다. 등과 함께 올라오면 뒤에서는 활에 가려 고개를 드는 줄 모른다.</summary>
    public static ReadOnlySpan<float> Tugs => [9f * F, 15f * F, 33f * F, 39f * F];
    /// <summary>첫 불줄기가 활을 놓는 때.</summary>
    public const float LetGo = 17.4f * F;

    /// <summary>뒤로 뛰어 화살을 놓기까지와, 발이 땅에 닿기까지.</summary>
    public const float LeapShot = 4 * F, LeapLand = 7.6f * F;
    /// <summary>연사 한 발의 간격(장). 그림의 시위 박자다.</summary>
    private const int Beat = 3, LimpBeat = 4;
    /// <summary>연사 한 발의 간격(초).</summary>
    public static float VolleyBeat(Enemy e) => (e.PhaseIdx == 0 ? LimpBeat : Beat) * F;
    private const int VolleyShots = 5;

    /// <summary>내려오기 시작해 베인 자리가 터지기까지, 발이 땅에 닿기까지, 다 일어서기까지.</summary>
    public const float Lead = 19 * F, Land = 3.2f * F, Rise = 14 * F;
    /// <summary>칼이 앞을 지나는 순간(터지는 순간이 0).</summary>
    public static ReadOnlySpan<float> CutTimes => [-17.1f * F, -13.1f * F, -11.1f * F, -9.1f * F, -7.1f * F, -5.1f * F];

    public static int Frame(Enemy e, PatternAbility? pattern, int tick)
    {
        ref readonly var a = ref e.Action;
        var moves = Of(e);
        if (!a.Active || pattern is null)
        {
            var walking = e.Anim.Clip == ClipKind.Walk;
            var set = e.CurrentSprites;
            if ((walking ? set.Clips.Walk : set.Clips.Idle) is not { } clip) return moves.Idle.Start;
            float phase = e.Anim.Time / MathF.Max(.01f, clip.Sprite.Def.Frames * (clip.FrameTime ?? set.FrameTime));
            // 시계는 힘없는 대기의 길이로 돈다. 절도 있는 대기는 그 절반이라 두 번 되풀이한다.
            if (!walking) return moves.Idle.Loop(phase * Limp.Idle.Count / moves.Idle.Count);
            // 겨눈 쪽과 반대로 걸으면 활을 든 채 뒷걸음질한다.
            return (Vector2.Dot(e.Vel, e.Facing) < 0f ? moves.Back : moves.Walk).Loop(phase);
        }
        float warning = pattern.Def.Telegraph?.Time ?? 0f;
        float spent = Faltered(a, warning), windup = spent < 0f ? MathF.Min(a.T - warning, -.002f) : Undone(spent);
        if (a.Stage == RetreatShot.EscapeStage) return moves.Leap.At(a.T - LeapShot);
        switch (pattern.Actions)
        {
            case [RetreatShot]:
                return moves.Leap.At((a.Stage == 0 || spent >= 0f ? windup : a.T) - LeapShot);
            case [CinderDrop]:
                return a.Stage == 0 || spent >= 0f ? moves.Gone.At(windup) : a.Sub switch
                {
                    CinderDrop.Rising or CinderDrop.Hidden => moves.Gone.At(MathF.Max(0f, a.T)),
                    CinderDrop.Crouching => moves.Gone.At(MathF.Min(a.T - CinderDrop.Crouch, -.002f)),
                    _ => moves.Drop.At(a.T - Lead)
                };
            case [.., CinderSnipe relocate] when a.Stage == 1:
                return moves.Snipe.At(a.Sub switch
                {
                    CinderSnipe.Drawing => MathF.Min(a.T - relocate.Params.Draw, -.002f),
                    CinderSnipe.Loosed => a.T,
                    _ => CinderSnipe.Recoil
                });
            case [Barrage { Params.KeepDistance: true }] when a.Stage < 2 && a.Point != Vector2.Zero:
                return moves.Back.Loop(tick * World.Dt / (12 * F));
        }
        // 쏠 순간에 가려 그만두면 시위를 되돌려 놓고 활을 늘어뜨린다.
        float t = a.Stage == 0 || spent is >= 0f and < Slack ? windup : spent >= 0f ? spent + Last(pattern, e) : (tick - a.BeginTick) * World.Dt;
        return pattern.Def.Id switch
        {
            "fire_fan" => moves.Fan.At(t),
            "volley" or "blazing_volley" => moves.Volley.At(Paced(pattern, VolleyBeat(e), t)),
            "piercing_shot" => moves.Snipe.At(t),
            "fire_rain" => moves.Rain.At(t),
            "fire_trap" => moves.Ember.At(t),
            "frenzy" => Frenzy.At(t),
            _ => moves.Raise.At(t)
        };
    }

    private const float Slack = 3 * F, Unbend = 1.4f;

    /// <summary>쏠 순간에 가려 그만둔 뒤 흐른 시간(초). 그만둔 것이 아니면 음수.</summary>
    public static float Faltered(in ActionState a, float warning) => a is { Active: true, Stage: 2, ActionIndex: < 0 } ? MathF.Max(0f, a.T - warning) : -1f;

    // 그만둔 뒤에는 준비를 조금 빠르게 되짚는다.
    private static float Undone(float spent) => -.002f - spent * Unbend;

    // 활을 내리는 그림이 시작되는 때. 연사는 마지막 발 뒤에 내린다.
    private static float Last(PatternAbility pattern, Enemy e) => pattern.Def.Id is "volley" or "blazing_volley" && pattern.Actions[0] is Barrage rapid ? (rapid.Params.Waves - 1) * VolleyBeat(e) : 0f;

    // 다섯 발보다 많이 쏘면 가운데의 당김을 되풀이하고, 마지막 발부터는 활을 내리는 그림으로 이어진다.
    private static float Paced(PatternAbility pattern, float beat, float t)
    {
        if (t <= 0f || pattern.Actions[0] is not Barrage { Params: { Waves: > VolleyShots } rapid }) return t;
        const int middle = 2;
        float extra = (rapid.Waves - VolleyShots) * beat, loop = middle * beat;
        if (t < loop) return t;
        return t < loop + extra ? loop + MathF.Max(0f, (t - loop + 1e-4f) % beat - 1e-4f) : t - extra;
    }

    // 연사 한 발의 장(놓은 순간, 돌아옴, 다시 당기며 숙임)과 마지막 발 뒤의 네 장. 1페이즈는 한 장을 더 처져 있는다.
    private static readonly float[] Shot = [1f, .3f, -.3f], LimpShot = [1f, .35f, -.35f, -.25f], Final = [1.8f, 1.2f, .55f, .2f];
    // 시위를 당기는 쪽 어깨가 뒤로 빠지는 만큼. 마지막 발 뒤에는 앞으로 돌아 나오며 활을 내리는 그림에 실린다.
    private static readonly float[] Drawn = [1f, .55f, .8f], LimpDrawn = [1f, .5f, .45f, .8f], Turned = [1.25f, .7f, -.1f, -.75f, -1f, -.85f, -.6f, -.35f, -.15f];

    /// <summary>연사하는 몸이 그림에서 벗어난 정도.</summary>
    /// <param name="Kick">허리 위가 통째로 뒤로 튕긴 정도.</param>
    /// <param name="Pull">당기는 쪽 어깨만 뒤로 빠진 만큼(px, 음수면 앞으로 돌아 나온다).</param>
    public readonly record struct Sway(float Kick, float Pull)
    {
        public bool Still => Kick == 0f && Pull == 0f;
    }

    /// <summary>연사의 반동. 시위를 놓을 때마다 허리 위가 뒤로 튕기고, 발이 이어질수록 조금씩 밀리다 마지막 발에 크게 젖혀진다. 그림과 같은 장 박자로만 바뀐다.</summary>
    public static Sway Kick(Enemy e, PatternAbility? pattern, int tick)
    {
        ref readonly var a = ref e.Action;
        if (!a.Active || a.Stage == 0 || a.ActionIndex < 0 || pattern is not { Def.Id: "volley" or "blazing_volley", Actions: [Barrage rapid, ..] }) return default;
        int frame = (int)MathF.Floor((tick - a.BeginTick) * World.Dt / F + 1e-3f), last = rapid.Params.Waves - 1;
        var (beat, shot, drawn) = e.PhaseIdx == 0 ? (LimpBeat, LimpShot, LimpDrawn) : (Beat, Shot, Drawn);
        if (frame < 0) return default;
        const float first = 4.2f, most = 9.5f;
        if (frame >= last * beat)
        {
            int after = frame - last * beat;
            return new(after < Final.Length ? Final[after] : 0f, after < Turned.Length ? most * Turned[after] : 0f);
        }
        float worn = (float)(frame / beat) / last;
        return new(shot[frame % beat] + .5f * worn, MathX.Lerp(first, most, worn) * drawn[frame % beat]);
    }

    /// <summary>몸의 한 점이 반동으로 밀린 만큼(몸 좌표). 허리 아래는 그대로 서 있고, 어깨가 빠질 때 활을 쥔 쪽은 움직이지 않는다.</summary>
    public static Vector3 Recoil(Vector3 at, Sway sway)
    {
        float u = Math.Clamp((at.Z - 22f) / 58f, 0f, 1f);
        u *= u * (3f - 2f * u);
        return new Vector3(0f, -5.8f, -1.2f) * (sway.Kick * u) - new Vector3(0f, sway.Pull * u * Math.Clamp((-at.X - 5f) / 9f, 0f, 1.3f), 0f);
    }

    // ── 높이와 사라짐 ─────────────────────────────────────────

    private const float Jump = 30f, Vault = 120f, Sky = 170f, TakeOff = 2.6f * F;

    /// <summary>떨어지는 몸의 높이(그림 배율을 곱하기 전). <paramref name="t"/> 는 터지는 순간이 0 인 시각.</summary>
    public static float DropHeight(float t)
    {
        float u = Math.Clamp((t + Lead) / Land, 0f, 1f);
        return Sky * (1f - u * (.55f + .45f * u));
    }

    /// <summary>솟구치는 몸의 높이. <paramref name="t"/> 는 사라지는 순간이 0 인 시각.</summary>
    public static float GoneHeight(float t) => Vault * MathF.Pow(Math.Clamp((t + TakeOff) / (TakeOff + F), 0f, 1f), 1.7f);

    /// <summary>뛰어오른 몸이 바닥에서 떠 있는 높이(화면 px). 그림자와 깊이 순서, 판정은 바닥에 남는다.</summary>
    public static float Height(Enemy e, float warning)
    {
        ref readonly var a = ref e.Action;
        if (!a.Active) return 0f;
        if (a.Stage == RetreatShot.EscapeStage) return e.Def.Scale * LeapHeight(a.T);
        if (e.Kit.Part(e.PhaseIdx, a.PartIndex) is not PatternAbility pattern) return 0f;
        return e.Def.Scale * (pattern.Actions switch
        {
            [RetreatShot] when a.Stage == 1 => LeapHeight(a.T),
            [CinderDrop] when Faltered(a, warning) is >= 0f and var spent => GoneHeight(Undone(spent)),
            [CinderDrop] when a.Stage == 0 => GoneHeight(a.T - warning),
            [CinderDrop] when a.Stage == 1 => a.Sub switch
            {
                CinderDrop.Crouching => GoneHeight(a.T - CinderDrop.Crouch),
                CinderDrop.Dropping => DropHeight(a.T - Lead),
                _ => GoneHeight(MathF.Max(0f, a.T))
            },
            _ => 0f
        });
    }

    private static float LeapHeight(float t) => Jump * MathF.Sin(MathF.PI * Math.Clamp(t / LeapLand, 0f, 1f));

    /// <summary>몸이 불티로 흩어지거나 다시 뭉치는 동안의 진하기.</summary>
    public static float Solid(Enemy e, float warning)
    {
        ref readonly var a = ref e.Action;
        if (!a.Active || e.Kit.Part(e.PhaseIdx, a.PartIndex) is not PatternAbility pattern) return 1f;
        float t;
        switch (pattern.Actions)
        {
            case [CinderDrop]:
                t = Faltered(a, warning) is >= 0f and var spent ? Undone(spent) : a.Stage == 0 ? a.T - warning : a.Stage != 1 ? -1f : a.Sub switch
                {
                    CinderDrop.Rising => a.T, CinderDrop.Hidden => F, CinderDrop.Crouching => a.T - CinderDrop.Crouch, _ => -1f
                };
                break;
            case [.., CinderSnipe relocate] when a.Stage == 1:
                if (a.Sub == CinderSnipe.Drawing) return Math.Clamp(a.T / (1.6f * F), 0f, 1f);
                t = a.Sub switch { CinderSnipe.Rising => a.T, CinderSnipe.Hidden => F, _ => relocate.More(a) ? a.T - CinderSnipe.Recoil : -1f };
                break;
            default:
                return 1f;
        }
        return 1f - Math.Clamp((t + .7f * F) / (1.7f * F), 0f, 1f);
    }

    // ── 자리 ─────────────────────────────────────────────────

    private const float Lift = .8660254f, Zoom = .97f;
    private const int PerFrame = 9;
    public enum Spot { Grip, Nock, Tip, Hand, Blade, Top, High, Low, Face }

    private static Vector3 At(int frame, Spot spot)
    {
        int i = (Math.Clamp(frame, 0, Frames - 1) * PerFrame + (int)spot) * 3;
        return new Vector3(Spots[i], Spots[i + 1], Spots[i + 2]) * .1f;
    }

    /// <summary>몸 좌표를 발에서 잰 화면 자리로. <paramref name="floor"/> 는 그 바로 아래 바닥이다. 그림의 여덟 방향에 맞춘다.</summary>
    public static Vector2 Project(Vector3 p, Vector2 facing, float scale, out Vector2 floor)
    {
        var d = FacingMath.FromColumn(FacingMath.ToColumn(facing, 8), 8);
        var front = Vector2.Normalize(new Vector2(d.X, d.Y * 2f));
        var at = new Vector2(-front.Y, front.X) * p.X + front * p.Y;
        floor = new Vector2(at.X, at.Y * .5f) * (scale * Zoom);
        return floor - new Vector2(0f, p.Z * Lift * scale * Zoom);
    }

    /// <summary>발에서 잰 화면 자리. 뛰어오른 높이는 넣지 않는다.</summary>
    /// <param name="kick">연사의 반동(<see cref="Kick"/>).</param>
    public static Vector2 Offset(Enemy e, int frame, Spot spot, Sway kick = default) => Offset(e, frame, spot, out _, kick);

    /// <summary>같은 자리와, 그것이 몸보다 얼마나 앞에 있는지(px, 음수면 몸에 가린다).</summary>
    public static Vector2 Offset(Enemy e, int frame, Spot spot, out float ahead, Sway kick = default)
    {
        var p = At(frame, spot);
        var at = Project(p + Recoil(p, kick), e.Facing, e.Def.Scale, out var floor);
        ahead = floor.Y;
        return at;
    }

    // ── 단검이 지나온 길 ──────────────────────────────────────

    /// <summary>이 장이 든 내려찍기의 첫 장.</summary>
    public static int Struck(int frame) => frame >= Limp.Idle.Start ? Limp.Drop.Start : Drop.Start;

    // 몸을 축으로 본 단검 끝: 앞이 0 인 각도, 축에서 떨어진 거리, 높이.
    private static Vector3 Turn(int frame)
    {
        var p = At(Math.Max(Struck(frame), frame), Spot.Blade);
        return new Vector3(MathF.Atan2(p.X, p.Y), MathF.Sqrt(p.X * p.X + p.Y * p.Y), p.Z);
    }

    private static float Swept(int frame) => MathF.IEEERemainder(Turn(frame).X - Turn(frame - 1).X, MathF.Tau);

    /// <summary>단검이 지금 도는 방향 그대로 되짚어 갈 수 있는 장 수. 칼이 되돌아선 자리에서 멈춘다.</summary>
    public static int SwingReach(int frame, int limit)
    {
        int back = 0;
        while (back < limit && frame - back > Struck(frame) && Swept(frame - back) * Swept(frame) > 0f) back++;
        return back;
    }

    /// <summary>단검 끝이 <paramref name="back"/> 장 전에 있던 자리(발에서 잰 화면). 그림은 1초에 15장이라 장 사이는 몸을 축으로 도는 호로 잇는다.</summary>
    public static Vector2 Swing(Enemy e, int frame, float back)
    {
        int whole = (int)MathF.Floor(back);
        float u = back - whole;
        var near = Turn(frame - whole);
        var far = Turn(frame - whole - 1);
        // 거리와 높이는 앞뒤 장까지 보고 부드럽게 바뀐다(캣멀·롬).
        var enter = (far - Turn(Math.Min(frame, frame - whole + 1))) * .5f;
        var leave = (Turn(frame - whole - 2) - near) * .5f;
        var way = near + u * enter + u * u * (3f * (far - near) - 2f * enter - leave) + u * u * u * (2f * (near - far) + enter + leave);
        float angle = near.X - Swept(frame - whole) * u;
        return Project(new Vector3(MathF.Sin(angle) * way.Y, MathF.Cos(angle) * way.Y, way.Z), e.Facing, e.Def.Scale, out _);
    }

    // ── 베인 자리 ─────────────────────────────────────────────

    public const int Cuts = 6;
    // 실제 칼끝이 지나간 길의 처음, 가운데, 끝(모형에서 읽음)과 키운 배율, 앞으로 민 거리.
    private static readonly (Vector3 From, Vector3 Mid, Vector3 To, float Grow, float Ahead)[] Paths =
    [
        (new(-27, -10, 103), new(-5, 53, 53), new(28, 12, 20), 1.75f, 4f),
        (new(31, 9, 25), new(-7, 53, 56), new(-46, -8, 68), 1.45f, 12f),
        (new(-44, -12, 64), new(-5, 53, 46), new(32, 6, 51), 1.80f, 2f),
        (new(30, 1, 45), new(-7, 52, 66), new(-29, -17, 104), 1.50f, 14f),
        (new(-28, -20, 104), new(-5, 53, 53), new(29, 9, 22), 1.70f, 18f),
        (new(29, 5, 22), new(-7, 53, 57), new(-42, 2, 98), 2.05f, 6f)
    ];
    private static readonly Vector3 Pivot = new(0f, 6f, 50f);

    /// <summary><paramref name="cut"/> 번째 칼질이 남긴 자국의 <paramref name="s"/>(0~1) 자리. 실제 칼보다 크게 뻗는다.</summary>
    public static Vector3 CutPoint(int cut, float s)
    {
        var (from, mid, to, grow, ahead) = Paths[cut];
        var bend = 2f * mid - (from + to) * .5f;
        var p = (1f - s) * (1f - s) * from + 2f * s * (1f - s) * bend + s * s * to;
        p = Pivot + (p - Pivot) * grow + new Vector3(0f, ahead, 0f);
        return p with { Z = MathF.Max(3f, p.Z + (cut == 0 ? 24f : 0f)) };
    }

    /// <summary>자국의 배가 부푸는 안쪽.</summary>
    public static Vector3 CutHeart(int cut) => Pivot + new Vector3(0f, Paths[cut].Ahead, cut == 0 ? 24f : 0f);
}
