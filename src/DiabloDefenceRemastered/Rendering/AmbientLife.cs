using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Map;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Rectangle = Microsoft.Xna.Framework.Rectangle;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 방의 작은 생명감(2026-12-03 사용자 "매달린 사슬·거미줄 흔들림, 천장 물방울과 바닥 잔물결, 가끔 지나가는 쥐 — 적용해보자"). 표시 전용(판과 무관한 자체 난수, 시간은 스테이지 초).
/// 납골당 기둥 사이의 거미줄은 <see cref="OssuaryDetails"/>에서 배치한다. 바닥 유골은 방 메시에 포함된다.
/// <list type="bullet">
/// <item>물방울: 방마다 새는 자리 <see cref="Leaks"/> 곳(벽 가까운 바닥)을 정해, 자리마다 다른 간격으로 천장(<see cref="CeilingHeight"/>)에서 물방울이 떨어져 바닥에 잔물결 고리 둘이 퍼진다.</item>
/// <item>쥐: <see cref="RatEvery"/> 초쯤마다 쪼르르 달리다 잠깐 멈췄다 다시 달려 사라진다. 절반은 주인공 둘레 빛 닿는 바닥을 가로질러(<see cref="RatNear"/>), 나머지는 화면 안 벽·기둥 밑을 따라.
/// 벽 밑만 고르면 보이는 벽이 뒤 벽뿐이라 늘 화면 위 어두운 데서만 나와 거의 안 보였다. 그림은 둥근 점 몇 개(몸·머리·꼬리).</item>
/// <item>사슬: 3D 방 뒤 벽(벽 횃불이 붙은 벽)에서 이웃 횃불 사이에 사슬이 매달려 진자처럼 흔들린다.</item>
/// </list>
/// 모두 빛 곱하기 앞(유닛·벽과 같은 층)에 그려 횃불·주문 빛이 닿는 곳에서만 보인다 — 어둠 속 쥐는 거의 안 보인다. 3D 방이면 방 깊이로 앞의 벽·기둥이 가린다.
/// </summary>
public sealed class AmbientLife : IDisposable
{
    public const int Leaks = 10;
    /// <summary>천장 높이(월드 px)·중력(px/s²)·물방울 간격(초 — 최소·폭)·잔물결 시간(초)·최대 반경(px).</summary>
    public const float CeilingHeight = 175f, Gravity = 900f, DripMin = 1.6f, DripSpread = 3.2f, RippleTime = 1.0f, RippleRadius = 18f;
    /// <summary>쥐가 나오는 간격(초 — 최소·폭, 2026-12-03 사용자 "더 잦게" 15~35 → 6~14)·달리는 빠르기(px/s)·달리는 거리(px).</summary>
    public const float RatEvery = 6f, RatEverySpread = 8f, RatSpeed = 150f, RatRun = 220f, RatPause = 0.45f;
    /// <summary>주인공 둘레에서 쥐가 지나가는 거리(월드 px — 최소·폭, 바닥 타원).</summary>
    public const float RatNear = 110f, RatNearSpread = 90f;
    /// <summary>뒤 벽 횃불로 보는 거리(하위 칸 — 횃불 끝 X·Y 가운데 작은 쪽이 이보다 작으면 뒤 벽).</summary>
    private const float BackWallTorch = 1.5f;
    /// <summary>사슬 길이(px — 최소·폭)·고리 간격(px)·흔들림 각(라디안).</summary>
    public const float ChainMin = 30f, ChainSpread = 26f, LinkStep = 4.2f, ChainSwing = 0.07f;
    private const float Z1 = 39.1918f;   // 높이 1(하위 칸) = 화면 px

    private static readonly Rgb Water = new(196, 210, 226), RatFur = new(62, 52, 46), RatSheen = new(96, 84, 76), RatTail = new(110, 86, 80), Iron = new(235, 228, 220);

    private readonly Texture2D _link, _oval;
    internal Texture2D ChainLink => _link;
    internal OssuaryDetails Details { get; } = new();
    /// <summary>쥐 크기 배율 — 처음(1)은 게임 크기에서 흐린 얼룩이라 쥐로 안 읽혔다.</summary>
    public const float RatScale = 1.4f;
    private readonly Random _rng = new(0xA11F3);
    private readonly List<(Vector2 Ground, float Period, float Phase)> _leaks = [];
    private readonly List<(Vector2 Hook, float Length, float Period, float Phase, float FootY)> _chains = [];
    private object? _forMap;
    private float _nextRat = 4f;
    private (Vector2 From, Vector2 Dir, float Born, float Length)? _rat;

    public AmbientLife(GraphicsDevice device)
    {
        _link = LinkTexture(device);
        _oval = OvalTexture(device);
    }

    public Vector2? DripAt(Vector2 hero, float time)
    {
        var fall = MathF.Sqrt(2f * CeilingHeight / Gravity);
        foreach (var (ground, period, phase) in _leaks)
        {
            float age = (time + phase) % period - fall;
            if (age >= 0 && age < World.Dt && Vector2.DistanceSquared(hero, ground) < 210f * 210f)
                return ground;
        }
        return null;
    }

    private float U() => (float)_rng.NextDouble();

    /// <summary>지금 방의 새는 자리·사슬 수(로그).</summary>
    public string Summary => $"leaks={_leaks.Count} chains={_chains.Count} {Details.Summary}";

    /// <summary>다음 <see cref="Setup"/> 이 같은 방이어도 다시 정하게 — 콘솔 <c>reload room</c>(횃불 자리가 바뀌었을 수 있음).</summary>
    public void Forget() => _forMap = null;

    /// <summary>바깥 방에서는 낙수·사슬·쥐를 두지 않고 홍예의 거미줄만 건다. 방이 바뀌었으면 참.</summary>
    internal bool SetupOutdoors(object map, ArenaGrid grid, IReadOnlyList<RoomSky.WebMark> webs)
    {
        if (ReferenceEquals(map, _forMap)) return false;
        _forMap = map;
        _leaks.Clear();
        _chains.Clear();
        _rat = null;
        Details.Hang(grid, webs);
        return true;
    }

    /// <summary>방이 바뀌면 새는 자리·사슬을 다시 정하고 참. <paramref name="torches"/> = 3D 방 벽 횃불(없으면 사슬 없음).</summary>
    public bool Setup(object map, ArenaGrid grid, IReadOnlyList<XnaVector3>? torches)
    {
        if (ReferenceEquals(map, _forMap)) return false;
        _forMap = map;
        _leaks.Clear();
        _chains.Clear();
        _rat = null;
        var iso = grid.Iso;
        Details.Setup(grid, torches);
        // 뒤 벽 첫 아치 앞은 횃불이 닿는다. 두 곳은 이 자리에 두고 나머지는 방마다 흩어 놓는다.
        if (torches is not null && grid.Map.Id.StartsWith("cathedral_", StringComparison.Ordinal))
        {
            if (grid.IsWalkable(5, 3)) _leaks.Add((iso.CellCenter(5, 3), 3.6f, 1.18f));
            if (grid.IsWalkable(3, 5)) _leaks.Add((iso.CellCenter(3, 5), 4.3f, 0.3f));
        }
        // 벽 가까운 바닥(벽에서 1~4칸)만 — 물은 벽을 타고 새고, 횃불 빛이 닿아 보인다(맵 아무 데나 두면 대부분 어둠 속·화면 밖이었다)
        bool NearWall(int tx, int ty)
        {
            for (var dy = -4; dy <= 4; dy++)
                for (var dx = -4; dx <= 4; dx++)
                    if (!grid.IsWalkable(tx + dx, ty + dy)) return true;
            return false;
        }
        for (var tries = 0; tries < 400 && _leaks.Count < Leaks; tries++)
        {
            var (tx, ty) = (_rng.Next(grid.Size), _rng.Next(grid.Size));
            if (!grid.IsWalkable(tx, ty) || !grid.IsWalkable(tx + 1, ty) || !grid.IsWalkable(tx, ty + 1) || !NearWall(tx, ty)) continue;
            var ground = iso.CellCenter(tx, ty) + new Vector2((U() - 0.5f) * 24f, (U() - 0.5f) * 12f);
            if (_leaks.Any(l => Vector2.DistanceSquared(l.Ground, ground) < 105f * 105f)) continue;
            _leaks.Add((ground, DripMin + DripSpread * U(), U() * 10f));
        }
        if (torches is null || torches.Count < 2) return true;
        Vector2 Screen(float x, float y, float z) => new(32f * iso.N + 32f * (x - y), iso.H + 16f + 16f * (x + y) - Z1 * z);
        // 깊이 y: 벽에 붙은 것은 벽 면보다 조금 앞(WorldRenderer 횃불과 같은 식 — 높이 항 0.8165·z 와 앞당김 0.15). 바닥 y 만 쓰면 벽 뒤로 가려졌다
        float FootY(float x, float y, float z) => iso.H + 16f + 16f * (x + y + 0.8165f * z + 0.15f);
        // 같은 벽(가로·세로 좌표 하나가 같은) 이웃 횃불 사이 가운데에 사슬(가끔 둘)
        // 뒤 두 벽(tx·ty 0 쪽) 횃불만 — 앞 두 변 허리 높이 벽 횃불(2026-12-03) 위는 허공이라 사슬이 걸릴 데가 없다
        var sorted = torches.Where(t => MathF.Min(t.X, t.Y) < BackWallTorch).OrderBy(t => t.X).ThenBy(t => t.Y).ToList();
        foreach (var a in sorted)
            foreach (var b in sorted)
            {
                var sameWallX = MathF.Abs(a.X - b.X) < 0.05f && b.Y > a.Y;
                var sameWallY = MathF.Abs(a.Y - b.Y) < 0.05f && b.X > a.X;
                if (!sameWallX && !sameWallY) continue;
                if (sorted.Any(c => c != a && c != b && (sameWallX ? MathF.Abs(c.X - a.X) < 0.05f && c.Y > a.Y && c.Y < b.Y : MathF.Abs(c.Y - a.Y) < 0.05f && c.X > a.X && c.X < b.X))) continue;
                if (U() < 0.35f) continue;   // 모든 칸에 걸면 줄지어 보임
                var (mx, my) = ((a.X + b.X) * 0.5f, (a.Y + b.Y) * 0.5f);
                var z = a.Z + 1.15f;
                var n = U() < 0.4f ? 2 : 1;
                for (var k = 0; k < n; k++)
                {
                    var along = (k - (n - 1) * 0.5f) * 0.55f;
                    var (cx, cy) = sameWallX ? (mx, my + along) : (mx + along, my);
                    _chains.Add((Screen(cx, cy, z), ChainMin + ChainSpread * U(), 2.6f + 1.6f * U(), U() * 10f, FootY(cx, cy, z)));
                }
            }
        return true;
    }

    /// <summary>
    /// 그린다(빛 곱하기 앞 — 유닛·벽과 같은 층, 이미 시작한 batch). <paramref name="depth"/> = 3D 방이면 깊이 값(발 y / 4096 — 방 메시가 가림).
    /// <paramref name="view"/> = 보이는 월드 사각형, <paramref name="time"/> = 스테이지 초, <paramref name="grid"/> = 쥐 길 찾기.
    /// </summary>
    public void Draw(SpriteBatch batch, Texture2D dot, Texture2D ring, RectF view, float time, bool depth, ArenaGrid grid, Vector2 hero, RoomReactions reactions)
    {
        float Layer(float footY) => depth ? Math.Clamp(footY / 4096f, 1e-5f, 1f) : 0f;
        var dotSrc = new Rectangle(0, 0, dot.Width, dot.Height);
        var dotOrigin = new XnaVector2(dot.Width * 0.5f, dot.Height * 0.5f);
        bool Seen(Vector2 p, float margin) => p.X > view.X0 - margin && p.X < view.X1 + margin && p.Y > view.Y0 - margin && p.Y < view.Y1 + margin + CeilingHeight;
        void Blob(Vector2 at, float w, float h, float rot, Rgb c, float a, float footY) =>
            batch.Draw(dot, at.ToXna(), dotSrc, c.ToXna(a), rot, dotOrigin, new XnaVector2(w / dot.Width, h / dot.Height), SpriteEffects.None, Layer(footY));
        // 또렷한 타원(쥐 — 둥근 빛 점은 가장자리가 흐려 작은 크기에서 얼룩이 됐다)
        void Oval(Vector2 at, float w, float h, float rot, Rgb c, float a, float footY) =>
            batch.Draw(_oval, at.ToXna(), null, c.ToXna(a), rot, new XnaVector2(_oval.Width * 0.5f, _oval.Height * 0.5f),
                new XnaVector2(w / _oval.Width, h / _oval.Height), SpriteEffects.None, Layer(footY));

        // ── 물방울·잔물결 ──
        var fall = MathF.Sqrt(2f * CeilingHeight / Gravity);
        foreach (var (g, period, phase) in _leaks)
        {
            if (!Seen(g, 40f)) continue;
            var t = (time + phase) % period;
            // 같은 곳으로 계속 떨어져 젖은 줄눈과 얇은 반사가 남는다.
            Blob(g, 46f, 21f, 0f, new Rgb(14, 22, 28), 0.44f, g.Y);
            Blob(g + new Vector2(3f, 1.5f), 18f, 2.1f, -0.16f, Water, 0.25f, g.Y);
            if (t < fall)
            {
                var drop = 0.5f * Gravity * t * t;
                var v = Gravity * t;
                var len = Math.Clamp(v * 0.022f, 3f, 13f);
                var tip = g - new Vector2(0f, CeilingHeight - drop);
                Blob(tip - new Vector2(0f, len * 0.42f), 2.6f, len, 0f, Water, 0.85f, g.Y);
                Oval(tip, 1.9f, 3.2f, 0f, Water, 0.88f, g.Y);
                Oval(tip - new Vector2(0.3f, 0.7f), 1f, 1.5f, 0f, Rgb.White, 1f, g.Y);
            }
            else
            {
                // 물방울마다 세기와 뒤따르는 파문 간격을 바꾼다. 한 번 번지는 동안은 같은 값을 쓴다.
                var dropId = (uint)MathF.Floor((time + phase) / period);
                var strength = StableHash.ToUnit(StableHash.Of((uint)(phase * 1000f), dropId));
                var k = (t - fall) / (RippleTime * (0.74f + 0.26f * strength));
                if (k >= 1f) continue;
                for (var r = 0; r < 2; r++)
                {
                    var kr = k - r * (0.16f + 0.13f * strength);
                    if (kr <= 0f) continue;
                    var rad = 2f + RippleRadius * (0.68f + 0.46f * strength) * (1f - (1f - kr) * (1f - kr)) * (r == 0 ? 1f : 0.7f);
                    var alpha = (r == 0 ? 0.69f : 0.44f * strength) * (1f - kr) * (1f - kr);
                    batch.Draw(ring, g.ToXna(), null, Water.ToXna(alpha), 0f, new XnaVector2(ring.Width * 0.5f, ring.Height * 0.5f),
                        new XnaVector2(rad * 2f / ring.Width, rad / ring.Height), SpriteEffects.None, Layer(g.Y));
                }
                if (k < 0.25f)   // 튀는 물 알갱이 셋
                    for (var s = 0; s < 3; s++)
                    {
                        var ang = phase * 7f + s * 2.1f;
                        var up = 9f * (k / 0.25f) * (1f - k / 0.25f) * 4f;
                        Oval(g + new Vector2(MathF.Cos(ang) * 8f * (k / 0.25f), MathF.Sin(ang) * 4f * (k / 0.25f) - up), 1.6f, 2f, 0f, Water, 0.95f * (1f - k / 0.25f), g.Y);
                    }
            }
        }

        // ── 사슬(진자) ──
        foreach (var (hook, length, period, phase, footY) in _chains)
        {
            if (!Seen(hook, 80f)) continue;
            var swing = ChainSwing * MathF.Sin((time + phase) * MathF.Tau / period) + 0.02f * MathF.Sin((time + phase) * 2.7f);
            var gust = reactions.Gust(new Vector2(hook.X, footY), time);
            swing += 0.29f * gust.X + 0.1f * gust.Y;
            var dir = new Vector2(MathF.Sin(swing), MathF.Cos(swing));
            var links = (int)(length / LinkStep);
            for (var i = 0; i <= links; i++)
            {
                // 아래로 갈수록 조금 더 휨(진자 + 사슬 처짐)
                var s = i * LinkStep;
                var bend = new Vector2(MathF.Sin(swing * (1f + s / length * 0.6f)) * s - dir.X * s, 0f);
                var at = hook + dir * s + bend;
                var rot = (i % 2 == 0 ? 0f : MathF.PI / 2f) - swing;
                batch.Draw(_link, at.ToXna(), null, Iron.ToXna(1f), rot, new XnaVector2(_link.Width * 0.5f, _link.Height * 0.5f),
                    new XnaVector2(i % 2 == 0 ? 0.7f : 0.5f), SpriteEffects.None, Layer(footY));
            }
        }

        // ── 쥐 ──
        if (_rat is null && time >= _nextRat && ((U() < 0.5f && TryOpenRatPath(grid, hero, out var from, out var dirR, out var run)) || TryRatPath(grid, view, out from, out dirR, out run)))
            _rat = (from, dirR, time, run);
        if (_rat is { } rat)
        {
            var travel = rat.Length / RatSpeed;
            var age = time - rat.Born;
            if (age < 0f || age > travel + RatPause)
            {
                _rat = null;
                _nextRat = time + RatEvery + RatEverySpread * U();
            }
            else
            {
                // 절반쯤에서 킁킁 멈춤
                var moving = age < travel * 0.5f ? age : age < travel * 0.5f + RatPause ? travel * 0.5f : age - RatPause;
                var pos = rat.From + rat.Dir * (moving * RatSpeed);
                var stopped = age >= travel * 0.5f && age < travel * 0.5f + RatPause;
                var fade = Math.Clamp(MathF.Min(age, travel + RatPause - age) / 0.25f, 0f, 1f);
                var rot = MathF.Atan2(rat.Dir.Y, rat.Dir.X);
                const float k = RatScale;
                var bob = stopped ? 0.3f * MathF.Sin(age * 30f) : 0.8f * MathF.Abs(MathF.Sin(age * 38f));
                var body = pos - new Vector2(0f, (2.5f + bob) * k);
                var tailDir = -rat.Dir;
                var side = new Vector2(-rat.Dir.Y, rat.Dir.X);
                Blob(pos + new Vector2(0f, 0.5f), 11f * k, 3.5f * k, rot, new Rgb(0, 0, 0), 0.4f * fade, pos.Y);   // 그림자
                for (var s = 1; s <= 6; s++)   // 꼬리: 가늘고 길게, 몸 뒤로 휘며 흔들림
                {
                    var wig = MathF.Sin(age * 14f + s * 0.8f) * 1.6f * s / 6f * k;
                    var tp = body + tailDir * (4.5f + s * 2.1f) * k + side * wig + new Vector2(0f, s * 0.35f * k);
                    Oval(tp, 1.3f * k, 1.3f * k, 0f, RatTail, 0.95f * fade, pos.Y);
                }
                Oval(body, 10f * k, 5.5f * k, rot, RatFur, fade, pos.Y);                                          // 몸
                Oval(body - new Vector2(0f, 1.2f * k), 6f * k, 2.2f * k, rot, RatSheen, 0.8f * fade, pos.Y);   // 등 윤기
                var head = body + rat.Dir * 5.2f * k - new Vector2(0f, (stopped ? 1.4f : 0.6f) * k);
                Oval(head, 5f * k, 3.6f * k, rot, RatFur, fade, pos.Y);                                         // 머리(멈추면 들어 올림)
                Oval(head + rat.Dir * 2.4f * k + new Vector2(0f, 0.4f * k), 2f * k, 1.6f * k, rot, RatTail, fade, pos.Y);   // 코
                Oval(head - rat.Dir * 0.8f * k + side * 1.5f * k - new Vector2(0f, 1.6f * k), 1.8f * k, 1.8f * k, 0f, RatTail, fade, pos.Y);   // 귀
                Oval(head - rat.Dir * 0.8f * k - side * 1.5f * k - new Vector2(0f, 1.6f * k), 1.8f * k, 1.8f * k, 0f, RatTail, fade, pos.Y);
            }
        }
    }

    /// <summary>
    /// 주인공 둘레 빛 닿는 바닥을 가로지르는 길: 주인공에서 <see cref="RatNear"/>~ 떨어진 바닥 타원 위 한 점에서, 주인공을 스쳐 지나가는 쪽(둘레 접선)으로 달린다.
    /// 길 위 16px 마다 걸을 수 있는 칸이어야(벽·기둥을 뚫지 않게).
    /// </summary>
    private bool TryOpenRatPath(ArenaGrid grid, Vector2 hero, out Vector2 from, out Vector2 dir, out float run)
    {
        from = dir = default;
        run = 0f;
        var iso = grid.Iso;
        for (var tries = 0; tries < 12; tries++)
        {
            var a = U() * MathF.Tau;
            var r = RatNear + RatNearSpread * U();
            var start = hero + new Vector2(MathF.Cos(a), MathF.Sin(a) * 0.5f) * r;
            var tangent = new Vector2(-MathF.Sin(a), MathF.Cos(a) * 0.5f);
            if (U() < 0.5f) tangent = -tangent;
            tangent = Vector2.Normalize(tangent);
            var len = RatRun * (0.7f + 0.3f * U());
            var ok = true;
            for (var s = 0f; s <= len && ok; s += 16f)
            {
                var c = iso.CellOf(start + tangent * s);
                ok = grid.IsWalkable(c.X, c.Y);
            }
            if (!ok) continue;
            from = start;
            dir = tangent;
            run = len;
            return true;
        }
        return false;
    }

    /// <summary>화면 안 벽 밑 칸(걸을 수 있고 이웃 칸이 막힌)에서 벽을 따라 갈 수 있는 만큼(최대 <see cref="RatRun"/>) 고른다.</summary>
    private bool TryRatPath(ArenaGrid grid, RectF view, out Vector2 from, out Vector2 dir, out float run)
    {
        from = dir = default;
        run = 0f;
        var iso = grid.Iso;
        for (var tries = 0; tries < 30; tries++)
        {
            var p = new Vector2(view.X0 + U() * view.Width, view.Y0 + U() * view.Height);
            var c = iso.CellOf(p);
            if (!grid.IsWalkable(c.X, c.Y)) continue;
            // 막힌 이웃 하나 → 그 벽을 따라(칸 좌표에서 수직 방향)
            ReadOnlySpan<Int2> n = [new(1, 0), new(-1, 0), new(0, 1), new(0, -1)];
            foreach (var d in n)
            {
                if (grid.IsWalkable(c.X + d.X, c.Y + d.Y)) continue;
                var along = U() < 0.5f ? new Int2(d.Y, d.X) : new Int2(-d.Y, -d.X);
                var steps = 0;
                while (steps < 12 && grid.IsWalkable(c.X + along.X * (steps + 1), c.Y + along.Y * (steps + 1))
                       && !grid.IsWalkable(c.X + along.X * (steps + 1) + d.X, c.Y + along.Y * (steps + 1) + d.Y)) steps++;
                if (steps < 3) continue;
                var a = iso.CellCenter(c.X, c.Y);
                var b = iso.CellCenter(c.X + along.X * steps, c.Y + along.Y * steps);
                var len = MathF.Min(Vector2.Distance(a, b), RatRun);
                if (len < 60f) continue;
                from = a;
                dir = Vector2.Normalize(b - a);
                run = len;
                return true;
            }
        }
        return false;
    }

    /// <summary>또렷한 흰 타원(16×16, 가장자리 1px 부드럽게, 미리 곱한 알파).</summary>
    private static Texture2D OvalTexture(GraphicsDevice device)
    {
        const int n = 16;
        var px = new Color[n * n];
        for (var y = 0; y < n; y++)
            for (var x = 0; x < n; x++)
            {
                var d = new Vector2(x + 0.5f - n * 0.5f, y + 0.5f - n * 0.5f).Length();
                var a = Math.Clamp(n * 0.5f - d, 0f, 1f);
                px[y * n + x] = new Color(a, a, a, a);
            }
        var tex = new Texture2D(device, n, n, false, SurfaceFormat.Color);
        tex.SetData(px);
        return tex;
    }

    /// <summary>사슬 고리 하나(세로 타원 고리 8×12, 밝은 윗면·어두운 아랫면).</summary>
    private static Texture2D LinkTexture(GraphicsDevice device)
    {
        const int w = 8, h = 12;
        var px = new Color[w * h];
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                var u = (x + 0.5f) / w * 2f - 1f;
                var v = (y + 0.5f) / h * 2f - 1f;
                var r = MathF.Sqrt(u * u + v * v);
                var a = Math.Clamp(1f - MathF.Abs(r - 0.72f) / 0.28f, 0f, 1f);
                // 어두운 쇠 몸통 + 왼쪽 위 반짝임(처음 고른 회색은 같은 밝기의 돌벽에 묻혀 안 보였다 — 밝은 벽 위 어두운 윤곽 + 빛 맺힘으로)
                var glint = Math.Clamp((-u - v) * 0.9f - 0.2f, 0f, 1f);
                var c = (0.14f + 0.75f * glint * glint) * a;
                px[y * w + x] = new Color(Math.Min(1f, c), Math.Min(1f, c), Math.Min(1f, c), a);
            }
        var tex = new Texture2D(device, w, h, false, SurfaceFormat.Color);
        tex.SetData(px);
        return tex;
    }

    public void Dispose()
    {
        _link.Dispose();
        _oval.Dispose();
    }
}
