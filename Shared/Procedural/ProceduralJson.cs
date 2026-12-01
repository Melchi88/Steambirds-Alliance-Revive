using System;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SteambirdsProcedural;

// Small readers for the room and dungeon files: a missing or wrongly typed value reads as "not there", never throws.
internal static class ProceduralJson
{
    public static readonly JsonDocumentOptions Options = new JsonDocumentOptions
    {
        CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true
    };

    public static string Text(JsonNode? node) => node is JsonValue v && v.TryGetValue(out string? s) && s != null ? s : "";

    public static bool Number(JsonNode? node, out int value)
    {
        value = 0;
        if (node is JsonValue v)
        {
            if (v.TryGetValue(out int i))
            {
                value = i;
                return true;
            }
            if (v.TryGetValue(out double d) && d == Math.Floor(d) && Math.Abs(d) < int.MaxValue)
            {
                value = (int)d;
                return true;
            }
        }
        return false;
    }

    public static bool Double(JsonNode? node, out double value)
    {
        value = 0;
        return node is JsonValue v && v.TryGetValue(out value);
    }

    public static bool Bool(JsonNode? node, out bool value)
    {
        value = false;
        return node is JsonValue v && v.TryGetValue(out value);
    }
}
