using System.Globalization;
using System.Text;
using System.Text.Json;

namespace SteambirdsLauncher.Core;

// What a recipe makes when the host says so ("outputs" of crafting.json): an item, an ingredient or a currency.
public sealed class CraftingOutputRule
{
    public const string TypeItem = "Item";
    public const string TypeIngredient = "Ingredient";
    public const string TypeCurrency = "Currency";

    public string Type { get; set; } = TypeItem;
    public string Id { get; set; } = "";
    public int Amount { get; set; } = 1;

    public CraftingOutputRule Copy() => new CraftingOutputRule { Type = Type, Id = Id, Amount = Amount };

    public static string NormalizeType(string? type)
    {
        if (string.Equals(type, TypeIngredient, StringComparison.OrdinalIgnoreCase)) return TypeIngredient;
        if (string.Equals(type, TypeCurrency, StringComparison.OrdinalIgnoreCase)) return TypeCurrency;
        return TypeItem;
    }
}

// crafting.json (Workshop crafting) as the launcher edits it: crafting on or off, the recipes turned off and the outputs the host set.
// The file keeps its comments: the two simple values are replaced where they are, and "outputs" is written again with the comment lines
// that stood above each recipe that stays (docs\crafting.md).
public sealed class CraftingRules
{
    public const string FileName = "crafting.json";

    public static string FilePath => LauncherPaths.ServerFile(FileName);

    public bool Enabled { get; set; } = true;

    // The recipe ids the Workshop leaves out, in the order of the file.
    public List<string> Disabled { get; } = new List<string>();

    // The outputs the file lists, and the order they were listed in (a new one goes last).
    public Dictionary<string, CraftingOutputRule> Outputs { get; } = new Dictionary<string, CraftingOutputRule>(StringComparer.Ordinal);
    private readonly List<string> outputOrder = new List<string>();

    public bool IsDisabled(string recipe) => Disabled.Contains(recipe, StringComparer.Ordinal);

    public void SetDisabled(string recipe, bool disabled)
    {
        if (disabled)
        {
            if (!IsDisabled(recipe)) Disabled.Add(recipe);
        }
        else
        {
            Disabled.RemoveAll(r => string.Equals(r, recipe, StringComparison.Ordinal));
        }
    }

    public void SetOutput(string recipe, CraftingOutputRule output)
    {
        if (!Outputs.ContainsKey(recipe)) outputOrder.Add(recipe);
        Outputs[recipe] = output;
    }

    public bool RemoveOutput(string recipe)
    {
        if (!Outputs.Remove(recipe)) return false;
        outputOrder.Remove(recipe);
        return true;
    }

    // True when the recipe has something of the host's: turned off, or an output of its own.
    public bool HasRule(string recipe) => IsDisabled(recipe) || Outputs.ContainsKey(recipe);

    // ------------------------------------------------------------------ reading

    public static CraftingRules Parse(string text)
    {
        var rules = new CraftingRules();
        using JsonDocument document = JsonDocument.Parse(text, JsoncFile.ParseOptions);
        JsonElement root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object) return rules;

        foreach (JsonProperty property in root.EnumerateObject())
        {
            JsonElement value = property.Value;
            switch (property.Name.ToLowerInvariant())
            {
                case "craftingenabled":
                    if (value.ValueKind == JsonValueKind.True) rules.Enabled = true;
                    else if (value.ValueKind == JsonValueKind.False) rules.Enabled = false;
                    break;
                case "disabledrecipes":
                    if (value.ValueKind != JsonValueKind.Array) break;
                    foreach (JsonElement entry in value.EnumerateArray())
                    {
                        string id = entry.ValueKind == JsonValueKind.String ? entry.GetString() ?? "" : "";
                        if (id.Length > 0 && !rules.IsDisabled(id)) rules.Disabled.Add(id);
                    }
                    break;
                case "outputs":
                    if (value.ValueKind != JsonValueKind.Object) break;
                    foreach (JsonProperty entry in value.EnumerateObject())
                    {
                        if (entry.Value.ValueKind != JsonValueKind.Object) continue;
                        var output = new CraftingOutputRule();
                        foreach (JsonProperty field in entry.Value.EnumerateObject())
                        {
                            switch (field.Name.ToLowerInvariant())
                            {
                                case "type":
                                    output.Type = CraftingOutputRule.NormalizeType(field.Value.ValueKind == JsonValueKind.String ? field.Value.GetString() : null);
                                    break;
                                case "id":
                                    output.Id = field.Value.ValueKind == JsonValueKind.String ? field.Value.GetString() ?? "" : "";
                                    break;
                                case "amount":
                                    output.Amount = ReadInt(field.Value, 1);
                                    break;
                            }
                        }
                        output.Amount = Math.Max(1, output.Amount);
                        rules.SetOutput(entry.Name, output);
                    }
                    break;
            }
        }
        return rules;
    }

    private static int ReadInt(JsonElement value, int fallback)
    {
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number)) return number;
        if (value.ValueKind == JsonValueKind.String && int.TryParse(value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out number)) return number;
        return fallback;
    }

    // ------------------------------------------------------------------ writing

    // The text of the file with this model's values in it: "craftingEnabled" and "disabledRecipes" where they are (added at the end when
    // the file lacks them) and "outputs" written again, each recipe that stays keeping the comment lines above it.
    public string Apply(string text, string newline)
    {
        string result = JsoncFile.ApplyChanges(text, new Dictionary<string, string>
        {
            ["craftingEnabled"] = JsoncFile.FormatBool(Enabled),
            ["disabledRecipes"] = DisabledRaw(newline),
            ["outputs"] = OutputsRaw(text, newline)
        }, out List<string> missing);
        if (missing.Count == 0) return result;

        // A key the file lacks goes at the end of the object.
        var values = new Dictionary<string, string>
        {
            ["craftingEnabled"] = JsoncFile.FormatBool(Enabled),
            ["disabledRecipes"] = DisabledRaw(newline),
            ["outputs"] = OutputsRaw("", newline)
        };
        return AppendMissing(result, values, missing, newline);
    }

    private string DisabledRaw(string newline)
    {
        if (Disabled.Count == 0) return "[]";
        var sb = new StringBuilder("[");
        for (int i = 0; i < Disabled.Count; i++)
            sb.Append(newline).Append("    ").Append(JsoncFile.FormatString(Disabled[i])).Append(i < Disabled.Count - 1 ? "," : "");
        return sb.Append(newline).Append("  ]").ToString();
    }

    private string OutputsRaw(string currentText, string newline)
    {
        if (outputOrder.Count == 0) return "{}";

        // The comment lines of a recipe that was taken out move down to the next recipe that stays, so a comment that explains a group of
        // them (the ingredient bundles) is not lost with the first one.
        var comments = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var carry = new List<string>();
        foreach ((string key, List<string> above) in CommentsAbove(currentText))
        {
            if (Outputs.ContainsKey(key) && !comments.ContainsKey(key))
            {
                comments[key] = carry.Concat(above).ToList();
                carry.Clear();
            }
            else carry.AddRange(above);
        }
        var sb = new StringBuilder("{");
        for (int i = 0; i < outputOrder.Count; i++)
        {
            string recipe = outputOrder[i];
            CraftingOutputRule output = Outputs[recipe];
            if (comments.TryGetValue(recipe, out List<string>? above))
            {
                foreach (string line in above) sb.Append(newline).Append("    ").Append(line);
            }
            sb.Append(newline).Append("    ").Append(JsoncFile.FormatString(recipe)).Append(": { \"type\": ")
              .Append(JsoncFile.FormatString(output.Type)).Append(", \"id\": ").Append(JsoncFile.FormatString(output.Id))
              .Append(", \"amount\": ").Append(Math.Max(1, output.Amount).ToString(CultureInfo.InvariantCulture)).Append(" }")
              .Append(i < outputOrder.Count - 1 ? "," : "");
        }
        return sb.Append(newline).Append("  }").ToString();
    }

    // The recipes of the "outputs" object of the file in order, each with the comment lines directly above it (trimmed).
    private static List<(string Key, List<string> Comments)> CommentsAbove(string text)
    {
        var map = new List<(string, List<string>)>();
        if (text.Length == 0) return map;
        try
        {
            JsoncProperty? outputs = JsoncFile.ReadTopLevel(text).FirstOrDefault(p => string.Equals(p.Key, "outputs", StringComparison.OrdinalIgnoreCase));
            if (outputs == null || outputs.Kind != JsoncKind.Object) return map;
            var pending = new List<string>();
            foreach (string raw in outputs.RawValue.Split('\n'))
            {
                string line = raw.Trim();
                if (line.StartsWith("//", StringComparison.Ordinal))
                {
                    pending.Add(line);
                    continue;
                }
                if (line.Length > 1 && line[0] == '"')
                {
                    int close = line.IndexOf('"', 1);
                    if (close > 1 && line.Substring(close + 1).TrimStart().StartsWith(":", StringComparison.Ordinal))
                    {
                        map.Add((line.Substring(1, close - 1), pending.ToList()));
                        pending.Clear();
                    }
                }
            }
        }
        catch (Exception)
        {
            // A file that cannot be read keeps no comments: the outputs are written without them.
        }
        return map;
    }

    private static string AppendMissing(string text, IReadOnlyDictionary<string, string> values, IEnumerable<string> missing, string newline)
    {
        int end = text.LastIndexOf('}');
        if (end < 0) return text;
        string before = text.Substring(0, end).TrimEnd();
        var sb = new StringBuilder(before);
        bool needsComma = before.Length > 0 && before[^1] != '{' && before[^1] != ',';
        foreach (string key in missing)
        {
            if (!values.TryGetValue(key, out string? raw)) continue;
            if (needsComma) sb.Append(',');
            sb.Append(newline).Append("  ").Append(JsoncFile.FormatString(key)).Append(": ").Append(raw);
            needsComma = true;
        }
        sb.Append(newline).Append(text.Substring(end));
        return sb.ToString();
    }
}
