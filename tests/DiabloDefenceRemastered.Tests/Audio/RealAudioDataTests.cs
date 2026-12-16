using System.Text.Json;
using DiabloDefenceRemastered.Core.Audio;
using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Audio;

/// <summary>
/// 실제 <c>Data/audio/*.json</c>·<c>Data/rules/audio.json</c>(WP8). WP7 로더 전이라 형으로 엄격하게 읽고(모르는 속성 오류) 실제 그림 묶음과 함께
/// 검사기를 돌린다. 아직 이 저장소에 없는 종류(무기·투사체·이펙트·획득물·직업·보상·스테이지 — 다른 묶음이 같은 때 쓴다)를 가리키는 줄은
/// "대상 없음" 오류로 나오므로 그 목록을 따로 굳혀 둔다 — 합친 뒤에는 실제 데이터 엄격 시험(10.1 <c>Data</c> 실제, WP6)이 오류 0 을 본다.
/// </summary>
public class RealAudioDataTests
{
    private static GameDefs RealAudioDefs()
    {
        var bindings = RealData.Read("audio/bindings.json")["sound_bindings"]!.Deserialize<SoundBindingsDef>(TestJson.Options)!;
        var rules = RealData.Read("rules/audio.json")["rules"]!["audio"]!.Deserialize<AudioRulesDef>(TestJson.Options)!;
        var sprites = new List<SpriteDef>();
        var sets = new List<SpriteSetDef>();
        // 일반 적·보스 재작화 묶음도 기존 소리를 이어받는다.
        foreach (var f in new[] { "sprites/monsters.json", "sprites/hero.json", "sprites/monster_remaster.json", "sprites/boss_remaster.json" })
        {
            sprites.AddRange(RealData.Kind<SpriteDef>(f, "sprites"));
            sets.AddRange(RealData.Kind<SpriteSetDef>(f, "sprite_sets"));
        }
        return new GameDefs
        {
            Rules = new RulesDef { Audio = rules },
            Sprites = new DefTable<SpriteDef>(sprites),
            SpriteSets = new DefTable<SpriteSetDef>(sets),
            Sounds = new DefTable<SoundDef>(RealData.Kind<SoundDef>("audio/sounds.json", "sounds")),
            Music = new DefTable<MusicDef>(RealData.Kind<MusicDef>("audio/sounds.json", "music")),
            SoundBindings = bindings,
        };
    }

    [Fact]
    public void Rules_AreSection615Values()
    {
        Assert.Equal(["audio"], RealData.Read("rules/audio.json")["rules"]!.AsObject().Select(p => p.Key));
        var real = RealAudioDefs().Rules.Audio!;
        var expected = AudioTestDefs.Rules();
        Assert.Equal(expected with { Categories = [] }, real with { Categories = [], Defaults = expected.Defaults, VoiceDuck = expected.VoiceDuck, MonsterDeath = expected.MonsterDeath });
        Assert.Equal(expected.Categories, real.Categories);
        Assert.Equal(expected.MonsterDeath, real.MonsterDeath);
        Assert.Equal(new VolumeDefaultsDef { Master = 0.8f, Sfx = 0.8f, Music = 0.6f }, real.Defaults);
        Assert.Equal(new VoiceDuckDef { To = 0.5f, Time = 2f }, real.VoiceDuck);
        Assert.Equal((0.5f, 0.5f), (real.MusicFade, real.PauseMusic));
        // 우선순위 = 기획 12.7 순서
        Assert.Equal(["boss_voice", "hero", "ui", "boss", "weapon_fire", "weapon_hit", "monster", "monster_hit", "pickup", "ambient"],
            real.Categories.Select(c => c.Id));
    }

    /// <summary>
    /// 2026-11-29 "메테오가 바닥에 떨어졌을 때 소리가 없음"·"박력 있게": 낙하음은 앞 1.8초를 건너뛰어 최고조 끝이 착지(1.2초)와 맞고,
    /// 두 소리 모두 기본 설정(0.8 × 0.8)에서 재생 음량 상한 1 에 닿으며, 충돌음은 낮게(0.85).
    /// </summary>
    [Fact]
    public void Meteor_LaunchTrimmedToLanding_LoudAndDeep()
    {
        var defs = RealAudioDefs();
        var launch = defs.Sounds.Get("snd_d2_meteor");
        var impact = defs.Sounds.Get("snd_d2_meteor_impact");
        Assert.Equal(1.8f, launch.Start);
        Assert.Equal(0.85f, impact.Pitch);
        var d = defs.Rules.Audio!.Defaults!;
        float Played(SoundDef s) => defs.Rules.Audio.Categories.First(c => c.Id == s.Category).Volume * s.Volume * d.Master * d.Sfx;
        Assert.True(Played(launch) >= 1f, $"{Played(launch)}");
        Assert.True(Played(impact) >= 1f, $"{Played(impact)}");
    }

    [Fact]
    public void RotGlob_LandingUsesThreeSplashVariantsAndLimitsTheVolley()
    {
        var defs = RealAudioDefs();
        var splash = defs.Sounds.Get(defs.SoundBindings.Effects["fx_poison_pool"].Id);
        Assert.Equal(Enumerable.Range(1, 3).Select(i => $"own/sound/acid_land{i}.wav"), splash.Files);
        Assert.Equal(3, splash.MaxInstances);
        Assert.Equal(0.08f, splash.MinInterval);
    }

    [Fact]
    public void Validator_OnlyMissingTargetsOfKindsNotYetInRepo()
    {
        var defs = RealAudioDefs();
        var ctx = new ValidationContext { Defs = defs };
        new AudioDataValidator().Validate(defs, ctx);

        // 다른 묶음이 정의를 넣으면 사라질 오류(합친 뒤 실제 데이터 시험이 0 을 본다). 이 목록 = 다른 묶음에 넘길 ID
        string[] pending =
        [
            "$.sound_bindings.effects.fx_ash_rain_burst",
            "$.sound_bindings.effects.fx_bolt_hit", "$.sound_bindings.effects.fx_burning_dead_burst", "$.sound_bindings.effects.fx_electrocute", "$.sound_bindings.effects.fx_fire_explosion", "$.sound_bindings.effects.fx_fireball_explosion", "$.sound_bindings.effects.fx_lightning_arc_hit", "$.sound_bindings.effects.fx_meteor_explode", "$.sound_bindings.effects.fx_poison_pool", "$.sound_bindings.effects.fx_portal_red", "$.sound_bindings.effects.fx_thunder_strike", "$.sound_bindings.effects.fx_whirl_burst",
            "$.sound_bindings.enemies.skeleton_king",
            "$.sound_bindings.hazard_loops.fx_fire_wall", "$.sound_bindings.hazard_loops.fx_meteor_fire",
            "$.sound_bindings.hero.sorcerer",
            "$.sound_bindings.music.stage_cathedral",
            "$.sound_bindings.pickups.gem_blue", "$.sound_bindings.pickups.gem_green", "$.sound_bindings.pickups.gem_red",
            "$.sound_bindings.pickups.gold", "$.sound_bindings.pickups.healing_potion",
            "$.sound_bindings.projectiles.pj_ash_arrow", "$.sound_bindings.projectiles.pj_boss_fireball", "$.sound_bindings.projectiles.pj_enemy_arrow",
            "$.sound_bindings.projectiles.pj_fire_arrow", "$.sound_bindings.projectiles.pj_sk_orb", "$.sound_bindings.projectiles.pj_sk_orb_big",
            "$.sound_bindings.rewards.reward_chest", "$.sound_bindings.rewards.reward_elixir",
            "$.sound_bindings.rewards.reward_peddler", "$.sound_bindings.rewards.reward_tome",
            "$.sound_bindings.weapons.amplify_damage", "$.sound_bindings.weapons.arcane_orbit", "$.sound_bindings.weapons.blessed_hammer", "$.sound_bindings.weapons.blizzard", "$.sound_bindings.weapons.blood_star", "$.sound_bindings.weapons.bone_spear", "$.sound_bindings.weapons.bone_spirit", "$.sound_bindings.weapons.chain_lightning", "$.sound_bindings.weapons.charged_bolt", "$.sound_bindings.weapons.corpse_explosion", "$.sound_bindings.weapons.cyclone_armor", "$.sound_bindings.weapons.decrepify",
            "$.sound_bindings.weapons.fire_wall", "$.sound_bindings.weapons.fireball", "$.sound_bindings.weapons.firebolt", "$.sound_bindings.weapons.flame_wave", "$.sound_bindings.weapons.frost_nova", "$.sound_bindings.weapons.frozen_orb", "$.sound_bindings.weapons.glacial_spike", "$.sound_bindings.weapons.golem",
            "$.sound_bindings.weapons.hurricane", "$.sound_bindings.weapons.hydra", "$.sound_bindings.weapons.ice_blast", "$.sound_bindings.weapons.ice_bolt", "$.sound_bindings.weapons.inferno",
            "$.sound_bindings.weapons.lightning", "$.sound_bindings.weapons.lightning_wall", "$.sound_bindings.weapons.lower_resist", "$.sound_bindings.weapons.meteor", "$.sound_bindings.weapons.nova", "$.sound_bindings.weapons.poison_explosion", "$.sound_bindings.weapons.poison_nova",
            "$.sound_bindings.weapons.stone_curse", "$.sound_bindings.weapons.teeth", "$.sound_bindings.weapons.teleport", "$.sound_bindings.weapons.thunder_storm", "$.sound_bindings.weapons.tornado", "$.sound_bindings.weapons.twister", "$.sound_bindings.weapons.vortex", "$.sound_bindings.weapons.weaken",
        ];
        Assert.All(ctx.Errors, e => Assert.Equal(DataSeverity.Error, e.Severity));
        Assert.All(ctx.Errors, e => Assert.EndsWith("가 없다", e.Message));
        Assert.Equal(pending, ctx.Errors.Select(e => e.JsonPath).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Sounds_AllUsed_EveryMonsterSetBound_FilesFollowImportNames()
    {
        var defs = RealAudioDefs();
        var b = defs.SoundBindings;
        var used = new HashSet<string>(StringComparer.Ordinal);
        void Use(DefRef<SoundDef>? r) { if (r is not null) used.Add(r.Id); }
        foreach (var v in b.Weapons.Values.Concat(b.Projectiles.Values)) { Use(v.Fire); Use(v.Loop); }   // loop = 채널 무기 반복(2026-12-02 인페르노)
        foreach (var v in b.Effects.Values.Concat(b.HazardLoops.Values).Concat(b.Ui.Values)) Use(v);
        foreach (var v in b.SpriteSets.Values) { Use(v.Attack); Use(v.Hit); Use(v.Death); Use(v.Special); }
        foreach (var v in b.Enemies.Values) { Use(v.Attack); Use(v.Hit); Use(v.Death); Use(v.Special); Use(v.Voice); Use(v.PhaseVoice); }
        foreach (var v in b.Pickups.Values) { Use(v.Collect); Use(v.Drop); }
        foreach (var v in b.Hero.Values) { Use(v.Hurt); Use(v.Death); }
        foreach (var v in b.Rewards.Values) { Use(v.Collect); Use(v.Open); }
        Assert.DoesNotContain(defs.Sounds.All, s => !used.Contains(s.Id));
        Assert.DoesNotContain(defs.Music.All, m => !b.Music.Values.Any(r => r.Id == m.Id));

        // 주인공 그림 묶음(set_sorcerer)은 hero.<직업> 이 맡는다 — 몬스터 묶음은 모두 소리 연결이 있다(소리 없는 적 경고 0).
        // 주인공 겉모습 묶음(set_sorcerer_<키> — 그림만 바뀜)·상인 묶음(set_towner_* — 인사 대사는 rewards.<상인 보상>)도 몬스터 묶음이 아니다(단계 2 wp5 이음새).
        // 이 시험의 정의는 소리·그림만 읽어(직업·상인 정의 없음) 이름으로 거른다
        static bool NotMonster(string id) => id == "set_sorcerer" || id.StartsWith("set_sorcerer_", StringComparison.Ordinal) || id.StartsWith("set_towner_", StringComparison.Ordinal);
        foreach (var set in defs.SpriteSets.All.Where(s => !NotMonster(s.Id)))
        {
            Assert.True(b.SpriteSets.TryGetValue(set.Id, out var u), set.Id);
            Assert.NotNull(u.Attack); Assert.NotNull(u.Hit); Assert.NotNull(u.Death);
        }

        // 몬스터 소리 파일 = 디아2 가져오기 출력 d2/sound/…(2026-12-06 사용자 "디아2 사운드로 대체할 수 있는 건 다" — 그전엔 그림 묶음과 같은 원작 폴더 d1/sound/monsters/<폴더>/)
        // 보스 전용 재작화 묶음(set_*_remaster — 2026-11-25)은 그림만 새것이고 소리는 원작 묶음 것을 그대로 쓴다: 그 소리를 원작 묶음 하나가 같이 쓰면 된다
        static bool Remaster(string id) => id.EndsWith("_remaster", StringComparison.Ordinal);
        foreach (var (setId, u) in b.SpriteSets.Where(p => Remaster(p.Key)))
            foreach (var r in new[] { u.Attack, u.Hit, u.Death })
                Assert.Contains(b.SpriteSets, p => !Remaster(p.Key) && new[] { p.Value.Attack, p.Value.Hit, p.Value.Death }.Any(o => o?.Id == r!.Id));
        foreach (var (setId, u) in b.SpriteSets.Where(p => !Remaster(p.Key)))
            foreach (var r in new[] { u.Attack, u.Hit, u.Death, u.Special }.Where(r => r is not null))
                Assert.All(defs.Sounds.Get(r!.Id).Files, f =>
                    Assert.StartsWith(setId == "set_mourning_bride" ? "own/sound/bride_" : "d2/sound/", f));

        // 맞음 소리만 높낮이 흔들림(기획 12.7 "몬스터·무기 맞음 소리는 ±5%")
        foreach (var s in defs.Sounds.All)
            Assert.Equal(s.Category is "monster_hit" or "weapon_hit" ? 0.05f : 0f, s.PitchJitter);
    }

    [Theory]
    [InlineData(ArmorWeight.None, "light")]
    [InlineData(ArmorWeight.Light, "light")]
    [InlineData(ArmorWeight.Medium, "med")]
    [InlineData(ArmorWeight.Heavy, "heavy")]
    public void Footsteps_UseIndoorStoneByArmorAndSeparateSplash(ArmorWeight weight, string name)
    {
        var defs = RealAudioDefs();
        var ui = defs.SoundBindings.Ui;
        var stone = defs.Sounds.Get(ui[UiKeys.Step(weight)].Id);
        var water = defs.Sounds.Get(ui[UiKeys.StepWater].Id);
        Assert.Equal(Enumerable.Range(1, 4).Select(i => $"d2/sound/step_{name}{i}.wav"), stone.Files.Order());
        Assert.Equal(Enumerable.Range(1, 4).Select(i => $"own/sound/step_water{i}.wav"), water.Files.Order());
    }

    [Theory]
    [InlineData(CueKind.BossArrived, "own/sound/arken_arrival.wav", "내 백성에게 영생을 약속했노라.")]
    [InlineData(CueKind.BossPhase, "own/sound/arken_phase.wav", "보아라. 모두 내 안에 살아 있다!")]
    public void Arken_CueUsesItsOwnVoiceAndSubtitle(CueKind cue, string file, string subtitle)
    {
        var defs = RealAudioDefs();
        var boss = Sim.Wp4Data.Defs.Enemies.Get("skeleton_king");
        var router = new SoundRouter(defs);
        Assert.True(router.TryCue(new CueEvent(0, cue, Vector2.One, boss), null, out var request));
        Assert.Null(request.Pos);
        Assert.Equal("boss_voice", request.Def.Category);
        Assert.Equal(file, Assert.Single(request.Def.Files));
        Assert.Equal(subtitle, request.Def.Subtitles![file]);
        Assert.Contains(request.Def, AudioReach.Sounds(defs, null));
    }

    [Fact]
    public void Stage2_Bindings_MatchDesign()
    {
        var defs = RealAudioDefs();
        var b = defs.SoundBindings;
        string File(DefRef<SoundDef> r) => Assert.Single(defs.Sounds.Get(r.Id).Files);
        // 모르그의 상점 인사 세 개가 각각 한 번씩 후보에 들어간다.
        var greet = defs.Sounds.Get(b.Rewards["reward_peddler"].Open!.Id);
        Assert.Equal("ui", greet.Category);
        Assert.Equal(Enumerable.Range(1, 3).Select(i => $"own/sound/peddler_greet{i}.wav"), greet.Files.Order());
        Assert.NotNull(greet.Subtitles);
        Assert.Equal(greet.Files.Order(), greet.Subtitles.Keys.Order());
        Assert.Equal(3, greet.Subtitles.Values.Distinct().Count());
        // 2026-12-06 디아2 아이템·커서 소리로(사기 = 금화, 상자 → 책 = 아이템 떨어짐 flippy, 반지, 그 밖 장비 = 커서 집음)
        Assert.Equal("d2/sound/item_gold.wav", File(b.Ui[UiKeys.ShopBuy]));
        Assert.Equal("d2/sound/item_flippy.wav", File(b.Ui[UiKeys.ChestDrop]));
        Assert.Equal("d2/sound/item_ring.wav", File(b.Ui[UiKeys.EquipRing]));
        Assert.Equal("d2/sound/cursor_pickup.wav", File(b.Ui[UiKeys.EquipOther]));
        Assert.False(b.Ui.ContainsKey(UiKeys.PotionDenied));
        Assert.False(b.Ui.ContainsKey(UiKeys.ShopDenied));
        Assert.All(b.Ui.Keys, k => Assert.Contains(k, UiKeys.All));
        foreach (var set in new[] { "set_zombie", "set_skelbow", "set_skelsd", "set_sking" }) Assert.NotNull(b.SpriteSets[set].Special);
    }

    [Fact]
    public void Gem_And_HeroSounds_MatchDesign()
    {
        var defs = RealAudioDefs();
        var gem = defs.Sounds.Get("snd_gem");
        Assert.Equal((0.4f, (float?)0.06f, "pickup"), (gem.Volume, gem.MinInterval, gem.Category));
        var hurt = defs.Sounds.Get(defs.SoundBindings.Hero["sorcerer"].Hurt!.Id);
        // 2026-12-06 디아2 네크로맨서 맞음(약하게 둘·세게 하나)·죽음 — 남자 마법사라(그전엔 디아1 마법사 mage69·69b·71, 잠깐 디아2 소서리스)
        Assert.Equal(["d2/sound/necro_soft1.wav", "d2/sound/necro_soft3.wav", "d2/sound/necro_hard1.wav"], hurt.Files);
        Assert.Equal(["d2/sound/necro_death1.wav", "d2/sound/necro_death3.wav"], defs.Sounds.Get(defs.SoundBindings.Hero["sorcerer"].Death!.Id).Files);
        // 2026-11-15 포탈: 출구가 열리면 푸른 포탈 소리, 적 포탈은 다른 소리(사용자 결정 "빨간 포탈 파란포탈 소리 다르게")
        // 2026-12-02 "포탈 소리 디아2 소리로": 디아2 타운 포탈 열림(portalopen)·들어감(portalenter — 닫힘), 붉은 적 포탈은 같은 소리를 낮게(음높이로 다름)
        var blue = defs.Sounds.Get(defs.SoundBindings.Ui["door_open"].Id);
        Assert.Equal("d2/sound/portalopen.wav", Assert.Single(blue.Files));
        var red = defs.Sounds.Get(defs.SoundBindings.Effects["fx_portal_red"].Id);
        Assert.Equal("d2/sound/portalopen.wav", Assert.Single(red.Files));
        Assert.True(red.Pitch < blue.Pitch);
        Assert.True(red.Offscreen);
        Assert.Equal("d2/sound/portalenter.wav", Assert.Single(defs.Sounds.Get(defs.SoundBindings.Ui[UiKeys.PortalClose].Id).Files));
        Assert.Equal("d2/sound/portalenter.wav", Assert.Single(defs.Sounds.Get(defs.SoundBindings.Ui[UiKeys.PortalRedClose].Id).Files));
        Assert.False(defs.SoundBindings.Ui.ContainsKey("room_clear"));   // 기획 12.7 v0.8: 방 정리는 소리 없이
        Assert.Equal("snd_invpot", defs.SoundBindings.Ui["potion_drink"].Id);   // v0.9.1 물약 마심 = 물약 소리(v0.8 belt_potion)
    }

    /// <summary>디아2 소리 길이 색인(2026-11-18): 가져온 자원이 있으면 정의가 쓰는 <c>d2/sound/</c> 파일이 모두 색인에 있다(없으면 1틱으로 세어 겹침 제한이 무너짐).</summary>
    [Fact]
    public void D2SoundIndex_CoversEveryD2SoundFile()
    {
        var path = Path.Combine(RealData.RepoRoot(), "src", "DiabloDefenceRemastered", "Assets", Core.Assets.AssetFormat.D2SoundIndexPath);
        if (!File.Exists(path)) return;   // 가져오기 전(디아2 MPQ 없는 PC)
        var index = Core.Assets.SoundIndex.Read(path);
        Assert.Empty(index.Validate());
        var used = RealAudioDefs().Sounds.All.SelectMany(s => s.Files).Where(f => f.StartsWith(Core.Assets.AssetFormat.D2SoundPrefix, StringComparison.Ordinal)).Distinct().ToList();
        Assert.NotEmpty(used);
        Assert.All(used, f => Assert.True(index.TryGet(f, out var info) && info.Samples > 0, $"{f} 가 디아2 소리 색인에 없다"));
    }
}
