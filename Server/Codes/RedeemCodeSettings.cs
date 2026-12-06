using System.Text.Json;
using System.Text.Json.Serialization;

// Host settings of the redeem codes (redeem-codes.json, next to quests.json). Created with an empty list on the first start and read
// again when it changes. The game has the Options menu button "Redeem code" (ServerRedeemCode `30006`) but its server never had codes
// the host could make: the original handler is empty in this build. Every code here is the host's own (docs\redeem-codes.md).
public sealed class RedeemCodeSettings
{
    public bool Enabled { get; set; } = true;

    // A player who types this many wrong codes in one minute has to wait until the minute is over (no guessing by hand).
    public int MaxWrongTriesPerMinute { get; set; } = 5;

    public List<RedeemCode> Codes { get; set; } = new List<RedeemCode>();

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? UnknownKeys { get; set; }
}

public sealed class RedeemCode
{
    // What the player types. Letters in any case and spaces around it do not matter.
    public string Code { get; set; } = "";

    // The line the player reads in the chat when the code works. "" = the server lists what was given.
    public string Message { get; set; } = "";

    // How many times the code can be used in total, by all accounts. 0 = no limit.
    public int MaxUses { get; set; }

    // true: each account can use the code once. false: an account can use it again until MaxUses is reached.
    public bool OneUsePerAccount { get; set; } = true;

    // UTC date or date and time ("2026-12-24", "2026-12-24T18:00:00Z"). "" = no limit on that side.
    public string NotBefore { get; set; } = "";
    public string Expires { get; set; } = "";

    // What the code gives. Plane XP goes to the plane in the air (a code with plane XP does not work without one and is not used up).
    public int PlaneXp { get; set; }
    public int PilotXp { get; set; }
    public Dictionary<string, int> Currencies { get; set; } = new Dictionary<string, int>(StringComparer.Ordinal);
    public Dictionary<string, int> Ingredients { get; set; } = new Dictionary<string, int>(StringComparer.Ordinal);
    // Item ids of the game's catalog (the item goes to the cargo of the plane, or to the storage; what does not fit waits for room).
    public List<string> Items { get; set; } = new List<string>();

    // The form the server compares: no spaces, upper case.
    public static string Normalize(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var builder = new System.Text.StringBuilder(text.Length);
        foreach (char c in text)
            if (!char.IsWhiteSpace(c) && !char.IsControl(c)) builder.Append(char.ToUpperInvariant(c));
        return builder.Length > 64 ? builder.ToString(0, 64) : builder.ToString();
    }

    public static bool TryDate(string text, out DateTime utc)
    {
        utc = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        if (!DateTimeOffset.TryParse(text.Trim(), System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal, out DateTimeOffset when))
            return false;
        utc = when.UtcDateTime;
        return true;
    }
}

public static class RedeemCodeSettingsFile
{
    public const string FileName = "redeem-codes.json";

    private static readonly JsonSerializerOptions ReadOptions = new JsonSerializerOptions
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };

    private static RedeemCodeSettings current = new RedeemCodeSettings();
    private static DateTime readAt = DateTime.MinValue;
    private static DateTime nextCheck = DateTime.MinValue;
    private static Action<string, string> log = (_, _) => { };
    private static readonly object gate = new object();

    public static string FilePath => Path.Combine(Directory.GetCurrentDirectory(), FileName);

    public static RedeemCodeSettings Current
    {
        get
        {
            lock (gate)
            {
                if (DateTime.UtcNow >= nextCheck)
                {
                    nextCheck = DateTime.UtcNow.AddSeconds(1);
                    ReloadIfChanged();
                }
                return current;
            }
        }
    }

    public static void Start(Action<string, string> logger)
    {
        lock (gate)
        {
            log = logger;
            if (!File.Exists(FilePath))
            {
                try
                {
                    File.WriteAllText(FilePath, DefaultFileText);
                    log("CODE", FilePath + " created with no codes (edit and save: the server reloads it by itself)");
                }
                catch (Exception e)
                {
                    log("CODE", "could not create " + FilePath + ": " + e.Message);
                }
            }
            ReloadIfChanged();
        }
    }

    private static void ReloadIfChanged()
    {
        try
        {
            if (!File.Exists(FilePath)) return;
            DateTime modified = File.GetLastWriteTimeUtc(FilePath);
            if (modified == readAt) return;
            readAt = modified;

            RedeemCodeSettings? read = JsonSerializer.Deserialize<RedeemCodeSettings>(File.ReadAllText(FilePath), ReadOptions);
            if (read == null) return;
            read.Codes ??= new List<RedeemCode>();
            read.MaxWrongTriesPerMinute = Math.Clamp(read.MaxWrongTriesPerMinute, 1, 100);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var kept = new List<RedeemCode>();
            foreach (RedeemCode c in read.Codes)
            {
                string key = RedeemCode.Normalize(c.Code);
                if (key.Length == 0 || !seen.Add(key))
                {
                    log("CODE", key.Length == 0 ? "a code with no text in " + FileName + " is ignored" : "code " + key + " appears twice in " + FileName + ": the first one counts");
                    continue;
                }
                c.Code = key;
                c.Message ??= "";
                c.NotBefore ??= "";
                c.Expires ??= "";
                c.PlaneXp = Math.Max(0, c.PlaneXp);
                c.PilotXp = Math.Max(0, c.PilotXp);
                c.MaxUses = Math.Max(0, c.MaxUses);
                c.Currencies = Clean(c.Currencies);
                c.Ingredients = Clean(c.Ingredients);
                c.Items = (c.Items ?? new List<string>()).Where(i => !string.IsNullOrWhiteSpace(i)).Select(i => i.Trim()).Take(40).ToList();
                if (c.NotBefore.Length > 0 && !RedeemCode.TryDate(c.NotBefore, out _)) log("CODE", key + ": notBefore '" + c.NotBefore + "' is not a date (ignored)");
                if (c.Expires.Length > 0 && !RedeemCode.TryDate(c.Expires, out _)) log("CODE", key + ": expires '" + c.Expires + "' is not a date (ignored)");
                kept.Add(c);
            }
            read.Codes = kept;
            current = read;
            log("CODE", FilePath + " read: redeem codes " + (read.Enabled ? "on" : "off") + ", " + kept.Count + " code(s)");
            if (read.UnknownKeys != null && read.UnknownKeys.Count > 0)
                log("CODE", "key(s) this version does not use in " + FileName + ": " + string.Join(", ", read.UnknownKeys.Keys));
        }
        catch (Exception e)
        {
            log("CODE", "error in " + FilePath + " (" + e.Message + "): keeping the previous configuration");
        }
    }

    private static Dictionary<string, int> Clean(Dictionary<string, int>? map)
    {
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        if (map == null) return result;
        foreach ((string id, int amount) in map)
            if (!string.IsNullOrWhiteSpace(id) && amount > 0) result[id.Trim()] = Math.Min(amount, 100000000);
        return result;
    }

    private const string DefaultFileText =
@"// Redeem codes: the Options menu button ""Redeem code"" of the game. Save the file and the server reloads it by itself.
// The original server never had codes the host could make (its handler is empty in this build), so every code here is yours.
// How many times each code was used is kept in redeemed-codes.json (written by the server: leave it alone).
//
// Example of one code (copy it inside ""codes"" and change it):
//   {
//     ""code"": ""WELCOME"",                 // what the player types (any case)
//     ""message"": ""Welcome aboard, pilot!"", // optional: the line the player reads (otherwise the server lists the rewards)
//     ""maxUses"": 0,                        // total uses by everybody, 0 = no limit
//     ""oneUsePerAccount"": true,            // false = the same account can use it again until maxUses
//     ""notBefore"": """",                   // optional UTC date: ""2026-12-24"" or ""2026-12-24T18:00:00Z""
//     ""expires"": """",                     // optional UTC date, same format
//     ""planeXp"": 0,                        // plane XP for the plane in the air (no plane = the code is not used up)
//     ""pilotXp"": 100,
//     ""currencies"": { ""newscrap"": 500 },   // currency id: amount
//     ""ingredients"": { ""ingredient_whitesteel"": 5 },
//     ""items"": [ ""item_id_from_the_catalog"" ]
//   }
{
  ""enabled"": true,

  // A player who types this many wrong codes in one minute has to wait for the minute to end.
  ""maxWrongTriesPerMinute"": 5,

  ""codes"": []
}
";
}
