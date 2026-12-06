using System.Text.Json;

namespace SteambirdsLauncher.Core;

// The names of the items of the game: server\catalog\item_catalog.json, which the server writes when it starts (docs\items-and-loot.md).
// Used by the pickers that ask for an item id. Without the file (the server never ran) the list is empty and an id can still be typed.
public static class ItemCatalogNames
{
    public static string FilePath => LauncherPaths.ServerFile(Path.Combine("catalog", "item_catalog.json"));

    // Item id to display name, in the order of the catalog.
    public static Dictionary<string, string> Load()
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            if (!File.Exists(FilePath)) return result;
            using JsonDocument document = JsonDocument.Parse(TextFiles.ReadShared(FilePath));
            if (document.RootElement.ValueKind != JsonValueKind.Object ||
                !document.RootElement.TryGetProperty("items", out JsonElement items) || items.ValueKind != JsonValueKind.Array)
                return result;
            foreach (JsonElement item in items.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("id", out JsonElement id) || id.ValueKind != JsonValueKind.String) continue;
                string key = id.GetString() ?? "";
                if (key.Length == 0) continue;
                string name = item.TryGetProperty("name", out JsonElement n) && n.ValueKind == JsonValueKind.String ? n.GetString() ?? "" : "";
                result[key] = name;
            }
        }
        catch (Exception)
        {
            // Not readable: the list stays empty.
        }
        return result;
    }
}
