using DiabloDefenceRemastered.Core.Assets;
using DiabloDefenceRemastered.Core.Audio;
using DiabloDefenceRemastered.Core.Modules;
using DiabloDefenceRemastered.Core.Sim.Heroes;
using DiabloDefenceRemastered.Core.Sim.Weapons;
using DiabloDefenceRemastered.Tests.Art;
using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Audio;

public sealed class HeroSoundsTests
{
    private sealed class Sink : ISoundSink
    {
        public readonly List<SoundPlay> Plays = [];
        public void Play(in SoundPlay play) => Plays.Add(play);
        public void StartLoop(SoundDef sound) { }
        public void StopLoop(SoundDef sound) { }
    }

    private readonly World _w;
    private readonly Sink _sink = new();
    private readonly SoundPipeline _audio;

    public HeroSoundsTests()
    {
        var defs = RealArtDefs.Defs;
        _w = new RunSession(defs, GameModules.CreateContext(), new RunStart(7,
            defs.Stages.Get("stage_cathedral"), defs.HeroClasses.Get("sorcerer"), RunOptions.Default, 0)).World;
        _w.Presentation.Clear();
        var index = SoundIndex.Read(Path.Combine(RealData.RepoRoot(), "src", "DiabloDefenceRemastered", "OwnAssets", "sound", "effects.json"));
        _audio = new SoundPipeline(defs, defs.Rules.Audio!, new SoundIndexDurations(index), 7, false, _sink);
        _audio.Attach();
    }

    private void Step()
    {
        _audio.Consume(_w.Presentation, _w, _w.Tick);
        _w.Presentation.Clear();
        _w.Tick++;
    }

    [Fact]
    public void BloodOath_ChargesOnCollectionThenTurnsPagesWhenOpened()
    {
        var reward = _w.Defs.Rewards.Get("shrine_fascinating");
        _w.Presentation.Cue(new CueEvent(0, CueKind.RewardCollected, _w.Hero.Pos, reward));
        Step();
        Assert.True(_audio.PlayUi("rewards.shrine_fascinating.open", 12, _w.ViewRect));
        Assert.Equal(["snd_oath_paid", "snd_oath_pages"], _sink.Plays.Select(p => p.Def.Id));
        Assert.Equal(0, _audio.Counts.MissingLength);
    }

    [Fact]
    public void DoubleAffix_ChangesPurchaseButKeepsEquipmentSound()
    {
        var item = _w.Defs.ItemBases.All.First();
        var normal = new CueEvent(0, CueKind.ShopBuy, _w.Hero.Pos, item);
        var fine = normal with { Pattern = "double_affix" };
        Assert.True(_audio.Router.TryCue(normal, _w, out var gold));
        Assert.True(_audio.Router.TryCue(fine, _w, out var chime));
        Assert.Equal(("snd_shop_gold", "snd_fine_equip"), (gold.Def.Id, chime.Def.Id));
        Assert.True(_audio.Router.TryEquip(normal, out var equip));
        Assert.True(_audio.Router.TryEquip(fine, out var special));
        Assert.Same(equip.Def, special.Def);
    }

    [Fact]
    public void HeldSpell_OnlySoundsOnceUntilReleased()
    {
        var weapons = new WeaponsSystem();
        _w.Hero.Weapons[0] = new WeaponSlot { Def = _w.Defs.Weapons.Get("firebolt"), Level = 1 };
        for (int t = 0; t < 105; t++)
        {
            _w.Command = t == 100 ? default : new PlayerCommand(default, CommandButtons.Spell1);
            _w.Hero.Mana = 0;
            weapons.Tick(_w);
            Step();
        }
        Assert.Equal(2, _sink.Plays.Count(p => p.Def.Id == "snd_mana_short"));
    }

    [Fact]
    public void Dash_OnlyExhaustionAndNormalLandingMakeExtraSounds()
    {
        var denied = new CueEvent(0, CueKind.BlinkDenied, _w.Hero.Pos, null);
        HeroBlink.Fill(_w);
        Assert.False(_audio.Router.TryCue(denied, _w, out _));
        _w.Hero.Stamina = 0;
        _w.Command = new PlayerCommand(Vector2.UnitX, CommandButtons.Blink);
        HeroBlink.Step(_w);
        Step();
        _w.Command = default;
        _w.Hero.DashTime = World.Dt;
        HeroBlink.Step(_w);
        Step();
        Step();
        Assert.Single(_sink.Plays, p => p.Def.Id == "snd_dash_tired");
        Assert.Single(_sink.Plays, p => p.Def.Id == "snd_dash_land");
    }

    [Fact]
    public void DirectCrit_UsesOneStrongestImpactAndIgnoresBurns()
    {
        var hit = new DamageNumber(0, default, _w.Hero.Pos, 32, true, false);
        _w.Presentation.Damage(hit);
        Step();
        Assert.Empty(_sink.Plays);
        var direct = hit with { Impact = new HitImpact(Vector2.UnitX, 60, 16, Element.Fire, true) };
        _w.Presentation.Damage(direct with { GuardBreak = true });
        Step();
        Assert.Empty(_sink.Plays);
        _w.Presentation.Damage(direct);
        _w.Presentation.Damage(direct with { Value = 90, Pos = hit.Pos + Vector2.UnitX });
        Step();
        Assert.Equal(hit.Pos + Vector2.UnitX, Assert.Single(_sink.Plays, p => p.Def.Id == "snd_critical_hit").Pos);
    }

    [Fact]
    public void Signals_KeepTheirOwnRecordings_AndOnlyKnightTellsDuckTheMix()
    {
        var sounds = _w.Defs.Sounds;
        Assert.Empty(sounds.Get("snd_critical_hit").Files.Intersect(sounds.Get("snd_guard_break").Files));
        Assert.Equal(["snd_knight_drag", "snd_knight_ready", "snd_knight_stir", "snd_knight_swell", "snd_knight_swell_next"],
            sounds.All.Where(s => s.Alert && s.Id.StartsWith("snd_knight_", StringComparison.Ordinal)).Select(s => s.Id).Order(StringComparer.Ordinal));
    }

    /// <summary>신음은 1초에 한 번뿐이다. 그 사이에 맞은 것도 몸통 충격음으로 알 수 있어야 하고, 화상 같은 지속 피해에는 나지 않는다.</summary>
    [Fact]
    public void EveryDirectHit_LandsOnTheBodyAndBrieflyClearsTheMix()
    {
        _w.Hero.MaxHp = _w.Hero.Hp = 100;
        var burn = new DamageNumber(0, EntityId.Hero, _w.Hero.Pos, 5, false, true);
        _w.Presentation.Damage(burn);
        Step();
        Assert.Empty(_sink.Plays);
        var hit = burn with { Impact = new HitImpact(Vector2.UnitX, 60, 16, Element.Magic, true) };
        for (int i = 0; i < 3; i++)
        {
            _w.Presentation.Damage(hit);
            for (int t = 0; t < 18; t++) Step();
        }
        var plays = _sink.Plays.Where(p => p.Def.Id == "snd_body_hit").ToList();
        Assert.Equal(3, plays.Count);
        for (int i = 1; i < plays.Count; i++) Assert.NotEqual(plays[i - 1].File, plays[i].File);
    }

    [Fact]
    public void HeavyHit_DelaysLowPulseAndHealingStopsIt()
    {
        _w.Hero.MaxHp = 100;
        _w.Hero.Hp = 20;
        var hit = new DamageNumber(0, EntityId.Hero, _w.Hero.Pos, 14, false, true)
            { Impact = new HitImpact(Vector2.UnitX, 60, 16, Element.Magic, true) };
        _w.Hero.Hp = 21;
        _w.Presentation.Damage(hit);
        Step();
        Assert.Equal("snd_body_hit", Assert.Single(_sink.Plays).Def.Id);
        _w.Hero.Hp = 20;
        _w.Presentation.Damage(hit with { Value = 15 });
        for (int t = 0; t < 80; t++) Step();
        _w.Hero.Hp = 21;
        for (int t = 0; t < 180; t++) Step();
        var impact = Assert.Single(_sink.Plays, p => p.Def.Id == "snd_heavy_hit");
        var pulse = Assert.Single(_sink.Plays, p => p.Def.Id == "snd_low_pulse");
        Assert.Equal(World.TicksPerSecond / 2, pulse.StartTick - impact.StartTick);
    }
}
