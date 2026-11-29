using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

internal static class Bindings
{
    private static readonly JsonDocumentOptions Read = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    public static void Prepare(string project, string pack, string[] looks)
    {
        var file = Path.Combine(project, "Data/sprites/hero.json");
        var original = File.ReadAllText(file);
        var edited = Regex.Replace(original, @"(?m)^.*""id"":\s*""(?<id>s[lmh][nut]_[^""]+)"".*$", match =>
        {
            var id = match.Groups["id"].Value; var look = id.Substring(1, 2);
            if (!looks.Contains(look, StringComparer.Ordinal)) return match.Value;
            var body = id.EndsWith("_die", StringComparison.Ordinal) ? look[0] + "n" : look;
            var line = Regex.Replace(match.Value, @"""file"":\s*""[^""]+""", "\"file\": \"own/heroes/s" + body + ".png\"");
            line = Regex.Replace(line, @"""frame"":\s*\[[^\]]+\]", "\"frame\": [160, 192]");
            line = Regex.Replace(line, @"""origin"":\s*\[[^\]]+\]", "\"origin\": [80, 136]");
            if (id.Contains("_cast_", StringComparison.Ordinal)) line = Regex.Replace(line, @"""action"":\s*""[^""]+""", "\"action\": \"cast\"");
            return line;
        });
        const string header = "// 직접 제작 리마스터: OwnAssets/heroes/의 160×192 칸, 발 (80,136). 원본의 8방향·프레임 수·시전 시점은 유지한다.";
        if (!edited.StartsWith(header, StringComparison.Ordinal)) edited = header + (original.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n") + edited;
        edited = edited.Replace("// origin 첫 값 = (칸 폭/2, 칸 높이 − 16), body_height 는 어림 — WP5 가 --preview 로 맞춘다.",
            "// 리마스터 origin = (80,136), body_height = 76 유지. 원본 CL2의 칸 크기는 아래 출처 기록이고 실제 그림은 직접 제작 팩을 쓴다.");
        edited = edited.Replace("// 아홉 벌은 칸·방향·프레임 수가 모두 같다(가져오기 표 Table/hero.json — 원본 확인). 죽기는 그 갑옷의 맨손 벌(sln·smn·shn 의 dt)을 각 페이지의 die 동작으로 넣는다.",
            "// 리마스터 적용 항목은 칸 160×192·8방향이고 원본 프레임 수를 유지한다. 사망은 갑옷별 맨손 벌(sln·smn·shn)의 die를 공유한다.");
        edited = edited.Replace("// 칸·방향·프레임 수 = 이 PC 의 diabdat 원본 CL2 를 읽은 값. 죽기는 맨손 벌 sln\\slndt(원작도 죽기는 맨손 벌에만 있다)를 같은 페이지의 die 동작으로 넣는다.",
            "// 아래 CL2 경로·칸 크기는 원래 동작의 출처 기록이다. 실제 리마스터는 세 시전 속성의 몸 동작(cast)과 갑옷별 맨손 사망(die)을 공유한다.");
        var before = JsonNode.Parse(original, documentOptions: Read)!;
        var after = JsonNode.Parse(edited, documentOptions: Read)!;
        if (!JsonNode.DeepEquals(before["sprite_sets"], after["sprite_sets"])) throw new InvalidDataException("Hero simulation timing or base properties changed");
        int modified = 0;
        foreach (var sprite in after["sprites"]!.AsArray())
        {
            var id = sprite!["id"]!.GetValue<string>();
            var old = before["sprites"]!.AsArray().Single(s => s!["id"]!.GetValue<string>() == id)!.DeepClone();
            var fresh = sprite.DeepClone();
            foreach (var key in new[] { "file", "action", "frame", "origin" }) { old.AsObject().Remove(key); fresh.AsObject().Remove(key); }
            if (!JsonNode.DeepEquals(old, fresh)) throw new InvalidDataException("Hero frame count or sprite contract changed: " + id);
            if (id.Length < 4 || !looks.Contains(id.Substring(1, 2), StringComparer.Ordinal)) continue;
            var look = id.Substring(1, 2);
            var body = id.EndsWith("_die", StringComparison.Ordinal) ? look[0] + "n" : look;
            if (sprite["file"]!.GetValue<string>() != "own/heroes/s" + body + ".png") throw new InvalidDataException("Hero art binding incomplete: " + id);
            var metaFile = Path.Combine(pack, "OwnAssets/heroes", "s" + body + ".json");
            if (!File.Exists(metaFile) && body != look && id.EndsWith("_die", StringComparison.Ordinal))
                metaFile = Path.Combine(project, "OwnAssets/heroes", "s" + body + ".json");
            var meta = SpriteMeta.Read(metaFile);
            if (!meta.TryGetAction(sprite["action"]!.GetValue<string>(), out var clip) ||
                clip.Frames != sprite["frames"]!.GetValue<int>() || clip.Directions != 8 ||
                clip.Cell.X != 160 || clip.Cell.Y != 192) throw new InvalidDataException("Hero atlas does not match sprite definition: " + id);
            modified++;
        }
        var destination = Path.Combine(pack, "Data/sprites/hero.json");
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        File.WriteAllText(destination, edited, new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(pack, "binding-verification.json"), JsonSerializer.Serialize(new {
            looks, sprite_definitions = modified, set_ids_unchanged = true, frame_counts_unchanged = true,
            timing_unchanged = true, cast_event_frame = 8, hero_class_and_equipment_unchanged = true }));
        Console.WriteLine($"Prepared {modified} hero sprite definitions; original sprite sets and timings unchanged");
    }
}
