using System.Text.Json.Nodes;

namespace SteambirdsLauncher.Editor;

// Reading and writing the fields of a script object by path ("gateNear.gate" is the field "gate" of the object "gateNear"),
// and keeping the "script" section out of the file while it holds nothing.
internal static class ScriptJson
{
    public static JsonNode? Get(JsonObject target, string path)
    {
        JsonObject? parent = Resolve(target, path, false, out string leaf);
        return parent?[leaf];
    }

    public static void Set(JsonObject target, string path, JsonNode value)
    {
        JsonObject parent = Resolve(target, path, true, out string leaf)!;
        parent[leaf] = value;
    }

    // Removes the field and the objects around it that became empty.
    public static void Clear(JsonObject target, string path)
    {
        string[] parts = path.Split('.');
        var chain = new List<JsonObject> { target };
        for (int i = 0; i < parts.Length - 1; i++)
        {
            if (chain[i][parts[i]] is not JsonObject child) return;
            chain.Add(child);
        }
        chain[chain.Count - 1].Remove(parts[parts.Length - 1]);
        for (int depth = parts.Length - 1; depth >= 1; depth--)
        {
            if (chain[depth].Count != 0) break;
            chain[depth - 1].Remove(parts[depth - 1]);
        }
    }

    private static JsonObject? Resolve(JsonObject target, string path, bool create, out string leaf)
    {
        string[] parts = path.Split('.');
        JsonObject current = target;
        for (int i = 0; i < parts.Length - 1; i++)
        {
            if (current[parts[i]] is JsonObject child)
            {
                current = child;
                continue;
            }
            if (!create)
            {
                leaf = "";
                return null;
            }
            child = new JsonObject();
            current[parts[i]] = child;
            current = child;
        }
        leaf = parts[parts.Length - 1];
        return current;
    }

    // A script with no rule, no spawn and nothing else in it is not written: the server would start a runner that does nothing.
    // Empty lists and dictionaries inside it go too. Returns true when something was removed.
    public static bool Prune(JsonObject root)
    {
        if (root["script"] is not JsonObject script) return false;
        bool changed = false;
        foreach (string key in script.Select(p => p.Key).ToList())
        {
            bool empty = script[key] switch
            {
                JsonArray array => array.Count == 0,
                JsonObject obj => obj.Count == 0,
                JsonValue value => value.TryGetValue(out string? text) && string.IsNullOrEmpty(text),
                _ => false
            };
            if (!empty) continue;
            script.Remove(key);
            changed = true;
        }
        if (script.Count == 0)
        {
            root.Remove("script");
            changed = true;
        }
        return changed;
    }
}
