using System.Text.Json;
using System.Text.Json.Nodes;
using System.Numerics;
using DiabloAssetImporter.Imaging;

internal static class StaffSpec
{
    public const int Cell = 448, Foot = 368, Body = 256;
    public const string Stem = "staff_unified";
    public static readonly (string Name, int Frames)[] Actions = [("idle", 8), ("walk", 8), ("cast", 16), ("channel", 6), ("die", 20)];
    public static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static JsonObject Phases(string action) => action switch
    {
        "cast" => new() { ["windup"] = new JsonArray(1, 4), ["charge"] = new JsonArray(5, 8),
            ["release"] = 10, ["recover"] = new JsonArray(11, 16) },
        "channel" => new() { ["loop"] = new JsonArray(1, 6) },
        _ => new(),
    };

    public static void Guides(string project, string work)
    {
        Directory.CreateDirectory(work);
        Directory.CreateDirectory(Path.Combine(work, "references"));
        var jobs = new JsonArray();
        foreach (var (action, frames) in Actions)
        for (var direction = 0; direction < 5; direction++)
        {
            var rows = (frames + 3) / 4 + 1;
            var guide = new RgbaImage(Cell * 4, rows * Cell);
            for (var index = 0; index < rows * 4; index++)
            {
                var row = index / 4; var column = index % 4;
                var frame = row == 0 ? 0 : index - 3;
                if (frame > frames) continue;
                DrawPose(guide, column * Cell, row * Cell, action, frame, direction);
            }
            var stem = $"staff-{action}-d{direction}";
            var job = new JsonObject { ["id"] = Stem, ["action"] = action, ["direction"] = direction,
                ["frames"] = frames, ["columns"] = 4, ["rows"] = rows, ["reference_rows"] = 1,
                ["cell"] = new JsonArray(Cell, Cell), ["foot_y"] = Foot, ["body_height"] = 64,
                ["neutral_body_top_y"] = new JsonArray(112, 112, 112, 112),
                ["source_mirrored"] = false, ["file"] = stem + ".png", ["guide"] = stem + "-guide.png" };
            jobs.Add(job);
            File.WriteAllBytes(Path.Combine(work, stem + "-guide.png"), Png.Encode(guide));
        }
        File.WriteAllText(Path.Combine(work, "frames.json"), jobs.ToJsonString(Json));
        File.WriteAllText(Path.Combine(work, "production.json"), new JsonObject {
            ["profile"] = "hero-staff-spec-v2-purple-onehand", ["reference_row"] = true, ["body_height"] = 64,
            ["source_cell"] = new JsonArray(Cell, Cell), ["source_foot_y"] = Foot,
            ["release_frame"] = 10, ["gem_hue_degrees"] = new JsonArray(260, 290), ["gem_saturation_min"] = .35,
            ["landmarks_percent"] = new JsonObject { ["eyes"] = 12, ["belt"] = 40, ["tunic_hem"] = 67, ["boot_top"] = 83 },
            ["runtime_integration"] = "Claude" }.ToJsonString(Json));
        // 현재 그림(설치된 지팡이 한 벌 — 예전 갑옷별 slt 는 2026-12-03 지웠다)은 의복 참조다. 새 모델을 승인된 것으로 간주해 가져오지 않는다.
        var directory = Path.Combine(project, "OwnAssets/remaster/own/heroes");
        var meta = SpriteMeta.Read(Path.Combine(directory, Stem + ".json"));
        var neutral = meta.Actions["idle"].Rect(0, 1);
        var page = Png.Decode(File.ReadAllBytes(Path.Combine(directory, SpriteMeta.PageFile(Stem + ".png", neutral.Page))));
        var model = page.Crop(neutral.X, neutral.Y, neutral.W, neutral.H);
        File.WriteAllBytes(Path.Combine(work, "references/current-hero.png"), Png.Encode(model));
        var modelReferencePath = Path.Combine(work, "model-reference.json");
        if (File.Exists(modelReferencePath))
        {
            var reference = JsonNode.Parse(File.ReadAllText(modelReferencePath))!;
            var approved = Png.Decode(File.ReadAllBytes(Path.Combine(work, reference["file"]!.GetValue<string>())));
            var footX = reference["foot"]![0]!.GetValue<double>(); var footY = reference["foot"]![1]!.GetValue<double>();
            var bodyTop = reference["body_top_y"]!.GetValue<double>();
            if (!double.IsFinite(footX + footY + bodyTop) || bodyTop < 0 || footX < 0 || footX >= approved.Width ||
                footY <= bodyTop || footY > approved.Height) throw new InvalidDataException("Invalid approved model anchors");
            var scale = Body / (footY - bodyTop);
            var resized = PixelOps.Resize(approved, Math.Max(1, (int)Math.Round(approved.Width * scale)), Math.Max(1, (int)Math.Round(approved.Height * scale)), false);
            var template = new RgbaImage(Cell * 4, Cell * 5);
            for (var row = 0; row < 5; row++) for (var column = 0; column < 4; column++)
                template.DrawOver(resized, column * Cell + (int)Math.Round(224 - footX * scale), row * Cell + (int)Math.Round(Foot - footY * scale));
            File.WriteAllBytes(Path.Combine(work, "references/cast-south-neutral-template.png"), Png.Encode(template));
        }
        Console.WriteLine("Prepared 25 staff sheets; cast=16, channel=6, release=10; cell=448, foot=368");
    }

    private static void DrawPose(RgbaImage image, int ox, int oy, string action, int frame, int direction)
    {
        var facing = PhysicalFacing(direction);
        var right = new Vector2(-facing.Y, facing.X);
        var rightShoulder = new Vector2(224 + right.X * 34, 174 + right.Y * 17);
        var leftShoulder = new Vector2(224 - right.X * 34, 174 - right.Y * 17);
        var neutralGrip = new Vector2(224 + right.X * 54, 219 + right.Y * 27);
        var neutralFree = leftShoulder + new Vector2(-right.X * 12, 76);
        var chargeGrip = neutralGrip + new Vector2(-right.X * 12, -25);
        var releaseGrip = neutralGrip + new Vector2(-right.X * 13, -19);
        var raisedFree = leftShoulder + new Vector2(-right.X * 4, 20);
        var grip = neutralGrip; var free = neutralFree; var tilt = 0f;
        if (action == "cast" && frame > 0)
        {
            if (frame <= 4)
            {
                var k = frame / 4f;
                grip = Vector2.Lerp(neutralGrip, chargeGrip, k); free = Vector2.Lerp(neutralFree, raisedFree, k); tilt = 12 * k;
            }
            else if (frame <= 8)
            {
                var sway = MathF.Sin((frame - 5) * MathF.Tau / 4);
                grip = chargeGrip + new Vector2(0, sway * .3f); free = raisedFree + new Vector2(sway * .4f, 0); tilt = 12 + sway * .3f;
            }
            else if (frame <= 10)
            {
                // 9번은 모으기와 발사 사이의 실제 중간 자세다.
                var k = (frame - 8) / 2f;
                grip = Vector2.Lerp(chargeGrip, releaseGrip, k); free = raisedFree; tilt = 12 + 33 * k;
            }
            else
            {
                var k = Math.Min(1, (frame - 10) / 4f);
                grip = Vector2.Lerp(releaseGrip, neutralGrip, k); free = Vector2.Lerp(raisedFree, neutralFree, k); tilt = 45 * (1 - k);
                if (frame >= 15) { var settle = frame == 15 ? .6f : -.2f; grip.Y += settle; free.X += settle; }
            }
        }
        if (action == "channel" && frame > 0)
        {
            var phase = (frame - 1) * MathF.Tau / 6;
            grip = releaseGrip + new Vector2(MathF.Sin(phase) * .5f, MathF.Cos(phase) * .5f); free = raisedFree; tilt = 45;
        }
        // 길이 300을 고정한 3D 축을 같은 평행 투영으로 그린다. 남쪽 발사도 자루가 점으로 줄지 않는다.
        var radians = tilt * MathF.PI / 180;
        var aim = Vector2.Normalize(facing + right * (tilt / 45 * .12f));
        var axis = new Vector2(aim.X * MathF.Sin(radians), aim.Y * .5f * MathF.Sin(radians) - MathF.Cos(radians));
        var tip = grip + axis * 154; var heel = grip - axis * 146;
        void Line(Vector2 a, Vector2 b, int width, byte r, byte g, byte bcolor)
        {
            var steps = Math.Max(1, (int)Vector2.Distance(a, b));
            for (var n = 0; n <= steps; n++)
            {
                var p = Vector2.Lerp(a, b, n / (float)steps);
                for (var dy = -width; dy <= width; dy++) for (var dx = -width; dx <= width; dx++)
                {
                    int x = ox + (int)p.X + dx, y = oy + (int)p.Y + dy;
                    if ((uint)x < image.Width && (uint)y < image.Height) image.Set(x, y, r, g, bcolor, 255);
                }
            }
        }
        Line(new(40, Foot), new(408, Foot), 0, 125, 65, 65);
        Line(new(224, 119), new(224, 246), 7, 145, 145, 145);
        Line(new(190, 174), new(258, 174), 5, 145, 145, 145);
        Line(new(224, 246), new(203, Foot - 6), 6, 145, 145, 145);
        Line(new(224, 246), new(245, Foot - 6), 6, 145, 145, 145);
        Line(new(202, 214), new(246, 214), 1, 110, 125, 110);
        Line(new(190, 284), new(258, 284), 1, 110, 125, 110);
        Line(new(195, 324), new(253, 324), 1, 110, 125, 110);
        Line(rightShoulder, grip, 5, 165, 145, 125);
        Line(leftShoulder, free, 5, 165, 145, 125);
        Line(heel, tip, 3, 115, 80, 47);
        Line(tip - new Vector2(0, 7), tip + new Vector2(0, 7), 6, 138, 77, 255);
    }

    private static Vector2 PhysicalFacing(int direction)
    {
        var facing = FacingMath.FromColumn(direction, 8);
        return Vector2.Normalize(new Vector2(facing.X, facing.Y * 2));
    }
}
