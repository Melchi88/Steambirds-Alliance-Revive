using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using SteambirdsLauncher.Core.GameData;

namespace SteambirdsLauncher.Core;

// The loadout of the map test pilot: which plane the editor's "Play test" flies and what it wears. Two files of the server folder
// (the server side is Server\Dungeons\MapTestLoadout.cs):
//   catalog\maptest_loadout_options.json   what the window offers (format 2): every item of the game any plane can wear, once each, and per
//                                          plane class and slot the ids of every item that class can wear, strongest first. Written by
//                                          "SteambirdsServer.exe --test-loadout-options", which reads the game's configBinary and exits
//                                          (EnsureOptionsAsync runs it when the file is old or of an older format).
//   maptest\loadout.json                   the choice: plane and equipment for the test server, plus godMode and speedMultiplier
//                                          for the client plugin. The server reads its choices at every login; the launcher
//                                          passes the client-only cheats when it opens the game.
public static class MapTestLoadoutFile
{
    // EquipmentSlot names of the four equipment slots, in the order the window shows them.
    public static readonly string[] Slots = { "MainGun", "SecondaryAttack", "Engine", "Armor" };

    // The key of a slot's second (swap) place in the loadout: "AlternateMainGun". Only the main gun has one (PlaneClass.AlternateSlots).
    public const string AlternatePrefix = "Alternate";
    public static string AlternateKey(string slot) => AlternatePrefix + slot;

    // The format of the options file this launcher reads; an older file is written again by the server.
    public const int OptionsFormat = 2;

    // What the game calls each weapon type (the item tag), as in the class descriptions of the game ("Can equip Blasters and Wasps").
    // The Medic and the Engineer carry Blasters and Wasps, the Raptor Snipers and Lasers, Old Faithful every type. A tag that is not
    // listed shows as its own words ("cloud_heal" is "Cloud heal").
    public static string TypeName(string tag)
    {
        switch (tag)
        {
            case "": return "";
            case "machinegun": return "Machine gun";
            case "shotgun": return "Shotgun";
            case "wasp": return "Wasp";
            case "triple": return "Blaster";
            case "sniper": return "Sniper";
            case "laser": return "Laser";
            case "sword": return "Sword";
            case "strike": return "Arc";
            default:
                string text = tag.Replace('_', ' ');
                return char.ToUpperInvariant(text[0]) + text.Substring(1);
        }
    }

    public sealed class Item
    {
        public string Id { get; init; } = "";
        public string Name { get; init; } = "";
        public int Tier { get; init; }
        public string Type { get; init; } = "";         // the family of the item: laser, shotgun, sword... (empty for most armor and engines)
        public string Element { get; init; } = "";      // fire, ice, lightning, poison, water or empty
        public double Dps { get; init; }                // damage per second of a gun (0 = not a gun)
        public double Power { get; init; }              // size of the stat mods of an item that is not a gun (0 = none counted)
        public string Description { get; init; } = "";
        public List<string> Stats { get; init; } = new List<string>();

        // Tier 0 to 10 are the normal ones; anything else (the special tier 100 guns, tier 50 elemental armor, tier 999 trails) is "special".
        public bool IsSpecialTier => Tier < 0 || Tier > 10;
    }

    // What one plane class can wear in one slot: every item, strongest first, and the one the server calls the strongest.
    public sealed class SlotOptions
    {
        public List<Item> Items { get; } = new List<Item>();
        public string StrongestId { get; set; } = "";
    }

    public sealed class PlaneClass
    {
        public string Id { get; init; } = "";
        public string Name { get; init; } = "";
        public Dictionary<string, SlotOptions> Slots { get; } = new Dictionary<string, SlotOptions>(StringComparer.OrdinalIgnoreCase);
        // The slots that have a second (swap) place: the main gun, for every plane.
        public HashSet<string> AlternateSlots { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public override string ToString() => Name;
    }

    public sealed class Loadout
    {
        public string Plane { get; set; } = "";
        public Dictionary<string, string> Items { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public bool GodMode { get; set; }
        public float SpeedMultiplier { get; set; } = 1f;
    }

    public const float MinimumSpeedMultiplier = 1f;
    public const float MaximumSpeedMultiplier = 5f;

    public static string OptionsPath => LauncherPaths.ServerFile(Path.Combine("catalog", "maptest_loadout_options.json"));
    public static string LoadoutPath => LauncherPaths.ServerFile(Path.Combine("maptest", "loadout.json"));

    // ------------------------------------------------------------------ the lists

    // The list is old when the file is missing or older than the server or the game's configBinary (an update changes what it holds).
    public static bool OptionsAreOld(string gameFolder)
    {
        if (!File.Exists(OptionsPath) || FormatOfOptions() < OptionsFormat) return true;
        DateTime written = File.GetLastWriteTimeUtc(OptionsPath);
        if (File.Exists(LauncherPaths.ServerExe) && File.GetLastWriteTimeUtc(LauncherPaths.ServerExe) > written) return true;
        string config = GameConfig.ConfigBinaryPath(gameFolder);
        return File.Exists(config) && File.GetLastWriteTimeUtc(config) > written;
    }

    // The "format" the options file starts with (the server writes it first), 0 when there is none: the whole file is not parsed twice.
    private static int FormatOfOptions()
    {
        try
        {
            using var reader = new StreamReader(OptionsPath, Encoding.UTF8);
            var buffer = new char[256];
            int read = reader.Read(buffer, 0, buffer.Length);
            Match match = Regex.Match(new string(buffer, 0, read), "\"format\"\\s*:\\s*(\\d+)");
            return match.Success && int.TryParse(match.Groups[1].Value, out int format) ? format : 0;
        }
        catch
        {
            return 0;
        }
    }

    // Makes sure the lists exist and are current (one short run of the server). Returns "" when they are ready, else why not.
    public static async Task<string> EnsureOptionsAsync(string gameFolder)
    {
        if (!OptionsAreOld(gameFolder)) return "";
        if (!File.Exists(LauncherPaths.ServerExe))
            return L.F("The server was not found at:\n{0}", LauncherPaths.ServerExe);
        if (!GameInstall.HasGame(gameFolder))
            return L.F("Steambirds.exe was not found in:\n{0}\n\nSet the game folder in the Client tab first.", gameFolder);

        return await Task.Run(() =>
        {
            var info = new ProcessStartInfo(LauncherPaths.ServerExe)
            {
                WorkingDirectory = LauncherPaths.ServerFolder,
                Arguments = "--test-loadout-options",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            info.Environment["STEAMBIRDS_GAME"] = gameFolder;
            info.Environment["STEAMBIRDS_BEPINEX"] = GameInstall.BepInExFolder(gameFolder);
            if (LauncherPaths.HasDataFolder) info.Environment[SteambirdsShared.DataRoot.EnvironmentVariable] = LauncherPaths.DataFolder;
            try
            {
                using Process process = Process.Start(info) ?? throw new InvalidOperationException(L.T("Windows did not start the process."));
                // Both streams are read to the end so a full pipe never holds the server back.
                var output = new StringBuilder();
                process.OutputDataReceived += (_, e) => { if (e.Data != null) lock (output) output.AppendLine(e.Data); };
                process.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (output) output.AppendLine(e.Data); };
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                if (!process.WaitForExit(60000))
                {
                    try { process.Kill(true); } catch { }
                    return L.T("The server took too long to list the items.");
                }
                if (process.ExitCode == 0 && File.Exists(OptionsPath))
                    return FormatOfOptions() >= OptionsFormat ? "" : L.T("The server is older than the launcher and wrote the old item list. Build the server and the launcher together, then try again.");
                string text;
                lock (output) text = output.ToString().Trim();
                string[] lines = text.Split('\n');
                return L.F("The server could not list the items:\n{0}", string.Join("\n", lines.Skip(Math.Max(0, lines.Length - 4))).Trim());
            }
            catch (Exception e)
            {
                return L.F("The server could not list the items:\n{0}", e.Message);
            }
        });
    }

    public static List<PlaneClass> LoadOptions()
    {
        var result = new List<PlaneClass>();
        if (!File.Exists(OptionsPath) || FormatOfOptions() < OptionsFormat) return result;
        if (JsonNode.Parse(File.ReadAllText(OptionsPath)) is not JsonObject root || root["classes"] is not JsonArray classes) return result;

        // Every item once; the lists of the classes point at them.
        var table = new Dictionary<string, Item>(StringComparer.Ordinal);
        if (root["items"] is JsonObject items)
        {
            foreach (KeyValuePair<string, JsonNode?> pair in items)
            {
                if (pair.Value is not JsonObject e) continue;
                var stats = new List<string>();
                if (e["stats"] is JsonArray lines)
                {
                    foreach (JsonNode? line in lines)
                    {
                        string text = Text(line);
                        if (text.Length > 0) stats.Add(text);
                    }
                }
                table[pair.Key] = new Item
                {
                    Id = pair.Key,
                    Name = Text(e["name"]).Length > 0 ? Text(e["name"]) : pair.Key,
                    Tier = e["tier"] is JsonValue t && t.TryGetValue(out int tier) ? tier : 0,
                    Type = Text(e["type"]),
                    Element = Text(e["element"]),
                    Dps = e["dps"] is JsonValue d && d.TryGetValue(out double dps) ? dps : 0,
                    Power = e["power"] is JsonValue w && w.TryGetValue(out double power) ? power : 0,
                    Description = Text(e["description"]),
                    Stats = stats
                };
            }
        }

        foreach (JsonNode? node in classes)
        {
            if (node is not JsonObject c) continue;
            var planeClass = new PlaneClass { Id = Text(c["id"]), Name = Text(c["name"]) };
            if (c["alternateSlots"] is JsonArray alternates)
            {
                foreach (JsonNode? alternate in alternates)
                {
                    string slot = Text(alternate);
                    if (slot.Length > 0) planeClass.AlternateSlots.Add(slot);
                }
            }
            if (c["slots"] is JsonObject slots)
            {
                foreach (KeyValuePair<string, JsonNode?> slot in slots)
                {
                    var options = new SlotOptions();
                    if (slot.Value is JsonObject o)
                    {
                        options.StrongestId = Text(o["strongest"]);
                        if (o["items"] is JsonArray ids)
                        {
                            foreach (JsonNode? id in ids)
                            {
                                if (table.TryGetValue(Text(id), out Item? item)) options.Items.Add(item);
                            }
                        }
                    }
                    planeClass.Slots[slot.Key] = options;
                }
            }
            if (planeClass.Id.Length > 0) result.Add(planeClass);
        }
        return result;
    }

    private static string Text(JsonNode? node) => node is JsonValue v && v.TryGetValue(out string? text) ? text ?? "" : "";

    // ------------------------------------------------------------------ the choice

    public static Loadout Load()
    {
        var loadout = new Loadout();
        try
        {
            if (!File.Exists(LoadoutPath)) return loadout;
            if (JsonNode.Parse(File.ReadAllText(LoadoutPath)) is not JsonObject root) return loadout;
            loadout.Plane = Text(root["plane"]);
            loadout.GodMode = root["godMode"] is JsonValue godMode && godMode.TryGetValue(out bool enabled) && enabled;
            if (root["speedMultiplier"] is JsonValue speed && speed.TryGetValue(out float multiplier) &&
                float.IsFinite(multiplier))
                loadout.SpeedMultiplier = Math.Clamp(multiplier, MinimumSpeedMultiplier, MaximumSpeedMultiplier);
            if (root["items"] is JsonObject items)
            {
                foreach (KeyValuePair<string, JsonNode?> pair in items)
                {
                    string id = Text(pair.Value);
                    if (id.Length > 0) loadout.Items[pair.Key] = id;
                }
            }
        }
        catch
        {
            // A broken file is the same as no choice: the default pilot.
        }
        return loadout;
    }

    // No plane and no items: the file goes away, so the test pilot is the default one (a walker in tier 10 equipment).
    public static void Save(Loadout loadout)
    {
        if (loadout.Plane.Length == 0 && loadout.Items.Count == 0 && !loadout.GodMode &&
            loadout.SpeedMultiplier <= MinimumSpeedMultiplier)
        {
            if (File.Exists(LoadoutPath)) File.Delete(LoadoutPath);
            return;
        }
        var items = new JsonObject();
        foreach (KeyValuePair<string, string> pair in loadout.Items) items[pair.Key] = pair.Value;
        var root = new JsonObject();
        if (loadout.Plane.Length > 0) root["plane"] = loadout.Plane;
        if (items.Count > 0) root["items"] = items;
        if (loadout.GodMode) root["godMode"] = true;
        if (loadout.SpeedMultiplier > MinimumSpeedMultiplier)
            root["speedMultiplier"] = Math.Clamp(loadout.SpeedMultiplier, MinimumSpeedMultiplier, MaximumSpeedMultiplier);
        Directory.CreateDirectory(Path.GetDirectoryName(LoadoutPath)!);
        File.WriteAllText(LoadoutPath, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
    }
}
