using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Projectiles;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 입자 하나: 태어난 스테이지 시간(초)부터 자리 = <see cref="P0"/> + <see cref="V"/>·t + ½·<see cref="A"/>·t² (월드 px).
/// <see cref="Alpha"/> = 최대 알파, <see cref="Core"/> = 흰 심을 같이 그림(빛나는 것 — 불씨·얼음·빛점), 없으면 빛 색 번짐만(독 방울·먼지·바람).
/// <see cref="Arc"/> 면 전기 줄기 — <see cref="P0"/> 에서 <see cref="P0"/> + <see cref="V"/> 까지 지그재그(<see cref="Seed"/> 로 모양), 움직이지 않는다.
/// </summary>
public readonly record struct Particle(Vector2 P0, Vector2 V, Vector2 A, float Born, float Life, float Size, Rgb Color,
                                       float Alpha = 1f, bool Core = true, bool Arc = false, uint Seed = 0);

/// <summary>
/// 주문 입자(2026-11-17 사용자 요청 "투사체·포탈을 광원·파티클 효과로") — 그리기 전용, 시뮬레이션·월드 난수와 무관.
/// 종류는 정의의 <c>light.fx</c>(<see cref="LightFx"/>):
/// <list type="bullet">
/// <item>투사체 꼬리(<see cref="Trails"/>, 시뮬레이션 틱 단위 — 프레임률·캡처와 무관): 불씨(떠오름)·얼음 가루(떨어짐)·비전 빛점(둘레를 돎)·독 방울(떨어짐)·먼지·바람 줄.
/// 번개는 꼬리 없음(사용자 관찰 "흰 꼬리는 폭죽 같다") — 둘레 지지직은 <c>WorldRenderer</c> 가 틱마다 그린다.</item>
/// <item>장판(<c>Hazards</c>)의 불은 불씨가 계속 떠오른다.</item>
/// <item>이펙트가 생길 때(<see cref="Burst"/>): 불티·전기 줄기·얼음 조각·빛점 고리·독 튀김·먼지.</item>
/// <item>포탈 둘레 빛점은 저장 없이 시간으로 바로 그린다(<c>WorldRenderer.PortalMotes</c>).</item>
/// </list>
/// 자리는 나이로 바로 계산해(적분 없음) 보간 프레임에서도 매끄럽다. 풀은 고리(가득 차면 가장 오래된 것부터 덮음).
/// </summary>
public sealed class Particles
{
    public const int Capacity = 4096;

    private readonly Particle[] _items = new Particle[Capacity];
    private int _next, _count;
    private int _lastTrailTick = -1;
    private bool _swerving;
    private uint _rng = 0x9E3779B9u;

    private static readonly Vector2 Up = new(0f, -70f);

    public int Count => _count;

    public void Clear()
    {
        _next = 0;
        _count = 0;
        _lastTrailTick = -1;
        _swerving = false;
    }

    /// <summary>3D 파이어볼이 준비되면 기존 둥근 빛점 꼬리·폭발을 중복 생성하지 않는다.</summary>
    public bool FireballMeshes { get; set; }
    /// <summary>이셀라의 폭발을 <see cref="CinderArt"/> 가 그리면 여기서는 불티를 뿌리지 않는다.</summary>
    public bool CinderMeshes { get; set; }
    /// <summary>얼음 탄·맞음을 3D 결정으로 그리는 방인지. 결정의 바늘과 조각이 있으니 둥근 빛점은 뿌리지 않는다.</summary>
    public bool IceMeshes { get; set; }

    /// <summary>
    /// 이번 프레임까지 지난 틱마다 투사체 꼬리·장판 불씨를 낸다(투사체 자리는 지금 자리에서 속도로 거꾸로 짚음). 처음 부르면 지금 틱부터.
    /// </summary>
    public void Trails(World world, int stageTick)
    {
        if (_lastTrailTick < 0 || stageTick < _lastTrailTick || stageTick - _lastTrailTick > World.TicksPerSecond) _lastTrailTick = stageTick - 1;
        for (var t = _lastTrailTick + 1; t <= stageTick; t++)
        {
            var back = (stageTick - t) * World.Dt;
            var born = t * World.Dt;
            foreach (var p in world.Projectiles.Items)
            {
                if (p.Removed) continue;
                if (p.Def.Wave is { } wave)
                {
                    WaveSparks(p, wave, back, born);
                    continue;
                }
                if (p.Def.Light is not { Fx: not LightFx.None } light) continue;
                // 메테오의 불티는 공중 꼬리에 포함된다. 표식 자리에 큰 빛점을 내면 착탄 전 바닥에 흰 불덩이가 생긴다.
                if (MeteorArt.IsTarget(p)) continue;
                if (FireballMeshes && FireballArt.IsTarget(p)) continue;
                if (IceMeshes && IceCrystalArt.IsTarget(p)) continue;
                // 하이드라 화염탄은 자체 불꼬리를 쓴다. 바닥에 큰 빛점을 중복해서 남기지 않는다.
                if (p.Def.Id == HydraPose.BoltId) continue;
                if (RotAcidMotion.Draws(p.Def)) continue;   // 독액 꼬리의 물방울은 공중 궤적에서 떨어진다.
                if (ProjectileTrace.Tracks(p)) continue;   // 연속 번개 경로는 LightningBoltArt가 그린다.
                if (NovaArt.IsTarget(p)) continue;
                var r = p.Def.Radius * (p.Scale > 0f ? p.Scale : 1f);
                var at = p.Pos - p.Vel * back;
                if (p.BoltDelay > 0f)
                {
                    if (p.Age - back < p.BoltDelay) continue;
                    at.Y -= IceCrystalArt.BoltHeight(p, p.Age - back);
                }
                if (p.Def.Id == EnemyMagic.ShardId) at.Y -= EnemyMagic.ShardHeight(p.Age - back);
                Trail(light.Fx, t, born, at, p.Vel, r, light.Color);
            }
            foreach (var bar in world.BossBars)
                if (world.Enemies.Get(bar.Id) is { IsAlive: true } boss) RushSparks(world, boss, back, born);
            if (t % 4 != 0) continue;
            foreach (var hz in world.Hazards.Items)
            {
                if (hz.Removed || hz.Effect?.Light is not { Fx: LightFx.Embers } light) continue;
                // 불정령의 밑동과 메테오의 발광 균열이 흰 불씨에 가리지 않게 한다.
                if (hz.Effect.Id is HydraPose.EffectId or MeteorArt.FissureId) continue;
                if (hz.Effect.Id == "fx_fire_wall")
                {
                    if (t % 8 == 0)
                        Add(new Particle(hz.Pos + Jitter(hz.Radius * 0.65f), Jitter(6f) + new Vector2(0f, -22f), Up, born,
                            0.35f + 0.20f * Unit(), 0.7f + 0.7f * Unit(), light.Color, Alpha: 0.55f, Core: false));
                    continue;
                }
                var a = Unit() * MathF.Tau;
                var at = hz.Pos + new Vector2(MathF.Cos(a), MathF.Sin(a) * 0.6f) * hz.Radius * Unit();
                Add(new Particle(at, Jitter(10f), Up * 1.4f, born, 0.5f + 0.3f * Unit(), 2f + 1.5f * Unit(), light.Color));
            }
        }
        if (CastAura(world) is { } aura)
        {
            for (var t = _lastTrailTick + 1; t <= stageTick; t++) CastTick(aura.Element, t, t * World.Dt, aura.Foot, aura.Strength);
        }
        _lastTrailTick = stageTick;
    }

    // 돌진하는 왕에게서 핏빛 불티가 쓸려 나간다. 몸에서 떨어진 불티는 지나온 길에 남아 꺾인 자리를 보이고,
    // 지팡이 앞으로 튀는 불티는 꺾을 쪽을 먼저 가리킨다. 직진만 남으면 앞의 불티가 끊기고 발밑에서 양옆으로 한 번 튄다.
    private void RushSparks(World world, Enemy king, float back, float born)
    {
        if (king.Action is not { Stage: 1, Sub: 1 } || !RoyalRush.TryHeading(world, king, BossWarningArt.Current(king), out var heading, out bool turning))
        {
            _swerving = false;
            return;
        }
        var color = new Rgb(255, 62, 44);
        var foot = king.Pos - king.Vel * back;
        float tall = king.BodyTop, speed = king.Vel.Length();
        for (var i = 0; i < 4; i++)
        {
            var at = foot + Jitter(king.Radius * .9f) - new Vector2(0f, tall * (.12f + .85f * Unit()));
            Add(new Particle(at, -king.Action.Dir * (20f + 90f * Unit()) + Jitter(14f), new Vector2(0f, -26f), born, .26f + .34f * Unit(), .7f + .9f * Unit(), color, .9f));
        }
        if (turning)
        {
            var hand = foot + heading * king.Radius - new Vector2(0f, tall * .72f);
            for (var i = 0; i < 2; i++)
                Add(new Particle(hand + Jitter(9f), heading * (speed * (1.15f + .55f * Unit())) + Jitter(22f), -heading * 420f, born, .16f + .16f * Unit(), .9f + .7f * Unit(), color));
        }
        else if (_swerving)
        {
            var side = new Vector2(-king.Action.Dir.Y, king.Action.Dir.X);
            for (var i = 0; i < 22; i++)
            {
                var away = side * ((i % 2 == 0 ? 1f : -1f) * (70f + 150f * Unit())) + king.Action.Dir * (speed * .35f * Unit());
                away.Y = away.Y * .5f - 30f - 60f * Unit();
                Add(new Particle(foot + Jitter(8f), away, new Vector2(-away.X * 1.4f, 380f), born, .2f + .24f * Unit(), .8f + .9f * Unit(), color));
            }
        }
        _swerving = turning;
    }

    // 검기의 앞날에서 떨어져 나와 뒤처지는 불씨, 균열의 머리와 파장의 물마루에서 튀는 불티
    private void WaveSparks(Projectile p, WaveDef wave, float back, float born)
    {
        if (p.WaveLanes is not { } lanes || p.Age <= back) return;
        var center = p.Pos - p.Vel * back;
        float traveled = Vector2.Distance(center, p.WaveFrom), ratio = traveled / (p.Def.Range ?? 1f);
        var color = p.Def.Light?.Color ?? new Rgb(255, 70, 48);
        for (var i = 0; wave.Ring && i < 5; i++)
        {
            var way = Dir(Unit() * MathF.Tau);
            if (traveled < 40f || traveled > ShockRing.Reach(lanes, way)) continue;
            var up = Dir(Unit() * MathF.Tau) * (15f + 45f * Unit());
            up.Y -= 60f + 110f * Unit();
            Add(new Particle(p.WaveFrom + new Vector2(way.X, way.Y * .5f) * traveled + Jitter(5f), up, new Vector2(-up.X, 560f), born,
                0.16f + 0.24f * Unit(), 0.6f + 0.8f * Unit(), color, 0.9f));
        }
        if (wave.Ring) return;
        for (var i = 0; i < (wave.Ground ? 3 : 2); i++)
        {
            float v = 1.9f * Unit() - 0.95f;
            if (traveled > BladeWave.Reach(lanes, v)) continue;
            if (wave.Ground)
            {
                var up = Dir(Unit() * MathF.Tau) * (20f + 80f * Unit());
                up.Y -= 70f + 130f * Unit();
                Add(new Particle(center + Jitter(7f), up, new Vector2(-up.X, 560f), born, 0.18f + 0.26f * Unit(), 0.7f + 0.8f * Unit(), color, 0.9f));
                continue;
            }
            var at = center + BladeWave.Offset(wave, BladeWave.Front(p.Vel), ratio, v) - new Vector2(0f, 34f);
            Add(new Particle(at, p.Vel * (0.10f + 0.35f * Unit()) + Jitter(26f), new Vector2(0f, 90f), born, 0.22f + 0.36f * Unit(), 0.6f + 0.8f * Unit(), color, 0.85f));
        }
    }

    // ── 주인공 시전 오라(2026-11-23 사용자 요청 "스프라이트에 들어 있던 시전 효과를 빼고 광원으로", 이어서 "원작 느낌으로 — 원작 픽셀 없이 엔진 효과") ──
    // 시전 그림(cast_fire·cast_lightning·cast_magic)은 리마스터 팩에서 효과를 걷어낸 같은 몸 동작이고, 원소는 엔진이 그린다:
    // 불 = 발밑 입체 불길(FireCastArt), 번개 = 발밑 상승 전류(LightningCastArt), 빙결 = 입체 결정·서리·냉기 안개(WorldRenderer.CastFrost, FrostMist),
    // 마법·독 = 몸을 감아 도는 띠(WorldRenderer.CastSwirl) + 빛점. 종류는 주문 원소로 정한다(빙결 주문도 번개 시전 동작을 씀).

    /// <summary>입자 크기가 이 이상인 전기 줄기는 벼락 모양으로 그린다(<c>WorldRenderer.Bolt</c>).</summary>
    public const float BoltSize = 2f;

    private static readonly Rgb SwirlPale = new(175, 195, 255), FrostShard = new(105, 190, 255);

    /// <summary>원소 색(빛·입자 같이).</summary>
    public static Rgb CastColor(Element element) => element switch
    {
        Element.Fire => new Rgb(255, 140, 50),
        Element.Lightning => new Rgb(150, 190, 255),
        Element.Cold => new Rgb(150, 225, 255),
        Element.Poison => new Rgb(120, 230, 90),
        Element.Wind => new Rgb(200, 220, 205),   // 2026-12-04 바람 — 잿빛 초록
        _ => new Rgb(190, 170, 255),
    };

    /// <summary>
    /// 주인공이 시전 그림을 재생 중이면 (원소, 발 자리, 세기 0..1 — 가운데에서 가장 셈). 원소 = 모으고 있는 키 주문, 없으면 그 그림을 튼 주문(<c>Hero.CastAnimSpell</c>), 없으면 그 시전 동작을 쓰는 무기
    /// (같은 동작을 쓰는 무기가 여럿이면 처음 것), 그것도 없으면 동작 이름(불·번개·마법).
    /// </summary>
    public static (Element Element, Vector2 Foot, float Strength)? CastAura(World world)
    {
        var hero = world.Hero;
        if (hero.Dead || hero.Anim.Done || hero.Anim.Clip is not (ClipKind.CastFire or ClipKind.CastLightning or ClipKind.CastMagic)) return null;
        var element = CastElement(hero);
        // 얼음 가루는 결정과 같은 시계를 쓰고, 발사 뒤 남은 몸 동작에서는 새로 내지 않는다.
        if (element == Element.Cold)
        {
            if (hero.SpellCast <= 0f || hero.SpellCastTotal <= 0f) return null;
            return (element, hero.Pos, MathF.Sin(MathF.PI * hero.SpellCast / hero.SpellCastTotal));
        }
        if (world.HeroClass?.Sprites.Def is not { } set || set.Clips.Get(hero.Anim.Clip) is not { } clip) return null;
        var length = clip.Sprite.Def.Frames * (clip.FrameTime ?? set.FrameTime);
        if (length <= 0f) return null;
        var p = Math.Clamp(hero.Anim.Time / length, 0f, 1f);
        return (element, hero.Pos, MathF.Sin(p * MathF.PI));
    }

    /// <summary>지금 시전의 원소(<see cref="CastAura"/>).</summary>
    public static Element CastElement(Hero hero)
    {
        if (hero.SpellCastSlot is >= 0 and < WeaponSlots.SlotCount && hero.Weapons[hero.SpellCastSlot].Def is { } key) return key.Element;
        // 시전 뒤 이어지는 그림·시전 시간 0 주문(2026-11-29): 그 그림을 튼 주문 — 같은 동작의 첫 무기로 정하면 앞 칸의 다른 원소(번개 동작을 같이 쓰는 빙결)가 나왔다
        if (hero.CastAnimSpell is { } fired && fired.CastClip == hero.Anim.Clip) return fired.Element;
        for (var i = 0; i < WeaponSlots.SlotCount; i++)
            if (hero.Weapons[i].Def is { } w && w.CastClip == hero.Anim.Clip) return w.Element;
        return hero.Anim.Clip switch { ClipKind.CastFire => Element.Fire, ClipKind.CastLightning => Element.Lightning, _ => Element.Magic };
    }

    /// <summary>불·전기는 전용 시전 렌더러가 맡고, 나머지 원소의 입자는 기존 동작에 맞춰 생성한다.</summary>
    private void CastTick(Element element, int t, float born, Vector2 foot, float k)
    {
        if (k < 0.05f) return;
        switch (element)
        {
            case Element.Fire:
                break;
            case Element.Cold:
            {
                // 몸 가까이에서 입체 결정 사이로 잠깐 반짝이는 작은 빛점
                if (Unit() < 0.5f * k)
                {
                    var side = Unit() < 0.5f ? -1f : 1f;
                    var offset = new Vector2(side * (9f + 15f * Unit()), -4f - Unit() * 40f);
                    Add(new Particle(foot + offset, Jitter(7f) - new Vector2(0f, 20f), Vector2.Zero, born,
                        0.16f + 0.12f * Unit(), 0.6f + 0.6f * Unit(), FrostShard, Alpha: 0.78f));
                }
                break;
            }

            case Element.Lightning:
                // 발밑에서 솟는 짧은 전류는 LightningCastArt가 그린다.
                break;
            default:
            {
                // 소용돌이 띠는 WorldRenderer.CastSwirl 이 그린다 — 여기는 띠를 따라 휘어 도는 작은 빛점(접선 속도 + 구심 가속, 수명 동안 약 4분의 1 바퀴). 독은 초록
                if (Unit() > 0.5f * k) break;
                const float w = 4.5f;
                var a = Unit() * MathF.Tau;
                var r = 14f + 20f * k;
                var c = foot + new Vector2(0f, -12f - Unit() * 36f);
                var radial = new Vector2(MathF.Cos(a), MathF.Sin(a) * 0.45f);
                var tangent = new Vector2(-MathF.Sin(a), MathF.Cos(a) * 0.45f);
                Add(new Particle(c + radial * r, tangent * w * r, -radial * w * w * r, born, 0.3f + 0.2f * Unit(), 1.5f + 1.5f * Unit(),
                                 element is Element.Poison or Element.Wind ? CastColor(element) : Unit() < 0.5f ? SwirlPale : Rgb.White, Alpha: 0.8f));
                break;
            }
        }
    }

    private void Trail(LightFx fx, int t, float born, Vector2 at, Vector2 vel, float r, Rgb color)
    {
        switch (fx)
        {
            case LightFx.Embers when t % 2 == 0:
                // 크기 상한 — 인페르노처럼 큰 탄이 한곳에 몰리면 겹쳐 덩어리가 됐다
                Add(new Particle(at + Jitter(r * 0.6f), -vel * 0.08f + Jitter(18f), Up, born, 0.3f + 0.2f * Unit(), Math.Clamp(r * 0.5f, 2.5f, 5f), color));
                break;
            case LightFx.Frost when t % 2 == 0:
                // 2026-11-29 사용자 "빙결은 잔상에 광원보다 김이 나도록": 흰 심·센 빛 없이 옅은 얼음 가루 — 꼬리의 주인공은 김(FrostMist)
                Add(new Particle(at + Jitter(r * 0.8f), -vel * 0.05f + Jitter(25f), new Vector2(0f, 40f), born, 0.45f + 0.2f * Unit(), 1.2f + 0.8f * Unit(), Pale(color), 0.55f, Core: false));
                break;
            case LightFx.Arcane when t % 2 == 0:
            {
                // 둘레를 도는 자리에 하나씩 — 이어 보면 나선 꼬리
                var a = t * 0.55f;
                var off = new Vector2(MathF.Cos(a), MathF.Sin(a) * 0.6f) * MathF.Max(6f, r * 1.4f);
                var tangent = new Vector2(-MathF.Sin(a), MathF.Cos(a) * 0.6f) * 30f;
                Add(new Particle(at + off, tangent - vel * 0.05f, Vector2.Zero, born, 0.35f + 0.1f * Unit(), 2f + Unit(), color));
                break;
            }
            case LightFx.Poison when t % 3 == 0:
                Add(new Particle(at + Jitter(r * 0.5f), new Vector2((Unit() * 2f - 1f) * 15f, 10f), new Vector2(0f, 180f), born, 0.4f, 2.5f + Unit(), color, 0.8f, Core: false));
                break;
            case LightFx.Dust when t % 3 == 0:
                Add(new Particle(at + Jitter(r * 0.6f), Jitter(15f) - vel * 0.03f, Vector2.Zero, born, 0.6f + 0.3f * Unit(), 3f + 2f * Unit(), color, 0.35f, Core: false));
                break;
            case LightFx.Wind:
                Add(new Particle(at, -vel * 0.15f, Vector2.Zero, born, 0.12f, 1.5f, color, 0.45f, Core: false));
                break;
        }
    }

    /// <summary>표시 이펙트가 생긴 자리에 종류대로 한 번 뿌림(수는 반경에 비례).</summary>
    public void Burst(in FxEvent e, float radius)
    {
        if (FireballMeshes && e.Def.Id == FireballArt.ImpactId || CinderMeshes && CinderArt.Owns(e.Def)) return;
        if (IceMeshes && IceCrystalArt.IsImpact(e.Def.Id)) return;
        if (e.Def.Procedural == FrostNovaArt.Impact) return;   // 발밑에 빛점이 겹치지 않도록 결정 파편과 김만 남긴다.
        if (e.Def.Light is not { } light) return;
        var born = e.Tick * World.Dt;
        var c = light.Color;
        switch (light.Fx)
        {
            case LightFx.Embers:
            {
                if (e.Def.Procedural == AshRainArt.Burst)
                {
                    // 네 지점이 함께 터진다. 작은 불티만 화살촉에서 비스듬히 튀어 오른다.
                    for (var i = 0; i < 12; i++)
                    {
                        var v = Dir(Unit() * MathF.Tau) * (radius * (1.5f + 2.3f * Unit()));
                        v.Y = 0.5f * v.Y - 40f - 65f * Unit();
                        Add(new Particle(e.Pos, v, new Vector2(-v.X * 2f, 410f), born,
                            0.2f + 0.23f * Unit(), 0.9f + Unit(), c, 0.84f));
                    }
                    break;
                }
                if (e.Def.Procedural == MeteorArt.SlamEffect)
                {
                    // 놋쇠가 돌을 긁은 불티. 낮고 빠르게 튀었다가 바로 떨어진다.
                    for (var i = 0; i < 16; i++)
                    {
                        var v = Dir(Unit() * MathF.Tau) * (70f + 210f * Unit() * Unit());
                        v.Y = 0.5f * v.Y - 45f - 130f * Unit() * Unit();
                        Add(new Particle(e.Pos, v, new Vector2(-v.X * 1.6f, 620f), born, 0.16f + 0.24f * Unit(), 0.7f + 0.8f * Unit(), c, 0.9f));
                    }
                    break;
                }
                var n = Math.Clamp(8 + (int)(radius / 5f), 8, 28);
                var speed = 40f + radius * 1.6f;
                for (var i = 0; i < n; i++)
                {
                    var v = Dir(Unit() * MathF.Tau) * speed * (0.4f + 0.6f * Unit());
                    Add(new Particle(e.Pos + Jitter(radius * 0.3f), v, Up - v * 1.2f, born, 0.4f + 0.35f * Unit(), 2.5f + 2.5f * Unit(), c, 0.65f, Core: false));   // 흰 심 없이 옅게(2026-11-29 맞을 때 눈부심)
                }
                break;
            }
            case LightFx.Arcs:
            {
                var n = Math.Clamp(4 + (int)(radius / 20f), 4, 7);
                for (var i = 0; i < n; i++)
                {
                    var v = Dir((i + Unit() * 0.6f) / n * MathF.Tau) * MathF.Max(14f, radius) * (0.8f + 0.7f * Unit());
                    Add(new Particle(e.Pos, v, Vector2.Zero, born, 0.12f + 0.08f * Unit(), 1f, c, Arc: true, Seed: Next()));
                }
                break;
            }
            case LightFx.Frost:
            {
                var n = Math.Clamp(10 + (int)(radius / 8f), 10, 18);
                for (var i = 0; i < n; i++)
                {
                    var v = Dir(Unit() * MathF.Tau) * (60f + radius * 1.5f) * (0.5f + 0.5f * Unit());
                    Add(new Particle(e.Pos, v, new Vector2(0f, 60f) - v * 1.4f, born, 0.35f + 0.15f * Unit(), 2f + Unit(), Pale(c), 0.7f, Core: false));   // 흰 심 없이(김이 주 — 2026-11-29)
                }
                break;
            }
            case LightFx.Arcane:
            {
                const int N = 12;
                for (var i = 0; i < N; i++)
                {
                    var v = Dir(i / (float)N * MathF.Tau) * (50f + radius * 1.8f);
                    Add(new Particle(e.Pos, v, -v * 1.5f, born, 0.35f, 2.5f, c));
                }
                break;
            }
            case LightFx.Poison:
            {
                for (var i = 0; i < 10; i++)
                {
                    var a = Unit() * MathF.Tau;
                    var sp = 40f + radius * 1.2f * Unit();
                    Add(new Particle(e.Pos, new Vector2(MathF.Cos(a) * sp, -MathF.Abs(MathF.Sin(a)) * sp * 1.2f - 30f), new Vector2(0f, 320f), born, 0.45f, 2.5f + Unit(), c, 0.85f, Core: false));
                }
                break;
            }
            case LightFx.Dust:
            {
                for (var i = 0; i < 12; i++)
                {
                    var v = Dir(Unit() * MathF.Tau) * (25f + radius * 0.6f) * (0.5f + 0.5f * Unit());
                    Add(new Particle(e.Pos + Jitter(radius * 0.3f), v, -v * 0.8f, born, 0.7f + 0.2f * Unit(), 5f + 3f * Unit(), c, 0.35f, Core: false));
                }
                break;
            }
        }
    }

    /// <summary>살아 있는 입자를 돈다(<paramref name="now"/> = 스테이지 시간, 보간 포함). 빛점은 자리·크기·색·알파·심, 전기 줄기는 입자 그대로와 알파.</summary>
    public void ForEach(float now, Action<Vector2, float, Rgb, float, bool> mote, Action<Particle, float> arc)
    {
        for (var i = 0; i < _count; i++)
        {
            ref readonly var p = ref _items[i];
            var t = now - p.Born;
            if (t < 0f || t >= p.Life) continue;
            var k = t / p.Life;
            if (p.Arc) { arc(p, 1f - k); continue; }
            var pos = p.P0 + p.V * t + 0.5f * p.A * t * t;
            mote(pos, p.Size * (1f - 0.7f * k), p.Color, p.Alpha * (1f - k * k), p.Core);
        }
    }

    private void Add(in Particle p)
    {
        _items[_next] = p;
        _next = (_next + 1) % Capacity;
        if (_count < Capacity) _count++;
    }

    /// <summary>바닥이 비스듬해 세로는 납작하게(0.6).</summary>
    private static Vector2 Dir(float a) => new(MathF.Cos(a), MathF.Sin(a) * 0.6f);

    /// <summary>빛 색을 흰빛 쪽으로 반(얼음 가루).</summary>
    private static Rgb Pale(Rgb c) => new((byte)((c.R + 255) / 2), (byte)((c.G + 255) / 2), (byte)((c.B + 255) / 2));

    private Vector2 Jitter(float r) => new((Unit() * 2f - 1f) * r, (Unit() * 2f - 1f) * r);

    /// <summary>표시 전용 난수(xorshift — 월드 난수를 쓰지 않는다).</summary>
    private uint Next()
    {
        _rng ^= _rng << 13;
        _rng ^= _rng >> 17;
        _rng ^= _rng << 5;
        return _rng;
    }

    private float Unit() => (Next() >> 8) * (1f / (1 << 24));
}
