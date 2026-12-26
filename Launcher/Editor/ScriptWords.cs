using System.Text.Json.Nodes;
using SteambirdsAi;
using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.Editor;

// The words the enemy AI files tell the map script: the action "Tell a word" aimed at the entrances or the exits (Server\Enemies.World.cs keeps
// them for the condition "A unit told the script a word"). The drop-down of that condition offers them, so a script and the AI of a boss agree on
// the spelling. Read from the AI files of the server folder and kept until one of them changes.
internal static class ScriptWords
{
    private static List<string> words = new List<string>();
    private static string stamp = "";

    public static IReadOnlyList<string> Told()
    {
        string folder = AiLibrary.BrainsPath(LauncherPaths.AiFolder);
        if (!Directory.Exists(folder)) return Array.Empty<string>();

        string[] files;
        try
        {
            files = Directory.GetFiles(folder, "*.json", SearchOption.AllDirectories);
        }
        catch (IOException)
        {
            return words;
        }
        long newest = 0;
        foreach (string file in files)
        {
            try { newest = Math.Max(newest, File.GetLastWriteTimeUtc(file).Ticks); } catch (IOException) { }
        }
        string now = folder + "|" + files.Length + "|" + newest;
        if (now == stamp) return words;

        var found = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string file in files)
        {
            string text;
            try { text = File.ReadAllText(file); } catch (IOException) { continue; }
            if (text.IndexOf("\"entrances\"", StringComparison.Ordinal) < 0 && text.IndexOf("\"exits\"", StringComparison.Ordinal) < 0) continue;
            JsonNode? root;
            try { root = JsonNode.Parse(text); } catch (System.Text.Json.JsonException) { continue; }
            Walk(root, found);
        }
        words = found.ToList();
        stamp = now;
        return words;
    }

    private static void Walk(JsonNode? node, SortedSet<string> into)
    {
        if (node is JsonObject obj)
        {
            if (Json.Str(obj, "do") == "send" && Json.Str(obj, "to") is "entrances" or "exits")
            {
                string name = Json.Str(obj, "name").Trim();
                if (name.Length > 0) into.Add(name);
            }
            foreach (KeyValuePair<string, JsonNode?> pair in obj) Walk(pair.Value, into);
        }
        else if (node is JsonArray array)
        {
            foreach (JsonNode? item in array) Walk(item, into);
        }
    }
}
