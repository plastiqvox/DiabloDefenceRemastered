using System.Globalization;
using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Heroes;
using DiabloDefenceRemastered.Core.Sim.Progression;
using DiabloDefenceRemastered.Loading;
using DiabloDefenceRemastered.Rendering;
using Microsoft.Xna.Framework.Graphics;

namespace DiabloDefenceRemastered.UI;

/// <summary>보스 막대 한 줄(8.2): 큰 막대(480×10) 또는 작은 막대(320×6).</summary>
public readonly record struct BossBarLine(string Name, float Ratio, bool Big, bool Boss = false);   // Boss = 등급 보스(2026-11-28 — 중간 보스와 막대 모양을 가름)

/// <summary>방 줄 칸 하나(8.2): 지난 방(보상 아이콘), 지금 방(밝은 테), 앞 방(종류 표시).</summary>
public readonly record struct RoomStripCell(int Number, RoomKind Kind, bool Past, bool Current, string? RewardId);

/// <summary>머리 위에 두 줄이 안 들어가면 같은 적의 발밑에 붙인다.</summary>
internal readonly record struct EnemyPlate(EntityId Id, Vector2 Foot, float Height, string Name, string? Affix, Rgb Ink, Rgb Detail, float Alpha)
{
    public void Draw(UiCanvas c, List<RectF>? occupied, Dictionary<EntityId, PlateMotion>? motions = null, int tick = 0)
    {
        if (Foot.X < -24 || Foot.X > Theme.Width + 24 || Foot.Y < 0 || Foot.Y - Height > Theme.Height) return;
        var title = c.MeasureText(Name, 12f);
        var sub = Affix is null ? Vector2.Zero : c.MeasureText(Affix, 10f);
        var half = Math.Max(title.X, sub.X) / 2 + 4;
        var line = Math.Max(14f, title.Y);
        var h = (Affix is null ? title.Y : line + sub.Y) + 4;
        var x = Math.Clamp(Foot.X, half + 4, Theme.Width - half - 4);
        var head = Foot.Y - Height;
        var bottom = Theme.Height - h - 4;
        var top = FreeY(Math.Min(head - h - 3, bottom), up: true);
        var below = FreeY(Foot.Y + 9, up: false);
        var lower = top < 4 || (head - top - h > 24 && below <= bottom);
        var y = lower ? below : top;
        if (motions is not null)
        {
            if (!motions.TryGetValue(Id, out var motion)) motions[Id] = motion = new();
            y = Foot.Y + motion.Step(tick, lower, top - Foot.Y, below - Foot.Y);
        }
        y = Math.Clamp(y, 4, bottom);
        var plate = new RectF(x - half, y, x + half, y + h);
        occupied?.Add(plate.Inflate(4));

        // 다른 이름표를 피하다가 이미 지나온 HUD 자리에 들어가면 거기서 다시 찾는다.
        float FreeY(float start, bool up)
        {
            if (occupied is null) return start;
            for (var i = 0; i < occupied.Count; i++)
            {
                var box = occupied[i];
                if (box.X1 <= x - half || box.X0 >= x + half || start >= box.Y1 || start + h <= box.Y0) continue;
                start = up ? box.Y0 - h - 1 : box.Y1 + 1;
                i = -1;
            }
            return start;
        }
        var pin = Math.Clamp(Foot.X, plate.X0 + 4, plate.X1 - 4);
        var tip = plate.Center.Y > Foot.Y - Height / 2 ? plate.Y0 - 4 : plate.Y1 + 4;
        if (tip < head - 5 || tip > Foot.Y + 5)
        {
            var anchor = Math.Clamp(tip, head, Foot.Y);
            c.Fill(new RectF(pin - .5f, Math.Min(tip, anchor), pin + .5f, Math.Max(tip, anchor)), Ink, .65f * Alpha);
        }
        Ui.Stud(c, pin, tip, Ink, Alpha);
        var at = new Vector2(x - title.X / 2, y + 2);
        c.Text(Name, at + Vector2.One, 12f, Theme.Black, Alpha);
        c.Text(Name, at, 12f, Ink, Alpha);
        if (Affix is null) return;
        at = new Vector2(x - sub.X / 2, y + 2 + line);
        c.Text(Affix, at + Vector2.One, 10f, Theme.Black, Alpha);
        c.Text(Affix, at, 10f, Detail, Alpha);
    }
}

/// <summary>
/// HUD 가 그리는 값 (설계서 8.2, 기획 12.1). 그림과 나눈 순수 계산이라 그래픽 없이 시험한다.
/// 알림 문구는 <c>World.Banner</c> 가 유일한 출처다(감독 WP4 가 씀).
/// </summary>
public sealed record HudModel
{
    public int Level { get; init; }
    public float XpRatio { get; init; }
    public float Hp { get; init; }
    public float MaxHp { get; init; }
    /// <summary>마나·최대 마나(2026-11-15 — 체력 구슬 옆 마나 구슬. 최대가 0 이면 구슬을 그리지 않음).</summary>
    public float Mana { get; init; }
    public float MaxMana { get; init; }
    public int Kills { get; init; }
    /// <summary>지갑(v0.9 — <c>Hero.Gold</c>, 상인에게 쓰는 금화. 얻은 금화 누적 <c>RunStats.Gold</c> 가 아니다 — 기획 12.1).</summary>
    public int Gold { get; init; }
    /// <summary>물약 칸의 물약 수(v0.9.1 — v0.8 의 허리띠 수. 물약 칸 그리기·<c>2/3</c> 는 WP6).</summary>
    public int Potions { get; init; }
    /// <summary>물약 칸 수(<c>rules.hero.potions</c> 의 지금 칸 — 규칙이 없으면 0).</summary>
    public int PotionSlots { get; init; }
    /// <summary>마시는 중이면 회복이 끝났을 때의 체력 비율(구슬 위 차오름 띠 — 기획 12.1), 아니면 −1.</summary>
    public float HealTarget { get; init; } = -1f;
    /// <summary>마나·회복 물약 수와 회복 칸 수(2026-11-15 — 마나 칸 수 = <see cref="PotionSlots"/>).</summary>
    public int ManaPotions { get; init; }
    public int RejuvPotions { get; init; }
    public int RejuvSlots { get; init; }
    /// <summary>마나 물약을 마시는 중이면 끝났을 때의 마나 비율(마나 구슬 차오름 띠), 아니면 −1.</summary>
    public float ManaTarget { get; init; } = -1f;
    public float Stamina { get; init; }
    public float MaxStamina { get; init; }
    public float DashCost { get; init; }
    public bool Dashing { get; init; }
    public bool Sprinting { get; init; }
    /// <summary>"못 함" 뒤 0.2s(칸 테가 모두 붉음 — <see cref="Hud.BlinkDeniedTicks"/>).</summary>
    public bool BlinkDenied { get; init; }
    public int WeaponSlotsOpen { get; init; }
    public int PassiveSlotsOpen { get; init; }
    /// <summary><c>대성당 4 / 9</c>(방 없는 월드는 null).</summary>
    public string? RoomLine { get; init; }
    /// <summary>방 상태 줄(생존 남은 시간·남은 적 수·다음 방 선택).</summary>
    public string? RoomStatus { get; init; }
    public IReadOnlyList<RoomStripCell> RoomStrip { get; init; } = [];
    public IReadOnlyList<BossBarLine> BossBars { get; init; } = [];
    /// <summary><c>World.BossBars</c> 가 4줄을 넘음(8.2 — 로그 경고 한 번).</summary>
    public bool BossBarsOverflow { get; init; }
    public string? Banner { get; init; }

    /// <summary>보스 막대 최대 줄 수(중간 보스 3 + 최종 보스, 8.2).</summary>
    public const int MaxBossBars = 4;

    public static HudModel From(World world, RunState? run)
    {
        var hero = world.Hero;
        var prog = world.Progression;
        var live = 0;
        foreach (var e in world.Enemies.Items)
            if (!e.Removed && !e.Dead) live++;

        var bars = BossLines(world, out var overflow);
        var banner = world.Banner.IsActive(world.Tick) ? world.Banner.Text : null;

        var blink = world.Defs.Rules.Hero?.Blink;

        string? roomLine = null;
        IReadOnlyList<RoomStripCell> strip = [];
        if (world.Room is { } room && run is not null)
        {
            // 길 스테이지에는 셀 방이 없다.
            roomLine = world.Road is null ? RunText.RoomLine(run.Act.Act, room.Plan.Number) : RunText.ActName(run.Act.Act);
            if (world.Road is null) strip = Strip(run);
        }

        return new HudModel
        {
            Level = prog?.Level ?? 1,
            XpRatio = prog is { XpToNext: > 0 } p ? p.Xp / (float)p.XpToNext : 0f,
            Hp = hero.Hp,
            MaxHp = hero.MaxHp,
            Mana = hero.Mana,
            MaxMana = MathF.Max(0f, hero.Stats[StatKey.MaxMana]),
            Kills = world.RunStats.Kills,
            Gold = hero.Gold,
            Potions = hero.Potions,
            PotionSlots = world.Defs.Rules.Hero?.Potions?.Capacity(hero.PotionSlotsLevel) ?? 0,
            HealTarget = hero.Heal.Active && hero.MaxHp > 0f ? Math.Clamp((hero.Hp + hero.Heal.Remaining) / hero.MaxHp, 0f, 1f) : -1f,
            ManaPotions = hero.ManaPotions,
            RejuvPotions = hero.RejuvPotions,
            RejuvSlots = world.Defs.Rules.Hero?.Potions?.RejuvSlots ?? 0,
            ManaTarget = hero.ManaHeal.Active && hero.Stats[StatKey.MaxMana] > 0f
                ? Math.Clamp((hero.Mana + hero.ManaHeal.Remaining) / hero.Stats[StatKey.MaxMana], 0f, 1f) : -1f,
            Stamina = hero.Stamina,
            MaxStamina = HeroBlink.MaxStamina(world),
            DashCost = blink is null ? 0f : HeroBlink.Cost(hero, blink),
            Dashing = hero.DashTime > 0f,
            Sprinting = hero.Sprinting,
            BlinkDenied = world.Tick - hero.BlinkDeniedTick < Hud.BlinkDeniedTicks,
            WeaponSlotsOpen = Math.Clamp(hero.WeaponSlotsOpen, 0, WeaponSlots.SlotCount),
            PassiveSlotsOpen = Math.Clamp(hero.PassiveSlotsOpen, 0, PassiveSlots.SlotCount),
            RoomLine = roomLine,
            RoomStatus = RunText.RoomStatus(world, live),
            RoomStrip = strip,
            BossBars = bars,
            BossBarsOverflow = overflow,
            Banner = banner,
        };
    }

    /// <summary>
    /// 보스 막대(8.2 v0.5.3): <c>Final</c> 인 줄이 맨 위 큰 막대, 나머지는 등장 순서로 작은 막대. <c>Final</c> 이 없으면 첫 줄이 큰 막대.
    /// 4줄을 넘으면 <c>Final</c> 과 먼저 나온 중간 보스 3줄만. 체력은 그 적에서 읽는다(없어진 적은 건너뜀).
    /// </summary>
    public static IReadOnlyList<BossBarLine> BossLines(World world, out bool overflow)
    {
        var list = world.BossBars;
        overflow = list.Count > MaxBossBars;
        var lines = new List<BossBarLine>(Math.Min(list.Count, MaxBossBars));
        var finalIndex = -1;
        for (var i = 0; i < list.Count; i++)
            if (list[i].Final) { finalIndex = i; break; }
        var bigIndex = finalIndex >= 0 ? finalIndex : 0;
        if (list.Count > 0) AddLine(bigIndex, true);
        for (var i = 0; i < list.Count && lines.Count < MaxBossBars; i++)
            if (i != bigIndex && !(finalIndex >= 0 && list[i].Final)) AddLine(i, false);
        return lines;

        void AddLine(int i, bool big)
        {
            var bar = list[i];
            if (world.Enemies.Get(bar.Id) is not { } e) return;
            lines.Add(new BossBarLine(bar.Name, e.MaxHp > 0f ? Math.Clamp(e.Hp / e.MaxHp, 0f, 1f) : 0f, big, e.Def.Rank == Core.Defs.DefRank.Boss));
        }
    }

    /// <summary>방 줄(8.2): 지금 액트 <c>rooms</c> 원소마다 — 지난 방 = 그 방 기록의 보상, 지금 방 = 밝은 테, 앞 방 = 종류.</summary>
    public static IReadOnlyList<RoomStripCell> Strip(RunState run)
    {
        var act = run.Act;
        var cells = new RoomStripCell[act.Rooms.Count];
        for (var i = 0; i < act.Rooms.Count; i++)
        {
            var plan = act.Rooms[i];
            string? reward = null;
            if (i < run.RoomIndex)
                foreach (var r in run.Rooms)
                    if (r.Act == act.ActNumber && r.Number == plan.Number) reward = r.RewardId;
            cells[i] = new RoomStripCell(plan.Number, plan.Kind, i < run.RoomIndex, i == run.RoomIndex, reward);
        }
        return cells;
    }
}

/// <summary>
/// HUD (설계서 8.2, 기획 12.1). <see cref="IWorldBound"/> — 방마다 그 월드에 다시 붙는다(7.11, <c>PlayScene</c> 이 <c>WorldRenderer → FxSystem → Hud → 미니맵 → 소리</c> 순서로).
/// 그리기 값은 <see cref="HudModel"/>, 그리기는 <c>UiCanvas</c>(WP5).
/// 단계 2 wp6(기획 12.1 V9·V12): 왼쪽 아래 원작 체력 구슬(<c>ui_panel8</c> 의 구슬을 둥글게 오려 청동 테 — 잃은 비율만큼 위에서 어둡게)·물약 칸 하나(<c>2/3</c>·키 <c>Q</c>),
/// 왼쪽 위 장비 줄 여섯 칸, 오른쪽 위 지갑 금화(늘면 0.3s 금색). 그림이 없으면 코드 그림. 물약 칸 오른쪽 <see cref="DashBox"/> 에 회피 대시와 스태미나.
/// </summary>
public sealed class Hud(AppServices app) : IWorldBound
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private World? _world;
    private bool _warnedBossBars;

    public Minimap Minimap { get; } = new(app);
    internal RectF? BossScreenBounds { get; set; }
    internal RectF? BossFaceBounds { get; set; }
    internal RectF? BossHandBounds { get; set; }
    internal RectF? HeroScreenBounds { get; set; }
    internal List<RectF>? VisibleBodies { get; set; }
    internal List<EnemyPlate> Nameplates { get; } = [];
    private readonly Dictionary<EntityId, PlateMotion> _plateMotions = [];
    private readonly List<RectF> _occupied = [];
    internal float TopHudBottom { get; private set; }
    // 주문 칸과 패시브 칸은 한 덩어리로 옅어진다. 칸마다 따로 바뀌면 깜박이는 것처럼 보인다.
    private CombatFade _slotFade = new();
    private CombatFade _roomFade = new();
    private readonly CombatFade[] _bossFades = [new(), new(), new(), new()];
    private float _slotClear = 1f;

    // 보스 막대와 같은 32px 여유 안에서 가까울수록 판과 장식부터 옅게 한다.
    internal static float Clearance(RectF r, RectF body)
    {
        var gap = MathF.Max(MathF.Max(body.X0 - r.X1, r.X0 - body.X1), MathF.Max(body.Y0 - r.Y1, r.Y0 - body.Y1));
        return Math.Clamp(gap / 32f, 0f, 1f);
    }

    internal float CombatClearance(RectF box) => Math.Min(
        HeroScreenBounds is { } hero ? Clearance(box, hero) : 1f,
        BossScreenBounds is { } boss ? Clearance(box, boss) : 1f);

    /// <summary>물약 칸·금화 번쩍임 길이(스테이지 틱, 0.3s).</summary>
    public const int BeltFlashTicks = 18;

    private int _beltFlashTick = int.MinValue / 2;
    private int _goldFlashTick = int.MinValue / 2;
    private int _lastGold;
    /// <summary>패시브 칸이 늘어난 틱(우두머리 처치 보상 — 새 칸을 <see cref="SlotGainTicks"/> 동안 빛냄)·지난 칸 수.</summary>
    private int _passiveGainTick = int.MinValue / 2;
    private int _lastPassiveOpen;
    /// <summary>체력·마나 구슬 액체의 출렁임(피격·주문으로 수위가 줄 때).</summary>
    private readonly Core.Art.OrbSlosh _healthSlosh = new(), _manaSlosh = new();
    /// <summary>새 패시브 칸 빛 길이(스테이지 틱, 2s).</summary>
    public const int SlotGainTicks = 120;

    // ── 왼쪽 아래 배치(가상 px) ──────────────────────
    /// <summary>체력 구슬 자리(지름 72 — 기획 12.1 V12, 원본 88×88 을 줄임).</summary>
    public static readonly RectF OrbBox = new(8, 446, 80, 518);
    /// <summary>마나 구슬 자리(2026-11-15 마나 — 체력 구슬 오른쪽, 같은 크기. 원작 조작판 오른쪽 구슬 <see cref="ManaOrbCell"/>).</summary>
    public static readonly RectF ManaOrbBox = new(88, 446, 160, 518);
    /// <summary>장비 줄 아래의 등불 문장과 이름·효과·잔여 시간. 설명창 판정도 이 범위를 쓴다.</summary>
    private static RectF LampBuffBox(LampBuffDef buff) => new(6, 42, buff.Curse ? 248 : 200, 94);

    /// <summary>
    /// 불꽃 애니메이션 자체가 작아지는 등불 잔량 표시. 밑동을 고정하고 잔불까지 이어 줄여, 꺼지는 순간 다시 커지지 않는다.
    /// 시간 문구는 타는 등불의 남은 초 또는 잔불 유지 시간이다.
    /// </summary>
    public static void DrawLampBuff(UiCanvas c, AppServices app, LampBuffDef buff, string effect, Lamp? lamp, LampRulesDef rules, float linger, int tick)
    {
        var box = LampBuffBox(buff);
        var fade = lamp is null ? 0.65f + 0.35f * Math.Clamp(linger / MathF.Max(0.01f, rules.Linger), 0f, 1f) : 1f;
        var total = MathF.Max(0.01f, rules.Burn + rules.Linger);
        var remaining = MathF.Max(0f, lamp?.Burn ?? linger);
        var frac = Math.Clamp((remaining + (lamp is null ? 0f : rules.Linger)) / total, 0f, 1f);
        var title = buff.Curse ? new Rgb(241, 158, 139) : Theme.Focus;
        var x = box.X0 + box.Height + 3f;
        var y = box.Center.Y;
        var end = box.X1 - 8f;
        var tip = x + (end - x) * frac;
        var center = new Vector2(box.X0 + box.Height * .5f, y);
        if (app.Render is GameRenderContext render)
        {
            var light = render.Primitives.Light;
            var src = new RectI(0, 0, light.Width, light.Height);
            // 밝은 바닥에서도 글자를 읽을 수 있게 글자 뒤에만 그늘을 드리운다.
            c.Texture(light, src, new RectF(box.X0 - 80, y - 46, end + 62, y + 46), Rgb.Black, .95f);
            c.Texture(light, src, new RectF(x - 25, y - 43, end + 77, y + 43), Rgb.Black, .78f);
            c.Texture(light, src, new RectF(x - 13, y - 4, end + 17, y + 4), Theme.Brass, .25f * fade);
            c.Texture(light, src, new RectF(tip - 12, y - 6, tip + 12, y + 6), buff.Color, .58f * fade);
        }
        c.Fill(new RectF(x - 7, y - .5f, end, y + .5f), Theme.Bronze, .86f * fade);
        c.Fill(new RectF(x - 7, y - .5f, tip, y + .5f), buff.Color, .88f * fade);
        if (HudInsignia.Sheet(app) is { } sheet)
            HudInsignia.Draw(c, sheet, Insignia.Link, new Vector2(end, y), 12f, Rgb.White, alpha: fade);
        c.Disc(new Vector2(tip, y), 1.25f, Theme.Focus, fade);
        LanternFlameArt.Emblem(c, app, center, box.Height, frac, buff, tick, fade);

        var name = buff.Curse ? $"저주 · {buff.Name}" : buff.Name;
        var time = lamp is null ? string.Create(Inv, $"잔불 {remaining:0.0}초") : string.Create(Inv, $"{MathF.Ceiling(remaining):0}초");
        var timeLeft = end - c.MeasureText(time, 11).X;
        var size = Math.Min(14f, 14f * (timeLeft - x - 6f) / Math.Max(1, c.MeasureText(name, 14).X));
        Ink(name, new Vector2(x, y - 4 - size), size, title);
        Ink(time, new Vector2(timeLeft, y - 15f), 11f, lamp is null ? Theme.TextDim : Theme.Text);
        var effectSize = Theme.SmallText * Math.Min(1f, (end - x) / Math.Max(1, c.MeasureText(effect, Theme.SmallText).X));
        Ink(effect, new Vector2(x, y + 4), effectSize, Theme.Text);

        void Ink(string line, Vector2 pos, float px, Rgb ink)
        {
            c.Text(line, pos + Vector2.One, px, Rgb.Black, fade);
            c.Text(line, pos, px, ink, fade);
        }
    }

    /// <summary>
    /// 경험치 막대(2026-11-15 사용자 결정 "경험치 바는 마나 체력 구슬 위에, 디아블로에 어울리게" — v0.9 의 화면 맨 위 8px 푸른 막대를 옮김).
    /// 두 구슬 위를 덮는 너비, 황동 테와 호박색 채움, 10칸 눈금. <see cref="DrawXpBar"/>.
    /// </summary>
    public static readonly RectF XpBox = new(10, 432, 158, 439);
    /// <summary>물약 칸(28×28 — 마나 구슬 오른쪽 아래에 맞춤).</summary>
    public static readonly RectF PotionBox = new(168, 490, 196, 518);
    /// <summary>마나 물약(S)과 회복 물약(D). 체력 물약 칸과 같은 28×28.</summary>
    public static readonly RectF ManaPotionBox = new(202, 490, 230, 518), RejuvPotionBox = new(236, 490, 264, 518);
    /// <summary>
    /// 물약 옆 회피 대시 칸과 그 위의 스태미나 막대.
    /// </summary>
    public static readonly RectF DashBox = new(270, 490, 298, 518);
    private static readonly RectF StaminaBar = new(173, 460, 293, 467);
    /// <summary>"못 함" 붉은 테 길이(스테이지 틱, 0.2s).</summary>
    public const int BlinkDeniedTicks = 12;
    private static readonly Rgb StaminaGreen = new(101, 177, 111);
    /// <summary>원작 조작판 체력 구슬 칸 좌표.</summary>
    public static readonly RectI OrbCell = new(96, 0, 184, 88);
    /// <summary>원작 조작판 마나 구슬 칸 (464,0,88,88) — 가져오기 표 주석의 자리.</summary>
    public static readonly RectI ManaOrbCell = new(464, 0, 552, 88);
    /// <summary>
    /// 구슬 액체가 차는 줄(칸 좌표 행): 가득 = <see cref="OrbLiquidTop"/>, 빔 = <see cref="OrbLiquidBottom"/>. 원작은 빈 구슬을 위에서 (85 − 80 × 비율) 행까지 덮는다
    /// (DevilutionX 참고 — 조작판 구슬 높이 80). 그 사이를 비율대로 나눈다.
    /// </summary>
    public const int OrbLiquidTop = 5;
    public const int OrbLiquidBottom = 85;
    public void Attach(World world)
    {
        _world = world;
        _warnedBossBars = false;
        _beltFlashTick = int.MinValue / 2;
        _goldFlashTick = int.MinValue / 2;
        _lastGold = world.Hero.Gold;
        _slotFade = new();
        _roomFade = new();
        _plateMotions.Clear();
        _passiveGainTick = int.MinValue / 2;
        _lastPassiveOpen = world.Hero.PassiveSlotsOpen;
        _healthSlosh.Reset();
        _manaSlosh.Reset();
        Array.Clear(_bossName);   // 새 월드(방) — 틱이 다시 0 부터라 보스 막대 꼬리·등장 차오름을 처음부터
    }

    /// <summary>물약을 마심(v0.9.1 <c>CueKind.PotionDrink</c> — v0.8 의 허리띠 저절로 마심을 바꿈. <c>PlayScene</c> 이 표시 이벤트를 소비할 때 알림). 그 신호의 스테이지 틱부터 번쩍임.</summary>
    public void OnPotionDrink(int stageTick) => _beltFlashTick = stageTick;

    /// <summary>물약 칸이 번쩍이는 중인가(스테이지 틱 — 멈추면 같이 멈춤).</summary>
    public bool BeltFlashing => _world is { } w && w.Tick - _beltFlashTick < BeltFlashTicks;

    /// <summary>지갑 금화가 늘어 번쩍이는 중인가(기획 12.1 — 0.3s 금색).</summary>
    public bool GoldFlashing => _world is { } w && w.Tick - _goldFlashTick < BeltFlashTicks;

    /// <summary>미리보기(<c>--preview ui</c>)가 금화 번쩍임을 켠다.</summary>
    public void FlashGold() { if (_world is { } w) _goldFlashTick = w.Tick; }

    /// <summary>
    /// 앱 틱마다(<c>PlayScene</c>): 지갑이 늘었으면 금화 번쩍임, 보스 막대가 4줄을 넘으면 로그 경고 한 번(8.2) — 그리지 않는 실행에서도 같게 틱에서 본다.
    /// </summary>
    public void Tick()
    {
        if (_world is not { } world) return;
        var gold = world.Hero.Gold;
        if (gold > _lastGold) _goldFlashTick = world.Tick;
        _lastGold = gold;
        _healthSlosh.Update(world.Tick, world.Hero.MaxHp > 0f ? world.Hero.Hp / world.Hero.MaxHp : 0f);
        _manaSlosh.Update(world.Tick, world.Hero.Stats[StatKey.MaxMana] is > 0f and var maxMana ? world.Hero.Mana / maxMana : 0f);
        if (world.Hero.PassiveSlotsOpen > _lastPassiveOpen) _passiveGainTick = world.Tick;
        _lastPassiveOpen = world.Hero.PassiveSlotsOpen;
        if (_warnedBossBars || world.BossBars.Count <= HudModel.MaxBossBars) return;
        _warnedBossBars = true;
        app.Log.Warn($"HUD 보스 막대 {world.BossBars.Count}줄 — 최대 {HudModel.MaxBossBars}줄만 그림(8.2)");
    }

    /// <summary>마우스의 가상 좌표(사람 판 — <c>PlayScene</c> 이 틱마다 넣음, 없으면 null). 스킬·방 아이콘 위에 있으면 설명을 띄운다.</summary>
    public Vector2? Mouse { get; set; }

    /// <param name="tips">스킬·방 설명을 띄울 수 있나(판이 맨 위이고 상인 창·넘김이 없을 때 — <c>PlayScene</c>).</param>
    public void Draw(UiCanvas c, RenderContext rc, RunState? run, bool tips = false)
    {
        if (_world is null) return;
        var m = HudModel.From(_world, run);
        _occupied.Clear();
        if (_world.Road?.Altar is not null)
        {
            DrawCalm(c, rc, m);
            return;
        }
        // 스킬 설명(2026-11-18 사용자 결정 "마우스 커서 대면 스킬 설명"): 칸을 그리며 마우스가 든 칸을 찾고, 모두 그린 뒤 맨 위에 그린다
        var mouse = tips ? Mouse : null;
        SkillTip? tip = null;
        var tipAnchor = default(RectF);
        var roomHover = -1;

        // 2026-11-15 사용자 결정 "액티브 4, 패시브 4", "자동 무기 = 패시브 칸", "액티브로 쓰는 마법은 아래 배치":
        // 아래 가운데 = 액티브 줄(키 주문, 키 Q W E R), 그 바로 아래 = 패시브 줄("게임 화면에도 액티브 슬롯 아래에", 처음엔 왼쪽 위)(2026-11-18 의 줄 왼쪽 자동 칸은 2026-11-25 에 스킬 줄로 합침)
        var hero = _world.Hero;
        // 2026-11-29 사용자 "자동스킬 없애고": 모든 칸이 키 주문(Q W E R)
        var activeCap = Math.Min(m.WeaponSlotsOpen, WeaponSlots.ActiveSlots);
        if (activeCap > 0)
        {
            var first = ActiveBox(0, activeCap);
            var last = ActiveBox(activeCap - 1, activeCap);
            var middle = first.Center.Y;
            _slotClear = _slotFade.Step(CombatClearance(new RectF(first.X0, first.Y0, last.X1, PassiveTop + PassiveCell)), _world.Tick);
            var trim = .12f + .88f * _slotClear;
            // 주문 칸 사이와 양끝으로 드러나는 황동 연결대.
            c.Fill(new RectF(first.X0 - 10, middle - 2, last.X1 + 10, middle + 3), Theme.Black, 0.85f * trim);
            Ui.Rule(c, first.X0 - 16, last.X1 + 16, middle, Theme.Brass, trim);
            Ui.Stud(c, first.X0 - 8, middle, Theme.Brass, trim);
            Ui.Stud(c, last.X1 + 8, middle, Theme.Brass, trim);
        }
        var k = 0;
        for (var i = 0; i < WeaponSlots.SlotCount && k < activeCap; i++)
        {
            if (hero.Weapons[i].Def is not { } wd) continue;
            var box = ActiveBox(k++, activeCap);
            DrawWeaponCell(c, box, hero, i, SpellKeys[k - 1]);
            if (wd.Guard) DrawGuardMarks(c, box, hero, i);
            if (wd.Strike) DrawSwings(c, box, hero, i);
            if (mouse is { } mp && box.Contains(mp)) (tip, tipAnchor) = (SkillInfo.Weapon(_world, i), box);
        }
        for (; k < activeCap; k++)
        {
            var box = ActiveBox(k, activeCap);
            DrawSlot(c, box, null, 0, 0, false, levelTop: true);
            c.Text(SpellKeys[k], new Vector2(box.X0 + 4, box.Y0 + 2), Theme.SmallText, Theme.TextDim, .25f + .75f * _slotClear);
        }
        var open = m.PassiveSlotsOpen;
        var p = 0;
        for (var i = 0; i < PassiveSlots.SlotCount && p < open; i++)
        {
            var slot = hero.Passives[i];
            if (slot.IsEmpty) continue;
            var box = PassiveBox(p++, open);
            DrawSlot(c, box, slot.Def?.Icon, slot.Level, slot.Def?.MaxLevel ?? 0, false);
            if (slot.Def is { } pd) DrawProc(c, box, Core.Sim.Weapons.Procs.View(hero, pd), _world.Tick);
            if (mouse is { } mp && box.Contains(mp)) (tip, tipAnchor) = (SkillInfo.Passive(_world, i), box);
        }
        for (; p < open; p++) DrawSlot(c, PassiveBox(p, open), null, 0, 0, false);
        // 우두머리 처치로 늘어난 칸(마지막 칸)을 2초 금빛 테로 깜빡임
        var gain = _world.Tick - _passiveGainTick;
        if (open > 0 && gain is >= 0 and < SlotGainTicks && gain / 10 % 2 == 0)
        {
            var nb = PassiveBox(open - 1, open);
            Ui.Outline(c, new RectF(nb.X0 - 2, nb.Y0 - 2, nb.X1 + 2, nb.Y1 + 2), Theme.Gold);
        }
        // 등불 효과가 시작하는 높이(42) 위로 장비 여섯 칸을 놓는다.
        var gear = DrawEquipmentRow(c, app, hero.Equipment, 8, 10, 28, 30, mouse);
        if (gear is { } hit)
        {
            var slot = ItemText.SlotName(hit.Slot);
            var item = hero.Equipment[(int)hit.Slot];
            tip = item is null
                ? new SkillTip(slot, "빈 칸", [], [])
                : new SkillTip(ItemText.Name(item, app.Defs), item.Magic ? $"마법 · {slot}" : slot,
                    [ItemText.OneLine(item, app.Defs, app.Defs.Rules.Equipment)], []);
            tipAnchor = hit.Box;
        }

        // 위 가운데 방 줄·방 상태
        // 중간 보스와 최종 보스가 살아 있는 동안 이름은 체력바에만 표시한다.
        var fightingBoss = m.BossBars.Count > 0;
        var y = fightingBoss ? 4f : 12f;
        var half = fightingBoss ? 250f : 0f;
        if (!fightingBoss && m.RoomStrip.Count > 0) half = Theme.Width / 2f - RoomPathArt.Box(0, m.RoomStrip.Count, 0).X0 + 6;
        if ((m.Banner ?? m.RoomLine) is { } text) half = Math.Max(half, c.MeasureText(text, 20f).X / 2 + 8);
        if (m.RoomStatus is { } label) half = Math.Max(half, c.MeasureText(label, 20f).X / 2 + (label == RunText.ChoosePortal ? 70 : 8));
        var target = 1f;
        if (!fightingBoss && m.RoomStrip.Count > 0 && _world.Room?.Phase is RoomPhase.Survive or RoomPhase.Cleanup)
        {
            var bottom = y + 20 + RoomPathArt.RowHeight + (m.RoomStatus is null ? 0 : 26);
            var box = new RectF(Theme.Width / 2 - half, 0, Theme.Width / 2 + half, bottom);
            target = CombatClearance(box);
            if (VisibleBodies is not null)
                foreach (var body in VisibleBodies) target = Math.Min(target, Clearance(box, body));
        }
        var opacity = _roomFade.Room(target, _world.Tick);
        if (!fightingBoss && (m.Banner ?? m.RoomLine) is { } line)
        {
            var banner = m.Banner is not null;
            var size = banner ? 20f : Theme.BodyText;
            var top = banner ? 6f : y;
            Ui.Centered(c, line, Theme.Width / 2 + 1, top + 1, size, Theme.Black, opacity.Text);
            Ui.Centered(c, line, Theme.Width / 2, top, size, banner ? Theme.Gold : Theme.Text, opacity.Text);
            y += 20;
            var pathY = y;
            var previous = c.Opacity;
            c.Opacity *= opacity.Strip;
            y = RoomPathArt.Draw(c, app, m.RoomStrip, pathY, mouse, out roomHover);
            c.Opacity = previous;
            if (roomHover >= 0)
                (tip, tipAnchor) = (RoomPathArt.Tip(app, m.RoomStrip[roomHover]), RoomPathArt.Box(roomHover, m.RoomStrip.Count, pathY));
        }
        if (fightingBoss)
        {
            y = DrawBossBars(c, m.BossBars, y);
            if (m.Banner is { } message && !m.BossBars.Any(bar => message.StartsWith(bar.Name, StringComparison.Ordinal)))
            {
                Ui.Centered(c, message, Theme.Width / 2, y, Theme.BodyText, Theme.Gold);
                y += c.MeasureText(message, Theme.BodyText).Y;
            }
        }
        else if (m.RoomStatus == RunText.ChoosePortal)
        {
            var center = Theme.Width * 0.5f;
            var offset = c.MeasureText(RunText.ChoosePortal, 14f).X * 0.5f + 10f;
            if ((app.Art as ArtServices)?.Store.Load("own/ui/hud-focus.png") is { } ribbon)
            {
                c.Texture(ribbon, FocusSource(c, 6, 47, 67, 57), new RectF(center - offset - 58, y + 3, center - offset + 3, y + 13), Rgb.White);
                c.Texture(ribbon, FocusSource(c, 101, 47, 162, 57), new RectF(center + offset - 3, y + 3, center + offset + 58, y + 13), Rgb.White);
            }
            Ui.Centered(c, RunText.ChoosePortal, center + 1, y + 1, 14f, Theme.Black);
            Ui.Centered(c, RunText.ChoosePortal, center, y, 14f, Theme.Focus);
            y += 22;
        }
        else if (m.RoomStatus is { } status)
        {
            Ui.Centered(c, status, Theme.Width / 2 + 1, y + 1, 20f, Theme.Black, opacity.Text);
            Ui.Centered(c, status, Theme.Width / 2, y, 20f, Theme.Text, opacity.Text);
            y += 26;
        }

        // 오른쪽 위 처치·지갑 금화(GoldIcon + 숫자, 늘면 0.3s 금색 — 기획 12.1), 그 아래 미니맵
        // (2026-11-15) Lv 는 경험치 막대와 함께 왼쪽 아래로 옮겨 한 줄씩 올림
        Ui.Right(c, $"처치 {RunText.Number(m.Kills)}", Theme.Width - 8, 10, Theme.BodyText, Theme.Text);
        var goldText = RunText.Number(m.Gold);
        var goldWidth = c.MeasureText(goldText, Theme.BodyText).X;
        Ui.Right(c, goldText, Theme.Width - 8, 30, Theme.BodyText, GoldFlashing ? Theme.Gold : Theme.Text);
        ItemArt.Gold(c, app, new RectF(Theme.Width - 30 - goldWidth, 30, Theme.Width - 12 - goldWidth, 48));
        TopHudBottom = y;
        if (!fightingBoss && Minimap.Draw(c, rc, new Vector2(Theme.Width - 8, 52), VisibleBodies) is { } map)
            _occupied.Add(map.Inflate(6));

        // 왼쪽 아래 체력·마나 구슬, 그 위 경험치 막대 + Lv, 오른쪽에 물약·회피 대시 칸
        var ratio = m.MaxHp > 0 ? Math.Clamp(m.Hp / m.MaxHp, 0f, 1f) : 0f;
        DrawOrb(c, app, OrbBox, OrbCell, ratio, m.HealTarget, _world.Tick, Theme.Red, Theme.DarkRed, _healthSlosh);
        Ui.Centered(c, string.Create(Inv, $"{MathF.Ceiling(m.Hp):0} / {MathF.Ceiling(m.MaxHp):0}"), OrbBox.Center.X, OrbBox.Y1 + 2, Theme.SmallText, Theme.Text);
        if (m.MaxMana > 0f)
        {
            DrawOrb(c, app, ManaOrbBox, ManaOrbCell, Math.Clamp(m.Mana / m.MaxMana, 0f, 1f), m.ManaTarget, _world.Tick, ManaLiquid, ManaDark, _manaSlosh);
            Ui.Centered(c, string.Create(Inv, $"{MathF.Floor(m.Mana):0} / {MathF.Round(m.MaxMana):0}"), ManaOrbBox.Center.X, ManaOrbBox.Y1 + 2, Theme.SmallText, Theme.Text);
        }
        var canTap = hero.TargetLocked ? Core.Sim.Weapons.TargetLockSystem.HasOtherTarget(_world) : hero.TargetId != EntityId.None;
        DrawFocus(c, hero.TargetLocked, canTap, m.Level, m.XpRatio);
        var lampBuff = Lantern.ActiveBuff(_world);
        if (lampBuff is not null && Lantern.LampRules(_world) is { } lampRules)
            DrawLampBuff(c, app, lampBuff, SkillInfo.LampBuffEffect(_world, lampBuff), Lantern.HeroLamp(_world), lampRules, _world.Hero.LampBuffTime, _world.Tick);
        DrawPotionSlot(c, app, m.Potions, m.PotionSlots, m.HealTarget >= 0f, BeltFlashing, _world.Tick);
        DrawPotionSlot(c, app, ManaPotionBox, ItemArt.ManaPotionSprite, ManaLiquid, "S", m.ManaPotions, m.PotionSlots, m.ManaTarget >= 0f, false, _world.Tick);
        if (m.RejuvSlots > 0) DrawPotionSlot(c, app, RejuvPotionBox, ItemArt.RejuvPotionSprite, PickupArt.RejuvColor, "D", m.RejuvPotions, m.RejuvSlots, false, false, _world.Tick);
        if (m.MaxStamina > 0f)
        {
            DrawMobility(c, app, m);
            if (mouse is { } bm && (DashBox.Contains(bm) || StaminaBar.Inflate(5).Contains(bm)))
                (tip, tipAnchor) = (SkillInfo.Blink(_world), StaminaBar);
        }
        // 등불 버프 설명(2026-11-21): 버프 칸에 마우스 — 효과·남은 시간·등불 규칙
        if (mouse is { } lm && lampBuff is not null && LampBuffBox(lampBuff).Contains(lm)) (tip, tipAnchor) = (SkillInfo.LampBuff(_world), LampBuffBox(lampBuff));

        // 체력 낮음 표시는 월드 출력 셰이더의 붉은 비네트(심장 박동 — WorldRenderer.UpdateScreenEffects). 2026-11-30 사용자 "가장자리 붉은 테두리는 빼자" — UI 위 18px 붉은 띠를 뺐다

        if (Nameplates.Count > 0)
        {
            _occupied.Add(new RectF(0, 0, 190, 46));
            _occupied.Add(new RectF(850, 0, Theme.Width, 55));
            if (lampBuff is not null) _occupied.Add(LampBuffBox(lampBuff).Inflate(5));
            _occupied.Add(new RectF(Theme.Width / 2 - half, 0, Theme.Width / 2 + half, y + 6));
            _occupied.Add(new RectF(0, TargetPromptKey.Y0 - 10, ManaOrbBox.X1 + 8, Theme.Height));
            _occupied.Add(new RectF(ManaOrbBox.X1, StaminaBar.Y0 - 24, DashBox.X1 + 6, Theme.Height));
            _occupied.Add(new RectF(Theme.Width / 2 - 110, ActiveTop - 6, Theme.Width / 2 + 110, Theme.Height));
            foreach (var plate in Nameplates) plate.Draw(c, _occupied, _plateMotions, _world.Tick);
        }
        foreach (var (id, motion) in _plateMotions)
            if (motion.LastTick != _world.Tick) _plateMotions.Remove(id);
        if (tip is not null)
        {
            if (roomHover < 0) Ui.Outline(c, tipAnchor.Inflate(1), Theme.Brass);
            DrawTip(c, tip, tipAnchor);
        }
    }

    /// <summary>설명 판 안쪽 여백·줄 높이·최소 너비(가상 px).</summary>
    private const float TipPad = 8f, TipLine = 16f, TipMinWidth = 150f;

    /// <summary>
    /// 스킬 설명 판(<see cref="SkillInfo"/>): 칸 바로 위(화면 밖이면 아래)에, 화면 안으로 밀어 넣어 그린다.
    /// 첫 줄 = 금빛 이름 + 오른쪽 레벨, 그 아래 지금 효과, 다음 레벨에 바뀌는 것이 있으면 "다음 레벨" 아래 흐린 글로.
    /// </summary>
    public static void DrawTip(UiCanvas c, SkillTip tip, RectF anchor)
    {
        var width = c.MeasureText(tip.Title, Theme.BodyText).X + 16f + c.MeasureText(tip.Sub, Theme.SmallText).X;
        foreach (var line in tip.Lines) width = MathF.Max(width, c.MeasureText(line, Theme.SmallText).X);
        foreach (var line in tip.Next) width = MathF.Max(width, c.MeasureText(line, Theme.SmallText).X + 8f);
        width = MathF.Max(TipMinWidth, width) + TipPad * 2f;
        var height = TipPad * 2f + 20f + tip.Lines.Count * TipLine + (tip.Next.Count > 0 ? 6f + (tip.Next.Count + 1) * TipLine : 0f);

        var x = Math.Clamp(anchor.Center.X - width / 2f, 4f, Theme.Width - 4f - width);
        // 회피 대시 설명은 옆 물약의 단축키까지 가리지 않도록 키 줄 위로 띄운다.
        var y = anchor.Y0 - (anchor == StaminaBar ? 20f : 8f) - height;
        if (y < 4f) y = MathF.Min(anchor.Y1 + 8f, Theme.Height - 4f - height);
        var r = new RectF(x, y, x + width, y + height);
        Ui.Panel(c, r, 0.95f);

        var left = r.X0 + TipPad;
        c.Text(tip.Title, new Vector2(left, r.Y0 + TipPad), Theme.BodyText, Theme.Gold);
        Ui.Right(c, tip.Sub, r.X1 - TipPad, r.Y0 + TipPad + 3f, Theme.SmallText, Theme.TextDim);
        var ly = r.Y0 + TipPad + 20f;
        foreach (var line in tip.Lines)
        {
            c.Text(line, new Vector2(left, ly), Theme.SmallText, Theme.Text);
            ly += TipLine;
        }
        if (tip.Next.Count == 0) return;
        ly += 6f;
        c.Fill(new RectF(left, ly - 4f, r.X1 - TipPad, ly - 3f), Theme.PanelEdge, 0.8f);
        c.Text("다음 레벨", new Vector2(left, ly), Theme.SmallText, Theme.TextDim);
        ly += TipLine;
        foreach (var line in tip.Next)
        {
            c.Text(line, new Vector2(left + 8f, ly), Theme.SmallText, Theme.Focus);
            ly += TipLine;
        }
    }

    /// <summary>구슬 칸 행(0..88) — 체력 비율 <paramref name="ratio"/> 일 때 빈 구슬이 덮는 아래 끝.</summary>
    public static int OrbLine(float ratio) =>
        (int)MathF.Round(OrbLiquidBottom - (OrbLiquidBottom - OrbLiquidTop) * Math.Clamp(ratio, 0f, 1f));

    /// <summary>
    /// 체력·마나는 철·황동 테와 별도 액체·유리 층(<see cref="ReliquaryOrbArt"/>)으로 그린다. 새 원화가 없으면
    /// 원작 조작판의 가득 찬 구슬을 원 밖은 투명하게 오린 것(<see cref="OrbArt"/>)에 청동 테를 둘러 그리고,
    /// <b>위에서</b> 잃은 비율만큼은 같은 구슬을 아주 어둡게(빈 유리) 그린다. 원작 빈 구슬 그림(<c>ui_p8bulbs</c>)은 회색 돌 무늬·판 윗줄·바둑판 머리가 함께 있어
    /// 판에서 떼어 둔 둥근 구슬에서는 어색해(사용자 관찰) 쓰지 않는다.
    /// 마시는 중이면 지금 수위에서 회복이 끝날 수위까지 가득 찬 구슬을 옅게(맥동) 다시 비춰 차오름 띠. 그림이 없으면 코드 구슬.
    /// </summary>
    public static void DrawOrb(UiCanvas c, AppServices app, float ratio, float healTarget, int stageTick) =>
        DrawOrb(c, app, OrbBox, OrbCell, ratio, healTarget, stageTick, Theme.Red, Theme.DarkRed);

    /// <summary>구슬 하나(체력 = <see cref="OrbCell"/> 붉은, 마나 = <see cref="ManaOrbCell"/> 푸른 — 2026-11-15). <paramref name="liquid"/>·<paramref name="dark"/> 는 수면 줄·코드 구슬 색.</summary>
    public static void DrawOrb(UiCanvas c, AppServices app, RectF box, RectI cell, float ratio, float healTarget, int stageTick, Rgb liquid, Rgb dark, Core.Art.OrbSlosh? slosh = null)
    {
        if (ReliquaryOrbArt.TryDraw(c, app, box, cell == ManaOrbCell, ratio, healTarget, stageTick, slosh)) return;
        var k = box.Height / cell.Height;
        if (OrbArt.TryGet(app, cell, out var full, out var ms))
        {
            // 둥글게 오린 구슬(판의 돌 무늬·모서리 없이) 둘레에 그림자 + 청동 테 — 판에서 떼어 HUD 에 단독으로 둔 구슬이라 테로 마감한다
            var center = new Vector2(box.X0 + OrbArt.Center.X * k, box.Y0 + OrbArt.Center.Y * k);
            var r = OrbArt.Radius * k;
            c.Disc(center + new Vector2(0f, 2f), r + 5f, Theme.Black, 0.45f);
            c.Disc(center, r + 3f, OrbRim);
            c.Disc(center, r + 1.5f, OrbRimDark);
            var line = OrbLine(ratio);
            c.Texture(full, new RectI(0, line * ms, cell.Width * ms, cell.Height * ms), new RectF(box.X0, box.Y0 + line * k, box.X1, box.Y1), Rgb.White);
            if (line > 0)
                c.Texture(full, new RectI(0, 0, cell.Width * ms, line * ms), new RectF(box.X0, box.Y0, box.X1, box.Y0 + line * k), OrbEmpty);
            // 수면: 원 안 너비만큼 밝은 액체 색 줄 하나(빈 유리와 액체의 경계를 또렷하게)
            var surface = box.Y0 + line * k;
            var dy = surface - center.Y;
            if (ratio is > 0f and < 1f && MathF.Abs(dy) < r - 1f)
            {
                var half = MathF.Sqrt(r * r - dy * dy) - 1f;
                c.Fill(new RectF(center.X - half, surface - 0.5f, center.X + half, surface + 0.5f), liquid, 0.7f);
            }
            if (healTarget >= 0f)
            {
                var target = OrbLine(healTarget);
                if (target < line)
                {
                    var pulse = 0.35f + 0.15f * MathF.Sin(stageTick * MathF.Tau / World.TicksPerSecond * 2f);
                    c.Texture(full, new RectI(0, target * ms, cell.Width * ms, line * ms),
                              new RectF(box.X0, box.Y0 + target * k, box.X1, box.Y0 + line * k), Rgb.White, pulse);
                }
            }
            return;
        }

        // 대체: 코드 구슬(액체 + 돌 테 — v0.9 의 둥근 구슬)
        var orb = box.Center;
        const float radius = OrbRadius;
        c.Disc(orb, radius, OrbStone);
        c.Disc(orb, radius - 2f, OrbStoneDark);
        c.Disc(orb, radius - 4f, OrbGlass, 0.95f);
        if (healTarget > ratio) c.Disc(orb, radius - 4f, liquid, 0.3f, healTarget);
        c.Disc(orb, radius - 4f, dark, 1f, ratio);
        var level = radius - 4f;
        var core = level - 3f;
        c.Disc(orb, core, liquid, 0.9f, (core - level + 2f * level * ratio) / (2f * core));
        c.Disc(orb + new Vector2(-9f, -11f), 6f, Theme.White, 0.16f);
    }

    /// <summary>
    /// 물약 칸 하나(기획 12.1 V9): 키는 병 위, 수량은 병 아래에 표시한다. 비면 병은 흐리게, 가득 차면 수량은 금색.
    /// 마시는 중이면 칸 테가 은은히 맥동, 마신 순간 번쩍.
    /// </summary>
    public static void DrawPotionSlot(UiCanvas c, AppServices app, int potions, int slots, bool drinking, bool flash, int stageTick) =>
        DrawPotionSlot(c, app, PotionBox, ItemArt.PotionSprite, Theme.Red, "A", potions, slots, drinking, flash, stageTick);   // 물약 키(2026-11-15 Q → A)

    /// <summary>물약 칸 하나(2026-11-15 — 체력·마나·회복 공통): 칸 <paramref name="r"/>, 그림 <paramref name="sprite"/>, 맥동 색 <paramref name="tint"/>, 키 글자(없으면 안 씀).</summary>
    public static void DrawPotionSlot(UiCanvas c, AppServices app, RectF r, string sprite, Rgb tint, string? key, int potions, int slots, bool drinking, bool flash, int stageTick)
    {
        UiRelief.Slot(c, r.Inflate(1), false, potions > 0 ? 1f : 0.8f);
        ItemArt.Potion(c, app, sprite, tint, Shrink(r, 2), potions > 0 ? 1f : 0.42f);
        if (drinking)
        {
            var pulse = 0.4f + 0.3f * MathF.Sin(stageTick * MathF.Tau / World.TicksPerSecond * 2f);
            Ui.Outline(c, Shrink(r, -1), tint, pulse, 2f);
        }
        if (flash) c.Fill(r, Theme.White, 0.5f);
        BeltLabels(c, r, key, potions, slots);
    }

    private static void BeltLabels(UiCanvas c, RectF r, string? key, int count, int capacity)
    {
        if (key is not null)
        {
            var size = key.Length > 1 ? 10f : Theme.SmallText;
            Ui.Centered(c, key, r.Center.X + 1, r.Y0 - 16, size, Theme.Black);
            Ui.Centered(c, key, r.Center.X, r.Y0 - 17, size, count > 0 ? Theme.Focus : Theme.TextDim);
        }
        if (capacity <= 0) return;
        var text = string.Create(Inv, $"{count}/{capacity}");
        Ui.Centered(c, text, r.Center.X + 1, r.Y1 + 3, Theme.SmallText, Theme.Black);
        Ui.Centered(c, text, r.Center.X, r.Y1 + 2, Theme.SmallText, count >= capacity ? Theme.Gold : count > 0 ? Theme.Text : Theme.TextDim);
    }

    /// <summary>싸움이 없는 제사장. 장소 이름과 지도만 두고, 기력은 달리거나 굴러서 줄어든 동안에만 보인다.</summary>
    private void DrawCalm(UiCanvas c, RenderContext rc, HudModel m)
    {
        if ((m.Banner ?? m.RoomLine) is { } line)
        {
            var (y, size, ink) = m.Banner is null ? (12f, Theme.BodyText, Theme.Text) : (6f, 20f, Theme.Gold);
            Ui.Centered(c, line, Theme.Width / 2 + 1, y + 1, size, Theme.Black);
            Ui.Centered(c, line, Theme.Width / 2, y, size, ink);
        }
        TopHudBottom = 32f;
        Minimap.Draw(c, rc, new Vector2(Theme.Width - 8, 12), VisibleBodies);

        var elapsed = Math.Clamp(_world!.Tick - _calmTick, 0, 30);
        _calmTick = _world.Tick;
        _breath = Math.Clamp(_breath + (m.Stamina < m.MaxStamina - .5f ? elapsed / 10f : -elapsed / 40f), 0f, 1f);
        if (_breath <= 0f || m.MaxStamina <= 0f) return;
        c.Opacity = _breath;
        DrawStamina(c, app, m, CalmStamina);
        c.Opacity = 1f;
    }

    private static readonly RectF CalmStamina = new(24, 503, 144, 510);
    private float _breath;
    private int _calmTick;

    private static void DrawMobility(UiCanvas c, AppServices app, HudModel m)
    {
        var ready = DrawStamina(c, app, m, StaminaBar);
        var r = DashBox;
        UiRelief.Slot(c, r.Inflate(1), false, 1f);
        ItemArt.FitSprite(c, app, "skill_icon_dodge", 1, Shrink(r, 2), Rgb.White, ready ? 1f : 0.4f);
        if (m.Dashing) Ui.Outline(c, r, Theme.Focus);
        if (m.BlinkDenied) Ui.Outline(c, r.Inflate(1), Theme.Red, 1f, 2f);
        BeltLabels(c, r, "Space", ready ? 1 : 0, 0);
    }

    // 한 번 구를 만큼 남았는지 돌려준다.
    private static bool DrawStamina(UiCanvas c, AppServices app, HudModel m, RectF bar)
    {
        var ready = m.Stamina + HeroBlink.Eps >= m.DashCost;
        var sheet = (app.Art as ArtServices)?.Store.Load("own/ui/hud-focus.png");
        var color = m.BlinkDenied ? Theme.Red : ready ? StaminaGreen : new Rgb(186, 116, 62);
        c.Fill(bar.Inflate(1), OrbRimDark);
        c.Fill(bar, XpTrough);
        var left = bar.X0 + 5;
        var width = bar.Width - 10;
        var right = left + width * Math.Clamp(m.Stamina / m.MaxStamina, 0f, 1f);
        if (right > left)
        {
            c.Fill(new RectF(left, bar.Y0, right, bar.Y1), color);
            c.Fill(new RectF(left, bar.Y0, right, bar.Y0 + 2), Theme.Focus, 0.45f);
            c.Fill(new RectF(left, bar.Y1 - 2, right, bar.Y1), Theme.Black, 0.44f);
        }
        var notch = left + width * m.DashCost / m.MaxStamina;
        c.Fill(new RectF(notch - 1, bar.Y0, notch, bar.Y1), Theme.Black);
        c.Fill(new RectF(notch, bar.Y0, notch + 1, bar.Y1), Theme.Focus);
        if (sheet is not null)
            c.Texture(sheet, FocusSource(c, 0, 60, 168, 75), new RectF(bar.X0 - 8, bar.Y0 - 4, bar.X1 + 8, bar.Y1 + 4), Rgb.White);
        else Ui.Outline(c, bar.Inflate(1), Theme.Brass);
        var text = string.Create(Inv, $"{(int)(m.Stamina + HeroBlink.Eps)} / {m.MaxStamina:0}");
        var label = bar.Y0 - 16;
        c.Text("Shift 달리기", new Vector2(bar.X0 + 1, label + 1), 10, Theme.Black);
        c.Text("Shift 달리기", new Vector2(bar.X0, label), 10, m.Sprinting ? Theme.Focus : Theme.TextDim);
        Ui.Right(c, text, bar.X1 + 1, label + 1, 10, Theme.Black);
        Ui.Right(c, text, bar.X1, label, 10, ready ? Theme.Text : color);
        return ready;
    }

    /// <summary>HUD와 결과 화면의 장비 줄. 그린 칸과 같은 위치로 마우스가 가리킨 장비를 찾는다.</summary>
    public static (EquipSlot Slot, RectF Box)? DrawEquipmentRow(UiCanvas c, AppServices app, IReadOnlyList<EquipItem?> equipment,
        float x, float y, float size, float step, Vector2? mouse = null)
    {
        (EquipSlot, RectF)? hover = null;
        for (var i = 0; i < equipment.Count && i < EquipSlots.Count; i++)
        {
            var box = new RectF(x + i * step, y, x + i * step + size, y + size);
            HudInsignia.Equipment(c, app, (EquipSlot)i, equipment[i], box);
            if (mouse is { } pos && box.Contains(pos)) hover = ((EquipSlot)i, box);
        }
        return hover;
    }

    /// <summary>액티브 칸 키 글자(칸 순서 = 키 순서).</summary>
    private static readonly string[] SpellKeys = ["Q", "W", "E", "R"];
    /// <summary>대상 고정·전환·해제에 쓰는 키.</summary>
    public const string TargetKey = "F";
    public static readonly RectF TargetPromptKey = new(24, 376, 52, 404);
    /// <summary>액티브 칸 크기·간격(아래 가운데, 2026-11-15).</summary>
    public const float ActiveCell = 40f, ActiveGap = 6f;

    /// <summary>패시브 칸 크기·간격(액티브 줄 아래 가운데, 2026-11-15).</summary>
    public const float PassiveCell = 32f, PassiveGap = 4f;
    /// <summary>액티브 줄 위 끝(구슬 위 끝과 같은 높이 — 아래에 패시브 줄)·패시브 줄 위 끝.</summary>
    public const float ActiveTop = 446f, PassiveTop = 494f;

    /// <summary>액티브 줄 칸 <paramref name="k"/>(아래 가운데, 구슬 위 끝과 같은 높이 — 그 아래 패시브 줄).</summary>
    public static RectF ActiveBox(int k, int count)
    {
        var total = count * ActiveCell + (count - 1) * ActiveGap;
        var x = Theme.Width / 2f - total / 2f + k * (ActiveCell + ActiveGap);
        return new RectF(x, ActiveTop, x + ActiveCell, ActiveTop + ActiveCell);
    }

    private static readonly Rgb FrostGuard = new(120, 214, 248), SparkGuard = new(160, 176, 255);

    /// <summary>
    /// 방패가 든 주문 칸에 덧그리는 것(2026-12-24): 프로스트 실드는 남은 막기 수를 칸 아래쪽 얼음 눈금으로 보인다
    /// (싸우는 중에 숫자보다 빨리 읽힌다). 막거나 받아친 순간 칸이 한 번 번쩍인다.
    /// </summary>
    private void DrawGuardMarks(UiCanvas c, RectF box, Hero hero, int i)
    {
        var slot = hero.Weapons[i];
        var def = slot.Def!;
        var frost = def.Pattern == Core.Sim.Weapons.FrostShieldPattern.Name;
        var color = frost ? FrostGuard : SparkGuard;
        var hit = Core.Sim.Weapons.HeroGuard.MarkOf(hero, def.Pattern).HitTick;
        var since = _world!.Tick - hit;
        if (hit >= 0 && since is >= 0 and < 9) c.Fill(Shrink(box, 2), color, 0.55f * (1f - since / 9f));
        if (!frost || !slot.Pattern.Active) return;
        var hits = Math.Max(slot.Pattern.BurstLeft, (int)MathF.Round(Core.Sim.Weapons.HeroGuard.Value(def, "guard_hits", slot.Level)));
        DrawPips(c, box, hits, slot.Pattern.BurstLeft, color);
    }

    /// <summary>칸 아래쪽 눈금 <paramref name="count"/> 개 가운데 <paramref name="left"/> 개를 채운다.</summary>
    private static void DrawPips(UiCanvas c, RectF box, int count, int left, Rgb color)
    {
        var width = (box.Width - 6f - (count - 1) * 2f) / count;
        for (var n = 0; n < count; n++)
        {
            var x = box.X0 + 3f + n * (width + 2f);
            var pip = new RectF(x, box.Y1 - 8f, x + width, box.Y1 - 3f);
            c.Fill(pip.Inflate(1f), Theme.Black, 0.75f);
            if (n < left) c.Fill(pip, color);
        }
    }

    /// <summary>
    /// 얼음 검을 든 동안의 칸(2026-12-27 사용자 "해당 스킬 버튼이 검을 휘두르는 걸로 바뀜"): 그림이 휘두르기로 바뀌고, 마나 글씨 자리에
    /// 남은 휘두르기 수가 눈금으로 선다. 한 번 휘두를 때마다 칸이 번쩍인다. 남은 시간은 다른 이어지는 주문과 같은 노란 테다.
    /// 지금 누르면 다음 타가 나가는 동안에는 칸 안쪽에 얼음빛 테가 켜지고, 눌러서는 안 되는 동안에는 칸이 어둡다(<see cref="Core.Sim.Weapons.HeroStrike.OnBeat"/>).
    /// </summary>
    private void DrawSwings(UiCanvas c, RectF box, Hero hero, int i)
    {
        var slot = hero.Weapons[i];
        if (!slot.Pattern.Active) return;
        var since = _world!.Tick - hero.Strike.StartTick;
        if (hero.Strike.Slot == i && since is >= 0 and < 9) c.Fill(Shrink(box, 2), FrostGuard, 0.55f * (1f - since / 9f));
        if (Core.Sim.Weapons.HeroStrike.OnBeat(_world)) { Ui.Outline(c, Shrink(box, 2), FrostGuard); Ui.Outline(c, Shrink(box, 3), FrostGuard); }
        else if (!hero.Strike.Next && Core.Sim.Weapons.HeroStrike.Left(slot) > 0) c.Fill(Shrink(box, 2), Theme.Black, 0.55f);
        DrawPips(c, box, Core.Sim.Weapons.HeroStrike.Swings, Core.Sim.Weapons.HeroStrike.Left(slot), FrostGuard);
    }

    /// <summary>얼음 검을 든 동안 칸에 서는 "휘두르기" 그림.</summary>
    private static readonly IconDef SwingIcon = new() { Sprite = new("skill_icon_freezing_strike_swing") };

    // ── 보스 막대 ───────────────────────────────────────────────────────────
    // 상아색 이름과 짧은 등급 장식 / 얇은 철·백랍·황동 틀 / 진홍 채움과 옅은 25% 눈금.
    // 피해 꼬리(2026-11-28 사용자 "까이는 부분이 흰색으로 바뀌면서 실시간으로 줄어드는 — 소울류·대전 격투 게이지처럼"): 잃은 만큼 색이 바뀌어(처음 흰색 → 노란 금색) 남고,
    // 꼬리가 새로 생길 때(채움과 붙어 있다가 맞음)만 BossTrailHold 를 센다 — 연타가 이어져도 다시 세지 않아 색 바뀐 부분이 쌓이지 않고 맞은 만큼만 보였다가 줄어든다
    // (2026-11-28 사용자 "데미지를 입은 만큼 색깔이 변한 뒤 색깔이 변한 부분만 줄어드는" — 처음 판은 연타 중 꼬리 덩어리가 쌓였다).
    // 줄 때는 남은 폭의 BossTrailEase/초 비율 + 최소 BossTrailMin/초(처음 빠르고 끝이 부드러움). 월드 틱 기준 — 창이 열려 멈추면 같이 멈춤

    private static readonly Rgb BossEdge = new(92, 72, 48), BossEdgeLight = new(150, 120, 78), BossTrough = new(18, 8, 8);
    private static readonly Rgb BossNameInk = new(226, 214, 191);
    private static readonly Rgb BossBrass = new(185, 153, 99);
    private const int BossTrailHold = 6;   // 0.25 → 0.1초(2026-11-28 사용자 "색 유지 시간이 너무 길다")
    private const float BossTrailEase = 8f, BossTrailMin = 0.12f;

    private readonly float[] _bossTrail = new float[HudModel.MaxBossBars];
    private readonly int[] _bossHoldUntil = new int[HudModel.MaxBossBars];
    private readonly string?[] _bossName = new string?[HudModel.MaxBossBars];
    private readonly float[] _bossLast = new float[HudModel.MaxBossBars];
    private readonly int[] _bossTick = new int[HudModel.MaxBossBars];
    private readonly int[] _bossIntro = new int[HudModel.MaxBossBars];
    /// <summary>등장 차오름 0.5초.</summary>
    private const int BossIntroTicks = 30;
    /// <summary>중간 보스 이름·장식 색 = 벽 뒤 윤곽선의 정예 색(<see cref="UnitOutlines.EliteColor"/>).</summary>
    private static readonly Rgb BossEliteName = UnitOutlines.EliteColor;

    /// <summary>실제 HUD와 미리보기에서 같은 배치·피격 꼬리 처리를 사용한다.</summary>
    internal float DrawBossBars(UiCanvas c, IReadOnlyList<BossBarLine> bars, float y)
    {
        for (var i = 0; i < Math.Min(bars.Count, HudModel.MaxBossBars); i++) y = DrawBossBar(c, bars[i], i, y);
        return y;
    }

    /// <summary>보스 막대 한 줄(이름 + 막대). 다음 줄 y 를 돌려준다.</summary>
    private float DrawBossBar(UiCanvas c, BossBarLine bar, int i, float y)
    {
        // 이름은 상아색, 등급은 작은 금색·주황 장식과 폭으로 구분한다. 둘째 줄부터는 이름을 왼쪽에 둔다.
        var compact = !bar.Big;
        var w = compact ? 240f : bar.Boss ? 432f : 356f;
        var h = compact ? 5f : bar.Boss ? 9f : 8f;
        var cx = Theme.Width / 2f;
        var nameColor = bar.Boss ? BossBrass : BossEliteName;
        // 얼굴이나 왕관이 막대 뒤로 들어오면 이름까지 함께 물러난다. 뛰어올라 덮치기 직전의 얼굴이 곧 예고이기 때문이다.
        var plate = new RectF(cx - w / 2, y, cx + w / 2, y + 40f);
        var face = _bossFades[Math.Min(i, _bossFades.Length - 1)].Step(BossFaceBounds is { } head ? Clearance(plate, head) : 1f, _world?.Tick ?? 0);
        var caption = .22f + .78f * face;

        Vector2 nm;
        if (compact)
        {
            nm = c.MeasureText(bar.Name, Theme.SmallText);
            var nx = cx - w / 2 - 24 - nm.X;   // 홈 밖으로 나온 끝 장식과 이름 사이 여백
            c.Text(bar.Name, new Vector2(nx + 1, y + 1), Theme.SmallText, Theme.Black, 0.8f);
            c.Text(bar.Name, new Vector2(nx, y), Theme.SmallText, BossNameInk, 0.85f);
            y += (nm.Y - h) * 0.5f;   // 막대를 이름 줄 가운데에
        }
        else
        {
            // 이름 — 그림자, 양옆 선(바깥으로 옅어짐)과 작은 마름모
            var size = bar.Boss ? 17f : 15f;
            nm = c.MeasureText(bar.Name, size);
            // 치켜든 손의 손가락 사이로 글자와 장식이 겹치면 가장 중요한 예고의 모양이 흐려진다
            var ink = c.Opacity;
            if (BossHandBounds is { } palm) c.Opacity *= 0.3f + 0.7f * Clearance(new RectF(cx - nm.X / 2, y, cx + nm.X / 2, y + nm.Y), palm);
            c.Text(bar.Name, new Vector2(cx - nm.X / 2 + 1, y + 1), size, Theme.Black, 0.8f * caption);
            c.Text(bar.Name, new Vector2(cx - nm.X / 2, y), size, BossNameInk, caption);
            var midY = y + nm.Y * 0.55f;
            var reach = bar.Boss ? 32f : 22f;
            for (var k = 0; k < 6; k++)
            {
                var a = 0.45f * caption * (1f - k / 6f);
                var x0 = cx + nm.X / 2 + 10 + k * reach / 6f;
                c.Fill(new RectF(x0, midY, x0 + reach / 6f, midY + 1), nameColor, a);
                var x1 = cx - nm.X / 2 - 10 - (k + 1) * reach / 6f;
                c.Fill(new RectF(x1, midY, x1 + reach / 6f, midY + 1), nameColor, a);
            }
            Diamond(c, new Vector2(cx - nm.X / 2 - 7, midY + 0.5f), 1.5f, nameColor, 0.7f * caption);
            Diamond(c, new Vector2(cx + nm.X / 2 + 7, midY + 0.5f), 1.5f, nameColor, 0.7f * caption);
            c.Opacity = ink;
            y += nm.Y + 4 + (BossBarArt.Frame(app) is null ? 0f : h * BossBarArt.Above);
        }

        // 피해 꼬리 상태
        var ratio = Math.Clamp(bar.Ratio, 0f, 1f);
        var tick = _world?.Tick ?? 0;
        if (_bossName[i] != bar.Name) _bossIntro[i] = tick;   // 새 막대 — 등장 차오름 시작
        if (_bossName[i] != bar.Name || ratio >= _bossTrail[i])
        {
            _bossName[i] = bar.Name;
            _bossTrail[i] = ratio;
            _bossHoldUntil[i] = tick;
        }
        else
        {
            if (ratio < _bossLast[i] && _bossLast[i] >= _bossTrail[i] - 1e-4f) _bossHoldUntil[i] = tick + BossTrailHold;   // 새 꼬리일 때만
            if (tick > _bossHoldUntil[i])
            {
                var dt = Math.Max(0, tick - _bossTick[i]) / (float)World.TicksPerSecond;
                var gap = _bossTrail[i] - ratio;
                _bossTrail[i] = MathF.Max(ratio, _bossTrail[i] - (gap * (1f - MathF.Exp(-BossTrailEase * dt)) + BossTrailMin * dt));
            }
        }
        _bossLast[i] = ratio;
        _bossTick[i] = tick;

        // 유리 반사를 합친 빈 홈 → 꼬리·채움 → 눈금 → 금속 틀.
        // 그림이 없으면 코드 테(청동 2px + 위 밝은 줄)와 양 끝 마름모
        var r = new RectF(cx - w / 2, y, cx + w / 2, y + h);
        var frame = BossBarArt.Frame(app);
        // 위쪽 입구에서 왕관과 공격 준비 자세가 막대에 가려질 때 유리와 테를 함께 옅게 한다.
        var opacity = 1f;
        if (frame is not null && BossScreenBounds is { } boss)
            opacity = 0.32f + 0.68f * Clearance(r, boss);
        opacity = float.Lerp(MathF.Min(opacity, .14f), opacity, face);
        if (frame is not null && BossHandBounds is { } hand) opacity *= 0.3f + 0.7f * Clearance(r, hand);
        if (frame is null)
        {
            c.Fill(new RectF(r.X0 - 3, r.Y0 - 3, r.X1 + 3, r.Y1 + 3), Theme.Black, 0.55f);
            c.Fill(new RectF(r.X0 - 2, r.Y0 - 2, r.X1 + 2, r.Y1 + 2), BossEdge);
            c.Fill(new RectF(r.X0 - 2, r.Y0 - 2, r.X1 + 2, r.Y0 - 1), BossEdgeLight, 0.8f);
        }
        if (frame is not null) BossBarArt.Well(c, frame, r, opacity * opacity);
        else c.Fill(r, BossTrough);
        // 등장 차오름(BossIntroTicks — 왼쪽에서 오른쪽으로, 끝이 부드럽게): 보스전 시작을 한 번 알리는 움직임. 채움·꼬리 모두 이 폭까지만
        var intro = Math.Clamp((tick - _bossIntro[i]) / (float)BossIntroTicks, 0f, 1f);
        var reveal = 1f - (1f - intro) * (1f - intro) * (1f - intro);
        var fillX = r.X0 + r.Width * MathF.Min(ratio, reveal);
        var trailX = r.X0 + r.Width * MathF.Min(_bossTrail[i], reveal);
        if (trailX > fillX)
        {
            // 꼬리도 혈액과 같은 명암. 붙잡혀 있는 동안 밝고, 줄어드는 동안 조금 가라앉는다.
            var held = tick <= _bossHoldUntil[i];
            BossBarArt.Liquid(c, frame, r, fillX, trailX, trail: true, alpha: opacity * (held ? 0.95f : 0.8f));
        }
        if (ratio > 0f)
        {
            BossBarArt.Liquid(c, frame, r, r.X0, fillX, alpha: opacity);
            // 채움과 꼬리 사이 짙은 선 — 조금 깎였을 때도 깎인 양이 또렷하게
            if (trailX > fillX + 0.5f) c.Fill(new RectF(fillX - 0.5f, r.Y0, fillX + 0.5f, r.Y1), new Rgb(40, 6, 6), 0.9f);
        }
        // 25% 눈금 — 체력 단계 규칙이 없어 옅게. 압축 줄은 뺌
        if (!compact)
            for (var q = 1; q < 4; q++)
            {
                var tx = r.X0 + r.Width * q / 4f;
                c.Fill(new RectF(tx, r.Y0, tx + 0.5f, r.Y1), Theme.Black, 0.16f);
            }
        if (frame is not null)
        {
            BossBarArt.Draw(c, frame, r, opacity * (compact ? 0.78f : 1f));
            return y + h + h * BossBarArt.Below + 6f;
        }
        if (compact) return y + h + 8;
        var capR = h * 0.5f + (bar.Boss ? 5f : 3.5f);
        Diamond(c, new Vector2(r.X0 - 3, r.Center.Y), capR, BossEdge, 1f);
        Diamond(c, new Vector2(r.X1 + 3, r.Center.Y), capR, BossEdge, 1f);
        Diamond(c, new Vector2(r.X0 - 3, r.Center.Y), capR - 2f, BossEdgeLight, 1f);
        Diamond(c, new Vector2(r.X1 + 3, r.Center.Y), capR - 2f, BossEdgeLight, 1f);
        Diamond(c, new Vector2(r.X0 - 3, r.Center.Y), capR - 4f, Theme.DarkRed, 1f);
        Diamond(c, new Vector2(r.X1 + 3, r.Center.Y), capR - 4f, Theme.DarkRed, 1f);
        return y + h + 10;
    }

    /// <summary>마름모(가로 1 가상 px 띠를 쌓음) — 반지름 <paramref name="radius"/>.</summary>
    private static void Diamond(UiCanvas c, Vector2 center, float radius, Rgb color, float alpha)
    {
        if (radius <= 0f) return;
        const float step = 0.5f;
        for (var dy = -radius; dy < radius; dy += step)
        {
            var half = radius - MathF.Abs(dy + step / 2);
            c.Fill(new RectF(center.X - half, center.Y + dy, center.X + half, center.Y + dy + step), color, alpha);
        }
    }

    /// <summary>패시브 줄 칸 <paramref name="p"/>(열린 칸 <paramref name="count"/>개를 액티브 줄 아래 가운데에).</summary>
    public static RectF PassiveBox(int p, int count)
    {
        var total = count * PassiveCell + Math.Max(0, count - 1) * PassiveGap;
        var x = Theme.Width / 2f - total / 2f + p * (PassiveCell + PassiveGap);
        return new RectF(x, PassiveTop, x + PassiveCell, PassiveTop + PassiveCell);
    }

    /// <summary>
    /// 무기 칸 하나(무기 그릇 <paramref name="i"/>): 아이콘 + 쿨 덮개(키 주문·자동 모두 — 회피 대시 칸처럼 12시부터 시계 방향으로 걷힘, 1초 넘게 남으면 가운데 남은 초).
    /// 위 줄 = 왼쪽 키 글자·오른쪽 레벨, 아래 줄 = 마나 소모(푸른 글씨 — 2026-12-07 사용자 "마나 소모량과 스킬 레벨이 둘 다 보이게").
    /// 채널 주문(인페르노 등 — 누르는 동안 쏨)은 초당 소모 <c>21/s</c>, 쓰는 중이면 금빛 테 + 칸 아래로 흘러 나가는 푸른 막대("채널링도 직관적으로").
    /// 쓰면 한동안 이어지는 주문(파이어 월·하이드라·방패 등)은 칸 둘레에 노란 테가 생겨 남은 시간만큼 12시부터 시계 방향으로 지워진다(2026-12-24 사용자 "롤처럼").
    /// 시전 중이면 금빛 테, 쿨이 끝났는데 마나가 모자라면 어둡게 + 마나 글씨 붉게(예전 아래 푸른 줄 자리를 글씨가 맡음).
    /// 얼음 검을 든 동안 잠긴 다른 주문은 더 어둡게(<see cref="Core.Sim.Weapons.HeroStrike.Locks"/>).
    /// </summary>
    private void DrawWeaponCell(UiCanvas c, RectF box, Hero hero, int i, string? key)
    {
        var slot = hero.Weapons[i];
        var swinging = slot.Def is { Strike: true } && slot.Pattern.Active;   // 검을 든 동안 이 칸은 휘두르기다(마나를 더 내지 않는다)
        DrawSlot(c, box, swinging ? SwingIcon : slot.Def?.Icon, slot.IsEmpty ? 0 : slot.Level, slot.Def?.MaxLevel ?? 0, slot.Evolved, levelTop: true);
        var cool = Core.Sim.Weapons.WeaponsSystem.CooldownRatio(_world!, i);
        if (cool > 0f)
        {
            c.Sweep(Shrink(box, 2), 1f - cool, Theme.Black, 0.6f);
            if (slot.Cooldown >= 1f)
                Ui.Centered(c, MathF.Ceiling(slot.Cooldown).ToString(Inv), box.Center.X, box.Center.Y - 8, Theme.SmallText, Theme.Text);
        }
        if (slot.Def is { } spell)
        {
            var stats = Core.Sim.Weapons.WeaponStats.Resolve(spell, slot.Level, hero.Stats, Core.Sim.Weapons.FirePatterns.Of(spell));
            var channel = stats.Channel && stats.ManaPerSec > 0f;
            var channeling = channel && hero.ChannelSlot == i;
            // 모자람: 쓰기 시작에는 mana_cost(채널도 처음에 냄), 채널 중이면 한 틱 소모
            var manaCost = swinging ? 0f : Core.Sim.Weapons.WeaponStats.NextManaCost(spell, hero);
            var shortMana = channeling ? hero.Mana < stats.ManaPerSec * World.Dt : cool <= 0f && hero.Mana < manaCost;
            if (Core.Sim.Weapons.HeroStrike.Locks(hero, slot)) c.Fill(box, Theme.Black, 0.65f);
            else if (shortMana) c.Fill(box, Theme.Black, 0.45f);
            var cost = channel ? string.Create(Inv, $"{stats.ManaPerSec:0.#}/s") : manaCost.ToString("0.#", Inv);
            if (channel || manaCost > 0f)
            {
                var size = c.MeasureText(cost, ManaCostText);
                var at = new Vector2(box.X0 + 2, box.Y1 - size.Y - 1);
                c.Fill(new RectF(box.X0 + 1, at.Y, at.X + size.X + 2, box.Y1 - 1), Theme.Black, 0.6f);
                c.Text(cost, at, ManaCostText, shortMana ? ManaShortColor : ManaCostColor);
            }
            if (hero.SpellCastSlot == i || channeling) Ui.Outline(c, box, Theme.Gold);
            if (channeling)
            {
                // 칸 아래 흐르는 막대: 짧은 푸른 마디가 왼쪽 → 오른쪽으로 흘러 "마나가 계속 빠져나감"
                var bar = new RectF(box.X0, box.Y1 + 2, box.X1, box.Y1 + 5);
                c.Fill(bar, Theme.Black, 0.7f);
                var phase = _world!.Tick * World.Dt * 1.6f % 1f;
                for (var s = 0; s < 4; s++)
                {
                    var x0 = bar.X0 + ((s / 4f + phase) % 1f) * bar.Width;
                    c.Fill(new RectF(x0, bar.Y0, MathF.Min(bar.X1, x0 + bar.Width * 0.14f), bar.Y1), ManaCostColor, 0.95f);
                }
            }
        }
        var left = Core.Sim.Weapons.WeaponsSystem.ActiveRatio(_world!, i);
        if (left > 0f)
        {
            var rim = Shrink(box, -2);
            Ui.Outline(c, rim, Theme.Black, 0.55f, ActiveRimWidth);
            Ui.OutlineLeft(c, rim, left, ActiveRim, ActiveRimEdge, Theme.White, ActiveRimWidth);
        }
        if (key is not null)
        {
            c.Fill(new RectF(box.X0 + 2, box.Y0 + 2, box.X0 + 15, box.Y0 + 15), Theme.Black, 0.76f);
            Ui.Centered(c, key, box.X0 + 8.5f, box.Y0 + 1, Theme.SmallText, Theme.Focus);
        }
    }

    /// <summary>지속 테(이어지는 주문의 남은 시간) 색·두께 — 시전 중 금빛 테(<see cref="Theme.Gold"/>, 1px)와 갈리게 더 밝고 두껍게.</summary>
    private static readonly Rgb ActiveRim = new(255, 222, 92), ActiveRimEdge = new(176, 112, 22);
    private const float ActiveRimWidth = 2.5f;

    /// <summary>무기 칸 마나 소모 글씨(2026-12-07): 크기·푸른색(마나 구슬과 같은 계열, 어두운 칸 위에서 읽히게 밝게)·모자랄 때 붉은색.</summary>
    private const float ManaCostText = 11f;
    private static readonly Rgb ManaCostColor = new(120, 170, 255), ManaShortColor = new(235, 90, 80);

    /// <summary>
    /// 패시브 칸 발동 표시(2026-11-18 사용자 결정 "롤처럼"): 쿨 = 무기 칸과 같은 덮개(1초 넘게 남으면 가운데 초), 켜짐 = 금빛 맥동 테 + 아래 남은 시간 막대,
    /// 중첩 = 왼쪽 위 숫자(가득이면 금빛 — 오른쪽 아래 레벨 숫자와 겹치지 않게). 켜짐 테는 중첩형(정복자)이면 가득 찼을 때만.
    /// </summary>
    public static void DrawProc(UiCanvas c, RectF box, Core.Sim.Weapons.Procs.ProcView v, int stageTick)
    {
        if (v.Cooldown > 0f && v.CooldownMax > 0f)
        {
            c.Sweep(Shrink(box, 2), 1f - Math.Clamp(v.Cooldown / v.CooldownMax, 0f, 1f), Theme.Black, 0.6f);
            if (v.Cooldown >= 1f) Ui.Centered(c, MathF.Ceiling(v.Cooldown).ToString(Inv), box.Center.X, box.Center.Y - 8, Theme.SmallText, Theme.Text);
        }
        if (v.Active > 0f && v.ActiveMax > 0f)
        {
            if (v.Glow)
            {
                var pulse = 0.65f + 0.35f * MathF.Sin(stageTick * MathF.Tau / World.TicksPerSecond * 3f);
                c.Fill(Shrink(box, 2), Theme.Gold, 0.12f * pulse);
                Ui.Outline(c, Shrink(box, -1), Theme.Gold, pulse, 2f);
            }
            var ratio = Math.Clamp(v.Active / v.ActiveMax, 0f, 1f);
            c.Fill(new RectF(box.X0, box.Y1 + 2, box.X1, box.Y1 + 4), Theme.Black, 0.7f);
            c.Fill(new RectF(box.X0, box.Y1 + 2, box.X0 + box.Width * ratio, box.Y1 + 4), Theme.Gold);
        }
        if (v.Stacks > 0)
        {
            var text = v.Stacks.ToString(Inv);
            var size = c.MeasureText(text, 11f);
            var at = new Vector2(box.X0 + 1, box.Y0);
            c.Fill(new RectF(at.X - 1, at.Y, at.X + size.X + 1, at.Y + size.Y), Theme.Black, 0.6f);
            c.Text(text, at, 11f, v.StacksMax > 0 && v.Stacks >= v.StacksMax ? Theme.Gold : Theme.Text);
        }
    }

    /// <summary>칸 바탕·아이콘·레벨. <paramref name="levelTop"/> = 레벨을 오른쪽 위에(무기 칸 — 아래 줄은 마나 소모, 2026-12-07), 아니면 오른쪽 아래(패시브 칸).</summary>
    private void DrawSlot(UiCanvas c, RectF box, IconDef? icon, int level, int maxLevel, bool evolved, bool levelTop = false)
    {
        var plate = .14f + .86f * _slotClear;
        UiRelief.Slot(c, box.Inflate(1), level <= 0, (level > 0 || levelTop ? 1f : 0.67f) * plate);
        if (evolved) Ui.Outline(c, box, Theme.Gold);
        if (level <= 0) return;
        Ui.Icon(c, app.Defs, icon, Shrink(box, 2), .65f + .35f * _slotClear);
        var max = maxLevel > 0 && level >= maxLevel;
        // 무기 칸은 최대 레벨도 숫자(금빛) — "MAX" 는 위 줄 왼쪽 키 글자에 붙어 "WMAX" 로 읽혔다(2026-12-07 캡처)
        var text = levelTop ? string.Create(Inv, $"Lv{level}") : max ? "MAX" : level.ToString(Inv);
        if (levelTop)
        {
            var size = c.MeasureText(text, ManaCostText);
            var at = new Vector2(box.X1 - size.X - 2, box.Y0 + 1);
            c.Fill(new RectF(at.X - 1, at.Y, box.X1 - 1, at.Y + size.Y), Theme.Black, 0.55f);
            c.Text(text, at, ManaCostText, max ? Theme.Gold : Theme.Text);
            return;
        }
        Ui.Right(c, text, box.X1 - 1, box.Y1 - 13, Theme.SmallText, max ? Theme.Gold : Theme.Text);
    }

    /// <summary>코드 구슬(대체) 반지름(가상 px — 지름 72, 기획 12.1 V12)과 돌 테·유리 색.</summary>
    public const float OrbRadius = 36f;
    private static readonly Rgb OrbStone = new(104, 94, 80);
    private static readonly Rgb OrbStoneDark = new(46, 40, 34);
    private static readonly Rgb OrbGlass = new(14, 8, 8);
    /// <summary>원작 구슬 둘레 테(청동 + 안쪽 어두운 줄).</summary>
    private static readonly Rgb OrbRim = new(118, 94, 56);
    private static readonly Rgb OrbRimDark = new(28, 20, 12);
    /// <summary>빈 부분 = 같은 구슬에 곱하는 어두운 색(빈 유리).</summary>
    private static readonly Rgb OrbEmpty = new(46, 36, 40);
    /// <summary>마나 구슬 수면 줄·코드 구슬 액체(푸른)·어두운 액체.</summary>
    private static readonly Rgb ManaLiquid = new(70, 120, 240);
    private static readonly Rgb ManaDark = new(20, 30, 90);
    private static readonly Rgb XpGold = new(211, 143, 47);
    private static readonly Rgb XpTrough = new(24, 16, 12);
    public const int XpSegments = 10;

    // hud-focus.svg의 위쪽은 3배, 아래쪽은 2배 원화. 키와 글자는 기존 전투 HUD와 같은 크기로 따로 그린다.
    private void DrawFocus(UiCanvas c, bool locked, bool canTap, int level, float ratio)
    {
        var sheet = (app.Art as ArtServices)?.Store.Load("own/ui/hud-focus.png");
        var key = TargetPromptKey;
        if (sheet is not null) c.Texture(sheet, FocusSource(c, 0, 0, 168, 60), new RectF(0, 368, 168, 428), Rgb.White);
        if (HudInsignia.Sheet(app) is { } insignia)
            HudInsignia.Draw(c, insignia, locked ? Insignia.Normal : Insignia.Empty,
                key.Center, key.Width, canTap || locked ? Rgb.White : Theme.TextDim);
        else UiRelief.Slot(c, key, false, 1f);
        Ui.Centered(c, TargetKey, key.Center.X, key.Center.Y - 9.5f, Theme.BodyText, locked ? Theme.Focus : Theme.Text);
        HintRow("짧게", locked ? "다음 대상" : "대상 고정", key.Center.Y - 9, canTap);
        HintRow("길게", "고정 해제", key.Center.Y + 9, locked);
        var label = string.Create(Inv, $"Lv {level}");
        Ui.Centered(c, label, XpBox.Center.X + 0.5f, XpBox.Y0 - 18.5f, Theme.SmallText, Theme.Black);
        Ui.Centered(c, label, XpBox.Center.X, XpBox.Y0 - 19.5f, Theme.SmallText, Theme.Focus);
        DrawXpBar(c, XpBox, ratio, sheet);

        void HintRow(string press, string action, float y, bool enabled)
        {
            var pos = new Vector2(key.X1 + 17, y - 7.5f);
            var text = new Vector2(key.X1 + 50, y - 7.5f);
            c.Text(press, pos + Vector2.One, Theme.SmallText, Theme.Black);
            c.Text(action, text + Vector2.One, Theme.SmallText, Theme.Black);
            c.Text(press, pos, Theme.SmallText, Theme.Brass, enabled ? 1f : 0.68f);
            c.Text(action, text, Theme.SmallText, Theme.Text, enabled ? 1f : 0.65f);
        }
    }

    /// <summary>등불 이름 양옆에 레벨 표식의 황동 장식을 붙인다.</summary>
    internal static void DrawWings(UiCanvas c, AppServices app, float left, float right, float y, float alpha)
    {
        if ((app.Art as ArtServices)?.Store.Load("own/ui/hud-focus.png") is not { } sheet) return;
        c.Texture(sheet, FocusSource(c, 6, 45, 67, 59), new RectF(left - 49, y - 5, left - 5, y + 5), Rgb.White, alpha);
        c.Texture(sheet, FocusSource(c, 101, 45, 162, 59), new RectF(right + 5, y - 5, right + 49, y + 5), Rgb.White, alpha);
    }

    private static RectI FocusSource(UiCanvas c, int x0, int y0, int x1, int y1)
    {
        var scale = c.Scale > 2.25f ? 3 : 2;
        var top = scale == 3 ? 0 : 252;
        return new RectI(x0 * scale, top + y0 * scale, x1 * scale, top + y1 * scale);
    }

    /// <summary>호박색 채움 위에 10칸 눈금을 새기고 황동 테와 마름모 장식을 덧댄다.</summary>
    public static void DrawXpBar(UiCanvas c, RectF box, float ratio, Texture2D? sheet = null)
    {
        c.Fill(box.Inflate(1), OrbRimDark);
        c.Fill(box, XpTrough);
        // 양끝 장식에 첫 경험치나 마지막 빈칸이 가려지지 않게 보이는 홈만 10등분한다.
        var inset = sheet is null ? 0f : 6f;
        var start = box.X0 + inset;
        var width = box.Width - 2 * inset;
        var fillX = start + width * Math.Clamp(ratio, 0f, 1f);
        if (fillX > start)
        {
            var fill = new RectF(start, box.Y0, fillX, box.Y1);
            if (sheet is not null) c.Texture(sheet, FocusSource(c, 10, 76, 158, 83), fill, Rgb.White);
            else c.Fill(fill, XpGold);
            c.Fill(new RectF(Math.Max(start, fillX - 1), box.Y0, fillX, box.Y1), Theme.Focus, 0.8f);
        }
        for (var i = 1; i < XpSegments; i++)
        {
            var x = start + width * i / XpSegments;
            c.Fill(new RectF(x - 0.5f, box.Y0, x + 0.5f, box.Y1), x < fillX ? OrbRimDark : Theme.Bronze, 0.55f);
        }
        if (sheet is not null)
            c.Texture(sheet, FocusSource(c, 0, 60, 168, 75),
                new RectF(box.X0 - 10, box.Y0 - 4, box.X1 + 10, box.Y1 + 4), Rgb.White);
        else Ui.Outline(c, box.Inflate(1), Theme.Brass);
    }

    private static RectF Shrink(RectF r, float d) => new(r.X0 + d, r.Y0 + d, r.X1 - d, r.Y1 - d);
}
