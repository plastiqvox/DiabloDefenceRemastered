using System.Numerics;
using System.Security.Cryptography;
using DiabloAssetImporter.Imaging;
using static PixelOps;

// 방향 보정이 끝난 뒤 걷기 첫 포즈의 위팔과 아래팔을 관절에 맞춰 몸 뒤에 합성한다.
// 같은 발 기준을 쓰는 장비 보정을 마친 다음 아틀라스를 다시 묶는다.
internal static class BlackashArms
{
    public static int Build(string source, string destination)
    {
        var high = Path.Combine(source, "remaster/own/bosses");
        var meta = SpriteMeta.Read(Path.Combine(high, "blackash.json"));
        if (meta.Scale != 4 || Tracks.Any(t => t.Keys.Length % 6 != 0 || t.Start+t.Keys.Length/6 > meta.Actions[t.Action].Frames))
            throw new InvalidDataException("관절 키와 아틀라스의 규격이 다릅니다.");
        string[] hashes = ["4BF374EF226EEFDC81AF7A5D49500C5800DE004B8D8389A7478EC1EAA6A6B389",
                           "F05A9523145ED8F6F7EB225A472A15EA1A1EBE8BD0F0AB1D355C533E68062956"];
        var pages = new List<RgbaImage>();
        for (int i = 0; i < hashes.Length; i++)
        {
            var bytes = File.ReadAllBytes(Path.Combine(high, SpriteMeta.PageFile("blackash.png", i)));
            if (Convert.ToHexString(SHA256.HashData(bytes)) != hashes[i])
                throw new InvalidDataException("보정 전 블랙애시 아틀라스가 필요합니다.");
            pages.Add(Png.Decode(bytes));
        }
        var walk = meta.Actions["walk"].Rect(0, 1);
        var reference = pages[walk.Page].Crop(walk.X, walk.Y, walk.W, walk.H);
        var sourceOffset = new Vector2(160 - walk.Ox, 216 - walk.Oy);
        var changed = 0;
        foreach (var (action, clip) in meta.Actions)
        for (int dir = 0; dir <= 4; dir++)
        for (int frame = 0; frame < clip.Frames; frame++)
        {
            var r = clip.Rect(dir, frame + 1);
            var original = pages[r.Page].Crop(r.X, r.Y, r.W, r.H);
            var pose = new RgbaImage(r.W, r.H);
            foreach (var track in Tracks)
            {
                int index = (frame - track.Start) * 6;
                if (track.Keys.Length == 6 && index > 0) index = 0; // 고정한 팔은 기준 자세를 유지한다.
                if (action != track.Action || dir != track.Direction || index < 0 || index >= track.Keys.Length) continue;
                Vector2 Point(int j) => new(160 + 2*track.Keys[index+j] - r.Ox, 216 + 2*track.Keys[index+j+1] - r.Oy);
                var shoulder = Point(0);
                var elbow = Point(2);
                var wrist = Point(4);
                Segment(pose, reference, sourceOffset + new Vector2(196,95), sourceOffset + new Vector2(216,134), shoulder, elbow);
                Segment(pose, reference, sourceOffset + new Vector2(217,134), sourceOffset + new Vector2(226,173), elbow, wrist);
            }
            if (pose.AlphaBounds() is null) continue;
            BlackashSilhouette.Composite(pose, original, 0, 0);
            pages[r.Page].Blit(pose, 0, 0, r.W, r.H, r.X, r.Y);
            changed++;
            if (dir is 0 or 4) continue;
            var m = clip.Rect(8-dir, frame+1);
            if (r.W != m.W || r.H != m.H || r.Ox + m.Ox + r.W != 640 || r.Oy != m.Oy)
                throw new InvalidDataException($"발 축 불일치 {action}/{dir}/{frame}");
            for (int y = 0; y < r.H; y++)
            for (int x = 0; x < r.W; x++)
                Buffer.BlockCopy(pose.Pixels, (y*r.W+x)*4, pages[m.Page].Pixels,
                    ((m.Y+y)*pages[m.Page].Width+m.X+r.W-1-x)*4, 4);
            changed++;
        }
        BlackashSilhouette.Pack(meta, pages, destination);
        Console.WriteLine($"blackash arms: {changed} poses");
        return 0;
    }

    // 길이만 관절 사이에 맞추고 두께는 유지한다. 양 끝은 관절 안에서 겹친다.
    private static void Segment(RgbaImage dst, RgbaImage src, Vector2 a, Vector2 b, Vector2 start, Vector2 end)
    {
        var length = Vector2.Distance(start, end);
        if (length < 2) return;
        var axis = (end-start)/length;
        var normal = Vector2.Normalize(new Vector2(a.Y-b.Y,b.X-a.X));
        var min = Vector2.Min(start,end);
        var max = Vector2.Max(start,end);
        for (int y = Math.Max(0,(int)min.Y-9); y < Math.Min(dst.Height,max.Y+9); y++)
        for (int x = Math.Max(0,(int)min.X-9); x < Math.Min(dst.Width,max.X+9); x++)
        {
            var delta = new Vector2(x+.5f,y+.5f)-start;
            float along = Vector2.Dot(delta,axis);
            float side = axis.X*delta.Y-axis.Y*delta.X;
            float u = Math.Clamp(along/length,0,1);
            float radius = 4.1f+2.1f*MathF.Pow(MathF.Abs(2*u-1),3);
            if (MathF.Abs(side) > radius || MathF.Abs(along-u*length) > 3) continue;
            var sample = Vector2.Lerp(a,b,u) + normal*side;
            int i = ((int)sample.Y*src.Width+(int)sample.X)*4;
            int j = (y*dst.Width+x)*4;
            if (src.Pixels[i+3] <= dst.Pixels[j+3]) continue;
            Buffer.BlockCopy(src.Pixels,i,dst.Pixels,j,4);
        }
    }

    // 검수 좌표는 4배 논리 칸의 (160,216)을 원점으로 한 2배 표시값. 각 프레임은 어깨·팔꿈치·손목 순이다.
    private sealed record Track(string Action, int Direction, int Start, params int[] Keys);
    private static readonly Track[] Tracks =
    [
        new("attack", 0, 0,
            72,40,63,62,54,83, 72,40,63,63,54,84, 72,41,64,62,53,84, 72,41,63,63,52,84,
            72,41,62,63,49,84, 72,41,63,62,49,84, 74,41,63,63,48,82, 74,41,62,61,48,77,
            72,41,64,59,54,67, 73,39,62,40,55,42, 74,38,62,37,54,34, 73,38,62,37,54,34,
            72,38,59,36,44,35, 73,39,60,38,44,42, 73,41,62,47,52,53, 72,44,65,63,54,83),
        new("attack", 0, 0,
            101,39,110,57,113,78, 100,38,111,52,110,69, 99,37,110,51,102,62, 99,36,111,48,101,61,
            99,36,109,48,96,55, 99,36,110,50,92,56, 99,36,103,55,84,58, 99,36,100,55,81,58,
            99,35,98,56,77,59, 98,35,94,49,79,56, 98,35,89,46,70,55, 98,36,96,51,84,53,
            98,37,100,53,99,64, 99,40,105,55,100,71, 99,40,106,57,104,74, 100,42,109,60,112,79),
        new("attack", 1, 0,
            84,41,74,63,56,82, 84,41,72,62,56,81, 84,42,72,63,55,80, 85,41,72,63,54,78,
            85,42,72,63,53,77, 85,42,70,60,53,72, 85,42,67,55,48,65, 85,42,65,54,47,61,
            85,42,66,54,48,59, 85,42,66,54,48,60, 85,42,65,54,47,60, 85,42,65,53,48,59,
            85,42,67,54,48,62, 85,42,69,56,50,69, 85,42,73,60,53,74, 85,42,73,63,59,79),
        new("attack", 1, 0,
            108,41,119,58,110,74, 108,41,121,57,105,68, 108,41,122,55,105,62, 109,40,116,54,94,66,
            110,40,111,52,88,59, 110,40,109,52,76,60, 110,39,91,46,71,57, 110,39,88,46,67,56,
            108,40,90,46,66,56, 110,40,89,46,68,56, 110,40,89,46,68,56, 110,40,90,46,69,56,
            108,40,89,46,69,54, 108,40,93,50,71,59, 109,40,121,55,105,70, 109,40,123,59,112,77),
        new("attack", 2, 0,
            86,44,77,62,62,74, 86,44,72,60,55,65, 86,44,73,53,52,61, 86,44,71,53,45,53,
            85,44,60,50,41,47, 84,44,63,49,44,47, 83,44,60,45,38,44, 82,43,60,44,38,42,
            81,43,58,44,35,42, 81,43,58,44,35,43, 81,43,57,44,33,43, 81,43,55,44,30,43,
            80,43,55,46,31,49, 83,44,60,52,42,54, 86,44,74,58,49,64, 86,44,76,63,60,75),
        new("attack", 2, 2,
            99,44,96,67,75,84, 99,44,91,70,65,77, 99,44,89,65,66,74, 99,44,91,60,69,68,
            98,44,106,43,82,44, 98,44,111,39,85,42, 98,44,112,37,89,39, 98,44,115,37,93,40,
            98,44,118,37,98,40, 98,44,110,39,121,35, 98,45,110,40,124,41, 98,45,111,45,121,52,
            100,46,111,52,119,63, 100,46,109,62,104,78),
        new("attack", 3, 0,
            71,47,70,69,65,82, 71,47,68,68,61,81, 71,47,67,68,58,80, 71,47,64,66,53,74,
            71,47,59,59,46,65, 71,47,57,57,45,59, 71,47,55,54,43,54, 71,47,55,49,42,49,
            71,46,54,47,41,45, 71,45,56,43,42,39, 71,45,55,42,39,39, 71,45,55,43,40,39,
            71,45,54,41,37,37, 71,45,56,46,42,50, 71,46,60,55,48,64, 71,47,64,62,54,76),
        new("attack", 3, 0,
            96,39,102,52,96,67, 96,39,106,54,98,67, 96,39,108,54,98,66, 96,39,111,51,101,64,
            96,39,113,45,101,55, 96,39,111,46,100,51, 96,39,106,46,100,49, 96,39,105,43,99,44,
            96,40,109,42,99,43, 96,40,110,40,99,43, 96,40,106,42,105,43, 92,40,105,42,112,52,
            91,42,102,52,111,45, 91,42,103,59,116,54, 91,43,102,57,110,68, 91,43,100,55,107,61),
        new("attack", 4, 0,
            84,39,97,43,109,37, 84,39,96,39,106,35, 84,39,97,38,108,35, 84,39,97,37,109,31,
            84,39,95,38,106,32, 84,39,95,38,106,31, 84,39,96,37,107,29, 84,39,96,37,107,29,
            84,39,94,36,104,30, 84,39,94,35,105,25, 84,41,92,42,99,41, 80,44,86,58,102,44,
            78,45,81,62,102,54, 78,45,80,64,104,67, 77,45,80,66,98,79, 76,45,78,64,95,77),
        new("attack", 4, 12,
            78,42,81,44,86,37, 78,42,85,44,92,40, 78,42,88,46,97,44, 78,42,88,49,98,50),
        new("idle", 0, 0,
            74,42,65,63,56,85, 74,43,65,64,56,86, 74,41,65,62,56,84,
            74,41,65,62,56,84, 74,38,64,59,55,81, 74,38,64,59,55,81,
            73,39,64,60,55,82, 74,40,65,61,56,83, 74,41,65,62,56,84),
        new("idle", 1, 0,
            84,43,76,64,56,87, 84,44,76,65,56,88, 84,45,76,66,56,89,
            84,46,76,67,56,90, 84,46,76,67,56,90, 84,44,75,65,55,88,
            84,42,75,63,54,86, 84,41,74,62,53,85, 84,41,74,62,54,84),
        new("idle", 2, 0,
            86,45,76,65,58,73, 86,47,76,67,59,75, 86,48,77,68,60,76,
            86,49,78,69,62,78, 86,49,78,70,62,79, 86,48,77,67,60,75,
            86,46,76,65,58,71, 86,45,74,64,57,70, 86,45,74,64,57,69),
        new("idle", 3, 0,
            74,46,72,60,62,71, 74,46,72,60,62,71, 74,44,72,58,62,69,
            74,45,72,61,62,72, 74,45,72,61,62,72, 74,47,72,63,62,74,
            74,46,72,62,62,73, 74,46,72,62,62,73, 74,46,72,62,62,73),
        new("special", 1, 0,
            77,44,68,67,57,91, 77,44,67,68,56,89, 77,44,68,65,57,90, 77,44,68,64,55,84,
            77,44,68,62,55,82, 77,44,66,61,53,79, 77,44,63,53,52,44, 77,44,63,43,50,37,
            77,44,61,44,46,37, 77,44,57,42,44,27, 77,44,55,43,41,26, 77,44,57,41,44,33,
            77,44,58,43,41,37, 77,44,58,44,42,36, 77,44,57,42,37,40, 77,44,57,42,38,42),
        new("special", 1, 0,
            100,47,111,70,113,93, 100,47,111,70,115,92, 100,47,111,70,115,87, 100,47,111,70,113,86,
            100,47,112,69,116,85, 100,47,112,69,120,83, 100,47,111,66,113,82, 100,47,112,68,116,86,
            100,47,112,68,119,85, 100,47,113,69,120,85, 100,47,112,68,119,86, 100,47,114,70,118,87,
            100,47,113,69,116,85, 101,48,113,69,115,85, 101,48,112,69,114,85, 101,48,112,69,114,85),
        new("special", 2, 1,
            95,47,92,72,76,91, 95,47,92,72,76,91, 95,47,92,72,76,91),
        new("special", 3, 4,
            95,54,89,68,73,70, 95,54,83,63,68,56, 95,54,79,61,66,47, 95,54,78,55,62,42,
            95,54,76,48,59,36, 95,54,74,43,60,21, 95,54,78,40,69,18, 95,54,81,40,74,19,
            95,54,78,41,63,21, 95,54,69,42,54,30, 95,54,69,41,46,29, 95,54,68,43,41,34),
        new("special", 3, 0,
            80,58,81,83,68,101, 80,58,81,83,68,99, 80,58,81,83,67,98, 80,58,81,83,67,98,
            81,58,83,83,67,98, 81,58,83,83,66,98, 81,58,83,83,65,98, 81,58,83,83,65,98,
            81,58,79,83,65,98, 81,58,79,83,65,98, 81,58,79,83,65,98, 81,58,79,83,65,98,
            81,58,81,83,67,98, 81,58,81,83,67,98, 81,58,81,83,67,98, 82,58,81,83,69,98),
        new("special", 4, 0, 64,36,60,61,52,82),
    ];
}
