using System.Text.Json;
using Microsoft.Xna.Framework.Graphics;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 벽도 천장도 없는 바깥 방(숲·섬)의 하늘: 방 메시 옆 <c>sky.json</c>(<c>tools/Room3D/wild.py</c> 가 씀). 없으면 납골당 같은 실내 방이다.
/// 달빛은 <see cref="Moonlight"/>, 절벽 아래의 원경은 <see cref="HdrScene"/>이 그린다.
/// </summary>
public sealed class RoomSky
{
    /// <summary>방에 놓인 등불 하나: 자리(Tx, Ty, 높이 — 하위 칸), 바닥 빛 반경(월드 px), 색, 세기, 일렁임.</summary>
    public readonly record struct Lamp(XnaVector3 At, float Radius, Rgb Color, float Power, float Flicker);

    /// <summary>화로의 불길: 숯 자리(Tx, Ty, 높이)와 크기(왕묘 화로 = 1), 아지랑이 배율. 빛은 <see cref="Lamps"/> 에 따로 둔다.</summary>
    public readonly record struct Fire(XnaVector3 At, float Size, float Haze = 1f);

    /// <summary>방에 함께 구워진 관 뚜껑 하나: 누운 자리와 머리 쪽, 게임에서 놓일 때의 머리 쪽(Tx, Ty). <see cref="LooseLid"/> 가 떼어 따로 움직인다.</summary>
    public sealed record LidMark(XnaVector3 At, Vector2 Head, Vector2 Rest);

    /// <summary>열리는 문(<c>SwingGate</c>): 문틈의 자리와 열리는 쪽(Tx, Ty), 두 문짝의 폭, 문턱의 단마다 앞 모서리(문틈에서 안쪽이 양)와 높이, 문 너머를 비추는 빛.</summary>
    public sealed record DoorMark(Vector2 At, Vector2 Into, float Width, IReadOnlyList<(float Edge, float Top)> Steps, IReadOnlyList<Lamp> Lamps);

    /// <summary>
    /// 고인 물의 그림(<c>water.png</c>). R = 깊이(128 이 물가이고 한 단계가 <see cref="Step"/> 칸), G = 물낯에 비치는 둘레의 밝기(하늘 = 1),
    /// B = 비치는 것까지의 거리(<see cref="Afar"/> 칸 = 1). 한 점은 바닥에서 <see cref="Texel"/> 칸.
    /// 웅덩이마다 왼쪽 위 자리(Tx, Ty)와 그림에서 잘라 쓸 네모를 둔다. <see cref="StillWater"/> 가 그린다.
    /// </summary>
    public sealed class WaterSheet
    {
        private readonly byte[] _level;
        public Texture2D Map { get; }
        public float Texel { get; }
        public float Step { get; }
        public float Afar { get; }
        public IReadOnlyList<(Vector2 At, Microsoft.Xna.Framework.Rectangle Cut)> Pools { get; }

        internal WaterSheet(Texture2D map, JsonElement note)
        {
            Map = map;
            Texel = note.GetProperty("texel").GetSingle();
            Step = note.GetProperty("depth").GetSingle();
            Afar = note.GetProperty("afar").GetSingle();
            Pools = [.. note.GetProperty("pools").EnumerateArray().Select(p =>
            {
                var (at, cut) = (p.GetProperty("at"), p.GetProperty("cut"));
                return (new Vector2(at[0].GetSingle(), at[1].GetSingle()), new Microsoft.Xna.Framework.Rectangle(cut[0].GetInt32(), cut[1].GetInt32(), cut[2].GetInt32(), cut[3].GetInt32()));
            })];
            var px = new Microsoft.Xna.Framework.Color[map.Width * map.Height];
            map.GetData(px);
            _level = Array.ConvertAll(px, c => c.R);
        }

        /// <summary>그림의 한 점의 깊이(칸). 음수는 물보다 높은 땅.</summary>
        public float DepthAt(int x, int y) => (_level[Math.Clamp(y, 0, Map.Height - 1) * Map.Width + Math.Clamp(x, 0, Map.Width - 1)] - 128) * Step;
    }

    /// <summary>거미줄 한 장: 윗실을 맨 두 자리(Tx, Ty, 높이)와 늘어진 크기의 배율(납골당 기둥 사이 = 1).</summary>
    internal readonly record struct WebMark(XnaVector3 A, XnaVector3 B, float Size);

    /// <summary>달이 있는 쪽(Tx, Ty, 위).</summary>
    public required XnaVector3 Moon { get; init; }
    public required XnaVector3 MoonColor { get; init; }
    /// <summary>하늘에서 고르게 내리는 빛과 아래에서 올라오는 반사광.</summary>
    public required XnaVector3 Fill { get; init; }
    public required XnaVector3 Under { get; init; }
    /// <summary>R = 가지 사이로 새는 달빛, G = 하늘빛, B = 줄기 그림자. 맵 가운데에서 <see cref="Span"/> 칸씩 덮는다.</summary>
    public required Texture2D Mask { get; init; }
    public required float Span { get; init; }
    /// <summary>가지 사이로 떨어지는 빛줄기의 세기(0 = 없음).</summary>
    public float Air { get; init; }
    /// <summary>바닥보다 낮은 면이 깊을수록 어두워지는 빠르기(구덩이 = 1, 아래가 트인 섬의 절벽은 거의 0).</summary>
    public float Sink { get; init; } = 1f;
    /// <summary>허공(메시가 없는 자리)에 그리는 은하수. 없으면 그대로 어둠이다.</summary>
    public StarSea? Stars { get; init; }
    /// <summary>절벽 아래의 숲과 호수. 지형이 없는 곳에만 보인다.</summary>
    public Texture2D? Valley { get; init; }
    public IReadOnlyList<Lamp> Lamps { get; init; } = [];
    public IReadOnlyList<Fire> Fires { get; init; } = [];
    public LidMark? Lid { get; init; }
    public DoorMark? Door { get; init; }
    public WaterSheet? Water { get; init; }
    /// <summary>등불과 촛불이 공기에 번지는 정도의 배율(<see cref="LightShafts"/>).</summary>
    public float Shafts { get; init; } = 1f;
    /// <summary>촛불 불꽃 크기의 배율. 사람 키에 견줘 불꽃이 크면 방이 모형처럼 보인다.</summary>
    public float Candle { get; init; } = 1f;
    /// <summary>비 온 뒤 포석에 고인 물의 양(0 = 마른 바닥). <c>RoomMesh.fx</c> 의 RainFilm 이 쓴다.</summary>
    public float Wet { get; init; }
    /// <summary>폐허의 홍예에 걸린 거미줄. <see cref="OssuaryDetails"/> 가 엮는다.</summary>
    internal IReadOnlyList<WebMark> Webs { get; init; } = [];
    /// <summary>높이 지도가 담는 가장 높은 곳(하위 칸). 층이 진 배경은 납골당 벽보다 높다.</summary>
    public float Top { get; init; } = RoomHeightMap.MaxZ;

    internal static RoomSky? Read(string file, Func<string, Texture2D?> texture)
    {
        if (!File.Exists(file)) return null;
        using var doc = JsonDocument.Parse(File.ReadAllText(file));
        var r = doc.RootElement;
        XnaVector3 Vec(string name) => r.TryGetProperty(name, out var a) ? new(a[0].GetSingle(), a[1].GetSingle(), a[2].GetSingle()) : default;
        float Num(string name) => r.TryGetProperty(name, out var v) ? v.GetSingle() : 0f;
        var mask = r.GetProperty("mask").GetString()!;
        static List<Lamp> ReadLamps(JsonElement owner)
        {
            var lamps = new List<Lamp>();
            if (owner.TryGetProperty("lamps", out var list))
                foreach (var l in list.EnumerateArray())
                {
                    var at = l.GetProperty("at");
                    var c = l.GetProperty("color");
                    lamps.Add(new Lamp(new(at[0].GetSingle(), at[1].GetSingle(), at[2].GetSingle()), l.GetProperty("radius").GetSingle(),
                        new Rgb(c[0].GetByte(), c[1].GetByte(), c[2].GetByte()), l.GetProperty("power").GetSingle(), l.GetProperty("flicker").GetSingle()));
                }
            return lamps;
        }
        var fires = new List<Fire>();
        if (r.TryGetProperty("fires", out var hearths))
            foreach (var h in hearths.EnumerateArray())
            {
                var at = h.GetProperty("at");
                fires.Add(new Fire(new(at[0].GetSingle(), at[1].GetSingle(), at[2].GetSingle()), h.GetProperty("size").GetSingle(),
                    h.TryGetProperty("haze", out var haze) ? haze.GetSingle() : 1f));
            }
        var webs = new List<WebMark>();
        if (r.TryGetProperty("webs", out var silk))
            foreach (var w in silk.EnumerateArray())
            {
                var (a, b) = (w.GetProperty("a"), w.GetProperty("b"));
                webs.Add(new WebMark(new(a[0].GetSingle(), a[1].GetSingle(), a[2].GetSingle()), new(b[0].GetSingle(), b[1].GetSingle(), b[2].GetSingle()), w.GetProperty("size").GetSingle()));
            }
        return new RoomSky
        {
            Moon = XnaVector3.Normalize(Vec("moon")), MoonColor = Vec("moon_color"), Fill = Vec("fill"), Under = Vec("under"),
            Mask = texture(mask) ?? throw new FileNotFoundException($"달빛 그림이 없다: {mask}"), Span = Num("span"), Air = Num("air"),
            Sink = r.TryGetProperty("sink", out var sink) ? sink.GetSingle() : 1f,
            Valley = r.TryGetProperty("valley", out var valley) ? texture(valley.GetString()!) : null,
            Stars = r.TryGetProperty("stars", out var s) && s.GetBoolean() && texture(StarSea.Galaxy) is { } galaxy && texture(StarSea.Signs) is { } signs ? new StarSea(galaxy, signs) : null,
            Lid = r.TryGetProperty("lid", out var lid)
                ? new LidMark(new(lid.GetProperty("at")[0].GetSingle(), lid.GetProperty("at")[1].GetSingle(), lid.GetProperty("at")[2].GetSingle()),
                    new(lid.GetProperty("head")[0].GetSingle(), lid.GetProperty("head")[1].GetSingle()), new(lid.GetProperty("rest")[0].GetSingle(), lid.GetProperty("rest")[1].GetSingle()))
                : null,
            Door = r.TryGetProperty("door", out var door)
                ? new DoorMark(new(door.GetProperty("at")[0].GetSingle(), door.GetProperty("at")[1].GetSingle()), new(door.GetProperty("into")[0].GetSingle(), door.GetProperty("into")[1].GetSingle()),
                    door.GetProperty("width").GetSingle(), [.. door.GetProperty("steps").EnumerateArray().Select(s => (s[0].GetSingle(), s[1].GetSingle()))], ReadLamps(door))
                : null,
            Water = r.TryGetProperty("water", out var water) && texture(water.GetProperty("map").GetString()!) is { } depth ? new WaterSheet(depth, water) : null,
            Shafts = r.TryGetProperty("shafts", out var shafts) ? shafts.GetSingle() : 1f,
            Candle = r.TryGetProperty("candle", out var candle) ? candle.GetSingle() : 1f,
            Wet = Num("wet"),
            Webs = webs,
            Lamps = ReadLamps(r),
            Fires = fires,
            Top = r.TryGetProperty("top", out var top) ? top.GetSingle() : RoomHeightMap.MaxZ,
        };
    }
}
