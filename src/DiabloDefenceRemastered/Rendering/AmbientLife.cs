using DiabloDefenceRemastered.Core.Map;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Rectangle = Microsoft.Xna.Framework.Rectangle;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 방의 작은 생명감(2026-12-03 사용자 "매달린 사슬·거미줄 흔들림, 천장 물방울과 바닥 잔물결, 가끔 지나가는 쥐 — 적용해보자"). 표시 전용(판과 무관한 자체 난수, 시간은 스테이지 초).
/// <list type="bullet">
/// <item>물방울: 방마다 새는 자리 <see cref="Leaks"/> 곳(벽 가까운 바닥)을 정해, 자리마다 다른 간격으로 천장(<see cref="CeilingHeight"/>)에서 물방울이 떨어져 바닥에 잔물결 고리 둘이 퍼진다.</item>
/// <item>쥐: <see cref="RatEvery"/> 초쯤마다 화면 안 벽 밑(벽에 붙은 걸을 수 있는 칸)에서 벽을 따라 쪼르르 달리다 잠깐 멈췄다 다시 달려 사라진다. 그림은 둥근 점 몇 개(몸·머리·꼬리).</item>
/// <item>사슬·거미줄: 3D 방 뒤 벽(벽 횃불이 붙은 벽)에서 이웃 횃불 사이에 사슬이 매달려 진자처럼 흔들리고, 두 뒤 벽이 만나는 모서리 꼭대기에 거미줄이 걸려 살랑인다.</item>
/// </list>
/// 모두 빛 곱하기 앞(유닛·벽과 같은 층)에 그려 횃불·주문 빛이 닿는 곳에서만 보인다 — 어둠 속 쥐는 거의 안 보인다. 3D 방이면 방 깊이로 앞의 벽·기둥이 가린다.
/// </summary>
public sealed class AmbientLife : IDisposable
{
    public const int Leaks = 10;
    /// <summary>천장 높이(월드 px)·중력(px/s²)·물방울 간격(초 — 최소·폭)·잔물결 시간(초)·최대 반경(px).</summary>
    public const float CeilingHeight = 175f, Gravity = 900f, DripMin = 1.6f, DripSpread = 3.2f, RippleTime = 1.0f, RippleRadius = 18f;
    /// <summary>쥐가 나오는 간격(초 — 최소·폭)·달리는 빠르기(px/s)·달리는 거리(px).</summary>
    public const float RatEvery = 15f, RatEverySpread = 20f, RatSpeed = 150f, RatRun = 220f, RatPause = 0.45f;
    /// <summary>사슬 길이(px — 최소·폭)·고리 간격(px)·흔들림 각(라디안)·거미줄 크기(px).</summary>
    public const float ChainMin = 30f, ChainSpread = 26f, LinkStep = 4.2f, ChainSwing = 0.07f, WebSize = 46f;
    private const float Z1 = 39.1918f;   // 높이 1(하위 칸) = 화면 px

    private static readonly Rgb Water = new(196, 210, 226), RatFur = new(62, 52, 46), RatTail = new(110, 86, 80), Iron = new(235, 228, 220), Silk = new(205, 205, 200);

    private readonly Texture2D _link, _web;
    private readonly Random _rng = new(0xA11F3);
    private readonly List<(Vector2 Ground, float Period, float Phase)> _leaks = [];
    private readonly List<(Vector2 Hook, float Length, float Period, float Phase, float FootY)> _chains = [];
    private readonly List<(Vector2 Corner, float Phase, float FootY)> _webs = [];
    private object? _forMap;
    private float _nextRat = 6f;
    private (Vector2 From, Vector2 Dir, float Born, float Length)? _rat;

    public AmbientLife(GraphicsDevice device)
    {
        _link = LinkTexture(device);
        _web = WebTexture(device);
    }

    private float U() => (float)_rng.NextDouble();

    /// <summary>지금 방의 새는 자리·사슬·거미줄 수(로그).</summary>
    public string Summary => $"leaks={_leaks.Count} chains={_chains.Count} webs={_webs.Count}";

    /// <summary>방이 바뀌면 새는 자리·사슬·거미줄을 다시 정하고 참. <paramref name="torches"/> = 3D 방 벽 횃불(없으면 사슬·거미줄 없음).</summary>
    public bool Setup(object map, ArenaGrid grid, IReadOnlyList<XnaVector3>? torches)
    {
        if (ReferenceEquals(map, _forMap)) return false;
        _forMap = map;
        _leaks.Clear();
        _chains.Clear();
        _webs.Clear();
        _rat = null;
        var iso = grid.Iso;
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
            if (grid.IsWalkable(tx, ty) && grid.IsWalkable(tx + 1, ty) && grid.IsWalkable(tx, ty + 1) && NearWall(tx, ty))
                _leaks.Add((iso.CellCenter(tx, ty) + new Vector2((U() - 0.5f) * 24f, (U() - 0.5f) * 12f), DripMin + DripSpread * U(), U() * 10f));
        }
        if (torches is null || torches.Count < 2) return true;
        Vector2 Screen(float x, float y, float z) => new(32f * iso.N + 32f * (x - y), iso.H + 16f + 16f * (x + y) - Z1 * z);
        // 깊이 y: 벽에 붙은 것은 벽 면보다 조금 앞(WorldRenderer 횃불과 같은 식 — 높이 항 0.8165·z 와 앞당김 0.15). 바닥 y 만 쓰면 벽 뒤로 가려졌다
        float FootY(float x, float y, float z) => iso.H + 16f + 16f * (x + y + 0.8165f * z + 0.15f);
        // 같은 벽(가로·세로 좌표 하나가 같은) 이웃 횃불 사이 가운데에 사슬(가끔 둘)
        var sorted = torches.OrderBy(t => t.X).ThenBy(t => t.Y).ToList();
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
        // 두 뒤 벽이 만나는 모서리: 횃불이 붙은 벽 두 줄(가장 작은 X 줄·가장 작은 Y 줄)의 교점, 벽 꼭대기 조금 아래
        var minX = torches.Min(t => t.X);
        var minY = torches.Min(t => t.Y);
        if (torches.Count(t => MathF.Abs(t.X - minX) < 0.05f) >= 2 && torches.Count(t => MathF.Abs(t.Y - minY) < 0.05f) >= 2)
            _webs.Add((Screen(minX, minY, 3.6f), U() * 10f, FootY(minX, minY, 3.6f)));
        return true;
    }

    /// <summary>
    /// 그린다(빛 곱하기 앞 — 유닛·벽과 같은 층, 이미 시작한 batch). <paramref name="depth"/> = 3D 방이면 깊이 값(발 y / 4096 — 방 메시가 가림).
    /// <paramref name="view"/> = 보이는 월드 사각형, <paramref name="time"/> = 스테이지 초, <paramref name="grid"/> = 쥐 길 찾기.
    /// </summary>
    public void Draw(SpriteBatch batch, Texture2D dot, Texture2D ring, RectF view, float time, bool depth, ArenaGrid grid)
    {
        float Layer(float footY) => depth ? Math.Clamp(footY / 4096f, 1e-5f, 1f) : 0f;
        var dotSrc = new Rectangle(0, 0, dot.Width, dot.Height);
        var dotOrigin = new XnaVector2(dot.Width * 0.5f, dot.Height * 0.5f);
        bool Seen(Vector2 p, float margin) => p.X > view.X0 - margin && p.X < view.X1 + margin && p.Y > view.Y0 - margin && p.Y < view.Y1 + margin + CeilingHeight;
        void Blob(Vector2 at, float w, float h, float rot, Rgb c, float a, float footY) =>
            batch.Draw(dot, at.ToXna(), dotSrc, c.ToXna(a), rot, dotOrigin, new XnaVector2(w / dot.Width, h / dot.Height), SpriteEffects.None, Layer(footY));

        // ── 물방울·잔물결 ──
        var fall = MathF.Sqrt(2f * CeilingHeight / Gravity);
        foreach (var (g, period, phase) in _leaks)
        {
            if (!Seen(g, 40f)) continue;
            var t = (time + phase) % period;
            if (t < fall)
            {
                var drop = 0.5f * Gravity * t * t;
                var v = Gravity * t;
                var len = Math.Clamp(v * 0.016f, 3f, 10f);   // 처음 1.6×2~7 은 거의 안 보였다
                Blob(g - new Vector2(0f, CeilingHeight - drop + len * 0.5f), 2.2f, len, 0f, Water, 1f, g.Y);
            }
            else
            {
                var k = (t - fall) / RippleTime;
                if (k >= 1f) continue;
                for (var r = 0; r < 2; r++)
                {
                    var kr = k - r * 0.22f;
                    if (kr <= 0f) continue;
                    var rad = 2f + RippleRadius * (1f - (1f - kr) * (1f - kr)) * (r == 0 ? 1f : 0.7f);
                    batch.Draw(ring, g.ToXna(), null, Water.ToXna(0.85f * (1f - kr) * (1f - kr)), 0f, new XnaVector2(ring.Width * 0.5f, ring.Height * 0.5f),
                        new XnaVector2(rad * 2f / ring.Width, rad / ring.Height), SpriteEffects.None, Layer(g.Y));
                }
                if (k < 0.25f)   // 튀는 물 알갱이 셋
                    for (var s = 0; s < 3; s++)
                    {
                        var ang = phase * 7f + s * 2.1f;
                        var up = 9f * (k / 0.25f) * (1f - k / 0.25f) * 4f;
                        Blob(g + new Vector2(MathF.Cos(ang) * 5f * (k / 0.25f), MathF.Sin(ang) * 2.5f * (k / 0.25f) - up), 1.4f, 1.4f, 0f, Water, 0.8f * (1f - k / 0.25f), g.Y);
                    }
            }
        }

        // ── 사슬(진자) ──
        foreach (var (hook, length, period, phase, footY) in _chains)
        {
            if (!Seen(hook, 80f)) continue;
            var swing = ChainSwing * MathF.Sin((time + phase) * MathF.Tau / period) + 0.02f * MathF.Sin((time + phase) * 2.7f);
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

        // ── 거미줄(모서리) ──
        foreach (var (corner, phase, footY) in _webs)
        {
            if (!Seen(corner, 80f)) continue;
            var sway = 1f + 0.04f * MathF.Sin((time + phase) * 1.3f) + 0.02f * MathF.Sin((time + phase) * 3.1f);
            batch.Draw(_web, corner.ToXna(), null, Silk.ToXna(0.55f), 0f, new XnaVector2(_web.Width * 0.5f, 0f),
                new XnaVector2(WebSize * 1.6f / _web.Width, WebSize * sway / _web.Height), SpriteEffects.None, Layer(footY));
        }

        // ── 쥐 ──
        if (_rat is null && time >= _nextRat && TryRatPath(grid, view, out var from, out var dirR, out var run))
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
                var bob = stopped ? 0.3f * MathF.Sin(age * 30f) : 0.8f * MathF.Abs(MathF.Sin(age * 38f));
                var body = pos - new Vector2(0f, 2.5f + bob);
                var tailDir = -rat.Dir;
                for (var s = 1; s <= 4; s++)   // 꼬리: 몸 뒤로 휘며 흔들림
                {
                    var wig = MathF.Sin(age * 14f + s) * 1.2f * s / 4f;
                    var tp = body + tailDir * (4f + s * 2.4f) + new Vector2(-tailDir.Y, tailDir.X) * wig;
                    Blob(tp, 1.4f, 1.4f, 0f, RatTail, 0.9f * fade, pos.Y);
                }
                Blob(body + new Vector2(0f, 2.6f), 9f, 3f, rot, new Rgb(0, 0, 0), 0.35f * fade, pos.Y);   // 그림자
                Blob(body, 10f, 5.5f, rot, RatFur, fade, pos.Y);
                Blob(body + rat.Dir * 5f - new Vector2(0f, stopped ? 1.2f : 0.5f), 5f, 3.6f, rot, RatFur, fade, pos.Y);   // 머리(멈추면 들어 올림)
            }
        }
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

    /// <summary>모서리 거미줄(위 가운데가 모서리 — 아래로 부채꼴 살 7개 + 처진 가로줄, 끊긴 데 있음, 미리 곱한 알파).</summary>
    private static Texture2D WebTexture(GraphicsDevice device)
    {
        const int n = 96;
        var a = new float[n * n];
        var rng = new Random(0x5EB);
        void Plot(float x, float y, float v)
        {
            var (ix, iy) = ((int)x, (int)y);
            if ((uint)ix < n && (uint)iy < n) a[iy * n + ix] = MathF.Max(a[iy * n + ix], v);
        }
        var origin = new Vector2(n * 0.5f, 1f);
        const int spokes = 7;
        var ends = new Vector2[spokes];
        for (var s = 0; s < spokes; s++)
        {
            var ang = MathF.PI * (0.12f + 0.76f * s / (spokes - 1)) + (float)(rng.NextDouble() - 0.5) * 0.08f;
            var len = n * (0.75f + 0.25f * (float)rng.NextDouble());
            ends[s] = origin + new Vector2(MathF.Cos(ang), MathF.Sin(ang)) * len;
            for (var t = 0f; t < 1f; t += 0.004f) Plot(origin.X + (ends[s].X - origin.X) * t, origin.Y + (ends[s].Y - origin.Y) * t, 0.9f);
        }
        for (var ringI = 1; ringI <= 6; ringI++)
        {
            var f = ringI / 6.5f;
            for (var s = 0; s + 1 < spokes; s++)
            {
                if (rng.NextDouble() < 0.12) continue;   // 끊긴 가닥
                var p0 = origin + (ends[s] - origin) * f;
                var p1 = origin + (ends[s + 1] - origin) * f;
                var sag = (p1 - p0).Length() * 0.12f;
                for (var t = 0f; t < 1f; t += 0.01f)
                {
                    var p = Vector2.Lerp(p0, p1, t) + new Vector2(0f, sag * 4f * t * (1f - t));
                    Plot(p.X, p.Y, 0.65f);
                }
            }
        }
        var px = new Color[n * n];
        for (var i = 0; i < px.Length; i++) px[i] = new Color(a[i], a[i], a[i], a[i]);
        var tex = new Texture2D(device, n, n, false, SurfaceFormat.Color);
        tex.SetData(px);
        return tex;
    }

    public void Dispose()
    {
        _link.Dispose();
        _web.Dispose();
    }
}
