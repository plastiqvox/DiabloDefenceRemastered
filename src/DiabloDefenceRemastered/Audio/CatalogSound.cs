using System.Security.Cryptography;
using System.Text.Json;
using DiabloDefenceRemastered.Core.Data.Registry;

namespace DiabloDefenceRemastered.Audio;

internal abstract record CatalogEntry(string Category, string Name);

internal sealed record SoundProposal(string Category, string Name, string Id, string Priority, string Trigger, string Design)
    : CatalogEntry(Category, Name);

/// <summary>청음 화면에서만 읽는다. tools/export_sound_catalog.py처럼 파일 단위로 묶고 실제 파일과 출처를 대조한다.</summary>
internal sealed record CatalogSound(string File, string Ids, bool Music, string Category, string Name,
    string Provider, string Model) : CatalogEntry(Category, Name)
{
    public static Task<CatalogSound[]> LoadAsync(GameDefs defs, string root, CancellationToken token)
    {
        var files = defs.Sounds.All.SelectMany(s => s.Files.Select(file => (File: file, s.Id, Music: false)))
            .Concat(defs.Music.All.Select(m => (m.File, m.Id, Music: true)))
            .GroupBy(s => s.File).ToArray();
        return Task.Run(() =>
        {
            var dir = Path.Combine(AppContext.BaseDirectory, "SoundCatalog");
            using var catalog = JsonDocument.Parse(System.IO.File.ReadAllBytes(Path.Combine(dir, "audio-sources.json")));
            using var effects = JsonDocument.Parse(System.IO.File.ReadAllBytes(Path.Combine(dir, "elevenlabs-sfx.json")));
            var labels = catalog.RootElement.GetProperty("labels");
            var sources = catalog.RootElement.GetProperty("sources").EnumerateObject()
                .ToDictionary(x => x.Name, x => (Provider: Text(x.Value, "provider"),
                    Model: Text(x.Value, "model"), Hash: Text(x.Value, "sha256")));
            foreach (var item in effects.RootElement.GetProperty("files").EnumerateArray())
                if (item.TryGetProperty("generation_id", out var id) && !string.IsNullOrEmpty(id.GetString()))
                    sources[Text(item, "path")] = ("ElevenLabs", Text(effects.RootElement, "model"), Text(item, "sha256"));

            return files.Select(group =>
            {
                token.ThrowIfCancellationRequested();
                var file = group.Key;
                var labeled = labels.TryGetProperty(file, out var label);
                var provider = "미확인";
                var model = "출처 미등록";
                if (sources.TryGetValue(file, out var source))
                {
                    try
                    {
                        using var stream = System.IO.File.OpenRead(Path.Combine(root, file));
                        if (Convert.ToHexStringLower(SHA256.HashData(stream)) == source.Hash)
                            (provider, model) = (source.Provider, source.Model);
                        else model = "등록된 파일과 다름";
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        model = "파일을 읽을 수 없음";
                    }
                }
                return new CatalogSound(file, string.Join(" / ", group.Select(s => s.Id)), group.Any(s => s.Music),
                    labeled ? label[0].GetString()! : "기타", labeled ? label[1].GetString()! : Path.GetFileNameWithoutExtension(file),
                    provider, model);
            }).ToArray();
        }, token);
    }

    private static string Text(JsonElement item, string key) => item.GetProperty(key).GetString()!;
}
