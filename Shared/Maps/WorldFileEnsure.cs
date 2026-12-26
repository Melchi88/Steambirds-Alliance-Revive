using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SteambirdsShared;

// Writes the open-world keys this version adds into an older world.json, once, without touching the host's other values.
// The launcher's settings pages only show keys the file already has, and the server reads a missing key as its default, so
// both call this: the sliders and the density field show up, and the file says what the server is using.
public static partial class WorldFileEnsure
{
    // bossArenaSafeZone: no ordinary enemy group spawns closer than this to the sides of a boss arena. 60 puts the nearest one
    // farther than the wake distance (75) from a pilot in the middle of a 36-unit arena.
    public const float BossArenaSafeZoneDefault = 60f;
    // One floor cell: no group spawns inside an arena or against its sides, whatever the host sets.
    public const float BossArenaSafeZoneMin = 12f;
    // bossArenaFleeDistance: ordinary enemies that come closer than this to the sides of a living boss's arena leave. Close to the
    // arena, so a chase goes on almost to its side; a unit needs a few units more to turn around.
    public const float BossArenaFleeDistanceDefault = 10f;
    // eventBossQuietSeconds: how long the ground of a killed event boss stays clear of new enemies and bosses.
    public const float EventBossQuietSecondsDefault = 300f;

    // generatedName sits after name. An older file keeps the name the host wrote and gains the switch, off.
    private const string NameSnippet =
@"{
  ""name"": ""Open World"",

  // true: the portal and the island mission use a name built from the world seed, in the style of the original
  // islands (Albatross Island, Graham Peninsula). The same seed always gives the same name. Players see
  // ""Name (players/limit)"". false: the name above is used.
  ""generatedName"": false
}";

    private const string ArenaSnippet =
@"{
  ""bossArenaMinDistance"": 150,
  // Safe zone around the boss arenas (and a live event boss's): no ordinary enemy group spawns closer than this to the sides
  // of the square, in units (12 to 300).
  ""bossArenaSafeZone"": 60,
  // Ordinary enemies that come closer than this to the arena of a living world boss or event boss (its sides, in units) stop
  // chasing, turn around and fly straight away from it (0 to 300; 0 = off, they follow you in).
  ""bossArenaFleeDistance"": 10
}";

    private const string EventBossSnippet =
@"{
  ""eventBossLifetimeSeconds"": 1800,
  // eventBossQuietSeconds: after an event boss is killed its ground stays clear this long: no enemy or boss spawns within
  // bossArenaSafeZone of it and ordinary enemies still keep out (0 to 3600; 0 = they come back at once).
  ""eventBossQuietSeconds"": 300
}";

    private static readonly Regex EnemiesOpen = new Regex(@"""enemies""\s*:\s*\{", RegexOptions.CultureInvariant);

    private static readonly JsonDocumentOptions DocumentOptions = new JsonDocumentOptions
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public static void Apply(string path, Action<string, string>? log)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
        NetworkFileKeys.AddMissing(path, WorldBiomeScales.Snippet, log, "WORLD");
        NetworkFileKeys.AddMissing(path, CarrierDropRules.Snippet, log, "WORLD");
        NetworkFileKeys.AddMissing(path, ArenaSnippet, log, "WORLD");
        NetworkFileKeys.AddMissing(path, EventBossSnippet, log, "WORLD");
        NetworkFileKeys.AddMissing(path, NameSnippet, log, "WORLD");
        NetworkFileKeys.AddMissing(path, ClientInfoFile.WorldSnippet, log, "WORLD");
        InsertDensity(path, log);
        InsertReadyOnly(path, log);
        InsertHomeLeash(path, log);
        InsertRules(path, log);
        InsertTerritories(path, log);
    }

    // enemies.density, with its comment, as the first key of the enemies object.
    private static void InsertDensity(string path, Action<string, string>? log) =>
        InsertEnemiesKey(path, "density", "2", new[]
        {
            "Enemy density: 1 keeps the spawn spacing below and gives each player the per-player count. 2 (default)",
            "places twice as many spawn sites and lets each player keep twice as many enemies alive nearby."
        }, "added enemies.density (2), so each player gets more spawn sites and more enemies", "the server uses 2", log);

    private static void InsertReadyOnly(string path, Action<string, string>? log) =>
        InsertEnemiesKey(path, "readyOnly", "false", new[]
        {
            "true: only finished units spawn: the ones with an AI or a formation of their own marked ready (made by hand, with an",
            "AI assistant from a description, or converted from the original game). Units with only a generic AI, or with one",
            "generated in batch and not reviewed, stay out. Units a tutorial mission asks for, and a boss you ask for, spawn anyway."
        }, "added enemies.readyOnly (false: every unit spawns)", "the server uses false", log);

    private static void InsertHomeLeash(string path, Action<string, string>? log) =>
        InsertEnemiesKey(path, "homeLeash", "1", new[]
        {
            "Home leash: units the game gives a maximum home distance (90 units, 45 to 60 units out) go back to where they were born when",
            "a player pulls them farther than that: they show a !, fly home without shooting and get half their health back.",
            "This multiplies the game's distance: 1 = the game's own (default), 2 = twice as far, 0 = no leash. The open world only."
        }, "added enemies.homeLeash (1: the game's own distance)", "the server uses 1", log);

    // One key of the enemies object, with its comment, as the first one.
    private static void InsertEnemiesKey(string path, string key, string value, string[] comment, string added, string fallback,
        Action<string, string>? log)
    {
        try
        {
            byte[] bytes = File.ReadAllBytes(path);
            bool bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
            string text = new UTF8Encoding(false).GetString(bytes, bom ? 3 : 0, bytes.Length - (bom ? 3 : 0));
            if (HasEnemiesKey(text, key)) return;

            Match open = EnemiesOpen.Match(text);
            if (!open.Success) return;

            string newline = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
            string insert = open.Value + newline + string.Concat(comment.Select(line => "    // " + line + newline)) +
                "    \"" + key + "\": " + value + ",";
            string updated = text.Substring(0, open.Index) + insert + text.Substring(open.Index + open.Length);
            JsonDocument.Parse(updated, DocumentOptions).Dispose();

            string temp = path + ".tmp";
            File.WriteAllText(temp, updated, new UTF8Encoding(bom));
            File.Move(temp, path, true);
            log?.Invoke("WORLD", Path.GetFileName(path) + ": " + added);
        }
        catch (Exception e)
        {
            log?.Invoke("WORLD", "could not add enemies." + key + " to " + Path.GetFileName(path) + " (" + e.Message + "): " + fallback);
        }
    }

    private static bool HasEnemiesKey(string text, string key)
    {
        using JsonDocument document = JsonDocument.Parse(text, DocumentOptions);
        return document.RootElement.TryGetProperty("enemies", out JsonElement enemies) &&
               enemies.ValueKind == JsonValueKind.Object &&
               enemies.TryGetProperty(key, out _);
    }
}
