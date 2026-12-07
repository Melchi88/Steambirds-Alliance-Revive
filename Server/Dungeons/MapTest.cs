using Lidgren.Network;

// Map test mode: SteambirdsServer.exe --test-map "<path of a map .json>"
//
// Started by the launcher's map editor ("Play test") to try one map in the game, with nothing else around it:
//   - no Nexus visit: right after the login (and the welcome) the client is sent to the dungeon server with this map;
//   - only this PC (HTTP and UDP listen on localhost), ports of their own (below) so the normal server can run at the same time;
//   - the tutorial and the open world servers and the server search are not started;
//   - the accounts live in "maptest\accounts" (never in "accounts"): a new one gets a walker with strong equipment,
//     the EULA and the privacy policy already accepted, and the tutorial counts as done, so there is nothing to set up; a plane that dies is replaced by a new one at the next arrival;
//     the editor's "Test loadout" window can choose the plane and the items instead (maptest\loadout.json, MapTestLoadout.cs);
//     the launcher also passes its client-only God mode and plane-speed settings to the plugin when opening the test;
//   - dungeons.json is ignored: the only dungeon is this map, whatever its terrain (the "terrain" of the map file).
// The map file is read from the path given (not from the maps folder), and read again when it changes: save in the editor and
// type /restart in the game to see the new version.
public static class MapTest
{
    public const string Argument = "--test-map";
    public const string FolderName = "maptest";
    private const string WalkerTopWeaponId = "machinegun_apache";

    // Ports of the test server (the launcher uses the same numbers: Launcher\Core\MapTestPorts.cs).
    public static readonly NetworkPorts Ports = new NetworkPorts
    {
        Http = 6543, Nexus = 1511, Tutorial = 1512, Dungeon = 1513, World = 1514, Search = 6544
    };

    public static bool Active { get; private set; }
    public static string MapId { get; private set; } = "";
    public static DungeonCatalog.Entry Entry { get; private set; } = new DungeonCatalog.Entry();

    // Reads the arguments. False = the server must not go on (the reason was logged).
    public static bool Start(string[] args, Action<string, string> log)
    {
        int at = Array.FindIndex(args, a => string.Equals(a, Argument, StringComparison.OrdinalIgnoreCase));
        if (at < 0) return true;

        string path = at + 1 < args.Length ? args[at + 1] : "";
        if (path.Length == 0 || !File.Exists(path))
        {
            log("MAPTEST", "ERROR: " + Argument + " needs the path of a map file (got '" + path + "')");
            return false;
        }
        path = Path.GetFullPath(path);
        MapId = Path.GetFileNameWithoutExtension(path);

        try
        {
            Maps.UseFile(MapId, path);
            Maps.Map map = Maps.Get(MapId, log);
            if (string.IsNullOrWhiteSpace(map.Terrain))
            {
                log("MAPTEST", "ERROR: the map has no \"terrain\" (the client terrain of the dungeon, e.g. DungeonBomb)");
                return false;
            }
            Entry = new DungeonCatalog.Entry
            {
                Type = map.Terrain,
                Map = MapId,
                Name = map.Name,
                Enabled = true,
                InNexus = false,
                HealthMultiplier = 1f,
                Note = "map test"
            };
        }
        catch (Exception e)
        {
            log("MAPTEST", "ERROR: the map did not load: " + e.Message);
            return false;
        }

        Accounts.UseBaseFolder(Path.Combine(Directory.GetCurrentDirectory(), FolderName));
        DungeonCatalog.UseOnly(Entry);
        Active = true;
        log("MAPTEST", "map test: '" + Entry.Name + "' (" + path + "), terrain " + Entry.Type + "; accounts in " + Accounts.AccountsFolder +
            "; only this PC; " + Ports);
        return true;
    }

    // Before the welcome at the Nexus: the account has a plane and the tutorial counts as done, so the client asks for nothing.
    // The loadout window of the map editor (MapTestLoadout) can ask for another plane and other items: its file is read here, at every login.
    public static void PrepareAccount(NetServer server, NetConnection connection, Action<string, string> log)
    {
        MapTestLoadout.Choice loadout = MapTestLoadout.Read(log);
        string chosenClass = MapTestLoadout.ChosenClass(loadout);
        bool needsPlane = chosenClass.Length > 0
            ? !Accounts.Planes().Any(p => string.Equals(p.Class, chosenClass, StringComparison.OrdinalIgnoreCase))
            : Accounts.Planes().Count == 0;
        if (needsPlane)
        {
            string planeClass = chosenClass.Length > 0 ? chosenClass : "walker";
            string characterId = PlayerData.ToBase64Url(PlayerData.NewCharacterId());
            Accounts.AddPlane(characterId, planeClass, "default");
            InventoryHandler.PlaneCreated(characterId, planeClass);
            PilotProgression.PlaneCreated(server, connection, "nexus");
            log("MAPTEST", "new plane for " + PlayerSessions.NameOf(connection) + ": " + planeClass + " " + characterId);
        }
        Accounts.MarkDungeonFinished(Tutorial.DungeonName);
        AcceptLegalNotices(log);
        UnlockAlternateSlots(log);

        MapTestLoadout.WornItems chosenItems = chosenClass.Length > 0
            ? MapTestLoadout.ItemsFor(loadout, chosenClass, log)
            : new MapTestLoadout.WornItems();
        foreach (Accounts.SavedPlane plane in Accounts.Planes())
        {
            bool isTestPlane = chosenClass.Length > 0 && string.Equals(plane.Class, chosenClass, StringComparison.OrdinalIgnoreCase);
            EquipTierTen(plane, isTestPlane ? chosenItems : null, log);
        }
    }

    // The plane the pilot of the test flies into the map: the one of the loadout's class, else the account's first plane.
    public static string? TestPlaneId(Action<string, string> log)
    {
        List<Accounts.SavedPlane> planes = Accounts.Planes();
        string chosenClass = MapTestLoadout.ChosenClass(MapTestLoadout.Read(log));
        if (chosenClass.Length > 0)
        {
            Accounts.SavedPlane? chosen = planes.FirstOrDefault(p => string.Equals(p.Class, chosenClass, StringComparison.OrdinalIgnoreCase));
            if (chosen != null) return chosen.CharacterId;
        }
        return planes.FirstOrDefault()?.CharacterId;
    }

    // What the game shows as texts to accept (the EULA and the privacy policy, "legal" of the configBinary): the test pilot has
    // already signed them, so nothing covers the screen the first time. Same record the client's own acceptance makes.
    private static readonly Dictionary<string, int> KnownTextHashes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
    {
        ["eula"] = -751434507,
        ["privacy_policy"] = 1877113321
    };

    private static void AcceptLegalNotices(Action<string, string> log)
    {
        var ids = new List<string>();
        foreach (ConfigNode notice in ConfigBinary.Get("legal").Items)
        {
            string id = notice["id"].AsString("");
            if (id.Length > 0) ids.Add(id);
        }
        if (ids.Count == 0) ids.AddRange(KnownTextHashes.Keys);

        Dictionary<string, LegalAcceptance> done = Accounts.Acceptances();
        foreach (string id in ids)
        {
            if (done.ContainsKey(id)) continue;
            Accounts.RecordAcceptance(id, new LegalAcceptance
            {
                Ticks = DateTime.UtcNow.Ticks,
                TextHash = KnownTextHashes.TryGetValue(id, out int hash) ? hash : 0,
                Locale = "en-US",
                BuildVersion = DungeonCatalog.GameVersion,
                BuildCommit = "9ffa6596f98f018b069d06ed359c5f8202a7a61d"
            });
            log("MAPTEST", "'" + id + "' accepted for " + Accounts.Name + " (the test account never asks for it)");
        }
    }

    // The test pilot has the second (swap) place of the main gun open, so the loadout can use it and the swap key works in the test.
    private static void UnlockAlternateSlots(Action<string, string> log)
    {
        bool added = Accounts.Change(d =>
        {
            if (d.Pilot.Unlocks.Contains(ItemCatalog.AlternativeSlotsUnlock)) return false;
            d.Pilot.Unlocks.Add(ItemCatalog.AlternativeSlotsUnlock);
            return true;
        });
        if (added) log("MAPTEST", "'" + ItemCatalog.AlternativeSlotsUnlock + "' unlocked for " + Accounts.Name + " (the alternate main gun)");
    }

    // Complete tier 10 equipment: main weapon, secondary attack, engine and armor, whatever the class can use. Items already
    // equipped stay; the rest is replaced. For walker, the main weapon slot gets machinegun_apache when available.
    // The alternate (swap) main gun is whatever the loadout says and empty otherwise: a gun left there by an earlier test goes away.
    private const int EquipmentTier = 10;

    // overrides: the items of the loadout window for this plane, or null for the default tier 10 set (and no alternate gun).
    private static void EquipTierTen(Accounts.SavedPlane plane, MapTestLoadout.WornItems? overrides, Action<string, string> log)
    {
        PlaneClassInfo? info = ItemCatalog.GetClass(plane.Class);
        if (info == null) return;

        var chosenBySlot = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (int slot in ItemCatalog.EquipSlotsInWireOrder)
        {
            List<ItemDef> options = ItemCatalog.Bucket(slot, EquipmentTier)
                .Where(d => !d.Obsolete && info.AllowsTag(d.Tag)).OrderBy(d => d.Id, StringComparer.Ordinal).ToList();
            ItemDef? pick = options.FirstOrDefault(d => d.Id.Contains("power", StringComparison.OrdinalIgnoreCase)) ?? options.FirstOrDefault();
            if (pick != null) chosenBySlot[pick.Slot] = pick.Id;
        }

        if (string.Equals(plane.Class, "walker", StringComparison.OrdinalIgnoreCase))
        {
            ItemDef? apache = ItemCatalog.Get(WalkerTopWeaponId);
            if (apache != null && !apache.Obsolete && info.AllowsTag(apache.Tag))
            {
                chosenBySlot[apache.Slot] = apache.Id;
            }
        }

        // What the loadout window picked wins over the default set, slot by slot.
        if (overrides != null)
        {
            foreach (ItemDef def in overrides.Equipped.Values) chosenBySlot[def.Slot] = def.Id;
        }

        var chosen = chosenBySlot.Values.ToList();
        var alternates = new Dictionary<string, string>(StringComparer.Ordinal);
        if (overrides != null)
        {
            foreach (ItemDef def in overrides.Alternate.Values) alternates[def.Slot] = def.Id;
        }

        int changed = InventoryStore.Change(d =>
        {
            InventoryStore.EnsurePlane(d, plane.CharacterId, plane.Class);
            StoredInventory inv = d.Planes[plane.CharacterId];
            int count = 0;
            foreach (string defId in chosen)
            {
                string slotName = ItemCatalog.Get(defId)!.Slot;
                if (inv.Equipped.TryGetValue(slotName, out StoredItem? current) && current.DefId == defId) continue;
                StoredItem item = InventoryStore.NewItem(defId);
                item.Used = true;
                inv.Equipped[slotName] = item;
                count++;
            }
            foreach (KeyValuePair<string, string> pair in alternates)
            {
                if (inv.Alternative.TryGetValue(pair.Key, out StoredItem? current) && current.DefId == pair.Value) continue;
                StoredItem item = InventoryStore.NewItem(pair.Value);
                item.Used = true;
                inv.Alternative[pair.Key] = item;
                count++;
            }
            foreach (string slotName in inv.Alternative.Keys.Where(k => !alternates.ContainsKey(k)).ToList())
            {
                inv.Alternative.Remove(slotName);
                count++;
            }
            return count;
        });
        if (changed > 0)
        {
            log("MAPTEST", plane.Class + " " + plane.CharacterId + ": equipment (" + string.Join(", ", chosen) + ")" +
                (alternates.Count > 0 ? ", alternate (" + string.Join(", ", alternates.Values) + ")" : ""));
        }
    }
}