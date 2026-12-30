using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using DiabloDefenceRemastered.Core.Sim.Road;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Rectangle = Microsoft.Xna.Framework.Rectangle;
using Viewport = Microsoft.Xna.Framework.Graphics.Viewport;
using XnaVector4 = Microsoft.Xna.Framework.Vector4;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 문지기 기사와 성문 앞의 석상(2026-12-27). 규칙이 읽는 것과 같은 자세(<see cref="GateKnightBody"/>)를 뼈로 풀어 칸 하나에 3D 로 그리고, 그 칸을 유닛 그림처럼 쓴다. 그래서 가림·그림자·방의 빛·테두리는 다른 적과 같다.
/// 망토와 자락(<see cref="KnightCloth"/>), 목의 팔(<see cref="KnightArm"/>), 걸음(<see cref="KnightGait"/>)은 틱마다 풀고 화면은 두 틱 사이를 이어 그린다.
/// 움직이지 않는 것(석상, 땅에 꽂힌 칼집, 다시 굳은 몸)은 한 번만 그려 둔다. 석상이 없는 스테이지에서는 아무것도 읽지 않는다.
/// </summary>
internal sealed class GateKnightArt : IDisposable
{
    private const float Unit = GateKnightRig.Unit;
    private const int Dark = 1024;                       // 그림자 그림의 한 변
    private const int Spots = GateKnightBody.Spikes;
    private const float Harden = 3.6f, Hardened = 6.8f;  // 쓰러진 뒤 다시 돌로 굳기 시작하고 끝나는 때(초)
    private const float Shed = .15f, Bare = 1.95f;       // 깨어날 때 돌이 벗겨지기 시작하고 끝나는 때(초)

    /// <summary>칸의 크기와 발 자리(월드 px).</summary>
    private readonly record struct Frame(int Width, int Height, int FootX, int FootY);
    private static readonly Frame Fighting = new(440, 324, 220, 206), Standing = new(136, 184, 68, 152), Springing = new(116, 132, 58, 108), Heaped = new(116, 104, 58, 66);

    /// <summary>색과 면이 보는 쪽을 함께 받는 그림.</summary>
    private sealed class Plate(GraphicsDevice device, Frame frame, int scale, int cells = 1) : IDisposable
    {
        public Frame Frame = frame;
        public readonly int Scale = scale;
        public readonly RenderTarget2D Color = Make(device, frame, scale, cells, DepthFormat.Depth24), Relief = Make(device, frame, scale, cells, DepthFormat.None);
        private readonly RenderTargetBinding[] _targets = new RenderTargetBinding[2];

        private static RenderTarget2D Make(GraphicsDevice device, Frame f, int scale, int cells, DepthFormat depth) =>
            new(device, f.Width * scale * cells, f.Height * scale, false, SurfaceFormat.Color, depth, scale >= 5 ? 2 : 4, RenderTargetUsage.DiscardContents);

        public void Begin(GraphicsDevice device)
        {
            (_targets[0], _targets[1]) = (new(Color), new(Relief));
            device.SetRenderTargets(_targets);
            device.Clear(Microsoft.Xna.Framework.Color.Transparent);
        }

        public void Cell(GraphicsDevice device, int cell) => device.Viewport = new Viewport(cell * Frame.Width * Scale, 0, Frame.Width * Scale, Frame.Height * Scale);

        public void Dispose()
        {
            Color.Dispose();
            Relief.Dispose();
        }
    }

    public readonly record struct Sole(Vector2 Offset, float Weight);
    public readonly record struct Soles(Sole Right, Sole Left);

    // 그림을 구운 자세 그대로 발바닥을 지면에 투영한다. 들린 발은 접촉 그림자만 사라진다.
    private static Soles Contacts(ReadOnlySpan<KnightBone> bones)
    {
        return new(Foot(bones, 0), Foot(bones, 1));

        static Sole Foot(ReadOnlySpan<KnightBone> pose, int side)
        {
            var ankle = GateKnightRig.RestOf(side).Ankle;
            var p = pose[KnightBones.Of(side, KnightBones.Foot)].At(new Vector3(ankle.X, ankle.Y - .36f, 0f));
            return new(new Vector2(p.X, -p.Y / FacingMath.IsoYScale) * Unit, Math.Clamp(1f - (p.Z - .08f) * 1.25f, 0f, 1f));
        }
    }

    /// <summary>유닛처럼 세워 그릴 것 하나. <paramref name="Reach"/> 면 팔이나 칼이 발보다 앞으로 뻗어 있어 땅의 자리를 화소마다 적는다(<see cref="ShaderLight.AddGround"/>).</summary>
    public readonly record struct Piece(Texture2D Color, Texture2D Relief, Rectangle Source, RectF Box, Vector2 At, bool Caster, Soles? Feet = null, bool Reach = false)
    {
        /// <summary>발이 <paramref name="anchor"/> 에 놓일 때의 자리.</summary>
        public RectF Dest(Vector2 anchor) => new(anchor.X + Box.X0, anchor.Y + Box.Y0, anchor.X + Box.X1, anchor.Y + Box.Y1);
    }

    /// <summary>한 틱의 몸.</summary>
    private struct Beat
    {
        public Vector2 At;
        public float Yaw, T, Clock;
        public KnightMove Move;
        public KnightStance Stance;
        public GateKnightRig.Draw? Draw;
        public bool Off;
        public float Shed;                    // 투구가 벗겨질 때 몸의 돌림
    }

    private readonly record struct Goal(Vector2 At, float Yaw, KnightMove Move, float T, float Stretch, bool Unhelmed, Vector2 Flinch = default, Vector2 Watch = default, KnightEncoreCue Encore = default);

    private sealed class Life(KnightCloth[] cloths, KnightHand hand, uint key)
    {
        public readonly KnightCloth[] Cloths = cloths;
        public readonly KnightGait Gait = new();
        public readonly KnightArm Arm = new(hand);
        public bool Scraped;                          // 이번에 긁은 자리의 돌을 이미 튀겼다
        public readonly uint Key = key;
        public Beat Was, Now;
        public KnightStance Held;
        public float Mix, Over, Age;
        public int Tick = -1, Look;
        public bool Unhelmed, Fallen, Set, Hard;
        public Plate? Plate;
        public Piece Shown;
        public bool Visible;
        public readonly Spark[] Sparks = new Spark[96];
        public int NextSpark;
        public readonly bool[] Lifted = new bool[2];
        public Vector2 Tip;
        public RectF? Hand;                           // 목에서 나온 손이 차지하는 자리(발 기준)
    }

    /// <summary>끌리는 칼끝이 돌바닥에서 튀긴 쇳가루 하나(월드 px, 난 때는 <see cref="Beat.Clock"/>).</summary>
    private struct Spark
    {
        public Vector2 At, Go;
        public float Born, Life, Width;
    }

    private sealed class Still(Vector2 at, Vector2 look, RoadFolk? folk, int seed)
    {
        public readonly Vector2 At = at, Look = look;
        public readonly RoadFolk? Folk = folk;
        public readonly int Seed = seed;
        public Plate? Body, Sheath;
        public Piece BodyPiece, SheathPiece;
    }

    private sealed class Spot(KnightHand hand, Vector2 at, int swell, uint seed)
    {
        public readonly Vector2 At = at;
        public readonly int Swell = swell;
        public int Spike = -1, Tick = swell;
        public readonly KnightSpikes Body = new(hand, StableHash.ToUnit(seed) * MathF.Tau);
        public float Time(float tick) => Spike >= 0 ? (tick - Spike) * World.Dt : MathF.Min(-.03f, (tick - Swell) * World.Dt - GateKnightBody.SpikeSwell);
    }

    private readonly Effect _fx;
    private readonly EffectParameter _bones, _frame, _unit, _stone, _shade, _dark;
    private readonly string _assets;
    private readonly IAppLog _log;
    private readonly RasterizerState _outside = RasterizerState.CullClockwise, _inside = RasterizerState.CullCounterClockwise;
    private readonly BlendState _mute = new() { Name = "GateKnightDepth", ColorWriteChannels = ColorWriteChannels.None, ColorWriteChannels1 = ColorWriteChannels.None };
    private readonly XnaVector4[] _boneRows = new XnaVector4[KnightBones.Count * 3];
    private readonly KnightCapsule[] _capsules = new KnightCapsule[KnightCloth.BodyCount];
    private readonly List<Still> _stills = [];
    private readonly List<Spot> _spots = [];
    private readonly List<Piece> _pieces = [];
    private readonly List<Vector2> _steps = [];
    private Task<GateKnightMesh.Raw>? _reading;
    private GateKnightMesh? _mesh;
    private KnightCloth[]? _settled, _spare;
    private RenderTarget2D? _darkness;
    private Plate? _springs, _helmPlate, _mound;
    private (Vector2 At, float Yaw)? _helm;              // 벗겨져 땅에 남은 투구: 벗겨질 때의 발밑과 돌림
    private Piece? _helmPiece;
    private World? _world;
    private Life? _life;
    private double _last = double.NaN;
    private int _scale, _cue = -1;
    private bool _failed;
    private Vector2 _low, _high;                         // 지금 그리는 것이 칸에서 차지하는 자리(발에서 잰 월드 px)

    private GateKnightArt(Effect fx, string assets, IAppLog log)
    {
        (_fx, _assets, _log) = (fx, assets, log);
        _bones = fx.Parameters["Bones"];
        _frame = fx.Parameters["Frame"];
        _unit = fx.Parameters["Unit"];
        _stone = fx.Parameters["Stone"];
        _shade = fx.Parameters["Shade"];
        _dark = fx.Parameters["Dark"];
    }

    public static GateKnightArt? TryLoad(GraphicsDevice device, string assets, IAppLog log)
    {
        try
        {
            if (!GateKnightMesh.Exists(assets)) throw new FileNotFoundException("gate_knight.mesh 또는 그림이 없다");
            return new GateKnightArt(new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "GateKnight.mgfxo"))), assets, log);
        }
        catch (Exception e)
        {
            log.Info($"KNIGHT mesh=off reason=\"{e.Message}\"");
            return null;
        }
    }

    // ── 준비 ─────────────────────────────────────────────────

    /// <summary>이번 프레임에 보일 것을 칸에 그린다. 월드 타깃을 걸기 전에 부른다.</summary>
    public void Prepare(GraphicsDevice device, WorldFrame f, FxSystem fx, float alpha, int scale)
    {
        double now = (f.StageTick + alpha) * World.Dt;
        if (!ReferenceEquals(_world, f.World) || now < _last - .25) Enter(f.World);
        _last = now;
        _pieces.Clear();
        _steps.Clear();
        if (_life is not null) _life.Visible = false;
        var self = Living(f.World);
        if (_failed || _stills.Count == 0 && self is null && _life is null) return;
        if (!Ready(device, f, self is not null)) return;
        if (_scale != scale) Resize(scale);

        Follow(f, fx, self);
        Spring(f, fx);
        foreach (var still in _stills) Stand(device, f, still);
        Dropped(device, f);
        if (_spots.Count > 0) DrawSpots(device, f, alpha);
        if (_life is { } life) Show(device, f, life, alpha);
    }

    /// <summary>투구를 벗는 동작에서 시선과 빛이 기사에게 머무는 때(초). 다시 맞기 시작할 무렵이다.</summary>
    internal const float Revealed = GateKnightBody.BurstAt + 1.35f;

    /// <summary>투구를 벗는 몸을 비춘다. 어두운 길가에서 벌어져도 무엇이 나왔는지 보인다. 터지기 전에는 찬빛이 차오르고, 터지면 핏빛이 번쩍였다 잦아든다.</summary>
    public static void AddLights(WorldFrame f, float alpha)
    {
        if (Living(f.World) is not { } e || GateKnight.Unhelming(e) is not (>= 0f and var t)) return;
        t += (alpha - 1f) * World.Dt;
        float past = t - GateKnightBody.BurstAt, left = 1f - GateKnightBody.Ease(Revealed, Revealed + .9f, t);
        float flash = past < 0f ? 0f : MathF.Exp(-3f * past), power = past < 0f ? .9f * GateKnightBody.Ease(.1f, 1.3f, t) : .5f + .7f * flash;
        // 이쪽을 보는 앞면이 밝도록 발 앞에서 비춘다
        var at = Vector2.Lerp(e.PrevPos, e.Pos, alpha) + new Vector2(0f, 26f);
        f.ShortLights.Add(new PointLight(at, 190f + 40f * flash, past < 0f ? new Rgb(170, 198, 250) : new Rgb(240, 104, 84), power * left, 62f));
    }

    private static Enemy? Living(World w)
    {
        foreach (var e in w.Enemies.Items)
            if (!e.Removed && !e.Dead && e.Def.Id == GateKnight.Id) return e;
        return null;
    }

    private void Enter(World world)
    {
        _world = world;
        _spots.Clear();
        _cue = -1;
        _life?.Plate?.Dispose();
        _life = null;
        _helmPlate?.Dispose();
        (_helm, _helmPiece, _helmPlate) = (null, null, null);
        foreach (var still in _stills)
        {
            still.Body?.Dispose();
            still.Sheath?.Dispose();
        }
        _stills.Clear();
        if (world.Road is { } road)
            foreach (var leg in road.Legs)
            {
                foreach (var folk in leg.Folk)
                    if (folk.Def.Statue) _stills.Add(new Still(folk.At, folk.Look, folk, _stills.Count));
                foreach (var (at, look) in leg.Statues) _stills.Add(new Still(at, look, null, _stills.Count));
            }
        if (_stills.Count > 0) return;
        _springs?.Dispose();
        _mound?.Dispose();
        _darkness?.Dispose();
        (_springs, _mound, _darkness) = (null, null, null);
    }

    // 석상이 있는 길에 들어서면 뒤에서 읽기 시작한다. 화면에 들어올 때까지 다 읽지 못했을 때만 기다린다.
    private bool Ready(GraphicsDevice device, WorldFrame f, bool alive)
    {
        if (_mesh is not null) return true;
        _reading ??= Task.Run(() =>
        {
            GateKnightBody.Warm();
            return GateKnightMesh.Read(_assets);
        });
        if (!_reading.IsCompleted && !alive && !_stills.Exists(s => f.View.Inflate(200).Contains(s.At))) return false;
        try
        {
            _mesh = new GateKnightMesh(device, _reading.GetAwaiter().GetResult());
            (_settled, _spare) = (_mesh.Weave(), _mesh.Weave());
            // 석상의 천은 굳기 전에 늘어져 있던 모양이다.
            Span<KnightBone> bones = stackalloc KnightBone[KnightBones.Count];
            GateKnightRig.Solve(GateKnightBody.Pose(KnightMove.Statue, 0f), bones, GateKnightBody.Drawing(KnightMove.Statue, 0f));
            KnightCloth.Bodies(bones, _capsules);
            foreach (var cloth in _settled)
                for (var i = 0; i < 160; i++) cloth.Step(bones, _capsules, Vector3.UnitY, Vector3.Zero, World.Dt);
            _log.Info($"KNIGHT mesh=on vertices={_mesh.Points} skin={_mesh.Skin.Width} cloths={_mesh.Cloths}");
            return true;
        }
        catch (Exception e)
        {
            _failed = true;
            _log.Info($"KNIGHT mesh=off reason=\"{e.Message}\"");
            return false;
        }
        finally
        {
            _reading = null;
        }
    }

    private void Resize(int scale)
    {
        _scale = scale;
        _springs?.Dispose();
        _helmPlate?.Dispose();
        _mound?.Dispose();
        (_springs, _helmPlate, _mound, _helmPiece) = (null, null, null, null);
        foreach (var still in _stills)
        {
            still.Body?.Dispose();
            still.Sheath?.Dispose();
            still.Body = still.Sheath = null;
        }
        if (_life is null) return;
        _life.Plate?.Dispose();
        (_life.Plate, _life.Hard) = (null, false);
    }

    // ── 움직임 ───────────────────────────────────────────────

    // 규칙의 상태를 틱마다 읽어 몸을 이어 간다.
    private void Follow(WorldFrame f, FxSystem fx, Enemy? self)
    {
        if (self is not null)
        {
            var folk = f.World.Road?.Of(self.Id);
            if (_life?.Key != self.Id.Key)
            {
                _life?.Plate?.Dispose();
                _life = new Life(_mesh!.Weave(), _mesh.Hand, self.Id.Key) { Look = Math.Max(0, _stills.FindIndex(s => s.Folk is not null && s.Folk == folk)) };
            }
            var action = self.Action;
            var move = action.Active ? (KnightMove)action.Stage : KnightMove.None;
            // 깨어나기 전의 한두 틱은 아직 석상이다.
            if (move == KnightMove.None && folk is { Woken: false } && _life.Now.Move is KnightMove.None or KnightMove.Statue && !_life.Set) move = KnightMove.Statue;
            var (encore, again) = action.Active && action.Sub == 1 ? GateKnightBody.Encore(move) : default;
            Scrape(fx, action, move, encore, again, self.Pos, f.StageTick);
            Advance(_life, new(self.Pos, GateKnightBody.Yaw(action.Active ? action.Dir : self.Facing), move, action.T, action.DashLength, GateKnight.Unhelmed(self), CryptCombatArt.Flinch(self, f.StageTick - 1), Ground(f.World.Hero.Pos - self.Pos), new(encore, action.T - again, Ground(action.Point))), f.StageTick);
            return;
        }
        for (var i = fx.CorpseCount - 1; i >= 0; i--)
        {
            ref readonly var c = ref fx.CorpseAt(i);
            if (c.Enemy.Id != GateKnight.Id) continue;
            _life ??= new Life(_mesh!.Weave(), _mesh.Hand, c.Id.Key) { Unhelmed = true };
            _life.Fallen = true;
            Advance(_life, new(c.Pos, GateKnightBody.Yaw(c.Facing), KnightMove.Die, (f.StageTick - c.Tick) * World.Dt, 1f, _life.Unhelmed, Watch: Ground(f.World.Hero.Pos - c.Pos)), f.StageTick);
            return;
        }
    }

    // 손톱이 바닥을 긁기 시작하면 그 길을 따라 잔돌이 밀려난다. 옆으로 쓸 때와 콤보 끝에 긁어 올릴 때가 같다.
    private void Scrape(FxSystem fx, in ActionState action, KnightMove move, KnightEncore encore, float again, Vector2 foot, int tick)
    {
        bool rakes = encore == KnightEncore.Rake;
        float from = rakes ? again : GateKnightBody.LashAt - .06f, span = rakes ? .115f : .19f;
        if (!rakes && move != KnightMove.Sweep || action.T < from)
        {
            _life!.Scraped = false;
            return;
        }
        if (_life!.Scraped) return;
        _life.Scraped = true;
        float turn = rakes ? GateKnightBody.RakeTurn(action.Point - foot, action.Dir) : 0f;
        var dir = action.Dir;
        var path = new (Vector2 Foot, Vector2 Dir, float Delay)[rakes ? 9 : 14];
        for (var k = 0; k < path.Length; k++)
        {
            float s = span * k / (path.Length - 1);
            var at = Nail(s);
            // 돌은 손톱 앞에서 밀려난다. 손톱 밑에서 튀면 손이 바닥을 스치기만 한 것처럼 보인다
            var push = Vector2.Normalize((Nail(s + .01f) - at) * new Vector2(1f, FacingMath.IsoYScale));
            path[k] = (at + push * new Vector2(9f, 4.5f), push, s);
        }
        fx.Scrapes.Enqueue(new(path, tick));

        Vector2 Nail(float s)
        {
            if (rakes)
            {
                var tip = GateKnightBody.Rake(s, turn);
                return foot + GateKnightBody.Floor(new(tip.X, tip.Y), dir);
            }
            var (az, far) = GateKnightBody.Lash(from + s);
            var at = GateKnightRig.Toward(az, 0f) * far;
            return foot + GateKnightBody.Floor(new(at.X, at.Y), dir);
        }
    }

    private void Advance(Life life, in Goal goal, int tick)
    {
        int steps = life.Tick < 0 ? 1 : Math.Clamp(tick - life.Tick, 0, 6);
        life.Tick = tick;
        if (life.Fallen && life.Now.Move == KnightMove.Die && life.Now.T > Hardened) return;
        var from = life.Now;
        bool same = life.Set && goal.Move == from.Move && goal.T >= from.T;
        for (var i = 1; i <= steps; i++)
        {
            float q = i / (float)steps;
            Step(life, !life.Set ? goal : goal with
            {
                At = Vector2.Lerp(from.At, goal.At, q),
                Yaw = from.Yaw + KnightGait.Wrap(goal.Yaw - from.Yaw) * q,
                T = same ? float.Lerp(from.T, goal.T, q) : MathF.Max(0f, goal.T - (steps - i) * World.Dt),
            });
        }
    }

    private void Step(Life life, in Goal goal)
    {
        const float dt = World.Dt;
        var was = life.Now;
        ref var now = ref life.Now;
        var ground = Ground(goal.At);
        bool acting = goal.Move != KnightMove.None;
        now = new Beat { At = goal.At, Yaw = goal.Yaw, Move = goal.Move, T = goal.T, Clock = was.Clock + dt };
        if (life.Set && was.Move != KnightMove.Statue && (goal.Move != was.Move || acting && goal.T < was.T))
        {
            // 하던 자세에서 이어 간다.
            (life.Held, life.Mix, life.Over) = (was.Stance, 1f, acting ? GateKnightBody.Settle : .35f);
            if (!acting) life.Gait.Stand(ground, goal.Yaw, was.Stance);
        }
        if (acting)
        {
            now.Stance = GateKnightBody.Pose(goal.Move, goal.T, goal.Stretch);
            now.Draw = GateKnightBody.Drawing(goal.Move, goal.T);
        }
        else
        {
            life.Gait.Step(dt, ground, goal.Yaw);
            now.Stance = life.Gait.Pose();
        }
        if (life.Mix > 0f)
        {
            life.Mix = MathF.Max(0f, life.Mix - dt / life.Over);
            now.Stance = Blend(now.Stance, life.Held, life.Mix, acting);
        }
        if (goal.Flinch != default && goal.Move is not (KnightMove.Statue or KnightMove.Wake or KnightMove.Unhelm or KnightMove.Die))
            GateKnightBody.Jolt(ref now.Stance, goal.Flinch, goal.Yaw, acting);
        GateKnightBody.Heave(ref now.Stance, goal.Encore, goal.Encore.At - ground, goal.Yaw);
        now.Off = goal.Move == KnightMove.Unhelm ? goal.T >= GateKnightBody.BurstAt : goal.Unhelmed;
        life.Unhelmed = now.Off;
        now.Shed = now.Off && was.Off ? was.Shed : goal.Yaw;
        // 구르다 멎은 투구는 그 자리에 남는다
        if (was.Move == KnightMove.Unhelm && was.Off && goal.Move != KnightMove.Unhelm) _helm = (was.At, was.Shed);
        life.Age = now.Off ? goal.Move == KnightMove.Unhelm ? goal.T - GateKnightBody.BurstAt : life.Age + dt : 0f;

        Span<KnightBone> bones = stackalloc KnightBone[KnightBones.Count];
        var root = KnightBone.Move(new(ground, 0f)) * KnightBone.Yaw(goal.Yaw);
        Pose(now, root, bones);
        Scrape(life, bones[KnightBones.Sword].T, now);
        Tread(life, now);
        if (!life.Set)
        {
            life.Was = now;
            life.Set = true;
            for (var k = 0; k < life.Cloths.Length; k++)
                if (goal.Move is KnightMove.Statue or KnightMove.Wake) life.Cloths[k].Take(_settled![k], root);
                else life.Cloths[k].Hang(bones);
        }
        else life.Was = was;
        KnightCloth.Bodies(bones, _capsules);
        // 돌이 벗겨지는 동안에는 천도 아직 굳어 있다. 죽어서 돌이 되면 다시 멎는다.
        float heavy = goal.Move switch
        {
            KnightMove.Statue => 1f,
            KnightMove.Wake => 1f - GateKnightBody.Ease(.6f, 1.9f, goal.T),
            KnightMove.Die => GateKnightBody.Ease(Harden, Hardened, goal.T),
            _ => 0f,
        };
        var wind = new Vector3(4f * MathF.Sin(now.Clock * 1.7f), 3f + 3f * MathF.Sin(now.Clock * 2.3f + 1f), 0f) * (1f - heavy);
        if (heavy < 1f)
            foreach (var cloth in life.Cloths) cloth.Step(bones, _capsules, root.Y, wind, dt, heavy);
        if (now.Off) life.Arm.Step(bones, ground, goal.Yaw, goal.Watch, goal.Move, goal.T, goal.Stretch, life.Age, now.Clock, dt, goal.Encore);
        else life.Arm.Hide();
    }

    // 들렸던 발이 땅에 닿은 때를 적는다. 몸이 뒤집히는 공중제비는 내려찍는 소리가 대신한다.
    private void Tread(Life life, in Beat now)
    {
        bool aloft = now.Stance[KnightStance.Fl] != 0f || now.Move is KnightMove.Statue or KnightMove.Die;
        for (var side = 0; side < 2; side++)
        {
            float z = now.Stance[side == 0 ? KnightStance.Rz : KnightStance.Lz];
            if (aloft) life.Lifted[side] = false;
            else if (z > .28f) life.Lifted[side] = true;
            else if (z < .05f && life.Lifted[side])
            {
                life.Lifted[side] = false;
                _steps.Add(now.At);
            }
        }
    }

    // 칼끝이 땅에 닿은 채 빠르게 끌리면 뒤로 불티가 튄다.
    private static void Scrape(Life life, Vector3 tip, in Beat now)
    {
        var at = new Vector2(tip.X, -tip.Y / FacingMath.IsoYScale) * Unit;
        var go = (at - life.Tip) / World.Dt;
        life.Tip = at;
        float speed = new Vector2(go.X, go.Y * FacingMath.IsoYScale).Length();
        if (!life.Set || tip.Z > .9f || speed is < 90f or > 2400f || now.Move is KnightMove.Statue or KnightMove.Wake or KnightMove.Die) return;
        for (uint n = 0; n < 3; n++)
        {
            uint key = StableHash.Of(life.Key, (uint)life.NextSpark, n);
            float R(uint salt) => StableHash.ToUnit(StableHash.Of(key, salt));
            if (R(0) > speed / 260f) continue;
            // 칼이 온 쪽으로 낮게 흩어진다.
            life.Sparks[life.NextSpark++ % life.Sparks.Length] = new Spark
            {
                At = at - go * (World.Dt * R(1)),
                Go = -go * (.05f + .30f * R(2)) + new Vector2((R(3) - .5f) * 150f, -(30f + 150f * R(4) * R(5))),
                Born = now.Clock - World.Dt * R(1), Life = .12f + .34f * R(6) * R(7), Width = .7f + .8f * R(8),
            };
        }
    }

    /// <summary>날리는 불티를 궤적 그림에 얹는다.</summary>
    internal void AddSparks(Enemy e, KnightSlash slash, float alpha, float interpolation)
    {
        if (_life is not { } life || life.Key != e.Id.Key) return;
        float clock = life.Now.Clock - (1f - interpolation) * World.Dt;
        foreach (ref readonly var s in life.Sparks.AsSpan())
        {
            float age = clock - s.Born;
            if (s.Life <= 0f || age < 0f || age >= s.Life) continue;
            var now = s.Go + new Vector2(0f, 330f * age);
            slash.Fleck(s.At + s.Go * age + new Vector2(0f, 165f * age * age), now * .03f + Vector2.Normalize(now + new Vector2(1e-3f, 0f)) * 1.4f,
                s.Width, alpha * MathF.Sqrt(1f - age / s.Life) * 1.5f, 6f);
        }
    }

    // 몸은 부드럽게, 발은 오른발부터 하나씩 살짝 들어 옮긴다. 걷기로 돌아올 때는 디딘 발을 걸음이 이미 이어받았으므로 발목만 편다.
    private static KnightStance Blend(in KnightStance to, in KnightStance from, float mix, bool acting)
    {
        float w = GateKnightBody.Ease(0f, 1f, mix);
        var s = KnightStance.Mix(to, from, w);
        for (var side = 0; side < 2; side++)
        {
            int f = side == 0 ? KnightStance.Rx : KnightStance.Lx;
            if (!acting)
            {
                for (var k = 0; k < 4; k++) s[f + k] = to[f + k];
                continue;
            }
            float p = Math.Clamp((1f - mix) * 2f - side, 0f, 1f), left = 1f - GateKnightBody.Ease(0f, 1f, p);
            for (var k = 0; k < 5; k++) s[f + k] = to[f + k] + (from[f + k] - to[f + k]) * left;
            float far = new Vector2(from[f] - to[f], from[f + 1] - to[f + 1]).Length();
            s[f + 2] += MathF.Sin(p * MathF.PI) * MathF.Min(.6f, far * .4f);
        }
        return s;
    }

    private static float Dry(in Beat b) => b.Move == KnightMove.Die ? GateKnightBody.Ease(.7f, 3.2f, b.T) : 0f;
    private static float Stony(in Beat b) => b.Move switch
    {
        KnightMove.Statue => 1f,
        KnightMove.Wake => 1f - Math.Clamp((b.T - Shed) / (Bare - Shed), 0f, 1f),
        KnightMove.Die => Math.Clamp((b.T - Harden) / (Hardened - Harden), 0f, 1f),
        _ => 0f,
    };

    private static void Pose(in Beat b, in KnightBone root, Span<KnightBone> bones)
    {
        GateKnightRig.Solve(b.Stance, bones, b.Draw);
        foreach (ref var bone in bones) bone = root * bone;
        ref var helm = ref bones[KnightBones.Helm];
        if (b.Off) helm = KnightBone.Move(new(0f, 0f, -90f));
        else if (b.Move == KnightMove.Unhelm) helm = KnightHelm.Knocked(helm, b.T);
    }

    /// <summary>두 틱 사이의 몸.</summary>
    private static Beat Between(in Beat a, in Beat b, float t)
    {
        var o = b;
        o.At = Vector2.Lerp(a.At, b.At, t);
        o.Yaw = a.Yaw + KnightGait.Wrap(b.Yaw - a.Yaw) * t;
        o.Clock = float.Lerp(a.Clock, b.Clock, t);
        o.Stance = KnightStance.Mix(a.Stance, b.Stance, t);
        if (a.Move == b.Move && a.T <= b.T) o.T = float.Lerp(a.T, b.T, t);
        if (a.Draw is { } p && b.Draw is { } q)
            o.Draw = new(float.Lerp(p.Plant, q.Plant, t), q.Planted, float.Lerp(p.Along, q.Along, t), float.Lerp(p.Height, q.Height, t), float.Lerp(p.Join, q.Join, t));
        return o;
    }

    /// <summary>월드 px → 땅에 붙은 모형 자리.</summary>
    private static Vector2 Ground(Vector2 at) => new(at.X / Unit, -at.Y * FacingMath.IsoYScale / Unit);

    // 땅이 들썩이는 자리와 솟는 손
    private void Spring(WorldFrame f, FxSystem fx)
    {
        foreach (var cue in fx.KnightCues)
        {
            if (cue.Tick <= _cue) continue;
            if (cue.Kind == CueKind.KnightSwell) _spots.Add(new Spot(_mesh!.Hand, cue.Pos, cue.Tick, StableHash.Of((uint)cue.Tick, (uint)(int)cue.Pos.X)));
            else if (cue.Kind == CueKind.KnightSpike && _spots.FindLast(s => s.Spike < 0) is { } spot) spot.Spike = cue.Tick;
        }
        foreach (var cue in fx.KnightCues) _cue = Math.Max(_cue, cue.Tick);
        _spots.RemoveAll(s => s.Spike >= 0 ? f.StageTick - s.Spike > 80 : f.StageTick - s.Swell > 45);
        while (_spots.Count > Spots) _spots.RemoveAt(0);
        foreach (var spot in _spots)
            for (; spot.Tick < f.StageTick; spot.Tick++) spot.Body.Step(spot.Time(spot.Tick + 1), World.Dt);
    }

    // ── 그리기 ───────────────────────────────────────────────

    private static bool Seen(WorldFrame f, Vector2 at, Frame frame) =>
        at.X + frame.Width - frame.FootX > f.View.X0 && at.X - frame.FootX < f.View.X1 && at.Y + frame.Height - frame.FootY > f.View.Y0 && at.Y - frame.FootY < f.View.Y1;

    // 석상과 칼집은 처음 보일 때 한 번 그려 두고 계속 쓴다.
    private void Stand(GraphicsDevice device, WorldFrame f, Still still)
    {
        var folk = still.Folk;
        if (!Seen(f, still.At, Standing)) return;
        Span<KnightBone> bones = stackalloc KnightBone[KnightBones.Count];
        var root = KnightBone.Yaw(GateKnightBody.Yaw(still.Look));
        if (folk is null || folk.Stone)
        {
            if (still.Body is null)
            {
                still.Body = new Plate(device, Standing, _scale);
                GateKnightRig.Solve(GateKnightBody.Pose(KnightMove.Statue, 0f), bones, GateKnightBody.Drawing(KnightMove.Statue, 0f));
                foreach (ref var bone in bones) bone = root * bone;
                Measure();
                for (var k = 0; k < _spare!.Length; k++)
                {
                    _spare[k].Take(_settled![k], root);
                    Cover(_mesh!.Drape(k, _spare[k], 1f, Vector3.Zero));
                }
                Send(bones, nape: true, sheath: true);
                Shadow(device, body: true, nape: true, sheath: true, cloth: true, null);
                still.Body.Begin(device);
                _frame.SetValue(Where(Standing));
                Solids(device, new XnaVector4(1f, 1f, still.Seed * 3.7f, 0f), 0f, body: true, nape: true, sheath: true, cloth: true);
                still.BodyPiece = Cut(still.Body, 0, still.At, caster: true) with { Feet = Contacts(bones) };
            }
            _pieces.Add(still.BodyPiece);
            return;
        }
        // 땅에 꽂고 간 칼집
        if (!folk.Woken && _life is { Set: true, Now: { Move: KnightMove.Statue or KnightMove.Wake, Draw: not { Planted: true } } and { T: < GateKnightBody.DrawAt } }) return;
        if (still.Sheath is null)
        {
            still.Sheath = new Plate(device, Standing, _scale);
            bones.Fill(KnightBone.Move(new(0f, 0f, -90f)));
            bones[KnightBones.Sheath] = root * GateKnightRig.SheathBone;
            Measure();
            Cover(_mesh!.Boxes[KnightBones.Sheath], bones[KnightBones.Sheath]);
            Rows(bones);
            Shadow(device, body: false, nape: false, sheath: true, cloth: false, null);
            still.Sheath.Begin(device);
            _frame.SetValue(Where(Standing));
            Solids(device, new XnaVector4(0f, 1f, still.Seed * 3.7f, 0f), 0f, body: false, nape: false, sheath: true, cloth: false);
            still.SheathPiece = Cut(still.Sheath, 0, still.At, caster: true);
        }
        // 칼집은 기사가 서 있던 자리보다 조금 앞에 꽂혀 있다. 그 앞뒤로 지나갈 때 가림 순서가 맞게 바닥 자리를 옮긴다.
        var foot = GateKnightBody.Floor(GateKnightRig.SheathAt, still.Look);
        var box = still.SheathPiece.Box;
        _pieces.Add(still.SheathPiece with { At = still.At + foot, Box = new(box.X0 - foot.X, box.Y0 - foot.Y, box.X1 - foot.X, box.Y1 - foot.Y) });
    }

    // 벗겨져 땅에 남은 투구. 멎은 뒤로는 움직이지 않으므로 한 번만 그린다.
    private void Dropped(GraphicsDevice device, WorldFrame f)
    {
        if (_helm is not { } helm) return;
        var rest = KnightHelm.At(KnightHelm.Still, helm.Yaw);
        var at = rest.T;
        var foot = helm.At + GateKnightBody.Floor(new(at.X, at.Y), GateKnightBody.Look(helm.Yaw));
        if (!Seen(f, foot, Springing)) return;
        if (_helmPiece is null)
        {
            _helmPlate ??= new Plate(device, Springing, _scale);
            var bone = KnightBone.Yaw(helm.Yaw) * KnightBone.Move(new(-at.X, -at.Y, 0f)) * rest;
            Measure();
            Lit(device);
            Loose(device, bone, "ArmDepth");
            _helmPlate.Begin(device);
            _frame.SetValue(Where(Springing));
            device.RasterizerState = _outside;
            Loose(device, bone, "Arm");
            _helmPiece = Cut(_helmPlate, 0, foot, caster: true);
        }
        _pieces.Add(_helmPiece.Value);
    }

    private void Show(GraphicsDevice device, WorldFrame f, Life life, float alpha)
    {
        var body = Between(life.Was, life.Now, alpha);
        life.Visible = true;
        if (life is { Hard: true, Plate: not null })
        {
            _pieces.Add(life.Shown);
            return;
        }
        if (!Seen(f, body.At, Fighting))
        {
            life.Visible = false;
            return;
        }
        life.Plate ??= new Plate(device, Fighting, _scale);
        Span<KnightBone> bones = stackalloc KnightBone[KnightBones.Count];
        Pose(body, KnightBone.Yaw(body.Yaw), bones);
        var origin = new Vector3(Ground(body.At), 0f);
        bool sheath = body.Draw is { Planted: false };
        Measure();
        for (var k = 0; k < life.Cloths.Length; k++) Cover(_mesh!.Drape(k, life.Cloths[k], alpha, origin));
        Send(bones, nape: !body.Off, sheath);
        var limbs = body.Off ? life : null;
        KnightBone? loose = body.Off && body.Move == KnightMove.Unhelm ? KnightBone.Yaw(body.Shed) * KnightHelm.At(body.T, body.Shed) : null;     // 떨어지는 투구
        Shadow(device, body: true, nape: !body.Off, sheath, cloth: true, limbs, alpha, origin);
        if (loose is { } shaded) Loose(device, shaded, "ArmDepth");
        life.Plate.Begin(device);
        _frame.SetValue(Where(Fighting));
        if (limbs is not null) Rows(bones);       // 그림자를 그리며 팔의 뼈로 덮였다
        float dry = Dry(body), stone = Stony(body);
        Solids(device, new XnaVector4(stone, 1f, life.Look * 3.7f, dry), body.Clock, body: true, nape: !body.Off, sheath, cloth: true);
        if (limbs is not null)
        {
            device.RasterizerState = _outside;
            Reach(device, life.Arm, alpha, origin, "Arm", new XnaVector4(stone, Buried(body), life.Look * 3.7f, dry));
        }
        life.Hand = limbs is not null ? Palm(life.Arm, alpha, origin) : null;
        if (loose is { } falling) Loose(device, falling, "Arm");
        if (body.Move == KnightMove.Wake) Chips(device, body.T, life.Key);
        life.Shown = Cut(life.Plate, 0, body.At, caster: true) with
        {
            Feet = body.Move == KnightMove.Die || body.Stance[KnightStance.Fl] != 0f ? null : Contacts(bones), Reach = true
        };
        if (body.Move == KnightMove.Burrow && body.Off) Mound(device, life, body, bones, alpha, origin);
        if (body.Move != KnightMove.Die) return;
        _pieces.Add(life.Shown);
        life.Hard = life.Now.T > Hardened;       // 다 굳었다. 다시 그리지 않는다
    }

    // 벗겨진 돌이 몸에서 떨어져 튀고, 잠시 뒤 발치에서 사그라든다.
    private void Chips(GraphicsDevice device, float t, uint key)
    {
        const float fall = 70f;
        Span<KnightBone> bones = stackalloc KnightBone[KnightBones.Count];
        for (var set = 0; set < 4; set++)
        {
            bones.Fill(KnightBone.Move(new(0f, 0f, -90f)));
            var any = false;
            for (var j = 0; j < KnightSpikes.Stones; j++)
            {
                uint k = StableHash.Of(key, (uint)(set * KnightSpikes.Stones + j));
                float R(uint salt) => StableHash.ToUnit(StableHash.Of(k, salt));
                float start = Shed + .1f + (Bare - Shed) * R(1), age = t - start, high = 1f + 12f * Math.Clamp(1f - (start - Shed) / (Bare - Shed) + .5f * (R(2) - .5f), .05f, 1f);
                if (age <= 0f) continue;
                float down = MathF.Sqrt(2f * high / fall), hop = 2.2f + 2f * R(3), again = 2f * hop / fall * 1.6f, a = MathF.Tau * R(4), out1 = 1.3f + 1.5f * R(5), drift = 1.2f + 3f * R(6);
                float z = age < down ? high - fall * .5f * age * age : age < down + again ? hop * (age - down) * 2.2f - fall * .5f * (age - down) * (age - down) : 0f;
                float moved = MathF.Min(age, down + again) * drift, size = (.10f + .26f * R(7) * R(8)) * (1f - GateKnightBody.Ease(3.2f, 4.2f, t));
                if (size < .02f) continue;
                any = true;
                float spin = MathF.Min(age, down + again) * (300f + 500f * R(9));
                bones[j] = KnightBone.Move(new(MathF.Sin(a) * (out1 + moved), -MathF.Cos(a) * (out1 + moved), MathF.Max(size * .3f, z))) * KnightBone.Euler(spin, 60f * R(10), spin * .6f) * KnightBone.Scale(size);
            }
            if (any) Stones(device, bones, 1f);
        }
    }

    // 손목을 묻은 흙의 높이. 그 밑은 그리지 않아야 대상 표시의 붉은 선이 땅속 손까지 두르지 않는다.
    private static float Buried(in Beat body) => body.Move == KnightMove.Burrow ? .26f * GateKnightBody.Ease(.90f, 1f, body.T) * (1f - GateKnightBody.Ease(3.22f, 3.32f, body.T)) : 0f;

    // 손목을 박은 자리에 밀려 올라온 흙과 돌. 쇠고랑의 밑을 덮는다.
    // 몸과 한 칸에 그리면 보스의 테두리빛이 흙까지 두르므로 따로 그리고, 그 앞을 가리는 몸은 깊이만 남겨 파낸다.
    private void Mound(GraphicsDevice device, Life life, in Beat body, ReadOnlySpan<KnightBone> pose, float alpha, Vector3 origin)
    {
        var foot = GateKnightBody.Floor(new(KnightArm.Planted.X, -KnightArm.Planted.Y), GateKnightBody.Look(body.Yaw));
        int x = (int)foot.X, y = (int)foot.Y;
        _mound ??= new Plate(device, Heaped, _scale);
        _mound.Frame = Heaped with { FootX = Heaped.FootX - x, FootY = Heaped.FootY - y };
        _mound.Begin(device);
        _frame.SetValue(Where(_mound.Frame));
        Rows(pose);
        Solids(device, default, body.Clock, body: true, nape: false, sheath: false, cloth: true, _mute);
        device.RasterizerState = _outside;
        Reach(device, life.Arm, alpha, origin, "Arm", new XnaVector4(0f, Buried(body), 0f, 0f));
        device.BlendState = BlendState.Opaque;
        Measure();
        Span<KnightBone> bones = stackalloc KnightBone[KnightBones.Count];
        var at = KnightBone.Yaw(body.Yaw) * KnightBone.Move(new(KnightArm.Planted.X, -KnightArm.Planted.Y, 0f));
        for (var set = 0; set < KnightMound.Sets; set++)
        {
            for (var j = 0; j < KnightSpikes.Stones; j++)
            {
                bones[j] = at * KnightMound.Stone(set, j, body.T, life.Key);
                Cover(bones[j].T, 1.1f * bones[j].X.Length());
            }
            if (set == 0) Stones(device, bones, -.6f);
            else Stones(device, bones, .9f, 1f);
        }
        // 기사가 등을 보여 손이 몸 뒤에 있을 때도 몸 다음에 그린다. RimLight.fx 는 2px 넘게 앞선 것만 가린다
        var off = new Vector2(x, Math.Max(y, 4));
        var piece = Cut(_mound, 0, body.At + off, caster: false);
        _pieces.Add(piece with { Box = new(piece.Box.X0 - off.X, piece.Box.Y0 - off.Y, piece.Box.X1 - off.X, piece.Box.Y1 - off.Y) });
    }

    private void DrawSpots(GraphicsDevice device, WorldFrame f, float alpha)
    {
        _springs ??= new Plate(device, Springing, _scale, Spots);
        Lit(device);
        _springs.Begin(device);
        _frame.SetValue(Where(Springing));
        Span<KnightBone> stones = stackalloc KnightBone[KnightBones.Count];
        for (var i = 0; i < _spots.Count; i++)
        {
            var spot = _spots[i];
            if (!Seen(f, spot.At, Springing)) continue;
            _springs.Cell(device, i);
            float t = spot.Time(spot.Tick - 1 + alpha);
            for (var j = 0; j < KnightSpikes.Stones; j++) stones[j] = spot.Body.Stone(j, t);
            device.RasterizerState = RasterizerState.CullNone;
            // 손이 솟고 나면 돌은 금세 젖은 흙빛으로 가라앉는다. 갓 들린 채로 두면 다음에 들썩이는 자리와 섞인다
            float stale = GateKnightBody.Ease(.08f, .30f, t);
            Stones(device, stones, float.Lerp(1.4f, -.7f, stale), 1f - stale);
            device.RasterizerState = _outside;
            Reach(device, spot.Body.Arm, alpha, Vector3.Zero, "Arm", default);
            Measure();
            (_low, _high) = (new(-Springing.FootX, -Springing.FootY), new(Springing.Width - Springing.FootX, Springing.Height - Springing.FootY));
            // 그 자리에 선 상대의 다리보다 앞에 그린다. 들린 돌의 안쪽 틈은 발처럼 바닥을 눌러 어둡게 한다
            float gap = KnightSpikes.Gap(t);
            _pieces.Add(Cut(_springs, i, spot.At + new Vector2(0f, 3f), caster: spot.Spike >= 0) with { Feet = new(new(new(-13f, -3f), gap), new(new(13f, -3f), gap)) });
        }
    }

    private static XnaVector4 Where(Frame f) => new(f.FootX, f.FootY, f.Width, f.Height);

    // 해에서 본 깊이. 그림자가 지지 않는 칸은 비워 둔 채 쓴다.
    private void Lit(GraphicsDevice device)
    {
        _darkness ??= new RenderTarget2D(device, Dark, Dark, false, SurfaceFormat.Single, DepthFormat.Depth24, 0, RenderTargetUsage.DiscardContents);
        device.SetRenderTarget(_darkness);
        device.Clear(Color.White);
        device.BlendState = BlendState.Opaque;
        device.DepthStencilState = DepthStencilState.Default;
        device.RasterizerState = RasterizerState.CullNone;
        _shade.SetValue(new XnaVector4(1f / Dark, .0016f, 0f, 0f));
        _fx.Parameters["Skin"].SetValue(_mesh!.Skin);
        _fx.Parameters["Shape"].SetValue(_mesh.Shape);
        _dark.SetValue(_darkness);
    }

    private void Shadow(GraphicsDevice device, bool body, bool nape, bool sheath, bool cloth, Life? limbs, float alpha = 1f, Vector3 origin = default)
    {
        Lit(device);
        Use("BodyDepth");
        if (body) _mesh!.DrawBody(device, nape, sheath);
        else if (sheath) _mesh!.DrawSheath(device);
        if (cloth)
        {
            Use("ClothDepth");
            for (var k = 0; k < _mesh!.Cloths; k++) _mesh.DrawCloth(device, k);
        }
        if (limbs is null) return;
        Reach(device, limbs.Arm, alpha, origin, "ArmDepth", default);
    }

    // 바깥 면을 그린 뒤, 벌어진 갑옷 틈과 천 뒤로 보이는 안쪽 면을 어둡게 그린다.
    private void Solids(GraphicsDevice device, XnaVector4 stone, float clock, bool body, bool nape, bool sheath, bool cloth, BlendState? blend = null)
    {
        device.BlendState = blend ?? BlendState.Opaque;
        device.DepthStencilState = DepthStencilState.Default;
        _stone.SetValue(stone);
        for (var side = 1; side >= -1; side -= 2)
        {
            device.RasterizerState = side > 0 ? _outside : _inside;
            _unit.SetValue(new XnaVector4(Unit, clock, side, 0f));
            Use("Body");
            if (body) _mesh!.DrawBody(device, nape, sheath);
            else if (sheath) _mesh!.DrawSheath(device);
            if (!cloth) continue;
            Use("Cloth");
            for (var k = 0; k < _mesh!.Cloths; k++) _mesh.DrawCloth(device, k);
        }
    }

    // 목에서 나온 팔
    private void Reach(GraphicsDevice device, KnightArm arm, float mix, Vector3 origin, string technique, XnaVector4 stone)
    {
        if (!arm.Shown) return;
        Span<KnightBone> bones = stackalloc KnightBone[KnightBones.Count];
        arm.Show(mix, origin, bones);
        float cut = arm.Cut(mix);
        for (var k = 0; k < KnightArm.Bones; k++)
        {
            var (low, high) = _mesh!.ArmBoxes[k];
            if (k < KnightArm.Palm) low.X = MathF.Max(low.X, cut);
            Cover((low, high), bones[k]);
        }
        Rows(bones);
        _unit.SetValue(new XnaVector4(Unit, 0f, 1f, cut));
        _stone.SetValue(stone);
        Use(technique);
        _mesh!.DrawArm(device);
    }

    // 손만 차지하는 자리
    private RectF Palm(KnightArm arm, float mix, Vector3 origin)
    {
        Span<KnightBone> bones = stackalloc KnightBone[KnightBones.Count];
        arm.Show(mix, origin, bones);
        var whole = (_low, _high);
        Measure();
        for (var k = KnightArm.Palm; k < KnightArm.Link; k++) Cover(_mesh!.ArmBoxes[k], bones[k]);
        var box = new RectF(_low.X, _low.Y, _high.X, _high.Y);
        (_low, _high) = whole;
        return box;
    }

    // 벗겨져 나간 투구
    private void Loose(GraphicsDevice device, in KnightBone bone, string technique)
    {
        Cover(_mesh!.HelmBox, bone);
        Rows([bone]);
        _unit.SetValue(new XnaVector4(Unit, 0f, 1f, -90f));
        _stone.SetValue(XnaVector4.Zero);
        Use(technique);
        _mesh.DrawHelm(device);
    }

    private void Stones(GraphicsDevice device, ReadOnlySpan<KnightBone> bones, float pale, float torn = 0f)
    {
        Rows(bones);
        _unit.SetValue(new XnaVector4(Unit, 0f, 1f, 0f));
        _stone.SetValue(new XnaVector4(pale, torn, 0f, 0f));
        Use("Rock");
        _mesh!.DrawStones(device);
    }

    private void Use(string technique)
    {
        _fx.CurrentTechnique = _fx.Techniques[technique];
        _fx.CurrentTechnique.Passes[0].Apply();
    }

    private void Send(ReadOnlySpan<KnightBone> bones, bool nape, bool sheath)
    {
        Rows(bones);
        for (var k = 0; k < bones.Length; k++)
            if (k != KnightBones.Sheath || sheath) Cover(_mesh!.Boxes[k], bones[k]);
    }

    private void Rows(ReadOnlySpan<KnightBone> bones)
    {
        for (var k = 0; k < bones.Length; k++)
        {
            ref readonly var b = ref bones[k];
            _boneRows[k * 3] = new(b.X.X, b.Y.X, b.Z.X, b.T.X);
            _boneRows[k * 3 + 1] = new(b.X.Y, b.Y.Y, b.Z.Y, b.T.Y);
            _boneRows[k * 3 + 2] = new(b.X.Z, b.Y.Z, b.Z.Z, b.T.Z);
        }
        _bones.SetValue(_boneRows);
    }

    // ── 칸에서 차지하는 자리 ─────────────────────────────────

    private void Measure() => (_low, _high) = (new(float.MaxValue), new(float.MinValue));

    private void Cover(Vector3 p, float around)
    {
        var at = new Vector2(p.X, -(p.Y * .5f + p.Z * .8660254f)) * Unit;
        _low = Vector2.Min(_low, at - new Vector2(around * Unit));
        _high = Vector2.Max(_high, at + new Vector2(around * Unit));
    }

    private void Cover(in (Vector3 Low, Vector3 High) box, in KnightBone bone)
    {
        if (box.Low.X > box.High.X) return;
        for (var c = 0; c < 8; c++)
            Cover(bone.At(new((c & 1) == 0 ? box.Low.X : box.High.X, (c & 2) == 0 ? box.Low.Y : box.High.Y, (c & 4) == 0 ? box.Low.Z : box.High.Z)), 0f);
    }

    private void Cover(ReadOnlySpan<KnightFold> folds)
    {
        foreach (ref readonly var fold in folds) Cover(fold.At, 0f);
    }

    private Piece Cut(Plate plate, int cell, Vector2 at, bool caster)
    {
        var f = plate.Frame;
        int s = plate.Scale, w = f.Width * s, h = f.Height * s;
        int x0 = Math.Clamp((int)MathF.Floor((_low.X + f.FootX) * s) - 2, 0, w - 1), x1 = Math.Clamp((int)MathF.Ceiling((_high.X + f.FootX) * s) + 2, x0 + 1, w);
        int y0 = Math.Clamp((int)MathF.Floor((_low.Y + f.FootY) * s) - 2, 0, h - 1), y1 = Math.Clamp((int)MathF.Ceiling((_high.Y + f.FootY) * s) + 2, y0 + 1, h);
        return new(plate.Color, plate.Relief, new Rectangle(cell * w + x0, y0, x1 - x0, y1 - y0),
            new RectF(x0 / (float)s - f.FootX, y0 / (float)s - f.FootY, x1 / (float)s - f.FootX, y1 / (float)s - f.FootY), at, caster);
    }

    // ── 끼워 넣기 ────────────────────────────────────────────

    /// <summary>석상, 꽂힌 칼집, 솟는 손, 벗겨진 투구, 무릎 꿇고 굳은 몸. 발 자리로 가림 순서를 정해 유닛처럼 그린다.</summary>
    public List<Piece> Pieces => _pieces;
    /// <summary>이번 프레임에 디딘 발의 자리. 발소리를 낸다.</summary>
    public IReadOnlyList<Vector2> Steps => _steps;

    /// <summary>이 시체를 여기서 그리는가.</summary>
    public bool Keeps(in CorpseSpawned c) => _life is { Fallen: true } && c.Enemy.Id == GateKnight.Id;

    /// <summary>싸우는 기사의 그림을 이번 프레임에 그린 칸으로 바꾼다.</summary>
    public bool Apply(Enemy e, Vector2 foot, ref Texture2D tex, ref RectI src, ref RectF dest, out Texture2D? relief, out Soles? feet)
    {
        relief = null;
        feet = null;
        if (_life is not { Visible: true, Fallen: false } life || life.Key != e.Id.Key) return false;
        feet = life.Shown.Feet;
        var s = life.Shown.Source;
        (tex, relief, src, dest) = (life.Shown.Color, life.Shown.Relief, new RectI(s.X, s.Y, s.Right, s.Bottom), life.Shown.Dest(foot));
        return true;
    }

    /// <summary>싸우는 기사의 목에서 나온 손의 자리. 기사의 발이 <paramref name="foot"/> 일 때다. 손이 없으면 없음.</summary>
    public RectF? Hand(Vector2 foot) => _life is { Visible: true, Fallen: false, Hand: { } h } ? new(foot.X + h.X0, foot.Y + h.Y0, foot.X + h.X1, foot.Y + h.Y1) : null;

    public void Dispose()
    {
        _springs?.Dispose();
        _helmPlate?.Dispose();
        _mound?.Dispose();
        _mute.Dispose();
        _darkness?.Dispose();
        _life?.Plate?.Dispose();
        foreach (var still in _stills)
        {
            still.Body?.Dispose();
            still.Sheath?.Dispose();
        }
        _mesh?.Dispose();
        _fx.Dispose();
    }
}
