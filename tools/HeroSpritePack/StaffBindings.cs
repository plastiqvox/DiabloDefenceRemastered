using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Security.Cryptography;

internal static class StaffBindings
{
    public static void Prepare(string project, string work)
    {
        var pack = Path.Combine(work, "pack");
        var reportPath = Path.Combine(pack, "staff-report.json");
        if (!File.Exists(reportPath)) throw new InvalidDataException("A complete 25-sheet staff pack is required; the south sample cannot be bound");
        var report = JsonNode.Parse(File.ReadAllText(reportPath))!;
        if (report["packing_complete"]?.GetValue<bool>() != true || report["sample_only"]?.GetValue<bool>() != false ||
            report["sheets"]?.GetValue<int>() != 25 || report["directions"]?.GetValue<int>() != 8 || report["tips_missing"]?.GetValue<int>() != 0)
            throw new InvalidDataException("The staff sample/incomplete pack cannot replace hero bindings");
        var text = File.ReadAllText(Path.Combine(project, "Data/sprites/hero.json"));
        var read = new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
        var before = JsonNode.Parse(text, documentOptions: read)!;
        var definitions = before["sprites"]!.AsArray().Where(s => Regex.IsMatch(s!["id"]!.GetValue<string>(),
            @"^s[lmh][nut]_(idle|walk|cast_fire|cast_lightning|cast_magic|die)$")).ToArray();
        var looks = new[] { "ln", "lu", "lt", "mn", "mu", "mt", "hn", "hu", "ht" };
        foreach (var look in looks)
            foreach (var action in new[] { "idle", "walk", "cast_fire", "cast_lightning", "cast_magic" })
                if (!definitions.Any(s => s!["id"]!.GetValue<string>() == $"s{look}_{action}"))
                    throw new InvalidDataException($"Missing existing hero definition: s{look}_{action}");
        var count = 0;
        var edited = Regex.Replace(text, @"(?m)^.*""id"":\s*""s[lmh][nut]_(?<action>idle|walk|cast_fire|cast_lightning|cast_magic|die)"".*$", m =>
        {
            var action = m.Groups["action"].Value;
            if (action.StartsWith("cast_", StringComparison.Ordinal)) action = "cast";
            var frames = StaffSpec.Actions.Single(a => a.Name == action).Frames;
            var line = Regex.Replace(m.Value, @"""file"":\s*""[^""]+""", "\"file\": \"own/heroes/" + StaffSpec.Stem + ".png\"");
            line = Regex.Replace(line, @"""action"":\s*""[^""]+""", "\"action\": \"" + action + "\"");
            line = Regex.Replace(line, @"""frame"":\s*\[[^\]]+\]", "\"frame\": [160, 192]");
            line = Regex.Replace(line, @"""origin"":\s*\[[^\]]+\]", "\"origin\": [80, 136]");
            line = Regex.Replace(line, @"""frames"":\s*\d+", "\"frames\": " + frames);
            count++; return line;
        });
        // 현재 lt의 사망은 sln_die를 공유한다. 외형마다 사망 정의가 따로 있다고 가정하지 않는다.
        if (count != definitions.Length) throw new InvalidDataException($"Expected {definitions.Length} existing hero definitions: {count}");
        var after = JsonNode.Parse(edited, documentOptions: read)!;
        if (!JsonNode.DeepEquals(before["sprite_sets"], after["sprite_sets"])) throw new InvalidDataException("Hero set IDs/timing changed");
        Directory.CreateDirectory(Path.Combine(pack, "Data/sprites"));
        File.WriteAllText(Path.Combine(pack, "Data/sprites/hero.json"), edited);
        File.WriteAllText(Path.Combine(pack, "binding-verification.json"), new JsonObject {
            ["look_ids"] = 9, ["sprite_definitions"] = count, ["set_ids_unchanged"] = true,
            ["simulation_timing_unchanged"] = true, ["new_cast_frames"] = 16, ["metadata_release"] = 10,
            ["source_hero_sha256"] = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(project, "Data/sprites/hero.json")))),
            ["runtime_integration_pending"] = true, ["runtime_integration"] = "Claude",
            ["note"] = "Staged artwork bindings only; phased playback, channel and tips launch remain runtime work" }.ToJsonString(StaffSpec.Json));
        Console.WriteLine("Prepared staged bindings for 9 look IDs; no live data changed; runtime integration pending");
    }
}
