// What the game's own "territories" config says about where a portal may be opened. Read directly, no setting: the game's data decides.
//   isPossibleToSpawnPortals (default true): false for Dungeon0Test and DungeonBossArena, where no carrier can be opened (by an item, or by
//   the server) ...
//   portalSpawnException: ... except one to this dungeon (DungeonBossArena allows DungeonOrbitroid, the Urchin's Sea).
// The other territory keys of a dungeon: autoMissionWhenWithoutOne is the first mission of the terrain in the missions config, which is the
// one MissionTransport already lists (checked on 22/12/2026: all 17 agree); squadClientZoomInDistance, localChatDistance and the music
// keys are read by the client from its own config.
public static class DungeonTerritories
{
    private static Dictionary<string, (bool Portals, string Exception)>? table;

    // Whether a carrier to `target` (a dungeon terrain) can be opened while the pilots are in `terrain` (a dungeon terrain too).
    public static bool CanOpenPortal(string terrain, string target)
    {
        if (!ConfigBinary.Loaded) return true;
        Dictionary<string, (bool Portals, string Exception)> map = table ??= Read();
        if (!map.TryGetValue(terrain.Trim(), out (bool Portals, string Exception) rule)) return true;
        return rule.Portals || (rule.Exception.Length > 0 && string.Equals(rule.Exception, target.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    private static Dictionary<string, (bool Portals, string Exception)> Read()
    {
        var found = new Dictionary<string, (bool, string)>(StringComparer.OrdinalIgnoreCase);
        foreach (ConfigNode t in ConfigBinary.Get("territories").Items)
        {
            string name = t["name"].AsString("");
            if (name.Length == 0) continue;
            found[name] = (t["isPossibleToSpawnPortals"].AsBool(true), t["portalSpawnException"].AsString(""));
        }
        return found;
    }
}
