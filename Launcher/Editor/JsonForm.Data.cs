using System.Globalization;
using System.Text.Json.Nodes;

namespace SteambirdsLauncher.Editor;

// Reading and writing the values of a form in its JSON object, by the dotted path of a field.
internal sealed partial class JsonForm
{
    private static JsonNode? Read(JsonObject data, string path)
    {
        JsonObject? parent = Resolve(data, path, false, out string leaf);
        return parent?[leaf];
    }

    private static JsonObject? Resolve(JsonObject data, string path, bool create, out string leaf)
    {
        string[] parts = path.Split('.');
        JsonObject current = data;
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

    // Removes the field and the objects around it that became empty.
    private static void Remove(JsonObject data, string path)
    {
        JsonObject? parent = Resolve(data, path, false, out string leaf);
        if (parent == null) return;
        parent.Remove(leaf);

        string[] parts = path.Split('.');
        for (int depth = parts.Length - 1; depth >= 1; depth--)
        {
            JsonObject holder = data;
            for (int i = 0; i < depth - 1; i++) holder = (JsonObject)holder[parts[i]]!;
            if (holder[parts[depth - 1]] is JsonObject inner && inner.Count == 0) holder.Remove(parts[depth - 1]);
            else break;
        }
    }

    private static void Write(JsonObject data, string path, JsonNode value)
    {
        JsonObject parent = Resolve(data, path, true, out string leaf)!;
        parent[leaf] = value;
    }
}
