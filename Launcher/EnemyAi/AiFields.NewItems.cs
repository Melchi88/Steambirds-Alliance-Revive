using System.Globalization;
using System.Text.Json.Nodes;
using SteambirdsAi;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;

namespace SteambirdsLauncher.EnemyAi;

// AI editor fields: the new states, transitions, conditions, behaviors and brains, and the path points.
internal static partial class AiFields
{
    // ------------------------------------------------------------------ new things

    public static JsonObject NewState(IEnumerable<string> existing)
    {
        return new JsonObject
        {
            ["id"] = AiCatalog.UniqueStateId("state", existing),
            ["move"] = new JsonObject { ["mode"] = "orbit", ["distance"] = 14, ["speed"] = 0.7 },
            ["fire"] = new JsonObject { ["enabled"] = true }
        };
    }

    // A copy of a state never keeps the name of the original: "attack" becomes "attack_copy", then "attack_copy_2", "attack_copy_3"...
    // (a copy of "attack_copy" or "attack_copy_2" is numbered too, never "attack_copy_copy"). Its transitions are kept as they are.
    public static JsonObject CopyState(JsonObject source, IEnumerable<string> existing)
    {
        var copy = (JsonObject)source.DeepClone();
        copy["id"] = AiCatalog.UniqueStateId(CopyName(Json.Str(source, "id").Trim()), existing);
        return copy;
    }

    private static string CopyName(string id)
    {
        if (id.Length == 0) return "state_copy";
        System.Text.RegularExpressions.Match numbered = System.Text.RegularExpressions.Regex.Match(id, "^(.*_copy)(_[0-9]+)?$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return numbered.Success && numbered.Groups[1].Value.Length > "_copy".Length ? numbered.Groups[1].Value : id + "_copy";
    }

    public static JsonObject NewTransition(string to)
    {
        return new JsonObject
        {
            ["to"] = to,
            ["when"] = new JsonArray(new JsonObject { ["type"] = "timeInState", ["value"] = 3 })
        };
    }

    public static JsonObject NewDeathSummon()
    {
        return new JsonObject { ["unit"] = "", ["place"] = "here", ["count"] = 1 };
    }

    public static JsonObject NewCondition()
    {
        return new JsonObject { ["type"] = "timeInState", ["value"] = 3 };
    }

    public static JsonObject NewBehavior(string name)
    {
        return new JsonObject
        {
            ["name"] = name,
            ["author"] = "",
            ["description"] = "",
            ["move"] = new JsonObject { ["mode"] = "orbit", ["distance"] = 14, ["deviation"] = 30, ["speed"] = 0.7, ["farSpeed"] = 1 },
            ["fire"] = new JsonObject { ["enabled"] = true }
        };
    }

    public static JsonObject NewBrain(string name)
    {
        return new JsonObject
        {
            ["name"] = name,
            ["author"] = "",
            ["description"] = "",
            ["initial"] = "wait",
            ["states"] = new JsonArray(
                new JsonObject
                {
                    ["id"] = "wait",
                    ["move"] = new JsonObject { ["mode"] = "wander", ["distance"] = 10, ["interval"] = 5, ["speed"] = 0.45 },
                    ["fire"] = new JsonObject { ["enabled"] = false },
                    ["transitions"] = new JsonArray(new JsonObject
                    {
                        ["to"] = "attack",
                        ["when"] = new JsonArray(new JsonObject { ["type"] = "playerWithin", ["value"] = 60 })
                    })
                },
                new JsonObject
                {
                    ["id"] = "attack",
                    ["move"] = new JsonObject { ["mode"] = "orbit", ["distance"] = 14, ["deviation"] = 30, ["speed"] = 0.7, ["farSpeed"] = 1 },
                    ["fire"] = new JsonObject { ["enabled"] = true },
                    ["transitions"] = new JsonArray(new JsonObject
                    {
                        ["to"] = "wait",
                        ["when"] = new JsonArray(new JsonObject { ["type"] = "hasTarget", ["not"] = true })
                    })
                })
        };
    }

    private static string ReadPathPoints(JsonObject state)
    {
        if (state["move"] is not JsonObject move || move["points"] is not JsonArray points) return "";
        var lines = new List<string>();
        foreach (JsonNode? node in points)
        {
            if (node is JsonObject point)
                lines.Add(point["x"]?.ToString() + " " + point["y"]?.ToString());
            else if (node is JsonArray pair && pair.Count >= 2)
                lines.Add(pair[0]?.ToString() + " " + pair[1]?.ToString());
        }
        return string.Join("\r\n", lines);
    }

    private static void WritePathPoints(JsonObject state, string text)
    {
        JsonObject move = state["move"] as JsonObject ?? new JsonObject();
        state["move"] = move;
        var points = new JsonArray();
        foreach (string line in text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            string[] parts = line.Split(new[] { ' ', ',', '\t', ';' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2) continue;
            if (!float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float x)) continue;
            if (!float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float y)) continue;
            points.Add(new JsonObject { ["x"] = x, ["y"] = y });
        }
        if (points.Count == 0) move.Remove("points");
        else move["points"] = points;
    }
}
