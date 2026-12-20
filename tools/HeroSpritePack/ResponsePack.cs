using System.Numerics;
using DiabloAssetImporter.Imaging;
using DiabloDefenceRemastered.Core.Art;
using static PixelOps;

internal static class ResponsePack
{
    private const string Stem = HeroResponse.Sprite;
    private static readonly Vector2 Foot = new(320, 544);
    private sealed record Pose(RgbaImage Image, int X, int Y, Vector2 Tip);

    public static void Build(string project, string work)
    {
        string folder = Path.Combine(project, "OwnAssets/remaster/own/heroes");
        var poses = new Dictionary<string, Pose[,]>();
        foreach (var stem in new[] { "staff_unified", "staff_mobility" })
        {
            var meta = SpriteMeta.Read(Path.Combine(folder, stem + ".json"));
            if (meta.Scale != 4) throw new InvalidDataException(stem);
            var pages = Enumerable.Range(0, meta.Pages.Count).Select(i =>
                Png.Decode(File.ReadAllBytes(Path.Combine(folder, SpriteMeta.PageFile(stem + ".png", i))))).ToArray();
            foreach (var (key, count) in new[] { ("idle", 16), ("walk", 16), ("run", 16), ("dash", 8), ("cast", 16) })
            {
                if (!meta.Actions.TryGetValue(key, out var clip)) continue;
                if (clip.Directions != 8 || clip.Frames != count || clip.Tips is null) throw new InvalidDataException(key);
                var input = poses[key] = new Pose[5, count];
                for (int d = 0; d < 5; d++)
                for (int f = 0; f < count; f++)
                {
                    var r = clip.Rect(d, f + 1);
                    input[d,f] = new(pages[r.Page].Crop(r.X, r.Y, r.W, r.H), r.Ox, r.Oy, clip.Tips[d * count + f]);
                }
            }
        }
        var atlas = new Atlas();
        var rects = new List<SpriteRect>();
        var tips = new List<Vector2>();
        for (int dir = 0; dir < 8; dir++)
        for (int frame = 1; frame <= HeroResponse.Count; frame++)
        {
            int d = Math.Min(dir, 8 - dir);
            var pose = Key(poses, d, frame, dir > 4);
            if (dir > 4) pose = new(StaffPacking.Flip(pose.Image), 640 - pose.X - pose.Image.Width,
                pose.Y, new(-pose.Tip.X, pose.Tip.Y));
            var r = atlas.Add(pose.Image, pose.X, pose.Y);
            rects.Add(new(r[0],r[1],r[2],r[3],r[4],r[5],r[6]));
            tips.Add(pose.Tip);
        }
        Write(work, Stem, "response", HeroResponse.Count, atlas, rects, tips);
    }

    internal static void Write(string work, string stem, string key, int count, Atlas atlas, List<SpriteRect> rects, List<Vector2> tips)
    {
        var packed = new SpriteMeta
        {
            Format = SpriteMeta.CurrentFormat, Scale = 4,
            Pages = atlas.Sizes().Select(p => new Int2(p[0], p[1])).ToArray(),
            Actions = new Dictionary<string, SpriteMetaAction>
            {
                [key] = new() { Cell = new(640,768), Directions = 8, Frames = count, Rects = rects, Tips = tips }
            }
        };
        foreach (int factor in new[] { 1, 2, 4 })
        {
            var meta = packed.Downscale(factor);
            var errors = meta.Validate();
            if (errors.Count > 0) throw new InvalidDataException(string.Join("\n", errors));
            var images = Enumerable.Range(0, meta.Pages.Count)
                .Select(i => factor == 1 ? atlas.Final(i) : BoxDown(atlas.Final(i), factor)).ToArray();
            VerifyPackedFrames(meta, images);
            if (factor == 2) continue;
            var output = Path.Combine(work, "pack", factor == 1 ? "remaster/own/heroes" : "heroes");
            Directory.CreateDirectory(output);
            for (int i = 0; i < images.Length; i++)
                File.WriteAllBytes(Path.Combine(output, SpriteMeta.PageFile(stem + ".png", i)), Png.Encode(images[i]));
            File.WriteAllBytes(Path.Combine(output, stem + ".json"), AssetJson.Serialize(meta));
        }
        Console.WriteLine($"{stem}: {tips.Count} poses, {packed.Pages.Count} pages");
    }

    // 원화 번호는 0부터. 두 틱마다 지팡이를 당기고 어깨를 먼저 돌린 뒤 디딜 발을 바꾼다.
    private static Pose Key(Dictionary<string, Pose[,]> poses, int d, int frame, bool mirror)
    {
        var forward = FacingMath.FromColumn(d, 8);
        Pose Place(string clip, int key, float advance, float drop, float roll, float cloth) =>
            Rig(poses[clip][d,key], new(forward.X * advance, drop + forward.Y * advance * .28f),
                forward.X * roll, -forward.X * cloth);

        if (frame < HeroResponse.Touchdown)
        {
            bool run = frame >= HeroResponse.Retract + HeroResponse.Steps;
            // 북서쪽은 시전 때 왼쪽에 뻗은 지팡이를 등 뒤 오른쪽으로 가져온다.
            float turn = d == 3 && run ? -1 : 1;
            return ((frame - HeroResponse.Retract) % HeroResponse.Steps) switch
            {
                0 => Place("cast", 10, 1, run ? 1.6f : 1, .022f, .8f),
                1 => Place("cast", 11, turn * (run ? 2 : .8f), run ? 2 : .8f, turn * .036f, 1.5f),
                2 => run ? Place("run", 4, -1, .6f, d == 3 ? .18f : -.045f, 2.3f)
                         : Place("walk", 2, 1, 1, .045f, 1.3f),
                _ => run ? Place("run", 6, 0, .6f, d == 3 ? .065f : .014f, 1.1f)
                         : Place("walk", 3, .5f, .6f, .018f, .8f)
            };
        }
        if (frame == HeroResponse.Touchdown) return Place("dash", 6, 1.4f, 2.5f, .04f, 1.5f);
        if (frame < HeroResponse.Recoil)
        {
            int gait = (frame - HeroResponse.Rise) / HeroResponse.Steps;
            return ((frame - HeroResponse.Rise) % HeroResponse.Steps) switch
            {
                0 => Place("dash", 7, 2 + gait * .5f, 6, .11f, 3),
                1 => Place("dash", 7, 1 + gait * .5f, 4, .082f, 2),
                2 when gait == 2 => Place("run", 2, -.7f, 2, -.04f, -1.3f),
                2 when gait == 1 => Place("walk", 2, .4f, 2, .025f, -.9f),
                2 => Place("idle", 0, .6f, 2, .03f, -.7f),
                _ when gait == 2 => Place("run", 4, -.5f, .7f, -.02f, -.4f),
                _ when gait == 1 => Place("walk", 2, .3f, .5f, .012f, -.4f),
                _ => Place("idle", 0, -.35f, .35f, -.01f, -.4f)
            };
        }

        // 피격 방향은 화면 좌표다. 반전 전에 좌우 힘도 뒤집어야 같은 쪽으로 밀린다.
        int side = (frame - HeroResponse.Recoil) / HeroResponse.Steps;
        var push = FacingMath.FromColumn(side, 4);
        if (mirror) push.X = -push.X;
        int i = (frame - HeroResponse.Recoil) % HeroResponse.Steps;
        float force = i switch { 0 => .62f, 1 => 1, 2 => .53f, _ => .13f };
        float drag = i switch { 0 => 2, 1 => 3, 2 => -1.8f, _ => -.9f };
        float lean = push.X + .72f * forward.X * push.Y;
        return Rig(poses["idle"][d,0], new(push.X * 3 * force, (1.5f + push.Y * 5.8f) * force),
            lean * .15f * force, -(push.X + .45f * push.Y) * drag);
    }

    // 4배 공간에서 허리를 축으로 상체를 돌리고 무릎 아래는 발 기준점에 고정한다.
    // 보석과 손은 같은 회전을 적용하고 바깥 옷자락은 골반보다 늦게 반동을 받는다.
    private static Pose Rig(Pose pose, Vector2 shift, float angle, float drag)
    {
        var pivot = new Vector2(0, -35);
        var rotate = Matrix3x2.CreateRotation(angle, pivot);
        var undo = Matrix3x2.CreateRotation(-angle, pivot);
        var tip = Vector2.Transform(pose.Tip, rotate) + shift;
        var src = pose.Image;
        const int pad = 52;
        var tile = new RgbaImage(src.Width + pad * 2, src.Height + pad * 2);
        var offset = new Vector2(pose.X, pose.Y) - Foot;
        int x0 = tile.Width, y0 = tile.Height, x1 = 0, y1 = 0;
        Vector4 Read(int x, int y)
        {
            if ((uint)x >= src.Width || (uint)y >= src.Height) return default;
            int k = (y * src.Width + x) * 4;
            var p = src.Pixels;
            return new Vector4(p[k], p[k+1], p[k+2], 255) * (p[k+3] / 255f);
        }
        for (int y = 0; y < tile.Height; y++)
        for (int x = 0; x < tile.Width; x++)
        {
            var pos = (offset + new Vector2(x - pad, y - pad)) / 4;
            var torso = Vector2.Transform(pos - shift, undo);
            float bend = Math.Clamp((-pos.Y - 5) / 27, 0, 1);
            float drape = Math.Clamp((Math.Abs(pos.X) - 6) / 10, 0, 1) * Math.Clamp(1 - Math.Abs(pos.Y + 23) / 11, 0, 1);
            float staff = Math.Clamp((6 - Math.Abs(torso.X - pose.Tip.X)) / 3, 0, 1);
            // 반동 때 지팡이 밑동이 바닥을 뚫거나 장화까지 끌려가지 않게 한다.
            var uv = Vector2.Lerp(pos, torso, bend);
            uv.X -= drag * drape * (1 - staff);
            uv = uv * 4 - offset;
            int u = (int)MathF.Floor(uv.X), v = (int)MathF.Floor(uv.Y);
            var color = Vector4.Lerp(Vector4.Lerp(Read(u,v), Read(u+1,v), uv.X-u),
                Vector4.Lerp(Read(u,v+1), Read(u+1,v+1), uv.X-u), uv.Y-v);
            if (color.W < 1) continue;
            float alpha = color.W;
            color *= 255 / alpha;
            tile.Set(x,y,(byte)Math.Clamp(color.X,0,255),(byte)Math.Clamp(color.Y,0,255),
                (byte)Math.Clamp(color.Z,0,255),(byte)MathF.Round(alpha));
            x0 = Math.Min(x0,x); y0 = Math.Min(y0,y);
            x1 = Math.Max(x1,x+1); y1 = Math.Max(y1,y+1);
        }
        if (x0 == 0 || y0 == 0 || x1 == tile.Width || y1 == tile.Height)
            throw new InvalidDataException("Response outside rig bounds");
        x0 &= ~3; y0 &= ~3;
        return new(tile.Crop(x0, y0, Up4(x1)-x0, Up4(y1)-y0), pose.X-pad+x0, pose.Y-pad+y0, tip);
    }
}
