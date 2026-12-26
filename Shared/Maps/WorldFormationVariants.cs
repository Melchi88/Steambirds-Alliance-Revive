using System.Text.Json;
using System.Text.Json.Serialization;

namespace SteambirdsShared;

// Which formation a unit of a biome is born with when it leads a group or spawns alone.
//
// world-enemies.json "formations" is { unit: id } or { unit: [id, id] }. One id is written as a string.
// A host entry replaces the built-in list, including a single id. No entry, and no AI picked for that unit,
// uses the built-in list (City Ruins keeps trainA01 as both train forms).
//
// A spawn with one form uses it. Several forms are a random pick, except when the spawn fills the biome's
// minimum and that minimum covers every form: the biome then keeps one of each, and a later spawn fills the
// form that is missing. The server and the launcher both read this.
public static class WorldFormationVariants
{
    public const string TrainRegion = "beach";
    public const string TrainUnit = "trainA01";
    public const string TrainLong = "shield_convoy";
    public const string TrainShort = "shield_convoy_2";

    private static readonly string[] TrainForms = { TrainLong, TrainShort };

    // The forms a biome keeps when the host has not named any (empty = none).
    public static IReadOnlyList<string> BuiltInOf(string region, string unit)
    {
        if (region.Equals(TrainRegion, StringComparison.OrdinalIgnoreCase) &&
            unit.Equals(TrainUnit, StringComparison.OrdinalIgnoreCase))
            return TrainForms;
        return Array.Empty<string>();
    }

    // The forms that apply: the host's list when the file names the unit, otherwise none when the host picked an AI,
    // otherwise the built-in list.
    public static List<string> Effective(string region, string unit, IReadOnlyDictionary<string, List<string>>? host, bool hostPickedAi)
    {
        if (host != null)
        {
            foreach (KeyValuePair<string, List<string>> pair in host)
            {
                if (pair.Key.Equals(unit, StringComparison.OrdinalIgnoreCase))
                    return Clean(pair.Value);
            }
        }
        if (hostPickedAi) return new List<string>();
        return Clean(BuiltInOf(region, unit));
    }

    // True when a minimum spawn keeps one of each form alive (two trains in City Ruins).
    public static bool KeepsOneOfEach(int minimum, int formCount) => formCount >= 2 && minimum >= formCount;

    // The form to spawn. Null when the unit has no listed form (the AI or the unit binding decides).
    // forMinimum: this spawn fills the biome minimum, so a missing form is chosen before a random one.
    public static string? Choose(IReadOnlyList<string> forms, int minimum, bool forMinimum, IReadOnlyDictionary<string, int>? alive, int randomIndex)
    {
        if (forms == null || forms.Count == 0) return null;
        if (forms.Count == 1) return forms[0];
        if (forMinimum && KeepsOneOfEach(minimum, forms.Count))
        {
            foreach (string id in forms)
            {
                if (CountOf(alive, id) <= 0) return id;
            }
        }
        int index = (int)((uint)randomIndex % (uint)forms.Count);
        return forms[index];
    }

    // The same ids in the same order (capitals ignored). Used so the built-in pair is not written back.
    public static bool SameIds(IReadOnlyList<string>? left, IReadOnlyList<string>? right)
    {
        if (left == null || right == null) return left == null && right == null;
        if (left.Count != right.Count) return false;
        for (int i = 0; i < left.Count; i++)
        {
            if (!left[i].Equals(right[i], StringComparison.OrdinalIgnoreCase)) return false;
        }
        return true;
    }

    // Trims, drops blanks and repeats. The first spelling of an id is the one that is kept.
    public static List<string> Clean(IEnumerable<string>? ids)
    {
        var list = new List<string>();
        if (ids == null) return list;
        foreach (string raw in ids)
        {
            string id = (raw ?? "").Trim();
            if (id.Length == 0) continue;
            if (list.Any(existing => existing.Equals(id, StringComparison.OrdinalIgnoreCase))) continue;
            list.Add(id);
        }
        return list;
    }

    private static int CountOf(IReadOnlyDictionary<string, int>? alive, string id)
    {
        if (alive == null) return 0;
        foreach (KeyValuePair<string, int> pair in alive)
        {
            if (pair.Key.Equals(id, StringComparison.OrdinalIgnoreCase)) return pair.Value;
        }
        return 0;
    }
}

// Reads and writes world-enemies.json "formations": one id is a string, several are an array.
public sealed class FormationMapConverter : JsonConverter<Dictionary<string, List<string>>>
{
    public override Dictionary<string, List<string>> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var map = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        if (reader.TokenType == JsonTokenType.Null) return map;
        if (reader.TokenType != JsonTokenType.StartObject)
            throw new JsonException(Msg.T("formations must be an object of unit name to a formation id or a list of ids."));
        while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
        {
            if (reader.TokenType != JsonTokenType.PropertyName) continue;
            string key = (reader.GetString() ?? "").Trim();
            if (!reader.Read()) break;
            List<string> ids = ReadIds(ref reader);
            if (key.Length > 0 && ids.Count > 0) map[key] = ids;
        }
        return map;
    }

    public override void Write(Utf8JsonWriter writer, Dictionary<string, List<string>> value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        if (value != null)
        {
            foreach (KeyValuePair<string, List<string>> pair in value)
            {
                List<string> ids = WorldFormationVariants.Clean(pair.Value);
                if (pair.Key.Trim().Length == 0 || ids.Count == 0) continue;
                writer.WritePropertyName(pair.Key.Trim());
                if (ids.Count == 1)
                {
                    writer.WriteStringValue(ids[0]);
                    continue;
                }
                writer.WriteStartArray();
                foreach (string id in ids) writer.WriteStringValue(id);
                writer.WriteEndArray();
            }
        }
        writer.WriteEndObject();
    }

    private static List<string> ReadIds(ref Utf8JsonReader reader)
    {
        if (reader.TokenType == JsonTokenType.String)
            return WorldFormationVariants.Clean(new[] { reader.GetString() ?? "" });
        if (reader.TokenType == JsonTokenType.StartArray)
        {
            var ids = new List<string>();
            while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
            {
                if (reader.TokenType == JsonTokenType.String) ids.Add(reader.GetString() ?? "");
                else reader.Skip();
            }
            return WorldFormationVariants.Clean(ids);
        }
        reader.Skip();
        return new List<string>();
    }
}
