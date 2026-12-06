using System.Text.Json;

// How many times each redeem code was used, and by which accounts (redeemed-codes.json, written by the server, gitignored).
// The settings file (redeem-codes.json) is the host's; this one is the server's. Deleting it makes every code new again.
public static class RedeemCodeStore
{
    public const string FileName = "redeemed-codes.json";

    public sealed class Use
    {
        public int Uses { get; set; }
        // Account ids (text form) with how many times each one used the code.
        public Dictionary<string, int> Accounts { get; set; } = new Dictionary<string, int>(StringComparer.Ordinal);
        public string LastUsedUtc { get; set; } = "";
        public string LastPlayer { get; set; } = "";
    }

    private static readonly object gate = new object();
    private static Dictionary<string, Use> uses = new Dictionary<string, Use>(StringComparer.Ordinal);
    private static bool loaded;
    private static Action<string, string> log = (_, _) => { };

    private static string FilePath => Path.Combine(Directory.GetCurrentDirectory(), FileName);

    public static void Start(Action<string, string> logger)
    {
        lock (gate)
        {
            log = logger;
            Load();
        }
    }

    private static void Load()
    {
        loaded = true;
        uses = new Dictionary<string, Use>(StringComparer.Ordinal);
        try
        {
            if (!File.Exists(FilePath)) return;
            var read = JsonSerializer.Deserialize<Dictionary<string, Use>>(File.ReadAllText(FilePath),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (read != null)
                foreach ((string code, Use use) in read) uses[code] = use ?? new Use();
        }
        catch (Exception e)
        {
            log("CODE", "could not read " + FilePath + " (" + e.Message + "): every code counts as unused until the file is fixed");
        }
    }

    public static int UsesOf(string code)
    {
        lock (gate)
        {
            if (!loaded) Load();
            return uses.TryGetValue(code, out Use? use) ? use.Uses : 0;
        }
    }

    public static int UsesBy(string code, string accountId)
    {
        lock (gate)
        {
            if (!loaded) Load();
            return uses.TryGetValue(code, out Use? use) && use.Accounts.TryGetValue(accountId, out int n) ? n : 0;
        }
    }

    public static void Record(string code, string accountId, string playerName)
    {
        lock (gate)
        {
            if (!loaded) Load();
            if (!uses.TryGetValue(code, out Use? use)) uses[code] = use = new Use();
            use.Uses++;
            use.Accounts[accountId] = (use.Accounts.TryGetValue(accountId, out int n) ? n : 0) + 1;
            use.LastUsedUtc = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss");
            use.LastPlayer = playerName;
            Save();
        }
    }

    private static void Save()
    {
        try
        {
            string temp = FilePath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(uses, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temp, FilePath, true);
        }
        catch (Exception e)
        {
            log("CODE", "could not save " + FilePath + ": " + e.Message);
        }
    }
}
