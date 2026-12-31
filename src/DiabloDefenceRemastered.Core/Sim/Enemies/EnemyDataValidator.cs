using DiabloDefenceRemastered.Core.Sim.Director;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

namespace DiabloDefenceRemastered.Core.Sim.Enemies;

/// <summary>
/// 적·스테이지 검사기 (설계서 6.14, WP4 몫). 정의끼리만 보므로 자원 없이 돈다.
/// <list type="bullet">
/// <item>13.5-13 예고: 큰 범위 즉발·돌진은 예고 ≥ <c>min_time</c>(자폭은 <c>fuse</c>), 무거운 근접 단일 대상은 타격 프레임까지 ≥ <c>heavy_melee_windup</c>(오류). 닿는 거리가 넘는 단일 근접은 경고.</item>
/// <item>13.5-14 크기(경고), 부품 슬롯 &gt; 12·쓰는 클립 없음(오류).</item>
/// <item>v0.9.4 보스 탄막(6.20 ②③⑧ — 13.5-13 보탬, 오류): <c>barrage</c> 가 든 패턴의 예고 &lt; <c>telegraph_min</c>, 순서 패턴에 조건 키, 조건 없는 패턴이 그 페이즈 순서에 없음,
/// 없는 순서 ID, 한 패턴에 <c>wall</c> 둘, <c>dash</c>·<c>teleport</c> 가 마지막이 아니거나 다른 여러 틱 동작과 같이 있음, <c>teleport.appear</c> &lt; <c>telegraph_min</c>.</item>
/// <item>13.5-15 시야(오류): 스테이지마다 주인공 빛 반경(정의와 <c>light_change</c>) 380 ≤ R ≤ 480, 나오는 <c>kite</c> 적의 띠 최대 + edge + ranged_margin ≤ R.</item>
/// <item>13.5-17 <c>include_bosses: true</c>(경고), 13.5-18 정예 방 리듬(경고), 13.5-23 ⑥ 방 이벤트 자리(<c>RoomEvents.CheckPlacement</c>).</item>
/// </list>
/// 오류 위치의 파일은 비운다 — 로더(WP7)가 정의 → 파일 표로 채운다(<c>RoomEvents.CheckPlacement</c> 와 같은 방식).
/// </summary>
public sealed class EnemyDataValidator : IDataValidator
{
    public string Name => "enemies";

    /// <summary>13.5-15 의 빛 반경 범위(기획 10.5-3 하한, 화면 가로 반폭). 하한 380 → 300(2026-11-29 사용자 "시야도 300 으로 바꾸자 기본은").</summary>
    public const float MinLight = 300f, MaxLight = 480f;

    public void Validate(GameDefs defs, ValidationContext ctx)
    {
        var rules = defs.Rules.Enemies?.TelegraphRequired ?? new TelegraphRequiredDef();
        var heroRadius = defs.Rules.Hero is { } h && h.Class.IsBound ? h.Class.Def.Radius : 14f;
        for (var i = 0; i < defs.Enemies.Count; i++)
            CheckEnemy(defs, defs.Enemies[i], i, rules, heroRadius, ctx);
        CheckAffixes(defs, ctx);
        for (var i = 0; i < defs.Stages.Count; i++)
        {
            var stage = defs.Stages[i];
            CheckSight(defs, stage, ctx);
            if (defs.Rules.Rooms is { } rooms)
                foreach (var e in RoomEvents.CheckPlacement(stage, rooms)) ctx.Add(e);
            CheckRhythm(stage, ctx);
            if (stage.UniqueAffixes is < 1 or > AffixSlots.MaxAffixes)
                ctx.Add("", $"$.stages[{i}].unique_affixes", $"스테이지 '{stage.Id}': unique_affixes {stage.UniqueAffixes} 는 1~{AffixSlots.MaxAffixes} 이어야 한다");
        }
        var uniqueAffixes = defs.Rules.Ranks?.Unique.Affixes ?? 0;
        if (uniqueAffixes > AffixSlots.MaxAffixes || defs.Rules.Ranks?.Elite.Affixes > AffixSlots.MaxAffixes)
            ctx.Add("", "$.rules.ranks", $"등급 affixes 는 {AffixSlots.MaxAffixes} 까지(Enemy.AffixIdx 칸 수)");
    }

    /// <summary>
    /// 접두사(2026-11-14 디아2식, 기획 9.1~9.3, 오류): <c>ranks</c> 값은 elite·unique, <c>alpha</c> 0~1, <c>extra_shots</c> ≥ 0,
    /// <c>teleport_ability</c> 나타날 자리 예고 ≥ <c>telegraph_min</c>. 접두사가 있는데 정예가 받을 것이 없으면 경고. 우두머리 이름 낱말은 표마다 1024 개까지.
    /// </summary>
    private static void CheckAffixes(GameDefs defs, ValidationContext ctx)
    {
        var telegraphMin = defs.Rules.Enemies?.Barrage.TelegraphMin ?? 0.4f;
        var anyElite = false;
        for (var i = 0; i < defs.Affixes.Count; i++)
        {
            var a = defs.Affixes[i];
            var path = $"$.affixes[{i}]";
            void Err(string msg) => ctx.Add("", path, $"접두사 '{a.Id}': {msg}");
            foreach (var r in a.Ranks)
                if (r is not (DirectorSpawns.AffixRankElite or DirectorSpawns.AffixRankUnique)) Err($"ranks 값 '{r}' 은 elite·unique 가 아니다");
            if (a.Alpha is < 0f or > 1f) Err($"alpha {a.Alpha} 는 0~1 이어야 한다");
            if (a.ExtraShots < 0) Err($"extra_shots {a.ExtraShots} 는 0 이상이어야 한다");
            foreach (var pd in a.Behaviors)
                if (pd.Instance is TeleportAbility ta && ta.Params.Teleport.Appear < telegraphMin)
                    Err($"teleport_ability.teleport.appear {ta.Params.Teleport.Appear}s < telegraph_min {telegraphMin}s(6.20 ⑧)");
            anyElite |= a.AllowsRank(DirectorSpawns.AffixRankElite);
        }
        if (defs.Affixes.Count > 0 && !anyElite)
            ctx.Add("", "$.affixes", "정예(elite)가 받을 접두사가 없다 — 챔피언 무리가 접두사 없이 나온다", DataSeverity.Warning);
        if (defs.Rules.Ranks?.UniqueNames is { } names && (names.First.Count > 1024 || names.Second.Count > 1024 || names.Title.Count > 1024))
            ctx.Add("", "$.rules.ranks.unique_names", "낱말 표는 1024 개까지(Enemy.NameRoll 10 비트)");
    }

    private static void CheckEnemy(GameDefs defs, EnemyDef def, int index, TelegraphRequiredDef rules, float heroRadius, ValidationContext ctx)
    {
        var path = $"$.enemies[{index}]";
        void Err(string msg) => ctx.Add("", path, $"적 '{def.Id}': {msg}");
        void Warn(string msg) => ctx.Add("", path, $"적 '{def.Id}': {msg}", DataSeverity.Warning);

        if (def.FrontGuard is < 0 or > 1) Err("front_guard는 0~1이어야 한다");
        if (def.HeavyHit is <= 0 or > 1) Err("heavy_hit은 0보다 크고 1 이하여야 한다");
        if (def.Rest is < 0f or > 5f || def.Phases.Any(phase => phase.Rest is < 0f or > 5f)) Err("rest는 0~5초여야 한다");
        if ((def.Rest > 0f || def.Phases.Any(phase => phase.Rest > 0f)) && def.Rank != DefRank.Miniboss) Err("rest는 중간 보스만 쓴다(순서가 있는 보스는 순서의 쉼을 쓴다)");
        if (def.DropBehind is < 0f or > 160f) Err("drop_behind는 0~160이어야 한다");
        if (def.Hurry is { } hurry && (hurry.SpeedMul < 1f || hurry.From < 0f || hurry.Full <= hurry.From))
            Err("hurry는 speed_mul이 1 이상, 0 ≤ from < full이어야 한다");
        // 13.5-14 크기
        var maxScale = defs.Rules.Ranks?.MaxScale ?? 1.6f;
        if (def.Scale is < 0.65f or > 1.6f) Warn($"scale {def.Scale} 이 0.65~1.6 밖이다(13.5-14)");
        var rankMul = def.Rank == DefRank.Normal && def.EliteEligible ? defs.Rules.Ranks?.Unique.Scale ?? 1f : 1f;
        if (def.Scale * rankMul > maxScale + 1e-4f) Warn($"scale {def.Scale} × 등급 {rankMul} > max_scale {maxScale} — 생성 때 잘린다(13.5-14)");

        // 정해진 순서(6.20 ③): 페이즈마다 순서 ID 는 그 페이즈 완성 목록에, 순서 패턴은 조건 없음, 조건 없는 패턴은 그 페이즈 순서에
        var sequenceOk = CheckSequences(def, Err);

        // 슬롯 수(접두사 최대 3개 — 부품을 가진 접두사 중 큰 셋)
        var affixParts = defs.Affixes.All.Select(a => a.Behaviors.Count).OrderByDescending(n => n).Take(AffixSlots.MaxAffixes).Sum();
        EnemyKit? kit = null;
        if (sequenceOk)
        {
            try { kit = EnemyKit.Build(def, index, []); }
            catch (InvalidOperationException ex) { Err(ex.Message); }
        }
        if (kit is not null && kit.Count + (def.Rank == DefRank.Normal ? affixParts : 0) > PartSlots.SlotCount)
            Err($"부품 슬롯 {kit.Count} + 접두사 {affixParts} > {PartSlots.SlotCount}(6.6)");

        var set = def.Sprites.IsBound ? def.Sprites.Def : null;
        if (def.BrokenGuardSprites is { IsBound: true } broken && set is not null)
        {
            if (def.FrontGuard <= 0f) Err("broken_guard_sprites에는 front_guard가 필요하다");
            var alt = broken.Def;
            if (alt.BodyHeight != set.BodyHeight || alt.BaseRadius != set.BaseRadius ||
                alt.Clips.Attack?.EventFrame != set.Clips.Attack?.EventFrame ||
                (alt.Clips.Attack?.FrameTime ?? alt.FrameTime) != (set.Clips.Attack?.FrameTime ?? set.FrameTime))
                Err("방패 파괴 전후에 체격과 공격 시점이 일치해야 한다");
        }
        var contact = (def.Radius ?? MathF.Round((set?.BaseRadius ?? 12f) * def.Scale)) + heroRadius;
        var animSpeed = def.AnimSpeed > 0f ? def.AnimSpeed : 1f;

        foreach (var pd in def.Behaviors)
        {
            if (pd.Trigger is not null && pd.Instance is IEnemyAction ta) CheckAction(ta, null, def, rules, Err);
            switch (pd.Instance)
            {
                case SelfDestruct sd when Base(sd.Params.Damage, def) >= rules.MinDamage && sd.Params.Fuse < rules.MinTime:
                    Err($"self_destruct 피해 {Base(sd.Params.Damage, def)} — fuse {sd.Params.Fuse}s < {rules.MinTime}s(13.5-13)");
                    break;
                case Charge ch when Base(ch.Params.Damage, def) >= rules.MinDamage && (ch.Params.Telegraph?.Time ?? 0f) < rules.MinTime:
                    Err($"charge 피해 {Base(ch.Params.Damage, def)} — 예고 {ch.Params.Telegraph?.Time ?? 0f}s < {rules.MinTime}s(13.5-13)");
                    break;
                case ChaseMelee cm:
                {
                    if (cm.Params.GrabEvery > 0 && set?.Clips.Special?.EventFrame is not > 0)
                        Err("붙잡기에는 special 클립과 타격 프레임이 필요하다");
                    var reach = cm.Params.Reach + cm.Params.HitSlack;
                    if (reach > rules.MeleeReachOverContact) Warn($"chase_melee 닿는 거리 여분 {reach} > {rules.MeleeReachOverContact}(6.5)");
                    var dmg = Base(cm.Params.Damage, def);
                    if (dmg >= rules.HeavyMeleeDamage)
                    {
                        var windup = Windup(set, ClipKind.Attack, cm.Params.EventFrame) / animSpeed;
                        if (windup < rules.HeavyMeleeWindup) Err($"chase_melee 피해 {dmg} — 타격까지 {windup:0.00}s < {rules.HeavyMeleeWindup}s(13.5-13)");
                    }
                    break;
                }
                case CommandAura { Params.IncludeBosses: true }:
                case WarCry { Params.IncludeBosses: true }:
                    Warn($"{pd.Type} 의 include_bosses: true — 보스·중간 보스에게도 걸린다(13.5-17)");
                    break;
            }
            if (pd.Instance is ShootProjectile or WarCry && set?.Clips.Get(pd.Instance is ShootProjectile sp ? sp.Params.Clip : ((WarCry)pd.Instance).Params.Clip) is null)
                Err($"{pd.Type} 가 쓰는 클립이 그림 묶음 '{def.Sprites.Id}' 에 없다");
        }

        var barrage = defs.Rules.Enemies?.Barrage ?? new BarrageRulesDef();
        var patternLists = new List<IReadOnlyList<PatternDef>> { def.Patterns };
        foreach (var ph in def.Phases) patternLists.Add(ph.Patterns);
        foreach (var list in patternLists)
            foreach (var pattern in list)
            {
                if (set is not null && set.Clips.Get(pattern.Clip ?? ClipKind.Attack) is null)
                    Err($"패턴 '{pattern.Id}' 의 클립 {pattern.Clip ?? ClipKind.Attack} 이 그림 묶음 '{def.Sprites.Id}' 에 없다");
                if (pattern.PreferredRange is { } band && (band.Length != 2 || band[0] < 0 || band[1] < band[0]))
                    Err($"패턴 '{pattern.Id}' preferred_range는 [최소, 최대] 거리여야 한다");
                CheckBarragePattern(pattern, barrage, Err);
                for (var a = 0; a < pattern.Actions.Count; a++)
                {
                    if (pattern.Actions[a].Instance is not IEnemyAction act) continue;
                    CheckAction(act, pattern, def, rules, Err);
                    if (act is MeleeSlam { Params.Radius: null } ms && Base(ms.Params.Damage, def) >= rules.HeavyMeleeDamage)
                    {
                        var windup = Windup(set, pattern.Clip ?? ClipKind.Attack, pattern.EventFrame) / animSpeed;
                        if (windup < rules.HeavyMeleeWindup)
                            Err($"패턴 '{pattern.Id}' 단일 근접 피해 {Base(ms.Params.Damage, def)} — 타격까지 {windup:0.00}s < {rules.HeavyMeleeWindup}s(13.5-13)");
                        if (ms.Params.Reach > rules.MeleeReachOverContact)
                            Warn($"패턴 '{pattern.Id}' 단일 근접 닿는 거리 여분 {ms.Params.Reach} > {rules.MeleeReachOverContact}(6.5)");
                    }
                }
            }
        _ = contact;
    }

    /// <summary>예고 필수 동작(범위 즉발·돌진)의 예고 시간. 패턴 예고가 있으면 그것, 없으면 동작 자체의 예고.</summary>
    private static void CheckAction(IEnemyAction act, PatternDef? pattern, EnemyDef def, TelegraphRequiredDef rules, Action<string> err)
    {
        var where = pattern is null ? "trigger 동작" : $"패턴 '{pattern.Id}'";
        switch (act)
        {
            case MeleeSlam { Params.Radius: not null } ms when Base(ms.Params.Damage, def) >= rules.MinDamage:
                if ((pattern?.Telegraph?.Time ?? 0f) < rules.MinTime)
                    err($"{where} 범위 내려치기 피해 {Base(ms.Params.Damage, def)} — 예고 {pattern?.Telegraph?.Time ?? 0f}s < {rules.MinTime}s(13.5-13)");
                break;
            case TelegraphedBlast tb when Base(tb.Params.Damage, def) >= rules.MinDamage:
                var t = MathF.Max(tb.Params.Telegraph?.Time ?? 0f, pattern?.Telegraph?.Time ?? 0f);
                if (t < rules.MinTime) err($"{where} telegraphed_blast 피해 {Base(tb.Params.Damage, def)} — 예고 {t}s < {rules.MinTime}s(13.5-13)");
                break;
            case Dash d when Base(d.Params.Damage, def) >= rules.MinDamage:
                var dt = MathF.Max(d.Params.Telegraph?.Time ?? 0f, pattern?.Telegraph?.Time ?? 0f);
                if (dt < rules.MinTime) err($"{where} dash 피해 {Base(d.Params.Damage, def)} — 예고 {dt}s < {rules.MinTime}s(13.5-13)");
                break;
        }
    }

    private static float Base(float? damage, EnemyDef def) => damage ?? def.Damage;

    /// <summary>
    /// 패턴 하나의 탄막 규칙(6.20 ②⑧): <c>barrage</c> 가 들면 예고 ≥ <c>telegraph_min</c>(투사체라도 — 기획 12.6 v0.9.5), <c>wall</c> 은 하나만,
    /// 상태를 쓰는 여러 틱 동작(<c>dash</c>·<c>teleport</c>)은 마지막 하나이고 다른 여러 틱 동작과 같이 못 둠, <c>teleport.appear</c> ≥ <c>telegraph_min</c>.
    /// </summary>
    private static void CheckBarragePattern(PatternDef pattern, BarrageRulesDef rules, Action<string> err)
    {
        var where = $"패턴 '{pattern.Id}'";
        var barrages = 0;
        var walls = 0;
        var multi = 0;
        for (var a = 0; a < pattern.Actions.Count; a++)
        {
            if (pattern.Actions[a].Instance is not IEnemyAction act) continue;
            if (act is Barrage b)
            {
                barrages++;
                if (b.Params.Shape == BarrageShape.Wall) walls++;
            }
            if (act.MultiTick) multi++;
            if (act.OwnsState && a != pattern.Actions.Count - 1)
                err($"{where}: 여러 틱 동작 '{pattern.Actions[a].Type}' 은 actions 의 마지막에만(6.20 ②)");
            if (act is Teleport tp && tp.Params.Appear < rules.TelegraphMin)
                err($"{where}: teleport appear {tp.Params.Appear}s < {rules.TelegraphMin}s(나타날 자리 예고 필수, 6.20 ⑧)");
        }
        if (pattern.Actions.Count > 0 && pattern.Actions[^1].Instance is IEnemyAction { OwnsState: true } && multi > 1)
            err($"{where}: '{pattern.Actions[^1].Type}' 는 다른 여러 틱 동작과 같이 둘 수 없다(6.20 ②)");
        if (walls > 1) err($"{where}: wall 탄막은 한 패턴에 하나만(빈틈 자리를 행동 상태 하나에 둠, 6.20 ①)");
        if (barrages > 0 && (pattern.Telegraph?.Time ?? 0f) < rules.TelegraphMin)
            err($"{where}: barrage 예고 {pattern.Telegraph?.Time ?? 0f}s < {rules.TelegraphMin}s(탄막 첫 발 예고 필수, 6.20 ②)");
    }

    /// <summary>정해진 순서 검사(6.20 ③). 순서 ID 가 목록에 다 있으면 참(그래야 부품 표를 만들 수 있다).</summary>
    private static bool CheckSequences(EnemyDef def, Action<string> err)
    {
        var ok = true;
        var lists = new List<IReadOnlyList<PatternDef>> { def.Patterns };
        foreach (var ph in def.Phases) lists.Add(ph.Patterns.Count > 0 || ph.Remove.Count > 0 ? ph.Patterns : lists[^1]);
        var seqs = new List<SequenceDef?> { def.Sequence };
        foreach (var ph in def.Phases) seqs.Add(ph.Sequence);
        for (var p = 0; p < lists.Count; p++)
        {
            var where = p == 0 ? "sequence" : $"phases[{p - 1}].sequence";
            var list = lists[p];
            var seq = seqs[p];
            var inSeq = new HashSet<string>(StringComparer.Ordinal);
            if (seq is not null)
            {
                if (seq.Steps.Count == 0) err($"{where}: steps 가 비었다");
                if (seq.Ranged is { Approach: not 0f }) err($"{where}.ranged: 원거리 대체 공격에는 approach를 두지 않는다");
                if (seq.Pursuit is { } chase && (chase.Approach != 0f || list.FirstOrDefault(x => x.Id == chase.Pattern) is { } lunge && lunge.Actions.LastOrDefault()?.Instance is not Dash))
                    err($"{where}.pursuit: approach 없이 dash로 끝나는 패턴이어야 한다");
                var i = 0;
                foreach (var step in seq.AllSteps())
                {
                    var path = i < seq.Steps.Count ? $"{where}.steps[{i}]" : ReferenceEquals(step, seq.Pursuit) ? $"{where}.pursuit" : $"{where}.ranged";
                    i++;
                    var id = step.Pattern;
                    inSeq.Add(id);
                    if (step.Wait < 0f) err($"{path}: wait 은 0 이상이어야 한다");
                    if (step.Approach < 0f) err($"{path}: approach는 0 이상이어야 한다");
                    if (step.PairNext && (i >= seq.Steps.Count || seq.Steps[i].PairNext ||
                        (step.Approach > 0f) == (seq.Steps[i].Approach > 0f)))
                        err($"{path}: pair_next는 근접기와 원거리기 한 쌍의 첫 칸에만 둔다");
                    var found = list.FirstOrDefault(x => string.Equals(x.Id, id, StringComparison.Ordinal));
                    if (found is null)
                    {
                        err($"{path}: 패턴 '{id}' 가 그 페이즈 패턴 목록에 없다(6.20 ③)");
                        ok = false;
                    }
                    else if (!PatternAbility.Unconditioned(found))
                        err($"{path}: 순서 패턴 '{id}' 에 조건 키(cooldown·hp_once·range_band·clear_sight)를 두지 않는다(6.20 ③)");
                }
            }
            // 조건 없는 패턴은 그 페이즈 순서에(아니면 쉼 없이 되풀이되거나 쓰이지 않는다). 순서가 하나도 없는 적은 지금 규칙 그대로(조건 없는 패턴 = 늘 시작)
            if (seqs.TrueForAll(s => s is null)) continue;
            foreach (var pattern in list)
                if (PatternAbility.Unconditioned(pattern) && (pattern.Id is null || !inSeq.Contains(pattern.Id)))
                    err($"{(p == 0 ? "patterns" : $"phases[{p - 1}]")}: 조건 없는 패턴 '{pattern.Id}' 가 그 페이즈 순서에 없다(6.20 ③)");
        }
        return ok;
    }

    /// <summary>공격 시작부터 이벤트 프레임까지(초, 배율 전) = (event_frame − 1) × 프레임 시간.</summary>
    private static float Windup(SpriteSetDef? set, ClipKind clip, int? eventFrame)
    {
        var c = set?.Clips.Get(clip);
        if (c is null) return 0f;
        var f = eventFrame ?? c.EventFrame ?? 0;
        return f >= 1 ? (f - 1) * (c.FrameTime ?? set!.FrameTime) : 0f;
    }

    /// <summary>
    /// 13.5-15: 빛 반경 범위. 예전엔 나오는 <c>kite</c> 적의 띠 최대 + edge + ranged_margin ≤ 빛 반경도 봤는데 2026-11-29 시야를 300 으로 줄이며 뺐다
    /// (사용자 결정 "띠는 그대로" — 원거리 적 띠 220~320 이 시야 끝을 넘는다. 원거리 적은 또렷이 보일 때만 쏘고(<c>SeenClearly</c>) 안 보이면 다가가 시야를 되찾으니 어둠 속에서 쏘지 않는다).
    /// </summary>
    private static void CheckSight(GameDefs defs, StageDef stage, ValidationContext ctx)
    {
        var radii = new List<float> { stage.Lighting.HeroLight.Radius };
        foreach (var e in stage.Events)
            if (e.Params is LightChangeParams lc)
                foreach (var s in lc.Set)
                    if (s.Path == "hero_light.radius" && s.Value.Length == 1) radii.Add(s.Value[0]);
        foreach (var r in radii)
            if (r < MinLight || r > MaxLight)
                ctx.Add("", "$.lighting", $"스테이지 '{stage.Id}': 주인공 빛 반경 {r} 이 {MinLight}~{MaxLight} 밖이다(13.5-15)");
    }

    /// <summary>13.5-18(경고, 방 판): 정예 방끼리·마지막 정예 방과 보스 방 사이 일반 방 1개 미만, 정예 방 t 시작끼리 2:00 미만, 정예 방 구간이 바로 앞 구간보다 큼.</summary>
    private static void CheckRhythm(StageDef stage, ValidationContext ctx)
    {
        var rooms = stage.Rooms;
        var lastElite = -1;
        for (var i = 0; i < rooms.Count; i++)
        {
            var r = rooms[i];
            if (r.Kind == RoomKind.Normal) continue;
            if (lastElite >= 0)
            {
                var normals = 0;
                for (var j = lastElite + 1; j < i; j++) if (rooms[j].Kind == RoomKind.Normal) normals++;
                if (normals < 1) ctx.Add("", $"$.rooms[{i}]", $"스테이지 '{stage.Id}': 방 {r.Number} 앞 정예 방과의 사이에 일반 방이 없다(13.5-18)", DataSeverity.Warning);
                if (r.Kind == RoomKind.Elite && r.From.Seconds - rooms[lastElite].From.Seconds < 120f)
                    ctx.Add("", $"$.rooms[{i}]", $"스테이지 '{stage.Id}': 정예 방 t 시작 간격 < 2:00(13.5-18)", DataSeverity.Warning);
            }
            if (r.Kind == RoomKind.Elite)
            {
                lastElite = i;
                CheckEliteIntervals(stage, i, ctx);
            }
        }
    }

    private static void CheckEliteIntervals(StageDef stage, int roomIndex, ValidationContext ctx)
    {
        var room = stage.Rooms[roomIndex];
        var from = room.From.Seconds;
        var to = room.To?.Seconds ?? from;
        SpawnIntervalDef? before = null;
        foreach (var iv in stage.SpawnIntervals)
        {
            if (iv.During is not null) continue;
            var a = iv.From?.Seconds ?? 0f;
            var b = iv.To?.Seconds ?? float.PositiveInfinity;
            if (b <= from && (before is null || (before.To?.Seconds ?? 0f) < b)) before = iv;
        }
        if (before is null) return;
        foreach (var iv in stage.SpawnIntervals)
        {
            if (iv.During is not null) continue;
            var a = iv.From?.Seconds ?? 0f;
            var b = iv.To?.Seconds ?? float.PositiveInfinity;
            if (b <= from || a >= to) continue;
            if (iv.MaxAlive > before.MaxAlive || iv.PerSecond > before.PerSecond)
                ctx.Add("", "$.spawn_intervals", $"스테이지 '{stage.Id}': 정예 방 {room.Number} 의 구간({iv.From}~{iv.To})이 바로 앞 구간보다 크다(13.5-18)", DataSeverity.Warning);
        }
    }
}
