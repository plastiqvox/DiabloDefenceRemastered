using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Contracts;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using XnaVector4 = Microsoft.Xna.Framework.Vector4;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 싸우는 아르켄의 몸(2026-12-29). 모형 파일에서 장마다의 뼈를 읽어, 규칙(<see cref="ArkenKing"/>)이 고른 동작의 지금 장을 그린다.
/// 1초를 스무 장으로 끊어 그리고, 그 장이 떠 있는 동안에는 몸이 나아간 만큼 되돌려 디딘 발이 미끄러지지 않게 한다. 동작이 바뀌면 0.2초 동안 두 자세를 섞는다.
/// </summary>
internal sealed class ArkenKingArt : IDisposable
{
    private const float Unit = ArkenBody.Unit, Rise = Unit * .8660254f, Fps = 20f;
    private const int Blend = 4;      // 자세를 섞는 장 수
    // 걷는 동작 한 장이 나아가는 빠르기(땅 기준 px/초). 뼈 다리는 한 걸음이 길다
    private float Stroll => _rig.Clips.ContainsKey("walk3") ? 100f : 72f;

    private readonly Effect _fx;
    private readonly EffectParameter _bones, _frame, _unit, _look;
    private readonly ArkenRig[] _rigs;      // 가슴을 누르고 있는 몸, 열린 몸, 뼈 다리가 돋은 몸
    private readonly ArkenSprouts? _sprouts;
    private readonly ArkenCourtArt? _court;
    private readonly ArkenSlime _slime = new();
    private readonly XnaVector4[] _rows = new XnaVector4[240];
    private ArkenRig _rig;
    private RectI _box;

    private EntityId _who;
    private ArkenRig.Clip? _clip;
    private int _shown = -1, _mix = Blend, _lastTick = -1, _startTick, _hit, _step = -1;
    private float _yaw, _walked, _turning, _seenYaw;
    private Vector2 _was, _king, _hero;
    private bool _present;
    private Primitives? _prim;
    /// <summary>가슴에서 드리운 빛의 막.</summary>
    public ArkenShineArt Shine { get; }

    /// <param name="paths">1·2·3페이즈의 몸. 뒤의 것이 없으면 있는 것 가운데 마지막 몸으로 싸운다.</param>
    /// <param name="sprout">땅에서 솟는 촉수.</param>
    /// <param name="door">닫히는 문.</param>
    public ArkenKingArt(GraphicsDevice device, string[] paths, string? sprout, string? door)
    {
        _fx = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "ArkenBody.mgfxo")));
        (_bones, _frame, _unit, _look) = (_fx.Parameters["Bones"], _fx.Parameters["Frame"], _fx.Parameters["Unit"], _fx.Parameters["Look"]);
        _rigs = [.. paths.Select(p => new ArkenRig(device, p))];
        _rig = _rigs[0];
        if (sprout is not null) _sprouts = new ArkenSprouts(device, _fx, sprout, _slime);
        if (door is not null) _court = new ArkenCourtArt(device, _fx, door);
        Shine = new ArkenShineArt(device);
    }

    /// <summary>
    /// 모형은 저장소의 <c>OwnAssets/bosses/arken</c> 에 있다. 모형을 고쳐 가며 볼 때는 환경변수 ARKEN_RIG 에 1페이즈 몸 파일을 적으면 그 폴더의 것을 읽는다.
    /// 파일이 없거나 읽지 못하면 null 이고, 그때는 예전 2D 왕으로 그린다.
    /// </summary>
    public static ArkenKingArt? TryLoad(GraphicsDevice device, string assets, IAppLog log)
    {
        try
        {
            var folder = Environment.GetEnvironmentVariable("ARKEN_RIG") is { Length: > 0 } rig ? Path.GetDirectoryName(rig)! : Path.Combine(assets, "own", "bosses", "arken");
            string[] bodies = [.. new[] { "arken1.rig", "arken2.rig", "arken3.rig" }.Select(n => Path.Combine(folder, n)).TakeWhile(ArkenRig.Has)];
            if (bodies.Length == 0)
            {
                log.Info("ARKEN rig=off reason=\"파일 없음\"");
                return null;
            }
            string sprout = Path.Combine(folder, "sprout.rig"), door = Path.Combine(folder, "door.rig");
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var king = new ArkenKingArt(device, bodies, ArkenRig.Has(sprout) ? sprout : null, ArkenRig.Has(door) ? door : null);
            log.Info($"ARKEN rig {king.Told} {clock.ElapsedMilliseconds}ms");
            return king;
        }
        catch (Exception e)
        {
            log.Info($"ARKEN rig=off reason=\"{e.Message}\"");
            return null;
        }
    }

    public string Told => string.Join(" | ", _rigs.Select(r => r.Told)) + (_sprouts is null ? "" : " | " + _sprouts.Told);

    /// <summary>땅에서 솟아 서 있는 촉수들과, 그 뒤에 이어지는 문짝의 조각들.</summary>
    public IReadOnlyList<GateKnightArt.Piece> Pieces => _pieces;
    private readonly List<GateKnightArt.Piece> _pieces = [];
    /// <summary>주인공 앞을 가려도 주인공이 비쳐 보여야 하는 조각(문짝)인가.</summary>
    public bool Sheer(int piece) => piece >= (_sprouts?.Pieces.Count ?? 0);
    /// <summary>왕을 향해 달려오는 유령들.</summary>
    public IReadOnlyList<ArkenCourt.Escort> Escorts => _court?.Escorts ?? (IReadOnlyList<ArkenCourt.Escort>)[];
    public IReadOnlyList<(Vector2 At, float Much)> Gleams => _court?.Gleams ?? (IReadOnlyList<(Vector2, float)>)[];

    private static string ClipOf(ArkenMove move) => move switch
    {
        ArkenMove.Cuts => "cuts", ArkenMove.CutsLate => "cuts_late", ArkenMove.Parade => "parade", ArkenMove.Seal => "seal",
        ArkenMove.Knock => "knock", ArkenMove.Guard => "guard", ArkenMove.Wake => "wake",
        ArkenMove.Lash => "lash", ArkenMove.Cuts2 => "cuts2", ArkenMove.Cuts2Late => "cuts2_late", ArkenMove.Parade2 => "parade2", ArkenMove.Seal2 => "seal2", ArkenMove.Knock2 => "knock2", ArkenMove.Sink => "calm2",
        ArkenMove.Quake => "quake", ArkenMove.Doors => "doors", ArkenMove.Doors2 => "doors2", ArkenMove.Tail2 => "tail2", ArkenMove.Hook => "hook", ArkenMove.Twin => "twin", ArkenMove.Shine => "shine", ArkenMove.Maw => "maw", ArkenMove.Gyre => "gyre", ArkenMove.Tail3 => "tail3",
        ArkenMove.Opened => "opened", ArkenMove.Smash => "smash", ArkenMove.Stab => "stab", ArkenMove.Pounce => "pounce", ArkenMove.Grasp => "grasp", ArkenMove.Hold => "bind", _ => "calm1",
    };

    private Vector2 Floor(float x, float y)
    {
        var (s, c) = MathF.SinCos(_yaw);
        return new((x * c - y * s) * Unit, -(x * s + y * c) * .5f * Unit);
    }

    /// <summary>살아 있는 왕이나 쓰러진 왕을 찾아 이번 장의 몸과 솟은 것들을 그려 둔다.</summary>
    public void Prepare(GraphicsDevice device, World world, FxSystem fx, int scale, float interpolation)
    {
        Stand(device, world, fx, scale, interpolation);
        Grow(device, world, scale, interpolation);
    }

    private void Stand(GraphicsDevice device, World world, FxSystem fx, int scale, float interpolation)
    {
        Enemy? king = null;
        foreach (var e in world.Enemies.Items)
            if (e.IsAlive && e.Def.Id == "skeleton_king") king = e;
        if (king is not null)
        {
            Prepare(device, world, king, scale, interpolation);
            return;
        }
        for (var i = 0; i < fx.CorpseCount; i++)
        {
            ref readonly var dead = ref fx.CorpseAt(i);
            if (dead.Enemy.Id == "skeleton_king" && !dead.Vanish && Fall(device, world, dead.Pos, dead.Facing, (world.Tick - dead.Tick + interpolation) * World.Dt, scale)) return;
        }
        Absent();
    }

    private void Prepare(GraphicsDevice device, World world, Enemy king, int scale, float interpolation)
    {
        _present = true;
        _hero = world.Hero.Pos;
        if (_who != king.Id)
        {
            (_who, _clip, _shown, _mix, _was, _walked, _lastTick) = (king.Id, null, -1, Blend, king.Pos, 0f, world.Tick);
            _yaw = _seenYaw = GateKnightBody.Yaw(king.Facing);
        }
        float now = _now = (world.Tick - 1 + interpolation) * World.Dt;
        var draw = Vector2.Lerp(king.PrevPos, king.Pos, interpolation);
        float yaw = GateKnightBody.Yaw(king.Facing);
        if (world.Tick != _lastTick)
        {
            // 걸은 길(땅 기준 px)과 돌아서는 빠르기
            int ticks = Math.Clamp(world.Tick - _lastTick, 1, 10);
            var went = king.Pos - _was;
            float far = new Vector2(went.X, went.Y * 2f).Length();
            if (!king.Action.Active && far < 40f) _walked += far;
            float spin = MathF.Abs(KnightGait.Wrap(yaw - _seenYaw)) / (ticks * World.Dt);
            _turning += (spin - _turning) * MathF.Min(1f, ticks * .12f);
            float pace = far / (ticks * World.Dt);
            _speed += (pace - _speed) * MathF.Min(1f, ticks * .2f);
            (_was, _seenYaw, _lastTick) = (king.Pos, yaw, world.Tick);
        }

        var move = king.Action.Active ? (ArkenMove)king.Action.Stage : ArkenMove.None;
        // 가슴이 열리는 순간과 갈비뼈가 터지는 순간 몸을 바꾼다. 두 몸이 같은 자세라 섞지 않는다
        var (form, limp) = ArkenKing.Look(king);
        if (move == ArkenMove.Wake && king.Action.T >= ArkenBody.OpenAt || move == ArkenMove.Opened && king.Action.T >= ArkenBody.GoreAt) form++;
        var rig = _rigs[form = Math.Min(form, _rigs.Length - 1)];
        bool opened = rig != _rig;
        if (opened) (_rig, _shown, _clip) = (rig, -1, null);
        string stance = form == 2 ? "3" : form == 1 && !limp ? "2" : "1", want = move != ArkenMove.None ? ClipOf(move) + (move == ArkenMove.Stab && king.Action.Sub != 0 ? "_low" : "") : (_speed > 14f ? "walk" : _turning > .5f ? "step" : "calm") + stance;
        var clip = rig.Clips.TryGetValue(want, out var made) ? made : rig.Clips[form == 2 ? "calm3" : "calm1"];
        bool walks = move == ArkenMove.None && _speed > 14f;
        int start = move != ArkenMove.None ? world.Tick - (int)MathF.Round(king.Action.T / World.Dt) : _startTick;
        bool fresh = _clip != clip || move != ArkenMove.None && Math.Abs(start - _startTick) > 2;
        float t;
        int frame;
        _depth = move == ArkenMove.Sink ? ArkenBody.Depth(king.Action.T - (king.Action.Sub == 1 ? 0f : (1f - interpolation) * World.Dt)) : 0f;
        if (move != ArkenMove.None && !clip.Loop)
        {
            t = Math.Clamp(king.Action.T - (1f - interpolation) * World.Dt, 0f, clip.Length);
            frame = Math.Min(clip.Count - 1, (int)(t * Fps + 1e-3f));
        }
        else if (walks)
        {
            t = _walked / Stroll;
            frame = (int)(t * Fps) % clip.Count;
        }
        else
        {
            t = now;
            frame = (int)(now * Fps) % clip.Count;
        }
        if (fresh)
        {
            // 하던 자세에서 새 동작으로 이어 간다
            if (_shown >= 0) rig.Pose.CopyTo(rig.Old, 0);
            (_mix, _hit, _step, _oozed) = (_shown >= 0 ? 0 : Blend, 0, -1, 0f);
            // 가운데서 이어받은 동작은 이미 지나간 발소리를 내지 않는다
            while (_hit < clip.Hits.Length / 4 && t > clip.Hits[_hit * 4] + .1f) _hit++;
            (_clip, _shown, _startTick) = (clip, -1, start);
        }
        if (move != ArkenMove.None && !clip.Loop)
        {
            Strike(world, king, clip, t);
            Ooze(king, move, t, now, start);
            if (move == ArkenMove.Opened)
            {
                // 가슴이 터질 때와 여섯째 다리가 땅에 박힐 때
                _torn = now - (t - ArkenBody.GoreAt);
                if (t >= ArkenBody.GoreAt) _shock = now - (t - (t >= 2.86f ? 2.86f : ArkenBody.GoreAt));
            }
            if (ArkenBody.AfterAt(move) is > 0f and var after)
            {
                Heave(world, king, t - after);
                float shake = ArkenBody.ShakeAt(move);
                if (t >= shake && t < after) (_ring, _ringSeen, _shock) = ((king.Action.Point, now - (t - shake), after - shake, StableHash.Of((uint)start, 30u), false), now, now - (t - shake));
            }
            if (move == ArkenMove.Knock && king.Action.Sub is > 0 and var knocks && king.Kit.Part(king.PhaseIdx, king.Action.PartIndex) is ArkenKing part)
                _knock = (king.Action.Point, knocks == ArkenBody.Knocks.Length ? part.Params.LastBurst : part.Params.Burst, Math.Clamp((t - ArkenBody.Knocks[knocks - 1]) / ArkenBody.Fuse, 0f, 1f), StableHash.Of((uint)start, (uint)(knocks - 1)));
        }
        else if (walks) Tread(world, king, clip, t);

        _sprouts?.Follow(world, king, start);
        _court?.Follow(king);

        // 장이 떠 있는 동안 몸이 나아간 만큼 되돌려 놓는다
        var slip = Vector2.Zero;
        float stretch = ArkenBody.Stretch(king.Action);
        if (move != ArkenMove.None && !clip.Loop) slip = GateKnightBody.Floor(ArkenBody.Way(move, t, stretch) - ArkenBody.Way(move, frame / Fps, stretch), king.Action.Dir);
        else if (walks)
        {
            float over = (t * Fps - MathF.Floor(t * Fps)) * Stroll / Fps;
            slip = GateKnightBody.Floor(new(0f, -over / Unit), king.Facing);
        }
        _king = draw - slip;
        Slip = -slip;
        if (move == ArkenMove.Shine) Shine.Aim(world, king, _king, t);
        else Shine.Rest();

        Redraw(device, clip, frame, scale, yaw);
    }

    /// <summary>쓰러진 몸. 뼈 다리가 하나씩 꺾여 주저앉고, 왼손이 가슴을 덮은 채 남는다. 그 동작이 없는 몸이면 거짓이다.</summary>
    private bool Fall(GraphicsDevice device, World world, Vector2 at, Vector2 facing, float age, int scale)
    {
        if (_rigs[^1] is var last && !last.Clips.TryGetValue("dying", out var clip) || _clip is null) return false;
        float t = MathF.Min(age, clip!.Length);
        if (_clip != clip)
        {
            bool same = last == _rig && _shown >= 0;
            if (same) last.Pose.CopyTo(last.Old, 0);
            (_rig, _mix, _hit, _clip, _shown, _depth, Slip) = (last, same ? 0 : Blend, 0, clip, -1, 0f, Vector2.Zero);
        }
        (_present, _king, _hero) = (true, at, world.Hero.Pos);
        Shine.Rest();
        for (; _hit < clip.Hits.Length / 4 && t >= clip.Hits[_hit * 4]; _hit++)
        {
            float big = clip.Hits[_hit * 4 + 3];
            Dust(world, at + GateKnightBody.Floor(new(clip.Hits[_hit * 4 + 1], clip.Hits[_hit * 4 + 2]), facing), MathF.Min(1f, MathF.Abs(big)));
            world.Presentation.Shake(new ShakeEvent(world.Tick, big >= 1f ? 4.5f : 1.4f, big >= 1f ? .3f : .1f));
        }
        Redraw(device, clip, Math.Min(clip.Count - 1, (int)(t * Fps + 1e-3f)), scale, GateKnightBody.Yaw(facing));
        return true;
    }

    private void Redraw(GraphicsDevice device, ArkenRig.Clip clip, int frame, int scale, float yaw)
    {
        var rig = _rig;
        bool redraw = frame != _shown || _depth != _sunk && (int)(_depth * 2f) != (int)(_sunk * 2f) || rig.Scale != scale || rig.Color is null;
        if (!redraw) return;
        if (_mix < Blend) _mix++;
        _shown = frame;
        _yaw = yaw;
        Pose(clip, frame);
        _sunk = _depth;
        if (_sunk > 0f)
            for (var b = 11; b < rig.Pose.Length; b += 14) rig.Pose[b] -= _sunk;      // 땅 밑으로 내려간 부분은 셰이더가 잘라 낸다
        rig.Size(device, scale);
        Bound(clip, frame);
        Draw(device, clip.Gleam[frame]);
    }

    private float _speed, _depth, _sunk, _tread;

    /// <summary>발밑에서 그림을 옮길 만큼(px).</summary>
    public Vector2 Slip { get; private set; }

    private void Pose(ArkenRig.Clip clip, int frame)
    {
        var to = clip.Bones.AsSpan(frame * _rig.Bones * 14, _rig.Bones * 14);
        if (_mix >= Blend)
        {
            to.CopyTo(_rig.Pose);
            return;
        }
        float q = _mix / (float)Blend;
        q = q * q * (3f - 2f * q);
        for (var b = 0; b < _rig.Pose.Length; b += 14)
        {
            // 한쪽에만 있는 부품은 섞지 않는다
            bool was = _rig.Old[b + 13] > .5f, now = to[b + 13] > .5f;
            float k = !was || !now ? (now ? 1f : 0f) : q;
            for (var j = 0; j < 12; j++) _rig.Pose[b + j] = _rig.Old[b + j] + (to[b + j] - _rig.Old[b + j]) * k;
            // 각은 짧은 쪽으로 돈다(여덟 칸이 한 바퀴)
            _rig.Pose[b + 12] = _rig.Old[b + 12] + MathF.IEEERemainder(to[b + 12] - _rig.Old[b + 12], 8f) * k;
            _rig.Pose[b + 13] = now ? 1f : 0f;
        }
    }

    private void Bound(ArkenRig.Clip clip, int frame)
    {
        // 22.5도마다 잰 자리 가운데 이웃 둘을 덮고, 섞는 동안과 천이 흔들릴 만큼 넉넉히 잡는다
        float at = KnightGait.Wrap(_yaw) / (MathF.PI / 8f);
        int d0 = (int)MathF.Floor(at) & 15, d1 = d0 + 1 & 15;
        var a = clip.Boxes.AsSpan((frame * 16 + d0) * 4, 4);
        var b = clip.Boxes.AsSpan((frame * 16 + d1) * 4, 4);
        float room = _mix < Blend ? 60f : 8f;
        _box = new RectI(Math.Max(0, (int)(_rig.FootX + MathF.Min(a[0], b[0]) * Unit - room)), Math.Max(0, (int)(_rig.FootY + MathF.Min(a[1], b[1]) * Unit - room)),
            Math.Min(_rig.Wide, (int)(_rig.FootX + MathF.Max(a[2], b[2]) * Unit + room)), Math.Min(_rig.High, (int)(_rig.FootY + MathF.Max(a[3], b[3]) * Unit + room)));
    }

    private void Draw(GraphicsDevice device, float gleam)
    {
        var (s, c) = MathF.SinCos(_yaw);
        _frame.SetValue(new XnaVector4(_rig.FootX, _rig.FootY, _rig.Wide, _rig.High));
        _unit.SetValue(new XnaVector4(Unit, c, s, _lastTick * World.Dt % 600f));
        _look.SetValue(new XnaVector4(_yaw / (MathF.PI / 4f), gleam, ArkenRig.Gloss, 0f));
        device.BlendState = BlendState.Opaque;
        device.DepthStencilState = DepthStencilState.Default;
        device.RasterizerState = RasterizerState.CullNone;
        device.SetRenderTarget(_rig.Color);
        device.Clear(Color.Transparent);
        var at = 0;
        foreach (var batch in _rig.Batches)
        {
            for (var b = 0; b < batch.Bones; b++, at += 14)
            {
                var p = _rig.Pose.AsSpan(at, 14);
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
        device.SetVertexBuffer(null);
        device.SetRenderTarget(null);
    }

    // ── 땅에 이는 것 ───────────────────────────────────────────

    // 표에 적힌 자리는 동작을 시작한 곳에서 쟀다. 지팡이와 발이 닿을 때 흙이 튄다. 크게 찍는 자리의 충격은 규칙이 낸다.
    private void Strike(World world, Enemy king, ArkenRig.Clip clip, float t)
    {
        for (; _hit < clip.Hits.Length / 4 && t >= clip.Hits[_hit * 4]; _hit++)
        {
            float big = clip.Hits[_hit * 4 + 3];
            var move = (ArkenMove)king.Action.Stage;
            // 덮칠 때 늘어난 거리는 몸이 이미 갔으므로, 몸에서 잰 자리는 악보의 거리로 셈한다
            var way = ArkenBody.Way(move, t);
            var spot = king.Pos + GateKnightBody.Floor(new Vector2(clip.Hits[_hit * 4 + 1], clip.Hits[_hit * 4 + 2]) - way, king.Action.Dir);
            if (big <= 0f)
            {
                // 크기가 음수면 몸이 내려앉은 것이다. 흔들림이 잦아들고 흙먼지가 둥글게 밀려 나간다. 흙은 뒤따르는 발끝마다 튄다
                world.Presentation.Shake(new ShakeEvent(world.Tick, big <= -1f ? 3f : 1.6f, big <= -1f ? .19f : .1f));
                if (big > -1f) continue;
                world.Presentation.Shake(new ShakeEvent(world.Tick, 1.4f, .36f));
                if (world.Defs.Effects.TryGet("fx_morden_slam", out var dust))
                    world.Presentation.Effect(new FxEvent(world.Tick, dust with { Id = GraveArt.Wave, Light = null, Shake = null, Alpha = 1f }, spot, 1f, Rgb.White, move == ArkenMove.Pounce ? 104f : 58f));
                continue;
            }
            if (big >= .5f && world.Defs.Effects.TryGet("fx_morden_slam", out var chop))
            {
                world.Presentation.Shake(new ShakeEvent(world.Tick, 1.8f, .30f));
                // 여진이 뒤따르면 안쪽은 그 전에 이미 안전하다. 먼지가 먼저 걷혀야 그리로 들어간다
                bool quakes = ArkenBody.ShakeAt(move) is > 0f and var shock && t >= shock;
                // 갈라진 몸의 첫 타격은 양옆이다. 먼지가 가운데로 번지면 곧 그리로 떨어질 촉수의 그늘이 묻힌다
                bool parts = move == ArkenMove.Twin && t < ArkenBody.Blows(move)[2].On - .2f;
                world.Presentation.Effect(new FxEvent(world.Tick, chop with { Id = quakes || parts ? GraveArt.Brief : GraveArt.Wave, Light = null, Shake = null, Alpha = quakes ? .5f : 1f }, quakes ? king.Action.Point : spot, 1f, Rgb.White, quakes ? 104f : parts ? 30f : ArkenBody.Seals(move) ? 74f : 52f));
            }
            Dust(world, spot, big);
        }
    }

    // 여진이 바깥 둘레의 땅을 들어 올린다. 깨진 판과 돌은 바닥을 그리는 쪽(Rend)에 넘긴다
    private void Heave(World world, Enemy king, float since)
    {
        if (_heaved == _startTick || since is < 0f or > .2f) return;
        _heaved = _startTick;
        for (var k = 0; k < ArkenBody.Heaves; k++)
        {
            var at = king.Action.Point + ArkenBody.Heave(k);
            if (!Open(world, at)) continue;
            _heaves.Add(at);
            _shapes.Add(GraveArt.Shape(world.Tick, k));
            // 열두 자리가 한꺼번에 터지되 솟는 모양은 셋으로 갈린다. 같은 먼지를 열두 번 찍으면 도넛을 늘어놓은 것처럼 보인다
            if (world.Defs.Effects.TryGet("fx_morden_slam", out var earth))
                world.Presentation.Effect(new FxEvent(world.Tick, earth with { Id = GraveArt.Upheaval, Light = null, Shake = null, Alpha = .8f }, at, 1f, Rgb.White, 34f, Vector2.Normalize(ArkenBody.Heave(k)), Level: k));
        }
        _heaveTick = world.Tick;
    }

    private static bool Open(World world, Vector2 at) => world.Nav.IsInsideMap(at) && world.Nav.Clearance(at) >= 8f;

    private readonly List<Vector2> _heaves = [];
    private readonly List<int> _shapes = [];
    private int _heaved = -1, _heaveTick;

    // 치는 촉수에서 점액이 튄다. 쓸 때는 끝이 지나는 자리마다 끝이 가는 쪽으로, 내려칠 때는 닿은 줄을 따라 둘레로
    private void Ooze(Enemy king, ArkenMove move, float t, float clock, int start)
    {
        const float step = .04f;
        float last = _oozed;
        _oozed = t;
        var blows = ArkenBody.Blows(move);
        var dir = king.Action.Dir;
        Span<Vector3> at = stackalloc Vector3[8], next = stackalloc Vector3[8];
        for (var n = 0; n < blows.Length; n++)
        {
            if (!Whips(move, n)) continue;
            uint seed = StableHash.Of((uint)start, 0x51u, (uint)n);
            if (move is ArkenMove.Hook or ArkenMove.Twin || ArkenBody.Cuts(move))
            {
                float hit = move == ArkenMove.Hook ? ArkenBody.HookAt : move == ArkenMove.Twin ? blows[n].On + .05f : ArkenBody.AnswerAt(move);
                if (last >= hit || t < hit) continue;
                ArkenBody.Flesh(move, n, hit + .05f, at);
                for (var j = 4; j < 8; j++) _slime.Splash(Spot(at[j]), default, 0f, clock, j == 7 ? 1f : .55f, StableHash.Of(seed, (uint)j));
                continue;
            }
            for (float x = blows[n].On + step; x <= blows[n].Off; x += step)
            {
                if (last >= x || t < x) continue;
                ArkenBody.Flesh(move, n, x - .02f, at);
                ArkenBody.Flesh(move, n, x + .02f, next);
                int k = (int)MathF.Round((x - blows[n].On) / step), j = k % 2 == 0 ? 7 : 6;
                var go = (new Vector2(next[j].X, next[j].Y) - new Vector2(at[j].X, at[j].Y)) * (ArkenBody.Unit / .04f);
                go = GateKnightBody.Floor(go / ArkenBody.Unit, dir) * new Vector2(1f, FacingMath.IsoYScale);
                float fast = go.Length();
                _slime.Splash(Spot(next[j]), fast > 1f ? go / fast * MathF.Min(fast * .16f, 230f) : default, MathF.Max(0f, next[j].Z) * Rise, clock, .52f, StableHash.Of(seed, (uint)k));
            }
        }

        Vector2 Spot(in Vector3 p) => king.Pos + GateKnightBody.Floor(new(p.X, p.Y), dir);
    }

    private float _oozed;

    // 촉수가 치는 타격인가. 갈비뼈에서 나온 손은 살이 아니라 뼈라 점액이 없다
    private static bool Whips(ArkenMove move, int n) => ArkenBody.Flesh(move, n) && move != ArkenMove.Grasp;

    // 걸음마다 발과 지팡이 밑에서 흙이 조금 인다
    private void Tread(World world, Enemy king, ArkenRig.Clip clip, float t)
    {
        float loop = clip.Count / Fps, now = t % loop, was = _step < 0 ? now : _tread;
        _step = 0;
        _tread = now;
        for (var i = 0; i + 3 < clip.Hits.Length; i += 4)
        {
            float at = clip.Hits[i];
            if (was <= now ? at > was && at <= now : at > was || at <= now)
                Dust(world, king.Pos + GateKnightBody.Floor(new(clip.Hits[i + 1], clip.Hits[i + 2]), king.Facing), clip.Hits[i + 3]);
        }
    }

    internal static void Dust(World world, Vector2 spot, float big)
    {
        if (world.Defs.Effects.TryGet("fx_morden_slam", out var earth))
            world.Presentation.Effect(new FxEvent(world.Tick, earth with { Id = big < .1f ? GraveArt.Scuff : GraveArt.Low, Light = null, Shake = null, Alpha = big < .3f ? .3f : big < .5f ? .6f : .8f }, spot, .5f + .3f * big, Rgb.White, big < .1f ? 9f : 20f + 14f * big));
    }

    /// <summary>발밑의 그늘과, 두드린 땅이 터지기 전에 달아오르는 금.</summary>
    public void Shade(SpriteBatch batch, Primitives prim, World world, float interpolation)
    {
        _prim = prim;
        if (!_present || _clip is null || _shown < 0) return;
        if (_sunk < 2f) Contact(batch, prim);
        _sprouts?.Shade(batch, prim, world, interpolation);
        _court?.Shade(batch, prim, world, interpolation);
        _slime.Floor(batch, prim, (world.Tick - 1 + interpolation) * World.Dt);
        if (world.Enemies.Get(_who) is not { IsAlive: true, Action.Active: true } king) return;
        float t = king.Action.T - (1f - interpolation) * World.Dt;
        if ((ArkenMove)king.Action.Stage == ArkenMove.Pounce) Landing(batch, prim, king, t);
        if ((ArkenMove)king.Action.Stage == ArkenMove.Maw) Inhale(batch, prim, king, t, true, 0f, 1f);
        if ((ArkenMove)king.Action.Stage == ArkenMove.Twin) Loom(batch, prim, king, t);
        // 첫 진동이 지나가면 바깥 둘레의 땅이 갈라지며 달아오른다(Rend). 여기서는 그 위에서 튀는 돌만 그린다
        float shake = ArkenBody.ShakeAt((ArkenMove)king.Action.Stage), after = ArkenBody.AfterAt((ArkenMove)king.Action.Stage);
        if (shake > 0f && t >= shake && t < after) Grit(batch, prim, king.Action.Point, ArkenBody.QuakeNear + 8f, ArkenBody.QuakeFar, (t - shake) / (after - shake), StableHash.Of((uint)_startTick, 30u), 90);
        if ((ArkenMove)king.Action.Stage == ArkenMove.Opened) Gore(batch, prim, king, t, true, 0f, 1f);
        if ((ArkenMove)king.Action.Stage != ArkenMove.Knock || king.Action.Sub == 0) return;
        int k = king.Action.Sub - 1;
        float q = Math.Clamp((t - ArkenBody.Knocks[k]) / ArkenBody.Fuse, 0f, 1f);
        if (king.Kit.Part(king.PhaseIdx, king.Action.PartIndex) is not ArkenKing part) return;
        float wide = k == ArkenBody.Knocks.Length - 1 ? part.Params.LastBurst : part.Params.Burst;
        Grit(batch, prim, king.Action.Point, 0f, wide, q, StableHash.Of((uint)_startTick, (uint)k), wide > 45f ? 30 : 18);
    }

    // 갈라진 몸의 촉수가 떨어질 줄. 솟는 촉수처럼, 치켜든 동안 그늘이 모인다. 혼자 치는 가운데는 양옆에서 좁혀 들어 한 줄로 겹치고, 떨어지기 직전에 재와 잔돌이 밀려난다
    private void Loom(SpriteBatch batch, Primitives prim, Enemy king, float t)
    {
        var blows = ArkenBody.Blows(ArkenMove.Twin);
        for (var n = 0; n < blows.Length; n++)
        {
            float on = blows[n].On + .05f, dark = GateKnightBody.Ease(on - .48f, on - .06f, t) * (1f - GateKnightBody.Ease(on, on + .22f, t)) * (n == 2 ? 1f : .6f);
            if (n == 2) dark = GateKnightBody.Ease(on - .62f, on - .34f, t) * (1f - GateKnightBody.Ease(on, on + .22f, t));
            if (dark <= 0f || !ArkenBody.Flesh(ArkenMove.Twin, n)) continue;
            var land = ArkenBody.Lands(ArkenMove.Twin, n, on, king.Action.Dir);
            if (n == 2)
            {
                Narrow(batch, prim, land, on, t, dark);
                continue;
            }
            for (var j = 2; j <= 7; j++)
                BatchX.Centered(batch, prim.Light, _king + land * (j / 7f), new Vector2(72f, 36f) * (.7f + .075f * j), Color.Black * (.85f * dark));
        }
    }

    private void Narrow(SpriteBatch batch, Primitives prim, Vector2 land, float on, float t, float dark)
    {
        float shut = GateKnightBody.Ease(on - .62f, on - .10f, t), swept = GateKnightBody.Ease(on - .26f, on + .02f, t);
        var side = Vector2.Normalize(new Vector2(-land.Y * FacingMath.IsoYScale, land.X));
        side.Y /= FacingMath.IsoYScale;
        for (var j = 2; j <= 8; j++)
            for (var hand = -1; hand <= 1; hand += 2)
            {
                float far = j / 8f;
                BatchX.Centered(batch, prim.Light, _king + land * far + side * (hand * (1f - shut) * (12f + 58f * far)), new Vector2(64f, 32f) * (.7f + .07f * j), Color.Black * (.74f * dark));
            }
        if (swept <= 0f) return;
        for (uint i = 0; i < 40; i++)
        {
            uint key = StableHash.Of((uint)_startTick, 47u, i);
            float k = StableHash.ToUnit(key), m = StableHash.ToUnit(StableHash.Of(key, 2u)), far = .22f + .86f * (i + k) / 40f, hand = i % 2u == 0 ? 1f : -1f, went = swept * (.55f + .75f * m), gone = 1f - GateKnightBody.Ease(on + .05f, on + .25f, t);
            var foot = _king + land * far + side * (hand * (12f + 12f * k + 44f * went));
            if (i % 5u < 2u)
            {
                float wide = 15f + 20f * went;
                BatchX.Centered(batch, prim.Light, foot - new Vector2(0f, 3f * went), new Vector2(wide * 1.3f, wide * .6f), new Color(150, 134, 116) * (.30f * gone * MathF.Min(1f, swept * 4f)));
                continue;
            }
            float big = 2.2f + 2.8f * m, hop = 7f * (1f - k) * MathF.Sin(MathF.PI * swept);
            BatchX.Centered(batch, prim.Light, foot + new Vector2(0f, 1f), new Vector2(big * 2.8f, big * 1.4f), Color.Black * (.6f * gone));
            BatchX.Centered(batch, prim.Diamond, foot - new Vector2(0f, hop + big * .3f), new Vector2(big * 1.2f, big * .85f), Color.Lerp(new Color(84, 72, 62), new Color(142, 122, 102), k) * gone);
        }
    }

    // 덮쳐 떨어질 자리. 뛰어오른 순간부터 가운데가 진하고 둘레가 흩어진 그늘이 넓어진다. 이어진 테두리는 긋지 않는다.
    private void Landing(SpriteBatch batch, Primitives prim, Enemy king, float t)
    {
        float near = Math.Clamp((t - ArkenBody.LeapAt) / (ArkenBody.LandAt - ArkenBody.LeapAt), 0f, 1f), gone = Math.Clamp((t - ArkenBody.LandAt) / .16f, 0f, 1f);
        if (near <= 0f || gone >= 1f) return;
        float stretch = ArkenBody.Stretch(king.Action), soon = near * (2f - near), grow = .42f + .58f * soon, dark = soon * (1f - gone);
        var spot = _king + GateKnightBody.Floor(ArkenBody.Way(ArkenMove.Pounce, ArkenBody.LandAt, stretch) - ArkenBody.Way(ArkenMove.Pounce, _shown / Fps, stretch), king.Action.Dir);
        for (uint j = 0; j < 30; j++)
        {
            uint key = StableHash.Of(77u, (uint)_startTick, j);
            float far = MathF.Sqrt((j + .5f) / 30f), turn = j * 2.4f + StableHash.ToUnit(key), k = StableHash.ToUnit(StableHash.Of(key, 3u));
            var at = spot + new Vector2(MathF.Cos(turn), MathF.Sin(turn) * .5f) * (far * (84f + 22f * k) * grow);
            float wide = (74f - 34f * far + 22f * k) * (.6f + .4f * grow);
            BatchX.Centered(batch, prim.Light, at, new Vector2(wide, wide * .5f), Color.Black * (dark * (.46f - .24f * far)));
        }
        BatchX.Centered(batch, prim.Light, spot, new Vector2(200f, 100f) * grow, Color.Black * (.9f * dark));
    }

    // 갈비뼈가 터질 때 튀는 핏덩이. 날아가는 것은 몸 앞에, 떨어져 고인 것은 바닥에 그린다.
    private static void Gore(SpriteBatch batch, Primitives prim, Enemy king, float t, bool floor, float depth, float alpha)
    {
        float age = t - ArkenBody.GoreAt;
        if (age < 0f) return;
        for (uint i = 0; i < 90; i++)
        {
            uint key = StableHash.Of((uint)king.Id.Key, 40u, i);
            float a = StableHash.ToUnit(key), b = StableHash.ToUnit(StableHash.Of(key, 1u)), c = StableHash.ToUnit(StableHash.Of(key, 2u)), d = StableHash.ToUnit(StableHash.Of(key, 3u));
            float front = MathF.Atan2(king.Action.Dir.Y * FacingMath.IsoYScale, king.Action.Dir.X), turn = front + (a - .5f) * 4.6f, fast = 60f + 250f * b * b, up = 40f + 230f * c, high = 104f + 44f * d;
            const float pull = 620f;
            float fall = (up + MathF.Sqrt(up * up + 2f * pull * high)) / pull, at = MathF.Min(age, fall), size = (2.2f + 5.4f * d * d) * 1.15f;
            var foot = king.Pos + new Vector2(MathF.Cos(turn), MathF.Sin(turn) * .5f) * (fast * at + 10f);
            var tint = d > .72f ? new Color(118, 28, 25) : c > .5f ? new Color(82, 9, 13) : new Color(50, 4, 8);
            if (floor)
            {
                if (age < fall) { BatchX.Centered(batch, prim.Light, foot, new Vector2(size * 2.6f, size * 1.3f), Color.Black * .4f); continue; }
                float left = Math.Clamp(1f - (age - fall - .8f) / 1.2f, 0f, 1f), spread = 1f - MathF.Exp(-(age - fall) * 16f);
                BatchX.Centered(batch, prim.Circle, foot, new Vector2(size * (1.6f + 2.2f * spread), size * (.8f + 1.0f * spread)), tint * (.78f * left));
                continue;
            }
            if (age >= fall) continue;
            float lift = high + up * at - .5f * pull * at * at;
            var going = new Vector2(MathF.Cos(turn) * fast, MathF.Sin(turn) * .5f * fast - (up - pull * at));
            float speed = going.Length();
            // 덩어리는 나는 쪽으로 늘어지고, 뒤에 가는 줄기를 끈다
            var from = foot - new Vector2(0f, lift);
            Drop(from, size, size * (1.1f + speed * .0016f), tint * alpha);
            if (d > .35f) Drop(from - going * .022f, size * .5f, size * (1.2f + speed * .0032f), new Color(58, 5, 9) * (.7f * alpha));
            Drop(from - new Vector2(size * .16f, size * .2f), size * .28f, size * .36f, new Color(172, 74, 62) * (.45f * alpha));

            void Drop(Vector2 pos, float wide, float tall, Color color) =>
                batch.Draw(prim.Circle, new Microsoft.Xna.Framework.Vector2(pos.X, pos.Y), null, color, MathF.Atan2(going.Y, going.X) - MathF.PI * .5f, new Microsoft.Xna.Framework.Vector2(prim.Circle.Width, prim.Circle.Height) * .5f,
                    new Microsoft.Xna.Framework.Vector2(wide / prim.Circle.Width, tall / prim.Circle.Height), SpriteEffects.None, depth);
        }
    }

    /// <summary>몸 앞으로 튀는 핏덩이와 점액, 뻗는 촉수의 번진 살. 몸을 그린 바로 뒤에 부른다.</summary>
    public void Spray(SpriteBatch batch, Enemy king, float depth, float alpha, float interpolation)
    {
        if (_prim is not { } prim) return;
        _slime.Air(batch, prim, (_lastTick - 1 + interpolation) * World.Dt, depth, alpha);
        if (!king.Action.Active) return;
        var move = (ArkenMove)king.Action.Stage;
        if (move == ArkenMove.Opened) Gore(batch, prim, king, king.Action.T - (1f - interpolation) * World.Dt, false, depth, alpha);
        if (move == ArkenMove.Maw) Inhale(batch, prim, king, king.Action.T - (1f - interpolation) * World.Dt, false, depth, alpha);
        var blows = ArkenBody.Blows(move);
        float t = _shown / Fps;      // 몸은 장으로 끊겨 움직이므로 번진 살도 지금 보이는 장에 맞춘다
        for (var n = 0; n < blows.Length; n++)
            if (Whips(move, n) && t > blows[n].On - .03f && t < blows[n].Off + .06f)
            {
                int blow = n;
                ArkenSlime.Smear(batch, prim, t, .055f, depth, alpha, (at, line) =>
                {
                    Span<Vector3> joints = stackalloc Vector3[8];
                    ArkenBody.Flesh(move, blow, at, joints);
                    for (var j = 0; j < 8; j++) line[j] = _king + GateKnightBody.Floor(new(joints[j].X, joints[j].Y), king.Action.Dir) - new Vector2(0f, joints[j].Z * Rise);
                });
            }
    }

    // 들이켜는 숨에 재와 흙이 딸려 간다. 멀리서는 바닥을 기다가 가까워질수록 빨라지며 가슴으로 솟는다. 빨아들이는 범위를 선으로 긋지 않고 재가 가는 길로 알린다.
    private void Inhale(SpriteBatch batch, Primitives prim, Enemy king, float t, bool floor, float depth, float alpha)
    {
        if (t < ArkenBody.MawFrom || t > ArkenBody.BiteAt) return;
        const float chest = 98f;
        var dir = king.Action.Dir;
        float drawn = GateKnightBody.Ease(ArkenBody.MawFrom, ArkenBody.MawFrom + .5f, t), gone = 1f - GateKnightBody.Ease(ArkenBody.MawTo, ArkenBody.BiteAt, t);
        for (uint i = 0; i < 150; i++)
        {
            uint lane = StableHash.Of((uint)_startTick, 0x3Au, i);
            float period = .62f + .5f * StableHash.ToUnit(lane), clock = (t - ArkenBody.MawFrom) / period + StableHash.ToUnit(StableHash.Of(lane, 1u)) - 1f;
            if (clock < 0f) continue;
            uint key = StableHash.Of(lane, 9u + (uint)clock);
            float q = clock - MathF.Floor(clock), a = StableHash.ToUnit(key), b = StableHash.ToUnit(StableHash.Of(key, 1u)), c = StableHash.ToUnit(StableHash.Of(key, 2u));
            float born = 150f + (ArkenBody.MawReach - 130f) * MathF.Sqrt(b), turn = (a - .5f) * 2.7f;
            bool low = i % 3 == 0;
            if (floor != low) continue;
            float shown = MathF.Min(1f, q * 5f) * (low ? 1f - q : MathF.Min(1f, (1f - q) * 6f)) * drawn * gone * alpha;
            if (low)
            {
                // 바닥을 기는 흙먼지
                var (at, _) = Along(q * .62f);
                float wide = 16f + 26f * c;
                BatchX.Centered(batch, prim.Light, at, new Vector2(wide * 1.6f, wide * .7f), new Color(196, 180, 160) * (.20f * shown));
                continue;
            }
            var (head, _) = Along(q);
            var (tail, _) = Along(MathF.Max(0f, q - .055f - .05f * q));
            var line = head - tail;
            float far = line.Length();
            if (far < .5f) continue;
            bool ember = c > .86f;
            float thick = ember ? 1.8f : 1.2f + 1.5f * c;
            batch.Draw(prim.Circle, new XnaVector2((head.X + tail.X) * .5f, (head.Y + tail.Y) * .5f), null, (ember ? new Color(255, 120, 62, 30) : new Color(214, 198, 176)) * ((ember ? .95f : .66f) * shown), MathF.Atan2(line.Y, line.X),
                new XnaVector2(prim.Circle.Width, prim.Circle.Height) * .5f, new XnaVector2((far + thick) / prim.Circle.Width, thick / prim.Circle.Height), SpriteEffects.None, depth);

            (Vector2 At, float Lift) Along(float u)
            {
                float into = MathF.Pow(u, 2.1f), dist = born * (1f - into) + 10f * into, lift = 3f + 14f * c * u + (chest - 3f) * MathF.Pow(u, 3.4f);
                // 곧장 오지 않고 조금 휘돌며 빨려 든다
                float bend = turn * (1f - .45f * into) + (c - .5f) * .7f * MathF.Sin(u * MathF.PI);
                return (_king + ArkenBody.Bearing(bend, dist, dir) - new Vector2(0f, lift), lift);
            }
        }
        if (floor) return;
        float beat = .82f + .18f * MathF.Sin(t * 31f);
        var core = _king + ArkenBody.Bearing(0f, 12f, dir) - new Vector2(0f, chest);
        foreach (var (size, much) in ((float, float)[])[(96f, .16f), (44f, .30f)])
            batch.Draw(prim.Light, new XnaVector2(core.X, core.Y), null, new Color(255, 74, 44, 0) * (much * beat * drawn * gone * alpha), 0f, new XnaVector2(prim.Light.Width, prim.Light.Height) * .5f, new XnaVector2(size / prim.Light.Width, size * 1.2f / prim.Light.Height), SpriteEffects.None, depth);
    }

    /// <summary>땅이 안에서 밀려 갈라진다. 이어진 테두리는 긋지 않고, 들썩이는 돌판과 틈 속에서 새는 불이 넓이를 알린다. <paramref name="q"/> 는 터질 때까지 0~1.</summary>
    internal static void Crack(BladeWaveArt? cracks, Vector2 at, float radius, float q, uint seed, float glow = 1f)
    {
        // 금은 앞의 절반에 다 뻗고, 남은 동안 부풀며 달아오른다
        float grow = 1f - MathF.Pow(1f - MathF.Min(1f, q * 2.1f), 2f), press = q * q;
        cracks?.Crack(new(at, 0f, radius, Math.Clamp(radius * .40f, 11f, 21f), radius * (.05f + .13f * press), grow, (.45f + .55f * press) * glow, .3f + 1.5f * press, 1.6f + radius * .035f, 3f + radius * .045f, seed));
    }

    /// <summary>깨진 땅 위에서 튀는 돌 조각과 불티. 터질 때가 가까울수록 높이 튄다.</summary>
    internal static void Grit(SpriteBatch batch, Primitives prim, Vector2 at, float inner, float radius, float q, uint seed, int bits)
    {
        float grow = 1f - MathF.Pow(1f - MathF.Min(1f, q * 2.1f), 2f);
        for (uint i = 0; i < bits; i++)
        {
            uint key = StableHash.Of(seed, 90u + i);
            float a = i * 2.4f + StableHash.ToUnit(key), far = MathF.Sqrt(float.Lerp(inner * inner, radius * radius * .92f, (i + .5f) / bits)), phase = q * (5f + 4f * StableHash.ToUnit(StableHash.Of(key, 2u))) + StableHash.ToUnit(StableHash.Of(key, 3u));
            float hop = MathF.Abs(MathF.Sin(phase * MathF.PI)) * (1.5f + 9f * q * q), big = 2f + 2.6f * StableHash.ToUnit(StableHash.Of(key, 4u));
            if (far - inner > (radius - inner) * grow) continue;
            var foot = at + new Vector2(MathF.Cos(a), MathF.Sin(a) * .5f) * far;
            BatchX.Centered(batch, prim.Light, foot + new Vector2(0f, 1f), new Vector2(big * 3f, big * 1.5f), Color.Black * .6f);
            BatchX.Centered(batch, prim.Diamond, foot - new Vector2(0f, hop), new Vector2(big, big * .8f), new Color(118, 96, 78) * grow);
        }
    }

    /// <summary>금 하나가 지나는 자리. 멀어질수록 조금씩 꺾인다.</summary>
    internal static Vector2 Along(Vector2 from, float turn, float reach, uint key, float far, float loose = 1f)
    {
        float sway = (MathF.Sin(far * 9f + 6f * StableHash.ToUnit(StableHash.Of(key, 11u))) * .13f + MathF.Sin(far * 23f + 6f * StableHash.ToUnit(StableHash.Of(key, 12u))) * .06f) * loose;
        float bend = turn + sway * MathF.Min(1f, far * 3f);
        return from + new Vector2(MathF.Cos(bend), MathF.Sin(bend) * .5f) * (reach * far);
    }

    /// <summary><paramref name="pass"/> 0 은 벌어진 틈, 1 은 틈 둘레로 번지는 붉은 빛, 2 는 틈 속의 불. <paramref name="tip"/> 는 다 뻗었을 때에 견주어 지금 뻗은 만큼이다.</summary>
    internal static void Vein(SpriteBatch batch, Primitives prim, Vector2 from, float turn, float reach, float thick, uint key, int pass, float q, float grow, float heat, float loose = 1f, float tip = 1f)
    {
        const int joints = 9;
        var last = from;
        for (var j = 1; j <= joints; j++)
        {
            float far = j / (float)joints, thin = thick * (1f - .78f * far);
            var to = Along(from, turn, reach, key, far * tip, loose);
            if (pass == 0) BatchX.Line(batch, prim.Pixel, last, to, 1.2f + 6.4f * thin, new Color(9, 3, 3) * (.9f * grow));
            else if (pass == 1) BatchX.Centered(batch, prim.Light, (last + to) * .5f, new Vector2(7f + 11f * thin, 4f + 6f * thin), new Color(205, 14, 26, 0) * (.24f * heat));
            else
            {
                BatchX.Line(batch, prim.Pixel, last, to, .6f + 2.3f * thin, new Color(238, 26, 38, 0) * (heat * (1f - .35f * far)));
                if (q > .4f) BatchX.Line(batch, prim.Pixel, last, to, .3f + 1.0f * thin, new Color(255, 120, 104, 0) * ((q - .4f) / .6f * (1f - .6f * far)));
            }
            last = to;
        }
    }

    private void Contact(SpriteBatch batch, Primitives prim)
    {
        var lie = _clip!.Lie.AsSpan(_shown * 36, 36);
        for (var i = 0; i + 5 < lie.Length; i += 3)
            for (var half = 0; half < 2; half++)
            {
                float q = half * .5f, on = float.Lerp(lie[i + 2], lie[i + 5], q);
                if (on <= 0f || lie[i + 5] <= 0f && half > 0) continue;
                BatchX.Centered(batch, prim.Light, _king + Floor(float.Lerp(lie[i], lie[i + 3], q), float.Lerp(lie[i + 1], lie[i + 4], q)) + new Vector2(0f, 4f), new Vector2(66f, 36f), Color.Black * (.42f * on));
            }
        var feet = _clip.Feet.AsSpan(_shown * 48, 48);
        for (var i = 0; i < 48; i += 6)
        {
            float on = feet[i + 2], big = feet[i + 3];
            if (on <= .02f || big <= 0f) continue;
            var at = _king + Floor(feet[i], feet[i + 1]);
            if (big >= 9f)
            {
                // 뼈 다리에 들려 있는 큰 몸통. 높이 뜨면 옅고 넓게 흩어진다
                var wide = new Vector2(250f, 128f) * (1.15f - .25f * on);
                BatchX.Centered(batch, prim.Light, at, wide, Color.Black * (.52f + .36f * on));
                BatchX.Centered(batch, prim.Light, at, wide * .6f, Color.Black * (.25f + .5f * on));
                continue;
            }
            if (big >= 5f)
            {
                BatchX.Centered(batch, prim.Light, at, new Vector2(118f, 56f), Color.Black * .74f);
                BatchX.Centered(batch, prim.Light, at, new Vector2(71f, 34f), Color.Black * .55f);
                continue;
            }
            var lean = Floor(feet[i + 4], feet[i + 5]) - Floor(feet[i], feet[i + 1]);
            var inward = _king - at;
            lean = lean.LengthSquared() > 4f ? lean / lean.Length() : inward / MathF.Max(1f, inward.Length());
            float k = MathF.Sqrt(big);
            for (var j = 1; j <= 5; j++)
                BatchX.Centered(batch, prim.Light, at + lean * (6.5f * j * k), new Vector2(25f + 3f * j, 12.5f + 1.5f * j) * k, Color.Black * (on * (.80f - .12f * j)));
            BatchX.Centered(batch, prim.Light, at, new Vector2(52f, 26f) * k, Color.Black * (.85f * on));
            BatchX.Centered(batch, prim.Light, at, new Vector2(29f, 14.5f) * k, Color.Black * on);
            BatchX.Centered(batch, prim.Light, at, new Vector2(18f, 9f) * k, Color.Black * on);
        }
    }

    // ── 남은 화면 ─────────────────────────────────────────────

    public RectF? Face
    {
        get
        {
            if (!_present || _clip is null || _shown < 0) return null;
            var at = _king + Floor(_clip.Head[_shown * 3], _clip.Head[_shown * 3 + 1]) - new Vector2(0f, _clip.Head[_shown * 3 + 2] * Rise);
            return new RectF(at.X - 24f, at.Y - 36f, at.X + 24f, at.Y + 24f);
        }
    }

    /// <summary>왕과 주인공의 몸 뒤에서 튄 흙은 몸에 가린다. 1 이면 다 보인다.</summary>
    public float Veil(Vector2 at, Vector2 foot)
    {
        if (!_present) return 1f;
        float shown = 1f;
        if (foot.Y < _hero.Y + 6f) shown = Math.Clamp((((at - _hero + new Vector2(0f, 28f)) / new Vector2(24f, 36f)).Length() - .8f) / .5f, 0f, 1f);
        if (foot.Y > _king.Y - 3f) return shown;
        return shown * Math.Clamp((((at - _king + new Vector2(0f, 58f)) / new Vector2(40f, 70f)).Length() - .82f) / .3f, 0f, 1f);
    }

    public (Texture2D Mask, XnaVector4 At, float Foot)? Body => !_present || _rig.Color is null ? null : (_rig.Color, new(_king.X - _rig.FootX, _king.Y - _rig.FootY, _rig.Wide, _rig.High), _king.Y);

    public bool Apply(Vector2 foot, ref Texture2D tex, ref RectI src, ref RectF dest, ref Texture2D? relief)
    {
        if (!_present || _rig.Color is null) return false;
        int k = _rig.Scale;
        foot += Slip;
        (tex, relief, src) = (_rig.Color, null, new RectI(_box.X0 * k, _box.Y0 * k, _box.X1 * k, _box.Y1 * k));
        dest = new RectF(foot.X - _rig.FootX + _box.X0, foot.Y - _rig.FootY + _box.Y0, foot.X - _rig.FootX + _box.X1, foot.Y - _rig.FootY + _box.Y1);
        return true;
    }

    /// <summary>왕이 없는 방에서는 아무것도 보태지 않는다.</summary>
    private void Absent()
    {
        _present = false;
        Shine.Rest();
        _slime.Clear();
        _sprouts?.Clear();
    }

    public void Rend(BladeWaveArt? cracks, MeteorArt? stones, ArenaGrid? arena)
    {
        _sprouts?.Rend(cracks, stones, arena, _now);
        Quaking(cracks);
        if (_heaves.Count == 0) return;
        stones?.AddHeave(_king, _heaves, _shapes, 46f, _heaveTick, StableHash.Of((uint)_heaveTick, 93u), arena);
        _heaves.Clear();
        _shapes.Clear();
    }

    // 여진이 솟을 고리와 지팡이로 두드린 자리. 노크와 같은 신호라, 붉게 갈라진 땅은 곧 터진다고 읽힌다.
    // 고리는 터진 뒤 불이 먼저 꺼지고 돌판이 가라앉으며 닫힌다. 터지기 전에 동작이 끊기면 바로 식는다
    private void Quaking(BladeWaveArt? cracks)
    {
        if (_knock is { } spot) Crack(cracks, spot.At, spot.Wide, spot.Q, spot.Seed);
        _knock = null;
        if (_ring is not { } ring) return;
        float age = _now - ring.Start, q = age / ring.Long;
        if (q < 1f && _now - _ringSeen > .05f) (ring, _ring) = (ring with { Long = age, Cold = true }, ring with { Long = age, Cold = true });
        float since = age - ring.Long, shut = 1f - GateKnightBody.Ease(ring.Cold ? 0f : .7f, ring.Cold ? .35f : 1.7f, since), cool = since <= 0f ? 1f : MathF.Exp(-since * (ring.Cold ? 9f : 5.5f));
        if (age < 0f || shut <= 0f)
        {
            _ring = null;
            return;
        }
        q = Math.Clamp(q, 0f, 1f);
        float press = q * q, pop = since > 0f ? MathF.Exp(-since * 7f) : 0f;
        cracks?.Crack(new(ring.At, ArkenBody.QuakeNear, ArkenBody.QuakeFar, 37f, (1.5f + 5f * press) * (since > 0f ? .3f + .7f * pop : 1f), (1f - MathF.Pow(1f - MathF.Min(1f, q * 1.9f), 2f)) * shut,
            (.42f + .58f * press) * cool, (.3f + 1.7f * press) * (since > 0f ? pop : 1f), 5f + 3f * pop, 6.5f, ring.Seed));
    }

    private (Vector2 At, float Start, float Long, uint Seed, bool Cold)? _ring;
    private (Vector2 At, float Wide, float Q, uint Seed)? _knock;
    private float _now, _ringSeen, _shock = -9f;
    private float? _torn;
    /// <summary>마지막 페이즈로 가슴이 터진 뒤 지난 시간. 터지기 전이면 음수, 그 동작을 본 적이 없으면 null.</summary>
    public float? Torn => _torn is { } at && _now >= at - 9f ? _now - at : null;
    /// <summary>지팡이나 여진이 땅을 마지막으로 흔든 뒤 지난 시간.</summary>
    public float Jolt => _now - MathF.Max(_shock, _heaveTick * World.Dt);
    private readonly List<Vector2> _rising = [];

    /// <summary>솟는 촉수와 문짝의 지금 장을 그린다. 왕이 쓰러진 뒤에도 나와 있던 것은 끝까지 움직인다.</summary>
    private void Grow(GraphicsDevice device, World world, int scale, float interpolation)
    {
        _now = (world.Tick - 1 + interpolation) * World.Dt;
        _sprouts?.Prepare(device, world, scale, interpolation);
        _rising.Clear();
        _sprouts?.Rising(_rising, _now);
        _court?.Prepare(device, world, scale, interpolation, _rising);
        _pieces.Clear();
        if (_sprouts is not null) _pieces.AddRange(_sprouts.Pieces);
        if (_court is not null) _pieces.AddRange(_court.Pieces);
    }

    public void Dispose()
    {
        foreach (var rig in _rigs) rig.Dispose();
        _sprouts?.Dispose();
        _court?.Dispose();
        Shine.Dispose();
        _fx.Dispose();
    }
}
