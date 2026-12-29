using System.Runtime.InteropServices;
using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Contracts;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Rectangle = Microsoft.Xna.Framework.Rectangle;
using XnaVector4 = Microsoft.Xna.Framework.Vector4;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 땅에서 솟는 아르켄의 촉수(room/sprout.py 가 낸 파일). 노크한 자리를 둘러싸고 안으로 내려치는 것과, 봉인의 금을 따라 곧게 솟는 것이 있다.
/// 언제 어디서 솟는지는 규칙(<see cref="ArkenBody.Arm"/>, <see cref="ArkenBody.Vein"/>)과 같은 셈을 쓴다. 왕이 다음 동작으로 넘어가거나 쓰러져도 나와 있던 것은 끝까지 움직인다.
/// </summary>
internal sealed class ArkenSprouts : IDisposable
{
    private const float Fps = 20f, JabSize = .46f, LoneSize = .72f, Loose = .3f;
    // 다 자란 촉수 하나가 들어가는 칸과 그 안의 발 자리, 칸을 모아 그리는 판(월드 px)
    private const int CellWide = 172, CellHigh = 172, FootX = 86, FootY = 128, SheetWide = CellWide * 8, SheetHigh = CellHigh * 2;

    private sealed record Clip(int Count, float From, float[] Bones, float[] Boxes);

    /// <summary>촉수 하나. <c>Tick</c> 은 땅을 치거나 솟는 때다.</summary>
    private sealed class Shoot
    {
        public Vector2 At, Hit;
        public float Yaw, Size;
        public int Tick, Shape;
        public uint Seed;
        public bool Jab, Lone, Out, Struck;
    }

    /// <summary>찍은 자리에서 겨눈 자리까지 달리는 균열. 끝까지 <see cref="Run"/> 초에 간다.</summary>
    private readonly record struct Fault(Vector2 From, Vector2 To, int Tick, float Run, float Size, uint Seed);

    /// <summary>왕이 끌려 들어가거나 솟는 구멍.</summary>
    private readonly record struct Pit(Vector2 At, int Tick, uint Seed);

    private readonly record struct Seam(Vector2 At, Vector2 Dir, int Tick, uint Seed);

    private readonly Effect _fx;
    private readonly ArkenSlime _slime;
    private readonly EffectParameter _bones, _frame, _unit, _look;
    // 선 몸, 엎어진 몸, 작게 그릴 성긴 몸. 수는 첫 뼈의 자리다
    private readonly List<(ArkenRig.Batch Body, int First)> _batches = [];
    private readonly Clip[] _clips;      // 가까이 치는 것 셋, 멀리 치는 것 셋, 곧게 솟는 것 셋
    private readonly int _count;
    private readonly XnaVector4[] _rows = new XnaVector4[240];
    private readonly List<Shoot> _shoots = [];
    private readonly List<Seam> _seams = [];
    private readonly List<Fault> _faults = [];
    private readonly List<Pit> _pits = [];
    private readonly List<GateKnightArt.Piece> _pieces = [];
    private RenderTarget2D? _color;
    private int _scale, _start = -1, _sub, _marked = -1;
    private uint _drawn;
    private bool _dived;

    public IReadOnlyList<GateKnightArt.Piece> Pieces => _pieces;
    public string Told => $"솟는 촉수 {_clips.Length}";

    public ArkenSprouts(GraphicsDevice device, Effect fx, string path, ArkenSlime slime)
    {
        (_fx, _slime) = (fx, slime);
        (_bones, _frame, _unit, _look) = (fx.Parameters["Bones"], fx.Parameters["Frame"], fx.Parameters["Unit"], fx.Parameters["Look"]);
        using var file = ArkenRig.Open(path);
        using var film = ArkenRig.Film(path);
        if (!Bytes(4).AsSpan().SequenceEqual("ARS2"u8)) throw new InvalidDataException("솟는 촉수 파일이 아니다");
        for (int b = 0, many = Int(); b < many; b++)
        {
            int points = Int(), corners = Int(), bones = Int(), first = Int();
            var vb = new VertexBuffer(device, ArkenRig.Layout, points, BufferUsage.WriteOnly);
            vb.SetData(ArkenRig.Soak(Bytes(points * 56), film));
            var ib = new IndexBuffer(device, IndexElementSize.ThirtyTwoBits, corners, BufferUsage.WriteOnly);
            ib.SetData(Bytes(corners * 4));
            _batches.Add((new(vb, ib, corners / 3, bones), first));
        }
        _count = Int();
        _clips = new Clip[Int()];
        for (var c = 0; c < _clips.Length; c++)
        {
            Bytes(Int());
            int n = Int();
            _clips[c] = new(n, Floats(1)[0], Floats(n * _count * 14), Floats(n * 64));
        }

        byte[] Bytes(int many) { var b = new byte[many]; file.ReadExactly(b); return b; }
        int Int() => BitConverter.ToInt32(Bytes(4));
        float[] Floats(int many) { var f = new float[many]; file.ReadExactly(MemoryMarshal.AsBytes(f.AsSpan())); return f; }
    }

    /// <summary>왕이 두드리거나 찍은 자리를 보고 솟을 것을 적어 둔다.</summary>
    public void Follow(World world, Enemy king, int start)
    {
        // 왕의 동작과 따로 상대를 쫓아 솟는 것
        int newest = _marked;
        foreach (var mark in world.Telegraphs.Items)
        {
            if (mark.Removed || !mark.Sprout || mark.SpawnTick <= _marked) continue;
            newest = Math.Max(newest, mark.SpawnTick);
            uint seed = StableHash.Of((uint)mark.SpawnTick, 901u + (uint)mark.Id.Slot);
            _shoots.Add(new() { At = mark.Pos, Hit = mark.Pos, Yaw = MathF.Tau * StableHash.ToUnit(seed), Size = LoneSize * (.9f + .2f * StableHash.ToUnit(StableHash.Of(seed, 3u))), Tick = world.Tick + (int)MathF.Round(mark.TimeLeft / World.Dt), Shape = 6 + (int)(seed % 3u), Seed = seed, Jab = true, Lone = true });
        }
        _marked = newest;
        var move = king.Action.Active ? (ArkenMove)king.Action.Stage : ArkenMove.None;
        if (move is not (ArkenMove.Knock or ArkenMove.Knock2 or ArkenMove.Seal2 or ArkenMove.Sink)) start = -1;
        // 땅속에서는 동작의 시간이 멎어 시작한 때가 자꾸 밀린다. 들어가는 동작은 바뀐 순간에만 새로 센다
        bool dives = move == ArkenMove.Sink;
        if (dives ? !_dived : start < 0 || Math.Abs(start - _start) > 2) (_start, _sub) = (start, 0);
        _dived = dives;
        if (dives)
        {
            // 발목을 감아 끌고 들어갔다가, 금이 달려간 자리에서 함께 솟는다
            if (_sub == 0)
            {
                _sub = 1;
                Gate(world.Tick, king.Pos, .12f);
            }
            if (_sub == 1 && king.Action.Sub > 0)
            {
                _sub = 2;
                Split(king.Action.From, king.Action.Point, world.Tick, king.WakeTick, .8f, StableHash.Of((uint)world.Tick, 55u));
                Gate(king.WakeTick, king.Action.Point, -.06f);
            }
            return;
        }
        if (move is ArkenMove.Knock or ArkenMove.Knock2 && king.Action.Sub > _sub)
        {
            // 두드린 자리에서 상대 발밑까지 금이 달려간다
            int k = king.Action.Sub - 1;
            Split(king.Pos + GateKnightBody.Floor(ArkenBody.KnockSpot, king.Action.Dir), king.Action.Point, start + (int)MathF.Round(ArkenBody.Knocks[k] / World.Dt),
                start + (int)MathF.Round((ArkenBody.Knocks[k] + ArkenBody.Fuse) / World.Dt), k == ArkenBody.Knocks.Length - 1 ? .62f : .5f, StableHash.Of((uint)start, 60u + (uint)k));
        }
        if (move == ArkenMove.Knock) _sub = king.Action.Sub > 0 ? king.Action.Sub : _sub;
        else if (move == ArkenMove.Knock2 && king.Action.Sub > _sub)
        {
            _sub = king.Action.Sub;
            int k = _sub - 1, tick = start + (int)MathF.Round((ArkenBody.Knocks[k] + ArkenBody.Fuse) / World.Dt);
            for (var arm = 0; arm < ArkenBody.Arms(k); arm++)
            {
                var root = ArkenBody.Arm(k, arm, king.Pos - king.Action.Point);
                _shoots.Add(new() { At = king.Action.Point + root, Hit = king.Action.Point, Yaw = GateKnightBody.Yaw(-root), Size = 1f, Tick = tick, Shape = (ArkenBody.Arms(k) == 5 ? 3 : 0) + arm % 3, Seed = StableHash.Of((uint)tick, (uint)arm) });
            }
        }
        else if (move == ArkenMove.Seal2 && _sub == 0 && king.Action.T >= ArkenBody.SealAt)
        {
            _sub = 1;
            int tick = start + (int)MathF.Round(ArkenBody.VeinAt / World.Dt);
            var seam = new Seam(king.Action.Point, king.Action.Dir, tick, StableHash.Of((uint)tick, 77u));
            _seams.Add(seam);
            for (var v = 0; v < ArkenBody.Veins; v++)
                for (var j = 1; j <= 5; j++)
                {
                    float far = (j - .1f) / 5f;
                    var at = Spot(seam, v, far);
                    uint seed = StableHash.Of(seam.Seed, (uint)(v * 8 + j));
                    _shoots.Add(new() { At = at, Hit = at, Yaw = MathF.Tau * StableHash.ToUnit(seed), Size = JabSize * (.82f + .36f * StableHash.ToUnit(StableHash.Of(seed, 3u))), Tick = tick + (int)(ArkenBody.VeinRun * far / World.Dt), Shape = 6 + (v + j) % 3, Seed = seed, Jab = true });
                }
        }
    }

    private void Split(Vector2 from, Vector2 to, int tick, int end, float size, uint seed)
    {
        float far = new Vector2(to.X - from.X, (to.Y - from.Y) * FacingMath.IsoYScale).Length();
        _faults.Add(new(from, to, tick, MathF.Max(.06f, MathF.Min((end - tick) * World.Dt * .8f, .10f + far / 1500f)), size, seed));
    }

    /// <summary>새로 생긴 균열과, 솟을 자리마다 밀려 깨지는 땅을 바닥을 그리는 쪽에 맡긴다.</summary>
    public void Rend(BladeWaveArt? cracks, MeteorArt? stones, ArenaGrid? arena, float now)
    {
        foreach (var s in _pits)
            if (now - s.Tick * World.Dt is < 0f and var t) ArkenKingArt.Crack(cracks, s.At, 46f, Math.Clamp((t + .42f) / .42f, 0f, 1f), s.Seed);
        foreach (var s in _shoots)
        {
            float t = now - s.Tick * World.Dt;
            if (!s.Jab && t < -.3f) ArkenKingArt.Crack(cracks, s.At, 26f, Math.Clamp((t + ArkenBody.Fuse) / .5f, 0f, 1f), s.Seed, .5f);
            if (s.Lone && t < 0f) ArkenKingArt.Crack(cracks, s.At, 30f, Math.Clamp(t / ArkenBody.Fuse + 1f, 0f, 1f), s.Seed, .75f + .75f * Sealed(s.At, arena));
        }
        foreach (var s in _faults) cracks?.Rend(s.From, s.To, s.Tick, s.Run, s.Size, s.Seed, stones, arena);
        _faults.Clear();
    }

    // 문장 위에 있는 정도(0~1). 금빛 무늬와 뿌리가 갈라진 돌판과 비슷한 색이라 신호가 묻힌다
    private static float Sealed(Vector2 at, ArenaGrid? arena)
    {
        if (arena is null) return 0f;
        float mid = (arena.Iso.N - 1) * .5f;
        var off = at - arena.Iso.ToWorld(new(mid, mid));
        return 1f - Ease(RoyalRoots.Radius - 8f, RoyalRoots.Radius + 22f, new Vector2(off.X, off.Y * FacingMath.IsoYScale).Length());
    }

    /// <summary>곧 솟거나 막 솟은 자리들. 앞을 가린 문짝이 이것을 보고 비친다.</summary>
    public void Rising(List<Vector2> spots, float now)
    {
        foreach (var s in _pits) Add(s.At, s.Tick);
        foreach (var s in _shoots) Add(s.At, s.Tick);

        void Add(Vector2 at, int tick)
        {
            if (now - tick * World.Dt is > -.5f and < .5f) spots.Add(at);
        }
    }

    private void Gate(int tick, Vector2 at, float late)
    {
        uint seed = StableHash.Of((uint)tick, 71u);
        _pits.Add(new(at, tick, seed));
        for (uint i = 0; i < 6; i++)
        {
            uint key = StableHash.Of(seed, i);
            float a = (i + .5f * StableHash.ToUnit(key)) * MathF.Tau / 6f;
            var root = at + new Vector2(MathF.Cos(a), MathF.Sin(a) * .5f) * (30f + 7f * StableHash.ToUnit(StableHash.Of(key, 2u)));
            _shoots.Add(new() { At = root, Hit = root, Yaw = GateKnightBody.Yaw(at - root), Size = .62f + .22f * StableHash.ToUnit(StableHash.Of(key, 3u)), Tick = tick + (int)((late + .05f * (i % 3u)) / World.Dt), Shape = 6 + (int)(i % 3u), Seed = key, Jab = true });
        }
    }

    // 금은 규칙이 재는 곧은 줄을 따라가되 조금씩 꺾인다
    private static (float Turn, float Reach, uint Key) Path(in Seam seam, int vein)
    {
        var end = ArkenBody.Vein(vein, 1f, seam.Dir);
        end.Y *= FacingMath.IsoYScale;
        return (MathF.Atan2(end.Y, end.X), end.Length(), StableHash.Of(seam.Seed, (uint)vein));
    }
    private static Vector2 Spot(in Seam seam, int vein, float far)
    {
        var (turn, reach, key) = Path(seam, vein);
        return ArkenKingArt.Along(seam.At, turn, reach, key, far, Loose);
    }

    public void Prepare(GraphicsDevice device, World world, int scale, float interpolation)
    {
        _shoots.RemoveAll(s => Age(s.Tick) > 1.9f || Age(s.Tick) < -2f);
        _seams.RemoveAll(s => Age(s.Tick) > 1.4f || Age(s.Tick) < -2f);
        _pits.RemoveAll(s => Age(s.Tick) > 1.7f || Age(s.Tick) < -2f);
        // 1초를 스무 장으로 끊어 그리므로, 장이 바뀐 것이 없으면 그려 둔 것을 그대로 쓴다
        uint look = StableHash.Of((uint)_shoots.Count, (uint)scale);
        foreach (var s in _shoots) look = StableHash.Of(look, s.Seed, (uint)Math.Clamp((int)((Age(s.Tick) - _clips[s.Shape].From) * Fps + 1e-3f) + 1, 0, 99));
        if (look == _drawn && _color is not null) return;
        _drawn = look;
        _pieces.Clear();
        if (_shoots.Count == 0) return;
        if (_color is null || _scale != scale)
        {
            _color?.Dispose();
            _color = new RenderTarget2D(device, SheetWide * scale, SheetHigh * scale, false, SurfaceFormat.Color, DepthFormat.Depth24, 4, RenderTargetUsage.DiscardContents);
            _scale = scale;
        }
        int x = 0, y = 0, high = 0;
        var begun = false;
        foreach (var s in _shoots)
        {
            var clip = _clips[s.Shape];
            float t = Age(s.Tick);
            int frame = (int)((t - clip.From) * Fps + 1e-3f);
            if (t < clip.From || frame >= clip.Count) continue;
            if (!s.Out)
            {
                s.Out = true;
                ArkenKingArt.Dust(world, s.At, s.Jab ? .2f : .45f);
            }
            if (!s.Struck && t >= 0f)
            {
                s.Struck = true;
                if (!s.Jab) ArkenKingArt.Dust(world, Vector2.Lerp(s.At, s.Hit, .9f), .5f);
                // 내려친 촉수는 닿은 자리에서, 솟은 촉수는 구멍에서 점액을 뿌린다. 줄지어 솟는 작은 것은 셋에 하나만
                float now = (world.Tick - 1 + interpolation) * World.Dt;
                if (!s.Jab) _slime.Splash(Vector2.Lerp(s.At, s.Hit, .9f), default, 0f, now, .8f, s.Seed);
                else if (s.Lone || s.Seed % 3u == 0) _slime.Splash(s.At, default, 6f, now, s.Lone ? .6f : .42f, s.Seed);
            }
            int w = (int)(CellWide * s.Size) + 2, h = (int)(CellHigh * s.Size) + 2;
            if (x + w > SheetWide) (x, y, high) = (0, y + high, 0);
            if (y + h > SheetHigh) break;
            if (!begun)
            {
                begun = true;
                device.SetRenderTarget(_color);
                device.Clear(Color.Transparent);
                device.BlendState = BlendState.Opaque;
                device.DepthStencilState = DepthStencilState.Default;
                device.RasterizerState = RasterizerState.CullNone;
            }
            device.Viewport = new Viewport(x * scale, y * scale, w * scale, h * scale);
            Vector2 foot = new Vector2(FootX, FootY) * s.Size;
            Draw(device, clip, frame, s, foot, w, h);
            var box = Bound(clip, frame, s, foot, w, h);
            if (box.X1 > box.X0 && box.Y1 > box.Y0)
                _pieces.Add(new(_color, null!, new Rectangle((x + box.X0) * scale, (y + box.Y0) * scale, (box.X1 - box.X0) * scale, (box.Y1 - box.Y0) * scale),
                    new RectF(box.X0 - foot.X, box.Y0 - foot.Y, box.X1 - foot.X, box.Y1 - foot.Y), s.At, !s.Jab));
            (x, high) = (x + w, Math.Max(high, h));
        }
        if (!begun) return;
        device.SetVertexBuffer(null);
        device.SetRenderTarget(null);

        float Age(int tick) => (world.Tick - 1 + interpolation - tick) * World.Dt;
    }

    private static RectI Bound(Clip clip, int frame, Shoot s, Vector2 foot, int wide, int high)
    {
        float at = KnightGait.Wrap(s.Yaw) / (MathF.PI / 8f), unit = ArkenBody.Unit * s.Size;
        int d0 = (int)MathF.Floor(at) & 15, d1 = d0 + 1 & 15;
        var a = clip.Boxes.AsSpan((frame * 16 + d0) * 4, 4);
        var b = clip.Boxes.AsSpan((frame * 16 + d1) * 4, 4);
        return new RectI(Math.Max(0, (int)(foot.X + MathF.Min(a[0], b[0]) * unit - 5f)), Math.Max(0, (int)(foot.Y + MathF.Min(a[1], b[1]) * unit - 5f)),
            Math.Min(wide, (int)(foot.X + MathF.Max(a[2], b[2]) * unit + 5f)), Math.Min(high, (int)(foot.Y + MathF.Max(a[3], b[3]) * unit + 5f)));
    }

    private void Draw(GraphicsDevice device, Clip clip, int frame, Shoot shoot, Vector2 foot, int wide, int high)
    {
        var (s, c) = MathF.SinCos(shoot.Yaw);
        _frame.SetValue(new XnaVector4(foot.X, foot.Y, wide, high));
        _unit.SetValue(new XnaVector4(ArkenBody.Unit * shoot.Size, c, s, frame / Fps + shoot.Seed % 64u));
        _look.SetValue(new XnaVector4(shoot.Yaw / (MathF.PI / 4f), 0f, ArkenRig.Gloss, 0f));
        // 선 몸과 엎어진 몸 가운데 하나만 보인다
        int root = frame * _count * 14;
        for (var k = shoot.Jab ? 2 : 0; k < (shoot.Jab ? 3 : 2); k++)
        {
            var (batch, first) = _batches[k];
            int at = root + first * 14;
            if (clip.Bones[at + 13] <= .5f) continue;
            for (var b = 0; b < batch.Bones; b++, at += 14)
            {
                var p = clip.Bones.AsSpan(at, 14);
                _rows[b * 4] = new(p[0], p[1], p[2], p[3]);
                _rows[b * 4 + 1] = new(p[4], p[5], p[6], p[7]);
                _rows[b * 4 + 2] = new(p[8], p[9], p[10], p[11]);
                _rows[b * 4 + 3] = new(p[12], p[13], 0f, 0f);
            }
            _bones.SetValue(_rows);
            _fx.CurrentTechnique.Passes[0].Apply();
            device.SetVertexBuffer(batch.Points);
            device.Indices = batch.Corners;
            device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, batch.Faces);
        }
    }

    /// <summary>솟을 자리가 갈라지고, 밀려난 돌 사이로 구멍이 벌어진다. 내려칠 자리에는 촉수의 그늘이 짙어진다.</summary>
    public void Shade(SpriteBatch batch, Primitives prim, World world, float interpolation)
    {
        foreach (var seam in _seams)
        {
            float t = Age(seam.Tick), q = Math.Clamp(t / ArkenBody.Fuse + 1f, 0f, 1f), grow = 1f - MathF.Pow(1f - MathF.Min(1f, q * 1.7f), 2f), gone = 1f - Ease(.35f, 1.3f, t), heat = (.4f + .6f * q * q) * (1f - Ease(.1f, .8f, t));
            for (var pass = 0; pass < 3; pass++)
                for (var v = 0; v < ArkenBody.Veins; v++)
                {
                    var (turn, reach, key) = Path(seam, v);
                    ArkenKingArt.Vein(batch, prim, seam.At, turn, reach, 1.15f, key, pass, q, gone, heat, Loose, grow);
                }
        }
        foreach (var s in _pits)
        {
            // 솟을 자리는 금이 닿으면서부터 갈라진다
            float t = Age(s.Tick), open = Ease(-.12f, .12f, t) * (1f - Ease(.75f, 1.6f, t));
            if (t < 0f) Rattle(batch, prim, s.At, t, s.Seed);
            if (open > 0f) Hole(batch, prim, s.At, 104f * open, 58f, open, Ease(.35f, .9f, t), 20, s.Seed, 1.5f);
        }
        foreach (var s in _shoots)
        {
            float t = Age(s.Tick), gone = 1f - Ease(1f, 1.8f, t);
            if (s.Lone && t < .3f && Sealed(s.At, world.Arena) is > 0f and var gilt)
            {
                // 솟기 전까지 둘레의 금빛과 뿌리를 눌러 틈 속의 불이 도드라지게 한다
                float hush = gilt * Ease(-ArkenBody.Fuse, -ArkenBody.Fuse * .6f, t) * (1f - Ease(0f, .3f, t));
                BatchX.Centered(batch, prim.Light, s.At, new Vector2(132f, 66f), Color.Black * (.72f * hush));
            }
            if (s.Lone && t < 0f) ArkenKingArt.Grit(batch, prim, s.At, 0f, 30f, Math.Clamp(t / ArkenBody.Fuse + 1f, 0f, 1f), s.Seed, 7);
            float from = s.Jab ? -.12f : -.52f, open = Ease(from, from + (s.Jab ? .08f : .26f), t) * gone, shut = s.Jab ? Ease(.5f, .85f, t) : Ease(.42f, .75f, t);
            if (open <= 0f) continue;
            float wide = 46f * s.Size * open * (1f - .45f * shut);
            Hole(batch, prim, s.At, wide, 23f * s.Size, open, shut, s.Jab ? 6 : 13, s.Seed, MathF.Sqrt(s.Size));
            if (s.Jab) continue;
            // 치켜든 동안에는 떨어질 자리로 그늘이 모이고, 엎어진 뒤에는 몸 밑이 어둡다
            float dark = Ease(-.45f, -.05f, t) * (1f - Ease(.4f, .72f, t));
            for (var j = 1; j <= 6 && dark > 0f; j++)
                BatchX.Centered(batch, prim.Light, Vector2.Lerp(s.At, s.Hit, j / 6f), new Vector2(40f, 20f), Color.Black * (.34f * dark));
        }

        float Age(int tick) => (world.Tick - 1 + interpolation - tick) * World.Dt;
    }

    // 왕이 솟을 자리. 촉수가 솟을 자리도 붉게 갈라지므로, 여기서만 큰 돌이 밑에서 밀려 들썩이고 땅이 검게 꺼진다
    private static void Rattle(SpriteBatch batch, Primitives prim, Vector2 at, float t, uint seed)
    {
        float much = Ease(-.62f, -.08f, t);
        if (much <= 0f) return;
        BatchX.Centered(batch, prim.Light, at, new Vector2(120f, 60f) * (.5f + .5f * much), Color.Black * (.85f * much));
        for (uint i = 0; i < 17; i++)
        {
            uint key = StableHash.Of(seed, 90u + i);
            float k = StableHash.ToUnit(key), a = (i + .7f * k) * 2.4f, far = 8f + 11.5f * MathF.Sqrt(i) * (.9f + .2f * k), big = (6f + 6f * StableHash.ToUnit(StableHash.Of(key, 2u))) * MathF.Min(1f, much * 2f);
            // 밑에서 치받는 박자가 갈수록 빨라진다
            float hop = MathF.Abs(MathF.Sin((t + .62f) * (t + .62f) * 34f + k * 2.2f)) * (3f + 13f * much) * (.5f + .5f * k);
            var foot = at + new Vector2(MathF.Cos(a), MathF.Sin(a) * .5f) * far;
            BatchX.Centered(batch, prim.Light, foot + new Vector2(0f, 1.5f), new Vector2(big * 2.4f, big * 1.2f), Color.Black * (.7f * much));
            BatchX.Centered(batch, prim.Diamond, foot - new Vector2(0f, big * .28f + hop), new Vector2(big * 1.3f, big * .85f), Color.Lerp(new Color(66, 55, 48), new Color(132, 112, 94), StableHash.ToUnit(StableHash.Of(key, 3u))) * MathF.Min(1f, much * 2.5f));
        }
    }

    // 땅이 벌어진 구멍과, 밀려나 기운 돌 조각
    private static void Hole(SpriteBatch batch, Primitives prim, Vector2 at, float wide, float rim, float open, float shut, int bits, uint seed, float stone)
    {
        BatchX.Centered(batch, prim.Light, at, new Vector2(wide * 1.9f, wide * .95f), Color.Black * (.7f * open));
        BatchX.Centered(batch, prim.Light, at, new Vector2(wide * 1.15f, wide * .58f), Color.Black * open);
        BatchX.Centered(batch, prim.Light, at, new Vector2(wide * .95f, wide * .48f), new Color(130, 8, 16, 0) * (.55f * open * (1f - shut)));
        for (uint i = 0; i < bits; i++)
        {
            uint key = StableHash.Of(seed, 40u + i);
            float k = StableHash.ToUnit(key), a = (i + .6f * k) * MathF.Tau / bits, far = rim * (.95f + .5f * StableHash.ToUnit(StableHash.Of(key, 2u))) * open, big = (3.5f + 4.5f * k) * stone;
            var foot = at + new Vector2(MathF.Cos(a), MathF.Sin(a) * .5f) * far;
            BatchX.Centered(batch, prim.Light, foot + new Vector2(0f, 1.5f), new Vector2(big * 2.6f, big * 1.3f), Color.Black * (.6f * open));
            BatchX.Centered(batch, prim.Diamond, foot - new Vector2(0f, big * .28f), new Vector2(big * 1.25f, big * .8f), Color.Lerp(new Color(58, 48, 42), new Color(112, 94, 78), StableHash.ToUnit(StableHash.Of(key, 3u))) * open);
        }
    }

    private static float Ease(float a, float b, float x)
    {
        float q = Math.Clamp((x - a) / (b - a), 0f, 1f);
        return q * q * (3f - 2f * q);
    }

    /// <summary>왕이 없다. 나와 있던 것은 그대로 둔다.</summary>
    public void Clear()
    {
        (_start, _sub, _marked) = (-1, 0, -1);
    }

    public void Dispose()
    {
        foreach (var (b, _) in _batches) { b.Points.Dispose(); b.Corners.Dispose(); }
        _color?.Dispose();
    }
}
