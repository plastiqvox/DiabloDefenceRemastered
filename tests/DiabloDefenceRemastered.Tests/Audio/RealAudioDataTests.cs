using System.Text.Json;
using DiabloDefenceRemastered.Core.Assets;
using DiabloDefenceRemastered.Core.Audio;
using DiabloDefenceRemastered.Core.Modules;
using DiabloDefenceRemastered.Tests.Art;
using DiabloDefenceRemastered.Tests.Data;
using DiabloDefenceRemastered.Tests.Enemies;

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
        foreach (var f in new[] { "sprites/monsters.json", "sprites/hero.json", "sprites/monster_remaster.json", "sprites/boss_remaster.json", "sprites/pilgrim.json" })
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
    public void MixYields_KeepDialogueFirst_AndHitsLast()
    {
        var rules = RealAudioDefs().Rules.Audio!;
        float Yield(string id) => rules.Categories.Single(c => c.Id == id).Yield;
        Assert.Equal(0f, Yield("boss_voice"));
        Assert.True(Yield("hero") < Yield("boss") && Yield("boss") < Yield("weapon_fire"));
        Assert.True(Yield("weapon_fire") < Yield("weapon_hit") && Yield("weapon_hit") <= Yield("monster_hit"));
        Assert.True(rules.Mix.MusicYield < Yield("weapon_fire"));
    }

    [Fact]
    public void ReverbSends_KeepSpeechAndMenusDry()
    {
        var defs = RealAudioDefs();
        float Send(string id) => defs.Rules.Audio!.Categories.Single(c => c.Id == id).Send;
        Assert.Equal(0f, Send("boss_voice"));
        Assert.Equal(0f, Send("ui"));
        Assert.True(Send("monster") > 0f && Send("weapon_hit") > 0f && Send("weapon_fire") < Send("weapon_hit"));
        // 설정의 대사 음량은 자막이 있는 말소리 전부에 걸린다(보스와 상인 인사)
        Assert.All(defs.Sounds.All.Where(s => s.Category == "boss_voice"), s => Assert.True(s.Spoken, s.Id));
        Assert.True(defs.Sounds.Get("snd_peddler_greet").Spoken);
        Assert.False(defs.Sounds.Get("snd_d2_bfire").Spoken);
    }

    [Fact]
    public void Rules_AreSection615Values()
    {
        Assert.Equal(["audio"], RealData.Read("rules/audio.json")["rules"]!.AsObject().Select(p => p.Key));
        var real = RealAudioDefs().Rules.Audio!;
        var expected = AudioTestDefs.Rules();
        // 난전에서 신음과 뼈 소리가 이어지지 않게 첫 사양(0.08초·네 자리·0.1초)보다 성기게 낸다.
        Assert.Equal(expected with { Categories = [], MonsterHitInterval = .12f, Crowd = new CrowdAudioDef { Step = .11f } },
            real with { Categories = [], Defaults = expected.Defaults, VoiceDuck = expected.VoiceDuck, MonsterDeath = expected.MonsterDeath });
        Assert.Equal(expected.Categories, real.Categories.Select(c => c with { Yield = 1f, Send = 0f }));   // 양보·울림 값은 MixYields_…·ReverbSends_… 가 본다
        Assert.Equal(new MonsterDeathAudioDef { Voices = 3, SameKindInterval = .16f }, real.MonsterDeath);
        Assert.Equal(new VolumeDefaultsDef { Master = 0.8f, Sfx = 0.8f, Music = 0.6f, Voice = 0.8f }, real.Defaults);
        Assert.Equal(new VoiceDuckDef { To = 0.5f, Time = 2f }, real.VoiceDuck);
        Assert.Equal((0.5f, 0.5f), (real.MusicFade, real.PauseMusic));
        // 우선순위 = 기획 12.7 순서
        Assert.Equal(["boss_voice", "hero", "ui", "boss", "weapon_fire", "weapon_hit", "monster", "monster_hit", "pickup", "ambient"],
            real.Categories.Select(c => c.Id));
    }

    /// <summary>
    /// 2026-11-29 "메테오가 바닥에 떨어졌을 때 소리가 없음"·"박력 있게": 낙하음을 처음부터 재생하고,
    /// 두 소리 모두 기본 설정(0.8 × 0.8)에서 재생 음량 상한 1 에 닿으며, 충돌음은 낮게(0.85).
    /// </summary>
    [Fact]
    public void Meteor_LaunchPlaysFromStart_LoudAndDeep()
    {
        var defs = RealAudioDefs();
        var launch = defs.Sounds.Get("snd_d2_meteor");
        var impact = defs.Sounds.Get("snd_d2_meteor_impact");
        Assert.Equal(0f, launch.Start);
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
        var brew = defs.Sounds.Get(defs.SoundBindings.HazardLoops["fx_poison_pool"].Id);
        Assert.Equal("snd_venom_brew", brew.Id);
        Assert.True(brew.Loop);
        Assert.True(brew.HearRadius > 0 && brew.HazardFadeOut > 0);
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
            "$.sound_bindings.effects.fx_ash_impact",
            "$.sound_bindings.effects.fx_ash_rain_burst",
            "$.sound_bindings.effects.fx_axe_chop", "$.sound_bindings.effects.fx_ball_burst",
            "$.sound_bindings.effects.fx_bolt_hit", "$.sound_bindings.effects.fx_burning_dead_burst", "$.sound_bindings.effects.fx_electrocute", "$.sound_bindings.effects.fx_ember_wake", "$.sound_bindings.effects.fx_fire_explosion", "$.sound_bindings.effects.fx_fireball_explosion", "$.sound_bindings.effects.fx_firebolt_hit", "$.sound_bindings.effects.fx_grave_earth", "$.sound_bindings.effects.fx_grave_fissure", "$.sound_bindings.effects.fx_grave_skull", "$.sound_bindings.effects.fx_lightning_arc_hit", "$.sound_bindings.effects.fx_meteor_explode", "$.sound_bindings.effects.fx_morden_slam", "$.sound_bindings.effects.fx_poison_pool", "$.sound_bindings.effects.fx_portal_red", "$.sound_bindings.effects.fx_royal_judgment", "$.sound_bindings.effects.fx_royal_sentence", "$.sound_bindings.effects.fx_soul_impact", "$.sound_bindings.effects.fx_staff_slam", "$.sound_bindings.effects.fx_thunder_strike", "$.sound_bindings.effects.fx_venom_crush", "$.sound_bindings.effects.fx_whirl_burst",
            "$.sound_bindings.enemies.blackash", "$.sound_bindings.enemies.rotfeast", "$.sound_bindings.enemies.skeleton_king",
            "$.sound_bindings.hazard_loops.fx_blizzard", "$.sound_bindings.hazard_loops.fx_fire_wall", "$.sound_bindings.hazard_loops.fx_meteor_fire", "$.sound_bindings.hazard_loops.fx_poison_pool",
            "$.sound_bindings.hero.sorcerer",
            "$.sound_bindings.music.stage_cathedral",
            "$.sound_bindings.music.stage_shrine",
            "$.sound_bindings.pickups.elite_chest", "$.sound_bindings.pickups.gem_blue", "$.sound_bindings.pickups.gem_green", "$.sound_bindings.pickups.gem_red",
            "$.sound_bindings.pickups.gold", "$.sound_bindings.pickups.healing_potion",
            "$.sound_bindings.pickups.mana_potion", "$.sound_bindings.pickups.obj_elixir", "$.sound_bindings.pickups.obj_shrine_fascinating", "$.sound_bindings.pickups.obj_tome", "$.sound_bindings.pickups.rejuv_potion",
            "$.sound_bindings.projectiles.pj_ash_arrow", "$.sound_bindings.projectiles.pj_ash_lance", "$.sound_bindings.projectiles.pj_boss_fireball", "$.sound_bindings.projectiles.pj_enemy_arrow",
            "$.sound_bindings.projectiles.pj_fire_arrow",
            "$.sound_bindings.projectiles.pj_frost_nova", "$.sound_bindings.projectiles.pj_frozen_bolt", "$.sound_bindings.projectiles.pj_frozen_orb",
            "$.sound_bindings.projectiles.pj_glacial_spike", "$.sound_bindings.projectiles.pj_ice_blast", "$.sound_bindings.projectiles.pj_ice_bolt", "$.sound_bindings.projectiles.pj_larva_spit", "$.sound_bindings.projectiles.pj_pilgrim_fire", "$.sound_bindings.projectiles.pj_pilgrim_ice", "$.sound_bindings.projectiles.pj_rot_glob", "$.sound_bindings.projectiles.pj_rot_shot", "$.sound_bindings.projectiles.pj_royal_rift", "$.sound_bindings.projectiles.pj_royal_ring", "$.sound_bindings.projectiles.pj_royal_slash", "$.sound_bindings.projectiles.pj_sentry_bolt", "$.sound_bindings.projectiles.pj_sk_orb", "$.sound_bindings.projectiles.pj_sk_orb_big",
            "$.sound_bindings.rewards.reward_chest", "$.sound_bindings.rewards.reward_elixir",
            "$.sound_bindings.rewards.reward_peddler", "$.sound_bindings.rewards.reward_tome",
            "$.sound_bindings.rewards.shrine_fascinating",
            "$.sound_bindings.weapons.amplify_damage", "$.sound_bindings.weapons.arcane_orbit", "$.sound_bindings.weapons.ball_lightning", "$.sound_bindings.weapons.blessed_hammer", "$.sound_bindings.weapons.blizzard", "$.sound_bindings.weapons.blood_star", "$.sound_bindings.weapons.bone_spear", "$.sound_bindings.weapons.bone_spirit", "$.sound_bindings.weapons.chain_lightning", "$.sound_bindings.weapons.charged_bolt", "$.sound_bindings.weapons.corpse_explosion", "$.sound_bindings.weapons.cyclone_armor", "$.sound_bindings.weapons.decrepify",
            "$.sound_bindings.weapons.fire_wall", "$.sound_bindings.weapons.fireball", "$.sound_bindings.weapons.firebolt", "$.sound_bindings.weapons.flame_wave", "$.sound_bindings.weapons.freezing_strike", "$.sound_bindings.weapons.frost_nova", "$.sound_bindings.weapons.frost_shield", "$.sound_bindings.weapons.frozen_orb", "$.sound_bindings.weapons.glacial_spike", "$.sound_bindings.weapons.golem",
            "$.sound_bindings.weapons.hurricane", "$.sound_bindings.weapons.hydra", "$.sound_bindings.weapons.ice_blast", "$.sound_bindings.weapons.ice_bolt", "$.sound_bindings.weapons.inferno",
            "$.sound_bindings.weapons.lightning", "$.sound_bindings.weapons.lightning_sentry", "$.sound_bindings.weapons.lightning_shield", "$.sound_bindings.weapons.lower_resist", "$.sound_bindings.weapons.meteor", "$.sound_bindings.weapons.nova", "$.sound_bindings.weapons.poison_explosion", "$.sound_bindings.weapons.poison_nova",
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
        foreach (var v in b.Weapons.Values.Concat(b.Projectiles.Values)) { Use(v.Fire); Use(v.Loop); Use(v.Bounce); Use(v.Impact); }   // loop = 채널 무기 반복(2026-12-02 인페르노)
        foreach (var v in b.Effects.Values.Concat(b.HazardLoops.Values).Concat(b.Ui.Values)) Use(v);
        foreach (var v in b.SpriteSets.Values) { Use(v.Attack); Use(v.Hit); Use(v.Death); Use(v.Special); }
        foreach (var v in b.Enemies.Values) { Use(v.Attack); Use(v.Hit); Use(v.Death); Use(v.Special); Use(v.Voice); Use(v.PhaseVoice); foreach (var line in v.Dialogue.Values) Use(line); }
        foreach (var v in b.Pickups.Values) { Use(v.Collect); Use(v.Drop); Use(v.Fall); Use(v.Land); }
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

        // 일반 몬스터와 외형을 공유하는 보스·구울의 소리는 독립적으로 선택한다.
        foreach (var (setId, u) in b.SpriteSets)
        {
            if (setId == "set_burning_dead")
            {
                Assert.Equal("snd_burning_fuse", u.Attack!.Id);
                Assert.Equal("snd_skelaxe_hit", u.Hit!.Id);
                Assert.Equal("snd_skelaxe_death", u.Death!.Id);
                continue;
            }
            if (setId == "set_rotfeast_remaster")
            {
                Assert.Equal("snd_morden_swing", u.Attack!.Id);
                Assert.Equal("snd_morden_gather", u.Special!.Id);
                Assert.Equal("snd_zombie_hit", u.Hit!.Id);
                Assert.Equal("snd_zombie_death", u.Death!.Id);
                continue;
            }
            var prefix = setId switch
            {
                "set_bone" or "set_guard" or "set_guard_broken" or "set_axe_remaster" or "set_skelaxe"
                    or "set_skelsd" or "set_archer_remaster" or "set_skelbow"
                    or "set_zombie" or "set_flesh" => "d2/sound/",
                "set_mourning_bride" => "own/sound/bride_",
                "set_pilgrim_staff" or "set_pilgrim_bearer" or "set_pilgrim_lantern" => "own/sound/",   // 촉수는 아르켄의 촉수 소리를 높여 쓴다
                _ => "own/sound/effects/"
            };
            foreach (var r in new[] { u.Attack, u.Hit, u.Death, u.Special }.Where(r => r is not null))
                Assert.All(defs.Sounds.Get(r!.Id).Files, f => Assert.StartsWith(r.Id == "snd_skelaxe_attack" ? "own/sound/effects/bone_axe" : prefix, f));
        }

        // 반복 충돌과 몬스터 동작음, 물약 낙하음, 숲길 기척, 잇따라 쏘는 불과 얼음에 변주를 준다. 회피 신호의 음높이는 고정한다.
        foreach (var s in defs.Sounds.All)
            Assert.Equal(s.Id switch
            {
                "snd_morden_swing" or "snd_morden_charge" => .045f,
                "snd_morden_sweep" or "snd_morden_slam" => .04f,
                "snd_morden_jump" => .035f,
                "snd_morden_brace" => .025f,
                "snd_morden_breach" => .03f,
                "snd_isella_volley" => .03f,
                "snd_isella_fan" => .026f,
                "snd_arken_sprout" => .07f,
                "snd_arken_stir" or "snd_arken_slap" => .04f,
                "snd_arken_tendril_sweep" or "snd_arken_rend" or "snd_arken_staff" or "snd_arken_paw" => .03f,
                "snd_arken_pounce" or "snd_arken_bite" => .02f,
                "snd_isella_rain" or "snd_isella_land" => .048f,
                "snd_isella_wake" => .06f,
                "snd_isella_vanish" => .045f,
                "snd_isella_fall" => .035f,
                "snd_isella_cut" => .095f,
                "snd_isella_burst" => .043f,
                "snd_grave_dig" => .048f,
                "snd_forest_wood" or "snd_forest_leaves" => .08f,
                "snd_forest_brush" or "snd_captain_gallop" => .07f,
                "snd_forest_drop" => .09f,
                "snd_forest_crow" or "snd_captain_chatter" => .05f,
                "snd_forest_step" => .045f,
                "snd_forest_pilgrim_gear" => .05f,
                "snd_swamp_step" or "snd_venom_spray" or "snd_sentry_bolt" or "snd_pilgrim_lash" or "snd_skelaxe_attack" => .05f,
                "snd_grave_swing" or "snd_captain_cut" or "snd_potion_land" or "snd_lid_knock" => .035f,
                "snd_potion_fall" => .025f,
                "snd_fbolt" => .05f,
                "snd_d2_icebolt" => .06f,
                "snd_strike_swing" or "snd_strike_return" => .03f,
                "snd_egg_land" or "snd_egg_hatch" => .12f,
                "snd_egg_burst" or "snd_larva_spit" => .1f,
                "snd_larva_bite" or "snd_larva_rear" or "snd_larva_death" or "snd_pilgrim_wake" => .06f,
                "snd_grave_skull" or "snd_grave_dirt" or "snd_grave_delve" or "snd_grave_band" or "snd_captain_clonk" or "snd_captain_rake" or "snd_captain_stomp" or "snd_captain_tug" or "snd_captain_free" or "snd_burning_step" or "snd_flippot" => .04f,
                "snd_step_light" or "snd_step_medium" or "snd_step_heavy" => .04f,
                "snd_cape_sweep" or "snd_cape_brush" or "snd_cape_run" or "snd_cape_walk" => .04f,
                "snd_pilgrim_effort" or "snd_pilgrim_swing" or "snd_pilgrim_fire" or "snd_pilgrim_ice" or "snd_pilgrim_death" => .04f,
                "snd_knight_swing" => .035f,
                "snd_knight_slam" => .04f,
                "snd_knight_ready" => .025f,
                "snd_knight_spike" => .05f,
                "snd_knight_step" => .045f,
                "snd_grave_chain" or "snd_tendril_pulse" or "snd_venom_slosh" or "snd_larva_crawl" or "snd_rally_armor" => .045f,
                "snd_guard_block" or "snd_zombie_grab" or "snd_ash_impact" or "snd_soul_impact" => .045f,
                _ => s.Category is "monster_hit" or "weapon_hit" ? .05f : 0f,
            }, s.PitchJitter);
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
        Assert.Equal(Enumerable.Range(1, 4).Select(i => $"own/sound/effects/step_water{i}.wav"), water.Files.Order());
    }

    [Theory]
    [InlineData("rotfeast", CueKind.BossArrived, "own/sound/rotfeast_arrival.wav", "쉿… 조용히 해.")]
    [InlineData("rotfeast", CueKind.BossPhase, "own/sound/rotfeast_phase.wav", "배가 고파…")]
    [InlineData("blackash", CueKind.BossPhase, "own/sound/blackash_phase.wav", "첫 화살을 놓았을 때는…")]
    [InlineData("skeleton_king", CueKind.BossArrived, "own/sound/arken_arrival.wav", "……낯선 발소리로군.")]
    [InlineData("skeleton_king", CueKind.BossPhase, "own/sound/arken_phase.wav", "그만! 이제 그만 두드리거라!")]
    public void Boss_CueUsesItsOwnVoiceAndSubtitle(string id, CueKind cue, string file, string subtitle)
    {
        var defs = RealAudioDefs();
        var boss = Sim.Wp4Data.Defs.Enemies.Get(id);
        var router = new SoundRouter(defs);
        Assert.True(router.TryCue(new CueEvent(0, cue, Vector2.One, boss), null, out var request));
        Assert.Null(request.Pos);
        Assert.Equal("boss_voice", request.Def.Category);
        Assert.Equal(file, Assert.Single(request.Def.Files));
        Assert.Equal(subtitle, request.Def.Captions[0].Text);
        Assert.Contains(request.Def, AudioReach.Sounds(defs, null));
    }

    [Theory]
    [InlineData("rotfeast", "zombie", "snd_rotfeast_hit")]
    [InlineData("blackash", "skeleton_archer", "snd_blackash_hit")]
    [InlineData("skeleton_king", "skeleton", "snd_sking_hit")]
    public void Boss_HitHasItsOwnIntervalSeparateFromMonstersAndWeakPoints(string id, string mob, string sound)
    {
        var defs = RealAudioDefs();
        var router = new SoundRouter(defs);
        var boss = Sim.Wp4Data.Defs.Enemies.Get(id);
        var enemy = Sim.Wp4Data.Defs.Enemies.Get(mob);
        Assert.True(router.TryCue(new CueEvent(0, CueKind.EnemyHit, Vector2.One, boss), null, out var hit));
        Assert.True(router.TryCue(new CueEvent(0, CueKind.EnemyHit, Vector2.One, enemy), null, out var normal));
        Assert.Equal(sound, hit.Def.Id);
        Assert.NotEqual(normal.Def.Id, hit.Def.Id);
        foreach (var cue in new[] { CueKind.TendrilHit, CueKind.TendrilSever })
        {
            Assert.True(router.TryCue(new CueEvent(0, cue, Vector2.One, boss), null, out var weak));
            Assert.NotEqual(weak.Def.Id, hit.Def.Id);
        }
        Assert.Equal(1.15f, hit.Def.MinInterval);
        Assert.Equal(1, hit.Def.MaxInstances);
    }

    [Fact]
    public void ClassicSpells_KeepDedicatedCastsAndSeparateMonsterSounds()
    {
        var defs = RealAudioDefs();
        var b = defs.SoundBindings;
        foreach (var (spell, weapon) in b.Weapons)
        {
            var dedicated = spell is "lightning" or "teleport" or "chain_lightning"
                or "firebolt" or "fireball" or "ice_blast" or "frost_nova" or "glacial_spike" or "blizzard" or "meteor" or "frost_shield" or "freezing_strike";
            Assert.All(defs.Sounds.Get(weapon.Fire!.Id).Files,
                f => Assert.StartsWith(dedicated ? "own/sound/" : "d2/sound/", f));
        }
        Assert.Equal("own/sound/ossuary/frost_nova_ring.wav", Assert.Single(defs.Sounds.Get(b.Weapons["frost_nova"].Fire!.Id).Files));
        Assert.Null(b.Projectiles["pj_frost_nova"].Fire);
        Assert.Equal("snd_d2_nova", b.Weapons["nova"].Fire!.Id);
        Assert.Equal("snd_fbolt", b.Weapons["firebolt"].Fire!.Id);
        Assert.Equal("snd_fireball", b.Weapons["fireball"].Fire!.Id);
        Assert.Equal("snd_boss_fireball", b.Projectiles["pj_boss_fireball"].Fire!.Id);
        Assert.Equal("d2/sound/fireloop.wav", defs.Sounds.Get(b.HazardLoops["fx_fire_wall"].Id).Files.Single());
        Assert.Equal("own/sound/effects/fireloop.wav", defs.Sounds.Get(b.HazardLoops["fx_meteor_fire"].Id).Files.Single());
        Assert.All(defs.Sounds.Get(b.Effects["fx_meteor_explode"].Id).Files, f => Assert.StartsWith("own/sound/", f));
    }

    [Fact]
    public void FireSpells_SeparateLaunchesAndBurstAndVaryConsecutiveShots()
    {
        var defs = RealAudioDefs();
        var b = defs.SoundBindings;
        var bolt = defs.Sounds.Get(b.Weapons["firebolt"].Fire!.Id);
        var ball = defs.Sounds.Get(b.Weapons["fireball"].Fire!.Id);
        var burst = defs.Sounds.Get(b.Effects["fx_fireball_explosion"].Id);
        Assert.Equal("snd_firimp", b.Effects["fx_fire_explosion"].Id);
        Assert.Equal("snd_firebolt_hit", b.Effects["fx_firebolt_hit"].Id);
        Assert.Equal("snd_fireball_burst", burst.Id);
        Assert.Equal((.07f, 3), (burst.MinInterval, burst.MaxInstances));
        var index = SoundIndex.Read(Path.Combine(RealData.RepoRoot(), "src", "DiabloDefenceRemastered", "OwnAssets", "sound", "effects.json"));
        foreach (var (sound, name, interval) in new[] { (bolt, "fire_bolt_cast", 39), (ball, "fire_ball_cast", 150), (burst, "fire_ball_burst", 150) })
        {
            Assert.Equal(Enumerable.Range(1, 3).Select(i => $"own/sound/effects/{name}{i}.wav"), sound.Files);
            var mixer = new SoundMixer(defs.Rules.Audio!, new SoundIndexDurations(index), 1);
            string? previous = null;
            for (var tick = 0; tick < 24 * interval; tick += interval)
            {
                mixer.Request(new SoundRequest(sound, tick));
                var shot = Assert.Single(mixer.Mix(tick, AudioTestDefs.View));
                Assert.InRange(shot.EndTick - tick, 1L, interval - 1L);
                Assert.NotEqual(previous, shot.File);
                previous = shot.File;
            }
        }
    }

    /// <summary>막타에는 쓰러지는 소리만 난다. 같은 자리의 다른 적이 맞는 소리는 그대로 둔다.</summary>
    [Theory]
    [InlineData(DeathMark.Shatter, "snd_d2_shatter")]
    [InlineData(DeathMark.None, "snd_skelaxe_death")]
    public void Death_MutesOnlyTheSameEnemysHitInThatTick(DeathMark mark, string death)
    {
        var defs = RealArtDefs.Defs;
        var t = Wp4Defs.World(defs, presentation: true);
        var pos = AudioTestDefs.View.Center;
        var enemy = Wp4Defs.Spawn(t, "skeleton", pos);
        var other = Wp4Defs.Spawn(t, "skeleton", pos);
        var b = t.World.Presentation;
        var router = new SoundRouter(defs);
        var mixer = AudioTestDefs.Mixer();
        var hit = new CueEvent(11, CueKind.EnemyHit, pos, enemy.Def, enemy.Id);
        var dead = new CorpseSpawned(11, enemy.Def, enemy.CurrentSprites, enemy.Def.Variant, pos, enemy.Facing,
            enemy.Def.Tint, 1, 1, default, 0, enemy.Def.Death, Mark: mark, Id: enemy.Id);
        b.Cue(hit);
        b.Cue(hit with { Source = other.Id });
        b.Corpse(dead);
        router.Route(b, t.World, mixer);
        var plays = mixer.Mix(11, AudioTestDefs.View);
        Assert.Contains(plays, p => p.Def.Id == death);
        Assert.Equal(other.Id, Assert.Single(plays, p => p.Category == "monster_hit").Source);

        b.Clear();
        b.Cue(hit with { Tick = 10 });
        b.Corpse(dead);
        router.Route(b, t.World, mixer);
        Assert.Contains(mixer.Mix(40, AudioTestDefs.View), p => p.Source == enemy.Id);
    }

    [Fact]
    public void SkeletonCombo_StoneImpactPlaysOnceAfterThirdSwing()
    {
        var defs = RealArtDefs.Defs;
        var t = Wp4Defs.World(defs, presentation: true);
        var skeleton = Wp4Defs.Spawn(t, "skeleton", t.Hero.Pos - new Vector2(30, 0));
        skeleton.Life = LifeState.Active;
        t.Step(145);

        var buffer = t.World.Presentation;
        var swings = buffer.Cues.AsSpan().ToArray().Where(c => c.Kind == CueKind.EnemyAttack && c.Source == skeleton.Id).ToArray();
        Assert.Equal(3, swings.Length);
        var impact = Assert.Single(buffer.Effects.AsSpan().ToArray(), fx => fx.Def.Id == "fx_axe_chop");
        Assert.True(impact.Tick > swings[^1].Tick);
        Assert.True(new SoundRouter(defs).TryEffect(impact, out var sound));
        Assert.Equal(impact.Tick, sound.Tick);
        Assert.Equal(impact.Pos, sound.Pos);
        Assert.Equal("snd_axe_chop", sound.Def.Id);
        Assert.Equal(Enumerable.Range(1, 3).Select(i => $"own/sound/effects/axe_chop{i}.wav"), sound.Def.Files);
        Assert.Equal("snd_grave_slam", defs.SoundBindings.Effects["fx_grave_earth"].Id);
        Assert.Equal("snd_grave_slam", defs.SoundBindings.Effects["fx_staff_slam"].Id);
    }

    [Fact]
    public void SkeletonArcher_UsesClassicDrawAndReleaseOnlyForNormalArrows()
    {
        var defs = RealArtDefs.Defs;
        var t = Wp4Defs.World(defs);
        var archer = Wp4Defs.Spawn(t, "skeleton_archer", t.Hero.Pos - new Vector2(150, 0));
        var router = new SoundRouter(defs);
        var buffer = t.World.Presentation;
        buffer.Enabled = true;
        var sounds = new List<(int Tick, SoundDef Sound)>();
        for (int tick = 0; tick < 150 && Wp4Defs.Spawner(t).Projectiles.Count == 0; tick++)
        {
            buffer.Clear();
            t.Step();
            foreach (var cue in buffer.Cues.AsSpan())
                if (cue.Source == archer.Id && cue.Kind is CueKind.EnemyAttack or CueKind.EnemyShot
                    && router.TryCue(cue, t.World, out var play))
                    sounds.Add((tick, play.Def));
        }
        Assert.Equal(2, sounds.Count);
        Assert.True(sounds[0].Tick < sounds[1].Tick);
        Assert.Equal(new[] { "d2/sound/bowpull1.wav", "d2/sound/bowpull2.wav" }, sounds[0].Sound.Files);
        Assert.InRange(sounds[0].Sound.Envelope.TargetPeak, 0.7f, 0.95f);
        Assert.Equal(default, sounds[1].Sound.Envelope);
        Assert.Equal(new[] { "d2/sound/bow1.wav", "d2/sound/bow2.wav", "d2/sound/bow3.wav" }, sounds[1].Sound.Files);
        var b = defs.SoundBindings;
        Assert.All(defs.Sounds.Get(b.Projectiles["pj_fire_arrow"].Fire!.Id).Files, f => Assert.StartsWith("own/sound/effects/", f));
        Assert.All(defs.Sounds.Get(b.Projectiles["pj_ash_arrow"].Fire!.Id).Files, f => Assert.StartsWith("own/sound/isella_volley", f));
    }

    [Fact]
    public void Dash_HasDedicatedSoundsOnlyOnSuccess()
    {
        var defs = RealAudioDefs();
        var router = new SoundRouter(defs);
        var dash = new CueEvent(0, CueKind.Blink, Vector2.One, null);
        Assert.True(router.TryCue(dash, null, out var play));
        Assert.Null(play.Pos);
        Assert.Equal("hero", play.Def.Category);
        Assert.Equal(3, play.Def.Files.Distinct().Count());
        Assert.Empty(play.Def.Files.Intersect(defs.Sounds.Get("snd_skelaxe_attack").Files));
        Assert.False(router.TryCue(dash with { Kind = CueKind.BlinkDenied }, null, out _));
    }

    /// <summary>아이스 볼트는 날아가는 순간에 원작 발사음이 난다. 최고 레벨의 모든 발이 간격·겹침 제한에 걸리지 않아야 한다.</summary>
    [Fact]
    public void IceBolt_EveryBoltLaunchesWithTheClassicWhoosh()
    {
        var defs = RealAudioDefs();
        Assert.Equal("d2/sound/coldcast.wav", defs.Sounds.Get(defs.SoundBindings.Weapons["ice_bolt"].Fire!.Id).Files.Single());
        var launch = defs.Sounds.Get(defs.SoundBindings.Projectiles["pj_ice_bolt"].Fire!.Id);
        Assert.Equal(Enumerable.Range(1, 3).Select(i => $"d2/sound/icebolt_launch{i}.wav"), launch.Files);
        Assert.True(launch.MinInterval < 0.1f);
        Assert.True(launch.MaxInstances >= 5);
        Assert.True(launch.AvoidRepeat);
        Assert.InRange(launch.Envelope.FadeEnd, .3f, .45f);
        Assert.True(defs.Sounds.Get(defs.SoundBindings.Projectiles["pj_ice_bolt"].Impact!.Id).Volume > 1f);
    }

    [Fact]
    public void ColdSounds_LimitVolleysAndKeepShieldSeparateFromSpike()
    {
        var defs = RealAudioDefs();
        var b = defs.SoundBindings;
        var swirl = defs.Sounds.Get(b.Projectiles["pj_frozen_bolt"].Fire!.Id);
        Assert.True(swirl.AvoidRepeat);
        Assert.True(swirl.MinInterval >= 0.15f && swirl.MaxInstances <= 2);
        var spike = defs.Sounds.Get(b.Projectiles["pj_glacial_spike"].Impact!.Id);
        var shield = defs.Sounds.Get(b.Weapons["frost_shield"].Fire!.Id);
        Assert.Empty(spike.Files.Intersect(shield.Files));
        var frozen = defs.Sounds.Get(b.Ui[UiKeys.EnemyFrozen].Id);
        var shatter = defs.Sounds.Get(b.Ui[UiKeys.EnemyShatter].Id);
        Assert.Empty(frozen.Files.Intersect(shatter.Files));
        Assert.True(frozen.MinInterval >= 0.15f && frozen.MaxInstances <= 2);
        Assert.True(shatter.MinInterval >= 0.15f && shatter.MaxInstances <= 2);
        Assert.True(shatter.Volume < spike.Volume);
    }

    [Fact]
    public void Isella_CutsVaryWithoutLosingHits()
    {
        var defs = RealAudioDefs();
        var cut = defs.Sounds.Get("snd_isella_cut");
        Assert.True(cut.Files.Distinct().Count() >= 3);
        var mixer = AudioTestDefs.Mixer(seconds: .26, rules: defs.Rules.Audio);
        string? previous = null;
        for (var tick = 0; tick < 36; tick += 6)
        {
            mixer.Request(new SoundRequest(cut, tick));
            var play = Assert.Single(mixer.Mix(tick, AudioTestDefs.View));
            Assert.NotEqual(previous, play.File);
            previous = play.File;
        }
    }

    [Fact]
    public void IceBlast_LandingsUseSeparateClipsFromFrostShield()
    {
        var defs = RealAudioDefs();
        var b = defs.SoundBindings;
        var shot = b.Projectiles["pj_ice_blast"];
        var bounce = Assert.Single(defs.Sounds.Get(shot.Bounce!.Id).Files);
        var impact = Assert.Single(defs.Sounds.Get(shot.Impact!.Id).Files);
        Assert.NotEqual(bounce, impact);
        foreach (var key in new[] { UiKeys.ShieldHold, UiKeys.ShieldShatter })
        {
            var shield = defs.Sounds.Get(b.Ui[key].Id).Files;
            Assert.DoesNotContain(bounce, shield);
            Assert.DoesNotContain(impact, shield);
        }
    }

    [Fact]
    public void Blizzard_HasSeparateCastWindAndShardImpacts()
    {
        var defs = RealAudioDefs();
        var b = defs.SoundBindings;
        Assert.Equal("snd_blizzard_cast", b.Weapons["blizzard"].Fire!.Id);
        Assert.NotEqual(b.Weapons["frozen_orb"].Fire!.Id, b.Weapons["blizzard"].Fire!.Id);
        var wind = defs.Sounds.Get(b.HazardLoops["fx_blizzard"].Id);
        Assert.True(wind.Loop);
        Assert.True(wind.HearRadius > 0f);
        Assert.Equal(0.45f, wind.HazardFadeOut);
        var impact = defs.Sounds.Get(b.Ui[UiKeys.BlizzardImpact].Id);
        Assert.Equal(5, impact.Files.Distinct().Count());
        Assert.Equal((0.2f, 2), (impact.MinInterval, impact.MaxInstances));   // 더 촘촘하면 얼음이 아니라 잡음으로 들린다
    }

    [Theory]
    [InlineData("menu_move", "cursor_pass.wav", 1f)]
    [InlineData("menu_select", "cursor_button.wav", 1.25f)]
    [InlineData("level_up", "cursor_levelup.wav", 1f)]
    public void MenuAndLevelUp_UseClassicSoundsAndVolumes(string cue, string file, float volume)
    {
        var defs = RealAudioDefs();
        var sound = defs.Sounds.Get(defs.SoundBindings.Ui[cue].Id);
        Assert.Equal("d2/sound/" + file, Assert.Single(sound.Files));
        Assert.Equal(volume, sound.Volume);
    }

    [Fact]
    public void Ossuary_AmbientSoundsStayBelowNormalFootsteps()
    {
        var defs = RealAudioDefs();
        var ui = defs.SoundBindings.Ui;
        Assert.Equal(0.145f, defs.Sounds.Get(ui[UiKeys.TorchLow].Id).Volume);
        Assert.Equal(0.22f, defs.Sounds.Get(ui[UiKeys.BoneStep].Id).Volume);
    }

    [Fact]
    public void Ossuary_ActiveVariationsAreIndexed()
    {
        var defs = RealAudioDefs();
        var root = Path.Combine(RealData.RepoRoot(), "src", "DiabloDefenceRemastered", "OwnAssets", "sound", "ossuary");
        var index = SoundIndex.Read(Path.Combine(root, "index.json"));
        Assert.Empty(index.Validate());
        var sounds = AudioReach.Sounds(defs, null)
            .Where(s => s.Files.Any(f => f.StartsWith("own/sound/ossuary/", StringComparison.Ordinal))).ToArray();
        Assert.Equal(47, sounds.Length);
        var knock = defs.Sounds.Get(defs.SoundBindings.Ui[UiKeys.LidKnock].Id);
        Assert.Contains(Assert.Single(knock.Files), defs.Sounds.Get(defs.SoundBindings.Ui[UiKeys.CoffinKnock].Id).Files);
        Assert.Equal(.425f, knock.Start);
        Assert.Equal(84, index.Files.Count);
        Assert.All(sounds.SelectMany(s => s.Files), path => Assert.True(index.TryGet(path, out _), path));
        foreach (var f in index.Files)
        {
            Assert.Equal(44100, f.Rate);
            Assert.Equal(1, f.Channels);
            Assert.True(f.Samples > 0);
            Assert.Equal(44 + 2 * f.Samples, new FileInfo(Path.Combine(root, Path.GetFileName(f.Path))).Length);
        }
    }

    private static SoundIndex BossIndex() => SoundIndex.Read(Path.Combine(RealData.RepoRoot(), "src",
        "DiabloDefenceRemastered", "OwnAssets", "sound", "boss_voices.json"));

    [Theory]
    [InlineData("phase")]
    [InlineData("death")]
    [InlineData("leave")]
    public void Morden_PhaseWaitsForWholeSentence_UnlessFightEnds(string ending)
    {
        var defs = RealAudioDefs();
        var audio = new SoundPipeline(defs, defs.Rules.Audio!, new SoundIndexDurations(BossIndex()), 1, true, null);
        var w = new TestWorldBuilder().WithPresentation().Build().World;
        var boss = Sim.Wp4Data.Defs.Enemies.Get("rotfeast");
        void AdvanceTo(int tick)
        {
            while (w.Tick < tick)
            {
                w.Tick++;
                audio.TickSubtitle();
                audio.Consume(w.Presentation, w, w.Tick);
                w.Presentation.Clear();
            }
        }

        w.Presentation.Cue(new CueEvent(0, CueKind.BossArrived, Vector2.Zero, boss));
        AdvanceTo(240);
        Assert.StartsWith("저 문 너머", audio.Subtitle);
        w.Presentation.Cue(new CueEvent(w.Tick, CueKind.BossPhase, Vector2.Zero, boss));
        AdvanceTo(361);
        Assert.StartsWith("또 밥을", audio.Subtitle);
        if (ending == "death")
            w.Presentation.Corpse(new CorpseSpawned(w.Tick, boss, boss.Sprites.Def, "", Vector2.Zero, Vector2.UnitY,
                Rgb.White, 1, 1, Rgb.White, 0, DeathStyle.Anim));
        if (ending == "leave") audio.Attach();
        AdvanceTo(522);
        if (ending == "phase") Assert.StartsWith("또 밥을", audio.Subtitle);
        AdvanceTo(523);
        if (ending == "phase") Assert.Equal("배가 고파…", audio.Subtitle);
        else if (ending == "death") Assert.StartsWith("열쇠는", audio.Subtitle);
        else Assert.Null(audio.Subtitle);
    }

    [Fact]
    public void BossVoice_CaptionsFitAllRecordings()
    {
        var defs = RealAudioDefs();
        var index = BossIndex();
        Assert.Empty(index.Validate());
        var lines = AudioReach.Sounds(defs, null).Where(s => s.Captions.Count > 0).ToArray();
        Assert.Equal(12, lines.Length);
        Assert.Equal(index.Files.Select(f => f.Path), lines.Select(s => s.Files.Single()).Order(StringComparer.Ordinal));
        foreach (var line in lines)
        {
            Assert.True(index.TryGet(line.Files[0], out var info));
            Assert.True(line.Captions[^1].At < info.Seconds);
            Assert.All(line.Captions, c => Assert.True(c.PhaseAfter is null || c.PhaseAfter < info.Seconds));
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void BossVoice_FollowsSpeechAndInterruptsOnlyForStory(bool bossDied)
    {
        var defs = RealAudioDefs();
        var pipeline = new SoundPipeline(defs, defs.Rules.Audio!, new SoundIndexDurations(BossIndex()), 1, true, null);
        var world = new TestWorldBuilder().WithPresentation().Build().World;
        var boss = Sim.Wp4Data.Defs.Enemies.Get("rotfeast");
        var buffer = world.Presentation;
        long now = 0;
        void Send(CueKind kind, string? pattern = null)
        {
            buffer.Cue(new CueEvent(0, kind, Vector2.Zero, boss, Pattern: pattern));
            pipeline.Consume(buffer, world, now);
            buffer.Clear();
        }
        void Advance(int ticks)
        {
            now += ticks;
            for (var i = 0; i < ticks; i++) pipeline.TickSubtitle();
        }

        Send(CueKind.BossArrived);
        Assert.Equal("쉿… 조용히 해.", pipeline.Subtitle);
        Advance(200);
        Send(CueKind.EnemyAttack, "devour");
        Assert.StartsWith("저 문 너머", pipeline.Subtitle);
        Advance(20 * 60);
        Assert.Null(pipeline.Subtitle);
        Send(CueKind.EnemyAttack, "devour");
        Assert.Equal("조금만… 아주 조금만 나눠 줘.", pipeline.Subtitle);
        Send(CueKind.BossPhase);
        Assert.StartsWith("배가 고파", pipeline.Subtitle);
        if (bossDied)
            buffer.Corpse(new CorpseSpawned(0, boss, boss.Sprites.Def, "", Vector2.Zero, Vector2.UnitY,
                Rgb.White, 1, 1, Rgb.White, 0, DeathStyle.Anim));
        Send(CueKind.HeroDied);
        Assert.StartsWith(bossDied ? "열쇠는" : "따뜻해", pipeline.Subtitle);
        // 이 시험의 길이 색인에는 대사만 있어 공격·사망 효과음은 한 틱 뒤 끝난다.
        Advance(1);
        Assert.Equal(1, pipeline.Mixer.ActiveVoices(now));
        pipeline.Attach();
        Assert.Null(pipeline.Subtitle);
        Assert.Equal(0, pipeline.Mixer.ActiveVoices(now));
    }

    [Theory]
    [InlineData("rotfeast", "morden")]
    [InlineData("blackash", "isella")]
    public void Ossuary_MusicUsesOwnLoopsAndReturnsToStageAfterMiniboss(string id, string theme)
    {
        var defs = RealAudioDefs();
        Assert.All(defs.Music.All, track => Assert.StartsWith("own/sound/", track.File));
        var music = new MusicChoice(new SoundRouter(defs), _ => true);
        var arrival = new CueEvent(0, CueKind.BossArrived, Vector2.One, Sim.Wp4Data.Defs.Enemies.Get(id));
        Assert.True(music.TryChange("title", out var title, out _, out _));
        Assert.Equal("own/sound/ossuary_title.wav", title!.File);
        Assert.True(title.Loop);
        Assert.True(music.TryChange("stage_cathedral", out var stage, out _, out _));
        Assert.Equal("own/sound/ossuary_cathedral.wav", stage!.File);
        Assert.True(stage.Loop);
        Assert.False(music.TryChange("stage_cathedral", out _, out _, out _));
        var key = SoundRouter.BossMusicKey(arrival, null)!;
        Assert.True(music.TryChange(key, out var battle, out _, out _));
        Assert.Equal($"own/sound/ossuary_{theme}.wav", battle!.File);
        Assert.True(battle.Loop);
        Assert.Null(SoundRouter.BossMusicKey(arrival with { Kind = CueKind.BossPhase }, null));
        Assert.False(music.TryChange(key, out _, out _, out _));
        Assert.True(music.TryChange("stage_cathedral", out var resumed, out _, out _));
        Assert.Same(stage, resumed);
    }

    [Fact]
    public void Arken_MusicFollowsPhaseAndDoesNotRestartOnRepeatedCues()
    {
        var music = new MusicChoice(new SoundRouter(RealAudioDefs()), _ => true);
        var boss = Sim.Wp4Data.Defs.Enemies.Get("skeleton_king");
        var arrival = new CueEvent(0, CueKind.BossArrived, Vector2.One, boss);
        var phase = arrival with { Kind = CueKind.BossPhase };
        Assert.Null(SoundRouter.BossMusicKey(arrival with { Subject = null }, null));
        var first = SoundRouter.BossMusicKey(arrival, null)!;
        var second = SoundRouter.BossMusicKey(phase, null)!;
        Assert.Equal(first, SoundRouter.BossMusicKey(arrival, 0.7f));
        Assert.Equal(second, SoundRouter.BossMusicKey(arrival, 0.25f));
        Assert.True(music.TryChange("stage_cathedral", out _, out _, out _));
        Assert.True(music.TryChange(first, out var battle, out _, out _));
        Assert.Equal("own/sound/arken_battle.wav", battle!.File);
        Assert.True(battle.Loop);
        Assert.True(music.TryChange(second, out var ruin, out _, out _));
        Assert.Equal("own/sound/arken_ruin.wav", ruin!.File);
        Assert.True(ruin.Loop);
        Assert.False(music.TryChange(second, out _, out _, out _));
        Assert.True(music.TryChange("title", out _, out _, out _));
    }

    [Fact]
    public void Shrine_MusicPlaysOnlyInShrineAndRestartsOnReturnFromOssuary()
    {
        var music = new MusicChoice(new SoundRouter(RealAudioDefs()), _ => true);
        Assert.Null(music.Peek(ForestAmbience.Stage));
        Assert.True(music.TryChange(ShrineAmbience.Stage, out var shrine, out _, out _));
        Assert.Equal("own/sound/shrine_cliff.wav", shrine!.File);
        Assert.True(shrine.Loop);
        Assert.Equal(2.5f, shrine.FadeIn);
        Assert.False(music.TryChange(ShrineAmbience.Stage, out _, out _, out _));
        Assert.True(music.TryChange("stage_cathedral", out var battle, out _, out _));
        Assert.Equal("mus_cathedral", battle!.Id);
        Assert.True(music.TryChange(ShrineAmbience.Stage, out var returned, out _, out _));
        Assert.Same(shrine, returned);
    }

    [Fact]
    public void GateKnight_MusicPlaysOnlyForTheFightOnTheSilentRoad()
    {
        var defs = RealAudioDefs();
        var music = new MusicChoice(new SoundRouter(defs), _ => true);
        var arrival = new CueEvent(0, CueKind.BossArrived, Vector2.One, Sim.Wp4Data.Defs.Enemies.Get("gate_knight"));
        Assert.False(music.TryChange("stage_forest", out _, out _, out _));
        Assert.Null(SoundRouter.BossMusicKey(arrival with { Kind = CueKind.KnightStir }, null));
        Assert.True(music.TryChange(SoundRouter.BossMusicKey(arrival, null)!, out var battle, out _, out _));
        Assert.Equal("own/sound/gate_knight_battle.wav", battle!.File);
        Assert.True(battle.Loop);
        Assert.True(music.TryChange(SoundRouter.BossMusicKey(arrival with { Kind = CueKind.KnightBurst }, null)!, out var unhelm, out _, out _));
        Assert.Equal("own/sound/gate_knight_unhelm.wav", unhelm!.File);
        Assert.True(unhelm.Loop);
        Assert.True(music.TryChange("stage_forest", out var silence, out _, out _));
        Assert.Null(silence);
        foreach (var track in new[] { battle, unhelm })
        {
            var wav = WavFile.Read(File.ReadAllBytes(Path.Combine(RealData.RepoRoot(), "src", "DiabloDefenceRemastered", "OwnAssets", track.File["own/".Length..])));
            Assert.Equal((44100, 2), (wav.Rate, wav.Channels));
        }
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
        Assert.Equal("own/sound/effects/item_gold.wav", File(b.Ui[UiKeys.ShopBuy]));
        Assert.Equal("own/sound/effects/item_flippy.wav", File(b.Ui[UiKeys.ChestDrop]));
        Assert.Equal("own/sound/effects/item_ring.wav", File(b.Ui[UiKeys.EquipRing]));
        Assert.Equal("own/sound/effects/cursor_pickup.wav", File(b.Ui[UiKeys.EquipOther]));
        Assert.Equal("own/sound/effects/potion_denied.wav", File(b.Ui[UiKeys.PotionDenied]));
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
        Assert.Equal(["own/sound/effects/necro_soft1.wav", "own/sound/effects/necro_soft3.wav", "own/sound/effects/necro_hard1.wav"], hurt.Files);
        Assert.Equal(["own/sound/effects/necro_death1.wav", "own/sound/effects/necro_death3.wav"], defs.Sounds.Get(defs.SoundBindings.Hero["sorcerer"].Death!.Id).Files);

        var blue = defs.Sounds.Get(defs.SoundBindings.Ui[UiKeys.DoorOpen].Id);
        var blueClose = defs.Sounds.Get(defs.SoundBindings.Ui[UiKeys.PortalClose].Id);
        var red = defs.Sounds.Get(defs.SoundBindings.Effects["fx_portal_red"].Id);
        var redClose = defs.Sounds.Get(defs.SoundBindings.Ui[UiKeys.PortalRedClose].Id);
        Assert.Equal("own/sound/ossuary/portal_blue_open.wav", Assert.Single(blue.Files));
        Assert.Equal("own/sound/ossuary/portal_blue_close.wav", Assert.Single(blueClose.Files));
        Assert.Equal("own/sound/ossuary/portal_red_open.wav", Assert.Single(red.Files));
        Assert.Equal("own/sound/ossuary/portal_red_close.wav", Assert.Single(redClose.Files));
        Assert.True(red.Offscreen);
        Assert.True(redClose.Offscreen);
        Assert.Equal(0.4f, red.MinInterval);
        Assert.Equal(0.4f, redClose.MinInterval);
        Assert.False(defs.SoundBindings.Ui.ContainsKey("room_clear"));   // 기획 12.7 v0.8: 방 정리는 소리 없이
        Assert.Equal("snd_drink", defs.SoundBindings.Ui["potion_drink"].Id);
    }

    [Theory]
    [InlineData("burning_dead", "snd_burning_step")]
    [InlineData("gravedigger", "snd_grave_chain")]
    [InlineData("rot_larva", "snd_larva_crawl")]
    [InlineData("rotfeast", "snd_venom_slosh")]
    [InlineData("mourning_bride", "snd_bride_weep")]
    public void CreatureFoley_UsesOneMovingSourceAndStopsOnDeath(string id, string sound)
    {
        var defs = RealArtDefs.Defs;
        var t = Wp4Defs.World(defs, presentation: true);
        var sink = new AudioTestDefs.RecordingSink();
        var pipeline = new SoundPipeline(defs, defs.Rules.Audio!, new AudioTestDefs.FakeDurations(.2), 2, false, sink);
        var w = t.World;
        var pack = new[] { 165, 152 }.Select(dx => Wp4Defs.Spawn(t, id, w.Hero.Pos + new Vector2(dx, 0))).ToArray();
        pipeline.Consume(w.Presentation, w, 0);
        Assert.Empty(sink.Plays);
        w.Tick = 100;
        foreach (var e in pack)
        {
            e.Life = LifeState.Active;
            e.Anim.Play(ClipKind.Walk, loop: true);
            if (id == "burning_dead") e.Anim.Time = .06f; // 첫 착지
            e.PrevPos -= Vector2.UnitX;
        }
        pipeline.Consume(w.Presentation, w, 100);
        var heard = Assert.Single(sink.Plays);
        Assert.Equal(sound, heard.Def.Id);
        Assert.Equal(pack[1].Id, heard.Source);
        w.Tick = 1100;
        foreach (var e in pack) e.Dead = true;
        pipeline.Consume(w.Presentation, w, 1100);
        Assert.Single(sink.Plays);
    }

    [Fact]
    public void BurningDead_StepsFollowStrideUntilIgnition()
    {
        var defs = RealArtDefs.Defs;
        var t = Wp4Defs.World(defs, presentation: true);
        var w = t.World;
        var sink = new AudioTestDefs.RecordingSink();
        var pipeline = new SoundPipeline(defs, defs.Rules.Audio!, new AudioTestDefs.FakeDurations(.2), 2, false, sink);
        var runner = Wp4Defs.Spawn(t, "burning_dead", w.Hero.Pos + new Vector2(240, 0), source: SpawnSource.Escort);
        var source = runner.Id; // 폭발하면 개체가 풀로 돌아간다.
        runner.Life = LifeState.Active;
        for (int i = 0; i < 160; i++)
        {
            t.Step();
            pipeline.Consume(w.Presentation, w, w.Tick);
            w.Presentation.Clear();
        }

        var fuse = Assert.Single(sink.Plays, p => p.Def.Id == "snd_burning_fuse");
        var steps = sink.Plays.Where(p => p.Def.Id == "snd_burning_step").ToArray();
        Assert.InRange(steps.Length, 6, 8);
        Assert.All(steps, p => Assert.True(p.StartTick < fuse.StartTick && p.Source == source));
        for (int i = 1; i < steps.Length; i++)
            Assert.InRange(steps[i].StartTick - steps[i - 1].StartTick, 13, 14);
    }

    /// <summary>대사와 짧은 예고가 나오는 동안 일반 몬스터와 주문이 자리를 내주고, 끝나면 돌아온다. 이어지는 달리기 소리는 둘레를 비우지 않는다.</summary>
    [Fact]
    public void SpeechAndShortWarnings_MakeRoomThenRecover()
    {
        var defs = RealArtDefs.Defs;
        (float Monsters, float Effects)[] After(CueKind kind, string enemy, int ticks)
        {
            var t = Wp4Defs.World(defs, presentation: true);
            var w = t.World;
            var sink = new AudioTestDefs.RecordingSink();
            var pipeline = new SoundPipeline(defs, defs.Rules.Audio!, new AudioTestDefs.FakeDurations(.6), 2, false, sink);
            var e = Wp4Defs.Spawn(t, enemy, w.Hero.Pos + new Vector2(110, 0));
            e.Life = LifeState.Active;
            e.Igniting = kind == CueKind.BurningFuse;
            w.Presentation.Clear();
            w.Presentation.Cue(new CueEvent(w.Tick, kind, e.Pos, e.Def, e.Id));
            pipeline.Consume(w.Presentation, w, w.Tick);
            w.Presentation.Clear();
            for (int i = 1; i <= ticks; i++) pipeline.Consume(w.Presentation, w, w.Tick + i);
            return [.. sink.Mixes];
        }

        var speech = After(CueKind.BossPhase, "skeleton_king", 30);
        Assert.InRange(speech[^1].Effects, .4f, .55f);
        Assert.InRange(speech[^1].Monsters, .4f, .55f);

        var fuse = After(CueKind.BurningFuse, "burning_dead", 90);
        Assert.InRange(fuse[12].Effects, .65f, .75f);
        Assert.InRange(fuse[12].Monsters, .55f, .65f);
        Assert.Equal((1f, 1f), fuse[^1]);
    }

    /// <summary>두 발의 세기가 달라 같은 간격으로 걸어도 똑같이 반복되지 않는다. 제사장에서는 조금 낮춘다.</summary>
    [Fact]
    public void Footsteps_AlternateStrengthAndSoftenInShrine()
    {
        var defs = RealArtDefs.Defs;
        (float First, float Second) Steps(string stage)
        {
            var w = new RunSession(defs, GameModules.CreateContext(),
                new RunStart(7, defs.Stages.Get(stage), defs.HeroClasses.Get("sorcerer"), RunOptions.Default, 0)).World;
            var sink = new AudioTestDefs.RecordingSink();
            var pipeline = new SoundPipeline(defs, defs.Rules.Audio!, new AudioTestDefs.FakeDurations(.2), 2, false, sink);
            pipeline.PlayUiAt(UiKeys.StepMedium, w.Hero.Pos, 0, w.ViewRect, w);
            pipeline.PlayUiAt(UiKeys.StepMedium, w.Hero.Pos, 60, w.ViewRect, w);
            var plays = sink.Plays.Where(p => p.Def.Id == "snd_step_medium").ToArray();
            Assert.Equal(2, plays.Length);
            Assert.NotEqual(plays[0].File, plays[1].File);
            return (plays[0].Volume, plays[1].Volume);
        }
        var shrine = Steps(ShrineAmbience.Stage);
        Assert.InRange(shrine.Second / shrine.First, .75f, .9f);
        Assert.Equal(.595f, shrine.First / Steps(ForestAmbience.Stage).First, 3);
    }

    /// <summary>짧게 왕복하거나 멈추며 바짝 붙은 발은 여리게 낸다. 고르게 걷고 뛰는 걸음과 나서는 걸음은 그대로다.</summary>
    [Theory]
    [InlineData(ClipKind.Walk, new[] { 0, 28, 56, 84 }, "")]              // 위아래로 고르게 걷기
    [InlineData(ClipKind.Walk, new[] { 0, 40, 80, 120 }, "")]             // 옆으로 고르게 걷기
    [InlineData(ClipKind.Run, new[] { 0, 15, 30, 50, 70 }, "")]           // 위아래로 달리다 옆으로 달리기
    [InlineData(ClipKind.Walk, new[] { 0, 19, 58, 79, 118, 139 }, "1,3,5")]   // 0.5초마다 좌우로 왕복
    [InlineData(ClipKind.Run, new[] { 0, 15, 30, 34 }, "3")]              // 달리다 멈추기
    [InlineData(ClipKind.Walk, new[] { 0, 28, 33 }, "2")]                 // 걷다 멈추기
    public void Footsteps_SoftenTheHastyOne(ClipKind clip, int[] ticks, string soft)
    {
        var defs = RealArtDefs.Defs;
        var w = new RunSession(defs, GameModules.CreateContext(),
            new RunStart(7, defs.Stages.Get("stage_cathedral"), defs.HeroClasses.Get("sorcerer"), RunOptions.Default, 0)).World;
        w.Hero.Anim.Play(clip, loop: true);
        var sink = new AudioTestDefs.RecordingSink();
        var pipeline = new SoundPipeline(defs, defs.Rules.Audio!, new AudioTestDefs.FakeDurations(.05), 2, false, sink);
        foreach (int t in ticks) pipeline.PlayUiAt(UiKeys.StepMedium, w.Hero.Pos, 600 + t, w.ViewRect, w);
        var plays = sink.Plays.Where(p => p.Def.Id == "snd_step_medium").ToArray();
        Assert.Equal(ticks.Length, plays.Length);
        var level = plays.Select(p => p.Volume / plays[0].Volume).ToArray();
        Assert.Equal(soft, string.Join(',', Enumerable.Range(0, level.Length).Where(i => level[i] < .7f)));
        // 어느 발이든 5dB 안쪽으로만 여려진다. 두 발의 세기 차이와 겹치면 발이 빠진 것처럼 들린다
        Assert.All(level, l => Assert.True(l > .56f, $"{l}"));
    }

    /// <summary>구울의 돌진은 소리만으로 알아챌 수 있어야 한다: 으르렁 → 맨발로 달리는 소리 → 뛰어오르며 포효 → 접촉.</summary>
    [Fact]
    public void GhoulCharge_IsHeardFromGrowlToBareFeetToLeap()
    {
        var defs = RealArtDefs.Defs;
        var t = Wp4Defs.World(defs, presentation: true);
        var w = t.World;
        var sink = new AudioTestDefs.RecordingSink();
        var pipeline = new SoundPipeline(defs, defs.Rules.Audio!, new AudioTestDefs.FakeDurations(.2), 2, false, sink);
        var ghoul = Wp4Defs.Spawn(t, "ghoul", w.Hero.Pos + new Vector2(240, 0), source: SpawnSource.Escort);
        ghoul.Life = LifeState.Active;
        int touched = -1;
        for (int i = 0; i < 180 && !(ghoul.Action.Active && ghoul.Action.Stage == 2); i++)
        {
            t.Step();
            pipeline.Consume(w.Presentation, w, w.Tick);
            w.Presentation.Clear();
            if (touched < 0 && ghoul.Action.Hit) touched = w.Tick;
        }
        long[] At(string id) => [.. sink.Plays.Where(p => p.Def.Id == id).Select(p => p.StartTick)];
        long growl = Assert.Single(At("snd_ghoul_pounce")), leap = Assert.Single(At("snd_ghoul_leap"));
        var steps = At("snd_ghoul_step");
        Assert.True(growl < steps[0]);
        Assert.True(steps.Count(s => s < leap) >= 3);
        Assert.InRange(touched - leap, 6, 24);
        Assert.InRange(touched - growl, 45, 100);
        // 뒷발까지 울리면 한 마리만으로 다른 예고를 덮는다. 두 손이 짚는 박자만 낸다.
        for (int i = 1; i < steps.Length; i++) Assert.True(steps[i] - steps[i - 1] >= 5, $"{steps[i - 1]} → {steps[i]}");
        Assert.All(sink.Plays.Where(p => p.Def.Id.StartsWith("snd_ghoul")), p => Assert.True(p.Def.Alert && p.Source == ghoul.Id));

        // 빙결 중에는 자세가 멈추므로 발소리도 멎는다.
        ghoul.Action = new Core.Sim.Enemies.ActionState { PartIndex = 0, Stage = 1, T = .05f, Point = new Vector2(200, 0) };
        ghoul.Life = LifeState.Active;
        ghoul.FrozenTime = 1f;
        int before = sink.Plays.Count;
        for (int i = 1; i <= 20; i++)
        {
            ghoul.Action.T += World.Dt;
            pipeline.Consume(w.Presentation, w, w.Tick + 100 + i);
        }
        Assert.Equal(before, sink.Plays.Count);
    }

    [Fact]
    public void RoyalHall_ShiftAccompaniesSpeechAndPulsesStopOnRoomChange()
    {
        var defs = RealArtDefs.Defs;
        var t = Wp4Defs.World(defs, presentation: true);
        var w = t.World;
        var king = Wp4Defs.Spawn(t, "skeleton_king", w.Hero.Pos + new Vector2(110, 0));
        king.PhaseIdx = 1;
        king.Life = LifeState.Active;
        var sink = new AudioTestDefs.RecordingSink();
        var pipeline = new SoundPipeline(defs, defs.Rules.Audio!, new AudioTestDefs.FakeDurations(.2), 2, false, sink);
        w.Presentation.Cue(new CueEvent(0, CueKind.BossPhase, king.Pos, king.Def, king.Id));
        pipeline.Consume(w.Presentation, w, 0);
        Assert.Contains(sink.Plays, s => s.Def.Id == "snd_arken_shift" && s.Pan == 0);
        w.Presentation.Clear();
        king.Action.PartIndex = 0;
        king.Action.Stage = 0;
        w.Tick = 336;
        pipeline.Consume(w.Presentation, w, 336);
        Assert.DoesNotContain(sink.Plays, s => s.Def.Id == "snd_tendril_pulse");
        king.Action = Core.Sim.Enemies.ActionState.None;
        w.Tick = 420;
        pipeline.Consume(w.Presentation, w, 420);
        Assert.Single(sink.Plays, s => s.Def.Id == "snd_tendril_pulse");
        pipeline.Attach();
        w.Tick = 756;
        pipeline.Consume(w.Presentation, w, 756);
        Assert.Single(sink.Plays, s => s.Def.Id == "snd_tendril_pulse");
    }

    [Fact]
    public void FreezingStrike_OnlyTheBladeFollowsTheHero()
    {
        var defs = RealAudioDefs();
        var router = new SoundRouter(defs);
        string Sound(CueKind kind, string? pattern = null)
        {
            Assert.True(router.TryCue(new CueEvent(0, kind, Vector2.One, null, Pattern: pattern), null, out var request));
            Assert.Equal(kind is CueKind.StrikeReady or CueKind.StrikeCarry or CueKind.StrikeSwing or CueKind.StrikeMelt, request.Source.IsHero);
            Assert.Equal(Vector2.One, request.Pos);
            return request.Def.Id;
        }
        Assert.Equal("snd_strike_form", defs.SoundBindings.Weapons["freezing_strike"].Fire!.Id);
        Assert.Equal("snd_strike_ready", Sound(CueKind.StrikeReady));
        Assert.Equal("snd_strike_carry", Sound(CueKind.StrikeCarry));
        Assert.Equal("snd_strike_step", Sound(CueKind.StrikeStep));
        Assert.Equal("snd_strike_stomp", Sound(CueKind.StrikeStep, "heavy"));
        Assert.Equal("snd_strike_swing", Sound(CueKind.StrikeSwing));
        Assert.Equal("snd_strike_return", Sound(CueKind.StrikeSwing, "return"));
        Assert.Equal("snd_strike_heavy", Sound(CueKind.StrikeSwing, "heavy"));
        Assert.Equal("snd_strike_wave", Sound(CueKind.StrikeWave));
        Assert.Equal("snd_strike_gale", Sound(CueKind.StrikeWave, "heavy"));
        Assert.Equal("snd_strike_hit", Sound(CueKind.StrikeHit));
        Assert.Equal("snd_strike_burst", Sound(CueKind.StrikeBurst));
        Assert.Equal("snd_strike_chilled", Sound(CueKind.StrikeBurst, "chilled"));
        Assert.Equal("snd_strike_melt", Sound(CueKind.StrikeMelt));
        Assert.Equal("snd_strike_snap", Sound(CueKind.StrikeMelt, "hasty"));
    }

    [Theory]
    [InlineData(CueKind.BurningFuse, "snd_burning_fuse")]
    [InlineData(CueKind.GuardBlock, "snd_guard_block")]
    [InlineData(CueKind.ZombieGrab, "snd_zombie_grab")]
    [InlineData(CueKind.GraveFlight, "snd_grave_flight")]
    [InlineData(CueKind.LancePass, "snd_lance_pass")]
    [InlineData(CueKind.DevourHeal, "snd_devour_heal")]
    [InlineData(CueKind.DeathDefiance, "snd_death_defiance")]
    [InlineData(CueKind.ArkenEye, "snd_arken_eye")]
    [InlineData(CueKind.LarvaSpawn, "snd_larva_spawn")]
    [InlineData(CueKind.EggLanded, "snd_egg_land")]
    [InlineData(CueKind.EggHatched, "snd_egg_hatch")]
    [InlineData(CueKind.EggHit, "snd_egg_land")]
    [InlineData(CueKind.EggBurst, "snd_egg_burst")]
    [InlineData(CueKind.LavaIgnition, "snd_lava_ignition")]
    [InlineData(CueKind.MorgDoor, "snd_morg_door")]
    [InlineData(CueKind.SwampRise, "snd_swamp_rise")]
    [InlineData(CueKind.SwampStep, "snd_swamp_step")]
    [InlineData(CueKind.RallyArmor, "snd_rally_armor")]
    [InlineData(CueKind.MordenCharge, "snd_morden_charge")]
    [InlineData(CueKind.MordenDive, "snd_morden_dive")]
    [InlineData(CueKind.MordenRise, "snd_morden_rise")]
    [InlineData(CueKind.MordenBreach, "snd_morden_breach")]
    [InlineData(CueKind.MordenPour, "snd_morden_pour")]
    [InlineData(CueKind.IsellaDraw, "snd_isella_draw")]
    [InlineData(CueKind.IsellaRedraw, "snd_isella_redraw")]
    [InlineData(CueKind.IsellaIncoming, "snd_isella_incoming")]
    [InlineData(CueKind.IsellaVanish, "snd_isella_vanish")]
    [InlineData(CueKind.IsellaFall, "snd_isella_fall")]
    [InlineData(CueKind.IsellaCut, "snd_isella_cut")]
    [InlineData(CueKind.IsellaLand, "snd_isella_land")]
    [InlineData(CueKind.IsellaBurst, "snd_isella_burst")]
    [InlineData(CueKind.IsellaPhase, "snd_isella_phase")]
    [InlineData(CueKind.IsellaLock, "snd_isella_lock")]
    [InlineData(CueKind.GhoulPounce, "snd_ghoul_pounce")]
    [InlineData(CueKind.GuardBreak, "snd_guard_break")]
    [InlineData(CueKind.TendrilSweep, "snd_arken_tendril_sweep")]
    [InlineData(CueKind.TendrilSnap, "snd_arken_snap")]
    [InlineData(CueKind.StaffArc, "snd_arken_slash")]
    [InlineData(CueKind.VeilVanish, "snd_bride_veil")]
    [InlineData(CueKind.VeilReturn, "snd_bride_step")]
    [InlineData(CueKind.JudgmentDraw, "snd_judgment_draw")]
    [InlineData(CueKind.ArkenLaunch, "snd_arken_launch")]
    public void Combat_cues_keep_the_event_position_and_time(CueKind kind, string id)
    {
        var router = new SoundRouter(RealAudioDefs());
        Assert.True(router.TryCue(new CueEvent(15, kind, Vector2.UnitX, null), null, out var sound));
        Assert.Equal(id, sound.Def.Id);
        Assert.Equal(Vector2.UnitX, sound.Pos);
        Assert.Equal(15, sound.Tick);
    }

    /// <summary>아르켄이 몸을 던지는 공격은 겨누는 동안의 소리가 따로 있어, 보지 않아도 돌진이 온다는 것을 안다.</summary>
    [Theory]
    [InlineData("charge")]
    [InlineData("cross_charge")]
    [InlineData("lunge")]
    public void Arken_warns_of_a_charge_with_its_own_sound(string pattern)
    {
        var cue = new CueEvent(9, CueKind.EnemyAttack, Vector2.UnitY, Sim.Wp4Data.Defs.Enemies.Get("skeleton_king"), Pattern: pattern);
        Assert.True(new SoundRouter(RealAudioDefs()).TryCue(cue, null, out var sound));
        Assert.Equal("snd_arken_charge", sound.Def.Id);
        Assert.Equal(Vector2.UnitY, sound.Pos);
    }

    [Fact]
    public void Toppled_zombie_sounds_exactly_like_a_dead_one()
    {
        var router = new SoundRouter(RealAudioDefs());
        Assert.True(router.TryCue(new CueEvent(15, CueKind.EnemyToppled, Vector2.UnitX, Sim.Wp4Data.Defs.Enemies.Get("zombie")), null, out var sound));
        Assert.Equal("snd_d2_zombie_death", sound.Def.Id);
        Assert.Equal(Vector2.UnitX, sound.Pos);
    }

    [Theory]
    [InlineData(CueKind.EnemyAttack, null, "snd_morden_swing")]
    [InlineData(CueKind.EnemyAttack, "sweep", "snd_morden_sweep")]
    [InlineData(CueKind.EnemyAttack, "pounce", "snd_morden_jump")]
    [InlineData(CueKind.EnemyAttack, "belly_flop", "snd_morden_jump")]
    [InlineData(CueKind.EnemyAttack, "belly_rush", "snd_morden_brace")]
    [InlineData(CueKind.EnemyAttack, "spit", "snd_morden_spit")]
    [InlineData(CueKind.EnemyAttack, "belly_spray", "snd_morden_gather")]
    [InlineData(CueKind.EnemySpecial, "rupture", "snd_morden_roar")]
    [InlineData(CueKind.EnemySpecial, "devour", "snd_morden_gather")]
    public void Morden_has_a_distinct_sound_for_each_action(CueKind kind, string? pattern, string expected)
    {
        var boss = Sim.Wp4Data.Defs.Enemies.Get("rotfeast");
        var cue = new CueEvent(21, kind, Vector2.UnitY, boss, Pattern: pattern);
        Assert.True(new SoundRouter(RealAudioDefs()).TryCue(cue, null, out var sound));
        Assert.Equal(expected, sound.Def.Id);
        Assert.Equal("boss", sound.Def.Category);
        Assert.Equal(Vector2.UnitY, sound.Pos);
    }

    [Fact]
    public void Morden_spray_does_not_repeat_swamp_footsteps_or_stack_counterwaves()
    {
        var defs = RealAudioDefs();
        var spray = defs.Sounds.Get("snd_venom_spray");
        Assert.All(spray.Files, path => Assert.StartsWith("own/sound/morden_spray", path));
        Assert.Equal(2, spray.Files.Count());
        Assert.InRange(spray.MinInterval ?? 0f, .16f, .23f);
        Assert.Equal(2, spray.MaxInstances);
    }

    [Theory]
    [InlineData("fire_fan", "snd_isella_fan")]
    [InlineData("frenzy", "snd_isella_fan")]
    [InlineData("blazing_volley", "snd_isella_volley")]
    public void Isella_shoots_one_salvo_per_fan(string pattern, string expected)
    {
        var shot = Sim.Wp4Data.Defs.Projectiles.Get("pj_ash_arrow");
        var cue = new CueEvent(21, CueKind.EnemyShot, Vector2.UnitY, shot, Pattern: pattern);
        Assert.True(new SoundRouter(RealAudioDefs()).TryCue(cue, null, out var sound));
        Assert.Equal(expected, sound.Def.Id);
    }

    [Theory]
    [InlineData("pj_ash_lance", "snd_isella_lance")]
    [InlineData("pj_ash_arrow", "snd_isella_volley")]
    [InlineData("pj_sk_orb", "snd_arken_orb")]
    [InlineData("pj_sk_orb_big", "snd_arken_eclipse")]
    [InlineData("pj_royal_slash", "snd_arken_slash")]
    [InlineData("pj_royal_rift", "snd_arken_rift")]
    [InlineData("pj_royal_ring", "snd_arken_ring")]
    [InlineData("pj_rot_glob", "snd_venom_cast")]
    [InlineData("pj_rot_shot", "snd_venom_spray")]
    public void BossShot_PlaysAtRelease(string id, string soundId)
    {
        var router = new SoundRouter(RealAudioDefs());
        var shot = Sim.Wp4Data.Defs.Projectiles.Get(id);
        Assert.True(router.TryCue(new CueEvent(30, CueKind.EnemyShot, Vector2.UnitX, shot, default), null, out var sound));
        Assert.Equal(soundId, sound.Def.Id);
        Assert.Equal(SoundRouter.BossCategory, sound.Def.Category);
        Assert.Equal(id == "pj_ash_lance", sound.Def.Alert);
        Assert.Equal(Vector2.UnitX, sound.Pos);
    }

    [Fact]
    public void LarvaSpit_PlaysAsMonster_SoTheBossStaysAudible()
    {
        var shot = Sim.Wp4Data.Defs.Projectiles.Get("pj_larva_spit");
        Assert.True(new SoundRouter(RealAudioDefs()).TryCue(new CueEvent(30, CueKind.EnemyShot, Vector2.UnitX, shot, default), null, out var sound));
        Assert.Equal("snd_larva_spit", sound.Def.Id);
        Assert.Equal("monster", sound.Def.Category);
    }

    [Theory]
    [InlineData("fx_ash_impact", "snd_ash_impact", 2)]
    [InlineData("fx_soul_impact", "snd_soul_impact", 2)]
    [InlineData("fx_ember_wake", "snd_isella_wake", 2)]
    [InlineData("fx_ash_rain_burst", "snd_isella_rain")]
    [InlineData("fx_royal_sentence", "snd_arken_sentence")]
    [InlineData("fx_venom_crush", "snd_venom_crush")]
    [InlineData("fx_morden_slam", "snd_morden_slam", 2)]
    public void BossSpell_PlaysAtImpact(string id, string soundId, int maxInstances = 1)
    {
        var router = new SoundRouter(RealAudioDefs());
        var fx = Sim.Wp4Data.Defs.Effects.Get(id);
        Assert.True(router.TryEffect(new FxEvent(30, fx, Vector2.UnitY, 1f, default), out var sound));
        Assert.Equal(soundId, sound.Def.Id);
        Assert.Equal(maxInstances, sound.Def.MaxInstances);
        Assert.Equal(Vector2.UnitY, sound.Pos);
        Assert.Equal(30, sound.Tick);
    }

    [Theory]
    [InlineData("healing_potion")]
    [InlineData("mana_potion")]
    [InlineData("rejuv_potion")]
    [InlineData("obj_elixir")]
    public void Potion_DropStagesHaveDistinctSpatialSounds(string id)
    {
        var defs = RealAudioDefs();
        var router = new SoundRouter(defs);
        var bottle = RealData.Kind<PickupDef>("pickups.json", "pickups").Single(p => p.Id == id);
        var reachable = AudioReach.Sounds(defs, null);
        void Check(CueKind kind, string file)
        {
            Assert.True(router.TryCue(new CueEvent(0, kind, Vector2.One, bottle), null, out var request));
            Assert.Equal(Vector2.One, request.Pos);
            Assert.Equal("pickup", request.Def.Category);
            Assert.Equal($"own/sound/effects/potion_{file}.wav", Assert.Single(request.Def.Files));
            Assert.Contains(request.Def, reachable);
        }
        Check(CueKind.PickupDropped, "cork");
        Check(CueKind.PotionFalling, "slosh");
        Check(CueKind.PickupLanded, "glass");
        if (id != "obj_elixir")
        {
            Assert.True(router.TryCue(new CueEvent(0, CueKind.PickupCollected, Vector2.One, bottle), null, out var collect));
            Assert.Equal("snd_invpot", collect.Def.Id);
        }
    }

    [Theory]
    [InlineData("reward_tome")]
    [InlineData("shrine_fascinating")]
    public void TomeAndBloodOath_ShareDropAndLandingSounds(string rewardId)
    {
        var defs = RealArtDefs.Defs;
        var router = new SoundRouter(defs);
        var reward = defs.Rewards.Get(rewardId);
        var book = reward.Object!.Def;
        var pos = new Vector2(120f, 40f);
        Assert.True(router.TryCue(new CueEvent(0, CueKind.PickupDropped, pos, book), null, out var rise));
        Assert.True(router.TryCue(new CueEvent(36, CueKind.PickupLanded, pos, book), null, out var land));
        Assert.Equal("own/sound/effects/tome_rise.wav", Assert.Single(rise.Def.Files));
        Assert.Equal("own/sound/effects/tome_land.wav", Assert.Single(land.Def.Files));
        Assert.Equal((pos, pos), (rise.Pos, land.Pos));
        Assert.Equal(("pickup", "pickup"), (rise.Def.Category, land.Def.Category));
        Assert.False(router.TryCue(new CueEvent(16, CueKind.PotionFalling, pos, book), null, out _));
    }

    [Fact]
    public void Tome_KeepsCollectAndOpen()
    {
        var sounds = RealArtDefs.Defs.SoundBindings.Rewards["reward_tome"];
        Assert.Equal(("snd_invbook", "snd_readbook"), (sounds.Collect!.Id, sounds.Open!.Id));
    }

    [Fact]
    public void Effects_IndexesCoverActiveOwnEffectsOutsideOssuary()
    {
        var defs = RealAudioDefs();
        var root = Path.Combine(RealData.RepoRoot(), "src", "DiabloDefenceRemastered", "OwnAssets", "sound");
        var index = SoundIndex.Read(Path.Combine(root, "effects.json"));
        Assert.Empty(index.Validate());
        var paths = defs.Sounds.All
            .Where(s => s.Category != "boss_voice")
            .SelectMany(s => s.Files).Distinct()
            .Where(path => path.StartsWith("own/sound/", StringComparison.Ordinal)
                && !path.StartsWith("own/sound/ossuary/", StringComparison.Ordinal));
        Assert.Equal(476, index.Files.Count);
        var all = SoundIndex.Merge(index, SoundIndex.Read(Path.Combine(root, "forest", "index.json")),
            SoundIndex.Read(Path.Combine(root, "shrine", "index.json")));
        Assert.All(paths, path => Assert.True(all.TryGet(path, out _), path));
        foreach (var f in index.Files)
        {
            Assert.Equal(44100, f.Rate);
            Assert.Equal(1, f.Channels);
            Assert.True(f.Samples > 0);
            Assert.Equal(44 + 2 * f.Samples, new FileInfo(Path.Combine(root, f.Path["own/sound/".Length..])).Length);
        }
    }

    [Fact]
    public void ElectricSpells_KeepMovementShotsAndParryDistinct()
    {
        var defs = RealAudioDefs();
        var b = defs.SoundBindings;
        var cues = new[]
        {
            (b.Weapons["teleport"].Fire!.Id, "warp"),
            (b.Weapons["lightning"].Fire!.Id, "bolt"),
            (b.Weapons["chain_lightning"].Fire!.Id, "chain"),
            (b.Projectiles["pj_sentry_bolt"].Fire!.Id, "sentry"),
            (b.Ui[UiKeys.Parry].Id, "parry")
        };
        foreach (var (id, name) in cues)
        {
            var sound = defs.Sounds.Get(id);
            Assert.Equal(Enumerable.Range(1, 3).Select(i => $"own/sound/effects/electric_{name}{i}.wav"), sound.Files);
            Assert.True(sound.AvoidRepeat);
        }
        Assert.Equal("snd_cbolt", b.Weapons["lightning_sentry"].Fire!.Id);
        Assert.Equal("snd_elecimp", b.Effects["fx_lightning_arc_hit"].Id);
    }

    [Fact]
    public void SentryShots_EndBeforeNextOrbEvenAtLowestPitch()
    {
        var defs = RealAudioDefs();
        var shot = defs.Sounds.Get(defs.SoundBindings.Projectiles["pj_sentry_bolt"].Fire!.Id);
        var index = SoundIndex.Read(Path.Combine(RealData.RepoRoot(), "src", "DiabloDefenceRemastered", "OwnAssets", "sound", "effects.json"));
        foreach (var file in shot.Files)
        {
            Assert.True(index.TryGet(file, out var info));
            Assert.True(info.DurationTicks(shot.Pitch * (1f - shot.PitchJitter)) < 0.26f * SoundMixer.TicksPerSecond);
        }
    }
}
