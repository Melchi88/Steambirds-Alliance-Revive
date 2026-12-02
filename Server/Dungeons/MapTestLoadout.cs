using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

// The loadout of the map test pilot (the "Test loadout" window of the map editor, Launcher\Editor\MapTestLoadoutForm.cs).
//
// Two files, both in the server folder:
//   catalog\maptest_loadout_options.json   what the window offers, written by "SteambirdsServer.exe --test-loadout-options"
//                                          (one run that reads the configBinary and exits; no ports, no accounts). Per plane class
//                                          and per equipment slot a short list, not the whole catalog:
//                                            - "strongest": the strongest item the class can use,
//                                            - "element": the best item of each element (fire, ice, lightning, poison, water),
//                                            - "tier": one item for each tier 0 to 10.
//   maptest\loadout.json                   what the window saved: plane and equipment for the test server, plus client-only
//                                          godMode and speedMultiplier settings (read by the launcher when it opens the game).
//                                          The server reads plane and equipment at every login; a slot left out keeps the
//                                          default (tier 10 equipment).
//
// "Strongest" is an estimate: the highest tier first (obsolete items, cosmetic trails and the tier 999 engines never count), then the
// damage per second of the guns, plus the size of the stat mods for items that are not weapons.
public static class MapTestLoadout
{
    public const string ExportArgument = "--test-loadout-options";
    public const string OptionsFileName = "maptest_loadout_options.json";
    public const string LoadoutFileName = "loadout.json";

    private static readonly string[] Elements = { "fire", "ice", "lightning", "poison", "water" };
    private const int HighestNormalTier = 10;
    private const int HighestSpecialTier = 100;

    public static string OptionsPath => Path.Combine(ItemCatalogExport.FolderPath, OptionsFileName);
    public static string LoadoutPath => Path.Combine(Directory.GetCurrentDirectory(), MapTest.FolderName, LoadoutFileName);

    // What the pilot of the test asked for. Plane = "" and no items = the default test pilot.
    public sealed class Choice
    {
        public string Plane = "";
        public Dictionary<string, string> Items = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }

    // ------------------------------------------------------------------ the options file (one run of the server)

    // True when the arguments asked for the options file (it was written, or the reason was logged): Main stops there.
    public static bool HandleExportCommand(string[] args, Action<string, string> log)
    {
        if (!args.Any(a => string.Equals(a, ExportArgument, StringComparison.OrdinalIgnoreCase))) return false;

        if (!ConfigBinary.Loaded) ConfigBinary.Load(log);
        if (!ConfigBinary.Loaded || !ItemCatalog.Load(log))
        {
            log("MAPTEST", "ERROR: the configBinary of the game was not found, so there is no item list for the loadout");
            Environment.ExitCode = 2;
            return true;
        }
        try
        {
            Directory.CreateDirectory(ItemCatalogExport.FolderPath);
            File.WriteAllText(OptionsPath, BuildOptions().ToJsonString(new JsonSerializerOptions { WriteIndented = true }),
                new System.Text.UTF8Encoding(false));
            log("MAPTEST", "loadout options written: " + OptionsPath);
        }
        catch (Exception e)
        {
            log("MAPTEST", "ERROR: could not write " + OptionsPath + ": " + e.Message);
            Environment.ExitCode = 2;
        }
        return true;
    }

    private static JsonObject BuildOptions()
    {
        var classes = new JsonArray();
        foreach (PlaneClassInfo info in ItemCatalog.Classes.Values.Where(c => !c.PreRelease).OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase))
        {
            var slots = new JsonObject();
            foreach (int slot in ItemCatalog.EquipSlotsInWireOrder)
                slots[ItemCatalog.SlotName(slot)] = SlotOptions(info, slot);
            classes.Add(new JsonObject { ["id"] = info.Id, ["name"] = info.Name, ["slots"] = slots });
        }
        return new JsonObject
        {
            ["build"] = ConfigBinary.BuildId,
            ["classes"] = classes
        };
    }

    private sealed class Scored
    {
        public ItemDef Def = null!;
        public double Dps;
        public double Mods;
        public int Grade;                         // "armor_fire_10" -> 10, "armor_fire" -> 0
        public double Score => Dps + Mods;
    }

    private static JsonArray SlotOptions(PlaneClassInfo info, int slot)
    {
        List<Scored> usable = ItemCatalog.All
            .Where(d => d.SlotValue == slot && !d.Obsolete && !d.PreRelease && info.AllowsTag(d.Tag))
            .Select(Score).ToList();
        var result = new JsonArray();

        // Strongest: the guns can come from the special tier 100 (the Apache of the walker); engines and armor only from the normal tiers,
        // where the special ones are odd pieces (an engine that only turns faster). The tier 999 pieces are cosmetic trails and speed engines.
        bool gunSlot = slot == ItemCatalog.SlotMainGun || slot == ItemCatalog.SlotSecondaryAttack;
        int highestTier = gunSlot ? HighestSpecialTier : HighestNormalTier;
        Scored? strongest = usable.Where(s => s.Def.Tier >= 0 && s.Def.Tier <= highestTier)
            .OrderByDescending(s => s.Def.Tier).ThenByDescending(s => s.Score).ThenByDescending(s => s.Grade)
            .ThenBy(s => s.Def.Id, StringComparer.Ordinal).FirstOrDefault();
        if (strongest != null) result.Add(Entry("strongest", "", strongest));

        // One item of each element: the elemental family of the slot ("laser_fire_10", "armor_ice_10"), its highest grade.
        foreach (string element in Elements)
        {
            Scored? best = usable.Where(s => s.Def.HasTag("elemental") && HasElement(s.Def.Id, element))
                .OrderByDescending(s => s.Grade).ThenByDescending(s => s.Score).ThenBy(s => s.Def.Id, StringComparer.Ordinal).FirstOrDefault();
            if (best != null) result.Add(Entry("element", element, best));
        }

        // One item per tier, 10 down to 0: the strongest weapon of that tier; for the other slots the "power" piece (the one the old test pilot wore).
        for (int tier = HighestNormalTier; tier >= 0; tier--)
        {
            Scored? best = usable.Where(s => s.Def.Tier == tier)
                .OrderByDescending(s => gunSlot ? s.Dps : 0).ThenBy(s => s.Def.Id.Contains("power", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                .ThenByDescending(s => s.Mods).ThenBy(s => s.Def.Id, StringComparer.Ordinal).FirstOrDefault();
            if (best != null) result.Add(Entry("tier", "", best));
        }
        return result;
    }

    private static JsonObject Entry(string kind, string element, Scored item)
    {
        var entry = new JsonObject
        {
            ["kind"] = kind,
            ["id"] = item.Def.Id,
            ["name"] = ItemCatalog.Name(item.Def.Id),
            ["tier"] = item.Def.Tier
        };
        if (element.Length > 0) entry["element"] = element;
        if (item.Dps > 0) entry["dps"] = Math.Round(item.Dps, 1);
        return entry;
    }

    private static Scored Score(ItemDef def)
    {
        double mods = 0;
        foreach (ItemStatMod mod in def.StatMods)
        {
            // Add: the amount itself (Armor +30). Multiply: how far from x1, ten times (Damage x1.7). Others are not counted.
            if (mod.Math == ItemStatMod.StatModMathAdd) mods += Math.Max(0, mod.Amount);
            else if (mod.Math == ItemStatMod.StatModMathMultiply) mods += Math.Max(0, mod.Amount - 1f) * 10;
        }
        return new Scored { Def = def, Dps = ItemCatalogExport.WeaponDps(def), Mods = Math.Min(mods, 1000), Grade = GradeOf(def.Id) };
    }

    private static int GradeOf(string id)
    {
        int at = id.LastIndexOf('_');
        return at >= 0 && int.TryParse(id.AsSpan(at + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int grade) ? grade : 0;
    }

    private static bool HasElement(string id, string element) =>
        id.Split('_').Any(part => string.Equals(part, element, StringComparison.OrdinalIgnoreCase));

    // ------------------------------------------------------------------ the saved choice (read at each login)

    public static Choice Read(Action<string, string> log)
    {
        var choice = new Choice();
        try
        {
            if (!File.Exists(LoadoutPath)) return choice;
            if (JsonNode.Parse(File.ReadAllText(LoadoutPath), null, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip }) is not JsonObject root)
                return choice;
            choice.Plane = root["plane"]?.GetValue<string>()?.Trim() ?? "";
            if (root["items"] is JsonObject items)
            {
                foreach (KeyValuePair<string, JsonNode?> pair in items)
                {
                    string id = pair.Value is JsonValue v && v.TryGetValue(out string? text) ? text?.Trim() ?? "" : "";
                    if (id.Length > 0) choice.Items[pair.Key] = id;
                }
            }
        }
        catch (Exception e)
        {
            log("MAPTEST", "the loadout file " + LoadoutPath + " could not be read (" + e.Message + "): the default test pilot is used");
        }
        return choice;
    }

    // The plane class the test pilot flies: the one of the loadout when the game has it, else "" (the default walker).
    public static string ChosenClass(Choice choice) =>
        choice.Plane.Length > 0 && ItemCatalog.GetClass(choice.Plane) is { PreRelease: false } info ? info.Id : "";

    // The items of the loadout the class can really wear, by slot name. What does not exist or does not fit is skipped and logged.
    public static Dictionary<string, ItemDef> ItemsFor(Choice choice, string planeClass, Action<string, string> log)
    {
        var result = new Dictionary<string, ItemDef>(StringComparer.OrdinalIgnoreCase);
        PlaneClassInfo? info = ItemCatalog.GetClass(planeClass);
        foreach (KeyValuePair<string, string> pair in choice.Items)
        {
            ItemDef? def = ItemCatalog.Get(pair.Value);
            if (def == null || !def.IsEquippable || info == null || !info.AllowsTag(def.Tag))
            {
                log("MAPTEST", "loadout: '" + pair.Value + "' is not an item " + planeClass + " can wear: skipped");
                continue;
            }
            result[def.Slot] = def;
        }
        return result;
    }
}
