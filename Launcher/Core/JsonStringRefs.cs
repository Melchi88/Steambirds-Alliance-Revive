using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SteambirdsLauncher.Core;

// Where a string value sits in a JSON file: the names of the properties from the top of the file down to it
// ("types", "boss1", "ai"), with "[]" for an element of an array. The replacer answers the new text of the value,
// or null to leave it as it is.
internal delegate string? JsonRefReplacer(IReadOnlyList<string> path, string value);

// Changes string values of a JSON file by where they are. The text of the file is kept as it was (comments, spaces, order):
// only the values that change are written again. The server's config files are written by hand and documented in
// comments, so they must never go through a parse and serialize round trip.
internal static class JsonStringRefs
{
    public const string Any = "*";
    public const string Item = "[]";

    // True when the path is exactly this one ("*" matches any single name).
    public static bool Is(IReadOnlyList<string> path, params string[] pattern)
    {
        if (path.Count != pattern.Length) return false;
        for (int i = 0; i < pattern.Length; i++)
        {
            if (pattern[i] != Any && !string.Equals(pattern[i], path[i], StringComparison.Ordinal)) return false;
        }
        return true;
    }

    // The text with the values the replacer changed. Throws JsonException when the text is not JSON.
    public static string Replace(string text, JsonRefReplacer replacer, out int count)
    {
        count = 0;
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        var reader = new Utf8JsonReader(bytes, new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        // One entry per open container: the property whose value is being read (an object), or "[]" (an array).
        var path = new List<string>();
        var edits = new List<(int Start, int Length, byte[] With)>();
        while (reader.Read())
        {
            switch (reader.TokenType)
            {
                case JsonTokenType.StartObject:
                    path.Add("");
                    break;
                case JsonTokenType.StartArray:
                    path.Add(Item);
                    break;
                case JsonTokenType.EndObject:
                case JsonTokenType.EndArray:
                    path.RemoveAt(path.Count - 1);
                    break;
                case JsonTokenType.PropertyName:
                    path[path.Count - 1] = reader.GetString() ?? "";
                    break;
                case JsonTokenType.String:
                {
                    if (reader.ValueIsEscaped) break;
                    string value = reader.GetString() ?? "";
                    string? replaced = replacer(path, value);
                    if (replaced == null || replaced == value) break;
                    // TokenStartIndex is the opening quote; the value runs from the next byte for ValueSpan.Length bytes.
                    edits.Add(((int)reader.TokenStartIndex + 1, reader.ValueSpan.Length, JsonEncodedText.Encode(replaced).EncodedUtf8Bytes.ToArray()));
                    break;
                }
            }
        }
        if (edits.Count == 0) return text;

        var output = new List<byte>(bytes.Length + 16);
        int at = 0;
        foreach ((int start, int length, byte[] with) in edits)
        {
            output.AddRange(new ArraySegment<byte>(bytes, at, start - at));
            output.AddRange(with);
            at = start + length;
        }
        output.AddRange(new ArraySegment<byte>(bytes, at, bytes.Length - at));
        count = edits.Count;
        return Encoding.UTF8.GetString(output.ToArray());
    }

    // The same on a tree that is open in memory (an AI file or a map in an editor). Returns how many values changed.
    public static int Replace(JsonNode? node, JsonRefReplacer replacer)
    {
        return Walk(node, new List<string>(), replacer);
    }

    private static int Walk(JsonNode? node, List<string> path, JsonRefReplacer replacer)
    {
        int count = 0;
        if (node is JsonObject obj)
        {
            foreach (KeyValuePair<string, JsonNode?> pair in obj.ToList())
            {
                path.Add(pair.Key);
                if (pair.Value is JsonValue value && value.TryGetValue(out string? text) && text != null)
                {
                    string? replaced = replacer(path, text);
                    if (replaced != null && replaced != text)
                    {
                        obj[pair.Key] = replaced;
                        count++;
                    }
                }
                else count += Walk(pair.Value, path, replacer);
                path.RemoveAt(path.Count - 1);
            }
        }
        else if (node is JsonArray array)
        {
            for (int i = 0; i < array.Count; i++)
            {
                path.Add(Item);
                JsonNode? element = array[i];
                if (element is JsonValue value && value.TryGetValue(out string? text) && text != null)
                {
                    string? replaced = replacer(path, text);
                    if (replaced != null && replaced != text)
                    {
                        array[i] = replaced;
                        count++;
                    }
                }
                else count += Walk(element, path, replacer);
                path.RemoveAt(path.Count - 1);
            }
        }
        return count;
    }
}
