namespace DiabloDefenceRemastered.Core.Art;

/// <summary>
/// 3D 주인공이 주문을 쏘기 앞뒤로 보일 장. 장 사이를 섞지 않고 만들어 둔 자세(<c>tools/HeroModel/moves.py</c> 의 <c>fire</c>·<c>cold</c>·<c>bolt</c>와 등을 보일 때의 <c>_back</c>)를 차례로 끊어 보인다.
/// 판의 시계에서 읽기만 한다. 주문이 나가는 순간에는 지팡이가 이미 다 나가 있다. 시전이 짧으면 앞의 장부터 빼고, 잇따라 쏘면 일어서는 대신 두 발을 박은 채 지팡이만 당겨 낮게 되감는다.
/// </summary>
public static class HeroCast
{
    /// <summary>장의 번호(1부터). 들기, 물러 딛기, 모으기, 휘두르기, 발사, 반동, 버티기, 거두기, 내리기, 짚기. 그리고 잇따라 쏠 때 물러 딛기와 모으기 대신 보이는 당기기와 되감기.</summary>
    public const int Raise = 1, Load = 2, Gather = 3, Swing = 4, Release = 5, Kick = 6, Brace = 7, Return = 8, Lower = 9, Plant = 10, Draw = 11, Coil = 12;
    /// <summary>쏘기 앞의 자세들에 쓰는 가장 긴 시간(초). 더 긴 주문은 그 앞에 기를 모으는 동작(<c>cast</c>)을 보인다.</summary>
    public const float Windup = .25f;
    /// <summary>한 장이 적어도 보이는 시간(틱).</summary>
    private const float Beat = 2f;
    /// <summary>쏜 뒤 이만큼(틱) 안에 다시 시전하면 잇따라 쏘는 것이다.</summary>
    private const float Linked = 10f;
    /// <summary>채널 주문을 막 거두는 몸을 가리키는 이름. 멈춘 때가 판에 남지 않으므로 어느 장인지는 <see cref="HeroSteps"/>가 센다.</summary>
    public const string Closing = "channel_off";

    /// <summary>등을 보이고 쏠 때의 자세. 앞에서 보던 자세로는 지팡이가 두건에 겹친다.</summary>
    private static string? Behind(string set) => set switch { "fire" => "fire_back", "bolt" => "bolt_back", _ => null };

    /// <summary>잇따라 쏘는 둘째 발부터 발마다 달라지는 장. 메시에는 이 차례로 따로 들어 있다(<c>moves.py</c> 의 <c>again</c>).</summary>
    private static readonly int[] Again = [Swing, Release, Kick, Draw, Coil];

    /// <summary>잇따라 쏠 때 그 발의 장. 둘째 발은 짧게, 셋째 발은 왼 어깨를 열며 깊이 찌르고, 그 뒤로는 둘을 번갈아 보인다. 따로 만든 장이 없는 주문은 늘 같은 자세다.</summary>
    /// <param name="set">그 주문의 자세 묶음.</param>
    /// <param name="shot">몇째 발인가(0부터).</param>
    public static int Cell(HeroMesh mesh, HeroMesh.Motion set, int frame, int shot)
    {
        int again = shot < 1 ? -1 : Array.IndexOf(Again, frame);
        bool deep = shot % 2 == 0;
        var other = again < 0 ? null : mesh.Find(set.Name switch { "fire" => deep ? "fire_3" : "fire_2", "fire_back" => deep ? "fire_back_3" : "fire_back_2", _ => null });
        return other is null ? set.First + Math.Clamp(frame - 1, 0, set.Frames - 1) : other.First + again;
    }

    /// <param name="Aim">등을 보이고 파이어 볼트를 쏠 때 어깨를 트는 각(라디안). 오른손이 몸 중심에서 벗어나 있어 그만큼 빼야 지팡이가 탄이 나가는 쪽을 가리킨다.</param>
    public readonly record struct Shot(string Motion, int Frame, float Aim = 0f);

    private static string? Set(Element element) => element switch
    {
        Element.Fire => "fire", Element.Cold => "cold", Element.Lightning => "bolt", _ => null,
    };

    private static bool Casts(ClipKind clip) => clip is ClipKind.CastFire or ClipKind.CastLightning or ClipKind.CastMagic;

    /// <summary>
    /// 채널을 막 시작해 판의 클립과 방향이 아직 앞 동작의 것이면 줄기가 나가는 쪽, 아니면 null. 무기는 주인공이 움직인 뒤에 쏘므로 판이 한 번 더 돌아야 겨누는 클립으로 바뀐다.
    /// 그대로 그리면 가던 쪽을 본 발사 자세가 한 번 번쩍인다.
    /// </summary>
    public static Vector2? Opening(Hero hero)
    {
        if (hero.Dead || hero.ChannelSlot < 0) return null;
        bool casts = Casts(hero.Anim.Clip);
        // 걸으며 뿜는 채널은 걷는 클립 그대로가 맞다
        if (casts ? hero.Anim.Loop : hero.ChannelMoveMul > 0f) return null;
        var (sin, cos) = MathF.SinCos(hero.Weapons[hero.ChannelSlot].Pattern.Angle);
        return new(cos, sin);
    }

    /// <param name="tick">화면에 보이는 때(틱, 소수).</param>
    public static Shot? Sample(Hero hero, ClipKind clip, Vector2 facing, float tick)
    {
        if (hero.Dead || hero.ChannelSlot >= 0 || hero.CastAnimSpell is not { } spell || Set(spell.Element) is not { } set) return null;
        bool casting = Casts(clip);
        if (!casting && clip is not (ClipKind.Walk or ClipKind.Run)) return null;
        // 채널을 멈춘 뒤에도 판에는 그 주문의 시전 클립이 잠깐 남는다. 한 번 쏜 주문처럼 거두면 끝난 줄기를 다시 내지르는 것처럼 보인다
        if (hero.SpellCast <= 0f && spell.Base.TryGetValue("channel", out float channels) && channels > 0f) return new(Closing, 0);
        float age = hero.CastReleaseTick < 0 ? float.PositiveInfinity : MathF.Max(0f, tick - hero.CastReleaseTick);
        int frame = hero.SpellCast > 0f ? casting ? Before(hero.SpellCast * World.TicksPerSecond, hero.SpellCastTotal * World.TicksPerSecond, age) : 0
            : casting ? After(age, hero.SpellCastTotal <= 0f) : Leaving(age);
        if (frame == 0) return null;
        float aim = 0f;
        bool back = FacingMath.ToColumn(facing, 8) == 4;
        if (spell.Id == "firebolt" && back)
            aim = (Across - HeroMesh.Column(HeroMesh.Yaw(facing)).Turn) * frame switch { Swing or Draw => .6f, Release or Kick or Brace => 1f, Return => .5f, _ => 0f };
        return new(back && Behind(set) is { } behind ? behind : set, frame, aim);
    }

    /// <summary>시전 자세로 바라볼 쪽. 쏜 틱에 바로 걸으면 판의 방향은 이미 걷는 쪽이므로 시전하던 때의 것을 남긴다.</summary>
    /// <param name="facing">지금 보는 쪽(<see cref="Toward"/>).</param>
    /// <param name="done">지금 클립이 끝까지 재생됐는가.</param>
    /// <param name="last">마지막으로 고른 쪽과, 그때 마지막으로 쏜 틱.</param>
    public static (Vector2 Facing, int Fired) Look(Hero hero, Vector2 facing, ClipKind clip, bool done, (Vector2 Facing, int Fired) last)
    {
        bool casting = hero.SpellCast > 0f || Casts(clip) && !done;
        // 시전 시간이 없는 주문을 걸으며 쏘면 시전 클립이 나오지 않는다. 그때는 쏜 틱에 보던 쪽이다
        bool sudden = hero.CastReleaseTick >= 0 && hero.CastReleaseTick != last.Fired && hero.SpellCastTotal <= 0f;
        return (casting || sudden ? facing : last.Facing, hero.CastReleaseTick);
    }

    /// <summary>시전하는 몸이 볼 쪽. 이동 키를 누른 채 잇따라 쏘면 시전을 시작한 틱에는 판이 아직 걷는 쪽을 보고 있고, 다음 틱에야 대상 쪽으로 돈다. 그대로 그리면 쏠 때마다 몸이 한 틱씩 번쩍 돈다.</summary>
    public static Vector2 Toward(World world)
    {
        var hero = world.Hero;
        return hero.SpellCast > 0f && hero.SpellCast >= hero.SpellCastTotal && world.Enemies.TryGet(hero.TargetId, out var target) && Vector2.DistanceSquared(target.Pos, hero.Pos) > 1f
            ? Vector2.Normalize(target.Pos - hero.Pos) : hero.Facing;
    }

    /// <summary>발사 자세에서 지팡이 끝이 몸의 한가운데에서 오른쪽으로 벗어난 각(라디안).</summary>
    private const float Across = .10f;

    /// <summary>쏘기 전. 남은 시간에서 거꾸로 센다. 0이면 아직 기를 모으는 동작이다.</summary>
    private static int Before(float left, float total, float since)
    {
        float windup = MathF.Min(total, Windup * World.TicksPerSecond), gone = total - left;
        bool linked = since - gone <= Linked, slow = total > windup + 6f;
        if (left > windup + .01f) return linked && since < 10f ? After(since, false) : linked && (!slow || since < 13f) ? Draw : slow ? 0 : Raise;
        // 뒤에서부터 발사, 휘두르기, 모으기, 물러 딛기를 채우고 남은 만큼 들기를 보인다
        float end = 0f;
        for (int i = Release; i > Raise; i--)
        {
            float start = end;
            end += MathF.Max(Beat, (i >= Swing ? .17f : .25f) * windup);
            if (left > end && (i > Load || !slow)) continue;
            // 처음 보일 장이 한 틱만 번쩍일 만큼 짧으면 다음 장부터 보인다
            if (i < Release && windup - start < 1.5f) i++;
            return !linked ? i : i switch { Load => Draw, Gather => Coil, _ => i };
        }
        if (windup - end < 1.5f) return linked ? Draw : Load;
        return !linked ? Raise : since < 6f ? Kick : Draw;
    }

    /// <summary>쏜 뒤 서서 거두는 장. 시전 시간이 없는 주문은 휘두르는 장이 먼저 잠깐 보인다. 판은 쏜 틱의 끝에 시계를 올리므로 처음 그릴 때 나이는 이미 1이다.</summary>
    private static int After(float age, bool sudden) => age switch
    {
        < 2.5f when sudden => Swing,
        < 4.5f when sudden => Release,
        < 3f => Release,
        < 6f => Kick,
        < 10f => Brace,
        < 14f => Return,
        < 18f => Lower,
        _ => Plant,
    };

    /// <summary>쏘고 걸어 나가는 동안 상체에 얹을 장. 다리는 걸음을 그대로 걷는다.</summary>
    private static int Leaving(float age) => age switch { < 9f => Brace, < 13f => Return, < 17f => Lower, _ => 0 };
}
