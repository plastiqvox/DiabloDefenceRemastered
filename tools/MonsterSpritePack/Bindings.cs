using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

internal static class Bindings
{
    private static readonly JsonDocumentOptions Read = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
    private static readonly (string Source, string Id)[] Bodies = [("skelaxe", "axe"), ("skelbow", "archer"), ("zombie", "zombie"), ("skelsd", "captain")];

    public static void Prepare(string project, string pack)
    {
        var original = File.ReadAllText(Path.Combine(project, "Data/enemies/cathedral.json"));
        var edited = original
            .Replace("\"sprites\": \"set_skelaxe\", \"variant\": \"white\"", "\"sprites\": \"set_axe_remaster\", \"variant\": \"\"")
            .Replace("\"sprites\": \"set_skelaxe\", \"variant\": \"\"", "\"sprites\": \"set_axe_remaster\", \"variant\": \"\", \"tint\": [255, 150, 70]")
            .Replace("\"sprites\": \"set_skelbow\", \"variant\": \"white\"", "\"sprites\": \"set_archer_remaster\", \"variant\": \"\"")
            .Replace("\"sprites\": \"set_zombie\", \"variant\": \"bluered\"", "\"sprites\": \"set_zombie_remaster\", \"variant\": \"\", \"tint\": [125, 165, 255]")
            .Replace("\"sprites\": \"set_zombie\", \"variant\": \"\"", "\"sprites\": \"set_zombie_remaster\", \"variant\": \"\"")
            .Replace("\"sprites\": \"set_skelsd\", \"variant\": \"white\"", "\"sprites\": \"set_captain_remaster\", \"variant\": \"\"")
            .Replace("그림 묶음·변종은 WP0a 의 sprites/monsters.json.", "재작화 그림은 sprites/monster_remaster.json. 구울·불타는 해골은 색조로 구분한다.");
        var before = JsonNode.Parse(original, documentOptions: Read)!["enemies"]!.AsArray();
        var after = JsonNode.Parse(edited, documentOptions: Read)!["enemies"]!.AsArray();
        if (before.Count != 6 || after.Count != 6) throw new InvalidDataException("Expected six cathedral minions");
        foreach (var enemy in after)
        {
            var enemyId = enemy!["id"]!.GetValue<string>();
            var body = enemyId switch { "skeleton" or "burning_dead" => "axe", "zombie" or "ghoul" => "zombie", "skeleton_archer" => "archer", "skeleton_captain" => "captain", _ => throw new InvalidDataException("Unexpected cathedral enemy: " + enemyId) };
            if (enemy["sprites"]!.GetValue<string>() != "set_" + body + "_remaster" || enemy["variant"]!.GetValue<string>() != "")
                throw new InvalidDataException("Enemy remaster binding incomplete: " + enemyId);
            var old = before.Single(e => e!["id"]!.GetValue<string>() == enemy!["id"]!.GetValue<string>())!.DeepClone();
            var fresh = enemy!.DeepClone();
            foreach (var key in new[] { "sprites", "variant", "tint" }) { old.AsObject().Remove(key); fresh.AsObject().Remove(key); }
            if (!JsonNode.DeepEquals(old, fresh)) throw new InvalidDataException("Enemy mechanics changed: " + enemy["id"]);
        }
        if (Bodies.Any(b => !edited.Contains("set_" + b.Id + "_remaster", StringComparison.Ordinal))) throw new InvalidDataException("Missing remaster enemy binding");
        var originals = JsonNode.Parse(File.ReadAllText(Path.Combine(project, "Data/sprites/monsters.json")), documentOptions: Read)!["sprite_sets"]!.AsArray();
        var sets = JsonNode.Parse(File.ReadAllText(Path.Combine(pack, "Data/sprites/monster_remaster.json")))!["sprite_sets"]!.AsArray();
        foreach (var (source, id) in Bodies)
        {
            var old = originals.Single(s => s!["id"]!.GetValue<string>() == "set_" + source)!.DeepClone();
            var fresh = sets.Single(s => s!["id"]!.GetValue<string>() == "set_" + id + "_remaster")!.DeepClone();
            foreach (var node in new[] { old, fresh })
            {
                node.AsObject().Remove("id"); node.AsObject().Remove("variants");
                foreach (var clip in node["clips"]!.AsObject()) clip.Value!.AsObject().Remove("sprite");
            }
            if (!JsonNode.DeepEquals(old, fresh)) throw new InvalidDataException("Timing or base unit properties changed: " + id);
        }
        Write(Path.Combine(pack, "Data/enemies/cathedral.json"), edited);

        var sounds = File.ReadAllText(Path.Combine(project, "Data/audio/bindings.json"));
        var bindings = JsonNode.Parse(sounds, documentOptions: Read)!["sound_bindings"]!["sprite_sets"]!.AsObject();
        var newline = sounds.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var lines = new List<string>();
        foreach (var (source, id) in Bodies)
        {
            var key = "set_" + id + "_remaster";
            if (!bindings.ContainsKey(key)) lines.Add("      \"" + key + "\": " + bindings["set_" + source]!.ToJsonString() + ",");
        }
        if (lines.Count > 0)
        {
            const string marker = "\"sprite_sets\": {";
            var offset = sounds.IndexOf(marker, StringComparison.Ordinal);
            if (offset < 0) throw new InvalidDataException("Sprite sound bindings missing");
            sounds = sounds.Insert(offset + marker.Length, newline + "      // 일반 적 재작화도 기존 공격·피격·죽음 소리를 이어받는다." + newline + string.Join(newline, lines));
        }
        Write(Path.Combine(pack, "Data/audio/bindings.json"), sounds);
        Write(Path.Combine(pack, "binding-verification.json"), "{\"enemies\":6,\"mechanics_unchanged\":true,\"timing_unchanged\":true}");
    }

    private static void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text, new UTF8Encoding(false));
    }
}
