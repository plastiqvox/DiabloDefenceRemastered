using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Assets;
using DiabloDefenceRemastered.Core.Audio;
using DiabloDefenceRemastered.Core.Data.Loading;
using DiabloDefenceRemastered.Core.Modules;
using DiabloDefenceRemastered.Core.Sim.Progression;
using DiabloDefenceRemastered.Core.Sim.Weapons;
using DiabloDefenceRemastered.Tests.Combat;
using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Weapons;

/// <summary>프리징 스트라이크(2026-12-27, <see cref="HeroStrike"/>): 처음 누르면 검만 맺고, 박자에 맞춰 누를 때마다 한 번 베고, 어긋나면 검이 깨지고, 쓴 횟수만큼 쿨다운이 돌고, 언 적을 치면 터진다.</summary>
public class StrikeTests
{
    private const string Id = "freezing_strike";

    private static readonly Lazy<GameDefs> Defs = new(() =>
    {
        var context = GameModules.CreateContext();
        var data = DataLoader.Load(RealData.Dir, context.Parts, context.Validators);
        Assert.False(data.HasErrors, string.Join("\n", data.Errors));
        return data.Defs;
    });

    private static TestWorld Setup(int level = 1)
    {
        var t = CombatKit.World(Defs.Value, configure: b => b.WithSystem(SimPhase.Locomotion, new Heroes.BlinkKit.HeroMotion()));
        CombatKit.ClearWeapons(t.World);
        CombatKit.SetWeapon(t.World, 0, Id, level);
        CombatKit.SetWeapon(t.World, 1, "firebolt", 1);
        t.World.Presentation.Enabled = true;
        t.Hero.Facing = Vector2.UnitX;
        t.World.Command = default;
        t.Step();
        return t;
    }

    private static Enemy Foe(TestWorld t, float x, float y = 0f, string id = "skeleton")
    {
        var e = t.AddEnemy(Defs.Value.Enemies.Get(id) with { Armor = 0, Resist = null, Speed = 0f, Damage = 0f }, t.Hero.Pos + new Vector2(x, y));
        e.Hp = e.MaxHp = 1e6f;
        e.KnockbackResist = 1f;
        return e;
    }

    private static WeaponStats Stats(TestWorld t) => WeaponStats.Resolve(t.Hero.Weapons[0].Def!, t.Hero.Weapons[0].Level, t.Hero.Stats, FirePatterns.Of(t.Hero.Weapons[0].Def!));

    private static int Ticks(float seconds) => (int)MathF.Ceiling(seconds * World.TicksPerSecond);

    private static void Tap(TestWorld t, CommandButtons button = CommandButtons.Spell1)
    {
        t.World.Command = new PlayerCommand(Vector2.Zero, button);
        t.Step();
        t.World.Command = default;
    }

    /// <summary>한 틱만 누르고, 다음 타를 누를 수 있을 때까지 보낸다.</summary>
    private static void Press(TestWorld t)
    {
        Tap(t);
        for (var i = 0; i < 120 && HeroStrike.Swinging(t.Hero); i++) t.Step();
        t.Step();
    }

    /// <summary>검이 없으면 먼저 맺고, 한 번 벤다.</summary>
    private static void Swing(TestWorld t)
    {
        if (HeroStrike.HeldSlot(t.Hero) < 0) Press(t);
        Press(t);
    }

    private static void Hold(TestWorld t) => t.World.Command = new PlayerCommand(Vector2.Zero, CommandButtons.Spell1);

    private static int Cues(TestWorld t, CueKind kind) => t.World.Presentation.Cues.AsSpan().ToArray().Count(c => c.Kind == kind);

    [Theory]
    [InlineData(0f)]
    [InlineData(.07f)]
    public void AirCombo_CuesFollowTheFeetBladeAndWave(float haste)
    {
        var t = Setup();
        t.Hero.Stats[StatKey.CastTimePct] = haste;
        Press(t);
        for (var step = 1; step <= 3; step++)
        {
            Press(t);
            var cues = t.World.Presentation.Cues.AsSpan().ToArray();
            var swing = cues.Last(c => c.Kind == CueKind.StrikeSwing);
            var wave = cues.Last(c => c.Kind == CueKind.StrikeWave);
            var foot = cues.Last(c => c.Kind == CueKind.StrikeStep);
            Assert.Equal(step switch { 2 => "return", 3 => "heavy", _ => null }, swing.Pattern);
            Assert.Equal(step == 3 ? "heavy" : null, wave.Pattern);
            Assert.Equal(wave.Pattern, foot.Pattern);
            Assert.True(foot.Tick <= wave.Tick && swing.Tick < wave.Tick);
            Assert.True(wave.Pos.X > swing.Pos.X);
            var release = (t.Hero.Strike.Wind + HeroStrike.WaveOf(step).Cue) * (1f - haste);
            Assert.InRange((wave.Tick - t.Hero.Strike.StartTick) * World.Dt, release - .001f, release + World.Dt);
        }
        Assert.Equal(1, Cues(t, CueKind.StrikeReady));
        Assert.Equal(3, Cues(t, CueKind.StrikeStep));
        Assert.Equal(3, Cues(t, CueKind.StrikeWave));
        Assert.Equal(0, Cues(t, CueKind.StrikeHit));
        Assert.Equal(0, Cues(t, CueKind.StrikeBurst));
        Assert.Null(t.World.Presentation.Cues.AsSpan().ToArray().Single(c => c.Kind == CueKind.StrikeMelt).Pattern);
    }

    /// <summary>마지막 타만 무거운 한 방이다. 얼지 않는 적은 세 번째에 더 깊게 밀린다(언 적은 밀리는 대신 터진다).</summary>
    [Fact]
    public void Only_the_third_cut_is_a_heavy_blow()
    {
        var t = Setup();
        var e = Foe(t, 60f);
        Press(t);
        for (var step = 1; step <= 3; step++)
        {
            (e.FlinchTick, e.FlinchHeavy, e.FrozenTime) = (-100, false, 0f);
            e.Pos = t.Hero.Pos + new Vector2(60f, 0f);
            Press(t);
            Assert.True(e.FlinchTick > 0, $"{step}타가 닿지 않았다");
            Assert.Equal(step == 3, e.FlinchHeavy);
        }
    }

    [Fact]
    public void OneCut_OnlyOneContactEvenInACrowd()
    {
        var t = Setup();
        Foe(t, 45f);
        Foe(t, 55f);
        Swing(t);
        Assert.Equal(2, t.Hero.StrikeHits.Count);
        Assert.Equal(1, Cues(t, CueKind.StrikeHit));
        Assert.Equal(0, Cues(t, CueKind.StrikeStep));
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(.07f)]
    public void FrozenCombo_MixerKeepsAllThreeBursts(float haste)
    {
        var t = Setup();
        t.Hero.Stats[StatKey.CastTimePct] = haste;
        var foe = Foe(t, 60f);
        foe.FrozenTime = foe.StunTime = 5f;
        Press(t);
        for (var step = 1; step <= 3; step++) Press(t);
        Assert.Equal(0, Cues(t, CueKind.StrikeHit));
        var index = SoundIndex.Read(Path.Combine(RealData.RepoRoot(), "src", "DiabloDefenceRemastered", "OwnAssets", "sound", "ossuary", "index.json"));
        var router = new SoundRouter(Defs.Value);
        var view = new RectF(t.Hero.Pos.X - 560, t.Hero.Pos.Y - 420, t.Hero.Pos.X + 560, t.Hero.Pos.Y + 420);
        var ticks = t.World.Presentation.Cues.AsSpan().ToArray().Where(c => c.Subject is WeaponDef { Strike: true }).GroupBy(c => c.Tick).ToArray();
        for (ulong seed = 0; seed < 128; seed++)
        {
            var mixer = new SoundMixer(Defs.Value.Rules.Audio!, new SoundIndexDurations(index), seed);
            var bursts = 0;
            foreach (var tick in ticks)
            {
                foreach (var cue in tick)
                {
                    Assert.True(router.TryCue(cue, t.World, out var request));
                    mixer.Request(request);
                }
                var played = mixer.Mix(tick.Key, view);
                Assert.True(tick.Count() == played.Count, $"{tick.Key}틱 {tick.First().Kind} {mixer.Counts}");
                bursts += played.Count(p => p.Def.Id == "snd_strike_burst");
            }
            Assert.Equal(3, bursts);
        }
    }

    [Fact]
    public void OnePress_IsOneSwing_AndManaIsPaidOnce()
    {
        var t = Setup();
        var foe = Foe(t, 60f);
        t.Hero.Stats[StatKey.ManaRegen] = 0f;
        var mana = t.Hero.Mana;
        Press(t);
        Assert.Equal(30f, mana - t.Hero.Mana, 2f);
        Assert.Equal(HeroStrike.Swings, HeroStrike.Left(t.Hero.Weapons[0]));
        for (var i = 1; i <= HeroStrike.Swings; i++)
        {
            var hp = foe.Hp;
            Press(t);
            Assert.True(foe.Hp < hp, $"{i}번째 타가 맞지 않음");
            Assert.Equal(30f, mana - t.Hero.Mana, 2f);
            Assert.Equal(i, t.World.Presentation.Cues.AsSpan().ToArray().Count(c => c.Kind == CueKind.StrikeSwing));
            var before = foe.Hp;
            t.Step(20);   // 누르지 않으면 다음 타는 나가지 않는다
            Assert.Equal(before, foe.Hp);
            if (i < HeroStrike.Swings) Assert.Equal(HeroStrike.Swings - i, HeroStrike.Left(t.Hero.Weapons[0]));
        }
        Assert.Equal(1, Cues(t, CueKind.WeaponFired));
        Assert.Equal(-1, HeroStrike.HeldSlot(t.Hero));
    }

    [Theory]
    [InlineData(0)]        // 맺기만 하고 베지 않으면 쿨다운도 돌지 않는다
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Cooldown_FollowsTheSwingsUsed(int swings)
    {
        var t = Setup();
        Press(t);
        for (var i = 0; i < swings; i++) Press(t);
        ref var slot = ref t.Hero.Weapons[0];
        if (swings < HeroStrike.Swings)
        {
            Assert.True(slot.Pattern.Active);
            Assert.Equal(0f, slot.Cooldown);
            Assert.InRange(WeaponsSystem.ActiveRatio(t.World, 0), .9f, 1f);
            for (var i = 0; i < Ticks(HeroStrike.Window(slot.Def!)) + 2 && slot.Pattern.Active; i++) t.Step();
        }
        Assert.False(slot.Pattern.Active);
        var full = Stats(t).Cooldown;
        Assert.InRange(slot.Cooldown, MathF.Max(0f, full * swings / HeroStrike.Swings - .1f), full * swings / HeroStrike.Swings);
        Assert.Equal(1, Cues(t, CueKind.StrikeMelt));   // 검이 부서지는 소리는 거둘 때 한 번
        if (swings == 0) return;
        Assert.InRange(WeaponsSystem.CooldownRatio(t.World, 0), swings / 3f - .03f, swings / 3f + .001f);
        // 쿨이 도는 동안에는 눌러도 나가지 않는다
        t.World.Command = new PlayerCommand(Vector2.Zero, CommandButtons.Spell1);
        t.Step(5);
        Assert.False(slot.Pattern.Active);
    }

    /// <summary>누르고 있어도 이어 베지 않는다. 검을 기다리게 한 만큼 지나면 부서지고, 그 키를 떼기 전에는 다시 맺지도 않는다.</summary>
    [Fact]
    public void Holding_IsOnePress()
    {
        var t = Setup();
        t.Hero.Stats[StatKey.ManaRegen] = 0f;
        Press(t);
        var mana = t.Hero.Mana;
        Hold(t);
        t.Step(Ticks(HeroStrike.Of(1).Chain + HeroStrike.Grace) + 3);
        Assert.Equal(1, Cues(t, CueKind.StrikeSwing));
        Assert.Equal(1, Cues(t, CueKind.StrikeMelt));
        Assert.Equal(-1, HeroStrike.HeldSlot(t.Hero));
        t.Hero.Weapons[0].Cooldown = 0f;
        t.Step(10);
        Assert.Equal(-1, HeroStrike.HeldSlot(t.Hero));
        Assert.Equal(mana, t.Hero.Mana);
        t.World.Command = default;
        t.Step();
        Tap(t);
        Assert.Equal(0, HeroStrike.HeldSlot(t.Hero));
    }

    /// <summary>박자를 어기고 누르면 그 자리에서 검이 깨지고, 이미 쓴 만큼만 쿨다운이 돈다(2026-12-27 사용자 "타이밍 안 맞게 누르면 스킬이 캔슬 되어야").</summary>
    [Theory]
    [InlineData(0, .1f)]       // 검이 맺히기 시작하자마자
    [InlineData(0, .3f)]
    [InlineData(1, .05f)]      // 막 베기 시작했을 때
    [InlineData(1, .2f)]
    [InlineData(2, .15f)]
    public void PressingOffTheBeat_BreaksTheSword(int swings, float after)
    {
        var t = Setup();
        Foe(t, 60f);
        for (var i = 0; i < swings; i++) Press(t);
        Tap(t);
        t.Step(Ticks(after) - 1);
        Assert.False(HeroStrike.OnBeat(t.World));
        Assert.Equal(0, HeroStrike.HeldSlot(t.Hero));
        Hold(t);
        t.Step();
        Assert.Equal(-1, HeroStrike.HeldSlot(t.Hero));
        Assert.Equal(1, Cues(t, CueKind.StrikeMelt));
        Assert.Equal((0, false), (t.Hero.Strike.Step, t.Hero.Strike.Forging));
        Assert.Equal("hasty", t.World.Presentation.Cues.AsSpan().ToArray().Single(c => c.Kind == CueKind.StrikeMelt).Pattern);
        t.Step(Ticks(.6f));                                     // 깨뜨린 키를 누르고 있어도 다시 맺지 않는다
        Assert.Equal(-1, HeroStrike.HeldSlot(t.Hero));
        Assert.Equal(1, Cues(t, CueKind.WeaponFired));
        Assert.Equal(swings == 0 ? 0 : 1, Cues(t, CueKind.StrikeReady));
        Assert.True(t.Hero.Weapons[0].Cooldown <= Stats(t).Cooldown * swings / HeroStrike.Swings);
    }

    /// <summary>칼이 앞으로 넘어온 뒤에 누른 것은 몸이 풀리는 대로 나간다. 검이 맺히기 직전에 누른 것도 첫 타로 친다. 그사이 또 눌러도 깨지지 않는다.</summary>
    [Fact]
    public void PressingOnTheBeat_ChainsAtOnce()
    {
        var t = Setup();
        Tap(t);
        for (var i = 0; i < 60 && !HeroStrike.OnBeat(t.World); i++) t.Step();
        Assert.True(t.Hero.Strike.Forging);
        for (var step = 1; step <= HeroStrike.Swings; step++)
        {
            Tap(t);
            Assert.False(HeroStrike.OnBeat(t.World));
            t.Step();
            Tap(t);                                             // 이미 받아 둔 뒤의 두 번째 누르기
            for (var i = 0; i < 60 && t.Hero.Strike.Step < step; i++) t.Step();
            Assert.Equal((step, step), (t.Hero.Strike.Step, t.Hero.Strike.Cut));
            Assert.Equal(0f, t.Hero.Strike.Wind, 4);
            if (step == HeroStrike.Swings) break;
            for (var i = 0; i < 60 && !HeroStrike.OnBeat(t.World); i++) t.Step();
            Assert.InRange(t.Hero.Strike.Time, HeroStrike.Of(step).Open - 1e-3f, HeroStrike.Of(step).Open + World.Dt);
        }
        t.Step(Ticks(HeroStrike.Of(3).HitFrom));
        Assert.Equal(0, Cues(t, CueKind.StrikeMelt));
        Assert.Equal(3, Cues(t, CueKind.StrikeSwing));
    }

    /// <summary>자동 조작은 키를 떼었다 박자에 맞춰 눌러 세 번을 다 벤다.</summary>
    [Fact]
    public void Autoplay_SwingsAllThreeOnTheBeat()
    {
        var t = Setup();
        CombatKit.ClearWeapons(t.World);
        CombatKit.SetWeapon(t.World, 0, Id, 1);
        var foe = Foe(t, 60f);
        for (var i = 0; i < Ticks(HeroStrike.Draw + 3f) && t.Hero.Weapons[0].Cooldown <= 0f; i++)
        {
            t.World.Command = new PlayerCommand(Vector2.Zero, Core.Sim.Autoplay.AutoplayPolicy.SpellButtons(t.World, Vector2.DistanceSquared(foe.Pos, t.Hero.Pos), Vector2.Zero));
            t.Step();
        }
        Assert.Equal(3, Cues(t, CueKind.StrikeSwing));
        Assert.True(t.Hero.Weapons[0].Cooldown > Stats(t).Cooldown * .9f);
    }

    /// <summary>
    /// 늦게 눌러도 두 번째 타는 늘 두 번째 모양이고, 되돌려 든 검을 도로 넘긴 다음에 벤다. 걸어서 끊어도 같다. 더 늦으면 콤보가 끊겨 검이 부서진다
    /// (2026-12-27 사용자 "q 한 번 나가고 한참 있다 나가면 이미 콤보가 끊기는 것 같은데").
    /// </summary>
    [Theory]
    [InlineData(0f, false)]
    [InlineData(.3f, false)]
    [InlineData(.3f, true)]
    [InlineData(.8f, false)]
    public void LateSecondSwing_CarriesTheSwordBack(float wait, bool walk)
    {
        var t = Setup();
        Foe(t, 60f);
        Swing(t);
        if (walk) t.World.Command = new PlayerCommand(-Vector2.UnitX, CommandButtons.None);
        for (var i = 0; i < Ticks(wait); i++) t.Step();
        Tap(t);
        Assert.Equal((2, 2), (t.Hero.Strike.Step, t.Hero.Strike.Cut));
        Assert.Equal(wait == 0f ? 0 : 1, Cues(t, CueKind.StrikeCarry));
        var swing = HeroStrike.Of(1);
        Assert.Equal(HeroStrike.Carry * MathF.Min(1f, (wait + World.Dt) / (swing.Length - swing.Chain)), t.Hero.Strike.Wind, 1.5f * World.Dt);
        Assert.InRange(t.Hero.Strike.Time, -t.Hero.Strike.Wind, -t.Hero.Strike.Wind + World.Dt);
        Assert.True(HeroStrike.Swinging(t.Hero));
        for (var i = 0; i < 60 && HeroStrike.Swinging(t.Hero); i++) t.Step();
        t.Step(Ticks(HeroStrike.Grace) - 6);
        Assert.Equal(0, HeroStrike.HeldSlot(t.Hero));
        t.Step(8);
        Assert.Equal(-1, HeroStrike.HeldSlot(t.Hero));
        Assert.Equal(1, Cues(t, CueKind.StrikeMelt));
    }

    /// <summary>늦게 이으면 넘기는 동작이 벨 때까지 이어지고, 조금 늦으면 두 번째 타로 바로 들어간다. 어느 쪽이든 보이는 장이 뒤로 가지 않고 벨 때는 판의 시각과 같다.</summary>
    [Theory]
    [InlineData(.03f, false)]
    [InlineData(.10f, false)]
    [InlineData(.25f, true)]
    [InlineData(.60f, true)]
    public void LateSecondSwing_ShowsOneUnbrokenMotion(float wait, bool carried)
    {
        var t = Setup();
        Foe(t, 60f);
        Swing(t);
        t.Step(Ticks(wait));
        Tap(t);
        Assert.Equal(carried, t.Hero.Strike.Wind >= HeroStrike.Late);
        Assert.Equal(carried ? 1 : 0, Cues(t, CueKind.StrikeCarry));
        var (last, frame, swung) = ((string?)null, 0f, false);
        for (; t.Hero.Strike.Time < HeroStrike.Of(2).HitTo; t.Step())
        {
            var (time, look) = (HeroBlade.Clock(t.Hero, 1f), HeroBlade.Sample(t.Hero, 1f, 0f));
            Assert.Equal(carried && time < HeroBlade.Join, look.Cut!.StartsWith("carry"));
            if (look.Cut == last) Assert.True(look.Frame > frame, $"{time:0.000}초 {last}: {frame} → {look.Frame}");
            if (time >= HeroBlade.Join) Assert.Equal(time * HeroBlade.Fps, look.Frame, 3);
            (last, frame, swung) = (look.Cut, look.Frame, swung || time >= HeroBlade.Join);
        }
        Assert.True(swung);
    }

    [Fact]
    public void FrozenFoe_Explodes_AndHurtsTheOnesAroundIt_OncePerSwing()
    {
        var t = Setup();
        // 앞의 둘은 언 채로 나란히, 뒤의 하나는 칼이 닿지 않고 폭발만 닿는 자리
        Enemy a = Foe(t, 70f, -12f), b = Foe(t, 70f, 12f), far = Foe(t, 175f);
        var stats = Stats(t);
        foreach (var e in new[] { a, b }) e.FrozenTime = e.StunTime = 5f;
        far.Pos = far.PrevPos = a.Pos + new Vector2(stats.BurstRadius + far.Radius - 1f, 0f);
        Press(t);
        Tap(t);
        for (var i = 0; i < 90 && far.Hp >= far.MaxHp; i++) t.Step();      // 뒤따라 오는 검기가 닿기 전에 폭발만 맞은 때
        Assert.True(far.Pos.X - far.Radius - t.Hero.Pos.X > HeroStrike.Reach(stats, 1));
        Assert.Equal(1e6f - MathF.Round(stats.BurstDamage), far.Hp, 1f);
        Assert.Equal(1e6f - MathF.Round(stats.Damage * 1.25f) - MathF.Round(stats.BurstDamage * 1.25f), a.Hp, 2f);
        Assert.Equal(a.Hp, b.Hp, 1f);
        Assert.True(a.FrozenTime > 0f);
        Assert.Equal(0, far.ColdStacks);   // 폭발은 냉기를 쌓지 않는다
        Assert.True(Cues(t, CueKind.StrikeBurst) > 0);
        Assert.Contains(t.World.Presentation.Effects.AsSpan().ToArray(), f => f.Def.Id == "fx_freezing_strike");
    }

    [Fact]
    public void Combo_FreezesOnTheSecondSwing_AndExplodesOnTheThird()
    {
        var t = Setup();
        var foe = Foe(t, 60f);
        Swing(t);
        Assert.Equal(0f, foe.FrozenTime);
        Swing(t);
        Assert.True(foe.FrozenTime > 0f);
        Assert.Equal(0, Cues(t, CueKind.StrikeBurst));
        t.Step(Ticks(.5f));   // 한숨 돌리고 눌러도 아직 얼어 있다
        Swing(t);
        Assert.True(Cues(t, CueKind.StrikeBurst) > 0);
    }

    [Fact]
    public void FinishingSwing_ReachesAllAround_OthersOnlyTheFront()
    {
        var t = Setup();
        Enemy front = Foe(t, 60f), back = Foe(t, -70f);
        Swing(t);
        Assert.True(front.Hp < front.MaxHp);
        Assert.Equal(back.MaxHp, back.Hp);
        Swing(t);
        Assert.Equal(back.MaxHp, back.Hp);
        Swing(t);
        Assert.True(back.Hp < back.MaxHp);
    }

    [Fact]
    public void FinishingSwing_SendsAWaveAhead_ThatHitsEachFoeOnce()
    {
        var t = Setup();
        for (var i = 0; i < 2; i++) Swing(t);
        var stats = Stats(t);
        var reach = HeroStrike.Reach(stats, 3);
        var wave = HeroStrike.WaveOf(3);
        // 가까운 적은 칼에, 앞의 먼 적은 검기에 맞는다. 검기는 옆과 뒤로 가지 않고 끝나는 거리를 넘지 않는다
        Enemy near = Foe(t, 60f), far = Foe(t, reach + 150f), down = Foe(t, reach + 50f, 35f);
        Enemy past = Foe(t, reach + wave.Run + 90f), side = Foe(t, 0f, (reach + 60f) * .5f), back = Foe(t, -reach - 60f);
        far.FrozenTime = far.StunTime = 5f;
        Tap(t);
        t.Step(Ticks(HeroStrike.Of(3).HitTo));
        Assert.Equal(far.MaxHp, far.Hp);                       // 아직 날아가는 중
        Assert.True(t.Hero.Strike.WaveTime > 0f);
        t.Step(Ticks(wave.Life) + 2);
        Assert.True(t.Hero.Strike.WaveTime < 0f);
        Assert.Equal(1e6f - MathF.Round(stats.Damage * HeroStrike.Of(3).DamageMul), near.Hp, 1f);
        Assert.Equal(1e6f - MathF.Round(stats.Damage * wave.DamageMul), down.Hp, 1f);
        Assert.True(far.Hp < 1e6f - stats.Damage * wave.DamageMul - stats.BurstDamage);      // 언 적은 검기에도 터진다
        Assert.True(Cues(t, CueKind.StrikeBurst) > 0);
        foreach (var e in new[] { past, side, back }) Assert.Equal(e.MaxHp, e.Hp);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]     // 박자를 맞춰 누르면 검기가 다 가기 전에 다음 타가 나갈 수 있다. 그래도 남은 길의 적은 맞는다
    public void FirstTwoSwings_SendAShortWave(bool chained)
    {
        var t = Setup();
        var stats = Stats(t);
        var wave = HeroStrike.WaveOf(1);
        var lunge = HeroStrike.Of(1).Lunge;
        Enemy near = Foe(t, 60f), far = Foe(t, HeroStrike.Reach(stats, 1) + lunge + 34f), past = Foe(t, HeroStrike.Reach(stats, 3) + lunge + wave.Run + 60f, 60f);
        Press(t);
        Tap(t);
        t.Step(Ticks(HeroStrike.Of(1).HitTo));
        if (chained) Tap(t);
        t.Step(Ticks(HeroStrike.Of(1).Chain - HeroStrike.Of(1).HitTo) + 1);
        Assert.Equal(chained ? 2 : 1, t.Hero.Strike.Step);
        Assert.Equal(1e6f - MathF.Round(stats.Damage), near.Hp, 1f);
        t.Step(Ticks(MathF.Max(0f, wave.Cue + wave.Life - HeroStrike.Of(1).Chain)) + 2);
        Assert.Equal(1e6f - MathF.Round(stats.Damage * wave.DamageMul), far.Hp, 1f);
        Assert.Equal(past.MaxHp, past.Hp);
    }

    [Fact]
    public void Swing_LungesTowardTheFoe_ButNotInsideIt()
    {
        var t = Setup();
        var start = t.Hero.Pos;
        var foe = Foe(t, 90f);
        Swing(t);
        Assert.InRange(t.Hero.Pos.X - start.X, 15f, HeroStrike.Of(1).Lunge + .5f);
        Swing(t);
        Swing(t);
        Assert.True(foe.Pos.X - t.Hero.Pos.X >= foe.Radius + t.Hero.Radius - 1f);
        Assert.Equal(Vector2.UnitX, t.Hero.Facing);
    }

    [Fact]
    public void WhileHolding_WalkingAndDashingStillWork()
    {
        var t = Setup();
        var foe = Foe(t, 60f);
        Swing(t);
        var at = t.Hero.Pos;
        t.World.Command = new PlayerCommand(-Vector2.UnitX, CommandButtons.None);
        t.Step(6);
        Assert.True(t.Hero.Pos.X < at.X);
        Assert.Equal(ClipKind.Walk, t.Hero.Anim.Clip);
        Assert.Equal(0, HeroStrike.HeldSlot(t.Hero));
        t.World.Command = new PlayerCommand(-Vector2.UnitX, CommandButtons.Blink);
        t.Step();
        Assert.True(t.Hero.DashTime > 0f);
        Assert.Equal(0, HeroStrike.HeldSlot(t.Hero));
        Assert.Equal(2, HeroStrike.Left(t.Hero.Weapons[0]));
        Assert.True(foe.IsAlive);
    }

    /// <summary>검을 든 동안 다른 주문과 방패는 눌러도 나가지 않고 마나도 쿨다운도 쓰지 않는다. 세 번을 다 베면 풀린다(2026-12-27 사용자 "세 번 다 써야 다른 마법 사용 가능하게").</summary>
    [Fact]
    public void WhileHolding_OtherSpellsAreLocked_UntilAllThreeAreUsed()
    {
        var t = Setup();
        CombatKit.SetWeapon(t.World, 2, "frost_shield", 1);
        Foe(t, 60f);
        t.Hero.Stats[StatKey.ManaRegen] = 0f;
        Assert.True(WeaponsSystem.CanCast(t.Hero, t.Hero.Weapons[1]) && HeroGuard.Ready(t.Hero, 2));
        for (var i = 0; i <= HeroStrike.Swings; i++)
        {
            Tap(t);                                     // 0 = 맺기
            var mana = t.Hero.Mana;
            t.World.Command = new PlayerCommand(Vector2.Zero, CommandButtons.Spell2 | CommandButtons.Spell3);
            for (var k = 0; k < 120 && HeroStrike.Swinging(t.Hero); k++) t.Step();
            if (i == HeroStrike.Swings) break;
            t.Step(4);
            Assert.True(t.Hero.Mana >= mana);
            Assert.Equal(-1, t.Hero.SpellCastSlot);
            Assert.False(t.Hero.Weapons[2].Pattern.Active);
            Assert.False(WeaponsSystem.CanCast(t.Hero, t.Hero.Weapons[1]) || HeroGuard.Ready(t.Hero, 2));
            Assert.True(WeaponsSystem.CanCast(t.Hero, t.Hero.Weapons[0]));
            Assert.Equal(0, Cues(t, CueKind.ManaShort));
        }
        t.Step(2);
        Assert.Equal(-1, HeroStrike.HeldSlot(t.Hero));
        Assert.Equal(1, t.Hero.SpellCastSlot);
        Assert.True(t.Hero.Weapons[2].Pattern.Active);
    }

    /// <summary>다 쓰지 않고 두면 시간이 지나 검이 부서지고 잠금도 풀린다.</summary>
    [Fact]
    public void Lock_EndsWhenTheSwordBreaks()
    {
        var t = Setup();
        Swing(t);
        t.Step(Ticks(HeroStrike.Window(t.Hero.Weapons[0].Def!)) + 2);
        Assert.Equal(-1, HeroStrike.HeldSlot(t.Hero));
        Tap(t, CommandButtons.Spell2);
        Assert.Equal(1, t.Hero.SpellCastSlot);
    }

    [Fact]
    public void Dash_BeforeTheBladeLands_GivesTheSwingBack()
    {
        var t = Setup();
        Press(t);
        Tap(t);
        t.Step(Ticks(HeroStrike.Of(1).HitFrom) - 1);
        Assert.Equal(2, HeroStrike.Left(t.Hero.Weapons[0]));
        t.World.Command = new PlayerCommand(-Vector2.UnitX, CommandButtons.Blink);
        t.Step();
        Assert.Equal(0, t.Hero.Strike.Step);
        Assert.Equal(3, HeroStrike.Left(t.Hero.Weapons[0]));
        Assert.Equal(0, Cues(t, CueKind.StrikeSwing));
        Assert.Equal(0, Cues(t, CueKind.StrikeWave));
    }

    /// <summary>세 번째를 맞힌 뒤 대시로 끊어도 검은 부서지고 잠금이 풀린다. 네 번째는 없다.</summary>
    [Fact]
    public void Dash_AfterTheThirdLands_StillBreaksTheSword()
    {
        var t = Setup();
        var foe = Foe(t, 60f);
        for (var i = 0; i < 2; i++) Swing(t);
        Tap(t);
        for (var i = 0; i < 60 && t.Hero.Strike.Time < HeroStrike.Of(3).HitTo; i++) t.Step();
        Assert.True(HeroStrike.Swinging(t.Hero));
        t.World.Command = new PlayerCommand(-Vector2.UnitX, CommandButtons.Blink);
        t.Step(2);
        Assert.Equal(-1, HeroStrike.HeldSlot(t.Hero));
        Assert.Equal(1, Cues(t, CueKind.StrikeMelt));
        Assert.True(t.Hero.Weapons[0].Cooldown > Stats(t).Cooldown * .9f);
        Assert.True(foe.IsAlive);
        t.World.Command = default;
        for (var i = 0; i < 60 && t.Hero.DashTime > 0f; i++) t.Step();
        Tap(t, CommandButtons.Spell2);
        Assert.Equal(1, t.Hero.SpellCastSlot);
    }

    /// <summary>처음 누르면 검만 맺는다. 누르고 있어도 베지 않고, 그 사이 옮겨 간 적을 따라 돈다. 떼었다 다시 눌러야 벤다. 첫 타는 다음 타들보다 오래 기다린다.</summary>
    [Fact]
    public void FirstPress_OnlyFormsTheSword_AndFollowsTheFoe()
    {
        var t = Setup();
        var foe = Foe(t, 60f);
        t.World.Command = new PlayerCommand(Vector2.Zero, CommandButtons.Spell1);
        t.Step();
        Assert.Equal(0, HeroStrike.HeldSlot(t.Hero));
        Assert.True(HeroStrike.Swinging(t.Hero));       // 맺는 동안은 제자리
        Assert.Equal(HeroStrike.Draw, -t.Hero.Strike.Time, 3);
        foe.Pos = foe.PrevPos = t.Hero.Pos + new Vector2(0f, 45f);
        t.Step(Ticks(HeroStrike.Draw));
        Assert.True(Vector2.Dot(t.Hero.Strike.Dir, Vector2.UnitY) > .99f, $"{t.Hero.Strike.Dir}");
        t.Step(Ticks(1f));
        Assert.Equal(foe.MaxHp, foe.Hp);
        Assert.Equal(0, Cues(t, CueKind.StrikeSwing));
        Assert.Equal((0, false), (t.Hero.Strike.Step, HeroStrike.Swinging(t.Hero)));
        Assert.Equal(HeroStrike.Swings, HeroStrike.Left(t.Hero.Weapons[0]));
        t.World.Command = default;
        t.Step();
        Tap(t);
        Assert.Equal(1, t.Hero.Strike.Step);
        t.Step(Ticks(HeroStrike.Of(1).HitTo) + 1);
        Assert.True(foe.Hp < foe.MaxHp);
    }

    /// <summary>맺히는 도중에 대시로 끊어도 얼음은 마저 자란다. 다 맺힐 무렵에 누른 것은 맺히는 대로 나간다.</summary>
    [Fact]
    public void Dash_WhileForming_KeepsTheIceGrowing()
    {
        var t = Setup();
        Tap(t);
        var began = t.World.Tick;
        t.Step(2);
        t.World.Command = new PlayerCommand(-Vector2.UnitX, CommandButtons.Blink);
        t.Step();
        Assert.True(t.Hero.DashTime > 0f && !t.Hero.Strike.Forging);
        t.World.Command = default;
        for (var i = 0; i < 60 && t.Hero.DashTime > 0f; i++) t.Step();
        var mana = t.Hero.Mana;
        for (var i = 0; i < 30 && !HeroStrike.OnBeat(t.World); i++) t.Step();
        Tap(t);
        for (var i = 0; i < 30 && t.Hero.Strike.Step == 0; i++) t.Step();
        Assert.Equal(1, t.Hero.Strike.Step);
        Assert.InRange((t.World.Tick - began) * World.Dt, HeroStrike.Draw - 2f * World.Dt, HeroStrike.Draw + 4f * World.Dt);
        Assert.Equal(1, Cues(t, CueKind.StrikeReady));
        Assert.True(t.Hero.Mana >= mana);
    }

    /// <summary>보스는 얼지 않고 느려지기만 한다. 세 번째 타에 언 적보다 약하게 터진다.</summary>
    [Theory]
    [InlineData(DefRank.Miniboss)]
    [InlineData(DefRank.Boss)]
    public void Boss_IsOnlySlowed_AndExplodesWeaklyOnTheThird(DefRank rank)
    {
        var t = Setup();
        var stats = Stats(t);
        var boss = Foe(t, 60f);
        boss.Def = boss.Def with { Rank = rank };
        for (var i = 0; i < 2; i++) Swing(t);
        Assert.Equal(0f, boss.FrozenTime);
        Assert.True(boss.SlowTime > 0f);
        Assert.Equal(0, Cues(t, CueKind.StrikeBurst));
        var before = boss.Hp;
        Swing(t);
        Assert.Equal(1, Cues(t, CueKind.StrikeBurst));
        Assert.Equal("chilled", t.World.Presentation.Cues.AsSpan().ToArray().Single(c => c.Kind == CueKind.StrikeBurst).Pattern);
        var mul = HeroStrike.Of(3).DamageMul;
        Assert.Equal(MathF.Round(stats.Damage * mul) + MathF.Round(stats.BurstDamage * mul * HeroStrike.ChilledDamage), before - boss.Hp, 2f);
        var fx = Assert.Single(t.World.Presentation.Effects.AsSpan().ToArray(), f => f.Def.Id == "fx_freezing_strike");
        Assert.Equal(stats.BurstRadius * HeroStrike.ChilledRadius, fx.Radius, 2);
    }

    [Fact]
    public void Blast_FollowsHowColdTheFoeIs()
    {
        var t = Setup();
        var foe = Foe(t, 60f);
        for (var step = 1; step <= HeroStrike.Swings; step++) Assert.Equal(0f, HeroStrike.Blast(foe, step));
        foe.SlowTime = 1f;
        Assert.Equal(0f, HeroStrike.Blast(foe, 1));
        Assert.Equal(0f, HeroStrike.Blast(foe, 2));
        Assert.Equal(HeroStrike.ChilledDamage, HeroStrike.Blast(foe, 3));
        foe.FrozenTime = 1f;
        for (var step = 1; step <= HeroStrike.Swings; step++) Assert.Equal(1f, HeroStrike.Blast(foe, step));
    }

    /// <summary>느려진 적의 약한 폭발에 먼저 휩쓸려도 언 적의 폭발을 다 맞는다. 합쳐서 센 폭발 한 번만큼이다.</summary>
    [Theory]
    [InlineData(12f)]
    [InlineData(-12f)]     // 칼이 도는 쪽을 뒤집어 어느 쪽이 먼저 터져도 같다
    public void WeakBlast_DoesNotTakeAwayTheStrongOne(float side)
    {
        var t = Setup();
        for (var i = 0; i < 2; i++) Swing(t);
        var stats = Stats(t);
        Enemy slowed = Foe(t, 60f, side), frozen = Foe(t, 60f, -side);
        slowed.SlowTime = 5f;
        frozen.FrozenTime = frozen.StunTime = 5f;
        Swing(t);
        var mul = HeroStrike.Of(3).DamageMul;
        Assert.Equal(stats.Damage * mul + stats.BurstDamage * mul, 1e6f - slowed.Hp, 2f);
        Assert.Equal((stats.Damage * mul + stats.BurstDamage * mul) * 1.25f, 1e6f - frozen.Hp, 3f);
    }

    [Fact]
    public void Replacing_TheSpell_PutsTheSwordAway()
    {
        var t = Setup();
        Swing(t);
        Assert.Contains("얼음 검", string.Join("\n", SkillInfo.Weapon(t.World, 0)!.Lines));
        HeroStrike.Drop(t.World, t.Hero);
        Assert.Equal(-1, HeroStrike.HeldSlot(t.Hero));
        Assert.Equal(0, t.Hero.Strike.Step);
    }
}
