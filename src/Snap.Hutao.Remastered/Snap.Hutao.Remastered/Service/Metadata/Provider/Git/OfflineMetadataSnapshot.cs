// Licensed under the MIT license.

using System.IO;
using System.Text.Json;

namespace Snap.Hutao.Remastered.Service.Metadata.Provider.Git;

// Read-only structural checks, not publisher authentication. Use only trusted data.
internal static class OfflineMetadataSnapshot
{
    public static bool IsComplete(string folder, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        try
        {
            using JsonDocument document = Read(Path.Combine(folder, "Meta.json"));
            JsonElement index = document.RootElement;
            if (index.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            foreach (MetadataCategory category in MetadataCategories.All)
            {
                token.ThrowIfCancellationRequested();
                if (!category.IsScattered)
                {
                    if (!index.TryGetProperty(category.Name, out _)) return false;
                    using JsonDocument list = Read(Path.Combine(folder, category.Name + ".json"));
                    if (list.RootElement.ValueKind != JsonValueKind.Array) return false;
                    if (category.Name is "Material" or "Weapon" or "Achievement" && list.RootElement.GetArrayLength() == 0) return false;
                    continue;
                }

                // Use only host-defined directories. Never use an index key as a file path.
                string prefix = category.Name + "/";
                HashSet<string> expected = new(StringComparer.Ordinal);
                foreach (JsonProperty key in index.EnumerateObject())
                {
                    if (key.Name.StartsWith(prefix, StringComparison.Ordinal) && !expected.Add(key.Name)) return false;
                }

                if (expected.Count == 0) return false;
                foreach (string path in Directory.EnumerateFiles(Path.Combine(folder, category.Name), "*.json"))
                {
                    token.ThrowIfCancellationRequested();
                    if (!expected.Remove(prefix + Path.GetFileNameWithoutExtension(path))) return false;
                    using JsonDocument entry = Read(path);
                    if (entry.RootElement.ValueKind != JsonValueKind.Object) return false;
                }

                if (expected.Count != 0) return false;
            }

            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return false;
        }
    }

    private static JsonDocument Read(string path)
    {
        using FileStream input = File.OpenRead(path);
        if (input.Length is <= 0 or > 32 * 1024 * 1024) throw new IOException("Invalid metadata file size.");
        return JsonDocument.Parse(input);
    }
}
