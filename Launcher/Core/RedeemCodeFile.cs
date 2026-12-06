using System.Globalization;
using System.Text.Json;
using SteambirdsShared;

namespace SteambirdsLauncher.Core;

// One redeem code of redeem-codes.json (Server\Codes\RedeemCodeSettings.cs reads the same file; docs\redeem-codes.md).
public sealed class RedeemCodeEntry
{
    public string Code { get; set; } = "";
    public string Message { get; set; } = "";
    public int MaxUses { get; set; }
    public bool OneUsePerAccount { get; set; } = true;
    public string NotBefore { get; set; } = "";
    public string Expires { get; set; } = "";
    public int PlaneXp { get; set; }
    public int PilotXp { get; set; }
    public Dictionary<string, int> Currencies { get; set; } = new Dictionary<string, int>(StringComparer.Ordinal);
    public Dictionary<string, int> Ingredients { get; set; } = new Dictionary<string, int>(StringComparer.Ordinal);
    public List<string> Items { get; set; } = new List<string>();

    // The code the server compares (no spaces, upper case).
    public string Key => RedeemCodeRules.Normalize(Code);

    public RedeemCodeEntry Clone() => new RedeemCodeEntry
    {
        Code = Code,
        Message = Message,
        MaxUses = MaxUses,
        OneUsePerAccount = OneUsePerAccount,
        NotBefore = NotBefore,
        Expires = Expires,
        PlaneXp = PlaneXp,
        PilotXp = PilotXp,
        Currencies = new Dictionary<string, int>(Currencies, StringComparer.Ordinal),
        Ingredients = new Dictionary<string, int>(Ingredients, StringComparer.Ordinal),
        Items = new List<string>(Items)
    };

    // Same order of checks as the server (Server\Codes\RedeemCodes.cs): a date that is not understood is ignored there too.
    public RedeemCodeState StateAt(DateTime utcNow, int uses)
    {
        if (RedeemCodeRules.TryDate(NotBefore, out DateTime from) && utcNow < from) return RedeemCodeState.NotYet;
        if (RedeemCodeRules.TryDate(Expires, out DateTime until) && utcNow > until) return RedeemCodeState.Expired;
        if (MaxUses > 0 && uses >= MaxUses) return RedeemCodeState.UsedUp;
        return RedeemCodeState.Active;
    }

    // What the code gives, in one short line for the list.
    public string GivesText()
    {
        var parts = new List<string>();
        if (PlaneXp > 0) parts.Add(L.F("{0} plane XP", PlaneXp.ToString("N0", CultureInfo.CurrentCulture)));
        if (PilotXp > 0) parts.Add(L.F("{0} pilot XP", PilotXp.ToString("N0", CultureInfo.CurrentCulture)));
        foreach (KeyValuePair<string, int> pair in Currencies.Where(p => p.Value > 0)) parts.Add(pair.Value.ToString("N0", CultureInfo.CurrentCulture) + " " + pair.Key);
        foreach (KeyValuePair<string, int> pair in Ingredients.Where(p => p.Value > 0)) parts.Add(pair.Value.ToString("N0", CultureInfo.CurrentCulture) + " " + pair.Key);
        if (Items.Count > 0) parts.Add(L.F("{0} item(s)", Items.Count));
        return string.Join(", ", parts);
    }
}

public enum RedeemCodeState { Active, NotYet, Expired, UsedUp }

// What redeem-codes.json says. The Redeem codes page edits this model and writes the three top-level values back with JsoncFile,
// so the comments above the keys stay as they are (the comments inside the "codes" list are not kept: the list is written again).
public sealed class RedeemCodeFile
{
    public const string FileName = "redeem-codes.json";

    public bool Enabled { get; set; } = true;
    public int MaxWrongTriesPerMinute { get; set; } = 5;
    public List<RedeemCodeEntry> Codes { get; } = new List<RedeemCodeEntry>();

    public static string FilePath => LauncherPaths.ServerFile(FileName);

    // The file the launcher writes when the server has not made one yet (the server's own has a longer comment with an example).
    public static string NewFileText(string newline) =>
        "// Redeem codes: the \"Redeem code\" button of the game's Options menu and /redeem CODE. Edited with the Redeem codes page of the launcher;" + newline +
        "// every key is explained in docs\\redeem-codes.md. The server reads this file again by itself." + newline +
        "{" + newline +
        "  \"enabled\": true," + newline +
        "  \"maxWrongTriesPerMinute\": 5," + newline +
        "  \"codes\": []" + newline +
        "}" + newline;

    // ------------------------------------------------------------------ reading

    public static RedeemCodeFile Parse(string text)
    {
        var file = new RedeemCodeFile();
        using JsonDocument document = JsonDocument.Parse(text, JsoncFile.ParseOptions);
        JsonElement root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object) return file;

        foreach (JsonProperty property in root.EnumerateObject())
        {
            switch (property.Name.ToLowerInvariant())
            {
                case "enabled":
                    file.Enabled = ReadBool(property.Value, true);
                    break;
                case "maxwrongtriesperminute":
                    file.MaxWrongTriesPerMinute = Math.Clamp(ReadInt(property.Value, 5), 1, 100);
                    break;
                case "codes":
                    if (property.Value.ValueKind == JsonValueKind.Array)
                        foreach (JsonElement element in property.Value.EnumerateArray())
                            if (element.ValueKind == JsonValueKind.Object) file.Codes.Add(ReadCode(element));
                    break;
            }
        }
        return file;
    }

    private static RedeemCodeEntry ReadCode(JsonElement element)
    {
        var entry = new RedeemCodeEntry();
        foreach (JsonProperty field in element.EnumerateObject())
        {
            switch (field.Name.ToLowerInvariant())
            {
                case "code": entry.Code = RedeemCodeRules.Normalize(ReadString(field.Value)); break;
                case "message": entry.Message = ReadString(field.Value).Trim(); break;
                case "maxuses": entry.MaxUses = Math.Max(0, ReadInt(field.Value, 0)); break;
                case "oneuseperaccount": entry.OneUsePerAccount = ReadBool(field.Value, true); break;
                case "notbefore": entry.NotBefore = ReadString(field.Value).Trim(); break;
                case "expires": entry.Expires = ReadString(field.Value).Trim(); break;
                case "planexp": entry.PlaneXp = Math.Max(0, ReadInt(field.Value, 0)); break;
                case "pilotxp": entry.PilotXp = Math.Max(0, ReadInt(field.Value, 0)); break;
                case "currencies": entry.Currencies = ReadAmounts(field.Value); break;
                case "ingredients": entry.Ingredients = ReadAmounts(field.Value); break;
                case "items":
                    if (field.Value.ValueKind == JsonValueKind.Array)
                        foreach (JsonElement item in field.Value.EnumerateArray())
                            if (item.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(item.GetString())) entry.Items.Add(item.GetString()!.Trim());
                    break;
            }
        }
        return entry;
    }

    private static Dictionary<string, int> ReadAmounts(JsonElement value)
    {
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        if (value.ValueKind != JsonValueKind.Object) return result;
        foreach (JsonProperty pair in value.EnumerateObject())
        {
            int amount = ReadInt(pair.Value, 0);
            if (!string.IsNullOrWhiteSpace(pair.Name) && amount > 0) result[pair.Name.Trim()] = amount;
        }
        return result;
    }

    private static string ReadString(JsonElement value) => value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";

    private static bool ReadBool(JsonElement value, bool fallback)
    {
        if (value.ValueKind == JsonValueKind.True) return true;
        if (value.ValueKind == JsonValueKind.False) return false;
        if (value.ValueKind == JsonValueKind.String && bool.TryParse(value.GetString(), out bool parsed)) return parsed;
        return fallback;
    }

    private static int ReadInt(JsonElement value, int fallback)
    {
        if (value.ValueKind == JsonValueKind.Number) return value.TryGetInt32(out int whole) ? whole : (int)Math.Round(value.GetDouble());
        if (value.ValueKind == JsonValueKind.String && int.TryParse(value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed)) return parsed;
        return fallback;
    }

    // ------------------------------------------------------------------ checking

    // What would go wrong in the game, one line each. An empty list means the file can be saved.
    public List<string> Problems()
    {
        var problems = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        int position = 0;
        foreach (RedeemCodeEntry entry in Codes)
        {
            position++;
            string key = entry.Key;
            string name = key.Length > 0 ? key : L.F("code number {0}", position);
            if (key.Length == 0) problems.Add(L.F("{0} has no text: type the code the player will type.", name));
            else if (!seen.Add(key)) problems.Add(L.F("{0} appears twice (capital letters and spaces do not count): the server keeps only the first.", key));
            if (entry.NotBefore.Length > 0 && !RedeemCodeRules.TryDate(entry.NotBefore, out _)) problems.Add(L.F("{0}: \"{1}\" is not a date (use 2026-12-24 or 2026-12-24T18:00:00Z).", name, entry.NotBefore));
            if (entry.Expires.Length > 0 && !RedeemCodeRules.TryDate(entry.Expires, out _)) problems.Add(L.F("{0}: \"{1}\" is not a date (use 2026-12-24 or 2026-12-24T18:00:00Z).", name, entry.Expires));
            if (RedeemCodeRules.TryDate(entry.NotBefore, out DateTime from) && RedeemCodeRules.TryDate(entry.Expires, out DateTime until) && until < from)
                problems.Add(L.F("{0} expires before it opens.", name));
        }
        return problems;
    }

    // ------------------------------------------------------------------ writing

    // The raw JSON text of each top-level value, to put in the file with JsoncFile.ApplyChanges.
    public Dictionary<string, string> ToRawValues(string newline)
    {
        return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["enabled"] = JsoncFile.FormatBool(Enabled),
            ["maxWrongTriesPerMinute"] = Math.Clamp(MaxWrongTriesPerMinute, 1, 100).ToString(CultureInfo.InvariantCulture),
            ["codes"] = CodesRaw(newline)
        };
    }

    private string CodesRaw(string newline)
    {
        if (Codes.Count == 0) return "[]";
        var blocks = new List<string>();
        foreach (RedeemCodeEntry entry in Codes)
        {
            var lines = new List<string>
            {
                "      \"code\": " + JsoncFile.FormatString(entry.Key),
                "      \"message\": " + JsoncFile.FormatString(entry.Message),
                "      \"maxUses\": " + Math.Max(0, entry.MaxUses).ToString(CultureInfo.InvariantCulture),
                "      \"oneUsePerAccount\": " + JsoncFile.FormatBool(entry.OneUsePerAccount),
                "      \"notBefore\": " + JsoncFile.FormatString(entry.NotBefore),
                "      \"expires\": " + JsoncFile.FormatString(entry.Expires),
                "      \"planeXp\": " + Math.Max(0, entry.PlaneXp).ToString(CultureInfo.InvariantCulture),
                "      \"pilotXp\": " + Math.Max(0, entry.PilotXp).ToString(CultureInfo.InvariantCulture),
                "      \"currencies\": " + AmountsRaw(entry.Currencies),
                "      \"ingredients\": " + AmountsRaw(entry.Ingredients),
                "      \"items\": " + (entry.Items.Count == 0 ? "[]" : "[ " + string.Join(", ", entry.Items.Select(JsoncFile.FormatString)) + " ]")
            };
            blocks.Add("    {" + newline + string.Join("," + newline, lines) + newline + "    }");
        }
        return "[" + newline + string.Join("," + newline, blocks) + newline + "  ]";
    }

    private static string AmountsRaw(Dictionary<string, int> amounts)
    {
        var used = amounts.Where(p => p.Value > 0 && !string.IsNullOrWhiteSpace(p.Key)).ToList();
        if (used.Count == 0) return "{}";
        return "{ " + string.Join(", ", used.Select(p => JsoncFile.FormatString(p.Key) + ": " + p.Value.ToString(CultureInfo.InvariantCulture))) + " }";
    }
}

// How many times each code was used (redeemed-codes.json, written by the server and only read here).
public sealed class RedeemedUse
{
    public int Uses { get; init; }
    public int Accounts { get; init; }
    public string LastUsedUtc { get; init; } = "";
    public string LastPlayer { get; init; } = "";
}

public static class RedeemedCodesFile
{
    public const string FileName = "redeemed-codes.json";

    public static string FilePath => LauncherPaths.ServerFile(FileName);

    // The write time and size, to see when the server saved a new use.
    public static string Stamp()
    {
        try
        {
            var info = new FileInfo(FilePath);
            return info.Exists ? info.LastWriteTimeUtc.Ticks + "/" + info.Length : "";
        }
        catch (IOException)
        {
            return "";
        }
    }

    public static Dictionary<string, RedeemedUse> Load()
    {
        var result = new Dictionary<string, RedeemedUse>(StringComparer.Ordinal);
        try
        {
            if (!File.Exists(FilePath)) return result;
            using JsonDocument document = JsonDocument.Parse(TextFiles.ReadShared(FilePath), JsoncFile.ParseOptions);
            if (document.RootElement.ValueKind != JsonValueKind.Object) return result;
            foreach (JsonProperty code in document.RootElement.EnumerateObject())
            {
                if (code.Value.ValueKind != JsonValueKind.Object) continue;
                int uses = 0, accounts = 0;
                string last = "", player = "";
                foreach (JsonProperty field in code.Value.EnumerateObject())
                {
                    switch (field.Name.ToLowerInvariant())
                    {
                        case "uses": uses = field.Value.ValueKind == JsonValueKind.Number && field.Value.TryGetInt32(out int n) ? n : 0; break;
                        case "accounts": accounts = field.Value.ValueKind == JsonValueKind.Object ? field.Value.EnumerateObject().Count() : 0; break;
                        case "lastusedutc": last = field.Value.ValueKind == JsonValueKind.String ? field.Value.GetString() ?? "" : ""; break;
                        case "lastplayer": player = field.Value.ValueKind == JsonValueKind.String ? field.Value.GetString() ?? "" : ""; break;
                    }
                }
                result[code.Name] = new RedeemedUse { Uses = uses, Accounts = accounts, LastUsedUtc = last, LastPlayer = player };
            }
        }
        catch (Exception)
        {
            // Half written by the server for a moment, or not readable: the page shows no uses until the next look.
        }
        return result;
    }
}
