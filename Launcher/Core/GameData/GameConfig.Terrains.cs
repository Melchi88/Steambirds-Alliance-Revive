namespace SteambirdsLauncher.Core.GameData;

// The terrains of the game (the configBinary file "territories"): what a map's "terrain" names. Each one is a place the client can
// be in: the open world ("Basic"), the Nexus, every dungeon, the Combat Sim arenas and the tutorials. A terrain lists the
// territory tiles ("territoryTiles") it is made of: a dungeon usually has one, the open world has all the biomes and boss zones.
// The map editor lists them next to their territory number and where they come from.
public sealed partial class GameConfig
{
    public sealed class Terrain
    {
        // "DungeonSneezy", "Basic", "Nexus": the value of a map's "terrain".
        public string Name { get; init; } = "";

        // The game's own role of the terrain: World, Nexus, Dungeon, CombatSim or Tutorial.
        public string Role { get; init; } = "";

        // What the game's texts call the dungeon ("Iron Lair"); empty when they have no name for it.
        public string DisplayName { get; init; } = "";

        // Names of the territory tiles the terrain lists (the same names as GameConfig.WorldTile.Name).
        public string[] Tiles { get; init; } = Array.Empty<string>();

        // Tiles of that list the game keeps out of the elevation bands: the hidden boss regions of the open world.
        public string[] HiddenTiles { get; init; } = Array.Empty<string>();
    }

    // In the order of the game's file.
    public List<Terrain> Terrains { get; } = new List<Terrain>();

    // How often the game picks a ground piece ("groundAssets" > weight), by the piece's name. The game lists a weight for few pieces;
    // every other piece weighs 1 (the open world and the map editor use the same rule).
    public Dictionary<string, float> GroundWeights { get; } = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);

    private void ReadGroundWeights(Dictionary<string, ConfigNode> files)
    {
        ConfigNode assets = files.TryGetValue("groundAssets", out ConfigNode? found) ? found : ConfigNode.Missing;
        if (!assets.IsDictionary) return;
        foreach (KeyValuePair<string, ConfigNode> pair in assets.Pairs)
        {
            if (!pair.Value.IsDictionary || !pair.Value.Has("weight")) continue;
            float weight = pair.Value["weight"].AsFloat(1f);
            if (weight >= 0f && weight != 1f) GroundWeights[pair.Key] = weight;
        }
    }

    private void ReadTerrains(Dictionary<string, ConfigNode> files)
    {
        ConfigNode list = files.TryGetValue("territories", out ConfigNode? found) ? found : ConfigNode.Missing;
        if (!list.IsList) return;
        ConfigNode dungeonTexts = files.TryGetValue("Texts/en-US/dungeons", out ConfigNode? texts) ? texts : ConfigNode.Missing;

        foreach (ConfigNode item in list.Items)
        {
            string name = item["name"].AsString("");
            if (name.Length == 0) continue;

            var tiles = new List<string>();
            var hidden = new List<string>();
            foreach (ConfigNode sub in item["territories"].Items)
            {
                string tile = sub["name"].AsString("");
                if (tile.Length == 0 || tiles.Contains(tile)) continue;
                tiles.Add(tile);
                // sortOrder -1 and an elevation band the world never picks (1000) are how the game hides a region.
                if (sub["sortOrder"].AsInt(0) < 0 && sub["minElevation"].AsInt(0) >= 1000) hidden.Add(tile);
            }

            ConfigNode text = dungeonTexts[name];
            string display = text.IsScalar ? text.AsString("") : text["name"].AsString("");
            Terrains.Add(new Terrain
            {
                Name = name,
                Role = item["role"].AsString(""),
                DisplayName = display,
                Tiles = tiles.ToArray(),
                HiddenTiles = hidden.ToArray()
            });
        }
    }
}
