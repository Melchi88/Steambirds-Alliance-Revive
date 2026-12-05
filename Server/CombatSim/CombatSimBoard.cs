using System.Text.Json;

// Leaderboard of the Combat Sim (combat-sim-leaderboard.json, gitignored, like flocks.json).
// One row per racer (the account, or the flock) for a mode, version, period and seed. A later run replaces
// the row only when the variant's leaderboardSorting says it is better.

static class CombatSimBoard
{
    public const string FileName = "combat-sim-leaderboard.json";

    private static readonly JsonSerializerOptions Options = new JsonSerializerOptions
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    private static readonly object gate = new object();
    private static List<Row> rows = new List<Row>();
    private static bool loaded;

    public sealed class Row
    {
        public string Racer { get; set; } = "";
        public byte[] RacerId { get; set; } = new byte[16];
        public string Mode { get; set; } = "";
        public int ModeHash { get; set; }
        public int Version { get; set; }
        public int Period { get; set; }
        public int Seed { get; set; }
        public float Value0 { get; set; }
        public float Value1 { get; set; }
        public float Value2 { get; set; }
        public float Value3 { get; set; }
        public float Value4 { get; set; }
        public float Value5 { get; set; }
        public float Value6 { get; set; }
        public float Value7 { get; set; }
        public string Name { get; set; } = "";
        public int ModifiedUnix { get; set; }
        public string PlaneClass { get; set; } = "";

        public float Value(int index) => index switch
        {
            1 => Value1,
            2 => Value2,
            3 => Value3,
            4 => Value4,
            5 => Value5,
            6 => Value6,
            7 => Value7,
            _ => Value0
        };
    }

    public sealed class Result
    {
        public string Mode = "";
        public int Version;
        public int Period;
        public int Seed;
        public DateTime Timestamp = DateTime.UtcNow;
        public int PilotRank;
        public string PlaneClass = "";
        public float ProgressA;
        public float ProgressB;
        public float ProgressC;
        public int Xp;
        public double TimePlayed;
    }

    public sealed class Claim
    {
        public string Mode = "";
        public int Version;
        public int Period;
        public int Seed;
        public int Rank;
        public float Percentile;
        public float ProgressA;
        public float ProgressB;
        public float ProgressC;
        public int Xp;
        public double TimePlayed;
        public int PilotRank;
        public string PlaneClass = "";
    }

    public sealed class Rank
    {
        public int Index = -1;
        public int Total;
        public Row? Row;
    }

    public static string FilePath => Path.Combine(Directory.GetCurrentDirectory(), FileName);

    public static void Load(Action<string, string> log)
    {
        lock (gate)
        {
            loaded = true;
            if (!File.Exists(FilePath))
            {
                rows = new List<Row>();
                return;
            }
            try
            {
                List<Row>? read = JsonSerializer.Deserialize<List<Row>>(File.ReadAllText(FilePath), Options);
                rows = read ?? new List<Row>();
                log("COMBATSIM", FileName + ": " + rows.Count + " leaderboard row(s)");
            }
            catch (Exception e)
            {
                rows = new List<Row>();
                log("COMBATSIM", "could not read " + FileName + ": " + e.Message);
            }
        }
    }

    public static void Submit(Result result, byte[] racerId, string racerKey, string racerName, int modeHash, IReadOnlyList<CombatSimCatalog.SortKey> sorting)
    {
        lock (gate)
        {
            Ensure();
            var row = new Row
            {
                Racer = racerKey,
                RacerId = (byte[])racerId.Clone(),
                Mode = result.Mode,
                ModeHash = modeHash,
                Version = result.Version,
                Period = result.Period,
                Seed = result.Seed,
                Value0 = result.ProgressA,
                Value1 = result.ProgressB,
                Value2 = result.ProgressC,
                Value3 = result.Xp,
                Value4 = (float)result.TimePlayed,
                Value5 = result.PilotRank,
                Name = racerName,
                PlaneClass = result.PlaneClass,
                ModifiedUnix = CombatSimCatalog.Unix(DateTime.UtcNow)
            };
            int index = rows.FindIndex(r => SameKey(r, row));
            if (index < 0) rows.Add(row);
            else if (Better(row, rows[index], sorting)) rows[index] = row;
            else return;
            Save();
        }
    }

    public static (List<Row> Page, Rank Rank) Page(string mode, int version, int period, int seed, string racerKey, int start, int pageSize, IReadOnlyList<CombatSimCatalog.SortKey> sorting)
    {
        lock (gate)
        {
            Ensure();
            List<Row> all = rows.Where(r => r.Mode == mode && r.Version == version && r.Period == period && r.Seed == seed).ToList();
            all.Sort((a, b) => Compare(a, b, sorting));
            if (start < 0) start = 0;
            var page = all.Skip(start).Take(Math.Max(1, pageSize)).ToList();
            int index = all.FindIndex(r => r.Racer == racerKey);
            return (page, new Rank
            {
                Index = index,
                Total = all.Count,
                Row = index >= 0 ? all[index] : null
            });
        }
    }

    // Finished periods this racer has a row for, newest first. The caller decides which are still claimable.
    public static List<Row> RowsOf(string racerKey)
    {
        lock (gate)
        {
            Ensure();
            return rows.Where(r => r.Racer == racerKey).ToList();
        }
    }

    public static int Place(Row row, IReadOnlyList<CombatSimCatalog.SortKey> sorting, out int total)
    {
        lock (gate)
        {
            Ensure();
            List<Row> all = rows.Where(r => r.Mode == row.Mode && r.Version == row.Version && r.Period == row.Period && r.Seed == row.Seed).ToList();
            all.Sort((a, b) => Compare(a, b, sorting));
            total = all.Count;
            int index = all.FindIndex(r => r.Racer == row.Racer);
            return index < 0 ? 0 : index + 1;
        }
    }

    private static bool SameKey(Row a, Row b) =>
        a.Mode == b.Mode && a.Version == b.Version && a.Period == b.Period && a.Seed == b.Seed && a.Racer == b.Racer;

    private static bool Better(Row candidate, Row current, IReadOnlyList<CombatSimCatalog.SortKey> sorting) =>
        Compare(candidate, current, sorting) < 0;

    private static int Compare(Row a, Row b, IReadOnlyList<CombatSimCatalog.SortKey> sorting)
    {
        if (sorting.Count == 0)
            return b.Value0.CompareTo(a.Value0);
        foreach (CombatSimCatalog.SortKey key in sorting)
        {
            int cmp = a.Value(key.Index).CompareTo(b.Value(key.Index));
            if (cmp == 0) continue;
            return key.Descending ? -cmp : cmp;
        }
        return 0;
    }

    private static void Ensure()
    {
        if (!loaded) Load((_, _) => { });
    }

    private static void Save()
    {
        try
        {
            File.WriteAllText(FilePath, JsonSerializer.Serialize(rows, Options));
        }
        catch (Exception e)
        {
            Console.WriteLine("combat sim leaderboard was not saved: " + e.Message);
        }
    }
}
