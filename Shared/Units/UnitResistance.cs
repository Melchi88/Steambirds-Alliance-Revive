using System.Globalization;
using System.Text.Json;

namespace SteambirdsShared;

// The crowd resistance of a unit: the share of each hit it takes depends on how many pilots are near it, so a crowd cannot melt a boss
// that a few pilots are meant to fight. It is set per unit in Settings > Units (unit-origins.json, "units".<name>."resistance" and
// "resistanceRadius"), the same everywhere the unit appears (open world, dungeons, the Combat Sim), so nobody has to guess which fight a
// ladder belongs to. A unit's resistance is, in this order:
//   1. what the host set for it in Settings > Units: "none" (it always takes the whole hit), "original" (the game's ladder, below) or a
//      formula of x, the pilots near it (ResistanceFormula: lower(110-(x*10),10) = 10% less for each pilot, down to 10%);
//   2. the ladder its own AI file carries (AiBrainFile.CrowdResistance: the 21 boss scripts rebuilt from the original server);
//   3. the default of its role (UnitRoles): the original ladder for bosses, minibosses and boss parts, none for everything else.
// One ladder at a time, never stacked. The server asks (Server\Enemies.Resistance.cs); the launcher edits and previews.
public static class UnitResistance
{
    public const string FileName = "unit-origins.json";
    public const string Original = "original";
    public const string None = "none";

    // The original server's ladder counts the pilots within 30 units of the unit.
    public const float DefaultRadius = 30f;
    public const float MaxRadius = 5000f;

    // The game's ladder (the standard boss of the original scripts): from this many pilots on, the unit takes this share of each hit.
    public static readonly int[] OriginalPlayers = { 3, 5, 7, 9, 11, 13, 15, 17, 23, 29, 36 };
    public static readonly float[] OriginalShares = { 0.9f, 0.8f, 0.7f, 0.6f, 0.5f, 0.4f, 0.3f, 0.2f, 0.15f, 0.12f, 0.1f };

    // The share of a hit the game's ladder lets through for this many pilots (1 below the first step).
    public static float OriginalShareOf(int pilots)
    {
        float share = 1f;
        for (int i = 0; i < OriginalPlayers.Length && OriginalPlayers[i] <= pilots; i++) share = OriginalShares[i];
        return share;
    }

    // The buttons of Settings > Units: ready-made settings, so nobody has to write a formula (the launcher words each one by its Id).
    public sealed record Preset(string Id, string Text);

    public static readonly Preset[] Presets =
    {
        // No resistance: always 100%.
        new("none", None),
        // The game's ladder: 90% at 3 pilots, 60% at 9, 20% at 17, 10% from 36.
        new("original", Original),
        // 10% less for each pilot, down to 10%.
        new("tenPerPilot", "lower(110-(x*10),10)"),
        // 5% less for each pilot, down to 25%.
        new("fivePerPilot", "lower(105-(x*5),25)"),
        // 20% less for each pilot, down to 20%.
        new("twentyPerPilot", "lower(120-(x*20),20)"),
        // 10% less for each pilot from the 4th, down to 10%.
        new("fromFourth", "upper(100,lower(130-(x*10),10))")
    };

    // The preset whose text is this one, or null.
    public static Preset? PresetOf(string? text)
    {
        string t = (text ?? "").Trim().Replace(" ", "");
        foreach (Preset preset in Presets)
        {
            if (preset.Text.Replace(" ", "").Equals(t, StringComparison.OrdinalIgnoreCase)) return preset;
        }
        return null;
    }

    // One unit's setting, read and checked.
    public sealed class Setting
    {
        private readonly ResistanceFormula? formula;

        // "original", "none" or the formula as the host wrote it.
        public string Text { get; }
        // How far a pilot counts, in units: below 0 = not set (the default radius of the file), 0 = every pilot of the room.
        public float Radius { get; }
        public bool IsNone => Text == None;
        public bool IsOriginal => Text == Original;

        internal Setting(string text, ResistanceFormula? formula, float radius)
        {
            Text = text;
            this.formula = formula;
            Radius = radius;
        }

        public float RadiusOr(float fallback) => Radius < 0f ? fallback : Radius;

        // The share of a hit (1 = all of it) with this many pilots near.
        public float Share(int pilots)
        {
            if (IsNone) return 1f;
            if (IsOriginal) return OriginalShareOf(pilots);
            return formula?.Share(pilots) ?? 1f;
        }

        // The percent of the damage, for the preview table of the editor.
        public double Percent(int pilots) => Share(pilots) * 100.0;
    }

    // Reads one setting: the text ("none", "original" or a formula) and the radius (below 0 = not set). error says what is wrong.
    public static bool TryMake(string? text, float radius, out Setting setting, out string error)
    {
        setting = new Setting(None, null, -1f);
        error = "";
        string t = (text ?? "").Trim();
        if (float.IsNaN(radius) || radius > MaxRadius)
        {
            error = Msg.F("the radius has to be between 0 and {0}", MaxRadius.ToString(CultureInfo.InvariantCulture));
            return false;
        }
        float r = radius < 0f ? -1f : radius;
        if (t.Equals(None, StringComparison.OrdinalIgnoreCase))
        {
            setting = new Setting(None, null, r);
            return true;
        }
        if (t.Equals(Original, StringComparison.OrdinalIgnoreCase))
        {
            setting = new Setting(Original, null, r);
            return true;
        }
        if (!ResistanceFormula.TryParse(t, out ResistanceFormula formula, out error)) return false;
        setting = new Setting(formula.Text, formula, r);
        return true;
    }

    // ------------------------------------------------------------------ the file (the server reads it; the launcher writes it)

    private static readonly object Gate = new object();
    private static readonly JsonDocumentOptions ReadOptions = new JsonDocumentOptions
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private static string folder = "";
    private static Dictionary<string, Setting> byUnit = new Dictionary<string, Setting>(StringComparer.OrdinalIgnoreCase);
    private static float defaultRadius = DefaultRadius;
    private static DateTime readAt = DateTime.MinValue;
    private static DateTime nextCheck = DateTime.MinValue;
    private static int generation;

    // Told about a setting of the file that cannot be read (a formula typed by hand with a mistake). The setting is then ignored.
    public static Action<string>? Warn;

    // The server folder that holds unit-origins.json. Called at startup; without it no unit has a setting of its own.
    public static void UseFolder(string serverFolder)
    {
        lock (Gate)
        {
            folder = serverFolder ?? "";
            nextCheck = DateTime.MinValue;
        }
    }

    // Changes every time the file is read again with other content: a cached answer is old when this has moved on.
    public static int Generation
    {
        get
        {
            Refresh();
            lock (Gate) return generation;
        }
    }

    // How far a pilot counts for a unit that gives no radius of its own (options.resistanceRadius, 30).
    public static float RadiusDefault
    {
        get
        {
            Refresh();
            lock (Gate) return defaultRadius;
        }
    }

    // The setting the host typed for this unit, or null.
    public static Setting? OwnOf(string? unit)
    {
        if (string.IsNullOrWhiteSpace(unit)) return null;
        Refresh();
        lock (Gate) return byUnit.TryGetValue(unit.Trim(), out Setting? found) ? found : null;
    }

    private static void Refresh()
    {
        lock (Gate)
        {
            if (DateTime.UtcNow < nextCheck) return;
            nextCheck = DateTime.UtcNow.AddSeconds(1);
            string path = folder.Length == 0 ? "" : Path.Combine(folder, FileName);
            DateTime stamp = DateTime.MinValue;
            try
            {
                if (path.Length > 0 && File.Exists(path)) stamp = File.GetLastWriteTimeUtc(path);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return;
            }
            if (stamp == readAt && generation > 0) return;
            readAt = stamp;
            generation++;
            (defaultRadius, byUnit) = Read(path);
        }
    }

    private static (float Radius, Dictionary<string, Setting> Units) Read(string path)
    {
        var units = new Dictionary<string, Setting>(StringComparer.OrdinalIgnoreCase);
        float radius = DefaultRadius;
        if (path.Length == 0 || !File.Exists(path)) return (radius, units);
        try
        {
            using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(path), ReadOptions);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return (radius, units);
            if (doc.RootElement.TryGetProperty("options", out JsonElement options) && options.ValueKind == JsonValueKind.Object
                && options.TryGetProperty("resistanceRadius", out JsonElement value) && value.ValueKind == JsonValueKind.Number
                && value.TryGetSingle(out float parsed) && parsed >= 0f && parsed <= MaxRadius)
            {
                radius = parsed;
            }
            if (!doc.RootElement.TryGetProperty("units", out JsonElement list) || list.ValueKind != JsonValueKind.Object) return (radius, units);
            foreach (JsonProperty unit in list.EnumerateObject())
            {
                if (unit.Value.ValueKind != JsonValueKind.Object) continue;
                if (!unit.Value.TryGetProperty("resistance", out JsonElement text) || text.ValueKind != JsonValueKind.String) continue;
                string typed = (text.GetString() ?? "").Trim();
                if (typed.Length == 0) continue;
                float own = -1f;
                if (unit.Value.TryGetProperty("resistanceRadius", out JsonElement r) && r.ValueKind == JsonValueKind.Number && r.TryGetSingle(out float rr)) own = rr;
                if (TryMake(typed, own, out Setting setting, out string error)) units[unit.Name] = setting;
                else Warn?.Invoke(Msg.F("{0}: the resistance of {1} is ignored: {2}", FileName, unit.Name, error));
            }
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is JsonException)
        {
        }
        return (radius, units);
    }
}
